using UnityEngine;
using UnityEngine.UI;

namespace Midnight
{
    // Deform the source art continuously, leaving the boots and contact shadow fixed.
    public sealed class ActorFlex : BaseMeshEffect
    {
        public int style;
        float phase;
        Vector2 recoil;

        public void SetIdle(float value)
        {
            if (phase == value) return;
            phase = value;
            graphic.SetVerticesDirty();
        }

        public void SetRecoil(Vector2 value)
        {
            recoil = value;
            graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive() || mesh.currentVertCount != 4) return;
            var lower = UIVertex.simpleVert;
            var upper = lower;
            mesh.PopulateUIVertex(ref lower, 0);
            mesh.PopulateUIVertex(ref upper, 2);
            mesh.Clear();
            const int columns = 12, rows = 16;
            for (int y = 0; y <= rows; y++)
            for (int x = 0; x <= columns; x++)
            {
                float u = x / (float)columns, v = y / (float)rows;
                var vertex = lower;
                vertex.position = new Vector3(Mathf.Lerp(lower.position.x, upper.position.x, u),
                    Mathf.Lerp(lower.position.y, upper.position.y, v));
                vertex.uv0 = new Vector2(Mathf.Lerp(lower.uv0.x, upper.uv0.x, u),
                    Mathf.Lerp(lower.uv0.y, upper.uv0.y, v));
                float flex = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.12f, .84f, v));
                float movement = Mathf.Sin(phase * (style == 2 ? 3 : 1.8f));
                float hem = Mathf.Clamp01(1 - Mathf.Abs(v - .31f) * 4);
                if (style == 2)
                    vertex.position.y += movement * flex * .95f;
                else
                    vertex.position.x += movement * hem * (style == 1 ? 3 : 2.6f) * (2 * u - 1);
                vertex.position += (Vector3)(recoil * flex);
                mesh.AddVert(vertex);
                if (x == 0 || y == 0) continue;
                int i = mesh.currentVertCount - 1;
                mesh.AddTriangle(i-columns-2, i-1, i);
                mesh.AddTriangle(i-columns-2, i, i-columns-1);
            }
        }
    }
}
