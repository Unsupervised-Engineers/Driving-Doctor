// OWNER: lead. Display support for any monitor: 1080p, 1440p (2K), 4K, 16:10, ultrawide 21:9 / 32:9.
//  - First launch: borderless fullscreen at the monitor's native resolution.
//  - Command line: -res 2560x1440, -fullscreen, -windowed, -exclusive, -hz 144.
//  - F11 toggles fullscreen <-> windowed (Alt+Enter also works). The choice is remembered in PlayerPrefs.
//  - Rendering scales via HDRP dynamic resolution / DLSS (ProjectSetup); the HUD scales by screen height (HUD.cs).
using UnityEngine;

namespace DarkRoad
{
    public class DisplayOptions : MonoBehaviour
    {
        const string KeyW = "disp_w", KeyH = "disp_h", KeyMode = "disp_mode";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            if (Application.isEditor) return;
            var go = new GameObject("DisplayOptions");
            DontDestroyOnLoad(go);
            go.AddComponent<DisplayOptions>().Apply();
        }

        static string Arg(string name)
        {
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length; i++)
                if (string.Equals(a[i], name, System.StringComparison.OrdinalIgnoreCase))
                    return i + 1 < a.Length ? a[i + 1] : "";
            return null;
        }

        void Apply()
        {
            int nativeW = Display.main.systemWidth, nativeH = Display.main.systemHeight;
            int w = PlayerPrefs.GetInt(KeyW, nativeW), h = PlayerPrefs.GetInt(KeyH, nativeH);
            var mode = (FullScreenMode)PlayerPrefs.GetInt(KeyMode, (int)FullScreenMode.FullScreenWindow);

            string res = Arg("-res");
            if (!string.IsNullOrEmpty(res))
            {
                var p = res.ToLowerInvariant().Split('x');
                if (p.Length == 2 && int.TryParse(p[0], out int rw) && int.TryParse(p[1], out int rh) && rw >= 640 && rh >= 360) { w = rw; h = rh; }
            }
            if (Arg("-windowed") != null) mode = FullScreenMode.Windowed;
            if (Arg("-fullscreen") != null) mode = FullScreenMode.FullScreenWindow;
            if (Arg("-exclusive") != null) mode = FullScreenMode.ExclusiveFullScreen;
            // The shot tool and explicit -screen-* args control their own window; don't override them.
            if (Arg("-shot") != null || Arg("-screen-width") != null) return;

            if (mode != FullScreenMode.Windowed) { w = Mathf.Min(w, nativeW); h = Mathf.Min(h, nativeH); }
            var hzArg = Arg("-hz");
            if (hzArg != null && int.TryParse(hzArg, out int hz) && hz > 0)
                Screen.SetResolution(w, h, mode, new RefreshRate { numerator = (uint)hz, denominator = 1 });
            else
                Screen.SetResolution(w, h, mode);
            Debug.Log($"[Display] {w}x{h} {mode} (native {nativeW}x{nativeH})");
        }

        void Update()
        {
            if (!Input.GetKeyDown(KeyCode.F11)) return;
            bool toWindowed = Screen.fullScreenMode != FullScreenMode.Windowed;
            int nativeW = Display.main.systemWidth, nativeH = Display.main.systemHeight;
            int w = toWindowed ? Mathf.RoundToInt(nativeW * 0.75f) : nativeW;
            int h = toWindowed ? Mathf.RoundToInt(nativeH * 0.75f) : nativeH;
            var mode = toWindowed ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow;
            Screen.SetResolution(w, h, mode);
            PlayerPrefs.SetInt(KeyW, w); PlayerPrefs.SetInt(KeyH, h); PlayerPrefs.SetInt(KeyMode, (int)mode);
            PlayerPrefs.Save();
        }
    }
}
