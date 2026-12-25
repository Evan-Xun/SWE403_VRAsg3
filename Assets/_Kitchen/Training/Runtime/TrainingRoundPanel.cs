using System;
using UnityEngine;
using UnityEngine.UI;

namespace Kitchen.Training
{
    /// <summary>A shared, world-space step and results display for the three training modules.</summary>
    public sealed class TrainingRoundPanel : MonoBehaviour
    {
        private Camera head;
        private PlazaLevelRouter router;
        private bool requestedVisible = true;
        private RectTransform canvas;
        private Text heading, body, status, hint;
        private Image headerBacking;
        private Button[] actionButtons;
        private Button helpButton, resetButton;
        private bool confirmPending;
        private bool hasHelp, hasReset;
        private Action confirmation;
        private string lastHint;
        private (string label, Action action)[] savedChoices = Array.Empty<(string, Action)>();

        public void Initialize(Camera camera, Action help, Action reset, Action retry, Action exit = null)
        {
            head = camera;
            router = FindFirstObjectByType<PlazaLevelRouter>();
            canvas = WarmTrainingUi.Canvas(transform, camera, "Training steps", new Vector2(660, 382), 20);
            WarmTrainingUi.Frame(canvas, WarmTrainingUi.Paper);
            headerBacking = WarmTrainingUi.Shape(canvas, "Recipe heading strip", new Vector2(0, 145),
                new Vector2(604, 58), WarmTrainingUi.OrangeWash);
            heading = WarmTrainingUi.Label(canvas, "Heading", new Vector2(0, 145), new Vector2(580, 51), 34, bold: true);
            WarmTrainingUi.Shape(canvas, "Drill status strip", new Vector2(0, 96), new Vector2(450, 31), WarmTrainingUi.Sage);
            status = WarmTrainingUi.Label(canvas, "Progress", new Vector2(0, 96), new Vector2(410, 30), 20, bold: true);
            body = WarmTrainingUi.Label(canvas, "Instruction", new Vector2(0, 25), new Vector2(598, 106), 26);
            body.alignment = TextAnchor.MiddleLeft;
            hint = WarmTrainingUi.Label(canvas, "Feedback", new Vector2(0, -45), new Vector2(592, 37), 20, bold: true,
                color: WarmTrainingUi.Spice);
            actionButtons = new Button[3];
            for (int i = 0; i < 3; i++)
                actionButtons[i] = WarmTrainingUi.Button(canvas, "", new Vector2((i - 1) * 202, -96), new Vector2(188, 48), null, i == 0);
            hasHelp = help != null;
            hasReset = reset != null;
            float spacing = exit == null ? 202 : 153;
            float start = exit == null ? -202 : -229.5f;
            var size = new Vector2(spacing - 14, 44);
            helpButton = WarmTrainingUi.Button(canvas, "Hint", new Vector2(start, -151), size, help);
            resetButton = WarmTrainingUi.Button(canvas, "Return props", new Vector2(start + spacing, -151), size, reset);
            WarmTrainingUi.Button(canvas, "Retry", new Vector2(start + 2 * spacing, -151), size,
                () => Confirm("Restart this round?", retry));
            if (exit != null)
                WarmTrainingUi.Button(canvas, "Return to plaza", new Vector2(start + 3 * spacing, -151), size,
                    () => Confirm("Leave this kitchen?", exit), fontSize: 19);
            Results(false);
            SetActions();
        }

        private void LateUpdate()
        {
            if (!head || !canvas) return;
            ApplyVisibility();
            WarmTrainingUi.Place(canvas, head.transform, new Vector3(-.365f, .24f, 1.18f), .00106f);
        }

        public void SetVisible(bool visible)
        {
            requestedVisible = visible;
            ApplyVisibility();
        }

        private void ApplyVisibility()
        {
            if (canvas) canvas.gameObject.SetActive(requestedVisible && (!router || !router.IsGameplayBlocked));
        }

        public void Show(string title, string progress, string instruction, string feedback, bool safety = false)
        {
            if (confirmPending) return;
            heading.text = title;
            headerBacking.color = safety ? WarmTrainingUi.Caramel : WarmTrainingUi.OrangeWash;
            status.text = progress;
            body.text = instruction;
            hint.text = feedback;
            lastHint = feedback;
        }

        public void SetActions(params (string label, Action action)[] choices)
        {
            savedChoices = choices;
            if (confirmPending) return;
            RenderActions(choices);
        }

        private void RenderActions((string label, Action action)[] choices)
        {
            for (int i = 0; i < actionButtons.Length; i++)
            {
                var button = actionButtons[i];
                button.onClick.RemoveAllListeners();
                bool shown = i < choices.Length;
                button.gameObject.SetActive(shown);
                if (!shown) continue;
                var choice = choices[i];
                button.GetComponentInChildren<Text>().text = choice.label;
                button.onClick.AddListener(() => choice.action?.Invoke());
            }
        }

        public void Results(bool shown)
        {
            helpButton.gameObject.SetActive(hasHelp && !shown);
            resetButton.gameObject.SetActive(hasReset && !shown);
        }

        public void Confirm(string text, Action action)
        {
            if (confirmPending) return;
            confirmation = action;
            confirmPending = true;
            RenderActions(new (string, Action)[]
            {
                ("Confirm", () => { var callback = confirmation; CloseConfirmation(); callback?.Invoke(); }),
                ("Cancel", CloseConfirmation)
            });
            hint.text = text;
        }

        private void CloseConfirmation()
        {
            confirmPending = false;
            confirmation = null;
            hint.text = lastHint;
            RenderActions(savedChoices);
        }
    }
}
