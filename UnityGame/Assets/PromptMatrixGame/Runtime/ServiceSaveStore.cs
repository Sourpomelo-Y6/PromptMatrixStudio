using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PromptMatrixGame.Rules;
using UnityEngine;

namespace PromptMatrixGame
{
    internal sealed class ServiceSaveConflictException : IOException
    {
        public ServiceSaveConflictException() : base("別の画面で営業セーブが更新されました。") { }
    }

    internal sealed class ServiceSaveStore
    {
        private int FormatVersion => play.Independent ? 2 : 1;
        private readonly DemoSession play;
        private string loadedJson;
        internal string SavePath { get; }
        internal string LockPath => SavePath + ".lock";

        public ServiceSaveStore(DemoSession play, string root)
        {
            if (!play.SupportsService) throw new InvalidDataException("営業には版2または版4のパッケージが必要です。");
            this.play = play;
            SavePath = PackageReader.Resolve(Path.Combine(root, play.ManifestFingerprint + ".json"));
        }

        internal sealed class Snapshot
        {
            public int Generation;
            public int NextCustomer;
            public ActiveVisit Active;
            public ServiceReceipt[] Receipts;
        }

        public Snapshot Load()
        {
            var snapshot = Read(out var json);
            loadedJson = json;
            return snapshot;
        }

        private Snapshot Read(out string json)
        {
            json = null;
            try { json = File.ReadAllText(SavePath, Encoding.UTF8); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }

            var data = JsonUtility.FromJson<SaveFile>(json);
            Require(data != null && data.format_version == FormatVersion, "未対応の営業セーブ形式です。");
            Require(data.manifest_sha256 == play.ManifestFingerprint && data.package_version == (play.Independent ? 4 : 2) && data.rule_version == 1,
                "営業セーブとパッケージが一致しません。");
            var next = Array.FindIndex(play.Guests, customer => customer.character_id == data.next_customer_id);
            Require(next >= 0, "次の来客IDが不正です。");
            Require(data.receipts != null && data.generation > 0 && (play.Independent ? data.receipts.Length <= data.generation : data.receipts.Length == data.generation),
                "精算明細または保存世代が不正です。");
            var ids = new HashSet<Guid>();
            var receipts = data.receipts.Select(record => Decode(record, ids)).ToArray();
            ActiveVisit active = null;
            if (play.Independent)
            {
                Require(data.active != null && data.active.Length <= 1 && data.occupied == (data.active.Length == 1),
                    "営業セーブの配席情報が不正です。");
                active = data.active.SingleOrDefault();
                Require(data.occupied || receipts.Length > 0, "営業記録がありません。");
                if (data.occupied)
                {
                    Require(active != null && Guid.TryParseExact(active.id, "N", out var id) && id != Guid.Empty && !ids.Contains(id)
                        && active.turns != null && active.turns.Length <= NormalPlayRules.TurnLimit
                        && play.Guests[(next + play.Guests.Length - 1) % play.Guests.Length].character_id == active.customer_id,
                        "接客ID、来客順または行動履歴が不正です。");
                }
            }
            return new Snapshot { Generation = data.generation, NextCustomer = next, Receipts = receipts, Active = active };
        }

        private ServiceReceipt Decode(SavedReceipt record, HashSet<Guid> ids)
        {
            if (record == null || !Guid.TryParseExact(record.id, "N", out var id) || id == Guid.Empty || !ids.Add(id))
                throw new InvalidDataException("接客IDが空または重複しています。");
            var customer = play.Guests.SingleOrDefault(value => value.character_id == record.customer_id);
            var employee = play.Employees.SingleOrDefault(value => value.character_id == record.employee_id);
            var interaction = play.Interactions.SingleOrDefault(value => value.interaction_type_id == record.interaction_id);
            Require(customer != null && employee != null && interaction != null
                && customer.name == record.customer && employee.name == record.employee && interaction.name == record.interaction,
                "精算明細の参加者または交流が不正です。");
            Require(record.matches == employee.feature_ids.Intersect(customer.preferred_feature_ids, StringComparer.Ordinal).Any(),
                "精算明細の相性が不正です。");
            var count = (long)record.normal + record.confused;
            var end = (NormalPlayEnd)record.end;
            Require(record.normal >= 0 && record.confused >= 0 && count <= NormalPlayRules.TurnLimit
                && ((end == NormalPlayEnd.Manual && count < NormalPlayRules.TurnLimit)
                    || (end == NormalPlayEnd.TurnLimit && count == NormalPlayRules.TurnLimit)
                    || (end == NormalPlayEnd.Stamina && count == NormalPlayRules.TurnLimit)), "精算明細の手数または終了理由が不正です。");
            var receipt = new ServiceReceipt(id, record.customer_id, record.employee_id, record.interaction_id,
                record.customer, record.employee, record.matches, end, record.normal, record.confused);
            Require(receipt.Cancelled == record.cancelled && (receipt.Satisfaction ?? -1) == record.satisfaction && receipt.Fee == record.fee,
                "精算明細の点数または料金が不正です。");
            return receipt;
        }

