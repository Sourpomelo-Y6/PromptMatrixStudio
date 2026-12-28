using System;
using System.Collections.Generic;
using System.Linq;

namespace PromptMatrixGame.Rules
{
    public static class PersonalityContract
    {
        public const int Schema = 5, Version = 1;
        public static string Error(bool employee, string personality, string style, string skill)
        {
            if (!employee)
                return string.IsNullOrEmpty(personality) && string.IsNullOrEmpty(style) && string.IsNullOrEmpty(skill)
                    ? null : "スタッフ以外に個性が指定されています。";
            switch (personality)
            {
                case "standard": case "bright": case "quiet": case "diligent":
                case "friendly": case "cool": case "whimsical": break;
                default: return "性格 personality_id が未指定または不正です。";
            }
            if (style != "standard" && style != "early" && style != "late")
                return "反応傾向 reaction_style_id が未指定または不正です。";
            switch (skill)
            {
                case "none": case "start": case "focus": case "welcome": case "comfort": case "backup": return null;
                default: return "固有能力 skill_id が未指定または不正です。";
            }
        }
    }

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
