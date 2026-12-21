// SPDX-License-Identifier: AGPL-3.0-only
using Devour.Enhancements;
using Devour.ModSettingsMenu;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class EntityTests
{
    internal static void Run(Settings settings, Page colors, Action<bool, string> check)
    {
        string[] expected = ["#FF3030", "#FF8C20", "#40E0FF", "#D080FF", "#FFD040", "#FFFFFF", "#60FF80"];
        for (int i = 0; i < expected.Length; i++)
        {
            var key = Settings.Categories[i];
            var picker = (ColorSetting)colors.Items[i];
            check(picker.Initial.ToString() == expected[i] && picker.Current == picker.Initial, "palette " + key);
            picker.Save(new Rgb(1, 2, 3));
            check(settings.Tint(key) == new Color(1 / 255f, 2 / 255f, 3 / 255f, 1) &&
                colors.Items.Cast<ColorSetting>().Count(c => c.Current != c.Initial) == 1, "single color edit " + key);
            picker.Reset();
        }
        var mask = EntityMask.Union(default, new EntityMask().With(Key.Bosses).With(Key.Offerings),
            new EntityMask().With(Key.Minions).With(Key.Items).With(Key.Offerings));
        var targets = new EntityIndex();
        var owner = new NolanBehaviour();
        var boss = new SurvivalAzazelBehaviour();
        var other = new SurvivalAzazelBehaviour { gameObject = boss.gameObject };
        var minion = new GhostBehaviour();
        var egg = new SurvivalEggController();
        var metadata = new SurvivalInteractable { gameObject = egg.gameObject, Component = egg };
        egg.Component = metadata;
        var head = new ManorHeadController();
        var item = new SurvivalInteractable { Children = [new Outline(), new Outline()] };
        var goat = new GoatBehaviour();
        Object.Scene = [boss, other, minion, item, metadata, egg, goat, head, new SurvivalRitualBookController()];
        targets.Update(owner, mask);
        var initial = targets.Revision;
        targets.Update(owner, mask);
        check(targets.Revision == initial && targets.Actors.Count == 3 && targets.Items.Count == 4,
            "one shared discovery pass, deduplicated gameplay objects without outlines");
        check(targets.Items.Count(t => t.Kind == Key.Offerings) == 3 &&
            targets.Items.Single(t => t.Kind == Key.Items).Outlines.Count == 2, "one icon per item");
        var target = targets.Items.Single(t => t.Root == egg);
        check(target.Available(owner), "available egg");
        metadata.startingCarry = true;
        check(!target.Available(owner), "pickup immediately removes icon");
        metadata.startingCarry = false;
        check(target.Available(owner), "dropped object");
        metadata.Available = false;
        check(!target.Available(owner), "consumed/deactivated");
        var ghost = targets.Actors.Single(t => t.Kind == Key.Minions);
        EntityLife.End(minion);
        check(!ghost.Available(owner), "dying without destruction");
        EntityLife.Begin(minion);
        check(ghost.Available(owner), "respawn");
        minion.Alive = false;
        check(!ghost.Available(owner), "destroyed immediately");
        targets.Update(owner, new EntityMask().With(Key.Items));
        check(targets.Items.Count == 1 && targets.Items[0].Root == item && targets.Actors.Count == 0,
            "metadata interactables do not leak to regular items");
        var doll = new DollBehaviour();
        var looseHead = new SurvivalInteractable { Component = new DollHeadBehaviour(), Children = [new Outline()] };
        Object.Scene = [doll, looseHead, item];
        targets.Update(owner, new EntityMask().With(Key.Offerings));
        var loose = targets.Items.Single();
        var body = targets.Actors.Single();
        check(loose.Kind == Key.Offerings && loose.Root == looseHead && loose.Outlines.Count == 1 &&
            body.Root == doll && body.Kind == Key.Offerings && body.Available(owner), "Carnival loose head and headless doll are offerings");
        looseHead.interactObjectState = new() { DisableInteract = true };
        check(!loose.Available(owner), "disabled network pickup disappears before local teardown");
        looseHead.interactObjectState.DisableInteract = false;
        check(loose.Available(owner), "dropped head becomes available in place");
        looseHead.Available = false;
        check(!loose.Available(owner) && body.Available(owner) && body.Kind == Key.Offerings,
            "one offering after the head is installed");
        looseHead.Available = true;
        targets.Update(owner, new EntityMask().With(Key.Items));
        check(targets.Items.Single().Root == item && targets.Actors.Count == 0,
            "regular items never include either Carnival ritual part");
        var petals = new MeshRenderer();
        var blossom = new AmplifyOutline { Children = [petals] };
        Object.Scene = [new CollectableInteractable { Component = blossom }];
        targets.Update(owner, new EntityMask().With(Key.Collectables));
        check(targets.Items.Single().Available(owner), "visible petals");
        petals.forceRenderingOff = true;
        check(!targets.Items.Single().Available(owner), "no marker for a collected hidden petal");
        Object.Scene = [];
        targets.Update(new NolanBehaviour(), mask);
        check(targets.Items.Count == 0 && targets.Actors.Count == 0, "change owner");
    }
}
