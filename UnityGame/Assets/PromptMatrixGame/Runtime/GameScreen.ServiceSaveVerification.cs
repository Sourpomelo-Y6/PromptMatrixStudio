using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private static void VerifyRule2Service(string path, Action<bool, string> check)
        {
            const string m = NormalPlayRulesV2.Match, i = NormalPlayRulesV2.Intense;
            const string d = NormalPlayRulesV2.Direct, c = NormalPlayRulesV2.Capture;
            using var source = new DemoSession(387276917);
            check(source.Load(path) && source.IsRuleV2 && !source.SupportsService, "Rule 2 remains outside legacy service");
            using var desk = new SingleSeatServiceV2(source);
            var play = desk.Session;
            bool Seat() => desk.Seat(desk.Revision, play.Employee, play.Interaction);
            check(desk.CanLeave && !Seat() && !desk.Finish(0) && desk.Settle(Guid.Empty) == null, "Empty seat guards");
            check(desk.ReceiveCustomer(0) && !desk.ReceiveCustomer(0) && !desk.CanLeave &&
                play.Guests.Length == 2 && play.Customer == play.Guests[0], "Receive first guest only");
            long firstOffer = desk.Revision;
            check(desk.TurnAway(firstOffer) && desk.History.Count == 0 && !desk.SeatOccupied, "Turn away without payment");
            check(desk.ReceiveCustomer(desk.Revision) && play.Customer == play.Guests[1] &&
                !desk.TurnAway(firstOffer) && !desk.Seat(desk.Revision, null, play.Interaction) &&
                desk.Phase == ServicePhase.Seating && !desk.SeatOccupied, "Invalid or stale seat selection");
            check(Seat() && !Seat() && !play.NormalPlayMatches && desk.SeatOccupied &&
                !desk.ReceiveCustomer(desk.Revision) && !desk.TurnAway(desk.Revision), "Occupy once");
            var cancelId = desk.ActiveId.Value;
            check(desk.Finish(desk.Revision) && desk.Pending.Cancelled && desk.Pending.Satisfaction == null &&
                desk.Pending.Fee == 0 && desk.SeatOccupied && desk.History.Count == 0, "Cancellation awaits confirmation");
            var cancelled = desk.Settle(cancelId);
            check(cancelled != null && desk.Settle(cancelId) == cancelled && desk.CompletedCount == 0 &&
                desk.History.Count == 1 && desk.Sales == 0 && !desk.SeatOccupied, "Cancel once");
            check(desk.ReceiveCustomer(desk.Revision) && play.Customer == play.Guests[0] && Seat() &&
                play.NormalPlayMatches && play.RemainingStamina == 8 && play.TurnCount == 0, "Queue wraps to matched guest");
            var id = desk.ActiveId.Value;
            long initial = desk.Revision;
            check(id != cancelId && !desk.Play(initial,c) && !desk.ReadResult(initial) &&
                desk.Revision == initial && play.NormalPlaySeed == 387276917, "Blocked move preserves seed");
            var images = Path.Combine(Path.GetDirectoryName(path), "images");
            Directory.Move(images, images + ".off");
            try
            {
                check(!desk.Play(initial,i) && desk.Revision == initial && play.TurnCount == 0 &&
                    play.NormalPlaySeed == 387276917 && play.RemainingStamina == 8, "Asset failure does not consume turn");
            }
            finally { Directory.Move(images + ".off", images); }
            foreach (var action in new[] { i,m,i,m,c })
            {
                long before = desk.Revision;
                check(desk.Play(before,action) && play.Image != null && !desk.Play(before,action) &&
                    !desk.Finish(desk.Revision) && desk.Phase == ServicePhase.Serving && desk.Pending == null &&
                    desk.Settle(id) == null, "Unread result blocks checkout " + play.TurnCount);
                long unread = desk.Revision;
                check(desk.ReadResult(unread) && !desk.ReadResult(unread) && !desk.Play(before,action),
                    "Acknowledge exactly once " + play.TurnCount);
            }
            var receipt = desk.Pending;
            check(desk.Phase == ServicePhase.Checkout && receipt.Id == id && receipt.Score.Special == 18 &&
                receipt.Satisfaction == 96 && receipt.Fee == 700 && receipt.Turns == 5 && desk.Sales == 0 &&
                receipt.CustomerId == play.Customer.character_id && receipt.EmployeeId == play.Employee.character_id &&
                receipt.InteractionId == play.Interaction.interaction_type_id, "Freeze full receipt");
            check(desk.Settle(cancelId) == cancelled && desk.Settle(Guid.Empty) == null && desk.Pending == receipt &&
                desk.SeatOccupied && !desk.CanLeave && !desk.Finish(desk.Revision), "Stale checkout preserves current visit");
            check(desk.Settle(id) == receipt && desk.Settle(id) == receipt && desk.CanLeave && !desk.SeatOccupied &&
                desk.CompletedCount == 1 && desk.Sales == 700 && play.Image == null && play.Rule2 == null, "Release once");
            check(desk.ReceiveCustomer(desk.Revision) && Seat() && !desk.Play(initial,m) &&
                desk.Play(desk.Revision,m) && desk.ReadResult(desk.Revision) && desk.Finish(desk.Revision),
                "New visit rejects previous input");
            var manual = desk.Pending;
            check(manual.End == NormalPlayEndV2.Manual && manual.Turns == 1 && manual.Fee == 80 &&
                desk.Settle(id) == receipt && desk.Pending == manual && desk.Sales == 700, "Manual prorated fee");
            check(desk.Settle(manual.Id) == manual && desk.CompletedCount == 2 && desk.Sales == 780 &&
                desk.History.SequenceEqual(new[] { cancelled, receipt, manual }) && source.State == PlayState.Selection,
                "Independent source and ordered ledger");

            using var second = new DemoSession(1950);
            check(second.Load(path), "Load recovery fixture");
            using var recovery = new SingleSeatServiceV2(second);
            var game = recovery.Session;
            check(recovery.ReceiveCustomer(0) && recovery.TurnAway(recovery.Revision) &&
                recovery.ReceiveCustomer(recovery.Revision) && recovery.Seat(recovery.Revision,game.Employee,game.Interaction),
                "Seat unmatched guest");
            check(recovery.Play(recovery.Revision,d) && recovery.ReadResult(recovery.Revision) &&
                game.Rule2.State.RecoveryOnly && !recovery.Play(recovery.Revision,i), "Limited recovery enforced");
            foreach (var action in new[] { m,m,m,i })
                check(recovery.Play(recovery.Revision,action) && recovery.ReadResult(recovery.Revision), "Recovery turn " + game.TurnCount);
            check(recovery.Pending.End == NormalPlayEndV2.Refusal && recovery.Pending.Fee == recovery.Pending.BaseFee &&
                recovery.Settle(recovery.Pending.Id) != null && recovery.CompletedCount == 1, "Second refusal ends at full fee");
        }

        private void VerifyServiceSave(string stage, string reportPath)
        {
            var checks = new List<string>();
            void Check(bool passed, string label)
            {
                if (!passed) throw new InvalidOperationException(label + ": " + serviceLoadError + " " + (serviceV2 != null ? serviceV2.SaveError : service?.SaveError));
                checks.Add(label);
            }
            void ReadResult()
            {
                if (hasNextPage) Click("次へ");
                Click(ReadCaption);
            }
            void Click(string caption)
            {
                var button = transformCanvas.GetComponentsInChildren<Button>().Single(b => b.GetComponentInChildren<Text>().text == caption);
                if (!button.IsInteractable()) throw new InvalidOperationException("Disabled: " + caption);
                button.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
            }
            void Receive(string expected)
            {
                Click("次の客を迎える");
                Check(session.Customer.name == expected && !service.SeatOccupied, "Next customer is " + expected);
                Click("配席して開始");
            }
            void PlayThree()
            {
                for (var i = 0; i < 3; i++)
                {
                    Click("相手に合わせる");
                    ReadResult();
                }
            }

            if (stage.StartsWith("g6-", StringComparison.Ordinal) || stage.StartsWith("i5-", StringComparison.Ordinal))
            {
                if (stage.StartsWith("i5-", StringComparison.Ordinal)) VerifySwitching(stage, Check, Click);
                else VerifyServiceScreenV2(stage, Check, Click);
                File.WriteAllText(PackageReader.Resolve(reportPath),
                    JsonUtility.ToJson(new UIReport { allPassed = true, checks = checks.ToArray() }, true));
                return;
            }
            if (stage == "rule2-service" || stage.StartsWith("g5-", StringComparison.Ordinal))
            {
                var fixture = PackageReader.Resolve(Path.Combine(serviceSaveRoot, "package", "manifest.json"));
                if (stage == "rule2-service") VerifyRule2Service(fixture, Check);
                else VerifyRule2Save(stage, fixture, serviceSaveRoot, Check);
                File.WriteAllText(PackageReader.Resolve(reportPath),
                    JsonUtility.ToJson(new UIReport { allPassed = true, checks = checks.ToArray() }, true));
                return;
            }
            if (preview.HasPackage) Click("通常交流へ");
            if (stage == "solo-art")
            {
                void Shot(string suffix)
                {
                    Canvas.ForceUpdateCanvases();
                    Capture(Path.ChangeExtension(reportPath, suffix + ".png"), Screen.width, Screen.height);
                }
                Click("開始");
                Check(!serviceMode && exchangeView != null && session.TurnCount == 0, "Standalone exchange");
                Shot("opening");
                Click("相手に合わせる");
                Check(hasNextPage && session.RemainingStamina == 4, "First page");
                Shot("page1");
                Click("次へ");
                Shot("page2");
                Click("＋ 拡大");
                Shot("zoom");
                Click("× 閉じる  Esc");
                Check(messagePage == 1 && session.TurnCount == 1, "Zoom preserves page");
                Click("読み終えた");
                Shot("selection");
                Click("激しく動かす");
                Shot("result");
                ReadResult();
                Click("相手に合わせる");
                ReadResult();
                Check(session.State == PlayState.Finished && session.RemainingStamina == 1, "Standalone completion");
                Shot("finished");
                Click("交流履歴");
                historyView.Find("Turn2/Show").GetComponent<Button>().onClick.Invoke();
                Shot("history");
                Click("交流に戻る  Esc");
                Check(session.State == PlayState.Finished && session.NormalPlayHistory.Count == 3, "History preserves completion");
                Click("同じ組でもう一度");
                Check(session.TurnCount == 0 && session.Image == null && session.NormalPlayHistory.Count == 0, "Fresh replay");
                Click("交流を終える");
                Click("参加者を選び直す");
                Check(session.State == PlayState.Selection && exchangeView == null && !serviceMode, "Leave without checkout");
                File.WriteAllText(PackageReader.Resolve(reportPath),
                    JsonUtility.ToJson(new UIReport { allPassed = true, checks = checks.ToArray() }, true));
                return;
            }
            var store = new ServiceSaveStore(session, serviceSaveRoot);
            void InspectHistory(string suffix)
            {
                var current = session;
                var image = current.Image;
                var variant = current.ResultVariant;
                var state = current.State;
                int page = messagePage, count = current.TurnCount, stamina = current.RemainingStamina;
                var seed = current.NormalPlaySeed;
                var sales = service.Sales;
                var hash = Verification.Hash(store.SavePath);
                Click("交流履歴");
                Check(!exchangeView.gameObject.activeSelf && historyImages.Count == count
                    && (historyView.Find("Empty") != null) == (count == 0), "History isolates current exchange " + suffix);
                for (int i = count; i > 0; i--)
                {
                    historyView.Find("Turn" + i + "/Show").GetComponent<Button>().onClick.Invoke();
                    Canvas.ForceUpdateCanvases();
                    var lines = historyDetail.Find("Viewport/Lines").GetComponentsInChildren<Text>();
                    var recorded = current.HistoryVariant(i - 1);
                    var expected = PackageSceneText.Read(recorded, current.Employee.name, false);
                    Check(historyImages[i - 1] != null && historyImages[i - 1] != image
                        && historyDetail.Find("Scene/Artwork").GetComponent<RawImage>().texture == historyImages[i - 1]
                        && lines.Select(t => t.text).Zip(expected, (text, line) => text.Contains(line.Text)).All(ok => ok)
                        && lines.Length == expected.Count(), "Recorded artwork and lines " + suffix + i);
                    if (stage == "v4-art" && count == 3)
                        Capture(Path.ChangeExtension(reportPath, "history-" + i + ".png"), Screen.width, Screen.height);
                }
                Click("交流に戻る  Esc");
                Check(historyView == null && historyImages.Count == 0 && exchangeView.gameObject.activeSelf
                    && current == session && current.Image == image && current.ResultVariant == variant
                    && current.State == state && current.TurnCount == count && current.RemainingStamina == stamina
                    && current.NormalPlaySeed == seed && service.Sales == sales && page == messagePage
                    && Verification.Hash(store.SavePath) == hash, "History leaves game and save unchanged " + suffix);
            }
            Click("1席営業へ");
            switch (stage)
            {
                // Read-only probes for the frozen rule-1 checkpoints. Never confirm a seat or a turn.
                case "inspect-first":
                case "inspect-second":
                case "inspect-v4-settle":
                case "inspect-v4-resume":
                    bool twoSales = stage == "inspect-second";
                    Check(service.Phase == ServicePhase.Complete && !service.SeatOccupied
                        && service.CompletedCount == (twoSales ? 2 : 1) && service.Sales == (twoSales ? 1100 : 500)
                        && service.LastReceipt.Cancelled == (stage == "inspect-v4-resume"), "Restore ledger and empty seat");
                    Click("次の客を迎える");
                    string next = stage == "inspect-first" ? "客B" : twoSales ? "客A" :
                        stage == "inspect-v4-settle" ? "guest2" : "guest";
                    Check(session.Customer.name == next, "Restore customer order " + next);
                    break;
                case "inspect-v4-seat":
                case "inspect-v4-result":
                case "inspect-v4-read":
                case "inspect-v4-final":
                    int restoredTurns = stage == "inspect-v4-seat" ? 0 : stage == "inspect-v4-final" ? 3 : 1;
                    bool unread = stage == "inspect-v4-result" || stage == "inspect-v4-final";
                    Check(service.Phase == ServicePhase.Serving && service.SeatOccupied && service.Sales == 0
                        && session.State == (unread ? PlayState.Result : PlayState.Playing)
                        && session.TurnCount == restoredTurns && session.RemainingStamina == 5 - restoredTurns, "Restore serving screen");
                    Check(session.NormalPlaySeed == (restoredTurns == 0 ? 1077u : restoredTurns == 1 ? 2806597648u : 1075215298u), "Restore RNG");
                    if (unread) Check(session.Image != null && (restoredTurns == 1
                        ? session.ResultLines.First() == ("客", "p1") : session.ResultLines.Count() == 4), "Restore unread material");
                    break;
                case "inspect-v4-checkout":
                case "inspect-v4-cancel":
                    bool cancel = stage == "inspect-v4-cancel";
                    Check(service.Phase == ServicePhase.Checkout && service.SeatOccupied
                        && service.Sales == (cancel ? 500 : 0) && service.Pending.Cancelled == cancel
                        && service.Pending.Customer == (cancel ? "guest2" : "guest")
                        && service.Pending.Fee == (cancel ? 0 : 500)
                        && (cancel || service.Pending.Satisfaction == 40), "Restore pending receipt");
                    break;
                // Continue the checkout saved by v4-visit in a fresh player.
                case "v4-counter":
                {
                    void Shot(string name) => Capture(Path.ChangeExtension(reportPath, name + ".png"), Screen.width, Screen.height);
                    var bill = service.Pending;
                    Check(bill != null && !bill.Cancelled && service.SeatOccupied && service.Sales == 0
                        && floorView.Find("Map/Seat01/Visit/Frame/Latest").GetComponent<RawImage>().texture != null,
                        "Restore checkout and last image");
                    Shot("pending");
                    var hash = Verification.Hash(store.SavePath);
                    using (new FileStream(store.LockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                        Click("精算する");
                    Check(service.SaveError != null && service.Pending == bill && service.SeatOccupied
                        && service.Sales == 0 && Verification.Hash(store.SavePath) == hash, "Failed save retains bill");
                    var settle = floorView.Find("Desk/CheckoutAction").GetComponent<Button>();
                    Click("精算する");
                    settle.onClick.Invoke();
                    Check(service.Phase == ServicePhase.Complete && service.Sales == bill.Fee && service.CompletedCount == 1
                        && !service.SeatOccupied && session.Image == null && floorView.Find("Map/Seat01/Visit") == null
                        && floorView.Find("Status/Sales").GetComponent<Text>().text.Contains($"{bill.Fee:N0}"),
                        "Retry and double click yield one sale and an empty table");
                    Shot("complete");
                    Click("次の客を迎える");
                    Check(service.Phase == ServicePhase.Seating && session.Customer.character_id != bill.CustomerId,
                        "Next customer on store floor");
                    Shot("next");
                    Click("配席して開始");
                    Click("交流を終える");
                    Check(service.Pending.Cancelled && service.Pending.Fee == 0, "Zero-turn cancellation");
                    Shot("cancel");
                    Click("取消を確定");
                    Check(service.LastReceipt.Cancelled && service.Sales == bill.Fee && service.CompletedCount == 1
                        && !service.SeatOccupied, "Cancellation frees seat without sale");
                    Click("次の客を迎える");
                    Click("配席して開始");
                    PlayThree();
                    var nextBill = service.Pending;
                    settle.onClick.Invoke();
                    Check(service.Pending == nextBill && service.Sales == bill.Fee, "Old button cannot settle new visit");
                    Click("精算する");
                    Check(service.Sales == bill.Fee + nextBill.Fee && service.CompletedCount == 2, "Two sales accumulated");
                    Shot("total");
                    break;
                }
                case "v4-art":
                case "v4-visit":
                {
                    Canvas.ForceUpdateCanvases();
                    var bounds = ((RectTransform)transformCanvas).rect;
                    Check(bounds.width >= 1399.9f && bounds.height >= 899.9f, "Exchange layout fits the Canvas");
                    void Snap(string suffix) => Capture(Path.ChangeExtension(reportPath, suffix + ".png"), Screen.width, Screen.height);
                    void InspectArt(string suffix)
                    {
                        Canvas.ForceUpdateCanvases();
                        Snap(suffix);
                        var texture = session.Image;
                        var state = session.State;
                        var seed = session.NormalPlaySeed;
                        var checkpoint = Verification.Hash(store.SavePath);
                        var originalArt = (RectTransform)exchangeView.Find("Scene/Artwork");
                        Click("＋ 拡大");
                        Canvas.ForceUpdateCanvases();
                        var expanded = (RectTransform)zoomView.Find("Frame/Artwork");
                        Check(expanded.GetComponent<RawImage>().texture == texture && expanded.rect.height > originalArt.rect.height
                            && Mathf.Abs(expanded.rect.width / expanded.rect.height - (float)texture.width / texture.height) < .001f,
                            suffix + " zoom fits the original texture");
                        Check(!exchangeView.gameObject.activeInHierarchy, suffix + " modal blocks exchange controls");
                        Snap(suffix + "-zoom");
                        Click("× 閉じる  Esc");
                        Check(zoomView == null && exchangeView.gameObject.activeInHierarchy && session.State == state
                            && session.NormalPlaySeed == seed && session.Image == texture && Verification.Hash(store.SavePath) == checkpoint,
                            suffix + " zoom restored without saving");
                    }
                    void RoundTrip(string suffix, bool viaSeat)
                    {
                        var checkpoint = Verification.Hash(store.SavePath);
                        var current = session;
                        var seed = session.NormalPlaySeed;
                        var turns = session.TurnCount;
                        var stamina = session.RemainingStamina;
                        var state = session.State;
                        var image = session.Image;
                        Click("店内へ戻る");
                        Canvas.ForceUpdateCanvases();
                        var seat = floorView.Find("Map/Seat01");
                        var latest = seat.Find("Visit/Frame/Latest");
                        Check(turns == 0 ? latest == null : image != null && latest.GetComponent<RawImage>().texture == image,
                            suffix + " shows current texture");
                        Check(seat.Find("Visit/Employee").GetComponent<Text>().text.Contains(session.Employee.name)
                            && seat.Find("Visit/Stamina").GetComponent<Text>().text == VisitStamina
                            && seat.Find("Visit/Turns").GetComponent<Text>().text == VisitTurns
                            && (seat.Find("Visit/Unread") != null) == (state == PlayState.Result), suffix + " seat details");
                        Snap(suffix);
                        if (viaSeat) seat.GetComponent<Button>().OnPointerClick(new PointerEventData(EventSystem.current)
                            { button = PointerEventData.InputButton.Left });
                        else Click(state == PlayState.Result ? "結果を確認する" : "交流画面を開く");
                        Check(floorView == null && session == current && session.State == state && session.Image == image
                            && session.NormalPlaySeed == seed && session.TurnCount == turns && session.RemainingStamina == stamina
                            && Verification.Hash(store.SavePath) == checkpoint, suffix + " navigation preserves visit and save");
                    }
                    Click("次の客を迎える");
                    Click("配席して開始");
                    RoundTrip("start", false);
                    if (stage == "v4-art") { Snap("opening"); InspectHistory("empty"); }
                    for (int n = 1; n <= 3; n++)
                    {
                        bool intense = stage == "v4-art" && n == 2 && session.AvailableActions.Any(a => a.id == "move_intensely");
                        int staminaBefore = session.RemainingStamina;
                        int remaining = staminaBefore - (intense ? 2 : 1);
                        if (stage == "v4-art")
                        {
                            var action = exchangeView.Find("Controls/DemoAction:" + (intense ? "move_intensely" : "match_partner"));
                            var pointer = new PointerEventData(EventSystem.current);
                            ExecuteEvents.Execute(action.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
                            Check(action.Find("Cost").GetComponent<Text>().text == "消費体力 " + (staminaBefore - remaining)
                                && session.RemainingStamina == staminaBefore && session.TurnCount == n - 1
                                && action.GetComponent<StorePlaque>().color == Pine, "Hover shows cost without spending");
                            Canvas.ForceUpdateCanvases();
                            Snap("hover" + n);
                            ExecuteEvents.Execute(action.gameObject, pointer, ExecuteEvents.pointerExitHandler);
                        }
                        Click(intense ? "激しく動かす" : "相手に合わせる");
                        Check(session.CanContinue && session.TurnCount == n && session.RemainingStamina == remaining, "Turn " + n);
                        var controls = exchangeView.Find("Controls");
                        Check(controls.Find("StaminaChange").GetComponent<Text>().text == $"{staminaBefore}  →  {remaining}"
                            && controls.Find("TurnChange").GetComponent<Text>().text == $"{n - 1}  →  {n}"
                            && controls.Find("Reaction/Name").GetComponent<Text>().text == session.ReactionName
                            && controls.Find("DemoAction:match_partner") == null
                            && (controls.Find("Reason") != null) == (n == 3), "Result changes and end reason " + n);
                        RoundTrip("turn" + n, n != 2);
                        if (n == 1) Snap("exchange");
                        if (stage == "v4-art" && hasNextPage)
                        {
                            var checkpoint = Verification.Hash(store.SavePath);
                            var seed = session.NormalPlaySeed;
                            Check(messagePage == 0, "New result starts on first page");
                            Snap("page1-" + n);
                            var body = exchangeView.Find("Message").GetComponent<Button>();
                            body.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
                            body.onClick.Invoke();
                            Check(messagePage == 1 && !hasNextPage && session.CanContinue &&
                                session.NormalPlaySeed == seed && session.TurnCount == n && session.RemainingStamina == remaining &&
                                Verification.Hash(store.SavePath) == checkpoint, "Page click preserves result and save");
                            RoundTrip("page2-store-" + n, true);
                            Check(messagePage == 1, "Page survives floor visit");
                            Canvas.ForceUpdateCanvases();
                            Snap("page2-" + n);
                        }
                        if (stage == "v4-art" && n == 2) InspectArt("result");
                        if (stage == "v4-art" && n == 3) InspectHistory("unread");
                        ReadResult();
                        if (stage == "v4-art" && n == 1) { InspectArt("selection"); InspectHistory("selection"); }
                        if (n == 1) RoundTrip("read", true);
                    }
                    Check(service.Phase == ServicePhase.Checkout && floorView != null
                        && floorView.Find("Map/Seat01/Visit/Checkout") != null, "Final read opens checkout on floor");
                    break;
                }
                case "v4-floor":
                    Check(floorView != null && service.Phase == ServicePhase.Waiting, "Store floor opened");
                    Check(floorView.Find("Map/Seat04") != null && !service.SeatOccupied, "Four tables and one vacant seat");
                    Capture(Path.ChangeExtension(reportPath, "png"), Screen.width, Screen.height);
                    Click("次の客を迎える");
                    Check(service.Phase == ServicePhase.Seating && floorView != null, "Reception stays on floor");
                    Check(floorView.Find("Desk/Seat").GetComponent<Button>().interactable == session.CanStart,
                        "Seat button follows available actions");
                    Capture(Path.ChangeExtension(reportPath, "reception.png"), Screen.width, Screen.height);
                    break;
                case "v4-seating":
                    Click("次の客を迎える");
                    var guest = session.Customer;
                    var staff = session.Employees;
                    var types = session.Interactions;
                    void Pick(string name) => floorView.Find("Desk/" + name).GetComponent<Button>().onClick.Invoke();
                    Pick("Staff:" + staff[0].character_id);
                    Check(floorView.Find("Desk/Seat").GetComponent<Button>().interactable, "Valid pair can start");
                    Check(session.Employee == staff[0] && session.MatchingFeatures != "なし", "Matching employee");
                    Capture(Path.ChangeExtension(reportPath, "png"), Screen.width, Screen.height);
                    Pick("Staff:" + staff[1].character_id);
                    Check(session.Employee == staff[1] && session.MatchingFeatures == "なし", "Other employee");
                    Pick("InteractionNext");
                    Check(session.Interaction == types[1] && session.Customer == guest, "Change interaction without changing guest");
                    Capture(Path.ChangeExtension(reportPath, "second.png"), Screen.width, Screen.height);
                    Pick("InteractionPrevious");
                    Check(session.Interaction == types[0], "Previous interaction");
                    Click("見送る");
                    Check(service.Phase == ServicePhase.Waiting && !service.SeatOccupied && service.Sales == 0, "Turn away");
                    Click("次の客を迎える");
                    Check(session.Customer != guest && !session.IsPlayer, "Next guest");
                    Pick("Staff:" + staff[0].character_id);
                    Pick("InteractionNext");
                    Click("配席して開始");
                    Check(service.SeatOccupied && session.TurnCount == 0 && session.RemainingStamina == 5
                        && session.NormalPlaySeed == 1077 && session.Employee.character_id == staff[0].character_id
                        && session.Interaction.interaction_type_id == types[1].interaction_type_id
                        && File.Exists(store.SavePath), "Seat selected pair and save");
                    break;
                case "v4-seat":
                    Check(session.Guests.Length == 2 && service.Phase == ServicePhase.Waiting, "Only customers enter service");
                    Click("次の客を迎える");
                    Check(session.Customer.name == "guest", "Skip player");
                    Click("配席して開始");
                    Check(service.SeatOccupied && session.State == PlayState.Playing && session.TurnCount == 0, "Seat checkpoint");
                    break;
                case "v4-result":
                    Check(service.SeatOccupied && session.RemainingStamina == 5 && session.NormalPlaySeed == 1077, "Restore initial seat");
                    var before = Verification.Hash(store.SavePath);
                    Button CurrentAction() => transformCanvas.GetComponentsInChildren<Button>().Single(b => b.name == "DemoAction:match_partner");
                    using (new FileStream(store.LockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                        CurrentAction().onClick.Invoke();
                    Check(service.SaveError != null && session.TurnCount == 0 && session.RemainingStamina == 5
                        && session.NormalPlaySeed == 1077 && Verification.Hash(store.SavePath) == before, "Turn write rollback");
                    var images = Path.Combine(Path.GetDirectoryName(session.ManifestPath), "images");
                    Directory.Move(images, images + ".off");
                    try
                    {
                        CurrentAction().onClick.Invoke();
                        Check(session.TurnCount == 0 && session.NormalPlaySeed == 1077 && Verification.Hash(store.SavePath) == before,
                            "Missing image rollback");
                    }
                    finally { Directory.Move(images + ".off", images); }
                    CurrentAction().onClick.Invoke();
                    Check(session.State == PlayState.Result && session.NormalPlaySeed == 2806597648 && session.RemainingStamina == 4
                        && session.ResultLines.First() == ("客", "p1"), "Retry the same turn");
                    break;
                case "v4-read":
                    Check(session.State == PlayState.Result && session.TurnCount == 1 && session.Image != null
                        && session.NormalPlaySeed == 2806597648 && session.ResultLines.First() == ("客", "p1"), "Restore unread result");
                    ReadResult();
                    break;
                case "v4-final":
                    Check(session.State == PlayState.Playing && session.TurnCount == 1 && session.RemainingStamina == 4, "Restore action selection");
                    var secondAction = transformCanvas.GetComponentsInChildren<Button>().Single(b => b.name == "DemoAction:match_partner");
                    secondAction.onClick.Invoke();
                    Check(session.ResultLines.First() == ("客", "p2"), "Resume repeated cell with independent second partner line");
                    ReadResult();
                    secondAction.onClick.Invoke();
                    Check(session.TurnCount == 2 && session.State == PlayState.Playing, "Stale action ignored");
                    Click("相手に合わせる");
                    Check(session.TurnCount == 3 && session.ResultLines.Count() == 4, "Final independent lines");
                    break;
                case "v4-checkout":
                    Check(service.Phase == ServicePhase.Serving && session.State == PlayState.Result && session.TurnCount == 3
                        && session.ResultLines.Count() == 4 && session.RemainingStamina == 2, "Final result still unread");
                    InspectHistory("restored");
                    Check(session.HistoryVariant(0).customer_dialogue.ja == "p1"
                        && session.HistoryVariant(1).customer_dialogue.ja == "p2", "Repeated cell retains partner lines");
                    ReadResult();
                    Check(service.Pending.Fee == 500 && service.Pending.Satisfaction == 40, "Checkout prepared");
                    break;
                case "v4-settle":
                    Check(service.Phase == ServicePhase.Checkout && service.Pending.Fee == 500 && service.Sales == 0, "Restore checkout");
                    var checkoutId = service.Pending.Id;
                    Click("精算する");
                    Check(service.Settle(checkoutId).Id == checkoutId && service.Sales == 500 && service.CompletedCount == 1, "Settle once");
                    break;
                case "v4-cancel":
                    Check(service.Sales == 500 && !service.SeatOccupied && service.CompletedCount == 1, "Restore empty seat");
                    Receive("guest2");
                    Click("交流を終える");
                    break;
                case "v4-resume":
                    Check(service.Pending.Cancelled && service.Pending.Customer == "guest2", "Resume cancellation");
                    Click("取消を確定");
                    Check(service.Sales == 500 && !service.SeatOccupied, "Cancellation keeps sales");
                    Click("次の客を迎える");
                    Check(session.Customer.name == "guest", "Wrap customer queue");
                    break;
                case "first":
                    Check(service.Phase == ServicePhase.Waiting && service.Sales == 0, "Start with no save");
                    Receive("客A");
                    PlayThree();
                    Click("精算する");
                    Check(service.Sales == 500 && service.CompletedCount == 1 && !service.SeatOccupied, "First checkout commits 500");
                    break;
                case "second":
                    Check(service.LastReceipt.Customer == "客A" && service.Sales == 500 && service.CompletedCount == 1
                        && !service.SeatOccupied, "Reload first receipt, ignoring orphan temporary file");
                    var first = service.LastReceipt.Id;
                    var original = Verification.Hash(store.SavePath);
                    Receive("客B");
                    PlayThree();
                    var pending = service.Pending.Id;
                    Check(service.Settle(first).Id == first && service.Pending.Id == pending && service.SeatOccupied,
                        "Previously committed ID cannot affect the next customer");
                    using (new FileStream(store.LockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                        Click("精算する");
                        Check(service.SaveError != null && service.Pending.Id == pending && service.SeatOccupied
                            && service.Sales == 500 && Verification.Hash(store.SavePath) == original,
                            "Write failure preserves first save and second checkout");
                    }
                    Click("精算する");
                    Check(service.Sales == 1100 && service.CompletedCount == 2 && !service.SeatOccupied,
                        "Retry settles precisely once");
                    var saved = Verification.Hash(store.SavePath);
                    try
                    {
                        store.Save(1, session.Customers[0].character_id, Array.Empty<ServiceReceipt>());
                        throw new InvalidOperationException("Stale save generation accepted.");
                    }
                    catch (ServiceSaveConflictException)
                    {
                        Check(saved == Verification.Hash(store.SavePath), "Stale generation cannot overwrite save");
                    }
                    break;
                case "resume":
                    Check(service.Phase == ServicePhase.Complete && service.LastReceipt.Customer == "客B"
                        && service.Sales == 1100 && service.CompletedCount == 2 && !service.SeatOccupied,
                        "Second restart restores both receipts from moved package");
                    Receive("客A");
                    break;
                case "cancel":
                    Check(service.Sales == 500 && service.CompletedCount == 1, "Resume from first checkout before cancellation");
                    Receive("客B");
                    Click("交流を終える");
                    Click("取消を確定");
                    Check(service.LastReceipt.Cancelled && service.Sales == 500 && service.CompletedCount == 1, "Cancellation is saved without sales");
                    break;
                case "resume-cancel":
                    Check(service.LastReceipt.Cancelled && service.LastReceipt.Customer == "客B"
                        && service.Sales == 500 && service.CompletedCount == 1 && !service.SeatOccupied, "Restart restores cancellation and totals");
                    Receive("客A");
                    break;
                case "different":
                    Check(service.Phase == ServicePhase.Waiting && !File.Exists(store.SavePath), "Changed manifest has a separate empty slot");
                    break;
                case "corrupt":
                    Check(service == null && !serviceMode && serviceLoadError != null, "Broken save blocks service and remains intact");
                    Click("開始");
                    Check(session.State == PlayState.Playing && !serviceMode, "Standalone exchange remains available");
                    break;
                default:
                    throw new ArgumentException("Unknown save verification stage: " + stage, nameof(stage));
            }

            File.WriteAllText(PackageReader.Resolve(reportPath),
                JsonUtility.ToJson(new UIReport { allPassed = true, checks = checks.ToArray() }, true));
        }
    }
}
