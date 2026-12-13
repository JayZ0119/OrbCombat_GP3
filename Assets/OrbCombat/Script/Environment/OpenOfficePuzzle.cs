using UnityEngine;
using UnityEngine.InputSystem;

namespace OrbCombat
{
    public sealed class OpenOfficePuzzle : MonoBehaviour
    {
        public BoxCollider desk;
        public BoxCollider pillar;
        public Collider debris;
        public Transform[] fragments;
        public Mesh deskMesh;
        public Material deskMaterial;
        public Transform resetButton;
        public EnemyBase trappedRoomEmployee;
        public GameObject exitGate;
        public Renderer deskIndicator;
        public Renderer pillarIndicator;

        private static readonly Vector3 DeskStart = new Vector3(-3f, .43f, 1f);
        private static readonly Quaternion DeskOpenRotation = Quaternion.Euler(0f, 90f, 0f);
        private PuzzleObjectCue hingeCue, outerCue;
        private static readonly Color Ready = new Color(.25f, .86f, .48f);
        private bool employeeTrappedInside;
        private float respawn;
        private float respawnCueUntil;
        private EnemyBase respawnCueEnemy;
        private GUIStyle respawnCueStyle;
        private int exitChoice;
        private bool leavingOffice;
        private float wobbleTimer, turnProgress;
        private int deskHits, leftEndHits, rightEndHits;
        private int pillarBurstSequence, pillarBurstHits;
        private float collapseTimer;
        private const int FullBurstMask = 0b111;
        private bool requestedReset, deskSealed, outerSealed, discovered, playerInside, completed;
        private MaterialPropertyBlock tint;
        private Vector3 lastSeenPlayer;
        private bool hasSeenPlayer, sawPlayerLastTick;
        private float searchTime, reacquireTime;

        public bool Completed => completed;
        private AudioSource impactSource;
        private AudioClip impactClip;
        private PlayerController resetPlayer;
        private LineRenderer resetHalo;
        private Material haloMaterial;
        private GUIStyle resetPrompt;
        private const string ResetPrompt = "Press E to reset the desk and crate";

        private void Awake()
        {
            desk.transform.localScale = new Vector3(2.46f, .86f, .26f);
            PuzzleObjectCue.FitDesk(desk, deskMesh, deskMaterial);
            hingeCue = PuzzleObjectCue.Attach(desk);
            outerCue = PuzzleObjectCue.Attach(pillar, fullBox: true);
            var shader = Shader.Find("Sprites/Default");
            if (shader && resetButton)
            {
                var halo = new GameObject("Reset button highlight");
                halo.transform.SetParent(transform, false);
                haloMaterial = new Material(shader);
                resetHalo = halo.AddComponent<LineRenderer>();
                resetHalo.sharedMaterial = haloMaterial;
                resetHalo.loop = true;
                resetHalo.positionCount = 48;
                resetHalo.startColor = resetHalo.endColor = new Color(1f, .79f, .22f);
                resetHalo.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                for (int i = 0; i < resetHalo.positionCount; i++)
                {
                    float angle = 2f * Mathf.PI * i / resetHalo.positionCount;
                    resetHalo.SetPosition(i, CombatPhysics.At(resetButton.position, .075f) +
                        new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * .35f);
                }
            }

            impactClip = Resources.Load<AudioClip>("OrbCombatPuzzleImpactLoud");
            if (!impactClip) return;
            impactSource = gameObject.AddComponent<AudioSource>();
            impactSource.playOnAwake = false;
            impactSource.spatialBlend = 0f;
        }

        private void Start()
        {
            AudioClip track = Resources.Load<AudioClip>("OrbCombatLevel04Music");
            if (!track)
            {
                Debug.LogError("Level 4 music is missing: Resources/OrbCombatLevel04Music.", this);
                return;
            }

            var music = gameObject.AddComponent<AudioSource>();
            music.playOnAwake = false;
            music.spatialBlend = 0f;
            music.loop = true;
            music.volume = .42f;
            music.clip = track;
            music.Play();
        }

        private static bool Inside(Vector3 p) => p.x > -8f && p.x < 5f && p.z > 1f;

