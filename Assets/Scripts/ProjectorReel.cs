using UnityEngine;
using UnityEngine.UI;

namespace Midnight
{
    // Spins the face of the reel within the original perspective of the painted backdrop.
    internal sealed class ProjectorReel : RawImage
    {
        float phase;

        public void SetPhase(float radians)
        {
            if (Mathf.Approximately(phase, radians)) return;
            phase = radians;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            const int segments = 32;
            var bounds = GetPixelAdjustedRect();
            mesh.AddVert(bounds.center, color, uvRect.center);
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * (2 * Mathf.PI / segments);
                var edge = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var rotated = new Vector2(Mathf.Cos(angle - phase), Mathf.Sin(angle - phase));
                mesh.AddVert(bounds.center + Vector2.Scale(edge, bounds.size) * .46f,
                    color, uvRect.center + Vector2.Scale(rotated, uvRect.size) * .46f);
                mesh.AddVert(bounds.center + Vector2.Scale(edge, bounds.size) * .5f,
                    Color.clear, uvRect.center + Vector2.Scale(rotated, uvRect.size) * .5f);
                if (i == 0) continue;
                int edgeIndex = 1 + i * 2;
                mesh.AddTriangle(0, edgeIndex - 2, edgeIndex);
                mesh.AddTriangle(edgeIndex - 2, edgeIndex - 1, edgeIndex);
                mesh.AddTriangle(edgeIndex, edgeIndex - 1, edgeIndex + 1);
            }
        }
    }
}
