using UnityEngine;
using UnityEngine.UI;

namespace Midnight
{
    internal sealed class ComicPanel : RawImage
    {
        public Vector2[] Outline { private get; set; }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = GetPixelAdjustedRect();
            foreach (var corner in Outline)
            {
                var uv = new Vector2(corner.x, 1 - corner.y);
                var position = rect.min + Vector2.Scale(rect.size, uv);
                mesh.AddVert(position, color, uv);
            }

            for (int i = 1; i < Outline.Length - 1; i++)
                mesh.AddTriangle(0, i, i + 1);
        }
    }
}
