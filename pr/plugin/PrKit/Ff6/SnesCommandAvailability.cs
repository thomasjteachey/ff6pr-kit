using System;
using System.Collections.Generic;
using HarmonyLib;
using Last.Data.Master;
using Last.Data.User;
using Serial.FF6.Management;

namespace PrKit.Ff6
{
    public readonly record struct CommandUse(
        OwnedCharacterData Character, Command Command, bool NativeAvailable);

    public static class SnesCommandAvailability
    {
        static readonly List<(int Priority, Func<CommandUse, bool?> Decide)> policies =
            new List<(int, Func<CommandUse, bool?>)>();
        static HookReport? report;

        // The highest priority policy to return a decision owns the result. At equal priority,
        // an explicit denial wins. Each policy sees the same result from the engine.
        public static bool Register(Harmony h, Func<CommandUse, bool?> decide, int priority = 0)
        {
            if (decide == null) throw new ArgumentNullException(nameof(decide));
            report ??= new HookGroup(h, typeof(SnesCommandAvailability), "FF6 command usability")
                .Add(typeof(CommandAvailableData), "IsAvailable", postfix: nameof(AfterCheck),
                    args: new[] { typeof(OwnedCharacterData), typeof(Command),
                        typeof(Il2CppSystem.Collections.Generic.IEnumerable<OwnedCharacterData>),
                        typeof(Il2CppSystem.Collections.Generic.IEnumerable<OwnedItemData>) })
                .Apply();
            if (!report.Value.Success) return false;
            if (!policies.Exists(p => p.Decide == decide))
            {
                int index = policies.FindIndex(p => p.Priority < priority);
                policies.Insert(index < 0 ? policies.Count : index, (priority, decide));
            }
            return true;
        }

        public static void AfterCheck(CommandAvailableData __instance, OwnedCharacterData __0, Command __1, ref bool __result)
        {
            if (__1 == null || !Hooks.IsA<CommandAvailableData>(__instance)) return;
            var check = new CommandUse(__0, __1, __result);
            int winner = 0;
            bool? decision = null;
            foreach (var policy in policies)
            {
                if (decision.HasValue && policy.Priority < winner) break;
                try
                {
                    var answer = policy.Decide(check);
                    if (!answer.HasValue) continue;
                    if (decision == null || answer == false) decision = answer;
                    winner = policy.Priority;
                }
                catch (Exception e) { Hooks.WarnOnce("CommandAvailability." + policy.Decide.Method.Name, e); }
            }
            if (decision.HasValue) __result = decision.Value;
        }
    }
}
