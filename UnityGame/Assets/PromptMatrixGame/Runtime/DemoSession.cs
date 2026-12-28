using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using PromptMatrixGame.Rules;

namespace PromptMatrixGame
{
    public enum PlayState { Selection, Playing, Result, Finished }
    public sealed class DemoSession : IDisposable
    {
        private Package package;
        private string directory;
        private NormalPlaySession normalSession;
        internal NormalPlaySessionV2 Rule2 { get; private set; }
        private readonly List<Texture2D> rule2Images = new List<Texture2D>();
        internal Texture2D Rule2Image(int index) => rule2Images[index];
        // Capture the resolved independent tracks on successful turns, including save replay.
        private readonly List<Variant> historyVariants = new List<Variant>();
        internal Variant HistoryVariant(int index) => historyVariants[index];
        private Texture2D decodedImage;
        private readonly uint normalPlaySeed;
        private bool ledgerOnly;
        // 19-D could open a schema-5 package before reactions depended on its profile.
        internal bool LegacyReactions { get; set; }
        internal PersonalityRoster FrozenProfiles { get; set; }
        internal PersonalityRoster CaptureProfiles() => SchemaVersion != PersonalityContract.Schema ? null :
            new PersonalityRoster(package.characters.Where(c => c.character_type == "employee")
                .Select(c => (c.character_id, c.personality_id, c.reaction_style_id, c.skill_id)));
        public Character[] Employees { get; private set; } = Array.Empty<Character>();
        public Character[] Customers { get; private set; } = Array.Empty<Character>();
        public Interaction[] Interactions { get; private set; } = Array.Empty<Interaction>();
        public Character Employee { get; private set; }
        public Character Customer { get; private set; }
        public Interaction Interaction { get; private set; }
        private bool playerRole;
        public bool IsPlayer => Independent ? Customer?.partner_role == "player" : playerRole;
        public int SchemaVersion => package?.schema_version ?? 0;
        public bool Independent => package?.Independent == true;
        public Label[] AvailableActions => package == null || Employee == null || Interaction == null ? Array.Empty<Label>()
            : IsNormalPlay ? NormalActions.Where(a => !MissingReactions(a).Any()).ToArray()
            : Interaction.actions.Where(a => package.scenes.Any(s => s.character_id == Employee.character_id && s.interaction_type_id == Interaction.interaction_type_id && s.action_id == a.id)).ToArray();
        private Label[] NormalActions => Interaction.actions.Where(a =>
            UsesGauges ? NormalPlayRulesV2.Actions.Contains(a.id) : a.id == NormalPlayRules.MatchPartner || a.id == NormalPlayRules.MoveIntensely).ToArray();
        private string[] MissingReactions(Label action) =>
            (UsesGauges ? NormalPlayRulesV2.Reactions : new[] { NormalPlayRules.Normal, NormalPlayRules.Confused })
            .Where(reaction => FindCell(action.id, reaction) == null).ToArray();
        private Scene FindCell(string action, string reaction) => package.FindScene(new Cell
        {
            character_id = Employee.character_id, interaction_type_id = Interaction.interaction_type_id,
            action_id = action, reaction_id = reaction
        });
        public string MissingCells => !IsNormalPlay || Employee == null || Interaction == null ? "" :
            string.Join("、", NormalActions.SelectMany(action => MissingReactions(action).Select(reaction => action.name + " × " + ReactionLabel(reaction))));
        public PlayState State { get; private set; }
        public string ManifestPath { get; private set; }
        internal string ManifestFingerprint { get; private set; }
        public string Message { get; private set; } = "出力済みのmanifest.jsonを指定してください。";
        public bool HasPackage => package != null;
        public bool IsRuleV2 => NormalPlayPackage.RuleVersion(package) == 2;
        public bool IsRuleV3 => NormalPlayPackage.RuleVersion(package) == 3;
        internal bool UsesGauges => IsRuleV2 || IsRuleV3;
        internal NormalPlaySessionV3 Rule3 { get; private set; }
        internal NormalPlayStateV2 GaugeState => Rule3?.State ?? Rule2?.State;
        internal int Limit => Rule3?.TurnLimit ?? NormalPlayRulesV2.TurnLimit;
        internal int Energy => Rule3?.InitialStamina ?? NormalPlayRulesV2.DefaultStamina;
        internal int ActionsTaken => Rule3?.ActionCount ?? TurnCount;
        internal int? Estimate => Rule3 != null ? Rule3.ManualFeeEstimate : Rule2.ManualFeeEstimate;
        internal ActionBlockV2 Check(string id) => Rule3?.CheckAction(id) ?? Rule2.Check(id);
        internal bool HasCapture => Rule3 == null ? Rule2.HasCaptureCells :
            NormalPlayRulesV2.Reactions.All(r => FindCell(NormalPlayRulesV2.Capture, r) != null);
        internal NormalPlayScoreV2 Score => Rule3 != null ? Rule3.Score :
            Rule2.TryScore(TurnCount, out var score) ? score : null;
        internal Interaction Initial { get; private set; }
        internal uint InitialSeed => normalPlaySeed;
        internal Interaction ById(string id) => Interactions.Single(i => i.interaction_type_id == id);
        internal readonly Dictionary<int, (Texture2D Image, string Text)[]> Transitions =
            new Dictionary<int, (Texture2D, string)[]>();
        internal bool IsTransition => Transitions.ContainsKey(TurnCount);
        internal int FrameIndex { get; private set; }
        internal bool NextFrame => IsTransition && FrameIndex + 1 < Transitions[TurnCount].Length;

