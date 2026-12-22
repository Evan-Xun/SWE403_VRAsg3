using UnityEngine;
using UnityEngine.UI;

namespace Kitchen.Training
{
    [DisallowMultipleComponent]
    public sealed class KitchenRouteSign : MonoBehaviour
    {
        [SerializeField] private PlazaLevelRouter router;
        [SerializeField] private int levelId;
        [SerializeField] private Text label;

        private void OnEnable()
        {
            router.ActiveLevelChanged += Show;
            Show(router.ActiveLevelId);
        }

        private void OnDisable() => router.ActiveLevelChanged -= Show;

        private void Show(int current)
        {
            label.text = current == levelId ? "LEVEL ACTIVE   /   PAUSE OR EXIT AT THE DOOR" : "WALK THROUGH THE DOOR";
        }
    }
}
