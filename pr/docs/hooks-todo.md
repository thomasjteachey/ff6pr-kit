# FF6 hook TODO

Ranked by likely reuse, duplicate code removed, and the effort to check game behavior. A hook should preserve the game's result when its policy has no answer. Mod repositories own rules, seed flags, formulas, progression, and data.

## Architecture to evaluate

- An FFPR kit can build on the existing `PrGame` build property and runtime game detection. Shared code owns interop and hook validation. A game profile supplies the method, signature, or timing difference when the Pixel Remasters diverge.
- Keep FF6 mechanics such as Veldt returns, Esper rules, and Rage learning in the FF6 layer. Keep Battle Options' settings and display behavior in Battle Options. Its FF4, FF5, and FF6 builds should declare which features they support per game.
- Verify support by feature and game. Shared source can build against a game's interop before an in-game check confirms the feature. Leave a capability off when a profile is missing or the patch cannot be installed.
- Multiple source-built plugins can be loaded together. Use a small shared contract for behaviors that require coordination, such as the held battle frame. Define ordering where two plugins may change the same result.

| Rank | Hook or migration | Use | Effort | Scope |
| ---: | --- | --- | --- | --- |
| 1 | Adopt `SnesCommandWeapons` | High | Done | The kit replaces Runic and Bushido lists. Callers can require an expected baseline. |
| 2 | Adopt `ChestBattles` | High | Done | The shared queue runs chest encounters and lets scripted remappers recognize them. |
| 3 | Route namespaced system calls | High | Done | `EventSystemCalls` dispatches by namespace or exact name and forwards interpreter return values. |
| 4 | Compose command availability policies | High | Moderate | Route results from release and usability checks with explicit ordering for allow and deny rules. |
| 5 | Observe completed actions | High | Moderate | Dispatch from the action-end boundary for turn rules, equipment swaps, and effects deferred until an act ends. |
| 6 | Observe field readiness and departure | High | Moderate | Build on `FieldMaps` to replace duplicate field checks and react to map changes. |
| 7 | Observe save readiness | High | Hard | Dispatch after the roster and menus can be used. Verify title loads, in-game loads, and repeated loads. |
| 8 | Observe battle start, victory, and exit | High | Moderate | Share lifecycle detection and distinguish victory from escape and other outcomes. |
| 9 | Override the accessory-only equipment check | High | Hard | Share the specific virtual dispatch workaround. Preserve the original implementation and avoid redirecting unrelated folded game methods. |
| 10 | Observe Veldt return phases | Medium | Done | `SnesVeldtReturn` exposes the assigned mode and the pending battle rejoin. |
| 11 | Remap scripted encounter parties | High | Moderate | Handle normal and boss encounter operands and restore them after the call. |
| 12 | Choose chest contents on open | Medium | Done | `ChestBattles.OtherChest` exposes unopened ordinary chests before the game reads their contents. |
| 13 | Observe or modify act creation | High | Hard | Expose the actor, command, ability, and targets in a defined order. |
| 14 | Observe or modify the act queue | Medium | Moderate | Expose committed actions separately from actions being built. |
| 15 | Remap hard-coded item effects | High | Hard | Distinguish writable provider lists from constants that need hooks at the reader. |
| 16 | Redirect a map transition | Medium | Moderate | Expose source, destination, entry point, and transition options. |
| 17 | Observe field-cell entry | Medium | Moderate | Detect movement onto a cell separately from loading or warping onto it. |
| 18 | Override event operands for one call | Medium | Moderate | Restore the same operand storage after script calls, including on exceptions. |
| 19 | Substitute an enemy ability before act selection | Medium | Moderate | Expose the ability, actor, and target context before the game selects targets. |
| 20 | Choose status tick amounts and intervals | High | Hard | Expose periodic damage and healing separately from the kit's SNES clock. |
| 21 | Observe status attempts, application, and removal | Medium | Hard | Expose the distinct results of a status attempt and what actually changed. |
| 22 | Choose battle opening and initial ATB | Medium | Hard | Use the encounter type and the last gauge initialization for the opening. |
| 23 | Compose battle calculator policies | High | Very hard | Define ordering and result ownership for physical damage, magic damage, and recovery. |
| 24 | Expose target, cover, reflect, and counter phases | Medium | Very hard | Verify each boundary separately before exposing it. |
| 25 | Observe weapon, relic, and item procs | Medium | Hard | Expose the appropriate action phase so callers can supply their own effects. |
| 26 | Customize Esper learning lists and summon visibility | Medium | Hard | Expose game UI inputs and summon visibility without mixing them with equip rules. |
| 27 | Observe completed battle equipment changes | Medium | Hard | Distinguish a committed change from cancel and track both hands. |
| 28 | Intercept event messages, choices, and item grants | Medium | Hard | Expose each instruction separately with its own result contract. |
| 29 | Extend menu and result rows | Low | Hard | Share insertion and layout plumbing when there is a common caller contract. |
| 30 | Add narrow visual, achievement, and diagnostic callbacks | Low | Varies | Flash opacity is covered by `EventFlashes`. Add other callbacks when another caller needs the same phase. |
| 31 | Share ATB pause hook sites | High | Done | `BattleTimeHooks` handles gauge gain, cast countdowns, and status timers for Battle Options and FF6 action freeze. |
| 32 | Share cast and ATB display hooks | High | Moderate | Battle Options tracks initial chant time and observes the game's ATB bar inputs. Reuse those boundaries for the other chant displays once their priority rules are covered. |
| 33 | Share damage popup context | Medium | Moderate | Battle Options' HP ticker and the kit's MP number colors both identify MP hits and recovery when popups are generated. Preserve dispatch order and avoid mixing consecutive popups. |
| 34 | Observe formation and combatant readiness | Medium | Moderate | Battle Options applies backgrounds at formation setup and sees units as the game creates them. Coordinate with the battle lifecycle work. |

See [Game hooks](hooks.md) for the APIs already in the kit.
