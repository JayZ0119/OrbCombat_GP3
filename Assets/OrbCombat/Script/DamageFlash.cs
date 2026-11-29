
using UnityEngine;
using OrbCombat;

public class DamageFlash : MonoBehaviour
{
    public PlayerHealth playerHealth;

    [Range(0f, 1f)]
    public float flashIntensity = 0.8f;

    public float flashDuration = 0.35f;

    private int previousHealth;
    private float flashTimer;
    private Texture2D vignetteTexture;

    private void Start()
    {
        if (playerHealth == null)
        {
            playerHealth = FindFirstObjectByType<PlayerHealth>();
        }

        if (playerHealth != null)
        {
            previousHealth = playerHealth.CurrentHealth;
        }

        CreateVignette();
    }

    private void Update()
    {
        if (playerHealth == null) return;

        int currentHealth = playerHealth.CurrentHealth;

        if (currentHealth < previousHealth)
        {
            flashTimer = flashDuration;
        }

        previousHealth = currentHealth;

        if (flashTimer > 0f)
        {
            flashTimer -= Time.unscaledDeltaTime;
        }
    }

    private void CreateVignette()
    {
        int size = 256;

        vignetteTexture = new Texture2D(
            size, size, TextureFormat.RGBA32, false);

        vignetteTexture.wrapMode = TextureWrapMode.Clamp;
        vignetteTexture.filterMode = FilterMode.Bilinear;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float nx = x / (float)(size - 1);
                float ny = y / (float)(size - 1);

                float edgeX = Mathf.Min(nx, 1f - nx);
                float edgeY = Mathf.Min(ny, 1f - ny);

                float edge = Mathf.Min(edgeX, edgeY);

                float alpha = 1f -
                    Mathf.SmoothStep(0f, 1f, edge / 0.25f);

                vignetteTexture.SetPixel(
                    x, y, new Color(1f, 0f, 0f, alpha));
            }
        }

        vignetteTexture.Apply();
    }

    private void OnGUI()
    {
        if (flashTimer <= 0f || vignetteTexture == null)
            return;

        float alpha = Mathf.Clamp01(
            flashTimer / flashDuration) * flashIntensity;

        Color originalColor = GUI.color;

        GUI.color = new Color(1f, 1f, 1f, alpha);

        GUI.DrawTexture(
            new Rect(0, 0, Screen.width, Screen.height),
            vignetteTexture,
            ScaleMode.StretchToFill);

        GUI.color = originalColor;
    }

    private void OnDestroy()
    {
        if (vignetteTexture != null)
        {
            Destroy(vignetteTexture);
        }
    }
}
