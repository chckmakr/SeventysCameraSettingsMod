using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SeventysCameraSettingsMod
{
    /// <summary>A rounded on/off switch with an animated knob.</summary>
    public class PillToggle : MonoBehaviour, IPointerClickHandler
    {
        public bool Value { get; private set; }
        public event Action<bool> Changed;

        RectTransform knob;
        Image track;
        Text stateText;
        Color onColor;
        Color offColor;
        float offX;
        float onX;
        float targetX;
        Color targetColor;

        public void Init(RectTransform knobRect, Image trackImage, Text state, Color trackOn, Color trackOff, float knobOffX, float knobOnX)
        {
            knob = knobRect;
            track = trackImage;
            stateText = state;
            onColor = trackOn;
            offColor = trackOff;
            offX = knobOffX;
            onX = knobOnX;
            targetX = offX;
            targetColor = offColor;
        }

        public void SetValue(bool value, bool notify)
        {
            Value = value;
            targetX = value ? onX : offX;
            targetColor = value ? onColor : offColor;
            if (stateText != null)
            {
                stateText.text = value ? "ON" : "OFF";
                stateText.color = value ? UiTheme.Accent : UiTheme.Muted;
            }

            if (notify)
            {
                Action<bool> handler = Changed;
                if (handler != null)
                {
                    handler(value);
                }
            }
        }

        public void SetValueSilent(bool value)
        {
            SetValue(value, false);
            if (knob != null)
            {
                knob.anchoredPosition = new Vector2(targetX, knob.anchoredPosition.y);
            }
            if (track != null)
            {
                Color color = targetColor;
                color.a = track.color.a;
                track.color = color;
            }
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            SetValue(!Value, true);
        }

        void Update()
        {
            if (knob == null || track == null)
            {
                return;
            }

            float t = 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime);
            Vector2 position = knob.anchoredPosition;
            position.x = Mathf.Lerp(position.x, targetX, t);
            knob.anchoredPosition = position;

            Color color = track.color;
            color = Color.Lerp(color, targetColor, t);
            color.a = targetColor.a;
            track.color = color;
        }
    }

    /// <summary>One selectable player in the cast list.</summary>
    public class PlayerRow : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public int Index;

        CameraUI owner;
        Image background;
        Text nameText;
        Text chipText;
        bool selected;
        bool hovered;

        public void Init(CameraUI ui, Image bg, Text name, Text chip)
        {
            owner = ui;
            background = bg;
            nameText = name;
            chipText = chip;
            Paint();
        }

        public void SetLabel(string label)
        {
            if (nameText != null)
            {
                nameText.text = label;
            }
        }

        public void SetChip(string label, Color color)
        {
            if (chipText != null)
            {
                chipText.text = label;
                chipText.color = color;
            }
        }

        public void SetSelected(bool value)
        {
            selected = value;
            Paint();
        }

        void Paint()
        {
            if (background == null)
            {
                return;
            }
            background.color = selected ? UiTheme.SurfaceActive : (hovered ? UiTheme.SurfaceHover : UiTheme.Surface);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (owner != null)
            {
                owner.SelectCastRow(Index);
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            hovered = true;
            Paint();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
            Paint();
        }
    }

    /// <summary>One segment in the tab bar.</summary>
    public class TabItem : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public int Index;
        CameraUI owner;
        Image background;
        Text label;
        bool selected;

        public void Init(CameraUI ui, int index, Image bg, Text text)
        {
            owner = ui;
            Index = index;
            background = bg;
            label = text;
            SetSelected(false);
        }

        public void SetSelected(bool value)
        {
            selected = value;
            if (background != null)
            {
                background.color = value ? UiTheme.SurfaceActive : Color.clear;
            }
            if (label != null)
            {
                label.color = value ? UiTheme.Accent : UiTheme.Muted;
                label.fontStyle = value ? FontStyle.Bold : FontStyle.Normal;
            }
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (owner != null)
            {
                owner.SelectTab(Index);
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!selected && background != null)
            {
                background.color = UiTheme.SurfaceHover;
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (!selected && background != null)
            {
                background.color = Color.clear;
            }
        }
    }

    /// <summary>Moves the window and remembers where it was left.</summary>
    public class WindowDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public RectTransform Window;
        public RectTransform CanvasRect;
        public Canvas Canvas;

        public void OnBeginDrag(PointerEventData eventData)
        {
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (Window == null || CanvasRect == null)
            {
                return;
            }

            float scale = Canvas != null ? Canvas.scaleFactor : (CanvasRect.localScale.x);
            Vector2 position = Window.anchoredPosition + eventData.delta / Mathf.Max(scale, 0.01f);

            float halfW = Window.rect.width;
            float halfH = Window.rect.height * 0.5f;
            float canvasW = CanvasRect.rect.width;
            float canvasH = CanvasRect.rect.height;

            // Anchored at the right edge, pivoted right-centre.
            position.x = Mathf.Clamp(position.x, -(canvasW - halfW - 12f), -12f);
            position.y = Mathf.Clamp(position.y, -(canvasH * 0.5f - halfH - 12f), canvasH * 0.5f - halfH - 12f);
            Window.anchoredPosition = position;
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (Window == null)
            {
                return;
            }
            ModConfig.Data.windowX = Window.anchoredPosition.x;
            ModConfig.Data.windowY = Window.anchoredPosition.y;
            ModConfig.MarkDirty();
        }
    }
}
