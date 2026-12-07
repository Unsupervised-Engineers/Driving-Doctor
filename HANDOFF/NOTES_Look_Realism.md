# NOTES — LOOK realism pass (phase 2 / 2b)

Status: IN PROGRESS. The API below is final, so you can code against it now.

## API for other agents (`Assets/Scripts/Presentation/LookKit.cs`, namespace `DarkRoad`)
```csharp
// palette (linear-ish light colours)
LookKit.Moonlight      // cool teal-blue moon
LookKit.Sodium         // ~2000 K sodium-vapour orange (street lamps, gas station)
LookKit.Halogen        // ~3600 K warm white (car headlights, old bulbs)
LookKit.Fluorescent    // ~5200 K slightly green-white tubes (lab, shop)
LookKit.Emergency      // red alarm

LookKit.AddFlare(Light l, float intensity = 1f, float scale = 1f)  // SRP data-driven lens flare (glow + anamorphic streak + ghosts), occlusion-tested
LookKit.SetupHeadlight(Light spot, bool flare = true)              // low-beam cookie, volumetric beam, 1024 shadow if it casts shadows, flare
LookKit.SetupPractical(Light l, LookKit.Practical kind, bool flare = true) // SodiumLamp / Fluorescent / Emergency / Bulb: colour, volumetric shafts, flare
LookKit.HeadlightCookie                                            // Texture2D (Resources/Materials/Look_HeadlightCookie)
LookKit.ConfigureMainCamera(Camera c)   // TAA + dynamic resolution (DLSS if the NVIDIA module is present, else STP/TAAU), dithering
LookKit.ConfigureCheapCamera(Camera c, float lodBias = 0.4f, bool shadows = false) // frame-settings override for mirrors/RT cams:
                                        // no volumetrics/SSAO/SSR/contact+screen-space shadows/decals/motion vectors/DoF/MB/grain/CA/flares/
                                        // (shadow maps unless shadows=true), LOD bias override, no AA, no dynamic res
LookKit.WetVariant(Material m, float wetness01)   // cached clone: darker albedo + higher smoothness (puddles, wet props)
LookKit.AutoConfigureCameras = true;    // a runtime watcher configures every enabled camera ONCE: screen cameras -> ConfigureMainCamera,
                                        // RenderTexture cameras WITHOUT customRenderingSettings -> ConfigureCheapCamera. Set false to opt out,
                                        // or set hd.customRenderingSettings yourself before the first frame to keep your own settings.
```
Materials: keep using `Mats.Get(name)`. The library in `Assets/Resources/Materials` is listed below (updated when finished).
