# FF6 hook TODO

Ranked by likely reuse, duplicate code removed, and the effort to check game behavior. A hook should preserve the game's result when its policy has no answer. Mod repositories own rules, seed flags, formulas, progression, and data.

## Architecture to evaluate

- An FFPR kit can build on the existing `PrGame` build property and runtime game detection. Shared code owns interop and hook validation. A game profile supplies the method, signature, or timing difference when the Pixel Remasters diverge.
- Keep FF6 mechanics such as Veldt returns, Esper rules, and Rage learning in the FF6 layer. Keep Battle Options' settings and display behavior in Battle Options. Its FF4, FF5, and FF6 builds should declare which features they support per game.
- Verify support by feature and game. Shared source can build against a game's interop before an in-game check confirms the feature. Leave a capability off when a profile is missing or the patch cannot be installed.
- Multiple source-built plugins can be loaded together. Use a small shared contract for behaviors that require coordination, such as the held battle frame. Define ordering where two plugins may change the same result.

| Rank | Hook or migration | Use | Effort | Scope |
| ---: | --- | --- | --- | --- |
| 1 | Share damage popup context | High | Done | `DamagePopups` serves MP number colors and Battle Options’ HP/MP ticker. It scopes hit metadata to the matching view and installs one dispatcher for multiple plugins. |
| 2 | Observe active field and departure | High | Done | `FieldMaps.Active` serves WC’s New Game fallback and a recovery-point scanner. Direct entity lookups still use `FieldMaps.Controller`. A new field revision covers map reloads on a reused field object. Scene, script, and roster readiness have distinct timing. |
| 3 | Observe the ATB action-end delegate | High | Done | `BattleActionEnd` replaces three copies of the FF6 handler. Commands that bypass the delegate retain their separate completion detection. |
| 4 | Compose FF6 command release and usability policies | High | Done | `SnesCommandAvailability` consolidates MagiTek and Leap with the downstream weapon and Morph policies. MagiTek uses the separate release dispatcher for command visibility. |
| 5 | Share cast and ATB display hooks | High | Done | `AtbDisplayHooks` shares the duration, gauge, and live chant boundaries with Battle Options. The kit’s SNES wait policy uses the same duration site. Per-game capabilities gate ATB and callers retain display priority and settings. |
| 6 | Observe battle start, victory, and exit | High | Done | `BattleLifecycle` shares active battle state and resets display caches on entry or exit. WC uses bounded formation readiness for scaling and battle origins, and the native victory phase for objectives before rewards. |
| 7 | Observe formation and combatant construction | Medium | Done | `BattleConstruction` supplies native formation and sprite construction callbacks to Battle Options. FF6 uses the base sprite parameter and FF1–5 use separate player and enemy types. |
| 8 | Remap scripted encounter parties | High | Done | `ScriptedEncounters` scopes normal and boss party replacements to one call and restores the captured operand array. WC records encounter origins after normal completion and retains its chest bypass. |
| 9 | Observe save and roster readiness | High | Done | `SaveRoster` waits for the FF6 save read and an active field before exposing the owned roster. Title loads, same-slot in-game loads, and New Game are verified. Seed selection keeps its early load callback. |
| 10 | Override the accessory-only equipment check | High | Done | `SnesEquipmentAccess` shares the FF6 provider's virtual dispatch and calls the original for the native result. The priority rules, native fallback, and folded battle predicates have runtime coverage. |
| 11 | Observe act creation | High | Done | `BattleActCreation` shares the native provider prefix used by AI, lore tracking, command and recovery bookkeeping, status popup resets, and the battle log. |
| 12 | Observe follow-up act submission | Medium | Done | `BattleActQueue.ObserveSubmission` gives diagnostics the two acts and weapon flag after normal-priority proc edits. The native overload chooses whether and where to queue the follow-up. `InitPrepareState` stages it later. Shared mutation ownership and the conditional dual-wield insertion path still need dedicated coverage. |
| 13 | Redirect a map transition | Medium | Done | `MapTransitions` exposes the source, destination, entry point, and fade and BGM arguments. WC redirects Doma's world-map exit and lets the Baren Falls request continue after repairing the Blackjack. |
| 14 | Observe field-cell entry | Medium | Done | `FieldCellEntry` pairs the start of player-controlled movement with a changed cell at `OnPlayerMoveFinished` and reports it after native foot checks. Verified held directions and the native waypoint queue, plus title loads, cross-map and same-map warps, direct relocation, and scripted puppet movement. The recovery-point caller uses these entries in place of player position polling. |
| 15 | Scope event operands to one call | Medium | Done | `EventOperands.RegisterItemGrant` serves WC auction grants. It restores the original content ID in the captured array, including on exceptions. `EventFlashes` uses the same restoration for opacity. Add sites as callers need them. |
| 16 | Choose enemy act inputs before native selection | Medium | Done | `EnemyActInputs` serves WC ability scaling after the SNES AI host matches the original ability ID to its plan. Verified native selection, both counter target edits, and the SNES host's separate target reconciliation. Player commands and auto-battle replay have separate paths. |
| 17 | Choose status tick amounts and intervals | High | Done | [`StatusTickHooks`](hooks.md#ff6-periodic-status-effects) serves the BNW Poison, Sap, and Regen amounts and its half-length native intervals. Regen and Sap share one native threshold. The SNES clock owns cadence for its tracked slots, and the native damage and healing generators still resolve amounts when a tick fires. |
| 18 | Observe status attempts, application, and removal | Medium | Done | [`StatusChanges`](hooks.md#ff6-status-attempts-and-changes) shares the forced-miss check by policy priority and reports each attempt's outcome and each list change with its reason. BNW's Spirit evasion and Imp-on-Morph policies and its Morph-clears-Imp rule use it, and `SnesInformativeMiss` sorts Fail, Miss, and Null from it. Verified order per condition: `IsAddable` (already present), forced miss, resistance, then the hit roll; the list changes in `UpdateParameter`. A hit raises `NumberOfExecutions` and the next `UpdateCondtitonRecovery` ends Sleep through `NaturalRemove`, reported as triggered; timers end Stop as a natural end. Open: `AddConditionMultiExFunction` attempts, a landed cure, WC's `SnesStatusTicks` (pinned before this; own forced-miss postfix and list diffs), and BNW's forced-add refusals and Overcast swap, which still patch `InterruptAddCondition` without a shared contract. |
| 19 | Choose battle opening and initial ATB | Medium | Hard | Use the encounter type and the last gauge initialization for the opening. |
| 20 | Remap hard-coded item effects | High | Hard | Distinguish writable provider lists from constants that need hooks at the reader. |
| 21 | Compose battle calculator policies | High | Very hard | Define ordering and result ownership for physical damage, magic damage, and recovery. |
| 22 | Expose target, cover, reflect, and counter phases | Medium | Very hard | Verify each boundary separately before exposing it. |
| 23 | Observe weapon, relic, and item procs | Medium | Hard | `FightActFunctionToAddAbility.AddtionAbilty` reads `add_ability_weapon` and checks `ability_per` before submitting the follow-up. `SetAddtiionAbility` can jump to this reader. Verify scope across both hands and all reader paths before changing or restoring the table. Verify the relic and item dispatch sites separately. |
| 24 | Customize Esper learning lists and summon visibility | Medium | Hard | Expose game UI inputs and summon visibility without mixing them with equip rules. |
| 25 | Observe completed battle equipment changes | Medium | Hard | Distinguish a committed change from cancel and track both hands. |
| 26 | Intercept event messages, choices, and item grants | Medium | Hard | Expose each instruction separately with its own result contract. |
| 27 | Extend menu and result rows | Low | Hard | Share insertion and layout plumbing when there is a common caller contract. |
| 28 | Add narrow visual, achievement, and diagnostic callbacks | Low | Varies | Flash opacity is covered by `EventFlashes`. Add other callbacks when another caller needs the same phase. |
| 29 | Adopt `SnesCommandWeapons` | High | Done | The kit replaces Runic and Bushido lists. Callers can require an expected baseline. |
| 30 | Adopt `ChestBattles` | High | Done | The shared queue runs chest encounters and lets scripted remappers recognize them. |
| 31 | Route namespaced system calls | High | Done | `EventSystemCalls` dispatches by namespace or exact name and forwards interpreter return values. |
| 32 | Observe Veldt return phases | Medium | Done | `SnesVeldtReturn` exposes the assigned mode and the pending battle rejoin. |
| 33 | Choose chest contents on open | Medium | Done | `ChestBattles.OtherChest` exposes unopened ordinary chests before the game reads their contents. |
| 34 | Share ATB pause hook sites | High | Done | `BattleTimeHooks` handles gauge gain, cast countdowns, and status timers for Battle Options and FF6 action freeze. |

See [Game hooks](hooks.md) for the APIs already in the kit.
