// SPDX-License-Identifier: AGPL-3.0-only
using System.Security.Cryptography;
using System.Text;
using BepInEx.Configuration;
using Devour.LocalizationAPI;
using Devour.ModSettingsMenu;
using Photon.Bolt;
using UdpKit.Platform.Photon;
using Properties = ExitGames.Client.Photon.Hashtable;

namespace Devour.Enhancements;

internal enum Policy { Free, Disabled, Follow, Fixed, Cap }
internal enum RoomPolicy { Individual, Free, Disabled, Follow }

internal sealed partial class Settings
{
    private const string Property = "devour.enhancements.rules";
    private static readonly Option[] RuleOptions = Option.All.Where(o => o.HasRule).ToArray();
    private readonly ConfigEntry<Policy>[] policies = new ConfigEntry<Policy>[Option.All.Length];
    private readonly ConfigEntry<float>[] fixedValues = new ConfigEntry<float>[Option.All.Length];
    private ConfigEntry<RoomPolicy> overall;
    private RoomPolicy LocalPolicy => builtIns.ForcesFollow ? RoomPolicy.Follow : Local(overall).Value;
    private readonly record struct Rule(Policy Mode, float? Value);
    private Rule[] remote;
    private bool hostFreeOfferingPickup;
    private RoomPolicy receivedOverall;
    private string scope, last, roomName;
    private int master;
    private float nextPoll, retry;
    private bool reported;

    internal int SupplyChannel { get; set; } = -1;
    internal int HostChannel { get; private set; } = -1;
    internal bool HasHostRules => remote != null && SupplyChannel >= 0 && SupplyChannel == HostChannel;
    internal string SupplyStatus => roomName == null ? "no-room" : remote == null ? "waiting-rules" :
        SupplyChannel < 0 ? "no-channel" : SupplyChannel != HostChannel ? "channel-mismatch" : "ready";
    internal bool CenterAllowed
    {
        get
        {
            bool Permitted(Key key) => remote == null || remote[(int)key].Value is not 0;
            return Permitted(Key.Compass) && Permitted(Key.CompassBosses) ||
                Permitted(Key.Radar) && Permitted(Key.RadarBosses);
        }
    }
    private bool Capped(Key key) => remote?[(int)key].Mode == Policy.Cap;
    private bool Locked(Key key) => remote?[(int)key].Value.HasValue == true && !Capped(key);

    internal float Allowed(Key key, float requested)
    {
        int i = (int)key;
        var option = Option.All[i];
        if (!option.HasRule) return option.Normalize(requested);
        return Resolve(LocalPolicy, Local(policies[i]).Value) switch
        {
            Policy.Disabled => option.DisabledValue,
            Policy.Fixed => option.Normalize(Local(fixedValues[i]).Value),
            Policy.Follow => Personal(key),
            Policy.Cap when option.Cappable => Math.Min(option.Normalize(requested), option.Normalize(Local(fixedValues[i]).Value)),
            _ => option.Normalize(requested)
        };
    }

    private const Policy DefaultPolicy = Policy.Free;

    // Manual edits must follow the same domain as the menu and receiver.
    private sealed class PolicyRange(Option option) : AcceptableValueBase(typeof(Policy))
    {
        public override bool IsValid(object value) => value is Policy mode && mode >= Policy.Free &&
            mode <= (option.Cappable ? Policy.Cap : Policy.Fixed);
        public override object Clamp(object value) => IsValid(value) ? value : DefaultPolicy;
        public override string ToDescriptionString() =>
            "# " + string.Join(", ", Enum.GetValues<Policy>().Where(mode => IsValid(mode)));
    }

