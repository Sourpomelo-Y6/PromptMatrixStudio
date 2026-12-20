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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Each scenario gets its own copy. The live checkout and source fixture remain untouched.
        private void VerifyReplacement(Action<bool, string> check, Action<string> click)
        {
            var live = serviceV2;
            var original = File.ReadAllBytes(live.VerificationStore.SavePath);
            int generation = session.IsRuleV3 ? 10 : 19;
            int sales = session.IsRuleV3 ? 0 : 700;
            var id = live.Pending.Id;
            check(live.Generation == generation && live.Sales == sales && live.Pending.Fee == 80, "Pending checkpoint");
            const int remove = unchecked((int)0x80070497);
            const int sharing = unchecked((int)0x80070020);
            const int other = unchecked((int)0x80070498);

            foreach (var scenario in new[] { "persistent", "other", "original", "temp", "missing", "mixed", "sharing" })
            {
                var root = Path.Combine(serviceSaveRoot, "probe", scenario);
                var path = new ServiceSaveStoreV2(standalone, root).SavePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, original);
                using var desk = new SingleSeatServiceV2(standalone, root);
                var store = desk.VerificationStore;
                int calls = 0;
                string staged = null;
                var changed = (byte[])original.Clone();
                changed[0] ^= 1;
                store.BeforeReplaceForTest = (temp, attempt) =>
                {
                    if (attempt == 0) staged = temp;
                    if (staged != temp || calls++ != attempt) throw new InvalidOperationException("Unexpected replace sequence");
                    if (scenario == "sharing" || (scenario == "mixed" && attempt == 3)) return;
                    if (attempt == 0 || scenario == "persistent" || scenario == "mixed")
                        throw new IOException("Injected replace failure", scenario == "other" ? other :
                            scenario == "mixed" && attempt == 1 ? sharing : remove);
                };
                FileStream reader = null;
                try
                {
                    if (scenario == "sharing")
                        reader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                    store.OnReplaceRetry = n =>
                    {
                        reader?.Dispose();
                        if (scenario == "original") File.WriteAllBytes(path, changed);
                        if (scenario == "missing") File.Delete(staged);
                        if (scenario == "temp")
                        {
                            var data = File.ReadAllBytes(staged);
                            data[0] ^= 1;
                            File.WriteAllBytes(staged, data);
                        }
                    };
                    var receipt = desk.Settle(id);
                    check(!File.Exists(staged), scenario + " no staging residue");
                    if (scenario == "mixed" || scenario == "sharing")
                    {
                        check(receipt?.Id == id && desk.Sales == sales + 80 && desk.Generation == generation + 1 &&
                            calls == (scenario == "mixed" ? 4 : 2), scenario + " retry success");
                        check(desk.Settle(id) == receipt && desk.Generation == generation + 1, scenario + " stale post");
                    }
                    else
                    {
                        check(receipt == null && desk.Pending?.Id == id && desk.Sales == sales &&
                            desk.Generation == generation && desk.SaveError != null &&
                            calls == (scenario == "persistent" ? 4 : 1), scenario + " rollback");
                        check(desk.ReloadRequired == (scenario == "original") &&
                            File.ReadAllBytes(path).SequenceEqual(scenario == "original" ? changed : original),
                            scenario + " preserve checkpoint");
                    }
                }
                finally { reader?.Dispose(); }
            }

            check(original.SequenceEqual(File.ReadAllBytes(live.VerificationStore.SavePath)), "Live checkpoint intact");
            var button = floorView.Find("Desk/CheckoutAction").GetComponent<Button>();
            try
            {
                live.VerificationStore.BeforeReplaceForTest = (_, attempt) =>
                    throw new IOException("Injected persistent failure", remove);
                click("精算する");
                check(live.Generation == generation && live.Pending?.Id == id && live.Sales == sales &&
                    original.SequenceEqual(File.ReadAllBytes(live.VerificationStore.SavePath)), "Unpaid after retry limit");
                Capture(Path.Combine(serviceSaveRoot, "unpaid.png"), Screen.width, Screen.height);
                var retry = floorView.Find("Desk/CheckoutAction").GetComponent<Button>();
                live.VerificationStore.BeforeReplaceForTest = (_, attempt) =>
                {
                    if (attempt == 0) throw new IOException("Injected transient failure", remove);
                };
                click("精算を再試行");
                button.onClick.Invoke();
                retry.onClick.Invoke();
                check(live.Generation == generation + 1 && live.Sales == sales + 80 &&
                    live.History.Last().Id == id && !live.SeatOccupied, "Recovered once");
                Capture(Path.Combine(serviceSaveRoot, "paid.png"), Screen.width, Screen.height);
            }
            finally { live.VerificationStore.BeforeReplaceForTest = null; }
            using var restored = new SingleSeatServiceV2(standalone, serviceSaveRoot);
            check(restored.Generation == generation + 1 && restored.Sales == sales + 80 &&
                restored.History.Count(r => r.Id == id) == 1 && restored.Settle(id) == restored.History.Last(),
                "Reload exactly one receipt");
        }