        internal void ShowFrame(int index)
        {
            FrameIndex = index;
            Image = Transitions[TurnCount][index].Image;
            ReactionName = NextFrame ? "いったんやめる" : "開始";
        }

        internal (string Path, string Text)[] FloorFrames(string employee, string from, string to)
        {
            var exit = from == to ? null : package.switch_outs?.SingleOrDefault(x => x.character_id == employee &&
                x.interaction_type_id == from);
            var entry = package.FindScene(new Cell { character_id = employee, interaction_type_id = to,
                action_id = "start", reaction_id = "normal" })?.variants.FirstOrDefault();
            string PathOf(string path) => path == null ? null : PackageReader.ImagePath(directory, path);
            return NormalPlayContract.SwitchFrames(ById(from).name, ById(to).name,
                PathOf(exit?.image), exit?.narration?.ja, PathOf(entry?.image), entry?.dialogue?.ja);
        }

        internal Variant StartVariant(string target) => package.FindScene(new Cell
        {
            character_id = Employee.character_id, interaction_type_id = target, action_id = "start", reaction_id = "normal"
        })?.variants[0];

        internal string EntryTitle(PlayEntryV3 entry)
        {
            var source = ById(entry.From);
            return $"{entry.After.Turns}手目　{source.name}　" + (entry.Action == null ? "→ " + ById(entry.To).name :
                source.actions.Single(a => a.id == entry.Action.ActionId).name + " → " +
                source.reactions.Single(r => r.id == entry.Action.ReactionId).name);
        }

        internal bool Switch(string target)
        {
            if (State != PlayState.Playing || Rule3 == null || Rule3.CheckSwitch(target) != SwitchBlock.None) return false;
            var to = ById(target);
            Texture2D exitImage = null, startImage = null;
            bool committed = false;
            try
            {
                var exit = package.switch_outs?.SingleOrDefault(x => x.character_id == Employee.character_id &&
                    x.interaction_type_id == Interaction.interaction_type_id);
                var start = StartVariant(target);
                Texture2D Read(string path) => path == null || ledgerOnly ? null :
                    PackageReader.ReadImage(PackageReader.ImagePath(directory, path));
                exitImage = Read(exit?.image);
                startImage = Read(start?.image);
                var pages = NormalPlayContract.SwitchFrames(Interaction.name, to.name, exitImage, exit?.narration?.ja,
                    startImage, start?.dialogue.ja);
                if (!Rule3.TryChoose(Rule3.Cursor)) return false;
                if (!Rule3.TrySwitch(Rule3.Cursor, target)) { Rule3.TryBack(Rule3.Cursor); return false; }
                committed = true;
                TurnCount = Rule3.State.Turns;
                ActionName = Interaction.name + " → " + to.name;
                Interaction = to;
                Transitions.Add(TurnCount, pages);
                historyVariants.Add(null);
                rule2Images.Add(null);
                ResultCell = null;
                ResultVariant = null;
                ResultImagePath = null;
                ShowFrame(0);
                State = PlayState.Result;
                Message = "切り替え中です。";
                return true;
            }
            catch (Exception ex) when (PackageReader.IsDataError(ex))
            {
                Message = "切り替え素材を読み込めません。修復後に再試行してください。";
                return false;
            }
            finally
            {
                if (!committed) { PackageReader.ReleaseImage(exitImage); PackageReader.ReleaseImage(startImage); }
            }
        }
        public bool IsNormalPlay => NormalPlayPackage.Supports(package);
        public bool IsFullInteraction => package?.FullInteraction == true;
        internal bool SupportsService => !UsesGauges && (package?.schema_version == 2 || Independent) && IsNormalPlay;
        internal Character[] Guests => Independent ? Customers.Where(c => c.partner_role == "customer").ToArray() : Customers;

