using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Kitchen.Training
{
    internal enum WesternLesson { Chicken, GasDrill, TomatoPasta }
    public enum PlazaScreen { Welcome, Exploring, Paused, Doorway, ConfirmExit }

    /// <summary>Keeps the plaza and player loaded while the selected training module changes.</summary>
    [DisallowMultipleComponent]
    public sealed class PlazaLevelRouter : MonoBehaviour
    {
        [SerializeField] private Transform head;
        [SerializeField] private PlazaLocomotion locomotion;
        [SerializeField] private Transform plazaSpawn;
        [SerializeField] private KitchenPortal[] portals;

        [SerializeField] private KitchenLevel residentChinese;
        private KitchenPortal desired;
        private KitchenPortal failed;
        private KitchenLevel active;
        private Scene loaded;
        private bool transitioning;
        private bool retry;
        private bool wasInside;
        private Pose lastInside;
        private bool hasInsidePose;
        private PlazaScreen exitReturnScreen;
        private PlazaControllerInput[] controllers;
        private bool clockPaused;
        private float runningTimeScale;
        private bool audioWasPaused;
        private GameObject gasDrillEntrance, pastaEntrance;
        private Material westernEntranceText;
        internal WesternLesson SelectedWesternLesson { get; private set; }
        internal bool IsWesternGasDrill => SelectedWesternLesson == WesternLesson.GasDrill;
        internal Transform PlayerHead => head;
        private bool HasSelectedLesson => SelectedWesternLesson != WesternLesson.Chicken;

        public KitchenLevel ActiveLevel => active;
        public int ActiveLevelId => active != null ? active.LevelId : 0;
        public bool CanAdvance => active != null && !IsWesternGasDrill && FindPortal(active.LevelId + 1) != null;
        public PlazaScreen Screen { get; private set; } = PlazaScreen.Welcome;
        public bool IsGameplayBlocked => Screen != PlazaScreen.Exploring;
        public event Action<int> ActiveLevelChanged;
        public event Action<PlazaScreen> ScreenChanged;

        private void Start()
        {
            controllers = locomotion.GetComponentsInChildren<PlazaControllerInput>(true);
            var ui = gameObject.AddComponent<PlazaSessionPanel>();
            ui.Initialize(this, head.GetComponent<Camera>());
            SetScreen(PlazaScreen.Welcome);
            var western = FindPortal(2);
            if (western && western.Approach)
            {
                westernEntranceText = WesternLessonUi.MakeTextMaterial();
                gasDrillEntrance = WesternLessonUi.CreateEntrance(western.Approach, new Vector3(-1.33f, 1.38f, -.38f),
                    "Start gas leak drill", "GAS LEAK DRILL", "Opening shift", westernEntranceText,
                    () => TryStartWesternLesson(WesternLesson.GasDrill));
                pastaEntrance = WesternLessonUi.CreateEntrance(western.Approach, new Vector3(-2.25f, 1.38f, -.51f),
                    "Start tomato pasta", "TOMATO PASTA", "Cooking lesson", westernEntranceText,
                    () => TryStartWesternLesson(WesternLesson.TomatoPasta));
            }
#if UNITY_EDITOR
            if (!Application.isBatchMode && locomotion.TryGetComponent<Unity.XR.CoreUtils.XROrigin>(out var rig))
                gameObject.AddComponent<PlazaDesktopXr>().Initialize(this, rig);
#endif
        }

        private void OnDestroy()
        {
            if (westernEntranceText) Destroy(westernEntranceText);
        }

        private void TryStartWesternLesson(WesternLesson lesson)
        {
            var western = FindPortal(2);
            if (IsGameplayBlocked || !head || !locomotion || transitioning || HasSelectedLesson || active || !western ||
                !Application.CanStreamedLevelBeLoaded(western.ScenePath)) return;
            SelectedWesternLesson = lesson;
            desired = western;
            failed = null;
            StartCoroutine(ChangeModule());
        }

        internal void PlaceWesternLessonPlayer(Transform destination)
        {
            if (HasSelectedLesson && locomotion) locomotion.PlaceAt(destination);
        }

        private void OnDisable()
        {
            RestoreClock();
            if (locomotion) locomotion.ControlsEnabled = true;
            if (controllers == null) return;
            foreach (var controller in controllers)
                if (controller) controller.SetWorldInteractionEnabled(true);
        }

        private void Update()
        {
            if (!head) return;
            if (gasDrillEntrance && gasDrillEntrance.activeSelf == HasSelectedLesson)
            {
                gasDrillEntrance.SetActive(!HasSelectedLesson);
                pastaEntrance.SetActive(!HasSelectedLesson);
            }
            if (IsGameplayBlocked || transitioning) return;
            // The gas report point lies outside the room; selected western lessons retain their round until explicit exit.
            if (HasSelectedLesson)
            {
                if (retry) StartCoroutine(ChangeModule());
                return;
            }
            Vector3 at = head.position;
            if (active)
            {
                var room = FindPortal(active.LevelId);
                bool inside = room.IsInside(at) && !room.HasReachedExit(at);
                if (active == residentChinese && active.ContentRoot.GetComponentInChildren<FriedRiceRound>() is { Fire: true })
                {
                    var local = room.Room.InverseTransformPoint(at);
                    inside |= Mathf.Abs(local.x) < 2f && local.z > -8f && local.z < -4f;
                }
                if (inside)
                {
                    wasInside = true;
                    hasInsidePose = true;
                    lastInside = new Pose(new Vector3(at.x, locomotion.transform.position.y, at.z),
                        locomotion.transform.rotation);
                }
                else if (wasInside || !room.IsAtEntrance(at))
                {
                    SetScreen(PlazaScreen.Doorway);
                    return;
                }
                if (retry) StartCoroutine(ChangeModule());
                return;
            }
            KitchenPortal destination = null;
            if (desired && desired.IsInside(at))
            {
                destination = desired;
            }
            else
            {
                foreach (var portal in portals)
                {
                    if (portal && portal.CanEnterAt(at))
                    {
                        destination = portal;
                        break;
                    }
                }
            }

            if (desired != destination)
            {
                desired = destination;
                failed = null;
                retry = false;
            }

            if (desired && desired != failed)
                StartCoroutine(ChangeModule());
        }

        internal void StartExploring()
        {
            if (Screen != PlazaScreen.Welcome) return;
            SetScreen(PlazaScreen.Exploring);
        }

        internal void Pause()
        {
            if (!active || transitioning || (Screen != PlazaScreen.Exploring && Screen != PlazaScreen.Doorway)) return;
            SetScreen(PlazaScreen.Paused);
        }

        internal void Resume()
        {
            if (!active || (Screen != PlazaScreen.Paused && Screen != PlazaScreen.Doorway)) return;
            var portal = FindPortal(active.LevelId);
            if (!HasSelectedLesson && (portal.HasReachedExit(head.position) ||
                !portal.IsInside(head.position) && (wasInside || !portal.IsAtEntrance(head.position))))
            {
                if (hasInsidePose) locomotion.PlaceAt(lastInside.position, lastInside.rotation);
                else locomotion.PlaceAt(portal.ResumePoint(locomotion.transform.position.y), portal.Room.rotation);
            }
            SetScreen(PlazaScreen.Exploring);
        }

        internal void RequestExit()
        {
            if (!active || transitioning || Screen == PlazaScreen.ConfirmExit) return;
            exitReturnScreen = Screen;
            SetScreen(PlazaScreen.ConfirmExit);
        }

        internal void CancelExit()
        {
            if (Screen == PlazaScreen.ConfirmExit) SetScreen(exitReturnScreen);
        }

        private void SetScreen(PlazaScreen screen)
        {
            Screen = screen;
            bool allowWorldInput = !IsGameplayBlocked;
            locomotion.ControlsEnabled = allowWorldInput;
            if (screen != PlazaScreen.Exploring && screen != PlazaScreen.Welcome)
            {
                if (!clockPaused)
                {
                    runningTimeScale = Time.timeScale;
                    audioWasPaused = AudioListener.pause;
                    clockPaused = true;
                    Time.timeScale = 0f;
                    AudioListener.pause = true;
                }
            }
            else RestoreClock();
            foreach (var controller in controllers) controller.SetWorldInteractionEnabled(allowWorldInput);
            ScreenChanged?.Invoke(screen);
        }

        private void RestoreClock()
        {
            if (!clockPaused) return;
            Time.timeScale = runningTimeScale;
            AudioListener.pause = audioWasPaused;
            clockPaused = false;
        }

        public bool RetryCurrent()
        {
            if (!active || IsGameplayBlocked || transitioning || !desired || active.LevelId != desired.LevelId) return false;
            retry = true;
            return true;
        }

        /// <summary>Ends the current round after the player confirms exit.</summary>
        public void ReturnToPlaza()
        {
            if (locomotion && plazaSpawn) locomotion.PlaceAt(plazaSpawn);
            SelectedWesternLesson = WesternLesson.Chicken;
            desired = null;
            retry = false;
            failed = null;
            if (Screen != PlazaScreen.Welcome) SetScreen(PlazaScreen.Exploring);
            if (active && !transitioning) StartCoroutine(ChangeModule());
        }

        /// <summary>Moves to the next door. The player still walks through it to start the next level.</summary>
        public bool GoToNextEntrance()
        {
            if (!active || IsGameplayBlocked || transitioning || !locomotion || IsWesternGasDrill) return false;
            var next = FindPortal(active.LevelId + 1);
            if (!next || !next.Approach) return false;
            locomotion.PlaceAt(next.Approach);
            SelectedWesternLesson = WesternLesson.Chicken;
            desired = null;
            retry = false;
            failed = null;
            StartCoroutine(ChangeModule());
            return true;
        }

        private KitchenPortal FindPortal(int id)
        {
            foreach (var portal in portals)
                if (portal && portal.LevelId == id) return portal;
            return null;
        }

        private IEnumerator ChangeModule()
        {
            transitioning = true;
            retry = false;

            if (active)
            {
                var previous = active;
                active = null;
                wasInside = false;
                hasInsidePose = false;
                previous.End();
                ActiveLevelChanged?.Invoke(0);
            }
            if (loaded.IsValid() && loaded.isLoaded)
                yield return SceneManager.UnloadSceneAsync(loaded);
            loaded = default;

            var next = desired;
            if (next && residentChinese && next.LevelId == residentChinese.LevelId)
            {
                active = residentChinese;
                wasInside = next.IsInside(head.position) && !next.HasReachedExit(head.position);
                hasInsidePose = wasInside;
                if (wasInside) lastInside = new Pose(locomotion.transform.position, locomotion.transform.rotation);
                active.Begin(this, next.Room);
                ActiveLevelChanged?.Invoke(active.LevelId);
            }
            else if (next && Application.CanStreamedLevelBeLoaded(next.ScenePath))
            {
                yield return SceneManager.LoadSceneAsync(next.ScenePath, LoadSceneMode.Additive);
                loaded = SceneManager.GetSceneByPath(next.ScenePath);
                if (next == desired && loaded.IsValid() && loaded.isLoaded)
                {
                    var level = FindLevelRoot(loaded);
                    if (level && level.LevelId == next.LevelId)
                    {
                        active = level;
                        wasInside = next.IsInside(head.position) && !next.HasReachedExit(head.position);
                        hasInsidePose = wasInside;
                        if (wasInside)
                            lastInside = new Pose(new Vector3(head.position.x, locomotion.transform.position.y, head.position.z),
                                locomotion.transform.rotation);
                        level.Begin(this, next.Room);
                        ActiveLevelChanged?.Invoke(level.LevelId);
                    }
                    else
                    {
                        failed = next;
                        Debug.LogError($"Missing or mismatched KitchenLevel in {next.ScenePath}.", this);
                    }
                }
                if (!active && loaded.IsValid() && loaded.isLoaded)
                {
                    yield return SceneManager.UnloadSceneAsync(loaded);
                    loaded = default;
                }
            }
            else if (next)
            {
                failed = next;
                Debug.LogError($"Training scene is missing from the build scene list: {next.ScenePath}.", this);
            }

            if (HasSelectedLesson && !active) ReturnToPlaza();
            transitioning = false;
        }

        private static KitchenLevel FindLevelRoot(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.TryGetComponent<KitchenLevel>(out var level)) return level;
            return null;
        }
    }
}
