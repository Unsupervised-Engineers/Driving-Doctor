// OWNER: Vehicle agent. Primitive-building helpers + the car body / cockpit interior / lights.
// Realism pass: loads Resources/Vehicle/CarModel (old station wagon modelled in Blender: body, full interior, glass,
// lenses, wheel, steering wheel; built by Editor/Vehicle/VehicleSetup) and adds gauges, needles and lights in code.
// Falls back to the phase-1 primitive car if the prefab is missing or anything fails.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace DarkRoad
{
    public static class CarBuild
    {
        public const int CarLayer = 2; // "Ignore Raycast": car's own collider never blocks suspension / gun / cue rays

        /// true when the detailed model was used (Mirrors then skips its own primitive frames/housings).
        public static bool ModelLoaded { get; private set; }

        // gauge cluster frame (car local) shared with the model (build_car.py: CL / frame_rot(10))
        public static readonly Vector3 ClusterPos = new Vector3(-0.38f, 1.035f, 0.548f);
        public static readonly Quaternion ClusterRot = Quaternion.Euler(10f, 0f, 0f);
        public const float GaugeOffsetX = 0.085f;

        public static GameObject Prim(PrimitiveType t, Transform parent, string name, Vector3 lpos, Vector3 lscale, Material m, Vector3 euler = default)
        {
            var go = GameObject.CreatePrimitive(t);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col) Object.DestroyImmediate(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = lpos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = lscale;
            var r = go.GetComponent<MeshRenderer>();
            if (m) r.sharedMaterial = m;
            return go;
        }

        public static GameObject Box(Transform parent, string name, Vector3 lpos, Vector3 lscale, Material m, Vector3 euler = default)
            => Prim(PrimitiveType.Cube, parent, name, lpos, lscale, m, euler);

        /// Thin beam between two local points.
        public static GameObject Beam(Transform parent, string name, Vector3 a, Vector3 b, float thick, Material m)
        {
            var go = Box(parent, name, (a + b) * 0.5f, new Vector3(thick, thick, Mathf.Max(0.001f, Vector3.Distance(a, b))), m);
            go.transform.localRotation = Quaternion.LookRotation(b - a, Vector3.up);
            return go;
        }

        public static Light SpotLight(Transform parent, string name, Vector3 lpos, Vector3 euler, float candela, float range, float angle, Color c, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = lpos;
            go.transform.localRotation = Quaternion.Euler(euler);
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            if (go.GetComponent<HDAdditionalLightData>() == null) go.AddComponent<HDAdditionalLightData>();
            l.color = c;
            l.range = range;
            l.spotAngle = angle;
            l.innerSpotAngle = angle * 0.45f;
            l.intensity = candela; // native unit for spot lights = candela
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            return l;
        }

        public static Light PointLight(Transform parent, string name, Vector3 lpos, float candela, float range, Color c)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = lpos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            if (go.GetComponent<HDAdditionalLightData>() == null) go.AddComponent<HDAdditionalLightData>();
            l.color = c; l.range = range; l.intensity = candela; l.shadows = LightShadows.None;
            return l;
        }

        public static bool IsTransparent(Material m)
            => m != null && m.HasProperty("_SurfaceType") && m.GetFloat("_SurfaceType") > 0.5f;

        // ------------------------------------------------------------------ car body + cockpit
        public class Parts
        {
            public Transform visualRoot, steeringSpin, speedNeedle, hoodSmokePoint, windshieldCenter;
            public Transform[] wheelPivots = new Transform[4], wheelMeshes = new Transform[4];
            public Light[] headlights;
            public Light tailGlow;
            public Renderer[] tailRenderers, headRenderers;
            public Transform windshieldRoot; // parent for cracks (local space of car)
            // realism extras (driven by Mirrors.LateUpdate)
            public Transform tachNeedle;
            public Material tailMat, brakeMat;
            public Light[] brakeLights;
            public Light gaugeGlow;
        }

        /// Car local frame: origin on the ground under the car centre, +z forward. Driver sits LEFT (x = -0.38).
        public static Parts BuildCar(Transform car, Vector3[] wheelLocal, float wheelRadius)
        {
            GameObject prefab = null;
            try { prefab = Resources.Load<GameObject>("Vehicle/CarModel"); } catch { prefab = null; }
            if (prefab != null)
            {
                Transform tmp = null;
                try
                {
                    var p = BuildFromModel(car, prefab, wheelLocal, out tmp);
                    ModelLoaded = true;
                    Debug.Log("[Vehicle] detailed car model loaded at " + car.position.ToString("F2") + " yaw " + car.eulerAngles.y.ToString("F1"));
                    return p;
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("[Vehicle] model build failed, using primitives: " + e);
                    if (tmp) Object.Destroy(tmp.gameObject);
                    foreach (Transform c in car)
                        if (c.name.StartsWith("Headlight") || c.name == "DashGlow" || c.name == "TailGlow" || c.name == "SmokePoint" || c.name.StartsWith("Brake") || c.name == "GaugeGlow")
                            Object.Destroy(c.gameObject);
                }
            }
            ModelLoaded = false;
            return BuildPrimitive(car, wheelLocal, wheelRadius);
        }

        // ------------------------------------------------------------------ detailed model
        static Material VMat(string name, Material fallback)
        {
            var m = Resources.Load<Material>("Vehicle/Mats/" + name);
            return m != null ? m : fallback;
        }

        static Parts BuildFromModel(Transform car, GameObject prefab, Vector3[] wheelLocal, out Transform rootOut)
        {
            var p = new Parts();
            var root = new GameObject("Visual").transform;
            rootOut = root;
            root.SetParent(car, false);
            p.visualRoot = root;

            var model = Object.Instantiate(prefab, root, false);
            model.name = "CarModel";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;
            Transform mt = model.transform;

            // lenses: separate renderers (headlights toggle them; death swaps tail material)
            var hr = new List<Renderer>(); var tr = new List<Renderer>();
            foreach (var n in new[] { "HeadLens_L", "HeadLens_R" }) { var t = mt.Find(n); if (t && t.GetComponent<Renderer>()) hr.Add(t.GetComponent<Renderer>()); }
            foreach (var n in new[] { "TailLens_L", "TailLens_R" }) { var t = mt.Find(n); if (t && t.GetComponent<Renderer>()) tr.Add(t.GetComponent<Renderer>()); }
            if (hr.Count == 0 || tr.Count == 0) throw new System.Exception("lens renderers missing");
            p.headRenderers = hr.ToArray(); p.tailRenderers = tr.ToArray();
            p.tailMat = tr[0].sharedMaterial;
            p.brakeMat = VMat("TailLensBrake", Mats.Emissive(new Color(1f, 0.04f, 0.02f), 18f));

            // wheels: pivot (moved by suspension/steer) -> spin (CarController: Euler(spin,0,0)*Euler(0,0,90)) -> compensated model
            var wheelTpl = mt.Find("WheelPivot");
            if (wheelTpl == null) throw new System.Exception("WheelPivot missing");
            for (int i = 0; i < 4; i++)
            {
                var pivot = new GameObject("Wheel" + i).transform;
                pivot.SetParent(root, false);
                pivot.localPosition = wheelLocal[i] - Vector3.up * 0.35f;
                var spin = new GameObject("Spin").transform;
                spin.SetParent(pivot, false);
                spin.localRotation = Quaternion.Euler(0, 0, 90);
                var comp = new GameObject("Model").transform;
                comp.SetParent(spin, false);
                comp.localRotation = Quaternion.Euler(0, 0, -90) * (wheelLocal[i].x < 0 ? Quaternion.Euler(0, 180f, 0) : Quaternion.identity);
                var w = Object.Instantiate(wheelTpl.gameObject, comp, false);
                w.name = "WheelMesh";
                w.transform.localPosition = Vector3.zero; w.transform.localRotation = Quaternion.identity;
                p.wheelPivots[i] = pivot; p.wheelMeshes[i] = spin;
            }
            Object.Destroy(wheelTpl.gameObject);

            // steering wheel (column tilted 25 deg, spin about its local z)
            var steerTpl = mt.Find("SteerPivot");
            var col = new GameObject("SteeringColumn").transform;
            col.SetParent(root, false);
            col.localPosition = new Vector3(-0.38f, 1.0f, 0.42f);
            col.localRotation = Quaternion.Euler(25f, 0, 0);
            var sspin = new GameObject("SteeringWheel").transform;
            sspin.SetParent(col, false);
            p.steeringSpin = sspin;
            if (steerTpl != null)
            {
                steerTpl.SetParent(sspin, false);
                steerTpl.localPosition = Vector3.zero;
                steerTpl.localRotation = Quaternion.Inverse(Quaternion.Euler(25f, 0, 0));
            }

            // windshield frame for cracks (matches the modelled glass plane)
            var ws = new GameObject("Windshield").transform;
            ws.SetParent(root, false);
            ws.localPosition = new Vector3(0, 1.225f, 0.672f);
            ws.localRotation = Quaternion.Euler(-Mathf.Atan2(0.59f, 0.45f) * Mathf.Rad2Deg, 0, 0);
            p.windshieldRoot = ws; p.windshieldCenter = ws;

            // gauges: lit dials + needles (speed driven by CarController, tach by Mirrors.LateUpdate)
            var cluster = new GameObject("Cluster").transform;
            cluster.SetParent(root, false);
            cluster.localPosition = ClusterPos;
            cluster.localRotation = ClusterRot;
            Material needleMat = VMat("Needle", Mats.Emissive(new Color(1f, 0.3f, 0.06f), 7f));
            Material capMat = VMat("Trim", Mats.Get("Dashboard"));
            for (int g = 0; g < 2; g++)
            {
                float gx = g == 0 ? -GaugeOffsetX : GaugeOffsetX;
                var dialMat = VMat(g == 0 ? "GaugeSpeed" : "GaugeTach", Mats.Emissive(new Color(0.9f, 0.6f, 0.3f), 0.4f));
                var dial = Prim(PrimitiveType.Quad, cluster, g == 0 ? "SpeedDial" : "TachDial", new Vector3(gx, 0f, -0.0105f), new Vector3(0.108f, 0.108f, 1f), dialMat);
                dial.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var pivot = new GameObject(g == 0 ? "SpeedoNeedle" : "TachNeedle").transform;
                pivot.SetParent(root, false);
                pivot.localPosition = cluster.localPosition + cluster.localRotation * new Vector3(gx, 0f, -0.0145f);
                pivot.localRotation = ClusterRot * Quaternion.Euler(0, 0, 120f);
                var nd = Box(pivot, "Needle", new Vector3(0, 0.02f, 0), new Vector3(0.0028f, 0.05f, 0.0015f), needleMat);
                nd.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var cap = Prim(PrimitiveType.Cylinder, pivot, "Cap", new Vector3(0, 0, -0.002f), new Vector3(0.012f, 0.002f, 0.012f), capMat, new Vector3(90, 0, 0));
                cap.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (g == 0) p.speedNeedle = pivot; else p.tachNeedle = pivot;
            }

            p.hoodSmokePoint = new GameObject("SmokePoint").transform;
            p.hoodSmokePoint.SetParent(car, false);
            p.hoodSmokePoint.localPosition = new Vector3(0, 1.0f, 1.7f);

            // --- lights. Low beam: 2 spots with a cut-off cookie, slightly down and toed out; volumetric shafts in fog.
            var cookie = Resources.Load<Texture2D>("Vehicle/HeadlightCookie");
            p.headlights = new Light[2];
            for (int s = -1, k = 0; s <= 1; s += 2, k++)
            {
                var l = SpotLight(car, "Headlight" + k, new Vector3(0.60f * s, 0.70f, 2.32f), new Vector3(3.2f, 2.5f * s, 0),
                    6500f, 90f, 64f, LookKit.Halogen, k == 0);
                l.innerSpotAngle = 64f * 0.6f;
                if (cookie) l.cookie = cookie;
                var hd = l.GetComponent<HDAdditionalLightData>();
                if (hd) { hd.volumetricDimmer = 0.55f; hd.shadowNearPlane = 0.2f; }
                try { LookKit.SetupHeadlight(l, true); } catch (System.Exception e) { Debug.LogWarning("[Vehicle] LookKit headlight: " + e.Message); }
                if (hd) hd.volumetricDimmer = 0.8f;
                l.spotAngle = 64f; l.innerSpotAngle = 64f * 0.6f;
                p.headlights[k] = l;
            }
            // tail + brake glow
            p.tailGlow = PointLight(car, "TailGlow", new Vector3(0, 0.75f, -2.6f), 20f, 3.5f, new Color(1f, 0.05f, 0.02f));
            p.brakeLights = new Light[2];
            for (int s = -1, k = 0; s <= 1; s += 2, k++)
            {
                var bl = SpotLight(car, "BrakeLight" + k, new Vector3(0.72f * s, 0.83f, -2.32f), new Vector3(8f, 180f, 0), 250f, 9f, 120f, new Color(1f, 0.05f, 0.02f), false);
                bl.enabled = false;
                p.brakeLights[k] = bl;
            }
            // instrument backlight spill + faint dash glow (lights the wheel rim and the driver's hands area a little)
            p.gaugeGlow = PointLight(car, "GaugeGlow", ClusterPos + new Vector3(0, 0.02f, -0.06f), 0.12f, 0.6f, new Color(1f, 0.72f, 0.42f));
            PointLight(car, "DashGlow", new Vector3(0.0f, 0.95f, 0.45f), 0.05f, 0.7f, new Color(0.35f, 1f, 0.75f));
            return p;
        }

        // ------------------------------------------------------------------ phase-1 primitive fallback
        static Parts BuildPrimitive(Transform car, Vector3[] wheelLocal, float wheelRadius)
        {
            var p = new Parts();
            var root = new GameObject("Visual").transform;
            root.SetParent(car, false);
            p.visualRoot = root;

            Material paint = Mats.Get("CarPaint");
            Material dash = Mats.Get("Dashboard");
            Material rubber = Mats.Get("Rubber");
            Material glass = Mats.Get("Glass");
            Material chrome = Mats.Lit(new Color(0.55f, 0.55f, 0.58f), 0.85f);
            Material seat = Mats.Lit(new Color(0.09f, 0.07f, 0.06f), 0.15f);
            Material liner = Mats.Lit(new Color(0.16f, 0.15f, 0.14f), 0.05f);

            Box(root, "Chassis", new Vector3(0, 0.62f, 0.05f), new Vector3(1.76f, 0.5f, 4.3f), paint);
            Box(root, "Hood", new Vector3(0, 0.92f, 1.5f), new Vector3(1.72f, 0.1f, 1.2f), paint, new Vector3(2f, 0, 0));
            Box(root, "Trunk", new Vector3(0, 0.94f, -1.8f), new Vector3(1.72f, 0.14f, 0.75f), paint);
            Box(root, "BumperF", new Vector3(0, 0.52f, 2.2f), new Vector3(1.8f, 0.24f, 0.14f), rubber);
            Box(root, "BumperR", new Vector3(0, 0.52f, -2.2f), new Vector3(1.8f, 0.24f, 0.14f), rubber);
            Box(root, "Grille", new Vector3(0, 0.72f, 2.16f), new Vector3(0.7f, 0.14f, 0.04f), chrome);
            Box(root, "DoorL", new Vector3(-0.86f, 0.93f, -0.2f), new Vector3(0.06f, 0.14f, 2.3f), paint);
            Box(root, "DoorR", new Vector3(0.86f, 0.93f, -0.2f), new Vector3(0.06f, 0.14f, 2.3f), paint);
            Box(root, "Roof", new Vector3(0, 1.49f, -0.42f), new Vector3(1.56f, 0.06f, 1.62f), paint);
            Box(root, "Headliner", new Vector3(0, 1.455f, -0.42f), new Vector3(1.5f, 0.012f, 1.56f), liner);
            for (int s = -1; s <= 1; s += 2)
            {
                Beam(root, "APillar", new Vector3(0.80f * s, 0.98f, 0.98f), new Vector3(0.74f * s, 1.47f, 0.38f), 0.07f, paint);
                Beam(root, "BPillar", new Vector3(0.82f * s, 0.98f, -0.38f), new Vector3(0.77f * s, 1.47f, -0.38f), 0.08f, paint);
                Beam(root, "CPillar", new Vector3(0.80f * s, 0.98f, -1.6f), new Vector3(0.74f * s, 1.47f, -1.22f), 0.12f, paint);
                Beam(root, "RoofRail", new Vector3(0.77f * s, 1.47f, 0.38f), new Vector3(0.77f * s, 1.47f, -1.22f), 0.05f, paint);
            }
            Beam(root, "WsBase", new Vector3(-0.8f, 1.0f, 0.98f), new Vector3(0.8f, 1.0f, 0.98f), 0.05f, paint);
            Beam(root, "WsHeader", new Vector3(-0.75f, 1.46f, 0.38f), new Vector3(0.75f, 1.46f, 0.38f), 0.06f, paint);
            Beam(root, "RwBase", new Vector3(-0.8f, 0.99f, -1.6f), new Vector3(0.8f, 0.99f, -1.6f), 0.06f, paint);
            Beam(root, "RwHeader", new Vector3(-0.75f, 1.46f, -1.22f), new Vector3(0.75f, 1.46f, -1.22f), 0.06f, paint);

            var ws = new GameObject("Windshield").transform;
            ws.SetParent(root, false);
            ws.localPosition = new Vector3(0, 1.23f, 0.68f);
            ws.localRotation = Quaternion.Euler(-Mathf.Atan2(0.6f, 0.46f) * Mathf.Rad2Deg, 0, 0);
            p.windshieldRoot = ws; p.windshieldCenter = ws;
            if (IsTransparent(glass))
            {
                Prim(PrimitiveType.Quad, ws, "WsGlass", Vector3.zero, new Vector3(1.56f, 0.78f, 1), glass);
                var rw = Prim(PrimitiveType.Quad, root, "RearGlass", new Vector3(0, 1.23f, -1.42f), new Vector3(1.5f, 0.6f, 1), glass);
                rw.transform.localRotation = Quaternion.Euler(-50f, 180f, 0);
            }

            Box(root, "Dashboard", new Vector3(0, 1.0f, 0.8f), new Vector3(1.66f, 0.2f, 0.38f), dash);
            Box(root, "DashTop", new Vector3(0, 1.1f, 0.88f), new Vector3(1.6f, 0.03f, 0.25f), dash, new Vector3(-8f, 0, 0));
            Box(root, "InstrumentHood", new Vector3(-0.38f, 1.13f, 0.7f), new Vector3(0.46f, 0.05f, 0.18f), dash);
            Box(root, "Console", new Vector3(0, 0.95f, 0.3f), new Vector3(0.26f, 0.16f, 0.8f), dash);
            Box(root, "Glovebox", new Vector3(0.4f, 0.95f, 0.62f), new Vector3(0.5f, 0.12f, 0.04f), dash);
            var dial = Prim(PrimitiveType.Cylinder, root, "SpeedoDial", new Vector3(-0.38f, 1.06f, 0.625f), new Vector3(0.13f, 0.004f, 0.13f),
                Mats.Emissive(new Color(0.9f, 0.45f, 0.15f), 0.25f), new Vector3(-80f, 0, 0));
            dial.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var needlePivot = new GameObject("SpeedoNeedle").transform;
            needlePivot.SetParent(root, false);
            needlePivot.localPosition = new Vector3(-0.38f, 1.06f, 0.618f);
            needlePivot.localRotation = Quaternion.Euler(10f, 0, 0);
            Box(needlePivot, "Needle", new Vector3(0, 0.03f, 0), new Vector3(0.005f, 0.06f, 0.004f), Mats.Emissive(new Color(1f, 0.25f, 0.05f), 2f));
            p.speedNeedle = needlePivot;
            for (int s = -1; s <= 1; s += 2)
            {
                Box(root, "SeatBase", new Vector3(0.38f * s, 0.94f, -0.2f), new Vector3(0.5f, 0.12f, 0.5f), seat);
                Box(root, "SeatBack", new Vector3(0.38f * s, 1.1f, -0.48f), new Vector3(0.5f, 0.42f, 0.1f), seat, new Vector3(-8f, 0, 0));
            }
            Box(root, "RearBench", new Vector3(0, 0.94f, -1.05f), new Vector3(1.5f, 0.14f, 0.5f), seat);
            Box(root, "RearBack", new Vector3(0, 1.1f, -1.33f), new Vector3(1.5f, 0.38f, 0.1f), seat, new Vector3(-10f, 0, 0));

            var col = new GameObject("SteeringColumn").transform;
            col.SetParent(root, false);
            col.localPosition = new Vector3(-0.38f, 1.0f, 0.42f);
            col.localRotation = Quaternion.Euler(25f, 0, 0);
            Box(col, "Column", new Vector3(0, 0, 0.18f), new Vector3(0.05f, 0.05f, 0.32f), dash);
            var spin = new GameObject("SteeringWheel").transform;
            spin.SetParent(col, false);
            p.steeringSpin = spin;
            const int seg = 18; const float rr = 0.18f;
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                Box(spin, "Rim", new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, 0), new Vector3(0.068f, 0.026f, 0.026f), rubber,
                    new Vector3(0, 0, a * Mathf.Rad2Deg + 90f));
            }
            Box(spin, "SpokeH", new Vector3(0, -0.01f, 0.01f), new Vector3(0.34f, 0.03f, 0.015f), dash);
            Box(spin, "SpokeV", new Vector3(0, -0.09f, 0.01f), new Vector3(0.03f, 0.16f, 0.015f), dash);
            Prim(PrimitiveType.Cylinder, spin, "Hub", new Vector3(0, -0.01f, 0.015f), new Vector3(0.09f, 0.02f, 0.09f), dash, new Vector3(90, 0, 0));
            p.hoodSmokePoint = new GameObject("SmokePoint").transform;
            p.hoodSmokePoint.SetParent(car, false);
            p.hoodSmokePoint.localPosition = new Vector3(0, 1.0f, 1.7f);

            for (int i = 0; i < 4; i++)
            {
                var pivot = new GameObject("Wheel" + i).transform;
                pivot.SetParent(root, false);
                pivot.localPosition = wheelLocal[i] - Vector3.up * 0.35f;
                var w = Prim(PrimitiveType.Cylinder, pivot, "Tire", Vector3.zero, new Vector3(wheelRadius * 2f, 0.12f, wheelRadius * 2f), rubber, new Vector3(0, 0, 90));
                Prim(PrimitiveType.Cylinder, w.transform, "Rim", new Vector3(0, wheelLocal[i].x > 0 ? -0.15f : 0.15f, 0), new Vector3(0.62f, 0.2f, 0.62f), chrome);
                p.wheelPivots[i] = pivot; p.wheelMeshes[i] = w.transform;
            }

            Material headLens = Mats.Emissive(new Color(1f, 0.92f, 0.75f), 6f);
            Material tailLens = Mats.Emissive(new Color(1f, 0.04f, 0.02f), 4f);
            var hr = new List<Renderer>(); var tr = new List<Renderer>();
            p.headlights = new Light[2];
            for (int s = -1, k = 0; s <= 1; s += 2, k++)
            {
                hr.Add(Box(root, "HeadLens", new Vector3(0.62f * s, 0.8f, 2.16f), new Vector3(0.36f, 0.14f, 0.05f), headLens).GetComponent<Renderer>());
                tr.Add(Box(root, "TailLens", new Vector3(0.65f * s, 0.86f, -2.17f), new Vector3(0.34f, 0.12f, 0.05f), tailLens).GetComponent<Renderer>());
                p.headlights[k] = SpotLight(car, "Headlight" + k, new Vector3(0.62f * s, 0.8f, 2.3f), new Vector3(4f, 2f * s, 0),
                    5000f, 85f, 52f, new Color(1f, 0.93f, 0.8f), k == 0);
                { var hd = p.headlights[k].GetComponent<HDAdditionalLightData>(); if (hd) hd.volumetricDimmer = 0.3f; }
            }
            foreach (var r in hr) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            foreach (var r in tr) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            p.headRenderers = hr.ToArray(); p.tailRenderers = tr.ToArray();
            PointLight(car, "DashGlow", new Vector3(-0.3f, 1.0f, 0.45f), 0.08f, 0.9f, new Color(0.45f, 0.7f, 1f));
            p.tailGlow = PointLight(car, "TailGlow", new Vector3(0, 0.7f, -3.0f), 20f, 3f, new Color(1f, 0.05f, 0.02f));
            return p;
        }

        /// A crack "star" made of thin pale shards (no transparency needed). Local space of parent; z = -offset towards viewer.
        public static void AddCrack(Transform parent, Vector2 center, float size, int shards, float zOffset)
        {
            Material m = Mats.Lit(new Color(0.75f, 0.78f, 0.8f), 0.9f);
            var root = new GameObject("Crack").transform;
            root.SetParent(parent, false);
            root.localPosition = new Vector3(center.x, center.y, zOffset);
            for (int i = 0; i < shards; i++)
            {
                float a = Random.Range(0f, 360f);
                float len = size * Random.Range(0.35f, 1f);
                var b = Box(root, "Shard", Vector3.zero, new Vector3(len, 0.004f, 0.002f), m, new Vector3(0, 0, a));
                b.transform.localPosition = Quaternion.Euler(0, 0, a) * new Vector3(len * 0.5f, 0, 0);
                b.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                float ra = a + Random.Range(10f, 30f);
                var rp = Box(root, "Ring", Quaternion.Euler(0, 0, ra) * new Vector3(len * 0.45f, 0, 0), new Vector3(0.004f, len * 0.3f, 0.002f), m, new Vector3(0, 0, ra));
                rp.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }
    }
}
