using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.U2D;
using UnityEditor.U2D.Sprites;
using UnityEngine;

namespace WinterCourtAnimation
{
    
    public static class GameeImporter
    {
        public const string GeneratedPath = "Assets/WinterCourt/AnimationIntegration/Generated";
        public const string ReportFile = "WinterCourt_ImportReport.json";
        private const string OverlayManifestFile = "overlays.json";
        private const string OriginalOrbiPath = "Assets/WinterCourt/Orbi/Orbi.prefab";
        private const int ExpectedCharacterFrames = 7776;
        private const int SortingBase = 2200;
        private const float SortingReferenceY = 0f;
        // Approved sprite proportions assume 43 pixels per unit.
        public const float ExistingCharacterSceneScale = 1.2758f;

        private static readonly string[] Directions = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        private static readonly Dictionary<string, int> CharacterClips = new Dictionary<string, int>
        {
            { "Orbi", 112 }, { "Nutcracker_Infantry", 56 }, { "Nutcracker_Guard", 80 },
            { "Nutcracker_Shooter", 88 }, { "Robot_Snowman", 64 }, { "Nutcracker_King", 80 }
        };
        private static readonly HashSet<string> Extras = new HashSet<string>
        {
            "interactive", "directional_static", "projectile", "vfx", "icon"
        };

        // Verified fallback event timings apply only to the matching sheet hash.
        
        private static readonly Dictionary<string, (string signal, int frame, string sheetHash)> VerifiedEvents =
            new Dictionary<string, (string, int, string)>
        {
            { "ANIM.Nutcracker_King.Punch.NE", ("damage", 13, "ecc924ff54a806820643d11a34474e2e61d83aad2407a0c2752d855ad8ee7770") },
            { "ANIM.Nutcracker_King.GroundSlam.NE", ("ground_slam", 14, "22bad695363578ac52b0f4949d9a4f51fff86d41a752ff9c8d9aa88efd447d48") },
            { "ANIM.Nutcracker_King.GroundSlam.NW", ("ground_slam", 14, "7210f866ceec7407ac95fa830836c33425658e411acdfab73bf5d18d1f11e43a") },
            { "ANIM.Nutcracker_Shooter.Reload.N", ("reload_done", 13, "cdce5b70b2421a74710f3e927d5ffc2c1e5e8b5b13fda76f7efc28ddfc5180fc") },
            { "ANIM.Nutcracker_Shooter.Reload.NE", ("reload_done", 13, "cc5b1fedb12d4ae59794df2531924c21e2cd3c1f345d6fb78dfe328817cea4ce") },
            { "ANIM.Nutcracker_Shooter.Reload.E", ("reload_done", 13, "77809426c3af8a088f96c339b2f2f6d5b68b7a6b22a210173289088d3f55939e") },
            { "ANIM.Nutcracker_Shooter.Reload.SE", ("reload_done", 13, "72b3a62a03a80a722bf44ef8e64368e600b7c6d5e814733efe27f03148bdbb07") },
            { "ANIM.Nutcracker_Shooter.Reload.S", ("reload_done", 13, "49ef58e90f73adf0bba2d0bcf2765d6bc51f826bf053758bd2f02dcbe142bc50") },
            { "ANIM.Nutcracker_Shooter.Reload.SW", ("reload_done", 13, "aca1eb9a1cfe530053515d549b5bb50ab6737ff7f85c783e6c8e8628cd9dddc2") },
            { "ANIM.Nutcracker_Shooter.Reload.W", ("reload_done", 13, "eb07e15b07687c94f1639b810d949ecd2f8ecd500875bebdd65cc55d16734795") },
            { "ANIM.Nutcracker_Shooter.Reload.NW", ("reload_done", 13, "f125eafd143afaee02441f6dd24df1d4f99471d85175e20891bb86f24c413575") },
            { "ANIM.Nutcracker_Shooter.MoveReload.N", ("reload_done", 13, "de397300d2d9d8087a7406693d405735b15e6d970fb6862e2a4e630a56898f6c") },
            { "ANIM.Nutcracker_Shooter.MoveReload.NE", ("reload_done", 13, "f9a5f6e40f9a8a18c947c03f1e856cfa6baa3893445ad83c8f8ed0964be0ee0e") },
            { "ANIM.Nutcracker_Shooter.MoveReload.E", ("reload_done", 13, "e77d93e85fbc2338581a76097058899c6d4b229cf983b21b58012487693534e8") },
            { "ANIM.Nutcracker_Shooter.MoveReload.SE", ("reload_done", 13, "0027fafc03e8817d9fac7d70624e8b0f45625265de7a6a69ee47d31346c18d82") },
            { "ANIM.Nutcracker_Shooter.MoveReload.S", ("reload_done", 13, "e59dbb0b3795b6faae2a67e0746e10a744a621671d528408659eb94e986af567") },
            { "ANIM.Nutcracker_Shooter.MoveReload.SW", ("reload_done", 13, "fba2f31773ad2dfb59b71ffab8468a76075b4fd3b87a9feab6d9648f116e1b20") },
            { "ANIM.Nutcracker_Shooter.MoveReload.W", ("reload_done", 13, "c59e6edc736b30cb2bcca81ff1e39ec09ff065897f8ab04dd499d2e1a6be07ae") },
            { "ANIM.Nutcracker_Shooter.MoveReload.NW", ("reload_done", 13, "4cf1bcff8d4e1b1aa6fb4557b49dd84fd948e1f37e7c8fad9b4a049b68b71462") },
        };

        [Serializable]
        public sealed class ImportReport
        {
            public string source;
            public string overlayRoot;
            public string unityVersion;
            public int clips, frames, controllers, prefabs, additionalEntries, additionalPrefabs;
            public int textureFiles, auxiliaryClips, auxiliaryControllers, spriteAtlases, unchangedTextures, repairs;
            public int sharedTextureEntries, animationEvents;
            public long texturePngBytes, estimatedTextureRgbaBytes;
            public List<string> errors = new List<string>();
            public List<string> omittedEvents = new List<string>();
            public List<string> repairedMetadataEvents = new List<string>();
            public List<AppliedOverlay> repairedTextures = new List<AppliedOverlay>();
            public List<string> sourceWarnings = new List<string>();
            public List<string> importedAssets = new List<string>();
        }

        [Serializable]
        public sealed class AppliedOverlay
        {
            public string task, sourceSha256, importedSha256;
            public int correctedFrames, correctedPixels, unresolvedPixels;
        }

