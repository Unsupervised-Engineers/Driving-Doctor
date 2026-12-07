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

        void BuildChamber()
        {
            var glass = Mats.Get("Glass");
            var metal = Mats.Get("RustyMetal");
            float h = 3.2f, e = 1.8f;
            // base ring + top ring
            Box("ChamberBase", C + new Vector3(0, 0.05f, 0), new Vector3(e * 2 + 0.3f, 0.1f, e * 2 + 0.3f), metal, false);
            Box("ChamberTop", C + new Vector3(0, h + 0.1f, 0), new Vector3(e * 2 + 0.3f, 0.2f, e * 2 + 0.3f), metal, false);
            // glass: N, W, E full; S has a 1.8 m opening
            Box("ChamberGlassN", C + new Vector3(0, h * 0.5f, e), new Vector3(e * 2, h, 0.08f), glass);
            Box("ChamberGlassW", C + new Vector3(-e, h * 0.5f, 0), new Vector3(0.08f, h, e * 2), glass);
            Box("ChamberGlassE", C + new Vector3(e, h * 0.5f, 0), new Vector3(0.08f, h, e * 2), glass);
            Box("ChamberGlassSL", C + new Vector3(-1.35f, h * 0.5f, -e), new Vector3(0.9f, h, 0.08f), glass);
            Box("ChamberGlassSR", C + new Vector3(1.35f, h * 0.5f, -e), new Vector3(0.9f, h, 0.08f), glass);
            // corner posts
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    Box("ChamberPost", C + new Vector3(sx * e, h * 0.5f, sz * e), new Vector3(0.15f, h, 0.15f), metal, false);
            // floor emitter disc
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "ChamberEmitter";
            disc.transform.SetParent(transform, false);
            disc.transform.position = C + new Vector3(0, 0.11f, 0);
            disc.transform.localScale = new Vector3(2.4f, 0.02f, 2.4f);
            Destroy(disc.GetComponent<Collider>());
            disc.GetComponent<Renderer>().sharedMaterial = Mats.Emissive(new Color(0.15f, 0.35f, 1f), 1.5f);

            // containment field walls (hidden until the lever is pulled)
            var field = Mats.Emissive(new Color(0.2f, 0.55f, 1f), 12f);
            fieldWalls.Add(Box("FieldN", C + new Vector3(0, 8f, e + 0.1f), new Vector3(e * 2 + 0.2f, h, 0.1f), field, false).transform);
            fieldWalls.Add(Box("FieldS", C + new Vector3(0, 8f, -e - 0.1f), new Vector3(e * 2 + 0.2f, h, 0.1f), field, false).transform);
            fieldWalls.Add(Box("FieldW", C + new Vector3(-e - 0.1f, 8f, 0), new Vector3(0.1f, h, e * 2 + 0.2f), field, false).transform);
            fieldWalls.Add(Box("FieldE", C + new Vector3(e + 0.1f, 8f, 0), new Vector3(0.1f, h, e * 2 + 0.2f), field, false).transform);
            foreach (var f in fieldWalls) f.gameObject.SetActive(false);

            strobe = FlickerLight.MakeLight(transform, C + Vector3.up * 3f, LightType.Point, new Color(0.6f, 0.8f, 1f), 0f, 12f, false, "BeaconStrobe");
            strobe.enabled = false;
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
            var metal = Mats.Get("RustyMetal");
            var dark = Mats.Lit(new Color(0.08f, 0.08f, 0.09f), 0.4f);

            // 1) breaker panel
            Vector3 bp = new Vector3(-4.5f, 1.4f, NorthZ);
            Box("BreakerPanel", bp, new Vector3(1f, 1.4f, 0.25f), metal);
            Box("BreakerSlot", bp + new Vector3(0, 0, -0.14f), new Vector3(0.3f, 0.5f, 0.05f), dark, false);
            breaker = MakeInteract("Breaker", bp + new Vector3(0, -0.4f, -0.6f), "Hold F: insert FUSE", "Breaker panel - needs a FUSE", 2f);
            breaker.canUse = () => GameManager.I != null && GameManager.I.HasTool(ToolId.Fuse);
            breaker.onComplete = () =>
            {
                PowerOn = true;
                lab.PowerOn();
                SFX.Play("lever", bp, 1f);
                HUD.ShowSubtitle("Power's back. Alarm... great. It definitely heard that.", 4f);
                NoiseSystem.Emit(bp, 20f, true);
                UpdateStep();
            };

            // 2) coolant valve
            Vector3 vp = new Vector3(-1.5f, 1.2f, NorthZ);
            Box("ValvePipe", new Vector3(vp.x, 2f, NorthZ + 0.1f), new Vector3(0.25f, 4f, 0.25f), metal, false);
            var wheel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            wheel.name = "ValveWheel";
            Destroy(wheel.GetComponent<Collider>());
            wheel.transform.SetParent(transform, false);
            wheel.transform.position = vp + new Vector3(0, 0, -0.25f);
            wheel.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            wheel.transform.localScale = new Vector3(0.7f, 0.04f, 0.7f);
            wheel.GetComponent<Renderer>().sharedMaterial = Mats.Lit(new Color(0.5f, 0.06f, 0.04f), 0.5f);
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

            // 3) lure beacon button
            Vector3 lp = new Vector3(1.5f, 1.2f, NorthZ);
            Box("BeaconConsole", lp + new Vector3(0, -0.3f, 0), new Vector3(0.9f, 1.2f, 0.5f), metal);
            var btn = Box("BeaconButton", lp + new Vector3(0, 0.33f, -0.1f), new Vector3(0.25f, 0.08f, 0.25f), Mats.Emissive(new Color(1f, 0.6f, 0.05f), 3f), false);
            beaconButton = btn.GetComponent<Renderer>();
            beacon = MakeInteract("Beacon", lp + new Vector3(0, 0, -0.6f), "Hold F: fire LURE BEACON", "Lure beacon - open the coolant valve first", 0.5f);
            beacon.singleUse = false;
            beacon.canUse = () => ValveOpen && !BeaconActive && !Contained;
            beacon.onComplete = () => { StartCoroutine(BeaconRoutine()); };

            // 4) lever
            Vector3 rp = new Vector3(4.5f, 1.2f, NorthZ);
            Box("LeverBase", rp + new Vector3(0, -0.3f, 0), new Vector3(0.6f, 1.2f, 0.4f), metal);
            var arm = Box("LeverArm", rp + new Vector3(0, 0.6f, -0.15f), new Vector3(0.08f, 0.8f, 0.08f), Mats.Lit(new Color(0.7f, 0.1f, 0.08f), 0.5f), false);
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
