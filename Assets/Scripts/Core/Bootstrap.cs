// OWNER: lead (integration). Entry point placed in Main.unity. Agents: DO NOT EDIT.
using UnityEngine;

namespace DarkRoad
{
    public class Bootstrap : MonoBehaviour
    {
        void Start()
        {
            Application.targetFrameRate = 120;
            var core = new GameObject("GameManager");
            core.AddComponent<GameManager>();
            SFX.Init();                     // Presentation agent
            HUD.Init();                     // Presentation agent

            WorldBuilder.Build();           // World agent: terrain, road (sets GameRefs.Road), forest, house+garage, stops, lighting
            LabMaze.Build();                // Lab agent: lab building + maze + task at WorldLayout.LabCenter (sets GameRefs.Lab)

            Pose carPose = WorldBuilder.CarSpawnPose;
            CarController.Spawn(carPose.position, carPose.rotation);   // Car agent: car + interior + mirrors + DriverView + Gun
            ChaseGhost.Spawn();             // Ghost agent: chase ghost + AttackDirector + hazards (inactive until Driving)

            bool skipIntro = System.Environment.CommandLine.Contains("-skipintro");
            if (skipIntro)
            {
                GameManager.I.SetPhase(GamePhase.Driving);
                GameManager.I.RefreshObjective();
            }
            else CutsceneDirector.PlayIntro();   // Presentation agent: sets Phase Driving when done

            if (System.Environment.CommandLine.Contains("-autoshot")) StartCoroutine(AutoShot());
            if (System.Environment.CommandLine.Contains("-shot")) StartCoroutine(PoseShots());
        }

        // -shot name=x,y,z,yaw,pitch (repeatable): free camera screenshots for visual checks, then quit.
        System.Collections.IEnumerator PoseShots()
        {
            var args = System.Environment.GetCommandLineArgs();
            var shots = new System.Collections.Generic.List<(string, Vector3, Vector2)>();
            for (int k = 0; k < args.Length - 1; k++)
            {
                if (args[k] != "-shot") continue;
                var kv = args[k + 1].Split('=');
                if (kv.Length != 2) continue;
                var n = kv[1].Split(',');
                if (n.Length < 5) continue;
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                shots.Add((kv[0], new Vector3(float.Parse(n[0], inv), float.Parse(n[1], inv), float.Parse(n[2], inv)),
                           new Vector2(float.Parse(n[3], inv), float.Parse(n[4], inv))));
            }
            yield return new WaitForSeconds(1f);
            if (GameRefs.Driver) GameRefs.Driver.SetActive(false);
            var go = new GameObject("ShotCam");
            var cam = go.AddComponent<Camera>();
            go.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
            cam.fieldOfView = 65f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 2000f;
            string dir = System.IO.Path.Combine(Application.dataPath, "..", "AutoShots");
            System.IO.Directory.CreateDirectory(dir);
            foreach (var (name, pos, rot) in shots)
            {
                go.transform.SetPositionAndRotation(pos, Quaternion.Euler(rot.y, rot.x, 0));
                yield return new WaitForSeconds(2.5f);
                string path = System.IO.Path.Combine(dir, name + ".png");
                ScreenCapture.CaptureScreenshot(path);
                Debug.Log("[Shot] " + name + " -> " + path + " fps=" + (1f / Mathf.Max(0.0001f, Time.smoothDeltaTime)).ToString("F0"));
                yield return new WaitForSeconds(0.5f);
            }
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        // Smoke test: drive forward automatically, take screenshots, quit.
        System.Collections.IEnumerator AutoShot()
        {
            string dir = System.IO.Path.Combine(Application.dataPath, "..", "AutoShots");
            System.IO.Directory.CreateDirectory(dir);
            float[] times = { 3f, 8f, 14f };
            float t0 = Time.time; int i = 0;
            while (i < times.Length)
            {
                if (Time.time - t0 >= times[i])
                {
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, "shot" + i + ".png"));
                    Debug.Log("[AutoShot] shot" + i + " phase=" + (GameManager.I ? GameManager.I.Phase.ToString() : "?") +
                              " speed=" + (GameRefs.Car ? GameRefs.Car.SpeedKmh.ToString("F0") : "?") +
                              " ghost=" + (GameRefs.ChaseGhost ? GameRefs.ChaseGhost.Current.ToString() : "?") +
                              " fps=" + (1f / Mathf.Max(0.0001f, Time.smoothDeltaTime)).ToString("F0"));
                    i++;
                }
                yield return null;
            }
            yield return new WaitForSeconds(1f);
            Application.Quit();
        }
    }
}