        private sealed class Entry
        {
            public string id, kind, character, action, direction, source, texture, sourceHash, repairedSource;
            public int frameCount, columns, rows, cellWidth, cellHeight, width, height;
            public float fps, ppu;
            public bool loop;
            public Vector2 pivot;
            public JObject metadata;
            public Sprite[] sprites;
            public AnimationClip clip;
            public bool IsCharacter => kind == "directional_animation";
            public string State => action + "_" + direction;
        }

        [MenuItem("WinterCourt/Animations/Import gamee")]
        private static void ImportFromMenu()
        {
            string sourceRoot = EditorUtility.OpenFolderPanel("Choose the gamee folder", "", "gamee");
            if (string.IsNullOrWhiteSpace(sourceRoot)) return;
            Import(sourceRoot);
        }

        public static void ImportBatch()
        {
            var sourceRoot = Environment.GetEnvironmentVariable("GAMEE_ROOT");
            var args = Environment.GetCommandLineArgs();
            int flag = Array.IndexOf(args, "-gameeRoot");
            if (flag >= 0 && flag + 1 < args.Length)
                sourceRoot = args[flag + 1];
            if (string.IsNullOrWhiteSpace(sourceRoot))
                throw new InvalidOperationException("Set GAMEE_ROOT or pass -gameeRoot with the source folder.");
            var overlayRoot = Environment.GetEnvironmentVariable("GAMEE_OVERLAY_ROOT");
            flag = Array.IndexOf(args, "-gameeOverlayRoot");
            if (flag >= 0 && flag + 1 < args.Length)
                overlayRoot = args[flag + 1];
            var report = Import(sourceRoot, overlayRoot);
            if (report.errors.Count != 0)
                throw new InvalidOperationException("Import has errors. See " + ReportFile);
        }

        [MenuItem("WinterCourt/Animation/Import Stage 9 sprint")]
        public static void ImportStage9Sprint()
        {
            const string character = "Orbi";
            const int frames = 4;
            const int cell = 96;
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(GeneratedPath + "/Controllers/Orbi.controller");
            if (controller == null) throw new InvalidOperationException("Import the production Orbi controller first.");
            var machine = controller.layers[0].stateMachine;
            var factory = new SpriteDataProviderFactories();
            factory.Init();
            var report = new ImportReport();
            string[] actions = { "Run", "Snowball_Run" };
            for (int actionIndex = 0; actionIndex < actions.Length; actionIndex++)
            for (int i = 0; i < Directions.Length; i++)
            {
                string action = actions[actionIndex];
                string direction = Directions[i];
                var entry = new Entry
                {
                    id = $"STAGE9.Orbi.{action}.{direction}",
                    kind = "directional_animation",
                    character = character,
                    action = action,
                    direction = direction
                };
                entry.frameCount = entry.columns = frames;
                entry.rows = 1;
                entry.cellWidth = entry.cellHeight = cell;
                entry.width = cell * frames;
                entry.height = cell;
                entry.ppu = 43f;
                entry.pivot = new Vector2(.5f, 4f / cell);
                entry.fps = 10f;
                entry.loop = true;
                entry.metadata = new JObject();
                entry.texture = GeneratedPath + "/Textures/Orbi/" + entry.State + ".png";
                if (!File.Exists(entry.texture))
                    throw new FileNotFoundException("Missing pose sheet for " + direction, entry.texture);
                ConfigureTexture(factory, entry);
                entry.sprites = ReadSprites(entry);
                var clip = MakeClip(entry, GeneratedPath + "/Clips/Orbi/" + entry.State + ".anim", report);
                var state = machine.states.Select(child => child.state).FirstOrDefault(item => item.name == entry.State)
                    ?? machine.AddState(entry.State, new Vector3(220f * i, 940f + 60f * actionIndex));
                state.motion = clip;
                EditorUtility.SetDirty(state);
            }
            EditorUtility.SetDirty(machine);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            Debug.Log("Stage 9 sprint imported 16 directional clips from 64 generated key poses.");
        }

