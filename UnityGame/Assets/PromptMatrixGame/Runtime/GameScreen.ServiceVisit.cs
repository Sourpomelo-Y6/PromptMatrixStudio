using PromptMatrixGame.Rules;
using UnityEngine;
using UnityEngine.UI;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private int VisitCapacity => session.UsesGauges ? session.Energy : NormalPlayRules.DefaultStamina;
        private string VisitStamina => $"体力 {session.RemainingStamina}/{VisitCapacity}";
        private string VisitTurns => $"{session.TurnCount}/{(session.UsesGauges ? session.Limit : NormalPlayRules.TurnLimit)} 手";

        private void RenderOccupiedSeat(RectTransform seat, RawImage table)
        {
            bool checkout = DeskPhase == ServicePhase.Checkout;
            if (!checkout)
            {
                table.raycastTarget = true;
                var open = seat.gameObject.AddComponent<Button>();
                open.targetGraphic = table;
                open.onClick.AddListener(() =>
                {
                    if (!open.isActiveAndEnabled) return;
                    viewingStore = false;
                    Refresh();
                });
            }

            // Borrow the current session's decoded texture. The session owns its lifetime.
            var card = Area(seat, "Visit", .13f, .005f, .74f, .99f);
            Fill(card, Pine);
            Rim(card, Brass, 3);
            if (session.Image != null)
            {
                var frame = Area(card, "Frame", 0, 0, 1, .78f);
                Fill(frame, new Color32(34, 44, 36, 255));
                var photo = Area(frame, "Latest", 0, 0, 1, 1);
                photo.pivot = new Vector2(.5f, .5f);
                photo.gameObject.AddComponent<RawImage>().texture = session.Image;
                var fit = photo.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                fit.aspectRatio = (float)session.Image.width / session.Image.height;
            }
            else
            {
                Caption(Area(card, "Start", .06f, .15f, .88f, .44f), checkout ? "取消確認" : "接客開始", 26, Paper, true);
            }
            if (checkout && !(serviceV2?.Pending.Cancelled ?? service.Pending.Cancelled))
            {
                var badge = Area(card, "Checkout", .02f, .035f, .31f, .15f);
                Fill(badge, Brass);
                Caption(Area(badge, "Label", 0, 0, 1, 1), "精算待ち", 16, Ink, true);
            }
            if (session.CanContinue)
            {
                var badge = Area(card, "Unread", .025f, .035f, .22f, .14f);
                Fill(badge, Brass);
                Caption(Area(badge, "Label", 0, 0, 1, 1), "未読", 16, Ink, true);
            }
            Caption(Area(card, "Employee", .015f, .79f, .39f, .19f), "01  " + session.Employee.name, 18, Paper, true);
            Caption(Area(card, "Stamina", .41f, .79f, .32f, .19f), VisitStamina, 16, Paper);
            Caption(Area(card, "Turns", .73f, .79f, .26f, .19f), VisitTurns, 16, Brass, true);
        }

        private void RenderVisitPanel(RectTransform desk, RectTransform nav)
        {
            bool unread = session.CanContinue;
            Caption(Area(desk, "Title", .06f, .05f, .88f, .08f), "◇　01 番席　接客中　◇", 24, Pine, true);
            Fill(Area(desk, "Participants", .07f, .155f, .86f, .21f), new Color32(247, 229, 191, 255));
            Caption(Area(desk, "Customer", .1f, .17f, .8f, .08f), session.Customer.name + " 様", 23, Ink, true);
            Caption(Area(desk, "Employee", .1f, .255f, .8f, .08f), "担当　" + session.Employee.name, 21, Pine);
            Caption(Area(desk, "Interaction", .08f, .395f, .84f, .08f), session.Interaction.name, 23, Ink, true);
            Caption(Area(desk, "Progress", .08f, .485f, .84f, .07f), VisitStamina + "　／　" + VisitTurns, 19, Pine);
            var track = Area(desk, "Gauge", .15f, .57f, .7f, .015f);
            Fill(track, new Color32(224, 208, 175, 255));
            Fill(Area(track, "Value", 0, 0, (float)session.RemainingStamina / VisitCapacity, 1), Pine);
            Caption(Area(desk, "LastAction", .07f, .635f, .86f, .06f),
                session.TurnCount == 0 ? "最初の行動を選べます" : session.ActionName, 18, Ink);
            if (session.TurnCount > 0)
                Caption(Area(desk, "Reaction", .07f, .7f, .86f, .07f), (session.IsTransition ? "切り替え　" : "最新の反応　") + session.ReactionName, 20, Pine, true);
            Sign(Area(desk, "Open", .07f, .815f, .86f, .12f), unread ? "結果を確認する" : "交流画面を開く",
                Pine, () => viewingStore = false);
            Caption(Area(nav, "Guide", .19f, .1f, .79f, .8f), DeskError ??
                (unread ? "未読の結果があります。01 番席を選んで確認してください。" : "01 番席を選ぶと交流画面に戻ります。"), 19, Paper);
        }
    }
}