        internal ManualFloor OpenManualFloor(uint seed, string saveRoot = null, int seats = 2,
            ServiceMode mode = ServiceMode.SemiAutomatic, int capacity = 2, PersonalityRoster profiles = null)
        {
            if (!Independent || !IsNormalPlay || !IsRuleV3)
                throw new InvalidOperationException("ルール版3の通常交流が必要です。");
            var data = package;
            var root = directory;
            var staff = Employees.ToDictionary(e => e.character_id);
            var guests = Guests;
            var preferences = guests.ToDictionary(g => g.character_id, g => g.preferred_feature_ids);
            var floor = new ManualFloor(staff.Keys, guests.Select(g => g.character_id),
                (employee, guest, initial, random) => NormalPlayPackage.StartV3(data, root, employee,
                    guest, initial, random, null, null, false), seed, seats, capacity: capacity,
                interactions: Interactions.Select(i => i.interaction_type_id).ToArray(),
                affinity: (employee, guest) => staff[employee].feature_ids.Intersect(preferences[guest]).Any());
            floor.UsesPersonality = data.schema_version == PersonalityContract.Schema;
            floor.Profiles = profiles ?? FrozenProfiles ?? CaptureProfiles();
            if (saveRoot != null)
                floor.Attach(new FloorStorage(PackageReader.Resolve(saveRoot), ManifestFingerprint), restoreSeats: true);
            if (floor.Generation == 0 && mode != ServiceMode.Manual && !floor.ChangeMode(floor.Revision, mode))
                throw new InvalidDataException(floor.Error ?? "営業モードを設定できません。");
            return floor;
        }