        public static ImportReport Import(string sourceRoot, string overlayRoot = null)
        {
            sourceRoot = Path.GetFullPath(sourceRoot);
            string project = Path.GetDirectoryName(Application.dataPath);
            string reportPath = Path.Combine(project, ReportFile);
            var report = new ImportReport { source = sourceRoot, unityVersion = Application.unityVersion };
            var entries = new List<Entry>();
            try
            {
                var table = ReadCsv(Path.Combine(sourceRoot, "00_Production", "MASTER_TASKS.csv"));
                foreach (var row in table)
                {
                    if (row["status"] != "Completed" ||
                        (row["task_kind"] != "directional_animation" && !Extras.Contains(row["task_kind"])))
                        continue;
                    try
                    {
                        var entry = ReadEntry(sourceRoot, row);
                        entries.Add(entry);
                    }
                    catch (Exception error)
                    {
                        report.errors.Add(row["task_id"] + ": " + error.Message);
                    }
                }

                
                foreach (var pair in CharacterClips)
                {
                    var group = entries.Where(e => e.IsCharacter && e.character == pair.Key).ToArray();
                    if (group.Length != pair.Value || group.GroupBy(e => e.action).Any(action =>
                        !action.Select(e => e.direction).OrderBy(d => d).SequenceEqual(Directions.OrderBy(d => d))))
                        report.errors.Add(pair.Key + ": incomplete or duplicate eight-direction action groups.");
                }
                if (entries.Select(e => e.id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != entries.Count ||
                    entries.Select(e => e.texture).Distinct(StringComparer.OrdinalIgnoreCase).Count() != entries.Count)
                    report.errors.Add("The production inventory contains duplicate task IDs or generated texture paths.");
                if (entries.Where(e => e.IsCharacter).Sum(e => e.frameCount) != ExpectedCharacterFrames)
                    report.errors.Add("The production inventory does not contain the expected 7776 character frames.");
                if (report.errors.Count != 0) return report;

                ApplyOverlays(entries, sourceRoot, overlayRoot, project, reportPath, report);
                if (report.errors.Count != 0) return report;

                // Loose PNG exports may be cloud placeholders. Compare decoded sheet pixels.
                
                var aliases = new Dictionary<Entry, (Entry sheet, int index)>();
                foreach (var still in entries.Where(e => !e.IsCharacter && e.frameCount == 1))
                {
                    Entry sheet = null;
                    int frame = 0;
                    string sourceTask = still.metadata.Value<string>("source_task");
                    if (sourceTask != null)
                    {
                        sheet = entries.SingleOrDefault(e => e.id == sourceTask);
                        frame = still.metadata.Value<int?>("source_frame_index_1based") ?? 0;
                    }
                    else if (still.kind == "interactive" && (still.action == "Closed" || still.action == "Open"))
                    {
                        sheet = entries.SingleOrDefault(e => e.kind == still.kind && e.character == still.character && e.action == "Opening");
                        if (sheet != null)
                            frame = still.metadata.Value<int?>("source_frame_1_based") ?? (still.action == "Closed" ? 1 : sheet.frameCount);
                    }
                    if (sheet == null || frame < 1 || frame > sheet.frameCount ||
                        still.cellWidth != sheet.cellWidth || still.cellHeight != sheet.cellHeight ||
                        !Mathf.Approximately(still.ppu, sheet.ppu) || still.pivot != sheet.pivot)
                        continue;
                    try
                    {
                        if (SameSpritePixels(still, sheet, frame - 1)) aliases[still] = (sheet, frame - 1);
                    }
                    catch (Exception error)
                    {
                        report.sourceWarnings.Add(still.id + ": kept independent sprite because sheet alias verification failed: " + error.Message);
                    }
                }
                report.sharedTextureEntries = aliases.Count;

                var physical = entries.Where(e => !aliases.ContainsKey(e)).ToArray();
                foreach (var entry in physical)
                {
                    string dest = Path.Combine(project, entry.texture);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    string image = entry.repairedSource ?? entry.source;
                    if (image != dest && (!File.Exists(dest) || !EqualBytes(image, dest)))
                        File.Copy(image, dest, true);
                    report.textureFiles++;
                    report.texturePngBytes += new FileInfo(dest).Length;
                    report.estimatedTextureRgbaBytes += (long)entry.width * entry.height * 4;
                }
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

                var factory = new SpriteDataProviderFactories();
                factory.Init();
                AssetDatabase.StartAssetEditing();
                try
                {
                    foreach (var entry in physical)
                    {
                        try
                        {
                            if (!ConfigureTexture(factory, entry))
                                report.unchangedTextures++;
                            report.importedAssets.Add(entry.texture);
                        }
                        catch (Exception error)
                        {
                            report.errors.Add(entry.id + ": " + error.Message);
                        }
                    }
                }
                finally { AssetDatabase.StopAssetEditing(); }

                foreach (var entry in physical)
                {
                    try
                    {
                        entry.sprites = ReadSprites(entry);
                    }
                    catch (Exception error) { report.errors.Add(entry.id + ": " + error.Message); }
                }
                foreach (var pair in aliases)
                    if (pair.Value.sheet.sprites != null)
                        pair.Key.sprites = new[] { pair.Value.sheet.sprites[pair.Value.index] };

                EnsureFolders(project, GeneratedPath + "/Controllers", GeneratedPath + "/Prefabs",
                    GeneratedPath + "/Auxiliary/Clips", GeneratedPath + "/Auxiliary/Prefabs",
                    GeneratedPath + "/Auxiliary/Controllers", GeneratedPath + "/Auxiliary/Atlases");
                EnsureFolders(project, CharacterClips.Keys.Select(x => GeneratedPath + "/Clips/" + x).ToArray());
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

                foreach (var entry in entries.Where(e => e.sprites != null))
                {
                    try
                    {
                        if (entry.IsCharacter)
                        {
                            string path = GeneratedPath + "/Clips/" + entry.character + "/" + entry.State + ".anim";
                            entry.clip = MakeClip(entry, path, report);
                            report.clips++;
                            report.frames += entry.frameCount;
                        }
                        else
                        {
                            report.additionalEntries++;
                            if (entry.frameCount > 1)
                            {
                                entry.clip = MakeClip(entry, GeneratedPath + "/Auxiliary/Clips/" + entry.id + ".anim", report);
                                report.auxiliaryClips++;
                            }
                            if (entry.kind != "icon")
                            {
                                MakeStillPrefab(entry, report);
                                report.additionalPrefabs++;
                            }
                        }
                    }
                    catch (Exception error) { report.errors.Add(entry.id + ": " + error.Message); }
                }

                foreach (var pair in CharacterClips)
                {
                    var group = entries.Where(e => e.IsCharacter && e.character == pair.Key && e.clip != null).ToArray();
                    if (group.Length != pair.Value)
                    {
                        report.errors.Add(pair.Key + ": cannot build the controller without every animation.");
                        continue;
                    }
                    try { MakeActor(pair.Key, group, report); }
                    catch (Exception error) { report.errors.Add(pair.Key + ": " + error); }
                }
                MakeIconAtlas(entries.Where(e => e.kind == "icon" && e.sprites != null), report);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                return report;
            }
            catch (Exception error)
            {
                report.errors.Add(error.ToString());
                throw;
            }
            finally
            {
                File.WriteAllText(reportPath, JsonUtility.ToJson(report, true), new UTF8Encoding(false));
                Debug.Log($"Gamee import {report.clips}/480 clips, {report.frames}/7776 frames, " +
                    $"{report.controllers} controllers, {report.prefabs} character prefabs, {report.errors.Count} errors.");
            }
        }

        private static bool SameSpritePixels(Entry still, Entry sheet, int frame)
        {
            var stillTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            var sheetTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(stillTexture, File.ReadAllBytes(still.source)) ||
                    !ImageConversion.LoadImage(sheetTexture, File.ReadAllBytes(sheet.source)))
                    throw new InvalidDataException("Unity could not decode an approved PNG for comparison.");
                var stillPixels = stillTexture.GetPixels32();
                var sheetPixels = sheetTexture.GetPixels32();
                int cellX = (frame % sheet.columns) * sheet.cellWidth;
                int cellY = sheet.height - (frame / sheet.columns + 1) * sheet.cellHeight;
                for (int row = 0; row < still.height; row++)
                {
                    int sheetOrigin = (cellY + row) * sheet.width + cellX;
                    for (int column = 0; column < still.width; column++)
                    {
                        Color32 left = stillPixels[row * still.width + column];
                        Color32 right = sheetPixels[sheetOrigin + column];
                        if (left.a != right.a || (left.a != 0 &&
                            (left.r != right.r || left.g != right.g || left.b != right.b)))
                            return false;
                    }
                }
                return true;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(stillTexture);
                UnityEngine.Object.DestroyImmediate(sheetTexture);
            }
        }

