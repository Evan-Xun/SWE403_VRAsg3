using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Kitchen.Training
{
    // Both the Canvas quizzes and the 3D Western quiz use the same palette
    // and hold the selected answer until the player has seen the result.
    internal sealed class QuizFeedback
    {
        internal static readonly Color Gold = new Color32(255, 183, 33, 255);
        private static readonly Color Hover = new Color32(0, 102, 112, 255);
        private static readonly Color Correct = new Color32(21, 123, 67, 255);
        private static readonly Color Incorrect = new Color32(184, 43, 46, 255);
        private int selected;
        private bool correct;
        private float remaining;
        private System.Action submit;
        internal bool Showing => submit != null;

        internal bool TryShow(int index, bool right, System.Action onComplete)
        {
            if (Showing) return false;
            selected = index;
            correct = right;
            remaining = 1f;
            submit = onComplete;
            return true;
        }

        internal System.Action Advance(float elapsed)
        {
            if (!Showing) return null;
            remaining -= elapsed;
            if (remaining > 0f) return null;
            var action = submit;
            submit = null;
            return action;
        }

        internal (Color face, Color text, bool outlined) Style(int index, bool hovered)
        {
            if (Showing && index == selected)
                return (correct ? Correct : Incorrect, Color.white, false);
            if (!Showing && hovered)
                return (Hover, Color.white, true);
            return (WarmTrainingUi.Caramel, WarmTrainingUi.Ink, false);
        }
    }

    // Track actual pointers, not EventSystem.currentSelectedGameObject: the last
    // button clicked must not stay lit when both controllers have moved away.
    internal sealed class KitchenButton : Button
    {
        private readonly HashSet<int> hovering = new();
        private readonly HashSet<int> pressing = new();
        [SerializeField] private Text caption;
        [SerializeField] private Outline rim;
        [SerializeField] private Color surface, ink;
        private static bool reported;
        private QuizFeedback quiz;
        private int option;

        internal void SetQuiz(QuizFeedback feedback, int index)
        {
            quiz = feedback;
            option = index;
            Paint();
        }

        internal void Configure(Image background, Text text)
        {
            targetGraphic = background;
            transition = Transition.None;
            navigation = new Navigation { mode = Navigation.Mode.None };
            caption = text;
            surface = background.color;
            ink = text.color;
            rim = gameObject.AddComponent<Outline>();
            rim.effectColor = QuizFeedback.Gold;
            rim.effectDistance = new Vector2(4f, -4f);
            rim.enabled = false;
        }

        public override void OnPointerEnter(PointerEventData e)
        {
            base.OnPointerEnter(e);
            hovering.Add(e.pointerId);
            Paint();
            if (!reported && IsInteractable())
            {
                reported = true;
                Debug.Log("[KitchenXR] Button hover: " + caption.text);
            }
        }

        public override void OnPointerExit(PointerEventData e)
        {
            base.OnPointerExit(e);
            hovering.Remove(e.pointerId);
            Paint();
        }

        public override void OnPointerDown(PointerEventData e)
        {
            base.OnPointerDown(e);
            if (e.button == PointerEventData.InputButton.Left) pressing.Add(e.pointerId);
            Paint();
        }

        public override void OnPointerUp(PointerEventData e)
        {
            base.OnPointerUp(e);
            pressing.Remove(e.pointerId);
            Paint();
        }

        protected override void OnDisable()
        {
            hovering.Clear();
            pressing.Clear();
            Paint();
            base.OnDisable();
        }

        private void Paint()
        {
            if (!caption || !rim) return;
            bool hot = hovering.Count > 0 && IsInteractable();
            if (quiz != null)
            {
                var style = quiz.Style(option, hot);
                rim.enabled = style.outlined;
                targetGraphic.color = style.face;
                caption.color = style.text;
                return;
            }
            bool down = hot && pressing.Overlaps(hovering);
            rim.enabled = hot;
            targetGraphic.color = !hot ? surface : down ? new Color32(7, 46, 55, 255) : new Color32(0, 102, 112, 255);
            caption.color = hot ? Color.white : ink;
        }
    }
}
