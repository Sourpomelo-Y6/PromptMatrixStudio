using System;
using System.Linq;
using PromptMatrixGame.Rules;
using static PromptMatrixGame.Rules.NormalPlayRulesV2;

public static class ServicePolicyChecks
{
    static int checks;
    static readonly string[] Types = { "A", "B" };

    static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException(label);
        checks++;
    }

    static ManualFloor Create(ServicePolicy policy, uint seed = 42, int[] times = null,
        Func<string, bool> available = null, int patience = 6, int seats = 1)
    {
        return new ManualFloor(new[] { "a", "b" }, new[] { "guest" },
            (e,g,i,n) => new NormalPlaySessionV3(Types, i, true, n,
                (t,a,r) => available == null || available(a),
                (t,a,r,k) => new NormalPlayAsset(t+a+r+k, "mock.png", "台詞", "描写")),
            seed, seats, patience: patience, schedule: times ?? new[] { 0, 0 },
            interactions: Types, policy: policy);
    }

    static void Step(ManualFloor f) => Check(f.Advance(f.Revision), f.Error ?? "advance");

    static void Start(ManualFloor f, ServiceMode mode)
    {
        if (mode != ServiceMode.Manual) Check(f.ChangeMode(f.Revision, mode), "mode");
        Step(f);
        if (mode != ServiceMode.Automatic)
            Check(f.Seat(f.Revision, f.Queue.First().Id, 1, "a", "A"), "seat");
    }

    static void Modes(ServicePolicy policy)
    {
        string expected = policy == ServicePolicy.Standard ? Direct :
            policy == ServicePolicy.Turnover ? Intense : Match;
        foreach (var mode in new[] { ServiceMode.SemiAutomatic, ServiceMode.Automatic })
        {
            var f = Create(policy);
            Start(f, mode);
            Step(f);
            var v = f.Visits[0];
            Check(v.State.LastAction == expected && f.Policy == policy, "automatic choice " + mode);
            Check(f.Intervene(f.Revision, v.Id), "take over");
            Check(f.Reserve(f.Revision, v.Id, Feint), "manual choice");
            Step(f);
            Check(v.State.LastAction == Feint && v.Phase == PlayPhaseV3.Unread, "intervention");
            Check(f.Read(f.Revision, v.Id) && f.Intervene(f.Revision, v.Id, false), "resume");
            Check(f.ChangeMode(f.Revision, ServiceMode.Manual), "manual");
            Check(!f.Advance(f.Revision), "manual needs input");
            Check(f.ChangeMode(f.Revision, mode), "back to automatic");
            string next = v.State.RecoveryOnly ? Match : expected;
            Step(f);
            Check(f.Policy == policy && (v.State.LastAction == next ||
                policy == ServicePolicy.Standard && v.History.Last().Kind == EntryKindV3.Switch), "restore choice");
        }
        var manual = Create(policy);
        Start(manual, ServiceMode.Manual);
        Check(manual.Reserve(manual.Revision, manual.Visits[0].Id, Feint), "reserve");
        Step(manual);
        Check(manual.Visits[0].State.LastAction == Feint, "manual override");
    }

    static void Timing()
    {
        var f = Create(ServicePolicy.Turnover, times: new[] { 0, 1 }, patience: 2);
        Start(f, ServiceMode.Automatic);
        Step(f);
        var v = f.Visits[0];
        Check(v.State.LastAction == Match && f.Queue.Count() == 1, "no lookahead");
        Step(f);
        Check(v.State.LastAction == Intense && f.Visits[1].Status == VisitStatus.Timeout, "last waiting step");
        Step(f);
        Check(v.State.LastAction == Match, "queue cleared");

        f = Create(ServicePolicy.Turnover, seats: 2);
        Start(f, ServiceMode.Automatic);
        Check(f.Run(f.Revision) && f.Pump(), "pump");
        Check(f.Occupied.Count() == 2 && f.Occupied.All(x => x.State.LastAction == Match), "seat before decision");
    }

    static void Reactions()
    {
        foreach (var policy in new[] { ServicePolicy.Standard, ServicePolicy.Turnover, ServicePolicy.UnitPrice })
        {
            bool confused = false, recovery = false;
            for (uint seed = 1; seed <= 500 && !(confused && recovery); seed++)
            {
                var f = Create(policy, seed * 7919);
                Start(f, ServiceMode.SemiAutomatic);
                var v = f.Visits[0];
                Check(f.Intervene(f.Revision, v.Id) && f.Reserve(f.Revision, v.Id, Direct), "reaction setup");
                Step(f);
                Check(f.Read(f.Revision, v.Id), "read");
                if (v.Phase != PlayPhaseV3.Ready) continue;
                bool recover = v.State.RecoveryOnly;
                if (!recover && v.State.LastReaction != "confused") continue;
                Check(f.Intervene(f.Revision, v.Id, false), "resume reaction");
                Step(f);
                if (recover)
                {
                    Check(v.History.Last().Action?.ActionId == Match, "recovery before speed");
                    recovery = true;
                }
                else
                {
                    if (policy == ServicePolicy.Standard)
                        Check(v.History.Last().Kind == EntryKindV3.Switch, "standard switch");
                    else
                        Check(v.History.Last().Action?.ActionId ==
                            (policy == ServicePolicy.Turnover ? Intense : Match), "no switch");
                    confused = true;
                }
            }
            Check(confused && recovery, "reaction coverage " + policy);
        }
    }

    static void Assets()
    {
        foreach (var action in new[] { Match, Direct, Feint })
        {
            var f = Create(ServicePolicy.Turnover, available: a => a == action || a == Direct && action == Match);
            Start(f, ServiceMode.Automatic);
            Step(f);
            Check(f.Visits[0].State.LastAction == action, "fallback " + action);
        }
        bool enabled = true;
        var missing = Create(ServicePolicy.UnitPrice, available: a => enabled);
        Start(missing, ServiceMode.SemiAutomatic);
        enabled = false;
        long rev = missing.Revision;
        Check(!missing.Advance(rev) && missing.Error != null && missing.Revision == rev &&
            missing.Visits[0].History.Count == 0, "rollback unavailable actions");
        enabled = true;
        Step(missing);
        Check(missing.Visits[0].State.LastAction == Match, "retry");
    }

    static void MixedSeats()
    {
        var f = Create(ServicePolicy.Turnover, times: new[] { 0, 0, 1 }, seats: 2);
        Start(f, ServiceMode.Automatic);
        Step(f);
        var first = f.Visits[0];
        var second = f.Visits[1];
        Check(f.Intervene(f.Revision, first.Id) && f.Reserve(f.Revision, first.Id, Direct), "one seat");
        Step(f);
        Check(first.State.LastAction == Direct && first.Phase == PlayPhaseV3.Unread &&
            second.State.LastAction == Intense && second.Phase != PlayPhaseV3.Unread, "independent seats");
    }

    sealed class LegacyJournal : IFloorStorage
    {
        public string Fingerprint => new string('a', 64);
        public string Notice => null;
        public bool Uncertain => false;
        public byte[] Load() => throw new Exception("unexpected legacy read");
        public void Write(byte[] payload) => throw new Exception("unexpected legacy write");
    }

    static void Legacy()
    {
        foreach (var policy in new[] { ServicePolicy.UnitPrice, ServicePolicy.Turnover })
        {
            var f = Create(policy);
            try { f.Attach(new LegacyJournal()); throw new Exception("legacy accepted policy"); }
            catch (InvalidOperationException) { Check(f.Revision == 0, "legacy rejected before read"); }
        }
    }

    public static string Run()
    {
        checks = 0;
        try { Create((ServicePolicy)255); throw new Exception("invalid policy"); }
        catch (ArgumentOutOfRangeException e) { Check(e.ParamName == "policy", "policy validation"); }
        foreach (ServicePolicy p in Enum.GetValues(typeof(ServicePolicy))) Modes(p);
        Legacy();
        MixedSeats();
        Timing();
        Reactions();
        Assets();
        return $"PASS {checks} policy checks";
    }
}
