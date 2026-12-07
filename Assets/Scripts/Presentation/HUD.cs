// OWNER: Presentation agent. uGUI HUD built entirely in code. All static methods are safe before Init.
using System;
using UnityEngine;
using UnityEngine.UI;

namespace DarkRoad
{
    public static class HUD
    {
        static bool ready;
        static Font font;
        static Canvas canvas;
        static CanvasGroup gameplayGroup;
        static Text objectiveText, subtitleText, promptText, ammoText, centerMsg;
        static Image holdBg, holdFill, crosshair, flashImg, fadeImg, vignetteImg, noiseBg, noiseFill;
        static Image warnLeft, warnRight, warnTop;
        static RectTransform compassRoot, compassArrow;
        static Image[] pips;
        static GameObject pausePanel, winPanel, titlePanel;
        static Text winScoreText, titlePressText;
        static Runner runner;

        // state
        static float subtitleTimer, flashTimer, flashDur, fadeFrom, fadeTarget, fadeT, fadeDur = 0.0001f;
        static Color flashColor;
        static readonly float[] warnTimers = new float[4];
        static float vignettePulse, vignetteBase;
        static int carHealth = WorldLayout.CarMaxHealth;
        static bool subscribed, paused, winShown, crosshairOn = true;
        static Action titleDone;
        static bool titleActive; static float titleTime, titleOut = -1f;
        static float winPhaseTimer = -1f;

        public static bool IsPaused => paused;
        public static bool TitleActive => titleActive;

        // ------------------------------------------------------------------ init
        public static void Init()
        {
            if (ready) return;
            try { Build(); ready = true; TrySubscribe(); }
            catch (Exception e) { Debug.LogError("[HUD] Init failed: " + e); }
        }

        static void Build()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var root = new GameObject("HUD");
            canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f; // match height: same HUD size on 1080p/1440p/4K and on 16:10, 21:9, 32:9
            runner = root.AddComponent<Runner>();
            var rt = (RectTransform)root.transform;

            // full-screen effect layers (bottom)
            vignetteImg = FullImage(rt, "DamageVignette", new Color(0.55f, 0f, 0f, 0f), RadialTex());
            warnLeft = EdgeGlow(rt, "WarnLeft", 0);
            warnRight = EdgeGlow(rt, "WarnRight", 1);
            warnTop = EdgeGlow(rt, "WarnTop", 2);

            // gameplay group
            var g = NewRect(rt, "Gameplay"); Stretch(g);
            gameplayGroup = g.gameObject.AddComponent<CanvasGroup>();
            gameplayGroup.interactable = false; gameplayGroup.blocksRaycasts = false;

            objectiveText = MakeText(g, "Objective", 30, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(40, -36), new Vector2(900, 120));
            objectiveText.color = new Color(0.85f, 0.85f, 0.8f, 0.95f);

            promptText = MakeText(g, "Prompt", 32, TextAnchor.MiddleCenter, new Vector2(0.5f, 0), new Vector2(0, 250), new Vector2(1200, 60));
            holdBg = MakeImage(g, "HoldBg", new Color(0, 0, 0, 0.6f), new Vector2(0.5f, 0), new Vector2(0, 205), new Vector2(360, 14));
            holdFill = MakeImage((RectTransform)holdBg.transform, "HoldFill", new Color(0.9f, 0.85f, 0.7f, 0.95f), new Vector2(0, 0.5f), Vector2.zero, new Vector2(360, 14));
            holdFill.rectTransform.pivot = new Vector2(0, 0.5f);
            holdFill.rectTransform.anchoredPosition = Vector2.zero;
            holdBg.gameObject.SetActive(false);
            promptText.gameObject.SetActive(false);

            ammoText = MakeText(g, "Ammo", 40, TextAnchor.LowerRight, new Vector2(1, 0), new Vector2(-50, 40), new Vector2(400, 60));
            ammoText.text = "";

