using System;
using System.IO;
using System.Linq;
using PromptMatrixGame.Rules;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen
    {
        private void VerifyMulti(string stage, out System.Collections.IEnumerator continuation)
        {
            continuation=null;
            var root = PackageReader.Resolve(serviceSaveRoot);
            int checks = 0;
            void Check(bool ok, string why)
            {
                if (!ok) throw new InvalidOperationException($"{stage} {why} / {page} {multi?.Time} {multiMessage} {multi?.Error}");
                checks++;
            }
            Button Find(string id) => transformCanvas.GetComponentsInChildren<Button>().SingleOrDefault(b => b.name == id);
            void Click(string id)
            {
                var b = Find(id);
                Check(b != null && b.IsInteractable(), id);
                b.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
                Check(multi?.Error == null, "after " + id);
            }
            void Shot(string name)
            {
                Canvas.ForceUpdateCanvases();
                foreach (var b in multiRoot.GetComponentsInChildren<Button>())
                {
                    var corners = new Vector3[4];
                    ((RectTransform)b.transform).GetWorldCorners(corners);
                    Check(corners.Select(cameraView.WorldToViewportPoint).All(p =>
                        p.x >= 0 && p.y >= 0 && p.x <= 1 && p.y <= 1), "outside " + b.name);
                }
                Capture(Path.Combine(root, name + ".png"), Screen.width, Screen.height);
            }
            void Frames()
            {
                if (Find("Frame") != null) Click("Frame");
            }
            Refresh();
            Check(preview.HasPackage, "manifest " + manifest.text + " " + session.Message);
            Click("EnterNormalFromPreview");
            verifyLegacyBusiness = stage.StartsWith("g10-", StringComparison.Ordinal) || stage.StartsWith("f9-", StringComparison.Ordinal);
            verifyPlanOnly=stage.StartsWith("g11-",StringComparison.Ordinal);
            verifyStaffingOnly=stage.StartsWith("h12-",StringComparison.Ordinal);
            verifyEquipmentOnly=stage.StartsWith("h13-",StringComparison.Ordinal);
            verifyPolicyOnly=stage.StartsWith("h14-",StringComparison.Ordinal);
            verifyTrainingOnly=stage.StartsWith("h15-",StringComparison.Ordinal) || stage.StartsWith("f15-",StringComparison.Ordinal);
            verifyCampaignsOnly=stage.StartsWith("f17-",StringComparison.Ordinal) || stage.StartsWith("h17-",StringComparison.Ordinal);
            verifyCustomersOnly=stage=="h17-legacy" || stage.StartsWith("f16-",StringComparison.Ordinal) || stage.StartsWith("h16-",StringComparison.Ordinal);
            if(stage=="h19-solo" || stage=="h19-legacy")
            {
                if(stage=="h19-solo")
                {
                    var begin=transformCanvas.GetComponentsInChildren<Button>().Single(b=>
                        b.GetComponentInChildren<Text>()?.text=="単独交流を開始");
                    begin.OnPointerClick(new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left});
                    Click("DemoAction:match_partner");
                    bool Message(Transform panel)=>panel.GetComponentsInChildren<Text>().Any(t=>t.text.Contains("単独交流では無効"));
                    Check(session.TurnCount==1 && Message(exchangeView),"solo skill");
                    Canvas.ForceUpdateCanvases();
                    Capture(Path.Combine(root,"solo.png"),Screen.width,Screen.height);
                    Click("History");
                    Check(Message(historyView),"solo history");
                    Canvas.ForceUpdateCanvases();
                    Capture(Path.Combine(root,"history.png"),Screen.width,Screen.height);
                }
                else
                {
                    Click("Business"); Click("NewBusiness"); Click("CreateTeam");
                    Check(business.RuleVersion==11,"legacy rule");
                    Click("Trainstaff"); Check(Find("SkillInfo")==null,"legacy profile"); Shot("legacy-profile");
                    Click("Back"); Click("ModeAutomatic"); Click("Open"); Click("ConfirmOpen"); Click("Run");
                    for(int i=0;i<80 && multi.Running;i++) multi.Pump();
                    page=FloorPage.Ledger; DrawMulti();
                    Click("Analyze"); Check(Find("Tab12")==null,"legacy analysis");
                    Click("Tab11"); Shot("legacy-goals");
                    Click("Back"); Click("NextDay"); Click("Exit"); Click("Business"); Click("Resume0");
                    Check(day==2 && business.RuleVersion==11,"legacy resume");
                }
                File.WriteAllText(Path.Combine(root,stage+".txt"),$"{Screen.width}x{Screen.height} checks={checks}");
                return;
            }
            if(stage=="h19-start" || stage=="h19-resume")
            {
                Click("Business");
                void Done19()=>File.WriteAllText(Path.Combine(root,stage+".txt"),
                    $"{Screen.width}x{Screen.height} checks={checks} format={business.RuleVersion} day={day}");
                if(stage=="h19-resume")
                {
                    Click("Resume0");
                    Check(day==15 && business.UsesPersonality,"restore");
                    Click("Analyze"); Click("Tab12"); Click("PersonPeriod"); Shot("10-previous");
                    Click("Personstaff"); Shot("11-restored"); Click("PersonList"); Click("Filter");
                    Click("Window30"); Check(Find("Personstaff")!=null,"filter");
                    Done19(); return;
                }
                Click("NewBusiness"); Click("CreateTeam");
                Check(business.RuleVersion==12,"format");
                Click("Shiftstaff");
                var draft=pendingShifts;
                Click("Trainstaff"); Shot("01-profile"); Click("SkillInfo"); Shot("02-condition");
                Click("CloseSkill"); Click("Back"); Check(pendingShifts==draft,"keep draft");
                Click("Shiftstaff"); Click("Shiftstaff"); Click("Shiftstaff");
                Click("ModeAutomatic");
                bool capped=false,backup=false,plain=false,history=false,live=false;
                for(int date=1;date<=14;date++)
                {
                    Click("Open"); Click("ConfirmOpen"); Click("Run");
                    for(int tick=0;tick<80 && multi.Running;tick++)
                    {
                        multi.Pump();
                        if(multi.Finished || !multi.Running) break;
                        foreach(var visit in multi.Visits.Where(x=>x.History?.Count>0 && !x.Paid.HasValue).ToArray())
                        {
                            var e=visit.History.Last().Personality;
                            if(e==null) continue;
                            string shot=null;
                            if(!capped && e.Transfer!=e.SkillDelta+e.StyleDelta) {shot="04-limit";capped=true;}
                            else if(!backup && e.ActivatedSkill=="backup") {shot="05-backup";backup=true;}
                            else if(!plain && e.ActivatedSkill==null) {shot="06-plain";plain=true;}
                            else if(!live && e.ActivatedSkill!=null) {shot="03-live";live=true;}
                            if(shot==null) continue;
                            DrawMulti(); Click("Visit"+visit.Seat); Shot(shot); Click("Shop"); Click("Run");
                            break;
                        }
                        var paid=multi.Visits.FirstOrDefault(x=>x.Paid.HasValue && x.History?.Count>1);
                        if(!history && paid!=null)
                        {
                            DrawMulti(); Click("Ledger"); Click("Receipt"+paid.Number);
                            Click("Prev"); Shot("07-history"); Click("Next"); Click("Shop"); Click("Run");
                            history=true;
                        }
                    }
                    Check(multi.Finished,"finish");
                    page=FloorPage.Ledger; DrawMulti();
                    if(date==14)
                    {
                        Check(capped && backup && plain && history && live,$"shots {capped}/{backup}/{plain}/{history}/{live}");
                        Click("Analyze"); Click("Tab12"); Shot("08-report");
                        if(Screen.width<1400)
                        {
                            Click("PersonColumns"); Shot("08-requests"); Click("PersonColumns");
                        }
                        Click("Personstaff");
                        Shot("09-stars"); Click("Back");
                    }
                    Click("NextDay");
                }
                Done19(); Click("Exit"); return;
            }
            if(stage.StartsWith("h18-",StringComparison.Ordinal))
            {
                void Done18()=>File.WriteAllText(Path.Combine(root,stage+".txt"),
                    $"{Screen.width}x{Screen.height} checks={checks} format={business?.RuleVersion} day={day} finished={business?.Goals?.Finished.Count} badges={business?.Goals?.Unlocked.Count}");
                Click("Business");
                if(stage=="h18-legacy")
                {
                    verifyCampaignsOnly=true;
                    Click("NewBusiness"); Click("CreateTeam");
                    Check(business.RuleVersion==10 && Find("Goals")==null,"legacy");
                    Shot("19-legacy"); Click("ModeAutomatic"); Click("Open"); Click("ConfirmOpen"); Click("Run");
                    for(int i=0;i<60 && multi.Running;i++) multi.Pump();
                    page=FloorPage.Ledger; DrawMulti();
                    Check(page==FloorPage.Summary && Find("GoalResult")==null,"legacy result");
                    Click("Analyze"); Check(Find("Tab11")==null,"legacy analysis");
                    Done18(); return;
                }
                if(stage=="h18-start")
                {
                    Click("NewBusiness"); Click("CreateTeam");
                    Check(business.RuleVersion==11,"new goals");
                    Shot("01-prepare"); Click("Goals"); Shot("02-empty"); Click("Pick7");
                    Check(!Find("Choose8").interactable && !Find("Choose6").interactable,"gated");
                    Shot("03-menu"); Click("Choose2"); Click("Drop7"); Shot("04-drop"); Click("KeepGoal");
                    Check(business.Goals.Active(7).Kind==GoalKind.Profit,"keep");
                    Click("Drop7"); Click("ConfirmDrop"); Click("Pick7"); Click("Choose4");
                    Click("Pick30"); Click("Choose0"); Shot("05-pair");
                    Click("GoalTab1"); Shot("06-initial"); Click("Back");
                    Click("ModeAutomatic"); Click("Open"); Shot("07-confirm"); Click("ConfirmOpen"); Click("Run");
                    for(int i=0;i<60 && multi.Running;i++) multi.Pump();
                    page=FloorPage.Ledger; DrawMulti();
                    Check(page==FloorPage.Summary && business.Goals.Unlocked.ContainsKey(Badge.Open),"award");
                    Shot("08-summary"); Click("GoalResult"); Shot("09-result"); Click("SeeAwards");
                    Check(!Find("Award0").interactable,"posted locked"); Click("Back"); Click("NextDay");
                    Click("GoalTitle"); Click("Award0"); Click("RemoveTitle"); Click("Award0");
                    Check(business.Goals.Title==Badge.Open,"title"); Shot("10-title"); Click("Back");
                    Done18(); Click("Exit"); return;
                }
                Click("Resume0");
                Check(day==2 && business.Goals.Title==Badge.Open && business.Goals.Active(30).Progress.Days==1 &&
                    business.Goals.Finished.Single().Status==GoalStatus.Abandoned,"restart");
                Click("ModeAutomatic"); Shot("11-resume");
                continuation=PlayGoals();
                System.Collections.IEnumerator PlayGoals()
                {
                    bool early=false;
                    for(int n=2;n<=60;n++)
                    {
                        Check(day==n,"calendar");
                        if(business.Goals.Active(7)==null)
                        {
                            Click("Goals"); Click("Pick7"); Click(n%2==0?"Choose7":"Choose3"); Click("Back");
                        }
                        if(n==31)
                        {
                            Click("Goals"); Click("Pick30"); Click("Choose2"); Click("Back");
                        }
                        Click("Open"); Click("ConfirmOpen"); Click("Run");
                        for(int i=0;i<60 && multi.Running;i++) multi.Pump();
                        Check(multi.Finished,"automatic");
                        page=FloorPage.Ledger; DrawMulti();
                        Check(page==FloorPage.Summary && business.Goals.Day==n,"posted");
                        if(!early && business.Goals.LastResults.Any(a=>a.Kind==GoalKind.Team && a.Status==GoalStatus.Achieved))
                        {
                            early=true;
                            Click("GoalResult"); Shot("12-achieved"); Click("Review7"); Shot("13-breakdown");
                            Click("Back"); Click("Back");
                        }
                        if(n<60) Click("NextDay");
                        yield return null;
                    }
                    Check(early && business.Goals.Previous!=null,"early goal and prior");
                    Click("Analyze"); Click("Tab11"); Click("Window30"); Shot("14-analysis");
                    Check(Find("Filter")==null,"all days"); Click("ReportReputation"); Shot("15-reputation");
                    Click("GoalTab3"); Click("GoalWindow0"); Shot("16-history");
                    if(Find("GoalNext")!=null){ Click("GoalNext"); Click("GoalPrev"); }
                    Click("GoalRecords"); Shot("17-best"); Click("GoalRow0"); Click("Back"); Click("Back");
                    Check(page==FloorPage.Analysis && analysisTab==11,"return to analysis");
                    Click("Window7"); Click("ReportHistory"); Check(goalWindow==7,"window");
                    Click("Back"); Click("Back"); Click("NextDay"); Click("Goals"); Click("GoalTab2"); Shot("18-awards");
                    Check(business.Goals.Unlocked.Count>=3 && Find("Award0").interactable,"awards");
                    Done18();
                }
                return;
            }
            if(stage=="h17-legacy" || stage=="h17-seasons")
            {
                Click("Business"); Click("NewBusiness"); Click("CreateTeam");
                if(stage=="h17-legacy")
                {
                    Check(business.RuleVersion==9 && Find("Campaign")==null,"legacy preparation");
                    Click("Exit"); Click("Business"); Click("Resume0");
                    Check(business.RuleVersion==9 && Find("Campaign")==null,"legacy resume");
                    Shot("legacy9"); Click("ModeAutomatic"); Click("Open"); Click("ConfirmOpen"); Click("Run");
                    for(int t=0;t<60 && multi.Running;t++){nextTick=0;UpdateMulti();}
                    Check(page==FloorPage.Summary && Find("CampaignResult")==null,"legacy summary");
                    Click("Analyze"); Check(Find("Tab10")==null,"legacy tabs");
                    Click("Tab9"); Shot("legacy9-analysis");
                }
                else
                {
                    continuation=Seasons();
                    return;
                }
                void Finish()=>File.WriteAllText(Path.Combine(root,stage+".txt"),$"{Screen.width}x{Screen.height} checks={checks}");
                System.Collections.IEnumerator Seasons()
                {
                    for(int n=1;n<=120;n++)
                    {
                        var calendar=new CampaignCalendar(n);
                        if(calendar.Active)
                        {
                            Check(day==n && business.CurrentPlan.Day==n,"calendar");
                            ResetStaffing(); DrawMulti();
                            Click("Campaign"); Click("Event");
                            if(n==120) {Click("Ad1"); Click("Spread");}
                            if(calendar.SeasonDay==28) Shot(calendar.Season.ToString());
                            Click("SaveCampaign");
                        }
                        var shifts=business.Suggest(StaffingPolicy.Forecast,4,Equipment.None).Schedule;
                        business.Open(business.Generation,4,Equipment.None,shifts,false);
                        var floor=business.Floor;
                        Check(floor.ChangeMode(floor.Revision,ServiceMode.Automatic),"mode");
                        for(int t=0;t<60 && !floor.Finished;t++) Check(floor.Advance(floor.Revision),"advance");
                        business.Close(business.Generation);
                        Check(business.History.Last().Costs.Campaign.EventCost==(calendar.Active?300:0),"fee");
                        business.PrepareNext(business.Generation);
                        day++;
                        page=FloorPage.Prepare;
                        // Let Unity release the day's temporary textures before loading the next day.
                        yield return null;
                    }
                    ResetStaffing(); DrawMulti();
                    Click("Analyze"); Click("Tab10"); Click("Window30"); Click("CampaignView2");
                    Shot("winter30"); Click("CampaignPrevious"); Shot("autumn30");
                    Check(new BusinessAnalysis(business,30).Previous.Campaigns.Total.EventDays==3,"previous season");
                    Finish();
                }
                Finish();
                return;
            }
            if(stage.StartsWith("h17-",StringComparison.Ordinal))
            {
                Click("Business");
                if(stage=="h17-start")
                {
                    Click("NewBusiness"); Click("CreateTeam");
                    Check(business.UsesCampaigns,"format 10");
                    Shot("01-prepare"); Click("Campaign"); Click("Ad4");
                    Check(!Find("SaveCampaign").interactable,"reserve"); Shot("02-funds"); Click("Back");
                    foreach(var id in pendingShifts.Shifts.Keys.Skip(1).ToArray())
                        for(int j=0;j<4 && pendingShifts.Shifts[id].Kind!=ShiftKind.Off;j++) Click("Shift"+id);
                    Click("Campaign"); Click("Ad2"); Shot("03-social"); Click("SaveCampaign"); Click("Exit");
                }
                else
                {
                    Click("Resume0"); Click("ModeAutomatic");
                    int last=stage=="h17-run"?14:30;
                    if(last==14) Check(business.CurrentCampaign?.Ad==CampaignAd.Social,"resume");
                    for(int n=last==14?1:15;n<=last;n++)
                    {
                        Check(day==n,"day");
                        if(n==2) Click("Policy0");
                        if(n==21){ Click("Campaign"); Shot("05-notice"); Click("Back"); }
                        if(n>=28 || n==3)
                        {
                            Click("Campaign");
                            if(n!=28){Click("Ad1"); Click("Spread");}
                            if(n>=28) Click("Event");
                            if(n==30) Shot("06-combined");
                            Click("SaveCampaign");
                        }
                        Click("Open"); if(n==1) Shot("04-open");
                        Click("ConfirmOpen"); Click("Run");
                        // Run the same automatic ticks without rebuilding the canvas between unattended steps.
                        for(int t=0;t<60 && multi.Running;t++) multi.Pump();
                        Check(multi.Finished,"automatic service");
                        page=FloorPage.Ledger;
                        DrawMulti();
                        Check(page==FloorPage.Summary,"posted");
                        if(n<30) Click("NextDay");
                    }
                    if(last==14) Click("Exit");
                    else
                    {
                        Shot("07-summary"); Click("Receipts"); Shot("07-receipts"); Click("Back");
                        Click("CampaignResult");
                        var total=new BusinessAnalysis(business,7).Current.Campaigns.Total;
                        Check(total.AdDays==2 && total.EventDays==3 && total.Added.Cost==1500,"campaign ledger");
                        Check(multiRoot.GetComponentsInChildren<Text>().Any(t=>t.text.Contains($"店舗純収支　{business.History.Last().Net:N0} 円")),"daily net");
                        Shot("08-result"); Click("CampaignAnalysis");
                        Shot("09-source"); Click("CampaignPrevious"); Shot("10-previous"); Click("Window30");
                        Click("CampaignView1"); Shot("11-ads"); Click("CampaignView2"); Click("CampaignMetric"); Shot("12-events");
                        Click("CampaignView3"); Click("CampaignMetric"); Shot("13-combined");
                        Click("CampaignMetric"); Shot("14-cost"); Click("Filter"); Shot("15-filter");
                    }
                }
                File.WriteAllText(Path.Combine(root,stage+".txt"),$"{Screen.width}x{Screen.height} checks={checks}");
                return;
            }
            if(stage.StartsWith("h16-",StringComparison.Ordinal))
            {
                Click("Business");
                if(stage=="h16-start")
                {
                    Click("NewBusiness"); Click("CreateTeam");
                    Check(business.UsesCustomers,"format 9");
                    Shot("01-prepare"); Click("Affinity"); Click("Customer1"); Shot("02-likes");
                    Click("Back"); Click("Exit");
                }
                else
                {
                    Click("Resume0"); Click("ModeAutomatic");
                    bool first=false;
                    for(int n=1;n<=14;n++)
                    {
                        if(n==3){Click("Manage"); Click("Candidate"); Click("Hire"); Click("Back");}
                        Click("Open"); Click("ConfirmOpen"); Click("Run");
                        for(int t=0;t<60 && multi.Running;t++){nextTick=0;UpdateMulti();}
                        Check(page==FloorPage.Summary,"posted");
                        if(!first && business.CustomerIds.Any(g=>business.Customers.Preferred(g)!=null))
                        {
                            Shot("03-summary"); Click("Affinity");
                            Click("Customer"+Array.FindIndex(standalone.Guests,g=>business.Customers.Preferred(g.character_id)!=null));
                            Shot("04-new"); Click("Back"); first=true;
                        }
                        if(n<14) Click("NextDay");
                    }
                    Check(first,"first request");
                    Click("Analyze"); Click("Tab9");
                    var stats=new BusinessAnalysis(business,7).Current.Customers;
                    Check(multiRoot.GetComponentsInChildren<Text>().Any(t=>t.text.Contains("指名 "+stats.Total.Requests+"件")),"count");
                    Shot("05-guest"); Click("CustomerView6"); Shot("06-pairs");
                    Click("NextRows"); Click("PrevRows"); Click("CustomerView1"); Shot("06-stars");
                    Click("CustomerView2"); Shot("07-request"); Click("CustomerView3"); Shot("08-staff");
                    Click("CustomerView4"); Shot("09-backup"); Click("NextRows"); Shot("10-more");
                    Click("CustomerView5"); Click("CustomerPrevious"); Shot("11-history");
                    Click("Window30"); Check(!Find("CustomerPrevious").interactable,"short");
                    Click("Filter"); Click("CustomerView1"); Shot("12-filter"); Click("Back"); Click("NextDay");
                    Click("Affinity"); Shot("13-matrix"); Click("CustomerAnalysis"); Click("Back"); Click("Back");
                    Click("ModeSemiAutomatic"); Click("Open"); Click("ConfirmOpen"); Click("Step");
                    Click("Assign"); Shot("14-seat"); Click("CommitSeat"); Shot("15-shop");
                    Click("Assign");
                    Check(multi.Recommend(selected.Id).Fallback==PreferenceFallback.Busy,"busy backup");
                    Shot("16-backup");
                }
                File.WriteAllText(Path.Combine(root,stage+".txt"),$"{Screen.width}x{Screen.height} checks={checks}");
                return;
            }
            if(stage.StartsWith("h15-",StringComparison.Ordinal))
            {
                Click("Business");
                if(stage=="h15-start")
                {
                    Click("NewBusiness"); Shot("01-team"); Click("CreateTeam");
                    Check(business.UsesTraining && !business.UsesCustomers && Find("Affinity")==null,"format");
                    Shot("02-shifts"); Click("Trainstaff"); Click("Training2");
                    Check(business.PlannedTraining("staff")==TrainingPolicy.Speed,"focus");
                    Shot("03-focus"); Click("Candidate"); Check(!Find("Training1").interactable,"candidate");
                    Shot("04-hire"); Click("Back"); Click("Exit");
                }
                else
                {
                    Click("Resume0"); Click("ModeAutomatic"); Click("Trainstaff");
                    Check(business.PlannedTraining("staff")==TrainingPolicy.Speed,"restore"); Click("Back");
                    bool captured=false;
                    for(int n=1;n<=14;n++)
                    {
                        if(n==3)
                        {
                            Click("Manage"); Click("Candidate"); Click("Hire"); Click("Training3");
                            Check(business.PlannedTraining("staff5")==TrainingPolicy.Stamina,"new hire");
                            Shot("05-planned"); Click("Back");
                        }
                        Click("Open"); Click("ConfirmOpen"); Click("Run");
                        for(int t=0;t<60 && multi.Running;t++){nextTick=0;UpdateMulti();}
                        Check(page==FloorPage.Summary,"posted");
                        if(n==3) Check(business.HiredOn.Count==5,"hired");
                        if(!captured && n>=3 && TodayTraining().Any(r=>r.SpeedGain+r.ServiceGain+r.StaminaGain>0))
                        {
                            Shot("06-summary"); Click("GrowthResult"); Shot("07-gains");
                            Click("GrowthAnalysis"); Check(!Find("GrowthPrevious").interactable,"short");
                            Click("Back"); Click("Back"); captured=true;
                        }
                        if(n<14) Click("NextDay");
                    }
                    Check(captured,"gains");
                    Click("Analyze"); Click("Tab8");
                    var report=new BusinessAnalysis(business,7);
                    bool TotalShown(PeriodSummary period)=>multiRoot.GetComponentsInChildren<Text>()
                        .Any(t=>t.text.Contains("合計 "+period.Training.Total.Experience+" EXP"));
                    Check(TotalShown(report.Current),"current experience");
                    Shot("08-people");
                    Click("GrowthView1"); Shot("09-policies");
                    Click("GrowthView3"); Shot("10-fatigue");
                    Click("GrowthPrevious"); Check(TotalShown(report.Previous),"prior experience"); Shot("11-prior");
                    Click("Window30"); Check(!Find("GrowthPrevious").interactable,"month");
                    Click("GrowthView0"); Click("GrowthView2"); Click("Filter"); Shot("12-filter");
                    Click("Back"); Click("NextDay"); Shot("13-team"); Click("Trainstaff");
                    Shot("14-profile"); Click("ProfileView"); Shot("15-history");
                }
                File.WriteAllText(Path.Combine(root,stage+".txt"),$"{Screen.width}x{Screen.height} checks={checks}");
                return;
            }
            if(verifyPolicyOnly)
            {
                Click("Business");
                bool HasText(string value)=>multiRoot.GetComponentsInChildren<Text>().Any(t=>t.text.Contains(value));
                void FinishPolicyDay()
                {
                    Click("Run");
                    for(int t=0;t<60 && multi.Running;t++){nextTick=0;UpdateMulti();}
                    Check(page==FloorPage.Summary && business.History.Last().Policy==business.Policy,"posted policy");
                    Check(HasText("本日の接客　"+ServiceLabel(business.Policy)),"summary label");
                }
                if(stage=="h14-start")
                {
                    Click("NewBusiness"); Click("CreateTeam");
                    Check(business.UsesPolicies && business.Policy==ServicePolicy.Standard,"default");
                    Check(!business.UsesTraining && Find("Trainstaff")==null,"legacy roster");
                    Shot("01-standard");
                    Click("ModeManual"); Click("Service2");
                    Check(HasText("手動では"),"manual hint"); Shot("02-manual");
                    Click("ModeAutomatic"); Shot("03-price");
                    Click("Service1"); Click("Store"); Click("Item0"); Click("ToggleItem"); Click("Back");
                    Check(business.Policy==ServicePolicy.Turnover && purchases==Equipment.WaitingArea,"draft");
                    Shot("04-turnover"); Click("Exit");
                }
                else if(stage=="h14-open")
                {
                    Click("Resume0"); Click("ModeAutomatic");
                    Check(business.Policy==ServicePolicy.Turnover && purchases==Equipment.WaitingArea,"resume draft");
                    Shot("05-draft"); Click("Open"); Shot("06-confirm"); Click("ConfirmOpen");
                    for(int t=0;t<5;t++) Click("Step");
                    Check(multi.Policy==ServicePolicy.Turnover && HasText("店内　回転率重視"),"playing");
                    Shot("07-shop"); Click("Exit");
                }
                else
                {
                    Check(stage=="h14-resume","stage");
                    Click("Resume0");
                    Check(multi.Time==5 && multi.Policy==ServicePolicy.Turnover,"restore");
                    Shot("08-resumed"); FinishPolicyDay(); Shot("09-summary");
                    Click("ComparePolicies");
                    Check(analysisTab==7 && HasText("記録なし") && !Find("ServicePrevious").interactable,"first period");
                    Check(Find("Tab8")==null,"legacy analysis");
                    Shot("10-first"); Click("Back");
                    for(int n=2;n<=14;n++)
                    {
                        Click("NextDay");
                        Check(business.Policy==business.History.Last().Policy,"carry");
                        Click("Service"+(n%3)); Click("Open"); Click("ConfirmOpen");
                        Check(multi.Policy==(ServicePolicy)(n%3),"open policy");
                        FinishPolicyDay();
                    }
                    Click("Analyze"); Click("Tab7");
                    var report=new BusinessAnalysis(business,7);
                    foreach(var row in report.Current.Policies.Values)
                        Check(HasText(row.Net.ToString("N0")),"net");
                    Shot("11-profit");
                    Click("ServiceView1"); Shot("12-efficiency");
                    Click("ServiceView2"); Shot("13-guests");
                    Click("ServiceView3"); Shot("14-conditions");
                    Click("ServicePrevious"); Click("ServiceView0");
                    foreach(var row in report.Previous.Policies.Values)
                        Check(HasText(row.Net.ToString("N0")),"previous");
                    Shot("15-previous");
                    Click("ServiceCurrent"); Click("Filter"); Shot("16-filter");
                    Click("Window30"); Check(!Find("ServicePrevious").interactable,"short window");
                    for(int n=0;n<Enum.GetValues(typeof(ArrivalKind)).Length;n++) Click("Filter");
                    Check(analysisFilter==null,"clear filter"); Shot("17-month");
                    Click("Tab3"); Click("Detail14"); Check(HasText("単価重視"),"receipt");
                    Shot("18-receipt");
                }
                string result=business==null ? "saved" : $"days={business.History.Count} balance={business.Balance}";
                File.WriteAllText(Path.Combine(root,stage+".txt"),
                    $"{Screen.width}x{Screen.height} checks={checks} {result}");
                return;
            }
            bool campaignCheck=stage.StartsWith("f17-",StringComparison.Ordinal);
            bool customerCheck=campaignCheck || stage.StartsWith("f16-",StringComparison.Ordinal);
            bool trainingCheck=customerCheck || stage.StartsWith("f15-",StringComparison.Ordinal);
            if(trainingCheck || stage.StartsWith("f14-",StringComparison.Ordinal))
            {
                Click("Business");
                verifyPolicyOnly=!trainingCheck;
                string prefix=campaignCheck?"f17-":customerCheck?"f16-":trainingCheck?"f15-":"f14-";
                if(stage==prefix+"create")
                {
                    Click("NewBusiness"); Click("CreateTeam");
                    Check(business.RuleVersion==(campaignCheck?10:customerCheck?9:trainingCheck?8:7) && business.Policy==ServicePolicy.Standard,"new policy slot");
                    business.SaveDraft(business.Generation,seats,pendingShifts,purchases,allowDebt,ServicePolicy.Turnover);
                    if(campaignCheck)
                    {
                        var first=business.HiredOn.Keys.First();
                        var shifts=new WorkSchedule(pendingShifts.Shifts.ToDictionary(p=>p.Key,
                            p=>new EmployeeShift(p.Key==first?ShiftKind.FullDay:ShiftKind.Off,p.Value.Fatigue)));
                        business.SaveCampaign(business.Generation,seats,shifts,purchases,CampaignAd.Flyer,spread:true);
                    }
                    if(trainingCheck) business.SaveTraining(business.Generation,business.HiredOn.Keys.First(),TrainingPolicy.Speed);
                }
                else
                {
                    Click("Resume0");
                    Check(business.UsesPolicies && business.Policy==ServicePolicy.Turnover,"policy");
                    Check(business.UsesTraining==trainingCheck,"training format");
                    Check(business.UsesCustomers==customerCheck,"customer format");
                    Check(business.UsesCampaigns==campaignCheck,"campaign format");
                    if(campaignCheck)
                        Check(business.CurrentCampaign?.Spread==true && business.CurrentCosts.Campaign.AdCost==300,"campaign");
                    if(customerCheck) Check(business.Customers.Day==business.History.Count+1,"customer day");
                    if(trainingCheck) Check(business.PlannedTraining(business.HiredOn.Keys.First())==TrainingPolicy.Speed,"training policy");
                    if(stage==prefix+"open")
                    {
                        Check(business.Draft!=null,"draft");
                        Click("ModeAutomatic"); Click("Open"); Click("ConfirmOpen");
                        for(int i=0;i<5;i++) Click("Step");
                        Check(multi.Policy==business.Policy && multi.Time==5 && (campaignCheck || multi.Occupied.Any()),"playing");
                    }
                    else if(stage==prefix+"close")
                    {
                        Check(multi.Time==5 && multi.Policy==business.Policy,"replay");
                        Click("Run");
                        for(int i=0;i<60 && multi.Running;i++){nextTick=0;UpdateMulti();}
                        Check(page==FloorPage.Summary && business.History.Single().Policy==business.Policy,"posted");
                    }
                    else
                    {
                        Check(stage==prefix+"next" && business.Phase==BusinessPhase.Posted,"posted again");
                        Click("NextDay");
                        if(trainingCheck) Check(business.History.Single().NextTraining.Values.Any(g=>g.Speed.Points>0),"experience");
                        Check(business.CurrentPlan.Day==2 && business.Policy==ServicePolicy.Turnover,"next");
                        if(campaignCheck)
                            Check(business.CurrentCampaign==null && business.History.Single().Visits.Any(
                                v=>v.Source==ArrivalSource.Advertisement),"campaign reset");
                    }
                }
                File.WriteAllText(Path.Combine(root,stage+".txt"),
                    $"checks={checks} format={business.RuleVersion} policy={business.Policy} phase={business.Phase} balance={business.Balance}");
                return;
            }
            if(verifyEquipmentOnly)
            {
                Click("Business");
                void OpenShop()
                {
                    Click("Open"); Click("ConfirmOpen");
                    Check(page==FloorPage.Shop && business.UsesEquipment,"format 6");
                }
                void EndShop()
                {
                    Click("Run");
                    for(int i=0;i<60 && multi.Running;i++){nextTick=0;UpdateMulti();}
                    Check(page==FloorPage.Summary,"posted");
                }
                string progress=null;
                if(stage=="h13-start")
                {
                    Click("NewBusiness"); Click("CreateTeam"); Click("ModeAutomatic");
                    Check(business.RuleVersion==6,"new");
                    Shot("01-opening");
                    Click("Store"); Click("Item1"); Shot("02-locked");
                    Check(!Find("ToggleItem").interactable,"requires waiting");
                    Click("Item0"); Click("ToggleItem"); Shot("03-waiting");
                    Click("Item3"); Click("ToggleItem"); Shot("04-short");
                    Check(business.Quote(pendingShifts,purchases).Shortfall(business.Balance)>0,"shortfall");
                    Click("CostReview"); Check(!Find("ConfirmOpen").interactable,"blocked"); Click("Back");
                    Click("Store"); Click("Item3"); Click("ToggleItem"); Click("Back");
                    for(int n=1;n<=4;n++)
                    {
                        if(n==3) { Click("Manage"); Click("Candidate"); Click("Hire"); Click("Back"); }
                        OpenShop(); EndShop(); Click("NextDay");
                    }
                    Click("Store"); Click("Item2"); Click("ToggleItem"); Shot("05-seat"); Click("Back");
                    foreach(var id in pendingShifts.Shifts.Where(x=>x.Value.Kind==ShiftKind.Off).Select(x=>x.Key).ToArray())
                        Click("Shift"+id);
                    Check(pendingShifts.Shifts.Values.All(s=>s.StatusAt(0)==ShiftStatus.Available),"manual staffing");
                    progress=$"days={business.History.Count} balance={business.Balance} purchase={purchases}";
                    Click("Exit");
                }
                else if(stage=="h13-draft")
                {
                    Click("Resume0");
                    Check(day==5 && purchases==Equipment.FifthSeat && business.Owned==Equipment.WaitingArea,"draft");
                    Click("ModeAutomatic"); Shot("06-draft");
                    Click("Open"); Shot("07-costs"); Click("ConfirmOpen");
                    Check(multi.SeatCount==5,"five seats");
                    for(int t=0;t<7;t++) Click("Step");
                    Check(multi.Occupied.Count()==5,"all five");
                    Shot("08-shop");
                    progress=$"days={business.History.Count} balance={business.Balance} occupied={multi.Occupied.Count()}";
                    Click("Exit");
                }
                else
                {
                    Click("Resume0");
                    Check(multi.SeatCount==5 && multi.Time==7 && multi.Occupied.Count()==5 && business.CurrentCosts.Purchase==3000,"replay");
                    Shot("09-resumed");
                    EndShop(); Click("NextDay");
                    Check(business.CurrentPlan.Kind==ArrivalKind.Busy && pendingShifts.Shifts.Values.Count(s=>s.Kind==ShiftKind.FullDay)==5,"busy forecast");
                    Shot("09b-forecast");
                    Click("Store"); Click("Item1"); Click("ToggleItem");
                    Shot("10-comfort"); Click("Item3"); Click("ToggleItem"); Shot("11-rest"); Click("Back");
                    OpenShop();
                    Check(multi.WaitingPatience==5 && business.CurrentCosts.Maintenance==95,"all");
                    EndShop(); Shot("12-summary");
                    for(int n=7;n<=14;n++)
                    {
                        business.PrepareNext(business.Generation);
                        multi=null; day++; ResetStaffing();
                        StartBusiness(false);
                        for(int i=0;!multi.Finished && i<60;i++) Check(multi.Advance(multi.Revision),"automatic day");
                        business.Close(business.Generation);
                    }
                    page=FloorPage.Summary;
                    DrawMulti();
                    Check(business.History.Sum(d=>d.Costs.Purchase)==6100 &&
                        business.Balance==2500+business.History.Sum(d=>d.Net),"once");
                    Click("Analyze"); Click("Tab6"); Click("Review2"); Shot("13-invest");
                    Click("ReviewDetails"); Shot("13b-details"); Click("ReviewDetails");
                    Click("Review1"); Shot("14-usage"); Click("Window30"); Click("Filter"); Click("Review3"); Shot("15-filter"); Click("Back");
                    Click("NextDay"); Click("Store"); Click("Item2"); Shot("16-owned"); Click("Back");
                    Click("ModeManual"); OpenShop(); Click("Step"); Click("Assign5"); Shot("17-manual"); Click("CommitSeat");
                    Check(multi.Occupied.Any(v=>v.Seat==5),"manual fifth seat");
                    progress=$"days={business.History.Count} balance={business.Balance} purchased=6100";
                }
                File.WriteAllText(Path.Combine(root,stage+".txt"),$"{Screen.width}x{Screen.height} checks={checks} {progress}");
                return;
            }
            if(verifyStaffingOnly)
            {
                Click("Business");
                void FinishShift()
                {
                    Click("Run");
                    for(int i=0;i<60 && multi.Running;i++){nextTick=0;UpdateMulti();}
                    Check(page==FloorPage.Summary,"closed");
                }
                if(stage=="h12-start")
                {
                    Click("NewBusiness");
                    Shot("01-recruit");
                    Click("Foundstaff4"); Click("Foundstaff5"); Click("Foundstaff5"); Click("Foundstaff4");
                    Click("CreateTeam");
                    Check(business.RuleVersion==5 && business.HiredOn.Count==4,"format");
                    Click("ModeAutomatic");
                    Shot("02-opening");
                    Click("Waiting"); Click("Waiting"); Click("Open"); Click("ConfirmOpen");
                    FinishShift();
                    Click("NextDay");
                    Click("Open"); Click("ConfirmOpen");
                    FinishShift();
                    Click("NextDay");
                    Click("Manage"); Click("Candidate");
                    Shot("03-hire");
                    Click("Hire"); Click("Back");
                    Click("Policy2");
                    Click("Shiftstaff");
                    Check(NewHires.Length==1 && business.HiredOn.Count==4,"pending");
                    Click("Exit");
                }
                else
                {
                    Click("Resume0");
                    Check(day==3 && business.Draft!=null && NewHires.Length==1,"resumed");
                    Click("ModeAutomatic");
                    Shot("04-draft");
                    Click("Open"); Shot("05-costs"); Click("ConfirmOpen");
                    Check(business.HiredOn.Count==5 && business.CurrentCosts.Hiring==3000,"hired");
                    for(int i=0;i<8;i++) Click("Step");
                    Shot("06-shop"); Click("Duty"); Shot("07-duty"); Click("Back");
                    FinishShift(); Shot("08-summary"); Click("StaffResult"); Shot("09-result"); Click("Back");
                    Click("NextDay");
                    for(int n=4;n<=14;n++)
                    {
                        if(n==14)
                        {
                            page=FloorPage.Prepare;
                            DrawMulti();
                            Click("Policy4"); Shot("10-regulars");
                            Click("Manage"); Shot("11-profile"); Click("Back");
                        }
                        StartBusiness(false);
                        for(int i=0;!multi.Finished && i<60;i++) Check(multi.Advance(multi.Revision),"auto");
                        business.Close(business.Generation);
                        if(n<14)
                        {
                            business.PrepareNext(business.Generation);
                            multi=null; day++; ResetStaffing();
                        }
                    }
                    page=FloorPage.Summary;
                    DrawMulti();
                    Click("Analyze"); Click("Tab4"); Shot("12-payroll");
                    Click("Tab5"); Shot("13-staff"); Click("Window30"); Click("Filter"); Click("Back");
                    Click("NextDay"); Click("ModeManual"); Click("Open"); Click("ConfirmOpen"); Click("Step");
                    if(!multi.CanSeat) for(int i=0;i<5 && !multi.CanSeat;i++) Click("Step");
                    Click("Assign"); Shot("14-manual");
                    Check(business.History.Count==14 && business.History.Sum(d=>d.Costs.Hiring)==3000,"costs");
                    Check(business.Balance==2500+business.History.Sum(d=>d.Net),"closing balance");
                }
                File.WriteAllText(Path.Combine(root,stage+".txt"),$"{Screen.width}x{Screen.height} checks={checks} days={business?.History.Count} balance={business?.Balance}");
                return;
            }
            if (stage.StartsWith("g11-", StringComparison.Ordinal))
            {
                bool Has(string value) => multiRoot.GetComponentsInChildren<Text>().Any(t=>t.text.Contains(value));
                Click("Business");
                if (stage=="g11-start")
                {
                    Click("NewBusiness");
                    Check(business.RuleVersion==4 && Has("来店予測"),"format");
                    Click("Seats4");
                    Click("ModeAutomatic");
                    Shot("01-opening");
                    var initial=business.CurrentPlan;
                    Click("Buy");
                    Click("CancelBuy");
                    Check(initial==business.CurrentPlan && seats==4 && openingMode==ServiceMode.Automatic,"cancel");
                    Click("Open");
                    Click("Run");
                    for(int i=0;i<50 && multi.Running;i++){ nextTick=0; UpdateMulti(); }
                    Check(page==FloorPage.Summary && Has("実績 8人"),"first result");
                    Click("NextDay");
                    Click("Buy");
                    Click("ConfirmBuy");
                    for(int n=2;n<=14;n++)
                    {
                        if(n==14)
                        {
                            page=FloorPage.Prepare;
                            DrawMulti();
                            Check(Has("終日多め"),"busy morning");
                            Shot("01b-busy");
                            Click("Open");
                        }
                        else if(n>2) StartBusiness(false);
                        for(int i=0;i<60 && !multi.Finished;i++) Check(multi.Advance(multi.Revision),"auto");
                        Check(multi.Finished,"finish");
                        business.Close(business.Generation);
                        if(n==14)
                        {
                            page=FloorPage.Summary;
                            DrawMulti();
                            Check(Has("猶予4回切れ") && Has("実績 10人"),"busy result");
                            Shot("01c-result");
                        }
                        business.PrepareNext(business.Generation);
                        day++;
                        multi=null;
                    }
                    page=FloorPage.Prepare;
                    DrawMulti();
                    Check(day==15 && business.PurchaseDay==2,"morning");
                    File.WriteAllText(Path.Combine(root,"morning.txt"),string.Join(",",business.CurrentPlan.Guests)+business.CurrentPlan.Outlook);
                    Check(business.History.Count==14 && business.Balance==49950,"first process");
                }
                else
                {
                    Click("Resume0");
                    Check(day==15 && File.ReadAllText(Path.Combine(root,"morning.txt"))==
                        string.Join(",",business.CurrentPlan.Guests)+business.CurrentPlan.Outlook,"resume");
                    Click("ModeAutomatic");
                    Shot("02-forecast");
                    Click("Open");
                    Click("Run");
                    for(int i=0;i<60 && multi.Running;i++){nextTick=0;UpdateMulti();}
                    Check(page==FloorPage.Summary && Has("希望一致") && Has(business.CurrentPlan.Outlook),"summary");
                    Shot("03-summary");
                    long gen=business.Generation;
                    Click("Analyze");
                    Check(Has("前期 2～8日") && Has("第9～15日"),"window");
                    Check(Has("26,320") && Has("22,860") && Has("+3,460") && Has("21/51"),"comparison");
                    Shot("04-store");
                    Click("Tab1"); Shot("05-staff");
                    Click("Tab2"); Shot("06-guests");
                    Click("Window30"); Click("Tab0");
                    Check(Has("前期間 —"),"short");
                    Shot("07-month");
                    for(int i=0;i<5;i++) Click("Filter");
                    Check(analysisFilter==ArrivalKind.Busy,"filter");
                    Shot("08-busy");
                    Click("Tab3");
                    Shot("09-days");
                    int busy=business.Plans.Last(p=>p.Kind==ArrivalKind.Busy).Day;
                    Click("Detail"+busy);
                    Check(Has("繁忙") && business.History[busy-1].Visits.Count==10,"receipts");
                    Shot("10-receipts");
                    Click("Back");
                    Check(analysisTab==3 && analysisFilter==ArrivalKind.Busy,"return");
                    Click("Filter");Click("NextRows");Click("Detail10");Click("Back");
                    Check(analysisOffset==5,"offset");
                    Click("Back");
                    Click("History");Click("Older");Click("Day10");
                    Click("Analyze");Click("Back");
                    Check(chosenDay==9 && page==FloorPage.History,"day");
                    Click("Back");
                    Check(page==FloorPage.Summary && gen==business.Generation,"read-only");
                    Click("NextDay");Click("Analyze");Click("Back");
                    Check(page==FloorPage.Prepare,"prepare");
                }
                File.WriteAllText(Path.Combine(root,stage+".txt"),$"{Screen.width}x{Screen.height} checks={checks} days={business?.History.Count} balance={business?.Balance}");
                return;
            }
            if (stage.StartsWith("g10-", StringComparison.Ordinal))
            {
                bool Shows(string value) => multiRoot.GetComponentsInChildren<Text>().Any(t => t.text.Contains(value));
                Click("Business");
                void Complete()
                {
                    Click("Run");
                    for (int i = 0; i < 50 && multi.Running; i++) { nextTick = 0; UpdateMulti(); }
                    Check(page == FloorPage.Summary && business.History.Count == day, "posted");
                    Check(business.History.Last().Sales == multi.Sales, "sales");
                }
                if (stage == "g10-start")
                {
                    Click("NewBusiness");
                    Click("Progress");
                    Check(Shows("経験 0") && Shows("0 / 3"), "initial");
                    Shot("01-initial");
                    Click("Back");
                    Click("ModeAutomatic");
                    for (int d = 1; d <= 4; d++)
                    {
                        Click("Open");
                        Complete();
                        Click("Progress");
                        Check(Shows("経験 ") && Shows("翌日から反映"), "result");
                        Shot("02-result-" + d);
                        Click("Back");
                        Click("NextDay");
                    }
                    Click("Exit");
                }
                else
                {
                    Click("Resume0");
                    Check(day == 5 && business.Phase == BusinessPhase.Preparing, "resume morning");
                    Click("Progress");
                    Shot("03-morning");
                    Check(Shows("希望　") && Shows("得意"), "regular and skill");
                    Click("StaffDetail0");
                    Shot("04-skill");
                    Click("Back");
                    Click("Back");
                    Click("ModeSemiAutomatic");
                    Click("Open");
                    Click("Step");
                    Click("Assign");
                    Check(Shows("おすすめ") && Shows("希望の担当で案内可能"), "recommendation");
                    Shot("05-assign");
                    Click("Guest2");
                    Check(standalone.Employees[employeeIndex].character_id == multi.Opening.Preferred(selected.Guest), "guest change");
                    Click("Guest1");
                    int other = (employeeIndex + 1) % standalone.Employees.Length;
                    Click("Employee"+other);
                    Check(Shows("おすすめ") && employeeIndex == other, "manual");
                    Shot("06-override");
                    Click("CommitSeat");
                    Click("Cycle");
                    Complete();
                    Shot("07-summary");
                    Click("Progress");
                    Check(Shows("希望どおりの案内　0 / 8 件"), "daily matches");
                    Shot("08-growth");
                    Click("Receipts");
                    Check(Shows("手動で変更"), "override detail");
                    Shot("09-receipts");
                    Click("Back");
                    Click("Back");
                    long generation = business.Generation;
                    Click("History");
                    Click("Older");
                    Click("Day1");
                    Click("Progress");
                    Check(Shows("第1日　閲覧中") && Shows("常連 0 人") && Find("NextDay") == null, "past only");
                    Shot("10-history");
                    Click("Receipts");
                    Check(Shows("第1日　閲覧中"), "past receipts");
                    Click("Back");
                    Click("Back");
                    Click("Back");
                    Check(page == FloorPage.Summary && generation == business.Generation, "read only");
                }
                File.WriteAllText(Path.Combine(root, stage + ".txt"), $"{Screen.width}x{Screen.height} checks={checks}");
                return;
            }
            if (stage.StartsWith("f9-", StringComparison.Ordinal))
            {
                Canvas.ForceUpdateCanvases();
                Capture(Path.Combine(root, "00-menu.png"), Screen.width, Screen.height);
                Click("Business");
                void Finish()
                {
                    Click("Run");
                    for (int i = 0; i < 40 && multi.Running; i++) { nextTick = 0; UpdateMulti(); }
                    Check(page == FloorPage.Summary && multi.Finished && business.History.Count == day, "close");
                    var d = business.History.Last();
                    Check(d.Sales == multi.Sales && business.Balance == d.Opening + d.Sales - d.Expenses, "balance");
                }
                if (stage == "f9-start")
                {
                    Click("NewBusiness");
                    Click("Seats4");
                    Click("ModeAutomatic");
                    Click("Open");
                    Finish();
                    Click("NextDay");
                    Check(day == 2 && business.Balance == business.History[0].Closing, "carry");
                    Shot("01-open");
                    Click("Buy");
                    Click("CancelBuy");
                    Click("Buy");
                    Shot("02-confirm");
                    Click("ConfirmBuy");
                    Check(multi.WaitingCapacity == 3 && business.PurchaseDay == 2, "purchase");
                    Click("Exit");
                }
                else
                {
                    Click("Resume0");
                    Check(day == 2 && multi.WaitingCapacity == 3 && multi.Mode == ServiceMode.Automatic, "restart");
                    Click("Step");
                    Shot("03-shop");
                    Finish();
                    Check(business.History.Last().Expenses == 850, "cost");
                    Shot("04-close");
                    Click("NextDay");
                    Check(Find("Buy") == null && business.CurrentCosts.Total == 350, "owned");
                    Shot("05-owned");
                    Click("Open");
                    Finish();
                    Click("History");
                    Click("Day2");
                    Check(chosenDay == 1 && business.Balance == 1000 + business.History.Sum(d => d.Net), "history");
                    Shot("06-history");
                    Click("Receipts");
                    Check(business.History[chosenDay].Visits.Sum(v => v.Paid ?? 0) == 4700, "receipts");
                    Shot("07-receipts");
                    Click("Back");
                    Click("Back");
                    Click("Exit");
                    Click("Business");
                    Click("Resume0");
                    Check(page == FloorPage.Summary && business.History.Count == 3, "restore posted");
                    Click("NextDay");
                    Click("History");
                    Click("Back");
                    Check(page == FloorPage.Prepare && day == 4, "prepare return");
                    Check(business.History.Select(x => x.Closing).SequenceEqual(new long[] { 5220, 9070, 13280 }), "three day totals");
                    Click("ModeManual");
                    Click("Open");
                    for (int i = 0; i < 20; i++) Click("Step");
                    var quiet = business.History.Last();
                    Check(page == FloorPage.Summary && quiet.Sales == 0 && quiet.Net == -350 &&
                        quiet.Count(VisitStatus.Timeout) + quiet.Count(VisitStatus.Closing) + quiet.Count(VisitStatus.Full) == 8, "no seats assigned");
                    Shot("08-departures");
                    Click("History");
                    Click("Older");
                    Click("Day1");
                    Check(chosenDay == 0 && !Find("Older").IsInteractable(), "first day");
                    Click("Newer");
                    Check(chosenDay == 3 && !Find("Newer").IsInteractable(), "fourth day");
                }
                File.WriteAllText(Path.Combine(root, stage + ".txt"),
                    $"{Screen.width}x{Screen.height} checks={checks} " + (business == null ? "saved" :
                    string.Join(" ", business.History.Select(d => $"{d.Day}/{d.Sales}/{d.Expenses}/{d.Closing}"))));
                return;
            }
            Click("OpenMulti");
            string record = Path.Combine(root, "checkpoint.txt");
            string Snapshot() => $"{multi.Time}|{multi.Generation}|{multi.Sales}|" +
                string.Join(";", multi.Visits.Select(v => $"{v.Id:N},{v.Status},{v.Seat},{v.Employee},{v.Phase},{v.State?.Seed},{v.State?.Turns},{v.Intervening},{v.Paid}"));
            if (stage == "f8-start")
            {
                Check(page == FloorPage.Setup && seats == 2 && openingMode == ServiceMode.SemiAutomatic, "defaults");
                Click("Seats4");
                Click("StartDay");
                Click("Step");
                Check(multi.CanSeat && multi.Queue.Count() == 2, "queue");
                for (int i = 1; i <= 4; i++)
                {
                    while (!multi.CanSeat && multi.Time < 7) Click("Step");
                    int t = multi.Time;
                    Click("Assign");
                    if (i == 2)
                    {
                        Check(!Find("Employee0").IsInteractable(), "busy");
                        Shot("01-seating");
                    }
                    Click("CommitSeat");
                    Check(multi.Time == t && multi.Occupied.Count() == i, "seated " + i);
                }
                Check(multi.Time == 6 && multi.Occupied.Select(v => v.Employee).Distinct().Count() == 4, "four");
                Shot("02-floor");
                Click("Visit4");
                Click("Take");
                Shot("03-intervene");
                int before = multi.Generation;
                Click("Reservematch_partner");
                Check(multi.Generation == before && multi.Time == 6 && multi.Occupied.Last().Reservation != null, "reserve only");
                Click("Step");
                Check(multi.Time == 7 && multi.Occupied.Last().Phase == PlayPhaseV3.Unread && !Find("Step").IsInteractable(), "unread");
                File.WriteAllText(record, Snapshot());
            }
            else if (stage == "f8-resume")
            {
                Check(Snapshot() == File.ReadAllText(record) && !multi.Running && multi.SeatCount == 4, "resume");
                Click("Visit4");
                Shot("04-resume");
                Click("Read");
                Click("End");
                Click("Confirm");
                var v = selected;
                int fee = v.Score.Fee;
                int prior = multi.Sales;
                Click("Settle");
                Check(multi.Sales == prior + fee && multi.Settle(0, v.Id) == v && multi.Sales == prior + fee, "receipt");
                Click("Visit1");
                Frames();
                Click("Take");
                Click("ReturnAuto");
                Check(!multi.Occupied.Any(x => x.Intervening), "returned");
                Click("Cycle");
                Check(multi.Mode == ServiceMode.Automatic, "auto mode");
                Click("Run");
                Click("Pause");
                Check(!multi.Running && multi.Time == 7, "pause");
                Click("Run");
                for (int i = 0; i < 32 && multi.Running; i++) { nextTick = 0; UpdateMulti(); }
                Check(multi.Finished && page == FloorPage.Ledger && multi.Visits.Count == 8 &&
                    multi.Completed >= 4 && multi.Sales == multi.Visits.Sum(x => x.Score?.Fee ?? 0), "daily");
                Shot("05-ledger");
                File.WriteAllText(Path.Combine(root, "paid.txt"), Snapshot());
                Click("Receipt4");
                Check(selected.Id == v.Id && Find("Settle") == null, "paid history");
                Click("Shop");
                Click("Exit");
                Click("OpenMulti");
                Check(page == FloorPage.Ledger && Snapshot() == File.ReadAllText(Path.Combine(root, "paid.txt")), "reopen paid");
                var paidDay = multi;
                Click("NextDay");
                Click("ModeSemiAutomatic");
                Click("StartDay");
                Check(day == 2 && multi.Sales == 0 && multi.Time == 0, "separate day");
                Click("Step");
                Click("Step");
                Click("Step");
                for (int i = 1; i <= 4; i++)
                {
                    while (!multi.CanSeat && multi.Time < 7) Click("Step");
                    Click("Assign");
                    Click("CommitSeat");
                }
                while (multi.Time < 11) Click("Step");
                Check(multi.Occupied.Count() == 4 && multi.Queue.Count() == 2 &&
                    multi.Remaining(multi.Queue.First()) == 1, "full queue");
                Shot("06-queue");
                Click("Visit4");
                Frames();
                Click("Take");
                Check(!Find("Switch").IsInteractable() && selected.History.Last().Kind == EntryKindV3.Switch,
                    "consecutive switch rejected");
                Click("ReturnAuto");
                var eligible = multi.Occupied.First(v => v.Session.CheckSwitch("B") == SwitchBlock.None);
                Click("Visit" + eligible.Seat);
                Frames();
                Click("Take");
                Click("Switch");
                Click("ChooseB");
                Click("Step");
                Click("Visit" + eligible.Seat);
                Check(selected.History.Last().Kind == EntryKindV3.Switch &&
                    multi.Visits[4].Status == VisitStatus.Timeout, "switch and timeout");
                Frames();
                Click("Read");
                Click("ReturnAuto");
                Check(page == FloorPage.Shop && !multi.Occupied.Any(v => v.Intervening), "resume after switch");
                Click("Exit");
                Check(paidDay.Sales == 4060, "first day intact");
                File.WriteAllText(Path.Combine(root, stage + ".txt"),
                    $"{Screen.width}x{Screen.height} checks={checks} completed={paidDay.Completed} sales={paidDay.Sales} generation={paidDay.Generation}");
                return;
            }
            else throw new ArgumentException(stage);
            File.WriteAllText(Path.Combine(root, stage + ".txt"),
                $"{Screen.width}x{Screen.height} checks={checks} completed={multi.Completed} sales={multi.Sales} generation={multi.Generation}");
        }
    }
}
