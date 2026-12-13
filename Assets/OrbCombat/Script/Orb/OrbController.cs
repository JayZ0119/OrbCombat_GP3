using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

namespace OrbCombat
{
    // Input, shot state, return, cooldown, and visuals. OrbCollision handles collisions.
    public sealed class OrbController : MonoBehaviour
    {
        [Header("References")]
        public Transform orbVisual;
        public Transform aimMarker;
        public OrbCollision collision;
        public Renderer orbRenderer;
        [Header("Shot tuning - uses the existing project's OrbTuning")]
        public OrbTuning tuning = new OrbTuning();
        [Min(0.1f)] public float throwSpeed = 10f;
        [Min(0.1f)] public float recallSpeed = 15f;
        [FormerlySerializedAs("enemyHitReloadSeconds")]
        [Min(0f)] public float reloadSeconds = 2f;

        [Header("Rage tuning")]
        [Min(1)] public int rageRequired = 10;
        [Min(0.02f)] public float burstInterval = 0.15f;
        [Min(0.1f)] public float bonusOrbLifetime = 5f;
        private const float RagePrepareSeconds = 3f;
        private int rage;
        private float rageArmedUntil;
        public bool IsBurstProjectile { get; private set; }
        private int pendingShots;
        private float nextShot, expiresAt;
        private int burstSequence;
        public int BurstSequence => IsBurstProjectile ? burstSequence : 0;
        public int BurstShotBit { get; private set; }
        internal bool ChargedCeoDesk { get; set; }
        private readonly List<OrbController> extras = new List<OrbController>();
        private LineRenderer aura;
        private Material auraMaterial;
        public bool IsBurstBusy => pendingShots > 0;
        public bool IsReloading => recovery > 0f;
        public int RagePoints => rage;
        public int RageCapacity => rageRequired;
        public float RageTimeLeft => Mathf.Max(0f, rageArmedUntil - Time.time);
        public bool RageArmed => RageTimeLeft > 0f;

        [Header("Held Orb Visual")]
        [Min(0f)] public float holdDistance = 0.85f;
        [Min(0f)] public float holdHeight = 0.9f;


        public void RegisterRageHit()
        {
            if (!IsBurstProjectile && !IsBurstBusy && !RageArmed)
                rage = Mathf.Min(rageRequired, rage + 1);
        }

        private GameManager game;
        private LevelManager level;
        private PlayerController player;
        private MaterialPropertyBlock tint;
        private float recovery;
        private bool leftHand;
        private OrbReloadIndicator reloadIndicator;
        private Renderer[] visibleOrbMeshes;
        private TrailRenderer ricochetTrail;
        private Material ricochetTrailMaterial;

        public bool IsFlying { get; private set; }
        public bool IsReturning { get; set; }
        public bool Banked { get; private set; }
        public bool Heavy { get; set; }
        public Vector3 Direction { get; set; } = Vector3.right;
        public Transform Visual => orbVisual;
        public PlayerController Player => player;
        public LevelManager Level => level;
        public float Radius => CombatRound.OrbRadius;
        public float DirectKnockback => tuning.directKnockback;
        public float BankKnockback => tuning.bankKnockback;
        public event System.Action ShotFired;

        private void Awake()
        {
            tint = new MaterialPropertyBlock();
            if (!orbRenderer && orbVisual) orbRenderer = orbVisual.GetComponent<Renderer>();
        }

        public void Bind(GameManager owner, LevelManager currentLevel, PlayerController currentPlayer)
        {
            game = owner;
            level = currentLevel;
            player = currentPlayer;
            if (!collision) collision = GetComponent<OrbCollision>();
            if (collision) collision.Bind(this);
            if (orbVisual && orbVisual.gameObject == gameObject)
                visibleOrbMeshes = System.Array.FindAll(
                    orbVisual.GetComponentsInChildren<Renderer>(true), mesh => mesh.enabled);
        }

        public void ResetState()
        {
            ClearExtras();
            rage = 0;
            rageArmedUntil = 0f;
            burstSequence = BurstShotBit = 0;
            if (aura) aura.enabled = false;
            recovery = 0f;
            leftHand = IsFlying = IsReturning = Banked = Heavy = false;
            Direction = Vector3.right;
            SyncVisuals();
        }

