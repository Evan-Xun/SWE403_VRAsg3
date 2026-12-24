using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Kitchen.Training
{
    internal enum WesternLesson { Chicken, GasDrill, TomatoPasta }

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
        private GameObject gasDrillEntrance;
        private GameObject pastaEntrance;
        private Material westernEntranceText;
        internal WesternLesson SelectedWesternLesson { get; private set; }
        internal bool IsWesternGasDrill => SelectedWesternLesson == WesternLesson.GasDrill;
        internal Transform PlayerHead => head;
        private bool HasSelectedLesson => SelectedWesternLesson != WesternLesson.Chicken;

        public KitchenLevel ActiveLevel => active;
        public int ActiveLevelId => active != null ? active.LevelId : 0;
        public bool CanAdvance => active != null && FindPortal(active.LevelId + 1) != null;
        public event Action<int> ActiveLevelChanged;

        private void Start()
        {
            var western = FindPortal(2);
            if (!western || !western.Approach)
                return;

            westernEntranceText = WesternLessonUi.MakeTextMaterial();
            gasDrillEntrance = WesternLessonUi.CreateEntrance(western.Approach, new Vector3(-1.33f, 1.38f, -.38f),
                "Start gas leak drill", "GAS LEAK DRILL", "Opening shift", westernEntranceText,
                () => TryStartWesternLesson(WesternLesson.GasDrill));
            pastaEntrance = WesternLessonUi.CreateEntrance(western.Approach, new Vector3(-2.25f, 1.38f, -.51f),
                "Start tomato pasta", "TOMATO PASTA", "Cooking lesson", westernEntranceText,
                () => TryStartWesternLesson(WesternLesson.TomatoPasta));
        }

        private void OnDestroy()
        {
            if (westernEntranceText)
                Destroy(westernEntranceText);
        }

        private void TryStartWesternLesson(WesternLesson lesson)
        {
            var western = FindPortal(2);
            if (!head || !locomotion || transitioning || HasSelectedLesson || active || !western ||
                !Application.CanStreamedLevelBeLoaded(western.ScenePath))
                return;

            SelectedWesternLesson = lesson;
            desired = western;
            failed = null;
            StartCoroutine(ChangeModule());
        }

        internal void PlaceWesternLessonPlayer(Transform destination)
        {
            if (HasSelectedLesson && locomotion)
                locomotion.PlaceAt(destination);
        }

        private void Update()
        {
            if (!head) return;
            if (gasDrillEntrance && gasDrillEntrance.activeSelf == HasSelectedLesson)
            {
                gasDrillEntrance.SetActive(!HasSelectedLesson);
                pastaEntrance.SetActive(!HasSelectedLesson);
            }

            // A selected lesson stays active until its retry, return, or next-level action.
            if (HasSelectedLesson)
            {
                if (retry && !transitioning)
                    StartCoroutine(ChangeModule());
                return;
            }

            Vector3 at = head.position;
            KitchenPortal destination = null;
            if (desired && (desired.IsInside(at) || IsChineseDrillExit(at)))
            {
                destination = desired;
            }
            else
            {
                foreach (var portal in portals)
                {
                    if (portal && portal.IsAtEntrance(at))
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

            if (!transitioning && (((!desired || desired != failed) && !IsCurrent(desired)) || retry))
                StartCoroutine(ChangeModule());
        }

        private bool IsChineseDrillExit(Vector3 headPosition)
        {
            if (!active || active.LevelId != 1 || desired.LevelId != 1) return false;
            var round = active.ContentRoot.GetComponentInChildren<FriedRiceRound>();
            var p = desired.Room.InverseTransformPoint(headPosition);
            return round && round.Fire && Mathf.Abs(p.x) < 2f && p.z > -8f && p.z < -4f;
        }

        public bool RetryCurrent()
        {
            if (!active || transitioning || !desired || active.LevelId != desired.LevelId) return false;
            retry = true;
            return true;
        }

        /// <summary>For a confirmed return action on the team's results panel.</summary>
        public void ReturnToPlaza()
        {
            if (locomotion && plazaSpawn) locomotion.PlaceAt(plazaSpawn);
            SelectedWesternLesson = WesternLesson.Chicken;
            desired = null;
            retry = false;
            failed = null;
        }

        /// <summary>Moves to the next door. The player still walks through it to start the next level.</summary>
        public bool GoToNextEntrance()
        {
            if (!active || transitioning || !locomotion || IsWesternGasDrill) return false;
            var next = FindPortal(active.LevelId + 1);
            if (!next || !next.Approach) return false;
            locomotion.PlaceAt(next.Approach);
            SelectedWesternLesson = WesternLesson.Chicken;
            desired = null;
            retry = false;
            failed = null;
            return true;
        }

        private KitchenPortal FindPortal(int id)
        {
            foreach (var portal in portals)
                if (portal && portal.LevelId == id) return portal;
            return null;
        }

        private bool IsCurrent(KitchenPortal destination)
        {
            return destination ? active && active.LevelId == destination.LevelId : !active;
        }

        private IEnumerator ChangeModule()
        {
            transitioning = true;
            retry = false;

            if (active)
            {
                var previous = active;
                active = null;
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

            if (HasSelectedLesson && !active)
                ReturnToPlaza();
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



