using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEngine;

namespace PromptMatrixGame
{
    [Serializable] public class Oracle
    {
        public string character_id, customer_id, interaction_type_id, action_id, reaction_id, candidate_id, dialogue, narration, image_sha256;
    }
    [Serializable] public class VerificationReport
    {
        public bool allPassed;
        public string engine, configuration, error;
        public string[] checks;
        public Oracle result;
    }
    [Serializable] public class NormalOracle { public NormalTurnRecord[] turns; }
    [Serializable] public class NormalTurnRecord : Oracle { public int stamina, number; public string end_reason; }
    [Serializable] public class NormalVerificationReport
    {
        public bool allPassed;
        public string engine, configuration, error;
        public NormalTurnRecord[] turns;
    }
    public static partial class Verification
    {
        public static void RunNormal(string root, string reportPath, DemoSession session)
        {
            root = PackageReader.Resolve(root);
            reportPath = PackageReader.Resolve(reportPath);
            var oracle = JsonUtility.FromJson<NormalOracle>(File.ReadAllText(Path.Combine(root, "normal-wpf-oracle.json")));
            var manifest = Path.Combine(root, "ordered", "manifest.json");
            var report = new NormalVerificationReport { engine = Application.unityVersion, configuration = "Debug/Development" };
            var turns = new List<NormalTurnRecord>();
            try
            {
                Check(Application.isEditor || Debug.isDebugBuild, "Editor or development build required.");
                Check(oracle.turns?.Length > 0, "No WPF turns.");
                Check(session.Load(manifest) && session.IsNormalPlay, session.Message);
                var first = oracle.turns[0];
                Check(session.Select(session.Employees.Single(c => c.character_id == first.character_id),
                    session.Customers.Single(c => c.character_id == first.customer_id),
                    session.Interactions.Single(i => i.interaction_type_id == first.interaction_type_id))
                    && session.Start(), session.Message);
                foreach (var expected in oracle.turns)
                {
                    Check(session.Play(expected.action_id) && session.State == PlayState.Result && session.Image != null, session.Message);
                    var actual = new NormalTurnRecord
                    {
                        character_id = session.ResultCell.character_id,
                        customer_id = session.Customer.character_id,
                        interaction_type_id = session.ResultCell.interaction_type_id,
                        action_id = session.ResultCell.action_id,
                        reaction_id = session.ResultCell.reaction_id,
                        candidate_id = session.ResultVariant.id,
                        dialogue = session.ResultVariant.dialogue.ja,
                        narration = session.ResultVariant.narration.ja,
                        image_sha256 = Hash(session.ResultImagePath),
                        stamina = session.RemainingStamina,
                        number = session.TurnCount,
                        end_reason = session.EndReason
                    };
                    turns.Add(actual);
                    Check(JsonUtility.ToJson(actual) == JsonUtility.ToJson(expected), "WPF mismatch on turn " + actual.number);
                    Check(!session.Play(expected.action_id) && session.TurnCount == actual.number, "Duplicate action consumed a turn.");
                    Check(session.AdvanceResult() && session.State == (string.IsNullOrEmpty(expected.end_reason) ? PlayState.Playing : PlayState.Finished),
                        "Result advance did not reach the expected screen.");
                }
                Check(session.State == PlayState.Finished && session.HistorySummary.Length == turns.Count, "Final history is incomplete.");
                report.allPassed = true;
            }
            catch (Exception ex) { report.error = ex.ToString(); throw; }
            finally
            {
                report.turns = turns.ToArray();
                File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
            }
        }

        private static void Check(bool valid, string reason)
        {
            if (!valid) throw new InvalidOperationException(reason);
        }

