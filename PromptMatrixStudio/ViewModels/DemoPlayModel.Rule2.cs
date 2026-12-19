using PromptMatrixGame.Rules;
using PromptMatrixStudio.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Media.Imaging;

namespace PromptMatrixStudio.ViewModels
{
    public sealed record DemoGauge(string Label, int Value, int Maximum, string Change, string Color);
    public sealed record DemoChoice(PackageLabel Action, string Caption, string Hint);
    public sealed record DemoHistoryEntry(string Title, NormalPlayTurnV2 Turn, BitmapImage Image,
        IReadOnlyList<PackageSceneLine> Lines, IReadOnlyList<DemoGauge> Gauges);

    public partial class DemoPlayModel
    {
        private NormalPlaySessionV2 sessionV2;
        private int firstPageLength;
        private bool lastPage;
        private readonly ObservableCollection<DemoHistoryEntry> historyV2 = new();
        public IReadOnlyList<DemoHistoryEntry> HistoryV2 => historyV2;
        public NormalPlayStateV2 Rule2State => sessionV2?.State;
        public bool ShowLegacy => !IsRuleV2;
        public string ContinueCaption => lastPage ? "読み終えた" : "次へ";
        public string PageLabel => firstPageLength == 0 ? "1 / 1" : lastPage ? "2 / 2" : "1 / 2";
        public string TurnLabel => $"ルール版2　{TurnCount} / {NormalPlayRulesV2.TurnLimit} 手";
        public string LatestResult => TurnCount > 0 ? $"{ResultAction} → {ResultReaction}" :
            IsChoosing ? "通常交流" : IsFinished ? "行動履歴なし" : "最初の行動を選んでください。";
        public IReadOnlyList<DemoGauge> Gauges { get; private set; } = Array.Empty<DemoGauge>();
        public IReadOnlyList<DemoChoice> Choices { get; private set; } = Array.Empty<DemoChoice>();

        private bool zoomed;
        public bool Zoomed
        {
            get => zoomed;
            set
            {
                if (zoomed == value) return;
                zoomed = value;
                OnPropertyChanged(nameof(Zoomed));
            }
        }

        public bool ShowSetup => !IsRuleV2 || IsChoosing;
        public PackageLabel CaptureAction { get; } = new() { Id = NormalPlayRulesV2.Capture, Name = "心をつかむ" };
        private bool OpenReady => Rule2State is { Opened: false, Intimacy: >= 65, Burden: <= 30 };
        public bool TogetherChance => OpenReady && CanPlayAction(CaptureAction);
        public string OpenStatus => IsFinished || IsShowingResult && Rule2State?.LastReaction == "refuse" ? "" :
            Rule2State?.Opened == true ? "♥ 心を開く　発動済み" :
            OpenReady ? "♡ 心を開く　条件達成・未発動" : "♡ 心を開く　未発動";

        public string CaptureHint
        {
            get
            {
                if (!IsPlaying || sessionV2 == null) return "";
                var s = Rule2State;
                if (s.RecoveryOnly) return "回復中は相手に合わせるのみ";
                if (s.Captured) return "使用済み";
                if (!sessionV2.HasCaptureCells) return "心をつかむの素材不足";
                return sessionV2.Check(NormalPlayRulesV2.Capture) switch
                {
                    ActionBlockV2.LowExcitement => $"高揚度があと{80 - s.Excitement}必要",
                    ActionBlockV2.HighBurden => $"負担度をあと{s.Burden - 40}下げる",
                    ActionBlockV2.Stamina => $"体力があと{2 - s.Stamina}必要",
                    _ => TogetherChance ? "同時発動のチャンス" : "使用可能"
                };
            }
        }

        private static string SpecialName(string id) => NormalPlayScoreV2.SpecialName(id);

        public string Celebration => IsShowingResult && historyV2.LastOrDefault()?.Turn is { SpecialCounts: true } t
            ? t.SpecialId : "";
        public bool ShowGold => Celebration is NormalPlayRulesV2.Capture or NormalPlayRulesV2.Together;
        public bool ShowPink => Celebration is NormalPlayRulesV2.Open or NormalPlayRulesV2.Together;
        public string ResultHeading => Celebration.Length == 0 ? ResultReaction : SpecialName(Celebration);
        public string ResultDetail => Celebration == NormalPlayRulesV2.Together ? "心をつかむ × 心を開く" : LatestResult;
        public string ChangeSummary
        {
            get
            {
                if (!IsShowingResult || historyV2.Count == 0) return "";
                var t = historyV2.Last().Turn;
                return t.IntimacyDelta == 0 && t.ExcitementDelta == 0 && t.BurdenDelta == 0
                    ? $"体力 {Gauges[0].Change}　ほかの変化なし"
                    : $"体力 {Gauges[0].Change}　親密度 {Gauges[1].Change}\n高揚度 {Gauges[2].Change}　負担度 {Gauges[3].Change}";
            }
        }

