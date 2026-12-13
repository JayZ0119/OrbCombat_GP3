using System.Collections.Generic;
using UnityEngine;

namespace OrbCombat
{
    public sealed class CeoBoss : MonoBehaviour
    {
        public Transform head;
        [SerializeField] private AudioClip backgroundMusic;
        [SerializeField] private AudioClip impactSound;
        [SerializeField] private AudioClip shieldBreakVoice;
        private AudioSource combatAudio;
        public GameObject bodyPrefab;
        public MeshFilter roundTableMesh;
        public Collider originalTableCollider;
        public Mesh rotatingDeskMesh;
        public Material rotatingDeskMaterial;
        public bool Defeated => health <= 0;

        private const int MaxHealth = 42;
        private const int RoundTableHealth = 12;
        private const int DeskSweepDamage = 8;
        private const int MaxShield = 4;
        private const float RecoverTime = 4f;
        private const float IntroTime = 2.2f;
        private const float BodyRadius = 1.02f;
        private const float FolderRadius = .38f;
        private const float SlamRadius = 2.65f;
        private const float AttackRecoveryTime = 2.8f;
        private const float TrackingRecoveryTime = 7f;
        private const float ThrowRange = 12.5f;
        private const float ShieldHitFlashTime = .65f;
        private const float LaserWarningTime = 2.4f;
        private const float LaserSweepTime = 5.6f;
        private const float LaserRadius = .37f;
        private const float BurnFxDuration = .95f;
        private const float TrackingFolderSpeed = 14.8f;
        private static readonly Vector3 LaserDirection = new Vector3(1f, 0f, .10f).normalized;
        private static readonly Color Gold = new Color(1f, .76f, .25f);
        private static readonly Color Danger = new Color(1f, .32f, .20f);

        public sealed class Folder
        {
            public Transform Visual;
            public Vector3 Direction;
            public bool Returned;
            public bool Tracking;
            public float TrackTime;
            public float Life = 5f;
        }

        private struct DamagePopup
        {
            public int Amount;
            public Vector3 Position;
            public float Expires;
        }

        private enum Attack { None, Folder, Slam, Spread, Tracking }

        private GameManager game;
        private Transform model, rigHead, leftArm, rightArm, leftElbow, rightElbow, leftLeg, rightLeg;
        private Quaternion leftLegRest, rightLegRest;
        private Vector3 previousPlayer, playerVelocity;
        private float trackingCooldown, releasePose, shieldHitUntil;
        private int shieldLost;
        private float laserWarningLeft, laserSweepLeft, burnFxUntil;
        private bool laserUsed, laserHitPlayer;
        private LineRenderer shieldRing, warning, laser, laserCore, sweepArrow;
        private LineRenderer[] bossFlames, playerFlames;
        private Material shirt, gold, paper, trackingPaper, lines;
        private readonly List<Folder> folders = new List<Folder>();
        private readonly List<DamagePopup> popups = new List<DamagePopup>();
        private Vector3 home, tableCenter;
        private float tableRadius;
        private Mesh tableCollisionMesh;
        private Collider roundCover;
        private BoxCollider rotatingDesk;
        private PuzzleObjectCue rotatingCue;
        private int roundHealth, leftDeskHits, rightDeskHits;
        private float rotationRemaining, deskTurnDirection = 1f;
        private bool deskHitBoss, deskKickedPlayer;
        private int health = MaxHealth, shield, attackCount;
        private float intro, stunned, windup, nextAttack, walk;
        private Attack attack;
        private Vector3 attackDirection;
        private GUIStyle text;
        private readonly GUIContent label = new GUIContent();

