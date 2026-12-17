using System;
using PromptMatrixGame.Rules;
using UnityEngine;
using UnityEngine.UI;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private RectTransform exchangeView, zoomView;

        private void RenderServiceExchange()
        {
            var root = exchangeView = Area(transformCanvas, "Exchange", 0, 0, 1, 1);
            Fill(root, Pine);
            var bar = Area(root, "Header", 0, 0, 1, .073f);
            Caption(Area(bar, "Seat", .01f, .1f, .20f, .8f), "01番席　接客中", 24, Paper, true);
            Caption(Area(bar, "Pair", .23f, .1f, .25f, .8f), session.Customer.name + "様 × " + session.Employee.name, 24, Paper, true);
            Caption(Area(bar, "Interaction", .51f, .1f, .31f, .8f), session.Interaction.name, 24, Paper, true);
            Caption(Area(bar, "Turn", .85f, .1f, .14f, .8f), VisitTurns, 24, Paper, true);
            foreach (float x in new[] { .22f, .495f, .835f })
                Fill(Area(bar, "Divider", x, .22f, .0015f, .56f), Brass);

            Fill(Area(root, "Trim", 0, .073f, 1, .836f), Brass);
            var scene = Area(root, "Scene", .005f, .08f, .71f, .614f);
            RenderSceneArt(scene);
            RenderConversation(Area(root, "Message", .005f, .697f, .71f, .205f));
            RenderServiceControls(Area(root, "Controls", .72f, .08f, .276f, .822f));

            Sign(Area(root, "Return", .025f, .919f, .18f, .07f), "店内へ戻る", Paper, () => viewingStore = true);
            var status = service.SaveError ?? (session.Independent ? "自動保存済み" : "精算・取消時に自動保存");
            Caption(Area(root, "Save", .215f, .913f, .565f, .082f), status, 18, Paper);
            Caption(Area(root, "Hint", .79f, .919f, .20f, .065f), session.Image == null ? "行動選択中" : "画像をクリックで拡大", 17, Brass);
        }

        private void RenderServiceControls(RectTransform panel)
        {
            Fill(panel, Paper);
            var play = session;
            var owner = service;
            void Advance(Func<DemoSession, bool> operation) => owner.Advance(play, operation);
            Caption(Area(panel, "Employee", .06f, .035f, .88f, .08f), "◇　" + play.Employee.name + "　◇", 28, Pine, true);
            Caption(Area(panel, "Stamina", .045f, .14f, .39f, .06f), VisitStamina, 20, Ink, true);
            var track = Area(panel, "Gauge", .45f, .16f, .48f, .023f);
            Fill(track, new Color32(220, 204, 170, 255));
            Fill(Area(track, "Value", 0, 0, (float)play.RemainingStamina / NormalPlayRules.DefaultStamina, 1),
                play.RemainingStamina > 3 ? Pine : new Color32(198, 100, 18, 255));
            Caption(Area(panel, "Affinity", .06f, .217f, .88f, .065f), "好み一致　" + play.MatchingFeatures, 18, Ink);
            Caption(Area(panel, "Reaction", .06f, .29f, .88f, .06f),
                play.Image == null ? "交流開始" : "最新反応　" + play.ReactionName, 21, Pine, true);
            Fill(Area(panel, "Divider", .07f, .38f, .86f, .003f), Brass);
            if (play.CanContinue)
            {
                Caption(Area(panel, "Heading", .06f, .414f, .88f, .07f), "今回の結果", 25, Ink, true);
                Sign(Area(panel, "Result", .065f, .515f, .87f, .19f),
                    play.ActionName + "\n↓\n" + play.ReactionName, new Color32(248, 229, 183, 255));
                Caption(Area(panel, "Progress", .06f, .73f, .88f, .073f),
                    play.EndReason == "" ? VisitTurns : play.EndReason, 20, Ink);
                Caption(Area(panel, "Hint", .04f, .83f, .92f, .13f), "本文クリックで進む", 19, Pine);
                return;
            }

            Caption(Area(panel, "Heading", .06f, .414f, .88f, .07f), "行動を選択", 25, Ink, true);
            int index = 0;
            foreach (var action in play.AvailableActions)
            {
                var r = Area(panel, "DemoAction:" + action.id, .06f, .51f + index++ * .155f, .88f, .135f);
                Sign(r, $"{action.name}（消費体力 {NormalPlayRules.StaminaCost(action.id)}）",
                    new Color32(250, 232, 195, 255), () => Advance(s => s.Play(action.id)));
            }
            Sign(Area(panel, "End", .11f, .86f, .78f, .093f), "交流を終える", Paper, () => Advance(s => s.Finish()));
        }

        private int messagePage;
        private DemoSession messageSession;
        private int messageTurn;
        private bool hasNextPage;
        private string ReadCaption => session.EndReason == "" ? "読み終えた" : "精算へ進む";

        private static (string speaker, string speech, string description)[] ConversationPages(DemoSession play)
        {
            var pages = new System.Collections.Generic.List<(string, string, string)>(2);
            void Add(string name, string speech, string description)
            {
                if (!string.IsNullOrWhiteSpace(speech) || !string.IsNullOrWhiteSpace(description))
                    pages.Add((name, speech, description));
            }
            var variant = play.ResultVariant;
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

        private void RenderConversation(RectTransform panel)
        {
            Fill(panel, Paper);
            var play = session;
            var owner = service;
            var pages = ConversationPages(play);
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
                Caption(Area(panel, "Page", .81f, .12f, .18f, .24f),
                    $"{messagePage + 1} / {pages.Length}", 20, Pine, true);
                var next = Area(panel, "Next", .815f, .51f, .17f, .38f);
                Sign(next, hasNextPage ? "次へ" : ReadCaption, Pine, () =>
                {
                    if (hasNextPage) messagePage++;
                    else owner.Advance(play, s => s.AdvanceResult());
                });
                var body = panel.gameObject.AddComponent<Button>();
                body.transition = Selectable.Transition.None;
                body.onClick.AddListener(() => next.GetComponent<Button>().onClick.Invoke());
            }
            var viewport = Area(panel, "Viewport", .03f, speaking ? .31f : .1f,
                play.CanContinue ? .755f : .94f, speaking ? .64f : .82f);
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

            void Line(string value, bool dialogue)
            {
                if (string.IsNullOrWhiteSpace(value)) return;
                var text = Label(Rect("Body", content, 0, 0, 0, 0), value, dialogue ? 25 : 21);
                text.color = dialogue ? Pine : Ink;
                text.fontStyle = dialogue ? FontStyle.Bold : FontStyle.Normal;
            }
            Line(page.speech, true);
            Line(page.description, false);
        }
    }
}
