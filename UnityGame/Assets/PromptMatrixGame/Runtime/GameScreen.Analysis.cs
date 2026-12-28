using System;
using System.Linq;
using PromptMatrixGame.Rules;
using UnityEngine;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private bool verifyLegacyBusiness;
        private FloorPage analysisSource;
        private int serviceReport;
        private bool previousPolicies;
        private int analysisWindow, analysisTab, analysisOffset, analysisDay;
        private ArrivalKind? analysisFilter;
        private static readonly string[] KindNames = { "通常", "閑散", "前半集中", "後半集中", "繁忙" };

        private void Forecast(RectTransform panel, ArrivalPlan plan, DailyResult yesterday)
        {
            var recent = business.Plans.Take(business.History.Count).Skip(Math.Max(0,business.History.Count-7)).ToArray();
            int peaks = recent.Count(p => p.Kind != ArrivalKind.Normal && p.Kind != ArrivalKind.Quiet);
            var strip = Area(panel,"Outlook",.04f,.176f,.92f,.124f);
            Fill(strip,Teal);
            Note(strip,plan.Outlook,.02f,0,.96f,1,29,true,Paper);
            Note(panel,$"常連 {plan.RegularBand}　{(plan.PreferenceOverlap ? "希望が重なる可能性" : "希望の重なりなし")}",
                .03f,.306f,.94f,.104f,23,true,Pine);
            string prior = yesterday == null ? "初回営業" :
                $"前日売上 {yesterday.Sales:N0}円　満員 {yesterday.Count(VisitStatus.Full)}　待ち切れ {yesterday.Count(VisitStatus.Timeout)}";
            Note(panel,prior,.03f,.411f,.94f,.098f,21);
            Note(panel,(recent.Length==0 ? "履歴なし" : $"直近{recent.Length}日　集中・繁忙 {peaks}日") + $"　基本費 {DailyLedger.BasicCost}円",
                .03f,.512f,.94f,.098f,21,true);
        }

        private void ForecastResult(RectTransform panel, DailyResult d)
        {
            var plan = business.CurrentPlan;
            var done = d.Visits.Where(v=>v.Status==VisitStatus.Completed && v.PreferredEmployee!=null).ToArray();
            string match = done.Length==0 ? "—" : $"{done.Count(v=>v.Employee==v.PreferredEmployee)}/{done.Length}";
            Note(panel,$"予測 {plan.Outlook}　実績 {d.Visits.Count}人",.025f,.495f,.95f,.10f,23,true,Pine);
            Note(panel,Counts(d).Replace("　満員","\n満員"),.02f,.6f,.96f,.168f,21,true);
            int[] missed = Enumerable.Range(0,d.Visits.Count).Where(i=>d.Visits[i].Employee==null).ToArray();
            string reason = $"待合 {d.Costs.Capacity}人　退店なし";
            if (missed.Length>0)
            {
                int i=missed[0];
                reason = $"時計{plan.Times[i]}来店　" + (d.Visits[i].Status switch
                {
                    VisitStatus.Full => $"待合{d.Costs.Capacity}人で満員",
                    VisitStatus.Timeout => d.Costs.Has(Equipment.Comfort) ? "猶予5回切れ" : "猶予4回切れ",
                    _ => "閉店退店"
                }) + (missed.Length>1 ? $"　ほか{missed.Length-1}人" : "");
            }
            Note(panel,reason + "　希望一致 " + match,.02f,.787f,.96f,.124f,21,true,Pine);
        }

        private void ReportRow(RectTransform panel, float top, float height, bool heading, int index, params string[] values)
        {
            var row=Area(panel,"ReportRow",.022f,top,.956f,height);
            if(heading || index%2==0) Fill(row,heading ? Teal : Faded);
            float width=1f/values.Length;
            for(int i=0;i<values.Length;i++)
                Note(row,values[i],i*width+.002f,0,width-.004f,1,heading ? 21 : 23,true,heading ? Paper : Ink);
        }

        private void PlannedReceipts(DailyResult d)
        {
            var plan=business.Plans[d.Day-1];
            var panel=Sheet("ReceiptsPanel",.027f,.11f,.946f,.708f);
            string service=business.UsesPolicies ? ServiceLabel(d.Policy)+"　" : "";
            Note(panel,$"第{d.Day}日　{service}{KindNames[(int)plan.Kind]}　{d.Seats}席　待合{d.Costs.Capacity}人　売上 {d.Sales:N0} 円",.02f,.006f,.96f,.09f,28,true,Pine);
            ReportRow(panel,.10f,.075f,true,0,"来店時計","お客様","希望担当","実担当","結果","配席・退店理由","料金（円）");
            float step=Math.Min(.10f,.80f/Math.Max(1,d.Visits.Count));
            for(int i=0;i<d.Visits.Count;i++)
            {
                var v=d.Visits[i];
                string reason=v.Employee!=null ? (v.Fallback==PreferenceFallback.None ? ReasonText(v.Reason) : FallbackText(v.Fallback))
                    : v.Status==VisitStatus.Full ? "待合満員" : v.Status==VisitStatus.Timeout ? "待ち切れ" : "閉店";
                string preferred=plan.PreferredEmployees[i];
                ReportRow(panel,.18f+i*step,step-.003f,false,i,plan.Times[i].ToString(),
                    standalone.Guests.First(g=>g.character_id==v.Guest).name+(business.UsesCampaigns?"・"+Sources[(int)v.Source]:""),preferred==null?"—":StaffLabel(preferred),
                    v.Employee==null?"—":StaffLabel(v.Employee),v.Satisfaction.HasValue?(v.RawSatisfaction!=v.Satisfaction?$"{v.RawSatisfaction}→{v.Satisfaction}点":$"{v.Satisfaction}点"):v.Status==VisitStatus.Cancelled?"取消":"退店",
                    reason,v.Paid?.ToString("N0")??"—");
            }
            Footer(0,"Back","戻る",()=>page=receiptSource);
        }

        private void BeginAnalysis()
        {
            trainingByPolicy=trainingFatigue=trainingPrevious=false;
            campaignView=campaignMetric=0; campaignPrevious=false;
            customerView=0; customerPrevious=false;
            serviceReport=0;
            previousPolicies=false;
            analysisSource=page;
            analysisDay=chosenDay;
            investmentDetails=false;
            analysisTab=analysisOffset=0;
            analysisFilter=null;
            analysisWindow=7;
            page=FloorPage.Analysis;
        }

        private void DrawPolicyReport(RectTransform panel,BusinessAnalysis report)
        {
            string[] labels={"収支","接客効率","顧客・退店","営業条件"};
            for(int i=0;i<labels.Length;i++)
            {
                int tab=i;
                Key(panel,"ServiceView"+i,labels[i],.022f+.157f*i,.255f,.147f,.091f,
                    ()=>serviceReport=tab,true,serviceReport==tab);
            }
            bool prior=previousPolicies && report.Previous!=null;
            Key(panel,"ServiceCurrent","当期",.68f,.255f,.14f,.091f,()=>previousPolicies=false,true,!prior);
            Key(panel,"ServicePrevious","前期",.83f,.255f,.147f,.091f,()=>previousPolicies=true,report.Previous!=null,prior);
            var period=prior ? report.Previous : report.Current;
            void Row(int n,params string[] values)=>ReportRow(panel,.37f+.119f*n,.112f,n==0,n,values);
            string Num(double? value,string format="0.0")=>value?.ToString(format)??"—";
            string[] hints={
                "費用には購入費・雇用費も含みます。営業日数が違うときは1日あたりの純収支で比較できます。",
                "手数には交流の切替と閉店後の接客を含みます。満足度は疲労を反映した平均です。",
                "再来店は過去の別の日にも来店した件数。常連化は満足した日が3日に達した人数です。",
                "営業日の型は日数、勤務人数は休日を除いた平均です。手動での接客も当日の方針に含みます。"
            };
            switch(serviceReport)
            {
                case 0: Row(0,"接客方針","日数","完了／来店","売上（円）","費用（円）","純収支（円）","純収支／日"); break;
                case 1: Row(0,"接客方針","完了率","客単価（円）","平均手数","売上／手","採点値","満足度"); break;
                case 2: Row(0,"接客方針","再来店","常連来店","常連化","満員","時間切れ","閉店退店","取消"); break;
                default: Row(0,"接客方針","勤務人数","来店／日","通常","閑散","前半集中","後半集中","繁忙"); break;
            }
            for(int i=0;i<3;i++)
            {
                var row=period.Policies[(ServicePolicy)i];
                string label=ServiceLabel(row.Policy);
                int n=i+1;
                if(row.Days.Count==0)
                {
                    if(serviceReport<2) Row(n,label,"記録なし","—","—","—","—","—");
                    else Row(n,label,"記録なし","—","—","—","—","—","—");
                    continue;
                }
                string Days(ArrivalKind kind)=>row.DaysByKind.TryGetValue(kind,out int count)?count.ToString():"0";
                switch(serviceReport)
                {
                    case 0: Row(n,label,row.Days.Count.ToString(),$"{row.Completed}／{row.Visits}",row.Sales.ToString("N0"),
                        row.Expenses.ToString("N0"),row.Net.ToString("N0"),Num(row.NetPerDay,"N0")); break;
                    case 1: Row(n,label,Num(row.CompletionRate,"0.0%"),Num(row.AveragePayment,"N0"),Num(row.AverageSteps,"0.00"),
                        Num(row.SalesPerStep),Num(row.AverageRawScore),Num(row.AverageScore)); break;
                    case 2: Row(n,label,row.RepeatVisits.ToString(),row.RegularVisits?.ToString()??"—",row.NewRegulars?.ToString()??"—",
                        row.Full.ToString(),row.Timeout.ToString(),row.Closing.ToString(),row.Cancelled.ToString()); break;
                    default: Row(n,label,Num(row.AverageStaff),Num(row.VisitsPerDay),Days(ArrivalKind.Normal),Days(ArrivalKind.Quiet),
                        Days(ArrivalKind.Early),Days(ArrivalKind.Late),Days(ArrivalKind.Busy)); break;
                }
            }
            Note(panel,hints[serviceReport],.025f,.852f,.95f,.13f,21,true,Pine);
            Note(multiRoot,prior?"前期を表示中":report.Previous==null?"前期の比較には"+(2*report.Window)+"営業日が必要です":"当期を表示中",
                .28f,.902f,.69f,.08f,24,true,Paper);
        }

        private string personalityStaff;
        private bool personalityPrevious, showAssignments;

        private int PersonalityReport(RectTransform panel,BusinessAnalysis report)
        {
            bool previous=personalityPrevious && report.Previous!=null;
            var data=(previous?report.Previous:report.Current).Personalities;
            string Rate(double? value)=>value?.ToString("0.0%")??"―";
            void Row(int i,params string[] cells)=>ReportRow(panel,.35f+i*.102f,.097f,i==0,i,cells);
            Key(panel,"PersonPeriod",previous?"前期 ▸":"当期 ▸",.022f,.249f,.135f,.09f,
                ()=>{personalityPrevious=!previous;analysisOffset=0;},report.Previous!=null,previous);
            if(personalityStaff!=null && data.Employees.TryGetValue(personalityStaff,out var r))
            {
                var name=StaffLabel(personalityStaff);
                Note(panel,$"{name}　{PersonalityName(r.Personality)}・{StyleName(r.Style)}　{SkillName(r.Skill)}　勤務 {r.WorkDays}日",
                    .16f,.245f,.645f,.098f,21,true,Pine);
                Key(panel,"PersonList","一覧へ",.81f,.249f,.165f,.09f,()=>personalityStaff=null);
                Row(0,"相性","完了","満足度","通常","好意的","積極的","戸惑い","拒否","落ち込み");
                for(int i=0;i<=4;i++)
                {
                    var dist=i==0?r.Total:r.ByStars[i-1];
                    Row(i+1,new[]{i==0?"全体":"★"+(i-1),dist.Completed.ToString(),dist.AverageSatisfaction?.ToString("0.0")??"―"}
                        .Concat(NormalPlayRulesV2.Reactions.Select(id=>Rate(dist.Rate(id)))).ToArray());
                }
                Note(multiRoot,$"反応は行動 {r.Total.Actions} 回の割合　　指名シェア {Rate(r.RequestShare)}　担当シェア {Rate(r.CompletionShare)}",
                    .26f,.9f,.72f,.085f,21,true,Paper);
                return 0;
            }
            bool narrow=Screen.width<1400;
            string shares=$"最多指名 {Rate(data.TopRequestShare)}　最多担当 {Rate(data.TopCompletionShare)}";
            Note(panel,shares+(narrow?"":"　／　担当を選ぶと相性別の反応を表示"),
                .16f,.245f,narrow?.56f:.815f,.098f,20,true,Pine);
            if(narrow)
            {
                Key(panel,"PersonColumns",showAssignments?"指名 ▸ 能力へ":"能力 ▸ 指名へ",.73f,.249f,.245f,.09f,
                    ()=>showAssignments=!showAssignments);
                if(showAssignments) Row(0,"担当","完了","指名獲得","本人対応","代理担当");
                else Row(0,"担当","完了","対象","条件成立","補正適用");
            }
            else Row(0,"担当","完了","対象","条件成立","補正適用","指名獲得","本人対応","代理担当");
            int n=0;
            foreach(var pair in data.Employees.Skip(analysisOffset).Take(5))
            {
                var v=pair.Value;
                n++;
                if(narrow && showAssignments) Row(n,"",$"{v.Completed}",$"{v.Requests}",$"{v.Met}",$"{v.Backup}");
                else if(narrow) Row(n,"",$"{v.Completed}",$"{v.Eligible}",$"{v.Activated}",$"{v.Applied}");
                else Row(n,"",$"{v.Completed}",$"{v.Eligible}",$"{v.Activated}",$"{v.Applied}",$"{v.Requests}",$"{v.Met}",$"{v.Backup}");
                Key(panel,"Person"+pair.Key,StaffLabel(pair.Key),.023f,.35f+n*.102f,narrow?.188f:.117f,.097f,()=>personalityStaff=pair.Key);
            }
            if(n==0) Note(panel,"確定した営業がありません",.1f,.55f,.8f,.12f,24,true);
            if(data.Employees.Count<=5)
                Note(multiRoot,"補正適用は能力で重みの移動量が変わった件数です",.26f,.9f,.72f,.085f,21,true,Paper);
            return data.Employees.Count;
        }

        private void DrawAnalysis()
        {
            var report=new BusinessAnalysis(business,analysisWindow,analysisFilter);
            var p=report.Current;
            var prev=report.Previous;
            var panel=Sheet("Period",.026f,.108f,.948f,.71f);
            for(int i=0;i<2;i++)
            {
                int n=i==0?7:30;
                Key(panel,"Window"+n,$"直近{n}日",.022f+i*.132f,.024f,.123f,.094f,
                    ()=>{analysisWindow=n;personalityPrevious=campaignPrevious=false;analysisOffset=0;customerPrevious=previousPolicies=trainingPrevious=false;},true,analysisWindow==n);
            }
            if(analysisTab==11 && business.UsesGoals)
                Note(panel,"全営業日",.29f,.024f,.169f,.094f,23,true,Pine);
            else Key(panel,"Filter",analysisFilter.HasValue?KindNames[(int)analysisFilter.Value]+" ▸":"全日 ▸",.29f,.024f,.169f,.094f,
                ()=>{analysisOffset=0;analysisFilter=!analysisFilter.HasValue?ArrivalKind.Normal:
                    analysisFilter==ArrivalKind.Busy?(ArrivalKind?)null:(ArrivalKind)((int)analysisFilter.Value+1);});
            string previous=prev==null ? "前期間 —" : $"前期 {prev.FirstDay}～{prev.LastDay}日中{prev.Days.Count}日";
            if(analysisTab==11 && business.UsesGoals)
                Note(panel,$"第{p.FirstDay}～{p.LastDay}日　／　終了日で集計",.465f,.022f,.522f,.097f,23,true,Pine);
            else Note(panel,$"第{p.FirstDay}～{p.LastDay}日中{p.Days.Count}日　{previous}",.465f,.022f,.522f,.097f,23,true,Pine);
            string[] tabs=business.UsesPolicies ? new[]{"店舗","担当","客","日別伝票","人件費","勤務","設備投資","接客方針"} :
                business.UsesEquipment ? new[]{"店舗","担当","客","日別伝票","人件費","勤務","設備投資"} :
                business.UsesStaffing ? new[]{"店舗","担当","客","日別伝票","人件費","勤務"} : new[]{"店舗","担当","客","日別伝票"};
            if(business.UsesTraining) tabs=tabs.Append("育成").ToArray();
            if(business.UsesCustomers) tabs=tabs.Append("相性").ToArray();
            if(business.UsesCampaigns) tabs=tabs.Append("集客").ToArray();
            if(business.UsesGoals) tabs=tabs.Append("目標").ToArray();
            if(business.UsesPersonality) tabs=tabs.Append("個性").ToArray();
            for(int i=0;i<tabs.Length;i++)
            {
                int t=i;
                Key(panel,"Tab"+i,tabs[i],.022f+.964f/tabs.Length*i,.14f,.964f/tabs.Length-.009f,.094f,()=>{analysisTab=t;personalityStaff=null;personalityPrevious=showAssignments=false;analysisOffset=0;},true,analysisTab==t);
            }
            string Rate(double? value)=>value?.ToString("0.0%")??"—";
            string Amount(double? value)=>value?.ToString("N0")??"—";
            void Row(int i,params string[] cells)=>ReportRow(panel,.26f+i*.115f,.109f,i==0,i,cells);
            int count=0;
            if(analysisTab==12 && business.UsesPersonality) count=PersonalityReport(panel,report);
            else if(analysisTab==11 && business.UsesGoals) GoalReport(panel,report);
            else if(analysisTab==10 && business.UsesCampaigns) DrawCampaignReport(panel,report);
            else if(analysisTab==9 && business.UsesCustomers) count=DrawCustomerReport(panel,report);
            else if(analysisTab==8 && business.UsesTraining) count=DrawTrainingReport(panel,report);
            else if(analysisTab==7 && business.UsesPolicies) DrawPolicyReport(panel,report);
            else if(analysisTab==6 && business.UsesEquipment) DrawInvestment(panel,report);
            else if(analysisTab==4)
            {
                Row(0,"期間","在籍費","勤務手当","雇用費","合計","人件費率");
                void StaffCost(int i,string title,PeriodSummary s)=>Row(i,title,$"{s.Retainers:N0}",$"{s.Wages:N0}",$"{s.Hiring:N0}",$"{s.Personnel:N0}",Rate(s.PersonnelRate));
                StaffCost(1,"当期",p);
                if(prev!=null) StaffCost(2,"前期",prev);
                else Row(2,"前期","—","—","—","—","—");
                Row(3,"人件費差 "+(report.PersonnelChange?.ToString("+#,0;-#,0;0")??"—")+" 円",
                    "人件費率差 "+((report.PersonnelRateChange*100)?.ToString("+0.0;-0.0;0.0")??"—")+" pt");
                Row(4,"待機した来店数（理由の重複あり）",$"空席待ち {p.WaitedForSeat}　担当待ち {p.WaitedForStaff}　交流不可 {p.WaitedForInteraction}");
                Row(5,$"希望担当の勤務外による代替 {p.OffShiftRequests} 件",$"全員の休業回復 {p.RecoveryDays} 回");
            }
            else if(analysisTab==0)
            {
                Row(0,"期間","来店","完了","売上（円）","費用（円）","純収支（円）");
                void Money(int i,string label,PeriodSummary s)=>Row(i,label,s.Visits.Count.ToString(),s.Completed.ToString(),
                    s.Sales.ToString("N0"),s.Expenses.ToString("N0"),s.Net.ToString("N0"));
                Money(1,"当期",p);
                if(prev!=null) Money(2,"前期",prev);
                else Row(2,"前期","—","—","—","—","—");
                Row(3,$"純収支差 {report.NetChange?.ToString("+#,0;-#,0;0")??"—"}","客単価 "+Amount(p.AveragePayment),
                    $"希望一致 {p.Met}/{p.Requests}　{Rate(p.MatchRate)}");
                Row(4,$"満員 {p.Full}",$"待ち切れ {p.Timeout}",$"閉店退店 {p.Closing}",$"取消 {p.Cancelled}","退店率 "+Rate(p.DepartureRate));
                Row(5,$"基本費 {p.BasicCosts:N0}円",$"購入 {p.Purchases:N0}円",$"維持 {p.Maintenance:N0}円",business.UsesCampaigns?$"集客 {p.Campaigns.Total.Added.Cost:N0}円　未配席指名 {p.UnseatedRequests}件":$"未配席の希望 {p.UnseatedRequests}件");
            }
            else
            {
                if(analysisTab==5)
                {
                    Row(0,"担当","勤務","休日","手当（円）","延長","勤務外代替","希望一致");
                    count=p.Employees.Count;
                    int i=1;
                    foreach(var entry in p.Employees.OrderBy(x=>x.Key,StringComparer.Ordinal).Skip(analysisOffset).Take(5))
                    {
                        var e=entry.Value;
                        Row(i++,StaffLabel(entry.Key),e.WorkDays+"日",e.DaysOff+"日",$"{e.Wages:N0}",e.ExtensionSteps+"回",e.OffShiftRequests+"件",$"{e.Met}/{e.Requests}");
                    }
                }
                else if(analysisTab==1)
                {
                    Row(0,"担当","完了","売上（円）","平均評価","希望一致","一致率","未配席希望");
                    count=p.Employees.Count;
                    int i=1;
                    foreach(var pair in p.Employees.OrderBy(x=>x.Key,StringComparer.Ordinal).Skip(analysisOffset).Take(5))
                    {
                        var e=pair.Value;
                        Row(i++,StaffLabel(pair.Key),e.Completed.ToString(),e.Sales.ToString("N0"),e.AverageScore?.ToString("0.0")??"—",
                            $"{e.Met}/{e.Requests}",Rate(e.MatchRate),e.UnseatedRequests.ToString());
                    }
                }
                else if(analysisTab==2)
                {
                    Row(0,"お客様","延べ来店","最終来店","支払額（円）","満足日数");
                    count=p.Guests.Count;
                    int i=1;
                    foreach(var pair in p.Guests.OrderBy(x=>x.Key,StringComparer.Ordinal).Skip(analysisOffset).Take(5))
                    {
                        var g=pair.Value;
                        Row(i++,standalone.Guests.First(x=>x.character_id==pair.Key).name,g.Visits.Count.ToString(),
                            $"第{g.LastDay}日",g.Paid.ToString("N0"),g.SatisfiedDays+"日");
                    }
                }
                else
                {
                    Row(0,"営業日","型","来店","完了","売上（円）","純収支（円）");
                    count=p.Days.Count;
                    int i=1;
                    foreach(var d in p.Days.Reverse().Skip(analysisOffset).Take(5))
                    {
                        Row(i,"",KindNames[(int)business.Plans[d.Day-1].Kind],d.Visits.Count.ToString(),
                            d.Count(VisitStatus.Completed).ToString(),d.Sales.ToString("N0"),d.Net.ToString("N0"));
                        Key(panel,"Detail"+d.Day,$"第{d.Day}日",.025f,.26f+i*.115f,.153f,.109f,
                            ()=>{chosenDay=d.Day-1;receiptSource=page;page=FloorPage.Receipts;});
                        i++;
                    }
                }
                if(count==0) Note(panel,"該当する記録はありません",.1f,.5f,.8f,.18f,28,true,Pine);
            }
            Footer(0,"Back","戻る",()=>{chosenDay=analysisDay;page=analysisSource;});
            if(count>5)
            {
                Footer(1,"PrevRows","前の5件",()=>analysisOffset-=5,analysisOffset>0);
                Footer(2,"NextRows","次の5件",()=>analysisOffset+=5,analysisOffset+5<count);
                Note(multiRoot,$"{analysisOffset+1}～{Math.Min(count,analysisOffset+5)} / {count}件",.76f,.907f,.2f,.07f,24,true,Paper);
            }
        }
    }
}
