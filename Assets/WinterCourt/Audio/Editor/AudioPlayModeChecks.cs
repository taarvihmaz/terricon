using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace WinterCourtAudio
{
    [InitializeOnLoad]
    public static class AudioPlayModeChecks
    {
        const string PendingKey = "WinterCourt.Audio.CheckPending";
        const string QuitKey = "WinterCourt.Audio.CheckExit";
        const string PrefPrefix = "WinterCourt.Audio.";
        static readonly Dictionary<AudioBus, float> savedVolumes = new Dictionary<AudioBus, float>();
        static readonly Dictionary<AudioBus, float?> savedPreferences = new Dictionary<AudioBus, float?>();
        static GameAudio audio;
        static string startingMusic;
        static double deadline;
        static double earliestStart;
        static int step;

        static AudioPlayModeChecks()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            if (SessionState.GetBool(PendingKey, false) && EditorApplication.isPlaying)
                StartChecks();
        }

        [MenuItem("WinterCourt/Audio/Run Audio Play Mode Checks")]
        public static void Run()
        {
            if (SessionState.GetBool(PendingKey, false)) return;
            SessionState.SetBool(PendingKey, true);
            SessionState.SetBool(QuitKey, !EditorApplication.isPlaying);
            if (EditorApplication.isPlaying) StartChecks();
            else EditorApplication.EnterPlaymode();
        }

        static void OnPlayModeChanged(PlayModeStateChange phase)
        {
            if (phase == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(PendingKey, false))
                StartChecks();
            if (phase == PlayModeStateChange.ExitingPlayMode && SessionState.GetBool(PendingKey, false))
                Finish("audio checks were stopped before completion");
        }

        static void StartChecks()
        {
            EditorApplication.update -= UpdateChecks;
            EditorApplication.update += UpdateChecks;
            step = 0;
            earliestStart = EditorApplication.timeSinceStartup + 0.15;
            deadline = earliestStart + 15;
        }

        static void UpdateChecks()
        {
            try
            {
                double now = EditorApplication.timeSinceStartup;
                switch (step)
                {
                    case 0:
                        if (now < earliestStart) return;
                        audio = GameAudio.Instance;
                        if (audio == null)
                        {
                            Require(now < deadline, "audio service did not start");
                            return;
                        }
                        startingMusic = audio.CurrentMusicCue;
                        VerifyBank();
                        VerifyMixer();
                        VerifyVoicePressure();
                        Require(audio.SetMusic("music_combat_loop", 0.1f), "combat music was declined");
                        deadline = now + 0.7;
                        step++;
                        break;

                    case 1:
                        if (now < deadline) return;
                        Require(audio.PlayingMusicSources == 1, "combat track did not become the only active source");
                        Require(audio.SetMusic("music_boss_loop", 0.6f), "boss music was declined");
                        Require(audio.CurrentMusicCue == "music_boss_loop", "current music cue did not update");
                        deadline = now + 0.4;
                        step++;
                        break;

                    case 2:
                        if (audio.PlayingMusicSources < 2 && now < deadline) return;
                        Require(audio.PlayingMusicSources == 2, "outgoing/incoming music did not overlap during the fade");
                        deadline = now + 1.0;
                        step++;
                        break;

                    case 3:
                        if (now < deadline) return;
                        Require(audio.PlayingMusicSources == 1, "outgoing music continued to play after the fade");
                        Require(audio.SetMusic("music_victory", 0.15f), "victory music was declined");
                        deadline = now + 0.7;
                        step++;
                        break;

                    case 4:
                        if (now < deadline) return;
                        Require(audio.PlayingMusicSources == 1 && audio.CurrentMusicCue == "music_victory", "victory stinger did not replace boss score");
                        Require(audio.SetMusic("music_defeat", 0.15f), "defeat music was declined");
                        deadline = now + 0.7;
                        step++;
                        break;

                    case 5:
                        if (now < deadline) return;
                        Require(audio.PlayingMusicSources == 1 && audio.CurrentMusicCue == "music_defeat", "defeat stinger did not replace score");
                        Finish(null);
                        break;
                }
            }
            catch (Exception e)
            {
                Finish(e.Message);
            }
        }

        static void VerifyBank()
        {
            var bank = Resources.Load<AudioBank>(GameAudio.BankResource);
            Require(bank != null && bank.mixer != null, "generated mixer or bank is missing");
            Require(bank.cues.Length == audio.CueCount, "runtime bank has duplicate or invalid cues");
            Require(bank.cues.All(x => x.variants.Length > 0 && x.variants.All(v => v.clip != null && v.clip.samples > 0)),
                "bank contains missing or empty clip references");
            foreach (string clip in new[]
            {
                "orbi_footstep_snow", "orbi_snowball_throw", "enemy_snow_cannon_fire", "enemy_wheel_movement_loop",
                "snowman_activation", "boss_activation", "boss_attack_windup", "boss_power_punch", "boss_ground_slam",
                "boss_shockwave", "boss_ranged_charge", "boss_ranged_attack", "boss_phase_transition", "boss_shutdown",
                "music_main_menu_loop", "ambient_industrial_hum_loop", "ambient_winter_wind_loop"
            })
                Require(audio.HasCue(clip), "required real cue missing " + clip);
            Require(bank.cues.Single(x => x.id == "orbi_footstep_snow").variants.Length == 4, "four snow step variants missing");
            Require(bank.cues.Single(x => x.id == "orbi_snowball_throw").variants.Length == 3, "three throw variants missing");
            Debug.Log($"WinterCourt Audio QA bank {bank.cues.Length} cues / {bank.cues.Sum(x => x.variants.Length)} bound variants.");
        }

        static void VerifyMixer()
        {
            Require(audio.Mixer != null, "audio mixer did not load");
            foreach (AudioBus bus in Enum.GetValues(typeof(AudioBus)))
            {
                string key = PrefPrefix + bus;
                savedVolumes[bus] = audio.GetVolume(bus);
                savedPreferences[bus] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetFloat(key) : null;
                string path = bus == AudioBus.Master ? "Master" : "Master/" + bus;
                Require(audio.Mixer.FindMatchingGroups(path).Count(group => group.name == bus.ToString()) == 1,
                    "mixer routing is missing or duplicated " + path);
                audio.SetVolume(bus, 0.3f, persist: true);
                Require(Mathf.Approximately(audio.GetVolume(bus), 0.3f) && Mathf.Approximately(PlayerPrefs.GetFloat(key), 0.3f),
                    "volume setting was not saved " + bus);
                Require(audio.Mixer.GetFloat(bus + "Volume", out float db) && Mathf.Abs(db - 20f * Mathf.Log10(0.3f)) < 0.03f,
                    "mixer gain did not update " + bus);
                audio.SetVolume(bus, 0.6f + 0.04f * (int)bus, persist: false);
                Require(Mathf.Approximately(PlayerPrefs.GetFloat(key), 0.3f), "temporary mix overwrote preference " + bus);
            }
            Require(Mathf.Approximately(audio.GetVolume(AudioBus.Music), 0.64f) &&
                Mathf.Approximately(audio.GetVolume(AudioBus.Player), 0.68f), "buses did not retain their individual settings");
        }

        static void VerifyVoicePressure()
        {
            const string steps = "orbi_footstep_snow";
            var player = UnityEngine.Object.FindAnyObjectByType<OrbiWalker>();
            Vector3 position = player != null ? player.transform.position :
                Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            int accepted = 0;
            for (int i = 0; i < 40; i++)
                if (audio.Play(steps, position))
                    accepted++;
            Require(accepted == 2 && audio.CountActiveVoices(steps) == 2, "footstep limiter did not cap forty requests at two voices");

            var bank = Resources.Load<AudioBank>(GameAudio.BankResource);
            for (int i = 0; i < 4; i++)
                foreach (var cue in bank.cues)
                    if (!cue.loop && cue.bus != AudioBus.Boss && cue.bus != AudioBus.UI)
                        audio.Play(cue.id, position);
            Require(audio.ActiveVoiceCount == GameAudio.VoiceLimit, "pressure test did not reach the shared source limit");
            Require(audio.Play("boss_ground_slam", position), "heavy boss warning could not preempt an overloaded mixer");
            Require(audio.ActiveVoiceCount <= GameAudio.VoiceLimit, "shared mixer voice limit was exceeded");
        }

        static void Finish(string failure)
        {
            EditorApplication.update -= UpdateChecks;
            if (audio != null)
            {
                audio.SetMusic(startingMusic, 0.15f);
                foreach (var entry in savedVolumes)
                    audio.SetVolume(entry.Key, entry.Value, persist: false);
            }
            foreach (var entry in savedPreferences)
            {
                string key = PrefPrefix + entry.Key;
                if (entry.Value.HasValue) PlayerPrefs.SetFloat(key, entry.Value.Value);
                else PlayerPrefs.DeleteKey(key);
            }
            if (savedPreferences.Count != 0) PlayerPrefs.Save();
            savedPreferences.Clear();
            savedVolumes.Clear();

            bool quit = SessionState.GetBool(QuitKey, false);
            SessionState.EraseBool(PendingKey);
            SessionState.EraseBool(QuitKey);
            if (failure == null)
                Debug.Log("WinterCourt Audio QA PASS. Real clip references, seven gains, persistence, per-cue/global limits, priority, and combat/boss/result fades.");
            else
                Debug.LogError("WinterCourt Audio QA FAIL. " + failure);
            if (quit && EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