            crosshair = MakeImage(g, "Crosshair", new Color(1, 1, 1, 0.75f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(5, 5));

            // car health pips (bottom-left)
            pips = new Image[WorldLayout.CarMaxHealth];
            var pipLabel = MakeText(g, "CarLabel", 22, TextAnchor.LowerLeft, new Vector2(0, 0), new Vector2(40, 78), new Vector2(300, 30));
            pipLabel.text = "CAR";
            pipLabel.color = new Color(0.8f, 0.8f, 0.8f, 0.8f);
            for (int i = 0; i < pips.Length; i++)
                pips[i] = MakeImage(g, "Pip" + i, new Color(0.85f, 0.85f, 0.8f, 0.9f), new Vector2(0, 0), new Vector2(40 + i * 46, 40), new Vector2(38, 22), new Vector2(0, 0));

            // noise meter (bottom-left, on foot)
            noiseBg = MakeImage(g, "NoiseBg", new Color(0, 0, 0, 0.55f), new Vector2(0, 0), new Vector2(40, 130), new Vector2(240, 12), new Vector2(0, 0));
            noiseFill = MakeImage((RectTransform)noiseBg.transform, "NoiseFill", new Color(0.9f, 0.9f, 0.9f, 0.9f), new Vector2(0, 0.5f), Vector2.zero, new Vector2(0, 12));
            noiseFill.rectTransform.pivot = new Vector2(0, 0.5f);
            var nl = MakeText((RectTransform)noiseBg.transform, "NoiseLabel", 20, TextAnchor.LowerLeft, new Vector2(0, 1), new Vector2(0, 18), new Vector2(240, 26));
            nl.rectTransform.pivot = new Vector2(0, 0);
            nl.text = "NOISE";
            noiseBg.gameObject.SetActive(false);

            // compass (top center)
            compassRoot = NewRect(g, "Compass");
            compassRoot.anchorMin = compassRoot.anchorMax = new Vector2(0.5f, 1);
            compassRoot.anchoredPosition = new Vector2(0, -70); compassRoot.sizeDelta = new Vector2(60, 60);
            var ring = MakeImage(compassRoot, "Ring", new Color(0, 0, 0, 0.35f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(56, 56));
            ring.sprite = null;
            compassArrow = NewRect(compassRoot, "Arrow");
            compassArrow.anchorMin = compassArrow.anchorMax = new Vector2(0.5f, 0.5f);
            compassArrow.sizeDelta = new Vector2(60, 60);
            var shaft = MakeImage(compassArrow, "Shaft", new Color(0.95f, 0.85f, 0.6f, 0.95f), new Vector2(0.5f, 0.5f), new Vector2(0, 8), new Vector2(5, 30));
            var tip = MakeImage(compassArrow, "Tip", new Color(0.95f, 0.85f, 0.6f, 0.95f), new Vector2(0.5f, 0.5f), new Vector2(0, 22), new Vector2(14, 14));
            tip.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            compassRoot.gameObject.SetActive(false);

            // subtitles (always visible, above gameplay)
            subtitleText = MakeText(rt, "Subtitle", 36, TextAnchor.MiddleCenter, new Vector2(0.5f, 0), new Vector2(0, 120), new Vector2(1500, 110));
            subtitleText.color = new Color(1f, 0.95f, 0.85f, 1f);
            subtitleText.text = "";

            centerMsg = MakeText(rt, "CenterMsg", 64, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0, 120), new Vector2(1600, 120));
            centerMsg.text = "";

            flashImg = FullImage(rt, "Flash", new Color(1, 1, 1, 0), null);
            fadeImg = FullImage(rt, "Fade", new Color(0, 0, 0, 0), null);

            // pause
            pausePanel = FullImage(rt, "Pause", new Color(0, 0, 0, 0.75f), null).gameObject;
            var pr = (RectTransform)pausePanel.transform;
            var pt = MakeText(pr, "Title", 90, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0, 80), new Vector2(1200, 140));
            pt.text = "PAUSED"; pt.color = new Color(0.8f, 0.1f, 0.08f);
            var ph = MakeText(pr, "Help", 30, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0, -60), new Vector2(1400, 260));
            ph.text = "Esc  resume        X  quit\n\nWASD drive  ·  Q / E / RMB look  ·  LMB shoot  ·  R reload  ·  F hold interact\nSpace handbrake / hold breath  ·  Shift run  ·  G throw rock  ·  T flashlight";
            pausePanel.SetActive(false);

