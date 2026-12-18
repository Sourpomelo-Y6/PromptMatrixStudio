using System;
using System.Collections.Generic;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    // An omitted rule_version is represented as zero. Never infer the newest rule.
    public static class NormalPlayContract
    {
        public static int Resolve(int schema, int rule)
        {
            if (schema == 2 && rule == 1) return 1;
            if (schema == 3 && (rule == 0 || rule == 1)) return 1;
            if (schema == 4 && rule == 0) return 1;
            if (schema == 4 && rule == NormalPlayRulesV2.Version) return NormalPlayRulesV2.Version;
            return 0;
        }

        public static string DescribeV2(IEnumerable<(string Id, string Name)> available)
        {
            var actions = available.ToArray();
            var missing = NormalPlayRulesV2.Actions.Except(actions.Select(a => a.Id)).ToArray();
            return $"ルール版2　利用可能な行動 {actions.Length}/4　" + string.Join("、", actions.Select(a => a.Name))
                + (missing.Length == 0 ? "" : "　未収録：" + string.Join("、", missing))
                + "　現在は素材と行動の確認のみ対応しています。";
        }
    }
}
