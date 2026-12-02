using System.Collections.Generic;
using UnityEngine;

namespace OrbCombat
{
    public sealed class RotatingTable : MonoBehaviour
    {
        public BoxCollider tableCollider;
        [Min(1f)] public float rotationStep = 30f;
        [Min(0.1f)] public float sweepSpeed = 18f;
        [Min(0.1f)] public float rotationSpeed = 150f;
        [Header("Meeting entrance puzzle")]
        [SerializeField] private bool entrancePuzzle;
        [SerializeField, Range(0.15f, 0.95f)] private float endZoneStart = 0.28f;
        private const int AllThreeShots = 7;
        private const float WobbleAngle = 2f;
        private const float ImpactPause = 0.08f;

        private Quaternion initialRotation;
        private float angleFromStart;
        private float openDirection;
        private float startOpeningAt;
        private float restingAngle;
        private float wobbleTarget;
        private float wobbleUntil;
        private float hintUntil;
        private string impactHint;
        private int trackedBurst;
        private int leftHits, rightHits, countedShots;
        public bool IsOpen { get; private set; }
        public bool HasLethalSweep => entrancePuzzle;
        private float turnRemaining;
        public BoxCollider TableCollider => tableCollider;

        private AudioClip impactClip;
        private AudioSource impactAudio;

        private void Awake()
        {
            if (!tableCollider) tableCollider = GetComponent<BoxCollider>();
            initialRotation = transform.rotation;
            impactClip = Resources.Load<AudioClip>("OrbCombatPuzzleImpactLoud");
            if (impactClip)
            {
                impactAudio = gameObject.AddComponent<AudioSource>();
                impactAudio.playOnAwake = false;
                impactAudio.spatialBlend = 0f;
            }
        }

        public void ResetState()
        {
            transform.rotation = initialRotation;
            turnRemaining = angleFromStart = openDirection = wobbleTarget = wobbleUntil = hintUntil = 0f;
            trackedBurst = leftHits = rightHits = countedShots = 0;
            startOpeningAt = restingAngle = 0f;
            IsOpen = false;
        }

        public void OnOrbHit(RaycastHit surface, OrbController orb)
        {
            if (impactAudio) impactAudio.PlayOneShot(impactClip);
            float torque = Vector3.Cross(surface.point - transform.position, orb.Direction).y;
            if (!entrancePuzzle)
            {
                if (!orb.Heavy) return;
                if (Mathf.Abs(torque) > 0.05f)
                    turnRemaining = Mathf.Sign(torque) * rotationStep;
                orb.Heavy = false;
                return;
            }

            if (openDirection != 0f) return;
            float localX = transform.InverseTransformPoint(surface.point).x - tableCollider.center.x;
            if (Mathf.Abs(localX) < tableCollider.size.x * 0.5f * endZoneStart ||
                Mathf.Abs(torque) < 0.05f)
            {
                impactHint = "Aim a little left or right of the center pivot.";
                hintUntil = Time.time + 1.6f;
                return;
            }

            int hitEnd = localX < 0f ? -1 : 1;
            float direction = Mathf.Sign(torque);
            if (orb.BurstSequence != 0)
            {
                if (trackedBurst != orb.BurstSequence)
                {
                    trackedBurst = orb.BurstSequence;
                    leftHits = rightHits = countedShots = 0;
                }
                if ((countedShots & orb.BurstShotBit) != 0) return;
                countedShots |= orb.BurstShotBit;
                if (hitEnd < 0) leftHits |= orb.BurstShotBit;
                else rightHits |= orb.BurstShotBit;
                if (leftHits == AllThreeShots || rightHits == AllThreeShots)
                {
                    openDirection = direction;
                    leftHits = rightHits = countedShots = 0;
                    startOpeningAt = Time.time + ImpactPause;
                    Camera camera = orb.Player.aimCamera ? orb.Player.aimCamera : Camera.main;
                    if (camera && camera.TryGetComponent<TopDownCameraFollow>(out var follow))
                        follow.TriggerShake();
                    return;
                }
                impactHint = "Land all three shots on the same half of the table.";
            }
            else
                impactHint = "It moved, then sprang back. Try a Rage burst at one end.";

            hintUntil = Time.time + 2f;
            wobbleTarget = direction * WobbleAngle;
            wobbleUntil = Time.time + 0.14f;
        }

        public string PuzzleHint(OrbController orb)
        {
            if (openDirection != 0f) return "The table is turning. Step clear of the ends.";
            if (orb.RageArmed) return "Aim near either end and click to fire the Rage burst.";
            if (orb.RagePoints >= orb.RageCapacity) return "Press Space to prepare a Rage burst.";
            if (Time.time < hintUntil) return impactHint;
            return IsOpen
                ? "Lure enemies to either side of the table.\nBuild Rage and land all three shots near the same end."
                : "Bounce shots off walls and the table to build Rage.\nAim near either end of the table.";
        }

