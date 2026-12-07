// OWNER: Lab agent
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DarkRoad
{
    /// Containment Room finale: breaker (FUSE) -> valve (WRENCH, squeaks) -> lure beacon -> lever when ghost is in the chamber.
    public class LabTask : MonoBehaviour
    {
        public float chamberRadius = 1.9f;
        public float beaconDuration = 15f;
        public float beaconInterval = 1.5f;

        public bool PowerOn { get; private set; }
        public bool ValveOpen { get; private set; }
        public bool BeaconActive { get; private set; }
        public bool Contained { get; private set; }

        LabMaze lab;
        Vector3 C;               // chamber center (floor)
        Interactable breaker, valve, beacon, lever;
        Transform valveWheel, leverArm;
        Renderer beaconButton;
        Light strobe;
        readonly List<Transform> fieldWalls = new List<Transform>();
        float squeakTimer;
        string stepText = "";

        const float NorthZ = 21.4f;

        public void Setup(LabMaze maze)
        {
            lab = maze;
            C = maze.ChamberCenter;
            BuildChamber();
            BuildStations();
            UpdateStep();
        }

        GameObject Box(string name, Vector3 pos, Vector3 size, Material m, bool collider = true)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name;
            g.transform.SetParent(transform, false);
            g.transform.position = pos;
            g.transform.localScale = size;
            if (m) g.GetComponent<Renderer>().sharedMaterial = m;
            if (!collider) Destroy(g.GetComponent<Collider>());
            return g;
        }

        static Material GlassMat()
        {
            var m = Resources.Load<Material>("Lab/Materials/Lab_ChamberGlass");
            return m != null ? m : Mats.Get("Glass");
        }

        GameObject MeshObj(string name, LabKit.MeshBuild mb, Material[] mats, bool shadows = false)
        {
            return LabKit.MeshObject(name, transform, mb.ToMesh(name), mats, shadows);
        }

        void BuildChamber()
        {
            var glass = GlassMat();
            var steel = LabKit.Mat("Lab_Steel", new Color(0.42f, 0.44f, 0.46f), 0.55f);
            var dark = LabKit.Mat("Lab_DarkSteel", new Color(0.12f, 0.13f, 0.14f), 0.45f);
            var glow = LabKit.Emis("Lab_ChamberGlow", new Color(0.2f, 0.5f, 1f), 3f);
            var hazard = LabKit.Mat("Lab_Hazard", new Color(0.7f, 0.55f, 0.05f), 0.3f);
            float h = 3.2f, e = 1.8f;
            // glass: N, W, E full; S has a 1.8 m opening (colliders as before)
            Box("ChamberGlassN", C + new Vector3(0, h * 0.5f, e), new Vector3(e * 2, h, 0.08f), glass);
            Box("ChamberGlassW", C + new Vector3(-e, h * 0.5f, 0), new Vector3(0.08f, h, e * 2), glass);
            Box("ChamberGlassE", C + new Vector3(e, h * 0.5f, 0), new Vector3(0.08f, h, e * 2), glass);
            Box("ChamberGlassSL", C + new Vector3(-1.35f, h * 0.5f, -e), new Vector3(0.9f, h, 0.08f), glass);
            Box("ChamberGlassSR", C + new Vector3(1.35f, h * 0.5f, -e), new Vector3(0.9f, h, 0.08f), glass);
            // steel frame: base plinth, top ring, posts, mullions, emitter ring, cables to the ceiling
            var mb = new LabKit.MeshBuild(4); // 0 steel, 1 dark, 2 glow, 3 hazard
            mb.Box(1, C + new Vector3(0, 0.06f, 0), new Vector3(e * 2 + 0.3f, 0.12f, e * 2 + 0.3f), false);
            mb.Rect(3, C + new Vector3(0, 0.125f, -e - 0.075f), Vector3.up, Vector3.forward, e * 2 + 0.3f, 0.15f);
            mb.Box(1, C + new Vector3(0, h + 0.1f, 0), new Vector3(e * 2 + 0.3f, 0.2f, e * 2 + 0.3f), false);
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    mb.Box(0, C + new Vector3(sx * e, h * 0.5f, sz * e), new Vector3(0.16f, h, 0.16f), false);
            mb.Box(0, C + new Vector3(-0.9f, h * 0.5f, -e), new Vector3(0.1f, h, 0.12f), false);
            mb.Box(0, C + new Vector3(0.9f, h * 0.5f, -e), new Vector3(0.1f, h, 0.12f), false);
            mb.Box(0, C + new Vector3(0, h * 0.5f, e), new Vector3(0.08f, h, 0.1f), false);
            mb.Box(0, C + new Vector3(-e, h * 0.5f, 0), new Vector3(0.1f, h, 0.08f), false);
            mb.Box(0, C + new Vector3(e, h * 0.5f, 0), new Vector3(0.1f, h, 0.08f), false);
            LabKit.Torus(mb, 2, C + new Vector3(0, h - 0.05f, 0), Quaternion.identity, 1.2f, 0.05f, 32, 8);
            LabKit.Torus(mb, 1, C + new Vector3(0, 0.14f, 0), Quaternion.identity, 1.25f, 0.06f, 32, 8);
            for (int k = 0; k < 4; k++)
            {
                float a = k * Mathf.PI * 0.5f + 0.4f;
                Vector3 p0 = C + new Vector3(Mathf.Cos(a) * 1.4f, h + 0.2f, Mathf.Sin(a) * 1.4f);
                Vector3 p1 = C + new Vector3(Mathf.Cos(a) * 2.2f, LabMaze.Height, Mathf.Sin(a) * 2.2f);
                LabKit.Tube(mb, 1, LabKit.SagPath(p0, p1, 0.18f, 10), 0.035f, 6);
            }
            MeshObj("ChamberFrame", mb, new[] { steel, dark, glow, hazard }, true);
            // floor emitter disc
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "ChamberEmitter";
            disc.transform.SetParent(transform, false);
            disc.transform.position = C + new Vector3(0, 0.13f, 0);
            disc.transform.localScale = new Vector3(2.4f, 0.01f, 2.4f);
            Destroy(disc.GetComponent<Collider>());
            disc.GetComponent<Renderer>().sharedMaterial = glow;

            // containment field walls (hidden until the lever is pulled)
            var field = Mats.Emissive(new Color(0.2f, 0.55f, 1f), 12f);
            fieldWalls.Add(Box("FieldN", C + new Vector3(0, 8f, e + 0.1f), new Vector3(e * 2 + 0.2f, h, 0.1f), field, false).transform);
            fieldWalls.Add(Box("FieldS", C + new Vector3(0, 8f, -e - 0.1f), new Vector3(e * 2 + 0.2f, h, 0.1f), field, false).transform);
            fieldWalls.Add(Box("FieldW", C + new Vector3(-e - 0.1f, 8f, 0), new Vector3(0.1f, h, e * 2 + 0.2f), field, false).transform);
            fieldWalls.Add(Box("FieldE", C + new Vector3(e + 0.1f, 8f, 0), new Vector3(0.1f, h, e * 2 + 0.2f), field, false).transform);
            foreach (var f in fieldWalls) f.gameObject.SetActive(false);

            strobe = FlickerLight.MakeLight(transform, C + Vector3.up * 3f, LightType.Point, new Color(0.6f, 0.8f, 1f), 0f, 12f, false, "BeaconStrobe");
            strobe.enabled = false;
            // faint blue glow inside the cell (no shadows)
            var cellGlow = FlickerLight.MakeLight(transform, C + Vector3.up * 1.2f, LightType.Point, new Color(0.3f, 0.55f, 1f), 120f, 4f, false, "ChamberGlow");
            cellGlow.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>().volumetricDimmer = 0f;
        }

        Interactable MakeInteract(string name, Vector3 pos, string prompt, string locked, float hold)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.position = pos;
            var it = go.AddComponent<Interactable>();
            it.prompt = prompt; it.lockedPrompt = locked; it.holdSeconds = hold;
            it.radius = 1.8f; it.usableFromCar = false; it.singleUse = true;
            return it;
        }

        void BuildStations()
        {
            var metal = LabKit.Mat("Lab_DarkSteel", new Color(0.12f, 0.13f, 0.14f), 0.45f);
            var steel = LabKit.Mat("Lab_Steel", new Color(0.42f, 0.44f, 0.46f), 0.55f);
            var dark = LabKit.Mat("Lab_SignBack", new Color(0.05f, 0.055f, 0.06f), 0.4f);
            var red = LabKit.Mat("Lab_RedPaint", new Color(0.5f, 0.06f, 0.04f), 0.5f);
            var hazard = LabKit.Mat("Lab_Hazard", new Color(0.7f, 0.55f, 0.05f), 0.3f);
            var ledRed = LabKit.Emis("Lab_LedRed", new Color(1f, 0.08f, 0.05f), 6f);
            var ledGreen = LabKit.Emis("Lab_LedGreen", new Color(0.1f, 1f, 0.2f), 4f);

            // 1) breaker panel
            Vector3 bp = new Vector3(-4.5f, 1.4f, NorthZ);
            Box("BreakerPanel", bp, new Vector3(1f, 1.4f, 0.25f), metal);
            Box("BreakerSlot", bp + new Vector3(0, 0, -0.14f), new Vector3(0.3f, 0.5f, 0.05f), dark, false);
            Box("BreakerHazard", bp + new Vector3(0, 0.55f, -0.13f), new Vector3(0.9f, 0.12f, 0.01f), hazard, false);
            var led = Box("BreakerLed", bp + new Vector3(0.35f, 0.35f, -0.14f), new Vector3(0.06f, 0.06f, 0.03f), ledRed, false).GetComponent<Renderer>();
            breaker = MakeInteract("Breaker", bp + new Vector3(0, -0.4f, -0.6f), "Hold F: insert FUSE", "Breaker panel - needs a FUSE", 2f);
            breaker.canUse = () => GameManager.I != null && GameManager.I.HasTool(ToolId.Fuse);
            breaker.onComplete = () =>
            {
                PowerOn = true;
                lab.PowerOn();
                if (led) led.sharedMaterial = ledGreen;
                SFX.Play("lever", bp, 1f);
                HUD.ShowSubtitle("Power's back. Alarm... great. It definitely heard that.", 4f);
                NoiseSystem.Emit(bp, 20f, true);
                UpdateStep();
            };

            // 2) coolant valve: vertical riser, flanges, stub, hand wheel (torus + spokes)
            Vector3 vp = new Vector3(-1.5f, 1.2f, NorthZ);
            var pipeMb = new LabKit.MeshBuild(2);
            LabKit.Cylinder(pipeMb, 0, new Vector3(vp.x, 2f, NorthZ + 0.1f), Quaternion.identity, 0.13f, 4f, 16);
            LabKit.Cylinder(pipeMb, 1, new Vector3(vp.x, 0.9f, NorthZ + 0.1f), Quaternion.identity, 0.18f, 0.06f, 16);
            LabKit.Cylinder(pipeMb, 1, new Vector3(vp.x, 2.6f, NorthZ + 0.1f), Quaternion.identity, 0.18f, 0.06f, 16);
            LabKit.Cylinder(pipeMb, 0, new Vector3(vp.x, vp.y, NorthZ - 0.1f), Quaternion.Euler(90f, 0f, 0f), 0.06f, 0.3f, 12);
            MeshObj("ValvePipe", pipeMb, new[] { steel, metal }, true);
            var wheel = new GameObject("ValveWheel");
            wheel.transform.SetParent(transform, false);
            wheel.transform.position = vp + new Vector3(0, 0, -0.25f);
            wheel.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var wmb = new LabKit.MeshBuild(1);
            LabKit.Torus(wmb, 0, Vector3.zero, Quaternion.identity, 0.32f, 0.03f, 28, 8);
            for (int k = 0; k < 3; k++) wmb.BoxRot(0, Vector3.zero, new Vector3(0.64f, 0.03f, 0.035f), Quaternion.Euler(0f, k * 60f, 0f));
            LabKit.Cylinder(wmb, 0, Vector3.zero, Quaternion.identity, 0.06f, 0.08f, 12);
            wheel.AddComponent<MeshFilter>().sharedMesh = wmb.ToMesh("ValveWheel");
            wheel.AddComponent<MeshRenderer>().sharedMaterial = red;
            valveWheel = wheel.transform;
            valve = MakeInteract("Valve", vp + new Vector3(0, 0, -0.6f), "Hold F: open coolant valve (LOUD)", "Coolant valve - needs power and a WRENCH", 4f);
            valve.noisePerSecond = 15f;
            valve.canUse = () => PowerOn && GameManager.I != null && GameManager.I.HasTool(ToolId.Wrench);
            valve.onComplete = () =>
            {
                ValveOpen = true;
                SFX.Play("metal_clank", vp, 1f);
                HUD.ShowSubtitle("Coolant's flowing. Now the beacon.", 3f);
                UpdateStep();
            };

            // 3) lure beacon console
            Vector3 lp = new Vector3(1.5f, 1.2f, NorthZ);
            Box("BeaconConsole", lp + new Vector3(0, -0.3f, 0), new Vector3(0.9f, 1.2f, 0.5f), metal);
            Box("BeaconHazard", lp + new Vector3(0, -0.55f, -0.255f), new Vector3(0.9f, 0.15f, 0.01f), hazard, false);
            Box("BeaconCage", lp + new Vector3(0, 0.31f, -0.1f), new Vector3(0.34f, 0.04f, 0.34f), steel, false);
            var btn = Box("BeaconButton", lp + new Vector3(0, 0.33f, -0.1f), new Vector3(0.25f, 0.08f, 0.25f), LabKit.Emis("Lab_Amber", new Color(1f, 0.5f, 0.05f), 2f), false);
            beaconButton = btn.GetComponent<Renderer>();
            beacon = MakeInteract("Beacon", lp + new Vector3(0, 0, -0.6f), "Hold F: fire LURE BEACON", "Lure beacon - open the coolant valve first", 0.5f);
            beacon.singleUse = false;
            beacon.canUse = () => ValveOpen && !BeaconActive && !Contained;
            beacon.onComplete = () => { StartCoroutine(BeaconRoutine()); };

            // 4) lever
            Vector3 rp = new Vector3(4.5f, 1.2f, NorthZ);
            Box("LeverBase", rp + new Vector3(0, -0.3f, 0), new Vector3(0.6f, 1.2f, 0.4f), metal);
            Box("LeverHazard", rp + new Vector3(0, -0.55f, -0.205f), new Vector3(0.6f, 0.15f, 0.01f), hazard, false);
            var arm = Box("LeverArm", rp + new Vector3(0, 0.6f, -0.15f), new Vector3(0.08f, 0.8f, 0.08f), red, false);
            leverArm = arm.transform;
            lever = MakeInteract("Lever", rp + new Vector3(0, 0, -0.6f), "Hold F: PULL CONTAINMENT LEVER", "Lever - fire the lure beacon first", 0.3f);
            lever.singleUse = false;
            lever.canUse = () => BeaconActive && !Contained;
            lever.onComplete = PullLever;
        }

        IEnumerator BeaconRoutine()
        {
            BeaconActive = true;
            UpdateStep();
            HUD.ShowSubtitle("The beacon's screaming. Hide. Wait for it to go INSIDE the chamber.", 4f);
            lab.SetStrobe(true);
            strobe.enabled = true;
            float t = 0f, next = 0f;
            while (t < beaconDuration && !Contained)
            {
                if (t >= next)
                {
                    next += beaconInterval;
                    NoiseSystem.Emit(C + Vector3.up, 80f, false);
                    SFX.Play("beep", C + Vector3.up * 2f, 1f);
                }
                strobe.intensity = Mathf.Repeat(Time.time * 6f, 1f) < 0.5f ? 3000f : 0f;
                if (beaconButton) beaconButton.enabled = Mathf.Repeat(Time.time * 3f, 1f) < 0.5f;
                t += Time.deltaTime;
                yield return null;
            }
            strobe.enabled = false;
            if (beaconButton) beaconButton.enabled = true;
            lab.SetStrobe(false);
            BeaconActive = false;
            if (!Contained) HUD.ShowSubtitle("The beacon died. Fire it again.", 3f);
            UpdateStep();
        }

        bool GhostInChamber()
        {
            var g = GameRefs.BlindGhost;
            if (g == null) return false;
            Vector3 d = g.transform.position - C; d.y = 0f;
            return d.magnitude < chamberRadius;
        }

        void PullLever()
        {
            SFX.Play("lever", leverArm ? leverArm.position : C, 1f);
            if (leverArm) leverArm.localRotation = Quaternion.Euler(-50f, 0f, 0f);
            if (!GhostInChamber())
            {
                HUD.ShowSubtitle("It's not inside yet!", 2.5f);
                StartCoroutine(ResetLever());
                return;
            }
            Contained = true;
            StartCoroutine(WinRoutine());
        }

        IEnumerator ResetLever()
        {
            yield return new WaitForSeconds(0.8f);
            if (leverArm && !Contained) leverArm.localRotation = Quaternion.identity;
        }

        IEnumerator WinRoutine()
        {
            var g = GameRefs.BlindGhost;
            if (g) g.enabled = false; // freeze it inside
            foreach (var f in fieldWalls) f.gameObject.SetActive(true);
            float h = 3.2f, t = 0f;
            while (t < 0.25f)
            {
                t += Time.deltaTime;
                float y = Mathf.Lerp(8f, h * 0.5f, Mathf.Clamp01(t / 0.25f));
                foreach (var f in fieldWalls) { var p = f.position; p.y = y; f.position = p; }
                yield return null;
            }
            SFX.Play("metal_clank", C, 1f);
            SFX.Play("containment_hum", C, 1f);
            SFX.Loop("containment_hum", fieldWalls[0], 0.6f);
            HUD.Flash(new Color(0.3f, 0.6f, 1f, 1f), 0.5f);
            HUD.ShowSubtitle("CONTAINED.", 3f);
            if (strobe) { strobe.enabled = true; strobe.color = new Color(0.3f, 0.6f, 1f); strobe.intensity = 4000f; }
            lab.SetStrobe(false);
            yield return new WaitForSeconds(1.5f);
            if (GameManager.I) GameManager.I.Win();
            CutsceneDirector.PlayWin();
        }

        // ---------------------------------------------------------------- objectives
        void UpdateStep()
        {
            if (Contained) stepText = "";
            else if (!PowerOn) stepText = GameManager.I != null && GameManager.I.HasTool(ToolId.Fuse) ? "Insert the FUSE into the breaker panel" : "You need the FUSE for the breaker panel";
            else if (!ValveOpen) stepText = "Open the coolant VALVE with the WRENCH (it will squeak!)";
            else if (!BeaconActive) stepText = "Fire the LURE BEACON, then hide";
            else stepText = "Pull the LEVER when it's INSIDE the chamber";
        }

        bool PlayerInRoom(out Vector3 p)
        {
            p = Vector3.zero;
            var pl = GameRefs.Player;
            if (pl == null) return false;
            p = pl.transform.position;
            return Mathf.Abs(p.x - C.x) < 6.2f && p.z > C.z - 6.2f && p.z < C.z + 6.2f && lab.Contains(p);
        }

        void Update()
        {
            var gm = GameManager.I;
            if (gm == null || gm.Phase != GamePhase.Lab || Contained) return;

            if (PlayerInRoom(out Vector3 pp))
            {
                if (!PowerOn) UpdateStep(); // tool state may change
                Vector3 target = !PowerOn ? breaker.transform.position : !ValveOpen ? valve.transform.position
                    : !BeaconActive ? beacon.transform.position : lever.transform.position;
                if (stepText.Length > 0 && gm.Objective != stepText) gm.SetObjective(stepText, target);
            }

            // valve squeak while the player holds F on it
            if (!valve.used && valve.Usable && GameRefs.Player != null && Input.GetKey(KeyCode.F)
                && Vector3.Distance(GameRefs.Player.transform.position, valve.transform.position) < valve.radius)
            {
                squeakTimer -= Time.deltaTime;
                if (valveWheel) valveWheel.Rotate(0f, 90f * Time.deltaTime, 0f, Space.Self);
                if (squeakTimer <= 0f)
                {
                    squeakTimer = 1f;
                    SFX.Play("valve_squeak", valve.transform.position, 1f);
                    NoiseSystem.Emit(valve.transform.position, 15f, true);
                }
            }
            else squeakTimer = 0f;
        }
    }
}