        internal DemoSession NewSelection(uint? seed = null, bool ledgerReplay = false)
        {
            var copy = new DemoSession(seed ?? normalPlaySeed) { ledgerOnly = ledgerReplay, LegacyReactions = LegacyReactions, FrozenProfiles = FrozenProfiles };
            copy.Open(package, ManifestPath, ManifestFingerprint);
            copy.Select(Employee, Customer, Interaction);
            return copy;
        }
        public bool CanFinish => IsNormalPlay ? State == PlayState.Playing : State == PlayState.Result;
        public bool CanContinue => IsNormalPlay && State == PlayState.Result;
        public int RemainingStamina => GaugeState?.Stamina ?? normalSession?.Stamina ?? 0;
        internal bool NormalPlayMatches => GaugeState?.Matches ?? normalSession.Matches;
        internal IReadOnlyList<NormalPlayTurn> NormalPlayHistory => normalSession.History;
        internal uint NormalPlaySeed => GaugeState?.Seed ?? normalSession.Seed;
        public NormalPlayEnd End => normalSession?.End ?? NormalPlayEnd.None;
        public string EndReason => GaugeState != null ? EndLabel(GaugeState.End)
            : End == NormalPlayEnd.Stamina ? "体力切れ"
            : End == NormalPlayEnd.TurnLimit ? "手数上限" : End == NormalPlayEnd.Manual ? "手動終了" : "";
        internal static string EndLabel(NormalPlayEndV2 end) => end switch
        {
            NormalPlayEndV2.Stamina => "体力切れ",
            NormalPlayEndV2.TurnLimit => "手数上限",
            NormalPlayEndV2.Refusal => "拒否による中断",
            NormalPlayEndV2.Burden => "負担度上限",
            NormalPlayEndV2.Down => "ダウン",
            NormalPlayEndV2.Manual => "手動終了",
            NormalPlayEndV2.Cancelled => "0手で取消",
            _ => ""
        };
        public string[] HistorySummary => Rule3 != null ? Rule3.History.Select(EntryTitle).ToArray() : Rule2 != null ? Rule2.History.Select(t =>
            $"{t.After.Turns}. {ActionLabel(t.ActionId)} → {ReactionLabel(t.ReactionId)}（残り体力 {t.After.Stamina}）").ToArray()
            : normalSession?.History.Select(turn =>
            $"{turn.Number}. {ActionLabel(turn.ActionId)} → {ReactionLabel(turn.Draw.ReactionId)}（残り体力 {turn.Stamina}）").ToArray()
            ?? Array.Empty<string>();
        public bool CanStart => HasPackage && State == PlayState.Selection && Employees.Contains(Employee) && Customers.Contains(Customer) && Interactions.Contains(Interaction) && AvailableActions.Length > 0;
        public string SelectionStatus => !HasPackage ? "パッケージ未読込"
            : Employees.Length == 0 ? "従業員が不足しています。"
            : Customers.Length == 0 ? IsFullInteraction ? "客、またはプレイヤーを登録して再出力してください。" : "客、またはプレイヤーが不足しています。"
            : Employee == null || Customer == null || Interaction == null ? "参加者と交流を選んでください。"
            : IsRuleV3 ? $"ルール版3　10手・体力17　基本行動 {AvailableActions.Length}/4　交流切り替えあり"
            : UsesGauges ? NormalPlayContract.DescribeV2(AvailableActions.Select(a => (a.id, a.name)))
            : IsFullInteraction && NormalActions.Length == 0 ? "この交流には通常交流の判定規則がある行動がありません。収録素材の確認に戻れます。"
            : AvailableActions.Length == 0 ? "選択した従業員・交流のセルは未収録です。" : IsNormalPlay ? "採用素材の揃った行動で通常交流を始められます。" : "収録された行動を1回選択できます。";
        private IEnumerable<string> Preferences(Character employee = null) =>
            package.features.Where(f => Customer.preferred_feature_ids.Contains(f.feature_id)
                && (employee == null || employee.feature_ids.Contains(f.feature_id))).Select(f => f.name);
        internal string FeatureName(string id) => package.features.First(f => f.feature_id == id).name;
        internal string CustomerPreferences => string.Join("、", Preferences().DefaultIfEmpty("指定なし"));
        public string MatchingFeatures => package == null || Employee == null || Customer == null ? ""
            : string.Join("、", Preferences(Employee).DefaultIfEmpty("なし"));
        public Texture2D Image { get; private set; }
        public Scene ResultCell { get; private set; }
        public Variant ResultVariant { get; private set; }
        public IEnumerable<(string Speaker, string Text)> ResultLines => IsFullInteraction && ResultVariant != null
            ? PackageSceneText.Read(ResultVariant, Employee.name, IsPlayer)
            : Array.Empty<(string, string)>();
        public string ResultImagePath { get; private set; }
        public string ActionName { get; private set; }
        public string ReactionName { get; private set; }
        public int TurnCount { get; private set; }

        public DemoSession(uint normalPlaySeed = NormalPlayRules.DefaultSeed) { this.normalPlaySeed = normalPlaySeed; }

