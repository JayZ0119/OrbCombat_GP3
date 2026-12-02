using System.Collections;
using UnityEngine;

namespace OrbCombat
{
    // Shared enemy health, contact damage, hazard damage, and lifecycle.
    [RequireComponent(typeof(EnemyMovement))]
    public sealed class EnemyBase : MonoBehaviour
    {
        [Header("Stats")]
        [Min(1)] public int maxHealth = 3;
        [Min(0.1f)] public float hazardHitCooldown = 1.1f;
        public Renderer enemyRenderer;

        private Vector3 spawnPosition;
        private Vector3 spawnScale;
        private Vector3 tableImpactPosition;
        private Coroutine tableDeathAnimation;
        private float tableImpactProgress;
        private const float TableDeathDuration = 0.24f;
        private int health;
        private float immunity;
        private bool alive;
        private const int HitsToStun = 2;
        private const float StunDuration = 2f;
        private int orbHits;
        private float stunRemaining;
        public bool IsStunned => stunRemaining > 0f;

        public EnemyMovement Movement { get; private set; }
        public EnemyChase Chase { get; private set; }
        public EnemyPatrol Patrol { get; private set; }
        public EnemyLaserAttack LaserAttack { get; private set; }
        public Vector3 SpawnPosition => spawnPosition;
        public bool IsAlive => alive && gameObject.activeInHierarchy;
        public event System.Action<EnemyBase> Died;
        public event System.Action<EnemyBase> EnteredBlackHole;


        private void Awake()
        {
            spawnPosition = transform.position;
            spawnScale = transform.localScale;
            Movement = GetComponent<EnemyMovement>();
            Chase = GetComponent<EnemyChase>();
            Patrol = GetComponent<EnemyPatrol>();
            LaserAttack = GetComponent<EnemyLaserAttack>();
            if (!enemyRenderer) enemyRenderer = GetComponentInChildren<Renderer>();
            health = maxHealth;
            alive = true;
        }

        public void ResetState()
        {
            if (tableDeathAnimation != null)
            {
                StopCoroutine(tableDeathAnimation);
                tableDeathAnimation = null;
            }
            gameObject.SetActive(true);
            transform.position = spawnPosition;
            transform.localScale = spawnScale;
            health = maxHealth;
            immunity = stunRemaining = 0f;
            orbHits = 0;
            alive = true;
            if (Movement) Movement.ResetState();
            if (Chase) Chase.ResetState();
            if (Patrol) Patrol.ResetState();
            if (LaserAttack) LaserAttack.ResetState();
            if (enemyRenderer) enemyRenderer.enabled = true;
        }

        public void TakeOrbHit(Vector3 impulse)
        {
            Movement.ApplyImpulse(impulse);
            if (Chase) Chase.OnOrbHit();
            if (IsStunned) return;

            orbHits++;
            if (orbHits < HitsToStun) return;
            orbHits = 0;
            stunRemaining = StunDuration;
            if (LaserAttack) LaserAttack.ResetState();
        }

