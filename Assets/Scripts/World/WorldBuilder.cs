// OWNER: TERRAIN agent (was World). Builds the whole outdoor world procedurally at runtime.
// Phase 2: real Unity Terrain (TerrainBuilder) with mesh-chunk fallback, wet PBR asphalt + worn markings,
// textured house + garage (Poly Haven CC0 textures, roller-shutter door), Poly Haven street lamps, rock scatter.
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
        static int GN;                       // nodes per side (coarse 2 m grid: fallback terrain + road distance field)
        static float[] H;                    // final ground heights (coarse)
        static float[] RD;                   // horizontal distance to road centerline (capped)
        static float[] RY;                   // road height of the nearest road sample
        const float RoadStampRadius = 26f;

        struct Pad { public Vector2 c; public float r, h; }
        static readonly List<Pad> pads = new List<Pad>();

        public static float[] StopS = new float[2];

        /// true when the Unity Terrain is in use (false = procedural mesh-chunk fallback)
        public static bool UsingUnityTerrain { get; private set; }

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
            try { TerrainBuilder.ScatterRocks(Root, Forest.TreePositions); }
            catch (System.Exception e) { Debug.LogError("[World] rock scatter failed: " + e); }
            BuildLamps(road);
            Roadside.Build(Root, road);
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
            float h = (Mathf.PerlinNoise(x * 0.006f + 31.7f, z * 0.006f + 11.3f) - 0.5f) * 22f
                    + (Mathf.PerlinNoise(x * 0.025f + 5.1f, z * 0.025f + 9.4f) - 0.5f) * 4.5f
                    + (Mathf.PerlinNoise(x * 0.07f + 2.3f, z * 0.07f + 8.8f) - 0.5f) * 1.1f
                    + Mathf.Max(0f, r - 275f) * 0.17f;
            return h * lab;
        }

        static float Bilinear(float[] a, float x, float z, float outside)
        {
            float fx = (x + Ext) / Cell, fz = (z + Ext) / Cell;
            if (fx < 0 || fz < 0 || fx >= GN - 1 || fz >= GN - 1) return outside;
            int i = (int)fx, j = (int)fz; float tx = fx - i, tz = fz - j;
            float u = Mathf.Lerp(a[j * GN + i], a[j * GN + i + 1], tx);
            float v = Mathf.Lerp(a[(j + 1) * GN + i], a[(j + 1) * GN + i + 1], tx);
            return Mathf.Lerp(u, v, tz);
        }

        /// Final terrain height function (hills, carved road bed, flattened pads) at any x,z.
        static float DesiredHeight(float x, float z)
        {
            float h = HillHeight(x, z);
            float rd = Bilinear(RD, x, z, 999f);
            if (rd < RoadStampRadius)
            {
                float ry = Bilinear(RY, x, z, 0f);
                // road bed 0.2 m under the asphalt, rising to ~0.08 m under the shoulder's outer edge
                float target = ry - 0.2f + 0.12f * RoadPath.Smooth(HW - 0.5f, HW + 1.6f, rd);
                float w = 1f - RoadPath.Smooth(HW + 1.8f, HW + 15f, rd);
                h = Mathf.Lerp(h, target, w);
            }
            foreach (var p in pads)
            {
                float d = (new Vector2(x, z) - p.c).magnitude;
                float w = 1f - RoadPath.Smooth(p.r, p.r + 10f, d);
                if (w > 0f) h = Mathf.Lerp(h, p.h - 0.12f, w);
            }
            return h;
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
                    H[j * GN + i] = DesiredHeight(-Ext + i * Cell, z);
            }
        }

        /// Ground height (terrain surface) at world x,z. Road surface is ~0.2 m above this on the road.
        public static float GroundHeight(float x, float z)
        {
            if (UsingUnityTerrain && TerrainBuilder.Terrain != null)
            {
                if (x > -Ext && x < Ext && z > -Ext && z < Ext) return TerrainBuilder.Height(x, z);
                return HillHeight(x, z);
            }
            if (H == null) return 0f;
            float fx = (x + Ext) / Cell, fz = (z + Ext) / Cell;
            if (fx < 0 || fz < 0 || fx >= GN - 1 || fz >= GN - 1) return HillHeight(x, z);
            int i = (int)fx, j = (int)fz; float tx = fx - i, tz = fz - j;
            // match the fallback mesh triangulation (diagonal (i,j)-(i+1,j+1))
            float h00 = H[j * GN + i], h10 = H[j * GN + i + 1], h01 = H[(j + 1) * GN + i], h11 = H[(j + 1) * GN + i + 1];
            if (tz > tx) return h00 + (h11 - h01) * tx + (h01 - h00) * tz;
            return h00 + (h10 - h00) * tx + (h11 - h10) * tz;
        }

        /// Approx horizontal distance from the road CENTERLINE (999 if far away).
        public static float RoadDistance(float x, float z)
        {
            if (RD == null) return 999f;
            return Bilinear(RD, x, z, 999f);
        }

        // ---------- terrain ----------
        static void BuildTerrain()
        {
            UsingUnityTerrain = TerrainBuilder.Build(Root, Ext, DesiredHeight);
            if (!UsingUnityTerrain) BuildTerrainChunks();
        }

        /// Fallback: procedural mesh chunks + MeshColliders (phase-1 terrain).
        static void BuildTerrainChunks()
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

        // ---------- materials ----------
        static Material TM(string name, Material fallback)
        {
            var m = Resources.Load<Material>("Terrain/Mats/" + name);
            return m != null ? m : fallback;
        }

        // ---------- road ----------
        static float RoadSurfaceY(float baseY, float lat) { float u = lat / HW; return baseY + 0.03f + 0.06f * (1f - u * u); }

        static void BuildRoad(RoadPath road)
        {
            var parent = new GameObject("Road").transform; parent.SetParent(Root, false);
            var asphalt = new MeshKit(); var shoulder = new MeshKit(); var white = new MeshKit(); var yellow = new MeshKit();
            float[] lats = { -HW, -HW * 0.75f, -HW * 0.5f, -HW * 0.25f, 0f, HW * 0.25f, HW * 0.5f, HW * 0.75f, HW };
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
                // shoulders (gravel), sloping down, with a skirt that hides any gap to the terrain
                for (int side = -1; side <= 1; side += 2)
                {
                    float li = side * HW, lo = side * (HW + 1.5f);
                    Vector3 a0 = At(c0, rt0, li, 0), a1 = At(c1, rt1, li, 0);
                    Vector3 b0 = c0 + rt0 * lo; b0.y = c0.y - 0.06f; Vector3 b1 = c1 + rt1 * lo; b1.y = c1.y - 0.06f;
                    Vector3 d0 = b0 + rt0 * side * 0.25f + Vector3.down * 0.45f, d1 = b1 + rt1 * side * 0.25f + Vector3.down * 0.45f;
                    Vector2 u0 = new Vector2(0, s / 3f), u1 = new Vector2(0, s1 / 3f), w0 = new Vector2(0.5f, s / 3f), w1 = new Vector2(0.5f, s1 / 3f);
                    Vector2 x0 = new Vector2(0.65f, s / 3f), x1 = new Vector2(0.65f, s1 / 3f);
                    if (side < 0) { shoulder.Quad(b0, a0, a1, b1, w0, u0, u1, w1); shoulder.Quad(d0, b0, b1, d1, x0, w0, w1, x1); }
                    else { shoulder.Quad(a0, b0, b1, a1, u0, w0, w1, u1); shoulder.Quad(b0, d0, d1, b1, w0, x0, x1, w1); }
                }
                // edge lines (worn paint, UV v along road / 4 m)
                float lv0 = s / 4f, lv1 = s1 / 4f;
                for (int side = -1; side <= 1; side += 2)
                {
                    float la = side < 0 ? -(HW - 0.17f) : HW - 0.32f;
                    float lb = la + 0.15f;
                    white.Quad(At(c0, rt0, la, 0.008f), At(c0, rt0, lb, 0.008f), At(c1, rt1, lb, 0.008f), At(c1, rt1, la, 0.008f),
                        new Vector2(0, lv0), new Vector2(1, lv0), new Vector2(1, lv1), new Vector2(0, lv1));
                }
                // dashed center (3 m on, 6 m off)
                if ((int)s % 9 < 3)
                    yellow.Quad(At(c0, rt0, -0.07f, 0.008f), At(c0, rt0, 0.07f, 0.008f), At(c1, rt1, 0.07f, 0.008f), At(c1, rt1, -0.07f, 0.008f),
                        new Vector2(0, lv0), new Vector2(1, lv0), new Vector2(1, lv1), new Vector2(0, lv1));
            }
            var asphaltGo = MeshKit.MakeObject("Asphalt", parent, asphalt.ToMesh("Road"), TM("RoadAsphalt", Mats.Get("Road")), true, false);
            asphaltGo.GetComponent<MeshRenderer>().receiveShadows = true;
            MeshKit.MakeObject("Shoulders", parent, shoulder.ToMesh("Shoulders"), Mats.Get("Gravel"), true, false);
            MeshKit.MakeObject("EdgeLines", parent, white.ToMesh("EdgeLines"), TM("LineWhite", Mats.Lit(new Color(0.78f, 0.78f, 0.74f), 0.35f)), false, false);
            MeshKit.MakeObject("CenterLine", parent, yellow.ToMesh("CenterLine"), TM("LineYellow", Mats.Lit(new Color(0.75f, 0.55f, 0.08f), 0.35f)), false, false);
        }

        // ---------- house + garage ----------
        /// Box mesh with world-scale UVs (tiled PBR textures keep their real size) + optional BoxCollider.
        static GameObject TBox(Transform parent, string name, Vector3 lp, Vector3 size, Material mat, bool collider, float tile, Quaternion? lr = null)
        {
            var mk = new MeshKit();
            mk.BoxTiled(Vector3.zero, Quaternion.identity, size, tile);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = lp;
            go.transform.localRotation = lr ?? Quaternion.identity;
            go.AddComponent<MeshFilter>().sharedMesh = mk.ToMesh(name);
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            if (collider) go.AddComponent<BoxCollider>().size = size;
            return go;
        }

        static void BuildHome(RoadPath road)
        {
            Vector3 p0 = road.GetPoint(0f);
            Quaternion rot = road.GetRotation(0f);
            var home = new GameObject("Home").transform; home.SetParent(Root, false);
            home.SetPositionAndRotation(p0, rot);

            Material roofFb = Mats.Lit(new Color(0.12f, 0.11f, 0.1f), 0.2f);
            Material plaster = TM("HousePlaster", Mats.Get("HouseWall"));
            Material brick = TM("HouseBrick", Mats.Get("HouseWall"));
            Material roof = TM("HouseRoof", roofFb);
            Material planks = TM("HousePlanks", Mats.Get("Wood"));
            Material trim = TM("HouseTrim", Mats.Get("Wood"));
            Material conc = TM("HouseConcrete", Mats.Get("Concrete"));
            Material warm = Mats.Emissive(new Color(1f, 0.68f, 0.36f), 3f);
            Material warmDim = Mats.Emissive(new Color(1f, 0.6f, 0.3f), 1.2f);

            // ---- garage: x in [-3.25, 3.25], z in [-7, 0], door opening 5 x 2.6 on the +z face (facing the car) ----
            TBox(home, "GarageFloor", new Vector3(0, -0.1f, -3.5f), new Vector3(6.5f, 0.3f, 7f), conc, true, 3f);
            TBox(home, "GarageBack", new Vector3(0, 1.6f, -7f), new Vector3(6.5f, 3.2f, 0.25f), brick, true, 2f);
            TBox(home, "GarageSideL", new Vector3(-3.25f, 1.6f, -3.5f), new Vector3(0.25f, 3.2f, 7f), brick, true, 2f);
            TBox(home, "GarageSideR", new Vector3(3.25f, 1.6f, -3.5f), new Vector3(0.25f, 3.2f, 7f), brick, true, 2f);
            TBox(home, "GarageJambL", new Vector3(-2.9f, 1.6f, 0f), new Vector3(0.7f, 3.2f, 0.25f), brick, true, 2f);
            TBox(home, "GarageJambR", new Vector3(2.9f, 1.6f, 0f), new Vector3(0.7f, 3.2f, 0.25f), brick, true, 2f);
            TBox(home, "GarageLintel", new Vector3(0f, 2.9f, 0f), new Vector3(5.2f, 0.6f, 0.25f), brick, true, 2f);
            TBox(home, "GarageRoof", new Vector3(0f, 3.35f, -3.4f), new Vector3(7f, 0.2f, 7.8f), roof, true, 2.5f, Quaternion.Euler(-4f, 0f, 0f));
            TBox(home, "GarageFascia", new Vector3(0f, 3.25f, 0.5f), new Vector3(7.05f, 0.28f, 0.08f), trim, false, 2f);
            TBox(home, "GarageWindow", new Vector3(3.39f, 1.8f, -3.5f), new Vector3(0.04f, 0.6f, 1.2f), Mats.Get("Glass"), false, 1f);
            TBox(home, "GarageWindowFrame", new Vector3(3.37f, 1.8f, -3.5f), new Vector3(0.05f, 0.72f, 1.32f), trim, false, 1f);

            var door = new GameObject("GarageDoor").transform;
            door.SetParent(home, false);
            door.localPosition = new Vector3(0f, 0f, 0.02f);
            door.localRotation = Quaternion.identity;               // forward faces the road/car
            var shutterMesh = Resources.Load<Mesh>("Terrain/Meshes/garage_door");
            if (shutterMesh != null)
            {
                var panel = new GameObject("DoorPanel");             // 5 x 2.6 m, pivot bottom-center, no collider
                panel.transform.SetParent(door, false);
                panel.AddComponent<MeshFilter>().sharedMesh = shutterMesh;
                panel.AddComponent<MeshRenderer>().sharedMaterial = TM("GarageShutter", Mats.Get("GarageDoor"));
            }
            else Box(door, "DoorPanel", new Vector3(0f, 1.3f, 0f), new Vector3(5.0f, 2.6f, 0.08f), Mats.Get("GarageDoor"), false);
            GarageDoor = door;
            // faint red glow leaking under the door (it's in there)
            MakeLight("GarageGlow", home, new Vector3(0f, 0.6f, -2.5f), LightType.Point, new Color(1f, 0.15f, 0.1f), 120f, 6f, false);

            // ---- house: x in [-13.25, -3.35], z in [-8, 0], walls 3 m + gable roof (ridge along x) ----
            const float hx = -8.3f, hz = -4f, wallTop = 3f, halfD = 4f, pitch = 30f;
            TBox(home, "HouseFloor", new Vector3(hx, -0.1f, hz), new Vector3(10.4f, 0.3f, 8.6f), conc, false, 3f);
            TBox(home, "HousePlinth", new Vector3(hx, 0.25f, hz), new Vector3(10.1f, 0.5f, 8.2f), brick, false, 2f);
            TBox(home, "HouseBody", new Vector3(hx, 1.75f, hz), new Vector3(9.9f, 2.5f, 8f), plaster, true, 2.5f);
            TBox(home, "HouseCollider", new Vector3(hx, 0.25f, hz), new Vector3(9.9f, 0.5f, 8f), plaster, true, 2.5f).GetComponent<MeshRenderer>().enabled = false;
            float rise = halfD * Mathf.Tan(pitch * Mathf.Deg2Rad);
            // gables (both windings so they render from either side)
            var gk = new MeshKit();
            foreach (float gx in new[] { -13.25f, -3.35f })
            {
                Vector3 a = new Vector3(gx, wallTop, 0f), b = new Vector3(gx, wallTop + rise, hz), d = new Vector3(gx, wallTop, -8f);
                gk.QuadPlanar(a, b, b, d, Vector3.forward, 2.5f);
                gk.QuadPlanar(d, b, b, a, Vector3.forward, 2.5f);
            }
            var gables = new GameObject("Gables"); gables.transform.SetParent(home, false);
            gables.AddComponent<MeshFilter>().sharedMesh = gk.ToMesh("Gables");
            gables.AddComponent<MeshRenderer>().sharedMaterial = plaster;
            // roof slabs
            Vector3 ridge = new Vector3(hx, wallTop + rise, hz);
            float slabL = halfD / Mathf.Cos(pitch * Mathf.Deg2Rad) + 0.6f;
            for (int sgn = -1; sgn <= 1; sgn += 2)
            {
                Vector3 dn = new Vector3(0f, -Mathf.Sin(pitch * Mathf.Deg2Rad), sgn * Mathf.Cos(pitch * Mathf.Deg2Rad));
                Vector3 nn = new Vector3(0f, Mathf.Cos(pitch * Mathf.Deg2Rad), sgn * Mathf.Sin(pitch * Mathf.Deg2Rad));
                Vector3 c = ridge + dn * (slabL * 0.5f) + nn * 0.1f;
                TBox(home, sgn > 0 ? "RoofFront" : "RoofBack", c, new Vector3(10.7f, 0.16f, slabL), roof, false, 2.2f, Quaternion.LookRotation(dn, nn));
                Vector3 eave = ridge + dn * slabL + nn * 0.02f;
                TBox(home, sgn > 0 ? "FasciaFront" : "FasciaBack", eave, new Vector3(10.75f, 0.24f, 0.06f), trim, false, 2f, Quaternion.LookRotation(dn, nn));
            }
            TBox(home, "RidgeCap", ridge + Vector3.up * 0.22f, new Vector3(10.8f, 0.12f, 0.36f), trim, false, 2f);
            TBox(home, "Chimney", new Vector3(-11.4f, wallTop + rise + 0.2f, -5.6f), new Vector3(0.8f, 2.4f, 0.8f), brick, false, 2f);
            TBox(home, "ChimneyCap", new Vector3(-11.4f, wallTop + rise + 1.45f, -5.6f), new Vector3(0.95f, 0.1f, 0.95f), conc, false, 1f);
            // corner boards
            foreach (var cx in new[] { -13.2f, -3.4f })
                foreach (var cz in new[] { -0.05f, -7.95f })
                    TBox(home, "Corner", new Vector3(cx, 1.75f, cz), new Vector3(0.16f, 2.5f, 0.16f), trim, false, 2f);

            // front door + porch with a little roof
            TBox(home, "DoorFrame", new Vector3(-6.0f, 1.15f, 0.04f), new Vector3(1.3f, 2.3f, 0.08f), trim, false, 1f);
            TBox(home, "FrontDoor", new Vector3(-6.0f, 1.1f, 0.08f), new Vector3(1.0f, 2.1f, 0.06f), planks, false, 1.2f);
            Box(home, "DoorKnob", new Vector3(-5.62f, 1.1f, 0.13f), new Vector3(0.06f, 0.06f, 0.06f), Mats.Lit(new Color(0.55f, 0.45f, 0.25f), 0.7f), false);
            TBox(home, "Porch", new Vector3(-6.0f, 0.075f, 0.9f), new Vector3(2.6f, 0.15f, 1.8f), conc, true, 2f);
            TBox(home, "PorchStep", new Vector3(-6.0f, 0.03f, 1.95f), new Vector3(1.6f, 0.08f, 0.35f), conc, false, 2f);
            TBox(home, "PorchRoof", new Vector3(-6.0f, 2.75f, 0.95f), new Vector3(2.8f, 0.12f, 1.95f), trim, false, 2f, Quaternion.Euler(8f, 0f, 0f));
            TBox(home, "PorchPostL", new Vector3(-7.25f, 1.35f, 1.75f), new Vector3(0.12f, 2.7f, 0.12f), planks, true, 2f);
            TBox(home, "PorchPostR", new Vector3(-4.75f, 1.35f, 1.75f), new Vector3(0.12f, 2.7f, 0.12f), planks, true, 2f);
            Box(home, "PorchBulb", new Vector3(-6.0f, 2.45f, 0.2f), new Vector3(0.15f, 0.15f, 0.15f), Mats.Emissive(new Color(1f, 0.8f, 0.5f), 6f), false);
            MakeLight("PorchLight", home, new Vector3(-6.0f, 2.3f, 0.7f), LightType.Point, new Color(1f, 0.75f, 0.45f), 350f, 10f, true);

            // windows: lit living room (warm), dark kitchen, dim side window
            Window(home, "WindowLit", new Vector3(-10.6f, 1.7f, 0f), 1.5f, 1.1f, Vector3.forward, warm, trim);
            Window(home, "WindowDark", new Vector3(-4.3f, 1.7f, 0f), 0.9f, 1.0f, Vector3.forward, Mats.Get("Glass"), trim);
            Window(home, "WindowSide", new Vector3(-13.25f, 1.7f, -4.5f), 1.2f, 1.0f, Vector3.left, warmDim, trim);
            Window(home, "WindowBack", new Vector3(-8.0f, 1.7f, -8f), 1.2f, 1.0f, Vector3.back, Mats.Get("Glass"), trim);
            MakeLight("WindowLight", home, new Vector3(-10.6f, 1.6f, 1.2f), LightType.Point, new Color(1f, 0.7f, 0.4f), 160f, 7f, false);
            MakeLight("SideWindowLight", home, new Vector3(-14.3f, 1.6f, -4.5f), LightType.Point, new Color(1f, 0.62f, 0.32f), 60f, 5f, false);

            // lived-in clutter: bins by the garage, mailbox at the drive
            Material binMat = Mats.Lit(new Color(0.08f, 0.16f, 0.1f), 0.35f);
            TBox(home, "Bin1", new Vector3(3.95f, 0.55f, -1.2f), new Vector3(0.6f, 1.1f, 0.7f), binMat, true, 1f);
            TBox(home, "Bin2", new Vector3(3.95f, 0.55f, -2.0f), new Vector3(0.6f, 1.1f, 0.7f), Mats.Lit(new Color(0.1f, 0.1f, 0.11f), 0.35f), true, 1f);
            TBox(home, "MailPost", new Vector3(-2.6f, 0.6f, 4.5f), new Vector3(0.1f, 1.2f, 0.1f), planks, false, 1f);
            TBox(home, "MailBox", new Vector3(-2.6f, 1.25f, 4.5f), new Vector3(0.25f, 0.25f, 0.45f), Mats.Get("RustyMetal"), false, 1f);

            HouseDoorPos = home.TransformPoint(new Vector3(-6.0f, 0f, 1.3f));
            HouseDoorPos.y = p0.y + 0.15f;

            float spawnS = 13f;
            Vector3 sp = road.GetPoint(spawnS) + road.GetRight(spawnS) * 1.0f;
            sp.y = RoadSurfaceY(road.GetPoint(spawnS).y, 1f) + 0.5f;
            CarSpawnPose = new Pose(sp, road.GetRotation(spawnS));
        }

        /// Window in a wall: frame, pane (emissive = lit room), cross mullions, sill. `outward` = wall normal (local).
        static void Window(Transform parent, string name, Vector3 wallPoint, float w, float h, Vector3 outward, Material pane, Material trim)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = wallPoint;
            t.localRotation = Quaternion.LookRotation(outward);
            TBox(t, "Frame", new Vector3(0, 0, 0.03f), new Vector3(w + 0.2f, h + 0.2f, 0.06f), trim, false, 1f);
            TBox(t, "Pane", new Vector3(0, 0, 0.065f), new Vector3(w, h, 0.02f), pane, false, 2f);
            TBox(t, "MullionV", new Vector3(0, 0, 0.09f), new Vector3(0.05f, h, 0.03f), trim, false, 1f);
            TBox(t, "MullionH", new Vector3(0, h * 0.1f, 0.09f), new Vector3(w, 0.05f, 0.03f), trim, false, 1f);
            TBox(t, "Sill", new Vector3(0, -h * 0.5f - 0.1f, 0.1f), new Vector3(w + 0.3f, 0.07f, 0.2f), trim, false, 1f);
        }

        // ---------- lamps ----------
        static void BuildLamps(RoadPath road)
        {
            var parent = new GameObject("StreetLamps").transform; parent.SetParent(Root, false);
            var prefab = Resources.Load<GameObject>("Terrain/Props/StreetLamp");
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
                bool lit = i == 1 || i == 3 || i == 4;
                Vector3 headPos;
                GameObject head;
                if (prefab != null)
                {
                    var g = Object.Instantiate(prefab, lamp);
                    g.name = "LampModel";
                    g.transform.localPosition = Vector3.zero; g.transform.localRotation = Quaternion.identity;
                    var anchor = g.transform.Find("LightAnchor");
                    headPos = anchor != null ? anchor.localPosition : new Vector3(0f, 6.4f, 1.9f);
                    var mf = g.GetComponentInChildren<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null)
                    {   // lantern sits at the top of the model, at the end of its (short) arm
                        var b = mf.sharedMesh.bounds;
                        headPos = new Vector3(b.center.x, b.max.y - 0.5f, Mathf.Max(0f, b.max.z - 0.3f));
                    }
                    if (i == 2) g.transform.localRotation = Quaternion.Euler(0f, 0f, 5f);   // leaning, dead
                    head = Box(lamp, "Head", headPos + Vector3.down * 0.03f, new Vector3(0.2f, 0.03f, 0.2f),
                        lit ? Mats.Emissive(new Color(1f, 0.62f, 0.3f), 6f) : Mats.Lit(new Color(0.15f, 0.15f, 0.14f), 0.6f), false);
                }
                else
                {
                    var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    pole.name = "Pole"; pole.transform.SetParent(lamp, false);
                    pole.transform.localPosition = new Vector3(0, 3.5f, 0); pole.transform.localScale = new Vector3(0.18f, 3.5f, 0.18f);
                    pole.GetComponent<Renderer>().sharedMaterial = Mats.Get("RustyMetal");
                    Box(lamp, "Arm", new Vector3(0, 6.9f, 1.0f), new Vector3(0.1f, 0.1f, 2.0f), Mats.Get("RustyMetal"), false);
                    headPos = new Vector3(0, 6.8f, 1.9f);
                    head = Box(lamp, "Head", headPos, new Vector3(0.35f, 0.15f, 0.6f),
                        lit ? Mats.Emissive(new Color(1f, 0.62f, 0.3f), 4f) : Mats.Get("RustyMetal"), false);
                    if (i == 2) head.transform.localRotation = Quaternion.Euler(25f, 0, 10f); // broken, hanging
                }
                if (lit)
                {
                    // sodium spot pointing down (pool of light on the wet asphalt) + faint point for the halo
                    var l = MakeLight("LampLight", lamp, headPos + Vector3.down * 0.15f, LightType.Spot, new Color(1f, 0.6f, 0.3f), i == 1 ? 2600f : 1400f, 26f, i == 1);
                    l.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    l.spotAngle = 125f; l.innerSpotAngle = 60f;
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
