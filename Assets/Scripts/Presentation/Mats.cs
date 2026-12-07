// OWNER: Presentation agent. Material access for everyone.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace DarkRoad
{
    public static class Mats
    {
        static readonly Dictionary<string, Material> named = new Dictionary<string, Material>();
        static readonly Dictionary<long, Material> litCache = new Dictionary<long, Material>();
        static readonly Dictionary<long, Material> emisCache = new Dictionary<long, Material>();
        static Material litTemplate;

        /// Loads Resources/Materials/<name>; falls back to an HDRP/Lit with a sensible color.
        public static Material Get(string name)
        {
            if (string.IsNullOrEmpty(name)) return Lit(Color.grey);
            if (named.TryGetValue(name, out var m) && m != null) return m;
            m = Resources.Load<Material>("Materials/" + name);
            if (m == null) m = Fallback(name);
            named[name] = m;
            return m;
        }

        static Material Fallback(string name)
        {
            switch (name)
            {
                case "Road": return Lit(new Color(0.08f, 0.08f, 0.085f), 0.35f);
                case "ForestGround": return Lit(new Color(0.12f, 0.1f, 0.07f), 0.15f);
                case "Bark": return Lit(new Color(0.18f, 0.12f, 0.08f), 0.1f);
                case "PineNeedles": return Lit(new Color(0.05f, 0.11f, 0.06f), 0.15f);
                case "Concrete": case "LabWall": return Lit(new Color(0.42f, 0.42f, 0.4f), 0.2f);
                case "LabFloor": return Lit(new Color(0.3f, 0.31f, 0.3f), 0.45f);
                case "HouseWall": return Lit(new Color(0.55f, 0.52f, 0.47f), 0.15f);
                case "GarageDoor": return Lit(new Color(0.35f, 0.25f, 0.18f), 0.3f);
                case "Gravel": return Lit(new Color(0.3f, 0.28f, 0.25f), 0.1f);
                case "RustyMetal": return Lit(new Color(0.35f, 0.2f, 0.12f), 0.3f);
                case "Glass": return Lit(new Color(0.6f, 0.7f, 0.75f), 0.95f);
                case "CarPaint": return Lit(new Color(0.12f, 0.16f, 0.22f), 0.75f);
                case "Dashboard": return Lit(new Color(0.05f, 0.05f, 0.05f), 0.25f);
                case "Rubber": return Lit(new Color(0.03f, 0.03f, 0.03f), 0.2f);
                case "GhostBody": return Emissive(new Color(0.8f, 0.02f, 0.02f), 4f);
                case "GhostCore": return Emissive(new Color(1f, 0.15f, 0.1f), 60f);
                case "Twig": return Lit(new Color(0.75f, 0.7f, 0.6f), 0.1f);
                case "Rock": return Lit(new Color(0.35f, 0.35f, 0.34f), 0.2f);
                case "Wood": return Lit(new Color(0.35f, 0.24f, 0.15f), 0.2f);
                // LOOK quality library (fallbacks if Resources/Materials wasn't generated)
                case "WetAsphalt": return Lit(new Color(0.05f, 0.05f, 0.055f), 0.85f);
                case "Chrome": return Lit(new Color(0.85f, 0.85f, 0.88f), 0.94f);
                case "BrushedMetal": return Lit(new Color(0.6f, 0.6f, 0.62f), 0.6f);
                case "BlackPlastic": return Lit(new Color(0.035f, 0.035f, 0.038f), 0.35f);
                case "Tire": return Lit(new Color(0.028f, 0.028f, 0.03f), 0.25f);
                case "Leather": return Lit(new Color(0.2f, 0.12f, 0.08f), 0.45f);
                case "DarkLeather": return Lit(new Color(0.06f, 0.055f, 0.05f), 0.45f);
                case "SeatFabric": return Lit(new Color(0.08f, 0.08f, 0.09f), 0.1f);
                case "Carpet": return Lit(new Color(0.07f, 0.065f, 0.06f), 0.05f);
                case "GaugeSpeedo": case "GaugeTach": return Emissive(new Color(1f, 0.72f, 0.45f), 0.5f);
                case "HeadlightBulb": return Emissive(new Color(1f, 0.9f, 0.75f), 40f);
                case "TaillightLens": return Emissive(new Color(1f, 0.04f, 0.02f), 6f);
                case "SodiumBulb": return Emissive(new Color(1f, 0.5f, 0.15f), 60f);
                case "FluorescentTube": return Emissive(new Color(0.85f, 1f, 0.92f), 25f);
                case "WindshieldGlass": case "LensClear": return Get("Glass");
                case "WindshieldDirt": return null;
                default: return Lit(new Color(0.5f, 0.5f, 0.5f), 0.3f);
            }
        }

        static Material NewLit()
        {
            if (litTemplate == null) litTemplate = Resources.Load<Material>("Materials/_LitTemplate");
            Material m;
            if (litTemplate != null) m = new Material(litTemplate);
            else
            {
                var sh = Shader.Find("HDRP/Lit");
                if (sh == null) sh = Shader.Find("Standard");
                m = new Material(sh);
            }
            return m;
        }

        static long Key(Color c, float f)
        {
            unchecked
            {
                long k = Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255);
                k = k * 256 + Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255);
                k = k * 256 + Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255);
                k = k * 256 + Mathf.RoundToInt(Mathf.Clamp01(c.a) * 255);
                k = k * 100000 + Mathf.RoundToInt(f * 100f);
                return k;
            }
        }

        public static Material Lit(Color c, float smoothness = 0.3f)
        {
            long k = Key(c, smoothness);
            if (litCache.TryGetValue(k, out var m) && m != null) return m;
            m = NewLit();
            m.name = "Lit_" + ColorUtility.ToHtmlStringRGB(c);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            m.color = c;
            if (m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", null);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            Validate(m);
            litCache[k] = m;
            return m;
        }

        public static Material Emissive(Color c, float intensity)
        {
            long k = Key(c, intensity);
            if (emisCache.TryGetValue(k, out var m) && m != null) return m;
            m = NewLit();
            m.name = "Emissive_" + ColorUtility.ToHtmlStringRGB(c);
            Color baseC = c * 0.3f; baseC.a = 1f;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseC);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.4f);
            if (m.HasProperty("_UseEmissiveIntensity")) m.SetFloat("_UseEmissiveIntensity", 0f);
            Color e = c.linear * intensity; e.a = 1f;
            if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", e);
            if (m.HasProperty("_EmissiveColorLDR")) m.SetColor("_EmissiveColorLDR", c);
            if (m.HasProperty("_EmissiveIntensity")) m.SetFloat("_EmissiveIntensity", intensity);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            Validate(m);
            emisCache[k] = m;
            return m;
        }

        static void Validate(Material m)
        {
            try { HDMaterial.ValidateMaterial(m); } catch { }
        }
    }
}
