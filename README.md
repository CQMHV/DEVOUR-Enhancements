# DEVOUR-Enhancements

[简体中文](README.zh-CN.md) · [Changelog](CHANGELOG.md) · [Attribution](NOTICE.md)

**1.1.0 · Windows x64 · BepInEx 6 IL2CPP**

Adjust flashlight behavior, movement, visual effects, highlights, action progress and survival settings in DEVOUR. Most features work locally. A participating host can set rules for guests and share progress data. VRM avatars are optional.

## Install

Download the Windows x64 ZIP from [GitHub Releases](https://github.com/CQMHV/DEVOUR-Enhancements/releases/latest) or [Nexus Mods](https://www.nexusmods.com/devour/mods/32). Both sites offer the same manual installation package. No compilation is required.

Install [BepInEx 6 Unity IL2CPP for Windows x64](https://builds.bepinex.dev/projects/bepinex_be) separately. On first setup, start DEVOUR once and exit. Close the game before installing plugins.

Install these prerequisites in order, skipping any already installed.

1. Localization API ([GitHub Releases](https://github.com/CQMHV/DEVOUR-LocalizationAPI/releases/latest) or [Nexus Mods](https://www.nexusmods.com/devour/mods/30))
2. Mod Settings Menu ([GitHub Releases](https://github.com/CQMHV/DEVOUR-ModSettingsMenu/releases/latest) or [Nexus Mods](https://www.nexusmods.com/devour/mods/31))

Merge the `BepInEx` folder from each ZIP into the folder containing `DEVOUR.exe`. Install this plugin last. Keep the folder structure intact and only one copy of each plugin.

1. Check the plugin subfolders under `BepInEx/plugins/` against the file list below.
2. Start DEVOUR. Open **Options → Mod Settings → DEVOUR Enhancements** in the main menu or from Esc during a match.
3. Choose a category. Changes are saved to `BepInEx/config/devour.enhancements.cfg`. Use **Reset** on one row or reset the selected mod, including its editable multiplayer rules.

| Plugin | Files |
| --- | --- |
| Localization API | `Devour.LocalizationAPI.dll` |
| Mod Settings Menu | `Devour.ModSettingsMenu.dll`, `Devour.ModSettingsMenu.Localization.json` |
| Enhancements | `Devour.Enhancements.dll`, `Devour.Enhancements.Localization.json` |

Missing a dependency prevents the plugin from loading. All 42 options follow the game's 24 languages. Avoid running multiple mods that change the same values. To uninstall, exit DEVOUR and remove the two Enhancements files. Keep shared plugins needed by other mods.

## Choose what to change

| Category | Controls |
| --- | --- |
| Flashlight | Brightness, range, angle, red, green, blue, UV brightness and UV drain |
| Movement and jump | Walk, sprint, crouch, air control and jump force |
| Visual effects | Adjust shadow lift and highlight compression independently (0–100%, both off by default). Disable grain, chromatic aberration, depth of field, distortion, vignette, bloom, motion blur or radial blur individually |
| Highlights | Six independent modes, a shared distance and three outline widths |
| Action progress | Personal and teammate injuries and restraints, boss calming, UV damage to minions, obstacle destruction and calm status |
| Survival | Gradual damage protection, stack limit and co-op self-revive |

A multiplier of 1 preserves the game value. Ground movement uses crouch, sprint or walk in that order. The plugin scales acceleration during each motor calculation. Collisions, inertia and network corrections still affect speed. Light adjustments apply during local camera rendering. UV brightness leaves range and battery use unchanged. **UV drain** separately ranges from no drain to 2× and never replenishes spent energy.

### Highlights

Cycle **Game default → Visible only → Through walls** separately for ground items, keys, collectables, teammates, bosses and minions. All six start at **Visible only** and reset to that mode. Visible only respects opaque obstacles. Transparent surfaces may still show outlines.

- Range starts at 20 m and adjusts from 5 to 100 m in 5 m steps. Reduce it if many actors are on screen. The last metre fades actor outlines. New drops can take about 0.75 seconds to appear.
- Ground items include ritual targets such as goats, rats, eggs, books, pigs, heads and dolls. Inn petals follow collectables.
- Teammates are cyan, bosses red and minions orange. Their default widths are 3, 6 and 5 respectively, adjustable from 1 to 10. Width alone never enables highlighting.
- The local player is excluded. Crawling, knockout and purgatory use the game's original behavior. Highlights leave interaction range and item ownership unchanged.
- If a boss outline is missing, check `[Highlights]` in `BepInEx/LogOutput.log`. A submitted outline confirms a draw request, not the on-screen result.

### Read action progress

Five indicators start enabled. Your injury and restraint rings appear near the bottom of the screen. Other rings follow their targets and leave the original interaction prompt available. Through-wall highlights do not reveal hidden progress.

| Indicator | Reading |
| --- | --- |
| Knockout risk | Accumulated damage as a fraction of the knockout threshold. It falls during recovery. |
| Trapped | Progress toward knockout from a grab. Simultaneous grabs show the most advanced one. |
| Calming | Completed staggers plus progress toward the next one. At 1/3 staggers and halfway through the next, the ring reads 50%. |
| Calm status | Choose **Off**, **UV hit** or **On aim**. Green means calm or calming. Red means immune. Requires a clear target within UV range. |
| UV burn and breaking | Each minion, Inn web or Manor lump tracks its own progress and recovery. |

In solo play and on the host, monster timers come from active AI tasks. With compatible peers, the host can send active target IDs, progress and stagger counts up to ten times a second to requesting clients. This works even if the host hides their own rings.

**≈** marks a local estimate when host data is unavailable. Timing, simultaneous beams and joining late can affect accuracy. Estimates stop at 99% and stay local. An empty host snapshot clears inactive targets.

### Survival

- **Ignore gradual damage** blocks accumulated damage. Instant knockouts, executions and team defeat still apply.
- **Stack limit** starts at 1. Choose up to 20 or move one step farther for ∞. Pick up matching medkits, batteries, gasoline, bleach, fuses, hay, rotten food, bones or cake. After use or a drop, the next item moves into your hand. Switching types or going down drops extras. Keys and offerings stay separate.
- **Self-revive (co-op)** starts off. Crawl to a medkit on the ground and hold Interact for four seconds to consume it. Releasing, moving away or switching kits resets the timer. A teammate reviving you, a team wipe or the ending sequence prevents self-revival.

Co-op stacks and self-revival require matching installations on the host and participating client. The host checks the available supplies. These features still need live co-op verification.

### Multiplayer rules

Configure **Multiplayer rules → All settings** before hosting. Choose **Per setting** (default), **Guest choice**, **Match host** or **Disable all**. Global overrides preserve your individual rules. In **Per setting**, open one of the six categories and select a policy.

| Policy | Guest experience |
| --- | --- |
| Guest choice | Use personal settings. This is the default except for non-lethal damage immunity and self-revive, which default to **Match host**. |
| Disable | Restore ordinary game behavior or disable the extra indicator. Disabling width alone locks the default width. |
| Match host | Follow changes to the host's personal value. |
| Fixed value | Set a separate value for participating guests. |

The host advertises rules through Photon player properties. Locked settings show **Host**. Joining a room leaves personal configuration intact. Leaving the room or lifting a restriction restores the guest's values. Movement still travels through the game's normal synchronization. Test solo first and agree on settings with your group.

## Build and test

Clone [LocalizationAPI](https://github.com/CQMHV/DEVOUR-LocalizationAPI) and [ModSettingsMenu](https://github.com/CQMHV/DEVOUR-ModSettingsMenu) alongside this repository. Use the .NET 9 SDK and .NET 6 targeting pack. In PowerShell, set `$root` to the game directory containing `DEVOUR.exe` and run these commands from the repository root.

```powershell
dotnet build src/Devour.Enhancements.csproj -c Release "-p:BepRoot=$root/BepInEx"
dotnet run --project tests/Tests.csproj -c Release
```

Each project writes to its own `src/bin/Release/net6.0/` directory. Tests exercise settings, movement, highlights, progress and multiplayer messages with simulated game objects. Check lighting, input, collision and host/client behavior in DEVOUR with consenting players.

## License

Unofficial DEVOUR mod. See [LICENSE](LICENSE) for AGPL-3.0-only terms and [NOTICE](NOTICE.md) for attribution.

The DLL embeds the shader bundle. See [shader build and GPU tests](shader/README.md).