        private static void ApplyOverlays(List<Entry> entries, string sourceRoot, string overlayRoot,
            string project, string reportPath, ImportReport report)
        {
            var characters = entries.Where(entry => entry.IsCharacter).ToDictionary(entry => entry.id);
            var previous = File.Exists(reportPath) ? JsonUtility.FromJson<ImportReport>(File.ReadAllText(reportPath)) : null;
            bool useRecordedRepairs = string.IsNullOrWhiteSpace(overlayRoot);
            var recordedRepairs = useRecordedRepairs && previous?.repairedTextures != null
                ? previous.repairedTextures.Where(repair => characters.TryGetValue(repair.task, out var entry) &&
                    StringComparer.OrdinalIgnoreCase.Equals(entry.sourceHash, repair.sourceSha256)).ToArray()
                : Array.Empty<AppliedOverlay>();
            var localRepairs = recordedRepairs.Where(repair =>
            {
                string destination = Path.Combine(project, characters[repair.task].texture);
                return File.Exists(destination) && StringComparer.OrdinalIgnoreCase.Equals(HashFile(destination), repair.importedSha256);
            }).ToDictionary(repair => repair.task);

            if (useRecordedRepairs && (recordedRepairs.Length == 0 || localRepairs.Count != recordedRepairs.Length))
            {
                var alongsideSource = Path.Combine(sourceRoot, "Verified_Overlays");
                if (File.Exists(Path.Combine(alongsideSource, OverlayManifestFile))) overlayRoot = alongsideSource;
                else if (!string.IsNullOrWhiteSpace(previous?.overlayRoot) &&
                    File.Exists(Path.Combine(previous.overlayRoot, OverlayManifestFile))) overlayRoot = previous.overlayRoot;
            }
            if (string.IsNullOrWhiteSpace(overlayRoot))
            {
                RetainRecordedRepairs(recordedRepairs, localRepairs, characters, project, report);
                report.repairs += report.repairedTextures.Count;
                return;
            }

            report.overlayRoot = Path.GetFullPath(overlayRoot);
            var manifestPath = Path.Combine(report.overlayRoot, OverlayManifestFile);
            var seen = new HashSet<string>();
            foreach (var record in JArray.Parse(File.ReadAllText(manifestPath)))
            {
                var staged = record.Value<string>("staged");
                if (string.IsNullOrWhiteSpace(staged)) continue;
                string task = record.Value<string>("task");
                try
                {
                    if (task == null || !seen.Add(task) || !characters.TryGetValue(task, out var entry))
                        throw new InvalidDataException("Duplicate or unknown texture correction task.");
                    if (!StringComparer.OrdinalIgnoreCase.Equals(record.Value<string>("source_sha256"), entry.sourceHash) ||
                        SourcePath(sourceRoot, record.Value<string>("source")) != entry.source)
                        throw new InvalidDataException("Texture correction belongs to a different approved sheet.");
                    string image = SourcePath(report.overlayRoot, staged);
                    ReadPngHeader(image, out int width, out int height);
                    string hash = HashFile(image);
                    if (width != entry.width || height != entry.height ||
                        !StringComparer.OrdinalIgnoreCase.Equals(record.Value<string>("staged_sha256"), hash))
                        throw new InvalidDataException("Corrected texture geometry or checksum disagrees with manifest.");
                    entry.repairedSource = image;
                    report.repairedTextures.Add(new AppliedOverlay
                    {
                        task = task, sourceSha256 = entry.sourceHash, importedSha256 = hash,
                        correctedFrames = record.Value<int?>("corrected_frames") ?? 0,
                        correctedPixels = record.Value<int?>("corrected_pixels") ?? 0,
                        unresolvedPixels = record.Value<int?>("remaining_pixels") ?? 0
                    });
                }
                catch (Exception error)
                {
                    report.errors.Add(task + ": " + error.Message);
                }
            }
            if (useRecordedRepairs)
                RetainRecordedRepairs(recordedRepairs, localRepairs, characters, project, report);
            report.repairs += report.repairedTextures.Count;
        }

        private static void RetainRecordedRepairs(AppliedOverlay[] recorded, Dictionary<string, AppliedOverlay> local,
            Dictionary<string, Entry> characters, string project, ImportReport report)
        {
            foreach (var repair in recorded)
            {
                if (local.ContainsKey(repair.task))
                {
                    // An older overlay must not replace an already approved output.
                    var entry = characters[repair.task];
                    entry.repairedSource = Path.Combine(project, entry.texture);
                    report.repairedTextures.RemoveAll(existing => existing.task == repair.task);
                    report.repairedTextures.Add(repair);
                }
                else if (!report.repairedTextures.Any(existing => existing.task == repair.task &&
                    StringComparer.OrdinalIgnoreCase.Equals(existing.importedSha256, repair.importedSha256)))
                {
                    report.errors.Add(repair.task + ": prior corrected texture is missing or modified; supply its verified overlay.");
                }
            }
            if (local.Count != 0)
                report.sourceWarnings.Add("Reused exact previously verified texture corrections.");
        }