        public void Bind(GameManager owner)
        {
            game = owner;
            combatAudio = gameObject.AddComponent<AudioSource>();
            combatAudio.playOnAwake = false;
            combatAudio.spatialBlend = 0f;
            if (backgroundMusic)
            {
                var music = gameObject.AddComponent<AudioSource>();
                music.playOnAwake = false;
                music.spatialBlend = 0f;
                music.loop = true;
                music.volume = .32f;
                music.clip = backgroundMusic;
                music.Play();
            }
            home = transform.position;
            SetupRoundTable();
            var lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            shirt = MakeMaterial(lit, new Color(.93f, .91f, .81f));
            gold = MakeMaterial(lit, Gold);
            paper = MakeMaterial(lit, new Color(.88f, .69f, .40f));
            trackingPaper = MakeMaterial(lit, new Color(1f, .15f, .22f));
            lines = MakeMaterial(Shader.Find("Sprites/Default"), Color.white);
            SetupRotatingDesk();

            model = new GameObject("CEO character").transform;
            model.SetParent(transform, false);
            GameObject costume = Instantiate(bodyPrefab, model);
            costume.name = "Rigged executive suit";
            costume.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            costume.transform.localScale = new Vector3(1.48f, 1.38f, 1.48f);
            foreach (Animator animator in costume.GetComponentsInChildren<Animator>(true))
                animator.enabled = false;
            foreach (Collider collider in costume.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
            Transform[] bones = costume.GetComponentsInChildren<Transform>(true);
            rigHead = FindBone(bones, "Head");
            rigHead.localScale = Vector3.zero;
            leftArm = FindBone(bones, "Shoulder_L");
            rightArm = FindBone(bones, "Shoulder_R");
            leftElbow = FindBone(bones, "Elbow_L");
            rightElbow = FindBone(bones, "Elbow_R");
            leftLeg = FindBone(bones, "UpperLeg_L");
            rightLeg = FindBone(bones, "UpperLeg_R");
            leftLegRest = leftLeg.localRotation;
            rightLegRest = rightLeg.localRotation;
            if (head) head.SetParent(model, true);
            shieldRing = MakeLine("Gold shield", .055f);
            warning = MakeLine("Attack preview", .07f);
            laser = MakeLine("Security laser", LaserRadius * 2f);
            laser.positionCount = 2;
            laserCore = MakeLine("Laser hot core", .18f);
            laserCore.positionCount = 2;
            sweepArrow = MakeLine("Upward sweep warning arrow", .18f);
            sweepArrow.positionCount = 5;
            bossFlames = MakeFlames("CEO laser charge");
            playerFlames = MakeFlames("Laser hit flames");
        }

        private void SetupRoundTable()
        {
            if (!roundTableMesh || !roundTableMesh.sharedMesh || !originalTableCollider) return;

            Transform table = roundTableMesh.transform;
            Bounds bounds = roundTableMesh.sharedMesh.bounds;
            tableCenter = table.TransformPoint(bounds.center);
            tableRadius = Mathf.Max(table.TransformVector(Vector3.right * bounds.extents.x).magnitude,
                table.TransformVector(Vector3.forward * bounds.extents.z).magnitude);
            float floor = table.TransformPoint(new Vector3(bounds.center.x, bounds.min.y, bounds.center.z)).y;
            float height = Mathf.Max(1.20f,
                table.TransformPoint(new Vector3(bounds.center.x, bounds.max.y, bounds.center.z)).y - floor);

            // Extrude the tabletop footprint down to the floor, including the open space under the mesh.
            const int sides = 64;
            var vertices = new Vector3[sides * 2];
            var triangles = new int[(sides * 4 - 4) * 3];
            int index = 0;
            for (int i = 0; i < sides; i++)
            {
                float angle = i * Mathf.PI * 2f / sides;
                Vector3 rim = new Vector3(Mathf.Cos(angle) * tableRadius, 0f, Mathf.Sin(angle) * tableRadius);
                vertices[i] = rim;
                vertices[i + sides] = rim + Vector3.up * height;
                int next = (i + 1) % sides;
                triangles[index++] = i;
                triangles[index++] = i + sides;
                triangles[index++] = next;
                triangles[index++] = next;
                triangles[index++] = i + sides;
                triangles[index++] = next + sides;
            }
            for (int i = 1; i < sides - 1; i++)
            {
                triangles[index++] = 0;
                triangles[index++] = i;
                triangles[index++] = i + 1;
                triangles[index++] = sides;
                triangles[index++] = sides + i + 1;
                triangles[index++] = sides + i;
            }

            tableCollisionMesh = new Mesh { name = "Round table solid footprint" };
            tableCollisionMesh.vertices = vertices;
            tableCollisionMesh.triangles = triangles;
            tableCollisionMesh.RecalculateBounds();
            GameObject cover = new GameObject("Round table solid footprint");
            cover.layer = originalTableCollider.gameObject.layer;
            cover.transform.position = CombatPhysics.At(tableCenter, floor);
            cover.transform.SetParent(transform.parent, true);
            var collider = cover.AddComponent<MeshCollider>();
            collider.convex = true;
            collider.sharedMesh = tableCollisionMesh;
            originalTableCollider.enabled = false;
            roundCover = collider;

            Transform[] points = game.level.routePoints;
            if (points.Length > 0)
            {
                float angle = Mathf.PI / points.Length;
                float waypointRadius = (tableRadius + BodyRadius + .18f) / Mathf.Cos(angle);
                foreach (Transform point in points)
                {
                    Vector3 spoke = CombatPhysics.Flat(point.position - tableCenter);
                    point.position = CombatPhysics.At(tableCenter, point.position.y) + spoke.normalized * waypointRadius;
                }
            }
            Physics.SyncTransforms();
        }

        private void SetupRotatingDesk()
        {
            var host = new GameObject("CEO rotating desk");
            host.layer = originalTableCollider ? originalTableCollider.gameObject.layer : 2;
            host.transform.position = new Vector3(5.58f, .55f, -1.25f);
            rotatingDesk = host.AddComponent<BoxCollider>();
            rotatingDesk.size = new Vector3(6.0f, 1.1f, 1.05f);
            PuzzleObjectCue.FitDesk(rotatingDesk, rotatingDeskMesh, rotatingDeskMaterial);
            rotatingCue = PuzzleObjectCue.Attach(rotatingDesk);

            // Keep alternate routes available on both ends as the desk turns.
            var routePoints = new List<Transform>(game.level.routePoints);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI * .25f;
                var marker = new GameObject("Rotating desk route point").transform;
                marker.SetParent(host.transform.parent, true);
                marker.position = host.transform.position +
                    new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 4.5f;
                routePoints.Add(marker);
            }
            game.level.routePoints = routePoints.ToArray();
        }

        public void HitTable(RaycastHit impact, OrbController orb)
        {
            if (impact.collider == roundCover)
            {
                DamageCover(1);
                return;
            }
            if (impact.collider != rotatingDesk || rotationRemaining > 0f ||
                orb.BurstSequence == 0 || orb.Banked || orb.ChargedCeoDesk) return;

            float end = rotatingDesk.transform.InverseTransformPoint(impact.point).x - rotatingDesk.center.x;
            float endStart = rotatingDesk.size.x * .5f * .28f;
            float torque = Vector3.Cross(impact.point - rotatingDesk.transform.position, orb.Direction).y;
            if (Mathf.Abs(end) < endStart || Mathf.Abs(torque) < .05f) return;

            orb.ChargedCeoDesk = true;
            if (end < 0f) leftDeskHits++;
            else rightDeskHits++;
            int progress = Mathf.Max(leftDeskHits, rightDeskHits);
            rotatingCue.Set(progress);
            if (progress < 3) return;
            leftDeskHits = rightDeskHits = 0;
            deskTurnDirection = Mathf.Sign(torque);
            rotationRemaining = 90f;
            deskHitBoss = deskKickedPlayer = false;
            rotatingCue.Set(3, true);
        }

