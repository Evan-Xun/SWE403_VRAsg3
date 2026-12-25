using UnityEngine;
using UnityEngine.UI;

namespace Kitchen.Training
{
    internal sealed class PlazaSessionPanel : MonoBehaviour
    {
        private PlazaLevelRouter router;
        private Camera view;
        private RectTransform welcome, toolbar, dialog;
        private Text title, message;
        private Button continueButton, pauseButton, exitButton, cancelButton, confirmButton;

        internal void Initialize(PlazaLevelRouter levelRouter, Camera camera)
        {
            router = levelRouter;
            view = camera;
            BuildWelcome();
            BuildToolbar();
            BuildDialog();
            router.ScreenChanged += Refresh;
            router.ActiveLevelChanged += OnLevelChanged;
            Refresh(router.Screen);
        }

        private void OnDestroy()
        {
            if (!router) return;
            router.ScreenChanged -= Refresh;
            router.ActiveLevelChanged -= OnLevelChanged;
        }

        private void OnLevelChanged(int _) => Refresh(router.Screen);

        private void LateUpdate()
        {
            if (!view) return;
            if (welcome.gameObject.activeSelf)
                PlaceInViewport(welcome, new Vector2(.5f, .5f), Vector2.zero, new Vector2(.58f, .62f), 1.45f);
            if (dialog.gameObject.activeSelf) WarmTrainingUi.Place(dialog, view.transform, new Vector3(0, .015f, 1.25f), .00128f);
            if (toolbar.gameObject.activeSelf)
                PlaceInViewport(toolbar, new Vector2(.977f, .968f), new Vector2(.5f, .5f), new Vector2(.175f, .084f), 1.11f);
        }

        // Compute the world-space card from its viewport bounds so the XR ray stays interactive
        // and the toolbar's outer corner stays fixed as the view size changes.
        private void PlaceInViewport(RectTransform card, Vector2 anchor, Vector2 corner, Vector2 limits, float distance)
        {
            Vector3 lowerLeft = view.ViewportToWorldPoint(new Vector3(0, 0, distance));
            Vector3 upperRight = view.ViewportToWorldPoint(new Vector3(1, 1, distance));
            Vector3 diagonal = view.transform.InverseTransformVector(upperRight - lowerLeft);
            Vector2 size = card.sizeDelta;
            float scale = Mathf.Min(diagonal.x * limits.x / size.x, diagonal.y * limits.y / size.y);
            Vector3 anchorPoint = view.ViewportToWorldPoint(new Vector3(anchor.x, anchor.y, distance));
            var offset = new Vector3(corner.x * size.x, corner.y * size.y, 0) * scale;
            card.SetPositionAndRotation(anchorPoint - view.transform.TransformVector(offset), view.transform.rotation);
            card.localScale = Vector3.one * scale;
        }

        private void BuildWelcome()
        {
            welcome = WarmTrainingUi.Canvas(transform, view, "Welcome panel", new Vector2(856, 460), 31);
            WarmTrainingUi.Frame(welcome, WarmTrainingUi.Paper);
            // An oven badge echoes the rounded appliances and warm cabinetry in the plaza.
            WarmTrainingUi.Shape(welcome, "Oven badge", new Vector2(0, 125), new Vector2(110, 101), WarmTrainingUi.OrangeWash);
            WarmTrainingUi.Shape(welcome, "Oven shell", new Vector2(0, 125), new Vector2(73, 67), WarmTrainingUi.Spice);
            WarmTrainingUi.Shape(welcome, "Oven window", new Vector2(0, 119), new Vector2(52, 32), WarmTrainingUi.Cream);
            WarmTrainingUi.Shape(welcome, "Oven handle", new Vector2(0, 129), new Vector2(31, 6), WarmTrainingUi.Toast);
            for (int i = -1; i <= 1; i++)
                WarmTrainingUi.Shape(welcome, "Oven dial", new Vector2(i * 16, 148), new Vector2(9, 9), WarmTrainingUi.Cream);
            WarmTrainingUi.Label(welcome, "Software name", new Vector2(0, 38), new Vector2(790, 85), 62, "VR Culinary Academy", true);
            WarmTrainingUi.Label(welcome, "Welcome copy", new Vector2(0, -44), new Vector2(720, 80), 31,
                "Let’s explore each kitchen, try a different cooking style, and learn how to stay safe.");
            WarmTrainingUi.Button(welcome, "Start", new Vector2(0, -139), new Vector2(245, 68), router.StartExploring, true, 32);
        }