        private static Entry ReadEntry(string root, Dictionary<string, string> row)
        {
            var e = new Entry
            {
                id = SafeName(row["task_id"]), kind = row["task_kind"], character = SafeName(row["subject"]),
                action = SafeName(row["action"]), direction = row["direction"], source = SourcePath(root, row["completed_path"])
            };
            if (Path.GetExtension(e.source).ToLowerInvariant() != ".png")
                throw new InvalidDataException("The approved asset is not PNG.");
            string directory = Path.GetDirectoryName(e.source);
            string baseDirectory = Path.GetFileName(directory) == "Processed" ? Path.GetDirectoryName(directory) : directory;
            string own = Path.ChangeExtension(e.source, ".json");
            string general = Path.Combine(baseDirectory, "metadata.json");
            var metadataPath = e.IsCharacter || !File.Exists(own) ? general : own;
            if (!File.Exists(metadataPath))
                throw new FileNotFoundException("Missing approved asset metadata.", metadataPath);
            e.metadata = JObject.Parse(File.ReadAllText(metadataPath));

            ReadPngHeader(e.source, out e.width, out e.height);
            var m = e.metadata;
            if (e.IsCharacter)
            {
                if (m.Value<string>("task_id") != e.id || m.Value<string>("character") != e.character ||
                    m.Value<string>("action") != e.action || m.Value<string>("direction") != e.direction || !Directions.Contains(e.direction))
                    throw new InvalidDataException("Animation identity disagrees with metadata.");
                var sheet = m.SelectToken("paths.sheet")?.Value<string>();
                if (string.IsNullOrWhiteSpace(sheet) || SourcePath(baseDirectory, sheet) != e.source)
                    throw new InvalidDataException("Animation metadata points to a different sprite sheet.");
                var order = m.Value<string>("frame_order");
                if (order != "row-major, top-left first" && order != "row-major" && order != "left to right, top to bottom")
                    throw new InvalidDataException("Animation metadata must specify a top-left row-major frame order.");
                if ((m.Value<int?>("frame_index_base") ?? 1) != 1)
                    throw new InvalidDataException("Animation metadata must use one-based frame indices.");
                var checksum = m.Value<string>("output_sha256") ?? m.Value<string>("compiled_sheet_sha256");
                e.sourceHash = HashFile(e.source);
                if (!StringComparer.OrdinalIgnoreCase.Equals(checksum, e.sourceHash))
                    throw new InvalidDataException("Sprite-sheet SHA-256 disagrees with production metadata.");
            }
            var grid = row["target_grid"].Split('x');
            e.frameCount = int.TryParse(row["target_frames"], out int number) ? number : m.Value<int?>("frame_count") ?? 1;
            var metadataGrid = (m["grid"] ?? m["output_grid"]) as JArray;
            e.columns = grid.Length == 2 ? int.Parse(grid[0], CultureInfo.InvariantCulture) : metadataGrid?[0]?.Value<int>() ?? 1;
            e.rows = grid.Length == 2 ? int.Parse(grid[1], CultureInfo.InvariantCulture) : metadataGrid?[1]?.Value<int>() ?? 1;
            if (e.frameCount < 1 || e.columns < 1 || e.rows < 1 || e.frameCount > e.rows * e.columns ||
                e.width % e.columns != 0 || e.height % e.rows != 0)
                throw new InvalidDataException($"Invalid {e.columns}×{e.rows} grid for {e.frameCount} frames at {e.width}×{e.height}.");
            e.cellWidth = e.width / e.columns;
            e.cellHeight = e.height / e.rows;
            if (e.IsCharacter)
            {
                if (m.Value<int?>("frame_count") != e.frameCount ||
                    m["frame_size"]?[0]?.Value<int>() != e.cellWidth || m["frame_size"]?[1]?.Value<int>() != e.cellHeight ||
                    (metadataGrid?.Count == 2 && (metadataGrid[0].Value<int>() != e.columns || metadataGrid[1].Value<int>() != e.rows)))
                    throw new InvalidDataException("Frame count or frame dimensions disagree with metadata.");
                var locations = m.SelectToken("paths.frames") as JArray;
                if (locations == null || locations.Count != e.frameCount ||
                    locations.Values<string>().Distinct(StringComparer.OrdinalIgnoreCase).Count() != e.frameCount)
                    throw new InvalidDataException("The registered frame list has duplicate entries or the wrong number of files.");
                // Validate registered exports without downloading duplicates. The verified sheet supplies the pixels.
                
                foreach (string location in locations.Values<string>())
                    if (!File.Exists(SourcePath(baseDirectory, location)))
                        throw new FileNotFoundException("Missing registered frame: " + location);
            }
            else if (e.frameCount == 1)
            {
                // Some props keep opening frames in a sibling metadata file.
                e.cellWidth = e.width;
                e.cellHeight = e.height;
                e.columns = e.rows = 1;
            }

            e.ppu = m.Value<float?>("ppu") ?? m.Value<float?>("pixels_per_unit") ?? 43f;
            e.fps = m.Value<float?>("fps") ?? m.Value<float?>("recommended_fps") ?? 12f;
            e.loop = m.Value<bool?>("loop") ?? false;
            var pivot = m["pivot_unity"] as JArray;
            e.pivot = pivot?.Count == 2
                ? new Vector2(pivot[0].Value<float>(), pivot[1].Value<float>())
                : new Vector2(0.5f, e.kind == "interactive" ? 0.05f : 0.5f);
            if (!(e.ppu > 0) || !(e.fps > 0 && e.fps <= 60) ||
                !(e.pivot.x >= 0 && e.pivot.x <= 1 && e.pivot.y >= 0 && e.pivot.y <= 1) ||
                (e.IsCharacter && (pivot == null || (m["fps"] ?? m["recommended_fps"]) == null ||
                    (m["ppu"] ?? m["pixels_per_unit"]) == null || m["loop"] == null)))
                throw new InvalidDataException("Invalid FPS, PPU or ground pivot.");

            if (e.IsCharacter && m["pivot_px_from_top"] is JArray fromTop && fromTop.Count == 2 &&
                (Mathf.Abs(e.pivot.x * e.cellWidth - fromTop[0].Value<float>()) > 0.05f ||
                 Mathf.Abs((1 - e.pivot.y) * e.cellHeight - fromTop[1].Value<float>()) > 0.05f))
                throw new InvalidDataException("Ground pixel and normalized Unity pivot disagree.");

            e.texture = e.IsCharacter
                ? GeneratedPath + "/Textures/" + e.character + "/" + e.State + ".png"
                : GeneratedPath + "/Auxiliary/Textures/" + e.kind + "/" + e.id + ".png";
            return e;
        }

