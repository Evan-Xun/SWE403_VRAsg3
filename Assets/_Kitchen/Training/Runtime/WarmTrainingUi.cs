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
        internal static readonly Color Toast = new Color32(44, 94, 85, 255);
        internal static readonly Color Ink = new Color32(36, 65, 64, 255);
        internal static readonly Color Spice = new Color32(147, 57, 39, 255);
        internal static readonly Color Tangerine = new Color32(201, 70, 31, 255);
        internal static readonly Color Caramel = new Color32(255, 229, 177, 255);
        internal static readonly Color Sage = new Color32(203, 242, 220, 255);
        internal static readonly Color OrangeWash = new Color32(255, 221, 169, 255);
        private static Sprite rounded;
        private static Font thick, regular;
        private static Font Typeface(bool bold)
        {
            if(!thick) thick=Resources.Load<Font>("LittleChefs/Nunito-ExtraBold");
            if(!regular) regular=Resources.Load<Font>("LittleChefs/Nunito-Bold");
            var face=bold?thick:regular;
            return face?face:Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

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

        // Keep the instructions level. Looking up brings the text into focus
        // instead of pushing it further up the user's field of view.
        internal static void PlaceLevel(RectTransform card, Transform view, Vector3 offset, float scale)
        {
            var facing = Vector3.ProjectOnPlane(view.forward, Vector3.up);
            if (facing.sqrMagnitude < .001f) return;
            Quaternion yaw = Quaternion.LookRotation(facing, Vector3.up);
            Vector3 position = view.position + yaw * offset;
            card.SetPositionAndRotation(position, Quaternion.LookRotation(position - view.position, Vector3.up));
            card.localScale = Vector3.one * scale;
        }

        internal static void Frame(RectTransform root, Color paper)
        {
            Vector2 size = root.sizeDelta;
            Shape(root, "Soft shadow", new Vector2(0, -12), size, new Color32(74, 42, 26, 135));
            // Catch rays across the entire card. Later button graphics still take priority.
            Shape(root, "Wood rim", Vector2.zero, size, Toast).raycastTarget = true;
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
            label.font = Typeface(bold);
            label.fontSize = px;
            label.fontStyle = FontStyle.Normal;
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
            var button = image.gameObject.AddComponent<KitchenButton>();
            var caption = Label((RectTransform)image.transform, "Label", Vector2.zero, size - new Vector2(16, 6), fontSize,
                name, true, primary ? Paper : Ink);
            button.Configure(image, caption);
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
            const float radius = 25f;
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
                100f, 0, SpriteMeshType.FullRect, new Vector4(26, 26, 26, 26));
            return rounded;
        }
    }
}
