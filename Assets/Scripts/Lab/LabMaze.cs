// OWNER: Lab agent
using System.Collections.Generic;
using UnityEngine;

namespace DarkRoad
{
    /// Lab building (44x44 m at origin) with an 11x11 maze of 4 m cells, entry hall (row 0) and Containment Room (north).
    public class LabMaze : MonoBehaviour
    {
        public const int N = 11;
        public const float Cell = 4f;
        public const float Height = 4f;
        public const float Half = WorldLayout.LabHalfSize; // 22
        public const int Seed = 1337;
        public const int EntranceCol = 5;
        // Containment room cells: i 4..6, j 8..10. Chamber = cell (5,9).
        public const int RoomI0 = 4, RoomI1 = 6, RoomJ0 = 8, RoomJ1 = 10;
        public const int ChamberI = 5, ChamberJ = 9;

        public Vector3 GhostSpawnPoint { get; private set; }
        public Vector3 ContainmentRoomCenter { get; private set; }
        public Vector3 EntranceInside { get; private set; }
        public Quaternion EntranceRot { get; private set; }
        public Vector3 ChamberCenter { get; private set; }
        public bool Powered { get; private set; }

        // hWall[i, j]: wall on the south edge of cell (i, j); j in 0..N (j==N is the north boundary).
        // vWall[i, j]: wall on the west edge of cell (i, j); i in 0..N (i==N is the east boundary).
        bool[,] hWall = new bool[N, N + 1];
        bool[,] vWall = new bool[N + 1, N];

        readonly List<Light> alarmLights = new List<Light>();
        readonly List<FlickerLight> fluorescents = new List<FlickerLight>();
        Transform root;
        AudioSource alarmLoop;

        public static LabMaze Build()
        {
            var go = new GameObject("Lab");
            go.transform.position = WorldLayout.LabCenter;
            var lab = go.AddComponent<LabMaze>();
            lab.root = go.transform;
            lab.Generate();
            lab.BuildGeometry();
            lab.BuildLights();
            lab.BuildEntrance();
            GameRefs.Lab = lab;
            var task = go.AddComponent<LabTask>();
            task.Setup(lab);
            return lab;
        }

        // ---------------------------------------------------------------- grid helpers
        public static Vector3 CellCenter(int i, int j, float y = 0f) => new Vector3(-Half + Cell * 0.5f + Cell * i, y, -Half + Cell * 0.5f + Cell * j);
        public static void CellOf(Vector3 p, out int i, out int j)
        {
            i = Mathf.Clamp(Mathf.FloorToInt((p.x + Half) / Cell), 0, N - 1);
            j = Mathf.Clamp(Mathf.FloorToInt((p.z + Half) / Cell), 0, N - 1);
        }
        static bool InRoom(int i, int j) => i >= RoomI0 && i <= RoomI1 && j >= RoomJ0 && j <= RoomJ1;
        static bool InHall(int i, int j) => j == 0 && i >= 3 && i <= 7;

        static readonly int[] DI = { 0, 1, 0, -1 };
        static readonly int[] DJ = { 1, 0, -1, 0 };

        /// Can move from (i,j) in direction d (0=N,1=E,2=S,3=W)?
        public bool Open(int i, int j, int d)
        {
            int ni = i + DI[d], nj = j + DJ[d];
            if (ni < 0 || nj < 0 || ni >= N || nj >= N) return false;
            switch (d)
            {
                case 0: return !hWall[i, j + 1];
                case 1: return !vWall[i + 1, j];
                case 2: return !hWall[i, j];
                default: return !vWall[i, j];
            }
        }
        void SetWall(int i, int j, int d, bool v)
        {
            switch (d)
            {
                case 0: hWall[i, j + 1] = v; break;
                case 1: vWall[i + 1, j] = v; break;
                case 2: hWall[i, j] = v; break;
                default: vWall[i, j] = v; break;
            }
        }