        public void Save(int expectedGeneration, string nextCustomer, IEnumerable<ServiceReceipt> receipts, ActiveVisit active = null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SavePath));
            using (new FileStream(LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                var current = Read(out var currentJson);
                if ((current?.Generation ?? 0) != expectedGeneration || (play.Independent && currentJson != loadedJson))
                    throw new ServiceSaveConflictException();
                var data = new SaveFile
                {
                    format_version = FormatVersion,
                    manifest_sha256 = play.ManifestFingerprint,
                    package_version = play.Independent ? 4 : 2,
                    occupied = active != null,
                    active = active == null ? Array.Empty<ActiveVisit>() : new[] { active },
                    rule_version = 1,
                    generation = checked(expectedGeneration + 1),
                    next_customer_id = nextCustomer,
                    receipts = receipts.Select(Encode).ToArray()
                };
                var json = JsonUtility.ToJson(data, true);
                var bytes = new UTF8Encoding(false).GetBytes(json);
                var temporary = SavePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        stream.Write(bytes, 0, bytes.Length);
                        stream.Flush(true);
                    }
                    if (current == null) File.Move(temporary, SavePath);
                    else File.Replace(temporary, SavePath, null);
                    loadedJson = json;
                }
                finally
                {
                    try { File.Delete(temporary); }
                    catch (Exception ex) when (PackageReader.IsDataError(ex)) { }
                }
            }
        }

        private SavedReceipt Encode(ServiceReceipt receipt) => new SavedReceipt
        {
            id = receipt.Id.ToString("N"),
            customer_id = receipt.CustomerId,
            employee_id = receipt.EmployeeId,
            interaction_id = receipt.InteractionId,
            interaction = play.Interactions.Single(value => value.interaction_type_id == receipt.InteractionId).name,
            customer = receipt.Customer,
            employee = receipt.Employee,
            matches = receipt.Matches,
            normal = receipt.NormalCount,
            confused = receipt.ConfusedCount,
            end = (int)receipt.End,
            cancelled = receipt.Cancelled,
            satisfaction = receipt.Satisfaction ?? -1,
            fee = receipt.Fee
        };

        private static void Require(bool valid, string message)
        {
            if (!valid) throw new InvalidDataException(message);
        }

        [Serializable] internal sealed class SavedTurn
        {
            public int number, stamina;
            public long seed;
            public string action, reaction, candidate;
        }

        [Serializable] internal sealed class ActiveVisit
        {
            public string id, employee_id, customer_id, interaction_id, screen;
            public bool matches;
            public int stamina, end, count;
            public long seed;
            public SavedTurn[] turns;

            internal static ActiveVisit Capture(Guid id, DemoSession session) => new ActiveVisit
            {
                id = id.ToString("N"), employee_id = session.Employee.character_id,
                customer_id = session.Customer.character_id, interaction_id = session.Interaction.interaction_type_id,
                matches = session.NormalPlayMatches, screen = session.State.ToString(), end = (int)session.End,
                stamina = session.RemainingStamina, seed = session.NormalPlaySeed, count = session.TurnCount,
                turns = session.NormalPlayHistory.Select(t => new SavedTurn
                {
                    number = t.Number, action = t.ActionId, reaction = t.Draw.ReactionId, candidate = t.Asset.CandidateId,
                    stamina = t.Stamina, seed = t.Draw.NextSeed
                }).ToArray()
            };

            // Replay at most three actions in an isolated session. The same visit indices
            // also reconstruct partner and narration tracks when employee IDs repeat.
            internal void Restore(DemoSession target)
            {
                Require(target.Select(target.Employees.SingleOrDefault(c => c.character_id == employee_id),
                    target.Guests.SingleOrDefault(c => c.character_id == customer_id),
                    target.Interactions.SingleOrDefault(i => i.interaction_type_id == interaction_id)) && target.Start(),
                    "保存された配席を復元できません。");
                for (int i = 0; i < turns.Length; i++)
                {
                    Require(turns[i] != null && target.Play(turns[i].action), "行動を復元できません。" + target.Message);
                    if (i + 1 < turns.Length || screen != nameof(PlayState.Result))
                        Require(target.AdvanceResult(), "結果の確認状態が不正です。");
                }
                if (screen == nameof(PlayState.Finished) && target.State == PlayState.Playing)
                    Require(target.Finish(), "終了状態が不正です。");
                Require(JsonUtility.ToJson(this) == JsonUtility.ToJson(Capture(Guid.ParseExact(id, "N"), target)),
                    "接客履歴と素材・体力・乱数・画面が一致しません。");
            }
        }

        [Serializable] private sealed class SaveFile
        {
            public int format_version, package_version, rule_version, generation;
            public string manifest_sha256, next_customer_id;
            public SavedReceipt[] receipts;
            public bool occupied;
            public ActiveVisit[] active;
        }

        [Serializable] private sealed class SavedReceipt
        {
            public string id, customer_id, employee_id, interaction_id, customer, employee, interaction;
            public int normal, confused, end, satisfaction, fee;
            public bool matches, cancelled;
        }
    }
}
