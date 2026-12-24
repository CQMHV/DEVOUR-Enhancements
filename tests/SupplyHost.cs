// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Photon.Bolt;
using UdpKit;
using UnityEngine;
using UnityEngine.UI;

namespace HarmonyLib
{
    internal static class AccessTools
    {
        internal static string DeclaredMethod(Type type, string name) => type.Name + "." + name;
    }
    internal sealed record HarmonyMethod(Type Type, string Name);
    internal class Harmony
    {
        internal readonly Dictionary<string, HarmonyMethod> Hooks = [], Finalizers = [];
        public void Patch(string method, HarmonyMethod prefix = null, HarmonyMethod postfix = null, HarmonyMethod finalizer = null)
        {
            Hooks.Add(method, prefix ?? postfix);
            if (finalizer != null) Finalizers.Add(method, finalizer);
        }
    }
}

namespace UnityEngine
{
    internal enum KeyCode { None, F6, F7, F8, Space, LeftControl, RightControl, Mouse2, LeftAlt, RightAlt, Alpha0 = 48, Alpha1, Alpha2, Alpha3, Alpha4, Alpha5, Alpha6, Alpha7, Alpha8, Alpha9 }
    internal static class Application { public static bool isFocused { get; set; } = true; }
    internal static class Input
    {
        public static Vector2 mouseScrollDelta { get; set; }
        public static KeyCode Digit { get; set; }
        public static bool anyKeyDown => Digit != KeyCode.None;
        public static bool GetKey(KeyCode key) => key == Digit;
        public static bool GetKeyDown(KeyCode key) => GetKey(key);
    }
    internal struct Quaternion { public static Quaternion identity => new(); }
}

namespace Opsive.UltimateCharacterController.Traits
{
    internal class Attribute
    {
        public enum AutoUpdateValue { None, Decrease, Increase }
        public AutoUpdateValue AutoUpdateValueType { get; set; }
        public float m_AutoUpdateAmount { get; set; }
        public void SetState(string key, bool active) { }
        public nint Pointer => GetHashCode();
        public float Value { get; set; }
    }
}

namespace UdpKit
{
    internal record UdpChannelName(string Name, int Id);
    internal enum UdpChannelMode { Reliable }
    internal record UdpStreamData(UdpChannelName Channel, Il2CppStructArray<byte> Data);
}
namespace Photon.Bolt.Internal
{
    internal class GlobalEventListenerBase { }
}
namespace Photon.Bolt
{
    internal enum GlobalTargets { Everyone }
    internal class ReviveEvent
    {
        public static readonly List<ReviveEvent> Sent = [];
        public BoltEntity Player, Reviver;
        public static ReviveEvent Create(GlobalTargets targets) => new();
        public void Send() => Sent.Add(this);
    }
    internal class BoltConnection
    {
        public float PingNetwork { get; set; }
        public nint Pointer => GetHashCode();
        public List<UdpStreamData> Sent = [];
        public void StreamBytes(UdpChannelName name, Il2CppStructArray<byte> data) => Sent.Add(new(name, data));
    }
    internal partial class BoltEntity
    {
        public string PrefabId { get; set; }
        public BoltConnection Source { get; set; }
    }
    internal static partial class BoltNetwork
    {
        internal static UdpChannelName Channel;
        internal static BoltConnection Server { get; set; }
        public static UdpChannelName CreateStreamChannel(string name, UdpChannelMode mode, int priority)
            => Channel = new(name, 3);
        public static readonly List<GameObject> Destroyed = [];
        public static bool FailDestroy;
        public static void Destroy(GameObject obj)
        {
            if (FailDestroy) throw new InvalidOperationException("Simulated pickup failure");
            if (Destroyed.Contains(obj)) throw new Exception("Duplicate pickup");
            Destroyed.Add(obj);
        }
        public static BoltEntity Instantiate(string prefab, Vector3 pos, Quaternion rotation) => new() { PrefabId = prefab };
    }
}

internal class ObjectInteractable : MonoBehaviour
{
    public BoltEntity m_BoltEntity { get; set; }
    public string Tag { get; set; }
    public bool CompareTag(string name) => name == Tag;
}
internal class SurvivalMetadataInteractable : SurvivalInteractable { }
internal class ManorCleanHeadInteractable : SurvivalMetadataInteractable { }
internal class TestInteraction : MonoBehaviour
{
    public bool IsLongInteracting { get; set; }
    public bool IsInteracting(NolanBehaviour player) => IsLongInteracting;
}
internal class GoatInteractable : ObjectInteractable { public GoatBehaviour goatBehaviour; public string prefabName { get; set; } }
internal class GoatMetadataInteractable : GoatInteractable { public SurvivalInteractable.InteractState goatState = new(); }
internal class Emote
{
    public object m_ForcedEmote { get; set; }
    public NolanBehaviour m_NolanBehaviour { get; set; }
}
internal class DevourInput : MonoBehaviour
{
    public bool Held { get; set; }
    public float GetButtonDownProgress(string key) => GetButton(key) ? .5f : 0;
    public Vector2 Axis { get; set; }
    public float GetAxisRaw(string name) => name == "Forward" ? Axis.y : Axis.x;
    public bool SprintHeld { get; set; }
    public bool GetButton(string key) => key == "Change Speeds" ? SprintHeld : key == "Action" && Held;
}

