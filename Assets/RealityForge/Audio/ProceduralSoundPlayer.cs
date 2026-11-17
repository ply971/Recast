using System.Collections.Generic;
using RealityForge.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RealityForge.Audio
{
    /// <summary>
    /// The game's sound effects (S7-T04), synthesized in code when the app starts: short sine and noise blips, so the
    /// app ships no audio files and needs no licence. Plays through a small pool of 2D sources at the master times the
    /// effects volume from settings. Each sound has a minimum gap, so a burst of tower shots or a flickering marker
    /// cannot flood the speaker. Every button and toggle in a loaded scene gets the tap sound.
    /// </summary>
    public sealed class ProceduralSoundPlayer : MonoBehaviour, ISoundPlayer
    {
        const int SampleRate = 22050;
        const int Voices = 6;

        static readonly float[] MinGap = { 0.04f, 0.08f, 0.8f, 0.8f, 0.07f, 0.05f, 0.5f, 0.5f };

        readonly AudioClip[] _clips = new AudioClip[MinGap.Length];
        readonly float[] _lastPlayed = new float[MinGap.Length];
        readonly HashSet<int> _hooked = new HashSet<int>();
        readonly List<GameObject> _roots = new List<GameObject>();
        readonly List<Button> _buttons = new List<Button>();
        readonly List<Toggle> _toggles = new List<Toggle>();
        AudioSource[] _sources;
        int _next;
        UnityAction _onClick;
        UnityAction<bool> _onToggle;

        /// <summary>How many sounds were started. For tests.</summary>
        public int PlayedCount { get; private set; }

        void Awake()
        {
            _sources = new AudioSource[Voices];
            for (var i = 0; i < Voices; i++)
            {
                var s = gameObject.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                _sources[i] = s;
            }

            for (var i = 0; i < _lastPlayed.Length; i++) _lastPlayed[i] = -10f;
            _clips[(int)SoundId.Tap] = Make("Tap", 0.03f, (t, d) => Sine(1800f, t) * Decay(t, d, 6f) * 0.35f);
            _clips[(int)SoundId.Place] = Make("Place", 0.12f, (t, d) => (Sine(Mathf.Lerp(600f, 260f, t / d), t) * 0.7f + Noise() * 0.15f) * Decay(t, d, 4f) * 0.6f);
            _clips[(int)SoundId.MarkerFound] = Make("MarkerFound", 0.16f, (t, d) => Sine(t < d * 0.5f ? 660f : 990f, t) * Envelope(t % (d * 0.5f), d * 0.5f) * 0.45f);
            _clips[(int)SoundId.MarkerLost] = Make("MarkerLost", 0.16f, (t, d) => Sine(t < d * 0.5f ? 660f : 440f, t) * Envelope(t % (d * 0.5f), d * 0.5f) * 0.4f);
            _clips[(int)SoundId.Fire] = Make("Fire", 0.06f, (t, d) => Square(Mathf.Lerp(900f, 450f, t / d), t) * Decay(t, d, 5f) * 0.18f);
            _clips[(int)SoundId.Hit] = Make("Hit", 0.08f, (t, d) => Noise() * Decay(t, d, 6f) * 0.4f);
            _clips[(int)SoundId.Win] = Make("Win", 0.5f, (t, d) => Sine(Note(new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, t, d), t) * Envelope(t % (d / 4f), d / 4f) * 0.45f);
            _clips[(int)SoundId.Lose] = Make("Lose", 0.6f, (t, d) => Sine(Note(new[] { 392f, 329.63f, 261.63f }, t, d), t) * Envelope(t % (d / 3f), d / 3f) * 0.45f);

            _onClick = () => Play(SoundId.Tap);
            _onToggle = _ => Play(SoundId.Tap);
        }

        void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            for (var i = 0; i < SceneManager.sceneCount; i++) HookScene(SceneManager.GetSceneAt(i));
        }

        void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        void OnDestroy()
        {
            foreach (var clip in _clips)
                if (clip != null) Destroy(clip);
        }

        public void Play(SoundId id)
        {
            var index = (int)id;
            if (index < 0 || index >= _clips.Length || _clips[index] == null || _sources == null) return;
            var now = Time.unscaledTime;
            if (now - _lastPlayed[index] < MinGap[index]) return;
            var volume = Volume();
            if (volume <= 0.001f) return;
            _lastPlayed[index] = now;

            var source = _sources[_next];
            _next = (_next + 1) % _sources.Length;
            source.PlayOneShot(_clips[index], volume);
            PlayedCount++;
        }

        static float Volume()
        {
            if (!Services.Current.TryGet(out SettingsService settings)) return 1f;
            var s = settings.Current;
            return Mathf.Clamp01(s.masterVolume) * Mathf.Clamp01(s.sfxVolume);
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode) => HookScene(scene);

        void HookScene(Scene scene)
        {
            if (!scene.isLoaded) return;
            scene.GetRootGameObjects(_roots);
            foreach (var root in _roots)
            {
                root.GetComponentsInChildren(true, _buttons);
                foreach (var b in _buttons)
                    if (_hooked.Add(b.GetInstanceID())) b.onClick.AddListener(_onClick);
                root.GetComponentsInChildren(true, _toggles);
                foreach (var t in _toggles)
                    if (_hooked.Add(t.GetInstanceID())) t.onValueChanged.AddListener(_onToggle);
            }

            _roots.Clear();
            _buttons.Clear();
            _toggles.Clear();
        }

        // ---- Synthesis ----

        delegate float Wave(float t, float duration);

        static AudioClip Make(string name, float duration, Wave wave)
        {
            var n = Mathf.Max(1, Mathf.RoundToInt(duration * SampleRate));
            var data = new float[n];
            for (var i = 0; i < n; i++) data[i] = Mathf.Clamp(wave(i / (float)SampleRate, duration), -1f, 1f);
            var clip = AudioClip.Create("Sfx_" + name, n, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static float Sine(float hz, float t) => Mathf.Sin(2f * Mathf.PI * hz * t);

        static float Square(float hz, float t) => Sine(hz, t) >= 0f ? 1f : -1f;

        static float Noise() => Random.value * 2f - 1f;

        /// <summary>Starts at full level and falls off exponentially over the duration.</summary>
        static float Decay(float t, float duration, float rate) => Mathf.Exp(-rate * t / duration);

        /// <summary>A 5 ms fade in, then a fall to zero at the end of the note, so notes never click.</summary>
        static float Envelope(float t, float duration)
        {
            var attack = Mathf.Clamp01(t / 0.005f);
            var release = Mathf.Clamp01((duration - t) / (duration * 0.6f));
            return attack * release;
        }

        static float Note(float[] notes, float t, float duration)
        {
            var index = Mathf.Clamp((int)(t / (duration / notes.Length)), 0, notes.Length - 1);
            return notes[index];
        }
    }
}
