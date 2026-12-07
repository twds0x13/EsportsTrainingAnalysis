using UnityEngine;
using UnityEngine.UI;

namespace EsportsTraining.Client.Core
{
    public sealed class RoundedImage : Image
    {
        [SerializeField] private float _cornerRadius = 8f;
        public float CornerRadius { get { return _cornerRadius; } set { _cornerRadius = Mathf.Max(0, value); SetVerticesDirty(); } }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var rect = GetPixelAdjustedRect();
            var radius = Mathf.Min(_cornerRadius, Mathf.Min(rect.width, rect.height) * .5f);
            if (radius <= .5f) { base.OnPopulateMesh(vh); return; }
            const int segments = 6;
            var points = new Vector2[segments * 4];
            var centers = new[] { new Vector2(rect.xMin + radius, rect.yMin + radius), new Vector2(rect.xMax - radius, rect.yMin + radius), new Vector2(rect.xMax - radius, rect.yMax - radius), new Vector2(rect.xMin + radius, rect.yMax - radius) };
            var starts = new[] { 180f, 270f, 0f, 90f };
            var index = 0;
            for (var corner = 0; corner < 4; corner++)
                for (var i = 0; i < segments; i++)
                {
                    var angle = (starts[corner] + i * 90f / (segments - 1)) * Mathf.Deg2Rad;
                    points[index++] = centers[corner] + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                }
            var center = rect.center; vh.AddVert(center, color, new Vector2(.5f, .5f));
            for (var i = 0; i < points.Length; i++) vh.AddVert(points[i], color, new Vector2(Mathf.InverseLerp(rect.xMin, rect.xMax, points[i].x), Mathf.InverseLerp(rect.yMin, rect.yMax, points[i].y)));
            for (var i = 0; i < points.Length; i++) vh.AddTriangle(0, i + 1, (i + 1) % points.Length + 1);
        }
    }
}
