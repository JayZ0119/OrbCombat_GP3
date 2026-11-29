using UnityEngine;

namespace OrbCombat
{
    // Scene-specific endpoint can be assigned on each prefab instance.
    public sealed class EnemyPatrol : MonoBehaviour
    {
        public Transform patrolEndpoint;
        [Min(0.1f)] public float moveSpeed = 1.4f;
        [Min(0f)] public float waitAtEndpoints;
        private bool forward = true;
        private float waitRemaining;

        public void ResetState()
        {
            forward = true;
            waitRemaining = waitAtEndpoints;
        }

        public Vector3 Destination(Vector3 spawnPosition) => forward && patrolEndpoint ? patrolEndpoint.position : spawnPosition;

        public Vector3 DesiredMovement(float dt, Vector3 spawnPosition)
        {
            if (!patrolEndpoint) return Vector3.zero;
            if (waitRemaining > 0f)
            {
                waitRemaining -= dt;
                return Vector3.zero;
            }
            Vector3 destination = forward ? patrolEndpoint.position : spawnPosition;
            Vector3 delta = CombatPhysics.Flat(destination - transform.position);
            if (delta.magnitude < 0.05f)
            {
                forward = !forward;
                waitRemaining = waitAtEndpoints;
                return Vector3.zero;
            }
            return Vector3.ClampMagnitude(delta, moveSpeed * dt);
        }
    }
}
