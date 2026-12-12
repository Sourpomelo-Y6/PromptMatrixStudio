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
        public static void VerifyPackageReaders()
        {
            var root = Environment.GetEnvironmentVariable("PROMPT_MATRIX_READER_FIXTURES");
            if (string.IsNullOrWhiteSpace(root)) throw new InvalidOperationException("Fixture directory required.");
            root = PackageReader.Resolve(root);
            var suite = JsonUtility.FromJson<ReaderSuite>(File.ReadAllText(Path.Combine(root, "reader-suite.json")));
            foreach (var fixture in suite.cases)
            {
                var manifest = Path.Combine(root, fixture.name, "manifest.json");
                if (!string.IsNullOrEmpty(fixture.error))
                {
                    try { PackageReader.Load(manifest); }
                    catch (Exception ex) when (PackageReader.IsDataError(ex) && ex.Message.Contains(fixture.error))
                    {
                        continue;
                    }
                    throw new InvalidDataException(fixture.name + ": expected " + fixture.error);
                }

                var package = PackageReader.Load(manifest);
                if (package.schema_version != fixture.version || package.scenes.Length != fixture.cells.Length)
                    throw new InvalidDataException(fixture.name + ": unexpected version or cell count");
                foreach (var expected in fixture.cells)
                {
                    var variant = package.FindScene(expected)?.variants[0];
                    if (variant == null || variant.id != expected.candidate_id || variant.dialogue.ja != expected.dialogue
                        || variant.narration.ja != expected.narration || variant.image != expected.image)
                        throw new InvalidDataException(fixture.name + ": cell contents differ from WPF");
                    var bytes = File.ReadAllBytes(PackageReader.ImagePath(Path.GetDirectoryName(manifest), variant.image));
                    using (var sha = System.Security.Cryptography.SHA256.Create())
                        if (!BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").Equals(expected.image_sha256, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException(fixture.name + ": image differs from WPF");
                }
            }
            Debug.Log("PROMPT_MATRIX_READER_OK: " + suite.cases.Length);
        }

        [Serializable] private class ReaderSuite { public ReaderCase[] cases; }
        [Serializable] private class ReaderCase { public string name, error; public int version; public ReaderCell[] cells; }
        [Serializable] private class ReaderCell : Cell { public string candidate_id, dialogue, narration, image, image_sha256; }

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
