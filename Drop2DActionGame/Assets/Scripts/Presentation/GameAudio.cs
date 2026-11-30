using System;
using System.Collections.Generic;
using UnityEngine;

namespace Drop
{
    public enum Sfx
    {
        Jump, Kick, Hit, PlayerHurt, EnemyDie, Orb, Item, ItemRare, LevelUp,
        UiMove, UiConfirm, UiBack, BossRoar, BossSlam, BossCharge, Shockwave, Clear, GameOver, Pause,
    }

    public enum MusicTrack { None, Title, Cave, Boss }

    // 効果音と BGM。音のファイルは使わず、起動中にコードで波形を作る(レトロな電子音)
    // 最初に使ったときに、シーンをまたいで残る GameObject を自動で作る
    public class GameAudio : MonoBehaviour
    {
        private const int SourceCount = 10;

        private static GameAudio instance;
        private static readonly Dictionary<Sfx, AudioClip> sfxClips = new Dictionary<Sfx, AudioClip>();
        private static readonly Dictionary<MusicTrack, AudioClip> musicClips = new Dictionary<MusicTrack, AudioClip>();

        private readonly Dictionary<Sfx, float> lastPlayed = new Dictionary<Sfx, float>();
        private AudioSource[] sources;
        private AudioSource musicA;
        private AudioSource musicB;
        private bool aIsCurrent = true;
        private MusicTrack currentTrack;
        private float fadeTimer;
        private float duck = 1f;
        private int nextSource;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
            sfxClips.Clear();
            musicClips.Clear();
        }

        private static GameAudio Instance
        {
            get
            {
                if (instance != null) return instance;
                var go = new GameObject("GameAudio");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<GameAudio>();
                return instance;
            }
        }

        // pitch に少しばらつきを足すと、連続で鳴っても単調にならない
        public static void Play(Sfx sfx, float volume = 1f, float pitch = 1f, float minInterval = 0.03f)
        {
            if (!Application.isPlaying) return;
            Instance.PlayOneShot(sfx, volume, pitch, minInterval);
        }

        public static void PlayMusic(MusicTrack track)
        {
            if (!Application.isPlaying) return;
            Instance.SwitchMusic(track);
        }

        // 一時停止中などに BGM を小さくする(1 で元の大きさ)
        public static void SetMusicDuck(float amount)
        {
            if (instance != null) instance.duck = Mathf.Clamp01(amount);
        }

        private void Awake()
        {
            sources = new AudioSource[SourceCount];
            for (int i = 0; i < SourceCount; i++)
            {
                sources[i] = gameObject.AddComponent<AudioSource>();
                sources[i].playOnAwake = false;
            }
            musicA = CreateMusicSource();
            musicB = CreateMusicSource();
        }

