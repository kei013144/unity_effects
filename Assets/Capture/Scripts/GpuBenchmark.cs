using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UnityEffects.Capture
{
    /// <summary>
    /// 起動引数に -gpuBenchmark があるときだけ、全部のシーンを順に再生して GPU の処理時間をログに書く
    /// </summary>
    /// <remarks>Development Build で使う。通常の起動では何もしない</remarks>
    public sealed class GpuBenchmark : MonoBehaviour
    {
        #region 定数

        private const string k_argument = "-gpuBenchmark";

        // 読み込み直後は処理が重いので、数え始めを遅らせる
        private const float k_warmUpSeconds = 1f;
        private const float k_measureSeconds = 14f;

        #endregion

        [RuntimeInitializeOnLoadMethod]
        private static void StartIfRequested()
        {
            if (!System.Environment.GetCommandLineArgs().Contains(k_argument))
                return;

            GameObject runner = new(nameof(GpuBenchmark));
            DontDestroyOnLoad(runner);
            runner.AddComponent<GpuBenchmark>();
        }

        private IEnumerator Start()
        {
            Application.runInBackground = true;
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
            Debug.Log($"[Benchmark] {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType} ray tracing {SystemInfo.supportsInlineRayTracing}");

            for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
            {
                Time.timeScale = 1f;
                SceneManager.LoadScene(i);
                yield return null;
                yield return Measure();
            }

            Application.Quit();
        }

        private static IEnumerator Measure()
        {
            FrameTiming[] timings = new FrameTiming[1];
            List<double> samples = new();
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < k_warmUpSeconds + k_measureSeconds)
            {
                float seconds = Time.realtimeSinceStartup - start;
                FrameTimingManager.CaptureFrameTimings();
                if (seconds > k_warmUpSeconds && FrameTimingManager.GetLatestTimings(1, timings) > 0 && timings[0].gpuFrameTime > 0.0)
                    samples.Add(timings[0].gpuFrameTime);

                yield return null;
            }

            // 正しく描けているかを、あとで目で確かめるための1枚。保存は重いので、計測を終えてから行う
            string sceneName = SceneManager.GetActiveScene().name;
            ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, sceneName + ".png"));
            yield return new WaitForSecondsRealtime(0.5f);

            samples.Sort();
            if (samples.Count == 0)
                Debug.LogWarning($"[Benchmark] {sceneName} no GPU timing");
            else
                Debug.Log($"[Benchmark] {sceneName} {Screen.width}x{Screen.height} frames {samples.Count} average {samples.Average():F2} ms p99 {samples[(int)(samples.Count * 0.99)]:F2} ms max {samples[^1]:F2} ms");
        }
    }
}
