using UnityEngine;

namespace OrbCombat
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerController), typeof(PlayerHealth))]
    public sealed class PlayerAnimation : MonoBehaviour
    {
        [Header("Animation")]
        [SerializeField] private Animator animator;
        [Tooltip("Optional model-only pivot. Never assign the Player root.")]
        [SerializeField] private Transform visualRoot;
        [SerializeField] private string idleState = "Base Layer.Idle";
        [SerializeField] private float facingOffset = 0f;
        [Min(0f)][SerializeField] private float turnSpeed = 12f;
        [Min(0f)][SerializeField] private float movementThreshold = 0.1f;

        [Header("Optional legacy visual")]
        [Tooltip("Assign the old Player MeshRenderer (also used by PlayerHealth) to hide it and copy its damage flicker.")]
        [SerializeField] private Renderer originalRenderer;

        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int DeadHash = Animator.StringToHash("IsDead");
        private static readonly int VictoryHash = Animator.StringToHash("IsVictory");
        private PlayerController player;
        private PlayerHealth health;
        private Renderer[] modelRenderers;
        private Vector3 previousPosition;
        private bool victory;
        private bool wasDead;
        private bool originalWasHidden;
        private bool hidOriginal;
        private bool ready;
        private bool pendingReset;

        private void Awake()
        {
            player = GetComponent<PlayerController>();
            health = GetComponent<PlayerHealth>();
            if (!animator) animator = GetComponentInChildren<Animator>();
            if (!animator || !animator.runtimeAnimatorController || animator.transform == transform)
            {
                Debug.LogWarning("PlayerAnimation: assign an Animator on the child model with AC_Player.", this);
                enabled = false;
                return;
            }

            if (!visualRoot || visualRoot == transform || !visualRoot.IsChildOf(transform))
                visualRoot = animator.transform;

            animator.applyRootMotion = false;
            modelRenderers = animator.GetComponentsInChildren<Renderer>(true);
            // Do not hide the new model if the wrong renderer is assigned.
            if (originalRenderer && originalRenderer.transform.IsChildOf(animator.transform))
                originalRenderer = null;
            ready = true;
        }

        private void OnEnable()
        {
            previousPosition = transform.position;
            if (ready && originalRenderer)
            {
                originalWasHidden = originalRenderer.forceRenderingOff;
                originalRenderer.forceRenderingOff = true;
                hidOriginal = true;
            }
            if (pendingReset && ready) ResetAnimation();
        }

        private void OnDisable()
        {
            if (hidOriginal && originalRenderer)
                originalRenderer.forceRenderingOff = originalWasHidden;
            hidOriginal = false;
        }

        private void LateUpdate()
        {
            if (!ready) return;
            if (pendingReset && animator.isActiveAndEnabled) ResetAnimation();
            Vector3 displacement = transform.position - previousPosition;
            previousPosition = transform.position;
            displacement.y = 0f;

            bool dead = health.IsDead;
            if (wasDead && !dead) ResetAnimation();
            wasDead = dead;
            if (dead) victory = false;

            float dt = Time.deltaTime;
            float speed = 0f;
            if (!dead && !victory && player.HasMovementInput && dt > 0f)
            {
                Vector3 input = player.MovementInput;
                // Like the existing footstep logic: measure movement along input,
                // not the requested speed or knockback alone.
                float distance = Mathf.Clamp(Vector3.Dot(displacement, input.normalized),
                    0f, player.moveSpeed * input.magnitude * dt);
                speed = distance / dt;
                if (speed <= movementThreshold) speed = 0f;

                if (speed > 0f && displacement.sqrMagnitude > 0.000001f)
                {
                    Quaternion target = Quaternion.LookRotation(displacement.normalized, Vector3.up)
                        * Quaternion.Euler(0f, facingOffset, 0f);
                    visualRoot.rotation = Quaternion.Slerp(visualRoot.rotation, target,
                        1f - Mathf.Exp(-turnSpeed * dt));
                }
            }

            animator.SetFloat(SpeedHash, speed);
            animator.SetBool(DeadHash, dead);
            animator.SetBool(VictoryHash, victory);

            if (originalRenderer)
            {
                bool visible = dead || victory || originalRenderer.enabled;
                foreach (Renderer r in modelRenderers)
                    if (r) r.enabled = visible;
            }
        }

        // Call once when the game/level declares victory.
        public void SetVictory()
        {
            if (!ready || health.IsDead) return;
            victory = true;
            animator.SetFloat(SpeedHash, 0f);
            animator.SetBool(VictoryHash, true);
        }

        // Call on same-scene restart (after resetting player position and health).
        public void ResetAnimation()
        {
            victory = false;
            previousPosition = transform.position;
            wasDead = health && health.IsDead;
            if (!ready) return;
            if (!animator.isActiveAndEnabled)
            {
                pendingReset = true;
                return;
            }
            pendingReset = false;

            // Clear the previous terminal state and any active transition.
            animator.Rebind();
            animator.SetFloat(SpeedHash, 0f);
            animator.SetBool(DeadHash, false);
            animator.SetBool(VictoryHash, false);

            int idleHash = Animator.StringToHash(idleState);
            if (!animator.HasState(0, idleHash))
                idleHash = Animator.StringToHash("Base Layer.idle");
            if (animator.HasState(0, idleHash))
                animator.Play(idleHash, 0, 0f);
            else
                Debug.LogWarning("PlayerAnimation: Idle state not found; check Idle State in Inspector.", this);

            animator.Update(0f);
            if (originalRenderer)
                foreach (Renderer r in modelRenderers)
                    if (r) r.enabled = originalRenderer.enabled;
        }
    }
}
