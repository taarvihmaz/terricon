using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WinterCourtAnimation
{
    public static class IntegrationVerification
    {
        const string Generated = "Assets/WinterCourt/AnimationIntegration/Generated";
        const string MainScene = "Assets/WinterCourt/Scenes/Atlas/WinterCourt.unity";
        const string TestScene = "Assets/WinterCourt/Scenes/AnimationTest.unity";
        static readonly string[] Directions = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        static readonly Dictionary<string, int> ExpectedClips = new Dictionary<string, int>
        {
            { "Orbi", 112 }, { "Nutcracker_Infantry", 56 }, { "Nutcracker_Guard", 80 },
            { "Nutcracker_Shooter", 88 }, { "Robot_Snowman", 64 }, { "Nutcracker_King", 80 }
        };
        static readonly string[] OriginalScenes =
        {
            MainScene, "Assets/WinterCourt/Scenes/Atlas/SnowGlobePlaza.unity",
            "Assets/WinterCourt/Scenes/Atlas/WinterCarousel.unity",
            "Assets/WinterCourt/Scenes/Atlas/FrozenMine.unity", "Assets/WinterCourt/SampleScene.unity"
        };
        static string ProjectRoot => Directory.GetParent(Application.dataPath).FullName;

        [Serializable]
        sealed class CharacterSummary
        {
            public string character;
            public int clips;
            public int frames;
            public bool controller;
            public bool prefab;
        }

        [Serializable]
        sealed class VerificationReport
        {
            public string unityVersion;
            public string sourceRoot;
            public int clips;
            public int frames;
            public int controllers;
            public int prefabs;
            public int animationEvents;
            public int directionStates;
            public int characterTextures;
            public long inputTextureBytes;
            public long rgbaTextureBytes;
            public bool testSceneExcluded;
            public bool mainSceneValidated;
            public bool testSceneValidated;
            public List<CharacterSummary> characters = new List<CharacterSummary>();
            public List<string> warnings = new List<string>();
            public List<string> errors = new List<string>();
        }

        [Serializable]
        sealed class PlayerReport
        {
            public string target;
            public string path;
            public string result;
            public ulong unityReportedBytes;
            public long outputBytes;
            public long limitBytes;
            public bool withinBudget;
            public int errors;
            public int warnings;
            public string[] scenes;
            public string[] missingOriginalScenes;
        }

        [MenuItem("WinterCourt/Animations/Verify integrated assets")]
        public static void RunBatch()
        {
            var report = new VerificationReport { unityVersion = Application.unityVersion };
            try
            {
                report.sourceRoot = LocateSource();
                var source = ReadSourceIndex(report.sourceRoot);
                var textures = new HashSet<string>(StringComparer.Ordinal);
                foreach (var entry in ExpectedClips)
                    VerifyCharacter(entry.Key, entry.Value, source, textures, report);

                Require(report.clips == 480, "Expected 480 animation clips", report);
                Require(report.frames == 7776, "Expected 7776 playable sprite keys", report);
                Require(report.directionStates == 480, "Expected 480 directional states linked to clips", report);
                Require(report.controllers == 6 && report.prefabs == 6, "Expected six controllers and six prefabs", report);
                report.characterTextures = textures.Count;
                Require(report.characterTextures == 480, "Expected one character texture for each directional clip", report);
                MeasureTextures(textures, report);
                VerifyScenes(report);
            }
            catch (Exception error)
            {
                report.errors.Add(error.ToString());
            }
            var path = WriteReport("IntegrationVerification.json", report);
            if (report.errors.Count > 0)
                throw new InvalidOperationException($"{report.errors.Count} verification errors. See {path}.");
            Debug.Log($"Verified {report.clips} clips, {report.frames} frames and {report.directionStates} states. {path}");
        }

        static string LocateSource()
        {
            var candidates = new[]
            {
                Environment.GetEnvironmentVariable("WCA_SOURCE_ROOT"),
                Environment.GetEnvironmentVariable("GAMEE_SOURCE_ROOT"),
                Path.Combine(Directory.GetParent(ProjectRoot).FullName, "gamee")
            };
            foreach (var path in candidates.Where(x => !string.IsNullOrEmpty(x)))
                if (File.Exists(Path.Combine(path, "00_Production", "ASSET_MANIFEST.json")))
                    return Path.GetFullPath(path);
            throw new DirectoryNotFoundException("Cannot find gamee/00_Production/ASSET_MANIFEST.json.");
        }

        static Dictionary<string, JObject> ReadSourceIndex(string sourceRoot)
        {
            var manifest = JObject.Parse(File.ReadAllText(Path.Combine(sourceRoot, "00_Production", "ASSET_MANIFEST.json")));
            return manifest["created_game_assets"].Children<JObject>()
                .Where(x => (string)x["kind"] == "directional_animation")
                .ToDictionary(x => (string)x["task_id"], x => x, StringComparer.Ordinal);
        }

        static void VerifyCharacter(string character, int expected, Dictionary<string, JObject> source,
            HashSet<string> textures, VerificationReport report)
        {
            var summary = new CharacterSummary { character = character };
            report.characters.Add(summary);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(
                $"{Generated}/Controllers/{character}.controller");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Generated}/Prefabs/{character}.prefab");
            var actor = prefab != null ? prefab.GetComponentInChildren<DirectionalActor>(true) : null;
            var states = new Dictionary<string, Motion>(StringComparer.Ordinal);

            Require(controller != null, $"Missing controller for {character}", report);
            if (controller != null)
            {
                summary.controller = true;
                report.controllers++;
                if (controller.layers.Length > 0)
                    foreach (var state in controller.layers[0].stateMachine.states)
                        if (states.ContainsKey(state.state.name))
                            report.errors.Add($"{character}: duplicate state {state.state.name}");
                        else
                            states.Add(state.state.name, state.state.motion);
            }
            summary.prefab = VerifyActor(actor, character, controller, report);
            if (summary.prefab)
                report.prefabs++;

            var index = source.Where(kv => kv.Key.StartsWith($"ANIM.{character}.", StringComparison.Ordinal)).ToArray();
            Require(index.Length == expected, $"Wrong source count for {character}", report);
            var clipFiles = AssetDatabase.FindAssets("t:AnimationClip", new[] { $"{Generated}/Clips/{character}" });
            Require(clipFiles.Length == expected, $"Unexpected clip asset count for {character}: {clipFiles.Length}", report);
            Require(states.Count == expected, $"Wrong state count for {character}: {states.Count}", report);
            foreach (var action in index.GroupBy(kv => kv.Key.Split('.')[2]))
            {
                Require(Directions.All(d => action.Any(kv => kv.Key.EndsWith("." + d, StringComparison.Ordinal))),
                    $"{character}.{action.Key}: missing source directions", report);
                Require(actor != null && actor.actions != null && actor.actions.Contains(action.Key),
                    $"{character}.{action.Key}: action missing from prefab", report);
                foreach (var row in action)
                    VerifyClip(row.Key, row.Value, states, textures, summary, report);
            }
        }

        static bool VerifyActor(DirectionalActor actor, string character, AnimatorController controller, VerificationReport report)
        {
            var ok = actor != null && actor.character == character && actor.artwork != null && actor.animator != null &&
                actor.animator.gameObject == actor.gameObject && controller != null &&
                actor.animator.runtimeAnimatorController == controller && !actor.animator.applyRootMotion &&
                actor.artwork.gameObject == actor.gameObject && !actor.artwork.flipX && !actor.artwork.flipY;
            Require(ok, $"Incorrect prefab runtime bindings for {character}", report);
            return ok;
        }

        static void VerifyClip(string id, JObject source, Dictionary<string, Motion> states, HashSet<string> textures,
            CharacterSummary summary, VerificationReport report)
        {
            var parts = id.Split('.');
            var stateName = parts[2] + "_" + parts[3];
            var assetPath = $"{Generated}/Clips/{parts[1]}/{stateName}.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
            if (clip == null)
            {
                report.errors.Add($"{id}: clip is missing at {assetPath}");
                return;
            }
            report.clips++;
            summary.clips++;
            if (states.TryGetValue(stateName, out var motion) && motion == clip)
                report.directionStates++;
            else
                report.errors.Add($"{id}: Animator state does not directly reference its directional clip");

            var sheetPath = (string)source["path"];
            var metadataPath = (string)source["metadata"] ??
                Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(sheetPath)), "metadata.json");
            var metadata = JObject.Parse(File.ReadAllText(Path.Combine(report.sourceRoot, metadataPath)));
            var fps = (float?)metadata["fps"] ?? (float?)metadata["recommended_fps"] ?? 0;
            var count = (int)metadata["frame_count"];
            var ppu = (float?)metadata["ppu"] ?? (float?)metadata["pixels_per_unit"] ?? 43;
            var pivot = new Vector2((float)metadata["pivot_unity"][0], (float)metadata["pivot_unity"][1]);
            var size = new Vector2((float)metadata["frame_size"][0], (float)metadata["frame_size"][1]);
            var sheetWidth = (int)source["sheet_dimensions"][0];
            var sheetHeight = (int)source["sheet_dimensions"][1];
            var columns = Mathf.RoundToInt(sheetWidth / size.x);
            Require(count == (int)source["frame_count"], $"{id}: source frame count disagrees with manifest", report);
            Require(Mathf.Abs(clip.frameRate - fps) < .001f, $"{id}: FPS differs from metadata", report);
            Require(AnimationUtility.GetAnimationClipSettings(clip).loopTime == (bool)metadata["loop"],
                $"{id}: loop mismatch", report);

            var bindings = AnimationUtility.GetObjectReferenceCurveBindings(clip);
            if (bindings.Length != 1 || bindings[0].type != typeof(SpriteRenderer) ||
                bindings[0].propertyName != "m_Sprite" || !string.IsNullOrEmpty(bindings[0].path))
            {
                report.errors.Add($"{id}: expected exactly one root SpriteRenderer m_Sprite curve");
                return;
            }
            var keys = AnimationUtility.GetObjectReferenceCurve(clip, bindings[0]);
            if (keys == null || keys.Length != count || !Mathf.Approximately(clip.length, count / fps))
            {
                report.errors.Add($"{id}: wrong sprite key count or playback length");
                return;
            }
            Require(fps > 0 && Mathf.Abs(keys[count - 1].time * fps - (count - 1)) < .002f,
                $"{id}: the last sprite key is mistimed", report);

            var valid = true;
            var importedSprites = new HashSet<Sprite>();
            var texturePath = string.Empty;
            for (var index = 0; index < count; index++)
            {
                var sprite = keys[index].value as Sprite;
                if (sprite == null || Mathf.Abs(keys[index].time * fps - index) > .002f)
                {
                    report.errors.Add($"{id}: missing or mistimed sprite at frame {index + 1}");
                    valid = false;
                    break;
                }
                var rect = sprite.rect;
                var actual = new Vector2(sprite.pivot.x / rect.width, sprite.pivot.y / rect.height);
                var expectedX = index % columns * size.x;
                var expectedY = sheetHeight - (index / columns + 1) * size.y;
                if (Mathf.Abs(sprite.pixelsPerUnit - ppu) > .001f || (actual - pivot).sqrMagnitude > .000001f ||
                    Mathf.Abs(rect.width - size.x) > .01f || Mathf.Abs(rect.height - size.y) > .01f ||
                    Mathf.Abs(rect.x - expectedX) > .01f || Mathf.Abs(rect.y - expectedY) > .01f)
                {
                    report.errors.Add($"{id}: imported pivot, PPU, geometry or frame order differs at frame {index + 1}");
                    valid = false;
                    break;
                }
                var path = AssetDatabase.GetAssetPath(sprite);
                if (index == 0)
                    texturePath = path;
                else if (path != texturePath)
                {
                    report.errors.Add($"{id}: playable frames reference more than one sheet");
                    valid = false;
                    break;
                }
                importedSprites.Add(sprite);
            }
            Require(importedSprites.Count == count, $"{id}: repeated Sprite asset reference among playable frames", report);
            if (valid && importedSprites.Count == count)
            {
                summary.frames += count;
                report.frames += count;
                textures.Add(texturePath);
            }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var signal in AnimationUtility.GetAnimationEvents(clip))
            {
                report.animationEvents++;
                var frame = Mathf.RoundToInt(signal.time * fps);
                Require(signal.functionName == "OnImportedAnimationEvent" && !string.IsNullOrWhiteSpace(signal.stringParameter)
                        && frame >= 0 && frame < count && Mathf.Abs(frame - signal.time * fps) < .002f &&
                        signal.intParameter == frame + 1,
                    $"{id}: invalid animation event {signal.stringParameter} at {signal.time}", report);
                Require(seen.Add(signal.stringParameter), $"{id}: duplicate animation event {signal.stringParameter}", report);
            }
            if (metadata["observed_events"] is JObject observed)
            {
                var projectile = FirstObservedFrame(observed, "projectile_spawn", "projectile", "projectile_frame");
                string actionName = parts[2];
                if (projectile == null && (actionName.Contains("Throw") || actionName.Contains("Fire") || actionName == "RangedShot"))
                    projectile = FirstObservedFrame(observed, "release");
                var contact = FirstObservedFrame(observed, "damage", "damage_frame", "contact", "impact");
                var restored = FirstObservedFrame(observed, "reload_done", "reload_complete", "load_complete", "loaded");
                var damageName = stateName.StartsWith("GroundSlam_", StringComparison.Ordinal) && parts[1] == "Nutcracker_King"
                    ? "ground_slam" : "damage";
                VerifyObservedSignal(id, projectile, "projectile_spawn", clip, fps, report);
                VerifyObservedSignal(id, contact, damageName, clip, fps, report);
                VerifyObservedSignal(id, restored, "reload_done", clip, fps, report);
            }
        }

        static JToken FirstObservedFrame(JObject observed, params string[] names)
        {
            return names.Select(name => observed[name]).FirstOrDefault(frame => frame?.Type == JTokenType.Integer);
        }

        static void VerifyObservedSignal(string id, JToken frame, string signal, AnimationClip clip, float fps, VerificationReport report)
        {
            if (frame == null || frame.Type != JTokenType.Integer || (int)frame < 1)
                return;
            var expected = (int)frame - 1;
            var matches = AnimationUtility.GetAnimationEvents(clip).Any(e =>
                e.stringParameter == signal && Mathf.Abs(e.time * fps - expected) < .002f);
            if (!matches)
                report.warnings.Add($"{id}: observed {signal} on source frame {expected + 1} not found in imported clip");
        }

        static void MeasureTextures(HashSet<string> textures, VerificationReport report)
        {
            foreach (var path in textures)
            {
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (importer == null || texture == null)
                {
                    report.errors.Add($"Missing imported sprite texture at {path}");
                    continue;
                }
                Require(importer.textureType == TextureImporterType.Sprite && importer.spriteImportMode == SpriteImportMode.Multiple &&
                        importer.filterMode == FilterMode.Point && !importer.mipmapEnabled && importer.alphaIsTransparency &&
                        importer.alphaSource == TextureImporterAlphaSource.FromInput,
                    $"Incorrect texture settings at {path}", report);
                report.inputTextureBytes += new FileInfo(Path.Combine(ProjectRoot, path)).Length;
                report.rgbaTextureBytes += (long)texture.width * texture.height * 4;
            }
        }

        static void VerifyScenes(VerificationReport report)
        {
            report.testSceneExcluded = !EditorBuildSettings.scenes.Any(x => x.enabled && x.path == TestScene);
            Require(report.testSceneExcluded, "AnimationTest must be excluded from enabled build scenes", report);
            ValidateScene(MainScene, roots =>
            {
                var player = roots.SelectMany(x => x.GetComponentsInChildren<OrbiWalker>(true)).FirstOrDefault();
                var camera = roots.SelectMany(x => x.GetComponentsInChildren<CourtCamera>(true)).FirstOrDefault()?.GetComponent<Camera>();
                var actor = player != null ? player.GetComponentInChildren<DirectionalActor>(true) : null;
                var collider = player != null ? player.GetComponent<CircleCollider2D>() : null;
                report.mainSceneValidated = actor != null && actor.character == "Orbi" &&
                    actor.animator != null && AssetDatabase.GetAssetPath(actor.animator.runtimeAnimatorController) ==
                        $"{Generated}/Controllers/Orbi.controller" &&
                    player.GetComponent<Rigidbody2D>() != null && collider != null &&
                    Mathf.Abs(collider.radius - .255f) < .0001f &&
                    Mathf.Abs(player.transform.localScale.x - 1.2758f) < .0001f &&
                    player.GetComponentInChildren<OrbiLighting>(true) != null &&
                    camera != null && camera.orthographic;
                Require(report.mainSceneValidated,
                    "WinterCourt Orbi binding, scale, collider, lighting or orthographic camera does not match", report);
            });
            ValidateScene(TestScene, roots =>
            {
                var actors = roots.SelectMany(x => x.GetComponentsInChildren<DirectionalActor>(true)).ToArray();
                report.testSceneValidated = actors.Length == ExpectedClips.Count &&
                    ExpectedClips.Keys.All(c => actors.Count(a => a.character == c) == 1) &&
                    roots.Any(r => r.GetComponentInChildren<AnimationTestPanel>(true) != null);
                Require(report.testSceneValidated, "AnimationTest is missing six actors or its testing panel", report);
            });
        }

        static void ValidateScene(string path, Action<GameObject[]> check)
        {
            var original = SceneManager.GetActiveScene();
            var scene = SceneManager.GetSceneByPath(path);
            var opened = !scene.IsValid() || !scene.isLoaded;
            if (opened)
                scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                check(scene.GetRootGameObjects());
            }
            finally
            {
                if (opened)
                    EditorSceneManager.CloseScene(scene, true);
                if (original.IsValid() && original.isLoaded)
                    SceneManager.SetActiveScene(original);
            }
        }

        static void Require(bool ok, string message, VerificationReport report)
        {
            if (!ok)
                report.errors.Add(message);
        }

        public static void BuildWeb() => Build(BuildTarget.WebGL, "WebGL", 100_000_000);
        public static void BuildWindows() => Build(BuildTarget.StandaloneWindows64, "Windows", 500_000_000);

        static void Build(BuildTarget target, string name, long limit)
        {
            if (EditorUserBuildSettings.activeBuildTarget != target)
                throw new InvalidOperationException($"Start Unity with -buildTarget {target} before building.");
            var enabled = EditorBuildSettings.scenes.Where(x => x.enabled &&
                OriginalScenes.Contains(x.path, StringComparer.Ordinal)).Select(x => x.path).ToArray();
            var scenes = enabled.Where(scene => File.Exists(Path.Combine(ProjectRoot, scene))).ToArray();
            if (!scenes.Contains(MainScene, StringComparer.Ordinal))
                throw new InvalidOperationException("The enabled original scene list is missing WinterCourt.");
            var root = Environment.GetEnvironmentVariable("WCA_BUILD_ROOT");
            if (string.IsNullOrWhiteSpace(root))
                root = Path.Combine(Directory.GetParent(ProjectRoot).FullName, "builds");
            var outputDir = Path.GetFullPath(Path.Combine(root, name));
            Directory.CreateDirectory(outputDir);
            var buildPath = target == BuildTarget.WebGL ? outputDir : Path.Combine(outputDir, "WinterCourt.exe");
            var options = new BuildPlayerOptions
            {
                target = target,
                scenes = scenes,
                locationPathName = buildPath,
                options = target == BuildTarget.WebGL ? BuildOptions.StrictMode :
                    BuildOptions.StrictMode | BuildOptions.CompressWithLz4HC
            };
            var result = BuildPipeline.BuildPlayer(options).summary;
            var bytes = Directory.EnumerateFiles(outputDir, "*", SearchOption.AllDirectories)
                .Sum(file => new FileInfo(file).Length);
            var path = WriteReport($"IntegrationBuild-{name}.json", new PlayerReport
            {
                target = target.ToString(), path = buildPath, result = result.result.ToString(),
                unityReportedBytes = result.totalSize, outputBytes = bytes, limitBytes = limit,
                withinBudget = result.result == BuildResult.Succeeded && bytes <= limit,
                errors = result.totalErrors, warnings = result.totalWarnings,
                scenes = scenes, missingOriginalScenes = enabled.Except(scenes).ToArray()
            });
            if (result.result != BuildResult.Succeeded)
                throw new InvalidOperationException($"Player build {result.result}. See {path}.");
            if (bytes > limit)
                throw new InvalidOperationException($"Player is {bytes} bytes, exceeding {limit}. See {path}.");
            Debug.Log($"{name} built, {bytes} bytes. {path}");
        }

        static string WriteReport(string name, object report)
        {
            string folder = Environment.GetEnvironmentVariable("WCA_REPORT_ROOT");
            if (string.IsNullOrWhiteSpace(folder))
                folder = ProjectRoot;
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, name);
            var stage = path + ".tmp";
            File.WriteAllText(stage, JsonUtility.ToJson(report, true));
            if (File.Exists(path))
                File.Replace(stage, path, null);
            else
                File.Move(stage, path);
            return path;
        }
    }
}
