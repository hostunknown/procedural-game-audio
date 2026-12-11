using System;
using System.Collections.Generic;
using System.IO;

public static class Synth
{
    public const int SR = 44100;

    public class Buf
    {
        public float[] L;
        public float[] R;
        public Buf(int n) { L = new float[n]; R = new float[n]; }
        public Buf(float seconds) : this((int)(seconds * SR)) { }
        public int Length => L.Length;
        public void Add(int i, float v, float pan)
        {
            if (i < 0 || i >= L.Length) return;
            float p = (pan + 1f) * 0.5f;
            L[i] += v * (float)Math.Cos(p * Math.PI * 0.5);
            R[i] += v * (float)Math.Sin(p * Math.PI * 0.5);
        }
        public void AddMono(int i, float v) { if (i >= 0 && i < L.Length) { L[i] += v * 0.7071f; R[i] += v * 0.7071f; } }
    }

    private static Random rng = new Random(7);
    public static void Seed(string key) { uint h = 2166136261; foreach (char c in key) { h ^= c; h *= 16777619; } rng = new Random((int)(h & 0x7fffffff)); }
    public static void Seed(int seed) => rng = new Random(seed);
    public static float Rand() => (float)rng.NextDouble() * 2f - 1f;
    public static float Note(float semisFromA4) => 440f * (float)Math.Pow(2.0, semisFromA4 / 12.0);
    public const float TAU = (float)(Math.PI * 2.0);

    public static float Saw(double ph) { double x = ph - Math.Floor(ph); return (float)(2.0 * x - 1.0); }
    public static float Tri(double ph) { double x = ph - Math.Floor(ph); return (float)(x < 0.5 ? 4.0 * x - 1.0 : 3.0 - 4.0 * x); }
    public static float Sq(double ph) { double x = ph - Math.Floor(ph); return x < 0.5 ? 1f : -1f; }

    public static void WriteWav(string path, Buf b)
    {
        using (BinaryWriter w = new BinaryWriter(File.Create(path)))
        {
            int n = b.Length;
            int bytes = n * 4;
            w.Write(new[] { 'R', 'I', 'F', 'F' });
            w.Write(36 + bytes);
            w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
            w.Write(16);
            w.Write((short)1);
            w.Write((short)2);
            w.Write(SR);
            w.Write(SR * 4);
            w.Write((short)4);
            w.Write((short)16);
            w.Write(new[] { 'd', 'a', 't', 'a' });
            w.Write(bytes);
            for (int i = 0; i < n; i++)
            {
                w.Write((short)(Math.Max(-1f, Math.Min(1f, b.L[i])) * 32767f));
                w.Write((short)(Math.Max(-1f, Math.Min(1f, b.R[i])) * 32767f));
            }
        }
    }

    public static void Normalize(Buf b, float peak)
    {
        float m = 0.0001f;
        for (int i = 0; i < b.Length; i++) m = Math.Max(m, Math.Max(Math.Abs(b.L[i]), Math.Abs(b.R[i])));
        float k = peak / m;
        for (int i = 0; i < b.Length; i++) { b.L[i] *= k; b.R[i] *= k; }
    }

    public static void FadeEdges(Buf b, float inSec, float outSec)
    {
        int a = (int)(inSec * SR), c = (int)(outSec * SR);
        for (int i = 0; i < a && i < b.Length; i++) { float g = (float)i / a; b.L[i] *= g; b.R[i] *= g; }
        for (int i = 0; i < c && i < b.Length; i++) { int j = b.Length - 1 - i; float g = (float)i / c; b.L[j] *= g; b.R[j] *= g; }
    }

    public class OnePole
    {
        private float z;
        public float Low(float x, float cutoff) { float a = 1f - (float)Math.Exp(-TAU * cutoff / SR); z += a * (x - z); return z; }
        public float High(float x, float cutoff) => x - Low(x, cutoff);
    }

    public class Biquad
    {
        private float x1, x2, y1, y2, b0, b1, b2, a1, a2;
        public void BandPass(float f, float q)
        {
            float w = TAU * f / SR, al = (float)Math.Sin(w) / (2f * q), c = (float)Math.Cos(w), a0 = 1f + al;
            b0 = al / a0; b1 = 0f; b2 = -al / a0; a1 = -2f * c / a0; a2 = (1f - al) / a0;
        }
        public void LowPass(float f, float q)
        {
            float w = TAU * f / SR, al = (float)Math.Sin(w) / (2f * q), c = (float)Math.Cos(w), a0 = 1f + al;
            b0 = (1f - c) * 0.5f / a0; b1 = (1f - c) / a0; b2 = b0; a1 = -2f * c / a0; a2 = (1f - al) / a0;
        }
        public float Run(float x) { float y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2; x2 = x1; x1 = x; y2 = y1; y1 = y; return y; }
    }