        private string Rule2Selection => "ルール版2　基本4行動・特殊発動　体力8・最大5手　" +
            (AvailableActions.Count == 0 ? "利用可能な行動がありません。" :
                $"利用可能な行動 {AvailableActions.Count}/4　" + string.Join("、", AvailableActions.Select(a => a.Name)));

        private string Rule2End => Rule2State?.End switch
        {
            NormalPlayEndV2.Down => "ダウン",
            NormalPlayEndV2.Burden => "負担度上限",
            NormalPlayEndV2.Refusal => "拒否による中断",
            NormalPlayEndV2.Stamina => "体力切れ",
            NormalPlayEndV2.TurnLimit => "手数上限",
            NormalPlayEndV2.Manual => "手動終了",
            NormalPlayEndV2.Cancelled => "0手で取消",
            _ => ""
        };

        public string Rule2FinishLabel => !IsPlaying || sessionV2 == null ? "交流を終了" :
            TurnCount == 0 ? "交流を取り消す（0手・料金なし）" :
            $"ここで終了　参考料金 {sessionV2.ManualFeeEstimate}円";

        public string Rule2FinishGuide => TurnCount == 0 ? "行動前の取消は満足度の対象外です。" :
            $"基本料金の {TurnCount}/{NormalPlayRulesV2.TurnLimit} 手分。終了後は行動に戻れません。";

        private NormalPlayScoreV2 FinalScore => IsFinished && sessionV2 != null &&
            sessionV2.TryScore(TurnCount, out var score) ? score : null;

        public string Rule2Prompt => Rule2Heading + Rule2Special + Rule2Total + Rule2Basis;
        public string Rule2Special => FinalScore is { } score ? score.SpecialDetail + "\n" : "";
        public string Rule2Total => !IsFinished || sessionV2 == null ? "" : FinalScore is { } score
            ? $"満足度 {score.Total}点　参考料金 {score.Fee}円"
            : "満足度 対象外　参考料金 0円";
        public string Rule2Basis => !IsFinished || sessionV2 == null ? "" :
            "\n" + (FinalScore?.FeeDetail ?? "行動前の取消のため料金はかかりません。");

        public string Rule2Heading
        {
            get
            {
                if (IsChoosing) return "参加者と交流を選んでください。";
                if (IsFinished)
                    return FinalScore is { } score ? $"{SessionStatus}　全{TurnCount}手\n{score.Breakdown}\n" : SessionStatus + "\n";
                if (IsShowingResult) return "今回の結果";
                if (Rule2State?.RecoveryOnly == true)
                    return AvailableActions.Any(a => a.Id == NormalPlayRulesV2.Match)
                        ? "限定回復　相手に合わせるか、交流を終えてください。"
                        : "限定回復の素材がありません。交流を終えてください。";
                return CanPlayAction(CaptureAction) || Choices.Any(c => CanPlayAction(c.Action)) ? "行動を選択" : "選べる行動がありません。交流を終えてください。";
            }
        }

        private bool CanPlayAction(PackageLabel action) => IsPlaying && action != null
            && (AvailableActions.Contains(action) || (IsRuleV2 && ReferenceEquals(action, CaptureAction)
                && action.Id == NormalPlayRulesV2.Capture))
            && (!IsRuleV2 || sessionV2?.Check(action.Id) == ActionBlockV2.None);

        private DemoChoice Choice(string id)
        {
            var action = AvailableActions.FirstOrDefault(a => a.Id == id);
            string name = action?.Name ?? (id switch
            {
                NormalPlayRulesV2.Direct => "素直に動かす",
                NormalPlayRulesV2.Match => "相手に合わせる",
                NormalPlayRulesV2.Intense => "激しく動かす",
                _ => "フェイント"
            });
            var hint = action == null ? "素材なし" : sessionV2?.Check(id) switch
            {
                ActionBlockV2.Stamina => "体力不足",
                ActionBlockV2.RecoveryOnly => "限定回復中",
                ActionBlockV2.Ended => "終了",
                _ => id switch
                {
                    NormalPlayRulesV2.Direct => "親密度・高揚度 ↑",
                    NormalPlayRulesV2.Intense => "高揚度 ↑↑　負担度 ↑",
                    NormalPlayRulesV2.Match => Rule2State != null && NormalPlayRulesV2.DiminishingMatch(Rule2State)
                        ? "親密度の効果低下　負担度 ↓" : "親密度 ↑　負担度 ↓",
                    _ => Rule2State == null ? "タイミング重視" : NormalPlayRulesV2.FeintStatus(Rule2State) switch
                    {
                        FeintTiming.Prepared => "好機　熱心になりやすい",
                        FeintTiming.Repeated => "連続使用に注意",
                        _ => "タイミング重視"
                    }
                }
            };
            return new DemoChoice(action, $"{name}（消費体力 {NormalPlayRulesV2.StaminaCost(id)}）", hint);
        }

