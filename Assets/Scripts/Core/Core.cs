// OWNER: lead (integration). Shared core contracts. Agents: DO NOT EDIT — request changes in HANDOFF/NOTES_<agent>.md
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DarkRoad
{
    public enum GamePhase { Boot, Cutscene, Driving, CarWrecked, Forest, Lab, Win, Dead }
    public enum ToolId { Fuse, Wrench }
    public enum LookMode { Forward, Left, Right, Back }

    /// Shared world constants. Lab at origin; road rings around it.
    public static class WorldLayout
    {
        public static readonly Vector3 LabCenter = Vector3.zero;
        public const float LabHalfSize = 22f;          // lab building footprint is 44 x 44 m, centered at origin
        public const float LabClearingRadius = 45f;    // no trees inside this
        public const float RingRadius = 230f;
        public const float RoadHalfWidth = 4.2f;       // 2 lanes
        public const float Stop1Fraction = 0.30f;      // fraction of RoadPath.Length
        public const float Stop2Fraction = 0.62f;
        public const int CarMaxHealth = 4;
    }

    /// Global references, filled by whoever creates the object.
    public static class GameRefs
    {
        public static RoadPath Road;            // World agent
        public static CarController Car;        // Car agent
        public static DriverView Driver;        // Car agent
        public static ChaseGhost ChaseGhost;    // Ghost agent
        public static PlayerOnFoot Player;      // OnFoot agent
        public static BlindGhost BlindGhost;    // OnFoot agent
        public static LabMaze Lab;              // Lab agent
        public static Camera MainCamera;        // whoever owns the active view sets this
    }

    /// Anything that can be hit by the gun. Ghost colliders implement this.
    public interface IShootable { void OnShot(RaycastHit hit, int damage); }

    /// Sound-based sensing for the blind ghost.
    public static class NoiseSystem
    {
        public static event Action<Vector3, float> OnNoise; // position, radius in meters
        public static float LastPlayerNoise01;               // for HUD meter (0..1), decays
        public static void Emit(Vector3 pos, float radius, bool fromPlayer = true)
        {
            if (fromPlayer) LastPlayerNoise01 = Mathf.Max(LastPlayerNoise01, Mathf.Clamp01(radius / 25f));
            OnNoise?.Invoke(pos, radius);
        }
        public static void Tick(float dt) { LastPlayerNoise01 = Mathf.MoveTowards(LastPlayerNoise01, 0f, dt * 0.8f); }
    }

    /// Proximity hold-to-interact. Player on foot and the parked car both use FindNearest.
    public class Interactable : MonoBehaviour
    {
        public static readonly List<Interactable> All = new List<Interactable>();
        public string prompt = "Hold F";
        public float radius = 2.5f;
        public float holdSeconds = 2f;
        public float noisePerSecond = 0f;          // e.g. squeaky valve
        public bool usableFromCar = false;          // tool stops: true
        public Func<bool> canUse;                   // optional gate (e.g. needs a tool)
        public string lockedPrompt = "";            // shown when canUse returns false
        public Action onComplete;
        public bool singleUse = true;
        [NonSerialized] public bool used;

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        public bool Usable => !(singleUse && used) && (canUse == null || canUse());

        public void Complete() { used = true; onComplete?.Invoke(); }

        public static Interactable FindNearest(Vector3 pos, bool fromCar)
        {
            Interactable best = null; float bestD = float.MaxValue;
            foreach (var i in All)
            {
                if (i == null || (i.singleUse && i.used)) continue;
                if (fromCar && !i.usableFromCar) continue;
                float d = Vector3.Distance(pos, i.transform.position);
                if (d < i.radius && d < bestD) { best = i; bestD = d; }
            }
            return best;
        }
    }

    /// Game state machine + inventory + car health + checkpoints.
    public class GameManager : MonoBehaviour
    {
        public static GameManager I;
        public GamePhase Phase { get; private set; } = GamePhase.Boot;
        public event Action<GamePhase> OnPhaseChanged;
        public event Action<ToolId> OnToolCollected;
        public event Action<int> OnCarDamaged;      // new health
        public event Action<string> OnObjectiveChanged;
        public event Action OnRespawn;

        public readonly HashSet<ToolId> Tools = new HashSet<ToolId>();
        public int CarHealth { get; private set; } = WorldLayout.CarMaxHealth;
        public string Objective { get; private set; } = "";
        public Vector3 ObjectiveTarget;             // compass target
        public int Score, Combo;

        Vector3 cpPos; Quaternion cpRot; GamePhase cpPhase = GamePhase.Forest;

        void Awake() { I = this; }
        void Update()
        {
            NoiseSystem.Tick(Time.deltaTime);
            if (Input.GetKeyDown(KeyCode.F12)) ScreenCapture.CaptureScreenshot("Screenshot_" + DateTime.Now.ToString("HHmmss") + ".png");
        }

        public void SetPhase(GamePhase p)
        {
            if (Phase == p) return;
            Phase = p;
            Debug.Log("[DarkRoad] Phase -> " + p);
            OnPhaseChanged?.Invoke(p);
        }

        public bool HasTool(ToolId t) => Tools.Contains(t);
        public void GiveTool(ToolId t)
        {
            if (Tools.Add(t)) { OnToolCollected?.Invoke(t); HUD.ShowSubtitle("Got the " + t.ToString().ToUpper() + ".", 3f); }
            RefreshObjective();
        }

        public void DamageCar(int amount, string reason)
        {
            if (Phase != GamePhase.Driving || CarHealth <= 0) return;
            CarHealth = Mathf.Max(0, CarHealth - amount);
            Combo = 0;
            Debug.Log($"[DarkRoad] Car damaged ({reason}) -> {CarHealth}");
            OnCarDamaged?.Invoke(CarHealth);
            if (CarHealth <= 0) StartCoroutine(WreckSequence());
        }

        System.Collections.IEnumerator WreckSequence()
        {
            SetPhase(GamePhase.CarWrecked);
            HUD.ShowSubtitle("The engine's dead... It can't see me. It HEARS me. Into the trees. Slowly.", 5f);
            if (GameRefs.Car) GameRefs.Car.Kill();
            yield return new WaitForSeconds(3.5f);
            HUD.FadeTo(1f, 1f);
            yield return new WaitForSeconds(1.1f);
            var car = GameRefs.Car ? GameRefs.Car.transform : null;
            Vector3 pos = car ? car.position + car.right * 3.5f : Vector3.zero;
            // step off the road toward the lab side
            Quaternion rot = Quaternion.LookRotation(Flat(WorldLayout.LabCenter - pos));
            EnterOnFoot(pos, rot, GamePhase.Forest);
            HUD.FadeTo(0f, 1.5f);
        }

        /// Switch from car to on-foot (forest or lab). Spawns the player and the blind ghost.
        public void EnterOnFoot(Vector3 pos, Quaternion rot, GamePhase phase)
        {
            if (GameRefs.Driver) GameRefs.Driver.SetActive(false);
            if (GameRefs.ChaseGhost) GameRefs.ChaseGhost.gameObject.SetActive(false);
            PlayerOnFoot.Spawn(pos, rot);
            Vector3 ghostPos = phase == GamePhase.Lab && GameRefs.Lab ? GameRefs.Lab.GhostSpawnPoint : pos - rot * Vector3.forward * 35f;
            BlindGhost.Spawn(ghostPos);
            SetCheckpoint(pos, rot, phase);
            SetPhase(phase);
            RefreshObjective();
        }

        public void SetCheckpoint(Vector3 pos, Quaternion rot, GamePhase phase) { cpPos = pos; cpRot = rot; cpPhase = phase; }

        public void PlayerCaught()
        {
            if (Phase == GamePhase.Dead || Phase == GamePhase.Win) return;
            StartCoroutine(DeathSequence());
        }

        System.Collections.IEnumerator DeathSequence()
        {
            SetPhase(GamePhase.Dead);
            SFX.Play2D("ghost_shriek", 1f);
            HUD.Flash(new Color(0.6f, 0, 0, 1), 0.6f);
            HUD.ShowSubtitle("IT FOUND YOU.", 2.5f);
            yield return new WaitForSeconds(1.2f);
            HUD.FadeTo(1f, 0.8f);
            yield return new WaitForSeconds(1.5f);
            if (GameRefs.Player) GameRefs.Player.Teleport(cpPos, cpRot);
            if (GameRefs.BlindGhost)
            {
                Vector3 gp = cpPhase == GamePhase.Lab && GameRefs.Lab ? GameRefs.Lab.GhostSpawnPoint : cpPos - cpRot * Vector3.forward * 40f;
                GameRefs.BlindGhost.ResetTo(gp);
            }
            SetPhase(cpPhase);
            OnRespawn?.Invoke();
            HUD.FadeTo(0f, 1.2f);
        }

        public void Win()
        {
            if (Phase == GamePhase.Win) return;
            SetPhase(GamePhase.Win);
        }

        public void SetObjective(string text, Vector3 target)
        {
            Objective = text; ObjectiveTarget = target;
            OnObjectiveChanged?.Invoke(text);
        }

        /// Picks the right objective text from state. Stops/lab register their positions via StopPositions/LabEntrance.
        public static Vector3[] StopPositions = new Vector3[2];
        public static Vector3 LabEntrance;
        public void RefreshObjective()
        {
            bool fuse = HasTool(ToolId.Fuse), wrench = HasTool(ToolId.Wrench);
            if (Phase == GamePhase.Lab)
            {
                SetObjective(fuse && wrench ? "Reach the Containment Room at the heart of the lab" : "You are missing tools... go back out", GameRefs.Lab ? GameRefs.Lab.ContainmentRoomCenter : Vector3.zero);
                return;
            }
            if (!fuse) SetObjective("Get the FUSE at the old gas station", StopPositions[0]);
            else if (!wrench) SetObjective("Get the WRENCH at the ranger station", StopPositions[1]);
            else SetObjective("Get to the LAB", LabEntrance);
        }

        public static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude < 1e-4f ? Vector3.forward : v.normalized; }
    }
}
