using UnityEngine;

namespace SeventysCameraSettingsMod
{
    /// <summary>Colors, fonts and the few runtime sprites used by the panel.</summary>
    public static class UiTheme
    {
        public static readonly Color Window = Hex("#101419F7");
        public static readonly Color Surface = Hex("#171D25");
        public static readonly Color SurfaceHover = Hex("#202834");
        public static readonly Color SurfaceActive = Hex("#1D2A33");
        public static readonly Color Border = Hex("#2A3441");
        public static readonly Color Text = Hex("#E8EDF2");
        public static readonly Color Muted = Hex("#8A97A6");
        public static readonly Color Accent = Hex("#59E1FF");
        public static readonly Color AccentDim = Hex("#1E4B57");
        public static readonly Color Good = Hex("#7CF59B");
        public static readonly Color Danger = Hex("#FF6B7A");
        public static readonly Color Chip = Hex("#1B222B");

        static Font regularFont;
        static Font monoFont;
        static Sprite roundedSprite;
        static Sprite circleSprite;

        public static Font RegularFont
        {
            get
            {
                if (regularFont == null)
                {
                    regularFont = CreateFont(new string[] { "Segoe UI", "Tahoma", "Arial" });
                }
                return regularFont;
            }
        }

        public static Font MonoFont
        {
            get
            {
                if (monoFont == null)
                {
                    monoFont = CreateFont(new string[] { "Cascadia Mono", "Consolas", "Courier New", "Arial" });
                }
                return monoFont;
            }
        }

        public static Sprite RoundedSprite
        {
            get
            {
                if (roundedSprite == null)
                {
                    roundedSprite = CreateRoundedSprite(64, 14, true);
                }
                return roundedSprite;
            }
        }

        public static Sprite CircleSprite
        {
            get
            {
                if (circleSprite == null)
                {
                    circleSprite = CreateRoundedSprite(64, 31, false);
                }
                return circleSprite;
            }
        }

        public static Color Hex(string hex)
        {
            Color color;
            if (ColorUtility.TryParseHtmlString(hex, out color))
            {
                return color;
            }
            return Color.magenta;
        }

        static Font CreateFont(string[] names)
        {
            try
            {
                Font font = Font.CreateDynamicFontFromOSFont(names, 16);
                if (font != null)
                {
                    return font;
                }
            }
            catch
            {
                // fall through to the built-in font
            }

            try
            {
                return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            catch
            {
                try
                {
                    return Resources.GetBuiltinResource<Font>("Arial.ttf");
                }
                catch
                {
                    return null;
                }
            }
        }

        static Sprite CreateRoundedSprite(int size, int radius, bool sliced)
        {
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.name = sliced ? "SCSM Rounded" : "SCSM Circle";
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.hideFlags = HideFlags.HideAndDontSave;

            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;
            float inner = half - radius;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = Mathf.Abs(x + 0.5f - half) - inner;
                    float py = Mathf.Abs(y + 0.5f - half) - inner;
                    float outside = Mathf.Sqrt(Mathf.Max(px, 0f) * Mathf.Max(px, 0f) + Mathf.Max(py, 0f) * Mathf.Max(py, 0f));
                    float inside = Mathf.Min(Mathf.Max(px, py), 0f);
                    float distance = outside + inside - radius;
                    float alpha = Mathf.Clamp01(0.5f - distance);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();

            Vector4 border = sliced ? new Vector4(radius, radius, radius, radius) : Vector4.zero;
            Sprite sprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                border);
            sprite.name = texture.name;
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
    }
}
