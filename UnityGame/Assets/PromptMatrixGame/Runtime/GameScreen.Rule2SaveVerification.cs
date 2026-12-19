using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using PromptMatrixGame.Rules;
using static PromptMatrixGame.Rules.NormalPlayRulesV2;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private void VerifyServiceScreenV2(string stage, Action<bool,string> check, Action<string> click)
        {
            void Shot(string label) => Capture(Path.Combine(serviceSaveRoot, label + ".png"), Screen.width, Screen.height);
            Button Control(string name) => exchangeView.Find("Controls/" + name).GetComponent<Button>();
            void Press(Button b)
            {
                check(b.isActiveAndEnabled && b.IsInteractable(), b.name);
                b.onClick.Invoke();
            }
            void Move(string action)
            {
                var button = Control("DemoAction:" + action);
                Press(button);
                button.onClick.Invoke();
                check(session.CanContinue && session.Image != null, "Single turn " + action);
            }
            void Read()
            {
                if (hasNextPage) Press(Control("Next"));
                Press(Control("Next"));
            }
            string DeskText(string key) => floorView.Find("Desk/" + key).GetComponent<Text>().text;
            standalone.Dispose();
            standalone = new DemoSession(387276917);
            manifest.text = Path.Combine(serviceSaveRoot, "package", "manifest.json");
            Press(loadButton);
            Press(transformCanvas.GetComponentsInChildren<Button>().Single(b => b.name == "EnterNormalFromPreview"));
            click("1席営業へ");
            check(serviceMode && serviceV2 != null, "Enter rule 2 service");
            var owner = serviceV2;
            var file = new ServiceSaveStoreV2(session, serviceSaveRoot);
            switch (stage)
            {
                case "g6-start":
                    click("次の客を迎える");
                    check(DeskText("Match").Contains("お茶好き"), "Show matching feature");
                    Shot("01-seating");
                    click("配席して開始");
                    check(owner.Generation == 1 && session.RemainingStamina == 8, "New seat");
                    using (new FileStream(file.LockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                        Press(Control("DemoAction:" + Intense));
                    check(owner.SaveError != null && session.TurnCount == 0 &&
                        exchangeView.Find("Save").GetComponent<Text>().text.Contains("保存できません"), "Show retry");
                    Shot("02-retry");
                    using (var other = new SingleSeatServiceV2(standalone, serviceSaveRoot))
                        check(other.Play(other.Revision, Intense), "Competing visit");
                    Press(Control("DemoAction:" + Match));
                    check(owner.ReloadRequired && owner.Session.TurnCount == 0, "Conflict leaves old session intact");
                    click("保存済みの営業を読み直す");
                    owner = serviceV2;
                    check(!owner.ReloadRequired && session.CanContinue && session.Rule2.State.LastAction == Intense,
                        "Reload winning turn");
                    Read();
                    foreach (var action in new[] { Match, Intense, Match }) { Move(action); Read(); }
                    check(owner.Generation == 9 && owner.SaveError == null, "Saved choices");
                    Shot("03-choice");
                    Move(NormalPlayRulesV2.Capture);
                    click("店内へ戻る");
                    check(viewingStore && VisitStamina == "体力 0/8" && VisitTurns == "5/5 手", "Store shows rule 2 limits");
                    Shot("04-store");
                    click("結果を確認する");
                    check(session.CanContinue && owner.Generation == 10, "Unread store return");
                    break;
                case "g6-read":
                    check(session.CanContinue && owner.Generation == 10 && session.Rule2.History.Last().SpecialCounts,
                        "Resume final unread");
                    Shot("05-resumed");
                    Read();
                    check(owner.Generation == 11 && owner.Pending.Fee == 700 && owner.Sales == 0, "Prepare full fee");
                    break;
                case "g6-pay":
                    check(DeskPhase == ServicePhase.Checkout && DeskText("Satisfaction").Contains("96") &&
                        DeskText("Fee").Contains("700") && DeskText("Details").Contains("+18"), "Restored receipt");
                    Shot("06-checkout");
                    using (new FileStream(file.LockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                        click("精算する");
                    check(owner.Pending != null && owner.Sales == 0 && owner.SaveError != null, "Retry checkout");
                    click("精算する");
                    check(owner.CompletedCount == 1 && owner.Sales == 700 && !DeskOccupied, "Confirmed receipt");
                    Shot("07-paid");
                    click("次の客を迎える");
                    click("配席して開始");
                    Press(Control("End"));
                    check(owner.Pending.Cancelled && DeskText("Satisfaction").Contains("対象外"), "Cancel pending");
                    Shot("08-cancel");
                    break;
                case "g6-manual":
                    click("取消を確定");
                    check(owner.CompletedCount == 1 && owner.Sales == 700, "Cancel once");
                    click("次の客を迎える");
                    click("配席して開始");
                    Move(Match); Read();
                    var quote = session.Rule2.ManualFeeEstimate;
                    check(Control("End").GetComponentInChildren<Text>().text.Contains(quote + "円"), "Quote");
                    Press(Control("End"));
                    check(owner.Pending.Fee == quote && DeskText("Basis").Contains("1/5"), "Manual checkout");
                    Shot("09-manual");
                    click("精算する");
                    check(owner.CompletedCount == 2 && owner.Sales == 700 + quote, "Manual posted");
                    click("単独交流へ戻る");
                    click("開始");
                    foreach (var action in new[] { Intense, Match, Intense, Match, NormalPlayRulesV2.Capture })
                    { Move(action); Read(); }
                    check(exchangeView.Find("Controls/Finished").GetComponent<Text>().text.Contains("700円"), "Standalone estimate");
                    Shot("10-standalone");
                    break;
                default: throw new ArgumentException(stage);
            }
        }

        private static void VerifyRule2Save(string stage, string path, string root, Action<bool,string> check)
        {
            using var source = new DemoSession(stage == "g5-seat" ? 387276917u : 1077u);
            check(source.Load(path) && source.IsRuleV2, "Load package " + source.Message);
            var slot = Path.Combine(root, "slot");
            var file = new ServiceSaveStoreV2(source, slot);
            string Hash() => Verification.Hash(file.SavePath);
            FileStream Lock() => new FileStream(file.LockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            if (stage == "g5-invalid")
            {
                string original = Hash();
                bool rejected = false;
                try { using var unexpected = new SingleSeatServiceV2(source, slot); }
                catch (Exception ex) when (PackageReader.IsDataError(ex)) { rejected = true; }
                check(rejected && Hash() == original, "Reject invalid checkpoint without writing");
                return;
            }

            string before = File.Exists(file.SavePath) ? Hash() : null;
            using var desk = new SingleSeatServiceV2(source, slot);
            check(before == null || before == Hash(), "Loading does not write");
            bool Seat() => desk.ReceiveCustomer(desk.Revision) &&
                desk.Seat(desk.Revision, desk.Session.Employee, desk.Session.Interaction);
            bool Play(string a) => desk.Play(desk.Revision, a);
            bool Read() => desk.ReadResult(desk.Revision);
            void Require(bool ok, string label) => check(ok, ok ? label : label + " " + desk.SaveError);
            var play = desk.Session;
            switch (stage)
            {
                case "g5-seat":
                    Require(desk.Generation == 0 && Seat() && desk.Generation == 1 && desk.Session.NormalPlayMatches,
                        "Persist fresh seat");
                    break;
                case "g5-result":
                    Require(desk.Generation == 1 && play.State == PlayState.Playing && play.NormalPlaySeed == 387276917 &&
                        play.TurnCount == 0 && play.RemainingStamina == 8, "Restore original seed and seat");
                    using (Lock())
                        Require(!Play(Intense) && desk.Session == play && before == Hash() && desk.Revision == 0 &&
                            desk.SaveError != null && !desk.ReloadRequired, "Failed turn rolls back");
                    using (var stale = new SingleSeatServiceV2(source, slot))
                    {
                        Require(Play(Intense) && desk.Generation == 2 && desk.SaveError == null, "Retry once");
                        string winner = Hash();
                        Require(!stale.Play(0, Match) && stale.ReloadRequired && stale.Session.TurnCount == 0 &&
                            !stale.Finish(0) && winner == Hash(), "Stale writer blocked");
                    }
                    break;
                case "g5-read":
                    Require(play.State == PlayState.Result && play.Image != null && play.TurnCount == 1 &&
                        !desk.Finish(0) && Read() && desk.Generation == 3, "Read first result once");
                    break;
                case "g5-final":
                    Require(play.State == PlayState.Playing && play.TurnCount == 1 &&
                        Play(Match) && Read() && Play(Intense) && Read() && Play(Match) && Read() && Play(NormalPlayRulesV2.Capture) &&
                        desk.Generation == 10 && desk.Pending == null, "Stop on final unread result");
                    break;
                case "g5-checkout":
                    Require(desk.Phase == ServicePhase.Serving && play.State == PlayState.Result && play.Image != null &&
                        play.Rule2.History[3].OpenRoll == 97 && play.Rule2.History[4].OpenRoll == 31 &&
                        play.Rule2.History[4].AssetActionId == Together && play.NormalPlaySeed == 1362698070 &&
                        desk.Pending == null && !desk.Finish(0), "Restore final special without early payment");
                    using (Lock())
                        Require(!Read() && desk.Session == play && before == Hash() && desk.Pending == null, "Read rollback");
                    Require(Read() && desk.Pending.Satisfaction == 96 && desk.Pending.Fee == 700, "Read to checkout");
                    break;
                case "g5-settle":
                    var bill = desk.Pending;
                    Require(desk.Generation == 11 && bill.Score.Special == 18 && desk.Sales == 0 &&
                        desk.SeatOccupied && bill.Fee == 700, "Restore unpaid receipt");
                    using (Lock())
                        Require(desk.Settle(bill.Id) == null && before == Hash() && desk.Pending == bill &&
                            desk.History.Count == 0, "Failed settlement keeps seat");
                    Require(desk.Settle(bill.Id) == bill && desk.Settle(bill.Id) == bill && desk.Generation == 12 &&
                        desk.Sales == 700 && !desk.SeatOccupied, "Settle once");
                    break;
                case "g5-cancel":
                    Require(desk.CompletedCount == 1 && desk.Sales == 700 && Seat() && !desk.Session.NormalPlayMatches &&
                        desk.Finish(desk.Revision) && desk.Generation == 14, "Prepare guest two cancellation");
                    break;
                case "g5-manual":
                    Require(desk.Pending.Cancelled && desk.Pending.Fee == 0 && desk.Settle(desk.Pending.Id) != null &&
                        desk.CompletedCount == 1 && desk.Sales == 700 && Seat() && desk.Session.NormalPlayMatches &&
                        Play(Match) && Read() && desk.Finish(desk.Revision) && desk.Generation == 19, "Cancel and prepare manual");
                    break;
                case "g5-complete":
                    Require(desk.Pending.End == NormalPlayEndV2.Manual && desk.Pending.Turns == 1 &&
                        desk.Pending.BaseFee == 500 && desk.Pending.Fee == 100 &&
                        desk.Settle(desk.Pending.Id) != null && desk.Generation == 20, "Restore manual proration");
                    break;
                case "g5-verify":
                    Require(desk.Sales == 800 && desk.CompletedCount == 2 && desk.History.Count == 3 &&
                        desk.History[1].Cancelled && desk.Settle(desk.History[0].Id) == desk.History[0] &&
                        desk.ReceiveCustomer(0) && play.Customer == play.Guests[1] && desk.TurnAway(desk.Revision) &&
                        before == Hash(), "Restore ledger, stale receipt and queue");
                    VerifyResumeRoutes(path, root, check);
                    break;
                case "g5-extra":
                    VerifyFallbackSave(root, check);
                    break;
                default: throw new ArgumentException(stage);
            }
        }

        private static void VerifyFallbackSave(string root, Action<bool,string> check)
        {
            string slot = Path.Combine(root, "fallback-slot");
            using var source = new DemoSession(387276917);
            check(source.Load(Path.Combine(root, "fallback", "manifest.json")), "Load fallback package");
            var store = new ServiceSaveStoreV2(source, slot);
            using var desk = new SingleSeatServiceV2(source, slot);
            check(desk.ReceiveCustomer(0) && desk.Seat(1, desk.Session.Employee, desk.Session.Interaction), "Fallback seat");
            using (var stale = new SingleSeatServiceV2(source, slot))
            {
                string original = File.ReadAllText(store.SavePath);
                string changed = original.Replace(desk.ActiveId.Value.ToString("N"), Guid.NewGuid().ToString("N"));
                File.WriteAllText(store.SavePath, changed);
                try
                {
                    check(!stale.Play(0, Intense) && stale.ReloadRequired && File.ReadAllText(store.SavePath) == changed,
                        "Detect same-generation replacement");
                }
                finally { File.WriteAllText(store.SavePath, original); }
            }
            foreach (var action in new[] { Intense, Match, Intense, Match })
                check(desk.Play(desk.Revision, action) && desk.ReadResult(desk.Revision), "Fallback action");
            check(desk.Play(desk.Revision, NormalPlayRulesV2.Capture), "Fallback final");
            using var moved = new DemoSession();
            check(moved.Load(Path.Combine(root, "relocated", "manifest.json")), "Relocated source");
            var image = desk.Session.ResultVariant.image;
            string name = PackageReader.ImagePath(Path.Combine(root, "relocated"), image);
            var hash = Verification.Hash(store.SavePath);
            File.Move(name, name + ".off");
            try
            {
                bool rejected = false;
                try { using var broken = new SingleSeatServiceV2(moved, slot); }
                catch (InvalidDataException) { rejected = true; }
                check(rejected && Verification.Hash(store.SavePath) == hash, "Missing image leaves checkpoint intact");
            }
            finally { File.Move(name + ".off", name); }
            using var resumed = new SingleSeatServiceV2(moved, slot);
            var last = resumed.Session.Rule2.History.Last();
            check(last.SpecialId == Together && last.AssetActionId == NormalPlayRulesV2.Capture &&
                resumed.Session.ResultLines.SequenceEqual(desk.Session.ResultLines) && resumed.ReadResult(0) &&
                resumed.Pending.Score.Special == 18 && resumed.Pending.Fee == 700, "Restore relocated fallback at full score");
        }

        private static void VerifyResumeRoutes(string path, string root, Action<bool,string> check)
        {
            foreach (uint seed in new uint[] { 1950, 601, 48, 387276917 })
            {
                using var source = new DemoSession(seed);
                check(source.Load(path), "Route source " + seed);
                var slot = Path.Combine(root, "route-" + seed);
                using var control = new SingleSeatServiceV2(source);
                using var first = new SingleSeatServiceV2(source, slot);
                foreach (var desk in new[] { control, first })
                {
                    if (seed == 1950) check(desk.ReceiveCustomer(0) && desk.TurnAway(desk.Revision), "Skip matched");
                    check(desk.ReceiveCustomer(desk.Revision) &&
                        desk.Seat(desk.Revision, desk.Session.Employee, desk.Session.Interaction), "Seat route " + seed);
                }
                var id = first.ActiveId;
                var actions = seed == 1950 ? new[] { Direct, Match, Match, Match, Intense }
                    : new[] { Intense, Match, Intense, Match, NormalPlayRulesV2.Capture };
                foreach (var action in actions)
                {
                    using var resumed = new SingleSeatServiceV2(source, slot);
                    if (control.Session.Rule2.State.RecoveryOnly)
                        check(resumed.Session.Rule2.State.RecoveryOnly && !resumed.Play(0, Intense), "Restore limited recovery");
                    check(resumed.ActiveId == id && resumed.Play(0, action) && control.Play(control.Revision, action),
                        "Same next action " + seed);
                    using var unread = new SingleSeatServiceV2(source, slot);
                    var a = control.Session;
                    var b = unread.Session;
                    var expected = a.Rule2.History.Last();
                    var actual = b.Rule2.History.Last();
                    check(b.State == PlayState.Result && b.NormalPlaySeed == a.NormalPlaySeed &&
                        b.ResultLines.SequenceEqual(a.ResultLines) && b.Image != null &&
                        actual.Asset.CandidateId == expected.Asset.CandidateId && actual.AssetVisit == expected.AssetVisit &&
                        actual.AssetActionId == expected.AssetActionId && actual.ReactionId == expected.ReactionId &&
                        actual.SpecialCounts == expected.SpecialCounts && actual.OpenRoll == expected.OpenRoll &&
                        actual.After.Stamina == expected.After.Stamina && actual.After.Intimacy == expected.After.Intimacy &&
                        actual.After.Burden == expected.After.Burden && actual.After.Excitement == expected.After.Excitement,
                        "Same unread tracks and state " + seed);
                    check(unread.ReadResult(0) && control.ReadResult(control.Revision), "Read route " + seed);
                }
                using var checkout = new SingleSeatServiceV2(source, slot);
                check(checkout.Pending.Id == id && checkout.Pending.End == control.Pending.End &&
                    checkout.Pending.Satisfaction == control.Pending.Satisfaction && checkout.Pending.Fee == control.Pending.Fee &&
                    checkout.Settle(id.Value) != null, "Same checkout " + seed);
                using var done = new SingleSeatServiceV2(source, slot);
                check(done.CompletedCount == 1 && done.Sales == control.Pending.Fee && done.History.Single().Id == id,
                    "Same ledger " + seed);
            }
        }
    }
}
