using System;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEffects.SandDissolve;
using UnityEngine;

namespace UnityEffects.Capture.Editor
{
    /// <summary>
    /// コマンドラインから撮影とビルドを行う。使い方は Docs/CAPTURE.md
    /// </summary>
    public static class CaptureCommand
    {
        /// <summary>
        /// -captureScene のシーンを再生し、-captureFolder に連番の絵を書き出す
        /// </summary>
        public static void Record()
        {
            // 裏でシェーダーをコンパイルしていると、最初の数コマが仮の色で写ってしまう
            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.OpenScene(GetArgument("-captureScene"));

            string view = GetArgument("-captureCamera");
            if (view != null)
            {
                float[] values = ParseNumbers(view);
                Camera camera = Camera.main;
                camera.transform.SetPositionAndRotation(new Vector3(values[0], values[1], values[2]), Quaternion.Euler(values[3], values[4], 0f));
                camera.fieldOfView = values[5];
            }

            string step = GetArgument("-captureSandStep");
            if (step != null)
            {
                SerializedObject sand = new(UnityEngine.Object.FindFirstObjectByType<SandCollapse>());
                sand.FindProperty("m_step").intValue = int.Parse(step);
                sand.ApplyModifiedPropertiesWithoutUndo();
            }

            FrameRecorder recorder = new GameObject(nameof(FrameRecorder)).AddComponent<FrameRecorder>();
            recorder.Folder = GetArgument("-captureFolder");
            recorder.Seconds = ParseNumbers(GetArgument("-captureSeconds"))[0];
            string size = GetArgument("-captureSize");
            if (size != null)
                recorder.Size = new Vector2Int((int)ParseNumbers(size)[0], (int)ParseNumbers(size)[1]);

            // 動画用。1秒60枚を全部書き出し、2倍の大きさで描いてから縮める
            if (GetArgument("-captureQuality") == "video")
            {
                recorder.FramesPerSecond = 60;
                recorder.SavedEvery = 1;
                recorder.Supersampling = 2;
                recorder.IsJpg = true;
            }

            EditorApplication.EnterPlaymode();
        }

        /// <summary>
        /// GPU の処理時間を測るための Development Build を -buildPath に作る
        /// </summary>
        public static void BuildBenchmark()
        {
            string[] scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            BuildReport report = BuildPipeline.BuildPlayer(scenes, GetArgument("-buildPath"), BuildTarget.StandaloneWindows64, BuildOptions.Development);
            Debug.Log($"[Capture] build {report.summary.result}");
            EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        private static string GetArgument(string name)
        {
            string[] arguments = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(arguments, name);
            return index >= 0 && index + 1 < arguments.Length ? arguments[index + 1] : null;
        }

        private static float[] ParseNumbers(string text) => text.Split(',').Select(value => float.Parse(value, CultureInfo.InvariantCulture)).ToArray();
    }
}