        private void DamageCover(int damage)
        {
            if (!roundCover || roundHealth <= 0) return;
            roundHealth = Mathf.Max(0, roundHealth - damage);
            if (roundHealth > 0) return;
            roundTableMesh.gameObject.SetActive(false);
            roundCover.gameObject.SetActive(false);
            Physics.SyncTransforms();
        }

        private void TickRotatingDesk(float dt)
        {
            if (rotationRemaining <= 0f) return;
            float degrees = Mathf.Min(rotationRemaining, 300f * dt);
            float tipRadius = rotatingDesk.size.x * .5f;
            int steps = Mathf.Max(1, Mathf.CeilToInt(degrees * Mathf.Deg2Rad * tipRadius / .08f));
            float step = deskTurnDirection * degrees / steps;
            Transform table = rotatingDesk.transform;
            for (int i = 0; i < steps; i++)
            {
                table.Rotate(0f, step, 0f, Space.World);
                Physics.SyncTransforms();
                PushPlayerFromDesk(table);

                Vector3 bossCenter = CombatPhysics.At(transform.position, table.position.y);
                if (deskHitBoss || (rotatingDesk.ClosestPoint(bossCenter) - bossCenter).sqrMagnitude >
                    BodyRadius * BodyRadius)
                    continue;
                deskHitBoss = true;
                bool brokeShield = shield > 0;
                if (brokeShield) Hit(shield);
                Hit(DeskSweepDamage, playImpact: !brokeShield);
            }
            rotationRemaining -= degrees;
            if (rotationRemaining <= 0f) rotatingCue.Set(0);
        }

        private void PushPlayerFromDesk(Transform table)
        {
            PlayerController player = game.player;
            Vector3 center = CombatPhysics.At(player.transform.position, table.position.y);
            Vector3 away = CombatPhysics.Flat(center - rotatingDesk.ClosestPoint(center));
            float distance = away.magnitude;
            if (distance >= player.collisionRadius) return;

            Vector3 normal;
            float clearance = player.collisionRadius - distance + .015f;
            if (distance > .001f) normal = away / distance;
            else
            {
                Vector3 local = table.InverseTransformPoint(center);
                float halfDepth = rotatingDesk.size.z * .5f;
                float side = Mathf.Abs(local.z) > .001f ? Mathf.Sign(local.z) : -deskTurnDirection * Mathf.Sign(local.x);
                normal = table.forward * (side == 0f ? 1f : side);
                clearance += Mathf.Max(0f, halfDepth - Mathf.Abs(local.z));
            }

            // Move against the room collision, with the sweeping desk itself temporarily excluded.
            rotatingDesk.enabled = false;
            CombatPhysics.Move(player.transform, normal * clearance, player.collisionRadius, game.level.Walls);
            rotatingDesk.enabled = true;
            Physics.SyncTransforms();
            if (deskKickedPlayer) return;
            deskKickedPlayer = true;
            player.ApplyImpulse(normal * 2.6f);
        }

        public void ResetFight()
        {
            if (!model) return;
            health = MaxHealth;
            shield = MaxShield;
            roundHealth = RoundTableHealth;
            leftDeskHits = rightDeskHits = 0;
            rotationRemaining = 0f;
            if (roundCover)
            {
                roundTableMesh.gameObject.SetActive(true);
                roundCover.gameObject.SetActive(true);
            }
            if (rotatingDesk)
            {
                rotatingDesk.gameObject.SetActive(true);
                rotatingDesk.transform.rotation = Quaternion.identity;
                rotatingCue.Set(0);
            }
            shieldHitUntil = 0f;
            shieldLost = 0;
            intro = IntroTime;
            stunned = walk = trackingCooldown = releasePose = 0f;
            previousPlayer = game.player.transform.position;
            playerVelocity = Vector3.zero;
            attackCount = 0;
            laserUsed = laserHitPlayer = false;
            burnFxUntil = 0f;
            StopLaser();
            nextAttack = .75f;
            CancelAttack();
            ClearFolders();
            popups.Clear();
            transform.SetPositionAndRotation(home, Quaternion.identity);
            model.localRotation = Quaternion.identity;
            model.gameObject.SetActive(false);
            shieldRing.enabled = false;
        }

