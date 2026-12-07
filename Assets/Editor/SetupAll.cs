// OWNER: lead. Runs every area's editor setup (<Area>Setup.Run, discovered by reflection), then ProjectSetup.Run (which exits in batchmode).
// Area agents: create `DarkRoad.EditorTools.<Area>Setup` with `public static void Run()` that does NOT exit the editor.
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DarkRoad.EditorTools
{
    public static class SetupAll
    {
        [MenuItem("DarkRoad/Setup All")]
        public static void Run()
        {
            string only = null;
            var args = Environment.GetCommandLineArgs();
            int ix = Array.IndexOf(args, "-area");
            if (ix >= 0 && ix + 1 < args.Length) only = args[ix + 1];

            var types = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(a => { try { return a.GetTypes(); } catch { return new Type[0]; } })
                .Where(t => t.Namespace == "DarkRoad.EditorTools" && t.Name.EndsWith("Setup") && t.Name != "ProjectSetup" && t.Name != "SetupAll")
                .OrderBy(t => t.Name).ToList();
            foreach (var t in types)
            {
                if (only != null && !t.Name.StartsWith(only, StringComparison.OrdinalIgnoreCase)) continue;
                var m = t.GetMethod("Run", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (m == null) continue;
                try { m.Invoke(null, null); Debug.Log("[SetupAll] " + t.Name + " ok"); }
                catch (Exception e) { Debug.LogError("[SetupAll] " + t.Name + " FAILED: " + (e.InnerException ?? e)); }
                AssetDatabase.SaveAssets();
            }
            AssetDatabase.Refresh();
            if (only != null) { Debug.Log("[Setup] done"); if (Application.isBatchMode) EditorApplication.Exit(0); return; }
            ProjectSetup.Run();
        }
    }
}