    private void BindRules(ConfigFile config, List<(ConfigEntryBase, LocalizedText)> entries)
    {
        overall = config.Bind("HostRules", "All", RoomPolicy.Individual, string.Empty);
        entries.Add((overall, Text["rule.all"]));
        foreach (var o in RuleOptions)
        {
            int i = (int)o.Key;
            var name = o.Key.ToString();
            var label = o.HudMode || o.Pursuit || o.Page == 8 ? Text.Bind("config.indicator", Text[o.ViewPage], Text[o.Label]) : Text[o.Label];
            policies[i] = config.Bind("HostRules", name, DefaultPolicy,
                new ConfigDescription(string.Empty, new PolicyRange(o)));
            fixedValues[i] = config.Bind("HostValues", name, o.Default,
                new ConfigDescription(string.Empty, new AcceptableValueRange<float>(o.Min, o.Max)));
            entries.Add((policies[i], label));
            entries.Add((fixedValues[i], Text.Bind("rule.value", label)));
        }
    }

    private void AddRules(PageBuilder page)
    {
        var free = Text["rule.free"];
        var off = Text["rule.off"];
        var follow = Text["rule.follow"];
        var locked = Text["rule.locked"];
        bool Editable() => remote == null && !builtIns.ForcesFollow;
        RoomPolicy All() => remote == null ? LocalPolicy : receivedOverall;
        bool Individual() => All() == RoomPolicy.Individual;
        var order = new[] { RoomPolicy.Individual, RoomPolicy.Free, RoomPolicy.Follow, RoomPolicy.Disabled };
        page.AddChoice(Text["rule.all"], new[] { Text["rule.individual"], free, follow, Text["rule.offAll"] }, 0,
            () => Array.IndexOf(order, All()), i => { if (Editable()) Local(overall).Value = order[i]; });
        bool PresetLocked() => remote == null && builtIns.ForcesFollow;
        page.ConfigureLast(() => !PresetLocked(), Editable, locked);
        page.AddChoice(Text["rule.all"], new[] { Text["rule.individual"], free, follow, Text["rule.offAll"] }, 2,
            () => Array.IndexOf(order, All()), _ => { });
        page.ConfigureLast(PresetLocked, () => false, Text["preset.locked"]);
        AddCategories((title, build) => page.AddSubpage(title, build, Individual), AddRule);

        void AddRule(PageBuilder child, Option o)
        {
            int i = (int)o.Key;
            var label = Text[o.Label];
            Policy ModeForRow() => remote?[i].Mode ?? Local(policies[i]).Value;
            LocalizedText[] choices = o.Cappable
                ? [free, off, follow, Text["rule.fixed"], Text["rule.cap"]]
                : [free, off, follow, Text["rule.fixed"]];
            child.AddChoice(label, choices,
                (int)DefaultPolicy, () => (int)ModeForRow(),
                index => { if (Editable()) Local(policies[i]).Value = (Policy)index; });
            child.ConfigureLast(null, Editable, locked);
            AddValue(child, o, Text.Bind("rule.value", label), () => remote?[i].Value ?? o.Normalize(Local(fixedValues[i]).Value),
                v => { if (Editable()) Local(fixedValues[i]).Value = o.Normalize(v); });
            child.ConfigureLast(() => ModeForRow() == Policy.Fixed, Editable, locked);
            if (o.Cappable)
            {
                AddValue(child, o, Text.Bind("rule.limit", label),
                    () => remote?[i].Value ?? o.Normalize(Local(fixedValues[i]).Value),
                    v => { if (Editable()) Local(fixedValues[i]).Value = o.Normalize(v); });
                child.ConfigureLast(() => ModeForRow() == Policy.Cap, Editable, locked);
            }
        }
    }

    private static Policy Resolve(RoomPolicy all, Policy individual) => all switch
    {
        RoomPolicy.Free => Policy.Free,
        RoomPolicy.Disabled => Policy.Disabled,
        RoomPolicy.Follow => Policy.Follow,
        _ => individual
    };

