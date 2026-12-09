using UnityEngine;

namespace Cardboard
{
    // Reshape the cutout's own panels and UVs into a dart. The face ends up on top,
    // and the lower part of the figure doubles back underneath the wings.
    internal sealed class FactoryPaperDart
    {
        internal const float TailFold = .38f;
        const float HalfSpan = .56f;
        const int ProfileSteps = 80;
        readonly FactoryCardboardBend sheet;
        readonly Vector3[] opened, closed, posed;

        internal FactoryPaperDart(Mesh source, FactoryCardboardBend sheet)
        {
            this.sheet = sheet;
            var flat = sheet.FlatPositions;
            var bounds = source.bounds;
            var profile = WidthProfile(source, bounds);
            opened = new Vector3[flat.Length];
            closed = new Vector3[flat.Length];
            posed = new Vector3[flat.Length];
            for (int i = 0; i < flat.Length; i++)
            {
                var vertex = flat[i];
                float height = Mathf.InverseLerp(bounds.min.y, bounds.max.y, vertex.y);
                float band = height * ProfileSteps;
                int row = Mathf.Min(ProfileSteps - 1, (int)band);
                float halfWidth = Mathf.Max(.065f, Mathf.Lerp(profile[row], profile[row + 1], band - row));
                float across = Mathf.Clamp((vertex.x - bounds.center.x) / halfWidth, -1.02f, 1.02f);
                float width = Mathf.Abs(across);
                float chord = Mathf.Pow(Mathf.InverseLerp(TailFold, 1f, height), 1.48f);
                float tuck = 1f - Mathf.InverseLerp(0f, TailFold, height);
                float halfSpan = Mathf.Lerp(HalfSpan, .008f, chord) * Mathf.Lerp(1f, .36f, tuck);
                float keel = Mathf.Lerp(.118f, .007f, chord);
                float rear = -.47f - width * .116f;
                float along = Mathf.Lerp(rear, .61f, chord) + tuck * .51f;
                float crossHeight = Mathf.Min(1f, width / .22f) * keel;
                crossHeight += Mathf.Max(0f, width - .22f) * (.04f + .035f * (1f - chord));
                crossHeight += Mathf.Max(0f, width - .87f) * .32f * (1f - chord);
                var root = new Vector3(0f, -keel - tuck * .18f, along);
                var panel = new Vector3(across * halfSpan, crossHeight - (vertex.z - bounds.center.z) * .31f, 0f);
                opened[i] = root + panel;
                closed[i] = root + Quaternion.AngleAxis(Mathf.Sign(across) * 67f, Vector3.forward) * panel;
            }
        }

        static float[] WidthProfile(Mesh source, Bounds bounds)
        {
            var vertices = source.vertices;
            var indices = source.triangles;
            var profile = new float[ProfileSteps + 1];
            for (int i = 0; i < indices.Length; i += 3)
            {
                RecordEdge(vertices[indices[i]], vertices[indices[i + 1]]);
                RecordEdge(vertices[indices[i + 1]], vertices[indices[i + 2]]);
                RecordEdge(vertices[indices[i + 2]], vertices[indices[i]]);
            }
            return profile;

            void RecordEdge(Vector3 lower, Vector3 upper)
            {
                if (lower.y > upper.y) (lower, upper) = (upper, lower);
                float a = Mathf.InverseLerp(bounds.min.y, bounds.max.y, lower.y) * ProfileSteps;
                float b = Mathf.InverseLerp(bounds.min.y, bounds.max.y, upper.y) * ProfileSteps;
                for (int i = Mathf.CeilToInt(a); i <= b; i++)
                {
                    float x = Mathf.Lerp(lower.x, upper.x, Mathf.InverseLerp(a, b, i));
                    profile[i] = Mathf.Max(profile[i], Mathf.Abs(x - bounds.center.x));
                }
            }
        }

        internal void Pose(Vector3 center, Vector3 scale, Quaternion turn, float blend, float spread)
        {
            var bent = sheet.BentPositions;
            for (int i = 0; i < posed.Length; i++)
            {
                var cardboard = turn * Vector3.Scale(bent[i] - center, scale);
                var dart = Vector3.LerpUnclamped(closed[i], opened[i], spread);
                posed[i] = Vector3.LerpUnclamped(cardboard, dart, blend);
            }
            sheet.Mesh.vertices = posed;
            sheet.Mesh.RecalculateNormals();
            sheet.Mesh.RecalculateTangents();
            sheet.Mesh.RecalculateBounds();
        }

        internal float LowestPoint(Quaternion rotation)
        {
            Vector3 up = Quaternion.Inverse(rotation) * Vector3.up;
            float bottom = float.PositiveInfinity;
            foreach (var vertex in posed) bottom = Mathf.Min(bottom, Vector3.Dot(vertex, up));
            return bottom;
        }
    }
}