        private AudioSource CreateMusicSource()
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.loop = true;
            s.playOnAwake = false;
            s.volume = 0f;
            return s;
        }

        private void Update()
        {
            // 曲の切り替えは 1 秒かけて重ねる
            fadeTimer = Mathf.Min(1f, fadeTimer + Time.unscaledDeltaTime);
            float target = GameSettings.MusicVolume * duck * 0.6f;
            var current = aIsCurrent ? musicA : musicB;
            var previous = aIsCurrent ? musicB : musicA;
            current.volume = target * fadeTimer;
            previous.volume = target * (1f - fadeTimer);
            if (fadeTimer >= 1f && previous.isPlaying) previous.Stop();
        }

        private void PlayOneShot(Sfx sfx, float volume, float pitch, float minInterval)
        {
            float now = Time.unscaledTime;
            if (lastPlayed.TryGetValue(sfx, out float last) && now - last < minInterval) return;
            lastPlayed[sfx] = now;
            var source = sources[nextSource];
            nextSource = (nextSource + 1) % sources.Length;
            source.pitch = pitch;
            source.PlayOneShot(GetSfx(sfx), volume * GameSettings.SfxVolume);
        }

        private void SwitchMusic(MusicTrack track)
        {
            if (track == currentTrack) return;
            currentTrack = track;
            aIsCurrent = !aIsCurrent;
            fadeTimer = 0f;
            var source = aIsCurrent ? musicA : musicB;
            source.Stop();
            if (track == MusicTrack.None) return;
            source.clip = GetMusic(track);
            source.volume = 0f;
            source.Play();
        }

        private static AudioClip GetSfx(Sfx sfx)
        {
            if (!sfxClips.TryGetValue(sfx, out var clip) || clip == null)
            {
                clip = Synth.MakeSfx(sfx);
                sfxClips[sfx] = clip;
            }
            return clip;
        }

        private static AudioClip GetMusic(MusicTrack track)
        {
            if (!musicClips.TryGetValue(track, out var clip) || clip == null)
            {
                clip = Synth.MakeMusic(track);
                musicClips[track] = clip;
            }
            return clip;
        }
    }

    // 波形を作る小さなシンセサイザー
    internal static class Synth
    {
        public const int Rate = 22050;

        public enum Wave { Square, Triangle, Saw, Sine }

        public static AudioClip MakeSfx(Sfx sfx)
        {
            float[] b;
            switch (sfx)
            {
                case Sfx.Jump:
                    b = Buffer(0.16f); Tone(b, 0f, 0.14f, 320f, 660f, Wave.Square, 0.35f, duty: 0.25f); break;
                case Sfx.Kick:
                    b = Buffer(0.2f); Noise(b, 0f, 0.12f, 0.5f, 0.5f); Tone(b, 0f, 0.16f, 260f, 90f, Wave.Square, 0.35f); break;
                case Sfx.Hit:
                    b = Buffer(0.12f); Noise(b, 0f, 0.07f, 0.6f, 0.75f); Tone(b, 0f, 0.07f, 560f, 240f, Wave.Square, 0.3f); break;
                case Sfx.PlayerHurt:
                    b = Buffer(0.32f); Tone(b, 0f, 0.3f, 320f, 110f, Wave.Square, 0.45f, vibrato: 22f); Noise(b, 0f, 0.1f, 0.3f, 0.6f); break;
                case Sfx.EnemyDie:
                    b = Buffer(0.36f); Noise(b, 0f, 0.3f, 0.5f, 0.35f); Tone(b, 0f, 0.18f, 600f, 110f, Wave.Triangle, 0.4f);
                    Tone(b, 0.05f, 0.12f, 900f, 1500f, Wave.Square, 0.15f, duty: 0.25f); break;
                case Sfx.Orb:
                    b = Buffer(0.09f); Tone(b, 0f, 0.07f, 1046f, 1568f, Wave.Triangle, 0.35f); break;
                case Sfx.Item:
                    b = Buffer(0.4f); Arp(b, new[] { 1046f, 1318f, 1568f }, 0.08f, 0.16f, Wave.Triangle, 0.35f); break;
                case Sfx.ItemRare:
                    b = Buffer(0.8f); Arp(b, new[] { 1046f, 1318f, 1568f, 2093f, 2637f }, 0.07f, 0.3f, Wave.Square, 0.18f, 0.25f);
                    Noise(b, 0.3f, 0.4f, 0.05f, 0.95f); break;
                case Sfx.LevelUp:
                    b = Buffer(0.9f); Arp(b, new[] { 523f, 659f, 784f, 1046f, 1318f }, 0.07f, 0.4f, Wave.Square, 0.2f, 0.5f);
                    Tone(b, 0.35f, 0.5f, 523f, 523f, Wave.Triangle, 0.25f); Tone(b, 0.35f, 0.5f, 784f, 784f, Wave.Triangle, 0.2f); break;
                case Sfx.UiMove:
                    b = Buffer(0.05f); Tone(b, 0f, 0.035f, 1400f, 1400f, Wave.Square, 0.18f, duty: 0.25f); break;
                case Sfx.UiConfirm:
                    b = Buffer(0.16f); Tone(b, 0f, 0.05f, 880f, 880f, Wave.Square, 0.22f, duty: 0.25f);
                    Tone(b, 0.05f, 0.09f, 1320f, 1320f, Wave.Square, 0.22f, duty: 0.25f); break;
                case Sfx.UiBack:
                    b = Buffer(0.12f); Tone(b, 0f, 0.1f, 660f, 400f, Wave.Square, 0.22f, duty: 0.25f); break;
                case Sfx.Pause:
                    b = Buffer(0.14f); Tone(b, 0f, 0.12f, 520f, 520f, Wave.Triangle, 0.35f); break;
                case Sfx.BossRoar:
                    b = Buffer(1.3f); Tone(b, 0f, 1.25f, 75f, 52f, Wave.Saw, 0.45f, attack: 0.08f, vibrato: 7f);
                    Tone(b, 0f, 1.1f, 150f, 104f, Wave.Square, 0.15f, attack: 0.08f, vibrato: 7f); Noise(b, 0f, 1.2f, 0.35f, 0.25f, 0.08f); break;
                case Sfx.BossSlam:
                    b = Buffer(0.55f); Noise(b, 0f, 0.45f, 0.8f, 0.15f); Tone(b, 0f, 0.4f, 130f, 38f, Wave.Sine, 0.9f); break;
                case Sfx.BossCharge:
                    b = Buffer(0.6f); Tone(b, 0f, 0.55f, 180f, 720f, Wave.Saw, 0.25f, attack: 0.1f); Noise(b, 0f, 0.55f, 0.2f, 0.4f, 0.2f); break;
                case Sfx.Shockwave:
                    b = Buffer(0.4f); Noise(b, 0f, 0.35f, 0.45f, 0.3f); Tone(b, 0f, 0.3f, 190f, 90f, Wave.Triangle, 0.3f); break;
                case Sfx.Clear:
                    b = Buffer(1.6f); Arp(b, new[] { 392f, 523f, 659f, 784f }, 0.13f, 0.14f, Wave.Square, 0.2f, 0.5f);
                    Tone(b, 0.52f, 0.9f, 1046f, 1046f, Wave.Square, 0.22f, duty: 0.5f, vibrato: 5f);
                    Tone(b, 0.52f, 0.9f, 523f, 523f, Wave.Triangle, 0.3f); Tone(b, 0.52f, 0.9f, 262f, 262f, Wave.Triangle, 0.3f); break;
                case Sfx.GameOver:
                    b = Buffer(1.6f); Arp(b, new[] { 392f, 330f, 262f }, 0.28f, 0.26f, Wave.Triangle, 0.35f);
                    Tone(b, 0.84f, 0.7f, 196f, 180f, Wave.Square, 0.2f, vibrato: 5f); Tone(b, 0.84f, 0.7f, 98f, 90f, Wave.Triangle, 0.35f); break;
                default:
                    b = Buffer(0.05f); break;
            }
            return ToClip("sfx_" + sfx, b);
        }

        public static AudioClip MakeMusic(MusicTrack track)
        {
            float[] b;
            switch (track)
            {
                case MusicTrack.Title: b = TitleTheme(); break;
                case MusicTrack.Boss: b = BossTheme(); break;
                default: b = CaveTheme(); break;
            }
            return ToClip("music_" + track, b, normalize: 0.8f);
        }

        // ---------- 曲 ----------

        // 洞窟: 低いうなりと、ゆっくり変わる和音、ときどき鳴る鐘(こだま付き)
        private static float[] CaveTheme()
        {
            const float length = 32f;
            var b = Buffer(length);
            Drone(b, 55f, 0.16f, 1f / length);
            Drone(b, 82.5f, 0.1f, 2f / length);
            float[][] chords = { new[] { 110f, 130.8f, 164.8f }, new[] { 87.3f, 110f, 130.8f }, new[] { 130.8f, 164.8f, 196f }, new[] { 98f, 123.5f, 146.8f } };
            for (int i = 0; i < 4; i++)
                foreach (float f in chords[i]) Tone(b, i * 8f, 8f, f, f, Wave.Triangle, 0.06f, attack: 2.5f, release: 2.5f);
            float[] scale = { 440f, 523.3f, 587.3f, 659.3f, 784f, 880f };
            var r = new System.Random(11);
            for (float t = 0.5f; t < length - 2f; t += 0.9f + (float)r.NextDouble() * 1.6f)
                Bell(b, t, scale[r.Next(scale.Length)], 0.12f);
            Noise(b, 0f, length, 0.025f, 0.02f, attack: 4f, release: 4f);
            Echo(b, 0.375f, 0.4f);
            return b;
        }

        // ボス戦: 速いベース、太鼓、上を駆ける分散和音
        private static float[] BossTheme()
        {
            const float beat = 0.4f;
            const int bars = 8;
            var b = Buffer(bars * 4 * beat);
            float[][] roots = { new[] { 55f, 110f, 130.8f, 164.8f }, new[] { 43.65f, 87.3f, 110f, 130.8f }, new[] { 49f, 98f, 123.5f, 146.8f }, new[] { 41.2f, 82.4f, 103.8f, 123.5f } };
            for (int bar = 0; bar < bars; bar++)
            {
                var chord = roots[bar % 4];
                float barStart = bar * 4 * beat;
                for (int e = 0; e < 8; e++)
                {
                    float t = barStart + e * beat / 2f;
                    Tone(b, t, beat / 2f * 0.9f, chord[0] * (e % 2 == 0 ? 1f : 2f), chord[0] * (e % 2 == 0 ? 1f : 2f), Wave.Square, 0.16f, duty: 0.5f);
                    Noise(b, t, 0.03f, 0.05f, 0.9f);
                }
                for (int q = 0; q < 4; q++)
                {
                    float t = barStart + q * beat;
                    if (q % 2 == 0) Tone(b, t, 0.18f, 150f, 40f, Wave.Sine, 0.6f);
                    else Noise(b, t, 0.12f, 0.25f, 0.5f);
                }
                for (int s = 0; s < 16; s++)
                {
                    float f = chord[1 + s % 3] * 4f;
                    Tone(b, barStart + s * beat / 4f, beat / 4f * 0.8f, f, f, Wave.Square, 0.045f, duty: 0.25f);
                }
            }
            Echo(b, 0.3f, 0.25f);
            return b;
        }

        // タイトル: やわらかい和音と鐘の旋律
        private static float[] TitleTheme()
        {
            const float length = 24f;
            var b = Buffer(length);
            Drone(b, 55f, 0.1f, 1f / length);
            float[][] chords = { new[] { 220f, 261.6f, 329.6f }, new[] { 174.6f, 220f, 261.6f }, new[] { 261.6f, 329.6f, 392f }, new[] { 196f, 246.9f, 293.7f } };
            for (int i = 0; i < 4; i++)
                foreach (float f in chords[i]) Tone(b, i * 6f, 6f, f, f, Wave.Triangle, 0.05f, attack: 1.5f, release: 2f);
            float[] melody = { 659.3f, 587.3f, 523.3f, 587.3f, 659.3f, 784f, 659.3f, 523.3f, 587.3f, 523.3f, 440f, 392f };
            for (int i = 0; i < melody.Length; i++) Bell(b, 0.5f + i * 1.9f, melody[i], 0.14f);
            Echo(b, 0.45f, 0.45f);
            return b;
        }

        // ---------- 部品 ----------

        private static float[] Buffer(float seconds) => new float[Mathf.CeilToInt(seconds * Rate)];

        private static float Osc(Wave wave, float phase, float duty)
        {
            phase -= Mathf.Floor(phase);
            switch (wave)
            {
                case Wave.Square: return phase < duty ? 1f : -1f;
                case Wave.Triangle: return 1f - 4f * Mathf.Abs(phase - 0.5f);
                case Wave.Saw: return 2f * phase - 1f;
                default: return Mathf.Sin(phase * Mathf.PI * 2f);
            }
        }

        // f0 から f1 へ音程を変えながら鳴らす。音量は attack で立ち上がり、最後に向けて下がる
        private static void Tone(float[] b, float start, float duration, float f0, float f1, Wave wave, float volume,
            float attack = 0.004f, float release = -1f, float duty = 0.5f, float vibrato = 0f)
        {
            int s0 = (int)(start * Rate), n = (int)(duration * Rate);
            if (release < 0f) release = duration;
            float phase = 0f;
            for (int i = 0; i < n && s0 + i < b.Length; i++)
            {
                float t = i / (float)Rate;
                float k = n > 1 ? i / (float)(n - 1) : 0f;
                float f = f0 * Mathf.Pow(f1 / f0, k);
                if (vibrato > 0f) f *= 1f + 0.03f * Mathf.Sin(t * vibrato * Mathf.PI * 2f);
                phase += f / Rate;
                float env = Mathf.Min(1f, t / Mathf.Max(attack, 0.0001f));
                float left = duration - t;
                if (left < release) env *= Mathf.Pow(Mathf.Max(0f, left / release), 1.6f);
                b[s0 + i] += Osc(wave, phase, duty) * volume * env;
            }
        }

        // ノイズ。lowpass が小さいほどこもった音
        private static void Noise(float[] b, float start, float duration, float volume, float lowpass, float attack = 0.002f, float release = -1f)
        {
            int s0 = (int)(start * Rate), n = (int)(duration * Rate);
            if (release < 0f) release = duration;
            uint seed = 22222u + (uint)s0;
            float y = 0f;
            for (int i = 0; i < n && s0 + i < b.Length; i++)
            {
                seed = seed * 1664525u + 1013904223u;
                float x = ((seed >> 9) & 0x7fff) / 16384f - 1f;
                y += lowpass * (x - y);
                float t = i / (float)Rate;
                float env = Mathf.Min(1f, t / Mathf.Max(attack, 0.0001f));
                float left = duration - t;
                if (left < release) env *= Mathf.Max(0f, left / release);
                b[s0 + i] += y * volume * env;
            }
        }

        private static void Arp(float[] b, float[] notes, float step, float lastLength, Wave wave, float volume, float duty = 0.5f)
        {
            for (int i = 0; i < notes.Length; i++)
            {
                bool last = i == notes.Length - 1;
                Tone(b, i * step, last ? lastLength : step * 1.1f, notes[i], notes[i], wave, volume, duty: duty);
            }
        }

        // 鐘: 澄んだ音がすっと消える
        private static void Bell(float[] b, float start, float f, float volume)
        {
            Tone(b, start, 1.6f, f, f, Wave.Sine, volume, attack: 0.003f, release: 1.6f);
            Tone(b, start, 0.8f, f * 2.01f, f * 2.01f, Wave.Sine, volume * 0.35f, attack: 0.003f, release: 0.8f);
        }

        // 曲の長さでちょうど一周するように揺れる、低いうなり
        private static void Drone(float[] b, float f, float volume, float lfo)
        {
            for (int i = 0; i < b.Length; i++)
            {
                float t = i / (float)Rate;
                float amp = 0.75f + 0.25f * Mathf.Sin(t * lfo * Mathf.PI * 2f);
                b[i] += Mathf.Sin(t * f * Mathf.PI * 2f) * volume * amp;
            }
        }

        // こだま。曲の頭に戻ったときにつながるよう、はみ出た分は頭に足す
        private static void Echo(float[] b, float delay, float feedback)
        {
            int d = (int)(delay * Rate);
            var copy = (float[])b.Clone();
            for (int pass = 1; pass <= 3; pass++)
            {
                float g = Mathf.Pow(feedback, pass);
                for (int i = 0; i < copy.Length; i++) b[(i + d * pass) % b.Length] += copy[i] * g;
            }
        }

        private static AudioClip ToClip(string name, float[] b, float normalize = 0.9f)
        {
            float peak = 0.0001f;
            foreach (float v in b) peak = Mathf.Max(peak, Mathf.Abs(v));
            float gain = peak > normalize ? normalize / peak : 1f;
            for (int i = 0; i < b.Length; i++) b[i] = (float)Math.Tanh(b[i] * gain * 1.1f);
            var clip = AudioClip.Create(name, b.Length, 1, Rate, false);
            clip.SetData(b, 0);
            return clip;
        }
    }
}
