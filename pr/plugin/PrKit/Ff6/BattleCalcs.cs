using System;
using System.Collections.Generic;
using HarmonyLib;
using Last.Systems;
using ValuePolicy = System.Func<Last.Systems.CalcControllerProvider, Last.Systems.ICalcResult, int, int, int, int, int, int?>;
using FactorPolicy = System.Func<Last.Systems.CalcControllerProvider, Last.Systems.ICalcResult, int, int, int, int, int, double?>;
using PairPolicy = System.Func<Last.Systems.CalcControllerProvider, Last.Systems.ICalcResult, int, int, int, int, int, System.ValueTuple<int, int>?>;
using CalcObserver = System.Action<Last.Systems.CalcControllerProvider, Last.Systems.ICalcResult, int, int, int, int, double, string, string>;

namespace PrKit.Ff6
{
    // The CalcControllerProvider method that produced a result. Kind groups the sites as physical, magic or recovery.
    public static class CalcSite
    {
        public const int Fight = 1, Magic = 2, FixedBaseMagic = 3, Recovery = 4, FixedBaseRecovery = 5,
                         FixedRecovery = 6, FixedRecoveryShare = 7, FixedResultRecovery = 8;
        public const int Physical = 1, MagicKind = 2, RecoveryKind = 3;

        public static int KindOf(int site) => site switch
        {
            Fight => Physical,
            Magic or FixedBaseMagic => MagicKind,
            Recovery or FixedBaseRecovery or FixedRecovery or FixedRecoveryShare or FixedResultRecovery => RecoveryKind,
            _ => 0,
        };

        public static string Name(int site) => site switch
        {
            Fight => "GetFightStatus", Magic => "GetMagicStatus", FixedBaseMagic => "GetFixedBaseValueMagicStatus",
            Recovery => "GetRecoveryStatus", FixedBaseRecovery => "GetFixedBaseValueRecoveryStatus",
            FixedRecovery => "GetFixedRecoveryStatus()", FixedRecoveryShare => "GetFixedRecoveryStatus(int)",
            FixedResultRecovery => "GetFixedResultValueRecoveryStatus", _ => "site " + site,
        };
    }

    // One calculator result as policies see it. Argument is GetMagicStatus's standardValue or the int the Fixed
    // sites take (base value or denominator), else 0. Value is the current value: the native value for base
    // policies, the base value for multipliers, and the multiplied value for overrides and clamps.
    public readonly record struct BattleCalc(CalcControllerProvider Provider, ICalcResult Result, int Site, int Argument,
        int NativeValue, HitType NativeHitType, int Value)
    {
        public int Kind => CalcSite.KindOf(Site);
    }

    // An override's value, and a new hit type or null to keep the native one.
    public readonly record struct CalcOverride(int Value, HitType? HitType = null);

    // What reached the result after every postfix. Base and Override name the winning policies, or null.
    // Factor is the product of the policies' multipliers. Value and HitType are read when observers run.
    public readonly record struct BattleCalcOutcome(CalcControllerProvider Provider, ICalcResult Result, int Site, int Argument,
        int NativeValue, HitType NativeHitType, int Value, HitType HitType, double Factor, string Base, string Override)
    {
        public int Kind => CalcSite.KindOf(Site);
    }

    // FF6 battle calculator policies in fixed phases on CalcControllerProvider's Fight, Magic and Recovery results:
    // base, multipliers, override, clamp, then observers. See hooks.md, "FF6 battle calculator policies".
    public static class BattleCalcs
    {
        const string Key = "pr.ff6.battle-calcs.v1";
        static readonly HashSet<(string Kind, Delegate Caller)> registered = new HashSet<(string, Delegate)>();

        // Replace the native value before multipliers. The first answer in descending priority wins.
        public static bool RegisterBase(Harmony h, string name, Func<BattleCalc, int?> choose, int priority = 0)
        {
            if (choose == null) throw new ArgumentNullException(nameof(choose));
            ValuePolicy shared = (c, r, site, arg, native, hit, value) => choose(new BattleCalc(c, r, site, arg, native, (HitType)hit, value));
            return Subscribe(h, "base:" + Name(name, choose), priority, shared, choose);
        }

