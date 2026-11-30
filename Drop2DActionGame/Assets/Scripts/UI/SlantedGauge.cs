using UnityEngine;
using UnityEngine.UI;

namespace Drop
{
    [RequireComponent(typeof(CanvasRenderer))]
    public class SlantedGauge : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect r = GetPixelAdjustedRect();
            if (r.width <= 0f || r.height <= 0f) return;
            float bevel = Mathf.Min(r.height * 0.65f, r.width * 0.5f);
            Color highlight = Color.Lerp(color, Color.white, 0.18f);
            highlight.a = color.a;
            mesh.AddVert(new Vector3(r.xMin, r.yMin), color, Vector2.zero);
            mesh.AddVert(new Vector3(r.xMin + bevel, r.yMax), highlight, Vector2.zero);
            mesh.AddVert(new Vector3(r.xMax, r.yMax), highlight, Vector2.zero);
            mesh.AddVert(new Vector3(r.xMax - bevel, r.yMin), color, Vector2.zero);
            mesh.AddTriangle(0, 1, 2);
            mesh.AddTriangle(0, 2, 3);
        }
    }
}
