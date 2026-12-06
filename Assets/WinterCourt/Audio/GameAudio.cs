using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace WinterCourtAudio
{
    [DisallowMultipleComponent, DefaultExecutionOrder(-100)]
    public sealed class GameAudio : MonoBehaviour
    {
        public const string BankResource = "WinterCourtAudioBank";
        public const int VoiceLimit = 24;
        const float MusicMix = 0.48f;
        const float AmbientMix = 0.30f;
        const float MuteDb = -80f;
        const string VolumePrefix = "WinterCourt.Audio.";

        sealed class Voice
        {
            public AudioSource source;
            public AudioBank.Cue cue;
            public Transform follow;
            public Vector3 position;
            public float gain;
        }

        readonly Dictionary<string, AudioBank.Cue> cues = new Dictionary<string, AudioBank.Cue>(StringComparer.Ordinal);
        readonly AudioMixerGroup[] groups = new AudioMixerGroup[7];
        readonly float[] volumes = new float[7];
        readonly bool[] mixerControls = new bool[7];
        readonly Voice[] voices = new Voice[VoiceLimit];
        readonly AudioSource[] music = new AudioSource[2];
        readonly AudioSource[] ambient = new AudioSource[2];
        readonly float[] fadeFrom = new float[2];
        readonly float[] musicLevel = new float[2];
        readonly System.Random random = new System.Random();

        WinterCourtAudioEvents events;
        int targetMusic = -1;
        float targetMusicLevel;
        float fadeDuration;
        float fadeElapsed;
        bool initialized;

        public static GameAudio Instance { get; private set; }
        public AudioMixer Mixer { get; private set; }
        public int CueCount => cues.Count;
        public string CurrentMusicCue { get; private set; }
        public int PlayingMusicSources => (music[0] != null && music[0].isPlaying ? 1 : 0) +
            (music[1] != null && music[1].isPlaying ? 1 : 0);
        public int ActiveVoiceCount => CountActiveVoices(null);
        public event Action<string, AudioBus> CuePlayed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSingleton() => Instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            if (Instance == null)
                new GameObject("WinterCourt Audio").AddComponent<GameAudio>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            AudioBank bank = Resources.Load<AudioBank>(BankResource);
            Mixer = bank != null ? bank.mixer : null;
            if (bank != null)
                foreach (AudioBank.Cue cue in bank.cues)
                    if (cue != null && !string.IsNullOrEmpty(cue.id) && cue.variants.Length != 0)
                        cues[cue.id] = cue;

            for (int i = 0; i < volumes.Length; i++)
            {
                AudioBus bus = (AudioBus)i;
                volumes[i] = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumePrefix + bus, 1f));
                if (Mixer == null) continue;
                var matches = Mixer.FindMatchingGroups(bus == AudioBus.Master ? "Master" : "Master/" + bus);
                foreach (var match in matches)
                {
                    if (match.name != bus.ToString()) continue;
                    groups[i] = match;
                    break;
                }
            }
            for (int i = 0; i < music.Length; i++)
            {
                music[i] = MakeSource(AudioBus.Music);
                ambient[i] = MakeSource(AudioBus.Ambient);
            }

            events = new WinterCourtAudioEvents(this);
        }

        void Start()
        {
            if (Instance != this) return;
            // Mixer.SetFloat is supported after Awake.
            initialized = true;
            for (int i = 0; i < volumes.Length; i++)
                ApplyVolume((AudioBus)i);
            events.Start();
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            events?.Dispose();
            Instance = null;
        }

        void LateUpdate()
        {
            if (!initialized || Instance != this) return;
            events?.Tick();
            UpdateMusic();
            UpdateVoices();
        }

        AudioSource MakeSource(AudioBus bus)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            source.outputAudioMixerGroup = groups[(int)bus];
            return source;
        }

        public bool HasCue(string cue) => !string.IsNullOrEmpty(cue) && cues.ContainsKey(cue);

        public float GetVolume(AudioBus bus) => volumes[(int)bus];

        public void SetVolume(AudioBus bus, float value, bool persist = true)
        {
            if (float.IsNaN(value)) return;
            float volume = Mathf.Clamp01(value);
            volumes[(int)bus] = volume;
            if (persist)
            {
                PlayerPrefs.SetFloat(VolumePrefix + bus, volume);
                PlayerPrefs.Save();
            }
            if (initialized)
                ApplyVolume(bus);
        }

        void ApplyVolume(AudioBus bus)
        {
            float gain = volumes[(int)bus];
            mixerControls[(int)bus] = Mixer != null && groups[(int)bus] != null &&
                Mixer.SetFloat(bus + "Volume", gain <= 0.0001f ? MuteDb : 20f * Mathf.Log10(gain));
        }

        float BusFallback(AudioBus bus)
        {
            float gain = mixerControls[(int)bus] ? 1f : volumes[(int)bus];
            if (bus != AudioBus.Master && (!mixerControls[(int)AudioBus.Master] || groups[(int)bus] == null))
                gain *= volumes[(int)AudioBus.Master];
            return gain;
        }

        public int CountActiveVoices(string cue)
        {
            int count = 0;
            foreach (Voice voice in voices)
                if (voice?.cue != null && voice.source.isPlaying && (cue == null || voice.cue.id == cue))
                    count++;
            return count;
        }

        public bool Play(string cue, Vector3 position) => PlayVoice(cue, position, null);

        internal void SetLoop(string cue, Transform source, bool playing)
        {
            foreach (Voice voice in voices)
            {
                if (voice?.cue == null || voice.follow != source || voice.cue.id != cue) continue;
                if (!playing)
                    Clear(voice);
                else if (!voice.source.isPlaying)
                    break;
                return;
            }

            if (playing && source != null)
                PlayVoice(cue, source.position, source);
        }

        bool PlayVoice(string id, Vector3 position, Transform follow)
        {
            if (string.IsNullOrEmpty(id) || !cues.TryGetValue(id, out var cue) || cue.bus == AudioBus.Music ||
                cue.bus == AudioBus.Ambient || cue.loop != (follow != null))
                return false;

            Vector2 difference = (Vector2)position - events.ListenerPosition;
            if (cue.positional && difference.sqrMagnitude >= 22f * 22f)
                return false;

            int count = 0;
            int slot = -1;
            int weakest = -1;
            for (int i = 0; i < voices.Length; i++)
            {
                Voice voice = voices[i];
                if (voice?.cue == null || !voice.source.isPlaying)
                {
                    if (slot < 0) slot = i;
                    continue;
                }

                if (voice.cue == cue) count++;
                if (Priority(voice.cue) >= Priority(cue)) continue;
                if (weakest < 0 || Priority(voice.cue) < Priority(voices[weakest].cue))
                    weakest = i;
            }
            if (count >= cue.voiceLimit || (slot < 0 && weakest < 0)) return false;
            if (slot < 0) slot = weakest;
            AudioBank.Variant variant = Pick(cue);
            if (variant.clip == null) return false;

            Voice chosen = voices[slot];
            if (chosen == null)
            {
                chosen = new Voice { source = MakeSource(cue.bus) };
                voices[slot] = chosen;
            }
            else if (chosen.source.isPlaying)
            {
                chosen.source.Stop();
            }
            chosen.cue = cue;
            chosen.follow = follow;
            chosen.position = position;
            chosen.gain = variant.gain;
            chosen.source.clip = variant.clip;
            chosen.source.loop = cue.loop;
            chosen.source.outputAudioMixerGroup = groups[(int)cue.bus];
            chosen.source.priority = 128 - 24 * Priority(cue);
            chosen.source.pitch = Mathf.Lerp(variant.pitchRange.x, variant.pitchRange.y, (float)random.NextDouble());
            SetVoiceVolume(chosen, difference);
            chosen.source.Play();
            CuePlayed?.Invoke(cue.id, cue.bus);
            return true;
        }

        static int Priority(AudioBank.Cue cue) => cue.bus switch
        {
            AudioBus.Boss => cue.id == "boss_footstep_heavy" ? 1 : 3,
            AudioBus.Player or AudioBus.UI => 2,
            _ => 1
        };

        AudioBank.Variant Pick(AudioBank.Cue cue) => cue.variants[random.Next(cue.variants.Length)];

        void UpdateVoices()
        {
            Vector2 listener = events.ListenerPosition;
            foreach (Voice voice in voices)
            {
                if (voice?.cue == null) continue;
                if (!voice.source.isPlaying || (voice.cue.loop && voice.follow == null))
                {
                    Clear(voice);
                    continue;
                }
                Vector2 difference = (Vector2)(voice.follow != null ? voice.follow.position : voice.position) - listener;
                SetVoiceVolume(voice, difference);
            }
        }

        static void Clear(Voice voice)
        {
            voice.source.Stop();
            voice.source.clip = null;
            voice.follow = null;
            voice.cue = null;
        }

        void SetVoiceVolume(Voice voice, Vector2 difference)
        {
            float distanceGain = voice.cue.positional ? 1f - Mathf.InverseLerp(2f, 22f, difference.magnitude) : 1f;
            voice.source.panStereo = voice.cue.positional ? Mathf.Clamp(difference.x * 0.1f, -0.8f, 0.8f) : 0f;
            voice.source.volume = voice.gain * distanceGain * BusFallback(voice.cue.bus);
        }

        internal void ClearSceneEffects()
        {
            foreach (Voice voice in voices)
                if (voice?.cue != null)
                    Clear(voice);
        }

        public bool SetMusic(string id, float fadeSeconds = 0.6f)
        {
            AudioBank.Cue cue = null;
            if (id != null && (!cues.TryGetValue(id, out cue) || cue.bus != AudioBus.Music))
                return false;
            if (id == CurrentMusicCue && (id == null || (targetMusic >= 0 && music[targetMusic].isPlaying)))
                return true;

            int next = -1;
            if (cue != null)
            {
                var variant = Pick(cue);
                if (variant.clip == null) return false;

                next = !music[0].isPlaying ? 0 : !music[1].isPlaying ? 1 : musicLevel[0] <= musicLevel[1] ? 0 : 1;
                music[next].Stop();
                music[next].clip = variant.clip;
                music[next].loop = cue.loop;
                music[next].volume = 0f;
                music[next].Play();
                musicLevel[next] = 0f;
                targetMusicLevel = variant.gain;
            }

            targetMusic = next;
            CurrentMusicCue = id;
            fadeDuration = Mathf.Max(0.01f, fadeSeconds);
            fadeElapsed = 0f;
            for (int i = 0; i < music.Length; i++)
                fadeFrom[i] = musicLevel[i];
            if (cue != null)
                CuePlayed?.Invoke(cue.id, cue.bus);
            return true;
        }

        void UpdateMusic()
        {
            bool loading = targetMusic >= 0 && !music[targetMusic].isPlaying &&
                music[targetMusic].clip != null && music[targetMusic].clip.loadState == AudioDataLoadState.Loading;
            if (!loading)
                fadeElapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(fadeElapsed / Mathf.Max(0.01f, fadeDuration));
            for (int i = 0; i < music.Length; i++)
            {
                if (!music[i].isPlaying) continue;
                float goal = i == targetMusic ? targetMusicLevel : 0f;
                musicLevel[i] = Mathf.Lerp(fadeFrom[i], goal, t);
                music[i].volume = musicLevel[i] * MusicMix * BusFallback(AudioBus.Music);
                if (t >= 1f && i != targetMusic)
                {
                    music[i].Stop();
                    music[i].clip = null;
                }
            }

            for (int i = 0; i < ambient.Length; i++)
                if (ambient[i].clip != null)
                    ambient[i].volume = ambientLevels[i] * AmbientMix * BusFallback(AudioBus.Ambient);
        }

        readonly float[] ambientLevels = new float[2];

        internal void SetAmbient(int slot, string id)
        {
            var source = ambient[slot];
            if (id == null || !cues.TryGetValue(id, out var cue) || cue.bus != AudioBus.Ambient)
            {
                source.Stop();
                source.clip = null;
                return;
            }

            var variant = Pick(cue);
            if (source.isPlaying && source.clip == variant.clip) return;
            source.clip = variant.clip;
            source.loop = cue.loop;
            ambientLevels[slot] = variant.gain;
            source.volume = variant.gain * AmbientMix * BusFallback(AudioBus.Ambient);
            source.Play();
            CuePlayed?.Invoke(cue.id, cue.bus);
        }
    }
}
