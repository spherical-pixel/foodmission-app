using UnityEngine;
using UnityEngine.UIElements;

namespace eu.foodmission.platform.Components
{
    /// <summary>Container with a dashed rounded outline (USS has no dashed borders), drawn in the element's text color.</summary>
    public class FMDashedBox : VisualElement
    {
        private const float LineWidth = 4f;
        private const float Radius = 24f;
        private const float Dash = 20f;

        public FMDashedBox()
        {
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext context)
        {
            var r = new Rect(LineWidth / 2f, LineWidth / 2f, layout.width - LineWidth, layout.height - LineWidth);
            if (float.IsNaN(r.width) || r.width <= Radius * 2f || r.height <= Radius * 2f)
            {
                return;
            }

            Painter2D painter = context.painter2D;
            painter.strokeColor = resolvedStyle.color;
            painter.lineWidth = LineWidth;

            DashedLine(painter, new Vector2(r.xMin + Radius, r.yMin), new Vector2(r.xMax - Radius, r.yMin));
            DashedLine(painter, new Vector2(r.xMax, r.yMin + Radius), new Vector2(r.xMax, r.yMax - Radius));
            DashedLine(painter, new Vector2(r.xMax - Radius, r.yMax), new Vector2(r.xMin + Radius, r.yMax));
            DashedLine(painter, new Vector2(r.xMin, r.yMax - Radius), new Vector2(r.xMin, r.yMin + Radius));

            Corner(painter, new Vector2(r.xMin + Radius, r.yMin + Radius), 180f);
            Corner(painter, new Vector2(r.xMax - Radius, r.yMin + Radius), 270f);
            Corner(painter, new Vector2(r.xMax - Radius, r.yMax - Radius), 0f);
            Corner(painter, new Vector2(r.xMin + Radius, r.yMax - Radius), 90f);
        }

        /// <summary>Starts and ends with a gap, so the corners read as dashes too.</summary>
        private static void DashedLine(Painter2D painter, Vector2 from, Vector2 to)
        {
            float length = Vector2.Distance(from, to);
            int dashes = Mathf.Max(1, Mathf.FloorToInt((length / Dash - 1f) / 2f));
            float step = length / (dashes * 2 + 1);
            Vector2 direction = (to - from).normalized;
            for (int i = 0; i < dashes; i++)
            {
                painter.BeginPath();
                painter.MoveTo(from + direction * (step * (i * 2 + 1)));
                painter.LineTo(from + direction * (step * (i * 2 + 2)));
                painter.Stroke();
            }
        }

        private static void Corner(Painter2D painter, Vector2 center, float startDegrees)
        {
            painter.BeginPath();
            painter.Arc(center, Radius, Angle.Degrees(startDegrees), Angle.Degrees(startDegrees + 90f));
            painter.Stroke();
        }
    }
}
