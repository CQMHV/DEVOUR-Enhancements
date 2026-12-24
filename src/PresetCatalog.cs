// SPDX-License-Identifier: AGPL-3.0-only
using static Devour.Enhancements.Settings.PresetValue;

namespace Devour.Enhancements;

internal sealed partial class Settings
{
    internal static BuiltIn[] CreateCatalog()
    {
        var catalog = new BuiltIn[]
        {
            new("Harmless", "preset.harmless", new Dictionary<Key, PresetValue>()),
            new("Easy", "preset.easy", new Dictionary<Key, PresetValue>()),
            new("NormalDifficulty", "preset.normal", new Dictionary<Key, PresetValue>()),
            new("HardDifficulty", "preset.hard", new Dictionary<Key, PresetValue>()),
            new("NightmareDifficulty", "preset.nightmare", new Dictionary<Key, PresetValue>()),
            new("EndOfDaysDifficulty", "preset.endOfDays", new Dictionary<Key, PresetValue>())
        };

        void OptionRow(Key key, params PresetValue[] rules)
        {
            if (rules.Length != catalog.Length) throw new ArgumentException(key.ToString());
            for (int i = 0; i < rules.Length; i++) catalog[i].Values.Add(key, rules[i]);
        }

        void LocalRow(string section, string key, params PresetValue[] rules)
        {
            if (rules.Length != catalog.Length) throw new ArgumentException(key);
            for (int i = 0; i < rules.Length; i++) catalog[i].Extras.Add((section, key), rules[i]);
        }

        // Harmless, Easy, Normal, Hard, Nightmare, End of Days. Missing bounds use the control limits.

        OptionRow(Key.ShadowLift, Adjustable(100), Adjustable(100), Adjustable(100), Clamped(75, 0, 100), Clamped(25, 0, 50), Fixed(0));
        OptionRow(Key.HighlightCompression, Adjustable(100), Adjustable(100), Adjustable(100), Clamped(75, 0, 100), Clamped(25, 0, 50), Fixed(0));
        OptionRow(Key.LocalAdaptation, Adjustable(100), Adjustable(100), Adjustable(100), Clamped(75, 0, 100), Clamped(25, 0, 50), Fixed(0));
        OptionRow(Key.DetailProtection, Adjustable(100), Adjustable(100), Adjustable(100), Clamped(75, 0, 100), Clamped(25, 0, 50), Fixed(0));

        OptionRow(Key.Grain, Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Fixed(0), Fixed(0));
        OptionRow(Key.Aberration, Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Fixed(0), Fixed(0));
        OptionRow(Key.Depth, Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Fixed(0), Fixed(0));
        OptionRow(Key.Distortion, Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Fixed(0), Fixed(0));
        OptionRow(Key.Vignette, Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Fixed(0), Fixed(0));
        OptionRow(Key.Bloom, Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Fixed(0), Fixed(0));
        OptionRow(Key.RadialBlur, Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Fixed(0), Fixed(0));

        LocalRow("DisablePostProcessing", "Gameplay", Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Fixed(0), Fixed(0));
        LocalRow("DisablePostProcessing", "Intro", Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Fixed(0), Fixed(0));
        LocalRow("DisablePostProcessing", "Attack", Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Fixed(0), Fixed(0));
        LocalRow("DisablePostProcessing", "Downed", Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Fixed(0), Fixed(0));
        LocalRow("DisablePostProcessing", "Victory", Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Fixed(0), Fixed(0));
        LocalRow("DisablePostProcessing", "Defeat", Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Fixed(0), Fixed(0));
        LocalRow("DisablePostProcessing", "Otherworld", Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Fixed(0), Fixed(0));

        OptionRow(Key.Brightness, Adjustable(0.8f), Adjustable(0.9f), Adjustable(0.8f), Clamped(0.8f, null, 1), Clamped(0.8f, null, 1), Fixed(0.8f));
        OptionRow(Key.Range, Adjustable(4), Adjustable(10), Adjustable(4), Clamped(4, null, 10), Clamped(2, null, 2), Fixed(1));
        OptionRow(Key.Angle, Adjustable(1.5f), Adjustable(6), Adjustable(1.5f), Clamped(1.5f, null, 6), Clamped(1.2f, null, 1.2f), Fixed(1));
        OptionRow(Key.UV, Adjustable(2.5f), Adjustable(2.5f), Adjustable(2.5f), Clamped(2.5f, null, 2.5f), Clamped(2, null, 2), Fixed(1));
        OptionRow(Key.Drain, Clamped(0.5f, 0.1f, 2), Fixed(0.25f), Fixed(0.75f), Fixed(1), Fixed(1.25f), Fixed(1.75f));
        OptionRow(Key.Recharge, Clamped(2, 0.5f, 3), Fixed(3), Fixed(1.5f), Fixed(1), Fixed(0.8f), Fixed(0.6f));

        OptionRow(Key.Bosses, Adjustable(1), Adjustable(2), Clamped(1, null, 1), Clamped(0, null, 1), Fixed(0), Fixed(0));
        OptionRow(Key.Minions, Adjustable(1), Adjustable(2), Clamped(1, null, 1), Clamped(0, null, 1), Fixed(0), Fixed(0));
        OptionRow(Key.Teammates, Adjustable(1), Adjustable(2), Clamped(1, null, 1), Clamped(0, null, 1), Fixed(0), Fixed(0));
        OptionRow(Key.Offerings, Adjustable(1), Adjustable(2), Clamped(1, null, 1), Clamped(0, null, 1), Fixed(0), Fixed(0));
        OptionRow(Key.Keys, Adjustable(1), Adjustable(2), Clamped(1, null, 1), Clamped(0, null, 1), Fixed(0), Fixed(0));
        OptionRow(Key.Items, Adjustable(1), Adjustable(2), Clamped(1, null, 1), Clamped(0, null, 1), Fixed(0), Fixed(0));
        OptionRow(Key.Collectables, Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Fixed(0));

        OptionRow(Key.CompassBosses, Adjustable(2), Adjustable(3), Clamped(3, null, 3), Clamped(3, null, 3), Clamped(2, null, 2), Fixed(1));
        OptionRow(Key.CompassMinions, Adjustable(2), Adjustable(3), Clamped(3, null, 3), Clamped(2, null, 2), Clamped(2, null, 2), Fixed(0));
        OptionRow(Key.CompassTeammates, Adjustable(2), Adjustable(3), Clamped(3, null, 3), Clamped(3, null, 3), Clamped(3, null, 3), Fixed(2));
        OptionRow(Key.CompassOfferings, Adjustable(1), Adjustable(3), Clamped(2, null, 2), Clamped(2, null, 2), Clamped(1, null, 1), Fixed(0));
        OptionRow(Key.CompassKeys, Adjustable(1), Adjustable(3), Clamped(2, null, 2), Clamped(1, null, 1), Fixed(0), Fixed(0));
        OptionRow(Key.CompassItems, Adjustable(1), Adjustable(3), Clamped(2, null, 2), Clamped(1, null, 1), Fixed(0), Fixed(0));
        OptionRow(Key.CompassCollectables, Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Fixed(0));

        OptionRow(Key.RadarBosses, Adjustable(2), Adjustable(3), Clamped(3, null, 3), Clamped(2, null, 2), Clamped(2, null, 2), Fixed(1));
        OptionRow(Key.RadarMinions, Adjustable(2), Adjustable(3), Clamped(2, null, 2), Clamped(2, null, 2), Clamped(1, null, 1), Fixed(0));
        OptionRow(Key.RadarTeammates, Adjustable(2), Adjustable(3), Clamped(3, null, 3), Clamped(3, null, 3), Clamped(3, null, 3), Fixed(1));
        OptionRow(Key.RadarOfferings, Adjustable(1), Adjustable(3), Clamped(2, null, 2), Clamped(2, null, 2), Clamped(1, null, 1), Fixed(0));
        OptionRow(Key.RadarKeys, Adjustable(1), Adjustable(3), Clamped(2, null, 2), Clamped(1, null, 1), Fixed(0), Fixed(0));
        OptionRow(Key.RadarItems, Adjustable(1), Adjustable(3), Clamped(2, null, 2), Clamped(1, null, 1), Fixed(0), Fixed(0));
        OptionRow(Key.RadarCollectables, Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Fixed(0));

        OptionRow(Key.HighlightDistance, Clamped(100, 20, 100), Adjustable(40), Clamped(50, 20, 60), Clamped(50, 20, 50), Clamped(35, 10, 35), Fixed(20));
        OptionRow(Key.BossOutlineWidth, Adjustable(6), Adjustable(6), Adjustable(6), Adjustable(6), Adjustable(6), Fixed(6));
        OptionRow(Key.MinionOutlineWidth, Adjustable(5), Adjustable(5), Adjustable(5), Adjustable(5), Adjustable(5), Fixed(5));
        OptionRow(Key.TeammateOutlineWidth, Adjustable(3), Adjustable(3), Adjustable(3), Adjustable(3), Adjustable(3), Fixed(3));

        LocalRow("IndicatorColors", "Bosses", Adjustable(0xFF3030), Adjustable(0xFF3030), Adjustable(0xFF3030), Adjustable(0xFF3030), Adjustable(0xFF3030), Fixed(0xFF3030));
        LocalRow("IndicatorColors", "Minions", Adjustable(0xFF8C20), Adjustable(0xFF8C20), Adjustable(0xFF8C20), Adjustable(0xFF8C20), Adjustable(0xFF8C20), Fixed(0xFF8C20));
        LocalRow("IndicatorColors", "Teammates", Adjustable(0x40E0FF), Adjustable(0x40E0FF), Adjustable(0x40E0FF), Adjustable(0x40E0FF), Adjustable(0x40E0FF), Fixed(0x40E0FF));
        LocalRow("IndicatorColors", "Offerings", Adjustable(0xD080FF), Adjustable(0xD080FF), Adjustable(0xD080FF), Adjustable(0xD080FF), Adjustable(0xD080FF), Fixed(0xD080FF));
        LocalRow("IndicatorColors", "Keys", Adjustable(0xFFD040), Adjustable(0xFFD040), Adjustable(0xFFD040), Adjustable(0xFFD040), Adjustable(0xFFD040), Fixed(0xFFD040));
        LocalRow("IndicatorColors", "Items", Adjustable(0xFFFFFF), Adjustable(0xFFFFFF), Adjustable(0xFFFFFF), Adjustable(0xFFFFFF), Adjustable(0xFFFFFF), Fixed(0xFFFFFF));
        LocalRow("IndicatorColors", "Collectables", Adjustable(0x60FF80), Adjustable(0x60FF80), Adjustable(0x60FF80), Adjustable(0x60FF80), Adjustable(0x60FF80), Fixed(0x60FF80));

        OptionRow(Key.Compass, Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(0), Fixed(0));
        OptionRow(Key.CompassDistance, Clamped(60, 20, 100), Adjustable(60), Clamped(60, null, 60), Clamped(60, null, 60), Clamped(40, null, 40), Fixed(25));
        LocalRow("Compass", "HeightThreshold", Clamped(2.4f, 1.2f, 3.6f), Adjustable(2.4f), Adjustable(2.4f), Adjustable(2.4f), Clamped(3, 3, null), Fixed(3.6f));
        LocalRow("Compass", "Ticks", Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Fixed(1));
        LocalRow("Compass", "Directions", Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Fixed(1));
        LocalRow("Compass", "Degrees", Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Fixed(1));
        LocalRow("Compass", "Rear", Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Fixed(1));
        LocalRow("Compass", "Distances", Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0), Fixed(0), Fixed(0));
        LocalRow("Compass", "Scale", Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(0), Fixed(0));
        LocalRow("Compass", "Fade", Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(0), Fixed(0));

