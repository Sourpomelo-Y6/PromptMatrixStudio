using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace PromptMatrixGame
{
    [Serializable] internal class PreviewSuite { public PreviewFixture[] packages; }
    [Serializable] internal class PreviewFixture { public string folder, mode; public int scene_count; public PreviewRow[] rows; }
    [Serializable] internal class PreviewRow : Cell
    {
        public string partner_id;
        public bool is_player;
        public int variant_index, width, height;
        public string candidate_id, image_sha256;
        public PreviewText[] lines;
    }
    [Serializable] internal class PreviewText { public string speaker, text; }
    [Serializable] internal class PreviewReport
    {
        public bool allPassed;
        public int comparisons;
        public string error;
        public string[] modes;
    }

    [Serializable] internal class IndependentSuite { public PreviewRow[] rows; public NormalV3Turn[] turns; }

    public static partial class Verification
    {
        internal static void VerifyRule2Packages(string root)
        {
            using var demo = new DemoSession();
            string Manifest(string folder) => Path.Combine(root, folder, "manifest.json");
            foreach (var folder in new[] { "v2-single", "v2-all", "v2-partial", "v2-empty" })
            {
                Check(demo.Load(Manifest(folder)) && demo.IsRuleV2 && demo.Independent, folder + " " + demo.Message);
                if (folder == "v2-empty")
                    Check(demo.Customers.Length == 0 && demo.AvailableActions.Length == 0, "No customer or basic action");
                else
                {
                    var basic = demo.Interactions.Single(i => i.name == "Basic4");
                    Check(demo.Select(demo.Employee, demo.Customer, basic), "Rule 2 selection");
                    var expected = folder == "v2-partial" ? new[] { "feint_stop" } :
                        new[] { "move_directly", "match_partner", "move_intensely", "feint_stop" };
                    Check(demo.AvailableActions.Select(a => a.id).OrderBy(id => id).SequenceEqual(expected.OrderBy(id => id))
                        && demo.SelectionStatus.Contains("ルール版2"), "Rule 2 actions " + folder);
                }
                Check(!demo.SupportsService, "Rule 2 cannot use the legacy service store");
                if (folder == "v2-empty") Check(!demo.CanStart && !demo.Start(), "Missing partner");
                else
                {
                    Check(demo.CanStart && demo.Start() && demo.RemainingStamina == 8, "Rule 2 start");
                    Check(demo.Finish() && demo.Rule2.State.End == Rules.NormalPlayEndV2.Cancelled, "Zero turn");
                }
            }
            Check(demo.Load(Manifest("v4-zero")) && !demo.IsRuleV2 && demo.CanStart && demo.SupportsService
                && demo.AvailableActions.Length == 2, "Version 4 zero means rule 1");
            foreach (var bad in new[] { "one", "unknown", "quoted", "fraction", "nullValue", "duplicate", "cell" })
                Check(!demo.Load(Manifest("v2-bad-" + bad)) && !demo.HasPackage, "Rejected invalid " + bad);
            Check(demo.Load(Manifest("single")) && !demo.IsRuleV2 && demo.CanStart && demo.SupportsService, "Return to rule 1");
            Debug.Log("PROMPT_MATRIX_RULE2_PACKAGES_OK");
        }

#if UNITY_EDITOR
        [Serializable] private class HeartSuite { public HeartCase[] cases; }
        [Serializable] private class HeartCase
        {
            public string folder, employee, customer, interaction;
            public int seed;
            public bool capture;
            public HeartStep[] steps;
        }
        [Serializable] private class HeartStep
        {
            public string action, tag, candidate, dialogue, partner, before, after, special, stateSeed, image;
            public int visit;
            public bool damage;
        }

        private static void VerifyHeartAssets(string root)
        {
            var suite = JsonUtility.FromJson<HeartSuite>(File.ReadAllText(Path.Combine(root, "hearts.json")));
            int turns = 0;
            foreach (var test in suite.cases)
            {
                var directory = Path.Combine(root, test.folder);
                var p = PackageReader.Load(Path.Combine(directory, "manifest.json"));
                p.characters.Single(c => c.character_id == test.employee).feature_ids = new[] { "test" };
                p.characters.Single(c => c.character_id == test.customer).preferred_feature_ids = new[] { "test" };
                var game = NormalPlayPackage.StartV2(p, directory, test.employee, test.customer, test.interaction,
                    (uint)test.seed, null, null);
                Check(game.HasCaptureCells == test.capture && game.AvailableActions.Count == 4, test.folder);
                foreach (var step in test.steps)
                {
                    var state = game.State;
                    if (step.damage)
                    {
                        var variant = p.scenes.Single(s => s.action_id == Rules.NormalPlayRulesV2.Together &&
                            s.reaction_id == "normal").variants[0];
                        var original = variant.image;
                        variant.image = "images/broken.png";
                        Check(!game.TryPlay(step.action, state.Turns, out _, out var failure, out _) &&
                            failure == Rules.ActionBlockV2.AssetFailure && state == game.State &&
                            game.History.Count == state.Turns, "Broken dedicated asset");
                        variant.image = original;
                    }
                    Check(game.TryPlay(step.action, state.Turns, out var turn, out _, out var error), step.tag + error);
                    var asset = turn.Asset;
                    Check(turn.AssetActionId + "/" + turn.ReactionId == step.tag && turn.AssetVisit == step.visit &&
                        turn.SpecialId == step.special && turn.After.Seed.ToString() == step.stateSeed &&
                        asset.CandidateId == step.candidate && Path.GetFileName(asset.ImagePath) == step.image &&
                        asset.Dialogue == step.dialogue && asset.PartnerDialogue == step.partner &&
                        asset.PreDialogueNarration == step.before && asset.Narration == step.after,
                        test.folder + " " + test.seed + " " + step.tag);
                    turns++;
                }
                if (!test.capture && test.seed == 48)
                    Check(game.Check(Rules.NormalPlayRulesV2.Capture) == Rules.ActionBlockV2.MissingCells, "Missing C");
            }
            Check(suite.cases.Length == 14 && turns == 68, "Special asset coverage");
            Debug.Log("PROMPT_MATRIX_HEART_ASSETS_OK: " + turns);
        }
#endif

        public static void VerifyIndependent(string root)
        {
            Check(Application.isEditor, "Editor required.");
            VerifyRule2Packages(root);
#if UNITY_EDITOR
            VerifyHeartAssets(root);
#endif
            var suite = JsonUtility.FromJson<IndependentSuite>(File.ReadAllText(Path.Combine(root, "wpf.json")));
            string Manifest(string folder) => Path.Combine(root, folder, "manifest.json");
            using var preview = new PackagePreview();
            preview.Open(PackageReader.Load(Manifest("empty")), Manifest("empty"));
            Check(preview.Partners.Length == 0 && preview.Lines().Count() == 1, "Employee only");
            preview.Open(PackageReader.Load(Manifest("all")), Manifest("all"));
            foreach (var row in suite.rows)
            {
                var type = preview.Interactions.Single(i => i.interaction_type_id == row.interaction_type_id);
                preview.SelectCell(preview.Employees.Single(e => e.character_id == row.character_id), type,
                    type.actions.Single(a => a.id == row.action_id), type.reactions.Single(r => r.id == row.reaction_id));
                preview.SelectPartner(preview.Partners.Single(p => p.character_id == row.partner_id));
                preview.SelectVariant(row.variant_index);
                Check(preview.IsPlayer == row.is_player && preview.VariantIndex == row.variant_index
                    && preview.Variant.id == row.candidate_id && preview.Image != null
                    && Hash(preview.ImagePath).Equals(row.image_sha256, StringComparison.OrdinalIgnoreCase)
                    && preview.Lines().SequenceEqual(row.lines.Select(line => (line.speaker, line.text))),
                    "Version 4 preview differs from WPF: " + row.Key);
            }

            using var session = new DemoSession();
            Check(session.Load(Manifest("single")) && session.Independent && session.SupportsService, session.Message);
            var player = session.Customers.Single(c => c.partner_role == "player");
            Check(session.Select(session.Employee, player, session.Interaction) && session.IsPlayer
                && !session.SelectRole(false) && session.MatchingFeatures == "Tea" && session.Start(), "Player selection");
            var first = suite.turns.First();
            var images = Path.Combine(root, "single", "images");
            var seed = session.NormalPlaySeed;
            var stamina = session.RemainingStamina;
            Directory.Move(images, images + ".off");
            try
            {
                Check(!session.Play(first.action_id) && session.TurnCount == 0 && session.NormalPlaySeed == seed
                    && session.RemainingStamina == stamina && session.NormalPlayHistory.Count == 0, "Failed image advanced session");
            }
            finally { Directory.Move(images + ".off", images); }
            foreach (var turn in suite.turns)
                Check(session.Play(turn.action_id) && MatchesNormalV3Turn(session, turn) && session.AdvanceResult(),
                    "Version 4 turn differs from WPF: " + turn.number);
            Check(session.Replay() && session.Play(first.action_id) && MatchesNormalV3Turn(session, first), "Version 4 replay");
            session.ChooseParticipants();
            Check(session.Select(session.Employee, session.Customers.First(c => c.partner_role == "customer"), session.Interaction)
                && !session.IsPlayer && session.MatchingFeatures == "なし" && session.Start() && session.Play(first.action_id)
                && session.ResultLines.All(line => line.Speaker != "客"), "Missing partner line or preference mismatch");
            Debug.Log($"PROMPT_MATRIX_INDEPENDENT_OK: {suite.rows.Length} previews, {suite.turns.Length} turns");
        }

        internal static PreviewSuite ReadPreviewSuite(string root) => JsonUtility.FromJson<PreviewSuite>(
            File.ReadAllText(PackageReader.Resolve(Path.Combine(root, "preview-wpf-oracle.json"))));

        public static void RunPreview(string root, string reportPath)
        {
            var report = new PreviewReport();
            var modes = new List<string>();
            try
            {
                Check(Application.isEditor || Debug.isDebugBuild, "Editor or development build required.");
                var suite = ReadPreviewSuite(root);
                Check(suite.packages.Length == 2, "Expected both version 3 scopes.");
                using var preview = new PackagePreview();
                foreach (var fixture in suite.packages)
                {
                    var path = PackageReader.Resolve(Path.Combine(root, fixture.folder, "manifest.json"));
                    var package = PackageReader.Load(path);
                    Check(package.schema_version == PackageReader.PreviewVersion && package.scope.mode == fixture.mode
                        && package.scenes.Length == fixture.scene_count, fixture.folder + ": wrong scope or cell count");
                    preview.Open(package, path);
                    foreach (var expected in fixture.rows)
                    {
                        var interaction = preview.Interactions.Single(type => type.interaction_type_id == expected.interaction_type_id);
                        preview.SelectCell(preview.Employees.Single(employee => employee.character_id == expected.character_id), interaction,
                            interaction.actions.Single(action => action.id == expected.action_id), interaction.reactions.Single(reaction => reaction.id == expected.reaction_id));
                        preview.SelectVariant(expected.variant_index);
                        preview.IsPlayer = expected.is_player;
                        var lines = preview.Lines().ToArray();
                        Check(preview.Cell.Identity == expected.Identity && preview.Variant.id == expected.candidate_id
                            && preview.Image != null && preview.Image.width == expected.width && preview.Image.height == expected.height
                            && Hash(preview.ImagePath).Equals(expected.image_sha256, StringComparison.OrdinalIgnoreCase)
                            && lines.SequenceEqual(expected.lines.Select(line => (line.speaker, line.text))),
                            fixture.folder + ": preview differs from WPF for " + expected.Key);
                        report.comparisons++;
                    }
                    Check(fixture.rows.Length == package.scenes.Sum(scene => scene.variants.Length * 2), "Preview oracle omitted a cell, variant or role.");
                    modes.Add(fixture.mode);

                    package.scenes = package.scenes.Skip(1).ToArray();
                    package.scope.cells = package.scope.cells.Where(cell => package.scenes.Any(scene => scene.Identity == cell.Identity)).ToArray();
                    var rejected = false;
                    try { PackageReader.Validate(package); }
                    catch (InvalidDataException ex) when (ex.Message.Contains("全有効セル")) { rejected = true; }
                    Check(rejected, fixture.folder + ": accepted missing cell despite complete scope");
                }
                Check(modes.Contains(PackageReader.InteractionScope) && modes.Contains(PackageReader.AllScope), "One version 3 scope was not verified.");
                report.allPassed = true;
            }
            catch (Exception ex) { report.error = ex.ToString(); throw; }
            finally
            {
                report.modes = modes.ToArray();
                File.WriteAllText(PackageReader.Resolve(reportPath), JsonUtility.ToJson(report, true));
            }
        }
    }
}
