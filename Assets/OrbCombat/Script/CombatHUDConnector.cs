
using UnityEngine;
using OrbCombat;

public class CombatHUDConnector : MonoBehaviour
{
    public CombatHUD combatHUD;
    public PlayerHealth playerHealth;
    public OrbController orbController;

    private void Start()
    {
        if (combatHUD == null)
        {
            combatHUD = GetComponent<CombatHUD>();
        }

        if (playerHealth == null)
        {
            playerHealth = FindFirstObjectByType<PlayerHealth>();
        }

        if (orbController == null)
        {
            orbController = FindFirstObjectByType<OrbController>();
        }
    }

    private void LateUpdate()
    {
        if (combatHUD == null) return;

        // Update player health UI
        if (playerHealth != null)
        {
            combatHUD.UpdateHP(playerHealth.CurrentHealth);
        }

        // Update orb status UI
        if (orbController != null)
        {
            combatHUD.UpdateRage(orbController, playerHealth == null || !playerHealth.IsDead);
            bool flying = orbController.IsFlying;

            bool returning =
                flying && orbController.IsReturning;

            bool recovering =
                orbController.Visual != null &&
                !orbController.Visual.gameObject.activeSelf;

            combatHUD.UpdateReload(
                flying,
                returning,
                recovering ? 1f : 0f
            );
        }
    }
}
