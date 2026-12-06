using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WinterCourtRun.Editor
{
    public static class Stage67Project
    {
        public const string MenuScene = "Assets/WinterCourt/Scenes/MainMenu.unity";
        public const string CourtScene = "Assets/WinterCourt/Scenes/Atlas/WinterCourt.unity";
        public const string MineScene = "Assets/WinterCourt/Scenes/Atlas/FrozenMine.unity";

        static readonly string[] ReleaseScenes = { MenuScene, CourtScene, MineScene };

        [MenuItem("WinterCourt/Release/Configure shipping scenes")]
        public static void Setup()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(MenuScene) == null)
            {
                Scene menu = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                var root = new GameObject("Menu Camera");
                SceneManager.MoveGameObjectToScene(root, menu);
                root.tag = "MainCamera";
                root.transform.position = new Vector3(0, 0, -10);
                var camera = root.AddComponent<Camera>();
                camera.orthographic = true;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color32(13, 22, 30, 255);
                root.AddComponent<AudioListener>();
                if (!EditorSceneManager.SaveScene(menu, MenuScene))
                    throw new IOException("MainMenu scene could not be saved.");
                EditorSceneManager.CloseScene(menu, true);
            }

            foreach (var path in ReleaseScenes)
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
                    throw new FileNotFoundException("Shipping scene is missing.", path);

            var retired = EditorBuildSettings.scenes
                .Where(entry => !ReleaseScenes.Contains(entry.path))
                .Select(entry => new EditorBuildSettingsScene(entry.path, false));
            var enabled = ReleaseScenes.Select(path => new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = enabled.Concat(retired).ToArray();
            PlayerSettings.productName = "WinterCourt";
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.WebGL.template = "PROJECT:WinterCourt";
            AssetDatabase.SaveAssets();
            Debug.Log("WinterCourt shipping scene order: MainMenu → WinterCourt → FrozenMine.");
        }

        [MenuItem("WinterCourt/Release/Apply WebGL texture overrides")]
        public static void OptimizeWeb()
        {
            WinterCourtAnimation.Stage5WebTextureSettings.AllEnemies();
        }

        [MenuItem("WinterCourt/Release/Build Windows x64")]
        public static void BuildWindows() => Build(BuildTarget.StandaloneWindows64);

        [MenuItem("WinterCourt/Release/Build WebGL")]
        public static void BuildWeb() => Build(BuildTarget.WebGL);

        [MenuItem("WinterCourt/Release/Build and run WebGL")]
        public static void BuildAndRunWeb() => Build(BuildTarget.WebGL, true);

        static void Build(BuildTarget target, bool autoRun = false)
        {
            Setup();
            bool web = target == BuildTarget.WebGL;
            string outputRoot = Environment.GetEnvironmentVariable("WINTERCOURT_BUILD_ROOT");
            if (string.IsNullOrWhiteSpace(outputRoot))
                outputRoot = Path.GetDirectoryName(Path.GetFullPath(Application.dataPath)) + "-Release";

            string platform = web ? "WebGL" : "Windows";
            Directory.CreateDirectory(outputRoot);
            string folder = Path.Combine(outputRoot, platform);
            Directory.CreateDirectory(folder);

            WebGLCompressionFormat previousCompression = PlayerSettings.WebGL.compressionFormat;
            BuildReport report;
            try
            {
                if (web)
                    PlayerSettings.WebGL.compressionFormat = 
                        Environment.GetEnvironmentVariable("WINTERCOURT_WEB_RAW") == "1"
                        ? WebGLCompressionFormat.Disabled : WebGLCompressionFormat.Brotli;
                bool compressWindows = !web && Environment.GetEnvironmentVariable("WINTERCOURT_WINDOWS_RAW") != "1";
                var options = BuildOptions.DetailedBuildReport |
                    (compressWindows ? BuildOptions.CompressWithLz4HC : BuildOptions.None);
                if (autoRun) options |= BuildOptions.AutoRunPlayer;
                report = BuildPipeline.BuildPlayer(ReleaseScenes, web ? folder : Path.Combine(folder, "WinterCourt.exe"),
                    target, options);
            }
            finally
            {
                if (web) PlayerSettings.WebGL.compressionFormat = previousCompression;
            }

            string diagnosticPrefix = "WinterCourt_BackUpThisFolder_ButDontShipItWithYourGame";
            var files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
                .Where(path => !path.Contains(diagnosticPrefix, StringComparison.Ordinal))
                .ToArray();
            long bytes = files.Sum(path => new FileInfo(path).Length);
            var summary = report.summary;
            string status = $"{platform}: {summary.result}; bytes={bytes}; files={files.Length}; " +
                $"errors={summary.totalErrors}; warnings={summary.totalWarnings}; seconds={summary.totalTime.TotalSeconds:F1}";
            File.WriteAllLines(Path.Combine(outputRoot, platform + "-build.txt"),
                new[] { status }.Concat(ReleaseScenes));
            File.WriteAllLines(Path.Combine(outputRoot, platform + "-packed.tsv"), report.packedAssets
                .SelectMany(group => group.contents)
                .GroupBy(item => item.sourceAssetPath)
                .Select(group => new { path = group.Key, bytes = group.Sum(item => (long)item.packedSize) })
                .OrderByDescending(group => group.bytes)
                .Select(item => $"{item.bytes}\t{item.path}"));
            Debug.Log(status);
            if (summary.result != BuildResult.Succeeded || summary.totalErrors != 0)
                throw new InvalidOperationException(status);
        }
    }
}
