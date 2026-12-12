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
        private const int FormatVersion = 1;
        private readonly DemoSession play;
        internal string SavePath { get; }
        internal string LockPath => SavePath + ".lock";

        public ServiceSaveStore(DemoSession play, string root)
        {
            if (!play.SupportsService) throw new InvalidDataException("営業には版2のパッケージが必要です。");
            this.play = play;
            SavePath = PackageReader.Resolve(Path.Combine(root, play.ManifestFingerprint + ".json"));
        }

        internal sealed class Snapshot
        {
            public int Generation;
            public int NextCustomer;
            public ServiceReceipt[] Receipts;
        }

        public Snapshot Load()
        {
            string json;
            try { json = File.ReadAllText(SavePath, Encoding.UTF8); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }

            var data = JsonUtility.FromJson<SaveFile>(json);
            Require(data != null && data.format_version == FormatVersion, "未対応の営業セーブ形式です。");
            Require(data.manifest_sha256 == play.ManifestFingerprint && data.package_version == 2 && data.rule_version == 1,
                "営業セーブとパッケージが一致しません。");
            var next = Array.FindIndex(play.Customers, customer => customer.character_id == data.next_customer_id);
            Require(next >= 0, "次の来客IDが不正です。");
            Require(data.receipts != null && data.generation > 0 && data.receipts.Length == data.generation,
                "精算明細または保存世代が不正です。");
            var ids = new HashSet<Guid>();
            var receipts = data.receipts.Select(record => Decode(record, ids)).ToArray();
            return new Snapshot { Generation = data.generation, NextCustomer = next, Receipts = receipts };
        }

        private ServiceReceipt Decode(SavedReceipt record, HashSet<Guid> ids)
        {
            if (record == null || !Guid.TryParseExact(record.id, "N", out var id) || id == Guid.Empty || !ids.Add(id))
                throw new InvalidDataException("接客IDが空または重複しています。");
            var customer = play.Customers.SingleOrDefault(value => value.character_id == record.customer_id);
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

        public void Save(int expectedGeneration, string nextCustomer, IEnumerable<ServiceReceipt> receipts)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SavePath));
            using (new FileStream(LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                var current = Load();
                if ((current?.Generation ?? 0) != expectedGeneration)
                    throw new ServiceSaveConflictException();
                var data = new SaveFile
                {
                    format_version = FormatVersion,
                    manifest_sha256 = play.ManifestFingerprint,
                    package_version = 2,
                    rule_version = 1,
                    generation = checked(expectedGeneration + 1),
                    next_customer_id = nextCustomer,
                    receipts = receipts.Select(Encode).ToArray()
                };
                var bytes = new UTF8Encoding(false).GetBytes(JsonUtility.ToJson(data, true));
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

        [Serializable] private sealed class SaveFile
        {
            public int format_version, package_version, rule_version, generation;
            public string manifest_sha256, next_customer_id;
            public SavedReceipt[] receipts;
        }

        [Serializable] private sealed class SavedReceipt
        {
            public string id, customer_id, employee_id, interaction_id, customer, employee, interaction;
            public int normal, confused, end, satisfaction, fee;
            public bool matches, cancelled;
        }
    }
}
