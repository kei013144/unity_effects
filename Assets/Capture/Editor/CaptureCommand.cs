using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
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
        /// -captureScene のシーンを、画面に出したエディターで再生する。録画は Tools/capture_editor.ps1 が行う
        /// </summary>
        public static void PlayInEditor()
        {
            ShaderUtil.allowAsyncCompilation = false;
            EditorUtility.LoadWindowLayout($"{EditorApplication.applicationContentsPath}/Resources/Layouts/Default.wlt");
            EditorSceneManager.OpenScene(GetArgument("-captureScene"));

            // 動画と同じ細かさで描き、縮めて表示する。細い線のぎざぎざが消える
            float[] size = ParseNumbers(GetArgument("-captureSize"));
            PlayModeWindow.SetCustomRenderingResolution((uint)size[0], (uint)size[1], "Capture");
            double start = EditorApplication.timeSinceStartup;
            EditorApplication.update += Wait;

            // 窓の並べ替えが終わってから Game ビューをそろえ、再生する
            void Wait()
            {
                if (EditorApplication.timeSinceStartup - start < 8.0)
                    return;

                EditorApplication.update -= Wait;
                FitGameView();
                EditorApplication.EnterPlaymode();
            }
        }

        // Game ビューの表示は、前に使ったときの設定や画面の拡大率で変わる。毎回、全体がくっきり収まる状態に戻す
        // 公開された API が無いので名前で探す。Unity の版が変わって見つからないときは、崩れた映像を撮らずに止める
        private static void FitGameView()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type type = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView", true);
            EditorWindow view = EditorWindow.GetWindow(type);
            PropertyInfo lowResolution = type.GetProperty("lowResolutionForAspectRatios", flags) ?? throw new MissingMemberException("lowResolutionForAspectRatios");
            PropertyInfo minScale = type.GetProperty("minScale", flags) ?? throw new MissingMemberException("minScale");
            MethodInfo snapZoom = type.GetMethod("SnapZoom", flags) ?? throw new MissingMethodException("SnapZoom");
            FieldInfo zoomArea = type.GetField("m_ZoomArea", flags) ?? throw new MissingFieldException("m_ZoomArea");
            float before = GetScale();
            lowResolution.SetValue(view, false);
            snapZoom.Invoke(view, new[] { minScale.GetValue(view) });
            view.Repaint();
            Debug.Log($"[Capture] game view low {lowResolution.GetValue(view)}, scale {before:F2} -> {GetScale():F2}");

            float GetScale()
            {
                object area = zoomArea.GetValue(view);
                return ((Vector2)area.GetType().GetProperty("scale", flags).GetValue(area)).y;
            }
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
