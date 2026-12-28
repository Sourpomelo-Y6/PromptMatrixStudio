using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;
using UnityEngine;
using UnityEngine.UI;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private enum FloorPage { Setup, Shop, Assign, Detail, Switch, End, Ledger, Businesses, Prepare, Buy, Summary, History, Receipts, Retry, Progress, Analysis, Recruit, Personnel, StaffResult, OnDuty, Store, GrowthResult, Affinity, Campaign, CampaignResult, Goals }
        private ManualFloor multi;
        private FloorPage page;
        private RectTransform multiRoot;
        private readonly List<GameObject> covered = new List<GameObject>();
        private readonly Dictionary<string, Texture2D> floorArt = new Dictionary<string, Texture2D>();
        private int day, seats, employeeIndex, typeIndex, seatNumber, historyIndex, frame;
        private FloorVisit selected;
        private ServiceMode openingMode;
        private float nextTick;
        private string multiMessage;
        private static readonly Color Teal = new Color32(13, 82, 75, 255);
        private static readonly Color Honey = new Color32(255, 198, 103, 255);
        private static readonly Color Faded = new Color32(215, 217, 198, 255);
        private string DayRoot(int n) => n == 1 ? serviceSaveRoot :
            Path.Combine(serviceSaveRoot, "Days", n.ToString("D4"));
        private static string ModeName(ServiceMode mode) => mode == ServiceMode.Manual ? "手動" :
            mode == ServiceMode.SemiAutomatic ? "半自動" : "自動";
        private string EmployeeName(string id) => standalone.Employees.Single(e => e.character_id == id).name;
        private string GuestName(FloorVisit v) => $"客{v.Number:00}  " +
            standalone.Guests.First(g => g.character_id == v.Guest).name;
        private bool IsManual(FloorVisit v) => multi.Mode == ServiceMode.Manual || v.Intervening;
        private string ChoiceName(FloorVisit v) => v.Switching ? "切替　" + standalone.ById(v.Reservation).name :
            standalone.ById(v.Session.InteractionId).actions.First(a => a.id == v.Reservation).name;

        private void EnterMulti(bool management)
        {
            foreach (Transform child in transformCanvas)
                if (child.gameObject.activeSelf) { covered.Add(child.gameObject); child.gameObject.SetActive(false); }
            day = 1;
            seats = 2;
            openingMode = ServiceMode.SemiAutomatic;
            multiMessage = null;
            if (management)
            {
                page = FloorPage.Businesses;
                DrawMulti();
                return;
            }
            try { LoadDay(); }
            catch (Exception ex) when (PackageReader.IsDataError(ex)) { multiMessage = ex.Message; }
            DrawMulti();
        }

        private bool SavedDay(int n)
        {
            var store = new FloorStorage(PackageReader.Resolve(DayRoot(n)), standalone.ManifestFingerprint);
            return File.Exists(store.PathName) || File.Exists(store.Mirror) || File.Exists(store.PathName + ".lock");
        }

        private void LoadDay()
        {
            selected = null;
            multi = null;
            page = FloorPage.Setup;
            while (SavedDay(day + 1)) day++;
            if (SavedDay(day)) OpenDay();
        }

        private void OpenDay()
        {
            multi = standalone.OpenManualFloor(2, DayRoot(day), seats, openingMode);
            page = multi.Finished ? FloorPage.Ledger : FloorPage.Shop;
            if (!multi.Finished && multi.Generation > 0 && multi.Time > 0)
                multiMessage = "保存した営業を再開しました。未確定の予約は再入力してください。";
        }

        private readonly HashSet<string> usedArt = new HashSet<string>();
        private Texture2D MultiArt(string path)
        {
            usedArt.Add(path);
            if (!floorArt.TryGetValue(path, out var image))
            {
                image = PackageReader.ReadImage(path);
                floorArt.Add(path, image);
            }
            return image;
        }

        private void ReleaseMultiArt()
        {
            foreach (var texture in floorArt.Values) PackageReader.ReleaseImage(texture);
            floorArt.Clear();
        }

        private void LeaveMulti()
        {
            multi?.Pause();
            business = null;
            multi = null;
            multiRoot.gameObject.SetActive(false);
            Destroy(multiRoot.gameObject);
            multiRoot = null;
            ReleaseMultiArt();
            foreach (var item in covered) if (item != null) item.SetActive(true);
            covered.Clear();
        }

        private void UpdateMulti()
        {
            if (multi == null || !multi.Running || Time.unscaledTime < nextTick) return;
            multi.Pump();
            if (multi.Finished) page = FloorPage.Ledger;
            DrawMulti();
        }

        private RectTransform Sheet(string name, float x, float y, float w, float h)
        {
            var panel = Area(multiRoot, name, x, y, w, h);
            Fill(panel, Paper);
            Rim(panel, Brass, 3);
            return panel;
        }

        private Text Note(Transform parent, string text, float x, float y, float w, float h,
            int size = 25, bool strong = false, Color? color = null)
        {
            return Caption(Area(parent, "Note", x, y, w, h), text, size, color ?? Ink, strong);
        }

        private void Key(Transform parent, string name, string text, float x, float y, float w, float h,
            Action click, bool enabled = true, bool primary = false)
        {
            var rect = Area(parent, name, x, y, w, h);
            Sign(rect, text, !enabled ? Faded : primary ? Pine : Paper, () =>
            {
                multiMessage = null;
                try { click(); }
                catch (Exception ex) when (PackageReader.IsDataError(ex)) { multiMessage = ex.Message; }
                if (multiRoot != null) DrawMulti();
            }, false);
            rect.GetComponent<Button>().interactable = enabled;
        }

        private void ResultOf(bool ok)
        {
            if (!ok) multiMessage = multi.Error ?? "操作できません。席と予約を確認してください。";
        }

        private void DrawMulti()
        {
            if (multiRoot != null)
            {
                multiRoot.gameObject.SetActive(false);
                Destroy(multiRoot.gameObject);
            }
            // A package can contain hundreds of full-size images. Retain only the visible set.
            var previousArt = floorArt.Keys.ToArray();
            usedArt.Clear();
            multiRoot = Area(transformCanvas, "Multi", 0, 0, 1, 1);
            Fill(multiRoot, Pine);
            var scene = Area(multiRoot, "Cafe", 0, .091f, 1, .793f);
            var cafe = scene.gameObject.AddComponent<RawImage>();
            cafe.texture = Resources.Load<Texture2D>("Store/Cafe");
            cafe.color = new Color(.83f, .81f, .75f);
            Fill(Area(multiRoot, "Line", 0, .086f, 1, .005f), Brass);
            Fill(Area(multiRoot, "Line", 0, .884f, 1, .005f), Brass);
            if (business != null && page == FloorPage.Ledger && multi.Finished)
            {
                try { business.Close(business.Generation); page = FloorPage.Summary; }
                catch (Exception e) when (PackageReader.IsDataError(e)) { page = FloorPage.Retry; multiMessage = e.Message; }
            }
            string heading = page switch
            {
                FloorPage.Recruit => "初期メンバー", FloorPage.Personnel => "人員管理",
                FloorPage.Goals => "経営目標", FloorPage.Campaign => "集客設定", FloorPage.CampaignResult => "集客結果",
                FloorPage.Affinity => "相性・指名",
                FloorPage.GrowthResult => "本日の育成", FloorPage.Store => "店舗管理", FloorPage.StaffResult => "勤務結果", FloorPage.OnDuty => "勤務状況",
                FloorPage.Businesses => "継続経営", FloorPage.Prepare => "開店準備", FloorPage.Buy => "購入確認",
                FloorPage.Summary => "閉店収支", FloorPage.History => "営業履歴", FloorPage.Receipts => "来店別伝票",
                FloorPage.Analysis => "期間分析", FloorPage.Retry => "確定待ち", FloorPage.Progress => "成長・常連",
                FloorPage.Setup => "営業準備", FloorPage.Assign => "配席", FloorPage.Ledger => "営業結果",
                FloorPage.Shop => business?.UsesPolicies==true ? "店内　"+ServiceLabel(multi.Policy) : "店内", FloorPage.Switch => "交流の切り替え", FloorPage.End => "終了確認",
                _ => selected.Intervening ? $"席{selected.Seat}　手動介入" : $"席{selected.Seat}　接客詳細"
            };
            bool customerLink = business?.UsesCustomers == true && (page == FloorPage.Prepare || page == FloorPage.Summary);
            if (customerLink) heading = $"第{day}日　" + heading;
            Note(multiRoot, heading, .012f, .008f, .22f, .068f, 36, true, Paper);
            bool browsing = page == FloorPage.History || page == FloorPage.Receipts || PastProgress;
            bool showProgress = business?.RuleVersion >= OpeningConditions.Regulars &&
                (page == FloorPage.Prepare || page == FloorPage.Summary || page == FloorPage.History);
            if (showProgress) ProgressKey();
            bool analyze = showProgress && business.CurrentPlan != null && business.History.Count > 0;
            if (analyze) Key(multiRoot, "Analyze", "期間分析", .595f, .009f, .137f, .068f, BeginAnalysis);
            string context = page == FloorPage.Analysis ? $"第{business.History.Count}日まで" : browsing ? $"第{chosenDay+1}日　閲覧中" : page == FloorPage.Businesses ?
                "経営一覧" : $"第{day}日　{ModeName(multi?.Mode ?? openingMode)}";
            if (customerLink) CustomerLink();
            else Note(multiRoot, context, .24f, .01f, .18f, .064f, 26, true, Brass);
            if (business != null && (int)page >= (int)FloorPage.Prepare)
            {
                if (customerLink && business.UsesGoals)
                {
                    Key(multiRoot,"Goals","経営目標",.741f,.009f,.123f,.068f,()=>OpenGoals(0));
                    Note(multiRoot,$"{business.Balance:N0} 円",.867f,.009f,.13f,.068f,25,true,Paper);
                }
                else if (page == FloorPage.Goals)
                    Note(multiRoot,$"称号　{GoalTitle()}　　　資金 {business.Balance:N0} 円",.43f,.01f,.56f,.064f,25,true,Paper);
                else if (analyze || page == FloorPage.Analysis)
                    Note(multiRoot, $"{(page == FloorPage.Prepare ? "期首" : "期末")}資金 {(browsing ? business.History[chosenDay].Closing : business.Balance):N0} 円",
                        .738f, .01f, .25f, .064f, 25, true, Paper);
                else Note(multiRoot, $"経営 {business.Id.ToString("N").Substring(0, 8)}　　{(browsing || page == FloorPage.CampaignResult || page == FloorPage.Summary || (page == FloorPage.Affinity && affinitySource == FloorPage.Summary) || page == FloorPage.GrowthResult || page == FloorPage.StaffResult || (page == FloorPage.Progress && progressSource == FloorPage.Summary) ? "期末" : "期首")}資金 {(browsing ? business.History[chosenDay].Closing : business.Balance):N0} 円", showProgress ? .59f : .515f, .01f, showProgress ? .4f : .47f, .064f, 25, true, Paper);
            }
            else if (multi != null)
            {
                Note(multiRoot, $"営業時計　{multi.Time} / {multi.ClosingTime}", .424f, .01f, .216f, .064f, 27, true, Paper);
                var state = Area(multiRoot, "State", .655f, .016f, .14f, .054f);
                Fill(state, Honey);
                Note(state, multi.Finished ? "閉店" : multi.Closed ? "受付終了" :
                    multi.Running ? "進行中" : page == FloorPage.Detail ? "全席停止中" : "一時停止", 0, 0, 1, 1, 24, true);
                Note(multiRoot, $"売上　{multi.Sales:N0} 円", .8f, .01f, .19f, .064f, 28, true, Paper);
            }
            switch (page)
            {
                case FloorPage.Setup: SetupDay(); break;
                case FloorPage.Shop: Shop(); break;
                case FloorPage.Assign: Assignment(); break;
                case FloorPage.Ledger: Ledger(); break;
                default:
                    if ((int)page >= (int)FloorPage.Businesses) DrawBusiness();
                    else Detail();
                    break;
            }
            string alert = multi?.Error ?? multiMessage ?? business?.Notice ?? multi?.RecoveryNotice;
            if (!string.IsNullOrEmpty(alert))
            {
                var banner = Area(multiRoot, "Hint", .025f, .826f, .95f, .054f);
                Fill(banner, Honey);
                Note(banner, alert, .01f, 0, .98f, 1, 21, true);
            }
            foreach (var key in previousArt.Where(k => !usedArt.Contains(k)))
            {
                PackageReader.ReleaseImage(floorArt[key]);
                floorArt.Remove(key);
            }
            nextTick = Time.unscaledTime + 1.25f;
        }

        private void SetupDay()
        {
            var p = Sheet("Setup", .15f, .17f, .7f, .61f);
            Note(p, "本日の営業", .08f, .05f, .84f, .14f, 40, true, Pine);
            Note(p, $"担当 {standalone.Employees.Length}人　／　待機 2人まで　／　営業時間 20回", .03f, .19f, .94f, .1f);
            for (int i = 0; i < 3; i++)
            {
                int n = i + 2;
                var m = (ServiceMode)i;
                float x = .05f + .31f*i;
                Key(p, "Seats" + n, n + " 席", x, .34f, .28f, .17f, () => seats = n, true, seats == n);
                Key(p, "Mode" + m, ModeName(m), x, .56f, .28f, .17f, () => openingMode = m, true, openingMode == m);
            }
            Note(p, openingMode == ServiceMode.Manual ? "配席と各席の行動を選び、結果を読んで精算します。" :
                openingMode == ServiceMode.SemiAutomatic ? "配席は手動。接客は自動で進み、好きな席を操作できます。" :
                "配席から精算まで自動。途中で席を選んで操作できます。", .04f, .76f, .92f, .2f, 23);
            Key(multiRoot, "Exit", "戻る", .025f, .901f, .22f, .085f, LeaveMulti);
            Key(multiRoot, "StartDay", "営業を始める", .675f, .901f, .30f, .085f, OpenDay);
        }

        private void ShowVisit(FloorVisit v)
        {
            multi.Pause();
            selected = v;
            historyIndex = Math.Max(0, v.History.Count - 1);
            frame = 0;
            page = FloorPage.Detail;
        }

        private void BeginAssignment(FloorVisit guest, int number = 0)
        {
            multi.Pause();
            selected = guest;
            seatNumber = number > 0 ? number : FreeSeats().First();
            employeeIndex = Array.FindIndex(standalone.Employees, e => Available(e.character_id));
            typeIndex = 0;
            if (multi.RegularsEnabled)
            {
                var pick = multi.Recommend(guest.Id);
                if (pick != null)
                {
                    employeeIndex = Array.FindIndex(standalone.Employees, e => e.character_id == pick.Employee);
                    typeIndex = Array.FindIndex(standalone.Interactions, t => t.interaction_type_id == pick.Initial);
                }
            }
            page = FloorPage.Assign;
        }

        private IEnumerable<int> FreeSeats() => Enumerable.Range(1, multi.SeatCount)
            .Where(i => multi.Occupied.All(v => v.Seat != i));
        private bool Available(string id) => multi.Occupied.All(v => v.Employee != id) &&
            (multi.Schedule == null || (multi.Schedule.Shifts.TryGetValue(id, out var shift) &&
                shift.StatusAt(multi.Time) == ShiftStatus.Available));

        private string VisitState(FloorVisit v) => v.Phase switch
        {
            PlayPhaseV3.Finished => "精算待ち", PlayPhaseV3.Unread => "未読結果",
            _ => !IsManual(v) ? "自動接客中" : v.Reservation == null ? "行動待ち" : "予約済み"
        };

        private void Shop()
        {
            int count = multi.SeatCount;
            for (int i = 0; i < count; i++)
            {
                int n = i + 1;
                var v = multi.Occupied.FirstOrDefault(x => x.Seat == n);
                bool wide = count == 5 && i >= 3;
                var p = count == 5
                    ? Sheet("Seat" + n, .025f + (wide ? .326f*(i-3) : .217f*i), wide ? .48f : .12f,
                        wide ? .307f : .204f, .333f)
                    : Sheet("Seat" + n, .025f + .326f*(i%2), .12f + .36f*(i/2), .307f, count == 2 ? .693f : .333f);
                bool tall = count == 2;
                Note(p, $"席 {n}", .04f, .045f, .24f, .16f, 32, true, Pine);
                var badge = Area(p, "Badge", .43f, .052f, .52f, tall ? .10f : .15f);
                Fill(badge, v == null ? Faded : IsManual(v) ? Honey : Teal);
                Note(badge, v == null ? "空席" : multi.Schedule != null && multi.Schedule.Shifts[v.Employee].StatusAt(multi.Time)==ShiftStatus.Ended ? "延長中" : VisitState(v), 0, 0, 1, 1, 23, true, v != null && !IsManual(v) ? Paper : Ink);
                if (v == null)
                {
                    FitArtwork(Area(p,"Table", .17f, .23f, .66f, .45f), Resources.Load<Texture2D>("Store/Table"));
                    Key(p, "Assign" + n, "この席に配席", .07f, .72f, .86f, .235f, () => BeginAssignment(multi.Queue.First(), n), multi.CanSeat);
                    continue;
                }
                var id = v.Session.InteractionId;
                var path = v.History.LastOrDefault()?.Action?.Asset.ImagePath ?? standalone.FloorFrames(v.Employee, id, id).Last().Path;
                try
                {
                    if (path != null)
                    {
                        var art = Area(p, "Thumbnail", .04f, .247f, .285f, .37f);
                        Fill(art, Ink);
                        FitArtwork(Area(art, "Inset", .02f, .02f, .96f, .96f), MultiArt(path));
                    }
                }
                catch (Exception ex) when (PackageReader.IsDataError(ex)) { multiMessage = ex.Message; multi.Pause(); }
                float x = path == null ? .035f : .34f;
                Note(p, EmployeeName(v.Employee) + " ／ " + GuestName(v), x, .22f, .97f-x, .15f, 24, true);
                string activity = v.Reservation == null ? standalone.ById(id).name : "予約　" + ChoiceName(v);
                if (business?.UsesCustomers == true)
                    activity = StarsLabel(v.Employee, v.Guest) + (v.Advice?.PreferredEmployee == null ? " " :
                        v.Advice.PreferredEmployee == v.Employee ? " 指名 " : " 代替 ") + activity;
                Note(p, activity,
                    x, .37f, .97f-x, .14f, 21);
                Note(p, count==5 && !wide ? $"{v.State.Turns}/10手　体力{v.State.Stamina}" :
                    $"{v.State.Turns} / 10 手　体力 {v.State.Stamina} / 17", x, .52f, .97f-x, .13f, 21, true, Pine);
                Fill(Area(p, "Track", .09f, .66f, .82f, .021f), Faded);
                Fill(Area(p, "Energy", .09f, .66f, .82f*v.State.Stamina/17, .021f), Teal);
                Key(p, "Visit" + n, IsManual(v) ? "席" + n + "を操作" : "詳細・手動介入", .07f, .72f, .86f, .235f,
                    () => ShowVisit(v), true, IsManual(v));
            }
            var q = Sheet("Queue", .68f, .12f, .295f, .693f);
            Note(q, business?.UsesEquipment==true ? $"待合 {multi.Queue.Count()}/{multi.WaitingCapacity}　猶予 {multi.WaitingPatience}" : $"待機列　{multi.Queue.Count()} / {multi.WaitingCapacity}", .03f, .025f, .94f, .11f, 31, true, Pine);
            int j = 0;
            foreach (var v in multi.Queue)
            {
                float y = .135f + .095f*j++;
                var row = Area(q, "Guest", .05f, y, .9f, .089f);
                Fill(row, multi.Remaining(v) == 1 ? Honey : Faded);
                Note(row, $"{GuestName(v)}　残り {multi.Remaining(v)}", .03f, .04f, .94f, .92f, 23, true);
            }
            if (j == 0) Note(q, "待機客はいません", .05f, .18f, .9f, .13f, 23);
            if (multi.Queue.Any(v => multi.Remaining(v) == 1))
                Note(q, "残り1の客は未配席なら次で退店", .02f, .425f, .96f, .055f, 18, true, new Color32(141,51,20,255));
            var due = multi.Occupied.FirstOrDefault(v => v.Phase != PlayPhaseV3.Ready);
            var waiting = multi.Occupied.FirstOrDefault(v => IsManual(v) && v.Reservation == null);
            string reason = due != null ? $"席{due.Seat}　{VisitState(due)}" : multi.CanSeat ? "配席待ち" :
                waiting != null ? $"席{waiting.Seat}　行動待ち" : multi.Running ? "自動進行中" :
                multi.Closed ? "残る接客を続けます" : "進行できます";
            Note(q, reason, .035f, .488f, .93f, .10f, 26, true, Pine);
            Key(q, "Cycle", "営業モード　" + ModeName(multi.Mode) + "  ▶", .05f, .61f, .90f, .14f,
                () => ResultOf(multi.ChangeMode(multi.Revision, (ServiceMode)(((int)multi.Mode+1)%3))),
                !multi.Running && multi.Occupied.All(v => v.Phase == PlayPhaseV3.Ready && v.Reservation == null));
            Key(q, "Ledger", $"営業履歴　{multi.Completed} 件", .05f, .79f, .90f, .15f, () => { multi.Pause(); page = FloorPage.Ledger; });
            Key(multiRoot, "Exit", "中断して戻る", .025f, .901f, .19f, .085f, LeaveMulti);
            if (business != null && multi.Error == null && multiMessage == null && business.Notice == null)
            {
                Fill(Area(multiRoot, "Forecast", .025f, .822f, .95f, .06f), Pine);
                Note(multiRoot, $"期首 {business.Balance:N0} 円　　確定売上 {multi.Sales:N0} 円　　支出 {business.CurrentCosts.Total:N0} 円　　見込残高 {business.Balance + multi.Sales - business.CurrentCosts.Total:N0} 円", multi.Schedule == null ? .1f : .16f, .825f, .8f, .055f, 23, true, Paper);
            }
            if (multi.Schedule != null)
                Key(multiRoot,"Duty","勤務状況",.025f,.827f,.13f,.05f,()=>{multi.Pause(); teamOffset=0; page=FloorPage.OnDuty;});
            if (multi.ReloadRequired)
            {
                Key(multiRoot, "Reload", "保存を読み直す", .55f, .901f, .425f, .085f, () => { if (business == null) LoadDay(); else ResumeBusiness(business.Id); });
                return;
            }
            if (multi.Running)
                Key(multiRoot, "Pause", "進行を止める", .58f, .901f, .395f, .085f, multi.Pause);
            else
            {
                if (multi.CanSeat)
                    Key(multiRoot, "Assign", "配席する", .235f, .901f, .26f, .085f, () => BeginAssignment(multi.Queue.First()));
                else if (due != null || waiting != null)
                    Key(multiRoot, "NextVisit", reason, .235f, .901f, .26f, .085f, () => ShowVisit(due ?? waiting));
                else if (multi.Mode != ServiceMode.Manual)
                    Key(multiRoot, "Run", "連続進行", .235f, .901f, .26f, .085f, () => ResultOf(multi.Run(multi.Revision)),
                        !multi.Occupied.Any(IsManual));
                Key(multiRoot, "Step", multi.CanSeat ? "今回は配席せず進める" : "全席を1回進める",
                    .52f, .901f, .455f, .085f, () =>
                    {
                        ResultOf(multi.Advance(multi.Revision, multi.CanSeat));
                        if (multi.Finished) page = FloorPage.Ledger;
                    }, due == null && waiting == null);
            }
        }
        private void Assignment()
        {
            var left = Sheet("Guests", .025f, .145f, .286f, .65f);
            var center = Sheet("Employees", .33f, .145f, .35f, .65f);
            var right = Sheet("Destination", .699f, .145f, .276f, .65f);
            Note(left, "待機客", .03f, .04f, .94f, .12f, 32, true, Pine);
            int j = 0;
            foreach (var v in multi.Queue)
                Key(left, "Guest" + v.Number, GuestName(v) + $"\n残り {multi.Remaining(v)} 回", .055f, .17f + j++*.17f,
                    .89f, .16f, () =>
                      {
                          selected = v;
                          if (!multi.RegularsEnabled) return;
                          var pick = multi.Recommend(v.Id, standalone.Interactions[typeIndex].interaction_type_id);
                          if (pick != null) employeeIndex = Array.FindIndex(standalone.Employees, e => e.character_id == pick.Employee);
                      }, true, selected == v);
            var type = standalone.Interactions[typeIndex];
            var advice = multi.RegularsEnabled ? multi.Recommend(selected.Id, type.interaction_type_id) : null;
            if (multi.RegularsEnabled)
            {
                var preferred = multi.Opening.Preferred(selected.Guest);
                string hint = preferred == null ? "希望なし" : "常連　" + StaffLabel(preferred) + "を希望";
                string detail = advice == null ? "この交流は対応不可" :
                    advice.Fallback != PreferenceFallback.None ? FallbackText(advice.Fallback) :
                    advice.Reason == RecommendationReason.RegularPreference ? "希望の担当で案内可能" : ReasonText(advice.Reason);
                Note(left, hint + "\n" + detail, .04f, .69f, .92f, .23f, 23, true, Pine);
            }
            else Note(left, "配席だけでは時計も\n体力も進みません。", .04f, .69f, .92f, .23f, 22);
            if (business?.UsesCustomers == true)
                Note(center,"担当　／　前日までの完了件数",.04f,.04f,.92f,.12f,25,true,Pine);
            else Note(center, "担当", .04f, .04f, .92f, .12f, 32, true, Pine);
            var staff = standalone.Employees;
            var guest = standalone.Guests.First(g => g.character_id == selected.Guest);
            int offset = employeeIndex / 4 * 4;
            for (int i = offset; i < Math.Min(offset+4, staff.Length); i++)
            {
                int index = i;
                var e = staff[i];
                var used = multi.Occupied.FirstOrDefault(v => v.Employee == e.character_id);
                string match = used != null ? $"席{used.Seat}で接客中" :
                    e.feature_ids.Intersect(guest.preferred_feature_ids).Any() ? "相性一致" : "担当可能";
                if (advice?.Employee == e.character_id) match = "おすすめ";
                else if (used == null && multi.RegularsEnabled && multi.Opening.Skilled(e.character_id, type.interaction_type_id)) match = "得意";
                if (multi.Schedule != null && !Available(e.character_id)) match = DutyLabel(e.character_id);
                if (business?.UsesCustomers == true)
                {
                    if (used == null && Available(e.character_id) && advice?.Employee != e.character_id)
                        match = multi.Opening.Skilled(e.character_id, type.interaction_type_id) ? "得意" : "";
                    if (multi.Opening.Preferred(selected.Guest) == e.character_id) match = "指名 " + match;
                    match = StarsLabel(e.character_id, selected.Guest) + $"　{business.Customers.Completed(e.character_id)}件　" + match;
                }
                Key(center, "Employee" + index, e.name + "　" + match, .045f, .18f + .167f*(i-offset), .91f, .147f,
                    () => employeeIndex = index, Available(e.character_id), index == employeeIndex);
            }
            if (staff.Length > 4)
                Key(center, "NextStaff", "次の担当一覧", .1f, .855f, .8f, .115f,
                    () => employeeIndex = offset+4 < staff.Length ? offset+4 : 0);
            Note(right, "空席", .04f, .04f, .92f, .12f, 32, true, Pine);
            var free = FreeSeats().ToArray();
            Key(right, "SeatNext", $"席 {seatNumber}" + (free.Length > 1 ? "  ▶" : ""), .065f, .185f, .87f, .16f,
                () => seatNumber = free[(Array.IndexOf(free,seatNumber)+1)%free.Length], free.Length > 1, true);
            if (business?.UsesCustomers == true)
                Note(right, AffinityDetail(staff[employeeIndex].character_id, guest), .035f,.36f,.93f,.225f,22,true,Pine);
            else FitArtwork(Area(right, "Table", .15f, .36f, .7f, .225f), Resources.Load<Texture2D>("Store/Table"));
            Note(right, "最初の交流", .03f, .60f, .94f, .1f, 24, true);
            Key(right, "NextType", type.name + "  ▶", .045f, .72f, .91f, .215f,
                () => typeIndex = (typeIndex+1)%standalone.Interactions.Length);
            BackShop();
            Key(multiRoot, "CommitSeat", multi.RegularsEnabled ? $"席{seatNumber}　{staff[employeeIndex].name}で案内" : $"席{seatNumber} に配席", .58f, .901f, .395f, .085f, () =>
            {
                if (multi.Seat(multi.Revision, selected.Id, seatNumber, staff[employeeIndex].character_id, type.interaction_type_id))
                    page = FloorPage.Shop;
                else ResultOf(false);
            }, Available(staff[employeeIndex].character_id) && (!multi.RegularsEnabled || advice != null));
        }

        private void BackShop()
        {
            Key(multiRoot, "Shop", multi.Finished ? "営業結果へ" : "店内へ", .025f, .901f, .21f, .085f,
                () => page = multi.Finished ? FloorPage.Ledger : FloorPage.Shop);
        }

        private void Ledger()
        {
            var p = Sheet("Daily", .115f, .12f, .77f, .686f);
            Note(p, $"本日の売上　{multi.Sales:N0} 円", .04f, .025f, .92f, .115f, 41, true, Pine);
            int Count(VisitStatus status) => multi.Visits.Count(v => v.Status == status);
            Note(p, $"接客完了 {multi.Completed}件　 取消 {Count(VisitStatus.Cancelled)}件　 時間切れ {Count(VisitStatus.Timeout)}件　 " +
                $"満員 {Count(VisitStatus.Full)}件　 閉店退店 {Count(VisitStatus.Closing)}件", .025f, .14f, .95f, .088f, 22, true);
            var rows = multi.Visits.Where(v => v.Paid.HasValue).ToArray();
            if (rows.Length == 0) Note(p, "精算済みの接客はありません", .1f, .35f, .8f, .2f);
            for (int i = 0; i < rows.Length; i++)
            {
                var v = rows[i];
                var row = Area(p, "Receipt", .035f, .242f + .092f*i, .93f, .085f);
                Fill(row, i%2 == 0 ? Faded : new Color32(246,227,187,255));
                Note(row, $"席{v.Seat}　{EmployeeName(v.Employee)}", .01f, 0, .23f, 1, 21, true);
                Note(row, GuestName(v), .25f, 0, .22f, 1, 21);
                Note(row, v.Status == VisitStatus.Cancelled ? "取消" : $"満足度 {v.Score.Total}　 {v.Paid:N0}円", .47f, 0, .32f, 1, 21, true, Pine);
                Key(row, "Receipt" + v.Number, "履歴", .805f, .01f, .185f, .98f, () => ShowVisit(v), true, true);
            }
            if (!multi.Finished) BackShop();
            else
            {
                Key(multiRoot, "Exit", "営業を終える", .025f, .901f, .32f, .085f, LeaveMulti);
                Key(multiRoot, "NextDay", "次の営業を準備", .65f, .901f, .325f, .085f, () =>
                {
                    seats = multi.SeatCount;
                    openingMode = multi.Mode;
                    day++;
                    LoadDay();
                });
            }
        }

        private static string EffectText(PersonalityEffect e)
        {
            string skill=e.ActivatedSkill==null?"発動なし":SkillName(e.ActivatedSkill)+$"＋{e.SkillDelta}";
            string actual=$"実移動 {e.Transfer:+0;-0;0}";
            if(e.ActivatedSkill!=null && !e.SkillApplied) actual+="（上限のため変化なし）";
            else if(e.Transfer!=e.StyleDelta+e.SkillDelta) actual+="（上限）";
            return $"{skill}　通常/好意 {e.Original[0]}/{e.Original[1]}　傾向 {e.StyleDelta:+0;-0;0}　{actual}";
        }

        private void Detail()
        {
            var v = selected;
            var play = v.Session;
            var last = v.History.Count - 1;
            bool past = historyIndex < last;
            var art = Sheet("Art", .025f, .12f, .56f, .69f);
            var p = Sheet("Commands", .603f, .12f, .372f, .69f);
            Note(art, $"{EmployeeName(v.Employee)}　／　{GuestName(v)}", .03f, .017f, .94f, .08f, 28, true, Pine);
            string path = null, words = "", line = "";
            int frames = 1;
            if (last < 0 || v.History[historyIndex].Action == null)
            {
                var entry = last < 0 ? null : v.History[historyIndex];
                var pages = standalone.FloorFrames(v.Employee, entry?.From ?? play.InteractionId, entry?.To ?? play.InteractionId);
                frames = pages.Length;
                frame = Math.Min(frame, frames-1);
                (path, words) = pages[frame];
                line = entry == null ? standalone.ById(play.InteractionId).name : standalone.EntryTitle(entry);
            }
            else
            {
                var entry = v.History[historyIndex];
                var asset = entry.Action.Asset;
                path = asset.ImagePath;
                words = string.Join("\n", new[] { asset.PreDialogueNarration, asset.PartnerDialogue, asset.Dialogue,
                    asset.Narration }.Where(s => !string.IsNullOrWhiteSpace(s)));
                line = standalone.EntryTitle(entry);
            }
            bool displayed = true;
            try
            {
                if (path != null)
                {
                    FitArtwork(Area(art, "Scene", .025f, .108f, .95f, .54f), MultiArt(path));
                }
            }
            catch (Exception ex) when (PackageReader.IsDataError(ex))
            {
                displayed = false;
                Note(art, "素材を表示できません。修復後に再試行してください。", .04f, .25f, .92f, .22f);
                Key(art, "Retry", "再試行", .25f, .48f, .5f, .12f, () => { });
            }
            Note(art, line, .03f, .66f, .94f, .08f, 23, true, Pine);
            var effect=last<0?null:v.History[historyIndex].Personality;
            if(effect!=null)
            {
                string reason=effect.ActivatedSkill=="backup" && v.Advice?.PreferredEmployee!=null
                    ? StaffLabel(v.Advice.PreferredEmployee)+"の代理　":"";
                Note(art,reason+EffectText(effect),.015f,.742f,.97f,.075f,18,true,Teal);
            }
            Note(art, words, .045f, effect==null?.745f:.821f, .91f, effect==null?.23f:.16f, 22);
            Note(p, $"{v.State.Turns} / 10 手　　 体力 {v.State.Stamina} / 17", .04f, .025f, .92f, .095f, 28, true, Pine);
            Note(p, $"親密 {v.State.Intimacy}　高揚 {v.State.Excitement}　負担 {v.State.Burden}", .02f, .122f, .96f, .065f, 21);
            BackShop();
            if (last >= 0)
            {
                Key(multiRoot, "Prev", "◀ 前の手", .255f, .901f, .15f, .085f, () => { historyIndex--; frame = 0; }, historyIndex > 0);
                Key(multiRoot, "Next", "次の手 ▶", .415f, .901f, .15f, .085f, () => { historyIndex++; frame = 0; }, past);
            }
            if (frame+1 < frames)
            {
                Key(p, "Frame", "次の場面へ", .08f, .41f, .84f, .19f, () => frame++, displayed, true);
                return;
            }
            if (past)
            {
                Key(p, "Latest", "最新の手に戻る", .08f, .4f, .84f, .18f, () => { historyIndex = last; frame = 0; });
                return;
            }
            if (v.Phase == PlayPhaseV3.Finished)
            {
                Note(p, DemoSession.EndLabel(v.State.End) + (v.Score == null ? "\n取消　0 円" :
                    $"\n満足度 {v.Score.Total}　{v.Score.Fee:N0} 円\n" + v.Score.FeeDetail), .045f, .23f, .91f, .44f, 24, true);
                if (v.Paid.HasValue) Note(p, "精算済み", .06f, .74f, .88f, .16f, 31, true, Pine);
                else Key(p, "Settle", "この席を精算", .055f, .73f, .89f, .18f, () =>
                {
                    if (multi.Settle(multi.Revision, v.Id) != null) page = multi.Finished ? FloorPage.Ledger : FloorPage.Shop;
                    else ResultOf(false);
                }, true, true);
                return;
            }
            if (v.Phase == PlayPhaseV3.Unread)
            {
                Note(p, "結果を確認してください。\n他の席と待ち時間も停止中です。", .06f, .26f, .88f, .23f);
                Key(p, "Read", "読み終えた", .06f, .59f, .88f, .18f, () =>
                {
                    ResultOf(multi.Read(multi.Revision, v.Id));
                }, displayed, true);
                return;
            }
            if (!IsManual(v))
            {
                Note(p, "自動接客中\n次の手から自分で操作できます。", .04f, .27f, .92f, .23f);
                Key(p, "Take", "手動で介入する", .055f, .59f, .89f, .18f,
                    () => ResultOf(multi.Intervene(multi.Revision, v.Id)), true, true);
                return;
            }
            Commands(p, v);
        }
        private int switchPage;

        private void Commands(RectTransform p, FloorVisit v)
        {
            var play = v.Session;
            if (page == FloorPage.End)
            {
                Note(p, v.State.Turns == 0 ? "接客を取り消しますか？\n料金は発生しません。" :
                    $"ここで終了しますか？\n見込額　{play.ManualFeeEstimate:N0} 円", .06f, .25f, .88f, .22f, 26, true);
                Key(p, "Confirm", "終了して精算へ", .06f, .53f, .88f, .16f, () =>
                {
                    if (multi.ConfirmEnd(multi.Revision, v.Id)) page = FloorPage.Detail;
                    else ResultOf(false);
                }, true, true);
                Key(p, "Cancel", "戻る", .06f, .74f, .88f, .16f, () => page = FloorPage.Detail);
                return;
            }
            if (page == FloorPage.Switch)
            {
                var options = play.Interactions.Where(i => i != play.InteractionId).ToArray();
                int i = 0;
                foreach (var id in options.Skip(switchPage*4).Take(4))
                {
                    var block = play.CheckSwitch(id);
                    bool ok = block == SwitchBlock.None;
                    Key(p, "Choose" + id, standalone.ById(id).name + (ok ? "　予約" : "　選択不可"),
                        .05f, .20f + .145f*i++, .9f, .13f, () => ReserveVisit(v, id, true), ok, ok);
                }
                if (options.Length > 4)
                    Key(p, "Page", "次の候補", .05f, .82f, .43f, .13f, () => switchPage = (switchPage+1)%((options.Length+3)/4));
                Key(p, "Cancel", "戻る", .52f, .82f, .43f, .13f, () => page = FloorPage.Detail);
                return;
            }
            int row = 0;
            var type = standalone.ById(play.InteractionId);
            foreach (string id in NormalPlayRulesV2.Actions.Append(NormalPlayRulesV2.Capture))
            {
                var action = type.actions.FirstOrDefault(x => x.id == id);
                if (action == null) continue;
                var block = play.CheckAction(id);
                string reason = block switch
                {
                    ActionBlockV2.None => $"体力 −{NormalPlayRulesV2.StaminaCost(id)}",
                    ActionBlockV2.RecoveryOnly => "限定回復中", ActionBlockV2.Stamina => "体力不足",
                    ActionBlockV2.CaptureUsed => "使用済み", ActionBlockV2.LowExcitement => "高揚不足",
                    ActionBlockV2.HighBurden => "負担過多", _ => "素材不足"
                };
                Key(p, "Reserve" + id, action.name + "　" + reason, .045f, .201f + .112f*row++, .91f, .103f,
                    () => ReserveVisit(v, id, false), block == ActionBlockV2.None, true);
            }
            bool canSwitch = play.Interactions.Any(id => play.CheckSwitch(id) == SwitchBlock.None);
            string why = v.State.Turns == 0 ? "初手不可" : play.Remaining < 2 ? "残り1手" :
                v.State.RecoveryOnly ? "回復中" : v.History.Last().Action == null ? "連続不可" : "候補なし";
            Key(p, "Switch", canSwitch ? "交流を切り替える　1手" : "切替不可　" + why,
                .045f, .77f, .91f, .1f, () => { switchPage = 0; page = FloorPage.Switch; }, canSwitch);
            Note(p, "選んだ手を予約し、店内で一斉に進めます", .025f, .88f, .95f, .09f, 19);
            if (v.Reservation != null)
                Key(multiRoot, "Withdraw", "予約を撤回", .585f, .901f, .39f, .085f,
                    () => ResultOf(multi.Reserve(multi.Revision, v.Id, null)));
            else
            {
                if (v.Intervening)
                    Key(multiRoot, "ReturnAuto", "自動に戻す", .585f, .901f, .18f, .085f, () =>
                    {
                        if (multi.Intervene(multi.Revision, v.Id, false)) page = FloorPage.Shop;
                        else ResultOf(false);
                    });
                Key(multiRoot, "End", "交流を終了", .785f, .901f, .19f, .085f, () => page = FloorPage.End);
            }
        }

        private void ReserveVisit(FloorVisit visit, string choice, bool switching)
        {
            if (multi.Reserve(multi.Revision, visit.Id, choice, switching)) page = FloorPage.Shop;
            else ResultOf(false);
        }
    }
}