        OptionRow(Key.Radar, Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(0), Adjustable(0), Fixed(0));
        OptionRow(Key.RadarDistance, Clamped(100, 20, 100), Adjustable(100), Clamped(75, null, 75), Clamped(65, null, 65), Clamped(45, null, 45), Fixed(30));
        LocalRow("Radar", "MapRadius", Clamped(60, 20, 100), Adjustable(60), Clamped(60, null, 60), Clamped(60, null, 60), Clamped(40, null, 40), Fixed(25));
        LocalRow("Radar", "HeightThreshold", Clamped(2.4f, 1.2f, 3.6f), Adjustable(2.4f), Adjustable(2.4f), Adjustable(2.4f), Clamped(3, 3, null), Fixed(3.6f));
        LocalRow("Radar", "Position", Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Fixed(1));
        LocalRow("Radar", "NorthUp", Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Fixed(0));
        LocalRow("Radar", "ScalePercent", Adjustable(100), Adjustable(100), Adjustable(100), Adjustable(100), Adjustable(100), Fixed(100));
        LocalRow("Radar", "Opacity", Clamped(85, 50, 100), Adjustable(85), Adjustable(85), Adjustable(85), Adjustable(85), Fixed(85));
        LocalRow("Radar", "Dots", Adjustable(0), Adjustable(0), Adjustable(1), Adjustable(1), Adjustable(1), Fixed(1));
        LocalRow("Radar", "Directions", Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Fixed(1));
        LocalRow("Radar", "Rings", Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(0), Fixed(0));
        LocalRow("Radar", "Distances", Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0), Fixed(0), Fixed(0));
        OptionRow(Key.RadarPursuitRoute, Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0), Fixed(0));
        OptionRow(Key.RadarWanderRoute, Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0), Fixed(0), Fixed(0));
        OptionRow(Key.RadarSearchPoint, Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0), Fixed(0));

        LocalRow("Danger", "WarningRange", Clamped(10, 10, 30), Adjustable(10), Adjustable(10), Adjustable(10), Adjustable(10), Fixed(10));
        LocalRow("Danger", "BloodRange", Clamped(5, 5, 15), Adjustable(5), Adjustable(5), Adjustable(5), Adjustable(5), Fixed(5));

        OptionRow(Key.SceneMode, Adjustable(1), Adjustable(2), Fixed(1), Fixed(0), Fixed(0), Fixed(0));
        OptionRow(Key.SceneDistance, Clamped(100, 20, 100), Adjustable(100), Clamped(75, null, 75), Clamped(65, null, 65), Clamped(45, null, 45), Fixed(30));
        OptionRow(Key.ScenePursuitRoute, Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0), Fixed(0), Fixed(0));
        OptionRow(Key.SceneWanderRoute, Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0), Fixed(0), Fixed(0));
        OptionRow(Key.SceneSearchPoint, Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0), Fixed(0), Fixed(0));
        OptionRow(Key.SceneArrows, Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0), Fixed(0));
        OptionRow(Key.ScenePulse, Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0));
        LocalRow("SceneRoutes", "Width", Adjustable(0.08f), Adjustable(0.08f), Adjustable(0.08f), Adjustable(0.08f), Adjustable(0.08f), Fixed(0.08f));
        LocalRow("SceneRoutes", "Opacity", Clamped(70, 40, 100), Adjustable(70), Adjustable(70), Adjustable(70), Adjustable(70), Fixed(70));
        LocalRow("SceneRoutes", "WanderOpacity", Clamped(40, 40, 100), Adjustable(40), Adjustable(40), Adjustable(40), Adjustable(40), Fixed(40));

        LocalRow("Pings", "Enabled", Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0), Fixed(0));
        LocalRow("Pings", "Shared", Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0), Fixed(0), Fixed(0));
        LocalRow("Pings", "DurationSeconds", Adjustable(15), Adjustable(15), Adjustable(15), Clamped(15, null, 120), Clamped(15, null, 40), Fixed(15));
        LocalRow("Pings", "ThroughWalls", Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0), Fixed(0), Fixed(0));
        LocalRow("Pings", "Compass", Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0));
        LocalRow("Pings", "Radar", Adjustable(1), Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0), Fixed(0));

        OptionRow(Key.SelfProgress, Fixed(1), Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0), Fixed(0));
        OptionRow(Key.TeammateProgress, Fixed(1), Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0), Fixed(0));
        OptionRow(Key.BossProgress, Fixed(1), Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0), Fixed(0));
        OptionRow(Key.MinionProgress, Fixed(1), Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0), Fixed(0));
        OptionRow(Key.ObstacleProgress, Fixed(1), Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0), Fixed(0));
        OptionRow(Key.CalmHint, Fixed(2), Adjustable(2), Adjustable(2), Clamped(1, null, 1), Fixed(0), Fixed(0));

        OptionRow(Key.StandingWalk, Adjustable(1.1f), Adjustable(1.2f), Clamped(1.2f, null, 1.2f), Clamped(1, null, 1), Clamped(1, null, 1), Fixed(0.9f));
        OptionRow(Key.StandingSprint, Adjustable(2.5f), Adjustable(4), Clamped(3.4f, null, 3.6f), Clamped(2.8f, null, 3), Clamped(2.1f, null, 2.2f), Fixed(2));
        OptionRow(Key.Crouch, Adjustable(1.1f), Adjustable(1.2f), Clamped(1.1f, null, 1.1f), Clamped(1, null, 1), Clamped(1, null, 1), Fixed(0.9f));
        OptionRow(Key.CrouchSprint, Adjustable(2.5f), Adjustable(4), Clamped(3, null, 3.2f), Clamped(2.2f, null, 2.4f), Clamped(1.2f, null, 1.5f), Fixed(1.1f));
        OptionRow(Key.VentSpeed, Adjustable(1.1f), Adjustable(1.2f), Clamped(1.1f, null, 1.1f), Clamped(1, null, 1), Clamped(1, null, 1), Fixed(0.9f));
        OptionRow(Key.VentSprint, Adjustable(2.5f), Adjustable(4), Clamped(2.2f, null, 2.4f), Clamped(1.8f, null, 2), Clamped(1, null, 1.2f), Fixed(1));
        OptionRow(Key.CrawlSpeed, Adjustable(1.5f), Adjustable(2), Clamped(1.2f, null, 1.5f), Clamped(1, null, 1.2f), Clamped(1, null, 1), Fixed(0.8f));
        OptionRow(Key.CrawlSprint, Adjustable(2.5f), Adjustable(4), Clamped(2.4f, null, 2.5f), Clamped(2, null, 2.2f), Clamped(1.5f, null, 1.6f), Fixed(1.2f));
        OptionRow(Key.Air, Adjustable(2), Adjustable(2.5f), Clamped(2.2f, null, 2.5f), Clamped(1.8f, null, 2), Clamped(1.2f, null, 1.2f), Fixed(1));
        OptionRow(Key.Jump, Adjustable(1.1f), Adjustable(2.5f), Clamped(2, null, 2.2f), Clamped(1.6f, null, 1.8f), Clamped(1, null, 1.2f), Fixed(1));

        OptionRow(Key.Flight, Fixed(0), Fixed(0), Fixed(0), Fixed(0), Fixed(0), Fixed(0));
        OptionRow(Key.NoClip, Fixed(0), Fixed(0), Fixed(0), Fixed(0), Fixed(0), Fixed(0));
        OptionRow(Key.FlySpeed, Fixed(1), Fixed(1), Fixed(1), Fixed(1), Fixed(1), Fixed(1));
        OptionRow(Key.FlySprint, Fixed(2), Fixed(2), Fixed(2), Fixed(2), Fixed(2), Fixed(2));
        OptionRow(Key.FlyVertical, Fixed(1), Fixed(1), Fixed(1), Fixed(1), Fixed(1), Fixed(1));
        OptionRow(Key.FlyLook, Fixed(0), Fixed(0), Fixed(0), Fixed(0), Fixed(0), Fixed(0));

        OptionRow(Key.NonInstantImmunity, Fixed(1), Adjustable(1), Fixed(0), Fixed(0), Fixed(0), Fixed(0));
        OptionRow(Key.InstantImmunity, Fixed(1), Fixed(0), Fixed(0), Fixed(0), Fixed(0), Fixed(0));
        OptionRow(Key.SlowImmunity, Fixed(0), Adjustable(1), Adjustable(1), Fixed(0), Fixed(0), Fixed(0));
        OptionRow(Key.Stack, Fixed(3), Clamped(9, 1, 9), Clamped(3, null, 3), Fixed(1), Fixed(1), Fixed(1));
        OptionRow(Key.Slots, Fixed(2), Clamped(9, 0, 9), Clamped(2, null, 2), Clamped(1, null, 1), Fixed(0), Fixed(0));
        OptionRow(Key.DropOnSwitch, Adjustable(1), Adjustable(0), Adjustable(0), Adjustable(0), Adjustable(0), Fixed(0));
        OptionRow(Key.KeepInventory, Adjustable(0), Adjustable(1), Fixed(0), Fixed(0), Fixed(0), Fixed(0));
        OptionRow(Key.Rescue, Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0), Fixed(0), Fixed(0));
        OptionRow(Key.AllUnlockedPerks, Adjustable(0), Adjustable(1), Adjustable(1), Adjustable(1), Fixed(0), Fixed(0));
        LocalRow("Survival", "UnlockDoors", Adjustable(0), Adjustable(1), Fixed(0), Fixed(0), Fixed(0), Fixed(0));

        LocalRow("Match", "BossSpeed", Adjustable(1), Clamped(0.4f, 0.4f, 0.8f), Clamped(0.8f, 0.8f, 1), Clamped(1, 1, 1.1f), Clamped(1.1f, 1.1f, 1.2f), Fixed(1.3f));
        LocalRow("Match", "MinionSpeed", Adjustable(1), Clamped(0.6f, 0.4f, 1), Clamped(0.9f, 0.9f, 1.1f), Clamped(1.1f, 1, 1.2f), Clamped(1.2f, 1.1f, 1.5f), Fixed(1.6f));
        LocalRow("Environment", "PreventOfferingEscape", Adjustable(0), Adjustable(1), Adjustable(0), Fixed(0), Fixed(0), Fixed(0));
        LocalRow("Environment", "FreeOfferingPickup", Adjustable(0), Adjustable(0), Fixed(0), Fixed(0), Fixed(0), Fixed(0));

        return catalog;
    }
}
