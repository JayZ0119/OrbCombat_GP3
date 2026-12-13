using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OrbCombat
{
    // Scene composition, hazards, black holes, win/lose status and progression.
    public sealed class LevelManager : MonoBehaviour
    {
        [Header("Scene setup")]
        public string roomName = "HR / Open Office";
        public string nextSceneName = "Level02_MeetingRoom";
        public LayerMask walls;
        public EnemyBase[] enemies = System.Array.Empty<EnemyBase>();
        public BlackHole[] blackHoles = System.Array.Empty<BlackHole>();
        public Transform[] routePoints = System.Array.Empty<Transform>();
        // Cached per-object hazard components, discovered when the level is bound.
        private ContactHazard[] contactHazards = System.Array.Empty<ContactHazard>();
        public Collider reboundScreen;
        public LobbyPuzzle lobby;
        public OpenOfficePuzzle openOffice;
        public CeoBoss ceoBoss;

        [Header("HR / Open Office entrance")]
        [SerializeField] private EnemyBase[] hrEnemies = System.Array.Empty<EnemyBase>();
        [SerializeField] private Transform officeDoor;
        [SerializeField] private Light officeDoorLight;
        [SerializeField, Min(0.1f)] private float officeDoorLift = 2.4f;
        [SerializeField, Min(0.1f)] private float officeDoorSpeed = 8f;
        private Vector3 closedDoorPosition;
        [SerializeField] private Transform meetingCombatEntrance;
        [SerializeField] private EnemyBase meetingEntranceEnemy;
        private bool meetingCombatStarted;

        public bool CombatActive => !meetingCombatEntrance || meetingCombatStarted;

        public bool CanEngage(EnemyBase enemy) =>
            enemy && enemy.IsAlive && (CombatActive || enemy == meetingEntranceEnemy) &&
            (!lobby || enemy != lobby.securityGuard || lobby.SecurityGuardActive);

        public void UpdateMeetingEntrance(Vector3 playerPosition)
        {
            if (meetingCombatEntrance && ActiveTable && ActiveTable.IsOpen &&
                meetingCombatEntrance.InverseTransformPoint(playerPosition).z > 0f)
                meetingCombatStarted = true;
        }

        private GameManager game;
        public EnemyBase[] Enemies => enemies;
        public LayerMask Walls => walls;
        public Collider ReboundScreen => reboundScreen;
        public bool RequiresTableKills => ActiveTable && ActiveTable.HasLethalSweep;
        public bool CanEnemyDie(EnemyBase enemy) => !RequiresTableKills &&
            (!lobby || enemy != lobby.securityGuard || lobby.GuardDelivered);
        public bool HasRotatingTable => game && game.rotatingTable;
        public RotatingTable ActiveTable => game ? game.rotatingTable : null;
        public int EnemyCount
        {
            get
            {
                if (ceoBoss) return 1;
                if (openOffice && openOffice.trappedRoomEmployee && !openOffice.trappedRoomEmployee.IsAlive)
                    return Mathf.Max(0, enemies.Length - 1);
                return enemies.Length;
            }
        }
        public int Remaining
        {
            get
            {
                if (ceoBoss) return ceoBoss.Defeated ? 0 : 1;
                int count = 0;
                if (enemies != null)
                    foreach (var enemy in enemies)
                        if (enemy && enemy.IsAlive) count++;
                return count;
            }
        }
        public bool IsComplete => ceoBoss ? ceoBoss.Defeated : openOffice ? openOffice.Completed : EnemyCount > 0 && Remaining == 0;

        private bool HasClearedHR
        {
            get
            {
                foreach (var enemy in hrEnemies)
                    if (enemy && enemy.IsAlive) return false;
                return hrEnemies.Length > 0;
            }
        }

        public void Bind(GameManager gameManager)
        {
            game = gameManager;
            enemies ??= System.Array.Empty<EnemyBase>();
            blackHoles ??= System.Array.Empty<BlackHole>();
            RefreshContactHazards();
            if (ceoBoss) ceoBoss.Bind(gameManager);
            if (officeDoor) closedDoorPosition = officeDoor.localPosition;
            foreach (var enemy in enemies)
                if (enemy && enemy.LaserAttack)
                    enemy.LaserAttack.Bind(gameManager, this, gameManager.player);
        }

        public void ResetLevel()
        {
            if (!game) return;
            meetingCombatStarted = false;
            game.player.ResetState();
            game.playerHealth.ResetHealth();
            if (game.rotatingTable) game.rotatingTable.ResetState();
            foreach (var enemy in enemies)
                if (enemy) enemy.ResetState();
            if (lobby) lobby.ResetPuzzle();
            if (openOffice) openOffice.ResetPuzzle();
            game.orb.ResetState();
            if (ceoBoss) ceoBoss.ResetFight();
            if (officeDoor) officeDoor.localPosition = closedDoorPosition;
            if (officeDoorLight) officeDoorLight.enabled = false;
            Physics.SyncTransforms();
            game.ResetStartState();
        }

        public bool IsInBlackHole(Vector3 position)
        {
            foreach (var hole in blackHoles)
                if (hole && hole.Contains(position)) return true;
            return false;
        }

        public void UpdateOfficeDoor(float dt)
        {
            if (!officeDoor || !HasClearedHR) return;
            var openPosition = closedDoorPosition + Vector3.up * officeDoorLift;
            if (officeDoor.localPosition == openPosition) return;
            officeDoor.localPosition = Vector3.MoveTowards(
                officeDoor.localPosition, openPosition, officeDoorSpeed * dt);
            if (officeDoorLight) officeDoorLight.enabled = true;
            Physics.SyncTransforms();
        }

        // Automatically discover hazards placed in this scene: no central Collider array to wire.
        // Call RefreshContactHazards() if hazards are spawned dynamically after the level starts.
        public void RefreshContactHazards()
        {
            var found = Object.FindObjectsByType<ContactHazard>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            var inScene = new List<ContactHazard>();
            foreach (var hazard in found)
                if (hazard && hazard.gameObject.scene == gameObject.scene)
                    inScene.Add(hazard);
            contactHazards = inScene.ToArray();
        }

        public bool TryGetContactHazard(Vector3 position, float radius, bool forPlayer,
                                        out ContactHazard touchingHazard)
        {
            foreach (var hazard in contactHazards)
            {
                if (!hazard || !hazard.Touches(position, radius, forPlayer)) continue;
                touchingHazard = hazard;
                return true;
            }
            touchingHazard = null;
            return false;
        }

        public void TryLoadNextScene()
        {
            if (IsComplete && !string.IsNullOrEmpty(nextSceneName))
                SceneManager.LoadScene(nextSceneName);
        }

        private void OnGUI()
        {
            if (!game || !game.playerHealth || enemies == null) return;
            GUI.Box(new Rect(12, 10, 365, 28),
                $"{roomName}     Health {game.playerHealth.CurrentHealth}/{game.playerHealth.MaxHealth}     Enemies {Remaining}/{EnemyCount}");
            string help = "WASD move   /   Left click throw   /   Right click recall   /   R restart\n"
                + "Bank shots for stronger knockback.";
            if (meetingCombatEntrance && ActiveTable && !game.playerHealth.IsDead && !IsComplete)
            {
                string objective = !CombatActive && ActiveTable.IsOpen
                    ? "Enter the meeting room and lure enemies to the table."
                    : ActiveTable.PuzzleHint(game.orb);
                float width = Mathf.Min(480f, Screen.width - 24f);
                GUI.Box(new Rect((Screen.width - width) * .5f, Screen.height - 103, width, 42), objective);
            }
            if (openOffice && !IsComplete && !game.playerHealth.IsDead)
            {
                float width = Mathf.Min(620f, Screen.width - 24f);
                GUI.Box(new Rect((Screen.width - width) * .5f, Screen.height - 112, width, 48),
                    openOffice.Objective(game.player.transform.position), new GUIStyle(GUI.skin.box) { wordWrap = true });
            }
            if (lobby && !IsComplete && !game.playerHealth.IsDead)
            {
                float width = Mathf.Min(560f, Screen.width - 24f);
                GUI.Box(new Rect((Screen.width - width) * .5f, Screen.height - 108, width, 46),
                    lobby.Objective, new GUIStyle(GUI.skin.box) { wordWrap = true });
            }
            if (officeDoor)
            {
                string objective = !HasClearedHR
                    ? "Clear HR to open the door to the Open Office."
                    : game.player.transform.position.x <= officeDoor.position.x
                        ? "Follow the green light into the Open Office."
                        : "Open Office: Use walls and hazards to clear the room.";
                help = "WASD move   /   LMB throw   /   RMB recall   /   R restart\n" + objective;
            }
            GUIStyle helpStyle = new GUIStyle(GUI.skin.box);
            helpStyle.fontSize = 18;
            helpStyle.fontStyle = FontStyle.Bold;
            helpStyle.alignment = TextAnchor.MiddleLeft;
            helpStyle.normal.textColor = Color.white;
            helpStyle.wordWrap = true;
            helpStyle.padding = new RectOffset(12, 12, 8, 8);

            GUI.Box(
                new Rect(15, Screen.height - 110, 600, 95),
                help,
                helpStyle
            ); if (game.playerHealth.IsDead || IsComplete)
            {
                string message = IsComplete
                    ? (ceoBoss ? "CEO defeated" : openOffice ? "Open Office cleared" : lobby ? "Lobby cleared" : HasRotatingTable ? "Meeting Room cleared" : "HR Office cleared")
                    : "Defeated";
                string action = IsComplete && !string.IsNullOrEmpty(nextSceneName)
                    ? (ceoBoss ? "Enter - Main Menu" : openOffice ? "Enter - CEO Office" : lobby ? "Enter - Open Office" : HasRotatingTable ? "Enter - Company Lobby" : "Enter - Meeting Room")
                    : "Press R to restart";
                GUIStyle resultStyle = new GUIStyle(GUI.skin.box);
                resultStyle.fontSize = 28;
                resultStyle.fontStyle = FontStyle.Bold;
                resultStyle.alignment = TextAnchor.MiddleCenter;
                resultStyle.richText = true;

                GUI.Box(
                    new Rect(Screen.width / 2f - 240, 40, 480, 110),
                    $"<color={(IsComplete ? "#FFD76A" : "#FF7777")}>{message}</color>\n" +
                    $"<size=20>{action}</size>",
                    resultStyle
                );
            }
        }
    }
}
