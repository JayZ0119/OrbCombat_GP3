using UnityEngine;
using System.Collections.Generic;

namespace OrbCombat
{
    public sealed class EnemyChase : MonoBehaviour
    {
        [Tooltip("Enable for the original enemy[0] and active Meeting Room chasers.")]
        public bool startsChasing = false;

        [Min(0.1f)] public float detectionRange = 7f;
        [Min(0.1f)] public float moveSpeed = 1.9f;

        public bool IsChasing { get; private set; }

        public void ResetState() => IsChasing = startsChasing;

        public void OnOrbHit() => IsChasing = true;

        public void Scan(Vector3 playerPosition, LevelManager level)
        {
            if (IsChasing) return;

            Vector3 toPlayer = CombatPhysics.Flat(
                playerPosition - transform.position);

            if (toPlayer.magnitude < detectionRange &&
                !Physics.Linecast(
                    CombatPhysics.At(transform.position, 0.55f),
                    CombatPhysics.At(playerPosition, 0.55f),
                    level.Walls,
                    QueryTriggerInteraction.Ignore))
            {
                IsChasing = true;
            }
        }

        // Only voluntary movement uses these exclusion zones.
        // Impulses still enter mouths.
        public static bool MouthClear(
            Vector3 a, Vector3 b,
            LevelManager level, float padding)
        {
            Vector3 delta = CombatPhysics.Flat(b - a);

            if (level.blackHoles == null) return true;

            foreach (var hole in level.blackHoles)
            {
                if (!hole) continue;

                float radius = hole.EffectiveRadius + padding;

                Vector3 offset = CombatPhysics.Flat(
                    a - hole.transform.position);

                // Allow enemies inside the safety margin
                // to move outward.
                if (offset.sqrMagnitude < radius * radius)
                {
                    if (Vector3.Dot(offset, delta) < -0.00001f)
                        return false;

                    continue;
                }

                float t = delta.sqrMagnitude > 0.000001f
                    ? Mathf.Clamp01(
                        -Vector3.Dot(offset, delta) /
                        delta.sqrMagnitude)
                    : 0f;

                if ((offset + delta * t).sqrMagnitude
                    < radius * radius)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool Clear(
            Vector3 a, Vector3 b,
            LevelManager level,
            float radius, float padding)
        {
            Vector3 delta = CombatPhysics.Flat(b - a);

            if (delta.sqrMagnitude < 0.000001f)
                return true;

            return MouthClear(a, b, level, padding) &&
                !CombatPhysics.Wall(
                    a,
                    delta.normalized,
                    delta.magnitude,
                    radius,
                    level.Walls,
                    out _);
        }

        // Check whether a target position has enough space
        // for the enemy and is outside all mouth danger zones.
        private static bool IsGoalSafe(
            Vector3 position,
            LevelManager level,
            float radius,
            float padding)
        {
            if (Physics.CheckSphere(
                CombatPhysics.At(position, 0.55f),
                radius + 0.02f,
                level.Walls,
                QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            if (level.blackHoles != null)
            {
                foreach (var hole in level.blackHoles)
                {
                    if (!hole) continue;

                    float safeRadius =
                        hole.EffectiveRadius + padding;

                    Vector3 offset = CombatPhysics.Flat(
                        position - hole.transform.position);

                    if (offset.sqrMagnitude <
                        safeRadius * safeRadius)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        // Find a nearby reachable target when the player
        // is standing too close to a wall.
        private static Vector3 FindReachableGoal(
            Vector3 goal,
            Vector3 from,
            LevelManager level,
            float radius,
            float padding)
        {
            goal.y = from.y;

            if (IsGoalSafe(goal, level, radius, padding))
                return goal;

            Vector3 fallback = goal;
            bool hasFallback = false;

            const int directions = 16;
            const int searchSteps = 20;
            const float searchStep = 0.1f;

            for (int step = 1; step <= searchSteps; step++)
            {
                float distance = step * searchStep;

                Vector3 best = goal;
                float bestDistance = float.PositiveInfinity;

                for (int i = 0; i < directions; i++)
                {
                    float angle =
                        i * Mathf.PI * 2f / directions;

                    Vector3 candidate = goal + new Vector3(
                        Mathf.Cos(angle),
                        0f,
                        Mathf.Sin(angle)) * distance;

                    if (!IsGoalSafe(
                        candidate, level, radius, padding))
                    {
                        continue;
                    }

                    // Keep a safe fallback for waypoint navigation.
                    if (!hasFallback)
                    {
                        fallback = candidate;
                        hasFallback = true;
                    }

                    if (!Clear(
                        from, candidate,
                        level, radius, padding))
                    {
                        continue;
                    }

                    float score =
                        CombatPhysics.Flat(
                            candidate - from).sqrMagnitude;

                    if (score < bestDistance)
                    {
                        bestDistance = score;
                        best = candidate;
                    }
                }

                if (bestDistance < float.PositiveInfinity)
                    return best;
            }

            return hasFallback ? fallback : goal;
        }

        public Vector3 NextWaypoint(
            Vector3 from,
            Vector3 goal,
            LevelManager level)
        {
            var movement = GetComponent<EnemyMovement>();

            return SafeWaypoint(
                from,
                goal,
                level,
                movement.collisionRadius,
                movement.mouthSafetyMargin);
        }

        public static Vector3 SafeWaypoint(
            Vector3 from,
            Vector3 goal,
            LevelManager level,
            float radius,
            float margin)
        {
            float padding = radius + margin;

            // Stop outside the danger zone
            // if the target itself is inside it.
            if (level.blackHoles != null)
            {
                foreach (var hole in level.blackHoles)
                {
                    if (!hole) continue;

                    Vector3 offset = CombatPhysics.Flat(
                        goal - hole.transform.position);

                    float safe =
                        hole.EffectiveRadius + padding + 0.12f;

                    if (offset.magnitude < safe)
                    {
                        if (offset.sqrMagnitude < 0.000001f)
                        {
                            offset = CombatPhysics.Flat(
                                from - hole.transform.position);
                        }

                        if (offset.sqrMagnitude < 0.000001f)
                            offset = Vector3.right;

                        goal = hole.transform.position +
                            offset.normalized * safe;

                        goal.y = from.y;
                    }
                }
            }

            // Adjust the target if it is too close to a wall.
            goal = FindReachableGoal(
                goal, from, level, radius, padding);

            if (Clear(from, goal, level, radius, padding))
                return goal;

            var points = new List<Vector3>();

            if (level.routePoints != null)
            {
                foreach (var point in level.routePoints)
                {
                    if (point)
                        points.Add(point.position);
                }
            }

            // Add a ring of waypoints around every mouth.
            // Adjacent chords stay outside the safety radius.
            if (level.blackHoles != null)
            {
                foreach (var hole in level.blackHoles)
                {
                    if (!hole) continue;

                    const int count = 12;

                    float ring =
                        (hole.EffectiveRadius + padding + 0.12f)
                        / Mathf.Cos(Mathf.PI / count);

                    for (int i = 0; i < count; i++)
                    {
                        float angle =
                            i * 2f * Mathf.PI / count;

                        Vector3 point =
                            hole.transform.position +
                            new Vector3(
                                Mathf.Cos(angle),
                                0f,
                                Mathf.Sin(angle)) * ring;

                        point.y = from.y;

                        if (!Physics.CheckSphere(
                            CombatPhysics.At(point, 0.55f),
                            radius,
                            level.Walls,
                            QueryTriggerInteraction.Ignore))
                        {
                            points.Add(point);
                        }
                    }
                }
            }

            points.RemoveAll(point =>
                CombatPhysics.Flat(
                    point - from).sqrMagnitude < 0.0004f);

            int n = points.Count;

            float[] cost = new float[n];
            bool[] used = new bool[n];
            int[] first = new int[n];

            for (int i = 0; i < n; i++)
            {
                first[i] = i;

                cost[i] = Clear(
                    from, points[i],
                    level, radius, padding)
                    ? CombatPhysics.Flat(
                        from - points[i]).magnitude
                    : float.PositiveInfinity;
            }

            float best = float.PositiveInfinity;
            Vector3 next = from;

            for (int pass = 0; pass < n; pass++)
            {
                int k = -1;

                for (int i = 0; i < n; i++)
                {
                    if (!used[i] &&
                        cost[i] < best &&
                        (k < 0 || cost[i] < cost[k]))
                    {
                        k = i;
                    }
                }

                if (k < 0) break;

                used[k] = true;

                Vector3 p = points[k];

                float total = cost[k] +
                    CombatPhysics.Flat(goal - p).magnitude;

                if (total < best &&
                    Clear(p, goal, level, radius, padding))
                {
                    best = total;
                    next = points[first[k]];
                }

                for (int i = 0; i < n; i++)
                {
                    float distance = cost[k] +
                        CombatPhysics.Flat(
                            p - points[i]).magnitude;

                    if (!used[i] &&
                        distance < cost[i] &&
                        Clear(
                            p, points[i],
                            level, radius, padding))
                    {
                        cost[i] = distance;
                        first[i] = first[k];
                    }
                }
            }

            return next;
        }
    }
}