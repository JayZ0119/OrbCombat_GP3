using UnityEngine;
using UnityEngine.InputSystem;

namespace OrbCombat
{
    public sealed class OpenOfficePuzzle : MonoBehaviour
    {
        public BoxCollider desk;
        public Collider pillar;
        public Collider debris;
        public Transform[] fragments;
        public Transform resetButton;
        public EnemyBase trappedRoomEmployee;
        public GameObject exitGate;
        public Renderer deskIndicator;
        public Renderer pillarIndicator;

        private static readonly Vector3 DeskStart = new Vector3(-3.45f, .43f, 3.0f);
        private static readonly Color Ready = new Color(.25f, .86f, .48f);
        private bool employeeTrappedInside;
        private float respawn;
        private float respawnCueUntil;
        private EnemyBase respawnCueEnemy;
        private GUIStyle respawnCueStyle;
        private int exitChoice;
        private bool leavingOffice;
        private Vector3 deskTarget;
        private Quaternion deskRotation;
        private float resetTimer, wobbleTimer, collapseTimer;
        private const int FullBurstMask = 0b111;
        private int pillarBurstSequence, pillarBurstHits;
        private bool deskSealed, pillarSealed, discovered, playerInside, completed;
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
        private bool restorePillar;
        private const string ResetPrompt = "Press E to reset desk and wooden barrier";

        private void Awake()
        {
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
            completed = discovered = deskSealed = pillarSealed = false;
            resetTimer = wobbleTimer = collapseTimer = 0f;
            pillarBurstSequence = pillarBurstHits = 0;
            restorePillar = false;
            if (trappedRoomEmployee) trappedRoomEmployee.gameObject.SetActive(false);
            deskTarget = DeskStart;
            deskRotation = Quaternion.identity;
            desk.transform.SetPositionAndRotation(DeskStart, deskRotation);
            desk.gameObject.SetActive(true);
            SetDeskVisual(true);
            pillar.gameObject.SetActive(true);
            debris.gameObject.SetActive(false);
            foreach (Transform fragment in fragments) fragment.gameObject.SetActive(false);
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
            tint.SetColor("_BaseColor", pillarSealed ? Ready : new Color(.95f, .67f, .24f));
            pillarIndicator.SetPropertyBlock(tint);
        }

        public bool HitProp(Collider surface, OrbController orb)
        {
            if (surface == pillar)
            {
                if (impactSource) impactSource.PlayOneShot(impactClip);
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
                return true;
            }
            if (surface != desk) return false;
            if (impactSource) impactSource.PlayOneShot(impactClip);
            if (resetTimer > 0f) return true;
            if (!orb.Banked)
            {
                wobbleTimer = .22f;
                return true;
            }
            wobbleTimer = 0f;
            Vector3 contact = desk.transform.InverseTransformPoint(orb.Visual.position);
            float edge = Mathf.Clamp(contact.x * 2f, -1f, 1f);
            Vector3 direction = CombatPhysics.Flat(orb.Direction).normalized;
            float push = Mathf.Lerp(.30f, .20f, Mathf.Abs(edge));
            float yaw = Mathf.Clamp(Vector3.Cross(desk.transform.right * edge, direction).y * 10f, -10f, 10f);
            deskTarget = desk.transform.position + direction * push;
            deskRotation = Quaternion.Euler(0f, desk.transform.eulerAngles.y + yaw, 0f);
            return true;
        }

        private bool DeskFits(Vector3 position, Quaternion rotation, LevelManager level)
        {
            Vector3 half = desk.transform.lossyScale * .5f;
            Vector3 size = new Vector3(half.x - .012f, half.y - .012f, half.z - .012f);
            foreach (Collider overlap in Physics.OverlapBox(position, size, rotation,
                level.Walls, QueryTriggerInteraction.Ignore))
                if (overlap != desk) return false;
            return position.x > -6.75f && position.x < 3.75f && position.z >= 1.43f && position.z < 6.2f;
        }

