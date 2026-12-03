#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Nyangrak.EditorTools
{
    /// <summary>
    /// Procedural PBR texture factory for the Nyangrak back-alley world.
    /// Every map is authored with plain pixel math (value noise, fbm, worley,
    /// brick/plank patterns, hand-drawn decals) and written as a real PNG asset.
    /// Normal maps are derived from height maps with a Sobel filter.
    /// </summary>
    public static class NyangrakTextureFactory
    {
        private const string TextureFolder = "Assets/Art/Textures";
        private const int Size = 512;
        private const int SmallSize = 256;

        private static readonly Dictionary<string, SurfacePair> PairCache =
            new Dictionary<string, SurfacePair>();
        private static readonly Dictionary<string, Texture2D> SingleCache =
            new Dictionary<string, Texture2D>();
        private static bool _forceAll;

        private struct SurfaceData
        {
            public Color[] Albedo;
            public float[] HeightMap;
            public int Size;
        }

        private struct SurfacePair
        {
            public Texture2D Albedo;
            public Texture2D Normal;
        }

        // ------------------------------------------------------------------
        // Public API
        // ------------------------------------------------------------------

        /// <summary>Menu / batch-mode entry point (parameterless for -executeMethod).</summary>
        [MenuItem("Nyangrak/Art/Regenerate All Procedural Textures")]
        public static void RegenerateAllFromMenu()
        {
            EnsureAllTextures(true);
        }

        public static void EnsureAllTextures(bool forceRegenerate = false)
        {
            _forceAll = forceRegenerate;
            try
            {
                Directory.CreateDirectory(FolderAbsolute);

                GetBrickAlbedo();
                GetBrickNormal();
                GetConcreteAlbedo();
                GetConcreteNormal();
                GetAsphaltAlbedo();
                GetAsphaltNormal();
                GetCardboardAlbedo();
                GetCardboardNormal();
                GetACLouverAlbedo();
                GetACLouverNormal();

                GetWoodCrateAlbedo();
                GetHazardStripeAlbedo();
                GetAwningStripeAlbedo();

                string[] furStyles =
                {
                    "tabby_orange", "calico", "black_scar", "tuxedo",
                    "grey_tabby", "boss_tiger", "pollock_scales"
                };
                for (int i = 0; i < furStyles.Length; i++)
                {
                    GetCatFurTexture(furStyles[i]);
                }

                GetBoxHelmetTexture();
                GetTunaCanLabelTexture();
                GetNeonBackdropTexture("nyangrak",
                    new Color(0.02f, 0.035f, 0.07f),
                    new Color(0.15f, 0.95f, 1f));

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("[NyangrakTextureFactory] Procedural texture set is ready in " + TextureFolder);
            }
            finally
            {
                _forceAll = false;
            }
        }

        public static Texture2D GetBrickAlbedo() => EnsurePair("Brick", 2.6f, BuildBrick).Albedo;
        public static Texture2D GetBrickNormal() => EnsurePair("Brick", 2.6f, BuildBrick).Normal;

        public static Texture2D GetConcreteAlbedo() => EnsurePair("Concrete", 2.0f, BuildConcrete).Albedo;
        public static Texture2D GetConcreteNormal() => EnsurePair("Concrete", 2.0f, BuildConcrete).Normal;

        public static Texture2D GetAsphaltAlbedo() => EnsurePair("Asphalt", 2.2f, BuildAsphalt).Albedo;
        public static Texture2D GetAsphaltNormal() => EnsurePair("Asphalt", 2.2f, BuildAsphalt).Normal;

        public static Texture2D GetCardboardAlbedo() => EnsurePair("Cardboard", 1.8f, BuildCardboard).Albedo;
        public static Texture2D GetCardboardNormal() => EnsurePair("Cardboard", 1.8f, BuildCardboard).Normal;

        public static Texture2D GetACLouverAlbedo() => EnsurePair("ACLouver", 2.4f, BuildACLouver).Albedo;
        public static Texture2D GetACLouverNormal() => EnsurePair("ACLouver", 2.4f, BuildACLouver).Normal;

        public static Texture2D GetWoodCrateAlbedo() =>
            EnsureSingle("WoodCrate_Albedo", Size, BuildWoodCratePixels);

        public static Texture2D GetHazardStripeAlbedo() =>
            EnsureSingle("HazardStripe_Albedo", SmallSize, BuildHazardPixels);

        public static Texture2D GetAwningStripeAlbedo() =>
            EnsureSingle("AwningStripe_Albedo", SmallSize, BuildAwningPixels);

        public static Texture2D GetCatFurTexture(string style)
        {
            string key = NormalizeFurStyle(style);
            return EnsureSingle("CatFur_" + key + "_Albedo", SmallSize, () => BuildFurPixels(key));
        }

        public static Texture2D GetBoxHelmetTexture() =>
            EnsureSingle("BoxHelmet_Albedo", SmallSize, BuildBoxHelmetPixels);

        public static Texture2D GetTunaCanLabelTexture() =>
            EnsureSingle("TunaCanLabel_Albedo", SmallSize, BuildTunaLabelPixels);

        public static Texture2D GetNeonBackdropTexture(string id, Color bgColor, Color borderColor)
        {
            string safeId = Sanitize(string.IsNullOrEmpty(id) ? "neon" : id);
            string key = "Neon_" + safeId + "_" + ColorUtility.ToHtmlStringRGB(bgColor) +
                         "_" + ColorUtility.ToHtmlStringRGB(borderColor);
            return EnsureSingle(key + "_Albedo", SmallSize, () => BuildNeonPixels(bgColor, borderColor));
        }

        // ------------------------------------------------------------------
        // Asset pipeline
        // ------------------------------------------------------------------

        private static string FolderAbsolute =>
            Path.Combine(Application.dataPath, "Art", "Textures");

        private static string AbsolutePath(string fileName) => Path.Combine(FolderAbsolute, fileName + ".png");

        private static string AssetPath(string fileName) => TextureFolder + "/" + fileName + ".png";

        private static SurfacePair EnsurePair(string key, float normalStrength, Func<SurfaceData> build)
        {
            SurfacePair cached;
            if (!_forceAll && PairCache.TryGetValue(key, out cached) &&
                cached.Albedo != null && cached.Normal != null)
            {
                return cached;
            }

            string albedoName = key + "_Albedo";
            string normalName = key + "_Normal";
            string albedoPath = AssetPath(albedoName);
            string normalPath = AssetPath(normalName);

            Texture2D albedo = null;
            Texture2D normal = null;
            if (!_forceAll)
            {
                if (File.Exists(AbsolutePath(albedoName))) albedo = LoadTexture(albedoPath, false);
                if (File.Exists(AbsolutePath(normalName))) normal = LoadTexture(normalPath, true);
            }

            // If either half is missing (or failed to import), rebuild both together so the
            // normal map always matches the albedo that shipped with it.
            if (albedo == null || normal == null)
            {
                SurfaceData data = build();
                SaveAlbedo(albedoName, data);
                SaveNormal(normalName, data, normalStrength);
                albedo = LoadTexture(albedoPath, false);
                normal = LoadTexture(normalPath, true);
            }

            SurfacePair pair = new SurfacePair
            {
                Albedo = albedo,
                Normal = normal
            };
            PairCache[key] = pair;
            return pair;
        }

        private static Texture2D EnsureSingle(string name, int size, Func<Color[]> build)
        {
            Texture2D cached;
            if (!_forceAll && SingleCache.TryGetValue(name, out cached) && cached != null)
            {
                return cached;
            }

            string path = AssetPath(name);
            Texture2D loaded = null;

            if (!_forceAll && File.Exists(AbsolutePath(name)))
            {
                loaded = LoadTexture(path, false);
            }

            // Treat a null import result as missing so a broken asset self-heals.
            if (loaded == null)
            {
                Color[] pixels = build();
                Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
                texture.SetPixels(pixels);
                texture.Apply(false, false);
                byte[] png = texture.EncodeToPNG();
                UnityEngine.Object.DestroyImmediate(texture);

                Directory.CreateDirectory(FolderAbsolute);
                File.WriteAllBytes(AbsolutePath(name), png);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                ConfigureImporter(path, false);
                loaded = LoadTexture(path, false);
            }

            SingleCache[name] = loaded;
            return loaded;
        }

        private static void SaveAlbedo(string name, SurfaceData data)
        {
            Texture2D texture = new Texture2D(data.Size, data.Size, TextureFormat.RGBA32, false, false);
            texture.SetPixels(data.Albedo);
            texture.Apply(false, false);
            byte[] png = texture.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(texture);

            Directory.CreateDirectory(FolderAbsolute);
            File.WriteAllBytes(AbsolutePath(name), png);
            AssetDatabase.ImportAsset(AssetPath(name), ImportAssetOptions.ForceUpdate);
            ConfigureImporter(AssetPath(name), false);
        }

        private static void SaveNormal(string name, SurfaceData data, float strength)
        {
            Color[] normals = BuildNormalPixels(data.HeightMap, data.Size, strength);
            Texture2D texture = new Texture2D(data.Size, data.Size, TextureFormat.RGBA32, false, true);
            texture.SetPixels(normals);
            texture.Apply(false, false);
            byte[] png = texture.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(texture);

            Directory.CreateDirectory(FolderAbsolute);
            File.WriteAllBytes(AbsolutePath(name), png);
            AssetDatabase.ImportAsset(AssetPath(name), ImportAssetOptions.ForceUpdate);
            ConfigureImporter(AssetPath(name), true);
        }

        private static Color[] BuildNormalPixels(float[] height, int size, float strength)
        {
            Color[] normals = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                int ym = (y - 1 + size) % size;
                int yp = (y + 1) % size;
                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size;
                    int xp = (x + 1) % size;

                    float tl = height[ym * size + xm];
                    float tc = height[ym * size + x];
                    float tr = height[ym * size + xp];
                    float ml = height[y * size + xm];
                    float mr = height[y * size + xp];
                    float bl = height[yp * size + xm];
                    float bc = height[yp * size + x];
                    float br = height[yp * size + xp];

                    float gx = (tr + 2f * mr + br) - (tl + 2f * ml + bl);
                    float gy = (bl + 2f * bc + br) - (tl + 2f * tc + tr);

                    Vector3 n = new Vector3(-gx * strength, -gy * strength, 1f).normalized;
                    normals[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f,
                        n.z * 0.5f + 0.5f, 1f);
                }
            }
            return normals;
        }

        private static Texture2D LoadTexture(string path, bool isNormal)
        {
            ConfigureImporter(path, isNormal);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static void ConfigureImporter(string path, bool isNormal)
        {
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return;

            TextureImporterType type = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            TextureImporterCompression compression = isNormal
                ? TextureImporterCompression.Uncompressed
                : TextureImporterCompression.CompressedHQ;

            bool dirty = false;
            if (importer.textureType != type) { importer.textureType = type; dirty = true; }
            if (importer.sRGBTexture != !isNormal) { importer.sRGBTexture = !isNormal; dirty = true; }
            if (importer.wrapMode != TextureWrapMode.Repeat) { importer.wrapMode = TextureWrapMode.Repeat; dirty = true; }
            if (importer.anisoLevel != 4) { importer.anisoLevel = 4; dirty = true; }
            if (importer.filterMode != FilterMode.Bilinear) { importer.filterMode = FilterMode.Bilinear; dirty = true; }
            if (!importer.mipmapEnabled) { importer.mipmapEnabled = true; dirty = true; }
            if (importer.maxTextureSize != 1024) { importer.maxTextureSize = 1024; dirty = true; }
            if (importer.textureCompression != compression) { importer.textureCompression = compression; dirty = true; }

            if (dirty) importer.SaveAndReimport();
        }

        // ------------------------------------------------------------------
        // Noise / math helpers
        // ------------------------------------------------------------------

        private static float Hash01(int x, int y, uint seed)
        {
            unchecked
            {
                uint h = (uint)x * 374761393u;
                h += (uint)y * 668265263u;
                h += seed * 2246822519u;
                h ^= h >> 13;
                h *= 1274126177u;
                h ^= h >> 16;
                return (h & 0x00FFFFFFu) / 16777215f;
            }
        }

        private static int Wrap(int value, int period)
        {
            int result = value % period;
            return result < 0 ? result + period : result;
        }

        private static float TileNoise(float u, float v, int period, uint seed)
        {
            float x = u * period;
            float y = v * period;
            int xi = Mathf.FloorToInt(x);
            int yi = Mathf.FloorToInt(y);
            float fx = x - xi;
            float fy = y - yi;
            float sx = fx * fx * (3f - 2f * fx);
            float sy = fy * fy * (3f - 2f * fy);

            int x0 = Wrap(xi, period);
            int x1 = Wrap(xi + 1, period);
            int y0 = Wrap(yi, period);
            int y1 = Wrap(yi + 1, period);

            float a = Hash01(x0, y0, seed);
            float b = Hash01(x1, y0, seed);
            float c = Hash01(x0, y1, seed);
            float d = Hash01(x1, y1, seed);

            return Mathf.Lerp(Mathf.Lerp(a, b, sx), Mathf.Lerp(c, d, sx), sy);
        }

        private static float Fbm(float u, float v, int period, int octaves, uint seed,
            float gain = 0.5f, float lacunarity = 2f)
        {
            float sum = 0f;
            float amplitude = 0.5f;
            float total = 0f;
            float p = Mathf.Max(1, period);

            for (int i = 0; i < octaves; i++)
            {
                sum += TileNoise(u, v, Mathf.Max(1, Mathf.RoundToInt(p)), seed + (uint)i * 1013u) * amplitude;
                total += amplitude;
                amplitude *= gain;
                p *= lacunarity;
            }

            return total > 0f ? sum / total : 0f;
        }

        private static float Voronoi(float u, float v, int cells, uint seed, out float second)
        {
            float x = u * cells;
            float y = v * cells;
            int xi = Mathf.FloorToInt(x);
            int yi = Mathf.FloorToInt(y);
            float first = 99f;
            second = 99f;

            for (int oy = -1; oy <= 1; oy++)
            {
                for (int ox = -1; ox <= 1; ox++)
                {
                    int cx = Wrap(xi + ox, cells);
                    int cy = Wrap(yi + oy, cells);
                    float jx = Hash01(cx, cy, seed);
                    float jy = Hash01(cx, cy, seed + 911u);
                    float dx = (xi + ox + jx) - x;
                    float dy = (yi + oy + jy) - y;
                    float distance = Mathf.Sqrt(dx * dx + dy * dy);

                    if (distance < first)
                    {
                        second = first;
                        first = distance;
                    }
                    else if (distance < second)
                    {
                        second = distance;
                    }
                }
            }

            return first;
        }

        private static float PixelNoise(int x, int y, int size, uint seed) =>
            Hash01(Wrap(x, size), Wrap(y, size), seed);

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            if (Mathf.Approximately(edge0, edge1)) return x < edge0 ? 0f : 1f;
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static float Luminance(Color color) =>
            color.r * 0.299f + color.g * 0.587f + color.b * 0.114f;

        private static Color Shade(Color color, float multiplier) =>
            new Color(color.r * multiplier, color.g * multiplier, color.b * multiplier, color.a);

        private static Color Mix(Color a, Color b, float t) => Color.Lerp(a, b, Mathf.Clamp01(t));

        /// <summary>Bilinear wrapper sample over a tileable pixel buffer (no Texture2D readback).</summary>
        private static Color SampleBilinear(Color[] pixels, int size, float u, float v)
        {
            float x = u * size - 0.5f;
            float y = v * size - 0.5f;
            int x0 = Mathf.FloorToInt(x);
            int y0 = Mathf.FloorToInt(y);
            float fx = x - x0;
            float fy = y - y0;

            Color c00 = pixels[Wrap(y0, size) * size + Wrap(x0, size)];
            Color c10 = pixels[Wrap(y0, size) * size + Wrap(x0 + 1, size)];
            Color c01 = pixels[Wrap(y0 + 1, size) * size + Wrap(x0, size)];
            Color c11 = pixels[Wrap(y0 + 1, size) * size + Wrap(x0 + 1, size)];

            return Color.Lerp(Color.Lerp(c00, c10, fx), Color.Lerp(c01, c11, fx), fy);
        }

        // ------------------------------------------------------------------
        // Drawing helpers (all coordinates wrap for seamless tiling)
        // ------------------------------------------------------------------

        private static void BlendPixel(Color[] pixels, int size, int x, int y, Color color, float alpha)
        {
            if (alpha <= 0f) return;
            int index = Wrap(y, size) * size + Wrap(x, size);
            pixels[index] = Color.Lerp(pixels[index], color, Mathf.Clamp01(alpha));
        }

        private static void FillRect(Color[] pixels, int size, int x0, int y0, int width, int height,
            Color color, float alpha)
        {
            for (int y = y0; y < y0 + height; y++)
            {
                for (int x = x0; x < x0 + width; x++)
                {
                    BlendPixel(pixels, size, x, y, color, alpha);
                }
            }
        }

        private static void DrawDisc(Color[] pixels, int size, float centerX, float centerY, float radius,
            Color color, float alpha)
        {
            int minX = Mathf.FloorToInt(centerX - radius) - 1;
            int maxX = Mathf.CeilToInt(centerX + radius) + 1;
            int minY = Mathf.FloorToInt(centerY - radius) - 1;
            int maxY = Mathf.CeilToInt(centerY + radius) + 1;

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float dx = x + 0.5f - centerX;
                    float dy = y + 0.5f - centerY;
                    float distance = Mathf.Sqrt(dx * dx + dy * dy);
                    float falloff = SmoothStep(radius, radius - 1.1f, distance);
                    BlendPixel(pixels, size, x, y, color, alpha * falloff);
                }
            }
        }

        private static void DrawLine(Color[] pixels, int size, float x0, float y0, float x1, float y1,
            float thickness, Color color, float alpha, float jitter = 0f, int seed = 0)
        {
            float dx = x1 - x0;
            float dy = y1 - y0;
            int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(dx * dx + dy * dy)));

            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                float jx = jitter > 0f ? (Hash01(i, seed, 733u) - 0.5f) * jitter : 0f;
                float jy = jitter > 0f ? (Hash01(i, seed + 41, 733u) - 0.5f) * jitter : 0f;
                DrawDisc(pixels, size, Mathf.Lerp(x0, x1, t) + jx, Mathf.Lerp(y0, y1, t) + jy,
                    thickness * 0.5f, color, alpha);
            }
        }

        // ------------------------------------------------------------------
        // 1. Korean back-alley red brick
        // ------------------------------------------------------------------

        private static SurfaceData BuildBrick()
        {
            int size = Size;
            Color[] pixels = new Color[size * size];
            float[] height = new float[size * size];

            const int columns = 4;
            const int rows = 8;
            float brickW = size / (float)columns;
            float brickH = size / (float)rows;
            const float mortar = 5f;

            Color mortarColor = new Color(0.42f, 0.40f, 0.37f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;

                    int row = Mathf.FloorToInt(y / brickH);
                    float offset = (row % 2 == 0) ? 0f : brickW * 0.5f;
                    float localX = Mathf.Repeat(x - offset, brickW);
                    float localY = Mathf.Repeat(y, brickH);

                    int col = Mathf.FloorToInt(Mathf.Repeat(x - offset, size) / brickW);
                    float brickSeed = Hash01(col, row, 77u);
                    float brickSeed2 = Hash01(col, row, 913u);

                    bool inMortar = localX < mortar || localY < mortar;

                    // Bevel: distance to the nearest brick edge, used by both albedo and height.
                    float edge = Mathf.Min(Mathf.Min(localX, brickW - localX),
                        Mathf.Min(localY, brickH - localY));
                    float bevel = SmoothStep(0f, 7f, edge);

                    Color brickColor = Color.Lerp(
                        new Color(0.52f, 0.21f, 0.14f),
                        new Color(0.68f, 0.32f, 0.20f),
                        brickSeed);
                    brickColor = Mix(brickColor, new Color(0.45f, 0.19f, 0.16f), brickSeed2 * 0.35f);

                    // Per-brick grain and chipped faces.
                    float grain = Fbm(u, v, 48, 4, 1201u + (uint)(row * 31 + col));
                    float chip = Fbm(u, v, 96, 3, 5501u + (uint)(row * 17 + col));
                    brickColor = Shade(brickColor, 0.82f + grain * 0.38f);
                    brickColor = Mix(brickColor, new Color(0.83f, 0.56f, 0.36f), chip * chip * 0.28f);

                    // Weathering: soot at the top, damp moss toward the bottom.
                    float soot = SmoothStep(0.55f, 1f, v) * (0.35f + Fbm(u, v, 12, 3, 3301u) * 0.65f);
                    float damp = SmoothStep(0.35f, 0f, v) * Fbm(u, v, 10, 3, 4409u);
                    float moss = damp * damp * 0.55f;
                    float streaks = Fbm(u * 0.35f, v, 16, 3, 8101u);
                    streaks = SmoothStep(0.42f, 0.78f, streaks) * 0.22f;

                    Color surface = brickColor;
                    surface = Mix(surface, new Color(0.20f, 0.18f, 0.17f), soot * 0.55f);
                    surface = Mix(surface, new Color(0.29f, 0.36f, 0.21f), moss);
                    surface = Mix(surface, new Color(0.33f, 0.30f, 0.28f), streaks);

                    Color joint = Shade(mortarColor, 0.75f + grain * 0.45f);
                    joint = Mix(joint, new Color(0.26f, 0.25f, 0.23f), soot * 0.4f);

                    Color final = inMortar ? joint : Shade(surface, 0.78f + bevel * 0.26f);
                    final.a = 1f;
                    pixels[y * size + x] = final;

                    float surfaceHeight = inMortar
                        ? 0.22f + grain * 0.12f
                        : 0.78f + grain * 0.10f - chip * 0.08f;
                    float bevelHeight = inMortar ? 0f : (bevel - 0.55f) * 0.22f;
                    height[y * size + x] = Mathf.Clamp01(surfaceHeight + bevelHeight);
                }
            }

            return new SurfaceData { Albedo = pixels, HeightMap = height, Size = size };
        }

        // ------------------------------------------------------------------
        // 2. Poured concrete with form seams, cracks and damp base
        // ------------------------------------------------------------------

        private static SurfaceData BuildConcrete()
        {
            int size = Size;
            Color[] pixels = new Color[size * size];
            float[] height = new float[size * size];

            Color baseColor = new Color(0.55f, 0.55f, 0.52f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;

                    float coarse = Fbm(u, v, 6, 4, 2201u);
                    float fine = Fbm(u, v, 64, 4, 3301u);
                    float pores = Voronoi(u, v, 96, 4409u, out float second);
                    float poreMask = SmoothStep(0.16f, 0.02f, pores);

                    Color color = Shade(baseColor, 0.86f + coarse * 0.30f);
                    color = Shade(color, 0.94f + fine * 0.14f);
                    color = Mix(color, new Color(0.38f, 0.38f, 0.36f), poreMask * 0.55f);

                    // Formwork panel seams: one horizontal and one vertical joint.
                    float seamV = SmoothStep(0.004f, 0f, Mathf.Abs(v - 0.5f));
                    float seamH = SmoothStep(0.004f, 0f, Mathf.Abs(u - 0.0f));
                    float seam = Mathf.Max(seamV, seamH);
                    color = Mix(color, new Color(0.34f, 0.34f, 0.33f), seam * 0.85f);

                    // Tie-rod holes along the seams.
                    float tieHole = 0f;
                    for (int t = 0; t < 4; t++)
                    {
                        float hx = 0.125f + t * 0.25f;
                        float dx = (u - hx) * size;
                        float dy = (v - 0.5f) * size;
                        tieHole = Mathf.Max(tieHole, SmoothStep(4.2f, 2.4f, Mathf.Sqrt(dx * dx + dy * dy)));
                    }
                    color = Mix(color, new Color(0.22f, 0.22f, 0.21f), tieHole * 0.8f);

                    // Hairline cracks branching downward.
                    float crackWarp = Fbm(u, v, 8, 3, 7717u) * 0.035f;
                    float crackA = Mathf.Abs(Mathf.Repeat(u + crackWarp, 1f) - 0.31f);
                    float crackB = Mathf.Abs(Mathf.Repeat(u * 1.37f + 0.5f - crackWarp, 1f) - 0.68f);
                    float crackMask = Mathf.Min(
                        SmoothStep(0.0035f, 0.0005f, crackA),
                        SmoothStep(0.55f, 0.85f, Fbm(u, v, 9, 2, 8819u)));
                    crackMask = Mathf.Max(crackMask, Mathf.Min(
                        SmoothStep(0.003f, 0.0004f, crackB),
                        SmoothStep(0.6f, 0.9f, Fbm(u, v, 7, 2, 9931u))));
                    color = Mix(color, new Color(0.30f, 0.29f, 0.28f), crackMask * 0.9f);

                    // Damp waterline and faint algae near the bottom.
                    float waterLine = SmoothStep(0.30f, 0.02f, v);
                    float algae = SmoothStep(0.18f, 0f, v) * Fbm(u, 0.4f + v, 12, 3, 5507u);
                    color = Mix(color, new Color(0.33f, 0.36f, 0.31f), waterLine * 0.42f);
                    color = Mix(color, new Color(0.31f, 0.40f, 0.25f), algae * algae * 0.5f);

                    // Broad staining splotches.
                    float stain = Fbm(u * 1.3f, v * 0.7f, 5, 3, 6619u);
                    color = Mix(color, new Color(0.44f, 0.43f, 0.40f), SmoothStep(0.55f, 0.85f, stain) * 0.28f);

                    color.a = 1f;
                    pixels[y * size + x] = color;

                    float h = 0.62f + coarse * 0.16f + fine * 0.10f;
                    h -= poreMask * 0.22f;
                    h -= seam * 0.30f;
                    h -= tieHole * 0.26f;
                    h -= crackMask * 0.18f;
                    height[y * size + x] = Mathf.Clamp01(h);
                }
            }

            return new SurfaceData { Albedo = pixels, HeightMap = height, Size = size };
        }

        // ------------------------------------------------------------------
        // 3. Wet back-alley asphalt
        // ------------------------------------------------------------------

        private static SurfaceData BuildAsphalt()
        {
            int size = Size;
            Color[] pixels = new Color[size * size];
            float[] height = new float[size * size];

            // Monotone puddle field: one dominant low basin with soft feathered edges.
            float[] puddle = new float[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;
                    float basin = Fbm(u, v, 3, 4, 12007u);
                    float rim = Fbm(u, v, 7, 2, 13009u);
                    puddle[y * size + x] = Mathf.Clamp01((basin - 0.48f) * 3.2f - rim * 0.25f);
                }
            }

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;

                    float aggregate = Voronoi(u, v, 64, 1801u, out float secondAggregate);
                    float grit = Voronoi(u, v, 160, 2903u, out _);
                    float grain = PixelNoise(x, y, size, 3907u);
                    float broad = Fbm(u, v, 8, 3, 4909u);

                    // Stone aggregate sits on dark bitumen; tight edges come from worley.
                    float stone = SmoothStep(0.62f, 0.30f, aggregate);
                    float stoneShade = 0.55f + Hash01(x / 8, y / 8, 5903u) * 0.45f;

                    Color bitumen = new Color(0.155f, 0.155f, 0.16f);
                    Color aggregateColor = Shade(new Color(0.47f, 0.47f, 0.46f), stoneShade);
                    Color color = Mix(bitumen, aggregateColor, stone * 0.72f);
                    color = Shade(color, 0.86f + grain * 0.22f + broad * 0.16f);

                    // Wet pooling: darker, cooler, slightly reflective sheen band.
                    float wet = puddle[y * size + x];
                    color = Mix(color, new Color(0.055f, 0.065f, 0.085f), wet * 0.85f);
                    color = Mix(color, Color.Lerp(color, new Color(0.22f, 0.27f, 0.33f), 0.5f),
                        wet * wet * 0.35f);

                    // Crack network: irregular worley borders plus long directional fissures.
                    float crackEdge = SmoothStep(0.055f, 0.012f, secondAggregate - aggregate);
                    float fissure = Mathf.Abs(Mathf.Repeat(u * 1.6f + Fbm(u, v, 6, 3, 6907u) * 0.09f, 1f) - 0.42f);
                    float fissureMask = SmoothStep(0.004f, 0.0008f, fissure) *
                                         SmoothStep(0.45f, 0.8f, Fbm(u, v, 5, 2, 7907u));
                    float crack = Mathf.Max(crackEdge * 0.8f, fissureMask);
                    color = Mix(color, new Color(0.03f, 0.03f, 0.035f), crack * (1f - wet * 0.55f));

                    // Drainage staining along the tile border.
                    float border = Mathf.Min(
                        Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                    float gutter = SmoothStep(0.075f, 0.012f, border) *
                                   (0.5f + Fbm(u, v, 14, 2, 8903u) * 0.5f);
                    color = Mix(color, new Color(0.12f, 0.13f, 0.13f), gutter * 0.45f);
                    color = Mix(color, new Color(0.30f, 0.28f, 0.16f), gutter * gutter * 0.18f);

                    color.a = 1f;
                    pixels[y * size + x] = color;

                    float h = 0.55f + stone * 0.30f + grain * 0.10f - grit * 0.05f;
                    h -= crack * 0.26f;
                    h -= gutter * 0.12f;
                    h -= wet * 0.22f;
                    // Ripples inside the puddle keep the reflection from looking flat.
                    h += wet * Fbm(u, v, 22, 2, 9907u) * 0.06f;
                    height[y * size + x] = Mathf.Clamp01(h);
                }
            }

            return new SurfaceData { Albedo = pixels, HeightMap = height, Size = size };
        }

        // ------------------------------------------------------------------
        // 4. Corrugated cardboard box
        // ------------------------------------------------------------------

        private static SurfaceData BuildCardboard()
        {
            int size = Size;
            Color[] pixels = new Color[size * size];
            float[] height = new float[size * size];

            Color kraft = new Color(0.72f, 0.55f, 0.35f);
            const int flutes = 34;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;

                    // Vertical flute ridges: visible fibre bands running with the grain.
                    float flute = Mathf.Abs(Mathf.Sin(u * Mathf.PI * 2f * flutes));
                    float fluteShade = Mathf.Lerp(0.80f, 1.06f, flute);

                    float fibre = Fbm(u * 0.25f, v * 2.5f, 40, 4, 2101u);
                    float blotch = Fbm(u, v, 7, 3, 3203u);
                    float speck = Hash01(x, y, 4307u);
                    float speckMask = speck > 0.985f ? 1f : 0f;

                    Color color = Shade(kraft, fluteShade * (0.88f + fibre * 0.26f));
                    color = Mix(color, new Color(0.60f, 0.44f, 0.27f), blotch * 0.30f);
                    color = Mix(color, new Color(0.36f, 0.25f, 0.14f), speckMask * 0.7f);

                    // Packing tape strip across the middle with a sheen gradient.
                    float tape = SmoothStep(0.115f, 0.095f, Mathf.Abs(v - 0.5f));
                    float tapeSheen = SmoothStep(0.0f, 1f, Mathf.Abs(u - 0.5f) * 2f);
                    Color tapeColor = Color.Lerp(new Color(0.78f, 0.71f, 0.52f), new Color(0.90f, 0.85f, 0.66f), 1f - tapeSheen);
                    color = Mix(color, tapeColor, tape * 0.88f);

                    // Shipping label: pale rectangle with barcode-like ink rows.
                    if (u > 0.60f && u < 0.92f && v > 0.60f && v < 0.83f)
                    {
                        color = Mix(color, new Color(0.93f, 0.92f, 0.88f), 0.95f);
                        float lx = (u - 0.60f) / 0.32f;
                        float ly = (v - 0.60f) / 0.23f;
                        if (ly > 0.70f && ly < 0.86f)
                        {
                            float bar = Mathf.Repeat(lx * 34f, 1f);
                            if (bar < 0.55f) color = Mix(color, new Color(0.10f, 0.10f, 0.10f), 0.9f);
                        }
                        else if (ly > 0.34f && ly < 0.62f)
                        {
                            float line = Mathf.Repeat(ly * 22f, 1f);
                            if (line < 0.30f) color = Mix(color, new Color(0.25f, 0.25f, 0.25f), 0.65f);
                        }
                        if (lx < 0.03f || lx > 0.97f || ly < 0.03f || ly > 0.97f)
                            color = Mix(color, new Color(0.62f, 0.60f, 0.55f), 0.5f);
                    }

                    // Scuffed edges and handling wear.
                    float edge = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                    float scuff = SmoothStep(0.06f, 0f, edge) * (0.4f + fibre * 0.6f);
                    color = Mix(color, new Color(0.52f, 0.38f, 0.23f), scuff * 0.55f);

                    color.a = 1f;
                    pixels[y * size + x] = color;

                    float h = 0.35f + flute * 0.42f + fibre * 0.12f;
                    h += tape * 0.14f;
                    height[y * size + x] = Mathf.Clamp01(h);
                }
            }

            return new SurfaceData { Albedo = pixels, HeightMap = height, Size = size };
        }

        // ------------------------------------------------------------------
        // 5. Outdoor AC unit housing with louver slits and rivets
        // ------------------------------------------------------------------

        private static SurfaceData BuildACLouver()
        {
            int size = Size;
            Color[] pixels = new Color[size * size];
            float[] height = new float[size * size];

            Color metal = new Color(0.66f, 0.67f, 0.65f);
            const int slats = 14;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;

                    float brushed = Fbm(u * 0.15f, v * 6f, 64, 3, 3109u);
                    float grime = Fbm(u, v, 9, 4, 4201u);
                    float rust = SmoothStep(0.62f, 0.86f, Fbm(u, v, 16, 3, 5303u));

                    Color color = Shade(metal, 0.90f + brushed * 0.18f);
                    color = Mix(color, new Color(0.42f, 0.42f, 0.40f), grime * 0.35f);
                    color = Mix(color, new Color(0.47f, 0.28f, 0.16f), rust * 0.35f);

                    float plate = 0f;

                    // Panel split: left louver bay, right solid housing with a service plate.
                    bool inLouverBay = u < 0.64f;
                    float louverStart = 0.10f;
                    float louverEnd = 0.90f;
                    float within = Mathf.InverseLerp(louverStart, louverEnd, v);
                    bool inLouverV = v > louverStart && v < louverEnd;

                    float slatPhase = Mathf.Repeat(within * slats, 1f);
                    float slatBody = SmoothStep(0.06f, 0.16f, slatPhase) *
                                     SmoothStep(0.94f, 0.80f, slatPhase);
                    float slitDark = (1f - slatBody) * (inLouverV ? 1f : 0f);
                    float slatLip = SmoothStep(0.0f, 0.10f, slatPhase) *
                                    SmoothStep(0.34f, 0.16f, slatPhase);

                    if (inLouverBay)
                    {
                        Color housing = Shade(color, 0.96f);
                        Color cavity = new Color(0.055f, 0.06f, 0.065f);
                        Color lip = Shade(color, 1.16f);

                        float mask = inLouverV ? 1f : 0f;
                        color = Mix(housing, cavity, slitDark * 0.94f * mask);
                        color = Mix(color, lip, slatLip * 0.45f * mask);

                        // Horizontal frame rails top and bottom of the louver bay.
                        float rail = Mathf.Max(
                            SmoothStep(0.10f, 0.075f, v),
                            SmoothStep(0.90f, 0.925f, v));
                        color = Mix(color, Shade(metal, 1.05f), rail * 0.9f);
                    }
                    else
                    {
                        // Service plate with screws and a spec sticker.
                        if (u > 0.70f && u < 0.94f && v > 0.24f && v < 0.72f) plate = 1f;
                        color = Mix(color, Shade(metal, 0.92f), plate);

                        float plateEdge = 0f;
                        if (plate > 0f)
                        {
                            float px = Mathf.Min(u - 0.70f, 0.94f - u) * 36f;
                            float py = Mathf.Min(v - 0.24f, 0.72f - v) * 46f;
                            plateEdge = SmoothStep(0.09f, 0.02f, Mathf.Min(px, py));
                            color = Mix(color, new Color(0.36f, 0.37f, 0.37f), plateEdge * 0.8f);

                            bool sx = Mathf.Abs(u - 0.735f) < 0.012f || Mathf.Abs(u - 0.905f) < 0.012f;
                            bool sy = Mathf.Abs(v - 0.28f) < 0.014f || Mathf.Abs(v - 0.68f) < 0.014f;
                            if (sx && sy) color = Mix(color, new Color(0.24f, 0.25f, 0.26f), 0.9f);

                            if (u > 0.745f && u < 0.895f && v > 0.42f && v < 0.56f)
                            {
                                color = Mix(color, new Color(0.86f, 0.72f, 0.18f), 0.55f);
                                float stripe = Mathf.Repeat((u - 0.745f) * 90f, 1f);
                                if (stripe < 0.35f && v < 0.435f)
                                    color = Mix(color, new Color(0.12f, 0.12f, 0.12f), 0.7f);
                            }
                        }
                    }

                    // Outer housing frame and rivet line along all edges.
                    float border = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                    float frame = SmoothStep(0.055f, 0.038f, border);
                    color = Mix(color, Shade(metal, 0.88f), frame * 0.75f);

                    float rivetBand = SmoothStep(0.020f, 0.006f, Mathf.Abs(border - 0.028f));
                    float rivetPitch = Mathf.Repeat((u + v) * 24f, 1f);
                    float rivet = rivetBand * SmoothStep(0.22f, 0.14f, Mathf.Abs(rivetPitch - 0.5f));
                    color = Mix(color, Shade(metal, 1.22f), rivet * 0.85f);

                    // Vertical seam between the two bays.
                    float seam = SmoothStep(0.006f, 0.001f, Mathf.Abs(u - 0.66f));
                    color = Mix(color, new Color(0.30f, 0.31f, 0.31f), seam * 0.85f);

                    color.a = 1f;
                    pixels[y * size + x] = color;

                    float h = 0.72f + brushed * 0.05f;
                    if (inLouverBay && inLouverV)
                    {
                        h = Mathf.Lerp(0.86f, 0.18f, slitDark);
                        h += slatLip * 0.06f;
                    }
                    h -= frame * 0.08f;
                    h += rivet * 0.16f;
                    h -= seam * 0.25f;
                    h += plate * 0.03f;
                    height[y * size + x] = Mathf.Clamp01(h);
                }
            }

            return new SurfaceData { Albedo = pixels, HeightMap = height, Size = size };
        }

        // ------------------------------------------------------------------
        // 6. Wooden crate / stall counter
        // ------------------------------------------------------------------

        private static Color[] BuildWoodCratePixels()
        {
            int size = Size;
            Color[] pixels = new Color[size * size];

            const int planks = 4;
            float plankH = size / (float)planks;
            Color lightWood = new Color(0.68f, 0.49f, 0.29f);
            Color darkWood = new Color(0.44f, 0.29f, 0.16f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;

                    int plank = Mathf.FloorToInt(y / plankH);
                    float localY = Mathf.Repeat(y, plankH);
                    float plankSeed = Hash01(plank, 3, 6203u);

                    // Grain: long stretched rings plus fine fibre streaks.
                    float warp = Fbm(u * 0.5f, v * 3f, 6, 3, 7307u) * 0.10f;
                    float rings = Mathf.Abs(Mathf.Sin((v * 34f + warp * 18f) * Mathf.PI));
                    rings = Mathf.Pow(rings, 0.55f);
                    float fibres = Fbm(u * 0.2f, v * 8f, 48, 4, 8309u);

                    Color wood = Mix(darkWood, lightWood, plankSeed * 0.55f + rings * 0.35f);
                    wood = Shade(wood, 0.86f + fibres * 0.28f);
                    wood = Mix(wood, new Color(0.35f, 0.22f, 0.12f), Mathf.Pow(1f - rings, 3f) * 0.30f);

                    // Knots: dark concentric rings.
                    for (int k = 0; k < 2; k++)
                    {
                        float kx = Hash01(plank, k, 9301u) * 0.8f + 0.1f;
                        float ky = (plank + Hash01(plank, k, 9403u) * 0.7f + 0.15f) / planks;
                        float d = Mathf.Sqrt(Mathf.Pow((u - kx) * 1.6f, 2f) + Mathf.Pow(v - ky, 2f));
                        float knot = SmoothStep(0.055f, 0.012f, d);
                        float ring = Mathf.Abs(Mathf.Sin(d * 180f)) * SmoothStep(0.10f, 0.03f, d);
                        wood = Mix(wood, new Color(0.30f, 0.18f, 0.09f), knot * 0.75f);
                        wood = Shade(wood, 1f - ring * 0.12f);
                    }

                    // Plank seam shadow and chamfered edge catch-light.
                    float seam = SmoothStep(4.5f, 0.5f, Mathf.Min(localY, plankH - localY));
                    wood = Mix(wood, new Color(0.18f, 0.12f, 0.07f), seam * 0.85f);

                    // Nail heads at both ends of each plank.
                    float nailX = Mathf.Min(u, 1f - u) * size;
                    float nailY = Mathf.Abs(localY - plankH * 0.5f) * 2f;
                    float nail = SmoothStep(4.0f, 2.2f, Mathf.Sqrt(Mathf.Pow(nailX - 18f, 2f) + Mathf.Pow(nailY, 2f)));
                    wood = Mix(wood, new Color(0.26f, 0.24f, 0.22f), nail * 0.9f);
                    float nailRim = SmoothStep(6.0f, 4.2f, Mathf.Sqrt(Mathf.Pow(nailX - 18f, 2f) + Mathf.Pow(nailY, 2f)));
                    wood = Shade(wood, 1f - nailRim * 0.18f);

                    // Grime in the lower third.
                    float grime = SmoothStep(0.28f, 0f, v) * (0.4f + Fbm(u, v, 10, 2, 10301u) * 0.6f);
                    wood = Mix(wood, new Color(0.28f, 0.21f, 0.14f), grime * 0.35f);

                    wood.a = 1f;
                    pixels[y * size + x] = wood;
                }
            }

            return pixels;
        }

        // ------------------------------------------------------------------
        // 7. Hazard stripes (tileable diagonals)
        // ------------------------------------------------------------------

        private static Color[] BuildHazardPixels()
        {
            int size = SmallSize;
            Color[] pixels = new Color[size * size];

            Color yellow = new Color(0.93f, 0.72f, 0.09f);
            Color black = new Color(0.12f, 0.12f, 0.13f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;

                    // (u+v)*a whole number of stripes keeps diagonals seamless in both axes.
                    float diagonal = Mathf.Repeat((u + v) * 3f, 1f);
                    bool isBlack = diagonal < 0.5f;
                    Color color = isBlack ? black : yellow;

                    float scratchField = Fbm(u, v, 12, 3, 2203u);
                    float scratch = SmoothStep(0.70f, 0.90f, scratchField) * 0.5f;
                    float grime = Fbm(u, v, 6, 3, 3307u);
                    float edge = Mathf.Abs(diagonal - 0.5f);
                    float wornEdge = SmoothStep(0.06f, 0.01f, edge) *
                                     SmoothStep(0.5f, 0.75f, Fbm(u, v, 24, 2, 4409u));

                    color = Shade(color, 0.88f + grime * 0.20f);
                    color = Mix(color, new Color(0.30f, 0.27f, 0.22f), scratch * 0.55f);
                    color = Mix(color, new Color(0.55f, 0.50f, 0.42f), wornEdge * 0.35f);

                    // Paint chipping down to grey primer.
                    float chip = SmoothStep(0.78f, 0.94f, Fbm(u * 2f, v * 2f, 30, 3, 5501u));
                    color = Mix(color, new Color(0.42f, 0.11f, 0.09f), chip * 0.20f);

                    float rustDust = SmoothStep(0.62f, 0.0f, v) * grime;
                    color = Mix(color, new Color(0.38f, 0.26f, 0.15f), rustDust * 0.22f);

                    color.a = 1f;
                    pixels[y * size + x] = color;
                }
            }

            return pixels;
        }

        // ------------------------------------------------------------------
        // 8. Awning stripes
        // ------------------------------------------------------------------

        private static Color[] BuildAwningPixels()
        {
            int size = SmallSize;
            Color[] pixels = new Color[size * size];

            Color red = new Color(0.68f, 0.13f, 0.15f);
            Color cream = new Color(0.93f, 0.88f, 0.76f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;

                    float stripe = Mathf.Repeat(u * 6f, 1f);
                    bool isRed = stripe < 0.5f;
                    Color cloth = isRed ? red : cream;

                    // Folds: soft vertical shading plus a slow horizontal droop.
                    float fold = Fbm(u * 1.2f, v * 0.6f, 9, 3, 6607u);
                    float pleat = Mathf.Sin((u * 6f + 0.5f) * Mathf.PI * 2f) * 0.5f + 0.5f;
                    cloth = Shade(cloth, 0.80f + pleat * 0.10f + fold * 0.22f);

                    // Weave texture.
                    float weaveX = Mathf.Sin(u * size * 1.6f) * 0.5f + 0.5f;
                    float weaveY = Mathf.Sin(v * size * 1.6f) * 0.5f + 0.5f;
                    cloth = Shade(cloth, 0.96f + weaveX * weaveY * 0.07f);

                    // Bottom hem and sun-bleached top edge.
                    float hem = SmoothStep(0.03f, 0.055f, v) * SmoothStep(0.0f, 0.012f, v);
                    cloth = Mix(cloth, Shade(cloth, 0.72f), 1f - hem);
                    cloth = Shade(cloth, 1f + SmoothStep(0.75f, 1f, v) * 0.06f);

                    float dirt = SmoothStep(0.30f, 0f, v) * Fbm(u, v, 14, 3, 7703u);
                    cloth = Mix(cloth, new Color(0.36f, 0.33f, 0.28f), dirt * 0.28f);

                    cloth.a = 1f;
                    pixels[y * size + x] = cloth;
                }
            }

            return pixels;
        }

        // ------------------------------------------------------------------
        // 9. Cat fur styles
        // ------------------------------------------------------------------

        private static string NormalizeFurStyle(string style)
        {
            if (string.IsNullOrEmpty(style)) return "grey_tabby";
            string key = style.Trim().ToLowerInvariant();
            switch (key)
            {
                case "tabby_orange":
                case "calico":
                case "black_scar":
                case "tuxedo":
                case "grey_tabby":
                case "boss_tiger":
                case "pollock_scales":
                    return key;
                default:
                    Debug.LogWarning("[NyangrakTextureFactory] Unknown fur style '" + style +
                                     "', falling back to grey_tabby.");
                    return "grey_tabby";
            }
        }

        private static Color[] BuildFurPixels(string style)
        {
            switch (style)
            {
                case "tabby_orange": return BuildTabbyOrangeFur();
                case "calico": return BuildCalicoFur();
                case "black_scar": return BuildBlackScarFur();
                case "tuxedo": return BuildTuxedoFur();
                case "grey_tabby": return BuildGreyTabbyFur();
                case "boss_tiger": return BuildBossTigerFur();
                case "pollock_scales": return BuildPollockFur();
                default: return BuildGreyTabbyFur();
            }
        }

        private static void ApplyFurGrain(Color[] pixels, int size, uint seed, float strength)
        {
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;
                    // Stretched fine strands plus a coarser clump field.
                    float strands = Fbm(u * 3f, v * 0.7f, 72, 3, seed);
                    float clumps = Fbm(u, v, 10, 3, seed + 501u);
                    float shade = 1f + (strands - 0.5f) * 0.22f * strength +
                                  (clumps - 0.5f) * 0.12f * strength;
                    int index = y * size + x;
                    pixels[index] = Shade(pixels[index], shade);
                }
            }
        }

        private static float TabbyStripe(float u, float v, float frequency, uint seed, float wobble)
        {
            float warp = Fbm(u * 0.8f, v * 2.2f, 7, 3, seed) * wobble;
            float wave = Mathf.Sin((u * frequency + warp) * Mathf.PI * 2f);
            return SmoothStep(-0.15f, 0.55f, wave);
        }

        private static Color[] BuildTabbyOrangeFur()
        {
            int size = SmallSize;
            Color[] pixels = new Color[size * size];
            Color baseFur = new Color(0.85f, 0.55f, 0.24f);
            Color stripe = new Color(0.47f, 0.24f, 0.08f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;
                    float mask = TabbyStripe(u, v, 7f, 1103u, 0.16f);
                    mask = Mathf.Max(mask, TabbyStripe(u, v, 13f, 2207u, 0.22f) * 0.55f);
                    float mottle = Fbm(u, v, 14, 3, 3301u);

                    Color color = Mix(baseFur, stripe, mask * 0.88f);
                    color = Shade(color, 0.90f + mottle * 0.22f);
                    color = Mix(color, new Color(0.96f, 0.78f, 0.50f),
                        SmoothStep(0.70f, 0.95f, mottle) * 0.25f);
                    color.a = 1f;
                    pixels[y * size + x] = color;
                }
            }

            ApplyFurGrain(pixels, size, 4409u, 1f);
            return pixels;
        }

        private static Color[] BuildCalicoFur()
        {
            int size = SmallSize;
            Color[] pixels = new Color[size * size];
            Color cream = new Color(0.94f, 0.90f, 0.80f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;

                    float patchA = Fbm(u, v, 4, 4, 5501u);
                    float patchB = Fbm(u + 0.37f, v + 0.21f, 5, 4, 6607u);

                    float orange = SmoothStep(0.54f, 0.63f, patchA);
                    float black = SmoothStep(0.58f, 0.67f, patchB) * (1f - orange * 0.8f);

                    Color color = cream;
                    color = Mix(color, new Color(0.80f, 0.44f, 0.15f), orange);
                    color = Mix(color, new Color(0.13f, 0.12f, 0.13f), black);

                    // Ragged patch borders.
                    float border = SmoothStep(0.50f, 0.60f, Mathf.Max(patchA, patchB)) *
                                   SmoothStep(0.70f, 0.58f, Mathf.Max(patchA, patchB));
                    color = Shade(color, 1f - border * 0.08f);
                    color = Shade(color, 0.94f + Fbm(u, v, 18, 2, 7703u) * 0.14f);

                    color.a = 1f;
                    pixels[y * size + x] = color;
                }
            }

            ApplyFurGrain(pixels, size, 8803u, 0.9f);
            return pixels;
        }

        private static Color[] BuildBlackScarFur()
        {
            int size = SmallSize;
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;

                    float sheen = Fbm(u * 1.6f, v * 0.5f, 20, 3, 9901u);
                    Color color = Color.Lerp(
                        new Color(0.075f, 0.078f, 0.095f),
                        new Color(0.20f, 0.22f, 0.29f),
                        Mathf.Pow(sheen, 2.4f));

                    // Cool blue streak highlights along the fur direction.
                    float streak = SmoothStep(0.62f, 0.92f, Fbm(u * 2.6f, v * 0.4f, 46, 3, 11003u));
                    color = Mix(color, new Color(0.34f, 0.40f, 0.55f), streak * 0.30f);

                    // A couple of pale scars.
                    float scar = 0f;
                    scar = Mathf.Max(scar, Mathf.Abs(Mathf.Repeat(u * 1.4f + v * 0.5f, 1f) - 0.28f));
                    float scarMask = SmoothStep(0.006f, 0.001f, scar) *
                                     SmoothStep(0.4f, 0.8f, Fbm(u, v, 8, 2, 12007u));
                    color = Mix(color, new Color(0.62f, 0.56f, 0.55f), scarMask * 0.55f);

                    color.a = 1f;
                    pixels[y * size + x] = color;
                }
            }

            ApplyFurGrain(pixels, size, 13009u, 1.15f);
            return pixels;
        }

        private static Color[] BuildTuxedoFur()
        {
            int size = SmallSize;
            Color[] pixels = new Color[size * size];
            Color black = new Color(0.10f, 0.10f, 0.12f);
            Color white = new Color(0.93f, 0.93f, 0.90f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;

                    // Clean V-shaped chest bib: U wraps so the seam stays hidden behind the body.
                    float bibWidth = Mathf.Lerp(0.34f, 0.10f, SmoothStep(0.0f, 1f, v));
                    float bib = SmoothStep(bibWidth, bibWidth - 0.035f, Mathf.Abs(u - 0.5f));
                    bib *= SmoothStep(0.02f, 0.10f, v);

                    float ragged = (Fbm(u * 1.4f, v * 1.4f, 22, 3, 14009u) - 0.5f) * 0.045f;
                    float bibEdge = SmoothStep(bibWidth + ragged, bibWidth + ragged - 0.012f, Mathf.Abs(u - 0.5f));
                    bib = Mathf.Max(bib, bibEdge * SmoothStep(0.02f, 0.10f, v));

                    // White gloves.
                    float gloveY = SmoothStep(0.22f, 0.05f, v);
                    float gloveL = SmoothStep(0.20f, 0.10f, u) * gloveY;
                    float gloveR = SmoothStep(0.80f, 0.90f, u) * gloveY;

                    float whiteMask = Mathf.Clamp01(Mathf.Max(bib, Mathf.Max(gloveL, gloveR)));
                    Color color = Mix(black, white, whiteMask);
                    color = Shade(color, 0.94f + Fbm(u, v, 16, 2, 15013u) * 0.14f);

                    color.a = 1f;
                    pixels[y * size + x] = color;
                }
            }

            ApplyFurGrain(pixels, size, 16001u, 1f);
            return pixels;
        }

        private static Color[] BuildGreyTabbyFur()
        {
            int size = SmallSize;
            Color[] pixels = new Color[size * size];
            Color baseFur = new Color(0.58f, 0.59f, 0.60f);
            Color stripe = new Color(0.26f, 0.27f, 0.30f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;
                    float mask = TabbyStripe(u, v, 8f, 17011u, 0.18f);
                    mask = Mathf.Max(mask, TabbyStripe(u, v, 15f, 18013u, 0.24f) * 0.5f);
                    float mottle = Fbm(u, v, 13, 3, 19009u);

                    Color color = Mix(baseFur, stripe, mask * 0.85f);
                    color = Shade(color, 0.92f + mottle * 0.20f);
                    color = Mix(color, new Color(0.80f, 0.81f, 0.80f),
                        SmoothStep(0.74f, 0.96f, mottle) * 0.28f);
                    color.a = 1f;
                    pixels[y * size + x] = color;
                }
            }

            ApplyFurGrain(pixels, size, 20011u, 1f);
            return pixels;
        }

        private static Color[] BuildBossTigerFur()
        {
            int size = SmallSize;
            Color[] pixels = new Color[size * size];
            Color baseFur = new Color(0.88f, 0.43f, 0.06f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;

                    float warp = Fbm(u * 0.6f, v * 1.8f, 5, 4, 21001u) * 0.34f;
                    float wave = Mathf.Sin((v * 5.5f + warp) * Mathf.PI * 2f);
                    float stripe = SmoothStep(-0.05f, 0.45f, wave);

                    float second = SmoothStep(-0.2f, 0.6f, Mathf.Sin((u * 2f + warp * 0.6f) * Mathf.PI * 2f));
                    stripe = Mathf.Clamp01(stripe + second * 0.16f);

                    float core = SmoothStep(0.55f, 0.95f, stripe);
                    Color color = Mix(baseFur, new Color(0.34f, 0.15f, 0.04f), stripe * 0.92f);
                    color = Mix(color, new Color(0.10f, 0.07f, 0.04f), core * 0.85f);

                    color = Shade(color, 0.90f + Fbm(u, v, 15, 3, 22003u) * 0.24f);
                    color = Mix(color, new Color(1f, 0.72f, 0.32f),
                        SmoothStep(0.80f, 0.98f, Fbm(u, v, 8, 3, 23003u)) * 0.22f);

                    color.a = 1f;
                    pixels[y * size + x] = color;
                }
            }

            ApplyFurGrain(pixels, size, 24007u, 1.5f);
            return pixels;
        }

        private static Color[] BuildPollockFur()
        {
            int size = SmallSize;
            Color[] pixels = new Color[size * size];
            Color driedFish = new Color(0.80f, 0.66f, 0.40f);
            Color golden = new Color(0.92f, 0.78f, 0.45f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;

                    // Overlapping fish scales: rows offset by half a scale.
                    float scaleU = u * 14f;
                    float scaleV = v * 18f;
                    int row = Mathf.FloorToInt(scaleV);
                    float offset = (row % 2 == 0) ? 0f : 0.5f;
                    float fx = Mathf.Repeat(scaleU + offset, 1f) - 0.5f;
                    float fy = Mathf.Repeat(scaleV, 1f) - 0.5f;
                    float radial = Mathf.Sqrt(fx * fx + fy * fy * 1.3f);
                    float scaleEdge = SmoothStep(0.30f, 0.46f, radial);

                    float dry = Fbm(u, v, 12, 4, 25013u);
                    Color color = Mix(driedFish, golden, dry * 0.7f);
                    color = Shade(color, 1f - scaleEdge * 0.28f);
                    color = Mix(color, new Color(0.55f, 0.40f, 0.20f), scaleEdge * 0.32f);

                    // Dried ridges and salt bloom.
                    float salt = SmoothStep(0.76f, 0.94f, Fbm(u, v, 26, 3, 26003u));
                    color = Mix(color, new Color(0.96f, 0.94f, 0.86f), salt * 0.22f);

                    // Hemp-cord handle wrap across the lower band.
                    if (v < 0.24f)
                    {
                        float wrap = Mathf.Repeat(v * 46f, 1f);
                        float cord = SmoothStep(0.12f, 0.34f, wrap) * SmoothStep(0.90f, 0.68f, wrap);
                        Color hemp = Shade(new Color(0.58f, 0.44f, 0.24f), 0.85f + cord * 0.30f);
                        float twist = Mathf.Repeat(u * 26f + v * 70f, 1f);
                        hemp = Shade(hemp, 0.92f + twist * 0.14f);
                        color = Mix(hemp, color, 1f - cord * 0.85f);
                        if (v < 0.02f) color = Shade(color, 0.7f);
                    }

                    color.a = 1f;
                    pixels[y * size + x] = color;
                }
            }

            return pixels;
        }

        // ------------------------------------------------------------------
        // 10. Box helmet (corrugated + angry hand-drawn eyebrows)
        // ------------------------------------------------------------------

        private static Color[] BuildBoxHelmetPixels()
        {
            int size = SmallSize;
            Color[] pixels = new Color[size * size];

            Color kraft = new Color(0.74f, 0.57f, 0.36f);

            // Sample the *generated* cardboard pixels directly: imported texture assets
            // are not CPU-readable (Read/Write disabled), so GetPixel* would fail at runtime.
            SurfaceData cardboard = BuildCardboard();
            Color[] boxPixels = cardboard.Albedo;
            int boxSize = cardboard.Size;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;

                    Color color = SampleBilinear(boxPixels, boxSize, u, v);
                    color = Shade(color, 0.94f + kraft.r * 0.06f);

                    // Tape cross over the crown.
                    float tapeV = SmoothStep(0.075f, 0.055f, Mathf.Abs(v - 0.78f));
                    float tapeH = SmoothStep(0.075f, 0.055f, Mathf.Abs(u - 0.18f));
                    float tape = Mathf.Max(tapeV, tapeH * 0.9f);
                    color = Mix(color, new Color(0.86f, 0.80f, 0.60f), tape * 0.9f);
                    color = Mix(color, new Color(0.66f, 0.59f, 0.42f),
                        tape * SmoothStep(0.09f, 0.07f, Mathf.Abs(v - 0.78f)) * 0.35f);

                    // Hand-drawn angry eyebrows: thick, slightly wobbly felt-tip strokes.
                    float browLeft = StrokeMask(u, v, 0.24f, 0.52f, 0.42f, 0.42f, 0.026f, 35003u, 0.004f);
                    float browRight = StrokeMask(u, v, 0.58f, 0.42f, 0.76f, 0.52f, 0.026f, 36007u, 0.004f);
                    float brow = Mathf.Max(browLeft, browRight);
                    color = Mix(color, new Color(0.09f, 0.07f, 0.06f), brow * 0.92f);

                    // Jagged marker pupils under the brows.
                    float eyeL = Mathf.Sqrt(Mathf.Pow((u - 0.33f) * 1.5f, 2f) + Mathf.Pow(v - 0.38f, 2f));
                    float eyeR = Mathf.Sqrt(Mathf.Pow((u - 0.67f) * 1.5f, 2f) + Mathf.Pow(v - 0.38f, 2f));
                    float eyes = Mathf.Max(SmoothStep(0.075f, 0.055f, eyeL),
                        SmoothStep(0.075f, 0.055f, eyeR));
                    color = Mix(color, new Color(0.12f, 0.11f, 0.10f), eyes * 0.88f);
                    float pupilGlint = Mathf.Max(
                        SmoothStep(0.022f, 0.012f, Mathf.Sqrt(Mathf.Pow(u - 0.315f, 2f) + Mathf.Pow(v - 0.40f, 2f))),
                        SmoothStep(0.022f, 0.012f, Mathf.Sqrt(Mathf.Pow(u - 0.655f, 2f) + Mathf.Pow(v - 0.40f, 2f))));
                    color = Mix(color, new Color(0.90f, 0.88f, 0.80f), pupilGlint * 0.75f);

                    // Gritted mouth.
                    float mouth = SmoothStep(0.028f, 0.012f, Mathf.Abs(v - 0.22f)) *
                                  SmoothStep(0.30f, 0.34f, u) * SmoothStep(0.70f, 0.66f, u);
                    color = Mix(color, new Color(0.16f, 0.10f, 0.09f), mouth * 0.85f);
                    float teeth = mouth * (Mathf.Repeat(u * 22f, 1f) < 0.55f ? 1f : 0f);
                    color = Mix(color, new Color(0.92f, 0.90f, 0.82f), teeth * 0.8f);

                    // Barcode shipping sticker.
                    if (u > 0.06f && u < 0.30f && v > 0.82f && v < 0.96f)
                    {
                        color = Mix(color, new Color(0.94f, 0.93f, 0.89f), 0.9f);
                        float lx = (u - 0.06f) / 0.24f;
                        float ly = (v - 0.82f) / 0.14f;
                        if (ly < 0.55f)
                        {
                            float bar = Mathf.Repeat(lx * 28f, 1f);
                            if (bar < 0.52f) color = Mix(color, new Color(0.08f, 0.08f, 0.08f), 0.92f);
                        }
                        else if (Mathf.Repeat(ly * 26f, 1f) < 0.3f)
                        {
                            color = Mix(color, new Color(0.22f, 0.22f, 0.22f), 0.65f);
                        }
                    }

                    // Fresh creases and dents from being a helmet.
                    float crease = SmoothStep(0.010f, 0.002f,
                        Mathf.Abs(Mathf.Repeat(u * 1.3f + v * 0.8f, 1f) - 0.44f)) *
                        SmoothStep(0.4f, 0.75f, Fbm(u, v, 9, 2, 37003u));
                    color = Mix(color, new Color(0.45f, 0.33f, 0.20f), crease * 0.55f);

                    color.a = 1f;
                    pixels[y * size + x] = color;
                }
            }

            return pixels;
        }

        private static float StrokeMask(float u, float v, float x0, float y0, float x1, float y1,
            float halfWidth, uint seed, float jitter)
        {
            float dx = x1 - x0;
            float dy = y1 - y0;
            float lengthSq = dx * dx + dy * dy;
            float t = lengthSq < 0.00001f ? 0f : Mathf.Clamp01(((u - x0) * dx + (v - y0) * dy) / lengthSq);
            float wobble = (Hash01(Mathf.RoundToInt(t * 24f), 0, seed) - 0.5f) * jitter;
            float px = x0 + dx * t;
            float py = y0 + dy * t + wobble;
            float distance = Mathf.Sqrt((u - px) * (u - px) + (v - py) * (v - py));
            return SmoothStep(halfWidth, halfWidth * 0.55f, distance);
        }

        // ------------------------------------------------------------------
        // 11. Tuna can label
        // ------------------------------------------------------------------

        private static Color[] BuildTunaLabelPixels()
        {
            int size = SmallSize;
            Color[] pixels = new Color[size * size];

            Color navy = new Color(0.07f, 0.16f, 0.40f);
            Color deepBlue = new Color(0.04f, 0.10f, 0.28f);
            Color gold = new Color(0.88f, 0.72f, 0.26f);
            Color paper = new Color(0.95f, 0.94f, 0.90f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;

                    Color color = navy;
                    color = Mix(color, deepBlue, SmoothStep(0.5f, 0f, v) * 0.8f);

                    // Gold pinstripes framing the paper label band.
                    float band = SmoothStep(0.30f, 0.32f, v) * SmoothStep(0.70f, 0.68f, v);
                    color = Mix(color, paper, band * 0.94f);

                    float lineTop = SmoothStep(0.004f, 0.001f, Mathf.Abs(v - 0.70f)) +
                                    SmoothStep(0.004f, 0.001f, Mathf.Abs(v - 0.30f));
                    float lineInner = SmoothStep(0.0025f, 0.0005f, Mathf.Abs(v - 0.675f)) +
                                      SmoothStep(0.0025f, 0.0005f, Mathf.Abs(v - 0.325f));
                    color = Mix(color, gold, Mathf.Clamp01(lineTop + lineInner * 0.7f) * 0.95f);

                    // Label artwork inside the band: stylised fish silhouette.
                    if (band > 0.5f)
                    {
                        float fx = (u - 0.50f) / 0.30f;
                        float fy = (v - 0.50f) / 0.11f;
                        float body = SmoothStep(0.32f, 0.42f, fx) * SmoothStep(-0.95f, -0.65f, fx);
                        float belly = 1f - Mathf.Pow(Mathf.Abs(fy), 1.4f);
                        float fishBody = SmoothStep(0.05f, 0.35f, belly) * body;
                        float tail = SmoothStep(0.10f, 0.02f, Mathf.Abs(fx + 0.78f)) *
                                     SmoothStep(1.25f, 0.4f, Mathf.Abs(fy));

                        color = Mix(color, new Color(0.18f, 0.34f, 0.62f), Mathf.Clamp01(fishBody) * 0.9f);
                        color = Mix(color, new Color(0.18f, 0.34f, 0.62f), tail * 0.85f);
                        color = Mix(color, new Color(0.97f, 0.74f, 0.18f),
                            SmoothStep(0.10f, 0.04f, Mathf.Abs(fy + 0.18f)) * fishBody * 0.8f);

                        if (Mathf.Abs(fx + 0.55f) < 0.045f && Mathf.Abs(fy) < 0.14f)
                            color = Mix(color, new Color(0.06f, 0.10f, 0.18f), 0.9f);

                        // Fake bold lettering rows above and below the fish.
                        float textBand = Mathf.Max(
                            SmoothStep(0.055f, 0.075f, Mathf.Abs(fy - 0.52f)) * SmoothStep(0.10f, 0.08f, Mathf.Abs(fy - 0.52f)),
                            SmoothStep(0.055f, 0.075f, Mathf.Abs(fy + 0.55f)) * SmoothStep(0.10f, 0.08f, Mathf.Abs(fy + 0.55f)));
                        float glyphs = Mathf.Repeat(u * 47f, 1f) < 0.42f ? 1f : 0f;
                        color = Mix(color, new Color(0.12f, 0.18f, 0.32f), textBand * glyphs * 0.6f);
                    }

                    // Printed paper grain and roll abrasion.
                    color = Shade(color, 0.96f + Fbm(u, v, 30, 2, 38003u) * 0.07f);
                    float rub = SmoothStep(0.80f, 0.95f, Fbm(u * 1.5f, v * 3f, 26, 2, 39007u));
                    color = Mix(color, new Color(0.72f, 0.72f, 0.70f), rub * 0.25f);

                    // Can rim shading top and bottom.
                    float rim = Mathf.Max(SmoothStep(0.045f, 0f, v), SmoothStep(0.955f, 1f, v));
                    color = Shade(color, 1f - rim * 0.35f);

                    color.a = 1f;
                    pixels[y * size + x] = color;
                }
            }

            return pixels;
        }

        // ------------------------------------------------------------------
        // 12. Neon backdrop panel
        // ------------------------------------------------------------------

        private static Color[] BuildNeonPixels(Color bgColor, Color borderColor)
        {
            int size = SmallSize;
            Color[] pixels = new Color[size * size];
            const int margin = 12;
            const int outer = 3;
            const int inner = 2;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;

                    // Dark acrylic panel with a subtle brushed/mottled sheen.
                    float mottle = Fbm(u, v, 6, 3, 41003u);
                    Color color = Shade(bgColor, 0.80f + mottle * 0.32f);

                    int edge = Mathf.Min(Mathf.Min(x, size - 1 - x), Mathf.Min(y, size - 1 - y));
                    float distance = edge - margin;

                    // Double neon frame: outer bright tube, gap, inner thinner tube.
                    float outerLine = SmoothStep(outer + 0.6f, outer - 0.6f, Mathf.Abs(distance));
                    float innerLine = SmoothStep(inner + 0.4f, inner - 0.4f,
                        Mathf.Abs(distance + outer + 5f));

                    float glow = Mathf.Exp(-Mathf.Pow(distance * 0.11f, 2f)) * 0.55f;
                    glow += Mathf.Exp(-Mathf.Pow((distance + outer + 5f) * 0.16f, 2f)) * 0.22f;
                    glow *= 0.85f + Fbm(u, v, 9, 2, 42013u) * 0.3f;

                    color += borderColor * glow * 0.55f;
                    color = Mix(color, borderColor, Mathf.Clamp01(outerLine) * 0.96f);
                    color = Mix(color, Color.Lerp(borderColor, Color.white, 0.35f),
                        Mathf.Clamp01(innerLine) * 0.85f);

                    // Scanlines and grid etched into the acrylic.
                    float scan = Mathf.Repeat(y * 0.5f, 1f);
                    color = Shade(color, 1f - (scan < 0.06f ? 0.08f : 0f));

                    if (edge > margin + 8)
                    {
                        bool gridX = Mathf.Repeat((x - margin - 8) * 0.12f, 1f) < 0.03f;
                        bool gridY = Mathf.Repeat((y - margin - 8) * 0.12f, 1f) < 0.03f;
                        if (gridX || gridY) color = Shade(color, 1.12f);
                    }

                    color.a = 1f;
                    pixels[y * size + x] = color;
                }
            }

            return pixels;
        }

        private static string Sanitize(string raw)
        {
            char[] chars = raw.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                bool valid = char.IsLetterOrDigit(c) || c == '_' || c == '-';
                if (!valid) chars[i] = '_';
            }
            return new string(chars);
        }
    }
}
#endif
