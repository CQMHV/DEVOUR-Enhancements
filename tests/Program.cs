// SPDX-License-Identifier: AGPL-3.0-only
using Devour.LocalizationAPI;
using Devour.Enhancements;
using Devour.ModSettingsMenu;
using BepInEx.Configuration;
using Opsive.UltimateCharacterController.Camera;
using Opsive.UltimateCharacterController.Character.Abilities;
using UnityEngine;
using MotorPreset = Opsive.UltimateCharacterController.StateSystem.State;
using StateManager = Opsive.UltimateCharacterController.StateSystem.StateManager;
using UnityEngine.Rendering.PostProcessing;

int count = 0;
void Check(bool valid, string name)
{
    if (!valid) throw new Exception(name);
    count++;
}
var config = new ConfigFile();
using var settings = new Settings(config);
LocalizationApi.Report = error => throw error;
foreach (var o in Option.All)
{
    if (!o.HasRule)
    {
        Check(o.OutlineWidth && !config.Entries.ContainsKey(("HostRules", o.Key.ToString())) &&
            !config.Entries.ContainsKey(("HostValues", o.Key.ToString())), "appearance has no room policy");
        continue;
    }
    var policy = (ConfigEntry<Policy>)config.Entries[("HostRules", o.Key.ToString())];
    var domain = (AcceptableValueBase)policy.Description.AcceptableValues;
    Check(domain.IsValid(Policy.Cap) == o.Cappable && domain.IsValid(Policy.Fixed) && !domain.IsValid((Policy)19) &&
        domain.ToDescriptionString().Contains("Cap") == o.Cappable && (Policy)domain.Clamp((Policy)19) == policy.Value,
        "valid configuration rules " + o.Key);
    Check(policy.Value == Policy.Free, "fresh rule " + o.Key);
    if (o.Highlight) Check(settings.Mode(o.Key) == (o.Key == Key.Collectables ? HighlightMode.GameDefault : HighlightMode.VisibleOnly), "fresh mode " + o.Key);
}
Check(settings[Key.HighlightDistance] == 20, "fresh highlight range");
Check(Supplies.Battery(40, 36, 0, true) == 40 && Supplies.Battery(40, 36, .5f, true) == 38 &&
    Supplies.Battery(40, 45, 0, true) == 45 && Supplies.Battery(40, 36, 0, false) == 36, "drain only");
var hold = new Supplies.Hold();
for (int i = 0; i < 16; i++) Check(!hold.Advance(10, i / 4f), "hold duration");
Check(!hold.Advance(11, 4) && !hold.Advance(11, 6) && hold.Progress == 0, "changed kit or lost heartbeat");
for (int i = 1; i <= 16; i++) Check(hold.Advance(11, 6 + i / 4f) == (i == 16), "one rescue");
Check(!hold.Advance(11, 10.1f) && !hold.Advance(0, 11), "no duplicate");
Check(config.Saves == 0, "no language published yet");
using var handle = settings.Register("devour.enhancements");
var mod = SettingsMenu.Mods.Single();
var sprint = config.Entries[("Movement", "StandingSprint")];
var rangeBefore = sprint.Description.AcceptableValues;
LocalizationApi.Publish("english");
SupplyTests.Run(Check);
SupplyTests.Perks(Check);
Check(config.Saves == 1 && mod.Title.Value == "DEVOUR Enhancements" &&
    sprint.Description.Description.Contains("Standing sprint multiplier"), "batch English configuration");
settings.Set(Option.All[(int)Key.StandingSprint], 2.5f);
LocalizationApi.Publish("chinese");
Check(config.Saves == 2 && mod.Title.Value == "辅助功能" && settings[Key.StandingSprint] == 2.5f &&
    sprint.Description.Description.Contains("直立奔跑倍率") && sprint.Description.AcceptableValues == rangeBefore,
    "change language without touching settings or limits");
Check(config.Entries.Count == 276 && config.Entries.Values.All(c => !string.IsNullOrWhiteSpace(c.Description.Description)),
    "all configurations described");
Check(config.Entries[("Highlights", "HighlightDistance")].Description.Description == "高亮显示的最大距离，单位为米。",
    "distance description applies to both highlight modes");
