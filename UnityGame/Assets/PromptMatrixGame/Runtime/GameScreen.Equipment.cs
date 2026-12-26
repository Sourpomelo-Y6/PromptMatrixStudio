using System;
using System.Linq;
using PromptMatrixGame.Rules;
using UnityEngine;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private int storeIndex;
        private bool investmentDetails;
        private static readonly Equipment[] Items = { Equipment.WaitingArea, Equipment.Comfort, Equipment.FifthSeat, Equipment.RestRoom };
        private static readonly string[] ItemNames = { "待合拡張", "待合快適設備", "5席目", "休憩室" };
        private static readonly string[] ItemEffects = {
            "待合を2人から3人に拡張。翌日から快適設備も購入できます。",
            "待機猶予が4から5に延びます。閉店時刻は変わりません。",
            "全日5席。予測重視では繁忙日のみ最大5人を編成します。",
            "休日の疲労回復が50から70に。全員休業は次回から適用。"
        };
        private static readonly string[] Signals = { "満員退店", "待ち切れ", "満席を経験した待ち切れ", "全員休業・疲労50超の休日" };
        private static readonly string[] Uses = { "待合3人目", "延長中の着席", "5席目の配席", "追加回復人数" };

        private string ItemList(Equipment mask) => string.Join("・",Items.Select((item,i)=>
            (mask & item)!=0 ? ItemNames[i] : null).Where(s=>s!=null));

        private static string ReferenceText(InvestmentReview review)
        {
            var r=review.Reference;
            if(r==null) return "この条件の比較試験はありません";
            string days=r.MedianRecoveryDays.HasValue?$"中央値 {r.MedianRecoveryDays:0.#}日":"未回収";
            return $"回収 {r.Recovered}/9　{days}　期末プラス {r.PositiveAt365}/9";
        }

        private void DrawStore()
        {
            var report=new BusinessAnalysis(business,7);
            var q=business.Quote(pendingShifts,purchases);
            var list=Sheet("EquipmentList",.025f,.112f,.385f,.698f);
            Note(list,"店舗設備",.03f,.016f,.94f,.105f,32,true,Pine);
            for(int i=0;i<Items.Length;i++)
            {
                int index=i;
                var e=Items[i];
                var status=report.Investments[e].Status;
                string label=status==InvestmentStatus.Owned?"所有済":(purchases&e)!=0?"購入予定":
                    status==InvestmentStatus.Eligible?"未購入":"条件あり";
                Key(list,"Item"+i,ItemNames[i]+"　"+label,.045f,.15f+i*.171f,.91f,.14f,
                    ()=>storeIndex=index,true,i==storeIndex);
            }
            Note(list,$"開店時 { (q.Has(Equipment.FifthSeat)?5:seats) }席　待合 {q.Capacity}人　猶予 {(q.Has(Equipment.Comfort)?5:4)}",
                .02f,.845f,.96f,.115f,24,true,Pine);

            var panel=Sheet("EquipmentDetail",.424f,.112f,.551f,.698f);
            var item=Items[storeIndex];
            var r=report.Investments[item];
            var rate=DailyCosts.Rate(item);
            bool selected=(purchases&item)!=0;
            Note(panel,ItemNames[storeIndex],.03f,.018f,.94f,.095f,32,true,Pine);
            Note(panel,ItemEffects[storeIndex],.04f,.111f,.92f,.122f,23,true);
            ReportRow(panel,.246f,.095f,true,0,"購入費","維持費／営業日","30日回収に必要");
            ReportRow(panel,.345f,.097f,false,2,$"{rate.Price:N0} 円",$"{rate.Upkeep} 円",
                $"{Math.Ceiling(rate.Price/30d+rate.Upkeep)} 円／日");
            Note(panel,$"直近7日　{Signals[storeIndex]}　{r.SignalDays}日",.02f,.451f,.96f,.088f,22,true,Pine);
            Note(panel,"比較試験　予測重視・自動／365営業日",.02f,.547f,.96f,.074f,20,true);
            bool combined=r.Status!=InvestmentStatus.Owned && ((purchases & ~item)!=0 || NewHires.Length>0);
            Note(panel,combined?"同時購入・雇用を含む試算はありません":ReferenceText(r),.02f,.62f,.96f,.085f,22,true,Pine);
            string action=r.Status switch
            {
                InvestmentStatus.Owned=>$"第{r.PurchaseDay}日購入　累計 {r.LifetimeCost:N0} 円",
                InvestmentStatus.RequiresWaitingArea=>"待合拡張の翌日から購入可能",
                InvestmentStatus.RequiresFiveStaff=>"5人在籍の翌日から購入可能",
                _=>selected?"購入予定から外す":"購入予定に加える"
            };
            Key(panel,"ToggleItem",action,.055f,.72f,.89f,.139f,()=>{
                purchases^=item;
                allowDebt=false;
                if(item==Equipment.FifthSeat && !customShifts) ApplyPolicy(policy);
            },r.Status==InvestmentStatus.Eligible,!selected);
            Note(panel,$"購入計 {q.Purchase:N0} 円　維持費計 {q.Maintenance:N0} 円／日",.02f,.873f,.96f,.095f,22,true);
            var strip=Area(multiRoot,"Quote",.025f,.823f,.95f,.055f);
            long left=business.Balance-q.Total;
            Fill(strip,left<0?Honey:Pine);
            Note(strip,$"本日の支出 {q.Total:N0} 円　　"+(left<0?$"{-left:N0} 円不足":$"売上前の残高 {left:N0} 円")+
                "　　購入は開店時に確定",0,0,1,1,22,true,left<0?Ink:Paper);
            Footer(0,"Back","開店準備に戻る",()=>page=FloorPage.Prepare);
            Footer(3,"CostReview","費用を確認",()=>page=FloorPage.Buy,true,true);
        }

        private void DrawInvestment(RectTransform panel,BusinessAnalysis report)
        {
            var p=report.Current;
            var u=p.Activity;
            for(int i=0;i<Items.Length;i++)
            {
                int index=i;
                Key(panel,"Review"+i,ItemNames[i],.022f+i*.24f,.262f,.232f,.097f,()=>storeIndex=index,true,storeIndex==i);
            }
            var r=report.Investments[Items[storeIndex]];
            string Rate(double? x)=>x?.ToString("0.0%")??"—";
            string Cash(double? x)=>x?.ToString("N0")??"—";
            Footer(3,"ReviewDetails",investmentDetails?"利用と費用":"投資判断の詳細",()=>investmentDetails=!investmentDetails);
            if(investmentDetails)
            {
                ReportRow(panel,.38f,.095f,true,0,"時間切れ","満席を経験","担当不足を経験","素材不足を経験","経過日純利益");
                ReportRow(panel,.48f,.095f,false,2,p.Timeout+"人",u.TimedOutAfterSeatWait+"人",
                    u.TimedOutAfterStaffWait+"人",u.TimedOutAfterInteractionWait+"人",Cash(p.NetPerElapsedDay)+"円");
                Note(panel,"同じ客が複数の待機理由に含まれる場合があります。",.02f,.58f,.96f,.074f,20);
                Note(panel,$"{ItemNames[storeIndex]}　{Signals[storeIndex]} {r.SignalDays}日　　{report.Window}日での回収に必要な利益増 {Math.Ceiling(r.RequiredDailyMargin):N0}円／日",
                    .02f,.665f,.96f,.10f,23,true,Pine);
                var study=r.Reference;
                Note(panel,study==null?"この条件の比較試験はありません":
                    $"模擬比較　{study.Staff}人在籍・予測重視・自動　　365日後の平均純利益差 {study.MeanNetDifference365:N0}円",
                    .02f,.77f,.96f,.089f,23,true);
                ReportRow(panel,.87f,.10f,true,0,study==null?"購入前後の実績には他の設備や勤務の変更も含まれます":
                    ReferenceText(r)+"　　回収日数は回収できた系列のみ");
                return;
            }
            ReportRow(panel,.38f,.09f,true,0,"期間","席稼働率",Uses[storeIndex],"購入費","維持費","設備費総額");
            void Row(float y,string title,PeriodSummary period,EquipmentSpending spending)=>
                ReportRow(panel,y,.09f,false,2,title,Rate(period?.Activity.Occupancy),spending?.Uses.ToString()??"—",
                    Cash(spending?.Purchase),Cash(spending?.Maintenance),Cash(period?.EquipmentCost));
            Row(.475f,"当期",p,r.Current);
            Row(.57f,"前期",report.Previous,r.Previous);
            string detail=storeIndex switch
            {
                0=>$"満員退店 {p.Full}人　待ち切れ {p.Timeout}人",
                1=>$"延長後の完了 {u.ExtendedCompletions}人　閉店打切り {p.Closing}人",
                2=>$"5席同時 {u.FiveBusySteps}ステップ　5席目完了 {u.FifthSeatCompletions}人",
                _=>$"追加回復 {u.ExtraRecovery}　休業 {p.RecoveryDays}日　経過日あたり純利益 {Cash(p.NetPerElapsedDay)}円"
            };
            Note(panel,detail+"　／　選択設備の前期支出差 "+Cash(r.CostChange)+" 円",.015f,.67f,.97f,.075f,22,true,Pine);
            Note(panel,r.PurchaseDay.HasValue?
                $"第{r.PurchaseDay}日購入　累計 {r.LifetimeCost:N0} 円　店舗の日平均純利益　購入前 {Cash(r.BeforeDailyNet)} 円（{r.BeforeDays}日）→ 購入後 {Cash(r.AfterDailyNet)} 円（{r.AfterDays}日）":
                $"未購入　{Signals[storeIndex]} {r.SignalDays}日　{report.Window}日で回収するには1日あたり {Math.Ceiling(r.RequiredDailyMargin):N0} 円の利益増が必要",
                .015f,.75f,.97f,.10f,21,true);
            ReportRow(panel,.866f,.101f,true,0,r.Reference==null?ReferenceText(r):"比較試験（予測重視・自動／365日）　"+ReferenceText(r));
        }
    }
}
