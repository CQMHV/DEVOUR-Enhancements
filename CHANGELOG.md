# Changelog

## 1.5.0

- Choose from six difficulty presets or Custom. Add JSON files to `BepInEx/plugins/Devour.Enhancements/Presets/` and refresh the list. Export effective values separately from locks and limits.
- Presets appear first. Confirm before resetting a preset or the whole mod.
- Allow flight and noclip separately, then toggle them locally with F6 and F7. F8 returns to a safe position when available.
- Adjust UV recharge separately from drain. Flashlight color now follows the game.
- Keep inventory on knockout optionally. Improve backpack recovery, self-revive timing and medkit handling.
- Separate movement and knockout protection during restraints. Fix immune boss catches and improve progress, route and ping synchronization.
- Support shared boss sightings in rooms of up to eight players. All participating peers need the same version for synchronized features.

## 1.4.0

- Show each compass target on one row with a matching tick and colored distance. Overlapping markers fade without merging. Radar supports individual icons or dots, separate display and detection radii, and 25–250% scaling.
- Align pursuit badges and height arrows, restore missing navigation graphics after scene changes and classify headless Carnival dolls as minions. Regular items now default to all-direction radar detection with clear line of sight.
- Set ping duration to unlimited at the end of the slider. Adjust wandering route opacity independently and reserve Alt + wheel for camera zoom.
- Improve guest backpack ownership checks and hand synchronization. Apply unlocked perks without changing the two equipped slots.
- Separate instant knockout protection, damage protection and slowdown immunity. Preserve hit reactions and show stagger counts when staggering is blocked.
- Let hosts control ritual animal flight and bait requirements independently. Adjust shadows, highlights and post-processing across gameplay cameras, including carry and execution shots.

### Upgrading

Use the same version on the host and guests for synchronized features. Radar scale starts at 100%. Review your immunity settings after upgrading.

## 1.3.0

- Ping a location with the middle mouse button or follow a moving player or monster. Share one ping per player and choose its lifetime and visibility in the world, compass and radar.
- Carry one item in hand and up to ten additional backpack slots. Store offerings individually, split full stacks across slots and switch from an empty hand. Improve guest inventory synchronization and restore co-op self-revive prompts at untouched medkits.
- Set movement speed and sprint multiplier separately for standing, crouching, vents and downed movement. Sprint ranges from 1× to 10×. Mark vanilla slider values in all 24 languages.
- Keep indicators visible while downed, hide them in purgatory and draw them above native banners. Distinguish boss sight from pursuit and improve chase route tracking.
- Smooth remote progress readings, share teammate recovery and synchronize obstacle timers. Hide stale readings when no reliable estimate remains.
- Set boss and minion speeds from 0× to 3× in Environment settings. Multiplayer rules mirror the main categories and leave appearance choices to each player.

**Upgrade:** Install the same version on participating peers. The host must also install it for shared inventory and co-op self-revive. Recheck standing movement settings and host rules after upgrading. Previous walk and sprint values are not imported. Standing sprint now multiplies walking speed and defaults to 2×.

## 1.2.0

- Allow individual players to interact with locked doors without a key. Door state changes still follow the normal game interaction.
- Add separate boss and minion movement multipliers for solo players and hosts.

- Draw progress rings below the HUD, with nearer monsters above distant ones and personal progress above all target rings.
- Move the compass below the offering counter while it is visible and keep the central pursuit warning fixed.
- Center progress rings on their monsters, including during crowded UV encounters and near the screen edges.
- Keep valid boss chase routes visible during continuous replanning. Resolve child targets to their player and discard paths belonging to the previous target.
- Add up to ten carry slots with independent stack limits. Switch with the mouse wheel or number row and store one offering with its original state. Show all items and counts below the original held item, including a quarter-size icon for the selected item.
- Equip each newly picked up item, including additions to a stored stack. Check stacked pickups from the player's viewpoint so supplies on bales and shelves are reachable.
- Let hosts cap guest slots. Match builds for multiplayer rules and inventory updates.

- Add a tactical compass and optional terrain-free radar. Both have independent per-category visibility, range and height controls. The radar defaults to the upper right to leave room for the inventory.
- Show boss pursuit with claw marks, teammate names and reticles. Mirror the compass alert at screen center when the boss chases you within warning range.
- Show current boss chase paths, wandering routes and confirmed search destinations on radar. Use separate host rules and send only requested pursuit details to subscribed guests.
- Add optional ground routes for bosses with visible-only and through-wall modes. Arrows move with the boss at 1 m spacing when chasing you, 2 m when chasing teammates and 3 m while wandering. Each player can set line width and opacity.
- Include elevation in route updates and add independent multiplayer rules for world routes. Hosts and guests need matching builds.
- Use brush strokes for compass ticks and radar arcs, hand-cut marker silhouettes and the game's prompt font style. Keep the radar range clear of rotating direction labels.
- Mark all offerings with a circled inverted pentagram. At 5 m, a persistent bloodstain and alternating drops distinguish immediate danger from the 10 m warning.
- Separate offerings, including loose Carnival doll heads, from regular items. Collectables follow the game on new profiles. Existing choices are preserved.
- Share seven editable colors across highlights, compass and radar through the updated Mod Settings Menu.
- Let hosts cap guest indicator modes and ranges without replacing personal preferences. The room rule format requires matching builds.
- Add translations and configuration descriptions for all 24 game languages.

## 1.1.0

- New installations highlight visible targets within 20 metres in all six categories.
- Guests follow the host for nonlethal damage immunity and self-revive by default. Existing saved settings are unchanged.

- Add independent shadow lift and highlight compression sliders. Both default to 0%. Use matching builds for room rules.

## 1.0.0

- Add 40 options across six categories, multiplayer policies, synchronized progress and host-checked supplies.