LocalizationApi.Publish("chinese");
Check(config.Saves == 2, "same language does not write configuration");
config.SaveOnConfigSet = false;
LocalizationApi.Publish("english");
Check(config.Saves == 2 && sprint.Description.Description.Contains("Standing sprint multiplier"), "manual save honored");
mod.Reset();
Check(mod.Pages.Select(p => p.Items.Count).SequenceEqual(new[] { 8, 10, 10, 6, 6, 9, 7, 4 }), "menu sections");
var environment = mod.Pages.Single(page => page.Title.Key == "page.environment");
Check(environment.Title.Value == "Environment settings" &&
    environment.Items.Select(row => row.Label.Key).SequenceEqual(new[] { "match.boss", "match.minion", "match.preventOfferingEscape", "match.freeOfferingPickup" }) &&
    mod.Pages.Count(page => page.Title.Key == "rule.title") == 1, "environment and multiplayer rules are independent pages");
MatchTests.Run(settings, (ToggleSetting)mod.Pages[5].Items.Last(), (SliderSetting)environment.Items[0],
    (SliderSetting)environment.Items[1], (ToggleSetting)environment.Items[2], (ToggleSetting)environment.Items[3], Check);
var outlines = ((SubpageSetting)mod.Pages[3].Items[0]).Child;
var compassPage = ((SubpageSetting)mod.Pages[3].Items[1]).Child;
Page IndicatorPage(Option option)
{
    if (option.Page == 8) return ((SubpageSetting)mod.Pages[3].Items[3]).Child;
    var page = option.Page == 7 ? ((SubpageSetting)mod.Pages[3].Items[2]).Child : compassPage;
    if (option.HudMode) return page.Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.entities").Child;
    if (option.Pursuit) return page.Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.pursuit").Child;
    return page;
}
var colors = ((SubpageSetting)mod.Pages[3].Items.Last()).Child;
var routePage = mod.Pages[3].Items.OfType<SubpageSetting>().Single(s => s.Label.Key == "page.routes").Child;
var routeWidth = (SliderSetting)routePage.Items.Single(o => o.Label.Key == "route.width");
var routeOpacity = (SliderSetting)routePage.Items.Single(o => o.Label.Key == "route.opacity");
Check(routeWidth.Tick == 5 && routeWidth.Count == 17 && routeOpacity.Tick == 12 && routeOpacity.Count == 18,
    "scene width and opacity slider defaults");
routeWidth.Change(17);
routeOpacity.Change(0);
var wanderOpacity = (SliderSetting)routePage.Items.Single(o => o.Label.Key == "route.wanderOpacity");
Check(wanderOpacity.Tick == 6 && wanderOpacity.Count == 18 && settings.WanderOpacity == .4f, "independent patrol default");
wanderOpacity.Change(18);
Check(settings.WanderOpacity == 1 && settings.RouteOpacity == .1f, "patrol opacity can exceed chase opacity");
wanderOpacity.Reset();
Check(settings.WanderOpacity == .4f, "reset patrol opacity");
Check(settings.RouteWidth == .2f && settings.RouteOpacity == .1f && settings.Opacity == .85f && !settings.SceneEnabled,
    "scene style is independent of radar and does not implicitly enable routes");
