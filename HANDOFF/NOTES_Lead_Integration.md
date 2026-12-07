# Lead integration notes (2026-12-07)

## Status
- All agent code compiles together. `tools/unity.sh setup` → all steps OK. `tools/unity.sh build` → `Builds/DarkRoad.exe`.
- Smoke test (`DarkRoad.exe -skipintro -autoshot`): boots to Driving, 5348 trees, 60 fps (RTX 4050 laptop, 1280x720),
  ghost goes Stalk → Telegraph → Lunge, the lunge damaged the car (health 4 → 3), HUD side warning shows. No exceptions.
- NOT verified by automation (needs a human playthrough): actual driving feel, tool stops, wreck → forest, lab finale, intro cutscene.

## Fixes made by lead
- Manifest: added `com.unity.modules.screencapture`.
- ProjectSetup: `Step("hdri", () => ImportHdri())` (delegate return type).
- Car/Mirrors: rear mirror cam moved behind the car (was inside, rendering the back seat).
- Car/CarBuild: tail glow moved out/dimmed (was tinting the cockpit red), headlights 9000→5000 cd, 52° cone,
  `volumetricDimmer=0.3` (fog glare), faint DashGlow light.
- Core/Bootstrap: `-autoshot` smoke-test mode (screenshots into `Builds/AutoShots/`, then quits).

## Known gaps / next tuning
- Blender MCP was unreachable → no `Resources/TitleScreen.png` (title is text-only). Fix: update the add-on
  (`uvx mcp-for-blender install-addon`), start the MCP server in Blender, re-run the Blender agent.
- A failed ghost attack can cost 2 health (lunge connect + latch fail). Car has 4 → may be too punishing.
- Ammo boxes at stops not implemented. Win screen has quit only (no restart).
- Lab light intensities untested under fixed -1 EV exposure.
