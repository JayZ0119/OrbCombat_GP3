using UnityEngine;

namespace OrbCombat
{
    // Predictive circle hits and wall bounce, extracted from OfficeEncounter.StepOrb().
    public sealed class OrbCollision : MonoBehaviour
    {
        private OrbController orb;
        public event System.Action WallBounced;
        public event System.Action EnemyStruck;
        public void Bind(OrbController controller) => orb = controller;

        private float FindImpact(Vector3 origin, Vector3 direction, float distance, float hand,
                                 out RaycastHit surface, out float wall, out float mouth,
                                 out EnemyBase struckEnemy)
        {
            var level = orb.Level;
            wall = CombatPhysics.Wall(origin, direction, distance, orb.Radius, level.Walls, out surface)
                ? surface.distance : float.PositiveInfinity;

            mouth = float.PositiveInfinity;
            foreach (var hole in level.blackHoles)
                if (hole) mouth = Mathf.Min(mouth, CombatPhysics.CircleEntry(
                    origin, hole.transform.position, direction, hole.EffectiveRadius, true));

            float nearest = Mathf.Min(wall, Mathf.Min(mouth, hand));
            struckEnemy = null;
            foreach (var enemy in level.Enemies)
            {
                if (!level.CanEngage(enemy)) continue;
                float hitDistance = CombatPhysics.CircleEntry(origin, enemy.transform.position,
                    direction, 0.78f, false);
                if (hitDistance >= nearest) continue;
                nearest = hitDistance;
                struckEnemy = enemy;
            }
            return nearest;
        }

        public void DrawAimPreview(Camera camera)
        {
            if (!orb || !orb.Level || !orb.Player) return;
            const float previewRange = 48f;
            Vector3 origin = CombatPhysics.At(orb.Player.transform.position, 0.7f);
            Vector3 direction = orb.Player.Aim;
            float first = FindImpact(origin, direction, previewRange, float.PositiveInfinity,
                out var surface, out float wall, out _, out var enemy);
            if (orb.Level.ceoBoss)
                first = orb.Level.ceoBoss.FindImpact(origin, direction, first, out _, out _);
            Vector3 end = origin + direction * Mathf.Min(first, previewRange);
            Color originalColor = GUI.color;
            GUI.color = new Color(0.67f, 0.92f, 1f, 0.88f);
            DrawPreviewSegment(camera, origin, end, false);

            if (!orb.RageArmed && !enemy && first == wall && wall < previewRange &&
                (!orb.Level.lobby || !orb.Level.lobby.IsLockedCrate(surface.collider)))
            {
                Vector3 normal = CombatPhysics.Flat(surface.normal).normalized;
                Vector3 reflected = Vector3.Reflect(direction, normal);
                Vector3 bounceStart = end + normal * 0.002f;
                float second = FindImpact(bounceStart, reflected, previewRange, float.PositiveInfinity,
                    out _, out _, out _, out _);
                if (orb.Level.ceoBoss)
                    second = orb.Level.ceoBoss.FindImpact(bounceStart, reflected, second, out _, out _);
                GUI.color = new Color(1f, 0.78f, 0.32f, 0.9f);
                DrawPreviewSegment(camera, end, bounceStart + reflected * Mathf.Min(second, previewRange), true);
            }

            GUI.color = originalColor;
        }

        private static void DrawPreviewSegment(Camera camera, Vector3 from, Vector3 to, bool dashed)
        {
            Vector3 a = camera.WorldToScreenPoint(from);
            Vector3 b = camera.WorldToScreenPoint(to);
            if (a.z <= 0f || b.z <= 0f) return;

            Vector2 start = new Vector2(a.x, Screen.height - a.y);
            Vector2 delta = new Vector2(b.x - a.x, a.y - b.y);
            float length = delta.magnitude;
            if (length < 2f) return;

            Matrix4x4 originalMatrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, start);
            if (dashed)
            {
                const float dashLength = 9f;
                const float spacing = 15f;
                for (float offset = 0f; offset < length; offset += spacing)
                    GUI.DrawTexture(new Rect(start.x + offset, start.y - 1f,
                        Mathf.Min(dashLength, length - offset), 2f), Texture2D.whiteTexture);
            }
            else
                GUI.DrawTexture(new Rect(start.x, start.y - 1f, length, 2f), Texture2D.whiteTexture);
            GUI.matrix = originalMatrix;
        }

