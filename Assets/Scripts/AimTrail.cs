using UnityEngine;
using UnityEngine.UI;

namespace Midnight
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class AimTrail : MaskableGraphic
    {
        const int Segments = 24;
        Vector2 start, control, end;
        bool locked;

        public void SetPath(Vector2 start, Vector2 control, Vector2 end, bool locked)
        {
            this.start = start;
            this.control = control;
            this.end = end;
            this.locked = locked;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if ((end - start).sqrMagnitude <= 144) return;

            var outline = new Color(.15f, .08f, .04f, .9f);
            var center = locked ? new Color(1f, .77f, .43f) : new Color(.78f, .69f, .55f);
            AddStrip(mesh, outline, 4f, 8f, 0);
            AddStrip(mesh, center, 1.5f, locked ? 3.7f : 2.6f, 10);
        }

        void AddStrip(VertexHelper mesh, Color tint, float startWidth, float endWidth, float headInset)
        {
            int firstVertex = mesh.currentVertCount;
            float endTime = 1 - headInset / Mathf.Max(30, 2 * Vector2.Distance(control, end));
            for (int i = 0; i <= Segments; i++)
            {
                float t = endTime * i / Segments;
                float remaining = 1 - t;
                var point = remaining * remaining * start + 2 * remaining * t * control + t * t * end;
                var tangent = (remaining * (control - start) + t * (end - control)).normalized;
                var normal = new Vector2(-tangent.y, tangent.x) * Mathf.Lerp(startWidth, endWidth, t) * .5f;
                var color = tint;
                color.a *= Mathf.Lerp(.25f, 1f, Mathf.Clamp01(t * 3));
                mesh.AddVert(point - normal, color, Vector2.zero);
                mesh.AddVert(point + normal, color, Vector2.zero);
                if (i == 0) continue;
                int vertex = firstVertex + i * 2;
                mesh.AddTriangle(vertex - 2, vertex - 1, vertex);
                mesh.AddTriangle(vertex, vertex - 1, vertex + 1);
            }
        }
    }
}