    // Encode slider ticks rather than floats. Free/disabled never disclose a personal value.
    private string Snapshot()
    {
        byte[] data = new byte[6 + 2 * RuleOptions.Length];
        data[0] = (byte)LocalPolicy;
        data[^5] = (byte)(Local(freeOfferingPickup).Value ? 1 : 0);
        BitConverter.TryWriteBytes(data.AsSpan(data.Length - 4), SupplyChannel);
        int offset = 1;
        foreach (var o in RuleOptions)
        {
            int i = (int)o.Key;
            var mode = Resolve(LocalPolicy, Local(policies[i]).Value);
            data[offset] = (byte)mode;
            if (mode is Policy.Follow or Policy.Fixed or Policy.Cap)
            {
                float v = mode == Policy.Follow ? Personal(o.Key) : o.Normalize(Local(fixedValues[i]).Value);
                data[offset + 1] = checked((byte)MathF.Round((v - o.Min) / o.Step));
            }
            offset += 2;
        }
        return scope + Convert.ToBase64String(data);
    }

    private void Receive(string value)
    {
        if (value == last) return;
        remote = null;
        last = null;
        HostChannel = -1;
        Span<byte> bytes = stackalloc byte[6 + 2 * RuleOptions.Length];
        if (value == null || value.Length != scope.Length + (bytes.Length + 2) / 3 * 4 ||
            !value.StartsWith(scope, StringComparison.Ordinal) ||
            !Convert.TryFromBase64Chars(value.AsSpan(scope.Length), bytes, out int size) || size != bytes.Length ||
            bytes[0] > (byte)RoomPolicy.Follow || bytes[^5] > 1) return;
        var all = (RoomPolicy)bytes[0];
        var rules = new Rule[Option.All.Length];
        int offset = 1;
        foreach (var o in RuleOptions)
        {
            int i = (int)o.Key;
            var mode = (Policy)bytes[offset++];
            int tick = bytes[offset++];
            if (mode > Policy.Cap || mode == Policy.Cap && !o.Cappable || Resolve(all, mode) != mode ||
                tick > MathF.Round((o.Max - o.Min) / o.Step) ||
                (mode is Policy.Disabled or Policy.Free && tick != 0)) return;
            rules[i] = new Rule(mode, mode switch
            {
                Policy.Free => null,
                Policy.Disabled => o.DisabledValue,
                _ => o.Normalize(o.Min + tick * o.Step)
            });
        }
        hostFreeOfferingPickup = bytes[^5] == 1;
        HostChannel = BitConverter.ToInt32(bytes[^4..]);
        receivedOverall = all;
        remote = rules;
        last = value;
    }

    private void Leave()
    {
        if (remote != null)
        {
            remote = null;
            EnforceTravelPermissions();
        }
        HostChannel = -1;
        roomName = last = scope = null;
        nextPoll = retry = 0;
    }

    // Runs before gameplay settings are read, even with every progress indicator off.
    internal void PollRules(float now)
    {
        try
        {
            if (!BoltNetwork.IsRunning || BoltNetwork.IsSinglePlayer) { Leave(); return; }
            var poller = PhotonPoller._instance;
            var client = poller ? poller.LoadBalancerClient : null;
            var room = client?.InRoom == true ? client.CurrentRoom : null;
            var local = client?.LocalPlayer;
            if (room == null || local == null || room.MasterClientId <= 0 ||
                string.IsNullOrEmpty(room.Name) || BoltNetwork.IsServer != (room.MasterClientId == local.ActorNumber))
            { Leave(); return; }
            int id = room.MasterClientId;
            if (roomName != room.Name || master != id || (BoltNetwork.IsServer && remote != null))
            {
                Leave();
                roomName = room.Name;
                master = id;
                scope = "24-" + id + "-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(roomName)).AsSpan(0, 8)) + "-";
            }
            if (now < nextPoll) return;
            nextPoll = now + .25f;
            var owner = room.GetPlayer(master, false);
            if (owner == null || owner.IsInactive) { Leave(); return; }
            var marker = owner.CustomProperties?[Property]?.ToString();
            if (!BoltNetwork.IsServer)
            {
                Receive(marker);
                EnforceTravelPermissions();
                return;
            }
            string state = Snapshot();
            if (marker == state || (state == last && now < retry)) return;
            var properties = new Properties();
            properties[Property] = state;
            local.SetCustomProperties(properties, null, null);
            last = state;
            retry = now + 2;
        }
        catch (Exception ex)
        {
            Leave();
            if (!reported) Plugin.LogError(ex);
            reported = true;
        }
    }
}
