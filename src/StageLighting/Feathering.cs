using System.Collections.Generic;
using UnityEngine;

namespace StageLighting
{
    /// <summary>Softness of a light's edge, from 0 (sharp) to 100 (fades from the middle).</summary>
    internal static class Feathering
    {
        private const int Size = 256;

        private static readonly Dictionary<int, Texture2D> s_cookies = new Dictionary<int, Texture2D>();

        /// <summary>The mask that shapes the pool of light. Lights with the same feathering share it.</summary>
        public static Texture2D Cookie(float feather)
        {
            int key = Mathf.RoundToInt(feather);
            if (!s_cookies.TryGetValue(key, out Texture2D cookie) || cookie == null)
            {
                cookie = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true)
                {
                    name = "SL_Feather" + key,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                var pixels = new Color32[Size * Size];
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        float dx = (x + 0.5f) * 2f / Size - 1f, dy = (y + 0.5f) * 2f / Size - 1f;
                        byte v = (byte)(Brightness(Mathf.Sqrt(dx * dx + dy * dy), key) * 255f + 0.5f);
                        pixels[y * Size + x] = new Color32(v, v, v, v);
                    }
                }
                cookie.SetPixels32(pixels);
                cookie.Apply(false, true);
                s_cookies[key] = cookie;
            }
            return cookie;
        }

        /// <param name="radius">0 in the middle of the pool of light, 1 at its edge.</param>
        public static float Brightness(float radius, float feather)
        {
            // Even the sharpest edge is a few pixels wide, so that it isn't jagged. The outermost
            // pixels must stay dark, or the light would spill out of its cone.
            const float outer = 1f - 2f / Size;
            float inner = Mathf.Min(1f - feather / 100f, outer - 4f / Size);
            float t = Mathf.Clamp01((outer - radius) / (outer - inner));
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// How strongly to draw each shell of the visible beam, innermost first, adding up to 1.
        /// Only the outermost gives an even beam with a crisp edge. All alike gives a beam that
        /// fades evenly to its edge. More on the inside gathers it in the middle.
        /// </summary>
        public static void ShellWeights(float feather, float[] weights)
        {
            int n = weights.Length;
            float total = 0f;
            for (int i = 0; i < n; i++)
            {
                float sharp = i == n - 1 ? n : 0f;
                float diffuse = 2f * (n - i) / (n + 1f);
                weights[i] = feather < 50f ? Mathf.Lerp(sharp, 1f, feather / 50f) : Mathf.Lerp(1f, diffuse, feather / 50f - 1f);
                total += weights[i];
            }
            for (int i = 0; i < n; i++)
            {
                weights[i] /= total;
            }
        }
    }
}
