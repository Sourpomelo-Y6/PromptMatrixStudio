using System;
using System.Collections.Generic;
using System.Linq;
using PromptMatrixGame.Rules;
using UnityEngine;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private bool skillInfo;
        private static string PersonalityName(string id)=>id switch
        {
            "bright"=>"明るい","quiet"=>"おとなしい","diligent"=>"真面目","friendly"=>"甘え上手",
            "cool"=>"クール","whimsical"=>"気まぐれ",_=>"標準"
        };
        private static string StyleName(string id)=>id=="early"?"積極型":id=="late"?"慎重型":"標準";
        private static string SkillName(string id)=>id switch
        {
            "start"=>"好スタート","focus"=>"後半の集中","welcome"=>"はじめまして",
            "comfort"=>"いつもの安心感","backup"=>"助っ人上手",_=>"能力なし"
        };
        private static string SkillCondition(string id)=>id switch
        {
            "start"=>"1手目の行動",
            "focus"=>"6手目の行動",
            "welcome"=>"来店3回目までの客に\n2回目の行動",
            "comfort"=>"常連の初の戸惑い・拒否後\n次の行動",
            "backup"=>"他の人への指名を代理\n1手目の行動",_=>"発動条件なし"
        };
        private void SkillInfo(RectTransform p,string id)
        {
            var profile=business.Profiles.For(id);
            var skill=profile.Skill;
            int bonus=skill=="start"?3:skill=="focus"?5:skill=="backup"?6:skill=="none"?0:8;
            Note(p,"反応傾向　／　"+StyleName(profile.Style),.04f,.04f,.92f,.11f,27,true,Pine);
            Note(p,profile.Style=="early"?"1～5手目 ＋1　／　6手目以降 −1":
                profile.Style=="late"?"6手目以降 ＋3":"傾向による移動なし",.04f,.16f,.92f,.1f,24,true);
            Note(p,SkillName(skill)+(bonus>0?$"　＋{bonus}　（接客ごとに1回）":""),.04f,.31f,.92f,.1f,26,true,Teal);
            Note(p,SkillCondition(skill).Replace("\n","　"),.04f,.42f,.92f,.1f,22,true);
            Note(p,"＋は通常から好意的へ、−は逆方向に重みを移します。\n合計で最大8。元が0なら移動せず、移動元に1を残します。\n切替も手数に含みます。反応は抽選で決まります。",
                .035f,.545f,.93f,.26f,20,true);
            Key(p,"CloseSkill","能力と育成に戻る",.23f,.83f,.54f,.125f,()=>{skillInfo=showAttendance=false;});
        }

        private bool showAttendance, trainingByPolicy, trainingFatigue, trainingPrevious;
        private static readonly string[] TalentNames={"接客型","俊敏型","持久型","万能型"};
        private static readonly string[] TrainingNames={"バランス","接客重視","手際重視","体力重視"};
        private static readonly string[] Shares={"34 ／ 33 ／ 33","60 ／ 20 ／ 20","20 ／ 60 ／ 20","20 ／ 20 ／ 60"};
        private static string TalentName(StaffGrowth g)=>TalentNames[(int)g.Talent];

        private void DrawTrainingShift(RectTransform row,string id,EmployeeShift shift)
        {
            var g=business.TrainingOf(id);
            StaffArt(row,id,.006f,.04f,.077f,.92f);
            Key(row,"Train"+id,StaffLabel(id)+(business.HiredOn.ContainsKey(id)?"":"（新）"),.09f,.07f,.186f,.86f,
                ()=>{profileId=id;showAttendance=skillInfo=false;page=FloorPage.Personnel;});
            Note(row,TalentName(g),.28f,.01f,.23f,.46f,19,true,Teal);
            Note(row,$"接{g.Service.Level} 手{g.Speed.Level} 体{g.Stamina.Level}",.28f,.47f,.23f,.50f,18,true);
            Note(row,$"疲労 {shift.Fatigue}",.515f,.05f,.158f,.68f,19,true);
            Fill(Area(row,"Bar",.526f,.76f,.134f,.09f),Paper);
            if(shift.Fatigue>0) Fill(Area(row,"Load",.526f,.76f,.134f*shift.Fatigue/100,.09f),shift.Fatigue>=60?new Color32(181,73,33,255):Teal);
            Key(row,"Shift"+id,ShiftLabels[(int)shift.Kind]+" ▶",.68f,.07f,.17f,.86f,()=>ChangeShift(id),
                shift.Fatigue<100,shift.Kind!=ShiftKind.Off);
            Note(row,$"{DailyCosts.Pay(shift.Kind)}円",.85f,0,.15f,1,19,true);
        }

        private void DrawTrainingProfile(RectTransform p,string id,bool planned,PeriodSummary period)
        {
            var g=business.TrainingOf(id);
            int focus=(int)business.PlannedTraining(id);
            Note(p,TalentName(g),.025f,.02f,.25f,.095f,30,true,Pine);
            Note(p,g.Talent==StaffTalent.Generalist?"全能力の経験値 ×1.08":
                new[]{"接客力","手際","体力"}[(int)g.Talent]+"の経験値 ×1.25",.28f,.02f,.69f,.095f,23,true,Teal);
            void Ability(int index,string label,StaffAbility skill)
            {
                float y=.137f+.113f*index;
                Note(p,label,.014f,y-.009f,.16f,.059f,22,true);
                Note(p,new[]{"満足度向上","自動で追加行動","疲労軽減"}[index],.01f,y+.05f,.17f,.045f,15,true,Teal);
                Note(p,skill.Level.ToString(),.17f,y,.10f,.09f,29,true,Pine);
                Fill(Area(p,"Scale",.29f,y+.011f,.385f,.034f),Faded);
                Fill(Area(p,"Level",.29f,y+.011f,.385f*skill.Level/100,.034f),Teal);
                Fill(Area(p,"Progress",.29f,y+.058f,.385f,.019f),Faded);
                if(skill.Points>0) Fill(Area(p,"XP",.29f,y+.058f,.385f*skill.Points/(skill.Points+skill.Remaining),.019f),Honey);
                Note(p,skill.Remaining==0?"上限到達":$"あと {Math.Ceiling(skill.Remaining*100.0/StaffAbility.Units)/100:0.##} EXP",
                    .69f,y,.29f,.09f,20,true,Pine);
            }
            Ability(0,"接客力",g.Service);
            Ability(1,"手際",g.Speed);
            Ability(2,"体力",g.Stamina);
            ReportRow(p,.488f,.09f,true,0,"育成方針　／　"+(planned?TrainingNames[focus]:"雇用予約後に選択できます"));
            for(int i=0;i<4;i++)
            {
                int n=i;
                Key(p,"Training"+n,TrainingNames[n],.022f+n*.241f,.603f,.232f,.118f,()=>{
                    if(n==focus) return;
                    business.SaveDraft(business.Generation,seats,pendingShifts,purchases,allowDebt,
                        trainingId:id,trainingPolicy:(TrainingPolicy)n);
                },planned,n==focus);
            }
            Note(p,"経験値配分　 接客力 ／ 手際 ／ 体力　 "+Shares[focus]+" %",.025f,.735f,.95f,.091f,21,true,Pine);
            period.Training.Employees.TryGetValue(id,out var stats);
            var recent=Area(p,"Recent",.022f,.85f,.956f,.116f);
            Fill(recent,Faded);
            Note(recent,stats==null?"直近7日　勤務実績なし":$"直近7日　勤務 {stats.WorkDays}日　完了 {stats.Completed}件　獲得 {stats.Experience} EXP",
                .01f,0,.98f,1,22,true,Pine);
        }

        private IEnumerable<TrainingRecord> TodayTraining() =>
            new BusinessAnalysis(business,7).Current.Training.Total.Records.Where(r=>r.Day==business.History.Count);

        private void DrawGrowthResult()
        {
            var rows=TodayTraining().OrderByDescending(r=>r.ServiceGain+r.SpeedGain+r.StaminaGain)
                .ThenByDescending(r=>r.Experience).ThenBy(r=>r.Employee,StringComparer.Ordinal).ToArray();
            var p=Sheet("Growth",.035f,.115f,.93f,.69f);
            Note(p,$"第{day}日　獲得経験値　{rows.Sum(r=>r.Experience)} EXP",.02f,.01f,.55f,.125f,32,true,Pine);
            Note(p,"能力の上昇は翌朝から反映されます",.57f,.02f,.41f,.10f,22,true,Teal);
            ReportRow(p,.15f,.095f,true,0,"担当","育成方針","獲得EXP","接客力","手際","体力");
            int i=0;
            foreach(var r in rows.Skip(teamOffset).Take(5))
            {
                var row=Area(p,"GrowthRow",.022f,.26f+i++*.119f,.956f,.11f);
                Fill(row,r.ServiceGain+r.SpeedGain+r.StaminaGain>0?new Color32(252,232,175,255):Faded);
                void Cell(int col,string value,Color color)=>Note(row,value,col/6f,0,1f/6,1,23,true,color);
                void Skill(int col,int level,int gain)=>Cell(col,gain==0?level.ToString():$"{level-gain} → {level}  ↑",gain>0?Pine:Ink);
                Cell(0,StaffLabel(r.Employee),Pine);
                Cell(1,TrainingNames[(int)r.Policy],Ink);
                Cell(2,r.Shift.Kind==ShiftKind.Off?"休日":"+"+r.Experience,Teal);
                Skill(3,r.After.Service.Level,r.ServiceGain);
                Skill(4,r.After.Speed.Level,r.SpeedGain);
                Skill(5,r.After.Stamina.Level,r.StaminaGain);
            }
            Note(p,"獲得EXPは得意分野の補正前です。黄色の行は能力が上がった担当です。",.025f,.87f,.95f,.10f,21,true,Pine);
            Footer(0,"Back","閉店収支へ",()=>page=FloorPage.Summary);
            if(rows.Length>5) Footer(1,"MoreTeam","次の5人",()=>teamOffset=teamOffset+5>=rows.Length?0:teamOffset+5);
            Footer(3,"GrowthAnalysis","育成分析へ",()=>{BeginAnalysis();analysisTab=8;},true,true);
        }

        private int DrawTrainingReport(RectTransform panel,BusinessAnalysis report)
        {
            bool prior=trainingPrevious && report.Previous!=null;
            var period=prior?report.Previous:report.Current;
            var data=period.Training;
            for(int i=0;i<4;i++)
            {
                int n=i;
                Key(panel,"GrowthView"+n,new[]{"担当別","方針別","能力上昇","疲労・休養"}[i],
                    .022f+.15f*i+(i>=2?.024f:0),.255f,.143f,.09f,()=>{
                        if(n<2) trainingByPolicy=n==1; else trainingFatigue=n==3;
                        analysisOffset=0;
                    },true,i<2?trainingByPolicy==(i==1):trainingFatigue==(i==3));
            }
            Key(panel,"GrowthCurrent","当期",.68f,.255f,.14f,.09f,()=>{trainingPrevious=false;analysisOffset=0;},true,!prior);
            Key(panel,"GrowthPrevious","前期",.83f,.255f,.147f,.09f,()=>{trainingPrevious=true;analysisOffset=0;},report.Previous!=null,prior);
            void Row(int n,params string[] cells)=>ReportRow(panel,.365f+.089f*n,.084f,n==0,n,cells);
            string label=trainingByPolicy?"育成方針":"担当";
            if(trainingFatigue) Row(0,label,"勤務","休日","完了","翌朝平均","軽減計","要休養");
            else Row(0,label,"勤務","完了","獲得EXP","EXP／勤務","接客力","手際","体力");
            var rows=trainingByPolicy
                ? data.Policies.OrderBy(k=>k.Key).Select(k=>(name:TrainingNames[(int)k.Key],stats:k.Value)).ToArray()
                : data.Employees.OrderBy(k=>k.Key,StringComparer.Ordinal).Select(k=>(name:StaffLabel(k.Key),stats:k.Value)).ToArray();
            int irow=0;
            foreach(var pair in rows.Skip(analysisOffset).Take(5))
            {
                var x=pair.stats;
                if(x.Records.Count==0)
                {
                    if(trainingFatigue) Row(++irow,pair.name,"記録なし","—","—","—","—","—");
                    else Row(++irow,pair.name,"記録なし","—","—","—","—","—","—");
                    continue;
                }
                string work=x.WorkDays.ToString();
                if(trainingFatigue) Row(++irow,pair.name,work,x.DaysOff.ToString(),x.Completed.ToString(),
                    x.AverageNextFatigue?.ToString("0.0")??"—",x.FatigueRelief.ToString(),x.NeedsRest.ToString());
                else Row(++irow,pair.name,work,x.Completed.ToString(),x.Experience.ToString(),
                    x.ExperiencePerWorkDay?.ToString("0.0")??"—","+"+x.ServiceGain,"+"+x.SpeedGain,"+"+x.StaminaGain);
            }
            if(rows.Length==0) Note(panel,"該当する記録はありません",.1f,.5f,.8f,.18f,28,true,Pine);
            Note(panel,trainingFatigue?"翌朝平均は休日を含みます。軽減計は体力による疲労軽減の合計、要休養は疲労100の延べ人日です。":
                "勤務は延べ人日です。能力の上昇は、上がった日の育成方針に集計します。",.02f,.91f,.96f,.075f,20,true,Pine);
            if(rows.Length<=5) Note(multiRoot,$"{(prior?"前期":"当期")}　合計 {data.Total.Experience} EXP　 完了 {data.Total.Completed} 件　 勤務 {data.Total.WorkDays} 人日",
                .27f,.90f,.71f,.08f,24,true,Paper);
            return rows.Length;
        }
    }
}
