using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace PhysioVR.Core
{
    static class Ui
    {
        static Font font;
        static Font Font => font != null ? font : font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        public static Canvas Canvas(string name, RenderMode mode, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = mode;
            return canvas;
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        /// <summary>Positions a rect in pixels from the parent's top-left corner.</summary>
        public static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }

        public static Text Text(Transform parent, string value, int size, TextAnchor anchor)
        {
            var text = Rect("Text", parent).gameObject.AddComponent<Text>();
            text.font = Font;
            text.fontSize = size;
            text.alignment = anchor;
            text.color = Color.white;
            text.text = value;
            return text;
        }

        public static Button Button(Transform parent, string label, Color color, UnityAction onClick)
        {
            var rect = Rect(label, parent);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(onClick);
            // No keyboard navigation: Space or Enter must never press Start by accident.
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            Stretch(Text(rect, label, 24, TextAnchor.MiddleCenter).rectTransform);
            return button;
        }
    }
}
