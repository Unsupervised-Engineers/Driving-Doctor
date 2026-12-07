// OWNER: Car agent. Rear-view + 2 side mirrors: low-res cameras -> RenderTextures -> horizontally flipped unlit quads.
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace DarkRoad
{
    public class Mirrors : MonoBehaviour
    {
        public enum Slot { Rear = 0, Left = 1, Right = 2 }
        public Camera[] Cams = new Camera[3];
        public Transform[] Quads = new Transform[3];
        public RenderTexture[] Textures = new RenderTexture[3];
        public float brightness = 1f; // tune if HDRP Unlit looks too bright/dark under the night exposure
        int[] crackCount = new int[3];

        static readonly Vector3 DriverHead = new Vector3(-0.38f, 1.22f, -0.05f);

        public void Build(Transform car)
        {
            Material frame = Mats.Get("Rubber");
            // rear-view: top-centre of windshield
            Make(Slot.Rear, car, frame, new Vector3(0.02f, 1.37f, 0.5f), new Vector2(0.27f, 0.085f), 512, 192,
                 new Vector3(0, 1.15f, -2.45f), new Vector3(2f, 180f, 0), 26f, false);
            // side mirrors: just outside the A-pillar bases
            Make(Slot.Left, car, frame, new Vector3(-0.98f, 1.03f, 0.85f), new Vector2(0.2f, 0.14f), 256, 192,
                 new Vector3(-1.0f, 1.05f, 0.8f), new Vector3(3f, 193f, 0), 30f, true);
            Make(Slot.Right, car, frame, new Vector3(0.97f, 1.03f, 1.12f), new Vector2(0.2f, 0.14f), 256, 192,
                 new Vector3(1.0f, 1.05f, 1.05f), new Vector3(3f, 167f, 0), 30f, true);
        }

        void Make(Slot slot, Transform car, Material frameMat, Vector3 quadPos, Vector2 size, int w, int h,
                  Vector3 camPos, Vector3 camEuler, float fov, bool housing)
        {
            int i = (int)slot;
            var rt = new RenderTexture(w, h, 24) { name = "Mirror_" + slot, antiAliasing = 1 };
            rt.Create();
            Textures[i] = rt;

            var camGo = new GameObject("MirrorCam_" + slot);
            camGo.transform.SetParent(car, false);
            camGo.transform.localPosition = camPos;
            camGo.transform.localRotation = Quaternion.Euler(camEuler);
            var cam = camGo.AddComponent<Camera>();
            if (camGo.GetComponent<HDAdditionalCameraData>() == null) camGo.AddComponent<HDAdditionalCameraData>();
            cam.targetTexture = rt;
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 150f;
            cam.depth = -10;
            Cams[i] = cam;

            // quad facing the driver's head
            var holder = new GameObject("Mirror_" + slot).transform;
            holder.SetParent(car, false);
            holder.localPosition = quadPos;
            Vector3 toMirror = quadPos - DriverHead;
            holder.localRotation = Quaternion.LookRotation(toMirror.normalized, Vector3.up);
            var mat = new Material(Shader.Find("HDRP/Unlit"));
            mat.SetTexture("_UnlitColorMap", rt);
            mat.SetTextureScale("_UnlitColorMap", new Vector2(-1f, 1f));
            mat.SetTextureOffset("_UnlitColorMap", new Vector2(1f, 0f));
            mat.SetColor("_UnlitColor", Color.white * brightness);
            var q = CarBuild.Prim(PrimitiveType.Quad, holder, "Glass", Vector3.zero, new Vector3(size.x, size.y, 1f), mat);
            q.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Quads[i] = q.transform;
            // frame / housing behind the glass (+z is away from the driver)
            CarBuild.Box(holder, "Frame", new Vector3(0, 0, 0.012f), new Vector3(size.x + 0.025f, size.y + 0.025f, 0.02f), frameMat);
            if (housing) CarBuild.Box(holder, "Housing", new Vector3(0, 0, 0.05f), new Vector3(size.x + 0.02f, size.y + 0.02f, 0.07f), Mats.Get("CarPaint"));
            else CarBuild.Box(holder, "Stem", new Vector3(0, 0.07f, 0.03f), new Vector3(0.02f, 0.08f, 0.02f), frameMat);
        }

        public void SetCamerasEnabled(bool on)
        {
            foreach (var c in Cams) if (c) c.enabled = on;
        }

        /// Adds a crack star to a mirror glass (called by CarDamage).
        public void Crack(Slot slot)
        {
            int i = (int)slot;
            if (Quads[i] == null || crackCount[i] >= 3) return;
            crackCount[i]++;
            // quad local space is unit-sized (scaled), so put cracks on the holder instead
            Transform holder = Quads[i].parent;
            Vector3 s = Quads[i].localScale;
            CarBuild.AddCrack(holder, new Vector2(Random.Range(-0.3f, 0.3f) * s.x, Random.Range(-0.3f, 0.3f) * s.y), s.y * 0.7f, 6, -0.003f);
        }

        void OnDestroy()
        {
            foreach (var t in Textures) if (t) t.Release();
        }
    }
}
