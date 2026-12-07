// OWNER: Ghost agent. Schedules chase-ghost attacks; handles damage + rewards.
using UnityEngine;

namespace DarkRoad
{
    public class AttackDirector : MonoBehaviour
    {
        public float minInterval = 7f, maxInterval = 14f;   // interval ramps max -> min with difficulty
        public float firstDelay = 10f;                      // no attacks during the first seconds of Driving
        public float sabotageChance = 0.2f;
        public float maxBiasWait = 3f;                      // wait up to this long for a curve/hazard ahead
        public float maxStartGap = 45f;                     // outrunning the ghost prevents attacks

        public float Difficulty { get; private set; }       // 0..1 by distance travelled

        ChaseGhost ghost;
        float nextAttack = float.MaxValue;
        float maxS;
        int attacks;
        LookMode lastSide = LookMode.Forward;

        public void Init(ChaseGhost g) { ghost = g; }

        /// Called by the ghost whenever Driving (re)starts.
        public void ResetSchedule() { nextAttack = Time.time + firstDelay + Random.Range(0f, 3f); }

        /// Called by the ghost when an attack / sabotage is fully over.
        public void OnAttackEnded() { Schedule(InStopBay()); }

        void Schedule(bool parked)
        {
            float iv = Mathf.Lerp(maxInterval, minInterval, Difficulty) * Random.Range(0.85f, 1.15f);
            if (parked) iv *= 1.8f;
            nextAttack = Time.time + iv;
        }

        void Update()
        {
            var gm = GameManager.I;
            if (ghost == null || gm == null || gm.Phase != GamePhase.Driving || ghost.CutsceneMode) return;
            var road = GameRefs.Road; var car = GameRefs.Car;
            if (road == null || car == null) return;

            float carS = ghost.CarS;
            maxS = Mathf.Max(maxS, carS);
            Difficulty = Mathf.Clamp01(maxS / Mathf.Max(1f, road.Length * 0.85f));

            if (ghost.DrivingTime < firstDelay) return;
            if (ghost.Current != ChaseGhost.State.Stalk) return;
            if (Time.time < nextAttack) return;

            bool parked = InStopBay();
            if (parked && Random.value < 0.5f) { nextAttack = Time.time + 3f; return; } // less pressure while parked
            bool mean = DangerAhead(road, carS);
            if (!mean && Time.time - nextAttack < maxBiasWait) return;      // wait for a curve/hazard a bit
            if (ghost.Gap > maxStartGap) { nextAttack = Time.time + 1.5f; return; }

            bool started;
            if (!parked && attacks > 0 && car.SpeedKmh > 25f && Random.value < sabotageChance)
                started = ghost.BeginSabotage();
            else
            {
                LookMode side;
                do { int r = Random.Range(0, 3); side = r == 0 ? LookMode.Left : r == 1 ? LookMode.Right : LookMode.Back; }
                while (side == lastSide && Random.value < 0.6f);
                lastSide = side;
                float tele = Mathf.Lerp(2.2f, 1.2f, Difficulty) * (parked ? 1.3f : 1f);
                float window = Mathf.Lerp(2.0f, 1.3f, Difficulty) * (parked ? 1.2f : 1f);
                started = ghost.BeginAttack(side, tele, window);
            }
            if (started) { attacks++; nextAttack = float.MaxValue; } // rescheduled in OnAttackEnded
            else nextAttack = Time.time + 1f;
        }

        bool DangerAhead(RoadPath road, float carS)
        {
            float L = road.Length;
            for (float d = 35f; d <= 95f; d += 10f)
            {
                float s = carS + d; if (s > L) break;
                if (Mathf.Abs(road.Curvature(s)) > 1f / 90f) return true;
            }
            return HazardSpawner.AnyHazardBetween(carS + 35f, carS + 110f);
        }

        public static bool InStopBay()
        {
            var car = GameRefs.Car; if (car == null) return false;
            if (car.SpeedKmh > 8f) return false;
            Vector3 p = car.transform.position;
            foreach (var sp in GameManager.StopPositions)
                if (sp != Vector3.zero && (sp - p).sqrMagnitude < 28f * 28f) return true;
            return false;
        }

        // ------------------------------------------------------------------ outcomes
        public void OnLungeConnect(ChaseGhost g)
        {
            HitCar("ghost lunge", 1f);
        }

        public void OnLatchFail(ChaseGhost g)
        {
            HitCar("ghost latch", 0.8f);
        }

        void HitCar(string reason, float shake)
        {
            SFX.Play2D("car_hit", 1f);
            HUD.Flash(new Color(0.6f, 0f, 0f, 0.6f), 0.35f);
            if (GameRefs.Car) GameRefs.Car.ApplyImpulseShake(shake);
            if (GameManager.I) GameManager.I.DamageCar(1, reason);
        }

        public void OnRepel(ChaseGhost g, bool perfect)
        {
            var gm = GameManager.I; if (gm == null) return;
            gm.Combo++;
            gm.Score += (perfect ? 150 : 100) * Mathf.Max(1, gm.Combo);
            if (perfect)
            {
                var gun = GameRefs.Car ? GameRefs.Car.GetComponentInChildren<Gun>() : null;
                if (gun) gun.AddAmmo(3);
                HUD.ShowSubtitle("PERFECT REPEL  +3 ammo  x" + gm.Combo, 1.6f);
            }
            else HUD.ShowSubtitle("Repelled.", 1.2f);
        }
    }
}
