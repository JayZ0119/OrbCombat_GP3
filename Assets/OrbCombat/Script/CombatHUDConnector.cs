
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
        if (combatHUD != null && orbController != null)
        {
            combatHUD.HideReloadStatus();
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

        // Update rage UI
        if (orbController != null)
        {
            combatHUD.UpdateRage(orbController, playerHealth == null || !playerHealth.IsDead);
        }
    }
}