        public void Tick(float dt)
        {
            if (Defeated || game.playerHealth.IsDead)
            {
                StopLaser();
                return;
            }
            Vector3 playerPosition = game.player.transform.position;
            playerVelocity = Vector3.Lerp(playerVelocity, CombatPhysics.Flat(playerPosition - previousPlayer) / dt, .34f);
            previousPlayer = playerPosition;
            trackingCooldown = Mathf.Max(0f, trackingCooldown - dt);
            releasePose = Mathf.Max(0f, releasePose - dt);
            if (intro > 0f)
            {
                intro = Mathf.Max(0f, intro - dt);
                model.gameObject.SetActive(intro <= 0f);
                if (intro > 0f) return;
            }

            TickRotatingDesk(dt);
            if (Defeated) return;
            TickFolders(dt);
            if (Defeated) return;
            if (laser.enabled)
            {
                TickLaser(dt);
                if (game.playerHealth.IsDead) return;
            }
            if (stunned > 0f)
            {
                stunned = Mathf.Max(0f, stunned - dt);
                Pose(dt);
                if (stunned > 0f) return;
                shield = MaxShield;
                nextAttack = 1.35f;
            }

            Ring(shieldRing, transform.position, BodyRadius + .25f, Gold, .35f);
            if (!laserUsed && health * 2 < MaxHealth)
                BeginLaser();
            if (laser.enabled)
            {
                Pose(dt);
                return;
            }
            Vector3 toPlayer = CombatPhysics.Flat(playerPosition - transform.position);
            bool clearShot = CanAttackPlayer(toPlayer, attack == Attack.Slam ? SlamRadius : ThrowRange);
            if (attack != Attack.None && !clearShot)
            {
                CancelAttack();
                nextAttack = Mathf.Max(nextAttack, .45f);
            }
            if (attack != Attack.None)
            {
                windup -= dt;
                if (attack == Attack.Tracking)
                {
                    warning.SetPosition(0, CombatPhysics.At(transform.position, .12f));
                    warning.SetPosition(1, CombatPhysics.At(playerPosition, .12f));
                }
                if (windup <= 0f) ExecuteAttack();
                Pose(dt);
                return;
            }

            clearShot = CanAttackPlayer(toPlayer, ThrowRange);
            if (toPlayer.sqrMagnitude > .01f)
                transform.rotation = Quaternion.LookRotation(-toPlayer);
            if (!clearShot || (attackCount > 0 && toPlayer.sqrMagnitude > 3.5f * 3.5f))
            {
                Vector3 goal = EnemyChase.SafeWaypoint(transform.position, playerPosition, game.level, BodyRadius, 0f);
                Vector3 step = Vector3.ClampMagnitude(CombatPhysics.Flat(goal - transform.position), 2.1f * dt);
                Vector3 previous = transform.position;
                CombatPhysics.Move(transform, step, BodyRadius, game.level.Walls);
                walk += (transform.position - previous).magnitude * 5f;
                toPlayer = CombatPhysics.Flat(playerPosition - transform.position);
                clearShot = CanAttackPlayer(toPlayer, ThrowRange);
            }

            nextAttack -= dt;
            bool punishReload = game.orb.IsReloading && trackingCooldown <= 0f && attackCount > 0;
            if (nextAttack <= 0f && clearShot)
            {
                Attack next = attackCount == 0 ? Attack.Folder :
                    punishReload ? Attack.Tracking :
                    toPlayer.sqrMagnitude <= SlamRadius * SlamRadius ? Attack.Slam :
                    health <= MaxHealth / 3 && attackCount % 2 == 0 ? Attack.Spread : Attack.Folder;
                BeginAttack(next, toPlayer);
            }
            Pose(dt);
        }

        private bool CanAttackPlayer(Vector3 direction, float range)
        {
            float distance = direction.magnitude;
            return distance <= range && !CombatPhysics.Wall(
                transform.position, direction, distance, .18f, game.level.Walls, out _);
        }

        private void BeginAttack(Attack next, Vector3 direction)
        {
            attack = next;
            Vector3 predicted = next == Attack.Folder || next == Attack.Spread
                ? direction + Vector3.ClampMagnitude(playerVelocity, 8f) * Mathf.Clamp(direction.magnitude / 10.8f, .12f, .48f)
                : direction;
            if (CombatPhysics.Wall(transform.position, predicted, predicted.magnitude, .18f, game.level.Walls, out _))
                predicted = direction;
            attackDirection = predicted.sqrMagnitude > .01f ? predicted.normalized : Vector3.back;
            windup = next == Attack.Slam ? .9f : next == Attack.Tracking ? .62f : .7f;
            if (next == Attack.Tracking) trackingCooldown = TrackingRecoveryTime;
            if (next == Attack.Slam)
                Ring(warning, transform.position, SlamRadius, Danger, .085f);
            else
            {
                warning.enabled = true;
                warning.loop = false;
                warning.positionCount = next == Attack.Spread ? 5 : 2;
                warning.startColor = warning.endColor = next == Attack.Tracking ? Danger : Color.white;
                Vector3 origin = CombatPhysics.At(transform.position, .09f);
                if (next == Attack.Spread)
                {
                    warning.SetPosition(0, origin + Quaternion.Euler(0, -24, 0) * attackDirection * 6f);
                    warning.SetPosition(1, origin);
                    warning.SetPosition(2, origin + attackDirection * 7f);
                    warning.SetPosition(3, origin);
                    warning.SetPosition(4, origin + Quaternion.Euler(0, 24, 0) * attackDirection * 6f);
                }
                else
                {
                    warning.SetPosition(0, origin);
                    warning.SetPosition(1, origin + attackDirection * 7f);
                }
            }
        }

        private void ExecuteAttack()
        {
            if (attack == Attack.Slam)
            {
                Vector3 delta = CombatPhysics.Flat(game.player.transform.position - transform.position);
                if (delta.sqrMagnitude <= SlamRadius * SlamRadius &&
                    !CombatPhysics.Wall(transform.position, delta, delta.magnitude, .12f, game.level.Walls, out _))
                    game.playerHealth.TryDamage();
                SlamTable(roundCover);
            }
            else
            {
                bool tracking = attack == Attack.Tracking;
                Vector3 direction = tracking ? CombatPhysics.Flat(game.player.transform.position - transform.position).normalized : attackDirection;
                SpawnFolder(direction, true, tracking);
                if (attack == Attack.Spread)
                {
                    SpawnFolder(Quaternion.Euler(0, -24, 0) * attackDirection, false);
                    SpawnFolder(Quaternion.Euler(0, 24, 0) * attackDirection, false);
                }
            }
            attackCount++;
            nextAttack = AttackRecoveryTime;
            releasePose = .25f;
            CancelAttack();
        }

