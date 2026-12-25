// Sound effects, the store announcements and the store music (a port of core/Audio.ts).
// A quiet store, like a real one: very soft background music, now and then the store's own announcement (a chime
// and a recorded voice, see Announcer; the music dips under it), and the sounds of what the player does (the
// scanner beep, the till, the mop...). There is no background noise: no wind-like street, crowd, car, rain, fridge
// or bird sounds, no footsteps and no sounds from the customers or the staff working.
// The effects are synthesized: rendered once into AudioClips from the web game's recipes (tones with exponential
// envelopes and pitch glides, filtered noise bursts) and played on a pool of 2D sources with the web version's
// distance fade and stereo pan. The one live loop is the forklift's soft electric motor (pure tones, generated on
// the audio thread). The store music is two recorded pieces (Resources/Music, made by
// Tools/Audio/make_store_music.py) played one after the other from the store's ceiling speakers; the announcements
// are recorded clips (Resources/Announcements). Outside the store both are softer and muffled by the walls.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    public class GameAudio : MonoBehaviour
    {
        static GameAudio I;
        const int CLIP_RATE = 44100;
        const int POOL = 16;

        public static float SfxVolume { get; private set; } = 0.8f;
        public static float MusicVolume { get; private set; } = 0.35f;

        readonly Dictionary<string, AudioClip[]> clips = new Dictionary<string, AudioClip[]>();
        readonly AudioSource[] pool = new AudioSource[POOL];
        readonly float[] startedAt = new float[POOL];
        LiveAudio live;
        static float lx, lz, lyaw;
        static readonly System.Random rng = new System.Random();

        // the store music
        static readonly string[] Tracks = { "aisle_bossa", "sunny_checkout" };
        // very soft, in the background like in a real store (about -36 dBFS at the default setting)
        const float MUSIC_LEVEL = 0.45f;
        static bool musicOn;
        AudioSource music;
        AudioLowPassFilter musicLp;
        AudioClip[] tracks = new AudioClip[0];
        int track;
        float musicFade, musicGap = 0.5f, musicStarted = -10, place = 1, placeNow = 1;

        // the store's announcements: the chime, then a recorded voice; the music dips under it
        const float ANNOUNCE_LEVEL = 0.9f;
        AudioSource voice;
        AudioLowPassFilter voiceLp;
        readonly Dictionary<string, AudioClip> voiceClips = new Dictionary<string, AudioClip>();
        AudioClip voiceNext;
        float voiceAt, duckNow = 1;

        /// <summary>Where the player hears from (web x, z).</summary>
        public static Vector2 Listener => new Vector2(lx, lz);

        /// <summary>Creates the audio system (once).</summary>
        public static void Init(Transform parent, float sfx, float music)
        {
            if (I != null) return;
            var go = new GameObject("Audio");
            go.transform.SetParent(parent, false);
            I = go.AddComponent<GameAudio>();
            I.Build();
            SetVolumes(sfx, music);
        }

        void Build()
        {
            for (int i = 0; i < POOL; i++)
            {
                var s = gameObject.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0;
                s.loop = false;
                s.dopplerLevel = 0;
                pool[i] = s;
            }
            uint seed = 0x9e3779b9u;
            foreach (var name in Names)
            {
                int variants = name == "coins" || name == "repair" ? 3 : 1;
                var list = new AudioClip[variants];
                for (int v = 0; v < variants; v++) list[v] = Render(name, ref seed);
                clips[name] = list;
            }
            // the live part: a silent looping source whose filter callback writes the ambience and the music
            var lg = new GameObject("Live");
            lg.transform.SetParent(transform, false);
            var src = lg.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0;
            src.loop = true;
            src.clip = AudioClip.Create("silence", 4096, 1, CLIP_RATE, false);
            src.clip.SetData(new float[4096], 0);
            live = lg.AddComponent<LiveAudio>();
            live.SetRate(AudioSettings.outputSampleRate);
            AudioSettings.OnAudioConfigurationChanged += OnConfigChanged;
            src.Play();
            // the music: its own source with a low-pass filter for hearing it through the walls
            var mg = new GameObject("Music");
            mg.transform.SetParent(transform, false);
            music = mg.AddComponent<AudioSource>();
            music.playOnAwake = false;
            music.loop = false;
            music.spatialBlend = 0;
            music.dopplerLevel = 0;
            music.priority = 0;
            music.volume = 0;
            musicLp = mg.AddComponent<AudioLowPassFilter>();
            musicLp.cutoffFrequency = 22000;
            musicLp.lowpassResonanceQ = 0.8f;
            var found = new List<AudioClip>();
            foreach (var t in Tracks)
            {
                var c = Resources.Load<AudioClip>("Music/" + t);
                if (c != null) found.Add(c);
            }
            tracks = found.ToArray();
            track = tracks.Length > 0 ? rng.Next(tracks.Length) : 0;
            // the announcements: their own source, muffled outside like the music
            var vg = new GameObject("Announcements");
            vg.transform.SetParent(transform, false);
            voice = vg.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.loop = false;
            voice.spatialBlend = 0;
            voice.dopplerLevel = 0;
            voice.priority = 1;
            voiceLp = vg.AddComponent<AudioLowPassFilter>();
            voiceLp.cutoffFrequency = 22000;
            voiceLp.lowpassResonanceQ = 0.8f;
        }

        /// <summary>The playlist: one piece after the other with a short pause, faded in and out, softer outside and
        /// under the announcements.</summary>
        void Update()
        {
            if (AudioListener.pause) return;
            float dt = Time.unscaledDeltaTime;
            placeNow = Mathf.MoveTowards(placeNow, place, dt * 1.5f);
            float muffle = Mathf.Lerp(1200, 22000, Mathf.InverseLerp(0.35f, 1, placeNow));
            UpdateVoice(dt, muffle);
            if (music == null || tracks.Length == 0) return;
            bool want = musicOn && MusicVolume > 0.001f;
            musicFade = Mathf.MoveTowards(musicFade, want ? 1 : 0, dt / 1.2f);
            music.volume = MusicVolume * MUSIC_LEVEL * musicFade * placeNow * duckNow;
            musicLp.cutoffFrequency = muffle;
            if (!want)
            {
                if (musicFade <= 0 && music.isPlaying) music.Stop();
                return;
            }
            if (music.isPlaying || Time.unscaledTime - musicStarted < 1) return;
            if ((musicGap -= dt) > 0) return;
            music.clip = tracks[track % tracks.Length];
            track++;
            music.Play();
            musicStarted = Time.unscaledTime;
            musicGap = 2.5f;
        }

        void UpdateVoice(float dt, float muffle)
        {
            if (voice == null) return;
            if (voiceNext != null && Time.unscaledTime >= voiceAt)
            {
                voice.clip = voiceNext;
                voiceNext = null;
                voice.Play();
            }
            bool on = voiceNext != null || voice.isPlaying;
            // the music dips quickly under the voice and comes back slowly after it
            duckNow = Mathf.MoveTowards(duckNow, on ? 0.3f : 1, dt * (on ? 2f : 0.6f));
            voice.volume = Mathf.Clamp01(SfxVolume * ANNOUNCE_LEVEL * Mathf.Lerp(0.4f, 1, Mathf.InverseLerp(0.35f, 1, placeNow)));
            voiceLp.cutoffFrequency = muffle;
        }

        void OnDestroy()
        {
            AudioSettings.OnAudioConfigurationChanged -= OnConfigChanged;
            if (I == this) I = null;
        }

        void OnConfigChanged(bool deviceWasChanged)
        {
            if (live != null) live.SetRate(AudioSettings.outputSampleRate);
            var src = live != null ? live.GetComponent<AudioSource>() : null;
            if (src != null && !src.isPlaying) src.Play();
        }

        // ------------------------------------------------------------------ API
        public static void SetVolumes(float sfx, float music)
        {
            SfxVolume = Mathf.Clamp01(sfx);
            MusicVolume = Mathf.Clamp01(music);
            if (I != null && I.live != null) I.live.sfx = SfxVolume;
        }

        /// <summary>Where the player hears from (web x, z and the camera yaw).</summary>
        public static void SetListener(float x, float z, float yaw)
        {
            lx = x;
            lz = z;
            lyaw = yaw;
        }

        /// <summary>The store music on or off.</summary>
        public static void Music(bool on) => musicOn = on;

        /// <summary>What the music source is doing (for the test bridge): the piece, its position and volume.</summary>
        public static string MusicInfo
        {
            get
            {
                if (I == null || I.music == null) return "none";
                var m = I.music;
                return (m.clip != null ? m.clip.name : "-") + (m.isPlaying ? " playing " : " stopped ") + m.time.ToString("0.0")
                    + "s vol " + m.volume.ToString("0.00") + " lp " + Mathf.RoundToInt(I.musicLp.cutoffFrequency) + " of " + I.tracks.Length
                    + " duck " + I.duckNow.ToString("0.00") + " ann " + (I.voice != null && I.voice.isPlaying && I.voice.clip != null
                        ? I.voice.clip.name + " vol " + I.voice.volume.ToString("0.00") : I.voiceNext != null ? "chime" : "-");
            }
        }

        /// <summary>Starts a store announcement: the chime, then the voice clip Resources/Announcements/id. False if one
        /// is already on, the effects are muted or there is no such clip.</summary>
        public static bool Announce(string id)
        {
            if (I == null || I.voice == null || SfxVolume <= 0 || Announcing) return false;
            if (!I.voiceClips.TryGetValue(id, out var clip))
            {
                clip = Resources.Load<AudioClip>("Announcements/" + id);
                I.voiceClips[id] = clip;
            }
            if (clip == null) return false;
            Play("pa", null, 0.8f);
            I.voiceNext = clip;
            I.voiceAt = Time.unscaledTime + 1.45f;
            return true;
        }

        /// <summary>An announcement is on (its chime or its voice).</summary>
        public static bool Announcing => I != null && I.voice != null && (I.voiceNext != null || I.voice.isPlaying);

        /// <summary>Stops the announcement (the setting was turned off).</summary>
        public static void StopAnnouncement()
        {
            if (I == null || I.voice == null) return;
            I.voiceNext = null;
            I.voice.Stop();
        }

        /// <summary>How the music is heard: 1 in the store under the speakers, lower (and muffled) outside.</summary>
        public static void MusicPlace(float gain)
        {
            if (I != null) I.place = Mathf.Clamp01(gain);
        }

        /// <summary>A live loop (only "engine", the forklift motor); the level 0..1 is approached smoothly.</summary>
        public static void SetLoop(string name, float target)
        {
            if (I == null || I.live == null) return;
            int i = Array.IndexOf(LiveAudio.Loops, name);
            if (i >= 0) I.live.target[i] = Mathf.Clamp01(target);
        }

        /// <summary>Plays a sound effect, at a web-space position (distance fade and pan) or everywhere.</summary>
        public static void Play(string name, Vector3? atWeb = null, float vol = 1, float range = 22)
        {
            if (I == null || SfxVolume <= 0 || !I.clips.TryGetValue(name, out var list)) return;
            float gain = 1, pan = 0;
            if (atWeb.HasValue)
            {
                float dx = atWeb.Value.x - lx, dz = atWeb.Value.z - lz;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                gain = Mathf.Pow(Mathf.Max(0, 1 - d / range), 1.6f);
                // the camera looks along -z turned by yaw; its right vector is (cos, -sin)
                float rx = Mathf.Cos(lyaw), rz = -Mathf.Sin(lyaw);
                pan = d > 0.01f ? Mathf.Clamp((dx * rx + dz * rz) / Mathf.Max(d, 1), -1, 1) * 0.8f : 0;
            }
            float v = gain * vol;
            if (v < 0.005f) return;
            var s = I.FreeSource();
            s.clip = list.Length == 1 ? list[0] : list[rng.Next(list.Length)];
            s.volume = Mathf.Clamp01(v * SfxVolume);
            s.panStereo = pan;
            s.Play();
        }

        AudioSource FreeSource()
        {
            int best = 0;
            for (int i = 0; i < POOL; i++)
            {
                if (!pool[i].isPlaying) { best = i; break; }
                if (startedAt[i] < startedAt[best]) best = i;
            }
            startedAt[best] = Time.unscaledTime;
            return pool[best];
        }

        // ------------------------------------------------------------------ the effects (same recipes as the web game)
        static readonly string[] Names =
        {
            "beep", "click", "tab", "key", "pop", "pickup", "thud", "drop", "chaching", "drawer", "coins", "cash", "approved", "error",
            "chime", "door", "notify", "warn", "success", "levelup", "trash", "mop", "spray", "horn", "reverse", "repair",
            "buzz", "alarm", "unlock", "coffee", "flush", "scrubber", "pa",
        };

        static AudioClip Render(string name, ref uint seed)
        {
            var buf = new float[(int)(CLIP_RATE * 2.2f)];
            var r = new Recipe(buf, CLIP_RATE, seed);
            const Wave Sine = Wave.Sine, Tri = Wave.Triangle;
            const Filter LP = Filter.Low, HP = Filter.High, BP = Filter.Band;
            switch (name)
            {
                case "beep": r.Tone(Sine, 1850, 0, 0.085f, 0.13f, 0.003f); break; // a clean scanner beep
                case "click": r.Tone(Tri, 900, 0, 0.05f, 0.15f, 0.002f, 600); break;
                case "tab": r.Tone(Sine, 660, 0, 0.07f, 0.15f, 0.002f); break;
                case "key": r.Tone(Sine, 1050, 0, 0.035f, 0.07f, 0.002f); break;
                case "pop":
                    r.Tone(Sine, 520, 0, 0.08f, 0.25f, 0.003f, 300);
                    r.Noise(0, 0.04f, 0.05f, HP, 3000);
                    break;
                case "pickup":
                    r.Noise(0, 0.12f, 0.2f, BP, 700, 0.8f, 1500);
                    r.Tone(Sine, 180, 0, 0.1f, 0.2f, 0.005f, 260);
                    break;
                case "thud":
                    r.Tone(Sine, 120, 0, 0.18f, 0.5f, 0.003f, 50);
                    r.Noise(0, 0.1f, 0.25f, LP, 500);
                    break;
                case "drop":
                    r.Tone(Sine, 90, 0, 0.25f, 0.6f, 0.002f, 40);
                    r.Noise(0, 0.16f, 0.35f, LP, 800);
                    break;
                case "chaching":
                {
                    r.Noise(0, 0.08f, 0.25f, HP, 2500);
                    float[] f = { 1568, 2093, 2637, 3136 };
                    for (int i = 0; i < f.Length; i++) r.Tone(Sine, f[i], 0.06f + i * 0.012f, 0.9f, 0.12f);
                    r.Tone(Tri, 4186, 0.08f, 0.6f, 0.05f);
                    break;
                }
                case "drawer":
                    r.Noise(0, 0.25f, 0.3f, BP, 1200, 2, 400);
                    r.Tone(Sine, 2600, 0.2f, 0.4f, 0.08f);
                    break;
                case "coins":
                    for (int i = 0; i < 5; i++) r.Tone(Sine, 3000 + r.Rand01() * 2500, i * 0.045f, 0.18f, 0.07f);
                    break;
                case "cash": r.Noise(0, 0.15f, 0.2f, HP, 4000, 1, 2000); break;
                case "approved":
                    r.Tone(Sine, 1320, 0, 0.12f, 0.15f);
                    r.Tone(Sine, 1760, 0.14f, 0.2f, 0.15f);
                    break;
                case "error": // a soft falling "uh-oh", not a buzzer
                    r.Tone(Tri, 440, 0, 0.13f, 0.16f, 0.004f);
                    r.Tone(Tri, 330, 0.12f, 0.22f, 0.16f, 0.004f);
                    break;
                case "chime":
                    r.Tone(Sine, 1046, 0, 0.7f, 0.2f, 0.004f);
                    r.Tone(Sine, 784, 0.32f, 0.9f, 0.2f, 0.004f);
                    break;
                case "door": r.Noise(0, 0.6f, 0.08f, BP, 400, 0.7f, 1200); break;
                case "notify":
                    r.Tone(Sine, 880, 0, 0.15f, 0.15f);
                    r.Tone(Sine, 1318, 0.1f, 0.25f, 0.15f);
                    break;
                case "warn":
                    r.Tone(Tri, 740, 0, 0.18f, 0.2f);
                    r.Tone(Tri, 554, 0.2f, 0.3f, 0.2f);
                    break;
                case "success":
                {
                    float[] f = { 523, 659, 784, 1046 };
                    for (int i = 0; i < f.Length; i++) r.Tone(Sine, f[i], i * 0.07f, 0.35f, 0.16f);
                    break;
                }
                case "levelup":
                {
                    float[] f = { 523, 659, 784, 1046, 1318, 1568 };
                    for (int i = 0; i < f.Length; i++)
                    {
                        r.Tone(Tri, f[i], i * 0.09f, 0.5f, 0.16f);
                        r.Tone(Sine, f[i] * 2, i * 0.09f, 0.3f, 0.05f);
                    }
                    r.Tone(Sine, 2093, 0.6f, 1.2f, 0.12f);
                    break;
                }
                case "trash":
                    r.Noise(0, 0.35f, 0.3f, BP, 2500, 0.6f, 900);
                    r.Tone(Sine, 140, 0.1f, 0.2f, 0.3f, 0.003f, 60);
                    break;
                case "mop": r.Noise(0, 0.45f, 0.18f, BP, 900, 0.5f, 1800); break;
                case "spray": r.Noise(0, 0.22f, 0.1f, BP, 4000, 0.8f); break;
                case "horn":
                    r.Tone(Tri, 311, 0, 0.45f, 0.16f, 0.02f);
                    r.Tone(Tri, 392, 0, 0.45f, 0.13f, 0.02f);
                    break;
                case "reverse":
                    for (int i = 0; i < 3; i++) r.Tone(Sine, 1000, i * 0.5f, 0.22f, 0.08f);
                    break;
                case "repair":
                    for (int i = 0; i < 3; i++)
                    {
                        r.Noise(i * 0.16f, 0.08f, 0.25f, BP, 3000, 3);
                        r.Tone(Tri, 300 + r.Rand01() * 200, i * 0.16f, 0.06f, 0.08f);
                    }
                    break;
                case "buzz":
                    r.Tone(Tri, 165, 0, 0.5f, 0.14f);
                    r.Tone(Sine, 330, 0, 0.5f, 0.06f);
                    break;
                case "alarm":
                    for (int i = 0; i < 6; i++) r.Tone(Tri, i % 2 == 1 ? 880 : 660, i * 0.18f, 0.17f, 0.13f);
                    break;
                case "unlock":
                {
                    r.Noise(0, 0.08f, 0.3f, HP, 2000);
                    float[] f = { 392, 523, 659, 784 };
                    for (int i = 0; i < f.Length; i++) r.Tone(Tri, f[i], 0.05f + i * 0.06f, 0.4f, 0.15f);
                    break;
                }
                case "coffee":
                    r.Noise(0, 1.4f, 0.12f, BP, 600, 0.4f, 300);
                    r.Tone(Sine, 1200, 1.4f, 0.3f, 0.1f);
                    break;
                case "flush": r.Noise(0, 1.6f, 0.25f, LP, 1800, 0.6f, 300); break;
                case "scrubber": r.Noise(0, 0.5f, 0.12f, LP, 300, 0.7f); break;
                case "pa":
                {
                    // the store's announcement chime: three soft bell notes going up (C, E, G)
                    float[] f = { 523.25f, 659.25f, 783.99f };
                    for (int i = 0; i < f.Length; i++)
                    {
                        r.Tone(Sine, f[i], i * 0.36f, 1.25f, 0.11f, 0.012f);
                        r.Tone(Sine, f[i] * 2, i * 0.36f, 0.6f, 0.025f, 0.012f);
                    }
                    break;
                }
            }
            seed = r.seed;
            // trim the silent tail
            int n = Mathf.Min(buf.Length, r.end + 64);
            while (n > 1 && Mathf.Abs(buf[n - 1]) < 1e-4f) n--;
            var data = new float[Mathf.Max(1, n)];
            Array.Copy(buf, data, data.Length);
            var clip = AudioClip.Create("sfx_" + name, data.Length, 1, CLIP_RATE, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Offline mixing of voices into a buffer (times in seconds from the start).</summary>
        sealed class Recipe
        {
            readonly float[] buf;
            readonly int sr;
            public uint seed;
            public int end;
            readonly Voice v = new Voice();

            public Recipe(float[] buf, int sr, uint seed) { this.buf = buf; this.sr = sr; this.seed = seed == 0 ? 1u : seed; }

            public float Rand01() => (NoiseRng.Next(ref seed) + 1) * 0.5f;

            public void Tone(Wave w, float freq, float t0, float dur, float vol, float attack = 0.005f, float freqEnd = -1)
            {
                v.Tone(sr, w, freq, dur, vol, attack, freqEnd);
                Mix(t0);
            }

            public void Noise(float t0, float dur, float vol, Filter type, float freq, float q = 1, float freqEnd = -1, float attack = 0.01f)
            {
                v.Noise(sr, type, freq, q, dur, vol, freqEnd, attack);
                Mix(t0);
            }

            void Mix(float t0)
            {
                int i = Mathf.RoundToInt(t0 * sr);
                while (v.on && i < buf.Length)
                {
                    buf[i] += v.Next(ref seed);
                    i++;
                }
                end = Mathf.Max(end, i);
            }
        }
    }

    // ---------------------------------------------------------------------- synthesis building blocks
    enum Wave { Sine, Square, Saw, Triangle }
    enum Filter { Low, High, Band }

    static class NoiseRng
    {
        /// <summary>xorshift32: white noise in -1..1.</summary>
        public static float Next(ref uint s)
        {
            s ^= s << 13;
            s ^= s >> 17;
            s ^= s << 5;
            return (s >> 8) * (2f / 16777216f) - 1f;
        }
    }

    /// <summary>A second-order filter with the Web Audio coefficients (low/high-pass Q in dB, band-pass Q linear).</summary>
    sealed class Biquad
    {
        float b0, b1, b2, a1, a2, x1, x2, y1, y2;

        public void Set(Filter type, float freq, float q, float sr)
        {
            float w0 = 2 * Mathf.PI * Mathf.Clamp(freq, 10, sr * 0.49f) / sr;
            float cw = Mathf.Cos(w0), sw = Mathf.Sin(w0);
            float nb0, nb1, nb2, na0, na1, na2;
            if (type == Filter.Band)
            {
                float alpha = sw / (2 * Mathf.Max(0.0001f, q));
                nb0 = alpha; nb1 = 0; nb2 = -alpha;
                na0 = 1 + alpha; na1 = -2 * cw; na2 = 1 - alpha;
            }
            else
            {
                float alpha = sw / (2 * Mathf.Pow(10, q / 20));
                if (type == Filter.Low) { nb0 = (1 - cw) / 2; nb1 = 1 - cw; nb2 = (1 - cw) / 2; }
                else { nb0 = (1 + cw) / 2; nb1 = -(1 + cw); nb2 = (1 + cw) / 2; }
                na0 = 1 + alpha; na1 = -2 * cw; na2 = 1 - alpha;
            }
            b0 = nb0 / na0; b1 = nb1 / na0; b2 = nb2 / na0; a1 = na1 / na0; a2 = na2 / na0;
        }

        public void Reset() { x1 = x2 = y1 = y2 = 0; }

        public float Process(float x)
        {
            float y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
            x2 = x1; x1 = x; y2 = y1; y1 = y;
            return y;
        }
    }

    /// <summary>One sound: an oscillator or a noise burst, with the Web Audio style envelope (exponential rise from
    /// 0.0001 to the volume, then down to 0.0001 at the end) and optional glide.</summary>
    sealed class Voice
    {
        public bool on;
        int kind; // 0 tone, 2 noise
        Wave wave;
        Filter ftype;
        float q, sr, f, fk, env, k1, k2;
        double ph;
        int n, nAtk, nDur, nEnd;
        readonly Biquad bq = new Biquad();

        void Envelope(float vol, float attack, float dur)
        {
            vol = Mathf.Max(0.00011f, vol);
            nAtk = Mathf.Max(1, Mathf.RoundToInt(attack * sr));
            nDur = Mathf.Max(nAtk + 1, Mathf.RoundToInt(dur * sr));
            nEnd = nDur + Mathf.RoundToInt(0.05f * sr);
            env = 0.0001f;
            k1 = Mathf.Pow(vol / 0.0001f, 1f / nAtk);
            k2 = Mathf.Pow(0.0001f / vol, 1f / (nDur - nAtk));
            n = 0;
            ph = 0;
            on = true;
        }

        public void Tone(float rate, Wave w, float freq, float dur, float vol, float attack = 0.005f, float freqEnd = -1)
        {
            sr = rate;
            kind = 0;
            wave = w;
            f = freq;
            Envelope(vol, attack, dur);
            fk = freqEnd > 0 ? Mathf.Pow(Mathf.Max(20, freqEnd) / freq, 1f / nDur) : 1;
        }

        public void Noise(float rate, Filter type, float freq, float qv, float dur, float vol, float freqEnd = -1, float attack = 0.01f)
        {
            sr = rate;
            kind = 2;
            ftype = type;
            q = qv;
            f = freq;
            Envelope(vol, attack, dur);
            fk = freqEnd > 0 ? Mathf.Pow(freqEnd / freq, 1f / nDur) : 1;
            bq.Reset();
            bq.Set(type, f, q, sr);
        }

        static float Blep(float t, float dt)
        {
            if (t < dt) { t /= dt; return t + t - t * t - 1; }
            if (t > 1 - dt) { t = (t - 1) / dt; return t * t + t + t + 1; }
            return 0;
        }

        static float Osc(Wave w, double phase, float dt)
        {
            float p = (float)phase;
            switch (w)
            {
                case Wave.Square:
                {
                    float v = p < 0.5f ? 1 : -1;
                    float p2 = p + 0.5f;
                    if (p2 >= 1) p2 -= 1;
                    return v + Blep(p, dt) - Blep(p2, dt);
                }
                case Wave.Saw: return 2 * p - 1 - Blep(p, dt);
                case Wave.Triangle: return p < 0.5f ? 4 * p - 1 : 3 - 4 * p;
                default: return (float)Math.Sin(2 * Math.PI * phase);
            }
        }

        public float Next(ref uint seed)
        {
            float s;
            if (kind == 2)
            {
                if (fk != 1 && (n & 15) == 0 && n < nDur) bq.Set(ftype, f * Mathf.Pow(fk, n), q, sr);
                s = bq.Process(NoiseRng.Next(ref seed));
            }
            else
            {
                float dt = f / sr;
                s = Osc(wave, ph, dt);
                ph += dt;
                if (ph >= 1) ph -= Math.Floor(ph);
                if (n < nDur) f *= fk;
            }
            s *= env;
            if (n < nAtk) env *= k1;
            else if (n < nDur) env *= k2;
            else env = 0.0001f;
            n++;
            if (n >= nEnd) on = false;
            return s;
        }
    }

    /// <summary>The live loop, generated on the audio thread: the forklift's soft electric motor.</summary>
    public class LiveAudio : MonoBehaviour
    {
        public static readonly string[] Loops = { "engine" };
        public volatile float sfx = 0.8f;
        public readonly float[] target = new float[Loops.Length];
        readonly float[] cur = new float[Loops.Length];
        volatile int rate = 48000;
        uint seed = 0x2545F491u;

        sealed class NoiseLayer { public readonly Biquad f = new Biquad(); public Filter type; public float freq, q, vol, lfoRate, lfoDepth; public double lfoPh; }
        sealed class ToneLayer { public Wave wave; public float freq, vol; public double ph; }
        sealed class Loop { public NoiseLayer[] noise; public ToneLayer[] tones; }
        Loop[] loops;

        static NoiseLayer N(Filter t, float f, float q, float vol, float lfoRate = 0, float lfoDepth = 0) =>
            new NoiseLayer { type = t, freq = f, q = q, vol = vol, lfoRate = lfoRate, lfoDepth = lfoDepth };
        static ToneLayer T(Wave w, float f, float vol) => new ToneLayer { wave = w, freq = f, vol = vol };

        void Awake()
        {
            loops = new[]
            {
                new Loop { noise = new NoiseLayer[0], tones = new[] { T(Wave.Sine, 110, 0.07f), T(Wave.Sine, 220, 0.035f), T(Wave.Sine, 330, 0.015f) } },
            };
            SetRate(rate);
        }

        /// <summary>The output sample rate (read on the main thread).</summary>
        public void SetRate(int r)
        {
            rate = r > 0 ? r : 48000;
            if (loops == null) return;
            foreach (var l in loops)
                foreach (var nl in l.noise) nl.f.Set(nl.type, nl.freq, nl.q, rate);
        }

        static float Osc(Wave w, double p)
        {
            switch (w)
            {
                case Wave.Saw: return (float)(2 * p - 1);
                default: return (float)Math.Sin(2 * Math.PI * p);
            }
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            if (loops == null) return;
            float sr = rate;
            float smooth = 1 - Mathf.Exp(-1f / (0.4f * sr));
            float ambGain = sfx * 0.6f;
            int frames = data.Length / channels;
            for (int fi = 0; fi < frames; fi++)
            {
                float amb = 0;
                for (int li = 0; li < loops.Length; li++)
                {
                    float c = cur[li] + (target[li] - cur[li]) * smooth;
                    cur[li] = c;
                    if (c < 1e-5f) continue;
                    var l = loops[li];
                    float v = 0;
                    foreach (var nl in l.noise)
                    {
                        float g = nl.vol;
                        if (nl.lfoRate > 0)
                        {
                            g += nl.lfoDepth * (float)Math.Sin(2 * Math.PI * nl.lfoPh);
                            nl.lfoPh += nl.lfoRate / sr;
                            if (nl.lfoPh >= 1) nl.lfoPh -= 1;
                        }
                        v += nl.f.Process(NoiseRng.Next(ref seed)) * g;
                    }
                    foreach (var tl in l.tones)
                    {
                        v += Osc(tl.wave, tl.ph) * tl.vol;
                        tl.ph += tl.freq / sr;
                        if (tl.ph >= 1) tl.ph -= 1;
                    }
                    amb += v * c;
                }
                float s = amb * ambGain;
                for (int ch = 0; ch < channels; ch++) data[fi * channels + ch] += s;
            }
        }
    }
}