        public void ReadInput()
        {
            var mouse = Mouse.current;
            if (mouse == null || !orbVisual || !player) return;
            if (rageArmedUntil > 0f && !RageArmed)
            {
                rageArmedUntil = 0f;
                rage = 0;
            }

            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.spaceKey.wasPressedThisFrame &&
                recovery <= 0f && rage >= rageRequired && !RageArmed && !IsBurstBusy)
            {
                rageArmedUntil = Time.time + RagePrepareSeconds;
                game.BeginAction();
            }

            if (IsFlying && mouse.rightButton.wasPressedThisFrame) IsReturning = true;
            if (recovery <= 0f && RageArmed && mouse.leftButton.wasPressedThisFrame)
            {
                rageArmedUntil = 0f;
                rage = 0;
                burstSequence++;
                pendingShots = 2;
                nextShot = Time.time + burstInterval;
                game.BeginAction();
                SpawnBurstProjectile(1);
                return;
            }

            bool throwPressed = mouse.leftButton.wasPressedThisFrame && !IsFlying && !IsBurstBusy && recovery <= 0f;
            if (throwPressed)
            {
                Heavy = false;
                ChargedCeoDesk = false;
                IsFlying = true;
                IsReturning = Banked = leftHand = false;
                orbVisual.position = CombatPhysics.At(player.transform.position, 0.7f);
                Direction = player.Aim;
                ShotFired?.Invoke();
                game.BeginAction();
            }
        }

        public void PrepareBossBurst()
        {
            recovery = 0f;
            rage = rageRequired;
        }

        public void TickRecovery(float dt) => recovery = Mathf.Max(0f, recovery - dt);
        public void TickFlight(float dt)
        {
            if (IsFlying && collision) collision.Tick(dt);
            if (IsBurstProjectile) return;
            if (pendingShots > 0 && Time.time >= nextShot)
            {
                SpawnBurstProjectile(pendingShots == 2 ? 2 : 4);
                pendingShots--;
                nextShot += burstInterval;
            }
            for (int i = extras.Count - 1; i >= 0; i--)
            {
                var extra = extras[i];
                if (extra && extra.IsFlying && Time.time < extra.expiresAt)
                {
                    extra.TickFlight(dt);
                    if (extra.IsFlying) { extra.SyncVisuals(); continue; }
                }
                if (extra) Destroy(extra.gameObject);
                extras.RemoveAt(i);
            }
        }

        public void EndFlight(bool reload)
        {
            if (reload && !IsBurstProjectile) recovery = reloadSeconds;
            IsFlying = Banked = IsReturning = false;
        }

        public bool TryRicochet(bool allowBurst = false)
        {
            if (!IsFlying) return false;
            if ((IsBurstProjectile && !allowBurst) || Banked || IsReturning)
            {
                EndFlight(false);
                return false;
            }

            Banked = true;
            IsReturning = false;
            return true;
        }

        public void DeflectFromTable(Vector3 direction)
        {
            if (TryRicochet()) Direction = direction;
        }

        public void SyncVisuals()
        {
            if (!orbVisual || !player) return;
            if (!IsBurstProjectile) UpdateAura();
            UpdateRicochetTrail(IsFlying && (Banked || IsBurstProjectile));
            if (!IsFlying)
                orbVisual.position = CombatPhysics.At(
                    player.transform.position + player.Aim * holdDistance,
                    holdHeight); if (aimMarker)
                aimMarker.position = CombatPhysics.At(player.transform.position + player.Aim * 0.85f, 0.45f);
            bool showOrb = recovery <= 0f && (IsFlying || !IsBurstBusy);
            // Scene orbs can share the controller's GameObject. Keep its UI callbacks alive.
            if (orbVisual.gameObject != gameObject)
                orbVisual.gameObject.SetActive(showOrb);
            else if (visibleOrbMeshes != null)
                foreach (Renderer mesh in visibleOrbMeshes)
                    if (mesh) mesh.enabled = showOrb;
            if (orbRenderer)
            {
                Color color = IsBurstProjectile && IsFlying ? new Color(1f, 0.45f, 0.08f) : Heavy && IsFlying ? Color.magenta
                    : Banked ? new Color(1f, 0.68f, 0.08f) : new Color(0.8f, 0.94f, 1f);
                tint.SetColor("_BaseColor", color);
                tint.SetColor("_Color", color);
                orbRenderer.SetPropertyBlock(tint);
            }
        }

