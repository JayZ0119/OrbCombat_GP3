using UnityEngine;
using UnityEngine.InputSystem;

namespace OrbCombat
{
    // Coordinates the simulation only. Game rules live on the individual components.
    public sealed class GameManager : MonoBehaviour
    {
        public LevelManager level;
        public PlayerController player;
        public PlayerHealth playerHealth;
        public OrbController orb;
        public RotatingTable rotatingTable;

        public bool Started { get; private set; }
        private bool victoryAnimationTriggered;

        private void Start()
        {
            if (!level || !player || !playerHealth || !orb)
            {
                Debug.LogError("GameManager: assign Level, Player, PlayerHealth and Orb in the Inspector.", this);
                enabled = false;
                return;
            }
            level.Bind(this);
            player.Bind(level);
            orb.Bind(this, level, player);
            level.ResetLevel();
        }

        public void BeginAction() => Started = true;
        public void ResetStartState()
        {
            Started = false;
            victoryAnimationTriggered = false;
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.rKey.wasPressedThisFrame)
            {
                level.ResetLevel();
                return;
            }
            if (level.IsComplete)
            {
                if (!victoryAnimationTriggered && !playerHealth.IsDead)
                {
                    victoryAnimationTriggered = true;
                    player.GetComponent<PlayerAnimation>()?.SetVictory();
                }

                if (level.lobby) level.lobby.UnlockElevator();
                orb.StopRageEffects();
                if (keyboard != null && keyboard.enterKey.wasPressedThisFrame)
                    level.TryLoadNextScene();
                return;
            }
            if (playerHealth.IsDead) { orb.StopRageEffects(); return; }

            if (level.openOffice) level.openOffice.PollInput(player);
            player.ReadInput();
            if (player.HasMovementInput) BeginAction();
            orb.ReadInput();
            orb.SyncVisuals();
        }

        private void FixedUpdate()
        {
            if ((!Started && !level.ceoBoss) || playerHealth.IsDead) return;
            float dt = Time.fixedDeltaTime;
            level.UpdateOfficeDoor(dt);
            if (level.IsComplete) return;

            playerHealth.Tick(dt);
            orb.TickRecovery(dt);
            if (rotatingTable) rotatingTable.Tick(dt, level, player, orb);
            bool carried = level.lobby && level.lobby.Tick(dt, player);
            if (!carried) player.Tick(dt);
            Physics.SyncTransforms();

            if (level.IsInBlackHole(player.transform.position))
            {
                playerHealth.Kill();
                return;
            }
            if (level.TryGetContactHazard(player.transform.position, 0.45f, true, out var playerHazard))
                playerHealth.TryDamage(playerHazard.damage);

            level.UpdateMeetingEntrance(player.transform.position);
            if (level.openOffice) level.openOffice.Tick(dt, player, level);
            if (level.ceoBoss) level.ceoBoss.Tick(dt);
            foreach (var enemy in level.Enemies)
                if (level.CanEngage(enemy))
                    enemy.Tick(dt, player, playerHealth, level);

            // Advance lasers after enemies move.
            foreach (var enemy in level.Enemies)
                if (level.CanEngage(enemy) && !enemy.IsStunned && enemy.LaserAttack)
                    enemy.LaserAttack.Tick(dt, player, playerHealth, level);

            orb.TickFlight(dt);
            orb.SyncVisuals();
            playerHealth.SyncVisuals();
        }
    }
}
