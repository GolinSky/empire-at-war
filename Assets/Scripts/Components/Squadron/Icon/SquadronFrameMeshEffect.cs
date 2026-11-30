using UnityEngine;
using UnityEngine.UI;

namespace EmpireAtWar.Components.Squadrons.Icon
{
    /// <summary>
    /// Stores frame-local coordinates and the frame half size in UV1 so ship and squadron markers
    /// can use the same material on the shared <see cref="BattleMarkerLayer"/> canvas.
    /// The quad grows by <see cref="GLOW_MARGIN"/> so the selection glow has room outside the plate.
    /// </summary>
    public sealed class SquadronFrameMeshEffect : BaseMeshEffect
    {
        // Must cover _GlowWidth on the Squadron Frame material (frame-local units).
        private const float GLOW_MARGIN = 9f;

        public override void ModifyMesh(VertexHelper vertexHelper)
        {
            Rect rect = graphic.rectTransform.rect;
            Vector2 center = rect.center;
            Vector2 half = rect.size * 0.5f;
            UIVertex vertex = default;
            for (int i = 0; i < vertexHelper.currentVertCount; i++)
            {
                vertexHelper.PopulateUIVertex(ref vertex, i);
                Vector2 local = (Vector2)vertex.position - center;
                Vector2 grown = new Vector2(
                    local.x + Mathf.Sign(local.x) * GLOW_MARGIN,
                    local.y + Mathf.Sign(local.y) * GLOW_MARGIN);
                vertex.position = new Vector3(center.x + grown.x, center.y + grown.y, vertex.position.z);
                vertex.uv1 = new Vector4(grown.x, grown.y, half.x, half.y);
                vertexHelper.SetUIVertex(vertex, i);
            }
        }
    }
}