internal class KnockoutBox : MonoBehaviour
{
    public Il2CppSystem.Collections.Generic.List<GameObject> playersInsideTrigger = new();
}
namespace BehaviorDesigner.Runtime.Tasks.UltimateCharacterController
{
    internal class StartStopKnockoutAbility
    {
        public SharedBool m_Start = new();
        public AttributeValue<GameObject> m_ChasedPlayer = new();
    }
    internal class StartStopDemonKnockoutAbility : StartStopKnockoutAbility
    {
        public Opsive.UltimateCharacterController.Character.UltimateCharacterLocomotion m_CharacterLocomotion = new();
    }
}
internal class HoldPlayerTrigger : MonoBehaviour
{
    public SurvivalDemonBehaviour behaviour;
    public Il2CppSystem.Collections.Generic.List<GameObject> playersInsideTrigger = new();
}
internal class BeingHeld
{
    public nint Pointer = 1;
    public bool AllowPositionalInput;
    public bool CenterPlayerOnHeldBy = true;
}
internal partial class NolanBehaviour
{
    public int m_numDemonsHoldingPlayer;
    public BeingHeld m_beingHeldAbility;
    public float explosionKnockoutRadius = 2;
    public GameObject gameObject => transform.gameObject;
    public GameObject cameraAnchor { get; set; } = new("CameraAnchor");
    public Collider Body { get; } = new Collider();
    public Collider GetCapsuleCollider() => Body;
    public PlayerState state = new();
    public TestInteraction survivalPlopLongInteractable = new(), manorFountainInteractable = new(), manorShrineSoilInteractable = new();
    public string pendingCarryObjectNameHost { get; set; }
    public bool pendingPlopObject { get; set; }
    public bool isUsingSpade { get; set; }
    public bool emoteStateActive { get; set; }
    public bool Held { get; set; }
    public bool Placing { get; set; }
    public bool IsBeingHeld() => Held;
    public bool IsHiding() => false;
    public bool IsPlacingObject() => Placing;
    public float delayCarryObject { get; set; } = .1f;
    public Opsive.UltimateCharacterController.Character.Abilities.Ability dropObjectAbility = new();
    public DevourInput devourInput = new();
    public TestHandler locomotionHandler = new();
    public class TestHandler : UnityEngine.Object
    {
        public string ForwardInputName => "Forward";
        public string HorizontalInputName => "Horizontal";
    }
    public BoltEntity m_beingRevivedBy { get; set; }
    public Opsive.UltimateCharacterController.Traits.Attribute batteryAttribute = new();
}

internal partial class InGameHelpers
{
    public bool IsPlayerNearby(GameObject actor, GameObject ignore) => false;
    public bool IsLastPlayerAlive(GameObject actor) => false;
    public static readonly InGameHelpers singleton = new();
    public static readonly List<string> Drops = [];
    public static bool FailDrop { get; set; }
    public Vector3 GetObjectDropPosition(GameObject obj) => obj.transform.position;
    public string GetPrefabId(string name) => name;
    public BoltEntity CreateDroppedObject(string prefab, Vector3 position, string name, BoltEntity player, bool knockout, BoltEntity ai)
    {
        if (FailDrop) return null;
        Drops.Add(name);
        return new() { PrefabId = prefab };
    }
}
internal class ManorMapController : MapController
{
    public readonly Dictionary<string, Sprite> Heads = [];
    public Sprite GetHeadSprite(string name) => Heads[name];
}
internal partial class GameUI
{
    public RectTransform uiCanvasRT { get; set; }
    public bool isVoteActive { get; set; }
    public bool Wheel { get; set; }
    public bool EmotesIsOpen() => Wheel;
    public MapController mapController { get; set; }
    public CanvasGroup heldItemCanvasGroup { get; set; }
    public GameObject heldItemHayIcon { get; set; }
    public GameObject heldItemGasolineIcon { get; set; }
    public GameObject heldItemFirstAidIcon { get; set; }
    public GameObject heldItemAntidoteIcon { get; set; }
    public GameObject heldItemFuseIcon { get; set; }
    public GameObject heldItemBatteryIcon { get; set; }
    public GameObject heldItemRottenFoodIcon { get; set; }
    public GameObject heldItemBoneIcon { get; set; }
    public GameObject heldItemCakeIcon { get; set; }
    public GameObject heldItemGoatIcon { get; set; }
    public GameObject heldItemRatIcon { get; set; }
    public GameObject heldItemPigIcon { get; set; }
    public GameObject heldItemSpadeIcon { get; set; }
    public GameObject heldItemCoinIcon { get; set; }
    public GameObject heldItemDollIcon { get; set; }
    public GameObject heldItemMatchboxIcon { get; set; }
    public GameObject heldItemEggCleanIcon { get; set; }
    public GameObject heldItemEggDirtyIcon { get; set; }
    public GameObject heldItemRitualBookActiveIcon { get; set; }
    public GameObject heldItemRitualBookInactiveIcon { get; set; }
    public Sprite heldItemMusicBoxArmedIcon = new(), heldItemMusicBoxIdleIcon = new(), heldItemHeadDefaultIcon = new();
    public Sprite[] heldItemEggTypeSprites = [new(), new(), new()];
    public Sprite[] heldItemRitualBookSprites = [new(), new(), new()];
}