        private void SlamTable(Collider table)
        {
            if (!table || !table.gameObject.activeInHierarchy) return;
            Vector3 center = CombatPhysics.At(transform.position, .55f);
            if (CombatPhysics.Flat(table.ClosestPoint(center) - center).sqrMagnitude <= SlamRadius * SlamRadius)
                DamageCover(1);
        }

        private void CancelAttack()
        {
            attack = Attack.None;
            if (warning) warning.enabled = false;
        }

        private void SpawnFolder(Vector3 direction, bool central, bool tracking = false)
        {
            const float spawnOffset = 1.18f;
            if (CombatPhysics.Wall(transform.position, direction, spawnOffset, .16f, game.level.Walls, out _))
                return;

            Transform item = Shape(null, "CEO file folder", PrimitiveType.Cube,
                CombatPhysics.At(transform.position + direction * spawnOffset, .69f),
                new Vector3(.68f, .11f, .49f), tracking ? trackingPaper : central ? gold : paper);
            Shape(item, "Stack of documents", PrimitiveType.Cube, new Vector3(0f, .53f, 0f),
                new Vector3(.82f, .37f, .76f), shirt);
            Color pathColor = tracking ? Danger : Color.white;
            var trail = item.gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = lines;
            trail.time = .19f;
            trail.startWidth = .19f;
            trail.endWidth = .025f;
            trail.startColor = pathColor;
            pathColor.a = 0f;
            trail.endColor = pathColor;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            folders.Add(new Folder
            {
                Visual = item, Direction = direction, Tracking = tracking,
                TrackTime = .95f, Life = tracking ? 1.75f : 3f
            });
        }

        private void TickFolders(float dt)
        {
            for (int i = folders.Count - 1; i >= 0; i--)
            {
                Folder folder = folders[i];
                Vector3 p = folder.Visual.position;
                Vector3 target = folder.Returned ? transform.position : game.player.transform.position;
                if (folder.Returned) folder.Direction = CombatPhysics.Flat(target - p).normalized;
                if (!folder.Returned && folder.Tracking && folder.TrackTime > 0f)
                {
                    Vector3 steer = CombatPhysics.Flat(target - p).normalized;
                    folder.Direction = Vector3.RotateTowards(folder.Direction, steer, 2.65f * dt, 0f);
                    folder.TrackTime -= dt;
                }
                float distance = (folder.Returned ? 18f : folder.Tracking ? TrackingFolderSpeed : 11.4f) * dt;
                float hit = CombatPhysics.CircleEntry(p, target, folder.Direction,
                    folder.Returned ? BodyRadius : game.player.collisionRadius + .20f, true);
                bool wall = CombatPhysics.Wall(p, folder.Direction, distance, .16f, game.level.Walls, out var obstruction);
                folder.Life -= dt;
                if (hit <= distance && (!wall || hit <= obstruction.distance))
                {
                    Destroy(folder.Visual.gameObject);
                    folders.RemoveAt(i);
                    if (folder.Returned) Hit(shield > 0 && !folder.Tracking ? 1 : 2);
                    else game.playerHealth.TryDamage();
                    // Defeat and shield breaks clear the projectiles.
                    if (Defeated || stunned >= RecoverTime) return;
                }
                else if (wall || folder.Life <= 0f)
                {
                    if (wall && !folder.Returned && obstruction.collider == roundCover) DamageCover(1);
                    Destroy(folder.Visual.gameObject);
                    folders.RemoveAt(i);
                }
                else
                {
                    folder.Visual.position += folder.Direction * distance;
                    folder.Visual.Rotate(0f, dt * (folder.Returned ? 660f : 340f), 0f);
                }
            }
        }

        public float FindImpact(Vector3 origin, Vector3 direction, float limit, out bool body, out Folder folder)
        {
            body = false;
            folder = null;
            if (intro > 0f || Defeated) return limit;
            float distance = CombatPhysics.CircleEntry(origin, transform.position, direction, BodyRadius, false);
            if (distance < limit)
            {
                limit = distance;
                body = true;
            }
            foreach (Folder item in folders)
            {
                if (item.Returned) continue;
                distance = CombatPhysics.CircleEntry(origin, item.Visual.position, direction, FolderRadius, false);
                if (distance >= limit) continue;
                limit = distance;
                body = false;
                folder = item;
            }
            return limit;
        }

        public void ReturnFolder(Folder folder)
        {
            folder.Returned = true;
            folder.Life = 2f;
            folder.Visual.GetComponent<Renderer>().sharedMaterial = gold;
            if (folder.Visual.TryGetComponent<TrailRenderer>(out var trail))
            {
                trail.startColor = Gold;
                trail.endColor = new Color(1f, .76f, .25f, 0f);
            }
        }

        public bool HitByCup(OrbController orb)
        {
            if (shield > 0 && !orb.Banked)
            {
                orb.EndFlight(orb.BurstSequence == 0 && !orb.IsReturning);
                return false;
            }
            if (shield > 0) Hit(1);
            else if (orb.BurstSequence == 0) Hit(orb.Banked ? 2 : 1);
            else Hit(orb.BurstShotBit switch { 1 => 2, 2 => 4, 4 => 6, _ => 2 });
            return true;
        }