        private bool DeskTouchesActor(Vector3 position, Quaternion rotation, Transform actor, float radius)
        {
            Vector3 p = Quaternion.Inverse(rotation) * CombatPhysics.Flat(actor.position - position);
            Vector3 size = desk.transform.lossyScale * .5f;
            float dx = Mathf.Max(0f, Mathf.Abs(p.x) - size.x);
            float dz = Mathf.Max(0f, Mathf.Abs(p.z) - size.z);
            return dx * dx + dz * dz < radius * radius;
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

            ResetDesk();
            pillarSealed = false;
            pillarBurstSequence = pillarBurstHits = 0;
            collapseTimer = 0f;
            debris.gameObject.SetActive(false);
            foreach (Transform fragment in fragments) fragment.gameObject.SetActive(false);
            restorePillar = !pillar.gameObject.activeSelf;
            exitGate.SetActive(true);
            UpdateIndicators();
            Physics.SyncTransforms();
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

        private void SetDeskVisual(bool show)
        {
            foreach (Renderer mesh in desk.GetComponentsInChildren<Renderer>(true))
                if (mesh.gameObject != desk.gameObject) mesh.enabled = show;
        }

        private bool OccupiesPillar(Vector3 point, float radius)
        {
            Vector3 delta = CombatPhysics.Flat(point - pillar.transform.position);
            return delta.sqrMagnitude < (radius + .42f) * (radius + .42f);
        }

        private void ResetDesk()
        {
            deskSealed = false;
            resetTimer = .60f;
            wobbleTimer = 0f;
            UpdateIndicators();
        }

        private void TickDesk(float dt, PlayerController player, LevelManager level)
        {
            if (resetTimer > 0f)
            {
                resetTimer = Mathf.Max(0f, resetTimer - dt);
                SetDeskVisual(resetTimer <= 0f || Mathf.FloorToInt(resetTimer * 18f) % 2 == 0);
                if (resetTimer > 0f || DeskTouchesActor(DeskStart, Quaternion.identity, player.transform, .45f))
                {
                    if (resetTimer <= 0f) resetTimer = .06f;
                    return;
                }
                foreach (var enemy in level.Enemies)
                {
                    if (enemy.IsAlive && DeskTouchesActor(DeskStart, Quaternion.identity, enemy.transform, .5f))
                    {
                        resetTimer = .06f;
                        return;
                    }
                }
                deskTarget = DeskStart;
                deskRotation = Quaternion.identity;
                desk.transform.SetPositionAndRotation(DeskStart, deskRotation);
                Physics.SyncTransforms();
                return;
            }

            if (wobbleTimer > 0f)
            {
                wobbleTimer = Mathf.Max(0f, wobbleTimer - dt);
                float shake = Mathf.Sin(wobbleTimer * 70f) * wobbleTimer * 12f;
                desk.transform.rotation = deskRotation * Quaternion.Euler(0f, shake, 0f);
                return;
            }
            Vector3 current = desk.transform.position;
            if (deskTarget == current && Quaternion.Angle(desk.transform.rotation, deskRotation) < .05f) return;

            Vector3 step = Vector3.MoveTowards(current, deskTarget, 3.2f * dt);
            Quaternion turn = Quaternion.RotateTowards(desk.transform.rotation, deskRotation, 115f * dt);
            bool fits = DeskFits(step, turn, level);
            if (!fits)
            {
                // Permit sliding along the obstruction when the original impact is diagonal.
                Quaternion unchanged = desk.transform.rotation;
                Vector3 x = new Vector3(step.x, current.y, current.z);
                Vector3 z = new Vector3(current.x, current.y, step.z);
                // Near the doorway a rotation can collide even when translation is clear.
                // Try moving without rotation before discarding the hit.
                if (step != current && DeskFits(step, unchanged, level)) turn = unchanged;
                else if (x != current && DeskFits(x, unchanged, level)) { step = x; turn = unchanged; }
                else if (z != current && DeskFits(z, unchanged, level)) { step = z; turn = unchanged; }
                else if (DeskFits(current, turn, level) && Quaternion.Angle(turn, unchanged) > .05f)
                    step = current;
                else
                {
                    deskTarget = current;
                    deskRotation = desk.transform.rotation;
                    return;
                }
            }
            if (step != current && Quaternion.Angle(turn, desk.transform.rotation) < .01f &&
                Quaternion.Angle(deskRotation, turn) > .05f)
                deskRotation = turn;
            if (DeskTouchesActor(step, turn, player.transform, player.collisionRadius))
            {
                deskTarget = current;
                deskRotation = desk.transform.rotation;
                return;
            }
            foreach (var enemy in level.Enemies)
                if (enemy.IsAlive && DeskTouchesActor(step, turn, enemy.transform, enemy.Movement.collisionRadius))
                    return;
            desk.transform.SetPositionAndRotation(step, turn);
            Physics.SyncTransforms();
        }

        private bool DeskBlocksDoor(float radius)
        {
            // The desk seals the route when an actor cannot fit between it and either jamb.
            // Match the south glass divider bounds baked into the Level 04 scene.
            const float leftJamb = -3.75f;
            const float rightJamb = -2.25f;
            const float dividerFront = 1.08f;
            Vector3 center = desk.bounds.center;
            float gap = radius * 2f;
            if (Mathf.Abs(center.x + 3f) > 2.5f || center.z > dividerFront + gap + 1.2f)
                return false;

            Vector3 halfSize = desk.size * .5f;
            float leftGapSq = float.PositiveInfinity;
            float rightGapSq = float.PositiveInfinity;
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                Vector3 corner = desk.transform.TransformPoint(desk.center +
                    new Vector3(x * halfSize.x, 0f, z * halfSize.z));
                float frontGap = Mathf.Max(0f, corner.z - dividerFront);
                float leftGap = Mathf.Max(0f, corner.x - leftJamb);
                float rightGap = Mathf.Max(0f, rightJamb - corner.x);
                leftGapSq = Mathf.Min(leftGapSq, leftGap * leftGap + frontGap * frontGap);
                rightGapSq = Mathf.Min(rightGapSq, rightGap * rightGap + frontGap * frontGap);
            }

            Vector3 leftCorner = new Vector3(leftJamb, center.y, dividerFront);
            Vector3 rightCorner = new Vector3(rightJamb, center.y, dividerFront);
            leftGapSq = Mathf.Min(leftGapSq, (desk.ClosestPoint(leftCorner) - leftCorner).sqrMagnitude);
            rightGapSq = Mathf.Min(rightGapSq, (desk.ClosestPoint(rightCorner) - rightCorner).sqrMagnitude);
            return leftGapSq < gap * gap && rightGapSq < gap * gap;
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
            pillarSealed = true;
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
            if (deskSealed && pillarSealed) { leavingOffice = false; return false; }

            int route = deskSealed ? 1 : pillarSealed ? 0 : exitChoice;
            Vector3 target = route == 0
                ? new Vector3(-3f, .55f, -.15f)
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
            if (deskSealed && pillarSealed && Inside(p) && !Inside(player.transform.position)) return;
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
            if (restorePillar && !OccupiesPillar(player.transform.position, player.collisionRadius) &&
                (!level.Enemies[0].IsAlive || !OccupiesPillar(level.Enemies[0].transform.position,
                    level.Enemies[0].Movement.collisionRadius)))
            {
                restorePillar = false;
                pillar.gameObject.SetActive(true);
                Physics.SyncTransforms();
            }
            TickDesk(dt, player, level);
            if (resetTimer <= 0f && wobbleTimer <= 0f)
            {
                float radius = Mathf.Min(player.collisionRadius, level.Enemies[0].Movement.collisionRadius);
                bool blocked = DeskBlocksDoor(radius);
                if (blocked != deskSealed)
                {
                    deskSealed = blocked;
                    UpdateIndicators();
                }
            }
            TickPillar(dt, player, level);
            bool bothSealed = deskSealed && pillarSealed;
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
            if (deskSealed && pillarSealed && Inside(playerPosition))
                return "Trapped! Bank a shot into the desk to reopen a gap.";
            if (employeeTrappedInside)
                return "Employee trapped inside. Reopen a gap and lure them out.";
            if (deskSealed && pillarSealed) return "Both openings blocked. Defeat the remaining employee.";
            if (deskSealed) return "Fill the meter, press Space, then land a triple shot on the wooden barrier.";
            if (pillarSealed) return "Bank a shot into the desk to block the other opening.";
            if (discovered) return "Bank shots move the desk. Land a triple shot on the wooden barrier.";
            return "Use the CEO mouth to defeat the employee.";
        }
    }
}