        private static bool ConfigureTexture(SpriteDataProviderFactories factory, Entry e)
        {
            var importer = AssetImporter.GetAtPath(e.texture) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("Texture importer is unavailable.");
            string marker = FormattableString.Invariant($"gamee-v3:{e.id}:{e.width}x{e.height}:{e.columns}x{e.rows}:{e.frameCount}:{e.ppu}:{e.pivot.x}:{e.pivot.y}");
            var mode = e.frameCount == 1 ? SpriteImportMode.Single : SpriteImportMode.Multiple;
            var current = importer.GetDefaultPlatformTextureSettings();
            var textureSettings = new TextureImporterSettings();
            importer.ReadTextureSettings(textureSettings);
            if (importer.userData == marker && importer.spriteImportMode == mode && importer.filterMode == FilterMode.Point &&
                !importer.mipmapEnabled && importer.spritePixelsPerUnit == e.ppu && current.textureCompression == TextureImporterCompression.Uncompressed &&
                importer.textureType == TextureImporterType.Sprite && importer.alphaSource == TextureImporterAlphaSource.FromInput &&
                textureSettings.spriteMeshType == SpriteMeshType.FullRect && importer.npotScale == TextureImporterNPOTScale.None &&
                importer.wrapMode == TextureWrapMode.Clamp && !importer.isReadable && importer.alphaIsTransparency &&
                textureSettings.spriteAlignment == (int)SpriteAlignment.Custom && textureSettings.spritePivot == e.pivot &&
                current.maxTextureSize >= Mathf.Max(e.width, e.height))
                return false;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = mode;
            importer.spritePixelsPerUnit = e.ppu;
            importer.ReadTextureSettings(textureSettings);
            textureSettings.spriteAlignment = (int)SpriteAlignment.Custom;
            textureSettings.spritePivot = e.pivot;
            textureSettings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(textureSettings);
            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = false;
            importer.isReadable = false;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            int max = Mathf.NextPowerOfTwo(Mathf.Max(e.width, e.height, 32));
            importer.maxTextureSize = max;
            current.maxTextureSize = max;
            current.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SetPlatformTextureSettings(current);

            if (mode == SpriteImportMode.Multiple)
            {
                var provider = factory.GetSpriteEditorDataProviderFromObject(importer);
                if (provider == null) throw new InvalidOperationException("Sprite Editor Data Provider is unavailable.");
                provider.InitSpriteEditorDataProvider();
                var capability = provider.GetDataProvider<ISpriteFrameEditCapability>();
                if (capability == null || !capability.GetEditCapability().HasCapability(EEditCapability.CreateAndDeleteSprite) ||
                    !capability.GetEditCapability().HasCapability(EEditCapability.EditSpriteRect) ||
                    !capability.GetEditCapability().HasCapability(EEditCapability.EditPivot))
                    throw new InvalidOperationException("The texture provider does not permit sprite slicing and pivot editing.");
                var names = provider.GetDataProvider<ISpriteNameFileIdDataProvider>();
                if (names == null) throw new InvalidOperationException("Stable sprite names and file IDs are unavailable.");
                var former = provider.GetSpriteRects().ToDictionary(x => x.name, x => x.spriteID);
                var rects = Enumerable.Range(0, e.frameCount).Select(index =>
                {
                    string name = FrameName(e, index);
                    return new SpriteRect
                    {
                        name = name,
                        spriteID = former.TryGetValue(name, out GUID id) ? id : StableGuid(e.id + "/" + name),
                        alignment = SpriteAlignment.Custom,
                        pivot = e.pivot,
                        rect = new Rect((index % e.columns) * e.cellWidth,
                            e.height - (index / e.columns + 1) * e.cellHeight, e.cellWidth, e.cellHeight)
                    };
                }).ToArray();
                provider.SetSpriteRects(rects);
                names.SetNameFileIdPairs(rects.Select(rect => new SpriteNameFileIdPair(rect.name, rect.spriteID)));
                provider.Apply();
            }
            importer.userData = marker;
            importer.SaveAndReimport();
            return true;
        }

        private static Sprite[] ReadSprites(Entry e)
        {
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(e.texture);
            if (texture == null || texture.width != e.width || texture.height != e.height)
                throw new InvalidDataException("Unity resized the approved sprite sheet.");
            var assets = AssetDatabase.LoadAllAssetsAtPath(e.texture).OfType<Sprite>().ToDictionary(s => s.name);
            if (assets.Count != e.frameCount)
                throw new InvalidDataException($"Unity imported {assets.Count}/{e.frameCount} sprites.");
            var sorted = e.frameCount == 1 ? assets.Values.ToArray()
                : Enumerable.Range(0, e.frameCount).Select(i => assets[FrameName(e, i)]).ToArray();
            foreach (var sprite in sorted)
            {
                if (sprite.rect.width != e.cellWidth || sprite.rect.height != e.cellHeight ||
                    !Mathf.Approximately(sprite.pixelsPerUnit, e.ppu) ||
                    (sprite.pivot - Vector2.Scale(e.pivot, new Vector2(e.cellWidth, e.cellHeight))).sqrMagnitude > 0.01f)
                    throw new InvalidDataException("Unity sprite geometry disagrees with approved frame metadata.");
            }
            return sorted;
        }

