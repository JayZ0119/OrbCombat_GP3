using UnityEngine;

public class OfficeCharacterMotion : MonoBehaviour
{
    // Keep the original serialized references for existing characters.
    public Transform body, leftLeg, rightLeg, leftArm, rightArm;
    public Renderer original;

    [Header("Animator (optional)")]
    [SerializeField] private Animator animator;
    [SerializeField] private float facingOffset = 0f;

    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private OrbCombat.EnemyBase enemy;
    private Vector3 previous;
    private float phase;
    private Renderer[] animatedRenderers;

    private void OnEnable()
    {
        previous = transform.position;
        enemy = GetComponent<OrbCombat.EnemyBase>();
        if (animator)
        {
            animator.applyRootMotion = false;
            animatedRenderers = animator.GetComponentsInChildren<Renderer>(true);
            if (animator.runtimeAnimatorController)
                animator.SetFloat(SpeedHash, 0f);
        }
    }

    private void LateUpdate()
    {
        Vector3 delta = transform.position - previous;
        previous = transform.position;
        delta.y = 0f;
        float dt = Time.deltaTime;
        float speed = dt > 0f ? delta.magnitude / dt : 0f;

        if (animator)
        {
            // New rigged model: Animator owns the bone poses.
            bool canWalk = !enemy || (enemy.IsAlive && !enemy.IsStunned);
            if (animator.runtimeAnimatorController)
                animator.SetFloat(SpeedHash, canWalk ? speed : 0f);

            if (canWalk && speed > 0.1f)
            {
                Quaternion target = Quaternion.LookRotation(delta, Vector3.up)
                    * Quaternion.Euler(0f, facingOffset, 0f);
                animator.transform.rotation = Quaternion.Slerp(
                    animator.transform.rotation, target, dt * 12f);
            }

            // Preserve the original damage-flash visibility signal.
            if (original)
            {
                if (animatedRenderers == null)
                    animatedRenderers = animator.GetComponentsInChildren<Renderer>(true);
                foreach (Renderer r in animatedRenderers)
                    if (r && r != original) r.enabled = original.enabled;
                original.forceRenderingOff = true;
            }
            return;
        }

        // Legacy procedural animation for characters not yet converted.
        if (!body) return;
        if (speed > 0.08f)
        {
            body.rotation = Quaternion.Slerp(body.rotation,
                Quaternion.LookRotation(delta), dt * 12f);
            phase += dt * 12f;
        }
        float swing = Mathf.Sin(phase) * Mathf.Clamp01(speed) * 28f;
        if (leftLeg) leftLeg.localRotation = Quaternion.Euler(swing, 0f, 0f);
        if (rightLeg) rightLeg.localRotation = Quaternion.Euler(-swing, 0f, 0f);
        if (leftArm) leftArm.localRotation = Quaternion.Euler(-swing * 0.6f, 0f, 0f);
        if (rightArm) rightArm.localRotation = Quaternion.Euler(swing * 0.6f, 0f, 0f);
        if (original)
        {
            foreach (Renderer r in body.GetComponentsInChildren<Renderer>())
                if (r != original) r.enabled = original.enabled;
            original.forceRenderingOff = true;
        }
    }
}
