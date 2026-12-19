using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PromptMatrixGame.Rules;
using UnityEngine;

namespace PromptMatrixGame
{
    // Format 3 has its own reader. Never reinterpret or upgrade a rule-1 file.
    internal sealed class ServiceSaveStoreV2
    {
        [Serializable] private sealed class Turn
        {
            public string action, reaction, special, asset_action, candidate;
            public int visit, roll, open_roll, stamina, intimacy, excitement, burden, end;
            public long before_seed, reaction_seed, seed;
            public bool counted, captured, opened, recovery_used, recovery_only;

            internal static Turn From(NormalPlayTurnV2 t) => new Turn
            {
                action = t.ActionId, reaction = t.ReactionId, special = t.SpecialId, counted = t.SpecialCounts,
                asset_action = t.AssetActionId, candidate = t.Asset.CandidateId, visit = t.AssetVisit,
                before_seed = t.Before.Seed, reaction_seed = t.ReactionSeed, seed = t.After.Seed,
                roll = t.Roll, open_roll = t.OpenRoll ?? -1, stamina = t.After.Stamina,
                intimacy = t.After.Intimacy, excitement = t.After.Excitement, burden = t.After.Burden,
                captured = t.After.Captured, opened = t.After.Opened, recovery_used = t.After.RecoveryUsed,
                recovery_only = t.After.RecoveryOnly, end = (int)t.After.End
            };
        }

        [Serializable] private sealed class Visit
        {
            public string id, employee_id, customer_id, interaction_id, screen;
            public long initial_seed, seed;
            public int stamina, end, satisfaction, base_fee, fee;
            public bool matches;
            public Turn[] turns;

            internal static Visit Capture(Guid id, DemoSession play)
            {
                var game = play.Rule2;
                var bill = play.State == PlayState.Finished ? new ServiceReceiptV2(id, play) : null;
                return new Visit
                {
                    id = id.ToString("N"), customer_id = play.Customer.character_id,
                    employee_id = play.Employee.character_id, interaction_id = play.Interaction.interaction_type_id,
                    initial_seed = game.History.FirstOrDefault()?.Before.Seed ?? game.State.Seed,
                    seed = game.State.Seed, stamina = game.State.Stamina, end = (int)game.State.End,
                    matches = game.State.Matches, screen = play.State.ToString(),
                    satisfaction = bill?.Satisfaction ?? -1, base_fee = bill?.BaseFee ?? 0, fee = bill?.Fee ?? 0,
                    turns = game.History.Select(Turn.From).ToArray()
                };
            }

            // One checkpoint for seating, two per acknowledged turn, one for a voluntary stop.
            internal int Checkpoints => 1 + 2 * turns.Length - (screen == nameof(PlayState.Result) ? 1 : 0)
                + (end == (int)NormalPlayEndV2.Manual || end == (int)NormalPlayEndV2.Cancelled ? 1 : 0);

            internal DemoSession Replay(DemoSession source, bool settled)
            {
                Require(initial_seed >= 0 && initial_seed <= uint.MaxValue && turns != null &&
                    turns.Length <= NormalPlayRulesV2.TurnLimit, "初期乱数または手数が不正です。");
                var play = source.NewSelection((uint)initial_seed, settled);
                try
                {
                    Require(play.Select(play.Employees.SingleOrDefault(e => e.character_id == employee_id),
                        play.Guests.SingleOrDefault(c => c.character_id == customer_id),
                        play.Interactions.SingleOrDefault(i => i.interaction_type_id == interaction_id)) &&
                        play.Start(), "配席を復元できません。");
                    for (int i = 0; i < turns.Length; i++)
                    {
                        Require(turns[i] != null && !string.IsNullOrEmpty(turns[i].action) && play.Play(turns[i].action),
                            "保存された行動または素材を復元できません。" + play.Message);
                        if (i + 1 < turns.Length || screen != nameof(PlayState.Result))
                            Require(play.AdvanceResult(), "読了状態が不正です。");
                    }
                    if (screen == nameof(PlayState.Finished) && play.State == PlayState.Playing)
                        Require(play.Finish(), "手動終了を復元できません。");
                    Require(!settled || play.State == PlayState.Finished, "未完了の精算明細です。");
                    Require(JsonUtility.ToJson(this) == JsonUtility.ToJson(Capture(Guid.ParseExact(id, "N"), play)),
                        "営業履歴の抽選・素材・画面・料金が再現結果と一致しません。");
                    return play;
                }
                catch { play.Dispose(); throw; }
            }
        }

        [Serializable] private sealed class SaveFile
        {
            public int format_version, package_version, rule_version, generation;
            public string manifest_sha256, next_customer_id;
            public Visit[] receipts, active;
        }

        private readonly string fingerprint;
        private SaveFile saved;
        private byte[] loaded;
        internal string SavePath { get; }
        internal string LockPath => SavePath + ".lock";
        internal int Generation => saved?.generation ?? 0;
        internal Guid? ActiveId => saved?.active.FirstOrDefault() is Visit v ? Guid.ParseExact(v.id, "N") : (Guid?)null;

