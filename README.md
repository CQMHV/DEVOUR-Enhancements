# DEVOUR-Enhancements

[简体中文](README.zh-CN.md) · [Changelog](CHANGELOG.md) · [Attribution](NOTICE.md)

**1.4.0 · Windows x64 · BepInEx 6 IL2CPP**

Update Mod Settings Menu to 1.1.0 first. Hosts and guests using multiplayer rules, shared routes or extra inventory slots need matching versions of Enhancements.

Adjust flashlight behavior, movement, visual effects, entity indicators, action progress and survival settings in DEVOUR. Most features work locally. A participating host can set rules for guests and share progress data. VRM avatars are optional.

Upgrading from 1.2.0? Recheck standing walk speed, sprint multiplier and the corresponding host rules. Old walk and sprint settings are not imported. Standing sprint now multiplies walking speed.

## Install

Download the Windows x64 ZIP from [GitHub Releases](https://github.com/CQMHV/DEVOUR-Enhancements/releases/latest). Version 1.4.0 is a GitHub-only release. [Nexus Mods](https://www.nexusmods.com/devour/mods/32) offers an older version. No compilation is required.

Install [BepInEx 6 Unity IL2CPP for Windows x64](https://builds.bepinex.dev/projects/bepinex_be) separately. On first setup, start DEVOUR once and exit. Close the game before installing plugins.

Install these prerequisites in order, skipping any already installed.

1. Localization API ([GitHub Releases](https://github.com/CQMHV/DEVOUR-LocalizationAPI/releases/latest) or [Nexus Mods](https://www.nexusmods.com/devour/mods/30))
2. Mod Settings Menu 1.1.0 ([GitHub Releases](https://github.com/CQMHV/DEVOUR-ModSettingsMenu/releases/latest) or [Nexus Mods](https://www.nexusmods.com/devour/mods/31))

Merge the `BepInEx` folder from each ZIP into the folder containing `DEVOUR.exe`. Install this plugin last. Keep the folder structure intact and only one copy of each plugin.

1. Check the plugin subfolders under `BepInEx/plugins/` against the file list below.
2. Start DEVOUR. Open **Options → Mod Settings → DEVOUR Enhancements** in the main menu or from Esc during a match.
3. Choose a category. Changes are saved to `BepInEx/config/devour.enhancements.cfg`. **Reset** restores one row. To reset every editable setting, including multiplayer rules, go back to the Enhancements category list and confirm **Reset all mod settings**.

| Plugin | Files |
| --- | --- |
| Localization API | `Devour.LocalizationAPI.dll` |
| Mod Settings Menu | `Devour.ModSettingsMenu.dll`, `Devour.ModSettingsMenu.Localization.json` |
| Enhancements | `Devour.Enhancements.dll`, `Devour.Enhancements.Localization.json` |

Missing a dependency prevents the plugin from loading. The settings follow the game's 24 languages. Avoid running multiple mods that change the same values. To uninstall, exit DEVOUR and remove the two Enhancements files. Keep shared plugins needed by other mods.

## Choose what to change

| Category | Controls |
| --- | --- |
| Presets | Switch profiles and restore the current profile’s defaults |
| Visual effects | Adjust shadow lift, highlight compression, local adaptation and detail protection independently (0–200%, all off by default). Under **Brightness and detail**, try all four at 100% as a starting point. Shadow lift protects near-black detail before grading and brightens shadows again afterward. Highlight compression protects the brightest RGB channel before grading and limits bright areas again after grading, before the HUD. At 200%, they substantially flatten contrast. Local adaptation samples brightness at two distances and reduces extra lift in uniform shadows. Detail protection softens faint dark grain and enhances texture while avoiding strong edges. These adjustments also cover intro, execution and ending cameras. Menus, previews, UI and reflections are excluded. Under **Individual effects**, disable grain, chromatic aberration, depth of field, distortion, vignette, bloom or radial blur individually |
| Flashlight | Brightness, range, angle, UV brightness and UV drain |
| Entity indicators | Highlights, tactical compass, radar minimap, world routes and seven shared colors |
| Action progress | Personal and teammate injuries and restraints, boss calming, UV damage to minions, obstacle destruction and calm status |
| Movement settings | Separate movement and sprint multipliers for standing, crouching, vents and downed crawling, plus air control, jump force, flight and noclip |
| Survival | All unlocked perks, non-instant damage immunity, instant knockout immunity, slowdown immunity, stack limit, backpack slots, inventory retention, co-op self-revive and keyless doors |
| Environment settings | Boss and minion movement speeds, preventing ritual animals from fleeing, picking up offerings without bait |

Each sprint multiplier ranges from 1× to 10× in 0.1× steps and applies to the corresponding movement speed. Standing sprint uses the native sprint action and defaults to 2× including the game’s boost. Hold the mapped sprint button while crouching, moving through vents or crawling when downed. These three multipliers default to 1× for unchanged speed. Downed movement takes priority over vents, then crouching and standing. Purgatory ignores crawl and vent flags. The plugin scales acceleration during each motor calculation. Collisions, inertia and network corrections still affect speed. Light adjustments apply during local camera rendering. UV brightness leaves range and battery use unchanged. **UV drain** separately ranges from no drain to 2× and never replenishes spent energy.

Under **Visual effects → Post-processing by scene**, disable the game's volume effects separately for gameplay, the intro, grabs and executions, the downed view, victory, defeat, or purgatory and the dead realm. All seven default to the game's settings and apply locally. Individual effect switches still apply across scenes. Radial blur and the four tone controls remain independent. Gameplay preserves injury cues. Disable **Downed view** to remove the grey filter while crawling. Grabs and executions follow the staged camera. The downed view applies once crawl control returns, even when stationary.

### Presets

Choose **Export** to save the current effective values to a JSON file using the Windows file dialog. Files omit the preset name, locks, limits, multiplayer rules and temporary flight and noclip states. Guests neither export nor change host environment settings.

Choose **Open presets folder**, place JSON files in `BepInEx/plugins/Devour.Enhancements/Presets/`, then choose **Refresh preset list**. The list also loads at startup. Files appear after the six difficulty presets in filename order. Refresh after exporting to this folder. Install the matching ModSettingsMenu build.

Each filename identifies a profile. Personal edits are stored separately. Refresh updates untouched values and applies new limits to edited values. Reset uses the file defaults. Missing fields use mod defaults. Removing, renaming or invalidating the selected file returns you to Custom on refresh. Files over 64 KiB or with unknown, duplicate or invalid settings are skipped and logged.

You can edit a file to specify limits and locks. This example allows free adjustment of walking speed, limits the sprint multiplier to 1–4× and locks jump strength at 1.5×.

```json
{
    "StandingWalk": 1.2,
    "StandingSprint": { "value": 3, "min": 1, "max": 4 },
    "Jump": { "value": 1.5, "locked": true }
}
```

**Preset selection** cycles through Custom (default), Harmless, Easy, Normal, Hard, Nightmare and End of Days. These labels belong to Enhancements and do not change the difficulty of the game session. Each preset defines 135 settings. A one-sided limit keeps the original control bound on the other side. End of Days locks every setting. Custom leaves controls editable within multiplayer rules and game state restrictions.

Harmless locks progress settings, flight and noclip, all three immunities, stack size and backpack capacity. When the host selects any of the six difficulty presets, governed settings follow the host. Switching back to Custom restores personal preferences and the previous room rules.

Easy locks UV drain at 0.25×, recharge at 3×, and disables instant-kill immunity, flight and noclip. Stacks and backpack slots default to 9 and cannot exceed 9. Boss speed starts at 0.4× (0.4–0.8×), and minion speed at 0.6× (0.4–1×). Select Easy and use **Reset current preset** to replace previously saved Easy settings with these defaults.

UV recharge speed scales natural regeneration only. Battery pickups are unchanged. Custom defaults to 1× (0.1×–3×). Harmless defaults to 2× recharge (0.5×–3×) and 0.5× drain (0.1×–2×). Use matching builds for multiplayer with this new setting.

Each profile automatically remembers all personal, environment and multiplayer settings separately across restarts. Unspecified values start at the original mod defaults. Switching profiles ends temporary flight and noclip. Host rules always take priority while connected.

After confirmation, **Reset current preset** restores every local setting in the selected profile to its initial value. It leaves the selection and other profiles unchanged. The reset next to an individual setting restores only that setting. Locked rows show **Locked by preset** or **Locked by host**.

### Flight and noclip

Open **Movement settings → Flight and noclip** during desktop play. **Allow flight** and **Allow noclip** default to off and are saved and exported with the preset. When allowed, use **Start flying (F6)** or **Enable noclip (F7)** to toggle your own mode. Both modes start off each round. Host rules control permission only. Revoking permission ends the corresponding mode, and granting it again requires a manual start. F6 toggles flight with collisions. F7 toggles passage through walls while keeping normal gravity and vertical collision checks on foot. Enable both to pass through floors and ceilings. F8 returns to the last recorded clear ground position if it is still safe. When leaving noclip inside a solid, the mod checks nearby positions before trying earlier clear positions.

Use movement keys to fly horizontally, Space to rise, Ctrl to descend and the sprint action to accelerate. Turn on **Fly along view direction** to include camera pitch. Flight speed uses the native walking baseline, independent of the four posture sliders. Flight and vertical multipliers range from 0.1× to 10× and default to 1×. Sprint ranges from 1× to 10× and defaults to 2×. All three use 0.1× steps.

Grabs, knockdowns and cinematic transitions cancel personal flight and noclip. Room rules can override both modes and limit the three multipliers. Use matching builds for rules. Position updates use the game’s existing movement channel. Check movement and corrections with a partner before relying on this in a session.

### Entity indicators

Open **Entity indicators**. Highlights, Tactical compass and Radar minimap each have independent category modes and ranges. All three start at 20 m and adjust from 5 to 100 m in 5 m steps. Existing preferences take precedence over fresh defaults.

| Category | Highlights | Compass (on) | Radar (off until enabled) | Color |
| --- | --- | --- | --- | --- |
| Bosses | Visible only | Clear line of sight | Clear line of sight | `#FF3030` |
| Minions | Visible only | Clear line of sight | Clear line of sight | `#FF8C20` |
| Teammates, including downed allies | Visible only | Clear line of sight | Clear line of sight | `#40E0FF` |
| Offerings | Visible only | Off | Clear line of sight | `#D080FF` |
| Keys | Visible only | Off | Clear line of sight | `#FFD040` |
| Regular items | Visible only | Off | Clear line of sight | `#FFFFFF` |
| Collectables | Game default | Off | Off | `#60FF80` |

**Indicator colors** changes one category across all three displays. Choose a preset, use the RGB sliders or paste `#RRGGBB`. Confirm with **Apply**. Back discards the draft.

**Highlights** cycle through Game default, Visible only and Through walls. Visible only uses the game's depth test. Transparent objects can still show outlines. Teammate, boss and minion widths default to 3, 6 and 5 and adjust from 1 to 10. The last metre fades actor outlines. The local character is excluded. Highlights, compass, radar and target progress remain available while downed. They hide in purgatory and during carries and jumpscares.

An **inverted pentagram inside a circle** marks all offerings on the compass and radar. These include goats, rats, spider eggs, ritual books, pigs, wandering and cleaned heads, assembled Carnival dolls, and loose doll heads. Headless dolls use the minion settings until a head is attached. Bait and ordinary supplies stay under Regular items. Collectables such as Inn petals use a four-pointed star. A newly dropped object can take about 0.75 seconds to appear. Picking up, consuming or losing a tracked object removes its marker when the local game reports the change.

#### Pings

Aim within 100 m and press the middle mouse button. A gold pin follows a player or monster you hit. Other hits mark a fixed position, even on an object that moves. Ping the same character again or mark within 0.75 m of a fixed pin to cancel it. A new ping replaces your previous one. A miss leaves it intact.

Set **Ping duration** from 1 to 120 seconds in one-second steps, or move the slider fully right to **∞** for no time limit. The default is 15 seconds. Your choice applies to new pings and determines their lifetime for everyone.

Under **Entity indicators → Pings**, independently toggle middle mouse pings, teammate sharing, visibility through walls, compass markers and radar markers. All five switches start on. Turning off through-wall display hides obstructed pins on all three views. The radar uses its configured radius. Disabling the compass or radar leaves world pins available.

Players who enable sharing exchange positions or target IDs directly with other participants using the same build. The host can play without the mod. Each player has one pin. Teammate pins use different colors from your own. A teammate’s pin expires within two seconds of its last update. Your own pin stays visible during a connection interruption. Enabling sharing leaves a private pin private. Your next pin can be shared.

#### Read the compass and radar

Choose each category under **Entity visibility** in either display. **Off** hides it. **Visible on screen** requires it to be in the camera view without confirmed obstruction. **Clear line of sight (360°)** includes targets behind you. **Through walls** also shows obstructed targets. The settings are independent of outlines.

- Inside the radar circle, icons and dots keep a fixed size and opacity at any distance. Covered targets retain 40% opacity. The compass uses its effective range. With scaling and fading enabled, icons stay at 150% size and 100% opacity through 5 m, then decrease linearly to 50% size and 60% opacity at maximum range. Covered compass icons and distances retain 40% of that opacity.
- The top compass covers the forward 180°. Rear cues sit at the edges. The camera sets heading. Three-dimensional distance from your character controls range, size, fading and alerts. Bosses and minions take priority over all teammates. The compass draws every eligible target individually. Icons stay on one row and can overlap. With compass ticks enabled, each entity also has a thin matching tick on the scale.
- The gold pointer marks the camera heading. Each tick represents 5°. Ticks, direction names and degrees can be switched off independently. With both kinds of label enabled on narrow screens, the four cardinal directions keep their names and the diagonals show degrees.
- **Danger alerts** share two distance settings across the compass, radar and screen center. A pulsing exclamation appears at 10 m and gains a bloodstain and dripping animation at 5 m by default. Adjust either distance from 1 to 100 m. The drip distance cannot exceed the exclamation distance.
- When a boss meets the height threshold, confirmed full obstruction suppresses the extra alert, even in Through walls mode. Clear or uncertain sight keeps the warning, including behind you if permitted.
- Enable **Dot mode** in the radar’s **Basic settings** to show entities and pings as colored dots. Height arrows and your heading remain visible, while badges are hidden. Both radar modes draw nearby items separately and fade overlapping lower-priority markers.
- **Map radius** sets the scale of the outer ring. **Detection radius** limits which targets appear. Both default to 20 m and adjust from 5 to 100 m in 5 m steps. Only detection is subject to room rules. Detected targets beyond the map sit just outside the ring at their bearing, with icons and height arrows at 60% size and 60% of normal opacity.
- The radar shows relative positions without terrain. By default it sits in the upper right and rotates with the view. With **North up**, east is right and the player arrow turns. Horizontal distance determines radius. The 20 m setting has rings every 5 m. The outer rim marks the range even when the inner rings are off. Under **Basic settings**, adjust the corner, opacity and **Radar size** (25%–250% in 5% steps, default 100%). Icons, dots and arrows scale with the radar. Changing the size leaves the map and detection radii unchanged.
- Each display has its own height threshold, initially 2.4 m, adjustable from 0.5 to 5 m in 0.1 m steps. Arrows indicate relative height, even on stairs.
- Both displays check multiple points. Uncertain obstructions such as fences and hanging bodies favor showing the marker. A solid wall behind them can still hide it. Already visible markers and related alerts require 0.3 seconds of continuous confirmed obstruction to disappear. Initially obstructed targets do not flash. Leaving range or losing permission has no grace period. This conservative test can show extra markers.

#### Boss pursuit

The compass and radar keep their own visibility filters. **Boss pursuit** under Radar controls routes and search destinations. Both sides must update for the new multiplayer rules and sight data.

- An eye beside the boss means the game's AI confirmed it saw you. Sight and chase are independent. The eye clears on a failed check or after 0.3 seconds without confirmation.
- While a boss chases you, four targeting brackets frame its skull on the compass, radar and screen center. A red circular reticle appears beside it and surrounds the golden eye when the boss also sees you. All three views show sight and pursuit at the upper right of the skull and danger warnings at the lower right. The skull stays at screen center even outside the compass or radar range. Height and distance affect the extra warning symbols. The center follows the compass style. Mod indicators stay in place and draw over native prompts and banners.
- When the boss chases a teammate, the compass shows their name. A red reticle appears beside that teammate when both markers qualify for the display.
- On the radar, a solid line in the boss color shows the remaining chase path. It pulses red when you are the target. A faint dashed path indicates wandering. A hollow circle marks a confirmed search destination. The route can change as the game replans. There is no line while the path is stale or unavailable.

Solo and host play read the current AI task. In multiplayer, guests need a host running the same build for these cues. The host sends boss and target IDs only to subscribers over Photon, up to ten times per second. Radar and world routes can also request path corners with elevation or a search point. Names come from the local game. Remote routes expire half a second after sampling. A local stagger or calm state clears the route immediately. A knockout clears a chase of that player. Without fresh data, only a locally controlled boss with an active AI task can provide a route. Looking at a player alone cannot establish a chase. Ordinary proximity warnings still work.

#### World routes

Open **Entity indicators → World routes** and choose a display mode. The default is **Off**. **Visible only** draws the parts of the route visible in the camera's depth buffer. **Through walls** also reveals segments behind walls and floors. This works independently of highlights, the compass and radar. Each segment is clipped to the range around the player. A boss outside the radius can still have a visible path inside it.

| Boss action | Ground marker | Arrow spacing |
| --- | --- | --- |
| Chasing you | Solid line with optional red pulse | 1 m |
| Chasing a teammate | Solid line | 2 m |
| Wandering | Faint dashed line | 3 m |
| Searching | Hollow circle at the destination | None |

Lines use your boss color. Arrows advance with the boss's observed movement along the path. During a chase, the current valid path stays visible while the game calculates the next one. Changing targets discards the old destination. The line disappears when navigation stops, the boss traverses a special link or the path becomes stale. Sections without reliable ground support are left blank.

The default range is 20 m (5–100 m). Switch chase routes, wandering routes, search destinations, moving arrows and the pulse independently. Hosts can manage these switches, display mode and range in **Multiplayer rules → Entity indicators → World routes**. Line width (0.03–0.20 m, default 0.08 m) and both opacity sliders stay local. Regular opacity controls chase lines and search markers (70% by default). Wander opacity controls patrol dashes and arrows (40% by default). Both range from 10% to 100% in 5% steps.

### Read action progress

Five indicators start enabled. Your injury and restraint rings appear near the bottom of the screen. Boss and minion rings stay centered on the monster's chest or visible model center, even when several targets overlap. Overlapping monsters show the nearest ring on top. Your own rings sit above teammate and obstacle rings, which sit above monster rings. All rings sit above native prompts and below the compass and radar. Screen edges can clip rings. Through-wall highlights do not reveal hidden progress.

| Indicator | Reading |
| --- | --- |
| Knockout risk | Accumulated damage as a fraction of the knockout threshold. It falls during recovery. |
| Trapped | Progress toward knockout from a grab. Simultaneous grabs show the most advanced one. |
| Calming | Completed staggers plus progress toward the next one. At 1/3 staggers and halfway through the next, the ring reads 50%. |
| Calm status | Choose **Off**, **UV hit** or **On aim**. Green means calm or calming. Red eyes show **Cannot stagger** and retain the current stagger count when available. When calming is disabled, **Cannot calm** takes priority over **Cannot stagger** and hides the count. Requires a clear target within UV range. |
| UV burn and breaking | Each minion, Inn web or Manor lump tracks its own progress and recovery. |

In solo play and on the host, monster timers come from active AI tasks. Guests subscribe separately to bosses, minions, restraints and obstacles. The host sends only the requested categories, up to ten times per second. Reports include target IDs, progress, stagger counts and the source of a restraint. This works even if the host hides their own rings. The host also reports grabs, Inn webs and Manor lumps. All remote rings interpolate between confirmed readings for up to 130 ms, including recovery. The first reading, completion, release and new stagger stages take effect immediately. Local readings have no added delay.

Use the same build on all players. Each player sends their injury percentage directly to teammates who enabled teammate rings, even if the sender hides their own rings. A zero reading clears the ring. Live samples expire after 0.5 seconds. During interruptions, a change in the game's replicated damage briefly appears with **≈** for up to 0.5 seconds. Grab timers remain independent.

Each target uses the most accurate current reading. The game’s Photon clock includes transit time in the half-second validity window. A fresh reading from the machine running the timer takes priority. A partial or empty report leaves other local estimates available. A confirmed stop clears that hit. A new hit can start immediately. The display eases a change of source over 0.1 seconds within the same stage.

**≈** marks a local estimate when host data is unavailable. Timing, simultaneous beams and joining late can affect accuracy. If host data stops or the host has no mod, a changing local obstacle timer can supply an estimate for up to 0.5 seconds after its last change. Rings with no usable evidence disappear. Estimates stop at 99% and stay local.

### Survival

**Equip all unlocked perks** defaults to off. During play it adds the perks you own, with their normal activation conditions. Your two lobby slots and unlock records stay intact. Turning it off restores the original selection. Guests choose independently by default. Matching builds share the character ID and active perk IDs through Photon player properties for teammate and host AI checks. Unmodded peers still evaluate the two native slots.

**Unlock doors without keys** defaults to off. Aim at a locked door and interact as usual. Each player controls this independently, including guests. This applies to key locks and story doors with a normal door interaction. It leaves lockboxes, non-interactive barriers and key inventories alone. Early access may change the order of story events.

Everyone can walk through an open door. If the game unlocks it on opening, everyone can also operate it afterward. Story doors that stay locked still check each player's permission when closed.

- **Slowdown immunity** prevents poison and cold rooms from slowing movement or suppressing movement perks. You can move while restrained by a wheelchair inmate or another grabbing minion. Its timer runs while you remain in reach. Leaving its grab trigger releases that minion's grip and resets the timer. Off by default.
- **Non-instant damage immunity** stops accumulated damage and releases a timed minion grip at expiry without knocking you down. On its own it leaves the restraint in place until then. Instant immunity alone still allows a timed grip to knock you down. Recovery, hit reactions and slowdowns still apply.
- **Instant knockout immunity** blocks monster takedowns before the grab, lethal trigger zones, Manor lump grabs and the lethal radius of music box explosions. Monsters still chase you. Executions already underway and team defeat rules are unchanged.
- Both damage options default to off. Each immunity has its own multiplayer rule. In co-op, release on exit, timed knockout protection and instant knockout protection require matching builds on the host and the affected player. These features work with the backpack disabled.
- **Stack limit** starts at 1. Choose up to 20 or move one step farther for ∞. Stack medkits, batteries, gasoline, bleach, fuses, hay, rotten food, bones or cake.
- **Backpack slots** defaults to 0 for native play. Choose up to 10 extra slots. The original hand holds one item and never stacks. The small icons below it count only stored items. Each is half the native icon’s width and height. When a limit decreases, the backpack merges or splits ordinary stacks before dropping excess copies. Offerings stay separate.
- Picking up a new item stores the previous hand. Full stacks can spill into a free slot. Each offering needs its own slot, including identical animals. Eggs and books retain their metadata. Keys stay on the native key list.
- Using or dropping an item leaves your hand empty. Scroll without Alt or press **1–9, 0** for slots 1–10 to take one item. Press an empty slot’s number to put your held item there. Empty slots retain their numbers. With a full backpack, you can swap single items or merge your old hand into a stack. If neither works, free a slot first. Enable **Drop held item when switching with a full backpack** to leave it on the ground instead. This is off by default. Press **V** for emotes. Votes and hold actions pause switching. Set the backpack to 0 to restore number-key emotes.
- By default, on knockout or disconnect the host drops stored items while the game handles the hand. Reducing the limits returns excess items to the ground. Both peers need the same build. Slots show “…” until the host confirms their contents. The guest resends unconfirmed capacity settings separately from item actions. The host approves a switch and updates the backpack after the guest equips the item. If you use or drop it immediately, the guest can confirm that specific switch once.
- If a slot stops responding, release Interact, wait five seconds and select it again. The mod checks the latest hand and inventory without replaying the previous action. When the host and guest agree on what the guest is holding and there is no active interaction, the host can clear a stuck pickup. Keep the backpack enabled during this check. Setting it to zero drops stored items.
- **Keep inventory on death** is off by default. Keep your hand and backpack through a knockout, including offerings. Your choice at knockout lasts until revival, even if settings updates stop. Disconnecting still releases stored items. In co-op the host and player need the same build.
- **Self-revive (co-op)** is off by default. Crawl to a ground medkit and hold Interact. It occupies your hand without using a backpack slot. Releasing before completion drops the kit. Your prior hand returns on cancellation or success. The ring uses your own rescue speed (normally three seconds, one with Field Medic, with situational perk bonuses). It waits at 99% for host validation. The host checks your perks and can count up to 0.25 seconds of measured transit at the start. Retries use the same attempt and never reset the timer. A teammate reviving you, a team wipe or the ending sequence prevents self-revival.

Co-op stacks, carry slots and self-revival require matching installations on the host and participating client. The host checks supplies and sends each inventory only to its owner. These features still need live co-op verification.

### Environment settings

**Pick up offerings without bait** defaults to off. In solo play or as host, enable it to skip feeding and taming requirements for offerings that use those checks. Story gates, cleansing, reach and inventory limits still apply. Both the host and participating guests need the same build. Animal movement is controlled separately.

**Prevent ritual animals from fleeing** defaults to off. When enabled in solo play or by the host, goats, rats and pigs wander and seek food without fleeing from nearby players. Once caught and manually set down, they stay in place. Put the correct bait within 1 metre in clear view. The game still handles eating, bait consumption and pickup eligibility. The setting does not grant or prolong any taming perk. Knockout drops and automatic backpack drops do not pin animals in place. Turning it off releases stationary animals. Guests do not need the mod.

Set boss and minion movement speeds separately from 0× to 3× in 0.1× steps. Both default to 1×. At 0× monsters stop walking. The multiplier scales movement before collision handling, including horizontal steps driven by animation. Gravity, turning, attacks, pathfinding and stun timers remain active. Teleports and scripted sequences can still move a monster. In co-op the host adjusts the simulation. Guests receive normal game movement updates and keep their own settings for future solo or hosted games.

### Multiplayer rules

Configure **Multiplayer rules → All settings** before hosting. Choose **Per setting** (default), **Guest choice**, **Match host** or **Disable all**. Global overrides preserve your individual rules. In **Per setting**, the six categories follow the same order and hierarchy as the main menu. Only **Multiplayer rules** and **Environment settings** are omitted from the top level. Open a category to set policies. Back takes you up one level.

| Policy | Guest experience |
| --- | --- |
| Guest choice | Use personal settings. This is the default for every individual rule. The host can leave a feature off and still allow guests to use it. Existing saved rules are preserved. |
| Disable | Restore ordinary game behavior or disable the extra indicator. |
| Match host | Follow changes to the host's personal value. |
| Fixed value | Set a separate locked value for participating guests. |
| Limit maximum | Cap carry slots or set a ceiling on a highlight, compass, radar or world route visibility mode or range. Guests can choose less. |

For example, a 50 m Through walls preference limited to 20 m and Clear line of sight becomes 20 m and Clear line of sight. A 10 m Visible on screen preference stays unchanged. The guest sees their personal selection, room limit and effective value. Colors, outline widths, radar orientation and size, route width, opacity and height thresholds stay local.

Use the same Enhancements build on both ends for room rules. This build changes the formats for room rules, inventory, self-revive, progress, routes and pings. The host advertises rules through Photon player properties. Under **Entity indicators**, open the compass, radar or world route group to set pursuit rules. Ordinary marker positions come from the local scene. The optional boss path data is described under [Boss pursuit](#boss-pursuit). Locked settings show **Locked by host**. Joining a room leaves personal configuration intact. Leaving the room or lifting a restriction restores the guest's values. Movement still travels through the game's normal synchronization. Test solo first and agree on settings with your group.

## Build and test

Clone [LocalizationAPI](https://github.com/CQMHV/DEVOUR-LocalizationAPI) and [ModSettingsMenu](https://github.com/CQMHV/DEVOUR-ModSettingsMenu) alongside this repository. Use the .NET 9 SDK and .NET 6 targeting pack. In PowerShell, set `$root` to the game directory containing `DEVOUR.exe` and run these commands from the repository root.

```powershell
dotnet build src/Devour.Enhancements.csproj -c Release "-p:BepRoot=$root/BepInEx"
dotnet run --project tests/Tests.csproj -c Release
```

Each project writes to its own `src/bin/Release/net6.0/` directory. Tests exercise settings, movement, highlights, progress and multiplayer messages with simulated game objects. See the [verification checklist](TESTING.md) for the single-player, co-op and performance checks still needed in DEVOUR.

## License

Unofficial DEVOUR mod. See [LICENSE](LICENSE) for AGPL-3.0-only terms and [NOTICE](NOTICE.md) for attribution.

The DLL embeds the shader bundle. See [shader build and GPU tests](shader/README.md).