        public void ResetPuzzle()
        {
            completed = discovered = false;
            if (trappedRoomEmployee) trappedRoomEmployee.gameObject.SetActive(false);
            RestoreDesks();
            exitGate.SetActive(true);
            respawn = 0f;
            employeeTrappedInside = false;
            respawnCueUntil = 0f;
            respawnCueEnemy = null;
            exitChoice = 1;
            leavingOffice = true;
            ResetSearch();
            UpdateIndicators();
        }

        private void UpdateIndicators()
        {
            tint ??= new MaterialPropertyBlock();
            tint.SetColor("_BaseColor", deskSealed ? Ready : new Color(.95f, .67f, .24f));
            deskIndicator.SetPropertyBlock(tint);
            tint.SetColor("_BaseColor", outerSealed ? Ready : new Color(.95f, .67f, .24f));
            pillarIndicator.SetPropertyBlock(tint);
        }

        public bool HitProp(Collider surface, OrbController orb)
        {
            if (surface != desk && surface != pillar) return false;
            if (impactSource) impactSource.PlayOneShot(impactClip);
            if (requestedReset) return true;
            if (surface == desk)
            {
                if (!deskSealed && deskHits < 3)
                {
                    float end = desk.transform.InverseTransformPoint(orb.Visual.position).x;
                    if (orb.BurstSequence != 0 && Mathf.Abs(end) >= .14f)
                    {
                        if (end < 0f) leftEndHits++;
                        else rightEndHits++;
                        deskHits = Mathf.Max(leftEndHits, rightEndHits);
                    }
                    hingeCue.Set(deskHits);
                    if (deskHits < 3) wobbleTimer = .18f;
                }
                return true;
            }

            if (orb.BurstSequence == 0 || pillarBurstHits == FullBurstMask) return true;
            if (pillarBurstSequence != orb.BurstSequence)
            {
                pillarBurstSequence = orb.BurstSequence;
                pillarBurstHits = 0;
            }
            pillarBurstHits |= orb.BurstShotBit;
            if (pillarBurstHits == FullBurstMask)
            {
                collapseTimer = .70f;
                pillar.gameObject.SetActive(false);
                foreach (Transform fragment in fragments) fragment.gameObject.SetActive(true);
            }
            outerCue.Set(pillarBurstHits);
            return true;
        }

        private static bool TouchesActor(BoxCollider box, Vector3 position, Quaternion rotation,
            Vector3 actor, float radius)
        {
            Vector3 local = Quaternion.Inverse(rotation) * CombatPhysics.Flat(actor - position);
            Vector3 half = Vector3.Scale(box.size, box.transform.lossyScale) * .5f;
            float dx = Mathf.Max(0f, Mathf.Abs(local.x) - half.x);
            float dz = Mathf.Max(0f, Mathf.Abs(local.z) - half.z);
            return dx * dx + dz * dz < radius * radius;
        }

        private static bool ActorInDesk(BoxCollider box, Vector3 point, Quaternion rotation,
            PlayerController player, LevelManager level)
        {
            if (TouchesActor(box, point, rotation, player.transform.position, player.collisionRadius)) return true;
            foreach (EnemyBase enemy in level.Enemies)
                if (enemy && enemy.IsAlive &&
                    TouchesActor(box, point, rotation, enemy.transform.position, enemy.Movement.collisionRadius))
                    return true;
            return false;
        }

        private bool NearReset(Transform player)
        {
            return !Inside(player.position) &&
                CombatPhysics.Flat(player.position - resetButton.position).sqrMagnitude <= 1.44f;
        }

        public void PollInput(PlayerController player)
        {
            resetPlayer = player;
            if (Keyboard.current?.eKey.wasPressedThisFrame != true || !NearReset(player.transform)) return;

            requestedReset = true;
        }

