using System;
using UnityEngine;
using UnityEngine.Events;

namespace Kitchen.Training
{
    /// <summary>Entry point owned by the member responsible for this additive training scene.</summary>
    [DisallowMultipleComponent]
    public sealed class KitchenLevel : MonoBehaviour
    {
        [SerializeField, Range(1, 3)] private int levelId;
        [SerializeField] private GameObject trainingContent;
        [SerializeField] private UnityEvent onRoundStarted;
        [SerializeField] private UnityEvent onRoundEnded;

        public int LevelId => levelId;
        public string RoundId { get; private set; }
        public PlazaLevelRouter Router { get; private set; }
        public Transform ContentRoot => trainingContent.transform;

        internal void Begin(PlazaLevelRouter router, Transform room)
        {
            transform.SetPositionAndRotation(room.position, room.rotation);
            Router = router;
            RoundId = Guid.NewGuid().ToString("N");
            trainingContent.SetActive(true);
            onRoundStarted?.Invoke();
        }

        internal void End()
        {
            onRoundEnded?.Invoke();
            trainingContent.SetActive(false);
            Router = null;
        }
    }
}
