
using UnityEngine;
using OrbCombat;

public class TopDownCameraFollow : MonoBehaviour
{
    [Header("Camera Follow")]
    public Transform target;
    public LevelManager level;

    public float height = 18f;
    public float pitch = 55f;
    public float yaw = -22f;
    Vector3 ViewOffset => Quaternion.Euler(pitch, yaw, 0f) * Vector3.back * (height / Mathf.Sin(pitch * Mathf.Deg2Rad));
    public float smoothTime = 0.25f;

    [Header("Camera Sway")]
    public bool enableSway = true;
    public float swayAmount = 0.06f;
    public float swaySpeed = 5f;
    public float rotationSway = 0.3f;

    [Header("Black Hole Camera Shake")]
    public float shakeDuration = 0.15f;
    public float shakeAmount = 0.12f;

    private Vector3 followPosition;
    private Vector3 velocity;
    private Vector3 previousTargetPosition;

    private float swayWeight;
    private float shakeRemaining;

    private void OnEnable()
    {
        if (!level) return;

        foreach (var enemy in level.Enemies)
        {
            if (enemy)
                enemy.EnteredBlackHole += OnEnemyEnteredBlackHole;
        }
    }

    private void OnDisable()
    {
        if (!level) return;

        foreach (var enemy in level.Enemies)
        {
            if (enemy)
                enemy.EnteredBlackHole -= OnEnemyEnteredBlackHole;
        }
    }

    private void Start()
    {
        if (!target) return;

        followPosition = new Vector3(target.position.x, 0f, target.position.z) + ViewOffset;

        transform.position = followPosition;
        transform.rotation = Quaternion.Euler(pitch, yaw, 0f);

        previousTargetPosition = target.position;
    }

    private void LateUpdate()
    {
        if (!target) return;

        Vector3 desiredPosition = new Vector3(target.position.x, 0f, target.position.z) + ViewOffset;

        followPosition = Vector3.SmoothDamp(
            followPosition,
            desiredPosition,
            ref velocity,
            smoothTime
        );

        // Normal movement sway
        float movementSpeed =
            Vector3.Distance(
                target.position,
                previousTargetPosition
            ) / Mathf.Max(Time.deltaTime, 0.0001f);

        float desiredWeight = enableSway
            ? Mathf.Clamp01(movementSpeed / 5f)
            : 0f;

        swayWeight = Mathf.MoveTowards(
            swayWeight,
            desiredWeight,
            Time.deltaTime * 4f
        );

        float wave = Mathf.Sin(Time.time * swaySpeed);

        Vector3 swayOffset = new Vector3(
            wave * swayAmount * swayWeight,
            0f,
            Mathf.Cos(Time.time * swaySpeed * 0.7f)
                * swayAmount * swayWeight
        );

        // Camera shake with gradual decay
        Vector3 shakeOffset = Vector3.zero;

        if (shakeRemaining > 0f)
        {
            float strength =
                shakeRemaining / Mathf.Max(shakeDuration, 0.001f);

            Vector2 randomOffset =
                Random.insideUnitCircle * shakeAmount * strength;

            shakeOffset = new Vector3(
                randomOffset.x,
                0f,
                randomOffset.y
            );

            shakeRemaining =
                Mathf.Max(0f, shakeRemaining - Time.deltaTime);
        }

        transform.position =
            followPosition + swayOffset + shakeOffset;

        transform.rotation = Quaternion.Euler(
            pitch,
            yaw,
            wave * rotationSway * swayWeight
        );

        previousTargetPosition = target.position;
    }

    private void OnEnemyEnteredBlackHole(EnemyBase enemy)
    {
        TriggerShake();
    }

    public void TriggerShake()
    {
        shakeRemaining = shakeDuration;
    }
}
