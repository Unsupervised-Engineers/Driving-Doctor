// OWNER: Car agent. Revolver, reusable by the on-foot player (attach to a camera transform).
using System;
using System.Collections;
using UnityEngine;

namespace DarkRoad
{
    public class Gun : MonoBehaviour
    {
        public int ClipSize = 6;
        public int Clip = 6;
        public int Reserve = 24;
        public float ReloadTime = 1.6f;
        public float FireInterval = 0.28f;
        public float Range = 120f;
        public bool Reloading { get; private set; }
        /// true -> shots emit 60 m noise. Defaults to "not inside a car"; owner may override.
        public bool OnFoot;
        /// 0..1 kick, decays; views read it for camera recoil / gun model kick.
        public float Recoil { get; private set; }
        public event Action<RaycastHit, int> OnHit;

        Light flash;
        float nextFire, flashOff;
        static RaycastHit[] hitBuf = new RaycastHit[16];

        void Awake()
        {
            OnFoot = GetComponentInParent<CarController>() == null;
            flash = CarBuild.PointLight(transform, "MuzzleFlash", new Vector3(0.15f, -0.1f, 0.6f), 900f, 9f, new Color(1f, 0.75f, 0.4f));
            flash.enabled = false;
        }

        void Start() { RefreshHUD(); }

        public void RefreshHUD() { HUD.SetAmmo(Clip, Reserve); }

        public bool TryFire(Ray ray)
        {
            if (Reloading || Time.time < nextFire) return false;
            nextFire = Time.time + FireInterval;
            if (Clip <= 0)
            {
                SFX.Play2D("empty_click", 0.8f);
                return false;
            }
            Clip--;
            Recoil = 1f;
            SFX.Play2D("gunshot", 1f);
            flash.enabled = true; flashOff = Time.time + 0.05f;
            if (OnFoot) NoiseSystem.Emit(transform.position, 60f);

            int n = Physics.RaycastNonAlloc(ray, hitBuf, Range, ~(1 << CarBuild.CarLayer), QueryTriggerInteraction.Collide);
            // nearest valid hit: solid colliders, or triggers that are shootable
            int best = -1; float bestD = float.MaxValue; IShootable bestS = null;
            for (int i = 0; i < n; i++)
            {
                var h = hitBuf[i];
                if (h.distance >= bestD) continue;
                var s = h.collider.GetComponentInParent<IShootable>();
                if (h.collider.isTrigger && s == null) continue;
                if (h.collider.GetComponentInParent<CarController>() != null) continue;
                if (GameRefs.Player != null && h.collider.transform.IsChildOf(GameRefs.Player.transform)) continue;
                best = i; bestD = h.distance; bestS = s;
            }
            if (best >= 0)
            {
                var hit = hitBuf[best];
                if (bestS != null)
                {
                    int dmg = hit.collider.name.Contains("Core") ? 2 : 1;
                    bestS.OnShot(hit, dmg);
                    OnHit?.Invoke(hit, dmg);
                }
                else SFX.Play("metal_clank", hit.point, 0.25f);
            }
            RefreshHUD();
            if (Clip == 0 && Reserve > 0) { /* player must press R: reloading is a deliberate risk */ }
            return true;
        }

        public void StartReload()
        {
            if (Reloading || Clip >= ClipSize || Reserve <= 0) return;
            StartCoroutine(ReloadRoutine());
        }

        IEnumerator ReloadRoutine()
        {
            Reloading = true;
            SFX.Play2D("reload", 0.9f);
            yield return new WaitForSeconds(ReloadTime);
            int take = Mathf.Min(ClipSize - Clip, Reserve);
            Clip += take; Reserve -= take;
            Reloading = false;
            RefreshHUD();
        }

        public void AddAmmo(int amount)
        {
            Reserve = Mathf.Max(0, Reserve + amount);
            RefreshHUD();
        }

        void OnDisable() { Reloading = false; if (flash) flash.enabled = false; }

        void Update()
        {
            Recoil = Mathf.MoveTowards(Recoil, 0f, Time.deltaTime * 6f);
            if (flash.enabled && Time.time > flashOff) flash.enabled = false;
        }
    }
}
