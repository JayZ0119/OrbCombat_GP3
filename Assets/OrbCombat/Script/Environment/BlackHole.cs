using UnityEngine;

namespace OrbCombat
{
    // Add to each existing mouth/black-hole GameObject.
    public sealed class BlackHole : MonoBehaviour
    {
        [Min(0.01f)] public float baseRadius = 1.1f;
        public float EffectiveRadius => baseRadius * Mathf.Abs(transform.lossyScale.x);

        private static AudioClip eatingClip;

        public static void PlayEatingSound()
        {
            if (!eatingClip) eatingClip = Resources.Load<AudioClip>("MouthEating");
            if (!eatingClip) return;
            var host = new GameObject("Mouth Eating Audio");
            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.clip = eatingClip;
            source.volume = 0.85f;
            source.Play();
            Destroy(host, eatingClip.length + 0.1f);
        }

        public bool Contains(Vector3 position) =>
            CombatPhysics.Flat(transform.position - position).magnitude <= EffectiveRadius;
    }
}