        public bool Load(string path)
        {
            try
            {
                var full = PackageReader.Resolve(path);
                var loaded = PackageReader.Load(full, out var fingerprint);
                Open(loaded, full, fingerprint);
                return true;
            }
            catch (Exception ex) when (PackageReader.IsDataError(ex)) { RejectLoad(path, ex); return false; }
        }
        internal void Open(Package loaded, string full, string fingerprint)
        {
            ClearPackage();
            ManifestFingerprint = fingerprint;
            package = loaded; directory = Path.GetDirectoryName(full); ManifestPath = full;
            var recordedEmployees = loaded.scenes.Select(scene => scene.character_id).ToHashSet();
            Employees = loaded.characters.Where(c => c.character_type == "employee"
                && (!IsFullInteraction || recordedEmployees.Contains(c.character_id))).ToArray();
            Customers = loaded.characters.Where(c => c.character_type == "customer_or_player").ToArray();
            Interactions = loaded.interaction_types;
            Employee = Employees.FirstOrDefault(c => recordedEmployees.Contains(c.character_id)) ?? Employees.FirstOrDefault();
            Customer = Customers.FirstOrDefault(); Interaction = Interactions.FirstOrDefault();
            Message = IsRuleV3 ? $"版{SchemaVersion}パッケージ（ルール版3）を読み込みました。"
                : UsesGauges ? "版4パッケージ（ルール版2）を読み込みました。単独交流または1席営業を選べます。"
                : IsFullInteraction ? $"版{package.schema_version}パッケージを読み込みました。通常交流はルール版1を使用します。"
                : IsNormalPlay ? "通常交流パッケージを読み込みました。" : "1セル部分パッケージを読み込みました。";
        }
        internal void ClearPackage()
        {
            Dispose(); package = null; directory = null; ManifestPath = null; ManifestFingerprint = null;
            Employees = Array.Empty<Character>(); Customers = Array.Empty<Character>(); Interactions = Array.Empty<Interaction>();
            Employee = null; Customer = null; Interaction = null; State = PlayState.Selection;
            playerRole = false;
        }
        internal void RejectLoad(string path, Exception exception)
        {
            ClearPackage();
            Message = "読込失敗：" + path + "／" + exception.Message;
        }
        public bool Select(Character employee, Character customer, Interaction interaction)
        {
            var validCustomer = Customers.Contains(customer) || (IsFullInteraction && customer == null && Customers.Length == 0);
            if (!HasPackage || State != PlayState.Selection || !Employees.Contains(employee) || !validCustomer || !Interactions.Contains(interaction)) return false;
            Employee = employee; Customer = customer; Interaction = interaction; return true;
        }
        public bool SelectRole(bool isPlayer)
        {
            if (!IsFullInteraction || Independent || State != PlayState.Selection) return false;
            playerRole = isPlayer;
            return true;
        }
        public bool Start()
        {
            if (!CanStart) { Message = SelectionStatus; return false; }
            return Begin("収録済みの行動を選んでください。");
        }
        public bool Play(string actionId)
        {
            if (State != PlayState.Playing ||
                (!(UsesGauges && actionId == NormalPlayRulesV2.Capture) && !AvailableActions.Any(a => a.id == actionId))) return false;
            if (IsNormalPlay) return PlayNormal(actionId);
            var scene = package.scenes.Single(s => s.character_id == Employee.character_id && s.interaction_type_id == Interaction.interaction_type_id && s.action_id == actionId);
            try
            {
                var variant = scene.variants[0];
                var image = PackageReader.ReadImage(PackageReader.ImagePath(directory, variant.image));
                Image = image; ResultCell = scene; ResultVariant = variant;
                ActionName = Interaction.actions.Single(a => a.id == scene.action_id).name;
                ReactionName = Interaction.reactions.Single(r => r.id == scene.reaction_id).name;
                TurnCount = 1; State = PlayState.Result; Message = "収録セルの固定反応を表示しています。"; return true;
            }
            catch (Exception ex) when (PackageReader.IsDataError(ex))
            {
                Message = Employee.name + "／" + Interaction.name + "／" + actionId + "／" + scene.reaction_id + "：素材不足。行動回数は進めていません。" + ex.Message; return false;
            }
        }
        private bool Begin(string confirmation)
        {
            ClearResult();
            try
            {
                Initial = Interaction;
                if (IsRuleV3)
                {
                    Rule3 = NormalPlayPackage.StartV3(package, directory, Employee.character_id, Customer.character_id,
                        Interaction.interaction_type_id, normalPlaySeed, image => decodedImage = image,
                        variant => ResultVariant = variant, ledgerOnly);
                    if (LegacyReactions) Rule3.SetPersonality(default);
                    else if (FrozenProfiles != null) Rule3.SetPersonality(FrozenProfiles.For(Employee.character_id));
                }
                else if (IsRuleV2)
                    Rule2 = NormalPlayPackage.StartV2(package, directory, Employee.character_id, Customer.character_id,
                        Interaction.interaction_type_id, normalPlaySeed, image => decodedImage = image, variant => ResultVariant = variant,
                        ledgerOnly: ledgerOnly);
                else if (IsNormalPlay)
                    normalSession = NormalPlayPackage.Start(package, directory, Employee.character_id, Customer.character_id,
                        Interaction.interaction_type_id, seed: normalPlaySeed, receiveImage: image => decodedImage = image,
                        receiveVariant: variant => ResultVariant = variant);
                State = PlayState.Playing;
                Message = confirmation;
                return true;
            }
            catch (Exception ex) when (PackageReader.IsDataError(ex))
            {
                State = PlayState.Selection;
                Message = ex.Message;
                return false;
            }
        }
        internal string ActionLabel(string id) => Interaction.actions.Single(a => a.id == id).name;
        internal string ReactionLabel(string id) => Interaction.reactions.FirstOrDefault(r => r.id == id)?.name
            ?? (id == NormalPlayRules.Normal ? "通常" : "戸惑い");
        private bool PlayNormal(string action)
        {
            if (Rule3 != null)
            {
                if (Rule3.TryPlay(Rule3.Cursor, action) != ActionBlockV2.None)
                {
                    Message = Rule3.AssetError ?? "この行動は選べません。";
                    return false;
                }
                var result = Rule3.History.Last().Action;
                rule2Images.Add(decodedImage);
                return CommitResult(action, result.ReactionId, result.Asset.ImagePath, result.After.Turns, result.AssetActionId);
            }
            if (Rule2 != null)
            {
                if (!Rule2.TryPlay(action, TurnCount, out var step, out var block, out var failure))
                {
                    Message = failure == null ? "この行動は選べません。" : "素材を読み込めません。再試行してください。" + failure;
                    return false;
                }
                rule2Images.Add(decodedImage);
                return CommitResult(action, step.ReactionId, step.Asset.ImagePath, step.After.Turns, step.AssetActionId);
            }
            if (!normalSession.TryPlay(action, TurnCount, out var turn, out var error))
            {
                Message = Employee.name + "／" + Interaction.name + "／" + error + " 行動回数は進めていません。";
                return false;
            }
            PackageReader.ReleaseImage(Image);
            return CommitResult(action, turn.Draw.ReactionId, turn.Asset.ImagePath, turn.Number);
        }

