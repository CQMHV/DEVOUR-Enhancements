# Changelog

## Unreleased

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