routeWidth.Reset();
routeOpacity.Reset();
Check(settings.RouteWidth == .08f && settings.RouteOpacity == .7f, "world route style reset");
Check(outlines.Items.Count(it => it.Visible) == 11 && colors.Items.Count == 7, "independent outline and color pages");
void Set(Key key, float value) => settings.Set(Option.All[(int)key], value);
foreach (var key in Enum.GetValues<Key>())
{
    var o = Option.All[(int)key];
    Check(o.Key == key && settings[key] == o.Default && o.Normalize(float.NaN) == o.Default, key + " default");
    Check(o.Normalize(-100) == o.Min && o.Normalize(100) == o.Max, key + " bounds");
    Set(key, o.Max);
}
mod.Reset();
Check(Option.All.All(o => settings[o.Key] == o.Default), "reset all");
Check(!settings.AnyLight && !settings.AnyEffects && settings.AnyItems && settings.AnyActors, "default highlights only");
Set(Key.UV, 3);
Check(settings.AnyLight && !settings.AnyEffects, "UV alone activates light control");
mod.Reset();
foreach (var option in Option.All)
{
    var item = (option.Indicator ? IndicatorPage(option) : option.Page == 3 ? outlines : mod.Pages[option.Page]).Items.Single(it => it.Label.Key == option.Label);
    LocalizationApi.Publish("english");
    var english = item.Label.Value;
    LocalizationApi.Publish("chinese");
    Check(item.Label.Value != english && item.Label.Value.Length > 0, "translated label " + option.Key);
    if (option.HudMode)
    {
        var choice = (ChoiceSetting)item;
        string[] captions = ["关闭", "视野内可见", "全向无遮挡", "穿墙显示"];
        for (int i = 0; i < captions.Length; i++)
        {
            int expected = ((int)option.Default + i) % 4;
            Check(choice.Display() == captions[expected] && settings[option.Key] == expected, "indicator mode " + option.Key);
            choice.Advance();
        }
    }
    else if (option.Key == Key.SceneMode)
    {
        var choice = (ChoiceSetting)item;
        foreach (var caption in new[] { "关闭", "可见时显示", "穿墙显示" })
        {
            Check(choice.Display() == caption, "scene route mode " + caption);
            choice.Advance();
        }
        Check(settings.Routes == RouteMode.Off, "scene routes start disabled");
    }
    else if (option.Indicator && option.Toggle)
    {
        var toggle = (ToggleSetting)item;
        Check(toggle.Display() == (option.Default == 1 ? "开" : "关"), "indicator toggle " + option.Key);
        toggle.Advance();
        Check(settings[option.Key] != option.Default, "indicator switch " + option.Key);
    }
    else if (option.Highlight)
    {
        var choice = (ChoiceSetting)item;
        var entry = (ConfigEntry<HighlightMode>)config.Entries[("Highlights", option.Key + "Mode")];
        if (option.Key == Key.Collectables)
        {
            Check(choice.Display() == "跟随游戏", "collectibles follow game on a new profile");
            choice.Advance();
        }
        Check(choice.Display() == "可见时高亮" && outlines.Title.Value == "高亮显示" &&
            entry.Value == HighlightMode.VisibleOnly, "default mode " + option.Key);
        Check(choice.Display() == "可见时高亮" && entry.Value == HighlightMode.VisibleOnly &&
            settings.Highlighted(option.Key), "visible only " + option.Key);
        LocalizationApi.Publish("english");
        Check(choice.Display() == "Visible only" && entry.Value == HighlightMode.VisibleOnly &&
            outlines.Title.Value == "Highlights", "keep mode across languages " + option.Key);
        choice.Advance();
        Check(choice.Display() == "Through walls" && entry.Value == HighlightMode.ThroughWalls,
            "through walls " + option.Key);
        LocalizationApi.Publish("chinese");
        Check(choice.Display() == "穿墙高亮", "translated through walls " + option.Key);
        choice.Advance();
        Check(!settings.Highlighted(option.Key) && choice.Display() == "跟随游戏", "wrap " + option.Key);
    }
    else if (option.Key == Key.CalmHint)
    {
        var hint = (ChoiceSetting)item;
        LocalizationApi.Publish("chinese");
        Check(hint.Display() == "准星瞄准时", "aim default");
        hint.Advance();
        Check(hint.Display() == "关闭", "hint off");
        hint.Advance();
        Check(hint.Display() == "紫外线照射时", "UV only");
    }
    else if (option.Progress)
    {
        var toggle = (ToggleSetting)item;
        var entry = (ConfigEntry<bool>)config.Entries[("Progress", option.Key.ToString())];
        Check(toggle.Display() == "开" && entry.Value, "progress starts on " + option.Key);
        toggle.Advance();
        LocalizationApi.Publish("english");
        Check(!entry.Value && toggle.Display() == "Off" && mod.Pages[4].Title.Value == "Action progress",
            "progress translation and state " + option.Key);
    }
    else if (option.Toggle && option.Page == 5)
    {
        ((ToggleSetting)item).Advance();
        Check(settings.Flag(option.Key), "survival toggle");
    }
    else if (option.Toggle)
    {
        var toggle = (ToggleSetting)item;
        Check(toggle.Display() == "跟随游戏", "toggle default");
        LocalizationApi.Publish("english");
        Check(toggle.Display() == "Game default", "toggle language");
        LocalizationApi.Publish("chinese");
        toggle.Advance();
        Check(settings.Flag(option.Key) && toggle.Display() == "已禁用",
            "toggle " + option.Key);
    }
    else
    {
        var slider = (SliderSetting)item;
        string initial = option.Key switch
        {
            Key.ShadowLift or Key.HighlightCompression => "0%",
            Key.HighlightDistance or Key.CompassDistance or Key.RadarDistance or Key.SceneDistance => "20 米",
            Key.Stack => "1", Key.Slots => "0", Key.Drain => "1×",
            Key.BossOutlineWidth => "6",
            Key.MinionOutlineWidth => "5",
            Key.TeammateOutlineWidth => "3",
            Key.StandingSprint => "2×",
            _ => "1×"
        };
        bool native = !option.Distance && !option.OutlineWidth;
        if (native) initial += "（原版）";
        if (option.Key == Key.Stack) Check(slider.Display(slider.Count) == "∞", "stack endpoint");
        if (option.Key == Key.Slots) Check(slider.Display(slider.Count) == "10", "all ten number keys");
        if (option.Key == Key.Drain) Check(slider.Display(0) == "不消耗", "drain endpoint");
        if (option.Key is Key.StandingSprint or Key.CrouchSprint or Key.VentSprint or Key.CrawlSprint)
            Check(slider.Count == 90 && slider.Display(0) == (option.Key == Key.StandingSprint ? "1×" : "1×（原版）") && slider.Display(90) == "10×" &&
                option.Normalize(.5f) == 1 && option.Normalize(11) == 10, "sprint limits " + option.Key);
        Check(slider.Display(slider.Tick) == initial, "default " + option.Key);
        for (int tick = 0; tick <= slider.Count; tick++)
        {
            slider.Change(tick);
            Check(slider.Display(tick).EndsWith("（原版）") == (native && Math.Abs(settings[option.Key] - option.Default) < .00001f),
                $"original marker {option.Key} tick {tick}");
            Check(slider.Tick == tick && Math.Abs(settings[option.Key] - (option.Min + tick * option.Step)) < .00001f,
                $"round trip {option.Key} tick {tick}");
        }
    }
    Check(Option.All.All(o => o == option || settings[o.Key] == o.Default), "isolated menu edit " + option.Key);
    item.Reset();
    Check(settings[option.Key] == option.Default, "individual reset " + option.Key);
}