        private static DemoGauge[] BuildGauges(NormalPlayStateV2 s, NormalPlayTurnV2 turn)
        {
            string Delta(int? n) => n?.ToString("+0;-0;±0") ?? "";
            return new[]
            {
                new DemoGauge("体力", s.Stamina, NormalPlayRulesV2.DefaultStamina, Delta(turn?.StaminaDelta), "#14654F"),
                new DemoGauge("親密度", s.Intimacy, 100, Delta(turn?.IntimacyDelta), "#C74771"),
                new DemoGauge("高揚度", s.Excitement, 100, Delta(turn?.ExcitementDelta), "#C16A08"),
                new DemoGauge("負担度", s.Burden, 100, Delta(turn?.BurdenDelta), "#805797")
            };
        }

        private void RefreshRule2()
        {
            Gauges = IsRuleV2 ? BuildGauges(Rule2State ?? NormalPlayRulesV2.Start(false),
                IsShowingResult ? historyV2.LastOrDefault()?.Turn : null) : Array.Empty<DemoGauge>();
            Choices = IsRuleV2 ? NormalPlayRulesV2.Actions.Select(Choice).ToArray() : Array.Empty<DemoChoice>();
            foreach (var name in new[] { nameof(Rule2State), nameof(Gauges), nameof(Choices), nameof(Rule2Prompt),
                nameof(Rule2Heading), nameof(Rule2Special), nameof(Rule2Total), nameof(Rule2Basis), nameof(Rule2FinishLabel), nameof(Rule2FinishGuide),
                nameof(LatestResult), nameof(ContinueCaption), nameof(PageLabel), nameof(TurnLabel), nameof(ShowLegacy),
                nameof(ShowSetup), nameof(OpenStatus), nameof(CaptureHint), nameof(TogetherChance),
                nameof(Celebration), nameof(ShowGold), nameof(ShowPink), nameof(ResultHeading), nameof(ResultDetail), nameof(ChangeSummary) })
                OnPropertyChanged(name);
        }

        private void ResetRule2()
        {
            Zoomed = false;
            sessionV2 = null;
            historyV2.Clear();
            firstPageLength = 0;
            lastPage = true;
        }

        private void ReceiveRule2Asset(BitmapImage image, PackageVariant variant)
        {
            var lines = PackageSceneText.Read(variant, SelectedEmployee.Name, IsPlayer);
            decodedAsset = (image, lines);
            // The partner's line and pre-speech narration precede the mandatory employee line.
            var partner = IsPlayer ? variant.PlayerDialogue : variant.CustomerDialogue;
            firstPageLength = (partner == null ? 0 : 1) + (variant.PreDialogueNarration == null ? 0 : 1);
        }

        private bool TryPlayRule2(PackageLabel action)
        {
            if (!sessionV2.TryPlay(action.Id, TurnCount, out var turn, out var reason, out var error))
            {
                Message = reason == ActionBlockV2.AssetFailure ? "素材を読み込めません。再試行してください。" : $"行動を確定できません。{error ?? reason.ToString()}　再試行できます。";
                return false;
            }
            Zoomed = false;
            ResultImage = decodedAsset.Image;
            ResultDialogue = turn.Asset.Dialogue;
            ResultNarration = turn.Asset.Narration;
            ResultCandidateId = turn.Asset.CandidateId;
            ResultAction = action.Name;
            ResultReaction = ReactionName(turn.ReactionId);
            SpeakerName = SelectedEmployee.Name;
            TurnCount = turn.After.Turns;
            var lines = decodedAsset.Lines;
            decodedAsset = default;
            var title = $"{TurnCount}手目　{LatestResult}";
            if (turn.SpecialId.Length != 0 && (turn.SpecialId != turn.ActionId || !turn.SpecialCounts))
                title += "　" + SpecialName(turn.SpecialId) + (turn.SpecialCounts ? "" : "（評価対象外）");
            historyV2.Add(new DemoHistoryEntry(title, turn, ResultImage,
                lines, BuildGauges(turn.After, turn)));
            lastPage = firstPageLength == 0;
            ResultLines = lastPage ? lines : lines.Take(firstPageLength).ToArray();
            NotifyResult();
            SetState("result");
            Message = "行動と反応、状態の変化を確認してください。";
            return true;
        }

        private bool NextRule2Page()
        {
            if (lastPage) return false;
            ResultLines = historyV2.Last().Lines.Skip(firstPageLength).ToArray();
            lastPage = true;
            NotifyResult();
            NotifyState();
            return true;
        }
    }
}