        private void Hit(int amount, bool playImpact = true)
        {
            if (playImpact && impactSound && combatAudio) combatAudio.PlayOneShot(impactSound, .70f);
            if (shield > 0)
            {
                shieldLost = Mathf.Min(shield, amount);
                shield -= shieldLost;
                shieldHitUntil = Time.time + ShieldHitFlashTime;
                if (shield > 0) return;
                if (shieldBreakVoice && combatAudio) combatAudio.PlayOneShot(shieldBreakVoice, .78f);
                stunned = RecoverTime;
                shieldRing.enabled = false;
                CancelAttack();
                ClearFolders();
                game.orb.PrepareBossBurst();
                return;
            }
            health = Mathf.Max(0, health - amount);
            popups.Add(new DamagePopup { Amount = amount, Position = transform.position, Expires = Time.time + .85f });
            if (!Defeated) return;
            StopLaser();
            CancelAttack();
            ClearFolders();
            model.gameObject.SetActive(false);
        }

        private void BeginLaser()
        {
            laserUsed = true;
            laserHitPlayer = false;
            laserWarningLeft = LaserWarningTime;
            laserSweepLeft = LaserSweepTime;
            nextAttack = 1.35f;
            CancelAttack();
            ClearFolders();
            laser.enabled = true;
            // Draw the emitter's starting line immediately. Damage begins after the warning.
            TickLaser(0f);
        }

        private void TickLaser(float dt)
        {
            bool telegraph = laserWarningLeft > 0f;
            if (telegraph) laserWarningLeft = Mathf.Max(0f, laserWarningLeft - dt);
            else laserSweepLeft = Mathf.Max(0f, laserSweepLeft - dt);

            float progress = 1f - laserSweepLeft / LaserSweepTime;
            // The emitter rises along the west wall. The eastbound beam slopes north,
            // so the sweep crosses the room from the lower-left to the upper-right.
            Vector3 origin = new Vector3(-10.68f, .55f, Mathf.Lerp(-7.16f, 7.18f, progress));
            float width = telegraph ? .20f : LaserRadius * 2f;
            laser.startWidth = laser.endWidth = width;
            laser.startColor = laser.endColor = telegraph ? Gold : new Color(1f, .10f, .22f);
            // The security beam passes through furniture. Only the round tabletop footprint clips it.
            const float eastEdge = 11.06f;
            const float northEdge = 7.49f;
            float arenaReach = Mathf.Min((eastEdge - origin.x) / LaserDirection.x,
                (northEdge - origin.z) / LaserDirection.z);
            float tableEntry = roundHealth > 0 && tableRadius > 0f
                ? CombatPhysics.CircleEntry(origin, tableCenter, LaserDirection, tableRadius, false)
                : float.PositiveInfinity;
            float reach = Mathf.Min(arenaReach, tableEntry);
            laser.SetPosition(0, origin);
            Vector3 end = origin + LaserDirection * reach;
            laser.SetPosition(1, end);
            laserCore.enabled = !telegraph;
            laserCore.startColor = laserCore.endColor = new Color(1f, .83f, .55f);
            laserCore.SetPosition(0, origin + Vector3.up * .025f);
            laserCore.SetPosition(1, end + Vector3.up * .025f);

            sweepArrow.enabled = telegraph;
            if (telegraph)
            {
                float pulse = .70f + .30f * Mathf.Sin(Time.time * 12f);
                sweepArrow.startColor = sweepArrow.endColor = Color.Lerp(Danger, Gold, pulse);
                Vector3 start = new Vector3(-9.15f, .11f, -6.60f);
                Vector3 tip = start + Vector3.forward * 2.75f;
                sweepArrow.SetPosition(0, start);
                sweepArrow.SetPosition(1, tip);
                sweepArrow.SetPosition(2, tip + new Vector3(-.48f, 0f, -.63f));
                sweepArrow.SetPosition(3, tip);
                sweepArrow.SetPosition(4, tip + new Vector3(.48f, 0f, -.63f));
            }

            if (!telegraph && !laserHitPlayer)
            {
                Vector3 offset = CombatPhysics.Flat(game.player.transform.position - origin);
                float along = Vector3.Dot(offset, LaserDirection);
                float overlap = game.player.collisionRadius + LaserRadius;
                if (along >= 0f && along <= reach &&
                    (offset - LaserDirection * along).sqrMagnitude < overlap * overlap)
                {
                    laserHitPlayer = game.playerHealth.TakeLaserDamage(3);
                    if (laserHitPlayer) burnFxUntil = Time.time + BurnFxDuration;
                }
            }
            if (laserSweepLeft <= 0f) StopLaser();
        }

        private void StopLaser()
        {
            laserWarningLeft = laserSweepLeft = 0f;
            if (laser) laser.enabled = false;
            if (laserCore) laserCore.enabled = false;
            if (sweepArrow) sweepArrow.enabled = false;
        }

        private void Pose(float dt)
        {
            Quaternion target = stunned > 0f ? Quaternion.Euler(-61f, 0f, 0f) : Quaternion.identity;
            model.localRotation = Quaternion.RotateTowards(model.localRotation, target, dt * 410f);
            float stride = Mathf.Sin(walk) * (attack == Attack.None && stunned <= 0f ? 27f : 0f);
            leftLeg.localRotation = leftLegRest * Quaternion.AngleAxis(stride, Vector3.forward);
            rightLeg.localRotation = rightLegRest * Quaternion.AngleAxis(-stride, Vector3.forward);

            bool slam = attack == Attack.Slam;
            bool aiming = attack != Attack.None;
            Vector3 left = slam ? new Vector3(-.30f, .8f, -.35f) : new Vector3(-.17f, -.85f, stride * .011f);
            Vector3 right = aiming ? new Vector3(.45f, .5f, .43f) : releasePose > 0f
                ? new Vector3(.13f, -.12f, -.97f) : new Vector3(.17f, -.85f, -stride * .011f);
            TurnUpperArm(leftArm, leftElbow, left, dt);
            TurnUpperArm(rightArm, rightElbow, right, dt);

            if (head)
            {
                head.position = rigHead.position + model.up * .15f;
                Camera camera = game.player.aimCamera ? game.player.aimCamera : Camera.main;
                if (camera) head.rotation = camera.transform.rotation;
            }
        }