#endif

        private void VerifySwitching(string stage, Action<bool,string> check, Action<string> click)
        {
            void Shot(string name) => Capture(Path.Combine(serviceSaveRoot, name + ".png"), Screen.width, Screen.height);
            Button Control(string name) => exchangeView.Find("Controls/" + name).GetComponent<Button>();
            void Press(Button button)
            {
                check(button.isActiveAndEnabled && button.IsInteractable(), button.name);
                button.onClick.Invoke();
                button.onClick.Invoke();
            }
            void Move()
            {
                Press(Control("DemoAction:match_partner"));
                check(session.CanContinue && !session.IsTransition, "Action result");
                while (session.CanContinue) Press(Control("Next"));
            }
            void Choose(string target)
            {
                Press(Control("Switch"));
                check(!Control("Choose:D").interactable, "No basic actions");
                Press(Control("Choose:" + target));
            }
            void Change(string id, int frames)
            {
                Choose(id);
                Press(Control("CommitSwitch"));
                check(session.IsTransition && session.Transitions[session.TurnCount].Length == frames, "Frames " + id);
                while (session.CanContinue) Press(Control("Next"));
            }

            manifest.text = Path.Combine(serviceSaveRoot, "package", "manifest.json");
            Press(loadButton);
            check(preview.HasPackage, "Load " + session.Message);
            Press(transformCanvas.GetComponentsInChildren<Button>().Single(b => b.name == "EnterNormalFromPreview"));
            check(session.IsRuleV3 && session.CanStart, "Rule 3");
            void Trace(string route)
            {
                var game = session.Rule3;
                var rows = game.History.Select(e =>
                {
                    var a = e.After;
                    var asset = e.Action?.Asset.CandidateId ?? session.StartVariant(e.To)?.id ?? "-";
                    int frames = session.Transitions.TryGetValue(a.Turns, out var pages) ? pages.Length : 0;
                    return $"{e.Kind}|{e.From}|{e.To}|{game.TurnLimit - a.Turns}|{a.Stamina}|{a.Intimacy}|{a.Excitement}|{a.Burden}|{a.Seed}|{asset}|{frames}";
                });
                File.WriteAllLines(Path.Combine(serviceSaveRoot, route + ".txt"),
                    rows.Append($"{game.State.End}|{game.Score.Total}|{game.Score.Fee}"));
            }
            if (stage == "i5-solo")
            {
                var optional = PackageReader.Load(Path.Combine(serviceSaveRoot, "optional", "manifest.json"));
                check(optional.switch_outs.Single().narration == null, "Optional narration");
                click("単独交流を開始");
                check(session.Limit == 10 && session.RemainingStamina == 17 && !Control("Switch").interactable, "Initial");
                Move();
                Shot("01-actions");
                Choose("B");
                Press(Control("Back"));
                check(session.TurnCount == 1, "No cost");
                Change("B", 2);
                Move();
                Change("C", 1);
                check(session.Image == null, "Text only");
                Shot("02-text");
                Move();
                Change("A", 1);
                check(session.Image != null, "Start only");
                Move();
                Change("C", 2);
                check(session.Image == null, "Exit then text");
                Move();
                Move();
                check(session.Score.Total == 69 && session.Score.Fee == 600 && session.TurnCount == 10, "WPF score");
                File.WriteAllLines(Path.Combine(serviceSaveRoot, "turns.txt"), session.Rule3.History
                    .Where(e => e.Action != null).Select(e => $"{e.After.Turns} {e.Action.Asset.CandidateId} {e.After.Seed}"));
                Trace("multiple");
                Shot("03-score");
                OpenHistory();
                var turns = historyView.GetComponentsInChildren<ScrollRect>();
                Canvas.ForceUpdateCanvases();
                foreach (var scroll in turns) scroll.verticalNormalizedPosition = 0;
                Shot("03-tail");
                CloseHistory();
                Press(Control("Replay"));
                check(session.Interaction.interaction_type_id == "A" && session.TurnCount == 0, "Replay from A");
                Move();
                Change("B", 2);
                Move();
                Change("A", 1);
                Press(Control("End"));
                Press(finishDialog.Find("Dialog/Accept").GetComponent<Button>());
                check(session.Score.Total == 39 && session.Score.Fee == 80, "Solo manual");
                Trace("return");
                Press(Control("Replay"));
                for (int i = 0; i < 10; i++) Move();
                Trace("fixed");
                return;
            }

            click("1席営業へ");
            check(serviceMode && serviceV2 != null, "Enter service");
            var owner = serviceV2;
            var store = owner.VerificationStore;
            FileStream Block() => new FileStream(store.LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            switch (stage)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                case "i5-replace":
                    VerifyReplacement(check, click);
                    break;
#endif
                case "i5-before":
                    click("次の客を迎える");
                    click("配席して開始");
                    Move();
                    check(owner.Generation == 3, "Seat and action");
                    Choose("B");
                    check(owner.Generation == 3 && session.Interaction.interaction_type_id == "A", "Selection not saved");
                    break;
                case "i5-exit":
                    check(owner.Generation == 3 && session.State == PlayState.Playing && session.TurnCount == 1 &&
                        session.Interaction.interaction_type_id == "A", "Resume before switch");
                    Choose("B");
                    Shot("04-choice");
                    var initial = session;
                    var before = File.ReadAllBytes(store.SavePath);
                    using (Block()) Press(Control("CommitSwitch"));
                    check(session == initial && session.TurnCount == 1 && owner.Generation == 3 && owner.SaveError != null &&
                        before.SequenceEqual(File.ReadAllBytes(store.SavePath)), "Switch write rollback");
                    Shot("05-retry");
                    using (var stale = new SingleSeatServiceV2(standalone, serviceSaveRoot))
                    {
                        Press(Control("CommitSwitch"));
                        check(!stale.Switch(stale.Revision, "B") && stale.ReloadRequired && stale.Generation == 3, "Conflict");
                    }
                    check(owner.Generation == 4 && session.NextFrame && session.TurnCount == 2 &&
                        session.Interaction.interaction_type_id == "B" && session.RemainingStamina == 16, "Exit unread");
                    Shot("06-exit");
                    break;
                case "i5-start":
                case "i5-read":
                    check(session.NextFrame && session.FrameIndex == 0 && session == unreadResume && owner.Generation == 4,
                        "Resume first page");
                    Shot("07-resume");
                    Press(Control("Next"));
                    check(session.FrameIndex == 1 && session.CanContinue && owner.Generation == 4, "Page only");
                    Shot("08-start");
                    click("店内へ戻る");
                    Shot("08-floor");
                    click("結果を確認する");
                    check(session.FrameIndex == 1 && owner.Generation == 4, "Floor preserves unread");
                    OpenHistory();
                    Shot("09-history");
                    CloseHistory();
                    check(session.FrameIndex == 1 && owner.Generation == 4, "History preserves unread");
                    if (stage == "i5-start") break;
                    using (Block()) Press(Control("Next"));
                    check(session.CanContinue && session.FrameIndex == 1 && owner.Generation == 4 && owner.SaveError != null,
                        "Read rollback");
                    Press(Control("Next"));
                    check(owner.Generation == 5 && session.State == PlayState.Playing, "Switch read");
                    break;
                case "i5-finish":
                    check(owner.Generation == 5 && session.TurnCount == 2 && session.FrameIndex == 1 &&
                        !Control("Switch").interactable, "Read restored");
                    Move();
                    Change("A", 1);
                    check(session.Estimate == 80 && session.ActionsTaken == 2 && session.TurnCount == 4, "WPF quote");
                    Press(Control("End"));
                    Shot("10-confirm");
                    Press(finishDialog.Find("Dialog/Accept").GetComponent<Button>());
                    check(owner.Pending.Satisfaction == 39 && owner.Pending.Fee == 80 && owner.Generation == 10, "Pending");
                    Shot("11-pending");
                    break;
                case "i5-pay":
                    check(owner.Pending.Fee == 80 && owner.Sales == 0 && owner.Generation == 10, "Pending restored");
                    var id = owner.Pending.Id;
                    using (new FileStream(store.SavePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                        click("精算する");
                    check(owner.Pending != null && owner.Generation == 10 && owner.Sales == 0, "Sharing violation");
                    click("精算を再試行");
                    check(owner.Settle(id) == owner.History.Single() && owner.Generation == 11 && owner.Sales == 80,
                        "Idempotent settlement");
                    Shot("12-paid");
                    break;
                case "i5-paid":
                    check(owner.History.Count == 1 && owner.Sales == 80 && !owner.SeatOccupied &&
                        owner.Generation == 11, "Ledger restored");
                    var json = File.ReadAllText(store.SavePath);
                    void Reject(string oldText, string newText)
                    {
                        var root = Path.Combine(serviceSaveRoot, "invalid");
                        var file = new ServiceSaveStoreV2(standalone, root);
                        Directory.CreateDirectory(Path.GetDirectoryName(file.SavePath));
                        check(json.Contains(oldText), "Fixture " + oldText);
                        File.WriteAllText(file.SavePath, json.Replace(oldText, newText));
                        try { using var invalid = new SingleSeatServiceV2(standalone, root); }
                        catch (InvalidDataException) { check(true, "Rejected " + newText); return; }
                        throw new InvalidOperationException("Accepted " + newText);
                    }
                    Reject("\"turn_limit\":10", "\"turn_limit\":20");
                    Reject("\"initial_stamina\":17", "\"initial_stamina\":18");
                    Reject("\"to\":\"B\"", "\"to\":\"D\"");
                    Reject("\"from\":\"B\"", "\"from\":\"A\"");
                    Reject("B-start-normal-1", "A-start-normal-1");
                    Reject("B-match_partner", "A-match_partner");
                    Reject("\"fee\":80", "\"fee\":90");
                    Reject("\"read\":true", "\"read\":false");
                    break;
                default: throw new InvalidOperationException(stage);
            }
        }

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
            standalone = new DemoSession(stage == "g6-h1-refusal" ? 1950u : 387276917u);
            manifest.text = Path.Combine(serviceSaveRoot, "package", "manifest.json");
            Press(loadButton);
            var enter = transformCanvas.GetComponentsInChildren<Button>().Single(b => b.name == "EnterNormalFromPreview");
            Press(enter);
            if (stage == "g6-h1-play" || stage == "g6-h1-preview")
            {
                check(session.IsRuleV2 && session.AvailableActions.Length == 4, "Ready for manual play");
                return;
            }
            if (stage == "g6-h2-A")
            {
                Shot("01-selection");
                var scroll = choices.GetComponentInParent<ScrollRect>();
                var buttons = modePanel.GetComponentsInChildren<Button>();
                bool Visible(Button b)
                {
                    var corners = new Vector3[4];
                    ((RectTransform)b.transform).GetWorldCorners(corners);
                    return b.IsInteractable() && corners.All(p => RectTransformUtility.RectangleContainsScreenPoint(
                        modePanel, RectTransformUtility.WorldToScreenPoint(cameraView, p), cameraView));
                }
                check(buttons.Length == 2 && buttons.All(Visible), "Both modes visible");
                var position = buttons[0].transform.position;
                for (int i = 0; i < 12; i++) RowText(choices, "追加参加者 " + (i + 1));
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(choices);
                scroll.verticalNormalizedPosition = 0;
                Shot("01-scrolled");
                check(buttons.All(Visible) && buttons[0].transform.position == position, "Fixed mode buttons");
                click("単独交流を開始");
                foreach (var action in new[] { Intense, Match, Intense, Match, NormalPlayRulesV2.Capture })
                { Move(action); Read(); }
                check(exchangeView.Find("Controls/Finished").GetComponent<Text>().text.Contains("700円"), "Solo quote");
                Shot("02-solo");
                Press(exchangeView.Find("Return").GetComponent<Button>());
            }
            click("1席営業へ");
            check(serviceMode && serviceV2 != null, "Enter rule 2 service");
            var owner = serviceV2;
            var file = new ServiceSaveStoreV2(session, serviceSaveRoot);
            void OpenAndReturn(string shot)
            {
                var before = File.ReadAllText(file.SavePath);
                var state = session.Rule2.State;
                var end = Control("End");
                Press(end);
                check(finishDialog != null && !end.IsInteractable(), "Modal blocks exchange");
                end.onClick.Invoke();
                if (shot != null) Shot(shot);
                click("行動に戻る");
                check(finishDialog == null && session.Rule2.State == state && File.ReadAllText(file.SavePath) == before,
                    "Back leaves slot and state unchanged");
            }
            void FinishVisit()
            {
                Press(Control("End"));
                var accept = finishDialog.Find("Dialog/Accept").GetComponent<Button>();
                Press(accept);
                accept.onClick.Invoke();
            }
            switch (stage)
            {
                case "g6-h2-A":
                    check(owner.Generation == 0 && owner.Sales == 0 && !File.Exists(file.SavePath), "Solo has no ledger");
                    Shot("03-floor");
                    click("次の客を迎える");
                    click("配席して開始");
                    foreach (var action in new[] { Intense, Match, Intense, Match, NormalPlayRulesV2.Capture })
                    { Move(action); Read(); }
                    check(owner.Sales == 0 && owner.Pending.Satisfaction == 96 && owner.Pending.Fee == 700, "Unpaid");
                    check(DeskText("Special/Label") == "同時発動 +18" && DeskText("Basis").Contains("80～100点"), "Bill detail");
                    Shot("04-bill");
                    click("精算する");
                    check(owner.CompletedCount == 1 && owner.Sales == 700 && !DeskOccupied, "Posted");
                    Shot("05-paid");
                    break;
                case "g6-h2-B":
                    click("次の客を迎える");
                    Shot("01-match");
                    click("見送る");
                    click("次の客を迎える");
                    Shot("02-other");
                    click("配席して開始");
                    check(owner.History.Count == 0 && !session.NormalPlayMatches, "Skip without receipt");
                    click("店内へ戻る");
                    Shot("03-floor");
                    click("交流画面を開く");
                    check(session.TurnCount == 0 && session.RemainingStamina == 8 && owner.Generation == 1, "Unchanged seat");
                    Shot("04-return");
                    OpenAndReturn("04-confirm");
                    using (new FileStream(file.LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                        FinishVisit();
                    check(owner.Generation == 1 && owner.Pending == null && owner.SaveError != null, "Cancel save rollback");
                    FinishVisit();
                    Shot("05-cancel");
                    using (new FileStream(file.LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                        click("取消を確定");
                    check(owner.Generation == 2 && owner.Pending.Cancelled && owner.History.Count == 0, "Uncommitted cancel receipt");
                    Shot("05-retry");
                    click("取消を再試行");
                    check(owner.History.Count == 1 && owner.CompletedCount == 0 && owner.Sales == 0 && !DeskOccupied, "Cancelled");
                    Shot("06-done");
                    break;
                case "g6-h5-close":
                    check(owner.Generation == 3 && session.Rule2.State.RecoveryOnly, "Before interrupted confirmation");
                    Press(Control("End"));
                    check(finishDialog != null && UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject ==
                        finishDialog.Find("Dialog/Back").gameObject, "Default focus returns safely");
                    break;
                case "g6-h2-C":
                    check(session.Rule2.State.RecoveryOnly, "Restricted");
                    check(owner.Generation == 3 && finishDialog == null, "Restart discards unconfirmed finish");
                    Shot("01-recovery");
                    OpenAndReturn(null);
                    Move(Match); Read();
                    check(session.Rule2.ManualFeeEstimate == 160 && session.RemainingStamina == 6, "Quote");
                    Shot("02-estimate");
                    OpenAndReturn("02-confirm");
                    FinishVisit();
                    check(owner.Pending.Satisfaction == 25 && owner.Pending.Fee == 160, "Manual amount");
                    Shot("03-manual");
                    click("精算する");
                    check(owner.Sales == 160 && owner.CompletedCount == 1, "Paid");
                    Shot("04-paid");
                    break;
                case "g6-h2-D":
                case "g6-h2-resume":
                    check(owner.Generation == 10 && session.CanContinue && hasNextPage, "Unread first page");
                    check(exchangeView.Find("Message/Resume") != null, "Resume notice");
                    if (stage == "g6-h2-D")
                    {
                        Shot("01-before");
                        Press(Control("Next"));
                        check(session.CanContinue && owner.Generation == 10 && exchangeView.Find("Message/Resume") == null, "Still unread");
                        Shot("02-interrupt");
                        break;
                    }
                    Shot("03-resumed");
                    Press(Control("Next"));
                    using (new FileStream(file.LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                        Press(Control("Next"));
                    check(owner.Generation == 10 && owner.SaveError != null && session.CanContinue &&
                        exchangeView.Find("Save").GetComponent<Text>().text.Contains("読了"), "Read rollback");
                    Shot("03-read-error");
                    Press(Control("Next"));
                    check(owner.Generation == 11 && owner.Pending.Fee == 700 && owner.Sales == 0, "Restored bill");
                    check(DeskText("Special/Label") == "同時発動 +18" && DeskText("Basis").Contains("80～100点"), "Bill detail");
                    Shot("04-bill");
                    click("精算する");
                    check(owner.Sales == 700 && owner.Generation == 12, "Posted once");
                    Shot("05-paid");
                    break;
                case "g6-h2-E":
                    using (new FileStream(file.LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                        click("精算する");
                    check(owner.Generation == 11 && owner.SaveError != null && owner.Sales == 0, "Locked");
                    check(floorView.Find("Desk/Warning") != null && floorView.Find("Navigation/Guide").GetComponent<Text>().text.Contains("現在の売上"), "Unpaid guide");
                    Shot("01-error");
                    var retry = floorView.Find("Desk/CheckoutAction").GetComponent<Button>();
                    check(retry.GetComponentInChildren<Text>().text == "精算を再試行", "Retry action");
                    var original = File.ReadAllBytes(file.SavePath);
                    int retries = 0;
                    var store = owner.VerificationStore;
                    try
                    {
                        store.OnReplaceRetry = n => retries = n;
                        using (new FileStream(file.SavePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                            Press(retry);
                        Debug.Log($"Case E: retries={retries}, error={owner.SaveError}");
                        check(retries == ServiceSaveStoreV2.MaxReplaceRetries && owner.SaveError != null &&
                            owner.Generation == 11 && owner.Sales == 0 && owner.CompletedCount == 0 &&
                            original.SequenceEqual(File.ReadAllBytes(file.SavePath)), "Persistent sharing rollback");

                        retry = floorView.Find("Desk/CheckoutAction").GetComponent<Button>();
                        retries = 0;
                        using (var reader = new FileStream(file.SavePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                        {
                            store.OnReplaceRetry = n => { retries = n; reader.Dispose(); };
                            Press(retry);
                        }
                        check(retries == 1 && owner.SaveError == null, "Transient sharing recovered");
                    }
                    finally { store.OnReplaceRetry = null; }
                    retry.onClick.Invoke();
                    check(owner.Generation == 12 && owner.Sales == 700 && owner.CompletedCount == 1, "Retried");
                    var ledger = new System.Collections.Generic.List<ServiceReceiptV2>();
                    using (file.Load(standalone, ledger, out _))
                        check(file.Generation == 12 && file.ActiveId == null && ledger.Count == 1 &&
                            ledger[0].Fee == 700, "Reload single receipt");
                    Shot("02-paid");
                    break;
                case "g6-h1-refusal":
                    click("次の客を迎える");
                    click("見送る");
                    click("次の客を迎える");
                    click("配席して開始");
                    check(!session.NormalPlayMatches && owner.Generation == 1, "Seat unmatched guest after skip");
                    Move(Direct);
                    Read();
                    check(owner.Generation == 3 && session.Rule2.State.RecoveryOnly, "Recovery checkpoint");
                    break;
                case "g6-h1-resume":
                    check(owner.Generation == 3 && session.Rule2.State.RecoveryOnly, "Restore recovery");
                    Move(Match);
                    Read();
                    check(!session.Rule2.State.RecoveryOnly && session.TurnCount == 2, "Recovery consumed");
                    var estimate = session.Rule2.ManualFeeEstimate;
                    FinishVisit();
                    check(owner.Pending.Fee == estimate && DeskText("Basis").Contains("2/5"), "Recovery quote");
                    click("精算する");
                    check(owner.CompletedCount == 1 && owner.Sales == estimate && !DeskOccupied, "Recovery settled");
                    break;
                case "g6-h2-conflict":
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
                    if (stage == "g6-h2-conflict") Shot("02-conflict");
                    click("保存済みの営業を読み直す");
                    owner = serviceV2;
                    check(!owner.ReloadRequired && session.CanContinue && session.Rule2.State.LastAction == Intense,
                        "Reload winning turn");
                    Read();
                    foreach (var action in new[] { Match, Intense, Match }) { Move(action); Read(); }
                    check(owner.Generation == 9 && owner.SaveError == null, "Saved choices");
                    check(exchangeView.Find("Message/Resume") == null, "Normal play has no resume banner");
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
                        DeskText("Fee").Contains("700") && DeskText("Special/Label").Contains("+18"), "Restored receipt");
                    Shot("06-checkout");
                    using (new FileStream(file.LockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                        click("精算する");
                    check(owner.Pending != null && owner.Sales == 0 && owner.SaveError != null, "Retry checkout");
                    click("精算を再試行");
                    check(owner.CompletedCount == 1 && owner.Sales == 700 && !DeskOccupied, "Confirmed receipt");
                    Shot("07-paid");
                    click("次の客を迎える");
                    click("配席して開始");
                    FinishVisit();
                    check(owner.Pending.Cancelled && DeskText("Satisfaction").Contains("対象外"), "Cancel pending");
                    Shot("08-cancel");
                    break;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                case "g6-replace":
                    VerifyReplacement(check, click);
                    break;
#endif
                case "g6-i6-retry":
                    check(owner.Generation == 19 && owner.Pending?.Fee == 80 && owner.Sales == 700 &&
                        owner.History.Count == 2, "Manual pending after restart");
                    var pendingId = owner.Pending.Id;
                    click("精算する");
                    check(owner.Generation == 20 && owner.Sales == 780 && owner.CompletedCount == 2 &&
                        owner.Settle(pendingId) == owner.History.Last(), "Post pending once");
                    using (var reopened = new SingleSeatServiceV2(standalone, serviceSaveRoot))
                        check(reopened.Generation == 20 && reopened.History.Count == 3 && reopened.Sales == 780 &&
                            reopened.History.Last().Id == pendingId && !reopened.SeatOccupied, "Reopen settled manual bill");
                    break;
                case "g6-manual":
                    click("取消を確定");
                    check(owner.CompletedCount == 1 && owner.Sales == 700, "Cancel once");
                    click("次の客を迎える");
                    click("配席して開始");
                    Move(Match); Read();
                    var quote = session.Rule2.ManualFeeEstimate;
                    check(Control("End").GetComponentInChildren<Text>().text.Contains(quote + "円"), "Quote");
                    FinishVisit();
                    check(owner.Pending.Fee == quote && DeskText("Basis").Contains("1/5"), "Manual checkout");
                    Shot("09-manual");
                    click("精算する");
                    check(owner.CompletedCount == 2 && owner.Sales == 700 + quote, "Manual posted");
                    click("単独交流へ戻る");
                    click("単独交流を開始");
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
