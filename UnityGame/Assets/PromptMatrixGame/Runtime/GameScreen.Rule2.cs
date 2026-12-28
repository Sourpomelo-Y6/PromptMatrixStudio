using System.Linq;
using PromptMatrixGame.Rules;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private void Rule2Move(DemoSession play, string action)
        {
            if (play != session) return;
            if (serviceV2 != null)
            {
                failedOperation = "行動";
                serviceV2.Play(serviceV2.Revision, action);
            }
            else play.Play(action);
        }

        private RectTransform finishDialog;
        private string failedOperation;

        private void ConfirmFinish()
        {
            if (finishDialog != null) return;
            var owner = serviceV2;
            var current = session;
            long revision = owner?.Revision ?? 0;
            bool cancel = session.TurnCount == 0;
            var group = exchangeView.gameObject.AddComponent<CanvasGroup>();
            group.interactable = group.blocksRaycasts = false;
            finishDialog = Area(transformCanvas, "ConfirmFinish", 0, 0, 1, 1);
            Fill(finishDialog, new Color(0, .04f, .04f, .63f));
            var box = Area(finishDialog, "Dialog", .23f, .19f, .54f, .62f);
            Fill(box, Paper);
            Rim(box, Brass, 4);
            Caption(Area(box, "Title", .04f, .06f, .92f, .13f),
                cancel ? "接客を取り消しますか？" : "ここで接客を終了しますか？", 34, Pine, true);
            Caption(Area(box, "Guest", .05f, .23f, .90f, .09f),
                $"{session.Customer.name}様　担当 {session.Employee.name}　{session.ActionsTaken}/{session.Limit}手分", 23, Ink);
            var quote = Area(box, "Quote", .18f, .36f, .64f, .14f);
            Fill(quote, new Color32(249, 230, 185, 255));
            Caption(Area(quote, "Amount", 0, 0, 1, 1), $"見込額　{session.Estimate}円", 34, Pine, true);
            Caption(Area(box, "Warning", .04f, .52f, .92f, .18f),
                "終了後は行動に戻れません。\n" + (owner == null ? "単独交流は売上に含めません。" : cancel ? "売上と完了件数は変わりません。" : "売上は精算時に確定します。"), 23, Ink);
            var back = Area(box, "Back", .05f, .76f, .43f, .16f);
            Sign(back, "行動に戻る", Paper, () => { });
            Sign(Area(box, "Accept", .52f, .76f, .43f, .16f), owner == null ? "終了を確定" : cancel ? "取消手続きへ" : "終了して精算へ", Pine, () =>
            {
                if (owner != serviceV2 || current != session) return;
                if (owner == null) { current.Finish(); return; }
                failedOperation = cancel ? "取消" : "手動終了";
                owner.Finish(revision);
            });
            EventSystem.current.SetSelectedGameObject(back.gameObject);
        }

        private void RenderRule2(RectTransform panel)
        {
            var play = session;
            if (switchOwner == play && switchCursor == play.Rule3?.Cursor && play.State == PlayState.Playing)
            {
                RenderSwitch(panel, play);
                return;
            }
            switchOwner = null;
            var s = play.GaugeState;
            var step = play.IsRuleV3 ? play.Rule3.History.LastOrDefault()?.Action : play.Rule2.History.LastOrDefault();
            Color rose = new Color32(193, 68, 105, 255);
            Color orange = new Color32(195, 95, 10, 255);
            Color purple = new Color32(128, 81, 149, 255);
            Fill(panel, Paper);
            Fill(Area(panel, "Trim", .05f, .055f, .12f, .003f), Brass);
            Caption(Area(panel, "Employee", .18f, .007f, .44f, .095f), play.Employee.name, 32, Pine, true);
            var badge = Area(panel, "Reaction", .65f, .019f, .305f, .073f);
            var reactionColor = s.LastReaction == "confused" ? orange :
                s.LastReaction == "refuse" || s.LastReaction == "down" ? new Color32(153, 50, 41, 255) : Pine;
            Sign(badge, play.ReactionName ?? "開始", Pine);
            badge.GetComponent<StorePlaque>().color = reactionColor;

            void Gauge(int index, string label, int value, int max, int? delta, Color color)
            {
                float y = .10f + index * .077f;
                var row = Area(panel, "Gauge" + index, .044f, y, .912f, .074f);
                Caption(Area(row, "Label", 0, 0, .25f, .94f), label, 22, Ink, true);
                Caption(Area(row, "Amount", .28f, 0, .48f, .56f), $"{value} / {max}", 21, Ink, true)
                    .alignment = TextAnchor.MiddleLeft;
                string right = play.CanContinue && delta.HasValue ? delta.Value.ToString("+0;-0;±0") :
                    (100f * value / max).ToString("0.#") + "%";
                Caption(Area(row, "Change", .76f, 0, .24f, .56f), right, 20, Ink, true).alignment = TextAnchor.MiddleRight;
                var track = Area(row, "Track", .28f, .61f, .72f, .23f);
                Fill(track, new Color32(225, 209, 177, 255));
                Fill(Area(track, "Value", 0, 0, (float)value / max, 1), color);
            }
            Gauge(0, "体力", s.Stamina, play.Energy, step?.StaminaDelta, Pine);
            Gauge(1, "親密度", s.Intimacy, 100, step?.IntimacyDelta, rose);
            Gauge(2, "高揚度", s.Excitement, 100, step?.ExcitementDelta, orange);
            Gauge(3, "負担度", s.Burden, 100, step?.BurdenDelta, purple);
            bool ready = !s.Opened && s.Intimacy >= 65 && s.Burden <= 30;
            if (play.State != PlayState.Finished && (s.LastReaction != "refuse" || play.State == PlayState.Playing))
            {
                string status = s.Opened ? "発動済み" : ready ? "条件達成・未発動" : "未発動";
                Caption(Area(panel, "OpenStatus", .02f, .413f, .96f, .054f), "心を開く　" + status, 21,
                    ready || s.Opened ? rose : Ink, true);
            }
            Fill(Area(panel, "Divider", .045f, .47f, .91f, .003f), Brass);
            if (play.State == PlayState.Finished)
            {
                var score = play.Score;
                Caption(Area(panel, "Reason", .04f, .409f, .92f, .055f), $"{play.EndReason}　全{s.Turns}手", 20, Ink);
                if (score != null)
                {
                    Caption(Area(panel, "Details", .02f, .48f, .96f, .117f), score.Breakdown, 18, Ink);
                    Caption(Area(panel, "Special", .02f, .60f, .96f, .065f), score.SpecialDetail, 21, rose, true);
                }
                Caption(Area(panel, "Finished", .02f, .67f, .96f, .069f), score == null ? "満足度 対象外　参考料金 0円" :
                    $"満足度 {score.Total}点　参考料金 {score.Fee}円", 25, Pine, true);
                Caption(Area(panel, "Basis", .02f, .74f, .96f, .059f), score?.FeeDetail ?? "行動前の取消・料金なし", 18, Ink);
                Caption(Area(panel, "Guide", .02f, .80f, .96f, .05f), "単独交流は売上に含めません", 17, Pine);
                Sign(Area(panel, "Replay", .065f, .86f, .87f, .115f), "同じ組でもう一度", Pine, () => play.Replay());
                return;
            }
            if (play.CanContinue)
            {
                if (play.IsTransition)
                {
                    Caption(Area(panel, "Transition", .035f, .49f, .93f, .33f),
                        play.ActionName + "\n" + (play.NextFrame ? "いったんやめる" : "次の交流を始める") +
                        "\n切り替え 1手・体力消費なし", 24, Pine, true);
                }
                else Rule2Result(panel, step);
                return;
            }

            const string idC = NormalPlayRulesV2.Capture;
            var block = play.Check(idC);
            bool enabled = block == ActionBlockV2.None;
            bool chance = enabled && ready;
            bool any = enabled || play.AvailableActions.Any(a => play.Check(a.id) == ActionBlockV2.None);
            Caption(Area(panel, "Heading", .02f, .476f, .96f, .055f),
                !any ? "選べる行動がありません" : s.RecoveryOnly ? "限定回復" : "行動を選択", 23, Ink, true);
            for (int i = 0; i < NormalPlayRulesV2.Actions.Count; i++)
            {
                string id = NormalPlayRulesV2.Actions[i];
                var rect = Area(panel, "DemoAction:" + id, .035f + (i % 2) * .47f, .54f + (i / 2) * .103f, .46f, .096f);
                Rule2Action(rect, play, id);
            }
            var capture = Area(panel, "DemoAction:" + idC, .035f, .753f, .93f, .084f);
            Sign(capture, "心をつかむ　消費体力 2", enabled ? new Color32(255, 219, 103, 255)
                : new Color32(233, 226, 212, 255), () => Rule2Move(play, idC));
            var button = capture.GetComponent<Button>();
            button.interactable = enabled;
            button.transition = Selectable.Transition.None;
            if (enabled)
                HeartDecoration.Add(Area(capture, "Seal", .06f, .17f, .10f, .66f), !chance, chance, false);
            if (chance) Rim(capture, rose, 3);
            if (!enabled) capture.GetComponentInChildren<Text>().color = new Color32(115, 104, 94, 255);
            string hint = s.RecoveryOnly ? "回復中は相手に合わせるのみ" :
                s.Captured ? "使用済み" : !play.HasCapture ? "心をつかむの素材不足" :
                block == ActionBlockV2.LowExcitement ? $"高揚度があと{80 - s.Excitement}必要" :
                block == ActionBlockV2.HighBurden ? $"負担度をあと{s.Burden - 40}下げる" :
                block == ActionBlockV2.Stamina ? "体力があと1必要" :
                chance ? "同時発動のチャンス" : "使用可能";
            Caption(Area(panel, "CaptureHint", .015f, .84f, .97f, .055f), hint, 19, chance ? rose : Ink, true);
            var endLabel = serviceV2 == null
                ? (s.Turns == 0 ? "交流を取り消す（0手・料金なし）" : $"ここで終了　{play.ActionsTaken}/{play.Limit}手分・参考 {play.Estimate}円")
                : s.Turns == 0 ? "取消確認へ　0円" :
                $"終了確認へ　{play.ActionsTaken}/{play.Limit} 手分・{play.Estimate}円";
            if (play.IsRuleV3)
            {
                bool can = play.Rule3.Interactions.Any(id => play.Rule3.CheckSwitch(id) == SwitchBlock.None);
                string label = can ? "交流を切り替える" : play.Rule3.Interactions.Count == 1 ? "他の交流なし" : play.TurnCount == 0 || play.IsTransition ? "行動後に切り替え" :
                    play.Rule3.Remaining < 2 ? "残り手数不足" : "切り替え不可";
                var toggle = Area(panel, "Switch", .025f, .90f, .47f, .086f);
                Sign(toggle, label, can ? Pine : Paper, () =>
                {
                    switchOwner = play;
                    switchCursor = play.Rule3.Cursor;
                    switchTarget = null;
                    switchError = "";
                    switchOffset = 0;
                });
                toggle.GetComponent<Button>().interactable = can;
                endLabel = $"終了確認　{play.Estimate}円";
            }
            Sign(Area(panel, "End", play.IsRuleV3 ? .51f : .065f, .905f, play.IsRuleV3 ? .46f : .87f, .077f), endLabel, Paper, () =>
            {
                if (play != session) return;
                if (serviceV2 != null || play.IsRuleV3) ConfirmFinish();
                else play.Finish();
            }, refresh: serviceV2 == null && !play.IsRuleV3);
        }

        private DemoSession switchOwner;
        private PlayCursor switchCursor;
        private Interaction switchTarget;
        private string switchError;
        private int switchOffset;

        private void RenderSwitch(RectTransform panel, DemoSession play)
        {
            Fill(panel, Paper);
            var game = play.Rule3;
            Caption(Area(panel, "Title", .03f, .01f, .94f, .08f), "交流を切り替える", 29, Pine, true);
            Caption(Area(panel, "Cost", .02f, .09f, .96f, .07f),
                $"残り {game.Remaining} → {game.Remaining - 1} 手　体力消費なし", 21, Ink);
            var options = play.Interactions.Where(i => i != play.Interaction).ToArray();
            int row = 0;
            foreach (var target in options.Skip(switchOffset).Take(3))
            {
                var id = target.interaction_type_id;
                var block = game.CheckSwitch(id);
                var choice = Area(panel, "Choose:" + id, .035f, .17f + row++ * .146f, .93f, .137f);
                var detail = block == SwitchBlock.Stamina ? "体力不足" : block != SwitchBlock.None ? "選べる行動がありません" :
                    string.Join("、", target.actions.Where(a => NormalPlayRulesV2.Actions.Contains(a.id) &&
                        NormalPlayRulesV2.StaminaCost(a.id) <= game.State.Stamina).Select(a => a.name));
                Sign(choice, target.name + "\n" + detail, switchTarget == target ? Pine : Paper,
                    () => { switchTarget = target; switchError = ""; });
                choice.GetComponent<Button>().interactable = block == SwitchBlock.None;
            }
            if (switchOffset > 0) Sign(Area(panel, "Prev", .04f, .62f, .44f, .075f), "前の候補", Paper, () => switchOffset -= 3);
            if (switchOffset + 3 < options.Length) Sign(Area(panel, "More", .52f, .62f, .44f, .075f), "次の候補", Paper, () => switchOffset += 3);
            Caption(Area(panel, "Info", .035f, .70f, .93f, .14f),
                switchError != "" ? switchError : switchTarget == null ? "切り替え先を選んでください" :
                play.Interaction.name + " → " + switchTarget.name, 21, switchError == "" ? Pine : Color.red);
            Sign(Area(panel, "Back", .035f, .86f, .41f, .105f), "戻る", Paper, () => switchOwner = null);
            var accept = Area(panel, "CommitSwitch", .465f, .86f, .5f, .105f);
            var owner = serviceV2;
            long revision = owner?.Revision ?? 0;
            Sign(accept, switchError == "" ? "切り替える" : "再試行", Pine, () =>
            {
                if (play != session || game.Cursor != switchCursor || switchTarget == null) return;
                failedOperation = "切り替え";
                var target = switchTarget.interaction_type_id;
                if (owner == null ? play.Switch(target) : owner.Switch(revision, target)) switchOwner = null;
                else switchError = owner == null ? play.Message : DeskError;
            });
            accept.GetComponent<Button>().interactable = switchTarget != null;
        }

        private static string SpecialLabel(NormalPlayTurnV2 turn) => turn.SpecialId switch
        {
            NormalPlayRulesV2.Capture => "心をつかむ",
            NormalPlayRulesV2.Open => "心を開く",
            NormalPlayRulesV2.Together => "同時発動",
            _ => ""
        };

        private string TurnTitle(NormalPlayTurnV2 turn)
        {
            string title = $"{turn.After.Turns}手目　{session.ActionLabel(turn.ActionId)} → {session.ReactionLabel(turn.ReactionId)}";
            if (turn.SpecialId != "" && (!turn.SpecialCounts || turn.SpecialId != turn.ActionId))
                title += "　" + SpecialLabel(turn) + (turn.SpecialCounts ? "" : "（評価対象外）");
            return title;
        }

        private NormalPlayTurnV2 animatedTurn;
        private float burstStart;
        private string SoloEffect(PlayEntryV3 entry)
        {
            if(entry?.Personality==null) return "";
            var skill=session.Rule3.Personality.Skill;
            if(skill=="welcome" || skill=="comfort" || skill=="backup")
                return SkillName(skill)+"は単独交流では無効　実移動 "+entry.Personality.Transfer.ToString("+0;-0;0");
            return EffectText(entry.Personality);
        }

        private void Rule2Result(RectTransform panel, NormalPlayTurnV2 t)
        {
            var card = Area(panel, "ResultCard", .04f, .495f, .92f, .35f);
            bool gold = t.SpecialCounts && t.ActionId == NormalPlayRulesV2.Capture;
            bool pink = t.SpecialCounts && t.OpenSucceeded;
            Color rose = new Color32(163, 38, 84, 255);
            Fill(card, pink ? new Color32(255, 225, 231, 255) : gold ? new Color32(255, 236, 171, 255) :
                new Color32(244, 231, 204, 255));
            Rim(card, pink && !gold ? rose : Brass);
            if (gold && pink)
            {
                var ribbon = Area(card, "Ribbon", .012f, .024f, .976f, .36f);
                ribbon.gameObject.AddComponent<StorePlaque>().color = rose;
            }
            if (gold || pink)
            {
                var icon = Area(card, "Hearts", .035f, .06f, .20f, .33f);
                HeartDecoration.Add(icon, gold, pink, false);
                if (animatedTurn != t)
                {
                    animatedTurn = t;
                    burstStart = Time.unscaledTime;
                }
                if (Time.unscaledTime - burstStart < HeartDecoration.Duration)
                    HeartDecoration.Add((RectTransform)exchangeView.Find("Scene"), gold, pink, true, burstStart);
            }
            float inset = t.SpecialCounts ? .235f : .03f;
            Caption(Area(card, "Title", inset, .045f, .97f-inset, .32f),
                t.SpecialCounts ? SpecialLabel(t) : session.ReactionName, 34, gold && pink ? Paper : pink ? rose : Pine, true);
            Caption(Area(card, "Action", .015f, .375f, .97f, .19f),
                gold && pink ? "心をつかむ × 心を開く" : session.ActionName + " → " + session.ReactionName, 22, Ink, true);
            Fill(Area(card, "Line", .08f, .58f, .84f, .009f), Brass);
            string Delta(int n) => n.ToString("+0;-0;±0");
            string changes = t.IntimacyDelta == 0 && t.ExcitementDelta == 0 && t.BurdenDelta == 0
                ? $"体力 {Delta(t.StaminaDelta)}　ほかの変化なし"
                : $"体力 {Delta(t.StaminaDelta)}　親密度 {Delta(t.IntimacyDelta)}\n高揚度 {Delta(t.ExcitementDelta)}　負担度 {Delta(t.BurdenDelta)}";
            string effect=SoloEffect(session.Rule3?.History.LastOrDefault());
            if(effect.Length>0) changes+="\n"+effect;
            Caption(Area(card, "Changes", .02f, .61f, .96f, .37f), changes, 21, Pine, true);
        }

        private void Rule2Action(RectTransform rect, DemoSession play, string id)
        {
            var state = play.GaugeState;
            var block = play.Check(id);
            bool enabled = play.State == PlayState.Playing && block == ActionBlockV2.None;
            string name = id switch
            {
                NormalPlayRulesV2.Direct => "素直に動かす",
                NormalPlayRulesV2.Match => "相手に合わせる",
                NormalPlayRulesV2.Intense => "激しく動かす",
                _ => "フェイント"
            };
            string detail = "消費体力 " + NormalPlayRulesV2.StaminaCost(id);
            if (block == ActionBlockV2.MissingCells) detail = "素材なし";
            else if (!play.CanContinue)
            {
                if (block == ActionBlockV2.Stamina) detail = "体力不足";
                else if (block == ActionBlockV2.RecoveryOnly) detail = "限定回復中";
                else if (id == NormalPlayRulesV2.Feint)
                {
                    var timing = NormalPlayRulesV2.FeintStatus(state);
                    if (timing == FeintTiming.Prepared) detail += "・好機";
                    if (timing == FeintTiming.Repeated) detail += "・連続注意";
                }
                else if (id == NormalPlayRulesV2.Match && NormalPlayRulesV2.DiminishingMatch(state))
                    detail += "・効果低下";
            }
            Color cream = new Color32(250, 233, 198, 255);
            Color muted = new Color32(113, 101, 83, 255);
            Sign(rect, name, enabled ? cream : new Color32(237, 227, 207, 255), () => Rule2Move(play, id));
            var button = rect.GetComponent<Button>();
            button.interactable = enabled;
            button.transition = Selectable.Transition.None;
            var title = rect.GetComponentInChildren<Text>();
            title.rectTransform.anchorMin = new Vector2(.035f, .43f);
            title.rectTransform.anchorMax = new Vector2(.965f, .92f);
            var hint = Caption(Area(rect, "Cost", .03f, .55f, .94f, .36f), detail, 17, Pine);
            if (!enabled) { title.color = hint.color = muted; return; }
            var hover = rect.gameObject.AddComponent<EventTrigger>();
            void Highlight(EventTriggerType type, bool active)
            {
                var entry = new EventTrigger.Entry { eventID = type };
                entry.callback.AddListener(_ =>
                {
                    rect.GetComponent<StorePlaque>().color = active ? Pine : cream;
                    title.color = hint.color = active ? Paper : Pine;
                });
                hover.triggers.Add(entry);
            }
            Highlight(EventTriggerType.PointerEnter, true);
            Highlight(EventTriggerType.PointerExit, false);
        }

        private void Rule2History(RectTransform root)
        {
            if (session.IsRuleV3) { SwitchHistory(root); return; }
            var turns = session.Rule2.History;
            if (turns.Count == 0) { EmptyHistory(root); return; }
            var list = Area(root, "List", .015f, .115f, .36f, .855f);
            var rows = ConversationContent(list, Area(list, "Viewport", 0, 0, 1, 1));
            foreach (var turn in turns)
            {
                int n = turn.After.Turns;
                var row = Rect("Turn" + n, rows, 0, 0, 0, 0);
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 164;
                Fill(row, Paper);
                HistoryArt(Area(row, "Preview", .018f, .045f, .30f, .91f), session.Rule2Image(n-1));
                Caption(Area(row, "Title", .34f, .03f, .64f, .28f), TurnTitle(turn), 19, Pine, true);
                Caption(Area(row, "Stats", .33f, .31f, .66f, .30f), Rule2Changes(turn), 16, Ink);
                Sign(Area(row, "Show", .37f, .65f, .575f, .30f), "この場面を見る", Pine,
                    () => ShowRule2Turn(turn), refresh: false);
            }
            ShowRule2Turn(turns[turns.Count - 1]);
        }

        private void SwitchHistory(RectTransform root)
        {
            if (session.TurnCount == 0) { EmptyHistory(root); return; }
            var list = Area(root, "List", .015f, .115f, .36f, .855f);
            var rows = ConversationContent(list, Area(list, "Viewport", 0, 0, 1, 1));
            foreach (var entry in session.Rule3.History)
            {
                int n = entry.After.Turns;
                var title = session.EntryTitle(entry);
                var row = Rect("Turn" + n, rows, 0, 0, 0, 0);
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 104;
                void Show()
                {
                    if (entry.Action == null) ShowHistoryDetail(title, null, null, frames: session.Transitions[n]);
                    else ShowHistoryDetail(title, session.Rule2Image(n-1), session.HistoryVariant(n-1),
                        Rule2Changes(entry.Action)+(entry.Personality==null?"":"\n"+SoloEffect(entry)));
                }
                Sign(row, title, Paper, Show, refresh: false);
                if (n == session.TurnCount) Show();
            }
        }

        private static string Rule2Changes(NormalPlayTurnV2 turn)
        {
            var a = turn.Before;
            var b = turn.After;
            return $"体力 {a.Stamina}→{b.Stamina}　親密度 {a.Intimacy}→{b.Intimacy}\n" +
                $"高揚度 {a.Excitement}→{b.Excitement}　負担度 {a.Burden}→{b.Burden}";
        }

        private void ShowRule2Turn(NormalPlayTurnV2 turn)
        {
            int n = turn.After.Turns;
            ShowHistoryDetail(TurnTitle(turn),
                session.Rule2Image(n-1), session.HistoryVariant(n-1), Rule2Changes(turn));
        }
    }
}