        // ---------------------------------------------------------------- generation
        void Generate()
        {
            for (int i = 0; i < N; i++) for (int j = 0; j <= N; j++) hWall[i, j] = true;
            for (int i = 0; i <= N; i++) for (int j = 0; j < N; j++) vWall[i, j] = true;

            var rng = new System.Random(Seed);
            var visited = new bool[N, N];
            var stack = new Stack<Vector2Int>();
            stack.Push(new Vector2Int(EntranceCol, 0));
            visited[EntranceCol, 0] = true;
            var dirs = new List<int>(4);
            while (stack.Count > 0)
            {
                var c = stack.Peek();
                dirs.Clear();
                for (int d = 0; d < 4; d++)
                {
                    int ni = c.x + DI[d], nj = c.y + DJ[d];
                    if (ni >= 0 && nj >= 0 && ni < N && nj < N && !visited[ni, nj]) dirs.Add(d);
                }
                if (dirs.Count == 0) { stack.Pop(); continue; }
                int dd = dirs[rng.Next(dirs.Count)];
                SetWall(c.x, c.y, dd, false);
                var n = new Vector2Int(c.x + DI[dd], c.y + DJ[dd]);
                visited[n.x, n.y] = true;
                stack.Push(n);
            }
            // ~10% extra openings for loops (interior walls only)
            for (int i = 0; i < N; i++)
                for (int j = 1; j < N; j++)
                    if (hWall[i, j] && rng.NextDouble() < 0.10) hWall[i, j] = false;
            for (int i = 1; i < N; i++)
                for (int j = 0; j < N; j++)
                    if (vWall[i, j] && rng.NextDouble() < 0.10) vWall[i, j] = false;

            // entry hall: open row 0 cells 3..7 into one corridor
            for (int i = 3; i < 7; i++) vWall[i + 1, 0] = false;
            // containment room: merge 3x3
            for (int i = RoomI0; i <= RoomI1; i++)
                for (int j = RoomJ0; j <= RoomJ1; j++)
                {
                    if (i < RoomI1) vWall[i + 1, j] = false;
                    if (j < RoomJ1) hWall[i, j + 1] = false;
                }
            // keep the room fairly enclosed: at most the openings the maze gave on its south side + one west + one east
            // (just make sure it's reachable: always open south-center into the room)
            hWall[5, RoomJ0] = false;
            // entrance gap in the south boundary
            hWall[EntranceCol, 0] = false;

            // spawn points
            EntranceInside = CellCenter(EntranceCol, 0, 1.0f) + Vector3.forward * 0.5f;
            EntranceRot = Quaternion.LookRotation(Vector3.forward);
            ContainmentRoomCenter = CellCenter(5, 9, 0f);
            ChamberCenter = ContainmentRoomCenter;
            GameManager.LabEntrance = new Vector3(0f, 0f, -Half - 3f);

            // ghost spawn: farthest dead-end (BFS from entrance), not in room/hall
            var dist = BFS(EntranceCol, 0);
            int bi = 0, bj = N - 1, best = -1;
            for (int i = 0; i < N; i++)
                for (int j = 0; j < N; j++)
                {
                    if (InRoom(i, j) || InHall(i, j) || dist[i, j] < 0) continue;
                    int open = 0; for (int d = 0; d < 4; d++) if (Open(i, j, d)) open++;
                    int score = dist[i, j] + (open == 1 ? 1000 : 0);
                    if (score > best) { best = score; bi = i; bj = j; }
                }
            GhostSpawnPoint = CellCenter(bi, bj, 0.1f);
        }

        int[,] BFS(int si, int sj)
        {
            var dist = new int[N, N];
            for (int i = 0; i < N; i++) for (int j = 0; j < N; j++) dist[i, j] = -1;
            var q = new Queue<Vector2Int>();
            q.Enqueue(new Vector2Int(si, sj)); dist[si, sj] = 0;
            while (q.Count > 0)
            {
                var c = q.Dequeue();
                for (int d = 0; d < 4; d++)
                {
                    if (!Open(c.x, c.y, d)) continue;
                    int ni = c.x + DI[d], nj = c.y + DJ[d];
                    if (dist[ni, nj] >= 0) continue;
                    dist[ni, nj] = dist[c.x, c.y] + 1;
                    q.Enqueue(new Vector2Int(ni, nj));
                }
            }
            return dist;
        }