        private void Update()
        {
            if (resetHalo)
                resetHalo.widthMultiplier = .045f + .012f * Mathf.Sin(Time.unscaledTime * 5f);
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || !resetPlayer) return;
            Camera camera = resetPlayer.aimCamera ? resetPlayer.aimCamera : Camera.main;
            if (!camera) return;
            if (Time.time < respawnCueUntil && respawnCueEnemy && respawnCueEnemy.IsAlive)
            {
                Vector3 marker = camera.WorldToScreenPoint(respawnCueEnemy.transform.position + Vector3.up * 1.9f);
                bool inView = marker.z > 0f && marker.x >= 0f && marker.x <= Screen.width &&
                    marker.y >= 0f && marker.y <= Screen.height;
                float scale = Mathf.Clamp(Screen.height / 900f, .75f, 1.8f);
                float alertWidth = Mathf.Min(350f * scale, Screen.width - 16f);
                float height = 54f * scale;
                float x = inView ? marker.x : Screen.width * .5f;
                float y = inView ? Screen.height - marker.y - height - 8f : Screen.height * .10f;
                var rect = new Rect(Mathf.Clamp(x - alertWidth * .5f, 8f, Screen.width - alertWidth - 8f),
                    Mathf.Clamp(y, 8f, Screen.height - height - 8f), alertWidth, height);
                respawnCueStyle ??= new GUIStyle
                {
                    font = GUI.skin.font,
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(.16f, .09f, .025f) }
                };
                respawnCueStyle.fontSize = Mathf.RoundToInt(23f * scale);
                Color previousColor = GUI.color;
                GUI.color = new Color(.39f, .21f, .05f);
                GUI.DrawTexture(rect, Texture2D.whiteTexture);
                GUI.color = new Color(1f, .93f, .66f);
                GUI.DrawTexture(new Rect(rect.x + 3f, rect.y + 3f, rect.width - 6f, rect.height - 6f),
                    Texture2D.whiteTexture);
                GUI.color = Color.white;
                respawnCueStyle.Draw(rect, new GUIContent("NEW EMPLOYEE SPAWNED"), false, false, false, false);
                GUI.color = previousColor;
            }
            if (!NearReset(resetPlayer.transform)) return;
            Vector3 point = camera.WorldToScreenPoint(resetButton.position + Vector3.up * .85f);
            if (point.z <= 0f) return;
            resetPrompt ??= new GUIStyle(GUI.skin.box)
            {
                fontSize = 17,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(1f, .90f, .57f) }
            };
            float width = Mathf.Min(380f, Screen.width - 12f);
            GUI.Box(new Rect(Mathf.Clamp(point.x - width / 2f, 6f, Screen.width - width - 6f),
                Mathf.Clamp(Screen.height - point.y - 34f, 6f, Screen.height - 40f), width, 34f),
                ResetPrompt, resetPrompt);
        }

        private void OnDestroy()
        {
            if (haloMaterial) Destroy(haloMaterial);
        }

        private void RestoreDesks()
        {
            requestedReset = deskSealed = outerSealed = false;
            deskHits = leftEndHits = rightEndHits = 0;
            wobbleTimer = turnProgress = 0f;
            desk.transform.SetPositionAndRotation(DeskStart, DeskOpenRotation);
            pillarBurstSequence = pillarBurstHits = 0;
            collapseTimer = 0f;
            pillar.gameObject.SetActive(true);
            debris.gameObject.SetActive(false);
            foreach (Transform fragment in fragments) fragment.gameObject.SetActive(false);
            hingeCue.Set(0);
            outerCue.Set(0);
            UpdateIndicators();
            Physics.SyncTransforms();
        }

        private void TickDesks(float dt, PlayerController player, LevelManager level)
        {
            if (requestedReset &&
                !ActorInDesk(desk, DeskStart, DeskOpenRotation, player, level) &&
                !ActorInDesk(pillar, pillar.transform.position, pillar.transform.rotation, player, level))
                RestoreDesks();

            if (deskHits == 3 && !deskSealed)
            {
                float next = Mathf.MoveTowards(turnProgress, 1f, dt * 1.55f);
                Quaternion rotation = Quaternion.Slerp(DeskOpenRotation, Quaternion.identity, next);
                if (!ActorInDesk(desk, DeskStart, rotation, player, level))
                {
                    turnProgress = next;
                    desk.transform.rotation = rotation;
                    deskSealed = next >= 1f;
                    if (deskSealed)
                    {
                        hingeCue.Set(3, true);
                        UpdateIndicators();
                    }
                }
            }
            else if (wobbleTimer > 0f)
            {
                wobbleTimer = Mathf.Max(0f, wobbleTimer - dt);
                desk.transform.rotation = DeskOpenRotation *
                    Quaternion.Euler(0f, Mathf.Sin(wobbleTimer * 75f) * wobbleTimer * 18f, 0f);
            }

            TickPillar(dt, player, level);
            Physics.SyncTransforms();
        }

        private void TickPillar(float dt, PlayerController player, LevelManager level)
        {
            if (collapseTimer <= 0f) return;
            collapseTimer = Mathf.Max(0f, collapseTimer - dt);
            float progress = 1f - collapseTimer / .70f;
            for (int i = 0; i < fragments.Length; i++)
            {
                Vector3 standing = pillar.transform.position + Vector3.up * (i * .48f - .70f);
                Vector3 landed = debris.transform.position + Vector3.forward * (i * .48f - .72f);
                fragments[i].position = Vector3.Lerp(standing, landed, progress) +
                    Vector3.up * (Mathf.Sin(progress * Mathf.PI) * .36f);
                fragments[i].rotation = Quaternion.Euler(90f * progress, 0f, (i % 2 == 0 ? 12f : -12f) * progress);
            }
            if (collapseTimer > 0f) return;
            // A player standing in the doorway can step clear before the debris becomes solid.
            if (OccupiesDebris(player.transform.position, player.collisionRadius))
            {
                collapseTimer = .001f;
                return;
            }
            foreach (var enemy in level.Enemies)
                if (enemy.IsAlive && OccupiesDebris(enemy.transform.position, enemy.Movement.collisionRadius))
                {
                    collapseTimer = .001f;
                    return;
                }
            debris.gameObject.SetActive(true);
            outerSealed = true;
            UpdateIndicators();
            Physics.SyncTransforms();
        }

        private bool OccupiesDebris(Vector3 position, float radius)
        {
            Vector3 p = CombatPhysics.Flat(position - debris.transform.position);
            Vector3 half = debris.transform.lossyScale * .5f;
            float dx = Mathf.Max(0f, Mathf.Abs(p.x) - half.x);
            float dz = Mathf.Max(0f, Mathf.Abs(p.z) - half.z);
            return dx * dx + dz * dz < radius * radius;
        }

        public bool TryGuideEnemy(EnemyBase enemy, LevelManager level, float dt)
        {
            if (enemy != level.Enemies[0] || !leavingOffice) return false;
            Vector3 p = enemy.transform.position;
            if (p.z < .10f || p.x > 5.90f || p.x < -8.09f)
            {
                leavingOffice = false;
                return false;
            }
            if (deskSealed && outerSealed) { leavingOffice = false; return false; }

            int route = deskSealed ? 1 : outerSealed ? 0 : exitChoice;
            Vector3 target = route == 0
                ? new Vector3(p.x < -3f ? -3.75f : -2.25f, .55f, -.35f)
                : new Vector3(6.15f, .55f, 4.1f);
            Vector3 waypoint = enemy.Chase.NextWaypoint(p, target, level);
            Vector3 move = Vector3.ClampMagnitude(CombatPhysics.Flat(waypoint - p), 2.6f * dt);
            CombatPhysics.Move(enemy.transform, move, enemy.Movement.collisionRadius, level.Walls);
            return true;
        }

        private void ResetSearch()
        {
            hasSeenPlayer = sawPlayerLastTick = false;
            searchTime = reacquireTime = 0f;
        }

        public void ChaseWithCover(EnemyBase enemy, PlayerController player, LevelManager level, float dt)
        {
            Vector3 p = enemy.transform.position;
            if (deskSealed && outerSealed && Inside(p) && !Inside(player.transform.position)) return;
            Vector3 target = player.transform.position;
            Vector3 towardPlayer = CombatPhysics.Flat(target - p);
            bool visible = !Physics.Linecast(
                CombatPhysics.At(p, .55f), CombatPhysics.At(target, .55f),
                level.Walls, QueryTriggerInteraction.Ignore);
            float radius = enemy.Movement.collisionRadius;
            Vector3 directStep = Vector3.ClampMagnitude(towardPlayer, enemy.Chase.moveSpeed * dt);
            float distance = towardPlayer.magnitude;
            bool near = distance <= 3.5f;
            bool direct = visible && !CombatPhysics.Wall(p, towardPlayer,
                near ? directStep.magnitude + .08f : distance, radius, level.Walls, out _)
                && EnemyChase.MouthClear(p, near ? p + directStep : target, level,
                    radius + enemy.Movement.mouthSafetyMargin);
            if (enemy != level.Enemies[0])
            {
                Vector3 step = direct ? directStep : Vector3.ClampMagnitude(
                    CombatPhysics.Flat(enemy.Chase.NextWaypoint(p, target, level) - p),
                    enemy.Chase.moveSpeed * dt);
                CombatPhysics.Move(enemy.transform, step, radius, level.Walls);
                return;
            }
            if (direct)
            {
                hasSeenPlayer = sawPlayerLastTick = true;
                lastSeenPlayer = target;
                searchTime = reacquireTime = 0f;
                CombatPhysics.Move(enemy.transform, directStep, radius, level.Walls);
                return;
            }
            if (visible)
            {
                if (near) reacquireTime = 0f;
                if (!near && !sawPlayerLastTick && hasSeenPlayer && searchTime >= .35f)
                    reacquireTime = .50f;
                hasSeenPlayer = true;
                lastSeenPlayer = target;
                searchTime = 0f;
            }
            else
            {
                searchTime += dt;
            }
            sawPlayerLastTick = visible;
            if (reacquireTime > 0f)
            {
                reacquireTime -= dt;
                return;
            }

            // Investigate the last visible position, then resume a slower search.
            if (!visible && !near && hasSeenPlayer && searchTime < 2.0f &&
                CombatPhysics.Flat(lastSeenPlayer - p).sqrMagnitude > .09f)
                target = lastSeenPlayer;
            Vector3 waypoint = enemy.Chase.NextWaypoint(p, target, level);
            Vector3 delta = CombatPhysics.Flat(waypoint - p);
            float speed = enemy.Chase.moveSpeed * (visible ? 1f : .78f);
            CombatPhysics.Move(enemy.transform, Vector3.ClampMagnitude(delta, speed * dt),
                enemy.Movement.collisionRadius, level.Walls);
        }

        public void Tick(float dt, PlayerController player, LevelManager level)
        {
            playerInside = Inside(player.transform.position);
            TickDesks(dt, player, level);
            bool bothSealed = deskSealed && outerSealed;
            EnemyBase enemy = level.Enemies[0];
            employeeTrappedInside = bothSealed && enemy.IsAlive && Inside(enemy.transform.position);
            if (exitGate.activeSelf == bothSealed)
            {
                exitGate.SetActive(!bothSealed);
                Physics.SyncTransforms();
            }
            if (bothSealed)
            {
                completed |= !playerInside && level.Remaining == 0;
                return;
            }

            if (enemy.IsAlive) return;
            discovered = true;
            respawn += dt;
            if (respawn < 1.20f) return;
            if (CombatPhysics.Flat(player.transform.position - enemy.SpawnPosition).sqrMagnitude < 1.1f) return;
            enemy.ResetState();
            respawnCueEnemy = enemy;
            respawnCueUntil = Time.time + 3f;
            ResetSearch();
            leavingOffice = true;
            exitChoice = 1 - exitChoice;
            respawn = 0f;
        }

        public string Objective(Vector3 playerPosition)
        {
            if (deskSealed && outerSealed && Inside(playerPosition))
                return "Trapped! Press R to restart.";
            if (employeeTrappedInside)
                return "Employee trapped inside. Use the reset button to reopen a gap.";
            if (deskSealed && outerSealed) return "Both openings blocked. Defeat the remaining employee.";
            if (deskSealed) return "Hit the crate with all three Rage shots to block the side opening.";
            if (outerSealed) return "Land three Rage hits at the same end of the hinged desk.";
            if (discovered) return "Land three Rage hits at the same end of the inner desk. Use a Rage burst to topple the crate.";
            return "Use the CEO mouth to defeat the employee.";
        }
    }
}
