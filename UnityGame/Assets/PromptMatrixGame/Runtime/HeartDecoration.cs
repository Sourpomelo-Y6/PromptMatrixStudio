using UnityEngine;
using UnityEngine.UI;

namespace PromptMatrixGame
{
    // UI-only geometry. Never draw from the gameplay RNG or tint the adopted texture.
    public sealed class HeartDecoration : MaskableGraphic
    {
        internal const float Duration = 1.25f;
        private bool gold, pink, transient;
        private float start;
        private static readonly Color Amber = new Color32(255, 189, 38, 255);
        private static readonly Color Rose = new Color32(237, 77, 130, 255);

        internal static void Add(RectTransform parent, bool gold, bool pink, bool transient, float startTime = 0)
        {
            var rect = new GameObject(transient ? "HeartBurst" : "Emblem", typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;
            var art = rect.gameObject.AddComponent<HeartDecoration>();
            art.raycastTarget = false;
            art.gold = gold;
            art.pink = pink;
            art.transient = transient;
            art.start = startTime;
        }

        private void Update()
        {
            if (!transient) return;
            if (Time.unscaledTime - start > Duration) gameObject.SetActive(false);
            else SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var r = rectTransform.rect;
            void Shape(Vector2 center, float radius, Color tint, int petals)
            {
                int first = mesh.currentVertCount;
                mesh.AddVert(center, Color.Lerp(tint, Color.white, .34f), Vector2.zero);
                for (int i = 0; i < 48; i++)
                {
                    float a = i * Mathf.PI / 24, x = Mathf.Sin(a), y = Mathf.Cos(a);
                    var v = petals == 0 ? new Vector2(x*x*x, (13*y - 5*Mathf.Cos(2*a) -
                        2*Mathf.Cos(3*a) - Mathf.Cos(4*a) + 2)/17)
                        : petals == 4 ? new Vector2(x*x*x, y*y*y)
                        : petals == 5 ? new Vector2(x,y) * (.72f + .28f*Mathf.Cos(5*a))
                        : new Vector2(x,y);
                    mesh.AddVert(center + radius*v, tint, Vector2.zero);
                    mesh.AddTriangle(first, first+i+1, first+(i+1)%48+1);
                }
            }
            if (!transient)
            {
                float radius = Mathf.Min(r.width, r.height) * (gold && pink ? .36f : .44f);
                if (gold && !pink)
                {
                    Shape(r.center, radius*1.1f, new Color32(166, 93, 11, 255), 1);
                    Shape(r.center, radius, new Color32(255, 231, 125, 255), 1);
                    radius *= .78f;
                }
                if (gold) Shape(r.center + (pink ? Vector2.left*radius*.55f : Vector2.zero), radius, Amber, 0);
                if (pink) Shape(r.center + (gold ? new Vector2(.61f,-.25f)*radius : Vector2.zero), radius, Rose, 0);
                return;
            }
            float t = Mathf.Clamp01((Time.unscaledTime-start)/Duration);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 Point(float a) => r.center + new Vector2(side*r.width*(.20f+.23f*Mathf.Sin(a*2.5f)),
                    r.height*(a*.74f-.36f));
                if (gold && pink)
                {
                    var glow = side < 0 ? Amber : Rose;
                    for (int i=0; i<80; i++)
                    {
                        float a = i / 90f;
                        Vector2 p = Point(a), q = Point(a+1/90f);
                        Vector2 offset = Vector2.right * r.height * .0045f * Mathf.Sin(a*3.4f);
                        int first = mesh.currentVertCount;
                        mesh.AddVert(p-offset, glow, Vector2.zero);
                        mesh.AddVert(p+offset, Color.white, Vector2.zero);
                        mesh.AddVert(q+offset, Color.white, Vector2.zero);
                        mesh.AddVert(q-offset, glow, Vector2.zero);
                        mesh.AddTriangle(first, first+1, first+2);
                        mesh.AddTriangle(first, first+2, first+3);
                    }
                }
                for (int i=0; i<12; i++)
                {
                    float a = (i*.083f + .28f*t + (side < 0 ? .035f : 0))%1;
                    bool flower = pink && (!gold || i%2 == 0);
                    Shape(Point(a) + Vector2.right*r.width*.046f*Mathf.Sin(i*7.91f+side+t*4),
                        r.height*(.013f+.016f*Mathf.Abs(Mathf.Cos(i+t*5))),
                        flower ? new Color32(255,166,192,255) : Amber, flower ? 5 : 4);
                }
            }
            canvasRenderer.SetAlpha(1-Mathf.SmoothStep(0,1,(t-.45f)/.55f));
        }
    }
}