        private bool CommitResult(string action, string reaction, string path, int number, string assetAction = null)
        {
            Image = decodedImage;
            decodedImage = null;
            ResultCell = FindCell(assetAction ?? action, reaction);
            ResultImagePath = path;
            historyVariants.Add(ResultVariant);
            ActionName = ActionLabel(action);
            ReactionName = ReactionLabel(reaction);
            TurnCount = number;
            State = PlayState.Result;
            Message = "通常交流の結果を表示しています。";
            return true;
        }
        public bool AdvanceResult()
        {
            if (!CanContinue) return false;
            if (Rule3 != null && !Rule3.TryRead(Rule3.Cursor)) return false;
            if (IsTransition) ShowFrame(Transitions[TurnCount].Length - 1);
            bool active = GaugeState != null ? GaugeState.End == NormalPlayEndV2.None : End == NormalPlayEnd.None;
            State = active ? PlayState.Playing : PlayState.Finished;
            Message = State == PlayState.Playing ? "次の行動を選んでください。" : "交流を終了しました。";
            return true;
        }
        public bool Finish()
        {
            if (!CanFinish) return false;
            if (Rule3 != null ? !(Rule3.TryConfirmEnd(Rule3.Cursor) && Rule3.TryEnd(Rule3.Cursor)) :
                Rule2 != null ? !Rule2.TryEnd(TurnCount) : IsNormalPlay && !normalSession.TryEnd(TurnCount)) return false;
            State = PlayState.Finished;
            Message = IsNormalPlay ? "交流を終了しました。" : "1回の交流を終了しました。";
            return true;
        }
        public bool Replay()
        {
            if (State != PlayState.Finished) return false;
            if (IsRuleV3) Interaction = Initial;
            return Begin("同じ組で新しい交流を開始しました。");
        }
        public void ChooseParticipants() { ClearResult(); State = PlayState.Selection; Message = "参加者を選び直してください。"; }
        private void ClearResult()
        {
            normalSession = null;
            historyVariants.Clear();
            PackageReader.ReleaseImage(decodedImage); decodedImage = null;
            if (GaugeState == null) PackageReader.ReleaseImage(Image);
            foreach (var frame in Transitions.Values.SelectMany(p => p)) PackageReader.ReleaseImage(frame.Image);
            Transitions.Clear();
            Rule3 = null;
            Initial = null;
            foreach (var texture in rule2Images) PackageReader.ReleaseImage(texture);
            rule2Images.Clear();
            Rule2 = null;
            Image = null; ResultImagePath = null; ResultCell = null; ResultVariant = null; ActionName = null; ReactionName = null; TurnCount = 0;
        }
        public void Dispose() { ClearResult(); }
    }
}
