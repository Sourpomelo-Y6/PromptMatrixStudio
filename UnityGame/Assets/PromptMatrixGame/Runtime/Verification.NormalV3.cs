using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace PromptMatrixGame
{
    [Serializable] internal class NormalV3Suite { public NormalV3Case[] cases; }
    [Serializable] internal class NormalV3Case
    {
        public string folder, customer_id;
        public bool is_player, use_canvas;
        public int initial_seed, failed_turn;
        public string[] actions;
        public NormalV3Turn[] turns;
    }
    [Serializable] internal class NormalV3Turn : Cell
    {
        public string candidate_id, image_sha256, end_reason;
        public int width, height, number, stamina, roll;
        public long seed;
        public PreviewText[] lines;
    }
    [Serializable] internal class NormalV3Report
    {
        public bool allPassed;
        public string error;
        public int comparisons;
        public string[] checks;
    }

    public static partial class Verification
    {
        internal static NormalV3Suite ReadNormalV3Suite(string root) => JsonUtility.FromJson<NormalV3Suite>(
            File.ReadAllText(PackageReader.Resolve(Path.Combine(root, "normal-v3-wpf-oracle.json"))));

        internal static bool MatchesNormalV3Turn(DemoSession session, NormalV3Turn expected) =>
            session.State == PlayState.Result && session.ResultCell.Identity == expected.Identity
            && session.ResultVariant.id == expected.candidate_id && session.TurnCount == expected.number
            && session.RemainingStamina == expected.stamina && session.NormalPlaySeed == expected.seed
            && session.NormalPlayHistory[expected.number - 1].Draw.Roll == expected.roll && session.End.ToString() == expected.end_reason
            && session.Image != null && session.Image.width == expected.width && session.Image.height == expected.height
            && Hash(session.ResultImagePath).Equals(expected.image_sha256, StringComparison.OrdinalIgnoreCase)
            && session.ResultLines.SequenceEqual(expected.lines.Select(line => (line.speaker, line.text)));

        public static void RunNormalV3(string root, string reportPath)
        {
            var report = new NormalV3Report();
            var checks = new List<string>();
            try
            {
                Check(Application.isEditor || Debug.isDebugBuild, "Editor or development build required.");
                var suite = ReadNormalV3Suite(root);
                Check(suite.cases.Length > 0, "No WPF version 3 normal play cases.");
                foreach (var fixture in suite.cases)
                {
                    var path = Path.Combine(root, fixture.folder, "manifest.json");
                    using var session = new DemoSession((uint)fixture.initial_seed);
                    Check(session.Load(path) && session.IsFullInteraction && session.IsNormalPlay && !session.IsPlayer && !session.SupportsService,
                        fixture.folder + ": cannot open version 3 for solo play");
                    var first = fixture.turns[0];
                    Check(session.Select(session.Employees.Single(employee => employee.character_id == first.character_id),
                        session.Customers.Single(customer => customer.character_id == fixture.customer_id),
                        session.Interactions.Single(interaction => interaction.interaction_type_id == first.interaction_type_id))
                        && session.SelectRole(fixture.is_player) && session.AvailableActions.Select(action => action.id).SequenceEqual(fixture.actions)
                        && session.Start() && !session.SelectRole(!fixture.is_player), fixture.folder + ": selection or role lock differs from WPF");
                    foreach (var expected in fixture.turns)
                    {
                        if (expected.number == fixture.failed_turn)
                        {
                            var previous = fixture.turns[expected.number - 2];
                            Check(previous.Identity == expected.Identity, "Retry needs to use the same image as the previous turn.");
                            var imagePath = session.ResultImagePath;
                            File.Move(imagePath, imagePath + ".off");
                            try
                            {
                                Check(!session.Play(expected.action_id) && session.State == PlayState.Playing
                                    && session.TurnCount == previous.number && session.RemainingStamina == previous.stamina
                                    && session.NormalPlaySeed == previous.seed && session.NormalPlayHistory.Count == previous.number
                                    && session.ResultVariant.id == previous.candidate_id && session.Message.Contains(expected.reaction_id),
                                    "A missing image must leave the previous turn committed and allow a retry.");
                            }
                            finally { File.Move(imagePath + ".off", imagePath); }
                            checks.Add("Missing image preserves turn, stamina, RNG, history and variant.");
                        }
                        Check(session.Play(expected.action_id) && MatchesNormalV3Turn(session, expected),
                            fixture.folder + ": normal turn differs from WPF at " + expected.number + "／" + session.Message);
                        Check(!session.Play(expected.action_id) && session.TurnCount == expected.number && session.AdvanceResult(),
                            fixture.folder + ": result was counted twice or could not advance");
                        report.comparisons++;
                    }
                    Check(session.State == PlayState.Finished && session.Replay() && session.IsPlayer == fixture.is_player
                        && session.Play(first.action_id) && MatchesNormalV3Turn(session, first), fixture.folder + ": replay differs from WPF");
                    checks.Add(fixture.folder + ": completed and replayed with the WPF selection and role.");
                }

                using var blocked = new DemoSession();
                foreach (var fixture in new[] { (Folder: "v3-normal-no-supported-actions", Reason: "判定規則がある行動がありません"),
                    (Folder: "v3-normal-no-customer", Reason: "登録して再出力") })
                {
                    var path = Path.Combine(root, fixture.Folder, "manifest.json");
                    Check(blocked.Load(path) && !blocked.CanStart && !blocked.Start() && blocked.Message.Contains(fixture.Reason), fixture.Folder);
                    using var preview = new PackagePreview();
                    preview.Open(PackageReader.Load(path), path);
                    Check(preview.Image != null, fixture.Folder + ": asset preview is unavailable");
                    checks.Add(fixture.Folder + ": start blocked and asset preview available.");
                }
                Check(!blocked.Load(Path.Combine(root, "v3-normal-unknown-rule", "manifest.json")) && !blocked.HasPackage
                    && blocked.Message.Contains("ルール版"), "Unsupported version 3 rule was accepted.");
                checks.Add("Unsupported version 3 rule rejected.");
                report.allPassed = true;
            }
            catch (Exception ex) { report.error = ex.ToString(); throw; }
            finally
            {
                report.checks = checks.ToArray();
                File.WriteAllText(PackageReader.Resolve(reportPath), JsonUtility.ToJson(report, true));
            }
        }
    }
}
