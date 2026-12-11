using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PromptMatrixGame.Editor
{
    public static class ProjectSetup
    {
        private const string ScenePath = "Assets/PromptMatrixGame/Scenes/SingleCell.unity";
        [MenuItem("PromptMatrixGame/Create or update demo scene")]
        public static void Setup()
        {
            if (!File.Exists(ScenePath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var camera = new GameObject("Camera").AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(0.10f, 0.12f, 0.16f);
                new GameObject("PromptMatrixGame").AddComponent<GameScreen>();
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            PlayerSettings.companyName = "PromptMatrixStudio"; PlayerSettings.productName = "PromptMatrixGame";
            PlayerSettings.defaultScreenWidth = 1400; PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed; PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            AssetDatabase.SaveAssets();
        }
        public static void Verify()
        {
            Setup();
            using (var session = new DemoSession())
                Verification.Run(Environment.GetEnvironmentVariable("PROMPT_MATRIX_MANIFEST"), Environment.GetEnvironmentVariable("PROMPT_MATRIX_ORACLE"),
                    Environment.GetEnvironmentVariable("PROMPT_MATRIX_REPORT"), session);
        }
        [MenuItem("PromptMatrixGame/Build Windows Debug")]
        public static void BuildDebug()
        {
            Setup();
            var repo = Directory.GetParent(Application.dataPath).Parent.FullName;
            var root = PackageReader.Resolve(Path.Combine(repo, "TestResults", "UnityBuild"));
            var pending = Path.Combine(root, "Pending"); var latest = Path.Combine(root, "Latest"); var previous = Path.Combine(root, "Previous");
            Directory.CreateDirectory(root);
            // Only these fixed generated directories may be replaced; never delete arbitrary build targets.
            foreach (var folder in new[] { pending, previous })
                if (Directory.Exists(folder)) SafeDelete(root, folder);
            try
            {
                var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath }, locationPathName = Path.Combine(pending, "PromptMatrixGame.exe"),
                    target = BuildTarget.StandaloneWindows64, options = BuildOptions.Development | BuildOptions.AllowDebugging
                });
                if (result.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Unity Debug build failed: " + result.summary.result);
                if (Directory.Exists(latest)) Directory.Move(latest, previous);
                try { Directory.Move(pending, latest); }
                catch { if (Directory.Exists(previous)) Directory.Move(previous, latest); throw; }
                if (Directory.Exists(previous)) SafeDelete(root, previous);
                Debug.Log("PROMPT_MATRIX_BUILD_OK: " + Path.Combine(latest, "PromptMatrixGame.exe"));
            }
            finally { if (Directory.Exists(pending)) SafeDelete(root, pending); }
        }
        private static void SafeDelete(string root, string target)
        {
            var full = Path.GetFullPath(target);
            if (Path.GetDirectoryName(full) != Path.GetFullPath(root) || (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Refusing generated folder cleanup outside the build root.");
            Directory.Delete(full, true);
        }
    }
}
