// OWNER: Stops agent (phase 2). Tool stops: parking bay on the right shoulder, boom barrier across the road, pickup
// interactables (gameplay unchanged from phase 1) + realistic dressing:
//   stop 0 = abandoned night gas station (canopy w/ flickering tubes, pumps, hollow kiosk w/ lit interior behind dirty glass,
//            emissive price + store signs with dead letters, decals, puddles, props, covered car)
//   stop 1 = ranger station (wooden cabin, porch light, sign board, flag pole, pickup truck, firewood, tool cart).
// Uses prefabs/materials from Resources/Stops (built by DarkRoad.EditorTools.StopsSetup); falls back to primitives + Mats.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace DarkRoad
{
    public class ToolStop : MonoBehaviour
    {
        public static readonly ToolStop[] Stops = new ToolStop[2];

        public int index;
        public ToolId tool;
        public float roadS;
        public Vector3 bayCenter;
        public Quaternion bayRot;
        public Vector2 baySize = new Vector2(5f, 12f);   // width (lateral), length (along road)
        public Transform barrierPivot;
        public bool BarrierOpen { get; private set; }
        Quaternion closedRot, openRot;
        float openT;
        Interactable carPick, footPick;
        readonly List<GameObject> toolVisuals = new List<GameObject>();
        Vector3 checkpointLocal;

        struct Slab { public float x0, x1, z0, z1, top; }
        readonly List<Slab> slabs = new List<Slab>();

        static float HW => WorldLayout.RoadHalfWidth;

        public static ToolStop Build(int index, float s, ToolId tool, RoadPath road)
        {
            Vector3 c = road.GetPoint(s);
            Quaternion rot = road.GetRotation(s);
            var go = new GameObject(index == 0 ? "Stop1_GasStation" : "Stop2_RangerStation");
            if (WorldBuilder.Root != null) go.transform.SetParent(WorldBuilder.Root, false);
            go.transform.SetPositionAndRotation(c, rot);
            var st = go.AddComponent<ToolStop>();
            st.index = index; st.tool = tool; st.roadS = s;
            st.BuildGeometry();
            Stops[index] = st;
            Debug.Log($"[Stops] stop {index} ({tool}) at road s={s:F0} pos {c.x:F1},{c.y:F1},{c.z:F1} yaw {rot.eulerAngles.y:F0} bay {st.bayCenter.x:F1},{st.bayCenter.y:F1},{st.bayCenter.z:F1}");
            return st;
        }

        Vector3 L(float x, float y, float z) => transform.TransformPoint(new Vector3(x, y, z));

        // ---------------- ground helpers (local frame: x = right of road, z = along travel, y = up from road point) ----
        float Gy(float x, float z)
        {
            Vector3 w = L(x, 0f, z);
            return WorldBuilder.GroundHeight(w.x, w.z) - transform.position.y;
        }

        /// Surface height: top of a registered slab (forecourt, porch...) or the terrain.
        float Sy(float x, float z)
        {
            float g = Gy(x, z);
            float best = float.NegativeInfinity;
            foreach (var s in slabs)
                if (x >= s.x0 && x <= s.x1 && z >= s.z0 && z <= s.z1) best = Mathf.Max(best, s.top);
            return best > float.NegativeInfinity ? Mathf.Max(best, g) : g;
        }

        Vector3 P(float x, float z, float dy = 0f) => new Vector3(x, Sy(x, z) + dy, z);

        /// Box from `top` down to below the lowest ground point under it (never floats on slopes). Registers a slab.
        GameObject SlabBox(string name, float x0, float x1, float z0, float z1, float top, Material mat, bool collider = true)
        {
            float minG = top;
            minG = Mathf.Min(minG, Gy(x0, z0)); minG = Mathf.Min(minG, Gy(x1, z0));
            minG = Mathf.Min(minG, Gy(x0, z1)); minG = Mathf.Min(minG, Gy(x1, z1));
            minG = Mathf.Min(minG, Gy((x0 + x1) * 0.5f, (z0 + z1) * 0.5f));
            float bottom = Mathf.Min(top - 0.25f, minG - 0.25f);
            var g = StopKit.Box(transform, name, new Vector3((x0 + x1) * 0.5f, (top + bottom) * 0.5f, (z0 + z1) * 0.5f),
                                new Vector3(x1 - x0, top - bottom, z1 - z0), mat, collider);
            slabs.Add(new Slab { x0 = x0, x1 = x1, z0 = z0, z1 = z1, top = top });
            return g;
        }

        GameObject Prop(string id, float x, float z, float yaw, Vector3 fbSize, Material fbMat, bool fbCol = false, float dy = 0f, float scale = 1f)
            => StopKit.Prop(id, transform, P(x, z, dy), Quaternion.Euler(0f, yaw, 0f), fbSize, fbMat, fbCol, scale);

        float TopY(GameObject g) => StopKit.TopWorldY(g) - transform.position.y;

        void BuildGeometry()
        {
            var t = transform;
            float bx = HW + 3.2f;
            bayCenter = L(bx, 0.02f, 0f);
            bayRot = transform.rotation;
            GameManager.StopPositions[index] = bayCenter;

            // ---- ground slabs (forecourt / yard), bay slab + painted lines ----
            if (index == 0) SlabBox("Forecourt", HW + 0.3f, HW + 20f, -12f, 12f, 0.0f, StopKit.M("Stops_Asphalt", "Road"));
            else SlabBox("Yard", HW + 0.3f, HW + 9.4f, -11f, 11f, -0.02f, StopKit.M("Stops_Gravel", "Gravel"));
            Material slab = index == 0 ? StopKit.M("Stops_Concrete", "Concrete") : StopKit.M("Stops_Gravel", "Gravel");
            SlabBox("BaySlab", bx - (baySize.x + 0.6f) * 0.5f, bx + (baySize.x + 0.6f) * 0.5f, -baySize.y * 0.5f - 1f, baySize.y * 0.5f + 1f, 0.025f, slab);
            Material paint = StopKit.C("Stops_LinePaint", new Color(0.85f, 0.85f, 0.8f), 0.3f);
            StopKit.Box(t, "BayLineIn", new Vector3(bx - baySize.x * 0.5f, 0.035f, 0f), new Vector3(0.15f, 0.02f, baySize.y), paint, false, default, false);
            StopKit.Box(t, "BayLineOut", new Vector3(bx + baySize.x * 0.5f, 0.035f, 0f), new Vector3(0.15f, 0.02f, baySize.y), paint, false, default, false);
            StopKit.Box(t, "BayLineBack", new Vector3(bx, 0.035f, -baySize.y * 0.5f), new Vector3(baySize.x, 0.02f, 0.15f), paint, false, default, false);
            StopKit.Box(t, "BayLineFront", new Vector3(bx, 0.035f, baySize.y * 0.5f), new Vector3(baySize.x, 0.02f, 0.15f), paint, false, default, false);
            StopKit.Box(t, "BayP", new Vector3(bx, 0.035f, 0f), new Vector3(1.2f, 0.02f, 1.6f), StopKit.C("Stops_YellowPaint", new Color(0.75f, 0.55f, 0.08f), 0.3f), false, default, false);

            // ---- boom barrier just past the bay ----
            float bz = baySize.y * 0.5f + 3f;
            Material red = StopKit.C("Stops_RedPaint", new Color(0.75f, 0.08f, 0.06f), 0.4f), white = StopKit.C("Stops_WhitePaint", new Color(0.85f, 0.85f, 0.82f), 0.4f);
            Material rpaint = StopKit.M("Stops_RustyPaint", "RustyMetal"), dsteel = StopKit.C("Stops_DarkSteel", new Color(0.1f, 0.1f, 0.11f), 0.45f);
            StopKit.Box(t, "BarrierPost", new Vector3(HW + 1.0f, 0.55f, bz), new Vector3(0.45f, 1.1f, 0.45f), rpaint, true);
            StopKit.Box(t, "BarrierCap", new Vector3(HW + 1.0f, 1.13f, bz), new Vector3(0.5f, 0.06f, 0.5f), dsteel, false);
            StopKit.Box(t, "BarrierWeight", new Vector3(HW + 1.45f, 1.05f, bz), new Vector3(0.45f, 0.22f, 0.22f), dsteel, false);
            barrierPivot = new GameObject("BarrierPivot").transform;
            barrierPivot.SetParent(t, false);
            barrierPivot.localPosition = new Vector3(HW + 1.0f, 1.05f, bz);
            barrierPivot.localRotation = Quaternion.identity;
            float armLen = 2f * HW + 1.4f;
            int stripes = 6;
            for (int i = 0; i < stripes; i++)
            {
                float seg = armLen / stripes;
                StopKit.Box(barrierPivot, "Arm" + i, new Vector3(-seg * (i + 0.5f), 0f, 0f), new Vector3(seg, 0.14f, 0.14f), i % 2 == 0 ? red : white, false);
            }
            StopKit.Box(barrierPivot, "ArmReflector", new Vector3(-armLen + 0.1f, 0f, 0f), new Vector3(0.12f, 0.1f, 0.16f), StopKit.E("Stops_Reflector", new Color(1f, 0.05f, 0.03f), 3f), false, default, false);
            // tall invisible blocker on the arm so the car can't slip under it
            var blocker = new GameObject("BarrierBlocker");
            blocker.transform.SetParent(barrierPivot, false);
            blocker.transform.localPosition = new Vector3(-armLen * 0.5f, -0.4f, 0f);
            var bc = blocker.AddComponent<BoxCollider>(); bc.size = new Vector3(armLen, 1.0f, 0.4f);
            closedRot = barrierPivot.localRotation;
            openRot = closedRot * Quaternion.Euler(0f, 0f, -84f);
            StopKit.Box(t, "BarrierRest", new Vector3(-HW - 0.6f, 0.5f, bz), new Vector3(0.25f, 1.0f, 0.25f), rpaint, true);
            StopKit.Box(t, "BarrierRestFork", new Vector3(-HW - 0.6f, 1.02f, bz), new Vector3(0.3f, 0.06f, 0.3f), dsteel, false);
            // jersey barriers so you can't drive around it
            JerseyRun("JerseyL", -HW - 1.2f - 12f, -HW - 1.2f, bz);
            JerseyRun("JerseyR", HW + 1.5f, HW + 17.5f, bz);

            // ---- buildings & dressing ----
            Vector3 footLocal;
            if (index == 0) footLocal = BuildGasStation(t, bx);
            else footLocal = BuildRangerStation(t, bx);

            // ---- interactables ----
            string tname = tool.ToString().ToUpper();
            carPick = MakeInteractable("CarPickup", new Vector3(bx, 1f, 0f), true, 3f, 7f);
            carPick.prompt = "Hold F - grab the " + tname;
            carPick.lockedPrompt = "Park inside the bay and stop";
            carPick.canUse = CarInBay;

            footPick = MakeInteractable("FootPickup", footLocal, false, 2f, 2.5f);
            footPick.prompt = "Hold F - take the " + tname;
            footPick.lockedPrompt = "";
            footPick.canUse = () => GameManager.I != null && !GameManager.I.HasTool(tool);
        }

        void JerseyRun(string name, float x0, float x1, float z)
        {
            float len = x1 - x0, cx = (x0 + x1) * 0.5f;
            var pf = StopKit.Prefab("jersey");
            if (pf == null)
            {
                StopKit.Box(transform, name, new Vector3(cx, 0.45f, z), new Vector3(len, 0.9f, 0.7f), Mats.Get("Concrete"), true);
                return;
            }
            var col = new GameObject(name);
            col.transform.SetParent(transform, false);
            col.transform.localPosition = new Vector3(cx, 0.5f, z);
            var bc = col.AddComponent<BoxCollider>(); bc.size = new Vector3(len, 1.1f, 0.6f);
            int n = Mathf.Max(1, Mathf.RoundToInt(len / 1.56f));
            float seg = len / n;
            for (int i = 0; i < n; i++)
            {
                float x = x0 + seg * (i + 0.5f);
                float j = Mathf.PerlinNoise(x * 0.7f, z * 0.3f + index * 5f) - 0.5f;
                Prop("jersey", x, z + j * 0.12f, j * 6f, new Vector3(1.5f, 0.9f, 0.6f), Mats.Get("Concrete"));
            }
        }

        Interactable MakeInteractable(string name, Vector3 local, bool fromCar, float hold, float radius)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = local;
            var it = go.AddComponent<Interactable>();
            it.usableFromCar = fromCar;
            it.holdSeconds = hold;
            it.radius = radius;
            it.singleUse = true;
            it.onComplete = OnPicked;
            return it;
        }

        public bool InBay(Vector3 p)
        {
            Vector3 lp = Quaternion.Inverse(bayRot) * (p - bayCenter);
            return Mathf.Abs(lp.x) < baySize.x * 0.5f - 0.3f && Mathf.Abs(lp.z) < baySize.y * 0.5f - 0.8f;
        }

        bool CarInBay()
        {
            if (GameManager.I == null || GameManager.I.HasTool(tool)) return false;
            var car = GameRefs.Car;
            if (car == null) return false;
            return car.SpeedKmh < 3f && InBay(car.transform.position);
        }

        void OnPicked()
        {
            if (carPick) carPick.used = true;
            if (footPick) footPick.used = true;
            foreach (var v in toolVisuals) if (v) v.SetActive(false);
            if (GameManager.I == null) return;
            GameManager.I.GiveTool(tool);
            OpenBarrier();
            // on-foot checkpoint next to the stop (free spot), facing the lab
            Vector3 cp = L(checkpointLocal.x, 0f, checkpointLocal.z);
            cp.y = Mathf.Max(WorldBuilder.GroundHeight(cp.x, cp.z), transform.position.y + Sy(checkpointLocal.x, checkpointLocal.z)) + 0.3f;
            Quaternion rot = Quaternion.LookRotation(GameManager.Flat(WorldLayout.LabCenter - cp));
            GameManager.I.SetCheckpoint(cp, rot, GamePhase.Forest);
        }

        public void OpenBarrier()
        {
            if (BarrierOpen) return;
            BarrierOpen = true;
            SFX.Play("metal_clank", barrierPivot.position, 1f);
        }

        void Update()
        {
            if (!BarrierOpen || openT >= 1f) return;
            openT = Mathf.Min(1f, openT + Time.deltaTime / 1.6f);
            float e = openT * openT * (3f - 2f * openT);
            barrierPivot.localRotation = Quaternion.Slerp(closedRot, openRot, e);
        }

        // =====================================================================================================
        // GAS STATION
        // =====================================================================================================
        Vector3 BuildGasStation(Transform t, float bx)
        {
            Material conc = StopKit.M("Stops_Concrete", "Concrete"), dconc = StopKit.M("Stops_DirtyConcrete", "Concrete"), rconc = StopKit.M("Stops_RoughConcrete", "Concrete");
            Material shutter = StopKit.C("Stops_Shutter", new Color(0.62f, 0.62f, 0.6f), 0.35f), wall = StopKit.M("Stops_PeelingWall", "HouseWall");
            Material rpaint = StopKit.M("Stops_RustyPaint", "RustyMetal"), rust = StopKit.M("Stops_RustyMetal", "RustyMetal");
            Material dsteel = StopKit.C("Stops_DarkSteel", new Color(0.1f, 0.1f, 0.11f), 0.45f), yellow = StopKit.C("Stops_YellowPaint", new Color(0.75f, 0.55f, 0.08f), 0.35f);
            Material glass = StopKit.M("Stops_DirtyGlass", "Glass"), wood = StopKit.M("Stops_WoodPeel", "Wood");
            Material tubeOn = StopKit.E("Stops_TubeLit", new Color(0.85f, 0.95f, 1f), 14f), tubeOff = StopKit.E("Stops_TubeOff", new Color(0.6f, 0.7f, 0.75f), 0.02f);
            Material stripe = StopKit.E("Stops_StripeGlow", new Color(1f, 0.08f, 0.05f), 2.5f);
            Material letterRed = StopKit.Opt("Stops_LetterRed"), letterRedDead = StopKit.Opt("Stops_LetterRedDead");
            Material letterAmb = StopKit.Opt("Stops_LetterAmber"), letterAmbDead = StopKit.Opt("Stops_LetterAmberDead");
            Color cool = new Color(0.82f, 0.93f, 1f);
            Material red = StopKit.C("Stops_RedPaint", new Color(0.6f, 0.08f, 0.05f), 0.4f), white = StopKit.C("Stops_WhitePaint", new Color(0.8f, 0.8f, 0.78f), 0.4f);

            // ---------------- canopy ----------------
            float cx0 = HW + 0.7f, cx1 = HW + 9.7f, ccx = (cx0 + cx1) * 0.5f, cz = 7.5f, deckY = 4.6f;
            float px = bx + baySize.x * 0.5f + 1.0f;   // pump island / column line (outer side of the bay)
            StopKit.Box(t, "CanopyDeck", new Vector3(ccx, deckY + 0.15f, 0f), new Vector3(cx1 - cx0, 0.3f, 2f * cz), shutter, true);
            StopKit.Box(t, "FasciaRoad", new Vector3(cx0 - 0.06f, deckY + 0.45f, 0f), new Vector3(0.12f, 1.0f, 2f * cz + 0.24f), shutter, false);
            StopKit.Box(t, "FasciaBack", new Vector3(cx1 + 0.06f, deckY + 0.45f, 0f), new Vector3(0.12f, 1.0f, 2f * cz + 0.24f), shutter, false);
            StopKit.Box(t, "FasciaS", new Vector3(ccx, deckY + 0.45f, -cz - 0.06f), new Vector3(cx1 - cx0, 1.0f, 0.12f), shutter, false);
            StopKit.Box(t, "FasciaN", new Vector3(ccx, deckY + 0.45f, cz + 0.06f), new Vector3(cx1 - cx0, 1.0f, 0.12f), shutter, false);
            StopKit.Box(t, "StripeRoad", new Vector3(cx0 - 0.07f, deckY + 0.12f, 0f), new Vector3(0.14f, 0.2f, 2f * cz + 0.26f), stripe, false, default, false);
            StopKit.Box(t, "StripeBack", new Vector3(cx1 + 0.07f, deckY + 0.12f, 0f), new Vector3(0.14f, 0.2f, 2f * cz + 0.26f), stripe, false, default, false);
            StopKit.Box(t, "StripeS", new Vector3(ccx, deckY + 0.12f, -cz - 0.07f), new Vector3(cx1 - cx0 + 0.02f, 0.2f, 0.14f), stripe, false, default, false);
            StopKit.Box(t, "StripeN", new Vector3(ccx, deckY + 0.12f, cz + 0.07f), new Vector3(cx1 - cx0 + 0.02f, 0.2f, 0.14f), stripe, false, default, false);
            var gasRoad = StopKit.Text(t, "GAS", new Vector3(cx0 - 0.135f, deckY + 0.6f, 0f), Quaternion.Euler(0f, 90f, 0f), 0.55f, letterRed, letterRedDead, -1);
            StopKit.Text(t, "GAS", new Vector3(ccx, deckY + 0.6f, -cz - 0.135f), Quaternion.identity, 0.55f, letterRed, letterRedDead, 2);
            if (gasRoad.Count > 1 && gasRoad[1] != null) AddFlicker(gasRoad[1].gameObject, null, new[] { gasRoad[1] }, letterRed, letterRedDead, 0.5f, true, 0f);

            // fluorescent panels under the deck: 8 fixtures, one dead, one dying
            float[] fxs = { cx0 + 2.0f, cx1 - 2.0f };
            float[] fzs = { -5.2f, -1.75f, 1.75f, 5.2f };
            int k = 0;
            Renderer dying = null;
            var onTubes = new List<Renderer>();
            foreach (float fx in fxs)
                foreach (float fz in fzs)
                {
                    StopKit.Box(t, "TubeHousing" + k, new Vector3(fx, deckY - 0.02f, fz), new Vector3(0.5f, 0.06f, 1.45f), dsteel, false, default, false);
                    bool dead = k == 2, dyingOne = k == 5;
                    var tube = StopKit.Box(t, "Tube" + k, new Vector3(fx, deckY - 0.06f, fz), new Vector3(0.36f, 0.03f, 1.3f), dead ? tubeOff : tubeOn, false, default, false);
                    var r = tube.GetComponent<Renderer>();
                    if (dyingOne) dying = r; else if (!dead) onTubes.Add(r);
                    k++;
                }
            var canopyLight = StopKit.MakeLight(t, "CanopyLight", new Vector3(ccx, deckY - 0.25f, 0f), Quaternion.Euler(90f, 0f, 0f), LightType.Spot, cool, 4200f, 26f, true, 150f);
            AddFlicker(canopyLight.gameObject, new[] { canopyLight }, onTubes.ToArray(), tubeOn, tubeOff, 0.08f, false, 0.06f);
            if (dying != null)
            {
                var dl = StopKit.MakeLight(t, "DyingTubeLight", dying.transform.localPosition + Vector3.down * 0.3f, Quaternion.identity, LightType.Point, cool, 700f, 9f, false);
                AddFlicker(dl.gameObject, new[] { dl }, new[] { dying }, tubeOn, tubeOff, 0.9f, true, 0.2f);
            }

            // pump island, columns, pumps
            SlabBox("PumpIsland", px - 0.75f, px + 0.75f, -6.3f, 6.3f, 0.22f, rconc);
            StopKit.Box(t, "IslandEdgeA", new Vector3(px - 0.76f, 0.11f, 0f), new Vector3(0.04f, 0.2f, 12.6f), yellow, false, default, false);
            StopKit.Box(t, "IslandEdgeB", new Vector3(px + 0.76f, 0.11f, 0f), new Vector3(0.04f, 0.2f, 12.6f), yellow, false, default, false);
            foreach (float z in new[] { -5.6f, 5.6f })
            {
                StopKit.Box(t, "ColumnGuard", new Vector3(px, 0.22f + 0.45f, z), new Vector3(0.62f, 0.9f, 0.62f), yellow, true);
                StopKit.Box(t, "Column", new Vector3(px, (0.22f + deckY) * 0.5f, z), new Vector3(0.4f, deckY - 0.22f, 0.4f), rpaint, true);
            }
            Pump("PumpA", px, -2.6f, false, false);
            Pump("PumpB", px, 2.6f, true, true);
            Prop("jerrycan_plastic", px - 0.35f, 4.1f, 200f, new Vector3(0.27f, 0.32f, 0.34f), Mats.Lit(new Color(0.6f, 0.1f, 0.05f)));
            Prop("oil_tin", px + 0.3f, -4.2f, 30f, new Vector3(0.12f, 0.2f, 0.15f), rust);
            Prop("oil_tin", px + 0.45f, -4.0f, 75f, new Vector3(0.12f, 0.2f, 0.15f), rust);
            var tyre = Prop("tyre", px + 0.1f, -6.9f, 8f, new Vector3(0.6f, 0.6f, 0.17f), StopKit.C("Stops_Rubber", new Color(0.03f, 0.03f, 0.03f), 0.3f));
            tyre.transform.localRotation = Quaternion.Euler(-12f, 8f, 0f);

            // car pickup: fuse crate on the island, right next to the bay (visible from the driver seat)
            var crate = Prop("crate_mil", px, 0f, 90f, new Vector3(0.9f, 0.3f, 0.5f), StopKit.C("Stops_GreenMetal", new Color(0.2f, 0.25f, 0.18f), 0.3f), true);
            toolVisuals.Add(StopKit.Fuse(t, new Vector3(px - 0.1f, TopY(crate) + 0.06f, 0.05f), Quaternion.Euler(0f, 90f, 0f)));
            var glowL = StopKit.MakeLight(t, "FuseGlow", new Vector3(px - 0.3f, TopY(crate) + 0.25f, 0.05f), Quaternion.identity, LightType.Point, new Color(1f, 0.55f, 0.15f), 40f, 2.5f, false);
            toolVisuals.Add(glowL.gameObject);

            // ---------------- kiosk (hollow, lit interior) ----------------
            float kx0 = HW + 10.5f, kx1 = HW + 17.5f, kz = 5f, fl = 0.15f, H = 3.4f, wt = 0.25f;
            float fx2 = kx0 + wt * 0.5f, mid = (fl + H) * 0.5f;
            SlabBox("KioskFloor", kx0, kx1, -kz, kz, fl, conc);
            StopKit.Box(t, "WallBack", new Vector3(kx1 - wt * 0.5f, mid, 0f), new Vector3(wt, H - fl, 2f * kz), wall, true);
            StopKit.Box(t, "WallS", new Vector3((kx0 + kx1) * 0.5f, mid, -kz + wt * 0.5f), new Vector3(kx1 - kx0, H - fl, wt), wall, true);
            StopKit.Box(t, "WallN", new Vector3((kx0 + kx1) * 0.5f, mid, kz - wt * 0.5f), new Vector3(kx1 - kx0, H - fl, wt), wall, true);
            // front wall pieces: pier | door | pier | window | pier
            FrontPiece("PierA", fx2, -kz, -2.4f, fl, H, wall);
            FrontPiece("DoorHeader", fx2, -2.4f, -1.3f, 2.3f, H, wall);
            FrontPiece("PierB", fx2, -1.3f, -0.6f, fl, H, wall);
            FrontPiece("Sill", fx2, -0.6f, 4.3f, fl, 0.95f, wall);
            FrontPiece("WinHeader", fx2, -0.6f, 4.3f, 2.55f, H, wall);
            FrontPiece("PierC", fx2, 4.3f, kz, fl, H, wall);
            StopKit.Box(t, "Plinth", new Vector3(kx0 - 0.02f, 0.3f, 0f), new Vector3(0.06f, 0.3f, 2f * kz), StopKit.M("Stops_DirtyConcrete", "Concrete"), false);
            var shop = StopKit.Box(t, "ShopWindow", new Vector3(fx2, 1.75f, 1.85f), new Vector3(0.03f, 1.6f, 4.9f), glass, true, default, false);
            foreach (float mz in new[] { -0.6f, 1.0f, 2.7f, 4.3f })
                StopKit.Box(t, "Mullion", new Vector3(fx2, 1.75f, mz), new Vector3(0.1f, 1.62f, 0.08f), dsteel, false);
            // glass door, ajar
            var hinge = new GameObject("DoorHinge").transform;
            hinge.SetParent(t, false); hinge.localPosition = new Vector3(fx2, fl, -1.32f); hinge.localRotation = Quaternion.Euler(0f, -38f, 0f);
            StopKit.Box(hinge, "DoorTop", new Vector3(0f, 2.08f, -0.53f), new Vector3(0.05f, 0.08f, 1.06f), dsteel, false);
            StopKit.Box(hinge, "DoorKick", new Vector3(0f, 0.16f, -0.53f), new Vector3(0.05f, 0.32f, 1.06f), dsteel, false);
            StopKit.Box(hinge, "DoorStileA", new Vector3(0f, 1.06f, -0.03f), new Vector3(0.05f, 2.12f, 0.06f), dsteel, false);
            StopKit.Box(hinge, "DoorStileB", new Vector3(0f, 1.06f, -1.03f), new Vector3(0.05f, 2.12f, 0.06f), dsteel, false);
            StopKit.Box(hinge, "DoorGlass", new Vector3(0f, 1.2f, -0.53f), new Vector3(0.02f, 1.7f, 0.94f), glass, false, default, false);
            StopKit.Box(hinge, "DoorBar", new Vector3(-0.06f, 1.05f, -0.9f), new Vector3(0.04f, 0.04f, 0.3f), StopKit.C("Stops_Steel", new Color(0.5f, 0.5f, 0.5f), 0.6f), false, default, false);
            // roof
            StopKit.Box(t, "KioskRoof", new Vector3((kx0 + kx1) * 0.5f, H + 0.15f, 0f), new Vector3(kx1 - kx0 + 0.6f, 0.3f, 2f * kz + 0.6f), dconc, true);
            StopKit.Box(t, "RoofTrim", new Vector3(kx0 - 0.32f, H + 0.15f, 0f), new Vector3(0.05f, 0.44f, 2f * kz + 0.62f), rust, false);
            Prop("aircon", kx1 - 1.4f, kz + 0.2f, 0f, new Vector3(1.8f, 0.93f, 0.37f), rust, true);
            var shutterDoor = Prop("shutter_door", kx0 + 2.4f, kz + 0.17f, 0f, new Vector3(3.08f, 2.4f, 0.3f), StopKit.M("Stops_Shutter", "GarageDoor"));
            shutterDoor.transform.localPosition = new Vector3(kx0 + 2.4f, Mathf.Max(fl, Sy(kx0 + 2.4f, kz + 0.17f)), kz + 0.17f);

            // interior
            StopKit.Box(t, "Counter", new Vector3(kx1 - 1.6f, fl + 0.5f, -2.3f), new Vector3(0.7f, 1.0f, 3.0f), wood, true);
            StopKit.Box(t, "CounterTop", new Vector3(kx1 - 1.6f, fl + 1.025f, -2.3f), new Vector3(0.8f, 0.05f, 3.1f), dsteel, false);
            StopKit.Prop("cash_register", t, new Vector3(kx1 - 1.6f, fl + 1.05f, -3.0f), Quaternion.Euler(0f, -90f, 0f), new Vector3(0.6f, 0.4f, 0.6f), dsteel, false);
            float[] shelfZ = { 0.5f, 1.1f, 1.7f, 2.3f, 2.9f };
            for (int i = 0; i < shelfZ.Length; i++)
            {
                StopKit.Prop("shelves", t, new Vector3(kx0 + 2.4f, fl, shelfZ[i]), Quaternion.Euler(0f, 90f, 0f), new Vector3(0.55f, 2.1f, 0.5f), dsteel, false);
                if (i != 3) StopKit.Prop("shelves", t, new Vector3(kx0 + 4.2f, fl, shelfZ[i]), Quaternion.Euler(0f, 90f + (i == 4 ? 12f : 0f), 0f), new Vector3(0.55f, 2.1f, 0.5f), dsteel, false);
            }
            StopKit.Prop("cardboard_box", t, new Vector3(kx0 + 3.3f, fl, 2.0f), Quaternion.Euler(0f, 25f, 0f), new Vector3(0.39f, 0.34f, 0.5f), wood, false);
            StopKit.Prop("cardboard_box", t, new Vector3(kx0 + 3.1f, fl, 3.6f), Quaternion.Euler(0f, -40f, 0f), new Vector3(0.39f, 0.34f, 0.5f), wood, false);
            StopKit.Prop("trashbag", t, new Vector3(kx0 + 1.0f, fl, 3.8f), Quaternion.Euler(0f, 60f, 0f), new Vector3(0.5f, 0.55f, 0.45f), dsteel, false);
            StopKit.Prop("wet_sign", t, new Vector3(kx0 + 1.2f, fl, -1.9f), Quaternion.Euler(0f, -70f, 0f), new Vector3(0.3f, 0.63f, 0.36f), yellow, false);
            var inTubeA = StopKit.Box(t, "InTubeA", new Vector3(kx0 + 3.3f, H - 0.05f, 1.6f), new Vector3(0.3f, 0.05f, 1.3f), tubeOn, false, default, false);
            StopKit.Box(t, "InTubeB", new Vector3(kx0 + 3.3f, H - 0.05f, -2.4f), new Vector3(0.3f, 0.05f, 1.3f), tubeOff, false, default, false);
            var inL = StopKit.MakeLight(t, "KioskInteriorLight", new Vector3(kx0 + 3.3f, H - 0.45f, 0.8f), Quaternion.identity, LightType.Point, new Color(0.75f, 0.95f, 0.85f), 1100f, 10f, false);
            AddFlicker(inL.gameObject, new[] { inL }, new[] { inTubeA.GetComponent<Renderer>() }, tubeOn, tubeOff, 0.35f, true, 0.12f);

            // store sign "FOOD MART" over the window (dead A, flickering O)
            StopKit.Box(t, "StoreSignBack", new Vector3(kx0 - 0.07f, 2.98f, 1.85f), new Vector3(0.1f, 0.62f, 5.0f), dsteel, false);
            var sign = StopKit.Text(t, "FOOD MART", new Vector3(kx0 - 0.13f, 2.98f, 1.85f), Quaternion.Euler(0f, 90f, 0f), 0.44f, letterRed, letterRedDead, 6);
            if (sign.Count > 2 && sign[2] != null) AddFlicker(sign[2].gameObject, null, new[] { sign[2] }, letterRed, letterRedDead, 0.7f, true, 0f);
            if (letterRed != null)
                StopKit.MakeLight(t, "StoreSignGlow", new Vector3(kx0 - 0.6f, 2.9f, 1.85f), Quaternion.identity, LightType.Point, new Color(1f, 0.15f, 0.1f), 160f, 4.5f, false);

            // security lamp above the door
            var lamp = StopKit.Prop("security_light", t, new Vector3(kx0 - 0.02f, 2.42f, -1.85f), Quaternion.Euler(0f, -90f, 0f), new Vector3(0.3f, 0.3f, 0.3f), StopKit.E("Stops_BulbWarm", new Color(1f, 0.8f, 0.55f), 16f), false);
            var lampL = StopKit.MakeLight(t, "DoorLampLight", new Vector3(kx0 - 0.45f, 2.25f, -1.85f), Quaternion.identity, LightType.Point, new Color(1f, 0.78f, 0.5f), 420f, 8f, false);
            AddFlicker(lampL.gameObject, new[] { lampL }, StopKit.GlassRenderers(lamp), StopKit.Opt("Stops_LampGlass"), StopKit.Opt("Stops_BulbOff"), 0.15f, false, 0.05f);

            // fuse cabinet (on-foot pickup) against pier A
            var ub = Prop("utility_box", kx0 - 0.3f, -3.7f, -90f, new Vector3(0.43f, 1.12f, 0.52f), StopKit.C("Stops_GreenMetal", new Color(0.3f, 0.36f, 0.28f), 0.4f), true);
            toolVisuals.Add(StopKit.Fuse(t, new Vector3(kx0 - 0.3f, TopY(ub) + 0.06f, -3.7f), Quaternion.Euler(0f, 90f, 0f)));
            StopKit.Box(t, "FuseLed", new Vector3(kx0 - 0.54f, Sy(kx0 - 0.3f, -3.7f) + 0.95f, -3.55f), new Vector3(0.02f, 0.04f, 0.04f), StopKit.E("Stops_FuseGlow", new Color(1f, 0.5f, 0.05f), 7f), false, default, false);
            StopKit.Prop("power_box", t, new Vector3(kx0 - 0.02f, 1.3f, -4.6f), Quaternion.Euler(0f, -90f, 0f), new Vector3(0.11f, 0.5f, 0.35f), dsteel, false);
            StopKit.Prop("payphone", t, new Vector3(kx0 - 0.02f, 1.0f, 4.65f), Quaternion.Euler(0f, -90f, 0f), new Vector3(0.3f, 0.74f, 0.4f), dsteel, false);

            // ---------------- exterior props ----------------
            Material barrelFb = StopKit.M("Stops_RustyMetal", "RustyMetal");
            Prop("barrel", kx1 + 0.8f, -3.5f, 10f, new Vector3(0.5f, 0.88f, 0.5f), barrelFb, true);
            Prop("barrel", kx1 + 1.4f, -2.9f, 80f, new Vector3(0.5f, 0.88f, 0.5f), barrelFb, true);
            Prop("barrel", kx1 + 0.85f, -2.35f, 150f, new Vector3(0.5f, 0.88f, 0.5f), barrelFb, true);
            var tipped = Prop("barrel_red", kx1 + 1.9f, -4.6f, 0f, new Vector3(0.56f, 0.88f, 0.56f), red, true);
            tipped.transform.localRotation = Quaternion.Euler(90f, 35f, 0f);
            tipped.transform.localPosition += Vector3.up * 0.28f;
            for (int i = 0; i < 3; i++)
            {
                var ty = Prop("tyre", kx1 + 0.9f, 3.0f, i * 37f, new Vector3(0.6f, 0.6f, 0.17f), StopKit.C("Stops_Rubber", new Color(0.03f, 0.03f, 0.03f), 0.3f), false, 0.085f + i * 0.165f);
                ty.transform.localRotation = Quaternion.Euler(90f, i * 37f, 0f);
                ty.transform.localPosition += new Vector3(0f, 0f, -0.3f);
            }
            Prop("tyre", kx1 + 0.35f, 4.2f, 90f, new Vector3(0.6f, 0.6f, 0.17f), StopKit.C("Stops_Rubber", new Color(0.03f, 0.03f, 0.03f), 0.3f)).transform.localRotation = Quaternion.Euler(-14f, 90f, 0f);
            Prop("lpg_tank", kx0 + 0.9f, -kz - 0.4f, 20f, new Vector3(0.41f, 0.64f, 0.41f), white, true);
            Prop("lpg_tank", kx0 + 1.5f, -kz - 0.45f, 140f, new Vector3(0.41f, 0.64f, 0.41f), white, true);
            Prop("trash_can", kx0 - 1.3f, -kz - 0.4f, 180f, new Vector3(0.9f, 0.9f, 0.56f), rust, true);
            Prop("trashbag", kx1 - 0.7f, -kz - 0.6f, 20f, new Vector3(0.5f, 0.55f, 0.45f), dsteel);
            Prop("trashbag", kx1 - 0.1f, -kz - 0.8f, 110f, new Vector3(0.5f, 0.55f, 0.45f), dsteel);
            Prop("trashbag", kx1 - 1.2f, -kz - 1.0f, 250f, new Vector3(0.5f, 0.55f, 0.45f), dsteel);
            var cb = Prop("cardboard_box", kx1 + 0.7f, 0.6f, 15f, new Vector3(0.39f, 0.34f, 0.5f), wood);
            StopKit.Prop("cardboard_box", t, new Vector3(kx1 + 0.72f, TopY(cb), 0.58f), Quaternion.Euler(0f, 40f, 0f), new Vector3(0.39f, 0.34f, 0.5f), wood, false);
            Prop("wet_sign", kx0 - 0.8f, -0.6f, -110f, new Vector3(0.3f, 0.63f, 0.36f), yellow);
            Prop("covered_car", kx0 + 4.8f, -8.7f, 93f, new Vector3(1.8f, 1.4f, 4.4f), StopKit.C("Stops_Flag", new Color(0.25f, 0.27f, 0.3f), 0.2f), true);
            Prop("jerrycan", kx0 + 2.4f, -7.4f, 60f, new Vector3(0.35f, 0.45f, 0.17f), red);

            // ---------------- price sign pylon (faces both directions along the road) ----------------
            float sxp = HW + 2.6f, szp = -10.8f;
            SlabBox("PylonBase", sxp - 1.3f, sxp + 1.3f, szp - 0.35f, szp + 0.35f, 0.45f, rconc);
            StopKit.Box(t, "PylonLegA", new Vector3(sxp - 0.85f, 2.4f, szp), new Vector3(0.22f, 3.9f, 0.22f), rust, true);
            StopKit.Box(t, "PylonLegB", new Vector3(sxp + 0.85f, 2.4f, szp), new Vector3(0.22f, 3.9f, 0.22f), rust, true);
            StopKit.Box(t, "PylonCabinet", new Vector3(sxp, 5.4f, szp), new Vector3(2.5f, 2.5f, 0.4f), shutter, false);
            StopKit.Box(t, "PylonPanel", new Vector3(sxp, 4.95f, szp), new Vector3(2.2f, 1.35f, 0.42f), dsteel, false);
            StopKit.Box(t, "PylonStripe", new Vector3(sxp, 5.82f, szp), new Vector3(2.52f, 0.12f, 0.42f), stripe, false, default, false);
            for (int side = 0; side < 2; side++)
            {
                float zf = side == 0 ? szp - 0.215f : szp + 0.215f;
                Quaternion q = side == 0 ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
                StopKit.Text(t, "GAS", new Vector3(sxp, 6.2f, zf), q, 0.55f, letterRed, letterRedDead, -1);
                var r1 = StopKit.Text(t, "UNL 3.89", new Vector3(sxp, 5.25f, zf), q, 0.3f, letterAmb, letterAmbDead, side == 0 ? 5 : -1);
                StopKit.Text(t, "DSL 4.19", new Vector3(sxp, 4.7f, zf), q, 0.3f, letterAmb, letterAmbDead, side == 1 ? 6 : -1);
                if (side == 0 && r1.Count > 7 && r1[7] != null) AddFlicker(r1[7].gameObject, null, new[] { r1[7] }, letterAmb, letterAmbDead, 0.6f, true, 0f);
            }

            // ---------------- decals, puddles ----------------
            Material oil = StopKit.Opt("Stops_DecalOil"), crack = StopKit.Opt("Stops_DecalCrack"), puddle = StopKit.Opt("Stops_Puddle");
            DecalAt(oil, bx, 0.6f, 20f, 1.6f); DecalAt(oil, bx - 0.3f, -3.4f, 70f, 1.1f); DecalAt(oil, px - 1.1f, 2.6f, 10f, 1.0f);
            DecalAt(oil, px - 1.0f, -2.6f, 130f, 1.2f); DecalAt(oil, kx0 + 4.8f, -8.7f, 0f, 2.4f); DecalAt(oil, bx + 0.4f, 4.6f, 200f, 0.8f);
            DecalAt(crack, HW + 1.8f, -8.5f, 30f, 3.2f); DecalAt(crack, kx0 - 1.5f, 8.0f, 100f, 3.0f); DecalAt(crack, px + 1.8f, -6.8f, 210f, 2.6f);
            DecalAt(crack, kx1 + 1.0f, 8.5f, 60f, 3.0f); DecalAt(crack, bx, -6.0f, 300f, 2.2f);
            PuddleAt(puddle, bx + 0.7f, -3.0f, 1.8f, 1.2f, 20f); PuddleAt(puddle, px + 2.0f, 3.8f, 1.3f, 0.9f, 80f);
            PuddleAt(puddle, HW + 1.6f, 6.0f, 2.2f, 1.3f, 140f); PuddleAt(puddle, kx0 + 1.5f, -7.4f, 1.6f, 1.1f, 40f);
            PuddleAt(puddle, kx0 - 2.0f, -10.0f, 2.0f, 1.4f, 170f); PuddleAt(puddle, kx1 + 1.0f, 7.0f, 1.5f, 1.0f, 10f);

            checkpointLocal = new Vector3(kx0 - 1.6f, 0f, -1.0f);
            return new Vector3(kx0 - 0.95f, Sy(kx0 - 0.95f, -3.7f) + 1.0f, -3.7f);
        }

        void FrontPiece(string name, float x, float z0, float z1, float y0, float y1, Material m)
            => StopKit.Box(transform, name, new Vector3(x, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), new Vector3(0.25f, y1 - y0, z1 - z0), m, true);

        void Pump(string name, float x, float z, bool deadScreen, bool deadLogo)
        {
            Material dconc = StopKit.M("Stops_DirtyConcrete", "Concrete"), green = StopKit.C("Stops_GreenMetal", new Color(0.25f, 0.35f, 0.28f), 0.35f);
            Material shutter = StopKit.C("Stops_Shutter", new Color(0.62f, 0.62f, 0.6f), 0.35f), red = StopKit.C("Stops_RedPaint", new Color(0.6f, 0.08f, 0.05f), 0.4f);
            Material dsteel = StopKit.C("Stops_DarkSteel", new Color(0.1f, 0.1f, 0.11f), 0.45f), rubber = StopKit.C("Stops_Rubber", new Color(0.02f, 0.02f, 0.02f), 0.35f);
            Material logo = StopKit.E("Stops_PumpLogo", new Color(1f, 0.45f, 0.1f), 3f), off = StopKit.E("Stops_BulbOff", new Color(0.3f, 0.3f, 0.3f), 0.01f);
            Material screen = StopKit.E("Stops_PumpScreen", new Color(0.2f, 1f, 0.5f), 0.9f), glass = StopKit.C("Stops_Glass", new Color(0.02f, 0.025f, 0.03f), 0.92f);
            var p = new GameObject(name).transform;
            p.SetParent(transform, false);
            p.localPosition = new Vector3(x, Sy(x, z), z);
            StopKit.Box(p, "Plinth", new Vector3(0f, 0.06f, 0f), new Vector3(0.75f, 0.12f, 1.2f), dconc, true);
            StopKit.Box(p, "Body", new Vector3(0f, 0.12f + 0.72f, 0f), new Vector3(0.5f, 1.44f, 0.95f), green, true);
            StopKit.Box(p, "Header", new Vector3(0f, 1.76f, 0f), new Vector3(0.6f, 0.4f, 1.06f), shutter, false);
            StopKit.Box(p, "HeaderBand", new Vector3(0f, 1.6f, 0f), new Vector3(0.62f, 0.07f, 1.08f), red, false);
            for (int s = -1; s <= 1; s += 2)
            {
                StopKit.Box(p, "Logo", new Vector3(s * 0.305f, 1.8f, 0f), new Vector3(0.02f, 0.22f, 0.72f), deadLogo && s > 0 ? off : logo, false, default, false);
                StopKit.Box(p, "Bezel", new Vector3(s * 0.255f, 1.28f, 0.05f), new Vector3(0.012f, 0.34f, 0.56f), dsteel, false, default, false);
                StopKit.Box(p, "Screen", new Vector3(s * 0.262f, 1.28f, 0.05f), new Vector3(0.012f, 0.26f, 0.46f), deadScreen ? glass : screen, false, default, false);
                StopKit.Box(p, "Holster", new Vector3(s * 0.29f, 0.98f, -0.32f), new Vector3(0.1f, 0.28f, 0.16f), dsteel, false);
                StopKit.Box(p, "Nozzle", new Vector3(s * 0.36f, 1.02f, -0.32f), new Vector3(0.08f, 0.2f, 0.07f), rubber, false);
                Vector3[] hose =
                {
                    new Vector3(s * 0.26f, 1.45f, 0.38f), new Vector3(s * 0.5f, 1.15f, 0.44f), new Vector3(s * 0.62f, 0.62f, 0.25f),
                    new Vector3(s * 0.58f, 0.6f, -0.1f), new Vector3(s * 0.42f, 0.95f, -0.3f)
                };
                for (int i = 0; i < hose.Length - 1; i++) StopKit.Seg(p, hose[i], hose[i + 1], 0.022f, rubber);
            }
        }

        void DecalAt(Material m, float x, float z, float yaw, float size)
        {
            if (m == null) return;
            StopKit.Decal(transform, m, new Vector3(x, Sy(x, z) + 0.05f, z), yaw, size, size);
        }

        void PuddleAt(Material m, float x, float z, float sx, float sz, float yaw)
        {
            if (m == null) return;
            StopKit.Puddle(transform, m, new Vector3(x, Sy(x, z) + 0.006f, z), yaw, sx, sz);
        }

        void AddFlicker(GameObject host, Light[] lights, Renderer[] bulbs, Material on, Material off, float dropouts, bool stutter, float buzz)
        {
            var f = host.AddComponent<StopsFlicker>();
            f.lights = lights ?? new Light[0];
            f.bulbs = bulbs ?? new Renderer[0];
            f.onMat = on; f.offMat = off;
            f.dropoutPerSec = dropouts; f.stutter = stutter; f.buzz = buzz;
        }

        // =====================================================================================================
        // RANGER STATION
        // =====================================================================================================
        Vector3 BuildRangerStation(Transform t, float bx)
        {
            Material rconc = StopKit.M("Stops_RoughConcrete", "Concrete"), siding = StopKit.M("Stops_Siding", "Wood"), planks = StopKit.M("Stops_Planks", "Wood");
            Material woodp = StopKit.M("Stops_WoodPeel", "Wood"), corr = StopKit.M("Stops_Corrugated", "RustyMetal"), rust = StopKit.M("Stops_RustyMetal", "RustyMetal");
            Material steel = StopKit.C("Stops_Steel", new Color(0.5f, 0.5f, 0.5f), 0.6f), dsteel = StopKit.C("Stops_DarkSteel", new Color(0.1f, 0.1f, 0.11f), 0.45f);
            Material warm = StopKit.E("Stops_WindowWarm", new Color(1f, 0.68f, 0.35f), 2f), warmOff = StopKit.E("Stops_WindowWarmOff", new Color(1f, 0.68f, 0.35f), 0.03f);
            Material bark = Mats.Get("Bark"), red = StopKit.C("Stops_RedPaint", new Color(0.6f, 0.08f, 0.05f), 0.4f);
            Color warmC = new Color(1f, 0.72f, 0.45f);

            // ---------------- cabin ----------------
            float cx0 = HW + 11f, cx1 = cx0 + 6f, cz = 4f, foot = 0.45f, eave = 3.1f, ridge = 4.7f, ccx = (cx0 + cx1) * 0.5f;
            SlabBox("CabinFooting", cx0 - 0.1f, cx1 + 0.1f, -cz - 0.1f, cz + 0.1f, foot, rconc);
            StopKit.Box(t, "CabinWalls", new Vector3(ccx, (foot + eave) * 0.5f, 0f), new Vector3(cx1 - cx0, eave - foot, 2f * cz), siding, true);
            foreach (var c in new[] { new Vector2(cx0, -cz), new Vector2(cx0, cz), new Vector2(cx1, -cz), new Vector2(cx1, cz) })
                StopKit.Box(t, "CornerTrim", new Vector3(c.x, (foot + eave) * 0.5f, c.y), new Vector3(0.16f, eave - foot + 0.02f, 0.16f), woodp, false);
            StopKit.Gable(t, "GableS", cx0, cx1, eave, ridge, -cz - 0.002f, -1f, siding);
            StopKit.Gable(t, "GableN", cx0, cx1, eave, ridge, cz + 0.002f, 1f, siding);
            float run = (cx1 - cx0) * 0.5f + 0.45f, ang = Mathf.Atan2(ridge - eave, (cx1 - cx0) * 0.5f) * Mathf.Rad2Deg;
            float len = run / Mathf.Cos(ang * Mathf.Deg2Rad), cy = ridge + 0.08f - run * 0.5f * Mathf.Tan(ang * Mathf.Deg2Rad);
            StopKit.Box(t, "RoofW", new Vector3(ccx - run * 0.5f, cy, 0f), new Vector3(len, 0.08f, 2f * cz + 0.9f), corr, true, Quaternion.Euler(0f, 0f, ang));
            StopKit.Box(t, "RoofE", new Vector3(ccx + run * 0.5f, cy, 0f), new Vector3(len, 0.08f, 2f * cz + 0.9f), corr, true, Quaternion.Euler(0f, 0f, -ang));
            StopKit.Box(t, "RoofRidge", new Vector3(ccx, ridge + 0.13f, 0f), new Vector3(0.36f, 0.08f, 2f * cz + 0.92f), rust, false);
            StopKit.Box(t, "Chimney", new Vector3(ccx + 1.6f, ridge - 0.2f, -1.8f), new Vector3(0.45f, 1.6f, 0.45f), rconc, false);

            // porch + steps + posts + rails + lean-to roof
            SlabBox("PorchDeck", cx0 - 2.0f, cx0, -3.2f, 3.2f, foot, planks);
            SlabBox("Step", cx0 - 2.5f, cx0 - 2.0f, -0.8f, 0.8f, 0.22f, planks);
            float postX = cx0 - 1.85f;
            foreach (float z in new[] { -3.05f, -0.85f, 0.85f, 3.05f })
                StopKit.Box(t, "PorchPost", new Vector3(postX, foot + 1.15f, z), new Vector3(0.14f, 2.3f, 0.14f), woodp, true);
            foreach (var zr in new[] { new Vector2(-3.05f, -0.85f), new Vector2(0.85f, 3.05f) })
            {
                float zc = (zr.x + zr.y) * 0.5f, zl = zr.y - zr.x;
                StopKit.Box(t, "RailTop", new Vector3(postX, foot + 0.95f, zc), new Vector3(0.09f, 0.07f, zl), woodp, true);
                StopKit.Box(t, "RailLow", new Vector3(postX, foot + 0.4f, zc), new Vector3(0.07f, 0.06f, zl), woodp, false);
            }
            float pAng = Mathf.Atan2(0.4f, 2.2f) * Mathf.Rad2Deg;
            StopKit.Box(t, "PorchBeam", new Vector3(postX, foot + 2.33f, 0f), new Vector3(0.14f, 0.14f, 6.6f), woodp, false);
            StopKit.Box(t, "PorchRoof", new Vector3(cx0 - 1.1f, foot + 2.6f, 0f), new Vector3(2.35f, 0.06f, 6.9f), corr, false, Quaternion.Euler(0f, 0f, pAng));

            // door + windows
            StopKit.Box(t, "DoorFrame", new Vector3(cx0 - 0.03f, foot + 1.1f, 1.0f), new Vector3(0.08f, 2.2f, 1.15f), woodp, false);
            StopKit.Box(t, "Door", new Vector3(cx0 - 0.05f, foot + 1.05f, 1.0f), new Vector3(0.06f, 2.06f, 0.95f), StopKit.C("Stops_DarkSteel", new Color(0.12f, 0.08f, 0.05f), 0.3f), false);
            StopKit.Box(t, "DoorKnob", new Vector3(cx0 - 0.1f, foot + 1.0f, 0.62f), new Vector3(0.05f, 0.05f, 0.05f), StopKit.C("Stops_Brass", new Color(0.6f, 0.45f, 0.2f), 0.6f), false, default, false);
            Window(new Vector3(cx0 - 0.04f, foot + 1.45f, -2.0f), new Vector3(0.08f, 1.05f, 1.25f), 0, warm, woodp, null, warmOff);
            Window(new Vector3(cx0 + 1.6f, foot + 1.45f, -cz - 0.04f), new Vector3(1.25f, 1.05f, 0.08f), 2, warm, woodp, null, warmOff);
            Window(new Vector3(cx0 + 4.2f, foot + 1.45f, cz + 0.04f), new Vector3(1.25f, 1.05f, 0.08f), 2, warm, woodp, "flicker", warmOff);

            // porch light (the one shadow caster here) + lantern
            var wl = StopKit.Prop("wall_lamp", t, new Vector3(cx0 - 0.02f, foot + 2.05f, -0.35f), Quaternion.Euler(0f, -90f, 0f), new Vector3(0.2f, 0.3f, 0.2f), StopKit.E("Stops_BulbWarm", new Color(1f, 0.8f, 0.55f), 16f), false);
            var porch = StopKit.MakeLight(t, "PorchLight", new Vector3(cx0 - 0.35f, foot + 1.95f, -0.35f), Quaternion.LookRotation(new Vector3(-0.75f, -1f, 0f)), LightType.Spot, warmC, 2600f, 18f, true, 140f);
            AddFlicker(porch.gameObject, new[] { porch }, StopKit.GlassRenderers(wl), StopKit.Opt("Stops_LampGlass"), StopKit.Opt("Stops_BulbOff"), 0.05f, false, 0.03f);
            StopKit.Prop("lantern", t, new Vector3(postX, foot + 0.99f, -2.3f), Quaternion.Euler(0f, 30f, 0f), new Vector3(0.12f, 0.29f, 0.12f), StopKit.E("Stops_BulbWarm", new Color(1f, 0.8f, 0.55f), 16f), false);
            var lan = StopKit.MakeLight(t, "LanternLight", new Vector3(postX, foot + 1.15f, -2.3f), Quaternion.identity, LightType.Point, new Color(1f, 0.62f, 0.3f), 160f, 5f, false);
            AddFlicker(lan.gameObject, new[] { lan }, null, null, null, 0f, false, 0.35f);
            StopKit.Prop("bench", t, new Vector3(cx0 - 0.4f, foot, -2.0f), Quaternion.Euler(0f, -90f, 0f), new Vector3(1.16f, 0.89f, 0.5f), woodp, false);
            StopKit.Prop("bucket", t, new Vector3(cx0 - 1.4f, foot, 2.4f), Quaternion.Euler(0f, 40f, 0f), new Vector3(0.36f, 0.55f, 0.36f), woodp, false);

            // ---------------- sign board (faces oncoming traffic, angled to the road) ----------------
            var sg = new GameObject("RangerSign").transform;
            sg.SetParent(t, false);
            float sgx = HW + 2.6f, sgz = -10.2f;
            sg.localPosition = new Vector3(sgx, Sy(sgx, sgz), sgz);
            sg.localRotation = Quaternion.LookRotation(new Vector3(0.45f, 0f, 1f));
            StopKit.Box(sg, "PostA", new Vector3(-1.35f, 1.15f, 0.05f), new Vector3(0.14f, 2.3f, 0.14f), woodp, true);
            StopKit.Box(sg, "PostB", new Vector3(1.35f, 1.15f, 0.05f), new Vector3(0.14f, 2.3f, 0.14f), woodp, true);
            StopKit.Box(sg, "Board", new Vector3(0f, 1.75f, 0f), new Vector3(2.9f, 1.15f, 0.07f), StopKit.M("Stops_SignBoard", "Wood"), false);
            StopKit.Box(sg, "BoardTrim", new Vector3(0f, 2.36f, 0f), new Vector3(3.0f, 0.08f, 0.12f), woodp, false);
            Material paintL = StopKit.Opt("Stops_LetterPaint");
            StopKit.Text(sg, "RANGER", new Vector3(0f, 2.0f, -0.045f), Quaternion.identity, 0.36f, paintL, null, -1);
            StopKit.Text(sg, "STATION", new Vector3(0f, 1.52f, -0.045f), Quaternion.identity, 0.36f, paintL, null, -1);

            // ---------------- flag pole ----------------
            float fpx = HW + 8.2f, fpz = 6.6f;
            SlabBox("FlagBase", fpx - 0.35f, fpx + 0.35f, fpz - 0.35f, fpz + 0.35f, 0.2f, rconc);
            float fpy = Sy(fpx, fpz);
            StopKit.Cyl(t, "FlagPole", new Vector3(fpx, fpy + 3.75f, fpz), 0.05f, 7.5f, steel, Quaternion.identity, true);
            StopKit.Cyl(t, "FlagBall", new Vector3(fpx, fpy + 7.55f, fpz), 0.08f, 0.12f, StopKit.C("Stops_Brass", new Color(0.6f, 0.45f, 0.2f), 0.6f), Quaternion.identity);
            var flag = new GameObject("Flag").transform;
            flag.SetParent(t, false); flag.localPosition = new Vector3(fpx, fpy + 6.95f, fpz); flag.localRotation = Quaternion.Euler(0f, 205f, 0f);
            Material flagM = StopKit.C("Stops_Flag", new Color(0.18f, 0.25f, 0.14f), 0.15f);
            float[] wave = { 6f, -14f, 12f };
            Transform segParent = flag; Vector3 segStart = Vector3.zero;
            for (int i = 0; i < 3; i++)
            {
                var seg = new GameObject("FlagSeg" + i).transform;
                seg.SetParent(segParent, false); seg.localPosition = segStart; seg.localRotation = Quaternion.Euler(0f, wave[i], i == 0 ? -4f : -3f);
                StopKit.Box(seg, "Cloth", new Vector3(0.27f, -0.45f, 0f), new Vector3(0.54f, 0.9f, 0.015f), flagM, false, default, false);
                segParent = seg; segStart = new Vector3(0.54f, 0f, 0f);
            }

            // ---------------- pickup truck ----------------
            Truck(HW + 8.0f, -6.2f, 4f);

            // ---------------- tool cart by the bay (car pickup prop) ----------------
            float tcx = bx + baySize.x * 0.5f + 1.3f, tcz = 1.4f;
            var cart = Prop("tool_cart", tcx, tcz, 90f, new Vector3(1.27f, 0.96f, 0.75f), StopKit.C("Stops_RedPaint", new Color(0.6f, 0.08f, 0.05f), 0.4f), true);
            float ct = TopY(cart);
            toolVisuals.Add(StopKit.Prop("wrench", t, new Vector3(tcx - 0.1f, ct + 0.02f, tcz - 0.2f), Quaternion.Euler(90f, 15f, 0f), new Vector3(0.07f, 0.03f, 0.25f), steel, false, 1.6f));
            StopKit.Prop("toolbox", t, new Vector3(tcx + 0.05f, ct, tcz + 0.35f), Quaternion.Euler(0f, 80f, 0f), new Vector3(0.4f, 0.35f, 0.29f), red, false);
            var wg = StopKit.MakeLight(t, "WrenchGlint", new Vector3(tcx - 0.5f, ct + 0.5f, tcz - 0.2f), Quaternion.identity, LightType.Point, new Color(1f, 0.85f, 0.6f), 45f, 2.5f, false);
            toolVisuals.Add(wg.gameObject);

            // ---------------- workbench by the porch (on-foot pickup) ----------------
            float wbx = cx0 - 2.4f - 0.5f, wbz = -2.2f;
            float wy = Sy(wbx, wbz);
            StopKit.Box(t, "BenchTop", new Vector3(wbx, wy + 0.88f, wbz), new Vector3(0.7f, 0.06f, 1.6f), planks, true);
            foreach (var lg in new[] { new Vector2(-0.3f, -0.72f), new Vector2(0.3f, -0.72f), new Vector2(-0.3f, 0.72f), new Vector2(0.3f, 0.72f) })
                StopKit.Box(t, "BenchLeg", new Vector3(wbx + lg.x, wy + 0.43f, wbz + lg.y), new Vector3(0.07f, 0.86f, 0.07f), woodp, false);
            StopKit.Box(t, "PegBoard", new Vector3(wbx + 0.33f, wy + 1.45f, wbz), new Vector3(0.04f, 1.1f, 1.6f), planks, false);
            toolVisuals.Add(StopKit.Prop("wrench", t, new Vector3(wbx - 0.05f, wy + 0.92f, wbz - 0.3f), Quaternion.Euler(90f, 70f, 0f), new Vector3(0.07f, 0.03f, 0.25f), steel, false, 1.6f));
            StopKit.Prop("axe", t, new Vector3(wbx + 0.27f, wy + 1.0f, wbz + 0.45f), Quaternion.Euler(0f, -90f, 0f), new Vector3(0.05f, 0.63f, 0.21f), woodp, false);
            StopKit.Prop("jerrycan", t, new Vector3(wbx - 0.1f, wy, wbz + 1.1f), Quaternion.Euler(0f, 20f, 0f), new Vector3(0.35f, 0.45f, 0.17f), red, false);

            // ---------------- yard props ----------------
            for (int row = 0; row < 3; row++)
                for (int i = 0; i < 7 - row; i++)
                {
                    float lx = cx0 + 1.0f + i * 0.2f + row * 0.1f, lz = cz + 0.42f;
                    StopKit.Cyl(t, "Firewood", new Vector3(lx, Sy(lx, lz) + 0.09f + row * 0.165f, lz), 0.09f, 0.5f, bark, Quaternion.Euler(90f, (i * 13 % 7) - 3f, 0f));
                }
            float stx = cx0 - 2.8f, stz = 4.8f;
            StopKit.Cyl(t, "Stump", new Vector3(stx, Sy(stx, stz) + 0.22f, stz), 0.32f, 0.5f, bark, Quaternion.identity, true);
            StopKit.Cyl(t, "StumpTop", new Vector3(stx, Sy(stx, stz) + 0.475f, stz), 0.29f, 0.02f, planks, Quaternion.identity);
            StopKit.Prop("axe", t, new Vector3(stx + 0.05f, Sy(stx, stz) + 0.47f, stz), Quaternion.Euler(8f, 30f, 0f), new Vector3(0.05f, 0.63f, 0.21f), woodp, false);
            Prop("propane", cx1 + 0.4f, -3.4f, 15f, new Vector3(0.34f, 0.55f, 0.34f), StopKit.C("Stops_WhitePaint", new Color(0.8f, 0.8f, 0.78f), 0.4f), true);
            Prop("propane", cx1 + 0.45f, -2.8f, 100f, new Vector3(0.34f, 0.55f, 0.34f), StopKit.C("Stops_WhitePaint", new Color(0.8f, 0.8f, 0.78f), 0.4f), true);
            Prop("generator", cx1 + 0.7f, 1.4f, 90f, new Vector3(0.82f, 0.58f, 0.56f), red, true);
            var cr = Prop("crate_wood2", cx1 - 0.8f, -cz - 0.7f, 5f, new Vector3(1.17f, 0.46f, 0.53f), woodp, true);
            StopKit.Prop("crate_wood", t, new Vector3(cx1 - 0.75f, TopY(cr), -cz - 0.7f), Quaternion.Euler(0f, -8f, 0f), new Vector3(0.83f, 0.35f, 0.41f), woodp, false);
            Prop("barrel", cx1 + 0.6f, cz + 0.3f, 40f, new Vector3(0.5f, 0.88f, 0.5f), rust, true);
            Prop("trash_can", cx0 - 0.4f, -cz - 0.8f, 0f, new Vector3(0.9f, 0.9f, 0.56f), rust, true);

            // ---------------- decals / puddles ----------------
            Material oil = StopKit.Opt("Stops_DecalOil"), puddle = StopKit.Opt("Stops_Puddle");
            DecalAt(oil, HW + 8.0f, -6.0f, 30f, 1.8f); DecalAt(oil, bx, 0.8f, 100f, 1.3f);
            PuddleAt(puddle, bx + 1.4f, 3.2f, 1.6f, 1.1f, 30f); PuddleAt(puddle, HW + 6.4f, -2.4f, 1.9f, 1.2f, 120f);
            PuddleAt(puddle, HW + 2.2f, -8.4f, 2.1f, 1.3f, 70f); PuddleAt(puddle, cx0 - 3.6f, 1.2f, 1.2f, 0.9f, 10f);

            checkpointLocal = new Vector3(HW + 6.8f, 0f, -1.8f);
            return new Vector3(wbx - 0.7f, wy + 1.0f, wbz);
        }

        void Window(Vector3 c, Vector3 frameSize, int axis, Material pane, Material frame, string flicker, Material paneOff)
        {
            StopKit.Box(transform, "WinFrame", c, frameSize, frame, false);
            Vector3 ps = frameSize;
            if (axis == 0) { ps.x += 0.02f; ps.y -= 0.2f; ps.z -= 0.2f; }
            else { ps.z += 0.02f; ps.y -= 0.2f; ps.x -= 0.2f; }
            var p = StopKit.Box(transform, "WinPane", c, ps, pane, false, default, false);
            Vector3 mull = axis == 0 ? new Vector3(ps.x + 0.01f, ps.y, 0.05f) : new Vector3(0.05f, ps.y, ps.z + 0.01f);
            StopKit.Box(transform, "WinMullion", c, mull, frame, false, default, false);
            if (flicker != null) AddFlicker(p, null, new[] { p.GetComponent<Renderer>() }, pane, paneOff, 0.4f, true, 0f);
        }

        void Truck(float x, float z, float yaw)
        {
            Material paint = StopKit.M("Stops_TruckPaint", "RustyMetal"), dsteel = StopKit.C("Stops_DarkSteel", new Color(0.1f, 0.1f, 0.11f), 0.45f);
            Material glass = StopKit.C("Stops_Glass", new Color(0.02f, 0.025f, 0.03f), 0.92f), steel = StopKit.C("Stops_Steel", new Color(0.5f, 0.5f, 0.5f), 0.6f);
            Material rubber = StopKit.C("Stops_Rubber", new Color(0.02f, 0.02f, 0.02f), 0.35f), red = StopKit.E("Stops_Reflector", new Color(1f, 0.05f, 0.03f), 3f);
            var tr = new GameObject("RangerTruck").transform;
            tr.SetParent(transform, false);
            tr.localPosition = new Vector3(x, Sy(x, z), z);
            tr.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var col = tr.gameObject.AddComponent<BoxCollider>(); col.center = new Vector3(0f, 1.0f, 0f); col.size = new Vector3(1.95f, 1.6f, 5.3f);
            StopKit.Box(tr, "Frame", new Vector3(0f, 0.5f, 0f), new Vector3(1.4f, 0.22f, 4.8f), dsteel, false);
            StopKit.Box(tr, "LowerBody", new Vector3(0f, 0.8f, 0f), new Vector3(1.9f, 0.55f, 5.1f), paint, false);
            StopKit.Box(tr, "Hood", new Vector3(0f, 1.15f, 1.75f), new Vector3(1.84f, 0.18f, 1.55f), paint, false, Quaternion.Euler(3f, 0f, 0f));
            StopKit.Box(tr, "Grille", new Vector3(0f, 0.95f, 2.56f), new Vector3(1.5f, 0.42f, 0.05f), dsteel, false);
            StopKit.Box(tr, "BumperF", new Vector3(0f, 0.6f, 2.6f), new Vector3(1.95f, 0.2f, 0.14f), steel, false);
            StopKit.Box(tr, "BumperR", new Vector3(0f, 0.6f, -2.6f), new Vector3(1.95f, 0.2f, 0.14f), steel, false);
            StopKit.Box(tr, "HeadL", new Vector3(-0.72f, 1.0f, 2.565f), new Vector3(0.28f, 0.16f, 0.04f), glass, false, default, false);
            StopKit.Box(tr, "HeadR", new Vector3(0.72f, 1.0f, 2.565f), new Vector3(0.28f, 0.16f, 0.04f), glass, false, default, false);
            StopKit.Box(tr, "TailL", new Vector3(-0.82f, 1.0f, -2.56f), new Vector3(0.16f, 0.24f, 0.04f), red, false, default, false);
            StopKit.Box(tr, "TailR", new Vector3(0.82f, 1.0f, -2.56f), new Vector3(0.16f, 0.24f, 0.04f), red, false, default, false);
            // cab with glass band
            StopKit.Box(tr, "Cab", new Vector3(0f, 1.5f, 0.25f), new Vector3(1.8f, 0.85f, 1.55f), paint, false);
            StopKit.Box(tr, "CabRoof", new Vector3(0f, 1.95f, 0.22f), new Vector3(1.76f, 0.06f, 1.45f), paint, false);
            StopKit.Box(tr, "SideGlass", new Vector3(0f, 1.62f, 0.2f), new Vector3(1.805f, 0.46f, 1.15f), glass, false, default, false);
            StopKit.Box(tr, "Windshield", new Vector3(0f, 1.62f, 0.25f), new Vector3(1.6f, 0.46f, 1.56f), glass, false, default, false);
            StopKit.Box(tr, "LightBar", new Vector3(0f, 2.02f, 0.3f), new Vector3(1.2f, 0.09f, 0.22f), dsteel, false, default, false);
            // bed
            StopKit.Box(tr, "BedFloor", new Vector3(0f, 1.08f, -1.5f), new Vector3(1.8f, 0.06f, 2.1f), dsteel, false);
            StopKit.Box(tr, "BedL", new Vector3(-0.89f, 1.3f, -1.5f), new Vector3(0.08f, 0.42f, 2.1f), paint, false);
            StopKit.Box(tr, "BedR", new Vector3(0.89f, 1.3f, -1.5f), new Vector3(0.08f, 0.42f, 2.1f), paint, false);
            StopKit.Box(tr, "Tailgate", new Vector3(0f, 1.3f, -2.52f), new Vector3(1.86f, 0.42f, 0.08f), paint, false);
            StopKit.Box(tr, "BedFront", new Vector3(0f, 1.3f, -0.48f), new Vector3(1.8f, 0.42f, 0.08f), paint, false);
            StopKit.Prop("jerrycan", tr, new Vector3(-0.5f, 1.11f, -1.9f), Quaternion.Euler(0f, 90f, 0f), new Vector3(0.35f, 0.45f, 0.17f), dsteel, false);
            StopKit.Prop("crate_wood", tr, new Vector3(0.3f, 1.11f, -1.3f), Quaternion.Euler(0f, 84f, 0f), new Vector3(0.83f, 0.35f, 0.41f), dsteel, false);
            // wheels (old tyres, axle along x) + hubs
            foreach (var w in new[] { new Vector2(-0.86f, 1.6f), new Vector2(0.86f, 1.6f), new Vector2(-0.86f, -1.6f), new Vector2(0.86f, -1.6f) })
            {
                var tyre = StopKit.Prop("tyre", tr, new Vector3(w.x, 0f, w.y), Quaternion.Euler(0f, 90f, 0f), new Vector3(0.75f, 0.75f, 0.24f), rubber, false, 1.27f);
                if (StopKit.Prefab("tyre") == null)
                {
                    UnityEngine.Object.Destroy(tyre);
                    StopKit.Cyl(tr, "Wheel", new Vector3(w.x, 0.38f, w.y), 0.38f, 0.24f, rubber, Quaternion.Euler(0f, 0f, 90f));
                }
                StopKit.Cyl(tr, "Hub", new Vector3(w.x + Mathf.Sign(w.x) * 0.03f, 0.38f, w.y), 0.17f, 0.2f, steel, Quaternion.Euler(0f, 0f, 90f));
            }
        }
    }

    /// Fluorescent / bulb / sign flicker: random outages, stutter bursts (dying tube), fast buzz; swaps emissive materials.
    public class StopsFlicker : MonoBehaviour
    {
        public Light[] lights = new Light[0];
        public Renderer[] bulbs = new Renderer[0];
        public Material onMat, offMat;
        public float dropoutPerSec = 0.2f;
        public Vector2 outage = new Vector2(0.05f, 0.6f);
        public float buzz = 0.1f;
        public bool stutter;
        float[] baseI; float seed, offUntil, burstUntil; bool shownOn = true;
        List<int>[] slots;

        void Start()
        {
            baseI = new float[lights.Length];
            for (int i = 0; i < lights.Length; i++) baseI[i] = lights[i] ? lights[i].intensity : 0f;
            seed = UnityEngine.Random.value * 100f;
            slots = new List<int>[bulbs.Length];
            for (int i = 0; i < bulbs.Length; i++)
            {
                slots[i] = new List<int>();
                if (!bulbs[i] || onMat == null) continue;
                var ms = bulbs[i].sharedMaterials;
                for (int k = 0; k < ms.Length; k++) if (ms[k] == onMat) slots[i].Add(k);
            }
        }

        void Update()
        {
            float t = Time.time;
            if (t > offUntil && UnityEngine.Random.value < dropoutPerSec * Time.deltaTime)
            {
                offUntil = t + UnityEngine.Random.Range(outage.x, outage.y);
                if (stutter) burstUntil = offUntil + UnityEngine.Random.Range(0.3f, 1.4f);
            }
            bool on = t > offUntil;
            if (on && stutter && t < burstUntil) on = Mathf.PerlinNoise(seed, t * 22f) > 0.42f;
            float n = Mathf.PerlinNoise(seed + 3.3f, t * 13f);
            float k = on ? 1f - buzz * n : 0.03f;
            for (int i = 0; i < lights.Length; i++) if (lights[i]) lights[i].intensity = baseI[i] * k;
            if (on != shownOn && onMat != null && offMat != null)
            {
                shownOn = on;
                for (int i = 0; i < bulbs.Length; i++)
                {
                    if (!bulbs[i] || slots[i].Count == 0) continue;
                    var ms = bulbs[i].sharedMaterials;
                    foreach (int s in slots[i]) ms[s] = on ? onMat : offMat;
                    bulbs[i].sharedMaterials = ms;
                }
            }
        }
    }

    /// Runtime helpers for the stops: material/prefab loading with fallbacks, meter-UV boxes, glyph text, decals.
    public static class StopKit
    {
        public const string FontChars = "ACDEFGILMNORSTUV0123456789.$-";   // must match StopsSetup (atlas 8x4 cells of 32x48)
        const int FontCols = 8, FontRows = 4;

        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
        static readonly Dictionary<Vector3, Mesh> boxMeshes = new Dictionary<Vector3, Mesh>();
        static readonly Dictionary<int, Mesh> glyphMeshes = new Dictionary<int, Mesh>();
        static Mesh cylMesh, puddleMesh;

        public static Material Opt(string name)
        {
            if (mats.TryGetValue(name, out var m)) return m;
            m = Resources.Load<Material>("Stops/Materials/" + name);
            mats[name] = m;
            return m;
        }
        public static Material M(string name, string matsFallback) { var m = Opt(name); return m != null ? m : Mats.Get(matsFallback); }
        public static Material C(string name, Color fb, float smooth = 0.3f) { var m = Opt(name); return m != null ? m : Mats.Lit(fb, smooth); }
        public static Material E(string name, Color fb, float intensity) { var m = Opt(name); return m != null ? m : Mats.Emissive(fb, intensity); }

        public static GameObject Prefab(string id)
        {
            if (prefabs.TryGetValue(id, out var p)) return p;
            p = Resources.Load<GameObject>("Stops/" + id);
            prefabs[id] = p;
            return p;
        }

        /// Prefab `id` (pivot bottom-center, front +Z) at local pos/rot; missing prefab -> box of fbSize sitting on pos.
        public static GameObject Prop(string id, Transform parent, Vector3 pos, Quaternion rot, Vector3 fbSize, Material fbMat, bool fbCollider, float scale = 1f)
        {
            var pf = Prefab(id);
            if (pf != null)
            {
                var g = UnityEngine.Object.Instantiate(pf, parent, false);
                g.name = id;
                g.transform.localPosition = pos;
                g.transform.localRotation = rot;
                g.transform.localScale = Vector3.one * scale;
                return g;
            }
            var fb = new GameObject(id + "_fb");
            fb.transform.SetParent(parent, false);
            fb.transform.localPosition = pos; fb.transform.localRotation = rot; fb.transform.localScale = Vector3.one * scale;
            Box(fb.transform, "box", new Vector3(0f, fbSize.y * 0.5f, 0f), fbSize, fbMat, fbCollider);
            return fb;
        }

        public static float TopWorldY(GameObject g)
        {
            var rs = g.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return g.transform.position.y;
            float y = float.NegativeInfinity;
            foreach (var r in rs) y = Mathf.Max(y, r.bounds.max.y);
            return y;
        }

        public static Renderer[] GlassRenderers(GameObject g)
        {
            var list = new List<Renderer>();
            if (g == null) return list.ToArray();
            foreach (var r in g.GetComponentsInChildren<Renderer>())
                foreach (var m in r.sharedMaterials)
                    if (m != null && (m.name.Contains("LampGlass") || m.name.Contains("BulbWarm"))) { list.Add(r); break; }
            return list.ToArray();
        }

        // ---------------- meshes ----------------
        class FlatMesh
        {
            public readonly List<Vector3> v = new List<Vector3>();
            readonly List<Vector3> n = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<int> tri = new List<int>();

            static Vector2 Proj(Vector3 p, Vector3 nn)
            {
                float ax = Mathf.Abs(nn.x), ay = Mathf.Abs(nn.y), az = Mathf.Abs(nn.z);
                if (ax >= ay && ax >= az) return new Vector2(p.z, p.y);
                if (ay >= az) return new Vector2(p.x, p.z);
                return new Vector2(p.x, p.y);
            }

            public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 nn)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), nn) < 0f) { var tmp = b; b = c; c = tmp; }
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                n.Add(nn); n.Add(nn); n.Add(nn);
                uv.Add(Proj(a, nn)); uv.Add(Proj(b, nn)); uv.Add(Proj(c, nn));
                tri.Add(i); tri.Add(i + 1); tri.Add(i + 2);
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 nn) { Tri(a, b, c, nn); Tri(a, c, d, nn); }

            public Mesh Build(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
                m.RecalculateBounds(); m.RecalculateTangents();
                return m;
            }
        }

        public static Mesh BoxMesh(Vector3 s)
        {
            if (boxMeshes.TryGetValue(s, out var m) && m) return m;
            var h = s * 0.5f;
            var f = new FlatMesh();
            f.Quad(new Vector3(h.x, -h.y, -h.z), new Vector3(h.x, h.y, -h.z), new Vector3(h.x, h.y, h.z), new Vector3(h.x, -h.y, h.z), Vector3.right);
            f.Quad(new Vector3(-h.x, -h.y, -h.z), new Vector3(-h.x, h.y, -h.z), new Vector3(-h.x, h.y, h.z), new Vector3(-h.x, -h.y, h.z), Vector3.left);
            f.Quad(new Vector3(-h.x, h.y, -h.z), new Vector3(h.x, h.y, -h.z), new Vector3(h.x, h.y, h.z), new Vector3(-h.x, h.y, h.z), Vector3.up);
            f.Quad(new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, -h.y, -h.z), new Vector3(h.x, -h.y, h.z), new Vector3(-h.x, -h.y, h.z), Vector3.down);
            f.Quad(new Vector3(-h.x, -h.y, h.z), new Vector3(h.x, -h.y, h.z), new Vector3(h.x, h.y, h.z), new Vector3(-h.x, h.y, h.z), Vector3.forward);
            f.Quad(new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, -h.y, -h.z), new Vector3(h.x, h.y, -h.z), new Vector3(-h.x, h.y, -h.z), Vector3.back);
            m = f.Build("StopBox");
            boxMeshes[s] = m;
            return m;
        }

        static GameObject MeshObj(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, Quaternion rot, Vector3 scale, bool shadows)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos; g.transform.localRotation = rot; g.transform.localScale = scale;
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = g.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return g;
        }

        /// Box with meter-scaled UVs (textures tile at real size). Pivot = center.
        public static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Material mat, bool collider, Quaternion rot = default, bool shadows = true)
        {
            if (rot.x == 0f && rot.y == 0f && rot.z == 0f && rot.w == 0f) rot = Quaternion.identity;
            var g = MeshObj(parent, name, BoxMesh(size), mat, pos, rot, Vector3.one, shadows);
            if (collider) g.AddComponent<BoxCollider>().size = size;
            return g;
        }

        public static GameObject Cyl(Transform parent, string name, Vector3 pos, float r, float h, Material mat, Quaternion rot, bool collider = false)
        {
            if (cylMesh == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tmp.SetActive(false);
                cylMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                UnityEngine.Object.Destroy(tmp);
            }
            var g = MeshObj(parent, name, cylMesh, mat, pos, rot, new Vector3(2f * r, h * 0.5f, 2f * r), true);
            if (collider) g.AddComponent<CapsuleCollider>();
            return g;
        }

        public static GameObject Seg(Transform parent, Vector3 a, Vector3 b, float r, Material mat)
        {
            Vector3 d = b - a;
            return Cyl(parent, "Seg", (a + b) * 0.5f, r, d.magnitude + r, mat, Quaternion.FromToRotation(Vector3.up, d));
        }

        /// Triangular gable wall in the x/y plane at z, facing normal (0,0,nz).
        public static GameObject Gable(Transform parent, string name, float x0, float x1, float yEave, float yRidge, float z, float nz, Material mat)
        {
            var f = new FlatMesh();
            f.Tri(new Vector3(x0, yEave, 0f), new Vector3(x1, yEave, 0f), new Vector3((x0 + x1) * 0.5f, yRidge, 0f), new Vector3(0f, 0f, nz));
            var g = MeshObj(parent, name, f.Build("Gable"), mat, new Vector3(0f, 0f, z), Quaternion.identity, Vector3.one, true);
            return g;
        }

        public static GameObject Fuse(Transform parent, Vector3 pos, Quaternion rot)
        {
            var root = new GameObject("HVFuse").transform;
            root.SetParent(parent, false); root.localPosition = pos; root.localRotation = rot;
            Material cer = C("Stops_Ceramic", new Color(0.78f, 0.74f, 0.66f), 0.7f), st = C("Stops_Steel", new Color(0.5f, 0.5f, 0.5f), 0.6f);
            Material glow = E("Stops_FuseGlow", new Color(1f, 0.5f, 0.05f), 7f);
            Quaternion along = Quaternion.Euler(0f, 0f, 90f);
            Cyl(root, "Body", Vector3.zero, 0.045f, 0.26f, cer, along);
            Cyl(root, "CapA", new Vector3(0.14f, 0f, 0f), 0.056f, 0.05f, st, along);
            Cyl(root, "CapB", new Vector3(-0.14f, 0f, 0f), 0.056f, 0.05f, st, along);
            Cyl(root, "TagA", new Vector3(0.175f, 0f, 0f), 0.02f, 0.04f, st, along);
            Cyl(root, "TagB", new Vector3(-0.175f, 0f, 0f), 0.02f, 0.04f, st, along);
            foreach (float x in new[] { -0.07f, 0.07f }) Cyl(root, "Rib", new Vector3(x, 0f, 0f), 0.05f, 0.015f, cer, along);
            Cyl(root, "Band", Vector3.zero, 0.047f, 0.03f, glow, along);
            return root.gameObject;
        }

        // ---------------- glyph text ----------------
        static Mesh GlyphMesh(int gi)
        {
            if (glyphMeshes.TryGetValue(gi, out var m) && m) return m;
            int col = gi % FontCols, row = gi / FontCols;
            float u0 = col / (float)FontCols, u1 = (col + 1) / (float)FontCols;
            float v1 = 1f - row / (float)FontRows, v0 = 1f - (row + 1) / (float)FontRows;
            float w = 32f / 48f * 0.5f;
            m = new Mesh { name = "Glyph" + gi };
            m.vertices = new[] { new Vector3(-w, -0.5f, 0f), new Vector3(w, -0.5f, 0f), new Vector3(-w, 0.5f, 0f), new Vector3(w, 0.5f, 0f) };
            m.uv = new[] { new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u0, v1), new Vector2(u1, v1) };
            m.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            m.triangles = new[] { 0, 2, 3, 0, 3, 1 };
            m.RecalculateBounds(); m.RecalculateTangents();
            glyphMeshes[gi] = m;
            return m;
        }

        /// Text made of glyph quads (front = local -Z, reads along local +X), centered at pos. Returns one renderer per
        /// character (null for spaces / unknown). Skipped entirely when the letter material is missing.
        public static List<Renderer> Text(Transform parent, string s, Vector3 pos, Quaternion rot, float h, Material mat, Material dead, int deadIndex)
        {
            var list = new List<Renderer>();
            if (mat == null) return list;
            var root = new GameObject("Text_" + s).transform;
            root.SetParent(parent, false); root.localPosition = pos; root.localRotation = rot; root.localScale = Vector3.one * h;
            float adv = 32f / 48f * 1.05f, x0 = -adv * s.Length * 0.5f;
            for (int i = 0; i < s.Length; i++)
            {
                int gi = FontChars.IndexOf(char.ToUpperInvariant(s[i]));
                if (gi < 0) { list.Add(null); continue; }
                var g = MeshObj(root, s[i].ToString(), GlyphMesh(gi), i == deadIndex && dead != null ? dead : mat,
                                new Vector3(x0 + adv * (i + 0.5f), 0f, 0f), Quaternion.identity, Vector3.one, false);
                list.Add(g.GetComponent<Renderer>());
            }
            return list;
        }

        // ---------------- lights, decals, puddles ----------------
        public static Light MakeLight(Transform parent, string name, Vector3 pos, Quaternion rot, LightType type, Color color, float lumen, float range, bool shadows, float spotAngle = 120f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localRotation = rot;
            var l = go.AddComponent<Light>();
            l.type = type;
            if (!go.TryGetComponent<HDAdditionalLightData>(out _)) go.AddComponent<HDAdditionalLightData>();
            l.lightUnit = LightUnit.Lumen;
            l.intensity = lumen;
            l.color = color;
            l.range = range;
            if (type == LightType.Spot) { l.spotAngle = spotAngle; l.innerSpotAngle = spotAngle * 0.45f; }
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            return l;
        }

        public static void Decal(Transform parent, Material m, Vector3 pos, float yaw, float w, float l)
        {
            if (m == null) return;
            var go = new GameObject("Decal");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(90f, yaw, 0f);
            var d = go.AddComponent<DecalProjector>();
            d.material = m;
            d.size = new Vector3(w, l, 0.5f);
            d.pivot = Vector3.zero;
            d.drawDistance = 70f;
            d.fadeFactor = 1f;
        }

        public static void Puddle(Transform parent, Material m, Vector3 pos, float yaw, float sx, float sz)
        {
            if (m == null) return;
            if (puddleMesh == null)
            {
                var f = new FlatMesh();
                f.Quad(new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f), Vector3.up);
                puddleMesh = f.Build("Puddle");
                var uv = new Vector2[puddleMesh.vertexCount];
                var vs = puddleMesh.vertices;
                for (int i = 0; i < vs.Length; i++) uv[i] = new Vector2(vs[i].x + 0.5f, vs[i].z + 0.5f);
                puddleMesh.uv = uv;
                puddleMesh.RecalculateTangents();
            }
            MeshObj(parent, "Puddle", puddleMesh, m, pos, Quaternion.Euler(0f, yaw, 0f), new Vector3(sx, 1f, sz), false);
        }
    }
}
