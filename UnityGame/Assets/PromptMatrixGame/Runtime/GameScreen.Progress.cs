using System;
using System.Linq;
using PromptMatrixGame.Rules;
using UnityEngine;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private FloorPage progressSource;
        private int progressOffset, staffDetail = -1, skillOffset;
        private bool PastProgress => page == FloorPage.Progress && progressSource == FloorPage.History;

        private void ProgressKey()
        {
            Key(multiRoot, "Progress", "成長・常連", .423f, .009f, .163f, .068f, () =>
            {
                progressSource = page;
                progressOffset = 0;
                staffDetail = -1;
                page = FloorPage.Progress;
            });
        }

        private static string ReasonText(RecommendationReason reason) => reason switch
        {
            RecommendationReason.RegularPreference => "常連の希望",
            RecommendationReason.Affinity => "相性一致",
            RecommendationReason.Skill => "得意な交流",
            RecommendationReason.OnlyAvailable => "唯一の候補",
            RecommendationReason.FewerCompletions => "担当件数が少ないため",
            RecommendationReason.EmployeeId => "同順位の先頭",
            _ => "—"
        };

        private static string FallbackText(PreferenceFallback reason) => reason switch
        {
            PreferenceFallback.DayOff => "希望担当は休日",
            PreferenceFallback.NeedsRest => "希望担当は要休養",
            PreferenceFallback.BeforeShift => "希望担当は勤務前",
            PreferenceFallback.ShiftEnded => "希望担当は勤務終了",
            PreferenceFallback.Busy => "希望担当は接客中",
            PreferenceFallback.Absent => "希望担当は不在",
            PreferenceFallback.NoInteraction => "希望担当は対応不可",
            PreferenceFallback.ManualChoice => "手動で変更",
            _ => ""
        };

        private string StaffLabel(string id) =>
            standalone.Employees.FirstOrDefault(e => e.character_id == id)?.name ?? id;

        private void DrawProgress()
        {
            bool morning = progressSource == FloorPage.Prepare;
            int through = PastProgress ? chosenDay + 1 : business.History.Count;
            var records = new ServiceRecords(business.History, through);
            var opening = new OpeningConditions(records);
            var result = morning ? null : business.History[through - 1];
            var staff = standalone.Employees;
            var guests = standalone.Guests;
            var types = standalone.Interactions;
            if (staffDetail >= 0)
            {
                var e = staff[staffDetail];
                records.Employees.TryGetValue(e.character_id, out var totals);
                var panel = Sheet("SkillPanel", .08f, .13f, .84f, .67f);
                Note(panel, $"{e.name}　経験 {totals?.Completed ?? 0}　／　習熟3件で得意", .04f,.02f,.92f,.15f,32,true,Pine);
                for (int i = skillOffset; i < Math.Min(types.Length, skillOffset + 4); i++)
                {
                    var t = types[i];
                    int count = 0;
                    totals?.Proficiency.TryGetValue(t.interaction_type_id, out count);
                    var row = Area(panel, "Skill", .04f, .19f + .19f*(i-skillOffset), .92f,.165f);
                    bool trained = opening.Skilled(e.character_id, t.interaction_type_id);
                    Fill(row, trained ? Teal : Faded);
                    Note(row,t.name,.015f,0,.69f,1,25,true,trained ? Paper : Ink);
                    Note(row,trained ? $"得意　{count} 件" : $"習熟　{count} / 3",.71f,0,.28f,1,26,true,trained ? Honey : Pine);
                }
                Footer(0,"Back","一覧へ",()=>staffDetail = -1);
                Footer(2,"PrevSkill","前の交流",()=>skillOffset -= 4,skillOffset > 0);
                Footer(3,"NextSkill","次の交流",()=>skillOffset += 4,skillOffset + 4 < types.Length);
                return;
            }

            var left = AccountPanel(false, morning ? "担当別の経験" : "担当の成長");
            int regulars = guests.Count(g => opening.RegularSince(g.character_id).HasValue);
            var right = AccountPanel(true, $"常連 {regulars} 人　／　客 {guests.Length} 人");
            for (int i = progressOffset; i < Math.Min(staff.Length, progressOffset + 4); i++)
            {
                int index = i;
                var e = staff[i];
                string id = e.character_id;
                records.Employees.TryGetValue(id, out var totals);
                int delta = result?.Visits.Count(v => v.Employee == id && v.Status == VisitStatus.Completed) ?? 0;
                var top = types.OrderByDescending(t => totals != null && totals.Proficiency.TryGetValue(t.interaction_type_id, out int n) ? n : 0).First();
                int count = 0;
                totals?.Proficiency.TryGetValue(top.interaction_type_id, out count);
                string change = morning ? "" : $"（+{delta}）";
                bool trained = opening.Skilled(id, top.interaction_type_id);
                string skill = trained ? "得意　" + top.name : $"{top.name}　{count} / 3";
                var acquired = result == null ? null : types.FirstOrDefault(t => opening.Skilled(id, t.interaction_type_id) &&
                    totals.Proficiency[t.interaction_type_id] - result.Visits.Count(v => v.Employee == id &&
                        v.Satisfaction >= ServiceRecords.SatisfactionThreshold && v.MainInteraction == t.interaction_type_id) < 3);
                Key(left,"StaffDetail"+i,$"{e.name}　経験 {totals?.Completed ?? 0}{change}\n{(acquired != null ? "新しい得意　" + acquired.name : skill)}",
                    .045f,.176f+.179f*(i-progressOffset),.91f,.163f,()=>{staffDetail=index; skillOffset=0;},true,trained);
            }
            Note(left,"担当を選ぶと交流別の習熟を確認できます",.025f,.9f,.95f,.076f,20,true,Pine);
            for (int i = progressOffset; i < Math.Min(guests.Length, progressOffset + 4); i++)
            {
                var g = guests[i];
                string id = g.character_id;
                records.Guests.TryGetValue(id, out var totals);
                int? since = opening.RegularSince(id);
                var row = Area(right,"Customer",.045f,.176f+.179f*(i-progressOffset),.91f,.163f);
                bool fresh = !morning && since == through;
                Fill(row, fresh ? Honey : since.HasValue ? Teal : Faded);
                var color = since.HasValue && !fresh ? Paper : Pine;
                Note(row,g.name,.015f,0,.39f,1,27,true,color);
                string info = since.HasValue ? (fresh ? "この日に常連化" : $"第{since}日から常連") +
                    $"\n希望　{StaffLabel(business.UsesCustomers ? business.PreferredOn(through+1,id) : opening.Preferred(id))}" : $"満足した日　{totals?.SatisfiedDays.Count ?? 0} / 3";
                Note(row,info,.41f,0,.57f,1,23,true,color);
            }
            if (guests.Length <= 3)
            {
                int requests = result?.Visits.Count(v => v.Status == VisitStatus.Completed && v.PreferredEmployee != null)
                    ?? records.PreferenceRequests;
                int met = result?.Visits.Count(v => v.Status == VisitStatus.Completed && v.PreferredEmployee != null &&
                    v.Employee == v.PreferredEmployee) ?? records.PreferencesMet;
                var band = Area(right, "PreferenceCounts", .045f,.727f,.91f,.147f);
                Fill(band, Faded);
                Note(band, $"{(morning ? "累計" : "当日")}　希望どおりの案内　{met} / {requests} 件",.02f,0,.96f,1,23,true,Pine);
            }
            Note(right,morning ? "希望担当は本日の配席で優先" : "成長・希望の変更は翌日から反映",.025f,.9f,.95f,.076f,20,true,Pine);
            Footer(0,"Back",morning ? "準備へ戻る" : PastProgress ? "履歴へ戻る" : "収支へ戻る",()=>page=progressSource);
            int length = Math.Max(staff.Length, guests.Length);
            if (length > 4)
            {
                Footer(1,"PrevGroup","前の一覧",()=>progressOffset-=4,progressOffset>0);
                Footer(2,"NextGroup","次の一覧",()=>progressOffset+=4,progressOffset+4<length);
            }
            if (!morning) ReceiptsKey(3);
        }
    }
}
