// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using Photon.Bolt;

namespace Il2CppInterop.Runtime
{
    internal static class Il2CppType { internal static Type Of<T>() => typeof(T); }
}
namespace Devour.LocalizationAPI
{
    public static partial class LocalizationApi { internal static Font LanguageFont { get; set; } }
}
namespace UnityEngine
{
    internal static partial class Time
    {
        public static float time;
        public static float timeScale = 1, deltaTime = .02f;
        public static int frameCount;
    }
    internal enum HumanBodyBones { Chest }
    internal class Avatar : Object { public bool isValid = true; }
    internal class Animator : MonoBehaviour
    {
        public Avatar avatar = new();
        public bool isHuman = true;
        public Transform Chest;
        public Transform GetBoneTransform(HumanBodyBones bone) => Chest;
    }
    internal struct Ray { }
    internal partial class Camera
    {
        public Ray ViewportPointToRay(Vector3 point) => new();
        public static CameraCallback onPreRender;
        public Vector3 WorldToViewportPoint(Vector3 position) => position - transform.position;
    }
    internal record struct Vector2(float x, float y)
    {
        public static Vector2 zero => new(0, 0);
        public static Vector2 one => new(1, 1);
    }
    internal enum QueryTriggerInteraction { Ignore }
    internal class Collider : MonoBehaviour
    {
        public bool isTrigger { get; set; }
        public Object attachedRigidbody { get; set; }
        public bool enabled = true;
        public Bounds bounds;
        public Vector3 ClosestPoint(Vector3 p)
        {
            var half = bounds.size * .5f;
            var delta = p - bounds.center;
            return bounds.center + new Vector3(Math.Clamp(delta.x, -half.x, half.x),
                Math.Clamp(delta.y, -half.y, half.y), Math.Clamp(delta.z, -half.z, half.z));
        }
        public bool Aimed { get; set; }
        public bool Raycast(Ray ray, out RaycastHit hit, float range) { hit = default; return Aimed; }
    }
    internal class BoxCollider : Collider { }
    internal class MeshCollider : Collider { public Mesh sharedMesh { get; set; } }
    internal struct RaycastHit
    {
        public Collider collider;
        public Vector3 point { get; set; }
        public Vector3 normal { get; set; }
        public float distance { get; set; }
    }
    internal static class Physics
    {
        internal static Func<Vector3, RaycastHit[]> Rays;
        public static bool Floor { get; set; } = true;
        public static bool Raycast(Vector3 p, Vector3 dir, float distance, int layer, QueryTriggerInteraction mode) => Floor;
        internal static Func<Vector3, Collider> Solid { get; set; }
        public static int OverlapCapsuleNonAlloc(Vector3 a, Vector3 b, float radius,
            Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Collider> hits, int mask, QueryTriggerInteraction mode)
        {
            hits[0] = Solid?.Invoke(a);
            return hits[0] ? 1 : 0;
        }
        internal static Func<Vector3, float, int, RaycastHit[]> GroundRays { get; set; }
        public static int RaycastNonAlloc(Vector3 origin, Vector3 direction,
            Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<RaycastHit> results,
            float distance, int layers, QueryTriggerInteraction mode)
        {
            var hits = direction == new Vector3(0, -1, 0) && GroundRays != null
                ? GroundRays(origin, distance, layers) : Rays?.Invoke(direction) ?? [];
            int count = Math.Min(hits.Length, results.Length);
            hits.AsSpan(0, count).CopyTo(results.Data);
            return count;
        }
        public static Func<Vector3, Collider> Obstacle;
        internal static Func<Vector3, Vector3, Collider> Segment { get; set; }
        public static bool Linecast(Vector3 origin, Vector3 end, int layers, QueryTriggerInteraction mode) =>
            Linecast(origin, end, out _, layers, mode);
        public static bool Linecast(Vector3 origin, Vector3 end, out RaycastHit hit, int layers, QueryTriggerInteraction mode)
        {
            hit = new RaycastHit { collider = Segment == null ? Obstacle?.Invoke(end) : Segment(origin, end) };
            return hit.collider;
        }
    }
    internal class Font : Object { }
    internal enum FontStyle { Normal, Bold, Italic, BoldAndItalic }
    internal enum TextureFormat { RGBA32 }
    internal enum SpriteMeshType { FullRect }
    internal record struct Rect(float x, float y, float width, float height);
    internal class Texture2D(int w, int h, TextureFormat format, bool mip) : Object
    {
        public HideFlags hideFlags;
        internal int Width => w;
        internal int Height => h;
        internal Color[] Pixels;
        internal bool GeneratedMips { get; private set; }
        internal void SetPixels(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Color> colors)
        {
            if (colors.Length != w * h || format != TextureFormat.RGBA32) throw new Exception();
            Pixels = colors.Data;
        }
        internal void Apply(bool update, bool remove)
        {
            if (update != mip || !remove) throw new InvalidOperationException();
            GeneratedMips = update;
        }
    }
    internal class Sprite : Object
    {
        public HideFlags hideFlags;
        public Texture2D texture;
        internal static Sprite Create(Texture2D texture, Rect rect, Vector2 pivot, float units,
            uint extrude, SpriteMeshType type) => new() { texture = texture };
    }
    internal class Canvas : MonoBehaviour
    {
        public bool overrideSorting;
        public int sortingLayerID, sortingOrder;
    }
    internal class CanvasGroup : MonoBehaviour { public float alpha { get; set; } }
    internal enum TextAnchor { MiddleCenter }
    internal class RectTransform : Transform
    {
        public Vector3 localEulerAngles;
        public Vector2 anchorMin, anchorMax, sizeDelta, anchoredPosition, pivot;
        public Vector3 localScale;
        public (float width, float height) rect => parent is RectTransform r && anchorMax == Vector2.one
            ? r.rect : (sizeDelta.x, sizeDelta.y);
    }
    internal partial class GameObject
    {
        public static readonly List<GameObject> Widgets = [];
        public string Name;
        public GameObject(string name, Type component) : this(name)
        {
            Name = name;
            if (component != typeof(RectTransform)) throw new InvalidOperationException();
            transform = new RectTransform { Owner = this };
            Component = transform;
            Widgets.Add(this);
        }
    }
    internal partial class Object
    {
        public static UI.Image Instantiate(UI.Image source, Transform parent, bool keepWorld)
        {
            var obj = new GameObject("Image copy", typeof(RectTransform));
            obj.transform.SetParent(parent, keepWorld);
            var image = obj.AddComponent<UI.Image>();
            image.color = source.color;
            image.fillAmount = source.fillAmount;
            image.rectTransform.sizeDelta = source.rectTransform.sizeDelta;
            return image;
        }
    }
}
namespace UnityEngine.UI
{
    internal class Image : MonoBehaviour
    {
        public Sprite sprite;
        public bool raycastTarget = true, enabled;
        public Color color;
        public float fillAmount;
        public RectTransform rectTransform => (RectTransform)transform;
    }
    internal class Text : MonoBehaviour
    {
        public Font font;
        public FontStyle fontStyle;
        public Color color;
        public string text;
        public bool raycastTarget = true, supportRichText, resizeTextForBestFit;
        public int fontSize, resizeTextMinSize, resizeTextMaxSize;
        public TextAnchor alignment;
    }
    internal class Outline : MonoBehaviour
    {
        public Color effectColor;
        public Vector2 effectDistance;
    }
}
namespace Opsive.UltimateCharacterController.UI
{
    internal class SurvivalMessageMonitor : MonoBehaviour
    {
        public UnityEngine.UI.Image m_LongInteractIcon, m_LongInteractIconBG;
        public Character.Abilities.Ability m_Ability;
        public bool IsLongInteractAbility(Character.Abilities.Ability ability) => ability == m_Ability;
        public UnityEngine.UI.Text m_Text;
    }
}
internal partial class GameUI : MonoBehaviour
{
    public IntroDirectorController introDirectorController { get; set; }
    public CanvasGroup messageMonitorCanvasGroup;
    public CanvasGroup goatCountCanvasGroup { get; set; }
    public CanvasGroup introModalCanvasGroup { get; set; }
    public CanvasGroup introTextModalCanvasGroup { get; set; }
    public CanvasGroup loadingMenuCanvasGroup { get; set; }
    public UnityEngine.UI.Image m_beingRevivedIcon { get; set; }
    public bool Open;
    public bool UIOpen() => Open;
}
namespace Photon.Bolt
{
    internal record struct NetworkId(ulong PackedValue);
    internal static partial class BoltNetwork
    {
        public static bool IsSinglePlayer, IsServer, IsRunning;
        public static BoltEntity FindEntity(NetworkId id) =>
            UnityEngine.Object.Scene.OfType<BoltEntity>().FirstOrDefault(b => b.NetworkId == id);
    }
    internal class PlayerState
    {
        public float Poison;
        public string PlayerName { get; set; }
        public string CarryObjectName { get; set; }
        public string Perk { get; set; }
        public string Perk2 { get; set; }
        public bool IsFlashlightActive { get; set; }
        public BoltEntity Reviving { get; set; }
    }
    internal class ObjectState { public bool On = true; public BoltEntity HoldingPlayer; }
}
internal partial class CharacterLoader { public PlayerState state = new(); }
internal class KnockoutRagdoll : MonoBehaviour { public GameObject ragdollCamera; }
internal class JumpScare : MonoBehaviour { }
internal class IntroDirectorController : MonoBehaviour { public bool isPlaying { get; set; } }
internal class OutfitPreviewLoader : MonoBehaviour { }
internal class ManorMirrorController : MonoBehaviour { }
namespace Horror { internal class Menu : MonoBehaviour { } }
internal class ColorGradingController : UnityEngine.Object
{
    public object fadeExposureCo { get; set; }
    public UnityEngine.Rendering.PostProcessing.ColorGrading colorGrading { get; set; }
}
internal class ManorDeadRealmTrigger : UnityEngine.Object { public bool IsInDeadRealm { get; set; } }
namespace UnityEngine.Playables
{
    internal enum PlayState { Paused, Playing }
    internal class PlayableDirector : Object { public PlayState state { get; set; } }
}
internal class AzazelNathanBehaviour : SurvivalAzazelBehaviour { public GameObject dropPlayerCamera; }
internal class Survival : MonoBehaviour
{
    public GameObject m_Azazel;
    public GameObject m_winEnding, m_failEnding1, m_failEnding2, m_failEnding3, m_winEndingDialogue;
    public ManorDeadRealmTrigger ManorDeadRealmTrigger { get; set; }
    public UnityEngine.Playables.PlayableDirector m_IntroDirector { get; set; }
    public bool ScarePlaying;
    public bool IsJumpScarePlaying() => ScarePlaying;
    public Camera m_mainCamera, m_endingCamera;
    public GameObject m_activeEnding;
    public readonly List<GameObject> Carried = [];
    public void onHayCarried(GameObject item) => Carried.Add(item);
    public void onHayDropped(GameObject item) => Carried.Remove(item);
    public bool m_endingPlaying { get; set; }
    public bool m_startingToPlayFailEnding { get; set; }
}
internal partial class NolanBehaviour
{
    public Survival m_Survival { get; set; }
    public BoltEntity entity;
    public GameUI gameUI;
    public ColorGradingController colorGradingController { get; set; }
    public Opsive.UltimateCharacterController.Traits.Attribute poisonAttribute = new();
    public bool annaEnraged { get; set; }
    public bool Carried, jumpScareActive;
    public bool inputDisabledFromKnockout { get; set; }
    public Opsive.UltimateCharacterController.Character.Abilities.Ability crawlAbility = new();
    public Transform transform = new GameObject("player").transform;
    public HashSet<Transform> Hits = [];
    public bool FocusHitAI(Transform other) => Hits.Contains(other);
    public bool IsBeingCarried() => Carried;
    public int obstaclesLayerMask = 1;
}
internal partial class SurvivalDemonBehaviour
{
    public BoltEntity entity, victim;
    public bool staggered { get; set; }
    public BoltEntity GetHeldPlayer() => victim;
    public void LetGoOfPlayer() => victim = null;
}
internal partial class SurvivalAzazelBehaviour
{
    public KnockoutRagdoll knockoutRagdoll;
    public BoltEntity entity;
    public Collider m_CapsuleCollider { get; set; }
    public bool m_IsEnraged { get; set; }
    public bool IsEnraged() => m_IsEnraged;
    public bool Immune, Calming;
    public MapController mapController = new();
    public SurvivalObjectBurnController burnController = new();
    public EnemyState state = new();
    public bool HasEnragedEyes() => Immune;
    public bool IsCalmingDown() => Calming;
}
internal class AzazelZaraBehaviour : SurvivalAzazelBehaviour { }
internal class EnemyState
{
    public int AbilityIndex { get; set; }
    public bool IsHidden { get; set; }
    public bool MultipleFocus { get; set; }
    public int AbilityIntData;
}
internal class InnWebController : MonoBehaviour
{
    public BoltEntity entity;
    public ObjectState state = new();
    public GameObject webParent = new("web");
    public Collider playerBlockingCollider = new();
    public float fryDuration, timeToFry;
}
internal class ManorLumpController : MonoBehaviour
{
    public BoltEntity entity;
    public ObjectState state = new();
    public Transform lump = new GameObject("lump").transform;
    public Collider triggerCollider = new();
    public float fryDuration, timeToFry, TIME_TO_KNOCKOUT;
    public class _WaitToKnockout_d__68
    {
        public ManorLumpController __4__this;
        public BoltEntity player;
        public float _duration_5__2;
    }
}
internal sealed class AttributeValue<T>
{
    public T Value;
    public string Name { get; set; }
}
internal class MapController : MonoBehaviour
{
    public int Progress;
    public int GetMapProgress() => Progress;
}
internal class SurvivalObjectBurnController : MonoBehaviour
{
    public int Burnt;
    public int NumBurntObjects() => Burnt;
}
namespace BehaviorDesigner.Runtime
{
    internal class GlobalVariables : MonoBehaviour
    {
        public static GlobalVariables Instance;
        public Dictionary<string, UnityEngine.Object> Values = [];
        public UnityEngine.Object GetVariable(string key) => Values.GetValueOrDefault(key);
    }
    internal class SharedIntList : UnityEngine.Object { public List<int> Value; }
    internal class SharedBool : UnityEngine.Object { public bool Value { get; set; } }
    internal class SharedFloat : UnityEngine.Object { public float Value; }
    internal class SharedGameObject : UnityEngine.Object { public GameObject Value { get; set; } }
    internal class Behavior : MonoBehaviour {
        public Dictionary<string, UnityEngine.Object> Variables = new();
        public UnityEngine.Object GetVariable(string name) => Variables.GetValueOrDefault(name);
        public bool isPaused; public bool enabled = true; public int Group { get; set; } }
    internal class BehaviorManager : MonoBehaviour
    {
        public static BehaviorManager instance;
        public List<BehaviorTree> BehaviorTrees = new();
        public List<Tasks.Task> GetTaskList(Behavior owner) => BehaviorTrees.Find(t => t.behavior == owner)?.taskList;
        public class BehaviorTree
        {
            public Behavior behavior = new();
            public bool destroyBehavior;
            public List<Stack<int>> activeStack = [];
            public List<Tasks.Task> taskList = [];
        }
    }
}
namespace BehaviorDesigner.Runtime.Tasks
{
    internal class Task { public T TryCast<T>() where T : class => this as T; }
    internal class Wait : Task
    {
        public Behavior Owner { get; set; }
        public AttributeValue<float> waitTime = new();
        public float startTime, waitDuration;
    }
    internal class PlayersFocusingMeWait : Task
    {
        public Behavior Owner { get; set; }
        public AttributeValue<float> waitTime = new();
        public AttributeValue<int> numPlayersFocusingMe = new();
        public AttributeValue<List<GameObject>> players = new();
        public float waitDuration;
    }
    internal class ShouldCalmDown : Task
    {
        public AttributeValue<bool> disableCalmDown = new();
        public AttributeValue<int> staggerCount = new();
        public AttributeValue<List<int>> staggersToCalmDown = new();
        public MapController mapController;
        public SurvivalObjectBurnController burnController;
    }
}

namespace BehaviorDesigner.Runtime.Tasks.Unity.SharedVariables
{
    internal class CompareSharedBool : Task
    {
        public Behavior Owner = new();
        public AttributeValue<bool> variable = new(), compareTo = new();
    }
}
