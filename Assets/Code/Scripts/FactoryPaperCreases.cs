using UnityEngine;

namespace Cardboard
{
    internal static class FactoryPaperCreases
    {
        const int Size = 512;

        internal static Texture2D Bake(Mesh mesh)
        {
            var vertices = mesh.vertices;
            var uv = mesh.uv;
            var triangles = mesh.triangles;
            var bounds = mesh.bounds;
            var pixels = new Color32[Size * Size];
            var halfTexel = new Vector2(.5f, .5f);
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int ia = triangles[i], ib = triangles[i + 1], ic = triangles[i + 2];
                Vector2 a = uv[ia] * Size, b = uv[ib] * Size, c = uv[ic] * Size;
                float area = Cross(b - a, c - a);
                if (Mathf.Abs(area) < .001f) continue;
                int left = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x, c.x)) - 1);
                int right = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x, c.x)) + 1);
                int bottom = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y, c.y)) - 1);
                int top = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y, c.y)) + 1);
                for (int y = bottom; y <= top; y++)
                for (int x = left; x <= right; x++)
                {
                    Vector2 sample = new Vector2(x, y) + halfTexel - a;
                    float wb = Cross(sample, c - a) / area;
                    float wc = Cross(b - a, sample) / area;
                    float wa = 1f - wb - wc;
                    if (wa < -.004f || wb < -.004f || wc < -.004f) continue;
                    Vector3 p = vertices[ia] * wa + vertices[ib] * wb + vertices[ic] * wc;
                    float width = Mathf.InverseLerp(bounds.min.x, bounds.max.x, p.x);
                    float height = Mathf.InverseLerp(bounds.min.y, bounds.max.y, p.y);
                    float nearest = 1f;
                    foreach (var crease in FactoryCardboardBend.CreaseFractions)
                    {
                        float line = crease.x + crease.y * .5f +
                            Mathf.Sin(width * 24f + crease.x * 17f) * .0035f +
                            (Mathf.PerlinNoise(width * 18f, crease.x * 20f) - .5f) * .018f;
                        if (Mathf.Abs(height - line) < Mathf.Abs(nearest)) nearest = height - line;
                    }
                    if (height >= FactoryPaperDart.TailFold)
                    {
                        float seam = (width - .5f) * 1.4f + Mathf.Sin(height * 40f) * .003f;
                        if (Mathf.Abs(seam) < Mathf.Abs(nearest)) nearest = seam;
                    }
                    if (Mathf.Abs(nearest) > .032f) continue;
                    float grain = Mathf.PerlinNoise(width * 190f, height * 410f);
                    float shadow = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Abs(nearest + .0035f) / .012f);
                    float ridge = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Abs(nearest - .005f) / .008f);
                    float wrinkles = (1f - Mathf.Abs(nearest) / .032f) * Mathf.Pow(grain, 3f) * .45f;
                    int pixel = y * Size + x;
                    pixels[pixel] = new Color32(
                        (byte)Mathf.Max(pixels[pixel].r, 255f * Mathf.Clamp01(shadow * (.55f + grain * .22f) + wrinkles)),
                        (byte)Mathf.Max(pixels[pixel].g, 255f * ridge * (.46f + grain * .35f)), 0, 255);
                }
            }
            var mask = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true)
            {
                name = mesh.name + " • paper fold marks",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear
            };
            mask.SetPixels32(pixels);
            mask.Apply(true, true);
            return mask;
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    }
}
