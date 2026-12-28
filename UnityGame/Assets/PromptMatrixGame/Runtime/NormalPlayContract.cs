using System;
using System.Collections.Generic;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    // An omitted rule_version is represented as zero. Never infer the newest rule.
    public static class NormalPlayContract
    {
        // Hosts opt in only when they have a v3 session and transition renderer.
        public static int ResolveWithSwitching(int schema, int rule) =>
            (schema == 4 || schema == 5) && rule == 3 ? 3 : Resolve(schema, rule);

        // Callers load declared images first. Null means an optional asset was not registered.
        public static (T Image, string Text)[] SwitchFrames<T>(string from, string to,
            T exit, string narration, T start, string dialogue) where T : class
        {
            var entry = (start, start == null ? to + "を始める。" : dialogue);
            if (exit == null) return new[] { entry };
            var leave = (exit, string.IsNullOrWhiteSpace(narration) ? from + "をいったんやめた。" : narration.Trim());
            return new[] { leave, entry };
        }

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
                + "　体力8・最大5手・特殊発動あり";
        }
    }
}
