using UnityEngine.EventSystems;
using PromptMatrixGame.Rules;
using UnityEngine;
using UnityEngine.UI;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private RectTransform exchangeView, zoomView;

        private string ExchangePair => (session.IsPlayer ? "プレイヤー" : session.Customer.name + "様") + " × " + session.Employee.name;

        private void AdvanceExchange(DemoSession play, System.Func<DemoSession, bool> operation)
        {
            if (play != session) return;
            if (serviceMode) service.Advance(play, operation);
            else operation(play);
        }

        private void RenderIndividualExchange()
        {
            var root = exchangeView = Area(transformCanvas, "Exchange", 0, 0, 1, 1);
            Fill(root, Pine);
            var bar = Area(root, "Header", 0, 0, 1, .073f);
            Caption(Area(bar, "Seat", .01f, .1f, .20f, .8f), serviceMode ? "01番席　接客中" : "単独交流", 24, Paper, true);
            Caption(Area(bar, "Pair", .23f, .1f, .25f, .8f), ExchangePair, 24, Paper, true);
            Caption(Area(bar, "Interaction", .51f, .1f, .31f, .8f), session.Interaction.name, 24, Paper, true);
            Caption(Area(bar, "Turn", .85f, .1f, .14f, .8f), session.UsesGauges ? $"{session.TurnCount} / {session.Limit} 手" : session.IsNormalPlay ? VisitTurns : $"{session.TurnCount}/1 手", 24, Paper, true);
            foreach (float x in new[] { .22f, .495f, .835f })
                Fill(Area(bar, "Divider", x, .22f, .0015f, .56f), Brass);

            Fill(Area(root, "Trim", 0, .073f, 1, .836f), Brass);
            float left = session.UsesGauges ? .635f : .71f;
            var scene = Area(root, "Scene", .005f, .08f, left, .614f);
            RenderSceneArt(scene);
            var controls = Area(root, "Controls", left + .01f, .08f, .986f - left, .822f);
            if (session.UsesGauges) RenderRule2(controls);
            else RenderIndividualControls(controls);
            RenderConversation(Area(root, "Message", .005f, .697f, left, .205f), controls);

            var back = Area(root, "Return", .025f, .919f, .18f, .07f);
            if (serviceMode) Sign(back, "店内へ戻る", Paper, () => viewingStore = true);
            else Sign(back, "参加者を選び直す", Paper, session.ChooseParticipants);
            var status = !serviceMode ? session.Message : DeskError ?? (session.Independent ? "自動保存済み" : "精算・取消時に自動保存");
            if (serviceV2?.SaveError?.StartsWith("営業を保存できません") == true)
            {
                status = $"{failedOperation}を保存できませんでした。もう一度操作してください。";
                Fill(Area(root, "Warning", .213f, .919f, .57f, .07f), new Color32(139, 49, 36, 255));
            }
            Caption(Area(root, "Save", .215f, .913f, .565f, .082f), session.IsRuleV3 ? $"版3　残り {session.Limit - session.TurnCount} 手　｜　" + status : session.UsesGauges ? "ルール版2　｜　" + status : status, 18, Paper);
            Sign(Area(root, "History", .795f, .919f, .18f, .07f), "交流履歴", Paper, OpenHistory, refresh: false);
        }

        private void RenderIndividualControls(RectTransform panel)
        {
            Fill(panel, Paper);
            var play = session;
            var cream = new Color32(250, 232, 195, 255);
            Color amber = new Color32(175, 78, 9, 255);
            Color danger = new Color32(165, 45, 34, 255);
            Color gauge = play.RemainingStamina <= 1 ? danger : play.RemainingStamina <= 3 ? amber : Pine;
            Color reaction = play.ResultCell?.reaction_id == NormalPlayRules.Confused ? amber : Pine;
            void Badge(RectTransform r)
            {
                Fill(r, reaction);
                Caption(Area(r, "Name", .05f, 0, .90f, 1), play.ReactionName, 22, Paper, true);
            }
            foreach (float x in new[] { .075f, .71f })
                Fill(Area(panel, "Rule", x, .067f, .215f, .003f), Brass);
            Caption(Area(panel, "Employee", .29f, .016f, .42f, .1f), play.Employee.name, 34, Pine, true);
            if (play.IsNormalPlay)
            {
                Caption(Area(panel, "Stamina", .04f, .122f, .36f, .065f), VisitStamina, 23, gauge, true);
                var track = Area(panel, "Gauge", .415f, .14f, .51f, .029f);
                Fill(track, new Color32(220, 204, 170, 255));
                Fill(Area(track, "Value", 0, 0, (float)play.RemainingStamina / NormalPlayRules.DefaultStamina, 1), gauge);
            }
            else Caption(Area(panel, "Fixed", .04f, .122f, .92f, .065f), "固定反応　全1手", 22, Pine, true);
            Caption(Area(panel, "AffinityLabel", .04f, .20f, .36f, .065f), "好み一致", 21, Ink, true);
            Caption(Area(panel, "Affinity", .415f, .193f, .53f, .078f), play.MatchingFeatures, 21, Ink).alignment = TextAnchor.MiddleLeft;
            if (play.ResultCell != null)
            {
                Caption(Area(panel, "ReactionLabel", .04f, .274f, .36f, .065f), "最新反応", 21, Ink, true);
                Badge(Area(panel, "Reaction", .415f, .275f, .29f, .061f));
            }
            else if (play.State == PlayState.Playing) Caption(Area(panel, "Opening", .06f, .274f, .88f, .065f), "最初の行動を選んでください", 20, Pine);
            Fill(Area(panel, "Divider", .07f, .365f, .86f, .003f), Brass);
            if (play.State == PlayState.Finished)
            {
                Caption(Area(panel, "Finished", .06f, .41f, .88f, .1f), "交流終了", 32, Pine, true);
                Caption(Area(panel, "Summary", .04f, .53f, .92f, .12f),
                    play.IsNormalPlay ? $"{play.EndReason}　全{play.TurnCount}手" : "固定反応　全1手", 23, Ink);
                Sign(Area(panel, "Replay", .07f, .74f, .86f, .14f), "同じ組でもう一度", Pine, () => play.Replay());
                return;
            }
            if (!play.IsNormalPlay)
            {
                RenderFixedControls(panel, play);
                return;
            }
            Caption(Area(panel, "Heading", .06f, .384f, .88f, .086f), play.CanContinue ? "今回の結果" : "行動を選択", 29, Ink, true);
            if (play.CanContinue)
            {
                var card = Area(panel, "Result", .06f, .475f, .88f, .192f);
                card.gameObject.AddComponent<StorePlaque>().color = cream;
                Caption(Area(card, "Action", .05f, .07f, .90f, .34f), play.ActionName, 28, Pine, true);
                Caption(Area(card, "Arrow", .35f, .395f, .30f, .21f), "↓", 21, Ink);
                Badge(Area(card, "Reaction", .32f, .61f, .36f, .29f));
                int previous = play.TurnCount - 1;
                int before = previous == 0 ? NormalPlayRules.DefaultStamina : play.NormalPlayHistory[previous - 1].Stamina;
                void Change(string key, string label, float y, int from, int to, Color color)
                {
                    Caption(Area(panel, key + "Label", .09f, y, .34f, .06f), label, 21, Ink, true);
                    Caption(Area(panel, key, .44f, y, .46f, .06f), $"{from}  →  {to}", 25, color, true);
                }
                Change("StaminaChange", "体力", .675f, before, play.RemainingStamina, gauge);
                Fill(Area(panel, "Line", .09f, .736f, .82f, .002f), Brass);
                Change("TurnChange", "手数", .737f, previous, play.TurnCount, Pine);
                if (play.EndReason != "")
                    Caption(Area(panel, "Reason", .04f, .80f, .92f, .055f), play.EndReason + "で交流終了", 20, danger, true);
                return;
            }

            int index = 0;
            foreach (var action in play.AvailableActions)
            {
                var r = Area(panel, "DemoAction:" + action.id, .06f, .48f + index++ * .165f, .88f, .148f);
                Sign(r, action.name, cream, () => AdvanceExchange(play, s => s.Play(action.id)));
                var name = r.GetComponentInChildren<Text>();
                name.rectTransform.anchorMin = new Vector2(.04f, .42f);
                name.rectTransform.anchorMax = new Vector2(.96f, .90f);
                name.resizeTextMaxSize = name.fontSize = 29;
                var cost = Caption(Area(r, "Cost", .05f, .565f, .90f, .31f),
                    $"消費体力 {NormalPlayRules.StaminaCost(action.id)}", 21, Pine);
                var trigger = r.gameObject.AddComponent<EventTrigger>();
                void Highlight(EventTriggerType type, bool active)
                {
                    var entry = new EventTrigger.Entry { eventID = type };
                    entry.callback.AddListener(_ =>
                    {
                        r.GetComponent<StorePlaque>().color = active ? Pine : cream;
                        name.color = cost.color = active ? Paper : Pine;
                    });
                    trigger.triggers.Add(entry);
                }
                Highlight(EventTriggerType.PointerEnter, true);
                Highlight(EventTriggerType.PointerExit, false);
            }
            if (play.MissingCells != "")
                Caption(Area(panel, "Missing", .07f, .655f, .86f, .13f), "素材未収録のため選択不可\n" + play.MissingCells, 19, Ink);
            Fill(Area(panel, "Divider", .11f, .835f, .78f, .002f), Brass);
            Sign(Area(panel, "End", .09f, .869f, .82f, .094f), "交流を終える", Paper,
                () => AdvanceExchange(play, s => s.Finish()));
        }

        private void RenderFixedControls(RectTransform panel, DemoSession play)
        {
            if (play.CanFinish)
            {
                Sign(Area(panel, "Result", .06f, .47f, .88f, .21f), play.ActionName + " → " + play.ReactionName, Paper);
                Sign(Area(panel, "End", .07f, .81f, .86f, .13f), "交流を終える", Pine, () => play.Finish());
                return;
            }
            Caption(Area(panel, "Heading", .06f, .38f, .88f, .09f), "行動を選択", 28, Ink, true);
            var frame = Area(panel, "Actions", .06f, .49f, .88f, .47f);
            Fill(frame, Paper);
            var content = ConversationContent(frame, Area(frame, "Viewport", 0, 0, 1, 1));
            foreach (var action in play.AvailableActions)
            {
                var r = Rect("DemoAction:" + action.id, content, 0, 0, 0, 0);
                r.gameObject.AddComponent<LayoutElement>().preferredHeight = 72;
                Sign(r, action.name, Paper, () => play.Play(action.id));
            }
        }

        private int messagePage;
        private DemoSession messageSession;
        private int messageTurn;
        private bool hasNextPage;
        private string ReadCaption => !serviceMode || session.EndReason == "" ? "読み終えた" : "精算へ進む";

        private static (string speaker, string speech, string description)[] ConversationPages(DemoSession play, Variant variant)
        {
            var pages = new System.Collections.Generic.List<(string, string, string)>(2);
            void Add(string name, string speech, string description)
            {
                if (!string.IsNullOrWhiteSpace(speech) || !string.IsNullOrWhiteSpace(description))
                    pages.Add((name, speech, description));
            }
            if (variant != null)
            {
                if (play.IsFullInteraction)
                    Add(play.IsPlayer ? "プレイヤー" : play.Customer.name,
                        play.IsPlayer ? variant.player_dialogue?.ja : variant.customer_dialogue?.ja,
                        variant.pre_dialogue_narration?.ja);
                Add(play.Employee.name, variant.dialogue?.ja, variant.narration?.ja);
            }
            if (pages.Count == 0)
                pages.Add((null, null, variant == null ? "右の行動を選ぶと、ここにセリフと描写が表示されます。" : null));
            return pages.ToArray();
        }

        private void RenderConversation(RectTransform panel, RectTransform controls)
        {
            Fill(panel, Paper);
            var play = session;
            if (play.State == PlayState.Finished && play.TurnCount == 0)
            {
                Caption(Area(panel, "Empty", .03f, .1f, .94f, .8f), "行動を選ばずに交流を終了しました。", 23, Pine);
                return;
            }
            if (play.IsTransition)
            {
                var frames = play.Transitions[play.TurnCount];
                var index = play.FrameIndex;
                var prefix = play == unreadResume ? "再開　" : "";
                Caption(Area(panel, "Title", .035f, .03f, .93f, .29f),
                    prefix + play.ActionName + (frames.Length > 1 ? $"　{index + 1}/2" : ""), 23, Pine, true);
                var lines = ConversationContent(panel, Area(panel, "Viewport", .035f, .34f, .93f, .60f));
                ConversationLine(lines, frames[index].Text, false);
                if (!play.CanContinue) return;
                var owner = serviceV2;
                long revision = owner?.Revision ?? 0;
                Sign(Area(controls, "Next", .065f, .867f, .87f, .112f), play.NextFrame ? "次へ" : "行動を選ぶ", Pine, () =>
                {
                    if (play != session || play.FrameIndex != index) return;
                    if (play.NextFrame) play.ShowFrame(index + 1);
                    else if (owner != null)
                    {
                        failedOperation = "読了";
                        if (!owner.ReadResult(revision)) return;
                    }
                    else play.AdvanceResult();
                    unreadResume = null;
                });
                return;
            }
            var pages = ConversationPages(play, play.ResultVariant);
            if (messageSession != play || messageTurn != play.TurnCount)
            {
                messageSession = play;
                messageTurn = play.TurnCount;
                messagePage = 0;
            }
            if (!play.CanContinue) messagePage = pages.Length - 1;
            hasNextPage = play.CanContinue && messagePage + 1 < pages.Length;
            var page = pages[messagePage];
            bool speaking = !string.IsNullOrWhiteSpace(page.speech);
            if (speaking)
            {
                var plate = Area(panel, "Speaker", .025f, .045f, .21f, .225f);
                Fill(plate, Pine);
                Caption(Area(plate, "Name", .04f, 0, .92f, 1), page.speaker, 22, Paper, true);
            }
            if (play.CanContinue)
            {
                if (play == unreadResume && messagePage == 0)
                {
                    var strip = Area(panel, "Resume", .246f, .038f, .554f, .244f);
                    Fill(strip, Pine);
                    Caption(Area(strip, "Text", .01f, 0, .98f, 1), "再開　未読の結果を最初から表示しています", 19, Paper, true);
                }
                Caption(Area(panel, "Page", .81f, .12f, .18f, .24f),
                    $"{messagePage + 1} / {pages.Length}", 20, Pine, true);
                var next = Area(controls, "Next", .065f, .867f, .87f, .112f);
                Sign(next, hasNextPage ? "次へ" : ReadCaption, Pine, () =>
                {
                    if (hasNextPage)
                    {
                        unreadResume = null;
                        messagePage++;
                    }
                    else if (serviceV2 != null && play == session)
                    {
                        failedOperation = "読了";
                        if (serviceV2.ReadResult(serviceV2.Revision)) unreadResume = null;
                    }
                    else AdvanceExchange(play, s => s.AdvanceResult());
                });
                Caption(Area(panel, "Hint", .79f, .44f, .20f, .36f), "クリックで進む", 17, Pine);
                var body = panel.gameObject.AddComponent<Button>();
                body.transition = Selectable.Transition.None;
                body.onClick.AddListener(() => next.GetComponent<Button>().onClick.Invoke());
            }
            var viewport = Area(panel, "Viewport", .03f, speaking ? .31f : .1f,
                play.CanContinue ? .755f : .94f, speaking ? .64f : .82f);
            var content = ConversationContent(panel, viewport);
            ConversationLine(content, page.speech, true);
            ConversationLine(content, page.description, false);
        }

        private RectTransform ConversationContent(RectTransform panel, RectTransform viewport)
        {
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = Area(viewport, "Lines", 0, 0, 1, 1);
            content.anchorMin = new Vector2(0, 1);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlHeight = layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.spacing = 6;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = panel.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 36;

            return content;
        }

        private void ConversationLine(RectTransform content, string value, bool dialogue)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            var text = Label(Rect("Body", content, 0, 0, 0, 0), value, dialogue ? 25 : 21);
            text.color = dialogue ? Pine : Ink;
            text.fontStyle = dialogue ? FontStyle.Bold : FontStyle.Normal;
        }
    }
}
