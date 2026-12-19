using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;
using UnityEngine;
using UnityEngine.UI;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private void VerifyRule2Screen(string root)
        {
            const string D = NormalPlayRulesV2.Direct, I = NormalPlayRulesV2.Intense;
            const string M = NormalPlayRulesV2.Match, F = NormalPlayRulesV2.Feint;
            string path = Path.Combine(root, "v2-single", "manifest.json");
            void Require(bool pass, string text)
            {
                if (!pass) throw new InvalidOperationException(text + " / " + session.Message);
            }
            void Shot(string name)
            {
                Canvas.ForceUpdateCanvases();
                Capture(Path.Combine(root, name + ".png"), Screen.width, Screen.height);
            }
            void Click(Button b)
            {
                Require(b != null && b.isActiveAndEnabled && b.IsInteractable(), "Button unavailable");
                b.onClick.Invoke();
            }
            Button Control(string key) => exchangeView.Find("Controls/" + key).GetComponent<Button>();
            Button ActionButton(string id) => Control("DemoAction:" + id);
            void Begin(uint seed)
            {
                standalone.Dispose();
                standalone = new DemoSession(seed);
                manifest.text = path;
                Click(loadButton);
                var buttons = transformCanvas.GetComponentsInChildren<Button>();
                Click(buttons.Single(b => b.name == "EnterNormalFromPreview"));
                Require(CanOfferService && !session.SupportsService && session.IsRuleV2 && session.AvailableActions.Length == 4, "Rule 2 selection");
                Click(transformCanvas.GetComponentsInChildren<Button>().Single(b => b.GetComponentInChildren<Text>()?.text == "単独交流を開始"));
                Require(session.RemainingStamina == 8 && session.TurnCount == 0, "Fresh visit");
            }
            void Move(string id)
            {
                int before = session.TurnCount;
                var b = ActionButton(id);
                Click(b);
                b.onClick.Invoke();
                Require(session.CanContinue && session.TurnCount == before + 1 && session.Image != null &&
                    exchangeView.Find("Controls/ResultCard") != null &&
                    exchangeView.Find("Controls/DemoAction:" + id) == null, "Commit once " + id);
            }
            void Read()
            {
                var state = session.Rule2.State;
                if (hasNextPage)
                {
                    Click(exchangeView.Find("Message").GetComponent<Button>());
                    Require(session.Rule2.State == state && session.CanContinue && !hasNextPage, "Page advance");
                }
                Click(Control("Next"));
                Require(!session.CanContinue && session.Rule2.State == state, "Read result");
            }

            Begin(0);
            Move(I); Read();
            Move(M); Read();
            var s = session.Rule2.State;
            Require(s.Stamina == 5 && s.Intimacy == 25 && s.Excitement == 35 && s.Burden == 0, "Selection values");
            Require(!ActionButton(NormalPlayRulesV2.Capture).interactable &&
                exchangeView.Find("Controls/CaptureHint").GetComponent<Text>().text.Contains("素材不足"), "Missing capture");
            Shot("choice");
            Move(I);
            Require(hasNextPage, "Partner speech");
            Click(Control("Next"));
            s = session.Rule2.State;
            Require(s.Stamina == 3 && s.Intimacy == 25 && s.Excitement == 60 && s.Burden == 25 &&
                s.LastReaction == "confused" && messagePage == 1, "Result values");
            Shot("result");
            Click(exchangeView.Find("Scene").GetComponent<Button>());
            Require(zoomView != null, "Zoom");
            Click(zoomView.GetComponent<Button>());
            Require(messagePage == 1 && session.Rule2.State == s, "Preserve page");
            Read();
            Move(M); Read();
            Move(M); Read();
            Require(session.State == PlayState.Finished && session.Rule2.State.End == NormalPlayEndV2.TurnLimit, "Five turns");
            Shot("finished");
            Click(exchangeView.Find("History").GetComponent<Button>());
            Canvas.ForceUpdateCanvases();
            var list = historyView.Find("List").GetComponent<ScrollRect>();
            Require(list.content.childCount == 5 && list.content.rect.height >= 5 * 164, "Five history rows");
            // On taller canvases all five rows fit without scrolling.
            if (list.content.rect.height > list.viewport.rect.height)
            {
                list.verticalNormalizedPosition = 0;
                Require(list.verticalNormalizedPosition < .01f, "Scroll history to last row");
            }
            Click(list.content.Find("Turn3/Show").GetComponent<Button>());
            Require(historyDetail.Find("Stats").GetComponent<Text>().text.Contains("35→60") &&
                historyDetail.GetComponentsInChildren<Text>().Any(t => t.text.Contains(session.HistoryVariant(2).dialogue.ja)),
                "History content");
            Shot("history");
            Click(historyView.Find("Close").GetComponent<Button>());
            Require(session.TurnCount == 5 && session.State == PlayState.Finished, "Close history");
            Click(Control("Replay"));
            Require(session.Image == null && session.NormalPlaySeed == 0 && session.Rule2.History.Count == 0 &&
                session.RemainingStamina == 8, "Reset visit");
            Shot("replay");
            Click(Control("End"));
            Require(session.Rule2.State.End == NormalPlayEndV2.Cancelled, "Cancel");
            Click(exchangeView.Find("Return").GetComponent<Button>());

            Begin(1077);
            Move(D); Read();
            Move(I); Read();
            Require(!ActionButton(NormalPlayRulesV2.Capture).interactable &&
                exchangeView.Find("Controls/CaptureHint").GetComponent<Text>().text.Contains("回復中"), "Recovery blocks C");
            Require(session.Rule2.State.RecoveryOnly && session.Rule2.State.Burden == 35 &&
                NormalPlayRulesV2.Actions.All(a => ActionButton(a).interactable == (a == M)), "Limited recovery");
            Shot("recovery");
            ActionButton(I).onClick.Invoke();
            Require(!session.Play(D) && session.TurnCount == 2, "Blocked action");
            Move(M); Read();
            Require(!session.Rule2.State.RecoveryOnly && session.Rule2.State.RecoveryUsed, "Recovered");
            Move(F); Read();
            Click(Control("End"));
            Require(session.Rule2.State.End == NormalPlayEndV2.Manual, "Manual end");
            Click(exchangeView.Find("Return").GetComponent<Button>());
            Require(session.State == PlayState.Selection && session.CanStart, "Reselect");

            string basicPath = path;
            const string C = NormalPlayRulesV2.Capture;
            path = Path.Combine(root, "hearts-full", "manifest.json");
            foreach (uint seed in new uint[] { 387276917, 48, 1077, 601 })
            {
                Begin(seed);
                Require(session.NormalPlayMatches && !ActionButton(C).interactable, "Initial hearts");
                foreach (var id in new[] { I, M, I, M, C })
                {
                    if (id == C)
                    {
                        Require(ActionButton(C).interactable &&
                            exchangeView.Find("Controls/CaptureHint").GetComponent<Text>().text.Contains("チャンス") ==
                            (seed == 387276917 || seed == 601), "Capture available");
                        if (seed == 387276917) Shot("heart-choice");
                    }
                    Move(id);
                    var turn = session.Rule2.History.Last();
                    Require(turn.AssetActionId == session.ResultCell.action_id, "Selected cell");
                    if (turn.SpecialId != "")
                    {
                        var state = session.Rule2.State;
                        bool refusal = seed == 601;
                        string expected = refusal ? "拒否" : seed == 387276917 ? "同時発動" :
                            id == M ? "心を開く" : "心をつかむ";
                        Require(exchangeView.Find("Controls/ResultCard/Title").GetComponent<Text>().text == expected &&
                            (exchangeView.Find("Scene/HeartBurst") != null) == !refusal, "Presentation " + expected);
                        Require(hasNextPage, "Partner page");
                        Click(Control("Next"));
                        Require(!hasNextPage && messagePage == 1, "Employee page");
                        string shot = refusal ? "refuse" : seed == 387276917 ? "together" :
                            id == M ? "open" : seed == 48 ? "separate" : "capture";
                        Shot("heart-" + shot);
                        Click(exchangeView.Find("Scene").GetComponent<Button>());
                        if (seed == 387276917) Shot("heart-zoom");
                        Click(zoomView.GetComponent<Button>());
                        Click(exchangeView.Find("History").GetComponent<Button>());
                        Require(historyDetail.GetComponentsInChildren<Text>().Any(x =>
                            x.text.Contains(refusal ? "評価対象外" : expected)), "Special history");
                        if (seed == 387276917) Shot("heart-history");
                        Click(historyView.Find("Close").GetComponent<Button>());
                        Require(messagePage == 1 && session.Rule2.State == state, "No redraw");
                    }
                    Read();
                }
                Require(session.State == PlayState.Finished && session.Rule2.State.Captured &&
                    session.Rule2.State.Opened == (seed != 1077), "Special visit " + seed);
                Click(Control("Replay"));
                Require(!session.Rule2.State.Captured && !session.Rule2.State.Opened &&
                    session.Rule2.History.Count == 0 && session.NormalPlaySeed == seed, "Reset special flags");
                Click(exchangeView.Find("Return").GetComponent<Button>());
            }
            path = basicPath;
            using var test = new DemoSession(0);
            Require(test.Load(path) && test.Start(), "Test visit");
            foreach (var action in new[] { I, I, I, M })
                Require(test.Play(action) && test.AdvanceResult(), "Spend stamina");
            Require(test.RemainingStamina == 1 && !test.Play(I) && test.Play(M) && test.AdvanceResult() &&
                test.Rule2.State.End == NormalPlayEndV2.Stamina, "Stamina precedence");
            using var retry = new DemoSession(1950);
            Require(retry.Load(path) && retry.Start(), "Retry visit");
            foreach (var action in new[] { D, M, M, M, I })
                Require(retry.Play(action) && retry.AdvanceResult(), "Retry sequence");
            Require(retry.Rule2.State.End == NormalPlayEndV2.Refusal, "Second refusal");
            if (File.Exists(Path.Combine(root, "routes.tsv"))) RecordRule2Visits(root);
            Debug.Log("PROMPT_MATRIX_RULE2_SCREEN_OK");
        }

        // Debug fixture only. Drive the actual package and session, independently of WPF's trace.
        private static void RecordRule2Visits(string root)
        {
            using var output = File.CreateText(Path.Combine(root, "unity.tsv"));
            using var scores = File.CreateText(Path.Combine(root, "unity-scores.tsv"));
            foreach (var line in File.ReadLines(Path.Combine(root, "routes.tsv")))
            {
                var route = line.Split('\t');
                var folder = route[0] == "hearts-full" ? "hearts-full" :
                    route[0] == "matched" ? "matched" : "unmatched";
                using var visit = new DemoSession(uint.Parse(route[1]));
                if (!visit.Load(Path.Combine(root, folder, "manifest.json")) || !visit.Start() ||
                    visit.NormalPlayMatches != (folder != "unmatched") || visit.SupportsService)
                    throw new InvalidOperationException(line + " / " + visit.Message);
                foreach (string action in route.Skip(2))
                {
                    if (!visit.Play(action)) throw new InvalidOperationException(line + " / " + visit.Message);
                    var t = visit.Rule2.History.Last();
                    var s = t.After;
                    output.WriteLine(string.Join("\t", folder, route[1], s.Turns, t.ActionId, t.ReactionId,
                        t.Before.Seed, t.Roll, s.Seed, s.Stamina, s.Intimacy, s.Excitement, s.Burden,
                        t.StaminaDelta, t.IntimacyDelta, t.ExcitementDelta, t.BurdenDelta,
                        s.RecoveryOnly, s.RecoveryUsed, s.End, t.Asset.CandidateId, t.Asset.Dialogue,
                        string.Join("|", visit.ResultLines.Select(x => x.Text)), t.ReactionSeed, t.OpenRoll,
                        t.SpecialId, t.SpecialCounts, t.AssetActionId, t.AssetVisit, s.Captured, s.Opened));
                    if (!visit.AdvanceResult()) throw new InvalidOperationException("Advance " + line);
                }
                if (visit.State != PlayState.Finished || !visit.Rule2.TryScore(visit.TurnCount, out var score))
                    throw new InvalidOperationException("Incomplete " + line);
                scores.WriteLine(string.Join("\t", folder, route[1], score.Turns, score.End, score.Base,
                    score.Affinity, score.Reactions, score.Intimacy, score.Excitement, score.Burden,
                    score.Special, score.Ending, score.Raw, score.Total, score.BaseFee, score.Fee));
            }
        }
    }
}
