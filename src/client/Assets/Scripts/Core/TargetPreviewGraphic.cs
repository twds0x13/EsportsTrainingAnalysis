using UnityEngine;
using UnityEngine.UI;

namespace EsportsTraining.Client.Core
{
    // A small native uGUI mesh, shared by the product mark and training preview.
    public sealed class TargetPreviewGraphic : Image
    {
        public int Mode { get; set; }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear(); var rect = GetPixelAdjustedRect(); var scale = Mathf.Min(rect.width, rect.height);
            if (Mode == 1)
            {
                for (var i = 0; i < 18; i++)
                {
                    var t = i / 17f; var point = rect.center + new Vector2((t - .5f) * scale * .8f, Mathf.Sin(t * Mathf.PI * 2) * scale * .22f);
                    Disc(mesh, point, scale * (i == 10 ? .09f : .008f), color);
                }
                return;
            }
            if (Mode == 2)
            {
                Disc(mesh, rect.center + new Vector2(scale * .18f, scale * .12f), scale * .12f, color);
                Disc(mesh, rect.center + new Vector2(-scale * .24f, -scale * .22f), scale * .045f, new Color(color.r, color.g, color.b, .22f));
                return;
            }
            for (var i = 0; i < 9; i++)
            {
                var c = color; if (i != 4) c.a *= .35f;
                var point = rect.center + new Vector2(i % 3 - 1, 1 - i / 3) * scale * .31f;
                Disc(mesh, point, scale * (i == 4 ? .095f : .068f), c);
            }
        }
        private static void Disc(VertexHelper mesh, Vector2 center, float radius, Color tint)
        {
            if (tint.a <= 0f) return;
            const int segments = 40; var start = mesh.currentVertCount;
            mesh.AddVert(center, tint, Vector2.zero);
            for (var i = 0; i <= segments; i++)
            {
                var angle = i * Mathf.PI * 2 / segments;
                mesh.AddVert(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, tint, Vector2.zero);
                if (i > 0) mesh.AddTriangle(start, start + i, start + i + 1);
            }
        }
    }
}