        // ---------------------------------------------------------------- geometry
        GameObject Box(string name, Vector3 center, Vector3 size, Material m, bool collider = true, Transform parent = null)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name;
            g.transform.SetParent(parent ? parent : root, false);
            g.transform.position = center;
            g.transform.localScale = size;
            if (m) g.GetComponent<Renderer>().sharedMaterial = m;
            if (!collider) Destroy(g.GetComponent<Collider>());
            return g;
        }

        void BuildGeometry()
        {
            var wallMat = Mats.Get("LabWall");
            var floorMat = Mats.Get("LabFloor");
            var ceilMat = Mats.Get("Concrete");
            Box("LabFloor", new Vector3(0, -0.15f, 0), new Vector3(Half * 2 + 1f, 0.3f, Half * 2 + 1f), floorMat);
            Box("LabCeiling", new Vector3(0, Height + 0.15f, 0), new Vector3(Half * 2 + 1f, 0.3f, Half * 2 + 1f), ceilMat);
            // roof parapet / dark slab on top so it reads as a building from outside
            Box("LabRoof", new Vector3(0, Height + 0.5f, 0), new Vector3(Half * 2 + 1.2f, 0.4f, Half * 2 + 1.2f), ceilMat, false);

            var walls = new GameObject("Walls").transform; walls.SetParent(root, false);
            const float t = 0.3f, tOuter = 0.6f;
            // horizontal lines (constant z), merge consecutive segments
            for (int j = 0; j <= N; j++)
            {
                float z = -Half + Cell * j;
                bool outer = j == 0 || j == N;
                int i = 0;
                while (i < N)
                {
                    if (!hWall[i, j]) { i++; continue; }
                    int s = i;
                    while (i < N && hWall[i, j]) i++;
                    float x0 = -Half + Cell * s, x1 = -Half + Cell * i;
                    float th = outer ? tOuter : t;
                    Box("WallH", new Vector3((x0 + x1) * 0.5f, Height * 0.5f, z), new Vector3(x1 - x0 + th, Height, th), wallMat, true, walls);
                }
            }
            for (int i = 0; i <= N; i++)
            {
                float x = -Half + Cell * i;
                bool outer = i == 0 || i == N;
                int j = 0;
                while (j < N)
                {
                    if (!vWall[i, j]) { j++; continue; }
                    int s = j;
                    while (j < N && vWall[i, j]) j++;
                    float z0 = -Half + Cell * s, z1 = -Half + Cell * j;
                    float th = outer ? tOuter : t;
                    Box("WallV", new Vector3(x, Height * 0.5f, (z0 + z1) * 0.5f), new Vector3(th, Height, z1 - z0 + th), wallMat, true, walls);
                }
            }
            // Pathfinding-only walls around the chamber (cell 5,9): only open from the south (5,8).
            // Set AFTER geometry so they are not rendered (LabTask builds the glass chamber).
            hWall[ChamberI, ChamberJ + 1] = true; // north
            vWall[ChamberI, ChamberJ] = true;     // west
            vWall[ChamberI + 1, ChamberJ] = true; // east
        }


