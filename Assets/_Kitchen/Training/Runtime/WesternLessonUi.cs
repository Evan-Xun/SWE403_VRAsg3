using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Kitchen.Training
{
    internal static class WesternLessonUi
    {
        private static Font WorldFont => Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        public static Material MakeTextMaterial()
        {
            var font = WorldFont;
            const string letters = " ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789.,'-?:!/•";
            font.RequestCharactersInTexture(letters, 64, FontStyle.Normal);
            return new Material(Resources.Load<Shader>("KitchenDrillWorldText")) { mainTexture = font.material.mainTexture };
        }

        public static GameObject CreateEntrance(Transform approach, Vector3 position, string actionName,
            string title, string subtitle, Material lettering, Action enter)
        {
            var kiosk = new GameObject(title);
            kiosk.transform.SetParent(approach, false);
            kiosk.transform.SetLocalPositionAndRotation(position, Quaternion.Euler(0f, 12f, 0f));

            var face = GameObject.CreatePrimitive(PrimitiveType.Cube);
            face.name = actionName;
            face.transform.SetParent(kiosk.transform, false);
            face.transform.localScale = new Vector3(.81f, .42f, .047f);
            var tint = new MaterialPropertyBlock();
            var background = new Color(.085f, .16f, .20f);
            tint.SetColor("_BaseColor", background);
            tint.SetColor("_Color", background);
            var renderer = face.GetComponent<Renderer>();
            renderer.SetPropertyBlock(tint);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            BindAction(face, enter);

            var ink = new Color(.98f, .94f, .83f);
            AddText(kiosk.transform, "Lesson title", title, new Vector3(0, .078f, -.026f), .010f, ink, lettering);
            AddText(kiosk.transform, "Lesson entry instructions", subtitle + "\nTouch and select to enter",
                new Vector3(0, -.072f, -.026f), .0067f, ink, lettering);
            return kiosk;
        }

        public static XRSimpleInteractable BindAction(GameObject button, Action action)
        {
            button.SetActive(false);
            var collider = button.GetComponent<BoxCollider>();
            collider.enabled = true;
            collider.isTrigger = true;
            var interactable = button.AddComponent<XRSimpleInteractable>();
            interactable.colliders.Add(collider);
            interactable.selectEntered.AddListener(_ => action());
            button.SetActive(true);
            return interactable;
        }

        public static TextMesh AddText(Transform parent, string title, string text, Vector3 at, float size, Color color,
            Material material)
        {
            var label = new GameObject(title).AddComponent<TextMesh>();
            label.transform.SetParent(parent, false);
            label.transform.localPosition = at;
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.font = WorldFont;
            label.fontSize = 64;
            label.characterSize = size;
            label.color = color;
            label.text = text;
            label.GetComponent<MeshRenderer>().sharedMaterial = material;
            return label;
        }
    }
}
