// OWNER: World agent. Tool stops: parking bay on the right shoulder, boom barrier across the road, pickup interactables.
using UnityEngine;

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

        static float HW => WorldLayout.RoadHalfWidth;

        public static ToolStop Build(int index, float s, ToolId tool, RoadPath road)
        {
            Vector3 c = road.GetPoint(s);
            Quaternion rot = road.GetRotation(s);
            var go = new GameObject(index == 0 ? "Stop1_GasStation" : "Stop2_RangerStation");
            go.transform.SetParent(WorldBuilder.Root, false);
            go.transform.SetPositionAndRotation(c, rot);
            var st = go.AddComponent<ToolStop>();
            st.index = index; st.tool = tool; st.roadS = s;
            st.BuildGeometry();
            Stops[index] = st;
            return st;
        }

        Vector3 L(float x, float y, float z) => transform.TransformPoint(new Vector3(x, y, z));

        void BuildGeometry()
        {
            var t = transform;
            float bx = HW + 3.2f;
            bayCenter = L(bx, 0.02f, 0f);
            bayRot = transform.rotation;
            GameManager.StopPositions[index] = bayCenter;

            // ---- bay slab + painted lines ----
            Material slab = index == 0 ? Mats.Get("Concrete") : Mats.Get("Gravel");
            WorldBuilder.Box(t, "BaySlab", new Vector3(bx, -0.13f, 0f), new Vector3(baySize.x + 0.6f, 0.3f, baySize.y + 2f), slab, true);
            Material paint = Mats.Lit(new Color(0.85f, 0.85f, 0.8f), 0.3f);
            WorldBuilder.Box(t, "BayLineIn", new Vector3(bx - baySize.x * 0.5f, 0.03f, 0f), new Vector3(0.15f, 0.02f, baySize.y), paint, false);
            WorldBuilder.Box(t, "BayLineOut", new Vector3(bx + baySize.x * 0.5f, 0.03f, 0f), new Vector3(0.15f, 0.02f, baySize.y), paint, false);
            WorldBuilder.Box(t, "BayLineBack", new Vector3(bx, 0.03f, -baySize.y * 0.5f), new Vector3(baySize.x, 0.02f, 0.15f), paint, false);
            WorldBuilder.Box(t, "BayLineFront", new Vector3(bx, 0.03f, baySize.y * 0.5f), new Vector3(baySize.x, 0.02f, 0.15f), paint, false);
            WorldBuilder.Box(t, "BayP", new Vector3(bx, 0.03f, 0f), new Vector3(1.2f, 0.02f, 1.6f), Mats.Lit(new Color(0.75f, 0.55f, 0.08f), 0.3f), false);

            // ---- boom barrier just past the bay ----
            float bz = baySize.y * 0.5f + 3f;
            Material red = Mats.Lit(new Color(0.75f, 0.08f, 0.06f), 0.4f), white = Mats.Lit(new Color(0.85f, 0.85f, 0.82f), 0.4f);
            WorldBuilder.Box(t, "BarrierPost", new Vector3(HW + 1.0f, 0.6f, bz), new Vector3(0.35f, 1.2f, 0.35f), Mats.Get("RustyMetal"), true);
            barrierPivot = new GameObject("BarrierPivot").transform;
            barrierPivot.SetParent(t, false);
            barrierPivot.localPosition = new Vector3(HW + 1.0f, 1.05f, bz);
            barrierPivot.localRotation = Quaternion.identity;
            float armLen = 2f * HW + 1.4f;
            int stripes = 6;
            for (int i = 0; i < stripes; i++)
            {
                float seg = armLen / stripes;
                WorldBuilder.Box(barrierPivot, "Arm" + i, new Vector3(-seg * (i + 0.5f), 0f, 0f), new Vector3(seg, 0.14f, 0.14f), i % 2 == 0 ? red : white, false);
            }
            // tall invisible blocker on the arm so the car can't slip under it
            var blocker = new GameObject("BarrierBlocker");
            blocker.transform.SetParent(barrierPivot, false);
            blocker.transform.localPosition = new Vector3(-armLen * 0.5f, -0.4f, 0f);
            var bc = blocker.AddComponent<BoxCollider>(); bc.size = new Vector3(armLen, 1.0f, 0.4f);
            closedRot = barrierPivot.localRotation;
            openRot = closedRot * Quaternion.Euler(0f, 0f, -84f);
            WorldBuilder.Box(t, "BarrierRest", new Vector3(-HW - 0.6f, 0.5f, bz), new Vector3(0.25f, 1.0f, 0.25f), Mats.Get("RustyMetal"), true);
            // jersey barriers so you can't drive around it
            Material conc = Mats.Get("Concrete");
            WorldBuilder.Box(t, "JerseyL", new Vector3(-HW - 1.2f - 6f, 0.45f, bz), new Vector3(12f, 0.9f, 0.7f), conc, true);
            WorldBuilder.Box(t, "JerseyR", new Vector3(HW + 1.5f + 8f, 0.45f, bz), new Vector3(16f, 0.9f, 0.7f), conc, true);

            // ---- buildings ----
            Vector3 footLocal;
            if (index == 0) footLocal = BuildGasStation(t, bx);
            else footLocal = BuildRangerHut(t, bx);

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
            if (GameManager.I == null) return;
            GameManager.I.GiveTool(tool);
            OpenBarrier();
            // on-foot checkpoint next to the stop, facing the lab
            Vector3 cp = L(HW + 7f, 0f, -2f);
            cp.y = WorldBuilder.GroundHeight(cp.x, cp.z) + 0.3f;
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

        // ---------------- buildings ----------------
        Vector3 BuildGasStation(Transform t, float bx)
        {
            Material metal = Mats.Get("RustyMetal"), conc = Mats.Get("Concrete");
            // canopy over the bay, pillars on the outer side only
            float px = bx + baySize.x * 0.5f + 1.0f;
            WorldBuilder.Box(t, "CanopyPillarA", new Vector3(px, 2.25f, -4.5f), new Vector3(0.4f, 4.5f, 0.4f), metal, true);
            WorldBuilder.Box(t, "CanopyPillarB", new Vector3(px, 2.25f, 4.5f), new Vector3(0.4f, 4.5f, 0.4f), metal, true);
            WorldBuilder.Box(t, "CanopyRoof", new Vector3(bx + 0.6f, 4.6f, 0f), new Vector3(8f, 0.35f, 12f), Mats.Lit(new Color(0.55f, 0.52f, 0.48f), 0.2f), true);
            WorldBuilder.Box(t, "CanopyStripe", new Vector3(bx + 0.6f, 4.6f, 0f), new Vector3(8.05f, 0.12f, 12.05f), Mats.Lit(new Color(0.5f, 0.06f, 0.05f), 0.3f), false);
            // pumps between the pillars
            WorldBuilder.Box(t, "PumpIsland", new Vector3(px, 0.1f, 0f), new Vector3(1.2f, 0.2f, 7f), conc, true);
            WorldBuilder.Box(t, "PumpA", new Vector3(px, 0.95f, -1.8f), new Vector3(0.7f, 1.6f, 0.9f), metal, true);
            WorldBuilder.Box(t, "PumpB", new Vector3(px, 0.95f, 1.8f), new Vector3(0.7f, 1.6f, 0.9f), metal, true);
            // shop
            float sx = HW + 14f;
            WorldBuilder.Box(t, "Shop", new Vector3(sx, 1.75f, 0f), new Vector3(7f, 3.5f, 9f), conc, true);
            WorldBuilder.Box(t, "ShopRoof", new Vector3(sx, 3.6f, 0f), new Vector3(7.6f, 0.25f, 9.6f), metal, false);
            WorldBuilder.Box(t, "ShopWindow", new Vector3(sx - 3.52f, 1.6f, 2f), new Vector3(0.05f, 1.4f, 3f), Mats.Get("Glass"), false);
            WorldBuilder.Box(t, "ShopDoor", new Vector3(sx - 3.52f, 1.05f, -2f), new Vector3(0.06f, 2.1f, 1.1f), Mats.Get("Wood"), false);
            // fuse box on the shop wall (on-foot pickup)
            WorldBuilder.Box(t, "FuseBox", new Vector3(sx - 3.6f, 1.3f, -3.6f), new Vector3(0.2f, 0.6f, 0.45f), Mats.Lit(new Color(0.35f, 0.4f, 0.3f), 0.4f), false);
            WorldBuilder.Box(t, "FuseLed", new Vector3(sx - 3.72f, 1.5f, -3.6f), new Vector3(0.03f, 0.05f, 0.05f), Mats.Emissive(new Color(1f, 0.6f, 0.1f), 8f), false);
            // tall sign
            WorldBuilder.Box(t, "SignPole", new Vector3(HW + 2.5f, 3.5f, -9f), new Vector3(0.25f, 7f, 0.25f), metal, true);
            WorldBuilder.Box(t, "SignBoard", new Vector3(HW + 2.5f, 7.2f, -9f), new Vector3(0.3f, 1.6f, 2.6f), Mats.Lit(new Color(0.6f, 0.5f, 0.15f), 0.3f), false);
            // flickering fluorescent under the canopy
            var tube = WorldBuilder.Box(t, "CanopyTube", new Vector3(bx, 4.38f, 0f), new Vector3(0.12f, 0.06f, 2.4f), Mats.Emissive(new Color(0.8f, 1f, 0.9f), 6f), false);
            var l = WorldBuilder.MakeLight("CanopyLight", t, new Vector3(bx, 4.1f, 0f), LightType.Point, new Color(0.8f, 1f, 0.9f), 1600f, 16f, true);
            l.gameObject.AddComponent<LightFlicker>().bulb = tube.GetComponent<Renderer>();
            return new Vector3(sx - 4.2f, 1.0f, -3.6f);
        }

        Vector3 BuildRangerHut(Transform t, float bx)
        {
            Material wood = Mats.Get("Wood"), metal = Mats.Get("RustyMetal");
            float hx = HW + 13f;
            WorldBuilder.Box(t, "Hut", new Vector3(hx, 1.5f, 0f), new Vector3(5f, 3f, 6f), wood, true);
            WorldBuilder.Box(t, "HutRoofA", new Vector3(hx - 1.3f, 3.45f, 0f), new Vector3(3.2f, 0.15f, 6.8f), Mats.Lit(new Color(0.12f, 0.14f, 0.1f), 0.2f), false).transform.localRotation = Quaternion.Euler(0, 0, 28f);
            WorldBuilder.Box(t, "HutRoofB", new Vector3(hx + 1.3f, 3.45f, 0f), new Vector3(3.2f, 0.15f, 6.8f), Mats.Lit(new Color(0.12f, 0.14f, 0.1f), 0.2f), false).transform.localRotation = Quaternion.Euler(0, 0, -28f);
            WorldBuilder.Box(t, "HutPorch", new Vector3(hx - 3.2f, 0.12f, 0f), new Vector3(1.6f, 0.25f, 4f), wood, true);
            WorldBuilder.Box(t, "HutDoor", new Vector3(hx - 2.52f, 1.05f, 0.8f), new Vector3(0.06f, 2.1f, 1f), Mats.Lit(new Color(0.15f, 0.1f, 0.07f), 0.2f), false);
            WorldBuilder.Box(t, "HutWindow", new Vector3(hx - 2.52f, 1.6f, -1.6f), new Vector3(0.05f, 0.9f, 1.2f), Mats.Emissive(new Color(1f, 0.7f, 0.35f), 1.5f), false);
            // tool rack with the wrench (on-foot pickup)
            WorldBuilder.Box(t, "ToolRack", new Vector3(hx - 3.6f, 1.0f, -1.6f), new Vector3(0.5f, 1.0f, 1.2f), metal, false);
            // signboard on posts by the road
            WorldBuilder.Box(t, "SignPostA", new Vector3(HW + 2.2f, 1.0f, -8f), new Vector3(0.15f, 2f, 0.15f), wood, true);
            WorldBuilder.Box(t, "SignPostB", new Vector3(HW + 2.2f, 1.0f, -10f), new Vector3(0.15f, 2f, 0.15f), wood, true);
            WorldBuilder.Box(t, "SignBoard", new Vector3(HW + 2.2f, 1.8f, -9f), new Vector3(0.1f, 1.0f, 2.4f), Mats.Lit(new Color(0.18f, 0.25f, 0.12f), 0.3f), false);
            // porch lamp
            WorldBuilder.Box(t, "PorchBulb", new Vector3(hx - 2.7f, 2.6f, 0f), new Vector3(0.15f, 0.15f, 0.15f), Mats.Emissive(new Color(1f, 0.75f, 0.45f), 6f), false);
            WorldBuilder.MakeLight("PorchLight", t, new Vector3(hx - 3.2f, 2.5f, 0f), LightType.Point, new Color(1f, 0.72f, 0.45f), 700f, 14f, true);
            return new Vector3(hx - 4.0f, 1.0f, -1.6f);
        }
    }
}