        void BuildEntrance()
        {
            float z = -Half;
            var frameMat = Mats.Get("RustyMetal");
            float doorH = 3f;
            // lintel above the door gap (gap spans x -2..2)
            Box("DoorLintel", new Vector3(0, doorH + (Height - doorH) * 0.5f, z), new Vector3(Cell, Height - doorH, 0.6f), Mats.Get("LabWall"));
            // side gaps between door (2.4 m wide) and cell edges
            Box("DoorSideL", new Vector3(-1.6f, doorH * 0.5f, z), new Vector3(0.8f, doorH, 0.6f), Mats.Get("LabWall"));
            Box("DoorSideR", new Vector3(1.6f, doorH * 0.5f, z), new Vector3(0.8f, doorH, 0.6f), Mats.Get("LabWall"));
            // frame
            Box("DoorFrameL", new Vector3(-1.25f, doorH * 0.5f, z - 0.35f), new Vector3(0.15f, doorH, 0.15f), frameMat, false);
            Box("DoorFrameR", new Vector3(1.25f, doorH * 0.5f, z - 0.35f), new Vector3(0.15f, doorH, 0.15f), frameMat, false);
            Box("DoorFrameT", new Vector3(0, doorH, z - 0.35f), new Vector3(2.65f, 0.15f, 0.15f), frameMat, false);
            // the door itself (closed; Interactable teleports inside)
            var door = Box("LabDoor", new Vector3(0, doorH * 0.5f, z - 0.05f), new Vector3(2.4f, doorH, 0.12f), frameMat);
            // lit sign
            Box("LabSign", new Vector3(0, 3.5f, z - 0.4f), new Vector3(3.6f, 0.6f, 0.08f), Mats.Emissive(new Color(0.9f, 0.95f, 1f), 3f), false);
            Box("LabSignStripe", new Vector3(0, 3.5f, z - 0.45f), new Vector3(3.2f, 0.12f, 0.02f), Mats.Emissive(new Color(0.8f, 0.05f, 0.03f), 6f), false);
            var lamp = FlickerLight.MakeLight(root, new Vector3(0, 3.9f, z - 1.2f), LightType.Spot, new Color(0.85f, 0.9f, 1f), 1500f, 12f, true, "EntranceLamp");
            lamp.transform.rotation = Quaternion.Euler(70f, 0f, 0f);
            var fl = lamp.gameObject.AddComponent<FlickerLight>(); fl.target = lamp; fl.baseIntensity = 1500f; fl.dropoutChance = 0.08f;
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

        void EnterOnFoot()
        {
            var gm = GameManager.I;
            if (gm == null || gm.Phase != GamePhase.Forest) return;
            SFX.Play("door_open", new Vector3(0, 1.5f, -Half), 1f);
            gm.SetPhase(GamePhase.Lab);
            if (GameRefs.Player) GameRefs.Player.Teleport(EntranceInside, EntranceRot);
            GameRefs.BlindGhost?.ResetTo(GhostSpawnPoint);
            gm.SetCheckpoint(EntranceInside, EntranceRot, GamePhase.Lab);
            gm.RefreshObjective();
            HUD.ShowSubtitle("Inside. Don't make a sound.", 3f);
        }

        // ---------------------------------------------------------------- lighting
        void BuildLights()
        {
            var tubeMat = Mats.Emissive(new Color(0.85f, 0.95f, 1f), 4f);
            Vector2Int[] cells =
            {
                new Vector2Int(5, 0),                                                    // entry hall (shadows)
                new Vector2Int(1, 2), new Vector2Int(5, 2), new Vector2Int(9, 2),
                new Vector2Int(2, 5), new Vector2Int(5, 5), new Vector2Int(8, 5),
                new Vector2Int(1, 8), new Vector2Int(9, 8), new Vector2Int(2, 10), new Vector2Int(9, 10),
                new Vector2Int(5, 8),                                                    // containment room (shadows)
            };
            for (int k = 0; k < cells.Length; k++)
            {
                var c = cells[k];
                bool shadows = k == 0 || k == 5 || k == cells.Length - 1;
                Vector3 p = CellCenter(c.x, c.y, Height - 0.15f);
                var tube = Box("FluoTube", p, new Vector3(0.25f, 0.06f, 1.4f), tubeMat, false);
                var l = FlickerLight.MakeLight(root, p - Vector3.up * 0.2f, LightType.Point, new Color(0.8f, 0.92f, 1f), 600f, 7f, shadows, "Fluorescent");
                var fl = l.gameObject.AddComponent<FlickerLight>();
                fl.target = l; fl.fixture = tube.GetComponent<Renderer>(); fl.baseIntensity = 600f;
                fl.dropoutChance = (k % 3 == 0) ? 0.5f : 0.12f;
                fluorescents.Add(fl);
                if (k % 3 == 0) SFX.Loop("fluorescent_buzz", l.transform, 0.12f);
            }
            // red alarm lights (off until power-on)
            Vector2Int[] alarmCells = { new Vector2Int(4, 8), new Vector2Int(6, 10), new Vector2Int(5, 3), new Vector2Int(1, 6), new Vector2Int(9, 6), new Vector2Int(5, 0) };
            var redMat = Mats.Emissive(new Color(1f, 0.05f, 0.02f), 6f);
            for (int k = 0; k < alarmCells.Length; k++)
            {
                Vector3 p = CellCenter(alarmCells[k].x, alarmCells[k].y, Height - 0.3f) + new Vector3(1.2f, 0, 1.2f);
                Box("AlarmBulb", p + Vector3.up * 0.1f, new Vector3(0.25f, 0.2f, 0.25f), redMat, false);
                var l = FlickerLight.MakeLight(root, p, LightType.Point, new Color(1f, 0.08f, 0.04f), 1500f, 10f, false, "AlarmLight");
                var ap = l.gameObject.AddComponent<AlarmPulse>(); ap.target = l; ap.phase = k * 0.17f;
                l.gameObject.SetActive(false);
                alarmLights.Add(l);
            }
        }

        public void PowerOn()
        {
            if (Powered) return;
            Powered = true;
            foreach (var l in alarmLights) if (l) l.gameObject.SetActive(true);
            alarmLoop = SFX.Loop("alarm", alarmLights.Count > 0 && alarmLights[0] ? alarmLights[0].transform : transform, 0.35f);
            SFX.Play("metal_clank", ContainmentRoomCenter, 1f);
        }

        public void SetStrobe(bool on)
        {
            foreach (var f in fluorescents) if (f) f.strobe = on;
        }

        // ---------------------------------------------------------------- queries
        public bool Contains(Vector3 p)
        {
            return Mathf.Abs(p.x - WorldLayout.LabCenter.x) < Half && Mathf.Abs(p.z - WorldLayout.LabCenter.z) < Half
                && p.y < Height + 0.2f && p.y > -2f;
        }

        // A* scratch (no allocs per call except path list growth)
        readonly int[] gScore = new int[N * N];
        readonly int[] cameFrom = new int[N * N];
        readonly bool[] closed = new bool[N * N];
        readonly List<int> openList = new List<int>(N * N);
        readonly List<int> tmp = new List<int>(N * N);

        public bool FindPath(Vector3 from, Vector3 to, List<Vector3> path)
        {
            if (path == null) return false;
            path.Clear();
            CellOf(from, out int si, out int sj);
            CellOf(to, out int ti, out int tj);
            int start = si + sj * N, goal = ti + tj * N;
            for (int k = 0; k < N * N; k++) { gScore[k] = int.MaxValue; cameFrom[k] = -1; closed[k] = false; }
            openList.Clear();
            gScore[start] = 0; openList.Add(start);
            bool found = false;
            while (openList.Count > 0)
            {
                int bestIdx = 0, bestF = int.MaxValue;
                for (int k = 0; k < openList.Count; k++)
                {
                    int c = openList[k];
                    int f = gScore[c] + Mathf.Abs(c % N - ti) + Mathf.Abs(c / N - tj);
                    if (f < bestF) { bestF = f; bestIdx = k; }
                }
                int cur = openList[bestIdx];
                openList.RemoveAt(bestIdx);
                if (cur == goal) { found = true; break; }
                if (closed[cur]) continue;
                closed[cur] = true;
                int ci = cur % N, cj = cur / N;
                for (int d = 0; d < 4; d++)
                {
                    if (!Open(ci, cj, d)) continue;
                    int nb = (ci + DI[d]) + (cj + DJ[d]) * N;
                    if (closed[nb]) continue;
                    int g = gScore[cur] + 1;
                    if (g < gScore[nb]) { gScore[nb] = g; cameFrom[nb] = cur; openList.Add(nb); }
                }
            }
            if (!found) return false;
            tmp.Clear();
            for (int c = goal; c != -1; c = cameFrom[c]) tmp.Add(c);
            float y = from.y;
            for (int k = tmp.Count - 2; k >= 0; k--) // skip the start cell
            {
                int c = tmp[k];
                path.Add(CellCenter(c % N, c / N, y));
            }
            Vector3 end = to; end.y = y;
            if (path.Count == 0 || (path[path.Count - 1] - end).sqrMagnitude > 0.01f) path.Add(end);
            return true;
        }
    }
}
