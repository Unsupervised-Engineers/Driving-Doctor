// OWNER: World agent. Builds the whole outdoor world procedurally at runtime.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace DarkRoad
{
    public static class WorldBuilder
    {
        public static Pose CarSpawnPose;
        public static Transform GarageDoor;
        public static Vector3 HouseDoorPos;
        public static Transform Root;
        public static Light Moon;

        // ---------- height field ----------
        public const float Ext = 360f, Cell = 2f;
        static int GN;                       // nodes per side
        static float[] H;                    // final ground heights
        static float[] RD;                   // horizontal distance to road centerline (capped)
        static float[] RY;                   // road height of the nearest road sample
        const float RoadStampRadius = 26f;

        struct Pad { public Vector2 c; public float r, h; }
        static readonly List<Pad> pads = new List<Pad>();

        public static float[] StopS = new float[2];

        static float HW => WorldLayout.RoadHalfWidth;

        public static void Build()
        {
            pads.Clear();
            Root = new GameObject("World").transform;

            var road = new GameObject("RoadPath").AddComponent<RoadPath>();
            road.transform.SetParent(Root, false);
            road.Init();

            // ---- pads (flattened ground): house + stops ----
            Vector3 p0 = road.GetPoint(0f), t0 = road.GetTangent(0f), r0 = road.GetRight(0f);
            AddPad(p0 - t0 * 4f - r0 * 4f, 20f, p0.y);
            StopS[0] = WorldLayout.Stop1Fraction * road.Length;
            StopS[1] = WorldLayout.Stop2Fraction * road.Length;
            for (int i = 0; i < 2; i++)
            {
                Vector3 sp = road.GetPoint(StopS[i]);
                AddPad(sp + road.GetRight(StopS[i]) * (HW + 8f), 15f, sp.y);
            }

            BuildHeights(road);
            BuildTerrain();
            BuildRoad(road);
            BuildHome(road);
            Forest.Build(Root);
            ToolStop.Build(0, StopS[0], ToolId.Fuse, road);
            ToolStop.Build(1, StopS[1], ToolId.Wrench, road);
            BuildLamps(road);
            BuildLighting();

            // lab driveway / entry
            GameManager.LabEntrance = new Vector3(0f, 0f, -WorldLayout.LabHalfSize - 3f);
            var trig = new GameObject("LabEntryTrigger").AddComponent<LabEntryTrigger>();
            trig.transform.SetParent(Root, false);
            trig.transform.position = new Vector3(0f, 0f, -WorldLayout.LabHalfSize - 8f);
        }

        static void AddPad(Vector3 c, float r, float h) { pads.Add(new Pad { c = new Vector2(c.x, c.z), r = r, h = h }); }

        public static bool InPad(float x, float z, float margin)
        {
            foreach (var p in pads)
                if ((new Vector2(x, z) - p.c).sqrMagnitude < (p.r + margin) * (p.r + margin)) return true;
            return false;
        }

        static float HillHeight(float x, float z)
        {
            float r = Mathf.Sqrt(x * x + z * z);
            float lab = RoadPath.Smooth(WorldLayout.LabClearingRadius, WorldLayout.LabClearingRadius + 45f, r);
            float h = (Mathf.PerlinNoise(x * 0.006f + 31.7f, z * 0.006f + 11.3f) - 0.5f) * 18f
                    + (Mathf.PerlinNoise(x * 0.025f + 5.1f, z * 0.025f + 9.4f) - 0.5f) * 4f
                    + Mathf.Max(0f, r - 275f) * 0.15f;
            return h * lab;
        }

        static void BuildHeights(RoadPath road)
        {
            GN = Mathf.RoundToInt(2f * Ext / Cell) + 1;
            int n = GN * GN;
            H = new float[n]; RD = new float[n]; RY = new float[n];
            for (int i = 0; i < n; i++) { RD[i] = 999f; }

            int rc = Mathf.CeilToInt(RoadStampRadius / Cell);
            for (int k = 0; k < road.SampleCount; k++)
            {
                Vector3 p = road.SamplePoint(k);
                int ci = Mathf.RoundToInt((p.x + Ext) / Cell), cj = Mathf.RoundToInt((p.z + Ext) / Cell);
                for (int j = cj - rc; j <= cj + rc; j++)
                {
                    if (j < 0 || j >= GN) continue;
                    float z = -Ext + j * Cell;
                    for (int i = ci - rc; i <= ci + rc; i++)
                    {
                        if (i < 0 || i >= GN) continue;
                        float x = -Ext + i * Cell;
                        float dx = x - p.x, dz = z - p.z, d = Mathf.Sqrt(dx * dx + dz * dz);
                        int idx = j * GN + i;
                        if (d < RD[idx]) { RD[idx] = d; RY[idx] = p.y; }
                    }
                }
            }
            for (int j = 0; j < GN; j++)
            {
                float z = -Ext + j * Cell;
                for (int i = 0; i < GN; i++)
                {
                    float x = -Ext + i * Cell;
                    int idx = j * GN + i;
                    float h = HillHeight(x, z);
                    if (RD[idx] < RoadStampRadius)
                    {
                        float w = 1f - RoadPath.Smooth(HW + 1.8f, HW + 15f, RD[idx]);
                        h = Mathf.Lerp(h, RY[idx] - 0.12f, w);
                    }
                    foreach (var p in pads)
                    {
                        float d = (new Vector2(x, z) - p.c).magnitude;
                        float w = 1f - RoadPath.Smooth(p.r, p.r + 10f, d);
                        if (w > 0f) h = Mathf.Lerp(h, p.h - 0.12f, w);
                    }
                    H[idx] = h;
                }
            }
        }

        /// Ground height (terrain surface) at world x,z. Road surface is ~0.15 m above this on the road.
        public static float GroundHeight(float x, float z)
        {
            if (H == null) return 0f;
            float fx = (x + Ext) / Cell, fz = (z + Ext) / Cell;
            if (fx < 0 || fz < 0 || fx >= GN - 1 || fz >= GN - 1) return HillHeight(x, z);
            int i = (int)fx, j = (int)fz; float tx = fx - i, tz = fz - j;
            // match the terrain triangulation (diagonal (i,j)-(i+1,j+1))
            float h00 = H[j * GN + i], h10 = H[j * GN + i + 1], h01 = H[(j + 1) * GN + i], h11 = H[(j + 1) * GN + i + 1];
            if (tz > tx) return h00 + (h11 - h01) * tx + (h01 - h00) * tz;
            return h00 + (h10 - h00) * tx + (h11 - h10) * tz;
        }

        /// Approx horizontal distance from the road CENTERLINE (999 if far away).
        public static float RoadDistance(float x, float z)
        {
            if (RD == null) return 999f;
            float fx = (x + Ext) / Cell, fz = (z + Ext) / Cell;
            if (fx < 0 || fz < 0 || fx >= GN - 1 || fz >= GN - 1) return 999f;
            int i = (int)fx, j = (int)fz; float tx = fx - i, tz = fz - j;
            float a = Mathf.Lerp(RD[j * GN + i], RD[j * GN + i + 1], tx);
            float b = Mathf.Lerp(RD[(j + 1) * GN + i], RD[(j + 1) * GN + i + 1], tx);
            return Mathf.Lerp(a, b, tz);
        }

        // ---------- terrain ----------
        static void BuildTerrain()
        {
            var parent = new GameObject("Terrain").transform; parent.SetParent(Root, false);
            Material mat = Mats.Get("ForestGround");
            int cellsPerChunk = 30;
            int chunks = (GN - 1) / cellsPerChunk;
            var mk = new MeshKit();
            for (int cj = 0; cj < chunks; cj++)
                for (int ci = 0; ci < chunks; ci++)
                {
                    mk.Clear();
                    int vpr = cellsPerChunk + 1;
                    for (int j = 0; j <= cellsPerChunk; j++)
                        for (int i = 0; i <= cellsPerChunk; i++)
                        {
                            int gi = ci * cellsPerChunk + i, gj = cj * cellsPerChunk + j;
                            float x = -Ext + gi * Cell, z = -Ext + gj * Cell;
                            mk.V.Add(new Vector3(x, H[gj * GN + gi], z));
                            float hl = H[gj * GN + Mathf.Max(gi - 1, 0)], hr = H[gj * GN + Mathf.Min(gi + 1, GN - 1)];
                            float hd = H[Mathf.Max(gj - 1, 0) * GN + gi], hu = H[Mathf.Min(gj + 1, GN - 1) * GN + gi];
                            mk.N.Add(new Vector3(hl - hr, 2f * Cell, hd - hu).normalized);
                            mk.UV.Add(new Vector2(x / 6f, z / 6f));
                        }
                    for (int j = 0; j < cellsPerChunk; j++)
                        for (int i = 0; i < cellsPerChunk; i++)
                        {
                            int a = j * vpr + i, b = a + 1, c = a + vpr, d = c + 1;
                            mk.T.Add(a); mk.T.Add(c); mk.T.Add(d);
                            mk.T.Add(a); mk.T.Add(d); mk.T.Add(b);
                        }
                    var go = MeshKit.MakeObject("TerrainChunk_" + ci + "_" + cj, parent, mk.ToMesh("Terrain"), mat, true, false);
                    go.GetComponent<MeshRenderer>().receiveShadows = true;
                }
        }

        // ---------- road ----------
        static float RoadSurfaceY(float baseY, float lat) { float u = lat / HW; return baseY + 0.03f + 0.06f * (1f - u * u); }

        static void BuildRoad(RoadPath road)
        {
            var parent = new GameObject("Road").transform; parent.SetParent(Root, false);
            var asphalt = new MeshKit(); var shoulder = new MeshKit(); var white = new MeshKit(); var yellow = new MeshKit(); var posts = new MeshKit();
            float[] lats = { -HW, -HW * 0.5f, 0f, HW * 0.5f, HW };
            float L = road.Length;
            for (float s = 0f; s < L - 0.01f; s += 1f)
            {
                float s1 = Mathf.Min(s + 1f, L);
                Vector3 c0 = road.GetPoint(s), c1 = road.GetPoint(s1), rt0 = road.GetRight(s), rt1 = road.GetRight(s1);
                Vector3 At(Vector3 c, Vector3 rt, float lat, float dy) { Vector3 p = c + rt * lat; p.y = RoadSurfaceY(c.y, Mathf.Clamp(lat, -HW, HW)) + dy; return p; }
                for (int k = 0; k < lats.Length - 1; k++)
                {
                    float la = lats[k], lb = lats[k + 1];
                    float ua = (la + HW) / (2f * HW), ub = (lb + HW) / (2f * HW);
                    float v0 = s / (2f * HW), v1 = s1 / (2f * HW);
                    asphalt.Quad(At(c0, rt0, la, 0), At(c0, rt0, lb, 0), At(c1, rt1, lb, 0), At(c1, rt1, la, 0),
                        new Vector2(ua, v0), new Vector2(ub, v0), new Vector2(ub, v1), new Vector2(ua, v1));
                }
                // shoulders (gravel), sloping slightly down
                for (int side = -1; side <= 1; side += 2)
                {
                    float li = side * HW, lo = side * (HW + 1.4f);
                    Vector3 a0 = At(c0, rt0, li, 0), a1 = At(c1, rt1, li, 0);
                    Vector3 b0 = c0 + rt0 * lo; b0.y = c0.y - 0.04f; Vector3 b1 = c1 + rt1 * lo; b1.y = c1.y - 0.04f;
                    Vector2 u0 = new Vector2(0, s / 3f), u1 = new Vector2(0, s1 / 3f), w0 = new Vector2(0.5f, s / 3f), w1 = new Vector2(0.5f, s1 / 3f);
                    if (side < 0) shoulder.Quad(b0, a0, a1, b1, w0, u0, u1, w1);
                    else shoulder.Quad(a0, b0, b1, a1, u0, w0, w1, u1);
                }
                // edge lines
                for (int side = -1; side <= 1; side += 2)
                {
                    float la = side < 0 ? -(HW - 0.17f) : HW - 0.32f;
                    float lb = la + 0.15f;
                    white.Quad(At(c0, rt0, la, 0.012f), At(c0, rt0, lb, 0.012f), At(c1, rt1, lb, 0.012f), At(c1, rt1, la, 0.012f));
                }
                // dashed center (3 m on, 6 m off)
                if ((int)s % 9 < 3)
                    yellow.Quad(At(c0, rt0, -0.07f, 0.012f), At(c0, rt0, 0.07f, 0.012f), At(c1, rt1, 0.07f, 0.012f), At(c1, rt1, -0.07f, 0.012f));
                // guard posts on curves
                if ((int)s % 18 == 0 && Mathf.Abs(road.Curvature(s)) > 1f / 160f && s > 30f)
                {
                    Quaternion rot = Quaternion.LookRotation(road.GetTangent(s));
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector3 p = c0 + rt0 * side * (HW + 1.7f);
                        p.y = Mathf.Min(GroundHeight(p.x, p.z), c0.y) + 0.45f;
                        posts.Box(p, rot, new Vector3(0.14f, 1.0f, 0.14f));
                    }
                }
            }
            MeshKit.MakeObject("Asphalt", parent, asphalt.ToMesh("Road"), Mats.Get("Road"), true, false);
            MeshKit.MakeObject("Shoulders", parent, shoulder.ToMesh("Shoulders"), Mats.Get("Gravel"), true, false);
            MeshKit.MakeObject("EdgeLines", parent, white.ToMesh("EdgeLines"), Mats.Lit(new Color(0.78f, 0.78f, 0.74f), 0.35f), false, false);
            MeshKit.MakeObject("CenterLine", parent, yellow.ToMesh("CenterLine"), Mats.Lit(new Color(0.75f, 0.55f, 0.08f), 0.35f), false, false);
            if (posts.Count > 0) MeshKit.MakeObject("GuardPosts", parent, posts.ToMesh("GuardPosts"), Mats.Lit(new Color(0.7f, 0.7f, 0.68f), 0.3f), false, true);
        }

        // ---------- house + garage ----------
        static void BuildHome(RoadPath road)
        {
            Vector3 p0 = road.GetPoint(0f);
            Quaternion rot = road.GetRotation(0f);
            var home = new GameObject("Home").transform; home.SetParent(Root, false);
            home.SetPositionAndRotation(p0, rot);

            Material wall = Mats.Get("HouseWall"), conc = Mats.Get("Concrete"), wood = Mats.Get("Wood");
            Material roofM = Mats.Lit(new Color(0.12f, 0.11f, 0.1f), 0.2f);
            // Garage: x in [-3.25, 3.25], z in [-7, 0], door opening 5 x 2.6 on the +z face (facing the road / car)
            Box(home, "GarageFloor", new Vector3(0, -0.1f, -3.5f), new Vector3(6.5f, 0.3f, 7f), conc, true);
            Box(home, "GarageBack", new Vector3(0, 1.6f, -7f), new Vector3(6.5f, 3.2f, 0.25f), wall, true);
            Box(home, "GarageSideL", new Vector3(-3.25f, 1.6f, -3.5f), new Vector3(0.25f, 3.2f, 7f), wall, true);
            Box(home, "GarageSideR", new Vector3(3.25f, 1.6f, -3.5f), new Vector3(0.25f, 3.2f, 7f), wall, true);
            Box(home, "GarageJambL", new Vector3(-2.9f, 1.6f, 0f), new Vector3(0.7f, 3.2f, 0.25f), wall, true);
            Box(home, "GarageJambR", new Vector3(2.9f, 1.6f, 0f), new Vector3(0.7f, 3.2f, 0.25f), wall, true);
            Box(home, "GarageLintel", new Vector3(0f, 2.9f, 0f), new Vector3(5.2f, 0.6f, 0.25f), wall, true);
            Box(home, "GarageRoof", new Vector3(0f, 3.3f, -3.4f), new Vector3(7f, 0.2f, 7.8f), roofM, true);

            var door = new GameObject("GarageDoor").transform;
            door.SetParent(home, false);
            door.localPosition = new Vector3(0f, 0f, 0.02f);
            door.localRotation = Quaternion.identity;               // forward faces the road/car
            Box(door, "DoorPanel", new Vector3(0f, 1.3f, 0f), new Vector3(5.0f, 2.6f, 0.08f), Mats.Get("GarageDoor"), false);
            GarageDoor = door;
            // faint red glow leaking under the door (it's in there)
            MakeLight("GarageGlow", home, new Vector3(0f, 0.6f, -2.5f), LightType.Point, new Color(1f, 0.15f, 0.1f), 120f, 6f, false);

            // House: x in [-13.25, -3.35], z in [-8, 0]
            Box(home, "HouseBody", new Vector3(-8.3f, 1.5f, -4f), new Vector3(9.9f, 3f, 8f), wall, true);
            Box(home, "HouseFloor", new Vector3(-8.3f, -0.1f, -4f), new Vector3(10.4f, 0.3f, 8.6f), conc, false);
            Box(home, "RoofFront", new Vector3(-8.3f, 3.62f, -1.95f), new Vector3(10.6f, 0.18f, 5.0f), roofM, false).transform.localRotation = Quaternion.Euler(30f, 0, 0);
            Box(home, "RoofBack", new Vector3(-8.3f, 3.62f, -6.05f), new Vector3(10.6f, 0.18f, 5.0f), roofM, false).transform.localRotation = Quaternion.Euler(-30f, 0, 0);
            Box(home, "FrontDoor", new Vector3(-6.0f, 1.05f, 0.03f), new Vector3(1.0f, 2.1f, 0.1f), wood, false);
            Box(home, "Porch", new Vector3(-6.0f, 0.05f, 0.9f), new Vector3(2.4f, 0.2f, 1.8f), conc, false);
            Box(home, "WindowLit", new Vector3(-10.6f, 1.6f, 0.03f), new Vector3(1.5f, 1.0f, 0.06f), Mats.Emissive(new Color(1f, 0.72f, 0.4f), 3f), false);
            Box(home, "WindowDark", new Vector3(-4.3f, 1.6f, 0.03f), new Vector3(0.9f, 1.0f, 0.06f), Mats.Get("Glass"), false);
            Box(home, "PorchBulb", new Vector3(-6.0f, 2.45f, 0.2f), new Vector3(0.15f, 0.15f, 0.15f), Mats.Emissive(new Color(1f, 0.8f, 0.5f), 6f), false);
            MakeLight("PorchLight", home, new Vector3(-6.0f, 2.3f, 0.7f), LightType.Point, new Color(1f, 0.75f, 0.45f), 350f, 10f, true);
            MakeLight("WindowLight", home, new Vector3(-10.6f, 1.6f, 1.2f), LightType.Point, new Color(1f, 0.7f, 0.4f), 120f, 6f, false);

            HouseDoorPos = home.TransformPoint(new Vector3(-6.0f, 0f, 1.3f));
            HouseDoorPos.y = p0.y + 0.15f;

            float spawnS = 13f;
            Vector3 sp = road.GetPoint(spawnS) + road.GetRight(spawnS) * 1.0f;
            sp.y = RoadSurfaceY(road.GetPoint(spawnS).y, 1f) + 0.5f;
            CarSpawnPose = new Pose(sp, road.GetRotation(spawnS));
        }

        // ---------- lamps ----------
        static void BuildLamps(RoadPath road)
        {
            var parent = new GameObject("StreetLamps").transform; parent.SetParent(Root, false);
            float L = road.Length;
            float[] sList = { 70f, 0.18f * L, 0.47f * L, 0.8f * L, L - 60f };
            for (int i = 0; i < sList.Length; i++)
            {
                float s = sList[i];
                Vector3 c = road.GetPoint(s), rt = road.GetRight(s);
                Vector3 basePos = c - rt * (HW + 2.0f);
                basePos.y = GroundHeight(basePos.x, basePos.z);
                var lamp = new GameObject("Lamp" + i).transform; lamp.SetParent(parent, false);
                lamp.SetPositionAndRotation(basePos, Quaternion.LookRotation(rt));   // +z points over the road
                var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pole.name = "Pole"; pole.transform.SetParent(lamp, false);
                pole.transform.localPosition = new Vector3(0, 3.5f, 0); pole.transform.localScale = new Vector3(0.18f, 3.5f, 0.18f);
                pole.GetComponent<Renderer>().sharedMaterial = Mats.Get("RustyMetal");
                Box(lamp, "Arm", new Vector3(0, 6.9f, 1.0f), new Vector3(0.1f, 0.1f, 2.0f), Mats.Get("RustyMetal"), false);
                bool lit = i == 1 || i == 3 || i == 4;
                var head = Box(lamp, "Head", new Vector3(0, 6.8f, 1.9f), new Vector3(0.35f, 0.15f, 0.6f),
                    lit ? Mats.Emissive(new Color(1f, 0.62f, 0.3f), 4f) : Mats.Get("RustyMetal"), false);
                if (i == 2) head.transform.localRotation = Quaternion.Euler(25f, 0, 10f); // broken, hanging
                if (lit)
                {
                    var l = MakeLight("LampLight", lamp, new Vector3(0, 6.5f, 1.9f), LightType.Point, new Color(1f, 0.6f, 0.3f), i == 1 ? 2200f : 900f, 20f, false);
                    if (i == 1 || i == 4) { var f = l.gameObject.AddComponent<LightFlicker>(); f.bulb = head.GetComponent<Renderer>(); }
                }
            }
        }

        // ---------- lighting / volume ----------
        static void BuildLighting()
        {
            var old = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            foreach (var l in old) if (l.type == LightType.Directional && l.transform.root != Root) l.enabled = false;

            var moonGo = new GameObject("Moon");
            moonGo.transform.SetParent(Root, false);
            moonGo.transform.rotation = Quaternion.Euler(38f, -140f, 0f);
            Moon = moonGo.AddComponent<Light>();
            Moon.type = LightType.Directional;
            if (!moonGo.TryGetComponent<HDAdditionalLightData>(out _)) moonGo.AddComponent<HDAdditionalLightData>();
            Moon.lightUnit = LightUnit.Lux;
            Moon.intensity = 0.6f;
            Moon.color = new Color(0.62f, 0.72f, 1f);
            Moon.shadows = LightShadows.Soft;

            var volGo = new GameObject("NightVolume");
            volGo.transform.SetParent(Root, false);
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 0f;
            var prof = Resources.Load<VolumeProfile>("NightVolumeProfile");
            if (prof == null) prof = BuildFallbackProfile();
            vol.sharedProfile = prof;
        }

        static VolumeProfile BuildFallbackProfile()
        {
            var prof = ScriptableObject.CreateInstance<VolumeProfile>();
            var cube = Resources.Load<Cubemap>("NightSky");
            var env = prof.Add<VisualEnvironment>(true);
            if (cube != null)
            {
                env.skyType.value = (int)SkyType.HDRI;
                var sky = prof.Add<HDRISky>(true);
                sky.hdriSky.value = cube;
                sky.exposure.value = -1f;
            }
            else
            {
                env.skyType.value = (int)SkyType.Gradient;
                var g = prof.Add<GradientSky>(true);
                g.top.value = new Color(0.01f, 0.014f, 0.03f);
                g.middle.value = new Color(0.02f, 0.025f, 0.04f);
                g.bottom.value = new Color(0.01f, 0.01f, 0.012f);
            }
            var fog = prof.Add<Fog>(true);
            fog.enabled.value = true;
            fog.enableVolumetricFog.value = true;
            fog.meanFreePath.value = 70f;
            fog.albedo.value = new Color(0.55f, 0.6f, 0.7f);
            fog.baseHeight.value = 0f;
            fog.maximumHeight.value = 40f;
            fog.maxFogDistance.value = 600f;
            var exp = prof.Add<Exposure>(true);
            exp.mode.value = ExposureMode.Fixed;
            exp.fixedExposure.value = -1.5f;
            return prof;
        }

        // ---------- helpers ----------
        public static GameObject Box(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat, bool collider)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!collider) Object.Destroy(go.GetComponent<Collider>());
            return go;
        }

        /// Point/spot light with HDRP data. Intensity in lumen.
        public static Light MakeLight(string name, Transform parent, Vector3 localPos, LightType type, Color color, float lumen, float range, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var l = go.AddComponent<Light>();
            l.type = type;
            if (!go.TryGetComponent<HDAdditionalLightData>(out _)) go.AddComponent<HDAdditionalLightData>();
            l.lightUnit = LightUnit.Lumen;
            l.intensity = lumen;
            l.color = color;
            l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            return l;
        }
    }

    /// Random electrical flicker for broken lamps / fluorescent tubes.
    public class LightFlicker : MonoBehaviour
    {
        public Renderer bulb;
        Light l; float baseI; float seed; float offUntil;
        void Start() { l = GetComponent<Light>(); baseI = l ? l.intensity : 0f; seed = Random.value * 100f; }
        void Update()
        {
            if (!l) return;
            float t = Time.time;
            if (t > offUntil && Random.value < 0.004f) offUntil = t + Random.Range(0.3f, 2.5f);
            float n = Mathf.PerlinNoise(seed, t * 9f);
            bool on = t > offUntil && n > 0.3f;
            l.intensity = on ? baseI * (0.7f + 0.3f * n) : baseI * 0.02f;
            if (bulb) bulb.enabled = on;
        }
    }

    /// Driving into the lab driveway -> LAB phase.
    public class LabEntryTrigger : MonoBehaviour
    {
        bool fired;
        void Update()
        {
            if (fired || GameManager.I == null || GameManager.I.Phase != GamePhase.Driving || GameRefs.Car == null) return;
            Vector3 c = GameRefs.Car.transform.position;
            Vector3 p = transform.position;
            if (Mathf.Abs(c.x - p.x) < 7f && Mathf.Abs(c.z - p.z) < 6f)
            {
                fired = true;
                GameRefs.Car.InputEnabled = false;
                Vector3 inside = GameRefs.Lab != null ? GameRefs.Lab.EntranceInside : new Vector3(0f, 0.2f, -WorldLayout.LabHalfSize + 3f);
                Quaternion rot = GameRefs.Lab != null ? GameRefs.Lab.EntranceRot : Quaternion.LookRotation(Vector3.forward);
                HUD.Flash(Color.black, 0.5f);
                GameManager.I.EnterOnFoot(inside, rot, GamePhase.Lab);
            }
        }
    }
}
