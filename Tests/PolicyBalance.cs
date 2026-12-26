using System;
using System.Linq;
using PromptMatrixGame.Rules;

public static partial class PolicyTrials
{
    // The runner processes Standard before Price for each seed, asset set and roster.
    static readonly (ArrivalPlan plan,OpeningConditions morning,StaffingAdvice roster)[] baseline =
        new (ArrivalPlan,OpeningConditions,StaffingAdvice)[366];

    static partial void CrossCheck(int size,string policy,int day,ArrivalPlan plan,OpeningConditions morning,
        StaffingAdvice roster,Func<string,bool,ArrivalPlan,OpeningConditions,StaffingAdvice,ManualFloor> play)
    {
        if(size!=2) return;
        if(policy=="Standard") baseline[day]=(plan,morning,roster);
        if(policy!="Price") return;
        var b=baseline[day];
        // Hold Price actions constant. Bits select Price roster, arrivals and opening records.
        for(int mask=1;mask<7;mask++)
            play("Mix"+mask,false,(mask&2)!=0?plan:b.plan,(mask&4)!=0?morning:b.morning,
                (mask&1)!=0?roster:b.roster);
    }

    internal static bool Accelerate(ManualFloor floor, NormalPlaySessionV3 play)
    {
        if(play.State.RecoveryOnly || play.CheckAction(NormalPlayRulesV2.Intense)!=ActionBlockV2.None)
            return false;
        bool queue=floor.Queue.Any();
        bool late=play.Remaining>floor.ClosingTime-floor.Time;
        return Current switch
        {
            "Queue"=>queue,
            "Late"=>late,
            "Both"=>queue && late,
            "Finish"=>queue && play.State.Turns>=7,
            _=>false
        };
    }

    public static void Compare(string root)
    {
        Policies=new[]{"Standard","Price","Queue","Late","Both","Finish","AdaptMatch"};
        Run(root);
    }
}
