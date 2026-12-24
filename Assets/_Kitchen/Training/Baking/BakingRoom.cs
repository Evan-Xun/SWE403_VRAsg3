using UnityEngine;

namespace Kitchen.Training
{
    [DisallowMultipleComponent]
    public sealed class BakingRoom : MonoBehaviour
    {
        private const int LevelId = 3;

        [SerializeField] private PlazaLevelRouter router;
        [SerializeField] private GameObject interiorPrefab;
        [SerializeField] private GameObject interior;

        private int activeLevel;

        private void OnEnable()
        {
            if (!router)
                return;

            activeLevel = router.ActiveLevelId;
            router.ActiveLevelChanged += OnActiveLevelChanged;
            if (activeLevel == LevelId && interior)
                interior.GetComponent<BakingTraining>()?.Begin(router);
        }

        private void OnDisable()
        {
            if (router)
                router.ActiveLevelChanged -= OnActiveLevelChanged;
            if (interior)
                interior.GetComponent<BakingTraining>()?.End();
        }

        private void OnActiveLevelChanged(int levelId)
        {
            bool bakingEnded = activeLevel == LevelId && levelId != LevelId;
            activeLevel = levelId;
            if (levelId == LevelId && interior)
            {
                interior.GetComponent<BakingTraining>()?.Begin(router);
                return;
            }
            if (!bakingEnded || !interior || !interiorPrefab)
                return;

            // The visible room belongs to the plaza, so reset its props when a round ends.
            var original = interior.transform;
            interior.GetComponent<BakingTraining>()?.End();
            interior.SetActive(false);
            var replacement = Instantiate(interiorPrefab, transform, false);
            replacement.transform.SetLocalPositionAndRotation(original.localPosition, original.localRotation);
            replacement.transform.localScale = original.localScale;
            replacement.name = interior.name;
            Destroy(interior);
            interior = replacement;
        }
    }
}
