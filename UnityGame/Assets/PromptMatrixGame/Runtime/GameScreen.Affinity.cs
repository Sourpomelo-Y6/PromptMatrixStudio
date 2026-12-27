using System;
using System.Linq;
using PromptMatrixGame.Rules;
using UnityEngine;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private FloorPage affinitySource;
        private int guestIndex, staffStart, customerView;
        private bool customerPrevious;
        private string StarsLabel(string employee, string guest) =>
            StarText(business.Customers.Affinity(employee, guest).Stars);
        private static string StarText(int stars) => stars == 0 ? "星0" : new string('★', stars);
        private string CustomerName(string id) => standalone.Guests.FirstOrDefault(g=>g.character_id==id)?.name ?? id;
        private string LikesLabel(Character guest)
        {
            var likes=guest.preferred_feature_ids;
            return likes.Length==0 ? "好みの指定なし" : "特に好き　"+standalone.FeatureName(likes[0])+
                (likes.Length>1 ? "　　好き　"+string.Join("・",likes.Skip(1).Select(standalone.FeatureName)) : "");
        }

        private string AffinityDetail(string employee,Character guest)
        {
            var fit=((CustomerDay)business.Customers).Details(employee,guest.character_id);
            string reason=fit.PriorityMatch ? "特に好き　"+standalone.FeatureName(guest.preferred_feature_ids[0]) :
                fit.Matches ? "好みが一致" : "一致なし";
            return reason+"\n"+(fit.OrdinaryMatches.Count>0 ?
                "好き　"+string.Join("・",fit.OrdinaryMatches.Select(standalone.FeatureName)) : StarsLabel(employee,guest.character_id))+
                $"　＋{fit.Points}点";
        }

        private void CustomerLink()
        {
            string label="相性・指名";
            if(page==FloorPage.Summary)
            {
                int count=business.CustomerIds.Count(g=>business.Opening.Preferred(g)!=business.Customers.Preferred(g));
                if(count>0) label=$"指名の変化 {count}件";
            }
            Key(multiRoot,"Affinity",label,.239f,.009f,.176f,.068f,()=>{
                affinitySource=page;
                guestIndex=staffStart=0;
                page=FloorPage.Affinity;
            });
        }

        private void DrawAffinity()
        {
            bool prepare=affinitySource==FloorPage.Prepare;
            var shifts=prepare?pendingShifts:business.History.Last().Schedule;
            var staff=shifts.Shifts.Keys.OrderBy(s=>s,StringComparer.Ordinal).ToArray();
            var guests=standalone.Guests;
            var panel=Sheet("AffinityPanel",.025f,.11f,.95f,.702f);
            string Pick(string g)=>business.Customers.Preferred(g);
            bool Off(string s)=>shifts.Shifts[s].Kind==ShiftKind.Off;
            int changes=guests.Count(g=>business.Opening.Preferred(g.character_id)!=Pick(g.character_id));
            int away=guests.Count(g=>Pick(g.character_id)!=null && Off(Pick(g.character_id)));
            Note(panel,prepare ? $"顧客名簿　{guests.Length}人　　指名担当が休日の常連　{away}人" :
                $"翌朝の指名　　新規・交代 {changes}件　　勤務は本日分・金色は翌朝の指名先",
                .025f,.012f,.95f,.1f,27,true,Pine);
            var columns=staff.Skip(staffStart).Take(5).ToArray();
            float width=.76f/columns.Length;
            var head=Area(panel,"Team",.02f,.121f,.96f,.114f);
            Fill(head,Teal);
            Note(head,"お客様",0,0,.24f,1,23,true,Paper);
            for(int i=0;i<columns.Length;i++)
            {
                string id=columns[i];
                Note(head,StaffLabel(id)+"　"+ShiftLabels[(int)shifts.Shifts[id].Kind],
                    .24f+i*width,0,width,1,22,true,Off(id)?Brass:Paper);
            }
            int start=guestIndex/4*4;
            for(int j=start;j<Math.Min(start+4,guests.Length);j++)
            {
                int index=j;
                string g=guests[j].character_id;
                var row=Area(panel,"AffinityRow",.02f,.244f+(j-start)*.117f,.96f,.11f);
                if(j%2==0) Fill(row,Faded);
                Key(row,"Customer"+j,guests[j].name,.002f,.02f,.228f,.96f,()=>guestIndex=index,true,j==guestIndex);
                for(int i=0;i<columns.Length;i++)
                {
                    string id=columns[i];
                    bool picked=id==Pick(g);
                    var cell=Area(row,"Fit",.24f+i*width+.003f,0,width-.006f,1);
                    if(picked) Fill(cell,Honey);
                    Note(cell,StarsLabel(id,g)+(picked?" 指名":""),0,0,1,1,24,true,picked?Ink:Pine);
                }
            }
            var guest=guests[guestIndex];
            string key=guest.character_id;
            string before=business.Opening.Preferred(key), after=Pick(key);
            string name=after==null?"なし":StaffLabel(after);
            var band=Area(panel,"Preference",.02f,.722f,.96f,.248f);
            Fill(band,Pine);
            Note(band,guest.name+"　／　"+LikesLabel(guest),.02f,.03f,.96f,.45f,24,true,Paper);
            string detail;
            if(prepare)
            {
                string backup=staff.Where(s=>s!=after && !Off(s))
                    .OrderByDescending(s=>business.Customers.Affinity(s,key).Stars)
                    .ThenBy(s=>business.Customers.Completed(s)).FirstOrDefault();
                detail="指名　"+name+(after==null?"":"（"+ShiftLabels[(int)shifts.Shifts[after].Kind]+"）")+
                    (after==null?"　　勤務予定の候補　":"　　代替候補　")+
                    (backup==null?"なし":StaffLabel(backup)+" "+StarsLabel(backup,key)+"（"+ShiftLabels[(int)shifts.Shifts[backup].Kind]+"）");
            }
            else
            {
                var done=business.History.Last().Visits.Where(v=>v.Guest==key && v.Status==VisitStatus.Completed).ToArray();
                string shift=before==after?"翌朝の指名　"+name:before==null?"新規指名　"+name:"指名交代　"+StaffLabel(before)+" → "+name;
                detail=shift+$"　　本日完了 {done.Length}件　本人対応 {done.Count(v=>v.Employee==before)}件";
            }
            Note(band,detail,.02f,.49f,.96f,.47f,23,true,Honey);
            Footer(0,"Back","戻る",()=>page=affinitySource);
            if(guests.Length>4) Footer(1,"MoreGuests","次のお客様",()=>guestIndex=start+4<guests.Length?start+4:0);
            if(staff.Length>5) Footer(2,"MoreStaff","次の担当",()=>staffStart=staffStart+5<staff.Length?staffStart+5:0);
            if(business.History.Count>0) Footer(3,"CustomerAnalysis","相性分析へ",()=>{BeginAnalysis();analysisTab=9;},true,true);
        }

        private int DrawCustomerReport(RectTransform p,BusinessAnalysis report)
        {
            string[] views={"顧客別","星別","指名別","指名先","代替理由","指名履歴","組別"};
            for(int i=0;i<views.Length;i++)
            {
                int n=i;
                Key(p,"CustomerView"+i,views[i],.022f+i*.102f,.25f,.096f,.09f,
                    ()=>{customerView=n;analysisOffset=0;},true,n==customerView);
            }
            bool prior=customerPrevious && report.Previous!=null;
            Key(p,"CustomerCurrent","当期",.743f,.25f,.11f,.09f,()=>{customerPrevious=false;analysisOffset=0;},true,!prior);
            Key(p,"CustomerPrevious","前期",.864f,.25f,.11f,.09f,()=>{customerPrevious=true;analysisOffset=0;},report.Previous!=null,prior);
            var period=prior?report.Previous:report.Current;
            var a=period.Customers;
            var total=a.Total;
            string Rate(double? v)=>v?.ToString("0.0%")??"—";
            string Avg(double? v)=>v?.ToString("0.0")??"—";
            void Row(int n,params string[] cells)=>ReportRow(p,.36f+.091f*n,.086f,n==0,n,cells);
            int count=0;
            void Add(params string[] cells)
            {
                int n=count++-analysisOffset;
                if(n>=0 && n<5) Row(n+1,cells);
            }
            void Outcome(string label,CustomerOutcome x)=>Add(label,x.Completed.ToString(),x.Sales.ToString("N0"),
                x.AveragePayment?.ToString("N0")??"—",Avg(x.AverageSatisfaction),Rate(x.SatisfiedRate));
            if(customerView==0 || customerView==3)
            {
                bool byGuest=customerView==0;
                Row(0,byGuest?"お客様":"指名先","完了","指名","本人","代替","本人率","未配席","取消");
                foreach(var item in byGuest?a.Guests:a.RequestedEmployees)
                {
                    var v=item.Value;
                    Add(byGuest?CustomerName(item.Key):StaffLabel(item.Key),v.Total.Completed.ToString(),
                        v.Requests.ToString(),v.Met.Completed.ToString(),v.Substituted.Completed.ToString(),
                        Rate(v.MatchRate),v.Unseated.ToString(),v.Cancelled.ToString());
                }
            }
            else if(customerView==6)
            {
                Row(0,"お客様","担当","相性","期末指名","完了","売上（円）","満足度");
                foreach(var pair in a.Pairs.OrderByDescending(x=>x.Value.Results.Total.Completed)
                    .ThenBy(x=>x.Key.Guest,StringComparer.Ordinal).ThenBy(x=>x.Key.Employee,StringComparer.Ordinal))
                {
                    var result=pair.Value.Results.Total;
                    Add(CustomerName(pair.Key.Guest),StaffLabel(pair.Key.Employee),StarText(pair.Value.Stars),
                        pair.Value.Preferred?"指名":"—",result.Completed.ToString(),result.Sales.ToString("N0"),Avg(result.AverageSatisfaction));
                }
            }
            else if(customerView==5)
            {
                Row(0,"営業日","お客様","変更","当日","翌朝");
                foreach(var c in a.Changes.Reverse())
                    Add($"第{c.Day}日",CustomerName(c.Guest),c.Before==null?"新規":"交代",
                        c.Before==null?"—":StaffLabel(c.Before),StaffLabel(c.After));
            }
            else
            {
                Row(0,views[customerView],"完了","売上（円）","客単価（円）","満足度","70点以上");
                if(customerView==1)
                    for(int i=3;i>=0;i--) Outcome(StarText(i),a.Stars[i].Total);
                else if(customerView==2)
                {
                    Outcome("本人対応",total.Met);
                    Outcome("代替対応",total.Substituted);
                    Outcome("指名なし",total.NoRequest);
                }
                else foreach(var item in a.Fallbacks.OrderByDescending(x=>x.Value.Completed))
                    Outcome(FallbackText(item.Key).Replace("希望担当は",""),item.Value);
            }
            if(count==0) Note(p,"該当する記録はありません",.05f,.53f,.9f,.14f,25,true,Pine);
            Note(p,$"{(prior?"前期":"当期")}　指名 {total.Requests}件　本人 {total.Met.Completed}件（{Rate(total.MatchRate)}）　代替 {total.Substituted.Completed}件　新規 {a.NewRequests}件　交代 {a.Switches}件",
                .02f,.91f,.96f,.084f,22,true,Pine);
            if(count<=5) Note(multiRoot,report.Previous==null?$"前期との比較には{2*report.Window}営業日が必要です":
                "本人率は、指名があった完了件数に占める本人対応の割合です",.26f,.905f,.72f,.075f,22,true,Paper);
            return count;
        }
    }
}