        public void Tick(float dt, PlayerController player, PlayerHealth playerHealth,
                         LevelManager level)
        {
            if (!IsAlive) return;
            immunity -= dt;

            stunRemaining = Mathf.Max(0f, stunRemaining - dt);
            if (!IsStunned && Chase) Chase.Scan(player.transform.position, level);
            Movement.Tick(dt, this, player, level);
            Physics.SyncTransforms();

            if ((level.RequiresTableKills || level.CanEnemyDie(this)) && level.IsInBlackHole(transform.position))
            {
                BlackHole.PlayEatingSound();
                EnteredBlackHole?.Invoke(this);
                Die();
                return;
            }
            if (level.CanEnemyDie(this) && immunity <= 0f &&
                level.TryGetContactHazard(transform.position, 0.5f, false, out var enemyHazard))
            {
                immunity = hazardHitCooldown;
                health -= enemyHazard.damage;
                if (health <= 0)
                {
                    Die();
                    return;
                }
            }
            if (enemyRenderer)
                enemyRenderer.enabled = immunity <= 0f || Mathf.Repeat(immunity, 0.18f) < 0.11f;

            // Preserve the original distance-based enemy contact damage.
            if (!IsStunned && CombatPhysics.Flat(player.transform.position - transform.position).magnitude < 0.9f)
                playerHealth.TryDamage();
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            Camera view = Camera.main;
            if (!view) return;
            if (tableDeathAnimation != null)
            {
                DrawTableImpact(view);
                return;
            }
            if (!IsAlive) return;
            Vector3 point = view.WorldToScreenPoint(transform.position + Vector3.up * 1.5f);
            if (point.z <= 0f) return;
            float x = point.x;
            float y = Screen.height - point.y;
            Color original = GUI.color;
            Texture2D pixel = Texture2D.whiteTexture;

            GUI.color = new Color(0.06f, 0.09f, 0.14f, 0.92f);
            GUI.DrawTexture(new Rect(x - 17f, y, 34f, 6f), pixel);
            if (IsStunned)
            {
                GUI.color = new Color(1f, 0.82f, 0.33f);
                GUI.DrawTexture(new Rect(x - 16f, y + 1f, 32f * stunRemaining / StunDuration, 4f), pixel);
                for (int i = 0; i < 3; i++)
                {
                    float angle = Time.time * 7f + i * 2f * Mathf.PI / 3f;
                    float sx = x + Mathf.Cos(angle) * 13f;
                    float sy = y - 9f + Mathf.Sin(angle) * 3f;
                    GUI.DrawTexture(new Rect(sx - 3f, sy - 1f, 6f, 2f), pixel);
                    GUI.DrawTexture(new Rect(sx - 1f, sy - 3f, 2f, 6f), pixel);
                }
            }
            else
            {
                for (int i = 0; i < HitsToStun; i++)
                {
                    GUI.color = i < HitsToStun - orbHits
                        ? new Color(0.46f, 0.83f, 1f)
                        : new Color(0.23f, 0.29f, 0.38f);
                    GUI.DrawTexture(new Rect(x - 16f + i * 16f, y + 1f, 15f, 4f), pixel);
                }
            }

            GUI.color = original;
        }

        public void DieFromTable(Vector3 direction)
        {
            if (!IsAlive) return;
            alive = false;
            if (LaserAttack) LaserAttack.ResetState();
            Died?.Invoke(this);
            tableDeathAnimation = StartCoroutine(AnimateTableDeath(direction));
        }

        private IEnumerator AnimateTableDeath(Vector3 direction)
        {
            Vector3 start = transform.position;
            tableImpactPosition = start + Vector3.up * 0.5f;
            tableImpactProgress = 0f;
            while (tableImpactProgress < 1f)
            {
                float squash = Mathf.Clamp01(tableImpactProgress * 4f);
                float shrink = 1f - Mathf.InverseLerp(0.24f, 1f, tableImpactProgress);
                transform.localScale = Vector3.Scale(spawnScale,
                    new Vector3((1f + 0.25f * squash) * shrink, (1f - 0.73f * squash) * shrink,
                        (1f + 0.25f * squash) * shrink));
                transform.position = start + direction * (squash * 0.38f) - Vector3.up * (squash * 0.2f);
                yield return null;
                tableImpactProgress += Time.unscaledDeltaTime / TableDeathDuration;
            }

            tableDeathAnimation = null;
            gameObject.SetActive(false);
        }

        private void DrawTableImpact(Camera view)
        {
            Vector3 point = view.WorldToScreenPoint(tableImpactPosition);
            if (point.z <= 0f) return;
            Vector2 center = new Vector2(point.x, Screen.height - point.y);
            float scale = Mathf.Max(1f, Screen.height / 1080f);
            float progress = Mathf.Clamp01(tableImpactProgress);
            float distance = Mathf.Lerp(6f, 38f, progress) * scale;
            float length = Mathf.Lerp(15f, 4f, progress) * scale;
            Color savedColor = GUI.color;
            Matrix4x4 savedMatrix = GUI.matrix;
            for (int i = 0; i < 8; i++)
            {
                GUI.matrix = savedMatrix;
                GUIUtility.RotateAroundPivot(22.5f + i * 45f, center);
                GUI.color = new Color(1f, i % 2 == 0 ? 0.86f : 0.55f, 0.2f, 1f - progress);
                GUI.DrawTexture(new Rect(center.x + distance, center.y - 2f * scale, length, 4f * scale),
                    Texture2D.whiteTexture);
            }
            GUI.matrix = savedMatrix;
            GUI.color = savedColor;
        }

        public void Die()
        {
            if (!alive) return;
            alive = false;
            Died?.Invoke(this);
            gameObject.SetActive(false);
        }
    }
}
