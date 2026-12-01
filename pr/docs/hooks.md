# Game hooks for mod plugins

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
