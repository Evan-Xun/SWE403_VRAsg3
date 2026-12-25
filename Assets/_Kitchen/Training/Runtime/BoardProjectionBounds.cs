using UnityEngine;
using UnityEngine.UI;

namespace Kitchen.Training
{
    // Unity culls world-space UI batches before the vertex shader adjusts
    // stereo disparity. Include the projected space in each batch's bounds.
    [DisallowMultipleComponent]
    internal sealed class BoardProjectionBounds : BaseMeshEffect
    {
        public override void ModifyMesh(VertexHelper vertices)
        {
            if (!IsActive() || vertices.currentVertCount==0) return;
            int index=vertices.currentVertCount;
            var point=UIVertex.simpleVert;
            point.color=Color.clear;
            // The canvas uses unit depth scale. A zero-area triangle extends
            // only the culling bounds. It draws no pixels and has no hit area.
            point.position=Vector3.forward*.14f;
            vertices.AddVert(point);
            vertices.AddTriangle(index,index,index);
        }
    }
}
