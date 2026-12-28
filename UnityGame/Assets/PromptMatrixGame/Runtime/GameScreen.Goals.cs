using System;
using System.Linq;
using PromptMatrixGame.Rules;
using UnityEngine;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private static readonly string[] GoalNames = { "接客件数", "快適営業", "純利益", "連続黒字", "チーム接客", "スタッフ育成", "常連のお店", "接客品質", "指名に応える" };
        private static readonly string[] GoalStates = { "挑戦中", "達成", "未達", "件数不足", "放棄" };
        private static readonly string[] AwardNames = { "初営業", "長く愛される店", "千客万来", "顔なじみの街", "初めての常連", "人気スタッフ",
            "育成上手", "宣伝上手", "四季の店", "堅実経営", "小さな名店", "大繁盛" };
        private FloorPage goalSource;
        private int goalTab, goalLength, goalOffset, goalWindow;
        private bool goalDrop, goalBest;
        private GoalReview goalDetail;
        private GoalAnalysis goalReport;
        private int ProposedSeats => ((business.Owned | purchases) & Equipment.FifthSeat) != 0 ? 5 : seats;
        private string GoalTitle() => business.Goals.Title is Badge b ? AwardNames[(int)b] : "未設定";
        private bool GoalMorning => business.Phase == BusinessPhase.Preparing;
        private static string GoalName(GoalAttempt a) => GoalNames[(int)a.Kind];
        private static string GoalStateText(GoalAttempt a) => GoalStates[(int)a.Status];
        private static string GoalUnit(GoalKind k) => k switch
        {
            GoalKind.Volume => "件", GoalKind.Profit => "円", GoalKind.Quality => "点",
            GoalKind.Black or GoalKind.Team => "日", GoalKind.Growth => "人", _ => "%"
        };

        private static string GoalCondition(GoalKind k, int n, int size)
        {
            var t = new GoalTargets(n,size);
            return k switch
            {
                GoalKind.Volume => $"接客完了 {t.Volume}件",
                GoalKind.Comfort => $"完了率 {t.Comfort}%（来店{4*n}件以上）",
                GoalKind.Profit => $"純利益 {t.Profit:N0}円",
                GoalKind.Black => $"{n}日すべて純利益がプラス",
                GoalKind.Team => $"2人以上が接客完了した日を{(n==7?5:22)}日",
                GoalKind.Growth => $"能力が伸びたスタッフ {(n==7?2:3)}人",
                GoalKind.Regular => $"常連比率 70%（完了{3*n}件以上）",
                GoalKind.Quality => $"満足度 80点（完了{3*n}件以上）",
                _ => $"本人対応率 40%（指名{n}件以上）"
            };
        }

        private static string ActualGoal(GoalAttempt a)
        {
            if(a.Progress.Days==0) return "営業前";
            var rule=a.Progress.Requirement(a.Kind,a.Duration);
            string value=rule.Actual?.ToString("#,0.##")??"—";
            string extra=rule.MissingSamples>0?$"　母数あと{rule.MissingSamples}件":"";
            return $"{value} / {rule.Target:N0}{GoalUnit(a.Kind)}{extra}";
        }

        private void GoalMorningLink(RectTransform strip,string hint)
        {
            string Slot(int n)
            {
                var a=business.Goals.Active(n);
                return a==null ? $"{n}日目標を選ぶ" : $"{GoalName(a)}　残り{a.Remaining}日";
            }
            bool active=business.Goals.Active(7)!=null || business.Goals.Active(30)!=null;
            string text=active ? Slot(7)+"　／　"+Slot(30) : hint;
            Note(strip,text,.01f,0,.735f,1,21,true,Paper);
            Key(strip,"GoalTitle","称号　"+GoalTitle(),.756f,0,.235f,1,()=>OpenGoals(2));
        }

        private void GoalSettlementLink(RectTransform strip,DailyResult result,string average,string score)
        {
            var g=business.Goals;
            string news=g.LastAwards.Count>0 ? $"実績 ＋{g.LastAwards.Count}" : "目標の進捗";
            int wins=g.LastResults.Count(a=>a.Status==GoalStatus.Achieved);
            if(wins>0) news=$"目標達成 {wins}件"+(g.LastAwards.Count>0?$"　実績 ＋{g.LastAwards.Count}":"");
            Note(strip,$"{ServiceLabel(result.Policy)}　完了 {result.Count(VisitStatus.Completed)}/{result.Visits.Count}　客単価 {average}　満足度 {score}",
                .005f,0,.52f,1,21,true,Paper);
            Key(strip,"GoalResult",news,.535f,.03f,.225f,.94f,()=>OpenGoals(0));
        }

        private void GoalOpeningPreview(int size)
        {
            var changes=new[]{7,30}.Select(n=>business.Goals.Active(n)).Where(a=>a!=null &&
                a.Kind<=GoalKind.Profit && a.Progress.MaxSeats<size)
                .Select(a=>$"{a.Duration}日　{GoalCondition(a.Kind,a.Duration,size)}").ToArray();
            if(changes.Length>0)
                Note(multiRoot,$"開店後の条件（{size}席）　"+string.Join("　／　",changes),.259f,.9f,.482f,.085f,22,true,Paper);
        }

        private void OpenGoals(int tab)
        {
            goalSource=page;
            goalWindow=page==FloorPage.Analysis?analysisWindow:0;
            goalReport=new BusinessAnalysis(business,30).Goals;
            GoalTab(tab);
            page=FloorPage.Goals;
        }

        private void GoalTab(int tab)
        {
            goalTab=tab;
            goalLength=goalOffset=0;
            goalDrop=goalBest=false;
            goalDetail=null;
        }

        private void DrawGoals()
        {
            string[] tabs={"経営目標","店舗評判",$"実績　{business.Goals.Unlocked.Count}/12","達成履歴"};
            for(int i=0;i<tabs.Length;i++)
            {
                int t=i;
                Key(multiRoot,"GoalTab"+i,tabs[i],.025f+i*.24f,.105f,.23f,.079f,()=>GoalTab(t),true,goalTab==i);
            }
            Footer(0,"Back",goalLength!=0 || goalDetail!=null?"一覧に戻る":"戻る",()=>{
                if(goalLength!=0) { goalLength=0; goalDrop=false; }
                else if(goalDetail!=null) goalDetail=null;
                else { page=goalSource; goalReport=null; }
            });
            if(goalTab==0)
            {
                if(goalLength!=0) GoalMenu();
                else
                {
                    GoalCard(7,.025f);
                    GoalCard(30,.505f);
                    var unlocked=business.Goals.LastAwards;
                    string message=GoalMorning?"目標は任意です。放棄しても罰金はありません。":
                        unlocked.Count==0?"精算を確定しました。翌朝から新しい目標を選べます。":
                        "本日の実績　"+string.Join("　／　",unlocked.Select(b=>AwardNames[(int)b]));
                    Note(Sheet("GoalHint",.025f,.742f,.95f,.073f),message,.01f,0,.98f,1,23,true,Pine);
                    Footer(3,"SeeAwards","実績と称号",()=>GoalTab(2));
                }
            }
            else if(goalTab==1) ReputationPage();
            else if(goalTab==2) AwardPage();
            else GoalHistoryPage();
        }

        private void GoalCard(int n,float x)
        {
            var g=business.Goals;
            var a=GoalMorning?g.Active(n):g.LastResults.FirstOrDefault(v=>v.Duration==n);
            var p=Sheet("Goal"+n,x,.204f,.47f,.517f);
            var band=Area(p,"Term",.017f,.025f,.966f,.174f);
            Fill(band,n==7?Teal:Honey);
            Note(band,(n==7?"短期　7日":"中期　30日")+"　　　"+(a==null?"未設定":GoalStateText(a)),0,0,1,1,28,true,n==7?Paper:Pine);
            if(a==null)
            {
                Note(p,n==7?"今週の挑戦":"じっくり取り組む目標",.03f,.27f,.94f,.18f,32,true,Pine);
                Note(p,GoalMorning?$"本日から第{day+n-1}日まで　／　{ProposedSeats}席を予定":"翌朝の準備で選択できます",.03f,.48f,.94f,.115f,23);
                if(GoalMorning) Key(p,"Pick"+n,"目標を選ぶ",.14f,.7f,.72f,.19f,()=>goalLength=n,true,true);
                return;
            }
            int size=GoalMorning?Math.Max(a.Progress.MaxSeats,ProposedSeats):a.Progress.MaxSeats;
            Note(p,GoalName(a),.04f,.217f,.92f,.123f,30,true,Pine);
            Note(p,GoalCondition(a.Kind,n,size),.02f,.348f,.96f,.103f,23,true);
            Note(p,ActualGoal(a),.03f,.459f,.94f,.106f,24,true,Teal);
            GoalBar(p,.073f,.599f,.854f,.036f,(float)a.Progress.Days/n);
            Note(p,$"第{a.StartDay}～{a.Deadline}日　　{a.Progress.Days} / {n}日"+(a.Status==GoalStatus.Active?$"　残り{a.Remaining}日":""),
                .02f,.65f,.96f,.105f,22,true);
            if(GoalMorning)
                Key(p,"Drop"+n,"目標を放棄する",.17f,.79f,.66f,.147f,()=>{goalLength=n;goalDrop=true;});
            else if(a.Status!=GoalStatus.Active)
                Key(p,"Review"+n,"結果の内訳",.17f,.79f,.66f,.147f,()=>{GoalTab(3);goalWindow=0;
                    goalDetail=goalReport.Lifetime.Reviews.First(r=>r.Attempt.Id==a.Id);});
        }

        private void GoalBar(RectTransform p,float x,float y,float w,float h,float value)
        {
            Fill(Area(p,"Track",x,y,w,h),Faded);
            if(value>0) Fill(Area(p,"Gauge",x,y,w*Mathf.Clamp01(value),h),Teal);
        }

        private void GoalMenu()
        {
            int n=goalLength;
            if(goalDrop)
            {
                var a=business.Goals.Active(n);
                var panel=Sheet("ConfirmDrop",.17f,.28f,.66f,.44f);
                Note(panel,$"「{GoalName(a)}」を放棄しますか？",.03f,.09f,.94f,.2f,31,true,Pine);
                Note(panel,"放棄は履歴に残ります。再挑戦は初日からです。",.02f,.35f,.96f,.18f,23);
                Key(panel,"KeepGoal","続ける",.06f,.64f,.42f,.22f,()=>GoalTab(0),true,true);
                Key(panel,"ConfirmDrop","放棄する",.52f,.64f,.42f,.22f,()=>{business.AbandonGoal(business.Generation,n,a.Id);GoalTab(0);});
                return;
            }
            int size=ProposedSeats;
            var p=Sheet("ChooseGoal",.025f,.201f,.95f,.614f);
            Note(p,$"{n}日間の目標　／　予定 {size}席　　選択すると本日から開始・保存",.02f,.015f,.96f,.105f,26,true,Pine);
            for(int i=0;i<9;i++)
            {
                var k=(GoalKind)i;
                bool ok=business.CanStartGoal(k,n);
                string reason=k switch
                {
                    GoalKind.Request=>$"直近{n}日間に指名{n}件が必要",
                    GoalKind.Regular=>"常連ができると選択可能",
                    GoalKind.Growth=>$"成長できる在籍者が{(n==7?2:3)}人必要",
                    _=>"在籍者が2人必要"
                };
                string grade=i>=7?"上級":i==3 || i==4?"入門":"標準";
                string title=grade+"　"+GoalNames[i]+"\n"+(ok?GoalCondition(k,n,size):reason);
                Key(p,"Choose"+i,title,.018f+.323f*(i%3),.138f+.243f*(i/3),.315f,.221f,
                    ()=>{business.StartGoal(business.Generation,k,n);GoalTab(0);},ok,ok && i==4);
            }
            Note(p,"上段の3目標は期間中の最大席数で判定します。増席すると条件も上がります。",.02f,.88f,.96f,.098f,21,true,Pine);
        }

        private void ReputationPage()
        {
            var now=goalReport.Current;
            var b=now.Basis;
            var s=now.Scores;
            var p=Sheet("Reputation",.025f,.204f,.544f,.611f);
            var right=Sheet("ReputationBasis",.58f,.204f,.395f,.611f);
            Note(p,$"店舗評判　／　直近 {b.Days} 営業日",.02f,.022f,.96f,.13f,29,true,Pine);
            void Axis(int index,string name,int? value,int? delta,string detail)
            {
                float y=.167f+index*.19f;
                Note(p,name,.03f,y,.27f,.116f,25,true,Pine);
                GoalBar(p,.315f,y+.038f,.383f,.042f,(value??0)/100f);
                Note(p,value.HasValue?$"{value} 点":"集計中",.704f,y,.158f,.114f,23,true);
                Note(p,delta?.ToString("+0;-0;±0")??"—",.86f,y,.116f,.114f,22,true,Teal);
                Note(p,detail,.05f,y+.11f,.90f,.068f,19);
            }
            Axis(0,"接客品質",s.Quality,goalReport.QualityChange,$"接客完了 {b.Completed}件　／　満足度合計 {b.Satisfaction:N0}点");
            Axis(1,"快適さ",s.Comfort,goalReport.ComfortChange,$"来店 {b.Visits}件　／　平均待ち {now.MeanWait?.ToString("0.0")??"—"} ステップ");
            Axis(2,"顧客支持",s.Support,goalReport.SupportChange,$"常連接客 {b.Regular}件　／　指名本人対応 {b.Met} / {b.Requests}件");
            Axis(3,"人気度",s.Popularity,goalReport.PopularityChange,$"初来店 {now.NewGuests}人　／　退店 {now.Departures}件　／　取消 {now.Cancelled}件");
            Note(p,goalReport.Previous==null?"前期差は60営業日後から表示":"右端は前の30営業日との差",.03f,.924f,.94f,.064f,19,true,Teal);
            Note(right,"お店の振り返り",.025f,.027f,.95f,.122f,29,true,Pine);
            string top=b.TopEmployee==null?"—":StaffLabel(b.TopEmployee)+"　"+b.TopRequests+"件";
            ReportRow(right,.177f,.116f,true,0,"最多指名",top);
            ReportRow(right,.303f,.116f,false,1,"本人以外の対応",now.UnmetRequests+"件");
            ReportRow(right,.428f,.116f,false,2,"期間純利益",$"{b.Net:N0}円");
            string hint=b.Days==0?"初日の精算後から評判を集計します。":
                now.MissingVisits+now.MissingCompletions+now.MissingRequests>0?
                $"集計に必要な残り件数\n来店 {now.MissingVisits}　完了 {now.MissingCompletions}　指名 {now.MissingRequests}":
                now.Departures*5>b.Visits?"退店が来店の2割を超えています。\n混む時間帯の勤務と広告を確認しましょう。":
                now.UnmetRequests>0?"指名への対応を増やすには、\n人気スタッフの勤務時間を確認しましょう。":"接客の質と来店数の変化を見比べましょう。";
            var tip=Area(right,"GoalTip",.045f,.603f,.91f,.313f);
            Fill(tip,Honey);
            Note(tip,hint,.035f,.03f,.93f,.94f,22,true,Pine);
        }

        private void AwardPage()
        {
            var g=business.Goals;
            var p=Sheet("Awards",.025f,.204f,.95f,.611f);
            string[] conditions={"初日の精算","365日営業","累計接客完了 1,000件",$"異なる客 {Math.Min(10,business.CustomerIds.Count())}人が来店",
                "初めて常連が誕生","同じ人が指名対応 100件","スタッフ3人が成長","広告から接客完了 100件",
                "四季すべての催事に参加","30日連続黒字","30日間2～3席・90件完了・満足度80","30日間5席・205件完了・完了率90%"};
            Note(p,GoalMorning?"獲得済みの実績を選んで、お店の称号に設定":"獲得した実績　／　称号の変更は翌朝から",.01f,.016f,.98f,.09f,24,true,Pine);
            for(int i=0;i<12;i++)
            {
                var badge=(Badge)i;
                bool earned=g.Unlocked.TryGetValue(badge,out int date);
                float x=.016f+i%3*.324f, y=.132f+i/3*.213f;
                string state=!earned?"未獲得":g.Title==badge?"称号に設定中":$"第{date}日";
                Key(p,"Award"+i,AwardNames[i]+"　"+state,x,y,.315f,.121f,
                    ()=>business.SaveTitle(business.Generation,badge),GoalMorning && earned,g.Title==badge);
                Note(p,conditions[i],x,y+.123f,.315f,.078f,19,earned);
            }
            Footer(3,"RemoveTitle","称号を外す",()=>business.SaveTitle(business.Generation,null),GoalMorning && g.Title.HasValue);
        }

        private void GoalHistoryPage()
        {
            if(goalDetail!=null) { GoalBreakdown(goalDetail); return; }
            var p=Sheet("GoalHistory",.025f,.204f,.95f,.611f);
            int j=0;
            foreach(int length in new[]{0,7,30})
            {
                int n=length;
                Key(p,"GoalWindow"+n,n==0?"全期間":$"直近{n}日",.019f+j++*.157f,.025f,.147f,.124f,
                    ()=>{goalWindow=n;goalOffset=0;goalBest=false;},true,!goalBest && n==goalWindow);
            }
            Key(p,"GoalRecords","自己ベスト",.491f,.025f,.188f,.124f,()=>{goalBest=true;goalOffset=0;},true,goalBest);
            var results=goalBest || goalWindow==0?goalReport.Lifetime:new BusinessAnalysis(business,goalWindow).Current.Goals;
            var totals=results.Total;
            Note(p,goalBest?"全期間　／　最大席数別":$"達成 {totals.Achieved}　未達 {totals.Missed}　放棄 {totals.Abandoned}　不足 {totals.Insufficient}",
                .69f,.025f,.294f,.124f,21,true,Pine);
            int count=goalBest?goalReport.Records.Count:results.Reviews.Count;
            ReportRow(p,.17f,.113f,true,0,"目標","期間・席数",goalBest?"達成回数":"結果","実績 / 条件","詳細");
            for(int i=0;i<5 && goalOffset+i<count;i++)
            {
                int index=goalOffset+i;
                var review=goalBest?results.Reviews.First(r=>r.Attempt.Id==goalReport.Records[index].Best.Id):results.Reviews[index];
                var a=review.Attempt;
                float y=.297f+i*.13f;
                string outcome=goalBest?goalReport.Records[index].Wins+"回":GoalStateText(a);
                string seatsText=a.Progress.Days==0?"—":a.Progress.MaxSeats+"席";
                string actual=a.Status==GoalStatus.Abandoned?"—":ActualGoal(a);
                if(goalBest && (a.Kind==GoalKind.Growth || a.Kind==GoalKind.Team)) actual=a.Progress.Days+"日で達成";
                ReportRow(p,y,.118f,false,i+1,GoalName(a),$"{a.Duration}日・{seatsText}",outcome,actual,"");
                Key(p,"GoalRow"+i,$"第{a.EndDay}日　内訳",.797f,y,.177f,.115f,()=>goalDetail=review);
            }
            if(count==0) Note(p,goalBest?"達成すると自己ベストを記録します":"この期間に終了した目標はありません",.05f,.41f,.9f,.2f,28,true);
            if(count>5)
            {
                Footer(1,"GoalPrev","前の5件",()=>goalOffset-=5,goalOffset>0);
                Footer(2,"GoalNext","次の5件",()=>goalOffset+=5,goalOffset+5<count);
            }
            if(business.History.Count>0 && goalSource!=FloorPage.Analysis)
                Footer(3,"GoalAnalysis","期間分析へ",()=>{page=goalSource;BeginAnalysis();analysisTab=11;});
        }

        private void GoalBreakdown(GoalReview review)
        {
            var a=review.Attempt;
            var op=review.Operations;
            var p=Sheet("GoalBreakdown",.025f,.204f,.95f,.611f);
            Note(p,$"{GoalName(a)}　／　{GoalStateText(a)}　　　第{a.StartDay}～{a.EndDay}日　　精算 {a.Progress.Days}日",.02f,.03f,.96f,.129f,28,true,Pine);
            string gap="放棄した日の営業分は含みません";
            if(review.Requirement is GoalRequirement rule)
                gap=ActualGoal(a)+"　　　"+(rule.MissingSamples>0?"判定件数に届きませんでした":rule.Met?"条件を達成しました":
                    $"不足 {rule.Shortfall:N2}"+(GoalUnit(a.Kind)=="%"?"ポイント":GoalUnit(a.Kind)));
            ReportRow(p,.19f,.134f,true,0,gap);
            if(op==null) { Note(p,"営業開始前に放棄しました",.03f,.46f,.94f,.2f,25,true); return; }
            ReportRow(p,.37f,.126f,false,1,$"売上 {op.Sales:N0}円",$"費用 {op.Expenses:N0}円",$"純利益 {op.Net:N0}円");
            ReportRow(p,.51f,.126f,false,2,$"人件費 {op.Personnel:N0}円",$"設備 {op.EquipmentCost:N0}円",$"集客 {op.CampaignCost:N0}円");
            ReportRow(p,.65f,.126f,false,3,$"完了 {op.Completed} / {op.Visits.Count}件",$"満員 {op.Full}　待ち切れ {op.Timeout}",$"閉店退店 {op.Closing}　取消 {op.Cancelled}");
            ReportRow(p,.79f,.126f,false,4,$"指名本人 {op.Met} / {op.Requests}件",$"常連接客 {a.Progress.Regular}件",$"成長 {a.Progress.Grown}人");
        }

        private void GoalReport(RectTransform p,BusinessAnalysis report)
        {
            var now=report.Current.Goals;
            var before=report.Previous?.Goals;
            string Rate(GoalCounts c)=>c?.SuccessRate?.ToString("0.0%")??"—";
            void Counts(int row,string label,GoalCounts c,GoalCounts prior) =>
                ReportRow(p,.26f+row*.113f,.105f,false,row,label,$"{c.Achieved} / {c.Judged}",c.Missed.ToString(),
                    c.Abandoned.ToString(),c.Insufficient.ToString(),Rate(c),Rate(prior));
            ReportRow(p,.26f,.105f,true,0,"目標","達成 / 判定","未達","放棄","件数不足","達成率","前期");
            Counts(1,"全体",now.Total,before?.Total);
            Counts(2,"短期",now.Short,before?.Short);
            Counts(3,"中期",now.Medium,before?.Medium);
            Note(p,"達成率は達成・未達のみで計算　／　期間中の獲得実績 "+now.Awards.Count+"件",.02f,.72f,.96f,.107f,22,true);
            Key(p,"ReportHistory","目標の履歴と内訳",.052f,.84f,.43f,.117f,()=>OpenGoals(3),true,true);
            Key(p,"ReportReputation","店舗評判　直近30日",.518f,.84f,.43f,.117f,()=>OpenGoals(1));
        }
    }
}
