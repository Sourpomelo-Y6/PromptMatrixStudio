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
        private readonly DemoSession standalone = new DemoSession();
        private DemoSession session => serviceMode ? service.Session : standalone;
        private Font font;
        private InputField manifest;
        private Text title, loadedPath, notice;
        private Button loadButton;
        private SingleSeatService service;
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
            manifest.text = Argument(args, "--manifest");
            if (!string.IsNullOrWhiteSpace(manifest.text)) LoadPackage();
            var report = Argument(args, "--verify-report");
            var saveVerification = Argument(args, "--service-save-stage");
            if (!string.IsNullOrEmpty(report) || !string.IsNullOrEmpty(saveVerification))
            {
                serviceSaveRoot = Argument(args, "--service-save-root");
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
                if (saveVerification == "v4-floor") yield return null;
                try
                {
                    Refresh();
                    VerifyServiceSave(saveVerification, Argument(args, "--service-save-report"));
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
            scaler.referenceResolution = new Vector2(1400, 900); scaler.matchWidthOrHeight = 0.5f;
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
            if (serviceMode && !service.CanLeave) return;
            serviceMode = false;
            if (service?.Session.Independent == true) service.Session.Dispose();
            service = null;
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
            if (!session.SupportsService || session.State != PlayState.Selection) return;
            if (service == null && !TryLoadService()) return;
            serviceMode = true;
        }

        private bool TryLoadService()
        {
            try
            {
                if (!Application.isEditor && !Debug.isDebugBuild)
                    throw new InvalidOperationException("営業セーブにはDebugビルドが必要です。");
                var restored = new SingleSeatService(standalone, new ServiceSaveStore(standalone, serviceSaveRoot));
                if (service?.Session.Independent == true) service.Session.Dispose();
                service = restored;
                serviceLoadError = null;
                return true;
            }
            catch (Exception ex) when (PackageReader.IsDataError(ex))
            {
                serviceLoadError = "営業を再開できません：" + ex.Message;
                return false;
            }
        }

        private void LeaveService()
        {
            if (!service.CanLeave) return;
            if (session.Independent)
            {
                session.Dispose();
                service = null;
            }
            serviceMode = false;
            session.ChooseParticipants();
        }

        private void Refresh()
        {
            if (floorView != null)
            {
                floorView.gameObject.SetActive(false);
                Destroy(floorView.gameObject);
                floorView = null;
            }
            Clear(choices); Clear(result);
            loadButton.interactable = !serviceMode || service.CanLeave;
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
                : session.IsFullInteraction ? (session.Independent ? "版4" : "版3") + "の通常交流　最大3ターン"
                : session.IsNormalPlay ? "通常交流　最大3ターン" : "検証用　収録セルの固定反応を1回再生";
            if (serviceMode)
            {
                title.text = "PromptMatrixGame　1席営業";
                notice.text = session.Independent ? "配席から精算まで自動保存します。" : "1席営業　来客から精算まで";
                if (service.Phase != ServicePhase.Checkout)
                {
                    if (service.SaveError != null) RowText(choices, service.SaveError);
                    if (serviceLoadError != null) RowText(choices, serviceLoadError);
                    if (service.ReloadRequired)
                    {
                        RowButton(choices, "保存済みの営業を読み直す", () => TryLoadService(), true);
                        return;
                    }
                }
                if (service.Phase != ServicePhase.Serving)
                {
                    if (service.Phase == ServicePhase.Waiting && service.SaveError == null && serviceLoadError == null)
                    {
                        RenderFloor();
                        return;
                    }
                    RenderService();
                    return;
                }
            }
            var choosing = session.State == PlayState.Selection;
            if (!serviceMode)
            {
                RenderDemoSelection(choosing);
                if (choosing && session.SupportsService)
                {
                    RowButton(choices, "1席営業へ", EnterService, true);
                    if (serviceLoadError != null) RowText(choices, serviceLoadError);
                }
            }
            else
            {
                RowText(choices, "接客中", 23);
                RowText(choices, session.Employee.name + " ／ " + session.Customer.name);
                RowText(choices, session.Interaction.name);
                RowText(choices, "好みと一致した特徴：" + session.MatchingFeatures);
            }
            RenderExchange(choosing);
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
            RowButton(choices, "開始", () => session.Start(), session.CanStart);
        }

        private void RenderExchange(bool choosing)
        {
            var expected = session;
            var owner = serviceMode ? service : null;
            void Apply(Func<DemoSession, bool> operation)
            {
                if (owner != null)
                {
                    if (serviceMode && owner == service) owner.Advance(expected, operation);
                }
                else if (!serviceMode && expected == session) operation(expected);
            }
            foreach (var action in session.AvailableActions)
            {
                var caption = session.IsNormalPlay ? $"{action.name}（消費体力 {NormalPlayRules.StaminaCost(action.id)}）" : action.name;
                RowButton(choices, caption, () => Apply(s => s.Play(action.id)), session.State == PlayState.Playing, name: "DemoAction:" + action.id);
            }
            RowButton(choices, "交流を終える", () =>
            {
                Apply(s => s.Finish());
            }, session.CanFinish);
            if (!serviceMode)
            {
                RowButton(choices, "同じ組でもう一度", () => session.Replay(), session.State == PlayState.Finished);
                RowButton(choices, "参加者を選び直す", () => session.ChooseParticipants(), session.HasPackage && !choosing);
            }
            var state = session.State == PlayState.Playing ? "行動を選んでください" : session.State == PlayState.Result ? "結果表示" : session.State == PlayState.Finished ? "交流終了" : "参加者選択";
            if (session.IsNormalPlay && session.State == PlayState.Finished) state += "（" + session.EndReason + "）";
            var stamina = session.IsNormalPlay && !choosing ? "　残り体力：" + session.RemainingStamina : "";
            RowText(result, state + "　行動回数：" + session.TurnCount + stamina, 24);
            if (session.Image != null)
            {
                RowText(result, session.ActionName + " × " + session.ReactionName);
                RenderImage(session.Image);
                if (session.IsFullInteraction)
                {
                    foreach (var line in session.ResultLines)
                    {
                        RowText(result, line.Speaker, 21, "DemoSpeaker");
                        RowText(result, line.Text, 18, "DemoLine");
                    }
                }
                else
                {
                    RowText(result, session.Employee.name, 23);
                    RowText(result, session.ResultVariant.dialogue.ja);
                    RowText(result, session.ResultVariant.narration.ja);
                }
            }
            else RowText(result, "行動を選ぶと採用画像と文章を表示します。");
            if (session.CanContinue) RowButton(result, "読み終えた", () =>
            {
                Apply(s => s.AdvanceResult());
            }, true);
            if (session.IsNormalPlay && session.State == PlayState.Finished)
            {
                RowText(result, "行動履歴", 21);
                if (session.HistorySummary.Length == 0) RowText(result, "行動履歴なし");
                foreach (var turn in session.HistorySummary) RowText(result, turn);
            }
            RowText(result, session.Message);
        }
        private void RenderService()
        {
            RowText(choices, service.SeatOccupied ? "使用中" : "空席", 23);
            RowText(choices, $"累計売上 {service.Sales:N0}円　接客完了 {service.CompletedCount}件");
            switch (service.Phase)
            {
                case ServicePhase.Waiting:
                case ServicePhase.Complete:
                    RowButton(choices, "次の客を迎える", () => service.ReceiveCustomer(), session.Guests.Length > 0);
                    RowButton(choices, "単独交流へ戻る", LeaveService, true);
                    if (session.Guests.Length == 0) RowText(choices, "パッケージに客が登録されていません。");
                    if (service.Phase == ServicePhase.Complete) RenderReceipt(service.LastReceipt, true);
                    else RowText(result, "来客待ち", 24);
                    break;
                case ServicePhase.Seating:
                    RowText(choices, "来客　" + session.Customer.name, 21);
                    foreach (var employee in session.Employees)
                        RowButton(choices, employee.name, () => session.Select(employee, session.Customer, session.Interaction), true, employee == session.Employee);
                    foreach (var interaction in session.Interactions)
                        RowButton(choices, interaction.name, () => session.Select(session.Employee, session.Customer, interaction), true, interaction == session.Interaction);
                    RowText(result, "配席", 24);
                    RowText(result, "好みと一致した特徴：" + session.MatchingFeatures);
                    RowText(result, session.SelectionStatus);
                    if (!string.IsNullOrEmpty(session.MissingCells)) RowText(result, "未収録セル：" + session.MissingCells);
                    RowButton(choices, "配席して開始", () => service.Seat(), session.CanStart);
                    RowButton(choices, "見送る", () => service.TurnAway(), true);
                    break;
                case ServicePhase.Checkout:
                    var pending = service.Pending;
                    RenderReceipt(pending, false);
                    var checkout = service;
                    if (checkout.SaveError != null) RowText(result, checkout.SaveError);
                    if (serviceLoadError != null) RowText(result, serviceLoadError);
                    if (checkout.ReloadRequired)
                        RowButton(result, "保存済みの営業を読み直す", () => TryLoadService(), true);
                    else
                        RowButton(result, pending.Cancelled ? "取消を確定" : "精算する",
                            () => { if (service == checkout) checkout.Settle(pending.Id); }, true);
                    break;
            }
        }

        private void RenderReceipt(ServiceReceipt receipt, bool settled)
        {
            RowText(result, settled ? (receipt.Cancelled ? "取消完了" : "精算完了") : "精算", 24);
            RowText(result, receipt.Customer + " ／ " + receipt.Employee);
            var reason = receipt.End == NormalPlayEnd.Stamina ? "体力切れ" : receipt.End == NormalPlayEnd.Manual ? "手動終了" : "手数上限";
            RowText(result, "終了理由　" + reason);
            if (receipt.Cancelled) RowText(result, "満足度　対象外（確定した行動なし）");
            else
            {
                RowText(result, "満足度　" + receipt.Satisfaction, 23);
                RowText(result, $"基礎点 50 ／ 相性{(receipt.Matches ? "一致" : "不一致")} {receipt.AffinityPoints:+0;-0;0}");
                RowText(result, $"通常 {receipt.NormalCount}回・戸惑い {receipt.ConfusedCount}回　反応点 {receipt.ReactionPoints:+0;-0;0}");
                RowText(result, $"終了点 {receipt.EndPoints:+0;-0;0}");
            }
            RowText(result, $"今回料金　{receipt.Fee:N0}円", 23);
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
            Click("相手に合わせる（消費体力 1）");
            Check(session.State == PlayState.Result && session.Image != null && session.ReactionName == "戸惑い" && session.RemainingStamina == 4,
                "Canvas action shows adopted image and resets draw on replay");
            var disabledAction = Find("相手に合わせる（消費体力 1）");
            Check(!disabledAction.IsInteractable(), "Canvas action disabled during result");
            PointerClick(disabledAction);
            Check(session.TurnCount == 1 && session.State == PlayState.Result, "Disabled click cannot consume another turn");
            Click("読み終えた");
            Check(session.State == PlayState.Playing && session.TurnCount == 1, "Canvas advance returns to actions");

            var path = session.ResultImagePath;
            var bytes = File.ReadAllBytes(path);
            try
            {
                File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
                Click("相手に合わせる（消費体力 1）");
                Check(session.State == PlayState.Playing && session.TurnCount == 1 && session.RemainingStamina == 4
                    && session.Message.Contains("match_partner × confused"), "Missing asset leaves Canvas at action selection");
            }
            finally { File.WriteAllBytes(path, bytes); }
            Click("相手に合わせる（消費体力 1）");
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
            Click("相手に合わせる（消費体力 1）");
            Check(session.Customer == matched && session.ReactionName == "通常", "Canvas customer change recalculates affinity");
            Click("読み終えた");
            Click("激しく動かす（消費体力 2）");
            Check(session.ResultCell.action_id == NormalPlayRules.MoveIntensely && session.ResultCell.reaction_id == NormalPlayRules.Confused
                && session.RemainingStamina == 2, "Cost 2 selects the intense confused result");
            Click("読み終えた");
            Click("激しく動かす（消費体力 2）");
            Check(session.State == PlayState.Result && session.RemainingStamina == 0 && session.ResultCell.reaction_id == NormalPlayRules.Normal,
                "Final intense normal result stays until read at zero stamina");
            Click("読み終えた");
            Check(session.State == PlayState.Finished && session.EndReason == "体力切れ" && session.HistorySummary.Length == 3,
                "Canvas shows exhaustion and final history");

            manifest.text = Path.Combine(root, "partial", "manifest.json");
            Click("パッケージ読込");
            Check(session.CanStart && session.AvailableActions.Length == 1 && session.MissingCells.Contains("激しく動かす × 戸惑い"),
                "Canvas load exposes the uncollected reaction cell");
            manifest.text = Path.Combine(root, "ordered", "manifest.json");
            Click("パッケージ読込");
            Click("開始");
            Click("激しく動かす（消費体力 2）");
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
        private void OnDestroy() { preview.Dispose(); service?.Session.Dispose(); standalone.Dispose(); if (font != null) Destroy(font); }
    }
}
