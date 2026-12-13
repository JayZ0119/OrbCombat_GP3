
using UnityEngine;
using UnityEngine.UI;

namespace OrbCombat
{
    public class CombatHUD : MonoBehaviour
    {
        [Header("HUD Images")]
        [SerializeField] private Image reloadStatus;
        [SerializeField] private Image hpBar;

        [Header("Reload Sprites")]
        [SerializeField] private Sprite readySprite;
        [SerializeField] private Sprite waitSprite;

        [Header("HP Sprites")]
        [SerializeField] private Sprite hpFull;
        [SerializeField] private Sprite hpTwo;
        [SerializeField] private Sprite hpOne;
        [SerializeField] private Sprite hpEmpty;

        [Header("Rage Bar Layout")]
        [SerializeField, Min(0f)] private float rageGap = 4f;
        [SerializeField, Min(1f)] private float rageHeight = 22f;
        [SerializeField, Min(0f)] private float rageLeftInset = 0f;
        [SerializeField, Min(0f)] private float rageRightInset = 0f;

        private RectTransform rageRoot;
        private Image[] rageCells;
        private Text rageLabel;
        private Sprite rounded;
        private Texture2D roundedTexture;

        private Sprite RoundedSprite()
        {
            if (rounded) return rounded;
            const int n = 32;
            roundedTexture = new Texture2D(n, n, TextureFormat.RGBA32, false);
            roundedTexture.filterMode = FilterMode.Bilinear;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x - 15.5f) - 8f);
                    float dy = Mathf.Max(0f, Mathf.Abs(y - 15.5f) - 8f);
                    roundedTexture.SetPixel(x, y, new Color(1, 1, 1,
                        Mathf.Clamp01(8f - Mathf.Sqrt(dx * dx + dy * dy))));
                }
            roundedTexture.Apply();
            rounded = Sprite.Create(roundedTexture, new Rect(0, 0, n, n),
                new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(8, 8, 8, 8));
            return rounded;
        }

        private RectTransform MakeRect(string name, Transform parent, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = hpBar.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = min; rt.anchorMax = max;
            rt.offsetMin = offsetMin; rt.offsetMax = offsetMax;
            return rt;
        }

        private Image Panel(string name, Transform parent, Vector2 min, Vector2 max, Vector2 lo, Vector2 hi, Color color)
        {
            var rt = MakeRect(name, parent, min, max, lo, hi);
            var image = rt.gameObject.AddComponent<Image>();
            image.sprite = RoundedSprite(); image.type = Image.Type.Sliced;
            image.color = color; image.raycastTarget = false;
            return image;
        }

        private void CreateRageBar()
        {
            // Anchor to the HP rect's lower-left; size and position are updated
            // from the aspect-fitted HP image below.
            rageRoot = MakeRect("RageBar", hpBar.transform, Vector2.zero,
                Vector2.zero, Vector2.zero, Vector2.zero);
            AlignRageBar();
            Panel("Border", rageRoot, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(.95f, .96f, .98f));
            Panel("Background", rageRoot, Vector2.zero, Vector2.one, new Vector2(2, 2), new Vector2(-2, -2), new Color(.075f, .10f, .15f));
            var labelRect = MakeRect("RageLabel", rageRoot, Vector2.zero, new Vector2(.25f, 1), new Vector2(4, 1), new Vector2(-1, -1));
            rageLabel = labelRect.gameObject.AddComponent<Text>();
            rageLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            rageLabel.fontSize = 10; rageLabel.fontStyle = FontStyle.Bold;
            rageLabel.alignment = TextAnchor.MiddleCenter; rageLabel.color = Color.white;
            rageLabel.raycastTarget = false; rageLabel.resizeTextForBestFit = true;
            rageLabel.resizeTextMinSize = 7; rageLabel.resizeTextMaxSize = 10;
            rageCells = new Image[10];
            for (int i = 0; i < 10; i++)
            {
                float left = .25f + .73f * i / 10f;
                float right = .25f + .73f * (i + 1) / 10f;
                rageCells[i] = Panel("Cell " + (i + 1), rageRoot, new Vector2(left, 0), new Vector2(right, 1), new Vector2(1, 5), new Vector2(-1, -5), Color.gray);
            }
        }

        private void AlignRageBar()
        {
            if (!hpBar || !rageRoot) return;

            RectTransform hpRect = hpBar.rectTransform;
            Rect bounds = hpBar.GetPixelAdjustedRect();
            Sprite sprite = hpBar.overrideSprite ? hpBar.overrideSprite : hpBar.sprite;

            // Match the rectangle used by a preserve-aspect Simple/Filled Image.
            if (hpBar.preserveAspect && sprite && bounds.width > 0f && bounds.height > 0f &&
                sprite.rect.width > 0f && sprite.rect.height > 0f &&
                (hpBar.type == Image.Type.Simple || hpBar.type == Image.Type.Filled))
            {
                float aspect = sprite.rect.width / sprite.rect.height;
                if (bounds.width / bounds.height > aspect)
                {
                    float width = bounds.height * aspect;
                    bounds.x += (bounds.width - width) * hpRect.pivot.x;
                    bounds.width = width;
                }
                else
                {
                    float height = bounds.width / aspect;
                    bounds.y += (bounds.height - height) * hpRect.pivot.y;
                    bounds.height = height;
                }
            }

            Vector2 origin = hpRect.rect.min;
            float left = bounds.xMin - origin.x + rageLeftInset;
            // Preserve the original Rage Bar width (84% of the HP RectTransform).
            // Shift it to the left edge of the aspect-fitted HP image without stretching it.
            float widthOriginal = hpRect.rect.width * .84f;
            float right = left + Mathf.Max(1f, widthOriginal - rageRightInset);
            float top = bounds.yMin - origin.y - rageGap;
            rageRoot.offsetMin = new Vector2(left, top - rageHeight);
            rageRoot.offsetMax = new Vector2(right, top);
        }

        public void UpdateRage(OrbController orb, bool alive)
        {
            if (!hpBar || !orb) return;
            if (!rageRoot) CreateRageBar();
            rageRoot.gameObject.SetActive(alive);
            if (!alive) return;
            AlignRageBar();
            int filled = Mathf.FloorToInt(10f * orb.RagePoints / Mathf.Max(1, orb.RageCapacity));
            rageLabel.text = orb.RageArmed ? $"{orb.RageTimeLeft:0.0}s" : orb.IsBurstBusy ? "BURST" : filled >= 10 ? "SPACE" : "RAGE";
            Color active = new Color(1f, .73f, .16f);
            for (int i = 0; i < 10; i++)
                rageCells[i].color = i < filled ? active : new Color(.25f, .28f, .34f);
        }

        private void OnDestroy()
        {
            if (rounded) Destroy(rounded);
            if (roundedTexture) Destroy(roundedTexture);
        }

        public void HideReloadStatus()
        {
            if (reloadStatus) reloadStatus.enabled = false;
        }

        public void UpdateReload(
            bool flying,
            bool returning,
            float recoveryRemaining)
        {
            if (reloadStatus == null)
                return;

            bool waiting =
                flying || returning || recoveryRemaining > 0f;

            Sprite target = waiting ? waitSprite : readySprite;

            if (target != null && reloadStatus.sprite != target)
            {
                reloadStatus.sprite = target;
            }
        }

        public void UpdateHP(int currentHP)
        {
            if (hpBar == null)
                return;

            Sprite target;

            if (currentHP >= 3)
            {
                target = hpFull;
            }
            else if (currentHP == 2)
            {
                target = hpTwo;
            }
            else if (currentHP == 1)
            {
                target = hpOne;
            }
            else
            {
                target = hpEmpty;
            }

            if (target != null && hpBar.sprite != target)
            {
                hpBar.sprite = target;
                AlignRageBar();
            }
        }
    }
}
