using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Last.Battle;

namespace PrKit.Ff6
{
    // The PR's own auto-battle (every FF VI mod, the unmodded game too) aimed a party member's Fight at an ally and the battle froze (the user, 2026-12-04, Deck,
    // Magitek factory formation 283: "i was autobattling it, terra should not be trying to attack mog"; the damage
    // log: Terra's Fight at Mog, a Miss, while Mog was in the air from Jump (condition 28), so the swing never ended;
    // the same morning Terra's Fight went at Gau, both times two seconds after Gau's Rage hit).
    // How (decompiled tools/decomp/autobattle2, autobattle4): each auto turn replays the character's last act
    // (ActSelectAuto.CreateActDataAuto(BattleActData)); a replay from an earlier battle keeps that battle's targets and
    // only its target type is reset (PrevTargetChange: Fight -> SingleEnemy). The new targets come from
    // ActUtility.GetDefaultTarget(systemId, rangeId, attacker, old targets, ...), which picks from the *party* when the
    // attacker and the old first target count as the same side and the act playing at that moment
    // (BattleActExection.inStagingBattleActData) has isChangeAbilityByWeapon set. A unit of a finished battle is not
    // an enemy of this one, so a replayed Fight can come out aimed at an ally.
    // The fix, after the game has built the act: a party member's auto act whose target type is an enemy type
    // (SingleEnemy 3, AllEnemy 4, RandomEnemy 7, AllEnemyBySide 8) keeps only targets that are monsters of this fight;
    // if any target isn't, a single act gets a random monster that can be targeted (alive, not petrified or hidden:
    // SnesAutobattle.Muggable) and an all-enemies act all of them. Acts aimed at the party by type (Cure,
    // items, Defend on itself) are the game's. Confused or berserk characters don't use this path (ActSelectConfusion).
    // Harness (tests only): `autoaim p<N>` aims the next party auto act at party member N before this check runs (the
    // freeze's own shape), `autoaim guard off|on` turns the check off for a control run, `autoaim` reports.
    public static class AutoTargets
    {
        public static bool Guard = true;
        static bool applied;
        static string tag = "[kit]";
        static int forceAt = -1;
        static int fixedCount;
        static string last = "none yet";
        static readonly System.Random Rng = new System.Random();

        // every FF VI mod on the kit calls this once (Harmony h, its log tag); a second call is ignored
        public static void Apply(Harmony h, string logTag = "[kit]")
        {
            if (applied) return;
            applied = true;
            tag = logTag;
            var m = AccessTools.Method(typeof(ActSelectAuto), "CreateActDataAuto", new[] { typeof(BattleActData) });
            if (m == null) { Kit.Warn($"{tag} autobattle: ActSelectAuto.CreateActDataAuto(BattleActData) not found: auto acts unguarded"); return; }
            h.Patch(m, postfix: new HarmonyMethod(typeof(AutoTargets), nameof(CreateActDataAuto_Postfix)));
            Kit.Info($"{tag} autobattle: a party member's auto act at the enemy side keeps to this fight's monsters");
            Harness.Register("autoaim", a => Command(a), "autoaim [auto | p<N> | guard on|off]: auto = Active mode + party on auto at 9999 HP; p<N> aims the next party auto act at party member N (test the guard), or turn the guard off/on");
        }

        public static void CreateActDataAuto_Postfix(BattleActData __result)
        {
            try
            {
                if (__result == null || __result.AttackUnitData?.TryCast<BattlePlayerData>() == null) return;
                if (forceAt >= 0) Force(__result);
                if (Guard) Check(__result);
            }
            catch (Exception e) { Hooks.WarnOnce("autotargets", e); }
        }

        static bool EnemyType(BattleActData act)
        {
            int t = (int)act.CurrentTargetType;
            return t == 3 || t == 4 || t == 7 || t == 8;
        }