        public static string Hash(string path)
        {
            using (var hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(PackageReader.Resolve(path)))).Replace("-", "").ToLowerInvariant();
        }
        public static void Run(string manifest, string oraclePath, string reportPath, DemoSession display)
        {
            var checks = new List<string>();
            var report = new VerificationReport { engine = Application.unityVersion, configuration = "Debug/Development" };
            var reportFile = PackageReader.Resolve(reportPath);
            Directory.CreateDirectory(Path.GetDirectoryName(reportFile));
            Action<bool, string> check = (valid, name) => { if (!valid) throw new InvalidOperationException(name); checks.Add(name); };
            Action<Action, string> rejects = (action, name) => { var rejected = false; try { action(); } catch (Exception ex) when (PackageReader.IsDataError(ex)) { rejected = true; } check(rejected, name); };
            try
            {
                check(Application.isEditor || Debug.isDebugBuild, "Editor or Debug development player only");
                var oracle = JsonUtility.FromJson<Oracle>(File.ReadAllText(PackageReader.Resolve(oraclePath)));
                var original = PackageReader.Resolve(manifest);
                var originalText = File.ReadAllText(original);
                var originalHash = Hash(original);
                var parsed = PackageReader.Load(original);
                var originalImage = PackageReader.ImagePath(Path.GetDirectoryName(original), parsed.scenes[0].variants[0].image);
                var originalImageHash = Hash(originalImage);
                var imageBytes = File.ReadAllBytes(originalImage);
                using (var session = new DemoSession())
                {
                    check(!session.Start() && !session.Play("match_partner"), "No package cannot start or play");
                    check(session.Load(original), "Moved exported package loads in Unity");
                    check(session.Employees.All(c => c.character_type == "employee") && session.Customers.All(c => c.character_type == "customer_or_player"), "Participant roles remain separate");
                    check(session.Employee.character_id == oracle.character_id && session.Customer.character_id == oracle.customer_id, "Same employee and customer as WPF");
                    check(session.AvailableActions.Length == 1 && session.AvailableActions[0].id == oracle.action_id, "Only included action offered");
                    check(session.MatchingFeatures == "丁寧", "Preferred features match employee features");
                    var other = session.Employees.FirstOrDefault(c => c != session.Employee);
                    if (other != null)
                    {
                        var employee = session.Employee;
                        check(session.Select(other, session.Customer, session.Interaction) && !session.CanStart && session.SelectionStatus.Contains("未収録"), "Unincluded employee cannot start");
                        session.Select(employee, session.Customer, session.Interaction);
                    }
                    check(session.Start() && session.TurnCount == 0, "Start waits for an action");
                    check(!session.Select(session.Employee, session.Customer, session.Interaction), "Participants locked during session");
                    check(!session.Play("not-included") && session.TurnCount == 0, "Unknown action consumes no turn");
                    check(session.Play(oracle.action_id) && session.State == PlayState.Result && session.Image != null && session.TurnCount == 1, "Unity decodes image before committing one turn");
                    report.result = new Oracle
                    {
                        character_id = session.ResultCell.character_id, customer_id = session.Customer.character_id,
                        interaction_type_id = session.ResultCell.interaction_type_id, action_id = session.ResultCell.action_id,
                        reaction_id = session.ResultCell.reaction_id, candidate_id = session.ResultVariant.id,
                        dialogue = session.ResultVariant.dialogue.ja, narration = session.ResultVariant.narration.ja,
                        image_sha256 = originalImageHash
                    };
                    check(report.result.character_id == oracle.character_id && report.result.interaction_type_id == oracle.interaction_type_id
                        && report.result.action_id == oracle.action_id && report.result.reaction_id == oracle.reaction_id, "Four cell IDs match WPF");
                    check(report.result.candidate_id == oracle.candidate_id && report.result.dialogue == oracle.dialogue && report.result.narration == oracle.narration, "Adopted candidate and Japanese text match WPF");
                    check(report.result.image_sha256 == oracle.image_sha256, "Image SHA256 matches WPF package");
                    check(!session.Play(oracle.action_id) && !session.Start() && session.TurnCount == 1, "Double action and start do not advance twice");
                    check(session.Finish() && session.State == PlayState.Finished && !session.Finish(), "Exactly one result ends session");
                    check(session.Replay() && session.Image == null && session.TurnCount == 0 && session.Play(oracle.action_id), "Replay resets state and displays same candidate");
                    session.ChooseParticipants();
                    var customer = session.Customers.FirstOrDefault(c => c != session.Customer);
                    if (customer != null)
                    {
                        check(session.Select(session.Employee, customer, session.Interaction) && session.MatchingFeatures == "なし", "Another customer has independent preferences");
                        check(session.Start() && session.Play(oracle.action_id) && session.ResultVariant.id == oracle.candidate_id, "Customer change still resolves employee cell");
                    }
                    session.ChooseParticipants();
                    check(session.State == PlayState.Selection && session.Image == null && session.TurnCount == 0, "Choose participants clears previous result");
                }
                // Invalid cases use a private copy; the supplied package stays read-only.
                var cases = PackageReader.Resolve(Path.Combine(Path.GetDirectoryName(reportFile), "cases-" + Guid.NewGuid().ToString("N")));
                Directory.CreateDirectory(Path.Combine(cases, "images"));
                var testManifest = Path.Combine(cases, "manifest.json"); var testImage = Path.Combine(cases, "images", "image.png");
                File.WriteAllText(testManifest, originalText); File.WriteAllBytes(testImage, imageBytes);
                using (var session = new DemoSession())
                {
                    check(session.Load(testManifest) && session.Start(), "Private copy starts for missing image test");
                    File.Delete(testImage);
                    check(!session.Play(oracle.action_id) && session.State == PlayState.Playing && session.TurnCount == 0 && session.Image == null, "Image removed after load does not consume turn");
                    File.WriteAllBytes(testImage, new byte[] { 1, 2, 3 });
                    check(!session.Play(oracle.action_id) && session.TurnCount == 0, "Corrupt image does not consume turn");
                    File.WriteAllBytes(testImage, imageBytes);
                    check(session.Play(oracle.action_id), "Restored image retries successfully");
                    check(!session.Load(testManifest + ".missing") && !session.HasPackage && session.Image == null, "Failed replacement clears old results");
                    // JsonUtility emits absent arrays as []. A schema-1 fixture cannot declare switch_outs.
                    void WriteLegacyFixture()
                    {
                        var json = JsonUtility.ToJson(parsed).Replace(",\"switch_outs\":[]", "");
                        File.WriteAllText(testManifest, json);
                    }
                    parsed.schema_version = 99; WriteLegacyFixture();
                    check(!session.Load(testManifest), "Unsupported schema rejected"); parsed.schema_version = 1;
                    parsed.characters = parsed.characters.Select(c => { c.character_type = "employee"; return c; }).ToArray();
                    WriteLegacyFixture();
                    check(session.Load(testManifest) && !session.CanStart && session.SelectionStatus.Contains("客、またはプレイヤーが不足"), "Missing customer role explained");
                    parsed = JsonUtility.FromJson<Package>(originalText);
                    foreach (var c in parsed.characters) c.character_type = "customer_or_player";
                    WriteLegacyFixture();
                    check(session.Load(testManifest) && !session.CanStart && session.SelectionStatus.Contains("従業員が不足"), "Missing employee role explained");
                    File.WriteAllText(testManifest, "{ invalid json"); check(!session.Load(testManifest), "Malformed manifest rejected");
                    File.WriteAllText(testManifest, originalText); File.Delete(testImage);
                    check(!session.Load(testManifest), "Missing image rejected at load"); File.WriteAllBytes(testImage, imageBytes);
                    foreach (var bad in new[] { "../outside.png", "C:/outside.png", "images/../../outside.png", "images\\outside.png" })
                        rejects(() => PackageReader.ImagePath(cases, bad), "Unsafe image path rejected: " + bad);
                    parsed = JsonUtility.FromJson<Package>(originalText); parsed.characters[0].feature_ids = new[] { "unregistered" };
                    rejects(() => PackageReader.Validate(parsed), "Unregistered feature rejected");
                    parsed = JsonUtility.FromJson<Package>(originalText); parsed.scope.cells[0].reaction_id = "normal";
                    rejects(() => PackageReader.Validate(parsed), "Scope mismatch rejected");
                }
                check(Hash(original) == originalHash && Hash(originalImage) == originalImageHash, "Source package unchanged");
                check(display.Load(original) && display.Start() && display.Play(oracle.action_id), "Final screen displays verified result");
                report.allPassed = true;
            }
            catch (Exception ex) { report.error = ex.ToString(); throw; }
            finally
            {
                report.checks = checks.ToArray(); File.WriteAllText(reportFile, JsonUtility.ToJson(report, true));
            }
            Debug.Log("PROMPT_MATRIX_VERIFY_OK: " + checks.Count);
        }
    }
}
