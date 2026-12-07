# NOTES — Presentation agent

## Files
- `Assets/Scripts/Presentation/Mats.cs` — `Mats.Get(name)`, `Mats.Lit(color, smoothness)`, `Mats.Emissive(color, intensity)` (all cached).
  Runtime materials are cloned from `Resources/Materials/_LitTemplate` (falls back to `Shader.Find("HDRP/Lit")`), then `HDMaterial.ValidateMaterial`.
  Emissive: `_EmissiveColor = color.linear * intensity` (nits-ish; with exposure EV -1, 3–10 glows, 40+ blooms hard).
- `Assets/Scripts/Presentation/SFX.cs` — all clips synthesized in `Init()` (~30 clips, a few hundred ms). 28 pooled AudioSources.
  `Play` = 3D (log rolloff, min 3 m, max 150 m, ±4 % pitch), `Play2D`, `Loop(id, parent, vol)` (3D if parent != null, random start offset).
  Extra: `SFX.Clip(id)`. Unknown ids log one warning and return null.
- `Assets/Scripts/Presentation/HUD.cs` — full contract API + extras: `ShowTitle(Action onDone)`, `ShowWin()`, `ShowCenter(string)`,
  `IsPaused`, `TitleActive`. Auto-subscribes GameManager OnObjectiveChanged / OnCarDamaged (pips + red vignette pulse + flash) / OnPhaseChanged.
  Pause = Esc during Driving/CarWrecked/Forest/Lab/Dead (timeScale 0 + AudioListener.pause), X quits. Cursor locked unless paused/title/win.
  Gameplay widgets hidden in Boot/Cutscene/Win. Car pips only while driving, noise meter only on foot (reads `NoiseSystem.LastPlayerNoise01` itself).
  Win screen auto-appears 12 s after Phase==Win as a fallback if `ShowWin` wasn't called.
- `Assets/Scripts/Presentation/CutsceneDirector.cs` — `PlayIntro()`, `PlayWin()`, plus `CutsceneRunner` MonoBehaviour
  ([DefaultExecutionOrder(10000)], hosts coroutines, applies camera override in LateUpdate).
  Intro: title screen -> fade in at `WorldBuilder.HouseDoorPos` -> walk (detached DriverView camera) w/ glance at garage -> sit (re-parent to
  original parent/local pose) -> engine_start -> look at rear-view mirror -> 2 bangs (door dents) -> turn around, 3rd bang, door bursts,
  ghost (`CutsceneMode=true`, `PlaceAt`) crawls out -> mirror stare + subtitle -> forward -> `SetPhase(Driving)` + `RefreshObjective`.
  Skip with Enter/Esc (not during title). Car.InputEnabled false during the intro.
  Win: hum + shriek + flash + shake + subtitles -> fade -> `HUD.ShowWin()`. Calls `GameManager.I.Win()` if not already.
- `Assets/Editor/ProjectSetup.cs` — `Run()` (menu DarkRoad/Run Project Setup) and `BuildWindows()`. Each step try/catch-logged
  (`[Setup] <step> ok|FAILED`), ends with `[Setup] done` and `EditorApplication.Exit(0)` in batch mode.

## Setup outputs
- `Assets/Settings/DarkRoadHDRP.asset` (volumetrics, SSAO, SSR, decals, motion vectors, contact shadows on all tiers) -> GraphicsSettings + every quality level.
- PlayerSettings: Linear, activeInputHandler=2 (Both) via SerializedObject, fullscreen window.
- Textures: `*_nor_gl_*` -> NormalMap, `*_arm_*` -> linear. NOTE: `forest_leaves_02_diff_2k.jpg` is MISSING, so ForestGround uses `brown_mud_leaves_01`.
- `Assets/Resources/Materials/*.mat` — every contract name + `_LitTemplate`. Mask maps not used (Poly Haven ARM != HDRP mask layout).
- `Assets/Resources/NightSky.hdr` (Cubemap), `Assets/Resources/NightVolumeProfile.asset`.
- `Assets/Scenes/Main.unity` with `Bootstrap`, only build scene. `BuildWindows()` -> `Builds/DarkRoad.exe` (exit 1 on failure).

## Tuning values (most likely to need a pass after first look)
- Exposure Fixed **EV100 = -1** (lower = brighter). HDRI sky exposure **-3.5**, rotation 200.
- Fog: meanFreePath 60, volumetric, albedo (0.32,0.38,0.5), constant color (0.02,0.025,0.04), anisotropy 0.55, max height 60, depth extent 120.
- Bloom 0.35 (threshold 0.8), Vignette 0.35, FilmGrain Medium3 0.35, ACES, ChromaticAberration 0.1, SSAO 1.2, ContactShadows on.
- GhostBody emissive 4, GhostCore 60.

## Known gaps / risks
- Not compiled by me (per rules). APIs checked against HDRP 17.3 package source in Library/PackageCache.
- HDRP global settings ensured via reflection on internal `HDRenderPipelineGlobalSettings.Ensure` (warning only if it fails).
- During the intro walk the DriverView gun model (child of the camera) is visible if Car shows it outside driving.
- `CutsceneDirector` assumes a left-hand-drive seat (rear-view mirror at yaw +19°, turn-around at yaw +150°).
- No scene reload / restart on win (quit only).