        // A factor on the base value. Every answer joins one product, applied once and rounded.
        public static bool RegisterMultiplier(Harmony h, string name, Func<BattleCalc, double?> factor, int priority = 0)
        {
            if (factor == null) throw new ArgumentNullException(nameof(factor));
            FactorPolicy shared = (c, r, site, arg, native, hit, value) => factor(new BattleCalc(c, r, site, arg, native, (HitType)hit, value));
            return Subscribe(h, "multiply:" + Name(name, factor), priority, shared, factor);
        }

        // A value, and optionally a hit type, after multipliers. The first answer in descending priority wins.
        public static bool RegisterOverride(Harmony h, string name, Func<BattleCalc, CalcOverride?> choose, int priority = 0)
        {
            if (choose == null) throw new ArgumentNullException(nameof(choose));
            PairPolicy shared = (c, r, site, arg, native, hit, value) =>
                choose(new BattleCalc(c, r, site, arg, native, (HitType)hit, value)) is CalcOverride o
                    ? (o.Value, o.HitType.HasValue ? (int)o.HitType.Value : BattleCalcRules.Keep) : null;
            return Subscribe(h, "override:" + Name(name, choose), priority, shared, choose);
        }

        // The limits for a value a policy changed. The first answer in descending priority wins.
        public static bool RegisterClamp(Harmony h, string name, Func<BattleCalc, (int Min, int Max)?> limits, int priority = 0)
        {
            if (limits == null) throw new ArgumentNullException(nameof(limits));
            PairPolicy shared = (c, r, site, arg, native, hit, value) => limits(new BattleCalc(c, r, site, arg, native, (HitType)hit, value));
            return Subscribe(h, "clamp:" + Name(name, limits), priority, shared, limits);
        }

        // Each result after every postfix on its site, including ones outside BattleCalcs.
        public static bool Observe(Harmony h, Action<BattleCalcOutcome> observer)
        {
            if (observer == null) throw new ArgumentNullException(nameof(observer));
            CalcObserver shared = (c, r, site, arg, native, hit, factor, by, over) =>
                observer(new BattleCalcOutcome(c, r, site, arg, native, (HitType)hit, r.GetValue(false), r.GetHitType(), factor, by, over));
            return Subscribe(h, "observe", 0, shared, observer);
        }

        static string Name(string name, Delegate d) => string.IsNullOrEmpty(name) ? d.Method.Name : name;

        static bool Subscribe(Harmony h, string kind, int priority, Delegate shared, Delegate caller)
        {
            if (h == null) throw new ArgumentNullException(nameof(h));
            if (!Game.Is(PrGame.FF6)) return false;
            var domain = AppDomain.CurrentDomain;
            lock (domain)
            {
                if (registered.Contains((kind, caller))) return true;
                if (domain.GetData(Key) is not Func<Harmony, string, int, Delegate, bool> subscribe)
                {
                    subscribe = Engine.Subscribe;
                    domain.SetData(Key, subscribe);
                }
                if (!subscribe(h, kind, priority, shared)) return false;
                registered.Add((kind, caller));
                return true;
            }
        }

        // The installed copy's state. Only the copy that first published the subscription delegate uses it.
        static class Engine
        {
            internal static readonly List<(int Priority, string Name, ValuePolicy P)> Bases = new List<(int, string, ValuePolicy)>();
            internal static readonly List<(int Priority, string Name, FactorPolicy P)> Factors = new List<(int, string, FactorPolicy)>();
            internal static readonly List<(int Priority, string Name, PairPolicy P)> Overrides = new List<(int, string, PairPolicy)>();
            internal static readonly List<(int Priority, string Name, PairPolicy P)> Clamps = new List<(int, string, PairPolicy)>();
            internal static readonly List<CalcObserver> Observers = new List<CalcObserver>();
            static bool? policyHooks, observerHooks;