        public void Tick(float dt, LevelManager level, PlayerController player, OrbController orb)
        {
            if (!tableCollider) return;
            float speed = rotationSpeed;
            if (entrancePuzzle)
            {
                if (Time.time < startOpeningAt) return;
                float target = restingAngle + (openDirection != 0f ? openDirection * rotationStep
                    : Time.time < wobbleUntil ? wobbleTarget : 0f);
                turnRemaining = target - angleFromStart;
                if (openDirection == 0f) speed = 22f;
                else if (Mathf.Abs(turnRemaining) < 0.001f)
                {
                    // The encounter stays unlocked after the initial opening.
                    IsOpen = true;
                    restingAngle = angleFromStart = Mathf.Repeat(target, 360f);
                    openDirection = 0f;
                    wobbleUntil = 0f;
                }
            }
            if (Mathf.Abs(turnRemaining) < 0.001f) return;
            float degrees = Mathf.Min(Mathf.Abs(turnRemaining), speed * dt);
            float tip = tableCollider.bounds.extents.magnitude;
            int steps = Mathf.Max(1, Mathf.CeilToInt(degrees * Mathf.Deg2Rad * tip / 0.08f));
            float angle = Mathf.Sign(turnRemaining) * degrees / steps;

            // Build the exact actor set from the current level, not array indices.
            var actors = new List<Transform>();
            var radii = new List<float>();
            actors.Add(player.transform); radii.Add(player.collisionRadius);
            var enemyActors = new Dictionary<Transform, EnemyBase>();
            foreach (var enemy in level.Enemies)
            {
                if (!enemy || !enemy.IsAlive) continue;
                actors.Add(enemy.transform);
                radii.Add(enemy.Movement.collisionRadius);
                enemyActors.Add(enemy.transform, enemy);
            }
            var orbActors = new Dictionary<Transform, OrbController>();
            foreach (var flying in orb.FlyingOrbs())
            {
                actors.Add(flying.Visual);
                radii.Add(flying.Radius);
                orbActors.Add(flying.Visual, flying);
            }

            Vector3[] displacements = new Vector3[actors.Count];
            bool lethalSweep = entrancePuzzle && openDirection != 0f;
            var sweptEnemies = new List<EnemyBase>();
            for (int n = 0; n < steps; n++)
            {
                Quaternion previous = transform.rotation;
                transform.rotation = Quaternion.AngleAxis(angleFromStart + angle, Vector3.up) * initialRotation;
                Physics.SyncTransforms();
                bool clear = true;
                sweptEnemies.Clear();
                for (int j = 0; j < actors.Count; j++)
                {
                    displacements[j] = Vector3.zero;
                    enemyActors.TryGetValue(actors[j], out var enemy);
                    if (enemy && !enemy.IsAlive) continue;
                    if (orbActors.TryGetValue(actors[j], out var flyingOrb) && !flyingOrb.IsFlying) continue;
                    float radius = radii[j];
                    Vector3 center = CombatPhysics.At(actors[j].position, 0.55f);
                    Vector3 away = CombatPhysics.Flat(center - tableCollider.ClosestPoint(center));
                    if (lethalSweep && enemy)
                    {
                        if (away.sqrMagnitude <= radius * radius) sweptEnemies.Add(enemy);
                        continue;
                    }
                    if (away.magnitude >= radius + 0.002f) continue;
                    if (away.sqrMagnitude < 0.000001f) { clear = false; break; }
                    Vector3 offset = away.normalized * (radius + 0.004f - away.magnitude);
                    foreach (var solid in Physics.OverlapSphere(center + offset, radius,
                        level.Walls, QueryTriggerInteraction.Ignore))
                    {
                        if (solid != tableCollider) { clear = false; break; }
                    }
                    if (!clear) break;
                    displacements[j] = offset;
                }
                if (!clear)
                {
                    transform.rotation = previous;
                    Physics.SyncTransforms();
                    turnRemaining = 0f;
                    return;
                }
                foreach (var enemy in sweptEnemies)
                {
                    Vector3 radial = CombatPhysics.Flat(enemy.transform.position - transform.position);
                    Vector3 sweepDirection = Mathf.Sign(angle) * Vector3.Cross(Vector3.up, radial).normalized;
                    enemy.DieFromTable(sweepDirection);
                }

                angleFromStart += angle;
                turnRemaining -= angle;
                if (Mathf.Abs(turnRemaining) < 0.001f) turnRemaining = 0f;
                for (int j = 0; j < actors.Count; j++)
                {
                    Vector3 offset = displacements[j];
                    if (offset == Vector3.zero) continue;
                    actors[j].position += offset;
                    if (entrancePuzzle && openDirection == 0f) continue;
                    Vector3 kick = offset.normalized * sweepSpeed;
                    if (actors[j] == player.transform)
                        player.ApplyImpulse(kick);
                    else if (orbActors.TryGetValue(actors[j], out var flying))
                        flying.DeflectFromTable(offset.normalized);
                    else
                    {
                        if (enemyActors.TryGetValue(actors[j], out var enemy))
                            enemy.Movement.ApplyImpulse(kick);
                    }
                }
                Physics.SyncTransforms();
            }
        }
    }
}
