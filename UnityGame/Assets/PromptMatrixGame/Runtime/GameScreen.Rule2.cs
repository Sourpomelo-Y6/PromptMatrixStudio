using System.Linq;
using PromptMatrixGame.Rules;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private void RenderRule2(RectTransform panel)
        {
            var play = session;
            var engine = play.Rule2;
            var s = engine.State;
            var step = engine.History.LastOrDefault();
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
                float y = .112f + index * .098f;
                var row = Area(panel, "Gauge" + index, .044f, y, .912f, .091f);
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
            Gauge(0, "体力", s.Stamina, NormalPlayRulesV2.DefaultStamina, step?.StaminaDelta, Pine);
            Gauge(1, "親密度", s.Intimacy, 100, step?.IntimacyDelta, rose);
            Gauge(2, "高揚度", s.Excitement, 100, step?.ExcitementDelta, orange);
            Gauge(3, "負担度", s.Burden, 100, step?.BurdenDelta, purple);
            Fill(Area(panel, "Divider", .045f, .51f, .91f, .003f), Brass);
            if (play.State == PlayState.Finished)
            {
                Caption(Area(panel, "Finished", .04f, .54f, .92f, .10f), "交流終了", 31, Pine, true);
                Caption(Area(panel, "Reason", .04f, .65f, .92f, .10f), $"{play.EndReason}　全{s.Turns}手", 24, Ink);
                Sign(Area(panel, "Replay", .065f, .80f, .87f, .14f), "同じ組でもう一度", Pine, () => play.Replay());
                return;
            }

            bool recovery = s.RecoveryOnly;
            bool any = engine.AvailableActions.Any(id => engine.Check(id) == ActionBlockV2.None);
            string heading = play.CanContinue ? play.ActionName + " → " + play.ReactionName :
                recovery ? "限定回復" : "行動を選択";
            string note = play.CanContinue ? (play.EndReason == "" ? "" : "読了後に終了　" + play.EndReason)
                : !any ? "選べる行動がありません。交流を終了してください"
                : recovery ? "相手に合わせるか、交流を終了できます" : "";
            Caption(Area(panel, "Heading", .03f, .515f, .94f, note == "" ? .083f : .05f), heading, 26, Ink, true);
            if (note != "") Caption(Area(panel, "Note", .015f, .565f, .97f, .037f), note, 16, orange, true);
            for (int i = 0; i < NormalPlayRulesV2.Actions.Count; i++)
            {
                string id = NormalPlayRulesV2.Actions[i];
                var rect = Area(panel, "DemoAction:" + id, .035f + (i % 2) * .47f, .61f + (i / 2) * .124f, .46f, .116f);
                Rule2Action(rect, play, id);
            }
            if (play.CanFinish)
                Sign(Area(panel, "End", .065f, .873f, .87f, .10f), "交流を終了", Paper, () => play.Finish());
        }

        private void Rule2Action(RectTransform rect, DemoSession play, string id)
        {
            var state = play.Rule2.State;
            var block = play.Rule2.Check(id);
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
            Sign(rect, name, enabled ? cream : new Color32(237, 227, 207, 255), () => play.Play(id));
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
                string action = session.ActionLabel(turn.ActionId) + " → " + session.ReactionLabel(turn.ReactionId);
                Caption(Area(row, "Title", .34f, .03f, .64f, .28f), $"{n}手目　{action}", 19, Pine, true);
                Caption(Area(row, "Stats", .33f, .31f, .66f, .30f), Rule2Changes(turn), 16, Ink);
                Sign(Area(row, "Show", .37f, .65f, .575f, .30f), "この場面を見る", Pine,
                    () => ShowRule2Turn(turn), refresh: false);
            }
            ShowRule2Turn(turns[turns.Count - 1]);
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
            ShowHistoryDetail($"{n}手目　{session.ActionLabel(turn.ActionId)} → {session.ReactionLabel(turn.ReactionId)}",
                session.Rule2Image(n-1), session.HistoryVariant(n-1), Rule2Changes(turn));
        }
    }
}