var progress = Option.All.Where(o => o.Progress).ToArray();
Check(progress.Length == 5 && settings.AnyProgress && mod.Pages[4].Items.OfType<ToggleSetting>().Count() == 5,
    "five independent progress toggles");
for (int bits = 0; bits < 32; bits++)
{
    for (int j = 0; j < progress.Length; j++) settings.Set(progress[j], (bits >> j) & 1);
    Check(settings.AnyProgress == (bits != 0) && settings.AnyActors && settings.AnyItems && !settings.AnyEffects &&
        Enumerable.Range(0, 5).All(j => settings.Flag(progress[j].Key) == ((bits & (1 << j)) != 0)),
        "progress independently configurable " + bits);
}
mod.Reset();
LocalizationApi.Publish("chinese");
Check(Settings.Caption("risk") == "倒地风险" && Settings.Caption("held") == "受困" &&
    Settings.Caption("burn") == "灼烧" && Settings.Caption("calm") == "镇静" &&
    Settings.Caption("break") == "破坏", "translated HUD labels");
var categories = Option.All.Where(o => o.Highlight).ToArray();
Check(categories.Length == 7 && outlines.Items.OfType<ChoiceSetting>().Count() == 7,
    "one choice per highlight category");
foreach (var category in categories) settings.Set(category, (int)HighlightMode.GameDefault);
var widths = new[] { Key.BossOutlineWidth, Key.MinionOutlineWidth, Key.TeammateOutlineWidth };
var labels = new[] { "主怪描边宽度", "小怪描边宽度", "队友描边宽度" };
for (int i = 0; i < widths.Length; i++)
{
    var entry = (ConfigEntry<float>)config.Entries[("Highlights", widths[i].ToString())];
    var slider = (SliderSetting)outlines.Items.Where(it => it.Visible).ElementAt(8 + i);
    Check(slider.Label.Value == labels[i] && entry.Description.Description.Contains(labels[i]) &&
        slider.Count == 9, "localized width slider and config " + widths[i]);
    for (int tick = 0; tick <= slider.Count; tick++)
    {
        slider.Change(tick);
        Check(entry.Value == tick + 1 && settings[widths[i]] == tick + 1 &&
            slider.Display(slider.Tick) == (tick + 1).ToString(), "unitless integer width " + widths[i]);
    }
    entry.Value = 3.8f;
    Check(settings[widths[i]] == 4 && slider.Tick == 3, "round fractional configuration " + widths[i]);
    slider.Change(i + 1);
}
Check(!settings.AnyActors && !settings.AnyItems && !settings.AnyEffects && !settings.AnyLight,
    "width settings alone never turn on rendering");