            internal static bool Subscribe(Harmony h, string kind, int priority, Delegate d)
            {
                if (!Install(ref policyHooks, h, "FF6 battle calcs", Priority.First, false)) return false;
                int colon = kind.IndexOf(':');
                string phase = colon < 0 ? kind : kind.Substring(0, colon), name = colon < 0 ? kind : kind.Substring(colon + 1);
                switch (phase)
                {
                    case "base" when d is ValuePolicy p: Insert(Bases, priority, name, p); return true;
                    case "multiply" when d is FactorPolicy p: Insert(Factors, priority, name, p); return true;
                    case "override" when d is PairPolicy p: Insert(Overrides, priority, name, p); return true;
                    case "clamp" when d is PairPolicy p: Insert(Clamps, priority, name, p); return true;
                    case "observe" when d is CalcObserver o:
                        if (!Install(ref observerHooks, h, "FF6 battle calc observers", Priority.Last, true)) return false;
                        Observers.Add(o);
                        return true;
                }
                return false;
            }

            static void Insert<T>(List<(int Priority, string Name, T P)> list, int priority, string name, T p)
            {
                int index = list.FindIndex(x => x.Priority < priority);
                list.Insert(index < 0 ? list.Count : index, (priority, name, p));
            }

            static bool Install(ref bool? done, Harmony h, string name, int priority, bool observers)
            {
                if (done.HasValue) return done.Value;
                var g = new HookGroup(h, typeof(Hooks_), name);
                var none = Type.EmptyTypes;
                var one = new[] { typeof(int) };
                string P(string site) => observers ? "Seen" + site : site;
                var calc = typeof(CalcControllerProvider);
                g.Add(calc, "GetFightStatus", postfix: P("Fight"), priority: priority)
                 .Add(calc, "GetMagicStatus", postfix: P("Magic"), priority: priority)
                 .Add(calc, "GetFixedBaseValueMagicStatus", postfix: P("FixedBaseMagic"), args: one, priority: priority)
                 .Add(calc, "GetRecoveryStatus", postfix: P("Recovery"), priority: priority)
                 .Add(calc, "GetFixedBaseValueRecoveryStatus", postfix: P("FixedBaseRecovery"), args: one, priority: priority)
                 .Add(calc, "GetFixedRecoveryStatus", postfix: P("FixedRecovery"), args: none, priority: priority)
                 .Add(calc, "GetFixedRecoveryStatus", postfix: P("FixedRecoveryShare"), args: one, priority: priority)
                 .Add(calc, "GetFixedResultValueRecoveryStatus", postfix: P("FixedResultRecovery"), args: one, priority: priority);
                done = g.Apply().Success;
                return done.Value;
            }

            sealed class Record
            {
                public int Site, Argument, Native, Hit;
                public double Factor = 1.0;
                public string Base, Override;
            }

            static readonly Dictionary<IntPtr, Record> pending = new Dictionary<IntPtr, Record>();

            internal static void Decide(CalcControllerProvider c, ICalcResult r, int site, int arg)
            {
                if (c == null || r == null) return;
                if (Bases.Count + Factors.Count + Overrides.Count + Clamps.Count + Observers.Count == 0) return;
                try
                {
                    if (!Hooks.IsA<CalcControllerProvider>(c)) return;
                    int native = r.GetValue(false), hit = (int)r.GetHitType();
                    var bases = new List<(string, Func<int, int?>)>(Bases.Count);
                    foreach (var (_, name, p) in Bases.ToArray()) bases.Add((name, v => p(c, r, site, arg, native, hit, v)));
                    var factors = new List<(string, Func<int, double?>)>(Factors.Count);
                    foreach (var (_, name, p) in Factors.ToArray()) factors.Add((name, v => p(c, r, site, arg, native, hit, v)));
                    var overrides = new List<(string, Func<int, (int, int)?>)>(Overrides.Count);
                    foreach (var (_, name, p) in Overrides.ToArray()) overrides.Add((name, v => p(c, r, site, arg, native, hit, v)));
                    var clamps = new List<(string, Func<int, (int, int)?>)>(Clamps.Count);
                    foreach (var (_, name, p) in Clamps.ToArray()) clamps.Add((name, v => p(c, r, site, arg, native, hit, v)));
                    var o = BattleCalcRules.Compose(native, hit, bases, factors, overrides, clamps,
                        (name, e) => Hooks.WarnOnce("BattleCalcs." + name, e));
                    if (o.Changed)
                    {
                        if (o.HitType != hit) r.SetStatus(o.Value, (HitType)o.HitType, r.GetHitCount(), r.GetConditions(), false);
                        else r.SetValue(o.Value);
                    }
                    if (Observers.Count == 0) return;
                    if (pending.Count > 64) pending.Clear();   // results whose observer postfix never ran
                    pending[r.Pointer] = new Record { Site = site, Argument = arg, Native = native, Hit = hit,
                                                     Factor = o.Factor, Base = o.Base, Override = o.Override };
                }
                catch (Exception e) { Hooks.WarnOnce("BattleCalcs.Decide", e); }
            }