        // Called by OrbCollision after each movement step (as in OfficeEncounter.StepOrb).
        public void UpdateReturnSteering()
        {
            if (IsReturning)
                Direction = CombatPhysics.Flat(player.transform.position - orbVisual.position).normalized;
        }

        public void UpdateFlightSteeringAfterContacts()
        {
            bool near = CombatPhysics.Flat(player.transform.position - orbVisual.position).magnitude < 0.7f;
            if (!IsBurstProjectile && leftHand && near && !IsReturning) Direction = player.Aim;
            leftHand = !near;
        }

        private GameObject CreateBurstCup(Transform projectile)
        {
            var visual = new GameObject("Cup visual");
            visual.transform.SetParent(projectile, false);
            visual.transform.localScale = orbVisual.lossyScale;
            // Copy art only. Cloning the shared scene object also cloned its input,
            // reload UI and audio scripts, which could suppress the burst cup.
            foreach (MeshRenderer renderer in orbVisual.GetComponentsInChildren<MeshRenderer>(true))
            {
                bool shown = visibleOrbMeshes != null
                    ? System.Array.IndexOf(visibleOrbMeshes, renderer) >= 0 : renderer.enabled;
                if (!shown || !renderer.TryGetComponent<MeshFilter>(out var source)) continue;

                var mesh = new GameObject(renderer.gameObject.name);
                mesh.transform.SetParent(visual.transform, false);
                Matrix4x4 relative = orbVisual.worldToLocalMatrix * source.transform.localToWorldMatrix;
                mesh.transform.localPosition = relative.GetColumn(3);
                mesh.transform.localRotation = relative.rotation;
                mesh.transform.localScale = relative.lossyScale;
                mesh.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
                mesh.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
            }
            return visual;
        }

        private void SpawnBurstProjectile(int shotBit)
        {
            var host = new GameObject("Rage projectile");
            var visual = CreateBurstCup(host.transform);
            var extra = host.AddComponent<OrbController>();
            extra.IsBurstProjectile = true;
            extra.burstSequence = burstSequence;
            extra.BurstShotBit = shotBit;
            extra.orbVisual = visual.transform;
            extra.orbRenderer = visual.GetComponentInChildren<Renderer>();
            extra.collision = host.AddComponent<OrbCollision>();
            extra.tuning = tuning;
            extra.throwSpeed = throwSpeed;
            extra.recallSpeed = recallSpeed;
            extra.Bind(game, level, player);
            extra.Direction = player.Aim;
            extra.IsFlying = true;
            extra.expiresAt = Time.time + bonusOrbLifetime;
            visual.transform.position = CombatPhysics.At(player.transform.position, 0.7f);
            extra.SyncVisuals();
            extras.Add(extra);
            ShotFired?.Invoke();
        }

        public IEnumerable<OrbController> FlyingOrbs()
        {
            if (IsFlying && Visual) yield return this;
            foreach (var extra in extras)
                if (extra && extra.IsFlying && extra.Visual) yield return extra;
        }

        private void ClearExtras()
        {
            pendingShots = 0;
            foreach (var extra in extras) if (extra) Destroy(extra.gameObject);
            extras.Clear();
        }

