using System;
using System.Collections.Generic;
using System.IO;

namespace PromptMatrixGame.Rules
{
    internal sealed partial class BusinessSave
    {
        private enum GoalEdit : byte { Start, Abandon, Title }

        private readonly struct GoalAction
        {
            public readonly int Day;
            public readonly GoalEdit Edit;
            public readonly byte Duration, Value;
            public readonly long Id;

            public GoalAction(int day, GoalEdit edit, byte duration, byte value, long id)
            {
                Day = day;
                Edit = edit;
                Duration = duration;
                Value = value;
                Id = id;
            }

            public void Write(BinaryWriter w)
            {
                w.Write(Day);
                w.Write((byte)Edit);
                w.Write(Duration);
                w.Write(Value);
                w.Write(Id);
            }

            public Badge? Title => Value == byte.MaxValue ? (Badge?)null : (Badge)Value;

            public void Validate(GoalSession session)
            {
                Require(Day == session.Day + 1);
                if (Edit == GoalEdit.Title)
                {
                    Require(Duration == 0 && Id == 0 && (!Title.HasValue || session.Unlocked.ContainsKey(Title.Value)));
                    return;
                }
                Require(Duration == 7 || Duration == 30);
                if (Edit == GoalEdit.Start)
                    Require(Id == session.NextId && Value <= (byte)GoalKind.Request &&
                        session.CanStart((GoalKind)Value, Duration));
                else
                    Require(Edit == GoalEdit.Abandon && Value == 0 && session.Active(Duration)?.Id == Id);
            }

            public void Apply(GoalSession session)
            {
                switch (Edit)
                {
                    case GoalEdit.Start: session.Start((GoalKind)Value, Duration); break;
                    case GoalEdit.Abandon: session.Abandon(Duration, Id); break;
                    case GoalEdit.Title: session.SelectTitle(Title); break;
                    default: throw new InvalidDataException();
                }
            }
        }

        private List<GoalAction> goalActions;
        private int goalCursor;
        public IGoalProgress Goals => book.Goals;

        partial void InitializeGoals(ref bool ready)
        {
            book.EnableGoals();
            goalActions = new List<GoalAction>();
            ready = true;
        }

        public bool CanStartGoal(GoalKind kind, int duration) =>
            UsesGoals && Phase == BusinessPhase.Preparing && !ReloadRequired && book.Goals.CanStart(kind, duration);

        public void StartGoal(long generation, GoalKind kind, int duration)
        {
            CheckGoalEdit(generation);
            Require(duration == 7 || duration == 30);
            CommitGoal(new GoalAction(book.NextDay, GoalEdit.Start, (byte)duration, (byte)kind, book.Goals.NextId));
        }

        public void AbandonGoal(long generation, int duration, long id)
        {
            CheckGoalEdit(generation);
            Require(duration == 7 || duration == 30);
            CommitGoal(new GoalAction(book.NextDay, GoalEdit.Abandon, (byte)duration, 0, id));
        }

        public void SaveTitle(long generation, Badge? title)
        {
            CheckGoalEdit(generation);
            Require(!title.HasValue || book.Goals.Unlocked.ContainsKey(title.Value));
            CommitGoal(new GoalAction(book.NextDay, GoalEdit.Title, 0, title.HasValue ? (byte)title.Value : byte.MaxValue, 0));
        }

        private void CheckGoalEdit(long generation)
        {
            Check(generation);
            Require(UsesGoals && Phase == BusinessPhase.Preparing);
        }

        // Use the existing draft transaction, preserving campaign, training and shift edits.
        private void CommitGoal(GoalAction action)
        {
            action.Validate(book.Goals);
            goalActions.Add(action);
            try
            {
                Save(BusinessPhase.Preparing, DraftSeats, draft: Draft, draftBuy: DraftPurchases,
                    defer: DraftDeferred, selection: Policy);
            }
            catch
            {
                goalActions.RemoveAt(goalActions.Count - 1);
                throw;
            }
            action.Apply(book.Goals);
        }

        partial void WriteGoalActions(BinaryWriter writer)
        {
            writer.Write(GoalTargets.Version);
            writer.Write(goalActions.Count);
            foreach (var action in goalActions) action.Write(writer);
        }

        partial void ReadGoalActions(BinaryReader reader, int lastMorning)
        {
            Require(reader.ReadInt32() == GoalTargets.Version);
            int count = reader.ReadInt32();
            const int size = sizeof(int) + 3 + sizeof(long);
            Require(count >= 0 && count <= draftWrites &&
                count <= (reader.BaseStream.Length - reader.BaseStream.Position) / size);
            int previous = 1;
            for (int i = 0; i < count; i++)
            {
                var action = new GoalAction(reader.ReadInt32(), (GoalEdit)reader.ReadByte(),
                    reader.ReadByte(), reader.ReadByte(), reader.ReadInt64());
                Require(action.Day >= previous && action.Day <= lastMorning);
                goalActions.Add(action);
                previous = action.Day;
            }
        }

        // Reconstruct outcomes from verified settlement data, not a second mutable snapshot.
        partial void ReplayGoalMorning()
        {
            while (goalCursor < goalActions.Count && goalActions[goalCursor].Day == book.NextDay)
            {
                var action = goalActions[goalCursor++];
                action.Validate(book.Goals);
                action.Apply(book.Goals);
            }
        }
    }
}