        private static Transform FindBone(Transform[] bones, string boneName) =>
            System.Array.Find(bones, bone => bone.name == boneName);

        private void TurnUpperArm(Transform shoulder, Transform elbow, Vector3 aim, float dt)
        {
            Vector3 boneDirection = elbow.position - shoulder.position;
            Quaternion goal = Quaternion.FromToRotation(boneDirection, model.TransformDirection(aim)) * shoulder.rotation;
            shoulder.rotation = Quaternion.RotateTowards(shoulder.rotation, goal, 700f * dt);
        }

        private static Material MakeMaterial(Shader shader, Color color)
        {
            var material = new Material(shader);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            return material;
        }

        private static Transform Shape(Transform parent, string objectName, PrimitiveType type,
            Vector3 position, Vector3 scale, Material material)
        {
            GameObject shape = GameObject.CreatePrimitive(type);
            shape.name = objectName;
            // The encounter uses swept circles for damage; decorative meshes are not walls.
            Collider collider = shape.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            Transform result = shape.transform;
            result.SetParent(parent, false);
            result.localPosition = position;
            result.localScale = scale;
            shape.GetComponent<Renderer>().sharedMaterial = material;
            return result;
        }

        private LineRenderer MakeLine(string objectName, float width)
        {
            GameObject host = new GameObject(objectName);
            host.transform.SetParent(transform, false);
            var line = host.AddComponent<LineRenderer>();
            line.sharedMaterial = lines;
            line.startWidth = line.endWidth = width;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.enabled = false;
            return line;
        }

        private static void Ring(LineRenderer line, Vector3 center, float radius, Color color, float height)
        {
            line.enabled = true;
            line.loop = true;
            line.startColor = line.endColor = color;
            line.positionCount = 48;
            for (int i = 0; i < line.positionCount; i++)
            {
                float angle = i * Mathf.PI * 2f / line.positionCount;
                line.SetPosition(i, CombatPhysics.At(center, height) +
                    new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * radius);
            }
        }

        private void ClearFolders()
        {
            foreach (Folder folder in folders)
                if (folder.Visual) Destroy(folder.Visual.gameObject);
            folders.Clear();
        }

        private LineRenderer[] MakeFlames(string objectName)
        {
            var flames = new LineRenderer[10];
            for (int i = 0; i < flames.Length; i++)
            {
                LineRenderer flame = MakeLine(objectName, .22f);
                flame.positionCount = 4;
                flame.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, .06f);
                flames[i] = flame;
            }
            return flames;
        }

        private static void DrawFlames(LineRenderer[] flames, Vector3 center, float radius, float strength)
        {
            if (flames == null) return;
            for (int i = 0; i < flames.Length; i++)
            {
                LineRenderer flame = flames[i];
                flame.enabled = strength > .01f;
                if (!flame.enabled) continue;

                float phase = Time.time * 2.65f + i * .618f;
                float wave = Mathf.Sin(phase * 8f);
                float angle = Time.time * 1.7f + i * Mathf.PI * 2f / flames.Length;
                Vector3 radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 tangent = new Vector3(-radial.z, 0f, radial.x);
                Vector3 foot = CombatPhysics.At(center, .13f) + radial * radius;
                float height = (.60f + wave * .21f) * strength;
                flame.startColor = new Color(1f, .70f, .17f, strength);
                flame.endColor = new Color(1f, .15f, .02f, 0f);
                flame.SetPosition(0, foot);
                flame.SetPosition(1, foot - radial * .07f + Vector3.up * height * .30f);
                flame.SetPosition(2, foot + tangent * wave * .11f + Vector3.up * height * .66f);
                flame.SetPosition(3, foot - radial * .19f + tangent * wave * .17f + Vector3.up * height);
            }
        }

        private void LateUpdate()
        {
            if (!game) return;
            if (Defeated && rotationRemaining > 0f) TickRotatingDesk(Time.deltaTime);
            if (laser.enabled && game.playerHealth.IsDead) StopLaser();
            DrawFlames(bossFlames, transform.position, 1.18f, laser.enabled ? 1f : 0f);
            float burn = Mathf.Clamp01((burnFxUntil - Time.time) / BurnFxDuration);
            DrawFlames(playerFlames, game.player.transform.position, .66f, Mathf.Sqrt(burn));
        }

