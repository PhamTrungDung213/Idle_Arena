using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AIArena.Editor
{
    /// <summary>
    /// Compact shared UI construction primitives for Editor prefab/scene builders so
    /// new modals, tabs, scroll areas, and HUD badges never bloat FantasyUIPrefabBuilder.
    /// </summary>
    public static class UiBuilderKit
    {
        public static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        public static void StretchFill(RectTransform rt, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        public static Image CreatePanel(string name, Transform parent, Color color, Sprite sprite = null, bool sliced = true)
        {
            var rt = CreateRect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            if (sprite != null)
            {
                img.sprite = sprite;
                img.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
            }
            return img;
        }

        public static TMP_Text CreateText(
            string name,
            Transform parent,
            TMP_FontAsset font,
            float size,
            Color color,
            TextAlignmentOptions align = TextAlignmentOptions.TopLeft,
            string initialText = "",
            bool richText = true,
            bool raycastTarget = false)
        {
            var rt = CreateRect(name, parent);
            var txt = rt.gameObject.AddComponent<TextMeshProUGUI>();
            txt.font = font;
            txt.fontSize = size;
            txt.color = color;
            txt.alignment = align;
            txt.richText = richText;
            txt.raycastTarget = raycastTarget;
            txt.text = initialText;
            return txt;
        }

        public static Button CreateTabButton(
            string name,
            Transform parent,
            TMP_FontAsset font,
            string label,
            Color bgColor,
            Color textColor,
            float fontSize = 11f,
            Sprite bgSprite = null)
        {
            var img = CreatePanel(name, parent, bgColor, bgSprite, sliced: bgSprite != null);
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            var txt = CreateText("Label", img.transform, font, fontSize, textColor, TextAlignmentOptions.Center, label);
            StretchFill(txt.rectTransform, 4f, 2f, 4f, 2f);
            txt.fontStyle = FontStyles.Bold;
            return btn;
        }

        /// <summary>
        /// Creates a masked vertical ScrollRect + Content container with auto-sizing VerticalLayoutGroup
        /// so text/cards never overflow at 640x640 or 1280x1280.
        /// </summary>
        public static ScrollRect CreateVerticalScrollArea(
            string name,
            Transform parent,
            out RectTransform contentRect,
            float padding = 6f,
            float spacing = 4f)
        {
            var rootRt = CreateRect(name, parent);
            var scroll = rootRt.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.scrollSensitivity = 24f;
            scroll.movementType = ScrollRect.MovementType.Clamped;

            var viewport = CreateRect("Viewport", rootRt);
            StretchFill(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();
            var vpImg = viewport.gameObject.AddComponent<Image>();
            vpImg.color = new Color(0f, 0f, 0f, 0.001f); // Catch scroll wheel without blocking visuals

            contentRect = CreateRect("Content", viewport);
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.anchoredPosition = Vector2.zero;
            contentRect.sizeDelta = new Vector2(0f, 0f);

            var vlg = contentRect.gameObject.AddComponent<VerticalLayoutGroup>();
            int pad = Mathf.RoundToInt(padding);
            vlg.padding = new RectOffset(pad, pad, pad, pad);
            vlg.spacing = spacing;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var csf = contentRect.gameObject.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = viewport;
            scroll.content = contentRect;
            return scroll;
        }
    }
}
