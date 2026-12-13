using UnityEngine;

namespace OrbCombat
{
    [DefaultExecutionOrder(1000)]
    public sealed class VictoryFeedback : MonoBehaviour
    {
        [Header("References")]
        public GameManager game;
        public Camera targetCamera;
        [Tooltip("Optional: the existing camera follow component, not the Camera itself.")]
        public Behaviour cameraFollow;
        public AudioSource victoryAudioSource;
        public AudioClip victoryClip;

        [Header("Victory Camera")]
        [Range(0.3f, 1f)] public float zoomFactor = 0.65f;
        [Min(0.01f)] public float zoomDuration = 1.2f;
        public float focusHeight = 0.9f;
        [Range(0f, 1f)] public float volume = 0.8f;

        [Header("Victory Confetti")]
        public ParticleSystem confetti;
        public float confettiHeight = 0.8f;

        private bool active, followWasEnabled;
        private float elapsed, startSize, startFov, targetDepth;
        private Vector3 startPosition, focusPoint;
        private Quaternion startRotation;

        private void Awake()
        {
            if (!targetCamera) targetCamera = Camera.main;
            if (!victoryAudioSource)
                victoryAudioSource = gameObject.AddComponent<AudioSource>();
            victoryAudioSource.playOnAwake = false;
            victoryAudioSource.spatialBlend = 0f;
            victoryAudioSource.loop = false;
            if (confetti)
            {
                var main = confetti.main;
                main.playOnAwake = false;
                main.loop = false;
                confetti.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        private void LateUpdate()
        {
            // The gameplay camera may be created after Awake.
            if (!targetCamera)
            {
                if (active) ResetFeedback();
                targetCamera = Camera.main;
                // A single active camera is safe to use if it has no MainCamera tag.
                if (!targetCamera && Camera.allCamerasCount == 1)
                    targetCamera = Camera.allCameras[0];
            }

            if (!game || !game.level || !game.player || !game.playerHealth || !targetCamera)
            {
                ResetFeedback();
                return;
            }

            bool won = game.level.IsComplete && !game.playerHealth.IsDead;
            if (!won)
            {
                ResetFeedback();
                return;
            }

            if (!active) BeginFeedback();

            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / Mathf.Max(0.01f, zoomDuration)));
            Vector3 forward = startRotation * Vector3.forward;
            // Keep the existing camera angle while centering the character.
            Vector3 destination = focusPoint - forward * targetDepth;
            targetCamera.transform.SetPositionAndRotation(
                Vector3.Lerp(startPosition, destination, t), startRotation);
            if (targetCamera.orthographic)
                targetCamera.orthographicSize = Mathf.Lerp(startSize, startSize * zoomFactor, t);
            else
                targetCamera.fieldOfView = Mathf.Lerp(startFov, startFov * zoomFactor, t);
        }

        private void BeginFeedback()
        {
            active = true;
            elapsed = 0f;
            startPosition = targetCamera.transform.position;
            startRotation = targetCamera.transform.rotation;
            startSize = targetCamera.orthographicSize;
            startFov = targetCamera.fieldOfView;
            focusPoint = game.player.transform.position + Vector3.up * focusHeight;
            targetDepth = Mathf.Max(targetCamera.nearClipPlane + 0.1f,
                Vector3.Dot(focusPoint - startPosition, startRotation * Vector3.forward));

            if (cameraFollow && cameraFollow != this && cameraFollow != targetCamera && cameraFollow != game)
            {
                followWasEnabled = cameraFollow.enabled;
                cameraFollow.enabled = false;
            }
            if (victoryAudioSource && victoryClip)
                victoryAudioSource.PlayOneShot(victoryClip, volume);

            if (confetti)
            {
                confetti.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                confetti.transform.position = game.player.transform.position + Vector3.up * confettiHeight;
                confetti.Play(true);
            }
        }

        public void ResetFeedback()
        {
            if (!active) return;
            active = false;
            if (targetCamera)
            {
                targetCamera.transform.SetPositionAndRotation(startPosition, startRotation);
                targetCamera.orthographicSize = startSize;
                targetCamera.fieldOfView = startFov;
            }
            if (cameraFollow && cameraFollow != this && cameraFollow != targetCamera && cameraFollow != game)
                cameraFollow.enabled = followWasEnabled;
            if (victoryAudioSource) victoryAudioSource.Stop();
            if (confetti)
                confetti.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private void OnDisable() => ResetFeedback();
    }
}
