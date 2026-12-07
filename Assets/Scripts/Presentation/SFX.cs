// OWNER: Presentation agent. Fully procedural audio (no audio files).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DarkRoad
{
    public static class SFX
    {
        const int SR = 44100;
        const int PoolSize = 28;
        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        static AudioSource[] pool;
        static int poolNext;
        static GameObject root;
        static bool inited;
        static System.Random rng = new System.Random(1337);
        static readonly HashSet<string> warned = new HashSet<string>();

        // ------------------------------------------------------------------ public API
        public static void Init()
        {
            if (inited) return;
            inited = true;
            try
            {
                root = new GameObject("SFX");
                UnityEngine.Object.DontDestroyOnLoad(root);
                pool = new AudioSource[PoolSize];
                for (int i = 0; i < PoolSize; i++)
                {
                    var go = new GameObject("sfx_" + i);
                    go.transform.SetParent(root.transform, false);
                    var a = go.AddComponent<AudioSource>();
                    a.playOnAwake = false;
                    a.dopplerLevel = 0f;
                    pool[i] = a;
                }
                BuildAll();
            }
            catch (Exception e) { Debug.LogError("[SFX] Init failed: " + e); }
        }

        public static AudioClip Clip(string id)
        {
            if (!inited) Init();
            if (id != null && clips.TryGetValue(id, out var c)) return c;
            if (id != null && warned.Add(id)) Debug.LogWarning("[SFX] unknown id " + id);
            return null;
        }

        public static void Play(string id, Vector3 pos, float vol = 1f)
        {
            var c = Clip(id); if (c == null || pool == null) return;
            var a = NextSource(); if (a == null) return;
            a.transform.position = pos;
            a.spatialBlend = 1f;
            a.rolloffMode = AudioRolloffMode.Logarithmic;
            a.minDistance = 3f; a.maxDistance = 150f;
            a.pitch = 1f + (float)(rng.NextDouble() - 0.5) * 0.08f;
            a.clip = c; a.volume = Mathf.Clamp01(vol); a.loop = false;
            a.Play();
        }

        public static void Play2D(string id, float vol = 1f)
        {
            var c = Clip(id); if (c == null || pool == null) return;
            var a = NextSource(); if (a == null) return;
            a.spatialBlend = 0f;
            a.pitch = 1f;
            a.clip = c; a.volume = Mathf.Clamp01(vol); a.loop = false;
            a.Play();
        }

        public static AudioSource Loop(string id, Transform parent, float vol = 1f)
        {
            var c = Clip(id); if (c == null) return null;
            var go = new GameObject("loop_" + id);
            if (parent != null) { go.transform.SetParent(parent, false); }
            else if (root != null) go.transform.SetParent(root.transform, false);
            var a = go.AddComponent<AudioSource>();
            a.clip = c; a.loop = true; a.volume = vol; a.playOnAwake = false;
            a.spatialBlend = parent != null ? 1f : 0f;
            a.rolloffMode = AudioRolloffMode.Logarithmic;
            a.minDistance = 3f; a.maxDistance = 120f; a.dopplerLevel = 0f;
            a.time = (float)(rng.NextDouble() * c.length * 0.9);
            a.Play();
            return a;
        }

        static AudioSource NextSource()
        {
            for (int i = 0; i < PoolSize; i++)
            {
                int k = (poolNext + i) % PoolSize;
                if (pool[k] != null && !pool[k].isPlaying) { poolNext = (k + 1) % PoolSize; return pool[k]; }
            }
            var a = pool[poolNext]; poolNext = (poolNext + 1) % PoolSize;
            if (a != null) a.Stop();
            return a;
        }

        // ------------------------------------------------------------------ synthesis helpers
        static float Rnd() => (float)(rng.NextDouble() * 2.0 - 1.0);
        static int N(float sec) => Mathf.Max(1, (int)(sec * SR));
        static float Dist(float x, float drive) => (float)(Math.Tanh(x * drive) / Math.Tanh(drive));
        static float Env(float t, float a, float d) => t < a ? t / a : Mathf.Exp(-(t - a) / d);

        static void Add(string id, float[] d, float gain = 0.9f)
        {
            float peak = 0.0001f;
            for (int i = 0; i < d.Length; i++) peak = Mathf.Max(peak, Mathf.Abs(d[i]));
            float g = gain / peak;
            for (int i = 0; i < d.Length; i++) d[i] *= g;
            var c = AudioClip.Create(id, d.Length, 1, SR, false);
            c.SetData(d, 0);
            clips[id] = c;
        }

        /// Make seamless loop by crossfading the extra tail into the head.
        static float[] LoopFold(float[] src, int fade)
        {
            int n = src.Length - fade;
            var d = new float[n];
            Array.Copy(src, d, n);
            for (int i = 0; i < fade; i++)
            {
                float w = (float)i / fade;
                d[i] = src[i] * w + src[n + i] * (1f - w);
            }
            return d;
        }

        class LP { float y; public float a; public LP(float cutoff) { Set(cutoff); } public void Set(float cutoff) { a = 1f - Mathf.Exp(-2f * Mathf.PI * cutoff / SR); } public float P(float x) { y += a * (x - y); return y; } }
        class BP
        {
            float low, band; float f, q;
            public BP(float freq, float res) { Set(freq, res); }
            public void Set(float freq, float res) { f = 2f * Mathf.Sin(Mathf.PI * Mathf.Min(freq, SR * 0.2f) / SR); q = 1f / Mathf.Max(0.5f, res); }
            public float P(float x) { low += f * band; float high = x - low - q * band; band += f * high; return band; }
        }

        static float[] Noise(int n) { var d = new float[n]; for (int i = 0; i < n; i++) d[i] = Rnd(); return d; }

        // ------------------------------------------------------------------ clip definitions
        static void BuildAll()
        {
            Add("bang", Bang(1.6f, 1f));
            Add("garage_burst", GarageBurst());
            Add("gunshot", Gunshot());
            Add("reload", Reload());
            Add("empty_click", Click(0.12f, 3200f, 0.6f));
            Add("ghost_shriek", Shriek(1.9f));
            Add("ghost_whisper", Whisper(2.6f));
            Add("car_hit", CarHit());
            Add("crash", Crash());
            Add("heartbeat", Heartbeat(0.9f));
            Add("footstep_leaf", FootLeaf(), 0.6f);
            Add("footstep_asphalt", FootAsphalt(), 0.5f);
            Add("twig_snap", TwigSnap());
            Add("breath", Breath(2.0f), 0.5f);
            Add("gasp", Gasp(), 0.8f);
            Add("beep", Beep(), 0.5f);
            Add("metal_clank", Clank(1.1f));
            Add("valve_squeak", Squeak(0.9f), 0.8f);
            Add("lever", Lever());
            Add("containment_hum", ContainmentHum());
            Add("rumble_strip", Rumble(), 0.7f);
            Add("engine_start", EngineStart());
            Add("rock_impact", RockImpact());
            Add("door_open", DoorCreak(1.6f));
            // loops
            Add("engine", EngineLoop(), 0.7f);
            Add("wind", WindLoop(), 0.6f);
            Add("heartbeat_loop", HeartbeatLoop(), 0.9f);
            Add("ghost_hum", GhostHumLoop(), 0.8f);
            Add("alarm", AlarmLoop(), 0.6f);
            Add("fluorescent_buzz", BuzzLoop(), 0.35f);
        }

        static float[] Bang(float len, float weight)
        {
            int n = N(len); var d = new float[n];
            var lp = new LP(900f); var lp2 = new LP(180f);
            float ph = 0, ph2 = 0;
            float[] partials = { 97f, 151f, 233f, 347f, 512f };
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                float f = 38f + 70f * Mathf.Exp(-t * 18f);
                ph += 2 * Mathf.PI * f / SR;
                float thump = Mathf.Sin(ph) * Env(t, 0.002f, 0.35f) * 1.3f;
                float sub = lp2.P(Rnd()) * Env(t, 0.001f, 0.25f) * 3f;
                float crack = lp.P(Rnd()) * Env(t, 0.0005f, 0.06f) * 2.5f;
                float ring = 0;
                for (int p = 0; p < partials.Length; p++) ring += Mathf.Sin(2 * Mathf.PI * partials[p] * t + p) * Mathf.Exp(-t * (3f + p * 1.5f));
                ph2 += 2 * Mathf.PI * 31f / SR;
                float rattle = Rnd() * Mathf.Max(0, Mathf.Sin(ph2)) * Env(t, 0.01f, 0.4f) * 0.25f;
                d[i] = Dist((thump + sub + crack + ring * 0.22f * weight + rattle), 2.5f);
            }
            return d;
        }

        static float[] GarageBurst()
        {
            var b = Bang(2.8f, 1.6f);
            int n = b.Length; var lp = new LP(2500f); var bp = new BP(1800f, 8f);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                float tear = lp.P(Rnd()) * Env(t, 0.01f, 0.9f) * 1.3f;
                bp.Set(1400f + 900f * Mathf.Sin(t * 9f) + 600f * Mathf.Exp(-t * 2f), 14f);
                float screech = bp.P(Rnd()) * Env(t, 0.05f, 0.8f) * 2.2f;
                float debris = (rng.NextDouble() < 0.0009 * Mathf.Exp(-t)) ? Rnd() * 3f : 0f;
                b[i] = Dist(b[i] * 1.2f + tear + screech + debris, 3f);
            }
            return b;
        }

        static float[] Gunshot()
        {
            int n = N(1.4f); var d = new float[n];
            var lp = new LP(6000f); var tail = new LP(700f); float ph = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                float snap = lp.P(Rnd()) * Env(t, 0.0003f, 0.018f) * 3f;
                ph += 2 * Mathf.PI * (60f + 140f * Mathf.Exp(-t * 40f)) / SR;
                float boom = Mathf.Sin(ph) * Env(t, 0.0005f, 0.09f) * 1.6f;
                float rev = tail.P(Rnd()) * Env(t, 0.02f, 0.45f) * 1.6f;
                d[i] = Dist(snap + boom + rev, 4f);
            }
            return d;
        }

        static float[] Click(float len, float freq, float decay)
        {
            int n = N(len); var d = new float[n]; var bp = new BP(freq, 6f);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                d[i] = bp.P(Rnd() * Env(t, 0.0002f, 0.004f)) * 2f + Mathf.Sin(2 * Mathf.PI * freq * 0.7f * t) * Env(t, 0.0002f, 0.01f * decay);
            }
            return d;
        }

        static void Mix(float[] dst, float[] src, float atSec, float gain)
        {
            int o = (int)(atSec * SR);
            for (int i = 0; i < src.Length && o + i < dst.Length; i++) dst[o + i] += src[i] * gain;
        }

        static float[] Reload()
        {
            var d = new float[N(1.5f)];
            Mix(d, Click(0.15f, 2400f, 1f), 0.05f, 1f);          // cylinder out
            for (int k = 0; k < 6; k++) Mix(d, Click(0.06f, 4200f, 0.4f), 0.35f + k * 0.07f, 0.35f); // shells
            Mix(d, Click(0.2f, 1800f, 2f), 1.15f, 1.2f);          // cylinder snap
            Mix(d, Click(0.1f, 3000f, 1f), 1.32f, 0.8f);          // hammer
            return d;
        }

        static float[] Shriek(float len)
        {
            int n = N(len); var d = new float[n];
            float p1 = 0, p2 = 0, p3 = 0, pm = 0;
            var bp = new BP(2000f, 3f);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR; float u = t / len;
                float sweep = u < 0.35f ? Mathf.Lerp(260f, 1500f, Mathf.SmoothStep(0, 1, u / 0.35f)) : Mathf.Lerp(1500f, 380f, (u - 0.35f) / 0.65f);
                float vib = 1f + 0.04f * Mathf.Sin(2 * Mathf.PI * 13f * t) + 0.02f * Rnd();
                p1 += sweep * vib / SR; p2 += sweep * 1.013f * vib / SR; p3 += sweep * 0.497f / SR;
                pm += 2 * Mathf.PI * (sweep * 1.41f) / SR;
                float saw = (p1 % 1f) * 2 - 1 + ((p2 % 1f) * 2 - 1) + 0.6f * ((p3 % 1f) * 2 - 1);
                float ring = saw * (0.6f + 0.4f * Mathf.Sin(pm));
                bp.Set(sweep * 2.2f, 4f);
                float breathN = bp.P(Rnd()) * 1.5f;
                float env = Mathf.Clamp01(t / 0.06f) * Mathf.Clamp01((len - t) / 0.5f);
                d[i] = Dist((ring * 0.5f + breathN) * env, 3.5f);
            }
            return d;
        }

        static float[] Whisper(float len)
        {
            int n = N(len); var d = new float[n];
            var bp1 = new BP(2600f, 5f); var bp2 = new BP(900f, 4f);
            float sylRate = 5.5f; float ph = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                ph += sylRate * (1f + 0.3f * Mathf.Sin(t * 1.7f)) / SR;
                float syl = Mathf.Pow(Mathf.Max(0, Mathf.Sin(ph * Mathf.PI * 2)), 2f) * Mathf.PerlinNoise(t * 3f, 0.3f);
                bp1.Set(2200f + 1500f * Mathf.PerlinNoise(t * 4f, 1f), 6f);
                bp2.Set(600f + 600f * Mathf.PerlinNoise(t * 5f, 2f), 4f);
                float x = Rnd();
                float env = Mathf.Clamp01(t / 0.3f) * Mathf.Clamp01((len - t) / 0.4f);
                d[i] = (bp1.P(x) * 1.2f + bp2.P(x) * 0.7f) * syl * env;
            }
            return d;
        }

        static float[] CarHit()
        {
            var d = Bang(1.1f, 1.3f);
            var bp = new BP(3000f, 3f);
            for (int i = 0; i < d.Length; i++)
            {
                float t = (float)i / SR;
                float crunch = bp.P(Rnd() * (rng.NextDouble() < 0.3 ? 1f : 0.2f)) * Env(t, 0.002f, 0.2f) * 2f;
                d[i] = Dist(d[i] + crunch, 2f);
            }
            return d;
        }

        static float[] Crash()
        {
            var d = new float[N(2.4f)];
            Mix(d, CarHit(), 0f, 1f);
            Mix(d, CarHit(), 0.12f, 0.6f);
            // glass tinkles
            for (int k = 0; k < 18; k++)
            {
                float at = 0.15f + (float)rng.NextDouble() * 1.2f;
                Mix(d, Click(0.25f, 3500f + (float)rng.NextDouble() * 4000f, 6f), at, 0.25f);
            }
            return d;
        }

        static float[] Thump(float len, float f0, float decay)
        {
            int n = N(len); var d = new float[n]; float ph = 0; var lp = new LP(120f);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                ph += 2 * Mathf.PI * (f0 + f0 * 0.8f * Mathf.Exp(-t * 30f)) / SR;
                d[i] = (Mathf.Sin(ph) + lp.P(Rnd()) * 2f) * Env(t, 0.004f, decay);
            }
            return d;
        }

        static float[] Heartbeat(float len)
        {
            var d = new float[N(len)];
            Mix(d, Thump(0.3f, 48f, 0.07f), 0.0f, 1f);
            Mix(d, Thump(0.3f, 42f, 0.08f), 0.2f, 0.75f);
            for (int i = 0; i < d.Length; i++) d[i] = Dist(d[i], 1.5f);
            return d;
        }

        static float[] FootLeaf()
        {
            int n = N(0.35f); var d = new float[n]; var bp = new BP(2500f, 1.5f); var lp = new LP(300f);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                float crackle = rng.NextDouble() < 0.08 ? Rnd() : 0f;
                d[i] = bp.P(Rnd() * 0.5f + crackle * 2f) * Env(t, 0.03f, 0.08f) + lp.P(Rnd()) * Env(t, 0.005f, 0.05f) * 2f;
            }
            return d;
        }

        static float[] FootAsphalt()
        {
            int n = N(0.25f); var d = new float[n]; var bp = new BP(1600f, 2f); var lp = new LP(200f);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                d[i] = bp.P(Rnd()) * Env(t, 0.002f, 0.025f) * 1.5f + lp.P(Rnd()) * Env(t, 0.002f, 0.04f) * 3f;
            }
            return d;
        }

        static float[] TwigSnap()
        {
            var d = new float[N(0.5f)];
            Mix(d, Click(0.1f, 2800f, 0.5f), 0f, 1.2f);
            Mix(d, Click(0.1f, 1900f, 0.8f), 0.018f, 1f);
            Mix(d, Click(0.1f, 3600f, 0.3f), 0.05f, 0.6f);
            Mix(d, FootLeaf(), 0f, 0.3f);
            return d;
        }

        static float[] Breath(float len)
        {
            int n = N(len); var d = new float[n]; var bp = new BP(1200f, 1.2f); var lp = new LP(2500f);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR; float u = t / len;
                float env = u < 0.42f ? Mathf.Sin(u / 0.42f * Mathf.PI) : (u > 0.5f ? Mathf.Sin((u - 0.5f) / 0.5f * Mathf.PI) * 0.8f : 0f);
                bp.Set(u < 0.45f ? 1500f + 600f * u : 900f, 1.5f);
                float shake = 1f + 0.35f * Mathf.Sin(t * 2 * Mathf.PI * 9f);
                d[i] = lp.P(bp.P(Rnd())) * env * shake;
            }
            return d;
        }

        static float[] Gasp()
        {
            int n = N(0.7f); var d = new float[n]; var bp = new BP(1800f, 2f);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                bp.Set(1200f + 2000f * t, 3f);
                float voice = Mathf.Sin(2 * Mathf.PI * (180f + 90f * t) * t) * 0.15f;
                d[i] = (bp.P(Rnd()) + voice) * Env(t, 0.06f, 0.18f);
            }
            return d;
        }

        static float[] Beep()
        {
            int n = N(0.09f); var d = new float[n];
            for (int i = 0; i < n; i++) { float t = (float)i / SR; d[i] = Mathf.Sin(2 * Mathf.PI * 1250f * t) * Mathf.Clamp01(t / 0.004f) * Mathf.Clamp01((0.09f - t) / 0.01f); }
            return d;
        }

        static float[] Clank(float len)
        {
            int n = N(len); var d = new float[n];
            float[] fr = { 412f, 657f, 1093f, 1544f, 2231f, 2970f };
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR; float s = 0;
                for (int p = 0; p < fr.Length; p++) s += Mathf.Sin(2 * Mathf.PI * fr[p] * t) * Mathf.Exp(-t * (2.5f + p * 1.8f)) / (1 + p * 0.4f);
                s += Rnd() * Env(t, 0.0005f, 0.01f) * 2f;
                d[i] = s;
            }
            return d;
        }

        static float[] Squeak(float len)
        {
            int n = N(len); var d = new float[n]; float ph = 0; var bp = new BP(1500f, 6f);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR; float u = t / len;
                float f = 650f + 500f * Mathf.Sin(u * Mathf.PI) + 40f * Mathf.Sin(t * 2 * Mathf.PI * 23f) + 15f * Rnd();
                ph += f / SR;
                float stick = (ph % 1f) < 0.15f ? 1f : -0.18f;     // stick-slip pulse
                float env = Mathf.Clamp01(t / 0.05f) * Mathf.Clamp01((len - t) / 0.12f);
                d[i] = Dist(bp.P(stick) * 0.6f + stick * 0.2f, 2f) * env;
            }
            return d;
        }

        static float[] Lever()
        {
            var d = new float[N(1.6f)];
            for (int k = 0; k < 5; k++) Mix(d, Click(0.06f, 2000f + k * 150f, 0.6f), k * 0.06f, 0.5f);
            Mix(d, Clank(1.2f), 0.33f, 1f);
            Mix(d, Bang(1.2f, 0.6f), 0.33f, 0.9f);
            return d;
        }

        static float[] ContainmentHum()
        {
            int n = N(3.5f); var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR; float u = t / 3.5f;
                float f = 40f + 80f * u * u;
                float s = Mathf.Sin(2 * Mathf.PI * f * t) + 0.6f * Mathf.Sin(2 * Mathf.PI * f * 1.5f * t) + 0.4f * Mathf.Sin(2 * Mathf.PI * f * 2.01f * t);
                float env = Mathf.Clamp01(t / 0.4f) * Mathf.Clamp01((3.5f - t) / 0.8f);
                d[i] = Dist(s * env, 1.8f);
            }
            return d;
        }

        static float[] Rumble()
        {
            int n = N(0.6f); var d = new float[n]; var lp = new LP(160f);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                float pulse = Mathf.Pow(Mathf.Max(0, Mathf.Sin(2 * Mathf.PI * 28f * t)), 6f);
                d[i] = (lp.P(Rnd()) * 3f + Mathf.Sin(2 * Mathf.PI * 56f * t)) * pulse * Mathf.Clamp01((0.6f - t) / 0.1f);
            }
            return d;
        }

        static float EngineSample(float t, float rpmHz, LP lp, ref float ph)
        {
            ph += rpmHz / SR;
            float fp = ph % 1f;
            float firing = Mathf.Exp(-fp * 7f);
            float harm = Mathf.Sin(2 * Mathf.PI * ph) * 0.6f + Mathf.Sin(4 * Mathf.PI * ph) * 0.35f + Mathf.Sin(6 * Mathf.PI * ph + 0.5f) * 0.2f;
            return Dist(harm + firing * 0.8f + lp.P(Rnd()) * 0.6f, 1.6f);
        }

        static float[] EngineStart()
        {
            int n = N(2.4f); var d = new float[n]; var lp = new LP(400f); float ph = 0, sp = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                if (t < 1.0f)
                {   // starter motor: whiny + cranking pulses
                    sp += 2 * Mathf.PI * (180f + 30f * Mathf.Sin(t * 50f)) / SR;
                    float crank = Mathf.Pow(Mathf.Max(0, Mathf.Sin(2 * Mathf.PI * 7f * t)), 3f);
                    d[i] = (Mathf.Sin(sp) * 0.3f + lp.P(Rnd()) * 1.2f * crank + crank * 0.4f) * Mathf.Clamp01(t / 0.05f);
                }
                else
                {
                    float u = t - 1.0f;
                    float rpm = 30f + 40f * Mathf.Exp(-u * 2.5f) * Mathf.Clamp01(u * 8f);
                    d[i] = EngineSample(t, rpm, lp, ref ph) * Mathf.Clamp01((2.4f - t) / 0.3f);
                }
            }
            return d;
        }

        static float[] RockImpact()
        {
            var d = Thump(0.5f, 70f, 0.06f);
            Mix(d, Click(0.15f, 1700f, 1f), 0f, 0.8f);
            Mix(d, Click(0.1f, 2600f, 0.6f), 0.07f, 0.35f);
            return d;
        }

        static float[] DoorCreak(float len)
        {
            int n = N(len); var d = new float[n]; float ph = 0; var bp = new BP(900f, 5f);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR; float u = t / len;
                float f = 70f + 170f * Mathf.PerlinNoise(t * 2.5f, 0.5f) + 20f * Rnd();
                ph += f / SR;
                float pulse = (ph % 1f) < 0.08f ? 1f : 0f;
                bp.Set(700f + 900f * Mathf.PerlinNoise(t * 3f, 4f), 6f);
                float env = Mathf.Clamp01(t / 0.1f) * Mathf.Clamp01((len - t) / 0.2f);
                d[i] = (bp.P(pulse) * 1.5f + pulse * 0.3f) * env;
            }
            Mix(d, Thump(0.4f, 60f, 0.08f), len - 0.35f, 0.5f);
            return d;
        }

        // ------------------------------------------------------------------ loops
        static float[] EngineLoop()
        {
            int fade = N(0.1f); int n = N(1f) + fade; var d = new float[n]; var lp = new LP(350f); float ph = 0;
            for (int i = 0; i < n; i++) { float t = (float)i / SR; d[i] = EngineSample(t, 30f, lp, ref ph) + Mathf.Sin(2 * Mathf.PI * 15f * t) * 0.3f; }
            return LoopFold(d, fade);
        }

        static float[] WindLoop()
        {
            int fade = N(1f); int n = N(8f) + fade; var d = new float[n];
            var bp = new BP(400f, 2f); var lp = new LP(600f);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                float gust = 0.35f + 0.65f * Mathf.PerlinNoise(t * 0.35f, 7.7f);
                bp.Set(250f + 500f * Mathf.PerlinNoise(t * 0.5f, 3.1f), 3f);
                float howl = Mathf.Sin(2 * Mathf.PI * (180f + 60f * Mathf.PerlinNoise(t * 0.3f, 9f)) * t) * 0.05f * gust;
                d[i] = (lp.P(Rnd()) * 0.8f + bp.P(Rnd()) * 0.7f) * gust + howl;
            }
            return LoopFold(d, fade);
        }

        static float[] HeartbeatLoop()
        {
            var d = new float[N(0.85f)];
            Mix(d, Thump(0.3f, 48f, 0.07f), 0.0f, 1f);
            Mix(d, Thump(0.3f, 42f, 0.08f), 0.2f, 0.75f);
            return d;
        }

        static float[] GhostHumLoop()
        {
            int fade = N(0.5f); int n = N(4f) + fade; var d = new float[n];
            var lp = new LP(220f); var bp = new BP(700f, 4f);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                float s = Mathf.Sin(2 * Mathf.PI * 55f * t) + 0.8f * Mathf.Sin(2 * Mathf.PI * 58.3f * t)
                        + 0.4f * Mathf.Sin(2 * Mathf.PI * 110.5f * t) + 0.25f * Mathf.Sin(2 * Mathf.PI * 164f * t);
                float growl = lp.P(Rnd()) * 3f * (0.5f + 0.5f * Mathf.Sin(2 * Mathf.PI * 6f * t));
                bp.Set(500f + 400f * Mathf.PerlinNoise(t, 2f), 8f);
                float moan = bp.P(Rnd()) * 0.8f * Mathf.PerlinNoise(t * 0.7f, 5f);
                d[i] = Dist(s * 0.5f + growl + moan, 2f);
            }
            return LoopFold(d, fade);
        }

        static float[] AlarmLoop()
        {
            int n = N(2f); var d = new float[n]; float ph = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                float f = t < 1f ? 660f : 880f;
                ph += f / SR;
                float sq = (ph % 1f) < 0.5f ? 1f : -1f;
                float edge = Mathf.Clamp01(Mathf.Min(t % 1f, 1f - (t % 1f)) / 0.01f);
                d[i] = (sq * 0.5f + Mathf.Sin(2 * Mathf.PI * ph) * 0.5f) * edge;
            }
            return d;
        }

        static float[] BuzzLoop()
        {
            int n = N(1f); var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR; float s = 0;
                for (int h = 1; h <= 9; h++) s += Mathf.Sin(2 * Mathf.PI * 100f * h * t) / h * (h % 2 == 1 ? 1f : 0.5f);
                d[i] = Dist(s, 3f) + Rnd() * 0.03f;
            }
            return d;
        }
    }
}
