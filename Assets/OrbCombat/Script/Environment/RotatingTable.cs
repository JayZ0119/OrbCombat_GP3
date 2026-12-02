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
        [SerializeField, Range(0.5f, 0.95f)] private float endZoneStart = 0.65f;
        private const int AllThreeShots = 7;
        private const float WobbleAngle = 2f;

        private Quaternion initialRotation;
        private float angleFromStart;
        private float openDirection;
        private float wobbleTarget;
        private float wobbleUntil;
        private float hintUntil;
        private string impactHint;
        private int trackedBurst;
        private int leftHits, rightHits, countedShots;
        public bool IsOpen { get; private set; }
        public bool PuzzleLocked => entrancePuzzle && !IsOpen;
        private float turnRemaining;
        public BoxCollider TableCollider => tableCollider;

        private void Awake()
        {
            if (!tableCollider) tableCollider = GetComponent<BoxCollider>();
            initialRotation = transform.rotation;
        }

        public void ResetState()
        {
            transform.rotation = initialRotation;
            turnRemaining = angleFromStart = openDirection = wobbleTarget = wobbleUntil = hintUntil = 0f;
            trackedBurst = leftHits = rightHits = countedShots = 0;
            IsOpen = false;
        }

        public void OnOrbHit(RaycastHit surface, OrbController orb)
        {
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
                Mathf.Abs(Vector3.Dot(transform.forward, orb.Direction)) < 0.25f)
            {
                impactHint = "Aim across the table at one of the marked ends.";
                hintUntil = Time.time + 1.6f;
                return;
            }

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
                if (localX < 0f) leftHits |= orb.BurstShotBit;
                else rightHits |= orb.BurstShotBit;
                if (leftHits == AllThreeShots || rightHits == AllThreeShots)
                {
                    openDirection = direction;
                    return;
                }
                impactHint = "Land all three balls of one burst on the same end.";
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
            if (orb.RageArmed) return "Throw at either marked end.";
            if (orb.RagePoints >= orb.RageCapacity) return "Rage ready. Press Space, then throw at one marked end.";
            if (Time.time < hintUntil) return impactHint;
            return "Bounce shots off walls and the table to build Rage.\nTry hitting one of the marked ends.";
        }

        public void DrawTargets(Camera camera)
        {
            if (!camera || !PuzzleLocked || openDirection != 0f) return;
            Color original = GUI.color;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 local = tableCollider.center + new Vector3(
                    side * tableCollider.size.x * 0.41f, tableCollider.size.y * 0.54f, 0f);
                Vector3 point = camera.WorldToScreenPoint(transform.TransformPoint(local));
                if (point.z <= 0f) continue;
                int hits = side < 0 ? leftHits : rightHits;
                for (int shot = 0; shot < 3; shot++)
                {
                    bool lit = Time.time < hintUntil && (hits & (1 << shot)) != 0;
                    GUI.color = Color.black;
                    var mark = new Rect(point.x - 17f + shot * 12f, Screen.height - point.y - 5f, 10f, 10f);
                    GUI.DrawTexture(mark, Texture2D.whiteTexture);
                    GUI.color = lit ? new Color(1f, 0.43f, 0.08f)
                        : new Color(1f, 0.92f, 0.57f, 0.84f + 0.16f * Mathf.Sin(Time.time * 5f));
                    GUI.DrawTexture(new Rect(mark.x + 1f, mark.y + 1f, 8f, 8f), Texture2D.whiteTexture);
                }
            }
            GUI.color = original;
        }

        public void Tick(float dt, LevelManager level, PlayerController player, OrbController orb)
        {
            if (!tableCollider) return;
            float speed = rotationSpeed;
            if (entrancePuzzle)
            {
                float target = openDirection != 0f ? openDirection * rotationStep
                    : Time.time < wobbleUntil ? wobbleTarget : 0f;
                turnRemaining = target - angleFromStart;
                if (openDirection == 0f) speed = 22f;
                if (Mathf.Abs(turnRemaining) < 0.001f && openDirection != 0f) IsOpen = true;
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
            foreach (var enemy in level.Enemies)
            {
                if (!enemy || !enemy.IsAlive) continue;
                actors.Add(enemy.transform);
                radii.Add(enemy.Movement.collisionRadius);
            }
            var orbActors = new Dictionary<Transform, OrbController>();
            foreach (var flying in orb.FlyingOrbs())
            {
                actors.Add(flying.Visual);
                radii.Add(flying.Radius);
                orbActors.Add(flying.Visual, flying);
            }

            Vector3[] displacements = new Vector3[actors.Count];
            for (int n = 0; n < steps; n++)
            {
                Quaternion previous = transform.rotation;
                transform.rotation = Quaternion.AngleAxis(angleFromStart + angle, Vector3.up) * initialRotation;
                Physics.SyncTransforms();
                bool clear = true;
                for (int j = 0; j < actors.Count; j++)
                {
                    displacements[j] = Vector3.zero;
                    float radius = radii[j];
                    Vector3 center = CombatPhysics.At(actors[j].position, 0.55f);
                    Vector3 away = CombatPhysics.Flat(center - tableCollider.ClosestPoint(center));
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
                        var enemy = actors[j].GetComponent<EnemyBase>();
                        if (enemy) enemy.Movement.ApplyImpulse(kick);
                    }
                }
                Physics.SyncTransforms();
            }
        }
    }
}
