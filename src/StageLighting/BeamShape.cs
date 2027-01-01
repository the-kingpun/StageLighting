using UnityEngine;

namespace StageLighting
{
    /// <summary>
    /// Geometry of the visible beam. It is a set of nested cones, each drawn faintly: looking
    /// through the middle crosses all of them and looking through the edge crosses few, so the
    /// beam is soft-edged from every direction without a custom shader.
    /// </summary>
    internal static class BeamShape
    {
        public const int Shells = 10;
        public const int Segments = 40;
        public const int Rings = 12;

        /// <summary>Radius of the beam where it leaves the lens.</summary>
        public const float LensRadius = 0.3f;

        public static float RadiusAt(float distance, float coneAngle) =>
            LensRadius + distance * Mathf.Tan(coneAngle * 0.5f * Mathf.Deg2Rad);

        /// <param name="weights">Strength of each shell, where the strongest is 1.</param>
        /// <param name="edgeLengths">Free distance along the outside of the cone, evenly spaced around it.</param>
        /// <param name="centerLength">Free distance along the middle of the beam.</param>
        public static void Fill(Vector3[] vertices, Color[] colors, float range, float coneAngle, float[] weights, float centerLength, float[] edgeLengths)
        {
            int v = 0;
            for (int shell = 1; shell <= Shells; shell++)
            {
                float width = (float)shell / Shells;
                for (int seg = 0; seg < Segments; seg++)
                {
                    float around = (float)seg / Segments;
                    float a = around * 2f * Mathf.PI;
                    float cos = Mathf.Cos(a) * width, sin = Mathf.Sin(a) * width;

                    float e = around * edgeLengths.Length;
                    int e0 = (int)e;
                    float edge = Mathf.Lerp(edgeLengths[e0 % edgeLengths.Length], edgeLengths[(e0 + 1) % edgeLengths.Length], e - e0);
                    float length = Mathf.Min(range, Mathf.Lerp(centerLength, edge, width));

                    for (int ring = 0; ring < Rings; ring++)
                    {
                        float s = (float)ring / (Rings - 1);
                        float d = length * s * s; // rings are closer together near the lens
                        float r = RadiusAt(d, coneAngle);
                        float fade = 1f - d / range;
                        vertices[v] = new Vector3(cos * r, sin * r, d);
                        colors[v] = new Color(1f, 1f, 1f, weights[shell - 1] * fade * fade * Mathf.Sqrt(LensRadius / r));
                        v++;
                    }
                }
            }
        }

        public static int[] Triangles()
        {
            var t = new int[Shells * Segments * (Rings - 1) * 6];
            int i = 0;
            for (int shell = 0; shell < Shells; shell++)
            {
                int start = shell * Segments * Rings;
                for (int seg = 0; seg < Segments; seg++)
                {
                    int a = start + seg * Rings, b = start + (seg + 1) % Segments * Rings;
                    for (int ring = 0; ring < Rings - 1; ring++, a++, b++)
                    {
                        t[i++] = a; t[i++] = a + 1; t[i++] = b;
                        t[i++] = b; t[i++] = a + 1; t[i++] = b + 1;
                    }
                }
            }
            return t;
        }
    }
}