Set(Key.HighlightDistance, 65);
string[] modeLabels = ["跟随游戏", "可见时高亮", "穿墙高亮"];
for (int combination = 0; combination < 2187; combination++)
{
    int code = combination;
    foreach (var category in categories)
    {
        settings.Set(category, code % 3);
        code /= 3;
    }
    code = combination;
    for (int i = 0; i < categories.Length; i++)
    {
        var choice = (ChoiceSetting)outlines.Items.OfType<ChoiceSetting>().ElementAt(i);
        Check(choice.Display() == modeLabels[code % 3] && (int)settings.Mode(categories[i].Key) == code % 3,
            $"independent mode {combination}/{categories[i].Key}");
        code /= 3;
    }
    Check(settings.AnyItems == (combination % 81 != 0) && settings.AnyActors == (combination / 27 != 0) &&
        settings[Key.HighlightDistance] == 65 && !settings.AnyEffects && settings[Key.BossOutlineWidth] == 2 &&
        settings[Key.MinionOutlineWidth] == 3 && settings[Key.TeammateOutlineWidth] == 4,
        "independent widths, radius and active categories " + combination);
}
mod.Reset();
Check(categories.All(o => settings.Mode(o.Key) == (o.Key == Key.Collectables ? HighlightMode.GameDefault : HighlightMode.VisibleOnly)) && settings[Key.HighlightDistance] == 20 &&
    settings[Key.BossOutlineWidth] == 6 && settings[Key.MinionOutlineWidth] == 5 &&
    settings[Key.TeammateOutlineWidth] == 3, "reset modes, widths and radius");

EntityTests.Run(settings, colors, Check);
NavigationTests.Run(Check);
var owner = new NolanBehaviour();
var entity = new Photon.Bolt.BoltEntity();
var loader = new CharacterLoader { entity = entity, behaviour = owner };
var controller = new CameraController { Character = new UnityEngine.Object { Component = loader } };
var camera = Camera.main = new Camera { Component = controller };
var player = new Player(settings);
var motor = owner.locomotion;
void Sample(float ground, float air, string label)
{
    var g = motor.MotorAcceleration;
    var a = motor.MotorAirborneAcceleration;
    Player.BeforeMotor(motor, out var state);
    try
    {
        Check(motor.MotorAcceleration == g * ground && motor.MotorAirborneAcceleration == a * air, label);
        Check((state.Player != null) == (ground != 1 || air != 1), label + " scope");
    }
    finally { Player.AfterMotor(motor, ref state); }
    Check(motor.MotorAcceleration == g && motor.MotorAirborneAcceleration == a, label + " restored");
}
var jump = new Jump { Force = 3 };
motor.Abilities = [new Ability(), jump];
var original = motor.MotorAcceleration = new Vector3(2, 0, 3);
motor.MotorAirborneAcceleration = new Vector3(1, 0, 1);
Set(Key.StandingWalk, 2);
Set(Key.StandingSprint, 3);
Set(Key.Crouch, 4);
Set(Key.Jump, 2);
Set(Key.Air, 3);
player.Tick();
Check(!player.Owner && jump.Force == 3, "unattached");
entity.IsAttached = true;
player.Tick();
Check(!player.Owner && motor.MotorAcceleration == original, "remote");
entity.IsOwner = true;
player.Tick();
Check(player.Owner == owner && motor.MotorAcceleration == original && jump.Force == 6,
    "Farmhouse single-player owner without delegated control");
