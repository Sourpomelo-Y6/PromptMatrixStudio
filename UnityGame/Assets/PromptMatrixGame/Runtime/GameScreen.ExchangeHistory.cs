using System;
using System.Collections.Generic;
using PromptMatrixGame.Rules;
using UnityEngine;
using UnityEngine.UI;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private RectTransform historyView, historyDetail;
        private readonly List<Texture2D> historyImages = new List<Texture2D>();

        private void OpenHistory()
        {
            if (historyView != null || !exchangeView.gameObject.activeInHierarchy) return;
            exchangeView.gameObject.SetActive(false);
            var root = historyView = Area(transformCanvas, "History", 0, 0, 1, 1);
            Fill(root, Pine);
            Caption(Area(root, "Title", .015f, .01f, .18f, .07f), "交流履歴", 32, Paper, true);
            Caption(Area(root, "Pair", .2f, .01f, .56f, .07f),
                ExchangePair + "　｜　" + session.Interaction.name, 23, Paper, true);
            Sign(Area(root, "Close", .79f, .012f, .19f, .066f), "交流に戻る  Esc", Paper, CloseHistory, refresh: false);
            Fill(Area(root, "Rule", 0, .09f, 1, .004f), Brass);
            if (!session.IsNormalPlay)
            {
                if (session.TurnCount == 0) EmptyHistory(root);
                else ShowHistoryDetail("1手目　" + session.ActionName + " → " + session.ReactionName,
                    session.Image, session.ResultVariant);
                return;
            }
            if (session.UsesGauges)
            {
                Rule2History(root);
                return;
            }
            var turns = session.NormalPlayHistory;
            if (turns.Count == 0)
            {
                EmptyHistory(root);
                return;
            }

            for (int i = 0; i < turns.Count; i++)
            {
                var turn = turns[i];
                int before = i == 0 ? NormalPlayRules.DefaultStamina : turns[i - 1].Stamina;
                Texture2D image = null;
                try { image = PackageReader.ReadImage(turn.Asset.ImagePath); }
                catch (Exception ex) when (PackageReader.IsDataError(ex)) { /* Keep the recorded text available. */ }
                historyImages.Add(image);
                var row = Area(root, "Turn" + turn.Number, .016f, .115f + .292f * i, .359f, .272f);
                Fill(row, Paper);
                Rim(row, Brass);
                HistoryArt(Area(row, "Preview", .025f, .055f, .34f, .89f), image);
                Caption(Area(row, "Number", .39f, .04f, .58f, .18f),
                    $"{turn.Number}手目　 体力 {before} → {turn.Stamina}", 20, Ink);
                Caption(Area(row, "Summary", .38f, .235f, .6f, .30f), HistoryTitle(turn), 23, Pine, true);
                Sign(Area(row, "Show", .412f, .60f, .54f, .32f), "この場面を見る", Pine,
                    () => ShowHistoryTurn(turn), refresh: false);
            }
            ShowHistoryTurn(turns[turns.Count - 1]);
        }

        private void EmptyHistory(RectTransform root) =>
            Caption(Area(root, "Empty", .1f, .38f, .8f, .2f), "まだ交流履歴はありません。", 28, Paper);

        private string HistoryTitle(NormalPlayTurn turn) =>
            session.ActionLabel(turn.ActionId) + " → " + session.ReactionLabel(turn.Draw.ReactionId);

        private void HistoryArt(RectTransform frame, Texture2D image)
        {
            Fill(frame, new Color32(28, 43, 38, 255));
            if (image != null) FitArtwork(frame, image);
            else Caption(Area(frame, "Missing", .05f, .2f, .9f, .6f), "画像を読み込めません", 20, Paper);
        }

        private void ShowHistoryTurn(NormalPlayTurn turn)
        {
            int index = turn.Number - 1;
            ShowHistoryDetail($"{turn.Number}手目　{HistoryTitle(turn)}", historyImages[index], session.HistoryVariant(index));
        }

        private void ShowHistoryDetail(string titleText, Texture2D image, Variant variant, string changes = null, (Texture2D Image, string Text)[] frames = null)
        {
            if (historyDetail != null)
            {
                historyDetail.gameObject.SetActive(false);
                Destroy(historyDetail.gameObject);
            }
            var panel = historyDetail = session.IsNormalPlay
                ? Area(historyView, "Detail", .392f, .115f, .592f, .856f)
                : Area(historyView, "Detail", .12f, .115f, .76f, .856f);
            Fill(panel, Paper);
            Rim(panel, Brass);
            Caption(Area(panel, "Title", .015f, .006f, .97f, .072f),
                titleText, 26, Pine, true);
            if (frames != null)
            {
                for (int i = 0; i < frames.Length; i++)
                {
                    float width = .96f / frames.Length;
                    if (frames[i].Image != null)
                        HistoryArt(Area(panel, "Stage" + i, .02f + i * width, .10f, width, .48f), frames[i].Image);
                    var area = Area(panel, "Lines" + i, .02f + i * width, .60f, width, .36f);
                    ConversationLine(ConversationContent(area, Area(area, "Viewport", 0, 0, 1, 1)), frames[i].Text, false);
                }
                return;
            }
            HistoryArt(Area(panel, "Scene", .009f, .085f, .982f, changes == null ? .57f : .48f), image);
            if (changes != null)
                Caption(Area(panel, "Stats", .03f, .57f, .94f, .104f), changes, 19, Pine, true);
            var viewport = Area(panel, "Viewport", .035f, .68f, .93f, .295f);
            var content = ConversationContent(panel, viewport);
            foreach (var page in ConversationPages(session, variant))
            {
                if (!string.IsNullOrWhiteSpace(page.speech))
                    ConversationLine(content, page.speaker + "　「" + page.speech + "」", true);
                ConversationLine(content, page.description, false);
            }
        }

        private void CloseHistory()
        {
            if (historyView == null) return;
            historyView.gameObject.SetActive(false);
            Destroy(historyView.gameObject);
            historyView = historyDetail = null;
            foreach (var image in historyImages) PackageReader.ReleaseImage(image);
            historyImages.Clear();
            if (exchangeView != null) exchangeView.gameObject.SetActive(true);
        }
    }
}
