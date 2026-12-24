using UnityEngine;

namespace Kitchen.Training
{
    [DisallowMultipleComponent]
    public sealed class BakingSinkTeleport : MonoBehaviour
    {
        [SerializeField] private Transform destination;

        /// <summary>Called by the bakery's sink shortcut when selected with either hand.</summary>
        public void GoToSink()
        {
            if (!isActiveAndEnabled || !destination)
                return;

            var player = FindFirstObjectByType<PlazaLocomotion>();
            if (player)
                player.PlaceAt(destination);
        }
    }
}
