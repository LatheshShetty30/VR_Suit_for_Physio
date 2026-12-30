using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace PhysioVR.Core
{
    static class Ui
    {
        public static readonly Color Grey = new Color(0.30f, 0.32f, 0.36f), Blue = new Color(0.13f, 0.45f, 0.65f),
            Green = new Color(0.13f, 0.50f, 0.25f), Amber = new Color(0.55f, 0.40f, 0.05f), Red = new Color(0.70f, 0.12f, 0.12f);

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

        public static RectTransform Area(string name, Transform parent, float x, float y, float width, float height)
        {
            var rect = Rect(name, parent);
            Place(rect, x, y, width, height);
            return rect;
        }

        public static Text Text(Transform parent, string value, int size, TextAnchor anchor)
        {
            var text = Rect("Text", parent).gameObject.AddComponent<Text>();
            text.font = Font;
            text.fontSize = size;
            text.alignment = anchor;
            text.color = Color.white;
            text.supportRichText = false; // names and notes are shown as typed
            text.text = value;
            return text;
        }

        public static Text Label(Transform parent, float x, float y, float width, float height, string value, int size = 18)
        {
            var text = Text(parent, value, size, TextAnchor.UpperLeft);
            Place(text.rectTransform, x, y, width, height);
            text.raycastTarget = false;
            return text;
        }

        public static Button Button(Transform parent, float x, float y, float width, float height, string label,
            Color color, UnityAction onClick, int size = 18)
        {
            var rect = Rect(label, parent);
            Place(rect, x, y, width, height);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(onClick);
            // No keyboard navigation: Space or Enter must never press Start by accident.
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            var text = Text(rect, label, size, TextAnchor.MiddleCenter);
            text.raycastTarget = false;
            Stretch(text.rectTransform);
            return button;
        }

        public static void Caption(Button button, string text) => button.GetComponentInChildren<Text>().text = text;

        public static InputField Field(Transform parent, float x, float y, float width, float height,
            InputField.ContentType type = InputField.ContentType.Standard, int limit = 0)
        {
            var rect = Rect("Field", parent);
            Place(rect, x, y, width, height);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0.92f, 0.93f, 0.95f);

            var text = Text(rect, "", 18, TextAnchor.MiddleLeft);
            text.color = Color.black;
            Stretch(text.rectTransform);
            text.rectTransform.offsetMin = new Vector2(8, 0);
            text.rectTransform.offsetMax = new Vector2(-8, 0);

            var field = rect.gameObject.AddComponent<InputField>();
            field.targetGraphic = image;
            field.textComponent = text;
            field.contentType = type;
            field.characterLimit = limit;
            field.navigation = new Navigation { mode = Navigation.Mode.None };
            return field;
        }
    }
}
