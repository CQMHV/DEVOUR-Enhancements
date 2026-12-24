# DEVOUR Enhancements verification

Run the Release builds and tests in the [build guide](README.md#build-and-test). The tests use simulated scenes and Photon peers. They do not exercise the native renderer, actual map colliders or a live lobby.

## Presets

Check the order Custom, Harmless, Easy, Normal, Hard, Nightmare and End of Days. Switch languages while a profile is selected. Check that reset selects Custom and that the lobby difficulty stays unchanged. The offline suite injects two test profiles to check adjustable, clamped and locked settings, per-profile reloads, resets, host overrides, choice cycling under a host cap, hotkeys and profile isolation. Keep test profiles out of the shipped catalog.

Export to a Unicode path, cancel a save and check the overwrite prompt. Open the presets directory and refresh after adding, editing and deleting files. Check sorting, per-file edits after restart, updated limits, skipped invalid files and return to Custom when the selected file disappears. Check host overrides and that successful selection ends temporary flight and noclip.

Cycle all six presets and check that the host forces Follow for each, then switch to Custom and verify the old policy returns. Test UV recharge against a timed baseline and verify that a battery pickup still adds the native amount. With a boss outside the world route radius, check both a crossing path and a path entirely outside the radius.

Check the selector, reset, export, refresh and open-folder actions. Edit personal settings, environment and individual room rules in two profiles. Restart and verify both profiles, including keys omitted from the preset definition. Reset one profile and verify the selection and other profiles remain intact.

## Flight and noclip

Run the offline suite for local control, mode combinations, trip interruption, input, safe exit and room rules. In a private desktop session, enable each permission and confirm that guests remain grounded until they start a mode themselves. Toggle with both the menu and hotkeys. Revoke permissions separately and check that restoring them does not reactivate either mode. Compare 1× flight with steady forward walking on level ground. Check a locked door, steps, a low ceiling, a thick wall, a moving door and an open drop. Turn F7 off inside a wall and test F8 after moving over a void. Verify that a previously safe location cannot be reused after it becomes blocked. Check menu hover, grabs, crawling, realm changes, a new round and the host disabling both modes mid-flight. Confirm that the other player sees the same motion and note any position corrections.

## Network recovery

- [x] Exercise all 15 progress subscriptions. With separate obstacle and minion subscribers, check the inactive group’s heartbeat rate and the immediate first update.
- [x] Simulate clock wrap, skew, a one-second in-order delay, partial snapshots, stale samples, a missing clock, recovery, a confirmed UV stop and a second hit. Check simultaneous active and idle AI tasks and interrupted transitions between local and remote progress. A stagger or knockout must invalidate the old chase, even if the target recovers before a fresh report.
- [x] Reproduce the empty-hand pickup lock with a stored pig. Verify that an authenticated matching hand can recover after five seconds. Reject premature and foreign evidence. Preserve a stowed offering if the incoming kit was already used.
- [x] Repeat a slot selection with the same inventory revision. Deliver an expired approval and a duplicate approval, lose the final inventory result and leave a full interaction icon on screen. Check that only the current action changes the hand.
- [x] Use an item before Bolt replicates the new hand. Confirm only the approved switch and check that the old hand is stored once. Reject duplicate and unrelated receipts. Retry missing capacity settings independently of hand requests and preserve native pickup while the clock is unavailable.
- [x] Expire a protection grant mid-knockout and deliver an older grant after an opt-out. Delay a self-revive start, retry it, submit an early finish and verify a single revival. Keep the current kit when a stale start arrives. Restore the hand if the server changes.
- [x] Interrupt sharing and reconnect. Preserve the owner’s marker, keep private markers private and clear markers on a room change. Subtract transit time from marker lifetimes and reject late updates.
- [ ] On two matching clients, store an offering, quickly use or drop a picked-up item, then retrieve the offering while empty-handed. Repeat with network delay. Check both players’ inventories and count world drops before and after a five-second retry.

## Damage immunity

- [x] Exercise all eight combinations of accumulated damage, instant knockout and slowdown immunity. Check owner validation, host restrictions, cancellation and expiry with no backpack.
- [ ] Compare movement speed on the same poison hit with only non-instant immunity enabled, then with slowdown immunity too. Verify hit reactions and recovery. Test host and guest separately with a chasing boss, a hiding spot, a Manor lump, a lethal trigger and both explosion ranges. Confirm that the other player remains vulnerable.

## Scene camera checks

- [x] Use the active crawl ability and knockout input lock independently. Render the execution and downed cameras in one frame and check both possible ending policies before the actor is assigned.
- [ ] In the Slaughterhouse, compare the F5 and SceneFX entries by camera ID during a solo defeat and a co-op carry, then verify stationary crawl and revival.

- [x] Overlap knockout, injury and crawling with grab and execution shots. Check restoration on return to gameplay and after revival.

- [x] Check all four tone controls at 100% on a synthetic wall, silhouette, noisy shadows and uniform patches. Probe both exposure sampling distances and check repeatability after a lighting change.
- [ ] Inspect a moving beam against tile and dark wood in game. Check grain, edge halos, texture and GPU frame time.

- [x] Simulate black clipping between tone passes. Check that near-black patches remain distinguishable with shadow lift, pure black stays black and midtones remain stable.

- [x] Run the bundled D3D11 shader on a tiled white wall at 0%, 100% and 200% with simulated exposure gain and clipping. Check dark and white HUD samples.
- [ ] Compare the flashlight spot on white tiles in the Slaughterhouse with native grading enabled at each strength.

- [x] Simulate seven independent volume switches, unresolved endings, injury, knockout, crawling, fade, radial blur, shared profiles and interrupted rendering.
- [ ] In game, check the first frames of intro, grab and both ending cuts, damage, revival and purgatory transitions with scene effects disabled. Verify HUD and independent radial blur.

- [x] Simulate detached character, intro, scare, ending and replacement cameras. Check all four tone values and command buffer cleanup. Exclude UI, preview, menu, reflections and unrelated scenes.
- [ ] Compare actual intro, execution, victory and defeat shots on each map. Check the first frame after each cut, returning to the lobby, the Manor mirror, wardrobe and VRM previews, and overlay text.

## Offline checks

- [x] All seven highlight modes vary independently across 2,187 combinations. Turning off outlines still allows HUD discovery.
- [x] Distinguish offerings from supplies and avoid duplicate marks from controllers, metadata and extra meshes. Check loose heads, headless dolls and complete dolls.
- [x] Simulate independent guest door permission and locked feedback, excluded lockboxes, unchanged shared locks, separate solo and host multipliers, guest exclusion, stopped agents and restoration of native speed fields.
- [x] Test the four indicator modes, unobstructed rear targets, uncertain fixtures, full walls, the 0.29/0.30 s boundary, and visibility recovery.
- [x] Check the 10 m and 5 m transitions, vertical threshold, wrap across north, priority and grouped counts.
- [x] Check all five strokes of the inverted pentagram, its continuous outer circle and its shared use on the compass and radar. Sample a full drip cycle, both rear edges, adjacent rows, and shared distance thresholds for the automatic alerts.
- [x] Check the 5 m and 20 m radial positions in a 20 m radar, compass warning effects, north-up rotation and cleanup.
- [x] Compare the complete compass and center warning groups at the 5 m and 10 m boundaries. Switch targets, enter cover, down or detach the teammate, test sight independently from pursuit, and keep normal proximity alerts.
- [x] Exercise active boss tasks, minion exclusion, special map actions, incomplete paths, circle clipping and route orientation at 360 headings. Suppress stale data during path recalculation.
- [x] Simulate 40 consecutive chase replans with changing corners. Check target children, previous destinations, stale paths and live ground mesh lengths.
- [x] Simulate 0×, 0.1× and normal movement for animation-driven characters, path agents and ghosts. Check the host boundary and unchanged ground gravity. Check all 31 positions from 0× through 3×.
- [x] Check active pursuit callbacks without a stack entry, delayed task endings, expiry, UV exposure, partial focus, lost target, reacquisition, stagger, calm, missing floor, missed camera and resumed drawing. Confirm that collecting diagnostics does not issue additional path queries.
- [x] Simulate native pickup, switching, consumption, drop, failed drop, knockout and capacity reduction with one pig, five gasoline cans and five bones. Check that the held copy is counted once.
- [x] Simulate stacked pickups at eye level, above a ledge and on the floor with an empty hand. Check automatic selection locally and in the guest snapshot. Reject blocked, disabled, distant and duplicate pickups without changing the hand.
- [x] Simulate repeated identical animals, exchanging eggs, full stacks, fixed numbered cells, manual storage, optional swap drops and rollback, empty hands, remote selection replay, interrupted pickups, failed drops, early revival and disconnection.
- [x] Test the ten-slot HUD at 1280 and 1920 canvas widths, digit zero, wheel wraparound, emotes, voting, menu closure, transformed books and clean eggs. Keep the original hand fixed, count only stored items in the backpack, verify the 1:4 slot area and reset the radar to the upper right.
- [x] Simulate lost receipts, duplicate starts, early completion, late cancellation, timeout, restoration of the prior hand, one medkit drop, native rescue rates and inventory retention through knockout.
- [x] Exercise owner-only inventory delivery, invalid controllers, duplicate pickups, stale selections, interrupted actions, limits, disconnect, self-revival and the order of native hand and inventory updates.
- [x] Test obstacle-only subscription, owner and guest timers, simultaneous restraint and obstacle smoothing, host HUD disabled, packet loss, room changes, missing host mod and disconnect.
- [x] Simulate middle mouse placement, UI blocking, wall visibility, separate compass and radar switches, replacement, cancellation, expiry, targeted sharing, invalid packets, loss and room changes.
- [x] Simulate moving player and monster pins, expiry on both peers, death, repeated clicks after movement and fixed prop positions.
- [ ] Verify first-person and F5 aim, nearby obstacles and two-way pings with a second client in a private room.
- [x] Simulate UV interpolation, interruption and reset. Test injury recovery in both directions with stale replicated damage, reordered packets, loss, zero and unsubscribe.
- [ ] In a same-build room, swap host and guest. Compare continuous UV on both screens and watch injury rings clear during recovery while the original damage field stays unchanged.
- [x] Simulate simultaneous progress, compass-only and full radar subscriptions. Verify targeted delivery, permission changes, invalid packets, host loss, expiry and an unmodded peer.
- [x] Reverse monster depth and discovery order and restore the progress layer below HUD siblings.
- [x] Verify that native prompts and the fading offering banner leave compass, radar, central warning and ring positions unchanged. Check sorting above native UI and below navigation for rings.
- [x] Keep boss hints, calming progress and minion burn rings on their projected bodies across overlapping targets, draw order changes, camera movement, screen edges and an active native prompt.
- [x] Receive a scene-only chase as a guest with all other indicators off. Retain elevation, follow local movement between snapshots, and clear an expired path. Check range and visibility limits and independent local width and opacity.
- [x] Check split and sloping surfaces, eight risers in both directions, overlapping floor colliders, a missing floor, a full ray buffer, sharp turns, sample limits, camera selection and cleanup after an interrupted render.
- [x] Run the [world route GPU checks](shader/README.md#world-routes) in Unity 2022.3.22f1 on Windows. Verify arrow spacing, direction, speed on long and short segments, dashed lines, clipping and both depth modes. Render a separate two-level staircase scene in both directions.
- [x] Check transparent brush edges, cached symbol masks, live prompt text weight, narrow layouts and separate switches for ticks, headings, degrees and range rings.
- [x] Turn through 360° in one-degree steps at each corner with the smallest, default and largest radar. Check that the range and all four direction labels stay on screen and do not intersect.
- [x] Check the six rule categories against the main menu, including nested indicator groups. Verify that Match host and Disable all preserve guest outline widths.
- [x] Test same-build host and guest rules, invalid values, master changes, caps, solo play and reconnects. Keep personal choices intact.
- [x] Verify menu color drafts, cancellation, language changes and read-only limit rows in the menu test project.

## In DEVOUR

Leave these unchecked until they have been observed in the game.

- [ ] In Farmhouse try the basement stairs with no key and the locked back door before the scripted break. Repeat as a guest with an unmodified host. Verify remote visibility, closing and reopening, and subsequent story triggers.
- [ ] Compare timed runs at 0.5×, 1× and 2× on the same path for a boss, demon, spider and ghost. Check a pursuit and a stun, then repeat with an unmodified guest.

- [ ] In the Slaughterhouse, let Nathan pursue you before and after brief UV exposure, then break line of sight and allow him to reacquire you. Compare `[Pursuit]` events in `BepInEx/LogOutput.log` with the UTC times in `Player.log`. Check each episode's native task, intent, UV, focus, ability data, path, camera submission and sampled points in view. A queued command does not establish that pixels were visible.
- [ ] With matching builds on both peers, collect two animals of the same type. Use one, retrieve the other from an empty hand, then get knocked down carrying more offerings. Count the native hand and each stored copy separately on the ground.
- [ ] Carry a pig, gasoline and bones. Change slots in both directions, use one can, drop a bone and check the fixed native hand, use binding and all three small icons and quantities. Verify that only the native hand shows the equipped copy. Check the upper-right radar, move it to the upper left and reset it. Repeat with V, during a vote and after being knocked down.
- [ ] On two matching clients, compare self-revive with reviving a teammate with the same perks. Cancel with a full backpack and an offering in hand. Verify a single dropped kit, restored offering metadata and no repeat progress. Repeat with a competing rescuer and a team wipe.
- [ ] With instant immunity, let each boss reach the protected player. Verify that another player can draw aggro and UV can stagger the boss when eligible.
- [ ] At the Farmhouse, carry hay, switch to another item and pick up more hay from a bale while standing beside it. Check the held item, backpack slots, both quantities and the previous item's state. Repeat from the ground, behind solid cover and as a guest.
- [ ] With the same build on both peers, try picking up an unfed goat, rat and pig as host and guest. Toggle pickup without bait independently of flight prevention. Confirm that disabling the option restores normal requirements and that story locks, cleansing, interaction range and full inventories still block pickup.
- [ ] Check that wild animals still wander and approach bait, but no longer flee from players. Enable the option mid-flight and verify that retreat ends. Without a taming perk, manually drop a goat, rat and pig on their respective maps. Confirm each stays put without becoming immediately catchable. Leave distant bait, then put the correct bait within 1 m in clear view. Verify native eating, single consumption, the normal pickup window, and release on toggle-off. Repeat with a guest dropping the animal and with the original taming perk active.
- [ ] Store each map's offering, switch twice, and verify its symbol, identity, state, timing and ritual outcome against an uninterrupted pickup. Check that bait on the ground still attracts animals after a drop.
- [ ] With two matching clients, check late join, quick switches during pickup, host limits, changing the guest limit, one dropped connection and a host without the mod. Verify that no supply disappears or duplicates.

- [ ] Enable only World routes. Check full and partial cover in both display modes, separate floors, real stair edges, low overhangs and moving platforms. Check that the route stays on the correct floor in first and third person.
- [ ] Compare chase direction to the moving boss at a turn and when stopping, staggering, calming or using a special link. Check the search destination. Verify that minions never leave a line.
- [ ] In a private session, disable the host's own overlays. With only guest world routes enabled, change targets and range limits, then interrupt updates. Verify that guest routes expire, no stale line survives a map change, and personal styling is unchanged. Measure ground probes and frame times with and without the effect.

| Map | Cases to exercise |
| --- | --- |
| Farmhouse | Goat pickup, pen bars, the basement stairs and a solid floor |
| Asylum | Rat pickup, upstairs teammates, wheelchairs and partial doorways |
| Inn | Clean and dirty eggs, petals, Zara changing form and screens |
| Town | Loose and stolen ritual books, ghosts, boss LOD switches and window frames |
| Slaughterhouse | Pigs, bones, boars, hanging bodies, grates and the execution camera |
| Manor | Wandering and cleaned heads, crows, upper rooms and narrow landings |
| Carnival | Headless and assembled dolls, loose heads, head attachment, cake and mirrors |

- [ ] Compare 16:9, 16:10 and ultrawide at different UI scales. Check text, direction labels, screen edges, the flashlight meter and action rings. Test keyboard input in the color editor and gamepad focus on return.
- [ ] With the radar off, walk towards a boss at 10 m and 5 m. Turn around and check both rear edges. Cross a 2.4 m height difference, then put a floor between you. Check alerts again with Through walls. Repeat in first person and with F5.
- [ ] On each map, compare the active boss chase, stagger, search and wander transitions with the compass, central copy and radar. Check corners, doors, shortcuts, special movement, hiding places, the red pulse and destination circle.
- [ ] In a private room, switch the chase between host and guest. Confirm names and reticles on both clients. Disable the host's own radar, change allowed cues, then repeat without the host mod. Check the independent action progress display.
- [ ] Against bright and dark backgrounds, check the 5 m warning with the eye and height cues visible. Watch for drips covering the range, another target or an arrow. Verify that the inverted pentagram is legible beside the four-pointed collectable at both ends of the range.
- [ ] Verify a fence or hanging body favors visibility. Add a wall behind it. Move back into view before and after 0.3 s. Record extra or missing markers with map, position, target and display mode.
- [ ] Turn off the compass and enable radar. Turn east and compare an eastern target in both orientations. Test all four corners, ranges, height thresholds, color edits and resets. Check that no warning art appears.
- [ ] Watch moving targets, death, respawn, pickup, drop, carry, knockouts, emotes, cinematics, return to lobby and repeated map changes. Repeat with VRM replacements. Verify the original interaction prompt and action progress still work.
- [ ] Aim UV at several moving monsters at once. Check the center of each ring against its own body as targets cross, approach the reticle or reach a screen edge. Repeat in first person and F5 view.
- [ ] In a private session with two matching installations, join late with 50 m Through walls, cap at 20 m Clear line of sight, then select 10 m Visible on screen. Check a tighter cap, removal, master change and rejoin. Confirm colors, position and the saved guest values stay local.
- [ ] On one reproducible route, compare both displays off, compass only and both on. Record frame-time percentiles, allocations per frame and ray counts in dense item groups and multi-enemy encounters. Measure the first activation separately from steady state.
- [ ] Compare walking distance at 1×, 0.1× and 0× during an uninterrupted chase. Check the corresponding [MatchSpeed] driver and multiplier in the host log.