        private void BuildToolbar()
        {
            toolbar = WarmTrainingUi.Canvas(transform, view, "Kitchen menu", new Vector2(272, 70), 24);
            WarmTrainingUi.Frame(toolbar, WarmTrainingUi.Paper);
            WarmTrainingUi.Button(toolbar, "Exit level", new Vector2(-61, 0), new Vector2(130, 49), router.RequestExit, false, 23);
            WarmTrainingUi.Button(toolbar, "Pause", new Vector2(68, 0), new Vector2(113, 49), router.Pause, true, 23);
        }

        private void BuildDialog()
        {
            dialog = WarmTrainingUi.Canvas(transform, view, "Kitchen dialog", new Vector2(730, 315), 30);
            WarmTrainingUi.Frame(dialog, WarmTrainingUi.Paper);
            WarmTrainingUi.Shape(dialog, "Dialog header", new Vector2(0, 95), new Vector2(668, 70), WarmTrainingUi.OrangeWash);
            title = WarmTrainingUi.Label(dialog, "Title", new Vector2(0, 95), new Vector2(625, 62), 39, bold: true);
            message = WarmTrainingUi.Label(dialog, "Message", new Vector2(0, 10), new Vector2(625, 84), 26);
            continueButton = WarmTrainingUi.Button(dialog, "Continue", new Vector2(-218, -86), new Vector2(204, 58), router.Resume, true);
            pauseButton = WarmTrainingUi.Button(dialog, "Pause here", new Vector2(0, -86), new Vector2(204, 58), router.Pause);
            exitButton = WarmTrainingUi.Button(dialog, "Exit level", new Vector2(218, -86), new Vector2(204, 58), router.RequestExit);
            cancelButton = WarmTrainingUi.Button(dialog, "Cancel", new Vector2(-115, -86), new Vector2(211, 58), router.CancelExit);
            confirmButton = WarmTrainingUi.Button(dialog, "Exit to lobby", new Vector2(115, -86), new Vector2(211, 58), router.ReturnToPlaza, true);
        }

        private void Refresh(PlazaScreen screen)
        {
            bool doorway = screen == PlazaScreen.Doorway;
            bool paused = screen == PlazaScreen.Paused;
            bool confirm = screen == PlazaScreen.ConfirmExit;
            welcome.gameObject.SetActive(screen == PlazaScreen.Welcome);
            toolbar.gameObject.SetActive(screen == PlazaScreen.Exploring && router.ActiveLevelId != 0);
            dialog.gameObject.SetActive(doorway || paused || confirm);
            continueButton.gameObject.SetActive(doorway || paused);
            pauseButton.gameObject.SetActive(doorway);
            exitButton.gameObject.SetActive(doorway || paused);
            cancelButton.gameObject.SetActive(confirm);
            confirmButton.gameObject.SetActive(confirm);
            Move(continueButton, doorway ? -218 : -115);
            Move(exitButton, doorway ? 218 : 115);
            continueButton.GetComponentInChildren<Text>(true).text = doorway ? "Back to kitchen" : "Continue";
            title.text = confirm ? "Leave this kitchen?" : doorway ? "You left the kitchen" : "Training paused";
            message.text = confirm ? "Your progress and score for this round will be cleared." : doorway ?
                "Return to keep cooking, pause here, or exit this round." : "Your progress is ready when you are.";
            LateUpdate();
        }

        private static void Move(Button button, float x)
        {
            var rect = (RectTransform)button.transform;
            rect.anchoredPosition = new Vector2(x, rect.anchoredPosition.y);
        }
    }
}
