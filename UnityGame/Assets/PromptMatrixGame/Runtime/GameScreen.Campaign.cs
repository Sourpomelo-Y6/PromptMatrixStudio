using System;
using System.Linq;
using PromptMatrixGame.Rules;
using UnityEngine;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private static readonly string[] AdNames={"広告なし","チラシ","SNS広告","常連向け案内","大規模広告"};
        private static readonly string[] Festivals={"春の新生活フェア","夏のフェスティバル","秋の常連感謝祭","冬のフェア"};
        private static readonly string[] Sources={"自然","広告","催事"};
        private CampaignAd selectedAd;
        private bool joinEvent, spreadFlyer, campaignPrevious;
        private int campaignView, campaignMetric;

        private void CampaignLink(RectTransform panel)
        {
            var current=business.CurrentCampaign;
            var cal=new CampaignCalendar(day);
            string tag=current?.Total>0 ? $"{current.Total:N0}円" :
                cal.Active ? "開催中" : cal.Announced ? $"あと{28-cal.SeasonDay}日" : "設定";
            Note(panel,"来店予測",.025f,.012f,.39f,.10f,27,true,Pine);
            Key(panel,"Campaign","集客　"+tag,.43f,.012f,.54f,.10f,()=>{
                selectedAd=current?.Ad??CampaignAd.None;
                joinEvent=current?.EventRequested??false;
                spreadFlyer=current?.Spread??false;
                page=FloorPage.Campaign;
            },true,true);
        }

        private void DrawCampaign()
        {
            var cal=new CampaignCalendar(day);
            var plan=business.PreviewCampaign(seats,pendingShifts,purchases,selectedAd,joinEvent,spreadFlyer);
            var quote=business.Quote(pendingShifts,purchases);
            long ordinary=quote.Total-quote.Campaign.Total;
            long after=business.Balance-ordinary-plan.Total;
            var issue=plan.Check(business.Balance,ordinary);
            var left=Sheet("Offers",.025f,.11f,.431f,.695f);
            var right=Sheet("Preview",.47f,.11f,.505f,.695f);
            Note(left,"今日の広告　／　1種類を選択",.03f,.017f,.94f,.08f,27,true,Pine);
            string[] labels={"広告なし　　0円","チラシ　一般 1～2件　300円","SNS広告　新規 2～3件　300円",
                "常連向け案内　1～2件　250円","大規模広告　一般 3～5件　600円"};
            for(int i=0;i<labels.Length;i++)
            {
                var ad=(CampaignAd)i;
                Key(left,"Ad"+i,labels[i],.042f,.108f+i*.104f,.916f,.094f,()=>{
                    selectedAd=ad;
                    if(ad!=CampaignAd.Flyer) spreadFlyer=false;
                },true,selectedAd==ad);
            }
            Key(left,"Spread",spreadFlyer?"チラシ　時間帯を分散":"チラシ　通常の来店時刻",.042f,.637f,.916f,.088f,
                ()=>spreadFlyer=!spreadFlyer,selectedAd==CampaignAd.Flyer,spreadFlyer);
            var festival=Area(left,"Festival",.042f,.747f,.916f,.22f);
            Fill(festival,cal.Active?Honey:Faded);
            string season=Festivals[(int)cal.Season];
            string status=cal.Active?$"開催中　残り{31-cal.SeasonDay}日":cal.Announced?$"開催まであと{28-cal.SeasonDay}日":"今季の28～30日目";
            Note(festival,season+"　"+status,.02f,.025f,.96f,.4f,22,true,Pine);
            if(cal.Active)
                Key(festival,"Event",joinEvent?"参加を取り消す":$"参加する　最大{cal.EventSlots}件　300円",
                    .04f,.46f,.92f,.46f,()=>joinEvent=!joinEvent,true,joinEvent);
            else Note(festival,"開催日のみ参加可　／　1日300円",.02f,.47f,.96f,.42f,21,true);

            Note(right,"来店予測と勤務",.03f,.015f,.94f,.085f,28,true,Pine);
            void Row(int i,params string[] cells)=>ReportRow(right,.112f+i*.087f,.084f,i==0,i,cells);
            string Band(ArrivalPlan a)=>a.Outlook.Split('・')[0];
            string Overlap(ArrivalPlan a)=>a.PreferenceOverlap?"重なりあり":"なし";
            int Early(ArrivalPlan a)=>a.Times.Count(t=>t<EmployeeShift.Changeover);
            var n=plan.Natural;
            var f=plan.Forecast;
            Row(0,"項目","自然来店","設定後");
            Row(1,"来店",Band(n),Band(f));
            Row(2,"常連",n.RegularBand,f.RegularBand);
            Row(3,"指名の集中",Overlap(n),Overlap(f));
            Row(4,"前半／後半",$"{Early(n)}／{n.Times.Count-Early(n)}件",$"{Early(f)}／{f.Times.Count-Early(f)}件");
            var shifts=pendingShifts.Shifts;
            int Staff(int t)=>shifts.Values.Count(s=>s.StatusAt(t)==ShiftStatus.Available);
            int away=plan.Arrivals.Count(v=>v.Preferred!=null &&
                (!shifts.TryGetValue(v.Preferred,out var s) || s.StatusAt(v.Time)!=ShiftStatus.Available));
            Note(right,$"勤務　前半 {Staff(0)}人　後半 {Staff(8)}人　　指名先が勤務外 {away}件",
                .02f,.55f,.96f,.075f,22,true,Pine);
            string extra=plan.EventFallback?"一般客に変更":joinEvent?new[]{"新規","一般","常連","分散"}[(int)cal.Season]:"";
            Note(right,$"広告 ＋{plan.AdCount}件　催事 ＋{plan.EventCount}件 {extra}　上限で削減 {plan.Trimmed}件",
                .015f,.63f,.97f,.07f,22,true);
            var cost=Area(right,"Cost",.028f,.719f,.944f,.247f);
            Fill(cost,Pine);
            Note(cost,$"集客費　{plan.Total:N0} 円　／　開店費用計　{ordinary+plan.Total:N0} 円",.015f,.045f,.97f,.42f,23,true,Paper);
            Note(cost,$"費用控除後　{after:N0} 円",.02f,.48f,.96f,.45f,30,true,Honey);
            int capacity=quote.Has(Equipment.FifthSeat)?5:seats;
            bool pressure=Early(f)>2*Math.Min(capacity,Staff(0)) || f.Times.Count-Early(f)>2*Math.Min(capacity,Staff(8));
            string hint=issue switch {
                CampaignIssue.NoNewGuests=>"未訪問のお客様がいないため、SNS広告は利用できません。",
                CampaignIssue.NoRegulars=>"まだ常連のお客様がいません。別の広告を選んでください。",
                CampaignIssue.EventFull=>"広告で追加上限5件に達しました。催事の参加を取り消してください。",
                CampaignIssue.InsufficientFunds=>$"有料の集客には費用控除後に1,500円必要です。あと{CampaignCharge.Reserve-after:N0}円不足しています。",
                CampaignIssue.OutsideEvent=>"本日は開催期間外です。",
                _=>selectedAd==CampaignAd.Large || pressure?"混雑による退店に注意。前半・後半の勤務と待合を確認してください。":
                    capacity==3 && n.Kind==ArrivalKind.Quiet && shifts.Values.Any(s=>s.Kind==ShiftKind.Off && s.Fatigue<100)?
                    "閑散日は終日勤務を1人増やし、チラシの時間帯分散を検討できます。":
                    capacity>=4 && Math.Max(2*Math.Min(capacity,Staff(0))-Early(n),2*Math.Min(capacity,Staff(8))-n.Times.Count+Early(n))>=2?
                    "勤務に余裕のある時間帯があります。チラシの時間帯分散を検討できます。":
                    "広告と催事は合計5件まで。広告を優先し、催事は1件以上で参加費がかかります。"
            };
            if(multiMessage==null && business.Notice==null)
            {
                var strip=Area(multiRoot,"CampaignHint",.025f,.821f,.95f,.056f);
                Fill(strip,Pine);
                Note(strip,hint,.01f,0,.98f,1,23,true,Paper);
            }
            Footer(0,"Back","変更せず戻る",()=>page=FloorPage.Prepare);
            Footer(3,"SaveCampaign","この内容で保存",()=>{
                business.SaveCampaign(business.Generation,seats,pendingShifts,purchases,selectedAd,joinEvent,spreadFlyer);
                allowDebt=false;
                customShifts=true;
                page=FloorPage.Prepare;
                multiMessage="集客設定を保存しました。勤務は維持しています。新しい予報で自動編成するには方針を選んでください。";
            },issue==CampaignIssue.None,true);
        }

        private void DailyCampaign()
        {
            var s=new BusinessAnalysis(business,7).Current.Campaigns.Daily[day];
            var q=business.History.Last().Costs.Campaign;
            var panel=Sheet("DailyCampaign",.03f,.115f,.94f,.69f);
            Note(panel,$"第{day}日　{AdNames[(int)q.Ad]}{(q.Spread?"（分散）":"")}　"+
                (s.EventDays>0?Festivals[(int)new CampaignCalendar(day).Season]:"催事なし"),.025f,.014f,.95f,.11f,31,true,Pine);
            void Row(int i,params string[] cells)=>ReportRow(panel,.145f+i*.108f,.105f,i==0,i,cells);
            Row(0,"経路","来店","完了","満員","待ち切れ","閉店","取消","売上（円）","費用（円）");
            void Show(int i,string title,CampaignTraffic t)=>Row(i,title,$"{t.Visits}",$"{t.Completed}",$"{t.Full}",$"{t.Timeout}",$"{t.Closing}",$"{t.Cancelled}",t.Sales.ToString("N0"),t.Cost.ToString("N0"));
            Show(1,"自然",s.Natural); Show(2,"広告",s.Advertising); Show(3,"催事",s.Events); Show(4,"追加計",s.Added);
            ReportRow(panel,.715f,.117f,true,0,$"追加客売上 − 集客費　{s.Added.SalesLessCost:N0} 円",$"店舗純収支　{s.Net:N0} 円");
            Note(panel,$"左は参考値です。増員費や自然客への影響は含みません。　上限による削減 {s.Trimmed}件",.02f,.854f,.96f,.105f,23,true);
            Footer(0,"Back","閉店収支へ",()=>page=FloorPage.Summary);
            Footer(3,"CampaignAnalysis","集客を分析",()=>{ BeginAnalysis();analysisTab=10; },true,true);
        }

        private void DrawCampaignReport(RectTransform panel,BusinessAnalysis report)
        {
            bool prior=campaignPrevious && report.Previous!=null;
            var c=(prior?report.Previous:report.Current).Campaigns;
            string[] views={"経路","広告別","催事別","併用別"};
            for(int i=0;i<views.Length;i++)
            {
                int k=i;
                Key(panel,"CampaignView"+i,views[i],.022f+i*.14f,.25f,.132f,.081f,()=>campaignView=k,true,k==campaignView);
            }
            Key(panel,"CampaignMetric",new[]{"収支 ▸","退店 ▸","客層 ▸","効率 ▸"}[campaignMetric],.584f,.25f,.18f,.081f,
                ()=>campaignMetric=(campaignMetric+1)%4);
            Key(panel,"CampaignPrevious",prior?"前期 ▸":"当期 ▸",.776f,.25f,.20f,.081f,
                ()=>campaignPrevious=!prior,report.Previous!=null,prior);
            void Row(int i,params string[] cells)=>ReportRow(panel,.344f+i*.086f,.083f,i==0,i,cells);
            string Rate(double? n)=>n?.ToString("0.0%")??"—";
            string Money(double? n)=>n?.ToString("N0")??"—";
            if(campaignMetric==0) Row(0,"区分","日数","来店","売上","集客費","売上−集客費","店純収支/日");
            else if(campaignMetric==1) Row(0,"区分","来店","完了","満員","待ち切れ","閉店","取消","退店率");
            else if(campaignMetric==2) Row(0,"区分","初訪問日","再訪","常連","新規人数","常連化","指名一致","未配席指名");
            else Row(0,"区分","来店単価","完了単価","売上/費用","完了率","指名一致率");
            void Show(int i,string name,CampaignSummary s,CampaignTraffic t)
            {
                int days=campaignView!=0 || i==1?s.Days:i==2?s.AdDays:i==3?s.EventDays:s.AdDays+s.EventDays-s.CombinedDays;
                if(campaignMetric==0) Row(i,name,$"{days}",$"{t.Visits}",$"{t.Sales:N0}",$"{t.Cost:N0}",$"{t.SalesLessCost:N0}",campaignView==0?"—":Money(s.NetPerDay));
                else if(campaignMetric==1) Row(i,name,$"{t.Visits}",$"{t.Completed}",$"{t.Full}",$"{t.Timeout}",$"{t.Closing}",$"{t.Cancelled}",Rate(t.DepartureRate));
                else if(campaignMetric==2) Row(i,name,$"{t.FirstDayVisits}",$"{t.ReturningVisits}",$"{t.RegularVisits}",$"{t.NewGuests}",$"{t.NewRegulars}",$"{t.Met}/{t.Requests}",$"{t.UnseatedRequests}");
                else Row(i,name,Money(t.CostPerVisit),Money(t.CostPerCompletion),t.SalesPerCost?.ToString("0.00倍")??"—",Rate(t.CompletionRate),Rate(t.MatchRate));
            }
            var a=c.Total;
            if(campaignView==0)
            {
                Show(1,"自然",a,a.Natural); Show(2,"広告",a,a.Advertising);
                Show(3,"催事",a,a.Events); Show(4,"追加計",a,a.Added);
                Row(5,$"対象 {a.Days}日　店舗純収支 {a.Net:N0} 円",$"店舗純収支 / 日　{Money(a.NetPerDay)} 円");
            }
            else if(campaignView==1)
                foreach(var pair in c.ByAd) Show(1+(int)pair.Key,AdNames[(int)pair.Key],pair.Value,pair.Value.Advertising);
            else if(campaignView==2)
                foreach(var pair in c.ByEvent) Show(1+(int)pair.Key,new[]{"春","夏","秋","冬"}[(int)pair.Key],pair.Value,pair.Value.Events);
            else foreach(var pair in c.ByUsage)
                Show(1+(int)pair.Key,new[]{"なし","広告のみ","催事のみ","併用"}[(int)pair.Key],pair.Value,pair.Value.Added);
            string scope=new[]{"経路別","広告客のみ","催事客のみ","追加客のみ"}[campaignView];
            Note(panel,$"{scope}　金額は円。売上−集客費は参考値。店純収支は自然客・人件費等を含む。　分散 {a.SpreadDays}日　一般振替 {a.FallbackDays}日　削減 {a.Trimmed}件",
                .02f,.86f,.96f,.064f,20,true,Pine);
            Note(panel,report.Previous==null?"前期比較には"+(report.Window*2)+"営業日が必要です":
                $"当期 − 前期（全施策）　追加来店 {report.AddedVisitChange}件　追加売上 {report.AddedSalesChange:N0}円　集客費 {report.CampaignCostChange:N0}円　店純収支 {report.NetChange:N0}円",
                .02f,.925f,.96f,.065f,21,true);
        }
    }
}
