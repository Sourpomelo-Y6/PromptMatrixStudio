using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    internal enum ShiftKind : byte { Off, FullDay, Early, Late }
    internal enum FatigueLevel : byte { Fresh, Well, Tired, Exhausted, NeedsRest }
    internal enum ShiftStatus : byte { Available, BeforeShift, Ended, Off, NeedsRest, Closed }

    // Immutable morning conditions. A shift ending only blocks new assignments.
    internal sealed class EmployeeShift
    {
        public const int Changeover = 8;
        public const int Closing = 20;
        public const int Limit = 100;
        public const int Recovery = 50;
        public static int RecoveryAmount(bool restRoom) => restRoom ? 70 : Recovery;
        public ShiftKind Kind { get; }
        public int Fatigue { get; }
        public FatigueLevel Level => Fatigue == Limit ? FatigueLevel.NeedsRest :
            Fatigue >= 80 ? FatigueLevel.Exhausted : Fatigue >= 60 ? FatigueLevel.Tired :
            Fatigue >= 30 ? FatigueLevel.Well : FatigueLevel.Fresh;
        public int Penalty => Level == FatigueLevel.Exhausted ? 8 : Level == FatigueLevel.Tired ? 3 : 0;

        public EmployeeShift(ShiftKind kind, int fatigue)
        {
            if ((byte)kind > (byte)ShiftKind.Late) throw new ArgumentOutOfRangeException(nameof(kind));
            if (fatigue < 0 || fatigue > Limit) throw new ArgumentOutOfRangeException(nameof(fatigue));
            if (fatigue == Limit && kind != ShiftKind.Off)
                throw new ArgumentException("要休養の担当は勤務できません。", nameof(kind));
            Kind = kind;
            Fatigue = fatigue;
        }

        public ShiftStatus StatusAt(int clock)
        {
            if (clock < 0) throw new ArgumentOutOfRangeException(nameof(clock));
            if (clock >= Closing) return ShiftStatus.Closed;
            if (Level == FatigueLevel.NeedsRest) return ShiftStatus.NeedsRest;
            if (Kind == ShiftKind.Off) return ShiftStatus.Off;
            if (Kind == ShiftKind.Early && clock >= Changeover) return ShiftStatus.Ended;
            if (Kind == ShiftKind.Late && clock < Changeover) return ShiftStatus.BeforeShift;
            return ShiftStatus.Available;
        }

        public int AdjustSatisfaction(int raw)
        {
            if (raw < 0 || raw > 100) throw new ArgumentOutOfRangeException(nameof(raw));
            return Math.Max(0, raw - Penalty);
        }

        // Cancelled visits never count as completions. Their actual extension steps still count.
        public int NextFatigue(int completed, int extensionSteps, bool restRoom = false)
        {
            if (completed < 0) throw new ArgumentOutOfRangeException(nameof(completed));
            if (extensionSteps < 0 || (Kind != ShiftKind.Early && extensionSteps != 0))
                throw new ArgumentOutOfRangeException(nameof(extensionSteps));
            if (Kind == ShiftKind.Off)
            {
                if (completed != 0) throw new ArgumentException("休日に接客実績があります。", nameof(completed));
                return Math.Max(0, Fatigue - RecoveryAmount(restRoom));
            }
            int load = Kind == ShiftKind.FullDay ? 15 : Kind == ShiftKind.Early ? 7 : 10;
            long next = Fatigue + load + 4L * completed + extensionSteps - 8;
            return (int)Math.Max(0L, Math.Min(Limit, next));
        }
    }

    internal sealed class WorkSchedule
    {
        public IReadOnlyDictionary<string, EmployeeShift> Shifts { get; }
        public bool RequiresRecovery { get; }

        public WorkSchedule(IEnumerable<KeyValuePair<string, EmployeeShift>> entries)
        {
            if (entries == null) throw new ArgumentNullException(nameof(entries));
            var copy = new Dictionary<string, EmployeeShift>(StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                if (string.IsNullOrWhiteSpace(entry.Key) || entry.Value == null)
                    throw new ArgumentException("勤務表の担当が不正です。", nameof(entries));
                copy.Add(entry.Key, entry.Value);
            }
            if (copy.Count == 0) throw new ArgumentException("在籍担当が必要です。", nameof(entries));
            RequiresRecovery = copy.Values.All(s => s.Level == FatigueLevel.NeedsRest);
            if (!RequiresRecovery && copy.Values.All(s => s.Kind == ShiftKind.Off))
                throw new ArgumentException("営業には勤務者が必要です。", nameof(entries));
            Shifts = new ReadOnlyDictionary<string, EmployeeShift>(copy);
        }

        // Return morning fatigue only. The caller must choose shifts again for the same business day.
        public IReadOnlyDictionary<string, int> RecoverWithoutOpening(bool restRoom = false)
        {
            if (!RequiresRecovery) throw new InvalidOperationException("全員要休養の場合のみ休業できます。");
            return new ReadOnlyDictionary<string, int>(
                Shifts.ToDictionary(p => p.Key, p => p.Value.NextFatigue(0, 0, restRoom), StringComparer.Ordinal));
        }
    }
}
