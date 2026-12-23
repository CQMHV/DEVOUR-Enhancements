// SPDX-License-Identifier: AGPL-3.0-only
using ExitGames.Client.Photon;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace Il2CppSystem
{
    internal class Object
    {
        public T Cast<T>() where T : class => this as T ?? throw new InvalidCastException();
        public T TryCast<T>() where T : class => this as T;
    }
}
namespace ExitGames.Client.Photon
{
    internal class Hashtable : Dictionary<string, string>
    {
        public new string this[string key]
        {
            get => this.GetValueOrDefault(key);
            set => base[key] = value;
        }
    }
    internal readonly record struct SendOptions(bool Reliable)
    {
        public static SendOptions SendUnreliable => new(false);
    }
    internal sealed record EventData(int Sender, byte Code, byte[] Data)
    {
        public Il2CppSystem.Object this[byte key] =>
            key == global::Photon.Realtime.ParameterCode.Data ? new Il2CppStructArray<byte>(Data) : null;
    }
}
namespace Photon.Realtime
{
    internal static class ParameterCode { public const byte Data = 245; }
    internal sealed class Player(int id)
    {
        public int ActorNumber => id;
        public bool IsInactive;
        public readonly Hashtable CustomProperties = new();
        public bool SetCustomProperties(Hashtable props, object expected, object flags)
        {
            foreach (var p in props) CustomProperties[p.Key] = p.Value;
            return true;
        }
    }
    internal sealed class Room(int id)
    {
        public int Pointer => id;
        public string Name => $"room{id}";
        public int MasterClientId = 1;
        public Dictionary<int, Player> Players = [];
        public Player GetPlayer(int id, bool master) => Players.GetValueOrDefault(id);
    }
    internal sealed class RaiseEventOptions
    {
        public Il2CppStructArray<int> TargetActors;
    }
    internal class TestPeer
    {
        public TestPeer peerBase => this;
        public bool serverTimeOffsetIsAvailable = true;
        public int serverTimeOffset { get; set; }
        public int timeInt => (int)MathF.Round(UnityEngine.Time.unscaledTime * 1000);
    }

    internal class LoadBalancingClient
    {
        public TestPeer LoadBalancingPeer { get; } = new();
        public Player LocalPlayer;
        public Room CurrentRoom;
        public bool InRoom => CurrentRoom != null;
        public List<(int[] Targets, EventData Event)> Sent = [];
        public bool OpRaiseEvent(byte code, Il2CppSystem.Object value, RaiseEventOptions options, SendOptions send)
        {
            if (send.Reliable || options.TargetActors.Length == 0) throw new Exception("unexpected delivery");
            var bytes = ((Il2CppStructArray<byte>)value).Data;
            Sent.Add((options.TargetActors.Data, new EventData(LocalPlayer.ActorNumber, code, bytes)));
            return true;
        }
    }
}
namespace UdpKit.Platform.Photon
{
    internal class PhotonPoller : UnityEngine.MonoBehaviour
    {
        public static PhotonPoller _instance;
        public global::Photon.Realtime.LoadBalancingClient LoadBalancerClient;
    }
}
