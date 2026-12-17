using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;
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
            {
                var report = Environment.GetEnvironmentVariable("PROMPT_MATRIX_REPORT");
                Verification.Run(Environment.GetEnvironmentVariable("PROMPT_MATRIX_MANIFEST"),
                    Environment.GetEnvironmentVariable("PROMPT_MATRIX_ORACLE"), report, session);
                var normalRoot = Environment.GetEnvironmentVariable("PROMPT_MATRIX_NORMAL_ROOT");
                if (!string.IsNullOrEmpty(normalRoot))
                {
                    Verification.RunNormal(normalRoot, Path.Combine(Path.GetDirectoryName(report), "unity-normal-editor-report.json"), session);
                    Verification.VerifyIndependent(Path.Combine(normalRoot, "independent"));
                }
                var previewRoot = Environment.GetEnvironmentVariable("PROMPT_MATRIX_PREVIEW_ROOT");
                if (!string.IsNullOrEmpty(previewRoot))
                {
                    Verification.RunPreview(previewRoot, Path.Combine(Path.GetDirectoryName(report), "unity-preview-editor-report.json"));
                    Verification.RunNormalV3(previewRoot, Path.Combine(Path.GetDirectoryName(report), "unity-normal-v3-editor-report.json"));
                }
            }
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
            VerifyNormalPlay(root);
            Verification.VerifyIndependent(Path.Combine(root, "independent"));
        }

        private static void VerifyNormalPlay(string root)
        {
            var suite = JsonUtility.FromJson<NormalSuite>(File.ReadAllText(Path.Combine(root, "NormalPlayCases.json")));
            var directory = Path.Combine(root, "ordered");
            var package = PackageReader.Load(Path.Combine(directory, "manifest.json"));
            var employee = package.scenes[0].character_id;
            var interaction = package.scenes[0].interaction_type_id;
            var customers = package.characters.Where(c => c.character_type == "customer_or_player").ToArray();
            NormalPlaySession Start(bool matches, int stamina = 5) => NormalPlayPackage.Start(package, directory, employee,
                customers.Single(c => (c.preferred_feature_ids.Length > 0) == matches).character_id, interaction, stamina);

            foreach (var scenario in suite.scenarios)
            {
                var session = Start(scenario.matches, scenario.stamina);
                CheckNormal(session.Matches == scenario.matches, scenario.name);
                for (var i = 0; i < scenario.turns.Length; i++)
                {
                    var expected = scenario.turns[i];
                    CheckNormal(session.TryPlay(expected.action, i, out var turn, out var error), scenario.name + " " + error);
                    var variant = package.scenes.Single(s => s.action_id == expected.action && s.reaction_id == expected.reaction).variants[0];
                    CheckNormal(turn.Number == i + 1 && session.History.Count == i + 1
                        && turn.Draw.NormalWeight == expected.weight && turn.Draw.ConfusedWeight == 100 - expected.weight
                        && turn.Draw.Roll == expected.roll && turn.Draw.ReactionId == expected.reaction
                        && session.Seed == uint.Parse(expected.seed) && session.Stamina == expected.remaining
                        && session.End.ToString() == expected.end && turn.Asset.CandidateId == variant.id
                        && turn.Asset.Dialogue == variant.dialogue.ja && turn.Asset.Narration == variant.narration.ja, scenario.name);
                    CheckNormal(!session.TryPlay(expected.action, i, out _, out _) && session.History.Count == i + 1
                        && session.Seed == uint.Parse(expected.seed), "stale request");
                }
                if (scenario.manual)
                    CheckNormal(session.TryEnd(scenario.turns.Length) && session.End == NormalPlayEnd.Manual
                        && session.History.Count == scenario.turns.Length && session.Seed == 2806597648u && session.Stamina == 4, "manual end");
            }

            foreach (var boundary in suite.boundaries)
            {
                try
                {
                    CheckNormal(NormalPlayRules.SelectReaction(boundary.roll, boundary.normal, boundary.confused) == boundary.reaction, "draw interval");
                }
                catch (InvalidDataException) when (boundary.normal == 0 && boundary.confused == 0 && string.IsNullOrEmpty(boundary.reaction))
                {
                    continue;
                }
            }

            var retry = Start(false);
            CheckNormal(retry.TryPlay("match_partner", 0, out var first, out _), "first turn");
            var image = first.Asset.ImagePath;
            var original = File.ReadAllBytes(image);
            try
            {
                File.WriteAllBytes(image, new byte[] { 1, 2, 3 });
                CheckNormal(!retry.TryPlay("match_partner", 1, out _, out var error) && error.Contains("match_partner × confused")
                    && retry.History.Count == 1 && retry.Stamina == 4 && retry.Seed == 2806597648u && retry.End == NormalPlayEnd.None, "asset rollback");
            }
            finally { File.WriteAllBytes(image, original); }
            CheckNormal(retry.TryPlay("match_partner", 1, out var second, out _) && second.Draw.Roll == 96
                && second.Draw.ReactionId == "confused" && retry.Seed == 4151180335u && retry.Stamina == 3
                && retry.History.Count == 2, "retry outcome");
            CheckNormal(retry.TryPlay("match_partner", 2, out var third, out _) && third.Draw.Roll == 25
                && retry.End == NormalPlayEnd.TurnLimit, "retry sequence");

            var partialDirectory = Path.Combine(root, "partial");
            var partial = PackageReader.Load(Path.Combine(partialDirectory, "manifest.json"));
            var partialSession = NormalPlayPackage.Start(partial, partialDirectory, employee, customers[0].character_id, interaction);
            CheckNormal(partialSession.AvailableActions.SequenceEqual(new[] { "match_partner" })
                && !partialSession.TryPlay("move_intensely", 0, out _, out _) && partialSession.Seed == 1077, "incomplete action");
            Debug.Log("PROMPT_MATRIX_NORMAL_PLAY_OK");
        }

        private static void CheckNormal(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException("Normal play: " + description);
        }

        [Serializable] private class NormalSuite { public NormalCase[] scenarios; public DrawBoundary[] boundaries; }
        [Serializable] private class NormalCase { public string name; public bool matches, manual; public int stamina; public ExpectedTurn[] turns; }
        [Serializable] private class ExpectedTurn { public string action, reaction, end, seed; public int weight, roll, remaining; }
        [Serializable] private class DrawBoundary { public string reaction; public int roll, normal, confused; }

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
