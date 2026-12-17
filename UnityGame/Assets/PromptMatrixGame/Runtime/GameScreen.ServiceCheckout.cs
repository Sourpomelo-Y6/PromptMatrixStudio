using PromptMatrixGame.Rules;
using UnityEngine;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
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