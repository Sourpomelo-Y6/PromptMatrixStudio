using System;
using System.Collections;
using System.IO;
using PromptMatrixGame.Rules;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PromptMatrixGame
{
    public sealed partial class GameScreen : MonoBehaviour
    {
        private DemoSession standalone = new DemoSession();
        private DemoSession session => serviceMode ? serviceV2?.Session ?? service.Session : standalone;
        private Font font;
        private InputField manifest;
        private Text title, loadedPath, notice;
        private Button loadButton;
        private SingleSeatService service;
        private SingleSeatServiceV2 serviceV2;
        private bool CanOfferService => session.SupportsService || (session.UsesGauges && session.Independent);
        private ServicePhase DeskPhase => serviceV2?.Phase ?? service.Phase;
        private bool DeskCanLeave => serviceV2?.CanLeave ?? service.CanLeave;
        private bool DeskOccupied => serviceV2?.SeatOccupied ?? service.SeatOccupied;
        private bool DeskReload => serviceV2?.ReloadRequired ?? service.ReloadRequired;
        private string DeskError => serviceV2 == null ? service.SaveError :
            serviceV2.SaveError == null || serviceV2.ReloadRequired ? serviceV2.SaveError :
            serviceV2.SaveError.StartsWith("営業を保存できません", StringComparison.Ordinal)
                ? "保存できません。保存先を確認し、もう一度操作してください。"
                : "操作できません。素材と選択内容を確認してください。";
        private void CloseDesk()
        {
            serviceV2?.Dispose();
            serviceV2 = null;
            unreadResume = null;
            if (service?.Session.Independent == true) service.Session.Dispose();
            service = null;
        }

        private bool serviceMode;
        private string serviceSaveRoot, serviceLoadError;
        private RectTransform choices, result;
        private Camera cameraView;
        private readonly Color panelColor = new Color(0.14f, 0.17f, 0.22f);
        private IEnumerator Start()
        {
            Application.runInBackground = true;
            font = Font.CreateDynamicFontFromOSFont(new[] { "Yu Gothic", "Meiryo", "Noto Sans CJK JP" }, 18);
            BuildScreen();
            var args = Environment.GetCommandLineArgs();
            var rule2Test = Argument(args, "--verify-rule2");
            if (!string.IsNullOrWhiteSpace(rule2Test))
            {
                if (!Debug.isDebugBuild) { Application.Quit(1); yield break; }
                yield return null;
                try { VerifyRule2Screen(PackageReader.Resolve(rule2Test)); Application.Quit(0); }
                catch (Exception ex) { Debug.LogException(ex); Application.Quit(1); }
                yield break;
            }
            manifest.text = Argument(args, "--manifest");
            if (!string.IsNullOrWhiteSpace(manifest.text)) LoadPackage();
            var report = Argument(args, "--verify-report");
            var saveVerification = Argument(args, "--service-save-stage");
            if (!string.IsNullOrEmpty(report) || !string.IsNullOrEmpty(saveVerification))
            {
                serviceSaveRoot = Argument(args, "--service-save-root");
                testBusinessRoot = serviceSaveRoot;
                if (!Debug.isDebugBuild || string.IsNullOrWhiteSpace(serviceSaveRoot))
                {
                    Debug.LogError("Development build and a temporary service save root are required.");
                    Application.Quit(1);
                    yield break;
                }
            }
            else serviceSaveRoot = Path.Combine(Application.persistentDataPath, "Debug", "SingleSeatService");
            if (!string.IsNullOrEmpty(saveVerification))
            {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                if (saveVerification=="i19-year" || saveVerification=="i19-neutral" || saveVerification=="i18-year" || saveVerification=="i17-year" || saveVerification=="i16-year" || saveVerification=="i15-year" || saveVerification=="h11-year" || saveVerification=="i12-year" || saveVerification=="i13-year" || saveVerification=="i14-year")
                {
                    try
                    {
                        var root = PackageReader.Resolve(serviceSaveRoot);
                        var results = Path.GetDirectoryName(root);
                        if (Path.GetFileName(results) != "TestResults" || !Path.GetFileName(root).StartsWith(saveVerification=="i19-year" || saveVerification=="i19-neutral" ? "19IP-" : saveVerification=="i18-year" ? "18IP-" : saveVerification=="i17-year" ? "17IP-" : saveVerification=="i16-year" ? "16IP-" : saveVerification=="i15-year" ? "15IP-" : saveVerification=="i14-year" ? "14IP-" : saveVerification=="i13-year" ? "13IP-" : saveVerification=="i12-year" ? "12IP-" : "11HP-", StringComparison.Ordinal))
                            throw new InvalidOperationException("長期検証専用の一時領域を指定してください。");
                        void RenderWindow(Rules.BusinessSave sample, int window)
                        {
                            business = sample;
                            page = FloorPage.Analysis;
                            analysisWindow = window;
                            trainingByPolicy = sample.UsesTraining;
                            analysisTab = sample.UsesGoals ? 11 : sample.UsesCampaigns ? 10 : sample.UsesCustomers ? 9 : sample.UsesTraining ? 8 : sample.UsesPolicies ? 7 : sample.UsesStaffing ? 4 : 0;
                            DrawMulti();
                            Canvas.ForceUpdateCanvases();
                        }
                        if (saveVerification=="i19-year" || saveVerification=="i19-neutral")
                            Rules.GoalYearChecks.Run19(root,PackageReader.Resolve,false,saveVerification=="i19-neutral",RenderWindow);
                        else if (saveVerification=="i18-year") Rules.GoalYearChecks.Run(root, PackageReader.Resolve, false, RenderWindow);
                        else if (saveVerification=="i17-year") Rules.BusinessSave.VerifyStaffingYear(root, PackageReader.Resolve, false, RenderWindow, true, true, true, true, true, true);
                        else if (saveVerification=="i16-year") Rules.BusinessSave.VerifyStaffingYear(root, PackageReader.Resolve, false, RenderWindow, true, true, true, true, true);
                        else if (saveVerification=="i15-year") Rules.BusinessSave.VerifyStaffingYear(root, PackageReader.Resolve, false, RenderWindow, true, true, true, true);
                        else if (saveVerification=="i14-year") Rules.BusinessSave.VerifyStaffingYear(root, PackageReader.Resolve, false, RenderWindow, true, true);
                        else if (saveVerification=="i13-year") Rules.BusinessSave.VerifyStaffingYear(root, PackageReader.Resolve, false, RenderWindow, true);
                        else if (saveVerification=="i12-year") Rules.BusinessSave.VerifyStaffingYear(root, PackageReader.Resolve, false, RenderWindow);
                        else Rules.BusinessSave.VerifyYears(root, PackageReader.Resolve, false, RenderWindow);
                        Application.Quit(0);
                    }
                    catch(Exception ex) { Debug.LogException(ex); Application.Quit(1); }
                    yield break;
                }
#endif
                if (saveVerification.StartsWith("h19-", StringComparison.Ordinal) || saveVerification.StartsWith("h18-", StringComparison.Ordinal) || saveVerification.StartsWith("h17-", StringComparison.Ordinal) || saveVerification.StartsWith("h16-", StringComparison.Ordinal) || saveVerification.StartsWith("h15-", StringComparison.Ordinal) || saveVerification.StartsWith("h14-", StringComparison.Ordinal) || saveVerification.StartsWith("f14-", StringComparison.Ordinal) || saveVerification.StartsWith("f16-", StringComparison.Ordinal) || saveVerification.StartsWith("f17-", StringComparison.Ordinal) || saveVerification.StartsWith("f15-", StringComparison.Ordinal) || saveVerification.StartsWith("h13-", StringComparison.Ordinal) || saveVerification.StartsWith("h12-", StringComparison.Ordinal) || saveVerification.StartsWith("g11-", StringComparison.Ordinal) || saveVerification.StartsWith("g10-", StringComparison.Ordinal) || saveVerification.StartsWith("f9-", StringComparison.Ordinal) || saveVerification.StartsWith("f8-", StringComparison.Ordinal))
                {
                    yield return null;
                    System.Collections.IEnumerator continuation;
                    try { VerifyMulti(saveVerification, out continuation); }
                    catch (Exception ex) { Debug.LogException(ex); Application.Quit(1); yield break; }
                    while (continuation != null)
                    {
                        try { if (!continuation.MoveNext()) break; }
                        catch (Exception ex) { Debug.LogException(ex); Application.Quit(1); yield break; }
                        yield return continuation.Current;
                    }
                    Application.Quit(0);
                    yield break;
                }
                if (saveVerification.StartsWith("i5-", StringComparison.Ordinal) || saveVerification.StartsWith("g6-", StringComparison.Ordinal) || saveVerification == "v4-floor" || saveVerification == "v4-visit" || saveVerification == "v4-art" || saveVerification == "solo-art") yield return null;
                try
                {
                    Refresh();
                    VerifyServiceSave(saveVerification, Argument(args, "--service-save-report"));
                    if (saveVerification == "g6-h1-play") yield break;
                    Application.Quit(0);
                }
                catch (Exception ex) { Debug.LogException(ex); Application.Quit(1); }
                yield break;
            }
            if (!string.IsNullOrWhiteSpace(report))
            {
                var passed = false;
                try { Verification.Run(manifest.text, Argument(args, "--oracle"), report, session); passed = true; }
                catch (Exception ex) { Debug.LogException(ex); Application.Quit(1); }
                if (!passed) yield break;
                Refresh();
                var controlsPassed = false;
                try
                {
                    var folder = Path.GetDirectoryName(report);
                    VerifyButtons(Path.Combine(folder, "unity-ui-report.json"));
                    var normalRoot = Argument(args, "--normal-root");
                    if (!string.IsNullOrEmpty(normalRoot))
                    {
                        Verification.RunNormal(normalRoot, Path.Combine(folder, "unity-normal-player-report.json"), session);
                        manifest.text = session.ManifestPath;
                        Refresh();
                        VerifyNormalButtons(normalRoot, Path.Combine(folder, "unity-normal-ui-report.json"));
                        VerifyServiceButtons(Path.Combine(folder, "unity-service-ui-report.json"));
                    }
                    controlsPassed = true;
                }
                catch (Exception ex) { Debug.LogException(ex); Application.Quit(1); }
                if (!controlsPassed) yield break;
                yield return null;
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(choices);
                LayoutRebuilder.ForceRebuildLayoutImmediate(result);
                yield return null;
                var capture = Argument(args, "--capture");
                var captured = false;
                try
                {
                    Capture(capture);
                    exchangeView.Find("Return").GetComponent<Button>().onClick.Invoke();
                    var previewRoot = Argument(args, "--preview-root");
                    if (!string.IsNullOrEmpty(previewRoot))
                    {
                        var folder = Path.GetDirectoryName(report);
                        Verification.RunPreview(previewRoot, Path.Combine(folder, "unity-preview-player-report.json"));
                        VerifyPreviewButtons(previewRoot, Path.Combine(folder, "unity-preview-ui-report.json"));
                        Verification.RunNormalV3(previewRoot, Path.Combine(folder, "unity-normal-v3-player-report.json"));
                        VerifyNormalV3Buttons(previewRoot, Path.Combine(folder, "unity-normal-v3-ui-report.json"));
                    }
                    var normalFixtures = Argument(args, "--normal-root");
                    if (!string.IsNullOrEmpty(normalFixtures))
                        VerifyIndependentButtons(Path.Combine(normalFixtures, "independent"));
                    captured = true;
                }
                catch (Exception ex) { Debug.LogException(ex); Application.Quit(1); }
                if (captured) Application.Quit(0);
            }
            else Refresh();
        }
        public static string Argument(string[] args, string key)
        {
            var index = Array.IndexOf(args, key); return index >= 0 && index + 1 < args.Length ? args[index + 1] : "";
        }
        private RectTransform Rect(string name, Transform parent, float x, float y, float width, float height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchorMin = rect.anchorMax = new Vector2(0, 1); rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y); rect.sizeDelta = new Vector2(width, height); return rect;
        }
        private void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
        private Text Label(RectTransform rect, string value, int size = 18)
        {
            var text = rect.gameObject.AddComponent<Text>(); text.font = font; text.fontSize = size;
            text.color = new Color(0.94f, 0.95f, 0.98f); text.text = value; text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false; return text;
        }
        private Button Button(RectTransform rect, string value, Action action, bool enabled = true, bool selected = false)
        {
            var background = rect.gameObject.AddComponent<UnityEngine.UI.Image>();
            background.color = selected ? new Color(0.20f, 0.37f, 0.56f) : new Color(0.24f, 0.29f, 0.37f);
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = background; button.interactable = enabled;
            var colors = button.colors; colors.disabledColor = new Color(0.5f, 0.5f, 0.5f); button.colors = colors;
            button.onClick.AddListener(() => { action(); Refresh(); });
            var label = Label(Rect("Label", rect, 8, 4, rect.sizeDelta.x - 16, rect.sizeDelta.y - 8), value);
            label.alignment = TextAnchor.MiddleCenter;
            return button;
        }
        private RectTransform StackScroll(string name, float x, float y, float width, float height)
        {
            var panel = Rect(name, transformCanvas, x, y, width, height);
            panel.gameObject.AddComponent<UnityEngine.UI.Image>().color = panelColor;
            var viewport = Rect("Viewport", panel, 0, 0, width, height); viewport.gameObject.AddComponent<RectMask2D>();
            var content = Rect("Content", viewport, 0, 0, width, height);
            content.pivot = new Vector2(0, 1); content.anchorMin = content.anchorMax = new Vector2(0, 1);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>(); layout.padding = new RectOffset(16, 16, 14, 14);
            layout.spacing = 10; layout.childControlWidth = true; layout.childControlHeight = true; layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = panel.gameObject.AddComponent<ScrollRect>(); scroll.viewport = viewport; scroll.content = content;
            scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 30;
            return content;
        }
        private Transform transformCanvas;
        private void BuildScreen()
        {
            cameraView = FindObjectOfType<Camera>();
            var canvas = new GameObject("GameCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cameraView; canvas.planeDistance = 1;
            var scaler = canvas.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            // Keep the fixed exchange panels inside the window at both 4:3 and 16:9.
            scaler.referenceResolution = new Vector2(1400, 900);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            transformCanvas = canvas.transform;
            var background = Rect("Background", transformCanvas, 0, 0, 1400, 900); Stretch(background);
            background.gameObject.AddComponent<UnityEngine.UI.Image>().color = new Color(0.09f, 0.11f, 0.15f);
            title = Label(Rect("Title", transformCanvas, 24, 16, 1352, 40), "PromptMatrixGame　単独交流", 26);
            notice = Label(Rect("Notice", transformCanvas, 24, 62, 1352, 30), "");
            var input = Rect("Manifest", transformCanvas, 24, 102, 1148, 38);
            input.gameObject.AddComponent<UnityEngine.UI.Image>().color = panelColor;
            manifest = input.gameObject.AddComponent<InputField>();
            manifest.textComponent = Label(Rect("Text", input, 8, 6, 1132, 26), "", 16);
            manifest.textComponent.verticalOverflow = VerticalWrapMode.Truncate;
            manifest.placeholder = Label(Rect("Placeholder", input, 8, 6, 1132, 26), "出力済みmanifest.jsonのフルパスを貼り付け", 16);
            loadButton = Button(Rect("Load", transformCanvas, 1184, 102, 192, 38), "パッケージ読込", LoadPackage);
            loadedPath = Label(Rect("LoadedPath", transformCanvas, 24, 148, 1352, 38), "", 14);
            choices = StackScroll("Participants", 24, 196, 420, 680);
            result = StackScroll("Result", 460, 196, 916, 680);
            if (FindObjectOfType<EventSystem>() == null) new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }
        private void Clear(RectTransform parent)
        {
            foreach (Transform child in parent) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
        }
        private void RowText(RectTransform parent, string text, int size = 18, string name = "Text")
        {
            var rect = Rect(name, parent, 0, 0, parent.sizeDelta.x - 32, 30);
            var label = Label(rect, text, size);
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = Mathf.Max(size + 12, label.preferredHeight + 6);
        }
        private void RowButton(RectTransform parent, string text, Action action, bool enabled, bool selected = false, string name = "Button")
        {
            var rect = Rect(name, parent, 0, 0, parent.sizeDelta.x - 32, 40);
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = 40;
            Button(rect, text, action, enabled, selected);
        }
        private void LoadPackage()
        {
            if (serviceMode && !DeskCanLeave) return;
            serviceMode = false;
            CloseDesk();
            serviceLoadError = null;
            preview.Dispose();
            try
            {
                var path = PackageReader.Resolve(manifest.text);
                var package = PackageReader.Load(path, out var fingerprint);
                if (package.FullInteraction)
                {
                    session.ClearPackage();
                    preview.Open(package, path, fingerprint);
                    choices.anchoredPosition = result.anchoredPosition = Vector2.zero;
                }
                else session.Open(package, path, fingerprint);
            }
            catch (Exception ex) when (PackageReader.IsDataError(ex))
            {
                preview.Dispose();
                session.RejectLoad(manifest.text, ex);
            }
        }

        private void EnterService()
        {
            if (!CanOfferService || session.State != PlayState.Selection) return;
            if (service == null && serviceV2 == null && !TryLoadService()) return;
            serviceMode = true;
        }

        private bool TryLoadService()
        {
            try
            {
                if (!Application.isEditor && !Debug.isDebugBuild)
                    throw new InvalidOperationException("営業セーブにはDebugビルドが必要です。");
                if (standalone.UsesGauges)
                {
                    var restored = new SingleSeatServiceV2(standalone, serviceSaveRoot);
                    CloseDesk();
                    serviceV2 = restored;
                    unreadResume = restored.Session.CanContinue ? restored.Session : null;
                    viewingStore = false;
                }
                else
                {
                    var restored = new SingleSeatService(standalone, new ServiceSaveStore(standalone, serviceSaveRoot));
                    CloseDesk();
                    service = restored;
                }
                serviceLoadError = null;
                return true;
            }
            catch (Exception ex) when (PackageReader.IsDataError(ex))
            {
                serviceLoadError = standalone.UsesGauges
                    ? "営業を再開できません。セーブ形式・素材・保存先を確認してください。"
                    : "営業を再開できません：" + ex.Message;
                return false;
            }
        }

        private void LeaveService()
        {
            if (!DeskCanLeave) return;
            if (session.Independent)
            {
                CloseDesk();
            }
            serviceMode = false;
            session.ChooseParticipants();
        }

        private RectTransform modePanel;
        private Scrollbar participantBar;
        private DemoSession unreadResume;

        private void Refresh()
        {
            if (modePanel != null)
            {
                choices.GetComponentInParent<ScrollRect>().verticalScrollbar = null;
                participantBar.gameObject.SetActive(false);
                Destroy(participantBar.gameObject);
                modePanel.gameObject.SetActive(false);
                Destroy(modePanel.gameObject);
                modePanel = null;
            }
            result.parent.parent.gameObject.SetActive(true);
            if (finishDialog != null)
            {
                finishDialog.gameObject.SetActive(false);
                Destroy(finishDialog.gameObject);
                finishDialog = null;
            }
            CloseHistory();
            CloseZoom();
            if (exchangeView != null)
            {
                exchangeView.gameObject.SetActive(false);
                Destroy(exchangeView.gameObject);
                exchangeView = null;
            }
            manifest.interactable = !serviceMode;
            if (!serviceMode || DeskPhase != ServicePhase.Serving) viewingStore = false;
            if (!serviceMode || DeskPhase != ServicePhase.Seating) employeePage = null;
            if (floorView != null)
            {
                floorView.gameObject.SetActive(false);
                Destroy(floorView.gameObject);
                floorView = null;
            }
            Clear(choices); Clear(result);
            loadButton.interactable = !serviceMode || DeskCanLeave;
            if (preview.HasPackage && !session.HasPackage)
            {
                title.text = "PromptMatrixGame　収録素材の確認";
                loadedPath.text = preview.ManifestPath;
                notice.text = preview.Message;
                RenderPreview();
                return;
            }
            title.text = "PromptMatrixGame　単独交流";
            loadedPath.text = session.ManifestPath ?? "manifest.jsonのパスを入力して読込してください。";
            notice.text = !session.HasPackage ? "版1は固定反応、版2～4は通常交流に対応します。"
                : session.IsRuleV3 ? $"版{session.SchemaVersion}　ルール版3　単独交流・1席営業・複数席営業　最大10手"
                : session.UsesGauges ? "版4　ルール版2　単独交流・1席営業　最大5手"
                : session.IsFullInteraction ? (session.Independent ? "版4" : "版3") + "の通常交流　最大3ターン"
                : session.IsNormalPlay ? "通常交流　最大3ターン" : "検証用　収録セルの固定反応を1回再生";
            if (serviceMode)
            {
                title.text = "PromptMatrixGame　1席営業";
                notice.text = session.Independent ? "配席から精算まで自動保存します。" : "1席営業　来客から精算まで";
                if (DeskPhase == ServicePhase.Checkout || DeskPhase == ServicePhase.Complete)
                {
                    RenderFloor();
                    return;
                }
                if (DeskReload && serviceV2 != null)
                {
                    floorView = Area(transformCanvas, "Conflict", 0, 0, 1, 1);
                    Fill(floorView, Pine);
                    var card = Area(floorView, "Reload", .23f, .24f, .54f, .52f);
                    Fill(card, Paper);
                    Rim(card, Brass, 4);
                    Caption(Area(card, "Heading", .05f, .09f, .9f, .16f), "別の画面で営業が更新されました", 32, Pine, true);
                    var alert = Area(card, "Warning", .06f, .32f, .88f, .28f);
                    Fill(alert, new Color32(255, 226, 191, 255));
                    Caption(Area(alert, "Text", .03f, .04f, .94f, .92f),
                        serviceLoadError ?? "今回の操作は保存されていません。\n最新の営業を読み直してから続けてください。", 23, Ink, true);
                    Sign(Area(card, "Action", .14f, .70f, .72f, .19f), "保存済みの営業を読み直す", Pine, () => TryLoadService());
                    return;
                }
                if (DeskReload)
                {
                    RowText(choices, serviceLoadError ?? DeskError);
                    RowButton(choices, "保存済みの営業を読み直す", () => TryLoadService(), true);
                    return;
                }
                if (DeskPhase != ServicePhase.Serving || viewingStore)
                {
                    RenderFloor();
                    return;
                }
                RenderIndividualExchange();
                return;
            }
            var choosing = session.State == PlayState.Selection;
            if (!choosing && session.HasPackage)
            {
                manifest.interactable = loadButton.interactable = false;
                RenderIndividualExchange();
                return;
            }
            if (choosing && session.UsesGauges) RowText(choices, "参加者選択", 20);
            RenderDemoSelection(choosing);
            if (choosing && session.UsesGauges)
            {
                RenderModes();
                return;
            }
            if (choosing && !session.UsesGauges && CanOfferService) RenderServiceEntry();
            void RenderServiceEntry()
            {
                RowButton(choices, "1席営業へ", EnterService, true);
                if (serviceLoadError != null) RowText(choices, serviceLoadError);
            }
            RowText(result, "参加者選択", 24);
            RowText(result, "参加者と交流を選び、開始を押してください。");
            RowText(result, session.Message);
        }

        private void RenderDemoSelection(bool choosing)
        {
            if (choosing && session.IsFullInteraction && preview.HasPackage)
                RowButton(choices, "収録素材の確認に戻る", ReturnToPreview, true, name: "ReturnToPreview");
            RowText(choices, "従業員", 23);
            foreach (var employee in session.Employees)
                RowButton(choices, employee.name, () => session.Select(employee, session.Customer, session.Interaction), choosing,
                    session.Employee == employee, "DemoEmployee:" + employee.character_id);
            RowText(choices, "客、またはプレイヤー", 23);
            foreach (var customer in session.Customers)
                RowButton(choices, customer.name, () => session.Select(session.Employee, customer, session.Interaction), choosing,
                    session.Customer == customer, "DemoCustomer:" + customer.character_id);
            RowText(choices, "交流", 23);
            foreach (var interaction in session.Interactions)
                RowButton(choices, interaction.name, () => session.Select(session.Employee, session.Customer, interaction), choosing,
                    session.Interaction == interaction, "DemoInteraction:" + interaction.interaction_type_id);
            if (session.IsFullInteraction)
            {
                RowText(choices, "相手役", 23);
                RowButton(choices, "客", () => session.SelectRole(false), choosing && !session.Independent, !session.IsPlayer, "DemoRole:customer");
                RowButton(choices, "プレイヤー", () => session.SelectRole(true), choosing && !session.Independent, session.IsPlayer, "DemoRole:player");
            }
            RowText(choices, "好みと一致した特徴：" + session.MatchingFeatures);
            RowText(choices, session.SelectionStatus);
            if (choosing && !string.IsNullOrEmpty(session.MissingCells)) RowText(choices, "未収録セル：" + session.MissingCells);
            if (!session.UsesGauges) RowButton(choices, "開始", () => session.Start(), session.CanStart);
        }

        private void RenderModes()
        {
            result.parent.parent.gameObject.SetActive(false);
            title.text = "PromptMatrixGame　参加者とモードの選択";
            modePanel = Rect("Modes", transformCanvas, 460, 196, 916, 680);
            Fill(modePanel, panelColor);
            var scroll = choices.GetComponentInParent<ScrollRect>();
            var track = Area(scroll.transform, "Scroll", .968f, .015f, .025f, .97f);
            Fill(track, new Color32(26, 32, 43, 255));
            var grip = Area(track, "Handle", 0, 0, 1, 1);
            Fill(grip, Brass);
            participantBar = track.gameObject.AddComponent<Scrollbar>();
            participantBar.handleRect = grip;
            participantBar.targetGraphic = grip.GetComponent<Image>();
            participantBar.direction = Scrollbar.Direction.BottomToTop;
            scroll.verticalScrollbar = participantBar;
            Caption(Area(modePanel, "Title", .04f, .04f, .92f, .09f), "交流の始め方を選択", 30, Paper, true);
            void Card(float x, string label, string guide, string button, Action run, bool enabled)
            {
                var box = Area(modePanel, "Card", x, .18f, .45f, .60f);
                Fill(box, Paper);
                Rim(box, Brass);
                Caption(Area(box, "Title", .03f, .12f, .94f, .19f), label, 34, Pine, true);
                Fill(Area(box, "Trim", .27f, .34f, .46f, .005f), Brass);
                Caption(Area(box, "Guide", .035f, .38f, .93f, .25f), guide, 21, Ink);
                var action = Area(box, "Start", .07f, .69f, .86f, .21f);
                Sign(action, button, Pine, run);
                action.GetComponent<Button>().interactable = enabled;
            }
            Card(.03f, "単独交流", "左で選んだ相手と交流します。\n参考料金は売上に含めません。", "単独交流を開始", () => session.Start(), session.CanStart);
            if (CanOfferService)
                Card(.52f, "1席営業", "客は店内で迎えます。\n配席から精算まで自動保存します。", "1席営業へ", EnterService, true);
            if (session.IsRuleV3 && CanOfferService)
            {
                Sign(Area(modePanel, "OpenMulti", .52f, .81f, .215f, .155f), "複数席営業", Pine, () => EnterMulti(false), false);
                Sign(Area(modePanel, "Business", .75f, .81f, .22f, .155f), "継続経営", Pine, () => EnterMulti(true), false);
            }
            Caption(Area(modePanel, "Notice", .03f, .80f, session.IsRuleV3 ? .45f : .94f, .17f),
                serviceLoadError ?? (session.CanStart ? session.Message : session.SelectionStatus), 20, Paper);
        }

        [Serializable] private class UIReport { public bool allPassed; public string[] checks; }
        private void VerifyButtons(string reportPath)
        {
            var checks = new System.Collections.Generic.List<string>();
            Action<string> click = text =>
            {
                var button = System.Linq.Enumerable.Single(transformCanvas.GetComponentsInChildren<Button>(),
                    b => b.GetComponentInChildren<Text>().text == text);
                if (!button.interactable) throw new InvalidOperationException("UI button disabled: " + text);
                button.onClick.Invoke();
            };
            Action<bool, string> check = (valid, name) => { if (!valid) throw new InvalidOperationException(name); checks.Add(name); };
            var action = session.ActionName;
            click("交流履歴");
            check(historyDetail != null && historyDetail.Find("Scene/Artwork") != null, "Fixed turn history");
            click("交流に戻る  Esc");
            click("交流を終える"); check(session.State == PlayState.Finished, "Canvas finish button ends result");
            click("同じ組でもう一度"); check(session.State == PlayState.Playing && session.Image == null, "Canvas replay button clears result");
            click(action); check(session.State == PlayState.Result && session.TurnCount == 1, "Canvas action button displays result");
            click("参加者を選び直す"); check(session.State == PlayState.Selection && session.Image == null, "Canvas participant button returns to selection");
            click("開始"); check(session.State == PlayState.Playing, "Canvas start button begins new session");
            click(action); check(session.State == PlayState.Result && session.Image != null, "Canvas action button restores verified image");
            File.WriteAllText(PackageReader.Resolve(reportPath), JsonUtility.ToJson(new UIReport { allPassed = true, checks = checks.ToArray() }, true));
        }
        private void VerifyNormalButtons(string root, string reportPath)
        {
            var checks = new System.Collections.Generic.List<string>();
            Button Find(string caption) => System.Linq.Enumerable.Single(transformCanvas.GetComponentsInChildren<Button>(),
                button => button.GetComponentInChildren<Text>().text == caption);
            void PointerClick(Button button) => button.OnPointerClick(new PointerEventData(EventSystem.current)
                { button = PointerEventData.InputButton.Left });
            void Click(string caption)
            {
                var button = Find(caption);
                if (!button.IsInteractable()) throw new InvalidOperationException("UI button disabled: " + caption);
                PointerClick(button);
            }
            void Check(bool valid, string caption)
            {
                if (!valid) throw new InvalidOperationException(caption + ": " + session.Message);
                checks.Add(caption);
            }

            Check(session.State == PlayState.Finished && session.EndReason == "手数上限" && session.HistorySummary.Length == 3,
                "Verified run shows turn limit and history");
            Click("同じ組でもう一度");
            Check(session.State == PlayState.Playing && session.Image == null && session.TurnCount == 0 && session.RemainingStamina == 5,
                "Canvas replay resets image, turn and stamina");
            var previousAction = Find("相手に合わせる");
            Click("相手に合わせる");
            Check(session.State == PlayState.Result && session.Image != null && session.ReactionName == "戸惑い" && session.RemainingStamina == 4,
                "Canvas action shows adopted image and resets draw on replay");
            Check(!previousAction.isActiveAndEnabled && exchangeView.Find("Controls/DemoAction:match_partner") == null, "Canvas action disabled during result");
            previousAction.onClick.Invoke();
            Check(session.TurnCount == 1 && session.State == PlayState.Result, "Disabled click cannot consume another turn");
            Click("読み終えた");
            Check(session.State == PlayState.Playing && session.TurnCount == 1, "Canvas advance returns to actions");

            var path = session.ResultImagePath;
            var bytes = File.ReadAllBytes(path);
            try
            {
                File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
                Click("相手に合わせる");
                Check(session.State == PlayState.Playing && session.TurnCount == 1 && session.RemainingStamina == 4
                    && session.Message.Contains("match_partner × confused"), "Missing asset leaves Canvas at action selection");
            }
            finally { File.WriteAllBytes(path, bytes); }
            Click("相手に合わせる");
            Check(session.State == PlayState.Result && session.TurnCount == 2 && session.RemainingStamina == 3
                && session.ResultImagePath == path, "Canvas retries the same reaction after restoration");
            Click("読み終えた");
            Click("交流を終える");
            Check(session.State == PlayState.Finished && session.EndReason == "手動終了" && session.HistorySummary.Length == 2,
                "Canvas manual end preserves two turns");

            Click("参加者を選び直す");
            Check(session.State == PlayState.Selection && session.Image == null, "Canvas resets participant selection");
            var matched = System.Linq.Enumerable.Single(session.Customers, c => c.preferred_feature_ids.Length > 0);
            Click(matched.name);
            Click("開始");
            Click("相手に合わせる");
            Check(session.Customer == matched && session.ReactionName == "通常", "Canvas customer change recalculates affinity");
            Click("読み終えた");
            Click("激しく動かす");
            Check(session.ResultCell.action_id == NormalPlayRules.MoveIntensely && session.ResultCell.reaction_id == NormalPlayRules.Confused
                && session.RemainingStamina == 2, "Cost 2 selects the intense confused result");
            Click("読み終えた");
            Click("激しく動かす");
            Check(session.State == PlayState.Result && session.RemainingStamina == 0 && session.ResultCell.reaction_id == NormalPlayRules.Normal,
                "Final intense normal result stays until read at zero stamina");
            Click("読み終えた");
            Check(session.State == PlayState.Finished && session.EndReason == "体力切れ" && session.HistorySummary.Length == 3,
                "Canvas shows exhaustion and final history");

            Click("参加者を選び直す");
            manifest.text = Path.Combine(root, "partial", "manifest.json");
            Click("パッケージ読込");
            Check(session.CanStart && session.AvailableActions.Length == 1 && session.MissingCells.Contains("激しく動かす × 戸惑い"),
                "Canvas load exposes the uncollected reaction cell");
            manifest.text = Path.Combine(root, "ordered", "manifest.json");
            Click("パッケージ読込");
            Click("開始");
            Click("激しく動かす");
            Check(session.IsNormalPlay && session.State == PlayState.Result && session.Image != null, "Intense result ready for capture");

            File.WriteAllText(PackageReader.Resolve(reportPath), JsonUtility.ToJson(new UIReport { allPassed = true, checks = checks.ToArray() }, true));
        }

        private void Capture(string path, int width = 1400, int height = 900)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            // Render the same camera and Canvas to a target even when the native window is hidden.
            Canvas.ForceUpdateCanvases();
            var previous = cameraView.targetTexture; var active = RenderTexture.active;
            var target = new RenderTexture(width, height, 24);
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                cameraView.targetTexture = target; cameraView.Render(); RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0); image.Apply();
                File.WriteAllBytes(PackageReader.Resolve(path), ImageConversion.EncodeToPNG(image));
            }
            finally { cameraView.targetTexture = previous; RenderTexture.active = active; target.Release(); Destroy(target); Destroy(image); }
        }
        private void OnDestroy() { ReleaseMultiArt(); CloseHistory(); preview.Dispose(); CloseDesk(); standalone.Dispose(); if (font != null) Destroy(font); }
    }
}
