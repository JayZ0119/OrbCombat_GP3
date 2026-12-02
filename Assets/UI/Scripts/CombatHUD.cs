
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
            // HP sprite is aspect-fitted inside its 300 x 60 RectTransform.
            // Place the compact bar below the visible HP artwork, above ReloadStatus.
            rageRoot = MakeRect("RageBar", hpBar.transform, new Vector2(0, 0),
                new Vector2(.84f, 0), new Vector2(0, -12), new Vector2(0, 10));
            Panel("Border", rageRoot, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(.95f,.96f,.98f));
            Panel("Background", rageRoot, Vector2.zero, Vector2.one, new Vector2(2,2), new Vector2(-2,-2), new Color(.075f,.10f,.15f));
            var labelRect = MakeRect("RageLabel", rageRoot, Vector2.zero, new Vector2(.25f,1), new Vector2(4,1), new Vector2(-1,-1));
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
                rageCells[i] = Panel("Cell " + (i+1), rageRoot, new Vector2(left,0), new Vector2(right,1), new Vector2(1,5), new Vector2(-1,-5), Color.gray);
            }
        }

        public void UpdateRage(OrbController orb, bool alive)
        {
            if (!hpBar || !orb) return;
            if (!rageRoot) CreateRageBar();
            rageRoot.gameObject.SetActive(alive);
            if (!alive) return;
            int filled = Mathf.FloorToInt(10f * orb.RagePoints / Mathf.Max(1, orb.RageCapacity));
            rageLabel.text = orb.RageArmed ? $"{orb.RageTimeLeft:0.0}s" : orb.IsBurstBusy ? "BURST" : filled >= 10 ? "SPACE" : "RAGE";
            Color active = new Color(1f,.73f,.16f);
            for (int i = 0; i < 10; i++)
                rageCells[i].color = i < filled ? active : new Color(.25f,.28f,.34f);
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
            }
        }
    }
}
