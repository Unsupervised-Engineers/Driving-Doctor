// OWNER: Lab agent
// Core of the lab: maze generation, public gameplay API, A*. Visuals live in the partial files
// LabShell.cs (walls/floor/ceiling/entrance/lights) and LabDressing.cs (interior props + exterior compound).
using System.Collections.Generic;
using UnityEngine;

namespace DarkRoad
{
    /// Lab building (44x44 m at origin) with an 11x11 maze of 4 m cells, entry hall (row 0) and Containment Room (north).
    public partial class LabMaze : MonoBehaviour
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
        // copy of the rendered walls (before the pathfinding-only chamber walls are added)
        bool[,] gH, gV;

        readonly List<Light> alarmLights = new List<Light>();
        readonly List<Renderer> alarmBulbs = new List<Renderer>();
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
            lab.Safe("interior volume", lab.BuildInteriorVolume);
            lab.Safe("interior dressing", lab.DressInterior);
            lab.Safe("exterior compound", lab.BuildExterior);
            return lab;
        }

        // Indoors the sky ambient probe lights every wall evenly (blue wash). A global volume, weighted in only while the
        // main camera is inside the building, cuts indirect diffuse + sky reflections so only practical lights read.
        UnityEngine.Rendering.Volume interiorVolume;

        void BuildInteriorVolume()
        {
            var go = new GameObject("InteriorVolume");
            go.transform.SetParent(root, false);
            interiorVolume = go.AddComponent<UnityEngine.Rendering.Volume>();
            interiorVolume.isGlobal = true;
            interiorVolume.priority = 50f;
            interiorVolume.weight = 0f;
            var prof = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
            var ilc = prof.Add<UnityEngine.Rendering.HighDefinition.IndirectLightingController>(true);
            ilc.indirectDiffuseLightingMultiplier.Override(0.1f);
            ilc.reflectionLightingMultiplier.Override(0.3f);
            interiorVolume.sharedProfile = prof;
        }

        void LateUpdate()
        {
            if (interiorVolume == null) return;
            var cam = GameRefs.MainCamera != null ? GameRefs.MainCamera : Camera.main;
            if (cam == null || !cam.isActiveAndEnabled) cam = Camera.main;
            float target = cam != null && Mathf.Abs(cam.transform.position.x) < Half - 0.3f && Mathf.Abs(cam.transform.position.z) < Half - 0.3f
                           && cam.transform.position.y < Height ? 1f : 0f;
            interiorVolume.weight = Mathf.MoveTowards(interiorVolume.weight, target, Time.deltaTime * 4f);
        }

        void Safe(string what, System.Action a)
        {
            try { a(); }
            catch (System.Exception e) { Debug.LogWarning("[LabMaze] " + what + " failed: " + e); }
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
            // always reachable: open south-center into the room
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

        // ---------------------------------------------------------------- on-foot entry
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

        // ---------------------------------------------------------------- power / strobe
        public void PowerOn()
        {
            if (Powered) return;
            Powered = true;
            foreach (var l in alarmLights) if (l) l.gameObject.SetActive(true);
            var lit = LabKit.Emis("Lab_LedRed", new Color(1f, 0.08f, 0.05f), 6f);
            foreach (var r in alarmBulbs) if (r) r.sharedMaterial = lit;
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