    public static void Reverb(Buf b, float wet, float room, float damp)
    {
        int[] combs = { 1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617 };
        int[] alls = { 556, 441, 341, 225 };
        for (int ch = 0; ch < 2; ch++)
        {
            float[] src = ch == 0 ? b.L : b.R;
            float[] input = (float[])src.Clone();
            float[] outp = new float[src.Length];
            int spread = ch * 23;
            foreach (int cl in combs)
            {
                int len = cl + spread;
                float[] buf = new float[len];
                int idx = 0;
                float store = 0f;
                for (int i = 0; i < src.Length; i++)
                {
                    float o = buf[idx];
                    store = o * (1f - damp) + store * damp;
                    buf[idx] = input[i] * 0.015f + store * room;
                    outp[i] += o;
                    if (++idx >= len) idx = 0;
                }
            }
            foreach (int al in alls)
            {
                int len = al + spread;
                float[] buf = new float[len];
                int idx = 0;
                for (int i = 0; i < src.Length; i++)
                {
                    float bo = buf[idx];
                    float o = -outp[i] + bo;
                    buf[idx] = outp[i] + bo * 0.5f;
                    outp[i] = o;
                    if (++idx >= len) idx = 0;
                }
            }
            for (int i = 0; i < src.Length; i++) src[i] = src[i] * (1f - wet * 0.5f) + outp[i] * wet * 3f;
        }
    }

