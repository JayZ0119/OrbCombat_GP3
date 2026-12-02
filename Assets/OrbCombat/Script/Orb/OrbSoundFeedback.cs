using UnityEngine;

namespace OrbCombat
{
    // Put this on a persistent scene object (e.g. GameSystems), NOT on an
    // enemy or orb visual that is deactivated during play.
    [RequireComponent(typeof(AudioSource))]
    public sealed class OrbSoundFeedback : MonoBehaviour
    {
        [Header("Event Sources")]
        public OrbController orb;
        public OrbCollision collision;
        public LevelManager level;

        [Header("Wall bounce sequence")]
        public AudioClip firstWallBounce;
        public AudioClip secondWallBounce;
        public AudioClip thirdAndLaterWallBounce;

        [Header("Other hits")]
        public AudioClip throwSound;
        public AudioClip enemyHit;
        public AudioClip enemyDeath;

        [Header("Volume")]
        [Range(0f, 1f)] public float wallVolume = 0.8f;
        [Range(0f, 1f)] public float hitVolume = 0.9f;
        [Range(0f, 1f)] public float deathVolume = 1f;

        private AudioSource audioSource;
        private int wallBounceCount;

        private void Awake()
        {
            audioSource = GetComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f; // 2D: consistent volume with top-down camera.
        }

        private void OnEnable()
        {
            if (orb) orb.ShotFired += OnShotFired;
            if (collision)
            {
                collision.WallBounced += OnWallBounced;
                collision.EnemyStruck += OnEnemyStruck;
            }
            if (level && level.Enemies != null)
            {
                foreach (var enemy in level.Enemies)
                    if (enemy) enemy.Died += OnEnemyDied;
            }
        }

        private void OnDisable()
        {
            if (orb) orb.ShotFired -= OnShotFired;
            if (collision)
            {
                collision.WallBounced -= OnWallBounced;
                collision.EnemyStruck -= OnEnemyStruck;
            }
            if (level && level.Enemies != null)
            {
                foreach (var enemy in level.Enemies)
                    if (enemy) enemy.Died -= OnEnemyDied;
            }
        }

        private void OnShotFired()
        {
            wallBounceCount = 0;
            Play(throwSound, .65f);
        }

        private void OnWallBounced()
        {
            wallBounceCount++;
            AudioClip clip = wallBounceCount == 1 ? firstWallBounce
                : wallBounceCount == 2 ? secondWallBounce
                : thirdAndLaterWallBounce;
            Play(clip, wallVolume);
        }

        private void OnEnemyStruck() => Play(enemyHit, hitVolume);

        private void OnEnemyDied(EnemyBase enemy) => Play(enemyDeath, deathVolume);

        private void Play(AudioClip clip, float volume)
        {
            if (clip && audioSource) audioSource.PlayOneShot(clip, volume);
        }
    }
}
