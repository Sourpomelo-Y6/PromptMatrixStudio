using PromptMatrixGame.Rules;
using UnityEngine;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private void RenderRule2Checkout(RectTransform desk, RectTransform nav)
        {
            var owner = serviceV2;
            long revision = owner.Revision;
            bool done = owner.Phase == ServicePhase.Complete;
            var bill = done ? owner.History[owner.History.Count - 1] : owner.Pending;
            string heading = bill.Cancelled ? (done ? "取消完了" : "取消確認") : (done ? "精算完了" : "精算待ち");
            Caption(Area(desk, "Title", .05f, .025f, .9f, .08f), "◇　01 番席　" + heading + "　◇", 25, Pine, true);
            Fill(Area(desk, "Guests", .065f, .12f, .87f, .135f), new Color32(247, 229, 191, 255));
            Caption(Area(desk, "Customer", .08f, .124f, .84f, .064f), bill.Customer + " 様　／　担当 " + bill.Employee, 20, Ink, true);
            Caption(Area(desk, "Interaction", .08f, .19f, .84f, .055f), bill.Interaction, 18, Pine);
            Caption(Area(desk, "Reason", .06f, .27f, .88f, .062f), $"{DemoSession.EndLabel(bill.End)}　全{bill.Turns}手", 19, Ink, true);
            bool failed = !done && !owner.ReloadRequired && owner.SaveError != null;
            Caption(Area(desk, "Details", .05f, .335f, .90f, .125f), bill.Cancelled ?
                "行動前の取消です。\n売上と完了件数は変わりません。" : bill.Score.Breakdown, 19, Ink);
            if (!bill.Cancelled)
            {
                var special = Area(desk, "Special", .06f, .462f, .88f, .072f);
                if (bill.Score.Special != 0) Fill(special, new Color32(255, 218, 226, 255));
                Caption(Area(special, "Label", 0, 0, 1, 1), bill.Score.SpecialDetail, 21,
                    new Color32(146, 42, 77, 255), true);
            }
            Caption(Area(desk, "Satisfaction", .06f, .54f, .88f, .061f), bill.Cancelled ?
                "満足度　対象外" : $"満足度　{bill.Satisfaction} 点", 24, Pine, true);
            Caption(Area(desk, "Basis", .04f, .601f, .92f, .05f), bill.Cancelled ? "料金なし" : bill.Score.FeeDetail, 18, Ink);
            Caption(Area(desk, "Fee", .05f, .651f, .90f, .075f), $"今回料金　{bill.Fee:N0} 円", 30, Pine, true);
            if (failed || owner.ReloadRequired)
            {
                var warning = Area(desk, "Warning", .05f, .73f, .9f, .102f);
                Fill(warning, new Color32(255, 216, 196, 255));
                Caption(Area(warning, "Label", .015f, 0, .97f, 1),
                    owner.ReloadRequired ? "営業が更新されました。\n保存済みの営業を読み直してください。" :
                    bill.Cancelled ? "取消を保存できませんでした。\n取消は未確定です。" :
                    "保存できませんでした。\n未精算・売上には未反映です。", 20, new Color32(139, 38, 31, 255), true);
            }
            var action = Area(desk, "CheckoutAction", .065f, .844f, .87f, .114f);
            if (done)
            {
                Sign(action, "次の客を迎える", Pine, () => owner.ReceiveCustomer(revision));
                Sign(Area(nav, "Back", .77f, .18f, .20f, .64f), "単独交流へ戻る", Pine, LeaveService);
            }
            else if (owner.ReloadRequired)
                Sign(action, "保存済みの営業を読み直す", Pine, () => TryLoadService());
            else Sign(action, failed ? (bill.Cancelled ? "取消を再試行" : "精算を再試行") :
                (bill.Cancelled ? "取消を確定" : "精算する"), Pine,
                () => { if (owner == serviceV2) owner.Settle(bill.Id); });
            string guide = done ? $"保存済み　累計売上 {owner.Sales:N0} 円　／　空席" :
                $"確定前 {owner.Sales:N0} 円　→　確定後 {owner.Sales + bill.Fee:N0} 円";
            Caption(Area(nav, "Guide", .19f, .06f, done ? .56f : .79f, .88f),
                serviceLoadError ?? (failed ? $"現在の売上　{owner.Sales:N0} 円" : DeskError ?? guide), 20, Paper);
        }

        private void RenderCheckoutPanel(RectTransform desk, RectTransform nav)
        {
            var owner = service;
            bool complete = owner.Phase == ServicePhase.Complete;
            var bill = complete ? owner.LastReceipt : owner.Pending;
            string heading = bill.Cancelled ? (complete ? "取消完了" : "取消確認")
                : (complete ? "精算完了" : "精算待ち");
            Caption(Area(desk, "Title", .05f, .04f, .9f, .08f), "◇　01 番席　" + heading + "　◇", 25, Pine, true);
            Fill(Area(desk, "Guests", .07f, .14f, .86f, .136f), new Color32(247, 229, 191, 255));
            Caption(Area(desk, "Customer", .09f, .145f, .82f, .06f), bill.Customer + " 様", 22, Ink, true);
            Caption(Area(desk, "Employee", .09f, .205f, .82f, .06f), "担当　" + bill.Employee, 18, Pine);

            void Line(string key, float y, string label, string value)
            {
                Caption(Area(desk, key + "Label", .075f, y, .59f, .056f), label, 17, Ink);
                Caption(Area(desk, key, .665f, y, .26f, .056f), value, 19, Pine, true);
            }
            if (bill.Cancelled)
            {
                Caption(Area(desk, "Reason", .09f, .32f, .82f, .21f),
                    "行動を確定せずに終了しました。\n売上と接客件数は変わりません。", 19, Ink);
            }
            else
            {
                string reason = bill.End == NormalPlayEnd.Stamina ? "体力切れ"
                    : bill.End == NormalPlayEnd.Manual ? "手動終了" : "手数上限";
                Line("Base", .30f, "基礎点", "50");
                Line("Affinity", .36f, bill.Matches ? "好み一致" : "好みの一致なし", $"{bill.AffinityPoints:+0;-0;0}");
                Line("Reactions", .42f, $"通常 {bill.NormalCount}回・戸惑い {bill.ConfusedCount}回", $"{bill.ReactionPoints:+0;-0;0}");
                Line("End", .48f, reason, $"{bill.EndPoints:+0;-0;0}");
            }
            Fill(Area(desk, "Rule", .08f, .55f, .84f, .002f), Brass);
            Line("Satisfaction", .565f, "満足度", bill.Cancelled ? "対象外" : $"{bill.Satisfaction} 点");
            Caption(Area(desk, "Fee", .065f, .635f, .87f, .09f), $"今回料金　{bill.Fee:N0} 円", 26, Pine, true);
            Caption(Area(desk, "SeatStatus", .06f, .73f, .88f, .055f),
                complete ? "01 番席は空席です" : "確定後に席が空きます", 17, Ink);

            var action = Area(desk, "CheckoutAction", .065f, .81f, .87f, .12f);
            if (complete)
            {
                Sign(action, "次の客を迎える", Pine, () => owner.ReceiveCustomer());
                Sign(Area(nav, "Back", .77f, .18f, .20f, .64f), "単独交流へ戻る", Pine, LeaveService);
                Caption(Area(nav, "Summary", .19f, .1f, .56f, .8f),
                    bill.Cancelled ? "取消を保存しました" : $"売上に {bill.Fee:N0} 円を計上しました", 19, Paper);
                return;
            }
            if (owner.ReloadRequired)
                Sign(action, "保存済みの営業を読み直す", Pine, () => TryLoadService());
            else
                Sign(action, bill.Cancelled ? "取消を確定" : "精算する", Pine,
                    () => { if (owner == service) owner.Settle(bill.Id); });
            Caption(Area(nav, "Guide", .19f, .06f, .79f, .88f), serviceLoadError ?? owner.SaveError ??
                (bill.Cancelled ? "取消を確定すると接客を終了します。" : "精算を確定すると累計売上と接客完了件数が更新されます。"), 19, Paper);
        }
    }
}