        private void UpdateAura()
        {
            bool show = rage >= rageRequired && game && !game.playerHealth.IsDead && !level.IsComplete;
            if (!show) { if (aura) aura.enabled = false; return; }
            if (!aura)
            {
                var ring = new GameObject("Rage aura");
                ring.transform.SetParent(player.transform, false);
                aura = ring.AddComponent<LineRenderer>();
                aura.useWorldSpace = true;
                aura.loop = true;
                aura.positionCount = 64;
                var shader = Shader.Find("Sprites/Default");
                if (!shader) shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader) { auraMaterial = new Material(shader); aura.material = auraMaterial; }
            }
            aura.enabled = true;
            Color color = new Color(1f, .78f, .12f);
            aura.startColor = aura.endColor = color;
            if (auraMaterial) { if (auraMaterial.HasProperty("_BaseColor")) auraMaterial.SetColor("_BaseColor", color); }
            aura.widthMultiplier = 0.055f * (1f + .2f * Mathf.Sin(Time.time * 8f));
            for (int i = 0; i < 64; i++)
            {
                float a = i * Mathf.PI * 2f / 64f;
                aura.SetPosition(i, CombatPhysics.At(player.transform.position, .18f) + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * .75f);
            }
        }

        private void UpdateRicochetTrail(bool show)
        {
            if (!show)
            {
                if (ricochetTrail && ricochetTrail.emitting)
                {
                    ricochetTrail.emitting = false;
                    ricochetTrail.Clear();
                }
                return;
            }

            if (!ricochetTrail)
            {
                var shader = Shader.Find("Sprites/Default");
                if (!shader) return;

                // Keep the trail out of the cup hierarchy so burst shots do not clone it.
                var effect = new GameObject("Ricochet cup trail");
                effect.transform.position = orbVisual.position;
                ricochetTrail = effect.AddComponent<TrailRenderer>();
                ricochetTrail.emitting = false;
                ricochetTrailMaterial = new Material(shader);
                ricochetTrail.sharedMaterial = ricochetTrailMaterial;
                ricochetTrail.time = .17f;
                ricochetTrail.minVertexDistance = .035f;
                ricochetTrail.startWidth = .28f;
                ricochetTrail.endWidth = 0f;
                ricochetTrail.startColor = IsBurstProjectile ? new Color(1f, .60f, .20f, 1f) : new Color(1f, .87f, .28f, 1f);
                ricochetTrail.endColor = new Color(1f, .45f, .04f, 0f);
                ricochetTrail.numCapVertices = 4;
                ricochetTrail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                ricochetTrail.receiveShadows = false;
            }

            ricochetTrail.transform.position = orbVisual.position;
            if (!ricochetTrail.emitting)
            {
                ricochetTrail.Clear();
                ricochetTrail.emitting = true;
            }
        }

        public void StopRageEffects()
        {
            UpdateRicochetTrail(false);
            ClearExtras();
            if (aura) aura.enabled = false;
        }

        private void OnDestroy()
        {
            ClearExtras();
            if (aura) Destroy(aura.gameObject);
            if (auraMaterial) Destroy(auraMaterial);
            if (ricochetTrail) Destroy(ricochetTrail.gameObject);
            if (ricochetTrailMaterial) Destroy(ricochetTrailMaterial);
            if (reloadIndicator != null) reloadIndicator.Destroy();
        }

        private void OnGUI()
        {
            if (IsBurstProjectile || !game || !player || !level || game.playerHealth.IsDead || level.IsComplete) return;
            if (Event.current.type != EventType.Repaint) return;
            Camera camera = player.aimCamera ? player.aimCamera : Camera.main;
            if (!camera) return;

            bool reloading = recovery > 0f;
            if (collision && (!reloading && (RageArmed || (!IsFlying && !IsBurstBusy))))
                collision.DrawAimPreview(camera);
        }

        private void LateUpdate()
        {
            if (IsBurstProjectile) return;
            if (recovery <= 0f || !game || !player || !level || game.playerHealth.IsDead || level.IsComplete)
            {
                if (reloadIndicator != null) reloadIndicator.Hide();
                return;
            }

            Camera camera = player.aimCamera ? player.aimCamera : Camera.main;
            if (!camera)
            {
                if (reloadIndicator != null) reloadIndicator.Hide();
                return;
            }

            if (reloadIndicator == null) reloadIndicator = new OrbReloadIndicator();
            reloadIndicator.Show(camera, player.transform.position, recovery, reloadSeconds);
        }

        private void OnDisable()
        {
            UpdateRicochetTrail(false);
            if (reloadIndicator != null) reloadIndicator.Hide();
        }
    }
}