Sample(2, 3, "owner walk");
{
    var poison = new MotorPreset { Name = "Poison", m_Active = true, m_BlockStates = [new MotorPreset()] };
    var originalBlocks = poison.m_BlockStates;
    var cold = new MotorPreset { Name = "FreezerRoom", m_Active = true };
    var resist = new MotorPreset { Name = "PerkImmunePoison" };
    var perk = new MotorPreset { Name = "PerkSpeedy", m_Active = true, m_BlockStates = [cold] };
    var posture = new MotorPreset { Name = "Crouch" };
    motor.States = [poison, cold, resist, perk, posture];
    var manager = StateManager.Instance;
    Check(!settings.Flag(Key.SlowImmunity) && !poison.IsBlocked() && perk.IsBlocked(), "native slowdown by default");
    Set(Key.SlowImmunity, 1);
    player.Tick();
    player.Tick();
    Check(poison.IsBlocked() && cold.IsBlocked() && !perk.IsBlocked() && !posture.IsBlocked() &&
        poison.Active && cold.Active && manager.Refreshes == 1 && !settings.Flag(Key.Immunity), "only local slowdown presets blocked once");
    resist.m_Active = true;
    poison.m_Active = false;
    Check(resist.IsBlocked() && !poison.Active, "new slowdown blocked without extending expired poison");
    Sample(2, 3, "independent speed multipliers");
    Set(Key.SlowImmunity, 0);
    player.Tick();
    Check(poison.m_BlockStates == originalBlocks && !resist.IsBlocked() && perk.IsBlocked() && manager.Refreshes == 2,
        "mid-effect restore");
    Set(Key.SlowImmunity, 1);
    player.Tick();
    player.Release();
    Check(poison.m_BlockStates == originalBlocks && cold.m_BlockStates == null && perk.IsBlocked(), "release restores native blocks");
    Set(Key.SlowImmunity, 0);
    player.Tick();
}
entity.IsControlled = true;
Sample(1, 1, "delegation before next tick");
player.Tick();
Check(!player.Owner && motor.MotorAcceleration == original && jump.Force == 3,
    "server ownership alone must not affect a delegated peer");
entity.IsOwner = false;
entity.HasControl = true;
player.Tick();
Check(player.Owner == owner, "local controller of a remotely owned entity");
var other = new NolanBehaviour().locomotion;
other.MotorAcceleration = original;
Player.BeforeMotor(other, out var remote);
Check(remote.Player == null && other.MotorAcceleration == original, "other motor");
Player.AfterMotor(other, ref remote);
for (int i = 0; i < 500; i++)
{
    player.Tick();
    Player.BeforeMotor(motor, out var outer);
    Player.BeforeMotor(motor, out var inner);
    Player.AfterMotor(motor, ref inner);
    if (motor.MotorAcceleration != original * 2 || motor.MotorAirborneAcceleration.x != 3)
        throw new Exception("nested calculation stacked or restored too early");
    Player.AfterMotor(motor, ref outer);
}
Check(motor.MotorAcceleration == original && jump.Force == 6 && motor.MotorAirborneAcceleration.x == 1, "no stacking");
owner.speedChangeAbility.IsActive = true;
Sample(3, 3, "sprint without Update");
Set(Key.StandingWalk, 1.2f);
Set(Key.StandingSprint, 4);
Sample(2.4f, 3, "base times sprint divided by native factor");
Set(Key.StandingSprint, 2);
Sample(1.2f, 3, "native sprint retains base scaling");
Set(Key.StandingWalk, 1);
Sample(1, 3, "native sprint is unchanged at defaults");
Set(Key.VentSpeed, 1.5f);
Set(Key.CrawlSpeed, 2.5f);
owner.InVent = true;
owner.heightChangeAbility.IsActive = true;
Sample(1.5f, 3, "vent overrides crouch");
owner.Crawling = true;
Sample(2.5f, 3, "downed in a vent");
owner.heightChangeAbility.IsActive = false;
owner.purgatoryState.Active = true;
Sample(1, 3, "purgatory ignores stale crawl and vent flags");
owner.purgatoryState.Active = false;
owner.InVent = false;
Sample(2.5f, 3, "return downed");
owner.speedChangeAbility.IsActive = false;
owner.devourInput.SprintHeld = true;
Sample(2.5f, 3, "downed sprint defaults to normal crawl");
Set(Key.CrawlSprint, 2);
Set(Key.VentSprint, 3);
Set(Key.CrouchSprint, 1.5f);
owner.InVent = true;
owner.heightChangeAbility.IsActive = true;
Sample(5, 3, "downed sprint overrides vent and crouch");
owner.Crawling = false;
Sample(4.5f, 3, "vent sprint overrides crouch");
owner.InVent = false;
Sample(6, 3, "crouch sprint without native speed change");
owner.devourInput.SprintHeld = false;
Sample(4, 3, "release sprint restores crouch speed");
owner.speedChangeAbility.IsActive = true;
Set(Key.StandingWalk, 2);
Set(Key.StandingSprint, 3);
owner.heightChangeAbility.IsActive = true;
Sample(4, 3, "crouch priority");
Set(Key.Crouch, 1);
Sample(1, 3, "air alone");
Set(Key.Air, 1);
Set(Key.Crouch, .5f);
Sample(.5f, 1, "ground alone");
Set(Key.Crouch, 4);
Set(Key.Air, 3);
motor.MotorAcceleration = original * .5f;
jump.Force = 5;
player.Tick();
Sample(4, 3, "game changed base");
Check(motor.MotorAcceleration == original * .5f && jump.Force == 10, "game changed base restored");
Player.BeforeMotor(motor, out var interrupted);
try
{
    player.Release();
    throw new OperationCanceledException();
}
catch (OperationCanceledException) { }
finally { Player.AfterMotor(motor, ref interrupted); }
Check(motor.MotorAcceleration == original * .5f && motor.MotorAirborneAcceleration.x == 1, "release during calculation");
Sample(1, 1, "released");
player.Tick();
Sample(4, 3, "rebound");
entity.HasControl = false;
player.Tick();
Check(!player.Owner && motor.MotorAcceleration == original * .5f && jump.Force == 5 &&
    motor.MotorAirborneAcceleration.x == 1, "release on lost control");
