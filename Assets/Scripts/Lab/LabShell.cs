// OWNER: Lab agent
// Building shell: walls (tiled wainscot + plaster inside, concrete facade + plinth + coping outside), floor, ceiling,
// roof, entrance (double steel doors, canopy, sign), fluorescent fixtures + lights, alarm lights.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace DarkRoad
{
    public partial class LabMaze
    {
        const float DoorHalf = 1.2f, DoorH = 3f, OuterH = 4.9f, RoofY = 4.6f, TIn = 0.3f, TOut = 0.6f, FaceOut = Half + TOut * 0.5f; // 22.3

        // shell submeshes
        const int S_Floor = 0, S_RoomFloor = 1, S_Ceil = 2, S_Tile = 3, S_Plaster = 4, S_Skirt = 5, S_Trim = 6,
                  S_Facade = 7, S_Plinth = 8, S_Coping = 9, S_Roof = 10, ShellSubs = 11;

        struct WallSeg { public Vector3 c; public float len, th; public bool alongX; public int outer; }

        static Material[] ShellMats() => new[]
        {
            LabKit.Mat("Lab_Floor", new Color(0.3f, 0.31f, 0.3f), 0.45f),
            LabKit.Mat("Lab_RoomFloor", new Color(0.33f, 0.34f, 0.34f), 0.4f),
            LabKit.Mat("Lab_CeilingTile", new Color(0.4f, 0.4f, 0.38f), 0.2f),
            LabKit.Mat("Lab_WallTile", new Color(0.55f, 0.6f, 0.56f), 0.6f),
            LabKit.Mat("Lab_WallPlaster", new Color(0.45f, 0.45f, 0.42f), 0.2f),
            LabKit.Mat("Lab_Skirting", new Color(0.05f, 0.05f, 0.05f), 0.35f),
            LabKit.Mat("Lab_DarkSteel", new Color(0.12f, 0.13f, 0.14f), 0.45f),
            LabKit.Mat("Lab_Facade", new Color(0.5f, 0.5f, 0.48f), 0.2f),
            LabKit.Mat("Lab_Plinth", new Color(0.35f, 0.35f, 0.33f), 0.2f),
            LabKit.Mat("Lab_SteelFrame", new Color(0.2f, 0.21f, 0.22f), 0.4f),
            LabKit.Mat("Lab_Ceiling", new Color(0.25f, 0.25f, 0.24f), 0.2f),
        };

        static float Yaw(Vector3 dir) => Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.z)).eulerAngles.y;

        static void SetVolumetric(Light l, float dimmer)
        {
            if (l == null) return;
            var hd = l.GetComponent<HDAdditionalLightData>();
            if (hd != null) hd.volumetricDimmer = dimmer;
        }

        static GameObject Cube(string name, Transform parent, Vector3 pos, Vector3 size, Material m, Quaternion rot)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name;
            g.transform.SetParent(parent, false);
            g.transform.SetPositionAndRotation(pos, rot);
            g.transform.localScale = size;
            Object.Destroy(g.GetComponent<Collider>());
            var r = g.GetComponent<Renderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return g;
        }

        // ---------------------------------------------------------------- geometry
        void BuildGeometry()
        {
            gH = (bool[,])hWall.Clone();
            gV = (bool[,])vWall.Clone();

            var walls = new GameObject("Walls").transform; walls.SetParent(root, false);
            LabKit.Collider("FloorCol", root, new Vector3(0, -0.15f, 0), new Vector3(Half * 2 + 1f, 0.3f, Half * 2 + 1f));
            LabKit.Collider("CeilingCol", root, new Vector3(0, Height + 0.15f, 0), new Vector3(Half * 2 + 1f, 0.3f, Half * 2 + 1f));

            var segs = new List<WallSeg>();
            for (int j = 0; j <= N; j++)
            {
                float z = -Half + Cell * j;
                bool outer = j == 0 || j == N;
                float th = outer ? TOut : TIn;
                int i = 0;
                while (i < N)
                {
                    if (!hWall[i, j]) { i++; continue; }
                    int s = i;
                    while (i < N && hWall[i, j]) i++;
                    float xa = -Half + Cell * s - th * 0.5f, xb = -Half + Cell * i + th * 0.5f;
                    if (j == 0 && i == EntranceCol) xb = -DoorHalf;
                    if (j == 0 && s == EntranceCol + 1) xa = DoorHalf;
                    segs.Add(new WallSeg { c = new Vector3((xa + xb) * 0.5f, 0f, z), len = xb - xa, th = th, alongX = true, outer = j == 0 ? -1 : j == N ? 1 : 0 });
                }
            }
            for (int i = 0; i <= N; i++)
            {
                float x = -Half + Cell * i;
                bool outer = i == 0 || i == N;
                float th = outer ? TOut : TIn;
                int j = 0;
                while (j < N)
                {
                    if (!vWall[i, j]) { j++; continue; }
                    int s = j;
                    while (j < N && vWall[i, j]) j++;
                    float za = -Half + Cell * s - th * 0.5f, zb = -Half + Cell * j + th * 0.5f;
                    segs.Add(new WallSeg { c = new Vector3(x, 0f, (za + zb) * 0.5f), len = zb - za, th = th, alongX = false, outer = i == 0 ? -1 : i == N ? 1 : 0 });
                }
            }
            foreach (var s in segs)
            {
                float h = s.outer != 0 ? OuterH : Height;
                Vector3 size = s.alongX ? new Vector3(s.len, h, s.th) : new Vector3(s.th, h, s.len);
                LabKit.Collider(s.alongX ? "WallH" : "WallV", walls, new Vector3(s.c.x, h * 0.5f, s.c.z), size);
            }
            LabKit.Collider("DoorLintel", walls, new Vector3(0f, (DoorH + OuterH) * 0.5f, -Half), new Vector3(DoorHalf * 2f, OuterH - DoorH, TOut));

            Safe("shell mesh", () => BuildShellMesh(segs));

            // Pathfinding-only walls around the chamber (cell 5,9): only open from the south (5,8).
            hWall[ChamberI, ChamberJ + 1] = true; // north
            vWall[ChamberI, ChamberJ] = true;     // west
            vWall[ChamberI + 1, ChamberJ] = true; // east
        }

        static void HRect(LabKit.MeshBuild mb, int sub, float x0, float x1, float z0, float z1, float y, bool up)
        {
            mb.Rect(sub, new Vector3((x0 + x1) * 0.5f, y, (z0 + z1) * 0.5f), up ? Vector3.up : Vector3.down, Vector3.forward, x1 - x0, z1 - z0);
        }

        void BuildShellMesh(List<WallSeg> segs)
        {
            var mb = new LabKit.MeshBuild(ShellSubs);
            float R0 = RoomI0 * Cell - Half, R1 = (RoomI1 + 1) * Cell - Half, RZ = RoomJ0 * Cell - Half;
            HRect(mb, S_Floor, -Half, R0, -Half, Half, 0f, true);
            HRect(mb, S_Floor, R1, Half, -Half, Half, 0f, true);
            HRect(mb, S_Floor, R0, R1, -Half, RZ, 0f, true);
            HRect(mb, S_RoomFloor, R0, R1, RZ, Half, 0f, true);
            HRect(mb, S_Trim, -DoorHalf, DoorHalf, -FaceOut, -Half + TOut * 0.5f, 0.004f, true);
            HRect(mb, S_Ceil, -Half, Half, -Half, Half, Height, false);
            HRect(mb, S_Roof, -Half + TOut * 0.5f, Half - TOut * 0.5f, -Half + TOut * 0.5f, Half - TOut * 0.5f, RoofY, true);

            foreach (var s in segs) EmitWall(mb, s);

            // lintel over the entrance
            float zi = -Half + TOut * 0.5f;
            mb.Rect(S_Facade, new Vector3(0f, (DoorH + 4.75f) * 0.5f, -FaceOut), Vector3.back, Vector3.up, DoorHalf * 2f, 4.75f - DoorH);
            mb.Rect(S_Coping, new Vector3(0f, 4.825f, -FaceOut - 0.02f), Vector3.back, Vector3.up, DoorHalf * 2f, 0.15f);
            mb.Rect(S_Plaster, new Vector3(0f, (DoorH + Height) * 0.5f, zi), Vector3.forward, Vector3.up, DoorHalf * 2f, Height - DoorH);
            mb.Rect(S_Facade, new Vector3(0f, (RoofY + OuterH) * 0.5f, zi), Vector3.forward, Vector3.up, DoorHalf * 2f, OuterH - RoofY);
            mb.Rect(S_Trim, new Vector3(0f, DoorH, -Half), Vector3.down, Vector3.forward, DoorHalf * 2f, TOut);
            mb.Rect(S_Coping, new Vector3(0f, OuterH, -Half), Vector3.up, Vector3.forward, DoorHalf * 2f, TOut);

            LabKit.MeshObject("LabShell", root, mb.ToMesh("LabShell"), ShellMats(), true);
        }

        static float Hash(float a, float b) { float h = Mathf.Sin(a * 12.9898f + b * 78.233f) * 43758.5453f; return h - Mathf.Floor(h); }

        static void InnerFace(LabKit.MeshBuild mb, Vector3 fc, Vector3 n, float w, float top)
        {
            // random UV offset per wall face so the stain pattern never lines up between segments
            Vector2 off = new Vector2(Hash(fc.x + n.z * 3.1f, fc.z + n.x * 1.7f) * 11f, Hash(fc.z - n.x, fc.x + n.z) * 7f);
            mb.Rect(S_Skirt, new Vector3(fc.x, 0.06f, fc.z) + n * 0.008f, n, Vector3.up, w, 0.12f, off);
            mb.Rect(S_Tile, new Vector3(fc.x, (0.12f + 1.25f) * 0.5f, fc.z), n, Vector3.up, w, 1.13f, new Vector2(off.x, 0f));
            mb.Rect(S_Trim, new Vector3(fc.x, 1.28f, fc.z) + n * 0.01f, n, Vector3.up, w, 0.06f, off);
            mb.Rect(S_Plaster, new Vector3(fc.x, (1.31f + top) * 0.5f, fc.z), n, Vector3.up, w, top - 1.31f, off);
        }

        static void OuterFace(LabKit.MeshBuild mb, Vector3 fc, Vector3 n, float w)
        {
            mb.Rect(S_Plinth, new Vector3(fc.x, 0.2f, fc.z) + n * 0.03f, n, Vector3.up, w + 0.06f, 0.8f);
            mb.Rect(S_Plinth, new Vector3(fc.x, 0.6f, fc.z) + n * 0.015f, Vector3.up, n, w + 0.06f, 0.03f);
            mb.Rect(S_Facade, new Vector3(fc.x, (0.6f + 4.75f) * 0.5f, fc.z), n, Vector3.up, w, 4.15f);
            mb.Rect(S_Coping, new Vector3(fc.x, 4.825f, fc.z) + n * 0.02f, n, Vector3.up, w + 0.04f, 0.15f);
        }

        static void EmitWall(LabKit.MeshBuild mb, WallSeg s)
        {
            Vector3 along = s.alongX ? Vector3.right : Vector3.forward;
            Vector3 side = s.alongX ? Vector3.forward : Vector3.right;
            for (int k = -1; k <= 1; k += 2)
            {
                Vector3 n = side * k;
                Vector3 fc = s.c + n * (s.th * 0.5f);
                if (s.outer == k) OuterFace(mb, fc, n, s.len);
                else
                {
                    InnerFace(mb, fc, n, s.len, Height);
                    if (s.outer != 0)
                        mb.Rect(S_Facade, new Vector3(fc.x, (RoofY + OuterH) * 0.5f, fc.z), n, Vector3.up, s.len, OuterH - RoofY);
                }
                Vector3 en = along * k;
                Vector3 ec = s.c + en * (s.len * 0.5f);
                if (s.outer != 0) mb.Rect(S_Trim, new Vector3(ec.x, OuterH * 0.5f, ec.z), en, Vector3.up, s.th, OuterH);
                else InnerFace(mb, ec, en, s.th, Height);
            }
            if (s.outer != 0) mb.Rect(S_Coping, new Vector3(s.c.x, OuterH, s.c.z), Vector3.up, side, s.len, s.th);
        }

        // ---------------------------------------------------------------- entrance
        void BuildEntrance()
        {
            float z = -Half;
            LabKit.Collider("LabDoor", root, new Vector3(0, DoorH * 0.5f, z - 0.05f), new Vector3(DoorHalf * 2f, DoorH, 0.12f));
            LabKit.Collider("BollardL", root, new Vector3(-2.6f, 0.5f, z - 2.0f), new Vector3(0.24f, 1f, 0.24f));
            LabKit.Collider("BollardR", root, new Vector3(2.6f, 0.5f, z - 2.0f), new Vector3(0.24f, 1f, 0.24f));

            Renderer lampGlass = null;
            Safe("entrance visuals", () => lampGlass = BuildEntranceVisuals(z));

            var lamp = FlickerLight.MakeLight(root, new Vector3(0, 3.2f, z - 1.3f), LightType.Spot, new Color(0.85f, 0.9f, 1f), 1500f, 12f, true, "EntranceLamp");
            lamp.transform.rotation = Quaternion.Euler(80f, 180f, 0f);
            lamp.spotAngle = 130f; lamp.innerSpotAngle = 70f;
            var fl = lamp.gameObject.AddComponent<FlickerLight>(); fl.target = lamp; fl.baseIntensity = 1500f; fl.dropoutChance = 0.08f; fl.fixture = lampGlass;
            fluorescents.Add(fl);

            // on-foot entrance interaction (outside the door)
            var it = new GameObject("LabDoorInteract");
            it.transform.SetParent(root, false);
            it.transform.position = new Vector3(0, 1f, z - 1.2f);
            var inter = it.AddComponent<Interactable>();
            inter.prompt = "Hold F to enter the lab";
            inter.lockedPrompt = "";
            inter.radius = 3f;
            inter.holdSeconds = 1f;
            inter.usableFromCar = false;
            inter.singleUse = false;
            inter.canUse = () => GameManager.I != null && GameManager.I.Phase == GamePhase.Forest;
            inter.onComplete = EnterOnFoot;
        }

        Renderer BuildEntranceVisuals(float z)
        {
            // 0 door paint, 1 dark steel, 2 steel, 3 window glass, 4 sign back, 5 letters, 6 dim letters, 7 paper,
            // 8 red paint, 9 exit green, 10 exit white, 11 steel frame, 12 yellow paint, 13 hazard
            var mats = new[]
            {
                LabKit.Mat("Lab_DoorPaint", new Color(0.25f, 0.3f, 0.29f), 0.4f),
                LabKit.Mat("Lab_DarkSteel", new Color(0.12f, 0.13f, 0.14f), 0.45f),
                LabKit.Mat("Lab_Steel", new Color(0.42f, 0.44f, 0.46f), 0.55f),
                LabKit.Mat("Lab_WindowGlass", new Color(0.03f, 0.04f, 0.045f), 0.93f),
                LabKit.Mat("Lab_SignBack", new Color(0.05f, 0.055f, 0.06f), 0.4f),
                LabKit.Emis("Lab_SignLetter", new Color(0.75f, 0.88f, 1f), 4f),
                LabKit.Emis("Lab_SignLetterDim", new Color(0.75f, 0.88f, 1f), 0.15f),
                LabKit.Mat("Lab_Paper", new Color(0.8f, 0.78f, 0.72f), 0.2f),
                LabKit.Mat("Lab_RedPaint", new Color(0.45f, 0.04f, 0.03f), 0.45f),
                LabKit.Emis("Lab_ExitGreen", new Color(0.1f, 1f, 0.3f), 3f),
                LabKit.Emis("Lab_ExitWhite", new Color(0.85f, 1f, 0.9f), 4f),
                LabKit.Mat("Lab_SteelFrame", new Color(0.2f, 0.21f, 0.22f), 0.4f),
                LabKit.Mat("Lab_YellowPaint", new Color(0.75f, 0.55f, 0.05f), 0.35f),
                LabKit.Mat("Lab_Hazard", new Color(0.7f, 0.55f, 0.05f), 0.3f),
            };
            var mb = new LabKit.MeshBuild(mats.Length);
            float fo = -FaceOut; // facade plane z
            // double doors with wired windows, push bars, kick plates
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * 0.6f;
                mb.Box(0, new Vector3(x, 1.49f, z - 0.06f), new Vector3(1.16f, 2.96f, 0.07f), false);
                mb.Rect(3, new Vector3(x, 2.15f, z - 0.0965f), Vector3.back, Vector3.up, 0.34f, 0.55f);
                mb.Rect(3, new Vector3(x, 2.15f, z - 0.0235f), Vector3.forward, Vector3.up, 0.34f, 0.55f);
                mb.Box(2, new Vector3(x, 1.05f, z - 0.13f), new Vector3(0.8f, 0.05f, 0.05f), false);
                mb.Box(2, new Vector3(x, 1.05f, z + 0.01f), new Vector3(0.8f, 0.05f, 0.05f), false);
                mb.Rect(2, new Vector3(x, 0.16f, z - 0.097f), Vector3.back, Vector3.up, 1.08f, 0.3f);
            }
            // frame
            mb.Box(1, new Vector3(-1.28f, 1.5f, fo - 0.03f), new Vector3(0.16f, 3.0f, 0.06f), false);
            mb.Box(1, new Vector3(1.28f, 1.5f, fo - 0.03f), new Vector3(0.16f, 3.0f, 0.06f), false);
            mb.Box(1, new Vector3(0f, 3.06f, fo - 0.03f), new Vector3(2.72f, 0.12f, 0.06f), false);
            // canopy + tie rods + fascia
            mb.Box(11, new Vector3(0f, 3.4f, fo - 1.05f), new Vector3(5.6f, 0.2f, 2.1f), false);
            mb.Box(1, new Vector3(0f, 3.4f, fo - 2.12f), new Vector3(5.64f, 0.26f, 0.05f), false);
            for (int s = -1; s <= 1; s += 2)
                LabKit.Tube(mb, 2, new[] { new Vector3(s * 2.5f, 3.5f, fo - 2.0f), new Vector3(s * 2.5f, 4.55f, fo - 0.02f) }, 0.025f, 6);
            mb.Box(1, new Vector3(0f, 3.29f, fo - 1.3f), new Vector3(0.62f, 0.02f, 0.62f), false);
            // sign: "KESTREL LABS" (two dead letters)
            mb.Box(4, new Vector3(0f, 4.12f, fo - 0.04f), new Vector3(6.3f, 0.82f, 0.06f), false);
            string sign = "KESTREL LABS";
            float px = 0.075f, w = LabKit.TextWidth(sign, px);
            Vector3 tl = new Vector3(-w * 0.5f, 4.12f + 3.5f * px, fo - 0.07f);
            for (int k = 0; k < sign.Length; k++)
                LabKit.AddChar(mb, (k == 3 || k == 9) ? 6 : 5, sign[k], tl + Vector3.right * (k * 6f * px), Vector3.right, Vector3.up, Vector3.back, px, 0.03f);
            // AUTHORIZED PERSONNEL ONLY plate
            mb.Box(7, new Vector3(3.75f, 1.75f, fo - 0.01f), new Vector3(1.7f, 0.5f, 0.02f), false);
            LabKit.AddText(mb, 8, "AUTHORIZED", new Vector3(3.75f, 1.86f, fo - 0.02f), Vector3.right, Vector3.back, 0.018f, 0.004f);
            LabKit.AddText(mb, 8, "PERSONNEL ONLY", new Vector3(3.75f, 1.64f, fo - 0.02f), Vector3.right, Vector3.back, 0.018f, 0.004f);
            // biohazard warning plate left of the door
            mb.Box(12, new Vector3(-3.75f, 1.75f, fo - 0.01f), new Vector3(1.7f, 0.5f, 0.02f), false);
            LabKit.AddText(mb, 4, "DANGER", new Vector3(-3.75f, 1.86f, fo - 0.02f), Vector3.right, Vector3.back, 0.024f, 0.004f);
            LabKit.AddText(mb, 4, "BIOHAZARD", new Vector3(-3.75f, 1.63f, fo - 0.02f), Vector3.right, Vector3.back, 0.02f, 0.004f);
            // inside EXIT sign above the door
            mb.Box(9, new Vector3(0f, 3.35f, -Half + TOut * 0.5f + 0.05f), new Vector3(0.7f, 0.24f, 0.1f), false);
            LabKit.AddText(mb, 10, "EXIT", new Vector3(0f, 3.35f, -Half + TOut * 0.5f + 0.1f), Vector3.left, Vector3.forward, 0.028f, 0.004f);
            // bollards (hazard-striped) + hazard strip on the threshold apron
            for (int s = -1; s <= 1; s += 2)
            {
                LabKit.Cylinder(mb, 12, new Vector3(s * 2.6f, 0.5f, z - 2.0f), Quaternion.identity, 0.11f, 1.0f, 12);
                LabKit.Cylinder(mb, 1, new Vector3(s * 2.6f, 0.75f, z - 2.0f), Quaternion.identity, 0.113f, 0.12f, 12);
            }
            mb.Rect(13, new Vector3(0f, 0.045f, fo - 0.35f), Vector3.up, Vector3.forward, 2.6f, 0.3f);

            LabKit.MeshObject("Entrance", root, mb.ToMesh("Entrance"), mats, true);
            // canopy downlight glass (flickers with the lamp)
            var glass = Cube("EntranceLampGlass", root, new Vector3(0f, 3.265f, fo - 1.3f), new Vector3(0.5f, 0.03f, 0.5f),
                             LabKit.Emis("Lab_LampGlass", new Color(1f, 0.92f, 0.75f), 8f), Quaternion.identity);
            return glass.GetComponent<Renderer>();
        }

        // ---------------------------------------------------------------- lighting
        // lit tube on a lattice, but whole sections are dead (no light) so corridors fall into black between pools of light
        bool IsLightCell(int i, int j)
        {
            if (InRoom(i, j) || (i * 3 + j * 2) % 5 != 0) return false;
            if ((i == 5 && j == 0) || (i == 5 && j == 5)) return true;
            return (i * 5 + j * 7) % 3 != 0;
        }
        static readonly Vector2Int[] EmergencyCells = { new Vector2Int(1, 3), new Vector2Int(8, 2), new Vector2Int(2, 7), new Vector2Int(9, 8), new Vector2Int(6, 6), new Vector2Int(10, 4), new Vector2Int(3, 10) };

        void BuildLights()
        {
            var tubeLit = LabKit.Emis("Lab_TubeLit", new Color(0.85f, 0.93f, 1f), 6f);
            var fixtureMb = new LabKit.MeshBuild(2); // 0 housings, 1 dead diffusers
            var lightCells = new List<Vector2Int>();
            for (int j = 0; j < N; j++) for (int i = 0; i < N; i++) if (IsLightCell(i, j)) lightCells.Add(new Vector2Int(i, j));
            lightCells.Add(new Vector2Int(5, 8)); lightCells.Add(new Vector2Int(4, 10)); lightCells.Add(new Vector2Int(6, 10));

            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    bool alongZ = Open(i, j, 0) || Open(i, j, 2) || !(Open(i, j, 1) || Open(i, j, 3));
                    Vector3 c = CellCenter(i, j, Height - 0.045f);
                    Vector3 hs = alongZ ? new Vector3(0.32f, 0.08f, 1.3f) : new Vector3(1.3f, 0.08f, 0.32f);
                    fixtureMb.Box(0, c, hs, true);
                    bool lit = lightCells.Contains(new Vector2Int(i, j));
                    if (!lit) fixtureMb.Rect(1, c - Vector3.up * 0.041f, Vector3.down, alongZ ? Vector3.forward : Vector3.right, 0.24f, 1.22f);
                }
            LabKit.MeshObject("Fixtures", root, fixtureMb.ToMesh("Fixtures"), new[]
            {
                LabKit.Mat("Lab_DarkSteel", new Color(0.12f, 0.13f, 0.14f), 0.45f),
                LabKit.Emis("Lab_TubeOff", new Color(0.6f, 0.7f, 0.75f), 0.02f),
            }, false);

            for (int k = 0; k < lightCells.Count; k++)
            {
                var cl = lightCells[k];
                bool shadows = (cl.x == 5 && cl.y == 0) || (cl.x == 5 && cl.y == 5) || (cl.x == 5 && cl.y == 8);
                bool alongZ = Open(cl.x, cl.y, 0) || Open(cl.x, cl.y, 2) || !(Open(cl.x, cl.y, 1) || Open(cl.x, cl.y, 3));
                Vector3 p = CellCenter(cl.x, cl.y, Height - 0.045f);
                var tube = Cube("FluoTube", root, p - Vector3.up * 0.045f, alongZ ? new Vector3(0.24f, 0.012f, 1.22f) : new Vector3(1.22f, 0.012f, 0.24f), tubeLit, Quaternion.identity);
                var l = FlickerLight.MakeLight(root, p - Vector3.up * 0.35f, LightType.Point, new Color(0.88f, 1f, 0.95f), 520f, 6.5f, shadows, "Fluorescent");
                SetVolumetric(l, 0f);
                var fl = l.gameObject.AddComponent<FlickerLight>();
                fl.target = l; fl.fixture = tube.GetComponent<Renderer>(); fl.baseIntensity = 520f;
                fl.dropoutChance = (k % 3 == 0) ? 0.9f : (k % 3 == 1 ? 0.25f : 0.08f);
                fluorescents.Add(fl);
                if (k % 3 == 0) SFX.Loop("fluorescent_buzz", l.transform, 0.12f);
            }

            // red emergency lights (dark until power-on)
            Vector2Int[] alarmCells = { new Vector2Int(4, 8), new Vector2Int(6, 10), new Vector2Int(5, 3), new Vector2Int(1, 6), new Vector2Int(9, 6), new Vector2Int(5, 0) };
            var offMat = LabKit.Mat("Lab_RedPaint", new Color(0.3f, 0.03f, 0.02f), 0.5f);
            var baseMb = new LabKit.MeshBuild(1);
            for (int k = 0; k < alarmCells.Length; k++)
            {
                Vector3 p = CellCenter(alarmCells[k].x, alarmCells[k].y, Height - 0.3f) + new Vector3(1.2f, 0, 1.2f);
                baseMb.Box(0, p + Vector3.up * 0.27f, new Vector3(0.26f, 0.06f, 0.26f), false);
                LabKit.Cylinder(baseMb, 0, p + Vector3.up * 0.2f, Quaternion.identity, 0.03f, 0.1f, 8);
                var bulb = Cube("AlarmBulb", root, p + Vector3.up * 0.08f, new Vector3(0.2f, 0.16f, 0.2f), offMat, Quaternion.Euler(0f, 45f, 0f));
                alarmBulbs.Add(bulb.GetComponent<Renderer>());
                var l = FlickerLight.MakeLight(root, p - Vector3.up * 0.1f, LightType.Point, new Color(1f, 0.08f, 0.04f), 1500f, 10f, false, "AlarmLight");
                SetVolumetric(l, 0f);
                var ap = l.gameObject.AddComponent<AlarmPulse>(); ap.target = l; ap.phase = k * 0.17f;
                l.gameObject.SetActive(false);
                alarmLights.Add(l);
            }
            // always-on dim red emergency lights in the dead sections
            var redLit = LabKit.Emis("Lab_LedRed", new Color(1f, 0.08f, 0.05f), 6f);
            foreach (var ec in EmergencyCells)
            {
                Vector3 p = CellCenter(ec.x, ec.y, Height - 0.3f) + new Vector3(-1.2f, 0f, 1.2f);
                baseMb.Box(0, p + Vector3.up * 0.27f, new Vector3(0.26f, 0.06f, 0.26f), false);
                LabKit.Cylinder(baseMb, 0, p + Vector3.up * 0.2f, Quaternion.identity, 0.03f, 0.1f, 8);
                Cube("EmergencyBulb", root, p + Vector3.up * 0.08f, new Vector3(0.18f, 0.14f, 0.18f), redLit, Quaternion.Euler(0f, 45f, 0f));
                var l = FlickerLight.MakeLight(root, p - Vector3.up * 0.1f, LightType.Point, new Color(1f, 0.07f, 0.03f), 260f, 6f, false, "EmergencyRed");
                SetVolumetric(l, 0f);
                var ap = l.gameObject.AddComponent<AlarmPulse>(); ap.target = l; ap.baseIntensity = 260f; ap.speed = 0.6f; ap.phase = ec.x * 0.31f;
            }
            LabKit.MeshObject("AlarmFixtures", root, baseMb.ToMesh("AlarmFixtures"), new[] { LabKit.Mat("Lab_DarkSteel", new Color(0.12f, 0.13f, 0.14f), 0.45f) }, false);
        }
    }
}