            internal static void Report(CalcControllerProvider c, ICalcResult r, int site)
            {
                if (c == null || r == null || Observers.Count == 0) return;
                try
                {
                    if (!pending.Remove(r.Pointer, out var rec) || rec.Site != site)
                        rec = new Record { Site = site, Native = r.GetValue(false), Hit = (int)r.GetHitType() };
                    foreach (var observer in Observers.ToArray())
                    {
                        try { observer(c, r, rec.Site, rec.Argument, rec.Native, rec.Hit, rec.Factor, rec.Base, rec.Override); }
                        catch (Exception e) { Hooks.WarnOnce("BattleCalcs.Observe." + observer.Method.Name, e); }
                    }
                }
                catch (Exception e) { Hooks.WarnOnce("BattleCalcs.Report", e); }
            }
        }

        public static class Hooks_
        {
            public static void Fight(CalcControllerProvider __instance, ICalcResult __result) => Engine.Decide(__instance, __result, CalcSite.Fight, 0);
            public static void Magic(CalcControllerProvider __instance, int standardValue, ICalcResult __result) => Engine.Decide(__instance, __result, CalcSite.Magic, standardValue);
            public static void FixedBaseMagic(CalcControllerProvider __instance, int __0, ICalcResult __result) => Engine.Decide(__instance, __result, CalcSite.FixedBaseMagic, __0);
            public static void Recovery(CalcControllerProvider __instance, ICalcResult __result) => Engine.Decide(__instance, __result, CalcSite.Recovery, 0);
            public static void FixedBaseRecovery(CalcControllerProvider __instance, int __0, ICalcResult __result) => Engine.Decide(__instance, __result, CalcSite.FixedBaseRecovery, __0);
            public static void FixedRecovery(CalcControllerProvider __instance, ICalcResult __result) => Engine.Decide(__instance, __result, CalcSite.FixedRecovery, 0);
            public static void FixedRecoveryShare(CalcControllerProvider __instance, int __0, ICalcResult __result) => Engine.Decide(__instance, __result, CalcSite.FixedRecoveryShare, __0);
            public static void FixedResultRecovery(CalcControllerProvider __instance, int __0, ICalcResult __result) => Engine.Decide(__instance, __result, CalcSite.FixedResultRecovery, __0);

            public static void SeenFight(CalcControllerProvider __instance, ICalcResult __result) => Engine.Report(__instance, __result, CalcSite.Fight);
            public static void SeenMagic(CalcControllerProvider __instance, ICalcResult __result) => Engine.Report(__instance, __result, CalcSite.Magic);
            public static void SeenFixedBaseMagic(CalcControllerProvider __instance, ICalcResult __result) => Engine.Report(__instance, __result, CalcSite.FixedBaseMagic);
            public static void SeenRecovery(CalcControllerProvider __instance, ICalcResult __result) => Engine.Report(__instance, __result, CalcSite.Recovery);
            public static void SeenFixedBaseRecovery(CalcControllerProvider __instance, ICalcResult __result) => Engine.Report(__instance, __result, CalcSite.FixedBaseRecovery);
            public static void SeenFixedRecovery(CalcControllerProvider __instance, ICalcResult __result) => Engine.Report(__instance, __result, CalcSite.FixedRecovery);
            public static void SeenFixedRecoveryShare(CalcControllerProvider __instance, ICalcResult __result) => Engine.Report(__instance, __result, CalcSite.FixedRecoveryShare);
            public static void SeenFixedResultRecovery(CalcControllerProvider __instance, ICalcResult __result) => Engine.Report(__instance, __result, CalcSite.FixedResultRecovery);
        }
    }
}
