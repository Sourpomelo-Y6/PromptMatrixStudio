using UnityEngine;
using UnityEngine.UI;

namespace PromptMatrixGame
{
    // Clipped corners with an inset brass keyline, sized in Canvas units.
    public sealed class StorePlaque : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var r = GetPixelAdjustedRect();
            var gold = new Color32(222, 175, 87, 255);
            Layer(0, new Color32(89, 60, 24, 255));
            Layer(1, gold);
            Layer(3, color);
            Layer(6, gold);
            Layer(7, color);

            void Layer(float inset, Color32 tint)
            {
                float x = r.xMin + inset, y = r.yMin + inset;
                float right = r.xMax - inset, top = r.yMax - inset;
                float cut = Mathf.Min(12 - inset, (right-x)/2, (top-y)/2);
                if (cut <= 0) return;
                int start = mesh.currentVertCount;
                void Point(float a, float b) => mesh.AddVert(new Vector3(a, b), tint, Vector2.zero);
                Point(x, y+cut); Point(x, top-cut);
                Point(x+cut, top); Point(right-cut, top);
                Point(right, top-cut); Point(right, y+cut);
                Point(right-cut, y); Point(x+cut, y);
                for (int i = 1; i <= 6; ++i) mesh.AddTriangle(start, start+i, start+i+1);
            }
        }
    }
}
