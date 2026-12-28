using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;
using UnityEngine;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private BusinessSave business;
        private int chosenDay, slotOffset;
        private FloorPage historySource, receiptSource;
        private string testBusinessRoot;
        private bool verifyEquipmentOnly, verifyPolicyOnly, verifyTrainingOnly, verifyCustomersOnly, verifyCampaignsOnly;

        // Unity has no reference to the WPF assembly. Use the same Debug data directory.
        private static class StudioStorage
        {
            internal static string DataDirectory => Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PromptMatrixStudio", "Debug");
            internal static string ResolveDataFile(string path) => PackageReader.Resolve(path);
        }

        private string BusinessRoot => testBusinessRoot ?? StudioStorage.DataDirectory;
        private void ResumeBusiness(Guid id, bool create = false)
        {
            uint? arrivalSeed = null;
            if (create && !verifyLegacyBusiness)
                arrivalSeed = testBusinessRoot == null ? BitConverter.ToUInt32(id.ToByteArray(), 0) : 42u;
            bool equipment = create && !verifyLegacyBusiness && !verifyPlanOnly && !verifyStaffingOnly;
            bool training = equipment && !verifyEquipmentOnly && !verifyPolicyOnly;
            ICustomerDay Customers() => new CustomerDay(
                standalone.Employees.ToDictionary(e => e.character_id, e => e.feature_ids, StringComparer.Ordinal),
                standalone.Guests.ToDictionary(g => g.character_id, g => g.preferred_feature_ids, StringComparer.Ordinal));
            var profiles = standalone.CaptureProfiles();
            var saved = new BusinessSave(BusinessRoot, StudioStorage.ResolveDataFile, standalone.ManifestFingerprint,
                id, (seed, count, capacity) => standalone.OpenManualFloor(seed, null, count, ServiceMode.Manual, capacity, profiles), create,
                standalone.Guests.Select(g => g.character_id), arrivalSeed, create && !verifyLegacyBusiness && !verifyPlanOnly ? founding : null,
                newEquipment: equipment, newPolicies: equipment && !verifyEquipmentOnly,
                newTraining: training, newCampaigns: training && !verifyTrainingOnly && !verifyCustomersOnly,
                personalityRoster: profiles,
                newPersonality: training && !verifyTrainingOnly && !verifyCustomersOnly && !verifyCampaignsOnly &&
                    standalone.SchemaVersion == PersonalityContract.Schema,
                newGoals: training && !verifyTrainingOnly && !verifyCustomersOnly && !verifyCampaignsOnly,
                customerFactory: !create || (training && !verifyTrainingOnly) ? new Func<ICustomerDay>(Customers) : null);
            business = saved;
            selected = null;
            multi = saved.Floor;
            day = saved.History.Count + (saved.Phase == BusinessPhase.Posted ? 0 : 1);
            seats = saved.Draft != null ? saved.DraftSeats : multi?.SeatCount ?? saved.History.LastOrDefault()?.Seats ?? 4;
            if (saved.UsesStaffing && multi == null) ResetStaffing();
            if (multi != null) openingMode = multi.Mode;
            page = multi == null ? FloorPage.Prepare : multi.Finished ? FloorPage.Ledger : FloorPage.Shop;
        }

        private void StartBusiness(bool buy)
        {
            if (business.UsesEquipment) business.Open(business.Generation, seats, purchases, pendingShifts, allowDebt);
            else if (business.UsesStaffing) business.Open(business.Generation, seats, buy, pendingShifts, allowDebt);
            else business.Open(business.Generation, seats, buy);
            multi = business.Floor;
            page = FloorPage.Shop;
            if (openingMode != ServiceMode.Manual) ResultOf(multi.ChangeMode(multi.Revision, openingMode));
        }

        private void Footer(int slot, string id, string label, Action action, bool enabled = true, bool primary = false)
        {
            Key(multiRoot, id, label, .025f + .24f * slot, .903f, .23f, .081f, action, enabled, primary);
        }

        private void DrawBusiness()
        {
            if (page == FloorPage.Businesses)
            {
                var panel = Sheet("Businesses", .14f, .14f, .72f, .65f);
                Note(panel, "経営を選択", .07f, .03f, .86f, .13f, 38, true, Pine);
                Footer(0, "Exit", "戻る", LeaveMulti);
                Footer(3, "NewBusiness", "新しく始める", BeginRecruit, true, true);
                try
                {
                    var dir = StudioStorage.ResolveDataFile(Path.Combine(BusinessRoot, "Businesses", standalone.ManifestFingerprint));
                    var files = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.business*") : Array.Empty<string>();
                    var ids = files.Where(f => f.EndsWith(".business") || f.EndsWith(".business.bak"))
                        .OrderByDescending(File.GetLastWriteTimeUtc).Select(f => Path.GetFileName(f).Split('.')[0])
                        .Where(s => Guid.TryParseExact(s, "N", out _)).Distinct().ToArray();
                    if (slotOffset >= ids.Length) slotOffset = 0;
                    if (ids.Length == 0) Note(panel, "初期資金 2,500 円で経営を始めます。\n従来の営業記録はそのまま残ります。", .06f, .28f, .88f, .38f, 30);
                    for (int i = slotOffset; i < Math.Min(ids.Length, slotOffset + 4); i++)
                    {
                        string id = ids[i];
                        string path = Path.Combine(dir, id + ".business");
                        var stamp = File.GetLastWriteTime(File.Exists(path) ? path : path + ".bak");
                        Key(panel, "Resume" + (i-slotOffset), $"経営 {id.Substring(0,8)}　　{stamp:yyyy/MM/dd HH:mm}　　続きから",
                            .06f, .19f + .19f*(i-slotOffset), .88f, .155f, () => ResumeBusiness(Guid.Parse(id)));
                    }
                    if (ids.Length > 4) Footer(1, "More", "次の一覧", () => slotOffset = (slotOffset + 4 >= ids.Length ? 0 : slotOffset + 4));
                }
                catch (Exception ex) when (PackageReader.IsDataError(ex)) { multiMessage = ex.Message; }
                return;
            }
            if (page == FloorPage.Recruit) { DrawRecruit(); return; }
            if (page == FloorPage.Retry || business.ReloadRequired)
            {
                Note(Sheet("Retry", .18f, .3f, .64f, .3f), "営業記録を読み直して再開してください。", .05f, .2f, .9f, .6f, 29, true);
                Footer(0, "Exit", "戻る", LeaveMulti);
                Footer(3, "Reload", "再読込", () => ResumeBusiness(business.Id));
                return;
            }
            switch (page)
            {
                case FloorPage.Goals: DrawGoals(); break;
                case FloorPage.Campaign: DrawCampaign(); break;
                case FloorPage.CampaignResult: DailyCampaign(); break;
                case FloorPage.Store: DrawStore(); break;
                case FloorPage.Personnel: DrawPersonnel(); break;
                case FloorPage.Affinity: DrawAffinity(); break;
                case FloorPage.GrowthResult: DrawGrowthResult(); break;
                case FloorPage.OnDuty:
                case FloorPage.StaffResult: DrawStaffResult(); break;
                case FloorPage.Analysis: DrawAnalysis(); break;
                case FloorPage.Prepare:
                case FloorPage.Buy: if (business.UsesStaffing) DrawStaffing(); else Preparation(); break;
                case FloorPage.Summary: Summary(); break;
                case FloorPage.Progress: DrawProgress(); break;
                case FloorPage.History: BusinessHistory(); break;
                case FloorPage.Receipts: BusinessReceipts(); break;
            }
        }

        private void Line(RectTransform panel, int row, string label, string value, bool accent = false)
        {
            var band = Area(panel, "Line" + row, .045f, .19f + row*.15f, .91f, .134f);
            if (accent) Fill(band, Teal);
            else if (row % 2 == 0) Fill(band, Faded);
            Note(band, label, .01f, .05f, .46f, .9f, 24, true, accent ? Paper : Ink);
            Note(band, value, .47f, .05f, .52f, .9f, 29, true, accent ? Honey : Pine);
        }

        private RectTransform AccountPanel(bool right, string title)
        {
            var panel = Sheet(right ? "Right" : "Left", right ? .511f : .035f, .132f, .454f, .673f);
            Note(panel, title, .04f, .02f, .92f, .155f, 35, true, Pine);
            return panel;
        }

        private void HistoryKey(int slot)
        {
            Footer(slot, "History", "営業履歴", () =>
            {
                historySource = page;
                chosenDay = business.History.Count - 1;
                page = FloorPage.History;
            }, business.History.Count > 0);
        }

        private void Preparation()
        {
            bool owned = business.PurchaseDay.HasValue;
            bool confirm = page == FloorPage.Buy;
            var cost = business.Quote(!owned);
            long funds = business.Balance;
            var previous = business.History.LastOrDefault();
            var plan = business.CurrentPlan;
            var left = AccountPanel(false, confirm ? "購入後の資金" : plan == null ? "本日の営業" : "来店予測");
            if (confirm)
            {
                Line(left, 0, "期首資金", $"{funds:N0} 円");
                Line(left, 1, "購入直後", $"{funds-cost.Purchase:N0} 円");
                Line(left, 2, "基本運営費", $"{DailyLedger.BasicCost} 円");
                Line(left, 3, "維持費", $"{cost.Maintenance} 円");
                Line(left, 4, "費用控除後", $"{funds-cost.Total:N0} 円", true);
            }
            else
            {
                if (plan != null) Forecast(left, plan, previous);
                else
                {
                    Line(left, 0, "前日売上", previous == null ? "—" : $"{previous.Sales:N0} 円");
                    Line(left, 1, "前日満員退店", previous == null ? "—" : previous.Count(VisitStatus.Full) + " 人");
                    Line(left, 2, "基本運営費", $"{DailyLedger.BasicCost} 円");
                }
                for (int i = 0; i < 3; i++)
                {
                    int n = i + 2;
                    var mode = (ServiceMode)i;
                    float x = .045f + .31f*i;
                    Key(left, "Seats"+n, n+" 席", x, .651f, .29f, .127f, () => seats = n, true, seats == n);
                    Key(left, "Mode"+mode, ModeName(mode), x, .803f, .29f, .127f, () => openingMode = mode, true, openingMode == mode);
                }
            }
            var right = AccountPanel(true, owned ? "待合　拡張済み" : confirm ? "購入して開店しますか？" : "待合の拡張");
            Line(right, 0, "待合定員", owned ? "3 人" : "2 人 → 3 人");
            Line(right, 1, owned ? "購入日" : "購入費", owned ? $"第{business.PurchaseDay}日" : $"{cost.Purchase} 円");
            Line(right, 2, "維持費", $"{cost.Maintenance} 円 / 日");
            Line(right, 3, "待機猶予", "4 回");
            long missing = cost.Shortfall(funds);
            Line(right, 4, missing > 0 ? "不足額" : "費用控除後", $"{(missing > 0 ? missing : funds-cost.Total):N0} 円", true);
            if (funds < 0 && multiMessage == null) multiMessage = "残高がマイナスです。営業は続けられます。";
            if (confirm)
            {
                Footer(0, "CancelBuy", "取り消す", () => page = FloorPage.Prepare);
                Footer(3, "ConfirmBuy", "購入を確定して開店", () => StartBusiness(true), true, true);
                return;
            }
            Footer(0, "Exit", "中断して戻る", LeaveMulti);
            HistoryKey(1);
            Footer(owned ? 3 : 2, "Open", owned ? "開店" : "購入せず開店", () => StartBusiness(false), true, owned);
            if (!owned) Footer(3, "Buy", "購入して開店", () => page = FloorPage.Buy, missing == 0, true);
        }

        private static string Counts(DailyResult d) =>
            $"接客 {d.Count(VisitStatus.Completed)}件　取消 {d.Count(VisitStatus.Cancelled)}件　満員 {d.Count(VisitStatus.Full)}人　待ち切れ {d.Count(VisitStatus.Timeout)}人　閉店退店 {d.Count(VisitStatus.Closing)}人";

        private void ReceiptsKey(int slot)
        {
            Footer(slot, "Receipts", "伝票を見る", () =>
            {
                receiptSource = page;
                if (page == FloorPage.Summary || (page == FloorPage.Progress && !PastProgress)) chosenDay = business.History.Count - 1;
                page = FloorPage.Receipts;
            });
        }

        private void Summary()
        {
            var d = business.History.Last();
            var left = AccountPanel(false, business.UsesPolicies ? "収支明細　／　"+ServiceLabel(d.Policy) : "収支明細");
            Line(left, 0, "期首資金", $"{d.Opening:N0} 円");
            Line(left, 1, "売上", $"+{d.Sales:N0} 円");
            if (business.UsesStaffing)
            {
                Line(left, 2, business.UsesCampaigns?"基本・設備・集客":business.UsesEquipment?"基本費・設備費":"基本費・待合費", $"−{d.Expenses-d.Costs.Personnel:N0} 円");
                Line(left, 3, "人件費・雇用費", $"−{d.Costs.Personnel:N0} 円");
                if (business.UsesTraining)
                {
                    if(business.UsesCampaigns) Key(left,"CampaignResult",$"集客 {d.Costs.Campaign.Total:N0}円",.657f,.79f,.298f,.134f,()=>page=FloorPage.CampaignResult);
                    Key(left,"StaffResult","勤務と疲労",.045f,.79f,business.UsesCampaigns?.27f:.39f,.134f,()=>{teamOffset=0;page=FloorPage.StaffResult;});
                    int gain=TodayTraining().Count(r=>r.ServiceGain+r.SpeedGain+r.StaminaGain>0);
                    Key(left,"GrowthResult",gain>0?$"能力アップ {gain}人":"育成結果を見る",business.UsesCampaigns?.325f:.45f,.79f,business.UsesCampaigns?.322f:.505f,.134f,
                        ()=>{teamOffset=0;page=FloorPage.GrowthResult;},true,true);
                }
                else Key(left,"StaffResult","勤務結果と疲労を見る",.045f,.79f,.91f,.134f,()=>{teamOffset=0;page=FloorPage.StaffResult;},true,true);
            }
            else
            {
                Line(left, 2, "基本運営費", $"−{DailyLedger.BasicCost} 円");
                Line(left, 3, "維持費", $"−{d.Costs.Maintenance} 円");
                Line(left, 4, "購入費", $"−{d.Costs.Purchase} 円");
            }
            var right = AccountPanel(true, "翌日への繰越");
            Line(right, 0, "純収支", $"{d.Net:+#,0;-#,0;0} 円", true);
            Line(right, 1, "期末資金", $"{d.Closing:N0} 円", true);
            if (business.CurrentPlan != null) ForecastResult(right, d);
            else
            {
                Line(right, 2, "待合定員", d.Costs.Capacity + " 人");
                Note(right, Counts(d).Replace("　満員", "\n満員"), .035f, .655f, .93f, .258f, 24, true);
            }
            if (d.Closing < 0 && multiMessage == null) multiMessage = business.UsesStaffing ? "翌朝に後払いの利用条件を確認してください。" : "残高がマイナスです。翌日も営業できます。";
            if (business.UsesPolicies && multiMessage==null && business.Notice==null)
            {
                var done=d.Visits.Where(v=>v.Status==VisitStatus.Completed).ToArray();
                string average=done.Length==0 ? "—" : $"{(double)d.Sales/done.Length:N0} 円";
                string score=done.Average(v=>v.Satisfaction)?.ToString("0.0") ?? "—";
                var strip=Area(multiRoot,"PolicyResult",.025f,.819f,.95f,.059f);
                Fill(strip,Pine);
                if(business.UsesGoals) GoalSettlementLink(strip,d,average,score);
                else Note(strip,$"本日の接客　{ServiceLabel(d.Policy)}　　完了 {done.Length}／{d.Visits.Count} 件　　客単価 {average}　　平均満足度 {score}",
                    .005f,0,.76f,1,22,true,Paper);
                Key(strip,"ComparePolicies","方針別に比較",.77f,.03f,.22f,.94f,()=>{BeginAnalysis();analysisTab=7;});
            }
            Footer(0, "Exit", "営業を終える", LeaveMulti);
            ReceiptsKey(1);
            HistoryKey(2);
            Footer(3, "NextDay", "翌日の準備へ", () =>
            {
                business.PrepareNext(business.Generation);
                seats = multi.SeatCount;
                openingMode = multi.Mode;
                multi = null;
                selected = null;
                day++;
                if (business.UsesStaffing) ResetStaffing();
                page = FloorPage.Prepare;
            }, true, true);
        }

        private void BusinessHistory()
        {
            var all = business.History;
            var d = all[chosenDay];
            var panel = Sheet("HistoryPanel", .045f, .115f, .91f, .704f);
            Note(panel, $"{all.Count} 日間　　売上 {all.Sum(x=>x.Sales):N0} 円　　支出 {all.Sum(x=>x.Expenses):N0} 円　　純収支 {all.Sum(x=>x.Net):N0} 円",
                .02f, .015f, .96f, .12f, 30, true, Pine);
            void Row(int index, params string[] cells)
            {
                var line = Area(panel, "Row", .03f, .15f + index*.122f, .94f, .112f);
                Fill(line, index == 0 ? Pine : Faded);
                for (int i = 0; i < cells.Length; i++)
                    Note(line, cells[i], i*.2f, 0, .2f, 1, 25, true, index == 0 ? Paper : Ink);
            }
            Row(0, "営業日", "売上（円）", "支出（円）", "純収支（円）", "期末資金（円）");
            int offset = chosenDay / 3 * 3;
            for (int i = offset; i < Math.Min(offset + 3, all.Count); i++)
            {
                int n = i;
                var r = all[i];
                Row(i-offset+1, "", $"{r.Sales:N0}", $"{r.Expenses:N0}", $"{r.Net:+#,0;-#,0;0}", $"{r.Closing:N0}");
                Key(panel, "Day"+r.Day, $"第{r.Day}日", .03f, .272f + (i-offset)*.122f, .188f, .112f,
                    () => chosenDay = n, true, chosenDay == n);
            }
            string diff = chosenDay == 0 ? "—" : (d.Net-all[chosenDay-1].Net).ToString("+#,0;-#,0;0")+" 円";
            Note(panel, $"第{d.Day}日　純収支の前日差 {diff}　　待合 {d.Costs.Capacity} 人　　購入 {d.Costs.Purchase} 円　維持 {d.Costs.Maintenance} 円",
                .02f, .65f, .96f, .14f, 24, true, Pine);
            Note(panel, Counts(d), .02f, .8f, .96f, .14f, 24, true);
            Footer(0, "Back", "戻る", () => page = historySource);
            Footer(1, "Older", "前の3日", () => chosenDay = offset - 1, offset > 0);
            Footer(2, "Newer", "次の3日", () => chosenDay = offset + 3, offset + 3 < all.Count);
            ReceiptsKey(3);
        }

        private void BusinessReceipts()
        {
            var d = business.History[chosenDay];
            if (business.CurrentPlan != null) { PlannedReceipts(d); return; }
            var panel = Sheet("ReceiptsPanel", .1f, .12f, .8f, .69f);
            Note(panel, $"第{d.Day}日　　{d.Seats} 席　　売上 {d.Sales:N0} 円", .04f, .015f, .92f, .12f, 32, true, Pine);
            for (int i = 0; i < d.Visits.Count; i++)
            {
                var v = d.Visits[i];
                var row = Area(panel, "Visit", .045f, .15f + .102f*i, .91f, .093f);
                if (i%2 == 0) Fill(row, Faded);
                string status = v.Status switch
                {
                    VisitStatus.Completed => "接客完了", VisitStatus.Cancelled => "取消",
                    VisitStatus.Full => "満員", VisitStatus.Timeout => "待ち切れ", _ => "閉店退店"
                };
                Note(row, $"客{i+1:00}　{standalone.Guests.First(g => g.character_id == v.Guest).name}", .02f, 0, .36f, 1, 23);
                if (v.Employee != null && business.RuleVersion >= OpeningConditions.Regulars)
                {
                    string detail = v.Fallback == PreferenceFallback.None ? ReasonText(v.Reason) : FallbackText(v.Fallback);
                    Note(row, $"{StaffLabel(v.Employee)}　{(v.Satisfaction.HasValue ? v.Satisfaction + "点" : status)}\n{detail}",
                        .36f, 0, .37f, 1, 20, true);
                }
                else Note(row, status, .39f, 0, .3f, 1, 23, true);
                Note(row, v.Paid.HasValue ? $"{v.Paid:N0} 円" : "—", .7f, 0, .28f, 1, 24, true, Pine);
            }
            Footer(0, "Back", "戻る", () => page = receiptSource);
        }
    }
}
