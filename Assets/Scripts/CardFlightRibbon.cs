using System;
using UnityEngine;
using UnityEngine.UI;

namespace Midnight
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class CardFlightRibbon : MaskableGraphic
    {
        const int Sections = 20;
        Texture ribbonTexture;
        Func<float, Vector2> path;
        float tail, head, opacity;

        public override Texture mainTexture => ribbonTexture != null ? ribbonTexture : base.mainTexture;

        protected override void Awake()
        {
            base.Awake();
            ribbonTexture = Resources.Load<Texture2D>("UI/Screening/CardFlightTrail");
        }

        public void SetPath(Func<float, Vector2> path, float tail, float head, float opacity)
        {
            this.path = path;
            this.tail = tail;
            this.head = head;
            this.opacity = opacity;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (path == null || opacity <= 0 || head <= tail) return;

            float length = Vector2.Distance(path(tail), path(head));
            float intensity = opacity * Mathf.Clamp01(length / 72) * .88f;
            for (int i = 0; i <= Sections; i++)
            {
                float u = (float)i / Sections;
                float t = Mathf.Lerp(tail, head, u);
                Vector2 point = path(t);
                Vector2 tangent = (path(Mathf.Min(1, t + .015f)) - path(Mathf.Max(0, t - .015f))).normalized;
                var normal = new Vector2(-tangent.y, tangent.x) * Mathf.Lerp(8, 20, u);
                var ink = color;
                ink.a *= intensity;
                float x = Mathf.Lerp(.08f, .945f, u);
                mesh.AddVert(point - normal, ink, new Vector2(x, .34f));
                mesh.AddVert(point + normal, ink, new Vector2(x, .66f));
                if (i == 0) continue;
                int vertex = i * 2;
                mesh.AddTriangle(vertex - 2, vertex - 1, vertex);
                mesh.AddTriangle(vertex, vertex - 1, vertex + 1);
            }
        }
    }
}