entity.HasControl = true;
player.Tick();
jump.Force = 9;
Camera.main = null;
player.Tick();
Check(jump.Force == 9 && !player.Owner, "external write on exit");
Camera.main = camera;
player.Tick();
mod.Reset();
player.Tick();
Check(jump.Force == 9 && motor.MotorAcceleration == original * .5f, "live defaults");
Sample(1, 1, "defaults");
foreach (var category in categories) settings.Set(category, (int)HighlightMode.GameDefault);
Set(Key.HighlightDistance, 10);
HighlightTests.Run(player, settings, Check);
ActorTests.Run(player, settings, Check);
NavigationHudTests.Run(player, settings, mod, Check);
PingTests.Run(Check);
RuleTests.Run(settings, mod, Check);
ProgressTests.Run(player, settings, entity, Check);
Check(Camera.onPreCull == null && Camera.onPostRender == null && Camera.onPreRender == null, "all render callbacks detached");

UnityEngine.Rendering.CommandBuffer toneBuffer;
using (var tone = new TonePass(player, settings))
{
    Camera.onPreCull.Invoke(camera);
    Check(camera.Buffer == null && !AssetBundle.Current, "neutral tone skips GPU resources");
    Camera.onPostRender.Invoke(camera);
    Set(Key.ShadowLift, 35);
    Camera.onPreCull.Invoke(new Camera());
    Check(!AssetBundle.Current, "ignore non-player camera");
    Camera.onPreCull.Invoke(camera);
    toneBuffer = camera.Buffer;
    var numbers = toneBuffer.Tone.Numbers;
    Check(numbers["_Shadows"] == .35f && numbers["_Highlights"] == 0, "shadow lift only");
    Camera.onPostRender.Invoke(camera);
    Check(camera.Buffer == null, "tone removed after render");
    Set(Key.HighlightCompression, 100);
    Camera.onPreCull.Invoke(camera);
    Check(camera.Buffer == toneBuffer && numbers["_Shadows"] == .35f && numbers["_Highlights"] == 1, "combined live change");
    tone.Restore();
    Check(camera.Buffer == null, "missed post-render");
    Set(Key.ShadowLift, 0);
    Camera.onPreCull.Invoke(camera);
    Check(numbers["_Shadows"] == 0 && numbers["_Highlights"] == 1, "compression alone");
}
Check(camera.Buffer == null && toneBuffer.Released && !toneBuffer.Tone && !AssetBundle.Current, "dispose active tone");
Set(Key.HighlightCompression, 0);

