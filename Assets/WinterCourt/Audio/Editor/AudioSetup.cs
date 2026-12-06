using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace WinterCourtAudio
{
    public static class AudioSetup
    {
        const string Root = "Assets/WinterCourt/Audio";
        const string ManifestPath = Root + "/Editor/AUDIO_MANIFEST.csv";
        const string MixerPath = Root + "/WinterCourt.mixer";
        const string BankPath = Root + "/Resources/WinterCourtAudioBank.asset";
        const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        [MenuItem("WinterCourt/Audio/Sync Verified Audio Pack")]
        public static void Sync()
        {
            var rows = ReadManifest();
            foreach (var row in rows)
                if (!File.Exists(ClipPath(row)))
                    throw new FileNotFoundException("Verified audio file is missing", ClipPath(row));

            AssetDatabase.Refresh();
            AudioMixer mixer = SyncMixer();
            var cues = new Dictionary<string, AudioBank.Cue>(StringComparer.Ordinal);
            var variants = new Dictionary<string, List<AudioBank.Variant>>(StringComparer.Ordinal);
            int webFallbacks = 0;
            foreach (var row in rows)
            {
                string path = ClipPath(row);
                string stem = Path.GetFileNameWithoutExtension(path);
                string category = row["Category"];
                AudioBus bus = Bus(category);
                bool loop = row["Loop"] == "Yes";
                var clip = ConfigureClip(path, bus, loop, out bool webFallback);
                if (webFallback) webFallbacks++;
                if (!AvailableInBuild(category, stem)) continue;
                string id = stem.StartsWith("orbi_footstep_snow_", StringComparison.Ordinal) ? "orbi_footstep_snow" :
                    stem.StartsWith("orbi_snowball_throw_", StringComparison.Ordinal) ? "orbi_snowball_throw" : stem;
                if (!cues.ContainsKey(id))
                {
                    cues.Add(id, new AudioBank.Cue
                    {
                        id = id,
                        bus = bus,
                        loop = loop,
                        positional = bus == AudioBus.Enemies || bus == AudioBus.Boss || category is "Projectiles" or "Loot",
                        voiceLimit = Limit(id, bus)
                    });
                    variants.Add(id, new List<AudioBank.Variant>());
                }

                variants[id].Add(new AudioBank.Variant
                {
                    clip = clip,
                    gain = ParseNumber(row["Recommended Unity volume"]),
                    pitchRange = ParsePitch(row["Recommended pitch variation"])
                });
            }

            foreach (var entry in cues)
                entry.Value.variants = variants[entry.Key].ToArray();
            AddMovementAndChargeCues(cues);

            if (!AssetDatabase.IsValidFolder(Root + "/Resources"))
                AssetDatabase.CreateFolder(Root, "Resources");
            var bank = AssetDatabase.LoadAssetAtPath<AudioBank>(BankPath);
            if (bank == null)
            {
                bank = ScriptableObject.CreateInstance<AudioBank>();
                AssetDatabase.CreateAsset(bank, BankPath);
            }
            bank.mixer = mixer;
            bank.cues = cues.Values.OrderBy(x => x.id, StringComparer.Ordinal).ToArray();
            EditorUtility.SetDirty(bank);
            AssetDatabase.SaveAssets();
            Debug.Log($"WinterCourt audio sync verified {rows.Count} clips, {bank.cues.Length} cues and {Enum.GetValues(typeof(AudioBus)).Length} mixer groups.");
            if (webFallbacks != 0)
                Debug.Log($"WinterCourt audio used Unity's automatic Web codec for {webFallbacks} clips with supported default load types.");
        }

        static void AddMovementAndChargeCues(Dictionary<string, AudioBank.Cue> cues)
        {
            AddAlias("orbi_sprint_step", "orbi_footstep_snow", 0.77f, 1.12f, 1.20f);
            AddAlias("orbi_stamina_low", "ui_error", 0.57f, 0.88f, 0.93f);
            AddAlias("snowball_charge_begin", "orbi_snowball_ready", 0.24f, 0.82f, 0.90f);
            AddAlias("snowball_charge_full", "ui_upgrade_purchase", 0.50f, 1.17f, 1.23f);
            AddAlias("snowball_power_throw", "orbi_snowball_throw", 0.91f, 0.83f, 0.90f);
            AddAlias("snowball_stone_impact", "snowball_heavy_impact", 0.94f, 0.88f, 0.94f);

            var countdown = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Clips/UI/wave_countdown.wav");
            if (countdown != null && !cues.ContainsKey("wave_countdown"))
            {
                cues.Add("wave_countdown", new AudioBank.Cue
                {
                    id = "wave_countdown",
                    bus = AudioBus.UI,
                    voiceLimit = 1,
                    variants = new[] { new AudioBank.Variant { clip = countdown, gain = 0.45f } }
                });
            }

            void AddAlias(string id, string reference, float gain, float low, float high)
            {
                if (cues.ContainsKey(id)) return;
                AudioBank.Cue source = cues[reference];
                cues.Add(id, new AudioBank.Cue
                {
                    id = id,
                    bus = source.bus,
                    positional = source.positional,
                    voiceLimit = source.voiceLimit,
                    variants = Array.ConvertAll(source.variants, original => new AudioBank.Variant
                    {
                        clip = original.clip,
                        gain = gain,
                        pitchRange = new Vector2(low, high)
                    })
                });
            }
        }

        static AudioClip ConfigureClip(string path, AudioBus bus, bool loop, out bool webFallback)
        {
            if (AssetImporter.GetAtPath(path) is not AudioImporter importer)
                throw new InvalidDataException("Unity did not recognize audio at " + path);

            bool longTrack = bus == AudioBus.Music || bus == AudioBus.Ambient;
            var desired = importer.defaultSampleSettings;
            desired.loadType = longTrack ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            desired.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            desired.compressionFormat = longTrack ? AudioCompressionFormat.Vorbis :
                loop ? AudioCompressionFormat.PCM : AudioCompressionFormat.ADPCM;
            desired.quality = longTrack ? 0.65f : 1f;
            desired.preloadAudioData = !longTrack;
            var web = desired;
            web.loadType = longTrack ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            web.compressionFormat = AudioCompressionFormat.AAC;
            web.preloadAudioData = !longTrack;

            // When Unity rejects the Web override, both default load types still work.
            
            
            bool webMatches = importer.ContainsSampleSettingsOverride(BuildTargetGroup.WebGL) &&
                Matches(importer.GetOverrideSampleSettings(BuildTargetGroup.WebGL), web);
            bool webUpdated = !webMatches && importer.SetOverrideSampleSettings(BuildTargetGroup.WebGL, web);
            webFallback = !webMatches && !webUpdated;
            if (webFallback && longTrack)
                desired.loadType = AudioClipLoadType.CompressedInMemory;

            bool changed = webUpdated;
            if (!Matches(importer.defaultSampleSettings, desired))
            {
                importer.defaultSampleSettings = desired;
                changed = true;
            }
            if (importer.loadInBackground != longTrack)
            {
                importer.loadInBackground = longTrack;
                changed = true;
            }
            if (changed)
                importer.SaveAndReimport();

            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null || clip.length <= 0 || clip.samples <= 0)
                throw new InvalidDataException("Unity could not import audio " + path);
            return clip;
        }

        static bool Matches(AudioImporterSampleSettings left, AudioImporterSampleSettings right) =>
            left.loadType == right.loadType && left.sampleRateSetting == right.sampleRateSetting &&
            left.compressionFormat == right.compressionFormat && Mathf.Approximately(left.quality, right.quality) &&
            left.preloadAudioData == right.preloadAudioData;

        static AudioMixer SyncMixer()
        {
            // Unity exposes mixer creation and group editing only through internal editor APIs.
            
            const string ns = "UnityEditor.Audio.";
            Assembly editor = typeof(Editor).Assembly;
            Type type = editor.GetType(ns + "AudioMixerController", throwOnError: true);
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            if (mixer == null)
                mixer = (AudioMixer)type.GetMethod("CreateMixerControllerAtPath", Members).Invoke(null, new object[] { MixerPath });

            object master = type.GetProperty("masterGroup", Members).GetValue(mixer);
            var groupType = master.GetType();
            var children = groupType.GetProperty("children", Members);
            var volumeGuid = groupType.GetMethod("GetGUIDForVolume", Members);
            var exposed = type.GetProperty("exposedParameters", Members);
            Type parameterType = exposed.PropertyType.GetElementType();
            FieldInfo guidField = parameterType.GetField("guid", Members);
            FieldInfo nameField = parameterType.GetField("name", Members);
            var parameters = ((Array)exposed.GetValue(mixer)).Cast<object>().ToList();
            var appliedGroups = new List<object>();
            var viewsProperty = type.GetProperty("views", Members);
            var views = (Array)viewsProperty.GetValue(mixer);
            int currentView = (int)type.GetProperty("currentViewIndex", Members).GetValue(mixer);
            bool hasCurrentView = currentView >= 0 && currentView < views.Length;
            var knownGroups = AssetDatabase.LoadAllAssetsAtPath(MixerPath).OfType<AudioMixerGroup>().ToArray();

            foreach (AudioBus bus in Enum.GetValues(typeof(AudioBus)))
            {
                object group = master;
                if (bus != AudioBus.Master)
                {
                    group = ((Array)children.GetValue(master)).Cast<AudioMixerGroup>()
                        .FirstOrDefault(x => x.name == bus.ToString());
                    if (group == null)
                    {
                        group = knownGroups.FirstOrDefault(x => x.name == bus.ToString()) ??
                            type.GetMethod("CreateNewGroup", Members).Invoke(mixer, new object[] { bus.ToString(), false });
                        type.GetMethod("AddChildToParent", Members).Invoke(mixer, new[] { group, master });
                        if (hasCurrentView)
                            type.GetMethod("AddGroupToCurrentView", Members).Invoke(mixer, new[] { group });
                    }
                }
                appliedGroups.Add(group);
                object guid = volumeGuid.Invoke(group, null);
                string name = bus + "Volume";
                int index = parameters.FindIndex(x => Equals(guidField.GetValue(x), guid));
                if (index < 0)
                {
                    object parameter = Activator.CreateInstance(parameterType);
                    guidField.SetValue(parameter, guid);
                    nameField.SetValue(parameter, name);
                    parameters.Add(parameter);
                }
                else
                {
                    object parameter = parameters[index];
                    nameField.SetValue(parameter, name);
                    parameters[index] = parameter;
                }
            }

            Array result = Array.CreateInstance(parameterType, parameters.Count);
            for (int index = 0; index < parameters.Count; index++)
                result.SetValue(parameters[index], index);
            exposed.SetValue(mixer, result);
            if (!hasCurrentView)
            {
                Type viewType = viewsProperty.PropertyType.GetElementType();
                object view = Activator.CreateInstance(viewType);
                PropertyInfo groupId = groupType.GetProperty("groupID", Members);
                Array identifiers = Array.CreateInstance(groupId.PropertyType, appliedGroups.Count);
                for (int index = 0; index < appliedGroups.Count; index++)
                    identifiers.SetValue(groupId.GetValue(appliedGroups[index]), index);
                viewType.GetFields(Members).Single(x => x.FieldType == identifiers.GetType()).SetValue(view, identifiers);
                viewType.GetFields(Members).Single(x => x.FieldType == typeof(string)).SetValue(view, "All Groups");
                Array defaultView = Array.CreateInstance(viewType, 1);
                defaultView.SetValue(view, 0);
                viewsProperty.SetValue(mixer, defaultView);
                type.GetProperty("currentViewIndex", Members).SetValue(mixer, 0);
            }
            EditorUtility.SetDirty(mixer);
            EditorUtility.SetDirty((AudioMixerGroup)master);
            AssetDatabase.SaveAssets();

            foreach (AudioBus bus in Enum.GetValues(typeof(AudioBus)))
            {
                string groupPath = bus == AudioBus.Master ? "Master" : "Master/" + bus;
                if (mixer.FindMatchingGroups(groupPath).Length == 0 || !mixer.GetFloat(bus + "Volume", out _))
                    throw new InvalidDataException("Mixer group or exposed gain could not be verified for " + bus);
            }
            return mixer;
        }

        static string ClipPath(Dictionary<string, string> row) => Root + "/Clips/" + row["Relative path"];

        static List<Dictionary<string, string>> ReadManifest()
        {
            var lines = File.ReadAllLines(ManifestPath);
            var headers = SplitCsv(lines[0]);
            var result = new List<Dictionary<string, string>>();
            var paths = new HashSet<string>(StringComparer.Ordinal);
            for (int index = 1; index < lines.Length; index++)
            {
                if (string.IsNullOrWhiteSpace(lines[index])) continue;
                var cells = SplitCsv(lines[index]);
                if (cells.Length != headers.Length)
                    throw new InvalidDataException("Malformed audio manifest row " + (index + 1).ToString(Invariant));
                var row = new Dictionary<string, string>(StringComparer.Ordinal);
                for (int column = 0; column < cells.Length; column++)
                    row.Add(headers[column], cells[column]);
                if (!paths.Add(row["Relative path"]))
                    throw new InvalidDataException("Duplicate audio " + row["Relative path"]);
                result.Add(row);
            }
            return result;
        }

        static string[] SplitCsv(string line) => Regex.Split(line, ",(?=(?:[^\"]*\"[^\"]*\")*[^\"]*$)")
            .Select(cell => cell.Length >= 2 && cell[0] == '"' ? cell.Substring(1, cell.Length - 2).Replace("\"\"", "\"") : cell)
            .ToArray();

        static bool AvailableInBuild(string category, string stem) => category switch
        {
            "Loot" => stem is "chest_drop" or "chest_common_open" or "chest_rare_open" or "chest_legendary_open"
                or "currency_pickup" or "item_pickup" or "upgrade_received" or "door_open",
            "Projectiles" => stem != "snowball_snow_scatter",
            _ => true
        };

        static AudioBus Bus(string category) => category switch
        {
            "Music" => AudioBus.Music,
            "Ambient" => AudioBus.Ambient,
            "Player" or "Projectiles" => AudioBus.Player,
            "Enemies" => AudioBus.Enemies,
            "Boss" => AudioBus.Boss,
            "Loot" or "UI" => AudioBus.UI,
            _ => throw new InvalidDataException("Unknown audio category " + category)
        };

        static int Limit(string cue, AudioBus bus) => cue switch
        {
            "enemy_wheel_movement_loop" or "enemy_footstep_light" or "enemy_footstep_heavy" => 3,
            "enemy_armor_hit" or "snowball_hit_metal" or "snowball_hit_wall" => 3,
            _ => bus == AudioBus.Boss ? 1 : 2
        };

        static Vector2 ParsePitch(string value)
        {
            var limits = value.Split('–');
            float minimum = ParseNumber(limits[0]);
            return new Vector2(minimum, limits.Length > 1 ? ParseNumber(limits[1]) : minimum);
        }

        static float ParseNumber(string value) => float.Parse(value, NumberStyles.Float, Invariant);
    }
}
