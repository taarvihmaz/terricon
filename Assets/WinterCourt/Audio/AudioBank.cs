using System;
using UnityEngine;
using UnityEngine.Audio;

namespace WinterCourtAudio
{
    public enum AudioBus { Master, Music, Player, Enemies, Boss, UI, Ambient }

    public sealed class AudioBank : ScriptableObject
    {
        [Serializable]
        public sealed class Variant
        {
            public AudioClip clip;
            [Range(0, 1)] public float gain = 1f;
            public Vector2 pitchRange = Vector2.one;
        }

        [Serializable]
        public sealed class Cue
        {
            public string id;
            public AudioBus bus;
            public bool loop;
            public bool positional;
            [Min(1)] public int voiceLimit = 2;
            public Variant[] variants = Array.Empty<Variant>();
        }

        public AudioMixer mixer;
        public Cue[] cues = Array.Empty<Cue>();
    }
}
