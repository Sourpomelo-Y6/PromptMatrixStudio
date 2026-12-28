using System;
using System.Collections.Generic;
using System.Linq;
using PromptMatrixGame.Rules;
using UnityEngine;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private bool verifyPlanOnly, verifyStaffingOnly, allowDebt, customShifts;
        private Equipment purchases;
        private bool expandWaiting => (purchases & Equipment.WaitingArea) != 0;
        private string[] playable;
        private readonly HashSet<string> founding = new HashSet<string>();
        private WorkSchedule pendingShifts;
        private StaffingPolicy policy;
        private string staffingReason, profileId;
        private int teamOffset;
        private static readonly string[] PolicyLabels = {"予測重視","休養重視","売上重視","節約重視","常連希望","前日複製"};
        private static readonly string[] ShiftLabels = {"休日","終日","前半","後半"};
        private static readonly string[] HealthLabels = {"快調","良好","疲労","疲労大","要休養"};

        private void BeginRecruit()
        {
            if (verifyLegacyBusiness || verifyPlanOnly) { ResumeBusiness(Guid.NewGuid(),true); return; }
            playable=standalone.OpenManualFloor(2,null,4,ServiceMode.Manual).PlayableEmployees();
            if (playable.Length==0) { multiMessage="接客を開始できる担当がいません。"; return; }
            founding.Clear();
            foreach(var id in playable.Take(4)) founding.Add(id);
            teamOffset=0;
            page=FloorPage.Recruit;
        }

        private void StaffArt(RectTransform panel,string id,float x,float y,float w,float h)
        {
            try
            {
                foreach(var type in standalone.Interactions)
                {
                    var path=standalone.FloorFrames(id,type.interaction_type_id,type.interaction_type_id).LastOrDefault().Path;
                    if(path==null) continue;
                    FitArtwork(Area(panel,"Portrait",x,y,w,h),MultiArt(path));
                    return;
                }
            }
            catch(Exception ex) when(PackageReader.IsDataError(ex)) { multiMessage="担当画像を読み込めません。"; }
        }

        private void DrawRecruit()
        {
            var p=Sheet("Founders",.045f,.13f,.91f,.68f);
            Note(p,$"開店メンバーを選択　　{founding.Count} / 4 人",.025f,.018f,.95f,.12f,34,true,Pine);
            bool training=!verifyStaffingOnly && !verifyEquipmentOnly && !verifyPolicyOnly;
            var candidates=training?StaffGrowth.Candidates(playable):null;
            Note(p,"初期資金 2,500 円　　初期雇用は無料　　開店後の追加雇用は 1人 3,000 円",.02f,.14f,.96f,.09f,23);
            int i=0;
            foreach(var id in playable.Skip(teamOffset).Take(5))
            {
                var card=Area(p,"Member",.023f+.193f*i++,.27f,.181f,.63f);
                bool chosen=founding.Contains(id);
                Fill(card,chosen?new Color32(217,231,206,255):Faded);
                StaffArt(card,id,.055f,.045f,.89f,training ? .35f:.48f);
                if(training)
                {
                    Note(card,StaffLabel(id),.02f,.40f,.96f,.14f,27,true,Pine);
                    Note(card,TalentName(candidates[id])+"　各20",.015f,.55f,.97f,.14f,21,true,Teal);
                }
                else Note(card,StaffLabel(id),.02f,.53f,.96f,.19f,27,true,Pine);
                Key(card,"Found"+id,chosen?"選択中":"加える",.05f,.74f,.9f,.205f,()=>{
                    if(!founding.Remove(id)) founding.Add(id);
                },chosen || founding.Count<4,chosen);
            }
            Footer(0,"Back","戻る",()=>page=FloorPage.Businesses);
            if(playable.Length>5) Footer(1,"MoreTeam","次の5人",()=>teamOffset=teamOffset+5>=playable.Length?0:teamOffset+5);
            Footer(3,"CreateTeam","このメンバーで開始",()=>ResumeBusiness(Guid.NewGuid(),true),founding.Count>0,true);
        }

        private void ResetStaffing()
        {
            teamOffset=0;
            seats=Math.Min(4,seats);
            purchases=business.DraftPurchases;
            allowDebt=business.DraftDeferred;
            pendingShifts=business.Draft;
            policy=StaffingPolicy.Forecast;
            if(pendingShifts==null) ApplyPolicy(policy);
            else { customShifts=true; staffingReason="保存した勤務案を復元しました。"; }
        }

        private string[] NewHires => pendingShifts?.Shifts.Keys.Except(business.HiredOn.Keys).ToArray() ?? Array.Empty<string>();

        private void ApplyPolicy(StaffingPolicy value,string[] hires=null)
        {
            var advice=business.Suggest(value,seats,purchases,hires??NewHires);
            policy=value;
            customShifts=false;
            pendingShifts=advice.Schedule;
            staffingReason=advice.Reason;
            allowDebt=false;
            teamOffset=0;
        }

        private void ChangeShift(string id)
        {
            var shifts=pendingShifts.Shifts.ToDictionary(p=>p.Key,p=>p.Value);
            var old=shifts[id];
            var next=(ShiftKind)(((int)old.Kind+1)%4);
            if(next==ShiftKind.Off && shifts.Values.Count(s=>s.Kind!=ShiftKind.Off)==1) next=ShiftKind.FullDay;
            shifts[id]=new EmployeeShift(next,old.Fatigue);
            pendingShifts=new WorkSchedule(shifts);
            customShifts=true;
            staffingReason="個別に変更しました。前半は時計0～7、後半は8～19。";
            allowDebt=false;
        }

        private static string ServiceLabel(ServicePolicy value) => value switch
        {
            ServicePolicy.Standard => "標準",
            ServicePolicy.Turnover => "回転率重視",
            ServicePolicy.UnitPrice => "単価重視",
            _ => throw new ArgumentOutOfRangeException(nameof(value))
        };

        private void DrawServiceChoices()
        {
            var bar=Sheet("ServiceChoices",.024f,.103f,.952f,.098f);
            Note(bar,"接客方針",.008f,.05f,.107f,.90f,25,true,Pine);
            for(int i=0;i<3;i++)
            {
                var choice=(ServicePolicy)i;
                bool current=choice==business.Policy;
                Key(bar,"Service"+i,ServiceLabel(choice),.122f+.138f*i,.103f,.131f,.794f,()=>{
                    if(!current) business.SaveDraft(business.Generation,seats,pendingShifts,purchases,allowDebt,choice);
                },true,current);
            }
            string hint=business.Policy switch
            {
                ServicePolicy.Turnover => "待機客がいる間は接客を短縮します。\n客単価が下がることがあります。",
                ServicePolicy.UnitPrice => "相手に合わせて高い単価を狙います。\n接客が長引くことがあります。",
                _ => "お客様の反応に応じて交流を切り替えます。\n素材によっては選べる行動が限られます。"
            };
            if(openingMode==ServiceMode.Manual)
                hint="手動では自分で行動を選びます。\n方針は自動・半自動の自動接客に適用されます。";
            Note(bar,hint,.54f,.04f,.448f,.92f,20,true,Pine);
        }

        private void DrawStaffing()
        {
            var q=business.Quote(pendingShifts,purchases);
            long missing=q.Shortfall(business.Balance);
            bool credit=missing>0 && purchases==Equipment.None && business.CanDefer(pendingShifts);
            if(!credit) allowDebt=false;
            if(page==FloorPage.Buy)
            {
                var a=AccountPanel(false,"本日の費用");
                Line(a,0,business.UsesEquipment?"基本費・設備維持":"基本費・待合維持",$"{DailyLedger.BasicCost+q.Maintenance:N0} 円");
                Line(a,1,business.UsesEquipment?"設備購入":"待合の拡張",$"{q.Purchase:N0} 円");
                Line(a,2,"在籍費",$"{q.Retainers:N0} 円");
                Line(a,3,"勤務手当",$"{q.Wages:N0} 円");
                Line(a,4,"追加雇用",$"{q.Hiring:N0} 円");
                var b=AccountPanel(true,business.UsesPolicies ? "開店の確認　／　"+ServiceLabel(business.Policy) : "開店の確認");
                Line(b,0,"席数・待合",$"{(q.Has(Equipment.FifthSeat)?5:seats)} 席　{q.Capacity} 人");
                if(business.UsesCampaigns) Line(b,1,$"雇用{NewHires.Length}人・集客費",$"{q.Campaign.Total:N0} 円");
                else Line(b,1,"追加雇用",NewHires.Length+" 人");
                Line(b,2,"支出合計",$"{q.Total:N0} 円",true);
                Line(b,3,"売上前の残高",$"{business.Balance-q.Total:N0} 円");
                if(credit) Key(b,"Debt",allowDebt?"後払いを取り消す":"後払いを選択",.045f,.79f,.91f,.13f,()=>allowDebt=!allowDebt,true,allowDebt);
                else Line(b,4,"精算",missing==0?"閉店時":$"{missing:N0} 円不足");
                if(credit) multiMessage="後払いは前半1人・追加投資なし・連続2日まで。残高下限は −1,500 円です。";
                else if(missing>0 && q.Campaign.Total>0) multiMessage="有料の集客には費用控除後に1,500円必要です。集客設定か勤務・設備を見直してください。";
                else if(missing>0) multiMessage="雇用や設備購入を取り消すか、節約重視で勤務人数を調整してください。";
                if(purchases!=0 && business.UsesEquipment && missing==0)
                {
                    var items=Area(multiRoot,"PurchaseList",.025f,.823f,.95f,.055f);
                    Fill(items,Pine);
                    Note(items,"購入予定　"+ItemList(purchases),0,0,1,1,22,true,Paper);
                }
                if(business.UsesGoals) GoalOpeningPreview(q.Has(Equipment.FifthSeat)?5:seats);
                Footer(0,"Back","編成に戻る",()=>page=FloorPage.Prepare);
                Footer(3,"ConfirmOpen","確定して開店",()=>StartBusiness(expandWaiting),missing==0||allowDebt,true);
                return;
            }
            if(business.UsesPolicies) DrawServiceChoices();
            float top=business.UsesPolicies ? .213f : .111f;
            float height=business.UsesPolicies ? .598f : .70f;
            var left=Sheet("Forecast",.024f,top,.37f,height);
            var plan=business.CurrentPlan;
            if(business.UsesCampaigns) CampaignLink(left);
            else Note(left,"本日の来店予測",.03f,.012f,.94f,.10f,30,true,Pine);
            ReportRow(left,.12f,.106f,true,0,plan.Outlook);
            Note(left,$"常連 {plan.RegularBand}　{(plan.PreferenceOverlap?"希望が重なる可能性":"希望の重なりなし")}",.02f,.235f,.96f,.08f,21,true);
            Note(left,$"明日の見込み　{KindNames[(int)business.Tomorrow]}",.02f,.316f,.96f,.075f,23,true,Pine);
            for(int j=0;j<3;j++)
            {
                int n=j+2;
                if(q.Has(Equipment.FifthSeat))
                {
                    if(j==0) ReportRow(left,.41f,.10f,true,0,"5席　繁忙日は最大5人で編成");
                }
                else Key(left,"Seats"+n,n+" 席",.03f+.318f*j,.41f,.30f,.10f,()=>{seats=n;ApplyPolicy(policy);},true,n==seats);
                var mode=(ServiceMode)j;
                Key(left,"Mode"+mode,ModeName(mode),.03f+.318f*j,.526f,.30f,.10f,()=>openingMode=mode,true,openingMode==mode);
            }
            bool owned=business.PurchaseDay.HasValue;
            if(business.UsesEquipment)
                Key(left,"Store",purchases==0?"店舗管理・設備投資":$"店舗管理　購入予定 {q.Purchase:N0} 円",
                    .03f,.65f,.94f,.108f,()=>{storeIndex=0;page=FloorPage.Store;},true,true);
            else Key(left,"Waiting",owned?"待合 3人　拡張済み":expandWaiting?"待合の拡張を取り消す":"待合 2→3人　購入500円＋日額50円",
                .03f,.65f,.94f,.108f,()=>{purchases^=Equipment.WaitingArea;allowDebt=false;},!owned,expandWaiting);
            Note(left,$"人件費 {q.Personnel:N0} 円　支出計 {q.Total:N0} 円",.02f,.77f,.96f,.094f,23,true);
            ReportRow(left,.87f,.105f,true,0,missing==0?$"費用控除後　{business.Balance-q.Total:N0} 円":credit?"後払いが利用できます":$"{missing:N0} 円不足　編成を見直してください");
            var right=Sheet("Schedule",.407f,top,.569f,height);
            int Count(int t)=>pendingShifts.Shifts.Values.Count(s=>s.StatusAt(t)==ShiftStatus.Available);
            Note(right,$"勤務表　 前半 {Count(0)} 人 ／ 後半 {Count(8)} 人",.02f,.008f,.67f,.10f,27,true,Pine);
            if(pendingShifts.Shifts.Count>5)
                Key(right,"MoreTeam","次の5人",.71f,.015f,.26f,.08f,()=>teamOffset=teamOffset+5>=pendingShifts.Shifts.Count?0:teamOffset+5);
            for(int j=0;j<6;j++)
            {
                var value=(StaffingPolicy)j;
                Key(right,"Policy"+j,PolicyLabels[j],.02f+.161f*j,.118f,.152f,.092f,()=>ApplyPolicy(value),
                    j!=5||business.History.Count>0,!customShifts && policy==value);
            }
            int i=0;
            foreach(var pair in pendingShifts.Shifts.OrderBy(p=>p.Key,StringComparer.Ordinal).Skip(teamOffset).Take(5))
            {
                var s=pair.Value;
                string id=pair.Key;
                var row=Area(right,"Shift",.02f,.231f+.124f*i++,.96f,.115f);
                Fill(row,s.Fatigue>=60?new Color32(250,218,170,255):Faded);
                if(business.UsesTraining)
                {
                    DrawTrainingShift(row,id,s);
                    continue;
                }
                StaffArt(row,id,.007f,.04f,.105f,.92f);
                Note(row,StaffLabel(id)+(business.HiredOn.ContainsKey(id)?"":"（新）"),.116f,.04f,.19f,.90f,23,true,Pine);
                Note(row,$"{HealthLabels[(int)s.Level]}　{(int)s.Fatigue}",.31f,0,.24f,.72f,21,true);
                Fill(Area(row,"Bar",.32f,.76f,.22f,.091f),Paper);
                if(s.Fatigue>0) Fill(Area(row,"Load",.32f,.76f,.22f*s.Fatigue/100,.091f),s.Fatigue>=60?new Color32(181,73,33,255):Teal);
                Key(row,"Shift"+id,ShiftLabels[(int)s.Kind]+"  ▶",.58f,.095f,.21f,.81f,()=>ChangeShift(id),s.Fatigue<100,s.Kind!=ShiftKind.Off);
                Note(row,$"{DailyCosts.Pay(s.Kind)} 円",.80f,0,.19f,1,22,true);
            }
            Note(right,staffingReason,.03f,.853f,.94f,.13f,21,true,Pine);
            if(multiMessage==null)
            {
                var last=business.History.LastOrDefault();
                string hint=business.NeedsRecovery && NewHires.Length==0 ?
                    $"全員休業で疲労を{business.MorningRecovery}回復しました。休業分の費用はかかりません。" :
                    last==null?$"勤務ボタンで変更　　前半 0～7 ／ 後半 8～19　　休日は疲労を{EmployeeShift.RecoveryAmount(q.Has(Equipment.RestRoom))}回復":
                    $"前日売上 {last.Sales:N0} 円　　満員退店 {last.Count(VisitStatus.Full)} 人　　待ち切れ {last.Count(VisitStatus.Timeout)} 人　　勤務ボタンで変更";
                var strip=Area(multiRoot,"Tip",.025f,.823f,.95f,.055f);
                Fill(strip,Pine);
                if(business.UsesGoals) GoalMorningLink(strip,hint);
                else Note(strip,hint,0,0,1,1,21,true,Paper);
            }
            Footer(0,"Exit","保存して中断",()=>{
                business.SaveDraft(business.Generation,seats,pendingShifts,purchases,allowDebt);
                LeaveMulti();
            });
            HistoryKey(1);
            Footer(2,"Manage",business.UsesTraining?"育成・人員管理・雇用":"人員管理・雇用",()=>{showAttendance=false;profileId=pendingShifts.Shifts.Keys.First();page=FloorPage.Personnel;});
            Footer(3,"Open","費用を確認",()=>page=FloorPage.Buy,true,true);
        }

        private void DrawPersonnel()
        {
            var ids=business.HiredOn.Keys.Concat(business.Candidates).ToArray();
            var id=profileId;
            int index=Array.IndexOf(ids,id);
            bool hired=business.HiredOn.TryGetValue(id,out int since);
            bool planned=pendingShifts.Shifts.TryGetValue(id,out var shift);
            var left=Sheet("Member",.035f,.12f,.34f,.686f);
            Note(left,$"{index+1} / {ids.Length}　{StaffLabel(id)}",.03f,.02f,.94f,.108f,31,true,Pine);
            if(business.UsesPersonality)
            {
                var profile=business.Profiles.For(id);
                StaffArt(left,id,.05f,.155f,.29f,.34f);
                Note(left,PersonalityName(business.Profiles.PersonalityOf(id))+" ／ "+StyleName(profile.Style),
                    .35f,.14f,.63f,.105f,21,true,Pine);
                Key(left,"SkillInfo",SkillName(profile.Skill)+"　詳細",.36f,.257f,.6f,.12f,()=>skillInfo=!skillInfo,true,skillInfo);
                Note(left,SkillCondition(profile.Skill),.34f,.38f,.65f,.15f,18,true,Teal);
            }
            else StaffArt(left,id,.08f,.15f,.84f,.38f);
            Note(left,hired?$"在籍 {day-since+1} 日目":planned?"本日の雇用予定":"雇用候補　3,000 円",.02f,.54f,.96f,.095f,25,true,Pine);
            Note(left,planned?$"{ShiftLabels[(int)shift.Kind]}　疲労 {shift.Fatigue} ／ 100":"開店を確定すると在籍費が発生",.03f,.64f,.94f,.10f,22,true);
            if(business.UsesTraining)
                Key(left,"ProfileView",showAttendance?"能力と育成を見る":"勤務履歴を見る",.06f,.738f,.88f,.105f,()=>{skillInfo=false;showAttendance=!showAttendance;});
            if(hired && business.UsesTraining && !showAttendance)
                Note(left,"緑：能力値　　黄：次の上昇までの進み具合",.025f,.86f,.95f,.095f,18,true,Teal);
            if(hired && !business.UsesTraining)
                Note(left,$"在籍 {business.HiredOn.Count} 人　候補 {business.Candidates.Count()} 人",.02f,.80f,.96f,.13f,23,true);
            else if(!hired) Key(left,"Hire",planned?"雇用予約を取り消す":"雇用して再編成",.06f,business.UsesTraining ? .858f:.795f,.88f,business.UsesTraining ? .113f:.146f,()=>{
                var hires=NewHires.ToList();
                if(!hires.Remove(id)) hires.Add(id);
                if(business.UsesTraining)
                {
                    var next=business.Suggest(policy,seats,purchases,hires).Schedule;
                    business.SaveDraft(business.Generation,seats,next,purchases);
                }
                ApplyPolicy(policy,hires.ToArray());
            },true,!planned);
            var right=Sheet("Profile",.39f,.12f,.575f,.686f);
            var analysis=new BusinessAnalysis(business,7).Current;
            if(business.UsesPersonality && skillInfo) SkillInfo(right,id);
            else if(business.UsesTraining && !showAttendance) DrawTrainingProfile(right,id,planned,analysis);
            else DrawAttendance(right,id,analysis);
            if(!hired && !planned && multiMessage==null)
                multiMessage="雇用は開店時に確定します。在籍費は休日も1日30円、勤務手当は別途かかります。";
            Footer(0,"Back","勤務表に戻る",()=>{skillInfo=false;page=FloorPage.Prepare;});
            Footer(1,"PrevMember","前の担当",()=>profileId=ids[index-1],index>0);
            Footer(2,"NextMember","次の担当",()=>profileId=ids[index+1],index+1<ids.Length);
            Footer(3,"Candidate","雇用候補へ",()=>{showAttendance=false;profileId=business.Candidates.First();},business.Candidates.Any(),true);
        }

        private void DrawAttendance(RectTransform right,string id,PeriodSummary analysis)
        {
            analysis.Employees.TryGetValue(id,out var stats);
            var records=new ServiceRecords(business.History,business.History.Count);
            records.Employees.TryGetValue(id,out var totals);
            var skills=standalone.Interactions.Where(t=>business.Opening.Skilled(id,t.interaction_type_id)).Select(t=>t.name);
            int fans=standalone.Guests.Count(g=>business.Opening.Preferred(g.character_id)==id);
            Note(right,$"経験 {totals?.Completed??0} 件　希望する常連 {fans} 人　連勤 {stats?.ConsecutiveDays??0} 日",.02f,.01f,.96f,.105f,25,true,Pine);
            Note(right,"得意　"+string.Join("、",skills.DefaultIfEmpty("習得前")),.02f,.12f,.96f,.078f,21,true);
            ReportRow(right,.22f,.09f,true,0,"直近7日","勤務","完了","朝の疲労","翌朝","手当");
            if(stats!=null)
            {
                int i=0;
                foreach(var r in stats.Shifts.Reverse())
                    ReportRow(right,.32f+.079f*i,.076f,false,++i,r.Day+"日",ShiftLabels[(int)r.Shift.Kind],r.Completed+"件",
                        r.Shift.Fatigue.ToString(),r.NextFatigue.ToString(),r.Wage+"円");
                Note(right,$"平均満足度 {stats.AverageScore?.ToString("0.0")??"—"}　希望一致 {stats.Met}/{stats.Requests}　手当 {stats.Wages:N0} 円",
                    .02f,.89f,.96f,.083f,22,true,Pine);
            }
            else Note(right,"勤務実績はまだありません",.03f,.43f,.94f,.17f,26,true);
        }

        private string DutyLabel(string id)
        {
            if(!multi.Schedule.Shifts.TryGetValue(id,out var shift)) return "未雇用";
            var v=multi.Occupied.FirstOrDefault(x=>x.Employee==id);
            if(v!=null) return $"席{v.Seat} "+(shift.StatusAt(multi.Time)==ShiftStatus.Ended?"延長中":"接客中");
            return shift.StatusAt(multi.Time) switch
            {
                ShiftStatus.Available=>"待機中", ShiftStatus.BeforeShift=>"勤務前",
                ShiftStatus.Off=>"休日", ShiftStatus.NeedsRest=>"要休養", _=>"勤務終了"
            };
        }

        private void DrawStaffResult()
        {
            bool live=page==FloorPage.OnDuty;
            var d=live?null:business.History.Last();
            var p=Sheet("Attendance",.04f,.123f,.92f,.68f);
            var costs=business.CurrentCosts;
            Note(p,live?$"営業時計 {multi.Time} ／ 20　　勤務交代は時計 8":$"第{day}日　勤務結果　　人件費 {costs.Personnel:N0} 円",
                .025f,.015f,.95f,.12f,30,true,Pine);
            ReportRow(p,.145f,.10f,true,0,"担当","勤務",live?"状況":"翌朝の状態","完了","延長",live?"朝の疲労":"疲労の変化","手当");
            int i=0;
            foreach(var pair in multi.Schedule.Shifts.OrderBy(x=>x.Key,StringComparer.Ordinal).Skip(teamOffset).Take(5))
            {
                var id=pair.Key;
                var s=pair.Value;
                int next=live?0:d.NextFatigue[id];
                var visits=multi.Visits.Where(v=>v.Employee==id).ToArray();
                ReportRow(p,.257f+i*.114f,.107f,false,i+1,StaffLabel(id),ShiftLabels[(int)s.Kind],
                    live?DutyLabel(id):HealthLabels[(int)new EmployeeShift(ShiftKind.Off,next).Level],
                    visits.Count(v=>v.Status==VisitStatus.Completed)+" 件",visits.Sum(v=>v.ExtensionSteps)+" 回",
                    live?s.Fatigue.ToString():$"{s.Fatigue} → {next}",DailyCosts.Pay(s.Kind)+" 円");
                i++;
            }
            ReportRow(p,.85f,.11f,true,0,$"在籍費 {costs.Retainers:N0} 円",$"勤務手当 {costs.Wages:N0} 円",$"雇用費 {costs.Hiring:N0} 円");
            Footer(0,"Back","戻る",()=>page=live?FloorPage.Shop:FloorPage.Summary);
            if(multi.Schedule.Shifts.Count>5) Footer(2,"MoreTeam","次の5人",()=>teamOffset=teamOffset+5>=multi.Schedule.Shifts.Count?0:teamOffset+5);
        }
    }
}