            // win
            winPanel = FullImage(rt, "Win", new Color(0, 0, 0, 0.92f), null).gameObject;
            var wr = (RectTransform)winPanel.transform;
            var wt = MakeText(wr, "Title", 96, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0, 160), new Vector2(1600, 150));
            wt.text = "CONTAINED"; wt.color = new Color(0.85f, 0.12f, 0.08f);
            var ws = MakeText(wr, "Sub", 32, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0, 70), new Vector2(1600, 60));
            ws.text = "The field holds. For tonight.";
            winScoreText = MakeText(wr, "Score", 40, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0, -60), new Vector2(1600, 200));
            var wq = MakeText(wr, "Quit", 26, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0, -220), new Vector2(1600, 60));
            wq.text = "press Esc to quit"; wq.color = new Color(0.6f, 0.6f, 0.6f);
            winPanel.SetActive(false);

            // title (topmost)
            titlePanel = FullImage(rt, "Title", Color.black, null).gameObject;
            var tr = (RectTransform)titlePanel.transform;
            var tex = Resources.Load<Texture2D>("TitleScreen");
            if (tex != null)
            {
                var rawGo = new GameObject("Art", typeof(RectTransform));
                rawGo.transform.SetParent(tr, false);
                var raw = rawGo.AddComponent<RawImage>(); raw.texture = tex; raw.raycastTarget = false;
                Stretch(raw.rectTransform);
                var fit = rawGo.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fit.aspectRatio = (float)tex.width / Mathf.Max(1, tex.height);
            }
            var ttl = MakeText(tr, "Name", 150, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0, 120), new Vector2(1800, 220));
            ttl.text = "DARK ROAD"; ttl.color = new Color(0.78f, 0.06f, 0.04f); ttl.fontStyle = FontStyle.Bold;
            titlePressText = MakeText(tr, "Press", 34, TextAnchor.MiddleCenter, new Vector2(0.5f, 0), new Vector2(0, 160), new Vector2(1200, 60));
            titlePressText.text = "press any key";
            titlePanel.SetActive(false);

            SetCarHealth(WorldLayout.CarMaxHealth);
        }

        // ------------------------------------------------------------------ UI helpers
        static RectTransform NewRect(RectTransform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static void Stretch(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }

        static Text MakeText(RectTransform parent, string name, int size, TextAnchor align, Vector2 anchor, Vector2 pos, Vector2 sizeDelta)
        {
            var r = NewRect(parent, name);
            r.anchorMin = r.anchorMax = anchor; r.pivot = anchor;
            r.anchoredPosition = pos; r.sizeDelta = sizeDelta;
            var t = r.gameObject.AddComponent<Text>();
            t.font = font; t.fontSize = size; t.alignment = align; t.color = Color.white;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            var sh = r.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.9f); sh.effectDistance = new Vector2(2, -2);
            return t;
        }

        static Image MakeImage(RectTransform parent, string name, Color c, Vector2 anchor, Vector2 pos, Vector2 size, Vector2? pivot = null)
        {
            var r = NewRect(parent, name);
            r.anchorMin = r.anchorMax = anchor; r.pivot = pivot ?? new Vector2(0.5f, 0.5f);
            r.anchoredPosition = pos; r.sizeDelta = size;
            var i = r.gameObject.AddComponent<Image>(); i.color = c; i.raycastTarget = false;
            return i;
        }

        static Image FullImage(RectTransform parent, string name, Color c, Texture2D tex)
        {
            var r = NewRect(parent, name); Stretch(r);
            var i = r.gameObject.AddComponent<Image>(); i.color = c; i.raycastTarget = false;
            if (tex != null) i.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            return i;
        }

        static Texture2D RadialTex()
        {
            const int S = 128; var t = new Texture2D(S, S, TextureFormat.RGBA32, false); t.wrapMode = TextureWrapMode.Clamp;
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
                {
                    float dx = (x + 0.5f) / S * 2 - 1, dy = (y + 0.5f) / S * 2 - 1;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / 1.414f;
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, d));
                    px[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            t.SetPixels32(px); t.Apply();
            return t;
        }

        static Texture2D GradTex(bool horizontal)
        {
            const int S = 64; var t = new Texture2D(horizontal ? S : 2, horizontal ? 2 : S, TextureFormat.RGBA32, false); t.wrapMode = TextureWrapMode.Clamp;
            for (int i = 0; i < S; i++)
            {
                float a = Mathf.Pow(1f - (float)i / (S - 1), 2.2f);
                var c = new Color(1, 1, 1, a);
                if (horizontal) { t.SetPixel(i, 0, c); t.SetPixel(i, 1, c); }
                else { t.SetPixel(0, S - 1 - i, c); t.SetPixel(1, S - 1 - i, c); }
            }
            t.Apply();
            return t;
        }

        static Image EdgeGlow(RectTransform parent, string name, int side)
        {
            var r = NewRect(parent, name);
            Texture2D tex = GradTex(side != 2);
            if (side == 0) { r.anchorMin = new Vector2(0, 0); r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0, 0.5f); r.sizeDelta = new Vector2(320, 0); }
            else if (side == 1) { r.anchorMin = new Vector2(1, 0); r.anchorMax = new Vector2(1, 1); r.pivot = new Vector2(1, 0.5f); r.sizeDelta = new Vector2(320, 0); r.localScale = new Vector3(-1, 1, 1); r.pivot = new Vector2(0, 0.5f); }
            else { r.anchorMin = new Vector2(0, 1); r.anchorMax = new Vector2(1, 1); r.pivot = new Vector2(0.5f, 1); r.sizeDelta = new Vector2(0, 260); }
            r.anchoredPosition = Vector2.zero;
            var i = r.gameObject.AddComponent<Image>(); i.raycastTarget = false;
            i.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            i.color = new Color(1f, 0.05f, 0.02f, 0f);
            return i;
        }

        static void TrySubscribe()
        {
            if (subscribed || GameManager.I == null) return;
            subscribed = true;
            GameManager.I.OnObjectiveChanged += SetObjective;
            GameManager.I.OnCarDamaged += h =>
            {
                SetCarHealth(h);
                vignettePulse = 1f;
                Flash(new Color(0.7f, 0f, 0f, 0.45f), 0.35f);
            };
            GameManager.I.OnPhaseChanged += p =>
            {
                if (p == GamePhase.Win) winPhaseTimer = 12f;
                if (p == GamePhase.Driving) SetCarHealth(GameManager.I.CarHealth);
            };
            if (!string.IsNullOrEmpty(GameManager.I.Objective)) SetObjective(GameManager.I.Objective);
        }

        // ------------------------------------------------------------------ public API
        public static void ShowSubtitle(string text, float seconds)
        {
            if (!ready) return;
            subtitleText.text = text ?? "";
            subtitleTimer = Mathf.Max(0.1f, seconds);
            var c = subtitleText.color; c.a = 1f; subtitleText.color = c;
        }

        public static void ShowPrompt(string text)
        {
            if (!ready) return;
            promptText.text = text ?? "";
            promptText.gameObject.SetActive(!string.IsNullOrEmpty(text));
        }

        public static void HidePrompt()
        {
            if (!ready) return;
            promptText.gameObject.SetActive(false);
            holdBg.gameObject.SetActive(false);
        }

        public static void SetHoldProgress(float p)
        {
            if (!ready) return;
            if (p < 0f) { holdBg.gameObject.SetActive(false); return; }
            holdBg.gameObject.SetActive(true);
            holdFill.rectTransform.sizeDelta = new Vector2(360f * Mathf.Clamp01(p), 14f);
        }

        public static void SetAmmo(int clip, int reserve)
        {
            if (!ready) return;
            ammoText.text = clip + " <size=26>/ " + reserve + "</size>";
            ammoText.supportRichText = true;
            ammoText.color = clip == 0 ? new Color(1f, 0.25f, 0.2f) : Color.white;
        }

        public static void SetNoise(float v)
        {
            if (!ready) return;
            v = Mathf.Clamp01(v);
            noiseFill.rectTransform.sizeDelta = new Vector2(240f * v, 12f);
            noiseFill.color = Color.Lerp(new Color(0.85f, 0.85f, 0.85f, 0.9f), new Color(1f, 0.15f, 0.1f, 1f), v);
        }

        public static void SetCompass(float deg)
        {
            if (!ready) return;
            if (float.IsNaN(deg)) { compassRoot.gameObject.SetActive(false); return; }
            compassRoot.gameObject.SetActive(true);
            compassArrow.localRotation = Quaternion.Euler(0, 0, -deg);
        }

        public static void SetCrosshair(bool on)
        {
            crosshairOn = on;
            if (!ready) return;
            crosshair.gameObject.SetActive(on);
        }

        public static void Flash(Color c, float dur)
        {
            if (!ready) return;
            flashColor = c; flashDur = Mathf.Max(0.01f, dur); flashTimer = flashDur;
            flashImg.color = c;
        }

        public static void FadeTo(float alpha, float dur)
        {
            if (!ready) return;
            fadeFrom = fadeImg.color.a; fadeTarget = Mathf.Clamp01(alpha); fadeDur = Mathf.Max(0.0001f, dur); fadeT = 0f;
            if (dur <= 0f) { fadeImg.color = new Color(0, 0, 0, fadeTarget); fadeT = fadeDur; }
        }

        public static void ShowWarning(LookMode side)
        {
            if (!ready || side == LookMode.Forward) return;
            warnTimers[(int)side] = 1.6f;
        }

        public static void SetCarHealth(int h)
        {
            carHealth = h;
            if (!ready || pips == null) return;
            for (int i = 0; i < pips.Length; i++)
                pips[i].color = i < h ? (h <= 1 ? new Color(1f, 0.2f, 0.15f, 0.95f) : new Color(0.85f, 0.85f, 0.8f, 0.9f)) : new Color(0.25f, 0.05f, 0.05f, 0.6f);
            vignetteBase = (1f - (float)h / WorldLayout.CarMaxHealth) * 0.35f;
        }

        public static void SetObjective(string text)
        {
            if (!ready) return;
            objectiveText.text = string.IsNullOrEmpty(text) ? "" : "> " + text;
        }

        /// Title screen; onDone is invoked after a key press and the title fades away.
        public static void ShowTitle(Action onDone)
        {
            if (!ready) { onDone?.Invoke(); return; }
            titleDone = onDone; titleActive = true; titleTime = 0f; titleOut = -1f;
            titlePanel.SetActive(true);
            SetGroupAlpha(titlePanel, 1f);
        }

        public static void ShowWin()
        {
            if (!ready || winShown) return;
            winShown = true;
            var gm = GameManager.I;
            int score = gm ? gm.Score : 0;
            int tools = gm ? gm.Tools.Count : 0;
            int car = gm ? gm.CarHealth : 0;
            int total = score + car * 250 + tools * 100;
            winScoreText.text = "Score  " + score + "\nCar integrity  " + car + " / " + WorldLayout.CarMaxHealth + "\n\nFINAL  " + total;
            winPanel.SetActive(true);
            SetGroupAlpha(winPanel, 0f);
            FadeTo(0f, 0.5f);
        }

        public static void ShowCenter(string text)
        {
            if (!ready) return;
            centerMsg.text = text ?? "";
        }

        static void SetGroupAlpha(GameObject go, float a)
        {
            var g = go.GetComponent<CanvasGroup>(); if (g == null) g = go.AddComponent<CanvasGroup>();
            g.alpha = a; g.interactable = false; g.blocksRaycasts = false;
        }

        static void SetPaused(bool p)
        {
            paused = p;
            pausePanel.SetActive(p);
            Time.timeScale = p ? 0f : 1f;
            AudioListener.pause = p;
        }

        // ------------------------------------------------------------------ per-frame
        class Runner : MonoBehaviour
        {
            void Update()
            {
                if (!ready) return;
                TrySubscribe();
                float dt = Time.unscaledDeltaTime;
                var gm = GameManager.I;
                GamePhase phase = gm ? gm.Phase : GamePhase.Boot;

                // title
                if (titleActive)
                {
                    titleTime += dt;
                    titlePressText.color = new Color(0.85f, 0.85f, 0.85f, 0.35f + 0.65f * Mathf.Abs(Mathf.Sin(titleTime * 2.2f)));
                    if (titleOut < 0f && titleTime > 0.6f && Input.anyKeyDown) { titleOut = 0f; SFX.Play2D("bang", 0.5f); }
                    if (titleOut >= 0f)
                    {
                        titleOut += dt;
                        SetGroupAlpha(titlePanel, 1f - titleOut / 1.2f);
                        if (titleOut >= 1.2f)
                        {
                            titleActive = false; titlePanel.SetActive(false);
                            var cb = titleDone; titleDone = null;
                            try { cb?.Invoke(); } catch (Exception e) { Debug.LogException(e); }
                        }
                    }
                }

                // pause
                bool pausable = !titleActive && !winShown && (phase == GamePhase.Driving || phase == GamePhase.CarWrecked || phase == GamePhase.Forest || phase == GamePhase.Lab || phase == GamePhase.Dead);
                if (Input.GetKeyDown(KeyCode.Escape) && Time.frameCount != CutsceneDirector.SkipFrame)
                {
                    if (winShown) Quit();
                    else if (paused) SetPaused(false);
                    else if (pausable) SetPaused(true);
                }
                if (paused && Input.GetKeyDown(KeyCode.X)) Quit();
                if (paused && !pausable && !titleActive) SetPaused(false);

                // cursor
                bool freeCursor = paused || titleActive || winShown;
                Cursor.lockState = freeCursor ? CursorLockMode.None : CursorLockMode.Locked;
                Cursor.visible = freeCursor;

                // gameplay group visibility
                bool showGameplay = !titleActive && !winShown && phase != GamePhase.Boot && phase != GamePhase.Cutscene && phase != GamePhase.Win;
                gameplayGroup.alpha = Mathf.MoveTowards(gameplayGroup.alpha, showGameplay ? 1f : 0f, dt * 3f);
                bool driving = phase == GamePhase.Driving || phase == GamePhase.CarWrecked;
                bool onFoot = phase == GamePhase.Forest || phase == GamePhase.Lab || phase == GamePhase.Dead;
                for (int i = 0; i < pips.Length; i++) pips[i].enabled = driving;
                noiseBg.gameObject.SetActive(onFoot);
                if (onFoot) SetNoise(NoiseSystem.LastPlayerNoise01);
                if (!onFoot && compassRoot.gameObject.activeSelf && phase != GamePhase.Driving) compassRoot.gameObject.SetActive(false);
                crosshair.gameObject.SetActive(crosshairOn && showGameplay);

                // subtitles
                if (subtitleTimer > 0f)
                {
                    subtitleTimer -= dt;
                    var c = subtitleText.color; c.a = Mathf.Clamp01(subtitleTimer / 0.35f); subtitleText.color = c;
                    if (subtitleTimer <= 0f) subtitleText.text = "";
                }

                // flash
                if (flashTimer > 0f)
                {
                    flashTimer -= dt;
                    var c = flashColor; c.a *= Mathf.Clamp01(flashTimer / flashDur); flashImg.color = c;
                }
                else if (flashImg.color.a != 0f) flashImg.color = new Color(0, 0, 0, 0);

                // fade
                if (fadeT < fadeDur)
                {
                    fadeT += dt;
                    float a = Mathf.Lerp(fadeFrom, fadeTarget, Mathf.Clamp01(fadeT / fadeDur));
                    fadeImg.color = new Color(0, 0, 0, a);
                }

                // warnings
                float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 14f);
                UpdateWarn(warnLeft, (int)LookMode.Left, dt, pulse);
                UpdateWarn(warnRight, (int)LookMode.Right, dt, pulse);
                UpdateWarn(warnTop, (int)LookMode.Back, dt, pulse);

                // damage vignette
                vignettePulse = Mathf.MoveTowards(vignettePulse, 0f, dt * 1.2f);
                float heart = driving && carHealth <= 1 ? 0.12f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 3.5f)) : 0f;
                float va = Mathf.Clamp01((driving ? vignetteBase : 0f) + heart + vignettePulse * 0.8f);
                vignetteImg.color = new Color(0.55f, 0f, 0f, va);

                // win
                if (winPhaseTimer > 0f) { winPhaseTimer -= dt; if (winPhaseTimer <= 0f) ShowWin(); }
                if (winShown)
                {
                    var g = winPanel.GetComponent<CanvasGroup>();
                    if (g) g.alpha = Mathf.MoveTowards(g.alpha, 1f, dt * 0.5f);
                }
            }

            static void UpdateWarn(Image img, int idx, float dt, float pulse)
            {
                if (warnTimers[idx] > 0f) warnTimers[idx] -= dt;
                float a = warnTimers[idx] > 0f ? Mathf.Clamp01(warnTimers[idx] / 0.3f) * pulse * 0.85f : 0f;
                var c = img.color; c.a = a; img.color = c;
            }

            static void Quit()
            {
                Time.timeScale = 1f;
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }
    }
}
