using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace PromptMatrixGame.Rules
{
    internal sealed partial class ManualFloor
    {
        private IFloorStorage storage;
        private byte[] journal = Array.Empty<byte>();
        public int Generation { get; private set; }
        public bool ReloadRequired { get; private set; }
        public string RecoveryNotice { get; private set; }

        private enum Operation : byte { Seat, Advance, Read, End, Settle, Mode, TakeOver, Resume }

        private sealed class Command
        {
            internal readonly Operation Kind;
            internal readonly Guid Id;
            internal readonly int Seat;
            internal readonly string Employee, Initial;
            internal readonly bool Defer;
            internal readonly ServiceMode Mode;
            internal Command(Operation kind, Guid id = default, int seat = 0, string employee = "",
                string initial = "", bool defer = false, ServiceMode mode = ServiceMode.Manual)
            {
                Kind = kind;
                Mode = mode;
                Id = id;
                Seat = seat;
                Employee = employee;
                Initial = initial;
                Defer = defer;
            }
        }

        // Execute against a detached floor. Existing UI references change only after the durable commit.
        private ManualFloor Detached()
        {
            var copy = (ManualFloor)MemberwiseClone();
            copy.storage = null;
            if (UsesTraining) copy.training = new Dictionary<string, StaffGrowth>(training, StringComparer.Ordinal);
            copy.visits = visits.Select(v => v.Copy()).ToList();
            copy.Visits = copy.visits.AsReadOnly();
            foreach (var v in copy.Occupied) v.Session = v.Session.ForkForCommit();
            return copy;
        }

        private void Publish(ManualFloor next)
        {
            for (int i = 0; i < visits.Count; i++) visits[i].Publish(next.visits[i]);
            while (visits.Count < next.visits.Count) visits.Add(next.visits[visits.Count]);
            UsesPersonality = next.UsesPersonality;
            training = next.training;
            ExtraActions = next.ExtraActions;
            Time = next.Time;
            Mode = next.Mode;
            SeatCount = next.SeatCount;
            seed = next.seed;
            Revision = next.Revision;
            Generation = next.Generation;
            journal = next.journal;
            Error = null;
        }

        private bool Apply(Command c)
        {
            switch (c.Kind)
            {
                case Operation.Seat: return Seat(Revision, c.Id, c.Seat, c.Employee, c.Initial);
                case Operation.Advance: return ReadyToAdvance(c.Defer) && Step();
                case Operation.Mode: return ChangeMode(Revision, c.Mode);
                case Operation.TakeOver: return Intervene(Revision, c.Id);
                case Operation.Resume: return Intervene(Revision, c.Id, false);
                case Operation.Read: return Read(Revision, c.Id);
                case Operation.End: return ConfirmEnd(Revision, c.Id);
                case Operation.Settle: return Find(c.Id)?.Status == VisitStatus.Seated && Settle(Revision, c.Id) != null;
                default: throw new InvalidDataException("未知の店舗操作です。");
            }
        }

        private bool Commit(Command c)
        {
            var next = Detached();
            advancing = true;
            try
            {
                using var stream = new MemoryStream();
                using var w = new BinaryWriter(stream, Encoding.UTF8, true);
                w.Write(journal);
                w.Write((byte)c.Kind);
                if (c.Kind == Operation.Mode) w.Write((byte)c.Mode);
                else if (c.Kind == Operation.Advance)
                {
                    w.Write(c.Defer);
                    foreach (var v in Occupied.Where(Manual))
                    {
                        w.Write(v.Switching);
                        w.Write(v.Reservation);
                    }
                }
                else
                {
                    w.Write(c.Id.ToByteArray());
                    if (c.Kind == Operation.Seat)
                    {
                        w.Write(c.Seat);
                        w.Write(c.Employee);
                        w.Write(c.Initial);
                    }
                }
                if (!next.Apply(c)) { Error = next.Error; return false; }
                for (int i = visits.Count; i < next.visits.Count; i++)
                    w.Write(next.visits[i].Id.ToByteArray());
                next.Generation++;
                next.journal = stream.ToArray();
                storage.Write(next.Encode(storage.Fingerprint));
                Publish(next);
                RecoveryNotice = storage.Notice;
                return true;
            }
            catch (Exception e) when (FloorStorage.FileError(e))
            {
                Error = e.Message;
                ReloadRequired = storage.Uncertain;
                return false;
            }
            finally { advancing = false; }
        }

        private static void Require(bool valid)
        {
            if (!valid) throw new InvalidDataException("店舗の保存内容または再現結果が一致しません。");
        }

        // A journal derives the queue, occupancy and receipts by running the real rules.
        // The independently recorded outcome below must match byte for byte on load.
        private const int ProfileMarker = -1901;
        private byte[] Encode(string fingerprint, bool legacyProfile = false)
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            w.Write(UsesPersonality ? 6 : 5);
            w.Write(3);
            w.Write(fingerprint);
            w.Write(seed);
            w.Write(Generation);
            w.Write(journal.Length);
            w.Write(journal);
            bool verifyEffects = UsesPersonality && !legacyProfile;
            if (verifyEffects)
            {
                w.Write(ProfileMarker);
                // The business header already holds the immutable roster for every day.
                if (!BusinessJournal) Profiles.Write(w);
            }
            w.Write(SeatCount);
            w.Write(ClosingTime);
            w.Write(capacity);
            w.Write(patience);
            w.Write(arrivals.Length);
            foreach (int t in arrivals) w.Write(t);
            w.Write(Time);
            w.Write(visits.Count);
            foreach (var v in visits)
            {
                w.Write(v.Id.ToByteArray());
                w.Write(v.Guest);
                w.Write(v.Arrival);
                w.Write((int)v.Status);
                w.Write(v.Seat);
                if (v.Session == null) continue;
                w.Write(v.Employee);
                w.Write(v.SeatedAt.Value);
                if (Schedule != null) w.Write(v.ExtensionSteps);
                w.Write((int)v.Phase.Value);
                w.Write(v.Session.InteractionId);
                w.Write(v.State.Matches);
                w.Write(v.State.Turns);
                w.Write(v.State.Stamina);
                w.Write(v.State.Seed);
                w.Write(v.State.Intimacy);
                w.Write(v.State.Excitement);
                w.Write(v.State.Burden);
                w.Write((int)v.State.End);
                foreach (var entry in v.History)
                {
                    w.Write(entry.To);
                    w.Write(entry.Action?.ReactionId ?? "");
                    w.Write(entry.Action?.Asset.CandidateId ?? "");
                    w.Write(entry.Action?.Roll ?? -1);
                    if (verifyEffects && entry.Action != null)
                    {
                        var effect = entry.Personality;
                        // One byte per action: biased transfer (0..16), trigger and actual skill impact.
                        w.Write((byte)(8 + (effect?.Transfer ?? 0) +
                            (effect?.ActivatedSkill != null ? 32 : 0) + (effect?.SkillApplied == true ? 64 : 0)));
                    }
                }
                w.Write(v.Score?.Total ?? -1);
                w.Write(v.Session.Fee ?? -1);
                w.Write(v.Paid ?? -1);
            }
            w.Write(Completed);
            w.Write(Sales);
            if (UsesTraining)
            {
                w.Write(ExtraActions);
                foreach (var id in training.Keys.OrderBy(x => x, StringComparer.Ordinal))
                    w.Write((ushort)training[id].SpeedCredit);
            }
            // Old manual-only format 5 records keep their exact byte representation.
            if (Mode != ServiceMode.Manual)
            {
                w.Write((byte)Mode);
                w.Write(RegularsEnabled ? 3 : GrowthEnabled ? 2 : 1); // automatic policy version
                foreach (var v in Occupied) w.Write(v.Intervening);
            }
            return stream.ToArray();
        }

        private static Guid ReadId(BinaryReader r)
        {
            byte[] bytes = r.ReadBytes(16);
            Require(bytes.Length == 16);
            return new Guid(bytes);
        }

        private void Replay(BinaryReader r)
        {
            var kind = (Operation)r.ReadByte();
            Command c;
            if (kind == Operation.Mode) c = new Command(kind, mode: (ServiceMode)r.ReadByte());
            else if (kind == Operation.Advance)
            {
                c = new Command(kind, defer: r.ReadBoolean());
                foreach (var v in Occupied.Where(Manual))
                {
                    bool switching = r.ReadBoolean();
                    Require(Reserve(Revision, v.Id, r.ReadString(), switching));
                }
            }
            else
            {
                var id = ReadId(r);
                c = kind == Operation.Seat ? new Command(kind, id, r.ReadInt32(), r.ReadString(), r.ReadString())
                    : new Command(kind, id);
            }
            int count = visits.Count;
            if (!Apply(c)) throw new InvalidDataException(Error ?? "店舗操作の再現に失敗しました。");
            for (int i = count; i < visits.Count; i++)
            {
                Guid id = ReadId(r);
                Require(id != Guid.Empty && visits.Take(i).All(v => v.Id != id));
                visits[i].Id = id;
            }
        }

        internal void Attach(IFloorStorage store, bool restoreSeats = false)
        {
            if (CustomerSeating != (store as ICustomerJournal)?.Seating)
                throw new InvalidOperationException("顧客相性に対応した保存形式が必要です。");
            if (UsesTraining && (!(store is ITrainingJournal trained) || !trained.UsesTraining)) throw new InvalidOperationException("育成に対応した保存形式が必要です。");
            // Legacy journals replay automatic choices without a policy field.
            if (Policy != ServicePolicy.Standard && (!(store is IPolicyJournal journalStore) || journalStore.Policy != Policy))
                throw new InvalidOperationException("この保存形式では標準の接客方針のみ使用できます。");
            if ((Schedule != null && !(store is IScheduledJournal)) || storage != null || Revision != 0)
                throw new InvalidOperationException();
            if (UsesPersonality && Profiles == null) throw new InvalidDataException(PersonalityRoster.Mismatch);
            var bytes = store.Load();
            if (bytes != null)
            {
                var next = Detached();
                using var r = new BinaryReader(new MemoryStream(bytes));
                int format = r.ReadInt32();
                // An older standalone floor may already use a schema-5 manifest from 19-D.
                if (format == 5 && !(store is ICustomerJournal)) next.UsesPersonality = false;
                Require(format == (next.UsesPersonality ? 6 : 5) && r.ReadInt32() == 3 && r.ReadString() == store.Fingerprint);
                next.seed = r.ReadUInt32();
                next.Generation = r.ReadInt32();
                int length = r.ReadInt32();
                Require(length > 0 && length <= bytes.Length && next.Generation > 0 && next.Generation <= length);
                next.journal = r.ReadBytes(length);
                bool legacyProfile = false;
                if (next.UsesPersonality)
                {
                    int marker = r.ReadInt32();
                    if (marker == ProfileMarker)
                    {
                        if (!BusinessJournal) Profiles.Verify(r);
                    }
                    else
                    {
                        // Prior format 6 stored the seat count directly after the journal.
                        Require(marker >= 1 && marker <= 5);
                        legacyProfile = true;
                        r.BaseStream.Position -= sizeof(int);
                    }
                }
                if (restoreSeats)
                {
                    int seats = r.ReadInt32();
                    Require(seats >= 1 && seats <= 4);
                    next.SeatCount = seats;
                }
                using var log = new BinaryReader(new MemoryStream(next.journal));
                for (int i = 0; i < next.Generation; i++) next.Replay(log);
                Require(log.BaseStream.Position == length && bytes.SequenceEqual(next.Encode(store.Fingerprint, legacyProfile)));
                Publish(next);
            }
            storage = store;
            RecoveryNotice = store.Notice;
        }
    }

    // Only the enclosing business record can reconstruct the schedule before replay.
    internal interface IScheduledJournal : IFloorStorage { }

    internal interface IPolicyJournal : IScheduledJournal { ServicePolicy Policy { get; } }

    internal interface ICustomerJournal : ITrainingJournal { ICustomerSeating Seating { get; } }

    internal interface ITrainingJournal : IPolicyJournal { bool UsesTraining { get; } }

    internal interface IFloorStorage
    {
        string Fingerprint { get; }
        string Notice { get; }
        bool Uncertain { get; }
        byte[] Load();
        void Write(byte[] payload);
    }

    internal sealed class FloorStorage : IFloorStorage
    {
        private readonly int limit;
        private byte[] expected, expectedMirror, expectedStamp;
        public string Fingerprint { get; }
        internal string PathName { get; }
        internal string Mirror => PathName + ".bak";
        public string Notice { get; private set; }
        public bool Uncertain { get; private set; }

        internal FloorStorage(string root, string fingerprint, Guid? business = null)
        {
            if (fingerprint == null || fingerprint.Length != 64 || !fingerprint.All(Uri.IsHexDigit))
                throw new ArgumentException(nameof(fingerprint));
            Fingerprint = fingerprint;
            limit = (business.HasValue ? 32 : 4) * 1024 * 1024;
            PathName = business.HasValue
                ? Path.Combine(root, fingerprint, business.Value.ToString("N") + ".business")
                : Path.Combine(root, fingerprint + ".floor5");
        }

        internal static bool FileError(Exception e) => e is IOException || e is UnauthorizedAccessException ||
            e is InvalidDataException;

        private FileStream Lock()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PathName));
            return new FileStream(PathName + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }

        private byte[] Read(string path)
        {
            try
            {
                using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (f.Length > limit) throw new InvalidDataException("店舗保存のサイズ上限を超えています。");
                var bytes = new byte[(int)f.Length];
                for (int offset = 0; offset < bytes.Length;)
                {
                    int count = f.Read(bytes, offset, bytes.Length - offset);
                    if (count == 0) throw new EndOfStreamException();
                    offset += count;
                }
                return bytes;
            }
            catch (FileNotFoundException) { return null; }
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        // Windows SDK bcrypt.h: BCRYPT_SHA256_ALG_HANDLE, available from Windows 10.
        [System.Runtime.InteropServices.DllImport("bcrypt.dll", ExactSpelling = true)]
        private static extern int BCryptHash(IntPtr algorithm, IntPtr secret, int secretLength,
            byte[] input, int length, [System.Runtime.InteropServices.Out] byte[] output, int outputLength);
#endif

        private static byte[] Digest(byte[] bytes, int length)
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            // Mono's managed SHA256 dominates large saves. Keep the same digest on all runtimes.
            if (length >= 65536)
            {
                try
                {
                    var digest = new byte[32];
                    if (BCryptHash(new IntPtr(0x41), IntPtr.Zero, 0, bytes, length, digest, digest.Length) == 0)
                        return digest;
                }
                catch (EntryPointNotFoundException) { }
                catch (DllNotFoundException) { }
            }
#endif
            using var hash = SHA256.Create();
            return hash.ComputeHash(bytes, 0, length);
        }

        private static byte[] Pack(byte[] payload)
        {
            var packed = new byte[checked(payload.Length + 32)];
            Buffer.BlockCopy(payload, 0, packed, 0, payload.Length);
            Digest(payload, payload.Length).CopyTo(packed, payload.Length);
            return packed;
        }

        private static byte[] Unpack(byte[] file)
        {
            if (file == null || file.Length <= 32) return null;
            int length = file.Length - 32;
            if (!file.AsSpan(length).SequenceEqual(Digest(file, length))) return null;
            return file.AsSpan(0, length).ToArray();
        }

        public byte[] Load()
        {
            using var gate = Lock();
            expectedStamp = ReadStamp(gate);
            expected = Read(PathName);
            expectedMirror = Read(Mirror);
            if (expected == null && expectedMirror == null && gate.Length == 0) return null;
            var payload = Unpack(expected);
            if (payload != null && (expectedStamp.Length != 32 ||
                expected.AsSpan(expected.Length - 32).SequenceEqual(expectedStamp)))
            {
                if (!Same(expected, expectedMirror)) Notice = "復旧用コピーが本体と異なります。次回保存時に更新します。";
                return payload;
            }
            // A crash or failed backup after a payment must never revive an older unpaid bill.
            if (gate.Length != 32 || expectedMirror == null || expectedMirror.Length < 32)
                throw new InvalidDataException("本体が不正で、復旧用コピーの世代を確認できません。");
            if (!expectedMirror.AsSpan(expectedMirror.Length - 32).SequenceEqual(expectedStamp))
                throw new InvalidDataException("復旧用コピーが最終確定世代と一致しません。");
            payload = Unpack(expectedMirror);
            if (payload == null) throw new InvalidDataException("店舗保存と復旧用コピーの双方を読み込めません。");
            Notice = "復旧用コピーから再開しました。世代と売上を確認してください。";
            return payload;
        }

        // Compare the complete buffers without an IEnumerable<byte> iterator per file pass.
        private static bool Same(byte[] a, byte[] b) =>
            a == b || (a != null && b != null && a.AsSpan().SequenceEqual(b));

        // Reuse a bounded buffer for verification instead of allocating a full file on every pass.
        private byte[] comparison;
        private bool MatchesFile(string path, byte[] bytes)
        {
            try
            {
                using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (f.Length > limit) throw new InvalidDataException("店舗保存のサイズ上限を超えています。");
                if (bytes == null || f.Length != bytes.Length) return false;
                comparison ??= new byte[65536];
                for (int offset = 0; offset < bytes.Length;)
                {
                    int count = f.Read(comparison, 0, Math.Min(comparison.Length, bytes.Length - offset));
                    if (count == 0 || !bytes.AsSpan(offset, count).SequenceEqual(comparison.AsSpan(0, count))) return false;
                    offset += count;
                }
                return true;
            }
            catch (FileNotFoundException) { return bytes == null; }
        }

        private void Replace(string path, byte[] before, byte[] bytes)
        {
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var f = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    f.Write(bytes, 0, bytes.Length);
                    f.Flush(true);
                }
                if (!MatchesFile(temp, bytes)) throw new IOException("一時保存を確認できません。");
                for (int attempt = 0; ; attempt++)
                {
                    try
                    {
                        if (before == null) File.Move(temp, path);
                        else File.Replace(temp, path, null);
                        break;
                    }
                    catch (IOException e) when (attempt < 3 &&
                        ((e.HResult & 65535) == 32 || (e.HResult & 65535) == 1175))
                    {
                        if (!MatchesFile(path, before) || !MatchesFile(temp, bytes)) throw;
                        Thread.Sleep(20 << attempt);
                    }
                }
            }
            finally
            {
                try { File.Delete(temp); }
                catch (Exception e) when (FileError(e)) { }
            }
        }

        // The lock is also a durable witness: empty for a new slot, one byte while
        // replacing, or the checksum of the last confirmed primary.
        private static byte[] ReadStamp(FileStream gate)
        {
            if (gate.Length != 0 && gate.Length != 1 && gate.Length != 32)
                throw new InvalidDataException("店舗保存の世代記録が不正です。");
            var stamp = new byte[(int)gate.Length];
            if (gate.Read(stamp, 0, stamp.Length) != stamp.Length)
                throw new IOException("世代記録を取得できません。");
            return stamp;
        }

        private void Stamp(FileStream gate, byte[] value)
        {
            gate.Position = 0;
            gate.SetLength(value.Length);
            gate.Write(value, 0, value.Length);
            gate.Flush(true);
            expectedStamp = value;
        }

        public void Write(byte[] payload)
        {
            var bytes = Pack(payload);
            if (bytes.Length > limit) throw new InvalidDataException("店舗保存のサイズ上限を超えています。");
            using var gate = Lock();
            var priorStamp = ReadStamp(gate);
            if (!Same(priorStamp, expectedStamp) || !MatchesFile(PathName, expected) || !MatchesFile(Mirror, expectedMirror))
            {
                Uncertain = true;
                throw new IOException("店舗保存が変更されました。再読込してください。");
            }

            Stamp(gate, new byte[] { 1 });
            // The primary replacement is the commit point, even if the OS reports a late error.
            Uncertain = true;
            try { Replace(PathName, expected, bytes); }
            catch (Exception e) when (FileError(e))
            {
                var actual = Read(PathName);
                if (Same(actual, expected))
                {
                    Stamp(gate, priorStamp);
                    Uncertain = false;
                    throw;
                }
                if (!Same(actual, bytes)) throw;
            }
            if (!MatchesFile(PathName, bytes)) throw new IOException("店舗保存の確定を確認できません。");
            expected = bytes;
            Uncertain = false;
            Notice = null;
            try
            {
                Stamp(gate, bytes.AsSpan(bytes.Length - 32).ToArray());
                Replace(Mirror, expectedMirror, bytes);
                expectedMirror = Read(Mirror);
                if (!Same(expectedMirror, bytes)) throw new IOException("復旧用コピーの照合に失敗しました。");
            }
            catch (Exception e) when (FileError(e))
            {
                Notice = "本体は保存済みです。復旧用コピーを更新できません。 " + e.Message;
            }
        }
    }
}
