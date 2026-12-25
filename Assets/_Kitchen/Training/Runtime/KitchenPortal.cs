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
        [SerializeField] private bool activateFromInterior;

        public int LevelId => levelId;
        public string ScenePath => scenePath;
        public Transform Room => room;
        public Transform Approach => approach;

        public bool IsAtEntrance(Vector3 head) => Contains(entrance, head);
        public bool IsInside(Vector3 head) => Contains(interior, head);
        public bool CanEnterAt(Vector3 head) => IsAtEntrance(head) || (activateFromInterior && IsInside(head));

        // Extend only toward the plaza. Keep the original exit and interior tests intact.
        internal bool AtWelcome(Vector3 head, float margin=0f)
        {
            if(CanEnterAt(head)) return true;
            var p=entrance.transform.InverseTransformPoint(head)-entrance.center;
            var h=entrance.size*.5f;
            return Mathf.Abs(p.x)<=h.x+margin && Mathf.Abs(p.y)<=h.y && p.z < -h.z && p.z >= -h.z-1f-margin;
        }

        internal bool HasReachedExit(Vector3 head)
        {
            Vector3 local = entrance.transform.InverseTransformPoint(head) - entrance.center;
            Vector3 half = entrance.size * .5f;
            // The door may sit slightly inside the room volume. Stop just before its outer edge.
            return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y &&
                local.z <= -half.z + .32f && local.z >= -half.z - .25f;
        }

        internal Vector3 ResumePoint(float floorHeight)
        {
            Vector3 center = interior.transform.TransformPoint(interior.center);
            return new Vector3(center.x, floorHeight, center.z);
        }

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
