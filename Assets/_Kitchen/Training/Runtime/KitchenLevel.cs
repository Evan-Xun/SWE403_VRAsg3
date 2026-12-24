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

        private GameObject template;
        public int LevelId => levelId;
        public string RoundId { get; private set; }
        public PlazaLevelRouter Router { get; private set; }
        public Transform ContentRoot => trainingContent.transform;
        internal Transform Room { get; private set; }

        internal void Begin(PlazaLevelRouter router, Transform room)
        {
            transform.SetPositionAndRotation(room.position, room.rotation);
            Router = router;
            Room = room;
            RoundId = Guid.NewGuid().ToString("N");
            if (GetComponentInChildren<ChineseKitchenInterior>())
            {
                template = trainingContent;
                trainingContent = Instantiate(template, transform);
            }
            trainingContent.SetActive(true);
            onRoundStarted?.Invoke();
        }

        internal void End()
        {
            onRoundEnded?.Invoke();
            trainingContent.SetActive(false);
            if (template)
            {
                Destroy(trainingContent);
                trainingContent = template;
                template = null;
            }
            Router = null;
            Room = null;
        }
    }
}

