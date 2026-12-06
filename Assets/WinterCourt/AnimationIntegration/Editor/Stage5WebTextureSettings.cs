using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace WinterCourtAnimation
{
    public static class Stage5WebTextureSettings
    {
        const string MenuRoot = "WinterCourt/Build/Web Textures/";
        const string Textures = GameeImporter.GeneratedPath + "/Textures/";
        const string Platform = "WebGL";
        const TextureImporterFormat Format = TextureImporterFormat.DXT5Crunched;
        const int Quality = 100;
        static readonly string[] EnemyFolders =
        {
            "Nutcracker_King", "Nutcracker_Guard", "Nutcracker_Shooter", "Nutcracker_Infantry", "Robot_Snowman"
        };

        [MenuItem(MenuRoot + "Compress King")]
        public static void KingOnly() => Apply(1);

        [MenuItem(MenuRoot + "Compress King, Guard and Shooter")]
        public static void HeavyEnemies() => Apply(3);

        [MenuItem(MenuRoot + "Compress all enemies")]
        public static void AllEnemies() => Apply(EnemyFolders.Length);

        [MenuItem(MenuRoot + "Restore enemy texture defaults")]
        public static void Restore() => Apply(0);

        static void Apply(int compressedFolders)
        {
            if (compressedFolders > 0 && !TextureImporter.IsPlatformTextureFormatValid(TextureImporterType.Sprite, BuildTarget.WebGL, Format))
                throw new InvalidOperationException("The active Unity Editor does not allow DXT5 Crunch for Web sprites.");

            int configured = 0;
            int updated = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                for (int index = 0; index < EnemyFolders.Length; index++)
                {
                    string folder = Textures + EnemyFolders[index];
                    bool compress = index < compressedFolders;
                    foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
                    {
                        string path = AssetDatabase.GUIDToAssetPath(guid);
                        if (AssetImporter.GetAtPath(path) is not TextureImporter importer || importer.textureType != TextureImporterType.Sprite)
                            continue;

                        var web = importer.GetPlatformTextureSettings(Platform);
                        if (!compress)
                        {
                            if (web.overridden && web.format == Format && web.compressionQuality == Quality)
                            {
                                importer.ClearPlatformTextureSettings(Platform);
                                importer.SaveAndReimport();
                                updated++;
                            }
                            continue;
                        }

                        importer.GetSourceTextureWidthAndHeight(out int width, out int height);
                        int maximum = importer.GetDefaultPlatformTextureSettings().maxTextureSize;
                        if (width % 4 != 0 || height % 4 != 0 || Mathf.Max(width, height) > maximum)
                            throw new InvalidOperationException("DXT5 would alter texture dimensions: " + path);
                        configured++;
                        if (web.overridden && web.format == Format && web.compressionQuality == Quality &&
                            web.maxTextureSize == maximum && web.crunchedCompression && !web.allowsAlphaSplitting)
                            continue;
                        web.overridden = true;
                        web.maxTextureSize = maximum;
                        web.format = Format;
                        web.textureCompression = TextureImporterCompression.CompressedHQ;
                        web.compressionQuality = Quality;
                        web.crunchedCompression = true;
                        web.allowsAlphaSplitting = false;
                        importer.SetPlatformTextureSettings(web);
                        importer.SaveAndReimport();
                        updated++;
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            Debug.Log($"Web-only enemy sprite compression: {configured} sheets configured, {updated} importer overrides changed.");
        }

        public static void CaptureSamples(string output)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
                throw new InvalidOperationException("Switch the Unity Editor to Web before capturing texture samples.");
            Directory.CreateDirectory(output);
            foreach (string relative in new[] { "Nutcracker_King/Idle_S", "Nutcracker_King/RangedShot_NE", "Nutcracker_Guard/Walk_SW", "Nutcracker_Shooter/Walk_SE" })
            {
                string path = Textures + relative + ".png";
                var imported = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (imported == null)
                    throw new FileNotFoundException("Texture sample is missing.", path);
                var original = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                Texture2D originalReadback = null;
                Texture2D importedReadback = null;
                try
                {
                    if (!ImageConversion.LoadImage(original, File.ReadAllBytes(path)) ||
                        original.width != imported.width || original.height != imported.height)
                        throw new InvalidOperationException("Imported Web texture dimensions differ from the source: " + path);
                    originalReadback = Readback(original);
                    importedReadback = Readback(imported);
                    string name = relative.Replace('/', '_');
                    File.WriteAllBytes(Path.Combine(output, name + "_source.png"), originalReadback.EncodeToPNG());
                    File.WriteAllBytes(Path.Combine(output, name + "_web.png"), importedReadback.EncodeToPNG());
                    Debug.Log($"{name}: {imported.width}x{imported.height}, {imported.format}, Point={imported.filterMode == FilterMode.Point}, Mip maps={imported.mipmapCount}.");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(original);
                    UnityEngine.Object.DestroyImmediate(originalReadback);
                    UnityEngine.Object.DestroyImmediate(importedReadback);
                }
            }
        }

        static Texture2D Readback(Texture2D source)
        {
            var render = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            try
            {
                Graphics.Blit(source, render);
                RenderTexture.active = render;
                var copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
                copy.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
                copy.Apply();
                return copy;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(render);
            }
        }
    }
}
