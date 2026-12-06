using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using WinterCourtAnimation;
using Object = UnityEngine.Object;

namespace WinterCourtRun.Editor
{
    public static class Stage67QaTextures
    {
        static readonly string[] Samples =
        {
            "Nutcracker_Infantry/Walk_S", "Nutcracker_Infantry/Death_S",
            "Robot_Snowman/Attack_NE", "Robot_Snowman/MoveAttack_N"
        };

        [Serializable]
        sealed class ReadbackReport
        {
            public string platform = "Unity WebGL active import, GPU readback";
            public List<Sheet> sheets = new();
        }

        [Serializable]
        sealed class Sheet
        {
            public string name;
            public string format;
            public string filter;
            public int width;
            public int height;
            public int mipLevels;
            public int visiblePixels;
            public float composedPsnrDb;
            public float meanOpacityError;
            public int composedP95MaxChannelError;
        }

        [MenuItem("WinterCourt/Testing/Capture Stage 6–7 Web sprite comparison")]
        public static void CaptureBatch()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
                throw new InvalidOperationException("Activate the installed WebGL build target before measuring these textures.");
            string output = Environment.GetEnvironmentVariable("WCA_STAGE67_QA_ROOT");
            if (string.IsNullOrEmpty(output))
                output = Path.Combine(Path.GetTempPath(), "wintercourt-stage67", "qa");
            output = Path.Combine(output, "web-textures");
            Directory.CreateDirectory(output);

            var report = new ReadbackReport();
            foreach (string id in Samples) report.sheets.Add(CaptureOne(id, output));
            string path = Path.Combine(output, "Stage67WebTextureComparison.json");
            File.WriteAllText(path, JsonUtility.ToJson(report, true));
            Debug.Log($"Stage 6–7 WebGL quality checked {report.sheets.Count} source/Web sheet pairs. {path}");
        }

        static Sheet CaptureOne(string id, string output)
        {
            string assetPath = GameeImporter.GeneratedPath + "/Textures/" + id + ".png";
            Texture2D asset = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (asset == null) throw new FileNotFoundException("Cannot read sample texture.", assetPath);
            var original = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Texture2D sourcePixels = null;
            Texture2D webPixels = null;
            try
            {
                if (!ImageConversion.LoadImage(original, File.ReadAllBytes(assetPath)) ||
                    original.width != asset.width || original.height != asset.height)
                    throw new InvalidDataException("The web importer changed the source sheet dimensions: " + assetPath);
                sourcePixels = Readback(original);
                webPixels = Readback(asset);

                string name = id.Replace('/', '_');
                File.WriteAllBytes(Path.Combine(output, name + "_source.png"), sourcePixels.EncodeToPNG());
                File.WriteAllBytes(Path.Combine(output, name + "_web.png"), webPixels.EncodeToPNG());
                var result = new Sheet
                {
                    name = name, format = asset.format.ToString(), filter = asset.filterMode.ToString(),
                    width = asset.width, height = asset.height, mipLevels = asset.mipmapCount
                };
                ComparePixels(sourcePixels.GetPixels32(), webPixels.GetPixels32(), result);
                return result;
            }
            finally
            {
                if (sourcePixels != null) Object.DestroyImmediate(sourcePixels);
                if (webPixels != null) Object.DestroyImmediate(webPixels);
                Object.DestroyImmediate(original);
            }
        }

        static Texture2D Readback(Texture source)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture buffer = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32);
            try
            {
                Graphics.Blit(source, buffer);
                RenderTexture.active = buffer;
                var pixels = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
                pixels.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
                pixels.Apply();
                return pixels;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(buffer);
            }
        }

        static void ComparePixels(Color32[] source, Color32[] packed, Sheet sheet)
        {
            var histogram = new int[256];
            long squared = 0;
            long opacity = 0;
            for (int i = 0; i < source.Length; i++)
            {
                Color32 from = source[i];
                Color32 to = packed[i];
                if (from.a == 0 && to.a == 0) continue;
                int red = Math.Abs(Composite(from.r, from.a) - Composite(to.r, to.a));
                int green = Math.Abs(Composite(from.g, from.a) - Composite(to.g, to.a));
                int blue = Math.Abs(Composite(from.b, from.a) - Composite(to.b, to.a));
                squared += red * red + green * green + blue * blue;
                opacity += Math.Abs(from.a - to.a);
                histogram[Math.Max(red, Math.Max(green, blue))]++;
                sheet.visiblePixels++;
            }
            if (sheet.visiblePixels == 0) throw new InvalidDataException("A comparison sheet has no visible pixels.");
            sheet.meanOpacityError = (float)opacity / sheet.visiblePixels;
            sheet.composedPsnrDb = squared > 0 ? (float)(10 * Math.Log10(255d * 255d * sheet.visiblePixels * 3d / squared)) : 99;
            int accumulated = 0;
            int threshold = Mathf.CeilToInt(sheet.visiblePixels * 0.95f);
            for (int i = 0; i < histogram.Length; i++)
            {
                accumulated += histogram[i];
                if (accumulated < threshold) continue;
                sheet.composedP95MaxChannelError = i;
                break;
            }
        }

        static int Composite(int color, int alpha) => (color * alpha + 48 * (255 - alpha) + 127) / 255;
    }
}