        internal ServiceSaveStoreV2(DemoSession source, string root)
        {
            if (!source.IsRuleV2 || !source.Independent || string.IsNullOrWhiteSpace(root))
                throw new InvalidDataException("形式3には版4・ルール版2と保存先が必要です。");
            fingerprint = source.ManifestFingerprint;
            SavePath = PackageReader.Resolve(Path.Combine(root, fingerprint + ".json"));
        }

        private static void Require(bool valid, string message)
        {
            if (!valid) throw new InvalidDataException(message);
        }

        private byte[] Read()
        {
            try { return File.ReadAllBytes(SavePath); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        internal DemoSession Load(DemoSession source, List<ServiceReceiptV2> history, out int next)
        {
            next = 0;
            loaded = Read();
            if (loaded == null) return source.NewSelection();
            var json = new UTF8Encoding(false, true).GetString(loaded);
            var file = JsonUtility.FromJson<SaveFile>(json);
            Require(file != null && file.format_version == 3 && file.package_version == 4 &&
                file.rule_version == 2 && file.manifest_sha256 == fingerprint, "営業セーブ形式または対象が一致しません。");
            Require(file.receipts != null && file.active != null && file.active.Length <= 1 &&
                file.receipts.Length + file.active.Length > 0 && file.generation > 0, "営業記録が不正です。");
            // JsonUtility silently defaults missing fields. Accept only the complete writer representation.
            Require(JsonUtility.ToJson(file) == json, "形式3の保存内容が欠落または破損しています。");
            var guests = source.Guests;
            next = Array.FindIndex(guests, c => c.character_id == file.next_customer_id);
            var last = file.active.SingleOrDefault() ?? file.receipts.LastOrDefault();
            Require(next >= 0 && last != null && guests[(next + guests.Length - 1) % guests.Length].character_id ==
                last.customer_id, "来客順が不正です。");
            long count = 0;
            var ids = new HashSet<Guid>();
            foreach (var v in file.receipts.Concat(file.active))
            {
                if (v == null || !Guid.TryParseExact(v.id, "N", out var id) || id == Guid.Empty || !ids.Add(id))
                    throw new InvalidDataException("接客IDが不正または重複しています。");
                bool settled = history.Count < file.receipts.Length;
                if (settled)
                {
                    using var past = v.Replay(source, true);
                    history.Add(new ServiceReceiptV2(id, past));
                    count++;
                }
                Require(v.turns != null, "行動履歴がありません。");
                count += v.Checkpoints;
            }
            Require(count == file.generation, "保存世代が履歴と一致しません。");
            saved = file;
            return Resume(source);
        }

        internal DemoSession Resume(DemoSession source) =>
            saved?.active.SingleOrDefault()?.Replay(source, false) ?? source.NewSelection();

        internal Action<int> OnReplaceRetry;
        internal const int MaxReplaceRetries = 3;

        private void ReplaceSave(string temp)
        {
            // Keep the same gate and flushed file throughout. Never repeat the settlement.
            for (int attempt = 0; ; attempt++)
            {
                try { File.Replace(temp, SavePath, null); return; }
                catch (IOException ex) when (ex.HResult == unchecked((int)0x80070020) && attempt < MaxReplaceRetries)
                {
                    OnReplaceRetry?.Invoke(attempt + 1);
                    System.Threading.Thread.Sleep(10 << attempt);
                    var current = Read();
                    if (current == null || !current.SequenceEqual(loaded))
                        throw new ServiceSaveConflictException();
                }
            }
        }

        internal void Commit(Guid id, DemoSession play, string next, bool settle)
        {
            var visit = Visit.Capture(id, play);
            var past = saved?.receipts ?? Array.Empty<Visit>();
            if (settle)
            {
                Require(ActiveId == id && play.State == PlayState.Finished &&
                    JsonUtility.ToJson(saved.active[0]) == JsonUtility.ToJson(visit), "精算対象が一致しません。");
                past = past.Append(visit).ToArray();
            }
            var file = new SaveFile
            {
                format_version = 3, package_version = 4, rule_version = 2, manifest_sha256 = fingerprint,
                generation = checked(Generation + 1), next_customer_id = next, receipts = past,
                active = settle ? Array.Empty<Visit>() : new[] { visit }
            };
            var bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(file));
            Directory.CreateDirectory(Path.GetDirectoryName(SavePath));
            using var gate = new FileStream(LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            var current = Read();
            if (current == null ? loaded != null : loaded == null || !current.SequenceEqual(loaded))
                throw new ServiceSaveConflictException();
            var temp = SavePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (current == null) File.Move(temp, SavePath);
                else ReplaceSave(temp);
                loaded = bytes;
                saved = file;
            }
            finally
            {
                try { File.Delete(temp); }
                catch (Exception ex) when (PackageReader.IsDataError(ex)) { }
            }
        }
    }
}
