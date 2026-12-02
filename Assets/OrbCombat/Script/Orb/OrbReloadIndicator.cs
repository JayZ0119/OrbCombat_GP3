using UnityEngine;
using UnityEngine.UI;

namespace OrbCombat
{
    internal sealed class OrbReloadIndicator
    {
        private const float Width = 146f;
        private const float Height = 40f;
        private readonly GameObject overlay;
        private readonly RectTransform panel;
        private readonly RectTransform fill;
        private readonly Text label;
        private int displayedTenths = -1;

        public OrbReloadIndicator()
        {
            overlay = new GameObject("Player reload overlay", typeof(RectTransform), typeof(Canvas));
            var canvas = overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

            panel = AddRect(overlay.transform, "Reload panel", Vector2.zero, new Vector2(Width, Height));
            panel.pivot = new Vector2(0.5f, 0f);
            AddImage(panel, new Color(0.07f, 0.08f, 0.11f, 0.98f));

            var track = AddRect(panel, "Progress track", new Vector2(7f, 6f), new Vector2(Width - 14f, 7f));
            AddImage(track, new Color(0.3f, 0.26f, 0.16f));
            fill = AddRect(track, "Progress fill", Vector2.zero, new Vector2(0f, 7f));
            AddImage(fill, new Color(1f, 0.81f, 0.18f));

            var text = AddRect(panel, "Loading countdown", new Vector2(0f, 14f), new Vector2(Width, 24f));
            label = text.gameObject.AddComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 18;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = new Color(1f, 0.95f, 0.78f);
            label.raycastTarget = false;
        }

        public void Show(Camera camera, Vector3 position, float remaining, float duration)
        {
            Vector3 screen = camera.WorldToScreenPoint(position + Vector3.up * 1.65f);
            if (screen.z <= 0f)
            {
                Hide();
                return;
            }

            float scale = Mathf.Max(1f, Screen.height / 1080f);
            float halfWidth = Width * scale * 0.5f;
            panel.localScale = Vector3.one * scale;
            panel.anchoredPosition = new Vector2(
                Mathf.Clamp(screen.x, halfWidth, Screen.width - halfWidth),
                Mathf.Clamp(screen.y + 10f * scale, 4f, Screen.height - Height * scale - 4f));
            fill.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,
                (Width - 14f) * Mathf.Clamp01(1f - remaining / duration));

            int tenths = Mathf.CeilToInt(remaining * 10f);
            if (tenths != displayedTenths)
            {
                displayedTenths = tenths;
                label.text = $"loading  {tenths / 10f:0.0}s";
            }

            panel.gameObject.SetActive(true);
        }

        public void Hide()
        {
            if (panel && panel.gameObject.activeSelf) panel.gameObject.SetActive(false);
        }

        public void Destroy()
        {
            if (overlay) Object.Destroy(overlay);
        }

        private static RectTransform AddRect(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.zero;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static void AddImage(RectTransform rect, Color color)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
        }
    }
}
