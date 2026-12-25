using System;
using UnityEngine;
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

        // The controller ray ignores triggers so that invisible room volumes
        // don't absorb clicks. Give 3D panels a query-only surface as well.
        internal static void AddRayCollider(GameObject face, XRSimpleInteractable target)
        {
            var surface = face.AddComponent<BoxCollider>();
            surface.excludeLayers = ~0;
            if (target) target.colliders.Add(surface);
        }

        internal static void RaySurface(GameObject face, XRSimpleInteractable target = null)
        {
            AddRayCollider(face, target);
            if (!target) return;
            var renderer = face.GetComponent<Renderer>();
            var normal = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(normal);
            var hover = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(hover);
            Color tint = new Color32(0, 138, 144, 255);
            hover.SetColor("_BaseColor", tint);
            hover.SetColor("_Color", tint);
            target.firstHoverEntered.AddListener(_ => renderer.SetPropertyBlock(hover));
            target.lastHoverExited.AddListener(_ => { if (renderer) renderer.SetPropertyBlock(normal); });
        }

        public static XRSimpleInteractable BindAction(GameObject button, Action action)
        {
            button.SetActive(false);
            var collider = button.GetComponent<BoxCollider>();
            collider.enabled = true;
            collider.isTrigger = true;
            var interactable = button.AddComponent<XRSimpleInteractable>();
            interactable.colliders.Add(collider);
            RaySurface(button, interactable);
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
