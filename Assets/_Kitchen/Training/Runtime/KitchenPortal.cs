using UnityEngine;

namespace Kitchen.Training
{
    [DisallowMultipleComponent]
    public sealed class KitchenPortal : MonoBehaviour
    {
        [SerializeField, Range(1, 3)] private int levelId;
        [SerializeField] private string scenePath;
        [SerializeField] private Transform room;
        [SerializeField] private BoxCollider entrance;
        [SerializeField] private BoxCollider interior;
        [SerializeField] private Transform approach;

        public int LevelId => levelId;
        public string ScenePath => scenePath;
        public Transform Room => room;
        public Transform Approach => approach;

        public bool IsAtEntrance(Vector3 head) => Contains(entrance, head);
        public bool IsInside(Vector3 head) => Contains(interior, head);

        private static bool Contains(BoxCollider zone, Vector3 point)
        {
            Vector3 local = zone.transform.InverseTransformPoint(point) - zone.center;
            Vector3 half = zone.size * .5f;
            return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y &&
                Mathf.Abs(local.z) <= half.z;
        }

        private void OnDrawGizmosSelected()
        {
            DrawVolume(entrance, new Color(.22f, .86f, .74f));
            DrawVolume(interior, new Color(.96f, .61f, .22f));
        }

        private static void DrawVolume(BoxCollider zone, Color color)
        {
            if (!zone) return;
            Gizmos.matrix = zone.transform.localToWorldMatrix;
            Gizmos.color = color;
            Gizmos.DrawWireCube(zone.center, zone.size);
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
