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
| 12 | Observe or modify the act queue | Medium | Moderate | The three-argument `SetBattleActData` receives the base act, follow-up act, and weapon-proc flag. Distinguish submission from staging and establish when proc edits and diagnostics run. |
| 13 | Redirect a map transition | Medium | Moderate | Expose source, destination, entry point, and transition options. |
| 14 | Observe field-cell entry | Medium | Moderate | Detect movement onto a cell separately from loading or warping onto it. |
| 15 | Override event operands for one call | Medium | Moderate | Restore the same operand storage after script calls, including on exceptions. |
| 16 | Choose act inputs before native selection | Medium | Hard | Define ownership of ability and target changes while the game is still choosing the act. Include the enemy ability substitution case. |
| 17 | Choose status tick amounts and intervals | High | Hard | Expose periodic damage and healing separately from the kit's SNES clock. |
| 18 | Observe status attempts, application, and removal | Medium | Hard | Expose the distinct results of a status attempt and what actually changed. |
| 19 | Choose battle opening and initial ATB | Medium | Hard | Use the encounter type and the last gauge initialization for the opening. |
| 20 | Remap hard-coded item effects | High | Hard | Distinguish writable provider lists from constants that need hooks at the reader. |
| 21 | Compose battle calculator policies | High | Very hard | Define ordering and result ownership for physical damage, magic damage, and recovery. |
| 22 | Expose target, cover, reflect, and counter phases | Medium | Very hard | Verify each boundary separately before exposing it. |
| 23 | Observe weapon, relic, and item procs | Medium | Hard | Find the reader for the shared weapon-proc rate table and verify when per-act changes can be restored. Verify the separate relic and item dispatch sites. |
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