var light = owner.flashlightSpot;
light.spotAngle = 50;
light.intensity = 2;
light.color = new Color(1, 1, 1, 1);
light.range = 15;
using (var beam = new Beam(player, settings))
{
    Set(Key.Angle, 5);
    Set(Key.Range, 4);
    Set(Key.Brightness, 3);
    Set(Key.Green, .5f);
    Set(Key.UV, 2);
    Camera.onPreCull.Invoke(new Camera());
    Check(light.range == 15, "other camera");
    Camera.onPreCull.Invoke(camera);
    Check(light.range == 60 && light.spotAngle == 179 && light.intensity == 6 && light.color.g == .5f, "spot");
    Camera.onPostRender.Invoke(camera);
    Check(light.range == 15 && light.spotAngle == 50 && light.intensity == 2 && light.color.g == 1, "restore spot");
    owner.UV = true;
    Camera.onPreCull.Invoke(camera);
    Check(light.intensity == 4 && light.range == 15 && light.spotAngle == 50 && light.color.g == 1, "UV brightness only");
}
Check(light.intensity == 2 && Camera.onPreCull == null && Camera.onPostRender == null, "missing post and disposal");

PostProcessEffectSettings[] fx = [new Grain(), new ChromaticAberration(), new DepthOfField(),
    new LensDistortion(), new Vignette(), new Bloom(), new MotionBlur()];
var profile = new PostProcessProfile { settings = fx };
var blur = new RadialBlur { blurStrength = 2 };
UnityEngine.Object.Scene = [new PostProcessVolume { profileRef = profile }, new PostProcessVolume { profileRef = profile }, blur];
var effects = new Effects(settings);
foreach (var o in Option.All.Where(o => o.Page == 2))
{
    Set(o.Key, 1);
    effects.Apply();
    for (int i = 0; i < fx.Length; i++) Check(fx[i].active == (o.Key != Key.Grain + i), "isolated " + o.Key);
    Check(blur.blurStrength == (o.Key == Key.RadialBlur ? 0 : 2), "radial isolation");
    effects.Restore();
    Check(fx.All(f => f.active) && blur.blurStrength == 2, "shared profile restore");
    Set(o.Key, 0);
}
fx[0].active = false;
Set(Key.Grain, 1);
effects.Apply();
effects.Restore();
Check(!fx[0].active, "preserve inactive effect");
Set(Key.Bloom, 1);
var newBloom = new Bloom();
UnityEngine.Object.Scene = [new PostProcessVolume { profileRef = new() { settings = [newBloom] } }];
Time.unscaledTime = 1;
effects.Apply();
Check(!newBloom.active && fx[5].active, "new scene replaces old volumes");
effects.Restore();
Check(newBloom.active, "restore new scene");
player.Release();
var catalog = ModLocalizer.LoadFor(typeof(Settings).Assembly, "Devour.Enhancements.Localization.json");
Check(catalog.Languages.Count == 24 && catalog.Languages.ToHashSet().SetEquals(SettingsMenu.Text.Languages),
    "same 24 languages in both catalogs");
foreach (string language in catalog.Languages)
{
    LocalizationApi.Publish(language);
    Check(Enumerable.Range(0, 8).Select(Settings.Direction).Distinct().Count() == 8 &&
        !string.IsNullOrWhiteSpace(Settings.Metres), "direction labels and units " + language);
    Check(config.Entries.Values.All(entry => !string.IsNullOrWhiteSpace(entry.Description.Description)),
        "translated settings " + language);
    foreach (var page in mod.Pages) CheckPage(page);
    void CheckPage(Page page)
    {
        Check(!string.IsNullOrWhiteSpace(page.Title.Value) &&
            page.Items.All(item => !string.IsNullOrWhiteSpace(item.Label.Value)), "page labels " + language);
        foreach (var section in page.Items.OfType<SubpageSetting>()) CheckPage(section.Child);
    }
}
handle.Dispose();
Check(SettingsMenu.Mods.Count == 0, "unregister on unload");
settings.Dispose();
string previous = sprint.Description.Description;
LocalizationApi.Publish("english");
LocalizationApi.Publish("chinese");
Check(previous == sprint.Description.Description, "configuration unsubscribed on unload");
Console.WriteLine($"PASS: {count} checks");