        public void Tick(float dt)
        {
            if (!orb || !orb.Visual || !orb.Level || !orb.Player) return;
            var level = orb.Level;
            Transform visual = orb.Visual;
            orb.UpdateReturnSteering();

            for (int contacts = 0; contacts < 5 && dt > 0f; contacts++)
            {
                float speed = orb.IsReturning ? orb.recallSpeed : orb.throwSpeed;
                float travel = speed * dt;
                Vector3 direction = orb.Direction;

                float hand = orb.IsReturning
                    ? CombatPhysics.CircleEntry(visual.position, orb.Player.transform.position,
                        direction, 0.35f, true)
                    : float.PositiveInfinity;
                float nearest = FindImpact(visual.position, direction, travel, hand,
                    out var surface, out float wall, out float mouth, out var struckEnemy);

                bool hitBoss = false;
                CeoBoss.Folder folder = null;
                if (level.ceoBoss)
                    nearest = level.ceoBoss.FindImpact(visual.position, direction, nearest, out hitBoss, out folder);
                visual.position += direction * Mathf.Min(nearest, travel);
                if (nearest > travel) break;
                dt -= nearest / speed;

                if (folder != null)
                {
                    level.ceoBoss.ReturnFolder(folder);
                    orb.EndFlight(false);
                    return;
                }
                if (hitBoss)
                {
                    bool consumed = level.ceoBoss.HitByCup(orb);
                    if (consumed)
                    {
                        orb.EndFlight(!orb.Banked && !orb.IsReturning && orb.BurstSequence == 0);
                    }
                    else WallBounced?.Invoke();
                    return;
                }
                if (struckEnemy)
                {
                    orb.RegisterRageHit();
                    Vector3 normal = CombatPhysics.Flat(visual.position - struckEnemy.transform.position).normalized;
                    if (normal.sqrMagnitude < 0.01f) normal = -direction;
                    float power = orb.Banked ? orb.BankKnockback : orb.DirectKnockback;
                    struckEnemy.TakeOrbHit(-normal * power);
                    orb.EndFlight(!orb.Banked && !orb.IsReturning);
                    EnemyStruck?.Invoke();
                    return;
                }
                else if (nearest == wall)
                {
                    orb.RegisterRageHit();
                    RotatingTable table = level.ActiveTable;
                    bool hitTable = table && surface.collider == table.TableCollider;
                    if (hitTable)
                        table.OnOrbHit(surface, orb);
                    if (level.lobby && level.lobby.TryHitCrate(surface.collider, orb))
                    {
                        orb.EndFlight(false);
                        return;
                    }
                    if (level.openOffice && level.openOffice.HitProp(surface.collider, orb))
                    {
                        orb.EndFlight(false);
                        return;
                    }
                    if (level.ceoBoss) level.ceoBoss.HitTable(surface, orb);
                    if (!surface.collider.gameObject.activeInHierarchy)
                    {
                        orb.EndFlight(false);
                        return;
                    }
                    if (!orb.TryRicochet(level.ceoBoss != null)) return;
                    Vector3 normal = CombatPhysics.Flat(surface.normal).normalized;
                    orb.Direction = Vector3.Reflect(direction, normal);
                    visual.position += normal * 0.002f;
                    if (!hitTable) WallBounced?.Invoke();
                }
                else
                {
                    if (nearest == mouth) BlackHole.PlayEatingSound();
                    orb.EndFlight(false);
                    return;
                }
            }
            orb.UpdateFlightSteeringAfterContacts();
        }
    }
}