    public static void Tone(Buf b, float start, float dur, float f0, float f1, float amp, float attack, float decay, int wave, float pan, float vibrato = 0f)
    {
        int s = (int)(start * SR), n = (int)(dur * SR);
        double ph = 0;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / SR;
            float k = (float)i / n;
            float f = f0 + (f1 - f0) * k;
            if (vibrato > 0f) f *= 1f + vibrato * (float)Math.Sin(TAU * 5.5f * t);
            ph += f / SR;
            float v = wave == 0 ? (float)Math.Sin(TAU * ph) : wave == 1 ? Tri(ph) : wave == 2 ? Saw(ph) : Sq(ph);
            float env = Math.Min(1f, t / Math.Max(0.0005f, attack)) * (float)Math.Exp(-t * decay);
            b.Add(s + i, v * env * amp, pan);
        }
    }

    public static void Noise(Buf b, float start, float dur, float amp, float attack, float decay, float low, float high, float pan, float sweepTo = -1f)
    {
        int s = (int)(start * SR), n = (int)(dur * SR);
        OnePole lp = new OnePole(), hp = new OnePole();
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / SR;
            float k = (float)i / n;
            float cut = sweepTo > 0f ? high + (sweepTo - high) * k : high;
            float v = hp.High(lp.Low(Rand(), cut), low);
            float env = Math.Min(1f, t / Math.Max(0.0005f, attack)) * (float)Math.Exp(-t * decay);
            b.Add(s + i, v * env * amp, pan);
        }
    }

    public static void BandNoise(Buf b, float start, float dur, float amp, float attack, float decay, float f0, float f1, float q, float pan)
    {
        int s = (int)(start * SR), n = (int)(dur * SR);
        Biquad bp = new Biquad();
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / SR;
            if ((i & 31) == 0) bp.BandPass(f0 + (f1 - f0) * (float)i / n, q);
            float env = Math.Min(1f, t / Math.Max(0.0005f, attack)) * (float)Math.Exp(-t * decay);
            b.Add(s + i, bp.Run(Rand()) * env * amp, pan);
        }
    }

    public static void Bell(Buf b, float start, float dur, float f, float amp, float decay, float pan, float ratio = 3.5f, float index = 2.2f)
    {
        int s = (int)(start * SR), n = (int)(dur * SR);
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / SR;
            float env = Math.Min(1f, t / 0.003f) * (float)Math.Exp(-t * decay);
            float mod = (float)Math.Sin(TAU * f * ratio * t) * index * (float)Math.Exp(-t * decay * 1.5f);
            b.Add(s + i, (float)Math.Sin(TAU * f * t + mod) * env * amp, pan);
        }
    }

    public static void Pluck(Buf b, float start, float f, float amp, float dur, float bright, float pan)
    {
        int s = (int)(start * SR), n = (int)(dur * SR);
        int len = Math.Max(2, (int)(SR / f));
        float[] d = new float[len];
        for (int i = 0; i < len; i++) d[i] = Rand();
        OnePole lp = new OnePole();
        for (int i = 0; i < len; i++) d[i] = lp.Low(d[i], 1500f + bright * 5000f);
        int idx = 0;
        float last = 0f;
        for (int i = 0; i < n; i++)
        {
            float v = d[idx];
            float nv = (v + last) * 0.4985f;
            last = v;
            d[idx] = nv;
            if (++idx >= len) idx = 0;
            float fade = i > n - 2000 ? (n - i) / 2000f : 1f;
            b.Add(s + i, v * amp * fade, pan);
        }
    }

    public static Buf Variant(float len, Action<Buf> make)
    {
        Buf b = new Buf(len);
        make(b);
        return b;
    }

    public static List<KeyValuePair<string, Func<Buf>>> Sfx()
    {
        var l = new List<KeyValuePair<string, Func<Buf>>>();
        void A(string k, float len, Action<Buf> f, float rev = 0f)
        {
            l.Add(new KeyValuePair<string, Func<Buf>>(k, () =>
            {
                Buf b = Variant(len, f);
                if (rev > 0f) Reverb(b, rev, 0.82f, 0.3f);
                FadeEdges(b, 0.002f, 0.04f);
                return b;
            }));
        }

        A("ui_click", 0.18f, b => { Tone(b, 0, 0.12f, 1250, 900, 0.5f, 0.001f, 40, 0, 0); Noise(b, 0, 0.03f, 0.25f, 0.001f, 120, 2000, 9000, 0); });
        A("ui_hover", 0.1f, b => Tone(b, 0, 0.08f, 1900, 2100, 0.25f, 0.002f, 60, 0, 0));
        A("ui_tab", 0.15f, b => { Tone(b, 0, 0.1f, 880, 880, 0.4f, 0.001f, 35, 1, 0); Tone(b, 0.03f, 0.1f, 1320, 1320, 0.25f, 0.001f, 35, 0, 0); });
        A("ui_open", 0.45f, b => { BandNoise(b, 0, 0.35f, 0.5f, 0.05f, 6, 600, 2400, 2.5f, 0); Tone(b, 0.05f, 0.3f, 660, 990, 0.25f, 0.01f, 9, 0, 0); }, 0.25f);
        A("ui_close", 0.4f, b => { BandNoise(b, 0, 0.3f, 0.5f, 0.02f, 8, 2200, 500, 2.5f, 0); Tone(b, 0, 0.25f, 880, 550, 0.22f, 0.01f, 10, 0, 0); }, 0.2f);
        A("ui_error", 0.4f, b => { Tone(b, 0, 0.14f, 220, 210, 0.45f, 0.002f, 12, 3, 0); Tone(b, 0.15f, 0.2f, 185, 175, 0.45f, 0.002f, 10, 3, 0); });
        A("ui_notice", 0.7f, b => { Bell(b, 0, 0.6f, 1046, 0.35f, 6, -0.2f, 2.0f, 1.2f); Bell(b, 0.08f, 0.6f, 1568, 0.25f, 6, 0.2f, 2.0f, 1.0f); }, 0.3f);
        A("coins", 0.6f, b => { for (int i = 0; i < 6; i++) Bell(b, i * 0.045f + (float)rng.NextDouble() * 0.02f, 0.35f, 2400 + (float)rng.NextDouble() * 1800, 0.25f, 18, Rand() * 0.5f, 1.41f, 3f); }, 0.15f);
        A("coins_spend", 0.5f, b => { for (int i = 0; i < 3; i++) Bell(b, i * 0.07f, 0.3f, 2000 + i * 300, 0.25f, 20, 0, 1.41f, 3f); Noise(b, 0.1f, 0.2f, 0.15f, 0.01f, 20, 1500, 6000, 0); });
        A("pickup", 0.4f, b => { Noise(b, 0, 0.18f, 0.35f, 0.005f, 18, 400, 3500, 0); Tone(b, 0.04f, 0.25f, 700, 1050, 0.3f, 0.005f, 14, 0, 0); });
        A("equip", 0.5f, b => { Noise(b, 0, 0.08f, 0.4f, 0.001f, 40, 1500, 9000, 0); Bell(b, 0.01f, 0.4f, 820, 0.35f, 12, 0, 2.76f, 2.5f); Noise(b, 0.05f, 0.25f, 0.2f, 0.02f, 12, 200, 1500, 0); }, 0.15f);
        A("unequip", 0.4f, b => { Noise(b, 0, 0.25f, 0.3f, 0.01f, 14, 200, 2000, 0); Bell(b, 0.02f, 0.3f, 620, 0.2f, 14, 0, 2.76f, 1.5f); });
        A("craft_done", 0.9f, b => { Noise(b, 0, 0.1f, 0.4f, 0.002f, 30, 300, 4000, 0); Bell(b, 0.08f, 0.8f, 784, 0.3f, 5, -0.2f, 2f, 1f); Bell(b, 0.18f, 0.7f, 1175, 0.25f, 5, 0.2f, 2f, 1f); }, 0.3f);
        A("anvil", 1.0f, b => { Bell(b, 0, 0.9f, 1460, 0.5f, 7, 0, 2.31f, 4f); Bell(b, 0, 0.9f, 2260, 0.25f, 9, 0, 1.73f, 3f); Noise(b, 0, 0.06f, 0.5f, 0.0005f, 60, 2000, 12000, 0); }, 0.2f);
        A("learn", 1.2f, b => { Noise(b, 0, 0.3f, 0.3f, 0.02f, 9, 1500, 7000, 0); Bell(b, 0.15f, 1f, 659, 0.25f, 3.5f, -0.3f, 2f, 0.8f); Bell(b, 0.3f, 1f, 988, 0.25f, 3.5f, 0, 2f, 0.8f); Bell(b, 0.45f, 0.9f, 1319, 0.2f, 3.5f, 0.3f, 2f, 0.8f); }, 0.4f);
        A("loot_open", 0.5f, b => Noise(b, 0, 0.4f, 0.45f, 0.03f, 8, 300, 3000, 0, 1200));
        A("quest_accept", 1.3f, b => { Pluck(b, 0, Note(-9), 0.5f, 1.2f, 0.6f, -0.2f); Pluck(b, 0.12f, Note(-5), 0.5f, 1.1f, 0.6f, 0); Pluck(b, 0.24f, Note(0), 0.5f, 1f, 0.6f, 0.2f); }, 0.35f);
        A("quest_complete", 2.4f, b => { float[] n = { -9, -5, -2, 3, 7 }; for (int i = 0; i < n.Length; i++) { Pluck(b, i * 0.11f, Note(n[i]), 0.45f, 2f, 0.7f, (i - 2) * 0.2f); Bell(b, i * 0.11f, 1.6f, Note(n[i] + 12), 0.12f, 3f, (i - 2) * 0.2f, 2f, 0.6f); } Tone(b, 0.55f, 1.6f, Note(-21), Note(-21), 0.3f, 0.05f, 2f, 1, 0); }, 0.45f);
        A("level_up", 3.0f, b => { float[] n = { -12, -5, 0, 4, 7, 12 }; for (int i = 0; i < n.Length; i++) Bell(b, i * 0.09f, 2.4f, Note(n[i]), 0.3f, 2.2f, (i - 2.5f) * 0.15f, 2f, 1.2f); BandNoise(b, 0, 1.2f, 0.25f, 0.4f, 3f, 2000, 9000, 1.5f, 0); Tone(b, 0.5f, 2f, Note(-24), Note(-24), 0.35f, 0.1f, 1.5f, 1, 0); }, 0.55f);
        A("zone_enter", 3.0f, b => { Tone(b, 0, 2.8f, Note(-17), Note(-17), 0.3f, 0.6f, 1.2f, 1, -0.3f); Tone(b, 0, 2.8f, Note(-10), Note(-10), 0.25f, 0.8f, 1.2f, 1, 0.3f); Bell(b, 0.3f, 2.4f, Note(2), 0.2f, 2f, 0, 2f, 0.6f); }, 0.6f);
        A("save", 0.8f, b => { Bell(b, 0, 0.7f, 1318, 0.25f, 5, -0.2f, 2f, 0.5f); Bell(b, 0.12f, 0.6f, 1760, 0.2f, 5, 0.2f, 2f, 0.5f); }, 0.3f);
        for (int v = 1; v <= 3; v++) { int vv = v; A("swing_" + v, 0.35f, b => BandNoise(b, 0, 0.3f, 0.7f, 0.06f, 9, 500 + vv * 150, 2600 + vv * 300, 1.6f, 0)); }
        for (int v = 1; v <= 3; v++) { int vv = v; A("hit_" + v, 0.4f, b => { Noise(b, 0, 0.22f, 0.8f, 0.001f, 22, 80, 2500 + vv * 400, 0); Tone(b, 0, 0.18f, 160 + vv * 20, 60, 0.6f, 0.001f, 18, 0, 0); Noise(b, 0, 0.03f, 0.4f, 0.0005f, 90, 3000, 12000, 0); }); }
        A("hit_crit", 0.7f, b => { Noise(b, 0, 0.3f, 0.9f, 0.001f, 14, 60, 4000, 0); Tone(b, 0, 0.3f, 130, 45, 0.8f, 0.001f, 10, 0, 0); Bell(b, 0, 0.5f, 1800, 0.3f, 9, 0, 2.4f, 3f); }, 0.25f);
        A("miss", 0.35f, b => BandNoise(b, 0, 0.3f, 0.6f, 0.08f, 8, 2500, 900, 1.4f, 0));
        for (int v = 1; v <= 2; v++) { int vv = v; A("player_hurt_" + v, 0.4f, b => { Noise(b, 0, 0.2f, 0.7f, 0.002f, 18, 100, 1800 + vv * 300, 0); Tone(b, 0, 0.22f, 120, 70, 0.6f, 0.002f, 14, 1, 0); }); }
        A("block_absorb", 0.6f, b => { Bell(b, 0, 0.5f, 520, 0.4f, 8, 0, 1.5f, 2f); BandNoise(b, 0, 0.4f, 0.3f, 0.01f, 9, 1500, 4000, 3f, 0); }, 0.35f);
        A("enemy_death", 1.0f, b => { Noise(b, 0, 0.6f, 0.6f, 0.01f, 5, 80, 1200, 0, 300); Tone(b, 0, 0.7f, 140, 50, 0.5f, 0.01f, 4, 1, 0); }, 0.25f);
        A("player_death", 2.5f, b => { Tone(b, 0, 2.3f, Note(-21), Note(-26), 0.4f, 0.05f, 1.3f, 1, -0.2f); Tone(b, 0, 2.3f, Note(-18), Note(-23), 0.35f, 0.05f, 1.3f, 1, 0.2f); BandNoise(b, 0, 1.5f, 0.3f, 0.3f, 2f, 800, 200, 1.2f, 0); }, 0.6f);
        A("respawn", 2.2f, b => { BandNoise(b, 0, 1.6f, 0.35f, 0.6f, 2f, 400, 5000, 1.5f, 0); float[] n = { -12, -5, 0, 7 }; for (int i = 0; i < 4; i++) Bell(b, 0.3f + i * 0.15f, 1.6f, Note(n[i]), 0.25f, 2.5f, 0, 2f, 0.8f); }, 0.6f);
        A("boss_roar", 2.2f, b => { for (int i = 0; i < 3; i++) Tone(b, 0, 2f, 75 + i * 37, 55 + i * 30, 0.35f, 0.15f, 1.6f, 2, (i - 1) * 0.3f, 0.02f); BandNoise(b, 0, 2f, 0.6f, 0.15f, 1.6f, 500, 300, 2f, 0); }, 0.45f);
        A("cast_charge", 1.6f, b => { BandNoise(b, 0, 1.5f, 0.4f, 0.8f, 0.5f, 400, 3000, 4f, 0); Tone(b, 0, 1.5f, 330, 660, 0.15f, 1f, 0.5f, 0, 0, 0.01f); }, 0.4f);
        A("spell_fire", 0.9f, b => { Noise(b, 0, 0.8f, 0.7f, 0.02f, 4, 120, 2500, 0, 800); Tone(b, 0, 0.3f, 180, 80, 0.4f, 0.005f, 9, 0, 0); }, 0.3f);
        A("spell_frost", 1.0f, b => { for (int i = 0; i < 7; i++) Bell(b, i * 0.05f, 0.7f, 2500 + (float)rng.NextDouble() * 2500, 0.18f, 7, Rand() * 0.6f, 3.1f, 1.5f); Noise(b, 0, 0.5f, 0.3f, 0.01f, 7, 3000, 12000, 0); }, 0.45f);
        A("spell_holy", 1.3f, b => { Bell(b, 0, 1.2f, Note(3), 0.3f, 3f, -0.3f, 2f, 0.6f); Bell(b, 0.05f, 1.2f, Note(10), 0.25f, 3f, 0.3f, 2f, 0.6f); BandNoise(b, 0, 0.8f, 0.3f, 0.1f, 4f, 3000, 8000, 2f, 0); }, 0.55f);
        A("spell_void", 1.0f, b => { Tone(b, 0, 0.9f, 220, 70, 0.4f, 0.01f, 4, 2, 0, 0.03f); BandNoise(b, 0, 0.8f, 0.4f, 0.05f, 4, 1200, 300, 3f, 0); }, 0.5f);
        A("spell_star", 1.0f, b => { Tone(b, 0, 0.6f, 1800, 600, 0.25f, 0.005f, 6, 0, 0); for (int i = 0; i < 5; i++) Bell(b, 0.02f + i * 0.04f, 0.6f, 1500 + i * 400, 0.15f, 7, Rand() * 0.5f, 2.2f, 1.2f); }, 0.5f);
        A("spell_lightning", 0.9f, b => { for (int i = 0; i < 4; i++) Noise(b, i * 0.05f, 0.12f, 0.8f, 0.0005f, 30, 500, 9000, Rand() * 0.4f); Noise(b, 0.05f, 0.7f, 0.5f, 0.01f, 5, 40, 500, 0); }, 0.3f);
        A("spell_nature", 0.8f, b => { for (int i = 0; i < 6; i++) Noise(b, i * 0.06f, 0.1f, 0.5f, 0.002f, 25, 600, 4000, Rand() * 0.5f); Tone(b, 0, 0.4f, 110, 70, 0.4f, 0.01f, 8, 0, 0); });
        A("spell_heal", 1.5f, b => { float[] n = { 0, 4, 7, 12 }; for (int i = 0; i < 4; i++) Bell(b, i * 0.08f, 1.3f, Note(n[i] + 3), 0.22f, 2.8f, (i - 1.5f) * 0.2f, 1.0f, 0.4f); BandNoise(b, 0, 1f, 0.2f, 0.3f, 3f, 2500, 6000, 2f, 0); }, 0.55f);
        A("spell_shield", 1.0f, b => { Tone(b, 0, 0.9f, 300, 300, 0.3f, 0.05f, 3.5f, 1, 0, 0.02f); Tone(b, 0, 0.9f, 452, 452, 0.2f, 0.05f, 3.5f, 1, 0, 0.02f); Bell(b, 0, 0.8f, 900, 0.2f, 5, 0, 1.5f, 1f); }, 0.5f);
        A("spell_buff", 1.0f, b => { BandNoise(b, 0, 0.8f, 0.4f, 0.2f, 3f, 300, 4000, 2f, 0); Tone(b, 0, 0.8f, 220, 440, 0.25f, 0.2f, 3f, 2, 0); }, 0.4f);
        A("spell_slam", 1.0f, b => { Tone(b, 0, 0.6f, 90, 35, 0.9f, 0.001f, 6, 0, 0); Noise(b, 0, 0.7f, 0.7f, 0.001f, 6, 30, 900, 0, 200); Noise(b, 0, 0.05f, 0.5f, 0.0005f, 60, 1000, 8000, 0); }, 0.35f);
        A("spell_shout", 1.0f, b => { Tone(b, 0, 0.8f, 160, 120, 0.4f, 0.05f, 3.5f, 2, 0, 0.03f); BandNoise(b, 0, 0.8f, 0.6f, 0.05f, 3.5f, 700, 500, 3f, 0); BandNoise(b, 0, 0.8f, 0.4f, 0.05f, 3.5f, 1200, 900, 4f, 0); }, 0.4f);
        A("spell_blink", 0.6f, b => { Tone(b, 0, 0.3f, 400, 2400, 0.3f, 0.002f, 8, 0, -0.5f); Tone(b, 0.12f, 0.3f, 2400, 600, 0.3f, 0.002f, 8, 0, 0.5f); Noise(b, 0, 0.2f, 0.3f, 0.002f, 15, 2000, 10000, 0); }, 0.35f);
        A("spell_charge", 0.8f, b => { BandNoise(b, 0, 0.35f, 0.6f, 0.2f, 3f, 300, 1800, 1.5f, 0); Tone(b, 0.3f, 0.4f, 110, 40, 0.8f, 0.001f, 8, 0, 0); Noise(b, 0.3f, 0.4f, 0.6f, 0.001f, 9, 60, 2000, 0); });
        A("spell_interrupt", 0.6f, b => { Bell(b, 0, 0.5f, 700, 0.4f, 9, 0, 1.41f, 4f); Noise(b, 0, 0.08f, 0.6f, 0.0005f, 40, 1500, 10000, 0); }, 0.25f);
        A("spell_drain", 1.2f, b => { Tone(b, 0, 1.1f, 330, 110, 0.3f, 0.2f, 2f, 2, 0, 0.04f); BandNoise(b, 0, 1.1f, 0.4f, 0.2f, 2f, 1500, 400, 4f, 0); }, 0.4f);
        A("gather_chop", 0.5f, b => { Noise(b, 0, 0.12f, 0.8f, 0.0005f, 30, 150, 3500, 0); Tone(b, 0, 0.15f, 220, 120, 0.6f, 0.001f, 25, 1, 0); }, 0.15f);
        A("gather_mine", 0.6f, b => { Bell(b, 0, 0.5f, 1900, 0.4f, 12, 0, 2.37f, 3f); Noise(b, 0, 0.1f, 0.6f, 0.0005f, 40, 800, 9000, 0); Noise(b, 0.02f, 0.25f, 0.3f, 0.01f, 14, 100, 1500, 0); }, 0.15f);
        A("gather_pick", 0.4f, b => Noise(b, 0, 0.3f, 0.45f, 0.01f, 12, 800, 5000, 0, 2000));
        A("gather_done", 0.6f, b => { Pluck(b, 0, Note(3), 0.4f, 0.5f, 0.6f, 0); Pluck(b, 0.08f, Note(10), 0.4f, 0.5f, 0.6f, 0); });
        for (int v = 1; v <= 4; v++) { int vv = v; A("step_" + v, 0.25f, b => { Noise(b, 0, 0.12f, 0.6f, 0.003f, 30, 120 + vv * 30, 1800 + vv * 200, 0); Tone(b, 0, 0.06f, 90, 60, 0.3f, 0.002f, 40, 0, 0); }); }
        A("jump", 0.3f, b => Noise(b, 0, 0.2f, 0.4f, 0.01f, 15, 200, 2000, 0));
        A("land", 0.4f, b => { Noise(b, 0, 0.2f, 0.7f, 0.001f, 18, 60, 1500, 0); Tone(b, 0, 0.12f, 80, 45, 0.6f, 0.001f, 20, 0, 0); });
        A("splash", 0.9f, b => { Noise(b, 0, 0.8f, 0.8f, 0.002f, 5, 200, 7000, 0, 1500); for (int i = 0; i < 6; i++) Tone(b, 0.1f + i * 0.07f, 0.05f, 900 + i * 120, 1600, 0.15f, 0.002f, 40, 0, Rand() * 0.6f); }, 0.2f);
        return l;
    }

    public static List<KeyValuePair<string, Func<Buf>>> Ambiences()
    {
        return new List<KeyValuePair<string, Func<Buf>>>
        {
            new KeyValuePair<string, Func<Buf>>("forest_birds", () => Ambience(30f, 0.5f, 800f, b =>
            {
                for (int i = 0; i < 22; i++)
                {
                    float t = (float)rng.NextDouble() * 28f;
                    float f = 2600 + (float)rng.NextDouble() * 1800;
                    int notes = 2 + rng.Next(4);
                    for (int k = 0; k < notes; k++) Tone(b, t + k * 0.11f, 0.08f, f, f * (1.1f + (float)rng.NextDouble() * 0.3f), 0.1f, 0.005f, 30, 0, Rand() * 0.8f);
                }
            })),
            new KeyValuePair<string, Func<Buf>>("snow_wind", () => Ambience(30f, 0.9f, 1600f, b =>
            {
                for (int i = 0; i < 6; i++) BandNoise(b, (float)rng.NextDouble() * 25f, 5f, 0.25f, 2f, 0.4f, 900, 1600, 6f, Rand() * 0.7f);
            })),
            new KeyValuePair<string, Func<Buf>>("night_drone", () => Ambience(30f, 0.35f, 400f, b =>
            {
                Tone(b, 0, 30f, 55f, 55f, 0.25f, 4f, 0f, 1, -0.3f, 0.004f);
                Tone(b, 0, 30f, 82.4f, 82.4f, 0.18f, 4f, 0f, 1, 0.3f, 0.005f);
                for (int i = 0; i < 6; i++) Bell(b, (float)rng.NextDouble() * 27f, 3f, Note(-9 + rng.Next(3) * 3), 0.06f, 1.4f, Rand() * 0.8f, 1.5f, 0.6f);
            })),
            new KeyValuePair<string, Func<Buf>>("summer_cicadas", () => Ambience(30f, 0.45f, 1200f, b =>
            {
                for (int i = 0; i < 14; i++)
                {
                    float t = (float)rng.NextDouble() * 27f;
                    int sStart = (int)(t * SR), n = (int)(2.2f * SR);
                    float pan = Rand() * 0.8f;
                    for (int k = 0; k < n; k++)
                    {
                        float tt = (float)k / SR;
                        float gate = (float)Math.Max(0, Math.Sin(TAU * 26f * tt));
                        float env = (float)Math.Sin(Math.PI * tt / 2.2f);
                        b.Add(sStart + k, (float)Math.Sin(TAU * 4800f * tt) * gate * env * 0.03f, pan);
                    }
                }
            })),
            new KeyValuePair<string, Func<Buf>>("deep_cave", () => Ambience(30f, 0.3f, 300f, b =>
            {
                Tone(b, 0, 30f, 41.2f, 41.2f, 0.3f, 5f, 0f, 1, 0, 0.003f);
                for (int i = 0; i < 5; i++) BandNoise(b, (float)rng.NextDouble() * 25f, 4f, 0.12f, 1.5f, 0.6f, 300, 700, 8f, Rand() * 0.8f);
            }))
        };
    }

    public static Buf Ambience(float seconds, float windAmp, float windCut, Action<Buf> extra)
    {
        float tail = 4f;
        Buf b = new Buf(seconds + tail);
        OnePole l1 = new OnePole(), l2 = new OnePole();
        float gust = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = (float)i / SR;
            gust = 0.55f + 0.45f * (float)(Math.Sin(TAU * t / 9.7f) * 0.6 + Math.Sin(TAU * t / 4.3f + 1.3) * 0.4);
            float cut = windCut * (0.6f + 0.6f * gust);
            b.L[i] += l1.Low(Rand(), cut) * windAmp * gust;
            b.R[i] += l2.Low(Rand(), cut * 1.07f) * windAmp * gust;
        }
        extra(b);
        Reverb(b, 0.35f, 0.8f, 0.4f);
        return Loop(b, seconds, tail);
    }

    public static Buf Loop(Buf b, float seconds, float tail)
    {
        int n = (int)(seconds * SR), tn = Math.Min((int)(tail * SR), b.Length - n);
        Buf o = new Buf(n);
        Array.Copy(b.L, o.L, n);
        Array.Copy(b.R, o.R, n);
        for (int i = 0; i < tn; i++)
        {
            o.L[i] += b.L[n + i];
            o.R[i] += b.R[n + i];
        }
        return o;
    }

    public class Song
    {
        public string name;
        public float bpm;
        public int key;
        public int[] scale;
        public int[][] chords;
        public int bars;
        public float padAmp, padCut, arpAmp, melodyAmp, bassAmp, bellAmp;
        public bool bells, flute, saw;
        public float reverb = 0.45f;
        public int arpEvery = 2;
    }

    public static readonly int[] Minor = { 0, 2, 3, 5, 7, 8, 10 };
    public static readonly int[] Major = { 0, 2, 4, 5, 7, 9, 11 };
    public static readonly int[] Dorian = { 0, 2, 3, 5, 7, 9, 10 };
    public static readonly int[] Lydian = { 0, 2, 4, 6, 7, 9, 11 };

    public static List<Song> Songs()
    {
        return new List<Song>
        {
            new Song { name = "menu_dorian", bpm = 66, key = -7, scale = Dorian, bars = 24, padAmp = 0.22f, padCut = 1400, arpAmp = 0.28f, melodyAmp = 0.2f, bassAmp = 0.35f, bellAmp = 0.08f, flute = true, bells = true,
                chords = new[] { new[] { 0, 3, 7, 10 }, new[] { -2, 2, 5, 9 }, new[] { -4, 0, 3, 7 }, new[] { -5, -1, 2, 5 }, new[] { 0, 3, 7, 14 }, new[] { 5, 9, 12, 16 }, new[] { -4, 0, 3, 10 }, new[] { -5, 2, 5, 7 } } },
            new Song { name = "meadow_lydian", bpm = 74, key = -2, scale = Lydian, bars = 24, padAmp = 0.16f, padCut = 1600, arpAmp = 0.3f, melodyAmp = 0.16f, bassAmp = 0.28f, bellAmp = 0.05f, flute = true,
                chords = new[] { new[] { 0, 4, 7, 11 }, new[] { 2, 6, 9, 14 }, new[] { -3, 0, 4, 7 }, new[] { -5, -1, 2, 7 } } },
            new Song { name = "frost_minor", bpm = 58, key = -5, scale = Minor, bars = 20, padAmp = 0.2f, padCut = 2200, arpAmp = 0.12f, melodyAmp = 0.12f, bassAmp = 0.22f, bellAmp = 0.16f, bells = true, arpEvery = 4,
                chords = new[] { new[] { 0, 3, 7, 14 }, new[] { -4, 0, 3, 10 }, new[] { -9, -5, -2, 3 }, new[] { -2, 2, 5, 12 } } },
            new Song { name = "shadow_minor", bpm = 52, key = -8, scale = Minor, bars = 18, padAmp = 0.24f, padCut = 900, arpAmp = 0.1f, melodyAmp = 0.1f, bassAmp = 0.3f, bellAmp = 0.1f, bells = true, arpEvery = 4, reverb = 0.6f,
                chords = new[] { new[] { 0, 3, 7, 10 }, new[] { 1, 5, 8, 12 }, new[] { -4, 0, 3, 7 }, new[] { -1, 3, 6, 10 } } },
            new Song { name = "sunrise_major", bpm = 72, key = 0, scale = Major, bars = 24, padAmp = 0.18f, padCut = 1900, arpAmp = 0.26f, melodyAmp = 0.15f, bassAmp = 0.3f, bellAmp = 0.06f, saw = true, flute = true,
                chords = new[] { new[] { 0, 4, 7, 11 }, new[] { 5, 9, 12, 16 }, new[] { -3, 0, 4, 9 }, new[] { 7, 11, 14, 17 } } }
        };
    }

    public static Buf RenderSong(Song s)
    {
        float beat = 60f / s.bpm;
        float bar = beat * 4f;
        float length = s.bars * bar;
        float tail = 6f;
        Buf b = new Buf(length + tail);
        int chordBars = 2;

        for (int c = 0; c * chordBars < s.bars; c++)
        {
            int[] chord = s.chords[c % s.chords.Length];
            float start = c * chordBars * bar;
            float dur = chordBars * bar + 1.6f;
            for (int v = 0; v < chord.Length; v++)
            {
                float f = Note(s.key + chord[v] - 12);
                Pad(b, start, dur, f, s.padAmp / chord.Length, s.padCut, (v - 1.5f) * 0.35f, s.saw);
            }
            Tone(b, start, chordBars * bar + 0.4f, Note(s.key + chord[0] - 36), Note(s.key + chord[0] - 36), s.bassAmp, 0.4f, 0.25f, 1, 0);
            Tone(b, start + bar, bar + 0.4f, Note(s.key + chord[0] - 36), Note(s.key + chord[0] - 36), s.bassAmp * 0.7f, 0.2f, 0.4f, 1, 0);

            int[] pattern = { 0, 1, 2, 3, 2, 1, 3, 2 };
            for (int step = 0; step < chordBars * 8; step++)
            {
                if (step % s.arpEvery != 0) continue;
                if (rng.NextDouble() < 0.12) continue;
                int n = chord[pattern[step % pattern.Length] % chord.Length];
                float t = start + step * beat * 0.5f;
                Pluck(b, t, Note(s.key + n), s.arpAmp * (step % 8 == 0 ? 1f : 0.75f), 2.2f, 0.45f, (float)Math.Sin(step * 0.7) * 0.5f);
            }

            if (s.bells && c % 2 == 1)
                Bell(b, start + bar * 0.5f, 4f, Note(s.key + chord[chord.Length - 1] + 12), s.bellAmp, 1.3f, Rand() * 0.6f, 3.5f, 1.4f);
        }

        if (s.flute)
        {
            int degree = 4;
            for (int phrase = 0; phrase < s.bars / 4; phrase++)
            {
                if (phrase % 3 == 2) continue;
                float t = phrase * 4 * bar + bar;
                int notes = 4 + rng.Next(3);
                for (int k = 0; k < notes; k++)
                {
                    degree = Math.Max(0, Math.Min(11, degree + rng.Next(-2, 3)));
                    int semis = s.scale[degree % 7] + 12 * (degree / 7);
                    float len = beat * (rng.NextDouble() < 0.4 ? 2f : 1f);
                    Flute(b, t, len * 1.15f, Note(s.key + semis), s.melodyAmp, 0.15f);
                    t += len;
                }
            }
        }

        Reverb(b, s.reverb, 0.86f, 0.35f);
        return Loop(b, length, tail);
    }

    public static void Pad(Buf b, float start, float dur, float f, float amp, float cutoff, float pan, bool bright)
    {
        int s = (int)(start * SR), n = (int)(dur * SR);
        OnePole lp = new OnePole(), lp2 = new OnePole();
        double p1 = rng.NextDouble(), p2 = rng.NextDouble(), p3 = rng.NextDouble();
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / SR;
            p1 += f * 1.003 / SR;
            p2 += f * 0.997 / SR;
            p3 += f * 0.5 / SR;
            float v = (Saw(p1) + Saw(p2)) * 0.5f + (float)Math.Sin(TAU * p3) * 0.4f;
            float cut = cutoff * (0.75f + 0.25f * (float)Math.Sin(TAU * t / 6f)) * (bright ? 1.3f : 1f);
            v = lp2.Low(lp.Low(v, cut), cut);
            float env = Math.Min(1f, t / 1.4f) * Math.Min(1f, (dur - t) / 1.6f);
            b.Add(s + i, v * env * amp, pan);
        }
    }

    public static void Flute(Buf b, float start, float dur, float f, float amp, float pan)
    {
        int s = (int)(start * SR), n = (int)(dur * SR);
        double ph = 0;
        OnePole lp = new OnePole();
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / SR;
            float vib = 1f + 0.006f * (float)Math.Sin(TAU * 5f * t) * Math.Min(1f, t / 0.4f);
            ph += f * vib / SR;
            float v = (float)Math.Sin(TAU * ph) + 0.25f * (float)Math.Sin(TAU * ph * 2) + lp.Low(Rand(), 2500f) * 0.15f;
            float env = Math.Min(1f, t / 0.12f) * Math.Min(1f, (dur - t) / 0.25f);
            b.Add(s + i, v * env * amp, pan);
        }
    }
}