        private void OnDestroy()
        {
            ClearFolders();
            if (roundCover) Destroy(roundCover.gameObject);
            if (rotatingDesk) Destroy(rotatingDesk.gameObject);
            if (tableCollisionMesh) Destroy(tableCollisionMesh);
            foreach (Material material in new[] { shirt, gold, paper, trackingPaper, lines })
                if (material) Destroy(material);
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || !game || game.playerHealth.IsDead || Defeated) return;
            text ??= new GUIStyle { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            float scale = Mathf.Clamp(Screen.height / 900f, .75f, 1.7f);
            float width = Mathf.Min(540f * scale, Screen.width - 24f);
            float left = (Screen.width - width) * .5f;
            Color previous = GUI.color;
            GUI.color = Color.white;
            if (intro > 0f)
            {
                var banner = new Rect(left, Screen.height * .28f, width, 70f * scale);
                Fill(banner, new Color(.16f, .055f, .04f));
                DrawText(banner, "DANGER APPROACHING", 34f * scale, Gold);
            }
            else
            {
                bool shielded = shield > 0;
                var plate = new Rect(left, 18f * scale, width, 112f * scale);
                Fill(plate, new Color(.09f, .065f, .083f, .94f));
                DrawText(new Rect(left, plate.y, width, 30f * scale), "THE CEO", 23f * scale, Color.white);

                var life = new Rect(left + 12f, plate.y + 33f * scale, width - 24f, 22f * scale);
                Fill(life, new Color(.30f, .10f, .13f));
                Fill(new Rect(life.x, life.y, life.width * health / MaxHealth, life.height), new Color(.89f, .14f, .22f));
                DrawText(life, $"HP  {health} / {MaxHealth}", 14f * scale, Color.white);

                var guard = new Rect(life.x, plate.y + 61f * scale, life.width, 20f * scale);
                Fill(guard, new Color(.19f, .20f, .24f));
                float segment = guard.width / MaxShield;
                bool shieldFlash = Time.time < shieldHitUntil;
                for (int i = 0; i < MaxShield; i++)
                {
                    bool justLost = shieldFlash && i >= shield && i < shield + shieldLost;
                    Color fill = i < shield ? new Color(.64f, .68f, .73f) :
                        justLost ? Color.Lerp(new Color(.26f, .28f, .33f), Gold,
                            (shieldHitUntil - Time.time) / ShieldHitFlashTime) : new Color(.26f, .28f, .33f);
                    Fill(new Rect(guard.x + segment * i, guard.y, segment - 3f, guard.height), fill);
                }
                string shieldLabel = shieldFlash
                    ? $"SHIELD  {shield} / {MaxShield}    −{shieldLost}"
                    : $"SHIELD  {shield} / {MaxShield}";
                DrawText(guard, shieldLabel, 13f * scale, Color.white);

                string hint = laser.enabled && roundHealth <= 0 ? "LETHAL LASER · ROUND COVER LOST" : laser.enabled
                    ? (laserWarningLeft > 0f ? "LETHAL LASER · GET BEHIND THE ROUND TABLE"
                        : "LASER SWEEP · STAY BEHIND THE TABLE") :
                    attack == Attack.Tracking ? "LOCKED ON · BREAK LINE OF SIGHT" :
                    shielded ? "Rage shots on one desk end turn it · Save round cover for the laser" :
                    game.orb.RageArmed ? "LEFT CLICK · FIRE TRIPLE SHOT" :
                    game.orb.RagePoints >= game.orb.RageCapacity ? "SPACE · TRIPLE SHOT" :
                    "SHIELD BROKEN  " + stunned.ToString("0.0") + " s";
                DrawText(new Rect(left, plate.y + 84f * scale, width, 26f * scale), hint, 17f * scale,
                    laser.enabled || attack == Attack.Tracking ? Danger : shielded ? Color.white : Gold);
            }
            DrawCoverHealth(scale);
            popups.RemoveAll(popup => popup.Expires <= Time.time);
            Camera camera = game.player.aimCamera ? game.player.aimCamera : Camera.main;
            if (camera)
                foreach (DamagePopup popup in popups)
                {
                    float age = .85f - (popup.Expires - Time.time);
                    Vector3 point = camera.WorldToScreenPoint(CombatPhysics.At(popup.Position, 2.65f + age));
                    if (point.z <= 0f) continue;
                    var area = new Rect(point.x - 50f + (popup.Amount - 3) * 19f * scale,
                        Screen.height - point.y - 20f, 100f, 40f);
                    DrawText(area, popup.Amount.ToString(), (22f + popup.Amount * 2f) * scale, Gold);
                }
            GUI.color = previous;
        }

        private void DrawCoverHealth(float scale)
        {
            if (!roundCover || roundHealth <= 0) return;
            Camera camera = game.player.aimCamera ? game.player.aimCamera : Camera.main;
            if (!camera) return;
            Bounds bounds = roundCover.bounds;
            Vector3 anchor = camera.WorldToScreenPoint(bounds.center + Vector3.up * (bounds.extents.y + .22f));
            if (anchor.z <= 0f || anchor.x < 0f || anchor.x > Screen.width ||
                anchor.y < 0f || anchor.y > Screen.height) return;
            float width = 128f * scale;
            var meter = new Rect(anchor.x - width * .5f, Screen.height - anchor.y, width, 21f * scale);
            Fill(meter, new Color(.066f, .085f, .103f, .96f));
            var inner = new Rect(meter.x + 2f, meter.y + 2f,
                (meter.width - 4f) * roundHealth / RoundTableHealth, meter.height - 4f);
            Fill(inner, Color.Lerp(Danger, new Color(.21f, .54f, .86f), (float)roundHealth / RoundTableHealth));
            DrawText(meter, $"COVER  {roundHealth}/{RoundTableHealth}", 12f * scale, Color.white);
        }

        private static void Fill(Rect area, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        private void DrawText(Rect area, string value, float size, Color color)
        {
            text.fontSize = Mathf.RoundToInt(size);
            label.text = value;
            text.normal.textColor = new Color(.07f, .045f, .045f);
            text.Draw(new Rect(area.x + 1f, area.y + 2f, area.width, area.height), label, false, false, false, false);
            text.normal.textColor = color;
            text.Draw(area, label, false, false, false, false);
        }
    }
}
