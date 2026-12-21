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
        public static float time = default;
        public static int frameCount = default;
    }
    internal enum HumanBodyBones { Chest }
    internal class Avatar : Object { public bool isValid = true; }
    internal class Animator : MonoBehaviour
    {
        public Avatar avatar = new();
        public bool isHuman = true;
        public Transform Chest = default;
        public Transform GetBoneTransform(HumanBodyBones bone) => Chest;
    }
    internal struct Ray { }
    internal partial class Camera
    {
        public Ray ViewportPointToRay(Vector3 point) => new();
        public static CameraCallback onPreRender = default;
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
        public bool enabled = true;
        public Bounds bounds = default;
        public bool Aimed { get; set; }
        public bool Raycast(Ray ray, out RaycastHit hit, float range) { hit = default; return Aimed; }
    }
    internal struct RaycastHit { public Collider collider; public Vector3 point { get; set; } }
    internal static class Physics
    {
        public static Func<Vector3, Collider> Obstacle = default;
        public static bool Linecast(Vector3 origin, Vector3 end, out RaycastHit hit, int layers, QueryTriggerInteraction mode)
        {
            hit = new RaycastHit { collider = Obstacle?.Invoke(end) };
            return hit.collider;
        }
    }
    internal class Font : Object { }
    internal class CanvasGroup : MonoBehaviour { }
    internal enum TextAnchor { MiddleCenter }
    internal class RectTransform : Transform
    {
        public Vector2 anchorMin = default, anchorMax = default, sizeDelta, anchoredPosition = default;
        public Vector3 localScale = default;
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
        public bool raycastTarget = true, enabled = default;
        public Color color;
        public float fillAmount;
        public RectTransform rectTransform => (RectTransform)transform;
    }
    internal class Text : MonoBehaviour
    {
        public Font font = default;
        public Color color = default;
        public string text = default;
        public bool raycastTarget = true, supportRichText = default, resizeTextForBestFit = default;
        public int fontSize = default, resizeTextMinSize = default, resizeTextMaxSize = default;
        public TextAnchor alignment = default;
    }
    internal class Outline : MonoBehaviour
    {
        public Color effectColor = default;
        public Vector2 effectDistance = default;
    }
}
namespace Opsive.UltimateCharacterController.UI
{
    internal class SurvivalMessageMonitor : MonoBehaviour
    {
        public UnityEngine.UI.Image m_LongInteractIcon = default, m_LongInteractIconBG = default;
        public UnityEngine.UI.Text m_Text = default;
    }
}
internal class GameUI : MonoBehaviour
{
    public CanvasGroup messageMonitorCanvasGroup = default;
    public UnityEngine.UI.Image m_beingRevivedIcon { get; set; }
    public bool Open = default;
    public bool UIOpen() => Open;
}
namespace Photon.Bolt
{
    internal record struct NetworkId(ulong PackedValue);
    internal static class BoltNetwork
    {
        public static bool IsSinglePlayer, IsServer, IsRunning;
        public static BoltEntity FindEntity(NetworkId id) =>
            UnityEngine.Object.Scene.OfType<BoltEntity>().FirstOrDefault(b => b.NetworkId == id);
    }
    internal class PlayerState { public float Poison = default; }
    internal class ObjectState { public bool On = true; public BoltEntity HoldingPlayer = default; }
}
internal partial class CharacterLoader { public PlayerState state = new(); }
internal partial class NolanBehaviour
{
    public BoltEntity entity = default;
    public GameUI gameUI = default;
    public AttributeValue<float> poisonAttribute = new();
    public bool annaEnraged { get; set; }
    public bool Carried = default, jumpScareActive = default;
    public Transform transform = new GameObject("player").transform;
    public HashSet<Transform> Hits = [];
    public bool FocusHitAI(Transform other) => Hits.Contains(other);
    public bool IsBeingCarried() => Carried;
    public int obstaclesLayerMask = 1;
}
internal partial class SurvivalDemonBehaviour
{
    public BoltEntity entity = default, victim = default;
    public bool staggered { get; set; }
    public BoltEntity GetHeldPlayer() => victim;
}
internal partial class SurvivalAzazelBehaviour
{
    public BoltEntity entity = default;
    public Collider m_CapsuleCollider { get; set; }
    public bool m_IsEnraged { get; set; }
    public bool IsEnraged() => m_IsEnraged;
    public bool Immune = default, Calming = default;
    public MapController mapController = new();
    public SurvivalObjectBurnController burnController = new();
    public EnemyState state = new();
    public bool HasEnragedEyes() => Immune;
    public bool IsCalmingDown() => Calming;
}
internal class AzazelZaraBehaviour : SurvivalAzazelBehaviour { }
internal class EnemyState
{
    public bool IsHidden { get; set; }
    public bool MultipleFocus { get; set; }
    public int AbilityIntData = default;
}
internal class InnWebController : MonoBehaviour
{
    public BoltEntity entity = default;
    public ObjectState state = new();
    public GameObject webParent = new("web");
    public Collider playerBlockingCollider = new();
    public float fryDuration = default, timeToFry = default;
}
internal class ManorLumpController : MonoBehaviour
{
    public BoltEntity entity = default;
    public ObjectState state = new();
    public Transform lump = new GameObject("lump").transform;
    public Collider triggerCollider = new();
    public float fryDuration = default, timeToFry = default, TIME_TO_KNOCKOUT = default;
    public class _WaitToKnockout_d__68
    {
        public ManorLumpController __4__this = default;
        public BoltEntity player = default;
        public float _duration_5__2 = default;
    }
}
internal sealed class AttributeValue<T>
{
    public T Value = default;
    public string Name { get; set; }
}
internal class MapController : MonoBehaviour
{
    public int Progress = default;
    public int GetMapProgress() => Progress;
}
internal class SurvivalObjectBurnController : MonoBehaviour
{
    public int Burnt = default;
    public int NumBurntObjects() => Burnt;
}
namespace BehaviorDesigner.Runtime
{
    internal class GlobalVariables : MonoBehaviour
    {
        public static GlobalVariables Instance = default;
        public Dictionary<string, UnityEngine.Object> Values = [];
        public UnityEngine.Object GetVariable(string key) => Values.GetValueOrDefault(key);
    }
    internal class SharedIntList : UnityEngine.Object { public List<int> Value = default; }
    internal class SharedBool : UnityEngine.Object { public bool Value { get; set; } }
    internal class SharedFloat : UnityEngine.Object { public float Value = default; }
    internal class Behavior : MonoBehaviour { public bool isPaused = default; }
    internal class BehaviorManager : MonoBehaviour
    {
        public static BehaviorManager instance = default;
        public List<BehaviorTree> BehaviorTrees = new();
        public List<Tasks.Task> GetTaskList(Behavior owner) => BehaviorTrees.Find(t => t.behavior == owner)?.taskList;
        public class BehaviorTree
        {
            public Behavior behavior = new();
            public bool destroyBehavior = default;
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
        public AttributeValue<float> waitTime = new();
        public float startTime = default, waitDuration = default;
    }
    internal class PlayersFocusingMeWait : Task
    {
        public Behavior Owner { get; set; }
        public AttributeValue<float> waitTime = new();
        public AttributeValue<int> numPlayersFocusingMe = new();
        public AttributeValue<List<GameObject>> players = new();
        public float waitDuration = default;
    }
    internal class ShouldCalmDown : Task
    {
        public AttributeValue<bool> disableCalmDown = new();
        public AttributeValue<int> staggerCount = new();
        public AttributeValue<List<int>> staggersToCalmDown = new();
        public MapController mapController = default;
        public SurvivalObjectBurnController burnController = default;
    }
}
