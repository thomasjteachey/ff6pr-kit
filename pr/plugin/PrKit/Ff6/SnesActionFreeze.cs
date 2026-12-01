using System;
using System.Collections.Generic;
using HarmonyLib;
using Last.Battle;
using UnityEngine;

namespace PrKit.Ff6
{
    // Time stops while an action plays out: no ATB gauge fills, no chosen act's wait counts down, no status timer
    // runs, running away doesn't charge (UpdateEscape). the mod's nATB (c2.asm C2/1124 ORA $3A8F: the battle loop skips while an animation script
    // runs; readme "time pauses during animations"); off unless a mod turns it on (never for Worlds Collide,
    // whose SNES rules keep time running through actions, as vanilla FF6 does).
    // The PR's FF6 update (BattleProgressATBFF6.Update) runs through actions (the engine's shared
    // BattleProgressATB.Update, which FF6 overrides, would stop for them), so the hooks are on what it calls,
    // as Battle Options' Pause (BattleOptionsPlugin/PauseAtb.cs, released, the same hooks) found them:
    //  * the gauge: BattleProgressATBFF6.ATBCalc answers 0 (a postfix that runs last, after every mod's rate);
    //  * the chant: BattleProgressATB.UpdateChantTime skipped;
    //  * the status timers: BattleConditionController.Update skipped (Regen/Sap/Poison ticks, Stop, Sleep,
    //    Reflect, Freeze running out, Doom); the frame goes to AppDomain data "pr.battle.timeHeldFrame" for a
    //    mod's own status clock (SnesStatusTicks skips it).
    // "An action plays out": BattleActExection.GetStatingAct() (its state machine not in None; nowState is never
    // written by the game, so it can't tell: Battle Options 0.2.1's finding). WhileTurnUp: also while any character
    // waits for a command (Battle Options' Pause; the mod's menus stop time through the game's own Wait instead,
    // BattleSettingsLock). Held no longer than TimeHold.GiveUp seconds in a row.
    // Not held (unknown, logged in tests): BattlePlugManager's elapsed battle time and the dying-special timer,
    // which the FF6 update also advances.
    public static class SnesActionFreeze
    {
        public static Func<bool> On = () => false;              // the mod's rule is on
        public static Func<bool> WhileTurnUp = () => false;     // also while a character waits for a command
        public static readonly TimeHold Hold = new TimeHold();
        public static string Tag = "[kit]";
        public const string HeldKey = BattleTimeHooks.HeldFrameKey;
        public static int GaugesHeld, ChantsHeld, ConditionsHeld;
        static bool patched;

        public static void Patch(Harmony h)
        {
            if (patched) return;
            patched = true;
            var hooks = BattleTimeHooks.Apply(h, Held, Count, holdEscape: true);
            Kit.Info($"{Tag} action freeze: gauge {(hooks.Gauges > 0 ? "hooked" : "NOT hooked")}, chants {(hooks.Chants ? "hooked" : "NOT hooked")}, " +
                     $"status timers {(hooks.Conditions ? "hooked" : "NOT hooked")}, running away {(hooks.Escape ? "hooked" : "NOT hooked")}");
        }

        public static int EscapesHeld;

        static void Count(BattleTimePart part)
        {
            switch (part)
            {
                case BattleTimePart.Gauge: GaugesHeld++; break;
                case BattleTimePart.Chant: ChantsHeld++; break;
                case BattleTimePart.Conditions: ConditionsHeld++; break;
                case BattleTimePart.Escape: EscapesHeld++; break;
            }
        }

        static int frame = -1;
        static bool held, acting, up;
        static int logged;

        // whether time stops this frame (once a frame)
        public static bool Held()
        {
            int f = Time.frameCount;
            if (f == frame) return held;
            frame = f;
            held = acting = up = false;
            if (!On()) return false;
            var ex = BattlePlugManager.Instance()?.BattleActExection;
            acting = ex != null && ex.GetStatingAct();
            int before = Hold.Holds;
            bool hold = Hold.Update(acting, Time.unscaledTime);
            if (Hold.Holds != before && logged < 3)
            {
                logged++;
                Kit.Info($"{Tag} action freeze: time held {Hold.LastHeld:0.00} s for an action");
            }
            if (Hold.GaveUp)
                Hooks.NoteOnce("freeze-gave-up", () => $"{Tag} action freeze: an action held time over {Hold.GiveUp:0} s: time runs on until it ends");
            up = WhileTurnUp() && SnesQuickfill.Waiting() > 0;
            held = hold || up;
            return held;
        }

        public static bool Acting { get { Held(); return acting; } }

    }
}
