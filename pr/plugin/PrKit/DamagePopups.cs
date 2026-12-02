using System;
using System.Collections.Generic;
using HarmonyLib;
using Last.Battle;
using Last.Battle.Function;
using Last.Systems;

namespace PrKit
{
    public enum DamagePopupKind { HpOrUnknown, MpDamage, MpRecovery }

    public readonly struct DamagePopup
    {
        public BattleUnitData Target { get; }
        public ViewDamageEntity View { get; }
        public int Value { get; }
        public bool IsRecovery { get; }
        public bool IsMiss { get; }
        public DamagePopupKind Kind { get; }
        public HitType? SourceHit { get; }
        public BattleBasicFunction SourceFunction { get; }

        internal DamagePopup(BattleUnitData target, ViewDamageEntity view, int value, bool recovery, bool miss,
            DamagePopupKind kind, HitType? sourceHit, BattleBasicFunction sourceFunction)
        {
            Target = target;
            View = view;
            Value = value;
            IsRecovery = recovery;
            IsMiss = miss;
            Kind = kind;
            SourceHit = sourceHit;
            SourceFunction = sourceFunction;
        }
    }

    // The view's factory omits hit type. Carry it only across the matching native call.
    public static class DamagePopups
    {
        public readonly struct Source
        {
            internal readonly IntPtr Target;
            internal readonly HitType? Hit;
            internal readonly BattleBasicFunction Function;
            internal readonly DamagePopupKind Kind;

            internal Source(BattleUnitData target, HitType hit, BattleBasicFunction function, bool recovery)
            {
                Target = target?.Pointer ?? IntPtr.Zero;
                Hit = hit;
                Function = function;
                Kind = Classify(hit, function, recovery);
            }
        }

        [ThreadStatic] static Source source;
        static readonly List<Action<DamagePopup>> observers = new List<Action<DamagePopup>>();
        static HookReport? report;

        public static HookReport Observe(Harmony h, Action<DamagePopup> observer)
        {
            if (observer == null) throw new ArgumentNullException(nameof(observer));
            report ??= new HookGroup(h, typeof(DamagePopups), "damage popup context")
                .Add(typeof(BattleBasicFunction), "CreateDamageView", prefix: nameof(Begin),
                    args: new[] { typeof(BattleUnitData), typeof(int), typeof(HitType), typeof(bool) },
                    finalizer: nameof(End), optional: true)
                .Add(typeof(BattleUtility), "CreateDamageView", postfix: nameof(Created),
                    args: new[] { typeof(BattleUnitData), typeof(int), typeof(bool), typeof(bool) })
                .Apply();
            if (report.Value.Success && !observers.Contains(observer)) observers.Add(observer);
            return report.Value;
        }

        static DamagePopupKind Classify(HitType hit, BattleBasicFunction function, bool recovery)
        {
            switch ((int)hit)
            {
                case 5: return DamagePopupKind.MpDamage;
                case 6: return DamagePopupKind.MpRecovery;
                case 9: return recovery ? DamagePopupKind.MpRecovery : DamagePopupKind.MpDamage;
                case 4:
                    if (function?.TryCast<BattleFunction1>() != null && function.Value2 == 3)
                        return DamagePopupKind.MpRecovery;
                    break;
            }
            return DamagePopupKind.HpOrUnknown;
        }

        public static void Begin(BattleBasicFunction __instance, BattleUnitData __0, HitType __2, bool __3,
            out Source __state)
        {
            __state = source;
            source = default;
            try { source = new Source(__0, __2, __instance, __3); }
            catch (Exception e) { Hooks.WarnOnce("DamagePopups.Source", e); }
        }

        public static void End(Source __state) => source = __state;

        public static void Created(BattleUnitData __0, int __1, bool __2, bool __3, ViewDamageEntity __result)
        {
            if (__0 == null || __result == null) return;
            var match = __0.Pointer == source.Target ? source : default;
            var popup = new DamagePopup(__0, __result, __1, __2, __3, match.Kind, match.Hit, match.Function);
            foreach (var observer in observers)
            {
                try { observer(popup); }
                catch (Exception e) { Hooks.WarnOnce("DamagePopups." + observer.Method.Name, e); }
            }
        }

        internal static ViewDamageEntity MakeProbePopup(BattleUnitData target, int value, bool recovery)
        {
            var previous = source;
            try
            {
                source = new Source(target, (HitType)(recovery ? 6 : 5), null, recovery);
                return BattleUtility.CreateDamageView(target, value, recovery, false);
            }
            finally { source = previous; }
        }
    }
}