        static void Check(BattleActData act)
        {
            if (!EnemyType(act)) return;
            var foes = BattlePlugManager.Instance()?.GetEnemyUnits();
            if (foes == null || foes.Length == 0) return;
            var targets = act.TargetUnitDatas;
            bool stray = targets == null || targets.Length == 0;
            string what = stray ? "no target" : "";
            for (int i = 0; !stray && i < targets.Length; i++)
            {
                var u = targets[i];
                bool here = false;
                for (int j = 0; !here && u != null && j < foes.Length; j++) here = foes[j] != null && foes[j].Pointer == u.Pointer;
                if (!here)
                {
                    stray = true;
                    what = u == null ? "an empty slot" : u.TryCast<BattlePlayerData>() != null ? $"party member {Name(u)}" : "a unit of an earlier battle";
                }
            }
            if (!stray) return;
            var valid = new List<BattleUnitData>();
            for (int i = 0; i < foes.Length; i++)
                if (SnesAutobattle.Muggable(foes[i], foes)) valid.Add(foes[i]);
            if (valid.Count == 0) return;   // nothing to hit: the game's own handling
            int t = (int)act.CurrentTargetType;
            var picked = t == 4 || t == 8 ? valid : new List<BattleUnitData> { valid[Rng.Next(valid.Count)] };
            var arr = new Il2CppReferenceArray<BattleUnitData>(picked.Count);
            for (int i = 0; i < picked.Count; i++) arr[i] = picked[i];
            act.TargetUnitDatas = arr;
            fixedCount++;
            last = $"{Name(act.AttackUnitData)}'s auto act (target type {t}) was aimed at {what}: now at {picked.Count} monster(s)";
            Kit.Info($"{tag} autobattle: {last}");
        }

        static void Force(BattleActData act)
        {
            var party = BattlePlugManager.Instance()?.GetPlayerUnits();
            if (party == null || forceAt >= party.Length || party[forceAt] == null) return;
            var arr = new Il2CppReferenceArray<BattleUnitData>(1);
            arr[0] = party[forceAt];
            act.TargetUnitDatas = arr;
            Kit.Info($"{tag} autobattle test: {Name(act.AttackUnitData)}'s auto act aimed at party member {forceAt} ({Name(party[forceAt])})");
            forceAt = -1;
        }

        static string Name(BattleUnitData u)
        {
            try { return u?.TryCast<BattlePlayerData>()?.ownedCharacterData?.Name ?? "a monster"; }
            catch (Exception) { return "?"; }
        }

        // tests: Active mode, the party on auto at 9999 HP, once (a headless battle in Wait mode never moves on)
        static string Auto()
        {
            var battle = BattlePlugManager.Instance();
            if (battle == null || !battle.IsBattle()) return "error: not in battle";
            var cfg = Last.Management.UserDataManager.Instance()?.Config;
            if (cfg != null) cfg.BattleModeIndex = 0;
            Last.UI.BattleUIManager.Instance?.SetIsAuto(true);
            foreach (var pu in battle.GetPlayerUnits())
            {
                var pr = pu?.BattleUnitDataInfo?.Parameter;
                if (pr != null && pr.CurrentHP > 0) { if (pr.BaseMaxHp < 9999) pr.BaseMaxHp = 9999; pr.CurrentHP = 9999; }
            }
            return "autoaim auto: Active mode, the party on auto at 9999 HP";
        }

        static string Command(string[] a)
        {
            if (a.Length >= 1 && a[0] == "auto") return Auto();
            if (a.Length >= 2 && a[0] == "guard") { Guard = a[1] != "off"; return $"autoaim guard {(Guard ? "on" : "off")}"; }
            if (a.Length >= 1 && a[0].StartsWith("p") && int.TryParse(a[0].Substring(1), out int n)) { forceAt = n; return $"autoaim: the next party auto act goes at party member {n}"; }
            return $"autoaim: guard {(Guard ? "on" : "off")}, {fixedCount} re-aimed, last: {last}";
        }
    }
}
