using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Kitchen.Training
{
    internal enum WesternLesson { Chicken, GasDrill }
    public enum PlazaScreen { Welcome, Exploring, Paused, Doorway, ConfirmExit, Invitation, Starting }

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
        internal KitchenPortal Invited { get; private set; }
        private bool approaching;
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
        internal WesternLesson SelectedWesternLesson { get; private set; }
        private Pose beforeEmergency;
        internal bool GasEmergency { get; private set; }
        internal bool IsWesternGasDrill => GasEmergency || SelectedWesternLesson == WesternLesson.GasDrill;
        internal void SetGasEmergency(bool activeNow)
        {
            if (activeNow)
                beforeEmergency = new Pose(new Vector3(head.position.x, locomotion.transform.position.y, head.position.z), locomotion.transform.rotation);
            else if (active && locomotion)
                locomotion.PlaceAt(beforeEmergency.position, beforeEmergency.rotation);
            GasEmergency = activeNow;
        }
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
            KitchenRouteSign.BuildMap();
            gameObject.AddComponent<KitchenInvitation>().Initialize(this,head.GetComponent<Camera>());
            SetScreen(PlazaScreen.Welcome);
#if UNITY_EDITOR
            if (!Application.isBatchMode && locomotion.TryGetComponent<Unity.XR.CoreUtils.XROrigin>(out var rig))
                gameObject.AddComponent<PlazaDesktopXr>().Initialize(this, rig);
#endif
        }

        internal void StartWesternGasDrill()
        {
            if (IsWesternGasDrill || Screen != PlazaScreen.Paused || transitioning || ActiveLevelId != 2) return;
            var western = FindPortal(2);
            if (!western || !Application.CanStreamedLevelBeLoaded(western.ScenePath)) return;
            SelectedWesternLesson = WesternLesson.GasDrill;
            desired = western;
            failed = null;
            SetScreen(PlazaScreen.Exploring);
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
            if (IsGameplayBlocked || transitioning) return;
            // The gas report point lies outside the room; selected western lessons retain their round until explicit exit.
            if (HasSelectedLesson || GasEmergency)
            {
                if (retry) StartCoroutine(ChangeModule());
                return;
            }
            Vector3 at = head.position;
            if (active)
            {
                var room = FindPortal(active.LevelId);
                if(approaching)
                {
                    if(!room.IsInside(at) || room.HasReachedExit(at))
                    {
                        if(room.AtWelcome(at,.45f))
                        {
                            if(retry) StartCoroutine(ChangeModule());
                            return;
                        }
                    }
                    approaching=false;
                }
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
            foreach(var portal in portals)
            {
                if(!portal || !portal.AtWelcome(at)) continue;
                if(portal==failed) return;
                Invited=portal;
                Debug.Log("[KitchenXR] Door welcome "+portal.LevelId);
                SetScreen(PlazaScreen.Invitation);
                return;
            }
            failed=null;
        }

        internal void DeclineKitchen()
        {
            if(Screen!=PlazaScreen.Invitation || !Invited) return;
            // Return to a safe point outside the trigger, without turning the player's head.
            if(Invited.Approach) locomotion.PlaceAt(Invited.Approach.position,locomotion.transform.rotation);
            else locomotion.PlaceAt(plazaSpawn);
            Invited=null;
            SetScreen(PlazaScreen.Exploring);
        }

        internal void AcceptKitchen()
        {
            if(Screen!=PlazaScreen.Invitation || !Invited || active || transitioning) return;
            SetScreen(PlazaScreen.Starting);
            StartCoroutine(StartAfterCue());
        }

        private IEnumerator StartAfterCue()
        {
            yield return new WaitForSecondsRealtime(1.5f);
            if(Screen!=PlazaScreen.Starting || !Invited) yield break;
            desired=Invited;
            Debug.Log("[KitchenXR] Accepted kitchen "+desired.LevelId);
            Invited=null;
            failed=null;
            retry=false;
            approaching=true;
            yield return ChangeModule();
            if(!active)
            {
                approaching=false;
                if(desired && desired.Approach) locomotion.PlaceAt(desired.Approach);
                desired=null;
            }
            if(Screen==PlazaScreen.Starting) SetScreen(PlazaScreen.Exploring);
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
            if (!HasSelectedLesson && !GasEmergency && !(approaching && portal.AtWelcome(head.position,.45f)) &&
                (portal.HasReachedExit(head.position) ||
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
            Invited=null;
            approaching=false;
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
            approaching=false;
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
            GasEmergency = false;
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
