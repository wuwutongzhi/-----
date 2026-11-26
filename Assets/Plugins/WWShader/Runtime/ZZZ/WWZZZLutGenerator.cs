using UnityEngine;

namespace WWShader.ZZZ
{
    /// <summary>
    /// Procedural 32^3 linear Character LUT matching Blender_ZZZToonShading/zzz_toon/wardrobe_grade.py
    /// (30 fitted coefficients for the ZZZ wardrobe log-encoded character grade).
    /// Also converts external 1024x32 horizontal strip LUTs into Unity Texture3D assets.
    /// </summary>
    public static class WWZZZLutGenerator
    {
        private static readonly float[][] Coefficients =
        {
            new[] { 0.0388146f, 0.1623777f, 2.227196f, -0.1999062f, -0.4971674f, 4.0660804f, -0.7557303f, -0.0335246f,  0.5120636f,  0.047645f  },
            new[] { 0.0359009f, 0.5402850f, 2.7062778f, -2.2391472f,  3.0956677f, -0.5418941f, -0.2127096f, -0.0312229f,  0.1085177f,  0.0589339f },
            new[] { 0.0398335f, 0.1531300f, 2.162978f,  0.4944320f, -0.5906570f, 3.9507160f,  0.5346821f,  0.0142217f, -0.2011571f, -0.0130165f }
        };

        private static Texture3D s_RuntimeDefaultLut;

        public static Texture3D GetOrCreateDefaultLut(int size = 32)
        {
            if (s_RuntimeDefaultLut != null)
                return s_RuntimeDefaultLut;

            s_RuntimeDefaultLut = CreateProceduralWardrobeLut(size);
            s_RuntimeDefaultLut.hideFlags = HideFlags.HideAndDontSave;
            return s_RuntimeDefaultLut;
        }

        public static void DisposeRuntimeLut()
        {
            if (s_RuntimeDefaultLut != null)
            {
                Object.DestroyImmediate(s_RuntimeDefaultLut);
                s_RuntimeDefaultLut = null;
            }
        }

        public static Texture3D CreateProceduralWardrobeLut(int size = 32)
        {
            Texture3D tex = new Texture3D(size, size, size, TextureFormat.RGBAHalf, false)
            {
                name = "ZZZ_DefaultWardrobeLUT_32",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 0
            };

            Color[] pixels = new Color[size * size * size];
            float inv = 1f / (size - 1);

            for (int b = 0; b < size; b++)
            {
                float blue = b * inv;
                for (int g = 0; g < size; g++)
                {
                    float green = g * inv;
                    for (int r = 0; r < size; r++)
                    {
                        float red = r * inv;
                        float low = Mathf.Min(red, Mathf.Min(green, blue));
                        float high = Mathf.Max(red, Mathf.Max(green, blue));

                        float outR = EvaluateChannel(0, red, low, high);
                        float outG = EvaluateChannel(1, green, low, high);
                        float outB = EvaluateChannel(2, blue, low, high);

                        int idx = r + g * size + b * size * size;
                        pixels[idx] = new Color(outR, outG, outB, 1f);
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, false);
            return tex;
        }

        /// <summary>
        /// Converts a horizontal strip LUT (width = N*N, height = N, DDS row 0 at bottom) to Texture3D.
        /// </summary>
        public static Texture3D CreateFromStripTexture(Texture2D strip)
        {
            if (strip == null)
                return null;

            int size = strip.height;
            if (strip.width != size * size || size < 2)
                return null;

            Color[] src = strip.GetPixels();
            Color[] dst = new Color[size * size * size];

            for (int z = 0; z < size; z++)
            {
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        int srcX = z * size + x;
                        int srcIdx = y * strip.width + srcX;
                        int dstIdx = x + y * size + z * size * size;
                        dst[dstIdx] = src[srcIdx];
                    }
                }
            }

            Texture3D tex = new Texture3D(size, size, size, TextureFormat.RGBAHalf, false)
            {
                name = strip.name + "_3D",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 0
            };
            tex.SetPixels(dst);
            tex.Apply(false, false);
            return tex;
        }

        private static float EvaluateChannel(int channel, float value, float low, float high)
        {
            float[] c = Coefficients[channel];
            float toe = c[0], gain = c[1], power = c[2];
            float a = c[3], b = c[4], cc = c[5];
            float d = c[6], e = c[7], f = c[8], g = c[9];

            float x = 2f * Mathf.Max(value - toe, 0f);
            float baseVal = gain * Mathf.Pow(x, power) * (1f + x * (a + x * (b + x * cc)));
            float upper = high - value;
            float lower = value - low;
            float chroma = 1f + upper * (d + upper * f) + lower * (e + lower * g);
            return Mathf.Clamp01(baseVal * chroma);
        }
    }
}
