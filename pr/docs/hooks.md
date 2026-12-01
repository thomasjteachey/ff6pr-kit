# Game hooks for mod plugins

See the [hook TODO](hooks-todo.md) for the ranked backlog.

`PrKit.Hooks.Patch` installs a Harmony prefix, postfix, transpiler, or finalizer on a game method. It checks for native methods whose machine code is too short or shared with other methods, logs failures, and returns whether the patch was installed. An overload can select a method by parameter types and set Harmony priority.

`PrKit.HookGroup` registers related patches under one name and reports how many succeeded. A mod supplies its own callback class; the kit does not decide what those callbacks do. Required hooks make `HookReport.Success` false if missing. Mark a hook `optional: true` when a game or version may lack it. A game type can be named as a string for plugins that target multiple Pixel Remasters.

```csharp
var hooks = new PrKit.HookGroup(harmony, typeof(MyCallbacks), "my feature");
hooks.Add(typeof(GameType), "Method", postfix: nameof(MyCallbacks.Method_Postfix));
hooks.Add("Other.Game.OptionalType", "Method", prefix: nameof(MyCallbacks.Optional_Prefix),
          optional: true, priority: HarmonyLib.Priority.Low);
var report = hooks.Apply();
if (!report.Success) { /* disable or degrade this feature */ }
```

`Apply` installs each registered patch at most once per group instance. Patch failures leave the game's own method in place. Callback code must still check the instance type where native method folding is possible, catch its own exceptions, and leave a safe game result. `Hooks.IsA<T>`, `Hooks.WarnOnce`, and `Hooks.NoteOnce` support that pattern.

For FF6, `PrKit.Ff6.SnesEsperEquip` owns the common `SetMagicStone` patch, finds the owned character, and evaluates mod supplied policies. A policy supplies `On`, `CanEquip`, and optionally `Rejected`. This handles equip restrictions, including seed dependent ones, without placing a mod's rules or data in the kit.

### FF6 battle and recruitment policies

- `SnesEsperBonus` maps seed bonus codes to the game's Esper bonus lookups. Supply the seed and original tables as delegates. Call `Patch(harmony, extendedLevels: false)` to use only the standard bonus lookups.
- `SnesRages` can disable Leap and teach Rages or observed Lores after a victory. Set the policy delegates and either feed it battle events or let it observe the game's victory hook. `StartSkills.TeachPending()` delivers queued abilities when someone gains the matching command.
- `SnesSteal` supplies the calculator's original outcome and the target's loot slots. Return a `StealOutcome` to override the hit and slot, or return null to keep the original. The optional observer sees both engine and overridden successes.
- `SnesRecruitLevels` supplies the recruit, first-join flag, party average, and the engine's expected target. Return null for the engine's correction, zero to keep the current level, or a higher target to use the engine's EXP and growth calculation. `Raise` is also available for applying a level floor to a saved character.
- `SnesCharacterJoin` calls a mod's callback after `JoinCharacter` finishes and the owned character exists. Use it for post-join ability, name, or save-flag reconciliation; without a callback, the game is unchanged.
- `SnesBattleRewards` can adjust the collected EXP and wallet gil, alter EXP before distribution, and inspect the actual result after distribution. A policy that enables `SeparateMagicPoints` can provide different values for Morph, Esper learning, and the result screen. The game object's original value is restored when the calculation exits.
- `SnesCommandWeapons.Apply` follows a seed and restores the original Runic and Bushido lists when it is cleared. A fixed table can call `Replace` with its expected contents to leave unfamiliar lists alone.
- `SnesVeldtReturn` observes the script local after the game chooses the Veldt return mode. A pre-join callback can return an interpreter result to handle the rejoin or null to let the game run it.

### Event and battle time hooks

- `EventSystemCalls.RegisterNamespace` dispatches custom script calls such as `MYMOD:command`, passing the command suffix to the handler. Return the interpreter's result, including its wait code. `RegisterExact` also supports native instructions. Return null to observe the call and let the game run it.
- `ChestBattles` owns the unopened-chest check and delayed battle start. A mod can customize other unopened chests with `OtherChest`, report its own pending events with `ExtraBusy`, and consult `Starting` to exclude direct chest battles from event remaps.
- `EventFlashes` takes an optional opacity instead of the script value for one flash. The original operand is restored after the instruction runs.
- `BattleTimeHooks` uses the caller's predicate to hold gauge gain, chants, status timers, and optionally escape charge. Conditions publish the held frame for other plugins that keep their own clock. Pass `sharedProgress: true` for the other ATB games.
