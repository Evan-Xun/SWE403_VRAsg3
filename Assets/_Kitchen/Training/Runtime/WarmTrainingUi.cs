using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Kitchen.Training
{
    internal static class WarmTrainingUi
    {
        internal static readonly Color Cream = new Color32(255, 245, 222, 255);
        internal static readonly Color Paper = new Color32(255, 251, 238, 255);
        internal static readonly Color Toast = new Color32(171, 105, 64, 255);
        internal static readonly Color Ink = new Color32(77, 45, 30, 255);
        internal static readonly Color Spice = new Color32(151, 64, 32, 255);
        internal static readonly Color Tangerine = new Color32(185, 72, 30, 255);
        internal static readonly Color Caramel = new Color32(244, 217, 170, 255);
        internal static readonly Color Sage = new Color32(224, 235, 198, 255);
        internal static readonly Color OrangeWash = new Color32(255, 221, 169, 255);
        private static Sprite rounded;

        internal static RectTransform Canvas(Transform parent, Camera camera, string name, Vector2 size, int order)
        {
            var item = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster),
                typeof(TrackedDeviceGraphicRaycaster));
            item.transform.SetParent(parent, false);
            var root = (RectTransform)item.transform;
            root.sizeDelta = size;
            var canvas = item.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            canvas.sortingOrder = order;
            return root;
        }

        internal static void Place(RectTransform card, Transform view, Vector3 offset, float scale)
        {
            card.SetPositionAndRotation(view.TransformPoint(offset), view.rotation);
            card.localScale = Vector3.one * scale;
        }

        internal static void Frame(RectTransform root, Color paper)
        {
            Vector2 size = root.sizeDelta;
            Shape(root, "Soft shadow", new Vector2(0, -12), size, new Color32(74, 42, 26, 135));
            Shape(root, "Wood rim", Vector2.zero, size, Toast);
            Shape(root, "Cream surface", Vector2.zero, size - new Vector2(16, 16), paper);
        }

        internal static Image Shape(RectTransform parent, string name, Vector2 pos, Vector2 size, Color color)
        {
            var item = Item(parent, name, pos, size, typeof(Image)).GetComponent<Image>();
            item.sprite = RoundedSprite();
            item.type = Image.Type.Sliced;
            item.color = color;
            item.raycastTarget = false;
            return item;
        }

        internal static Text Label(RectTransform parent, string name, Vector2 pos, Vector2 size, int px,
            string text = "", bool bold = false, Color? color = null)
        {
            var label = Item(parent, name, pos, size, typeof(Text)).GetComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = px;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.color = color ?? Ink;
            label.text = text;
            label.alignment = TextAnchor.MiddleCenter;
            label.raycastTarget = false;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 15;
            label.resizeTextMaxSize = px;
            return label;
        }

        internal static Button Button(RectTransform parent, string name, Vector2 pos, Vector2 size,
            Action action, bool primary = false, int fontSize = 23)
        {
            var image = Shape(parent, name, pos, size, primary ? Tangerine : Caramel);
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.highlightedColor = new Color32(255, 233, 203, 255);
            colors.pressedColor = new Color32(228, 187, 146, 255);
            colors.selectedColor = colors.normalColor;
            button.colors = colors;
            Label((RectTransform)image.transform, "Label", Vector2.zero, size - new Vector2(16, 6), fontSize,
                name, true, primary ? Paper : Ink);
            if (action != null) button.onClick.AddListener(() => action());
            return button;
        }

        private static GameObject Item(RectTransform parent, string name, Vector2 pos, Vector2 size, Type component)
        {
            var item = new GameObject(name, typeof(RectTransform), component);
            var rect = (RectTransform)item.transform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
            return item;
        }

        private static Sprite RoundedSprite()
        {
            if (rounded) return rounded;
            const int edge = 64;
            const float radius = 19f;
            var texture = new Texture2D(edge, edge, TextureFormat.RGBA32, false);
            texture.name = "Rounded kitchen card";
            texture.wrapMode = TextureWrapMode.Clamp;
            var pixels = new Color32[edge * edge];
            for (int y = 0; y < edge; y++)
                for (int x = 0; x < edge; x++)
                {
                    float dx = Mathf.Max(Mathf.Abs(x + .5f - edge * .5f) - (edge * .5f - radius), 0);
                    float dy = Mathf.Max(Mathf.Abs(y + .5f - edge * .5f) - (edge * .5f - radius), 0);
                    byte alpha = (byte)Mathf.RoundToInt(255 * Mathf.Clamp01(radius + .5f - Mathf.Sqrt(dx * dx + dy * dy)));
                    pixels[y * edge + x] = new Color32(255, 255, 255, alpha);
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            rounded = Sprite.Create(texture, new Rect(0, 0, edge, edge), new Vector2(.5f, .5f),
                100f, 0, SpriteMeshType.FullRect, new Vector4(20, 20, 20, 20));
            return rounded;
        }
    }
}
