using UnityEngine;
using UnityEngine.InputSystem;

namespace OrbCombat
{
    public sealed class PlayerController : MonoBehaviour
    {
        [Header("References")]
        public Camera aimCamera;
        [Header("Movement")]
        [Min(0.1f)] public float moveSpeed = 5f;
        [Min(0.01f)] public float collisionRadius = 0.45f;
        public float impulseDrag = 3f;

        private LevelManager level;
        private Vector3 spawnPosition;
        private Vector3 input;
        private Vector3 impulse;
        private const float StepDistance = 1.3f;
        private AudioClip footstepClip;
        private AudioSource footstepSource;
        private float distanceUntilStep = 0f;
        public Vector3 Aim { get; private set; } = Vector3.right;
        public Vector3 MovementInput => input;
        public bool HasMovementInput => input.sqrMagnitude > 0f;

        private void Awake()
        {
            // Keep only the rigged character visible when a legacy office body is still in the scene.
            Transform legacyBody = transform.Find("Office Character Visual");
            Animator rig = GetComponentInChildren<Animator>();
            if (legacyBody && rig && rig.runtimeAnimatorController && rig.transform != transform &&
                rig.transform != legacyBody && !rig.transform.IsChildOf(legacyBody))
            {
                legacyBody.gameObject.SetActive(false);
            }

            spawnPosition = transform.position;
            footstepClip = Resources.Load<AudioClip>("OrbCombatPlayerFootstep");
            if (!footstepClip) return;

            footstepSource = gameObject.AddComponent<AudioSource>();
            footstepSource.playOnAwake = false;
            footstepSource.spatialBlend = 0f;
        }
        public void Bind(LevelManager currentLevel) => level = currentLevel;

        public void ResetState()
        {
            transform.position = spawnPosition;
            input = impulse = Vector3.zero;
            Aim = Vector3.right;
            distanceUntilStep = 0f;
            if (footstepSource) footstepSource.Stop();
        }

        public void ReadInput()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard == null || mouse == null) return;
            input = Vector3.ClampMagnitude(new Vector3(
                (keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0),
                0f,
                (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0)), 1f);

            if (!HasMovementInput) distanceUntilStep = 0f;

            Camera view = aimCamera ? aimCamera : Camera.main;
            if (!view) return;
            Vector3 forward = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.ProjectOnPlane(view.transform.right, Vector3.up).normalized;
            if (forward.sqrMagnitude > .01f) input = right * input.x + forward * input.z;
            Ray ray = view.ScreenPointToRay(mouse.position.ReadValue());
            if (new Plane(Vector3.up, Vector3.up * 0.7f).Raycast(ray, out float distance))
            {
                Vector3 delta = CombatPhysics.Flat(ray.GetPoint(distance) - transform.position);
                if (delta.sqrMagnitude > 0.001f) Aim = delta.normalized;
            }
        }

        public void ApplyImpulse(Vector3 velocity) => impulse = velocity;

        public void Tick(float dt)
        {
            Vector3 previousPosition = transform.position;
            CombatPhysics.Move(transform, (input * moveSpeed + impulse) * dt, collisionRadius, level.Walls);
            impulse *= Mathf.Exp(-impulseDrag * dt);

            if (!footstepSource || !HasMovementInput) return;

            Vector3 travelled = CombatPhysics.Flat(transform.position - previousPosition);
            float walkingDistance = Mathf.Clamp(Vector3.Dot(travelled, input.normalized),
                0f, moveSpeed * input.magnitude * dt);
            if (walkingDistance < .001f)
            {
                distanceUntilStep = 0f;
                return;
            }

            distanceUntilStep -= walkingDistance;
            if (distanceUntilStep > 0f) return;

            distanceUntilStep = StepDistance;
            footstepSource.PlayOneShot(footstepClip, .42f);
        }
    }
}