        private static AnimationClip MakeClip(Entry e, string path, ImportReport report)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null)
            {
                clip = new AnimationClip();
                AssetDatabase.CreateAsset(clip, path);
            }
            clip.frameRate = e.fps;
            var bind = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
            // Unity holds the final sprite key for one sample. A duplicate would add a frame.
            
            var keys = Enumerable.Range(0, e.frameCount).Select(index => new ObjectReferenceKeyframe
            {
                time = index / e.fps,
                value = e.sprites[index]
            }).ToArray();
            AnimationUtility.SetObjectReferenceCurve(clip, bind, keys);
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = e.loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            var animationEvents = e.IsCharacter ? CreateEvents(e, report) : Array.Empty<AnimationEvent>();
            AnimationUtility.SetAnimationEvents(clip, animationEvents);
            report.animationEvents += animationEvents.Length;
            EditorUtility.SetDirty(clip);

            var actualKeys = AnimationUtility.GetObjectReferenceCurve(clip, bind);
            float expectedLength = e.frameCount / e.fps;
            if (actualKeys.Length != keys.Length || !Mathf.Approximately(clip.length, expectedLength))
            {
                var actualSettings = AnimationUtility.GetAnimationClipSettings(clip);
                string times = string.Join(", ", actualKeys.Select(key => key.time.ToString("R", CultureInfo.InvariantCulture)));
                throw new InvalidDataException(FormattableString.Invariant($"{e.id} clip has {actualKeys.Length}/{keys.Length} keys at [{times}], frame rate {clip.frameRate:R}/{e.fps:R}, length {clip.length:R}/{expectedLength:R}, settings range [{actualSettings.startTime:R}, {actualSettings.stopTime:R}]."));
            }
            report.importedAssets.Add(path);
            return clip;
        }

        private static AnimationEvent[] CreateEvents(Entry e, ImportReport report)
        {
            var events = new List<AnimationEvent>();
            var seen = new HashSet<string>();
            void Add(string name, int? frame)
            {
                if (!frame.HasValue || !seen.Add(name)) return;
                if (frame < 1 || frame > e.frameCount)
                {
                    report.omittedEvents.Add($"{e.id}: {name} has an invalid observed frame {frame}.");
                    return;
                }
                events.Add(new AnimationEvent
                {
                    functionName = "OnImportedAnimationEvent",
                    stringParameter = name,
                    intParameter = frame.Value,
                    time = (frame.Value - 1) / e.fps
                });
            }

            var observed = e.metadata["observed_events"] as JObject ?? new JObject();
            int? Frame(params string[] keys)
            {
                foreach (string key in keys)
                {
                    JToken token = observed[key];
                    if (token?.Type == JTokenType.Integer) return token.Value<int>();
                }
                return null;
            }
            int? release = Frame("projectile_spawn", "projectile", "release", "projectile_frame");
            int? hit = Frame("damage", "damage_frame", "ground_impact", "ground_contact", "contact", "impact", "hit");
            int? reload = Frame("reload_done", "reload_complete", "load_complete", "loaded");
            int? end = Frame("finished", "action_end", "end_frame", "complete") ?? e.frameCount;
            if (e.action.Contains("Throw") || e.action.Contains("Fire") || e.action == "RangedShot")
            {
                release ??= e.metadata.Value<int?>("projectile_frame");
                Add("projectile_spawn", release);
                if (!release.HasValue) report.omittedEvents.Add(e.id + ": no verified projectile frame.");
            }
            if (e.action.Contains("Punch") || e.action.Contains("Slam") || e.action == "Attack" || e.action == "MoveAttack")
            {
                string signal = e.character == "Nutcracker_King" && e.action == "GroundSlam" ? "ground_slam" : "damage";
                hit ??= e.metadata.Value<int?>("damage_frame") ?? VerifiedEventFrame(e, signal, report);
                Add(signal, hit);
                if (!hit.HasValue) report.omittedEvents.Add(e.id + ": no verified contact frame.");
            }
            if (e.action.Contains("Reload"))
            {
                reload ??= VerifiedEventFrame(e, "reload_done", report);
                Add("reload_done", reload);
                if (!reload.HasValue) report.omittedEvents.Add(e.id + ": no verified reload completion frame.");
            }
            // Dark optics are a visual cue. Shutdown marks the end of the disabling animation.
            
            if (e.action == "Death") Add("shutdown", end);
            if (!e.loop) Add("action_end", end);
            return events.OrderBy(ev => ev.time).ToArray();
        }

        private static int? VerifiedEventFrame(Entry entry, string signal, ImportReport report)
        {
            if (!VerifiedEvents.TryGetValue(entry.id, out var recorded) || signal != recorded.signal ||
                !StringComparer.OrdinalIgnoreCase.Equals(entry.sourceHash, recorded.sheetHash))
                return null;
            report.repairedMetadataEvents.Add($"{entry.id}: {signal} on frame {recorded.frame}");
            report.repairs++;
            return recorded.frame;
        }

        private static void MakeActor(string character, Entry[] entries, ImportReport report)
        {
            string controllerPath = GeneratedPath + "/Controllers/" + character + ".controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath)
                ?? AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            var machine = controller.layers[0].stateMachine;
            var existing = machine.states.ToDictionary(state => state.state.name, state => state.state);
            var initial = entries.SingleOrDefault(e => e.action == "Idle" && e.direction == "S") ??
                entries.Single(e => e.action == "Idle" && e.direction == "SE");
            var actions = entries.Select(e => e.action).Distinct().OrderBy(e => e == "Idle" ? "" : e).ToArray();
            foreach (var entry in entries)
            {
                if (!existing.TryGetValue(entry.State, out var state))
                    state = machine.AddState(entry.State, new Vector3(220f * Array.IndexOf(Directions, entry.direction),
                        60f * Array.IndexOf(actions, entry.action)));
                state.motion = entry.clip;
                if (entry == initial) machine.defaultState = state;
            }
            EditorUtility.SetDirty(machine);
            EditorUtility.SetDirty(controller);
            report.controllers++;
            report.importedAssets.Add(controllerPath);

            string path = GeneratedPath + "/Prefabs/" + character + ".prefab";
            var existingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var go = existingPrefab == null ? new GameObject(character) : PrefabUtility.LoadPrefabContents(path);
            try
            {
                var renderer = go.GetComponent<SpriteRenderer>();
                if (renderer == null) renderer = go.AddComponent<SpriteRenderer>();
                go.transform.localScale = Vector3.one * ExistingCharacterSceneScale;
                renderer.sprite = initial.sprites[0];
                renderer.flipX = false;
                renderer.spriteSortPoint = SpriteSortPoint.Pivot;
                renderer.sortingOrder = SortingBase;
                var gamePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(OriginalOrbiPath);
                var gameRenderer = gamePrefab != null ? gamePrefab.GetComponent<OrbiWalker>()?.artwork : null;
                if (gameRenderer != null)
                {
                    renderer.sharedMaterial = gameRenderer.sharedMaterial;
                    renderer.sortingLayerID = gameRenderer.sortingLayerID;
                    if (character == "Orbi") renderer.color = gameRenderer.color;
                }
                var animator = go.GetComponent<Animator>();
                if (animator == null) animator = go.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var player = go.GetComponent<DirectionalActor>();
                if (player == null) player = go.AddComponent<DirectionalActor>();
                player.character = character;
                player.animator = animator;
                player.artwork = renderer;
                player.actions = actions;
                player.initialDirection = Direction8.S;
                player.sortByY = true;
                player.sortingBase = SortingBase;
                player.sortingReferenceY = SortingReferenceY;
                player.sortingUnitsPerUnit = 1f;
                player.sortingOrigin = go.transform;
                PrefabUtility.SaveAsPrefabAsset(go, path, out bool success);
                if (!success) throw new IOException("Could not save character prefab.");
            }
            finally
            {
                if (existingPrefab == null) UnityEngine.Object.DestroyImmediate(go);
                else PrefabUtility.UnloadPrefabContents(go);
            }
            report.prefabs++;
            report.importedAssets.Add(path);
        }

        private static void MakeStillPrefab(Entry e, ImportReport report)
        {
            string path = GeneratedPath + "/Auxiliary/Prefabs/" + e.id + ".prefab";
            var former = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var go = former == null ? new GameObject(e.id) : PrefabUtility.LoadPrefabContents(path);
            try
            {
                var renderer = go.GetComponent<SpriteRenderer>();
                if (renderer == null) renderer = go.AddComponent<SpriteRenderer>();
                renderer.sprite = e.sprites[0];
                renderer.spriteSortPoint = SpriteSortPoint.Pivot;
                if (e.clip != null)
                {
                    var animator = go.GetComponent<Animator>();
                if (animator == null) animator = go.AddComponent<Animator>();
                    animator.runtimeAnimatorController = MakeAuxiliaryController(e, report);
                    animator.applyRootMotion = false;
                }
                PrefabUtility.SaveAsPrefabAsset(go, path, out bool success);
                if (!success) throw new IOException("Could not save prop prefab.");
                report.importedAssets.Add(path);
            }
            finally
            {
                if (former == null) UnityEngine.Object.DestroyImmediate(go);
                else PrefabUtility.UnloadPrefabContents(go);
            }
        }

        private static AnimatorController MakeAuxiliaryController(Entry entry, ImportReport report)
        {
            string path = GeneratedPath + "/Auxiliary/Controllers/" + entry.id + ".controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path)
                ?? AnimatorController.CreateAnimatorControllerAtPath(path);
            var machine = controller.layers[0].stateMachine;
            var animation = machine.states.Select(state => state.state).FirstOrDefault(state => state.name == "Play")
                ?? machine.AddState("Play");
            animation.motion = entry.clip;
            if (entry.kind == "interactive")
            {
                var ready = machine.states.Select(state => state.state).FirstOrDefault(state => state.name == "Ready")
                    ?? machine.AddState("Ready");
                machine.defaultState = ready;
            }
            else machine.defaultState = animation;
            EditorUtility.SetDirty(machine);
            EditorUtility.SetDirty(controller);
            report.auxiliaryControllers++;
            report.importedAssets.Add(path);
            return controller;
        }

        private static void MakeIconAtlas(IEnumerable<Entry> entries, ImportReport report)
        {
            if (!entries.Any()) return;
            if (EditorSettings.spritePackerMode == SpritePackerMode.Disabled)
            {
                report.sourceWarnings.Add("Sprite packing is disabled. The UI icon atlas was skipped.");
                return;
            }
            string path = GeneratedPath + "/Auxiliary/Atlases/GameeIcons.spriteatlasv2";
            if (!File.Exists(path))
            {
                var folder = AssetDatabase.LoadAssetAtPath<DefaultAsset>(GeneratedPath + "/Auxiliary/Textures/icon");
                if (folder == null) throw new InvalidOperationException("Generated icon folder was not found.");
                var atlas = new SpriteAtlasAsset();
                atlas.Add(new UnityEngine.Object[] { folder });
                SpriteAtlasAsset.Save(atlas, path);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }
            var importer = AssetImporter.GetAtPath(path) as SpriteAtlasImporter;
            if (importer == null) throw new InvalidOperationException("Unity could not import the UI Sprite Atlas V2.");
            var packing = importer.packingSettings;
            var texture = importer.textureSettings;
            if (packing.enableRotation || !packing.enableTightPacking || texture.generateMipMaps ||
                texture.filterMode != FilterMode.Point || importer.includeInBuild)
            {
                packing.enableRotation = false;
                packing.enableTightPacking = true;
                importer.packingSettings = packing;
                texture.generateMipMaps = false;
                texture.filterMode = FilterMode.Point;
                importer.textureSettings = texture;
                // Preview this UI atlas without including it in the player.
                importer.includeInBuild = false;
                importer.SaveAndReimport();
            }
            report.spriteAtlases++;
            report.importedAssets.Add(path);
        }

        private static string FrameName(Entry e, int i) => Path.GetFileNameWithoutExtension(e.texture) + "_" + (i + 1).ToString("D3");
        private static GUID StableGuid(string source)
        {
            using var sha = SHA256.Create();
            var hex = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(source))).Replace("-", "").ToLowerInvariant();
            return new GUID(hex.Substring(0, 32));
        }

        private static bool EqualBytes(string a, string b) =>
            new FileInfo(a).Length == new FileInfo(b).Length && HashFile(a) == HashFile(b);

        private static string HashFile(string file)
        {
            using var input = File.OpenRead(file);
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
        }

        private static void EnsureFolders(string project, params string[] paths)
        {
            foreach (string path in paths) Directory.CreateDirectory(Path.Combine(project, path));
        }

        private static string SafeName(string value)
        {
            if (string.IsNullOrEmpty(value) || value == "." || value == ".." ||
                value.Any(ch => !char.IsLetterOrDigit(ch) && ch != '_' && ch != '.'))
                throw new InvalidDataException("Invalid inventory name: " + value);
            return value;
        }

        private static string SourcePath(string root, string relative)
        {
            if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative))
                throw new InvalidDataException("Invalid asset source path: " + relative);
            root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string path = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!path.StartsWith(root, StringComparison.Ordinal))
                throw new InvalidDataException("Invalid asset source path: " + relative);
            return path;
        }

        private static void ReadPngHeader(string path, out int width, out int height)
        {
            using var reader = new BinaryReader(File.OpenRead(path));
            var header = reader.ReadBytes(33);
            if (header.Length != 33 || !header.Take(8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ||
                Encoding.ASCII.GetString(header, 12, 4) != "IHDR")
                throw new InvalidDataException("Missing or damaged PNG header.");
            width = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
            height = (header[20] << 24) | (header[21] << 16) | (header[22] << 8) | header[23];
            if (width < 1 || height < 1 || width > 8192 || height > 8192)
                throw new InvalidDataException("PNG dimensions are unsupported.");
        }

        private static IEnumerable<Dictionary<string, string>> ReadCsv(string path)
        {
            using var input = new StreamReader(path);
            var header = ReadCsvRow(input);
            if (header == null) throw new InvalidDataException("Production inventory is empty.");
            string[] fields;
            while ((fields = ReadCsvRow(input)) != null)
            {
                if (fields.Length == 1 && fields[0] == "") continue;
                if (fields.Length != header.Length) throw new InvalidDataException("Malformed production inventory row.");
                yield return header.Select((key, index) => (key, index)).ToDictionary(p => p.key, p => fields[p.index]);
            }
        }

        private static string[] ReadCsvRow(TextReader input)
        {
            if (input.Peek() == -1) return null;
            var fields = new List<string>();
            var field = new StringBuilder();
            bool quoted = false;
            for (int code = input.Read(); code != -1; code = input.Read())
            {
                char ch = (char)code;
                if (ch == '"')
                {
                    if (quoted && input.Peek() == '"') { input.Read(); field.Append('"'); }
                    else quoted = !quoted;
                }
                else if (!quoted && ch == ',')
                {
                    fields.Add(field.ToString());
                    field.Clear();
                }
                else if (!quoted && (ch == '\r' || ch == '\n'))
                {
                    if (ch == '\r' && input.Peek() == '\n') input.Read();
                    break;
                }
                else field.Append(ch);
            }
            fields.Add(field.ToString());
            return fields.ToArray();
        }
    }
}
