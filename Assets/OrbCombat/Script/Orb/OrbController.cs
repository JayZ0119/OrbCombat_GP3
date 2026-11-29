using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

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
        [Min(0.1f)] public float chargeSeconds = 0.65f;
        [Min(0.1f)] public float throwSpeed = 10f;
        [Min(0.1f)] public float recallSpeed = 15f;

        [Header("Rage tuning")]
        [Min(1)] public int rageRequired = 10;
        [Min(0.1f)] public float rageWindow = 3f;
        [Min(0.02f)] public float burstInterval = 0.15f;
        [Min(0.1f)] public float bonusOrbLifetime = 5f;
        private int rage;
        private float armedUntil;
        private bool empoweredShot, bonusOrb;
        private int pendingShots;
        private float nextShot, expiresAt;
        private Vector3 burstDirection;
        private bool burstHeavy;
        private readonly List<OrbController> extras = new List<OrbController>();
        private LineRenderer aura;
        private Material auraMaterial;
        public bool IsBurstBusy => pendingShots > 0 || extras.Count > 0;
        private bool Armed => armedUntil > 0f && Time.time < armedUntil;
        public void RegisterRageHit()
        {
            if (!bonusOrb && !empoweredShot && !IsBurstBusy && armedUntil == 0f)
                rage = Mathf.Min(rageRequired, rage + 1);
        }

        private GameManager game;
        private LevelManager level;
        private PlayerController player;
        private MaterialPropertyBlock tint;
        private float charge;
        private float recovery;
        private bool charging;
        private bool leftHand;

        public bool IsFlying { get; private set; }
        public bool IsReturning { get; set; }
        public bool Banked { get; set; }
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
        }

        public void ResetState()
        {
            ClearExtras();
            rage = 0;
            armedUntil = 0f;
            empoweredShot = false;
            if (aura) aura.enabled = false;
            charge = recovery = 0f;
            charging = leftHand = IsFlying = IsReturning = Banked = Heavy = false;
            Direction = Vector3.right;
            SyncVisuals();
        }

        public void ReadInput()
        {
            var mouse = Mouse.current;
            if (mouse == null || !orbVisual || !player) return;
            if (armedUntil > 0f && !Armed) { armedUntil = 0f; rage = 0; }
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.spaceKey.wasPressedThisFrame && rage >= rageRequired && armedUntil == 0f)
            {
                armedUntil = Time.time + rageWindow;
                game.BeginAction();
            }
            bool throwPressed = mouse.leftButton.wasPressedThisFrame && !IsFlying && !IsBurstBusy && recovery <= 0f;
            bool canCharge = level.HasRotatingTable;

            if (canCharge && throwPressed)
            {
                charging = true;
                charge = 0f;
                game.BeginAction();
            }
            if (charging && mouse.leftButton.isPressed) charge += Time.deltaTime;

            if (canCharge ? charging && mouse.leftButton.wasReleasedThisFrame : throwPressed)
            {
                Heavy = charging && charge >= chargeSeconds;
                charging = false;
                IsFlying = true;
                IsReturning = Banked = leftHand = false;
                orbVisual.position = CombatPhysics.At(player.transform.position, 0.7f);
                Direction = player.Aim;
                empoweredShot = Armed;
                if (empoweredShot)
                {
                    rage = 0;
                    armedUntil = 0f;
                    burstDirection = Direction;
                    burstHeavy = Heavy;
                    pendingShots = 2;
                    nextShot = Time.time + burstInterval;
                }
                game.BeginAction();
                ShotFired?.Invoke();
            }
            if (IsFlying && mouse.rightButton.wasPressedThisFrame) IsReturning = true;
        }

        public void TickRecovery(float dt) => recovery -= dt;
        public void TickFlight(float dt)
        {
            if (IsFlying && collision) collision.Tick(dt);
            if (bonusOrb) return;
            if (pendingShots > 0 && Time.time >= nextShot)
            {
                SpawnBonus();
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

        public void EndFlight(bool enteredBlackHole)
        {
            if (enteredBlackHole) recovery = tuning.recoverySeconds;
            IsFlying = Banked = false;
            IsReturning = false;
            empoweredShot = false;
        }

        public void DeflectFromTable(Vector3 direction)
        {
            if (!IsFlying) return;
            Direction = direction;
            IsReturning = false;
            Banked = true;
        }

        public void SyncVisuals()
        {
            if (!orbVisual || !player) return;
            if (!bonusOrb) UpdateAura();
            if (!IsFlying)
                orbVisual.position = CombatPhysics.At(player.transform.position + player.Aim * 0.48f, 0.7f);
            if (aimMarker)
                aimMarker.position = CombatPhysics.At(player.transform.position + player.Aim * 0.85f, 0.45f);
            orbVisual.gameObject.SetActive(recovery <= 0f && (IsFlying || !IsBurstBusy));
            if (orbRenderer)
            {
                Color color = (bonusOrb || empoweredShot) && IsFlying ? new Color(1f, 0.45f, 0.08f) : Heavy && IsFlying ? Color.magenta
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
            if (!bonusOrb && !empoweredShot && leftHand && near && !IsReturning) Direction = player.Aim;
            leftHand = !near;
        }

        private void SpawnBonus()
        {
            var host = new GameObject("Rage bonus orb");
            var visual = Instantiate(orbVisual.gameObject, host.transform);
            visual.transform.localScale = orbVisual.lossyScale;
            foreach (var c in visual.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            foreach (var b in visual.GetComponentsInChildren<Rigidbody>(true)) { b.isKinematic = true; b.detectCollisions = false; }
            visual.SetActive(true);
            var extra = host.AddComponent<OrbController>();
            extra.bonusOrb = true;
            extra.orbVisual = visual.transform;
            extra.orbRenderer = visual.GetComponent<Renderer>();
            extra.collision = host.AddComponent<OrbCollision>();
            extra.tuning = tuning;
            extra.throwSpeed = throwSpeed;
            extra.recallSpeed = recallSpeed;
            extra.Bind(game, level, player);
            extra.Direction = burstDirection;
            extra.Heavy = burstHeavy;
            extra.IsFlying = true;
            extra.expiresAt = Time.time + bonusOrbLifetime;
            visual.transform.position = CombatPhysics.At(player.transform.position, 0.7f);
            extras.Add(extra);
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
            Color color = Armed ? new Color(1f, .35f, .05f) : new Color(1f, .78f, .12f);
            aura.startColor = aura.endColor = color;
            if (auraMaterial) { if (auraMaterial.HasProperty("_BaseColor")) auraMaterial.SetColor("_BaseColor", color); }
            aura.widthMultiplier = (Armed ? .10f : .055f) * (1f + .2f * Mathf.Sin(Time.time * 8f));
            for (int i = 0; i < 64; i++)
            {
                float a = i * Mathf.PI * 2f / 64f;
                aura.SetPosition(i, CombatPhysics.At(player.transform.position, .18f) + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * .75f);
            }
        }

        public void StopRageEffects()
        {
            ClearExtras();
            if (aura) aura.enabled = false;
        }

        private void OnDestroy()
        {
            ClearExtras();
            if (aura) Destroy(aura.gameObject);
            if (auraMaterial) Destroy(auraMaterial);
        }

        private void OnGUI()
        {
            if (bonusOrb || !game || !player || !level || game.playerHealth.IsDead || level.IsComplete) return;
            Color previous = GUI.color;
            float x = 18f, y = 112f;
            GUI.color = Color.white;
            GUI.Box(new Rect(x, y, 238f, 56f), "");
            string status = Armed ? $"ATTACK: {Mathf.Max(0f, armedUntil - Time.time):0.0}s" : rage >= rageRequired ? "SPACE: RAGE READY" : $"RAGE {rage}/{rageRequired}";
            GUI.Label(new Rect(x + 8f, y + 3f, 222f, 24f), status);
            for (int i = 0; i < rageRequired; i++)
            {
                GUI.color = i < rage ? (Armed ? new Color(1f,.35f,.05f) : new Color(1f,.75f,.12f)) : new Color(.25f,.25f,.25f);
                float w = 220f / rageRequired;
                GUI.DrawTexture(new Rect(x + 8f + i*w, y + 30f, Mathf.Max(1f,w-2f), 14f), Texture2D.whiteTexture);
            }
            GUI.color = previous;
            if (!level || !level.HasRotatingTable || !player || !game) return;
            Camera camera = player.aimCamera ? player.aimCamera : Camera.main;
            if (!camera) return;
            Vector3 screen = camera.WorldToScreenPoint(player.transform.position);
            Vector2 p = new Vector2(screen.x, Screen.height - screen.y) + new Vector2(8f, -16f);
            Color saved = GUI.color;
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(p.x, p.y, 44f, 7f), Texture2D.whiteTexture);
            GUI.color = charge >= chargeSeconds ? Color.yellow : Color.cyan;
            GUI.DrawTexture(new Rect(p.x + 1f, p.y + 1f,
                charging ? 42f * Mathf.Clamp01(charge / chargeSeconds) : 0f, 5f), Texture2D.whiteTexture);
            GUI.color = saved;
        }
    }
}
