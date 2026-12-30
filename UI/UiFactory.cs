using UnityEngine;
using UnityEngine.UI;

namespace SeventysCameraSettingsMod
{
    /// <summary>Thin helpers for building UGUI objects from code.</summary>
    public static class UiFactory
    {
        public static RectTransform Rect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.localScale = Vector3.one;
            return rect;
        }

        public static Image AddImage(RectTransform rect, Color color, bool rounded, bool raycast)
        {
            Image image = rect.gameObject.AddComponent<Image>();
            if (rounded)
            {
                image.sprite = UiTheme.RoundedSprite;
                image.type = Image.Type.Sliced;
            }
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        public static Text AddText(RectTransform rect, string content, int size, Color color, TextAnchor anchor, bool mono, FontStyle style)
        {
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = mono ? UiTheme.MonoFont : UiTheme.RegularFont;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.text = content;
            text.alignment = anchor;
            text.raycastTarget = false;
            text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        public static Text AddText(RectTransform rect, string content, int size, Color color, TextAnchor anchor)
        {
            return AddText(rect, content, size, color, anchor, false, FontStyle.Normal);
        }

        public static void Stretch(RectTransform rect, float left, float top, float right, float bottom)
        {
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        public static void Stretch(RectTransform rect)
        {
            Stretch(rect, 0f, 0f, 0f, 0f);
        }

        public static void TopRect(RectTransform rect, float left, float top, float right, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = new Vector2(left, -top - height);
            rect.offsetMax = new Vector2(-right, -top);
        }

        public static void TopLeft(RectTransform rect, float left, float top, float width, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(left, -top);
            rect.sizeDelta = new Vector2(width, height);
        }

        public static void TopRight(RectTransform rect, float right, float top, float width, float height)
        {
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-right, -top);
            rect.sizeDelta = new Vector2(width, height);
        }

        public static void BottomLeft(RectTransform rect, float left, float bottom, float width, float height)
        {
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 0f);
            rect.pivot = new Vector2(0f, 0f);
            rect.anchoredPosition = new Vector2(left, bottom);
            rect.sizeDelta = new Vector2(width, height);
        }

        public static void BottomRight(RectTransform rect, float right, float bottom, float width, float height)
        {
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(1f, 0f);
            rect.anchoredPosition = new Vector2(-right, bottom);
            rect.sizeDelta = new Vector2(width, height);
        }

        public static Button AddButton(RectTransform rect, string label, int fontSize, Color normal, Color hover, Color pressed, Color textColor)
        {
            Image background = AddImage(rect, Color.white, true, true);
            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.transition = Selectable.Transition.ColorTint;

            ColorBlock colors = button.colors;
            colors.normalColor = normal;
            colors.highlightedColor = hover;
            colors.pressedColor = pressed;
            colors.selectedColor = normal;
            colors.disabledColor = new Color(normal.r, normal.g, normal.b, normal.a * 0.4f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            button.colors = colors;

            RectTransform textRect = Rect("Label", rect);
            Stretch(textRect, 8f, 0f, 8f, 0f);
            AddText(textRect, label, fontSize, textColor, TextAnchor.MiddleCenter, false, FontStyle.Bold);

            return button;
        }

        public static Button AddButton(RectTransform rect, string label, Color normal, Color hover, Color pressed, Color textColor)
        {
            return AddButton(rect, label, 11, normal, hover, pressed, textColor);
        }

        public static Text AddWrappedText(RectTransform rect, string content, int size, Color color, TextAnchor anchor, bool mono)
        {
            Text text = AddText(rect, content, size, color, anchor, mono, FontStyle.Normal);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        public static void AddOutline(RectTransform rect, Color color, float distance)
        {
            Outline outline = rect.gameObject.AddComponent<Outline>();
            outline.effectColor = color;
            outline.effectDistance = new Vector2(distance, -distance);
            outline.useGraphicAlpha = true;
        }
    }
}
