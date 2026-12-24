// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using Opsive.UltimateCharacterController.Character;
using Opsive.UltimateCharacterController.Character.Abilities;
using Opsive.UltimateCharacterController.Camera;

namespace BepInEx.Configuration
{
    public static class TomlTypeConverter
    {
        public static string ConvertToString(object value, Type _) =>
            Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
    }
    public abstract class ConfigEntryBase(ConfigFile file, ConfigDescription description)
    {
        public ConfigFile ConfigFile { get; } = file;
        public (string Section, string Key) Definition { get; set; }
        public object DefaultValue { get; init; }
        public abstract object BoxedValue { get; set; }
        public string GetSerializedValue() => TomlTypeConverter.ConvertToString(BoxedValue, SettingType);
        public Type SettingType => BoxedValue.GetType();
        public ConfigDescription Description { get; } = description;
    }
    public class ConfigEntry<T>(ConfigFile file, T initial, ConfigDescription description) : ConfigEntryBase(file, description)
    {
        private T value = initial;
        public T Value
        {
            get => value;
            set
            {
                this.value = value;
                if (ConfigFile.Disk && ConfigFile.SaveOnConfigSet) ConfigFile.Save();
            }
        }
        public override object BoxedValue { get => Value; set => Value = (T)value; }
    }
    public class ConfigFile
    {
        private static readonly Dictionary<string, Dictionary<(string, string), object>> files = new();
        public string ConfigFilePath { get; } = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "test.cfg");
        public bool Disk { get; }
        public ConfigFile() { }
        public ConfigFile(string path, bool saveOnInit)
        {
            Disk = true;
            ConfigFilePath = path;
            if (files.TryGetValue(path, out var entries)) Persisted = entries;
            if (saveOnInit) Save();
        }
        public readonly Dictionary<(string, string), ConfigEntryBase> Entries = [];
        public Dictionary<(string, string), object> Persisted { get; init; } = [];
        public bool SaveOnConfigSet { get; set; } = true;
        public bool GenerateSettingDescriptions { get; set; } = true;
        public int Saves { get; private set; }
        public void Save()
        {
            Saves++;
            if (Disk) files[ConfigFilePath] = Entries.ToDictionary(p => p.Key, p => p.Value.BoxedValue);
        }
        public ConfigEntry<T> Bind<T>(string section, string key, T value, string description) =>
            Bind(section, key, value, new ConfigDescription(description));
        public ConfigEntry<T> Bind<T>(string section, string key, T value, ConfigDescription description)
        {
            var entry = new ConfigEntry<T>(this, value, description) { Definition = (section, key), DefaultValue = value };
            if (Persisted.TryGetValue((section, key), out var saved)) entry.BoxedValue = saved;
            Entries.Add((section, key), entry);
            return entry;
        }
    }
    public class ConfigDescription(string name, object range = null, params object[] tags)
    {
        public string Description { get; } = name;
        public object AcceptableValues { get; } = range;
        public object[] Tags { get; } = tags;
    }
    internal abstract class AcceptableValueBase(Type type)
    {
        public Type ValueType => type;
        public abstract bool IsValid(object value);
        public abstract object Clamp(object value);
        public abstract string ToDescriptionString();
    }
    internal class AcceptableValueRange<T>(T min, T max) : AcceptableValueBase(typeof(T)) where T : IComparable<T>
    {
        public T MinValue => min;
        public T MaxValue => max;
        public override bool IsValid(object value) => value is T t && t.CompareTo(min) >= 0 && t.CompareTo(max) <= 0;
        public override object Clamp(object value) => IsValid(value) ? value : min;
        public override string ToDescriptionString() => "";
    }
}
namespace Devour.ModSettingsMenu
{
    internal static class Plugin
    {
        internal static void Report(Exception error) => throw new Exception("Unexpected menu error", error);
    }
}
namespace Devour.Enhancements
{
    internal class Plugin
    {
        public static Settings Options { get; set; }
        public static readonly List<string> Messages = new();
        public static void LogError(Exception e) => throw new Exception("Unexpected error", e);
        public static void LogInfo(string message) => Messages.Add(message);
    }
}
namespace Il2CppSystem
{
    internal record Delegate(object Value)
    {
        public static Delegate Combine(Camera.CameraCallback first, Camera.CameraCallback second) =>
            new(new Camera.CameraCallback(first?.Handler + second.Handler));
        public static Delegate Remove(Camera.CameraCallback first, Camera.CameraCallback second) =>
            first?.Handler - second.Handler is { } result ? new(new Camera.CameraCallback(result)) : null;
        public T Cast<T>() => (T)Value;
    }
}
namespace Il2CppInterop.Runtime.InteropTypes.Arrays
{
    internal sealed class Il2CppStructArray<T>(int length) : Il2CppSystem.Object
    {
        public int Length => length;
        public readonly T[] Data = new T[length];
        public Il2CppStructArray(T[] values) : this(values.Length) => Data = values;
        public Span<T> AsSpan() => Data;
        public T this[int i] => Data[i];
    }
}
namespace UnityEngine.SceneManagement
{
    internal record struct Scene(int handle);
    internal static class SceneManager
    {
        public static int Current;
        public static Scene GetActiveScene() => new(Current);
    }
}
namespace UnityEngine
{
    using Il2CppInterop.Runtime.InteropTypes.Arrays;

    internal partial class Object
    {
        public bool Alive = true;
        public static Mesh Instantiate(Mesh mesh) => new();
        public static void Destroy(Object value) => value.Alive = false;
        public static implicit operator bool(Object o) => o?.Alive == true;
        public bool isActiveAndEnabled = true;
        public static Object[] Scene = [];
        public static T FindObjectOfType<T>() => FindObjectsOfType<T>().FirstOrDefault();
        public static T[] FindObjectsOfType<T>(bool includeInactive = false) => Scene.OfType<T>()
            .Where(item => includeInactive || item is not MonoBehaviour component || component.gameObject.activeInHierarchy)
            .ToArray();
        public int GetInstanceID() => GetHashCode();
        public T TryCast<T>() where T : class => this as T;
        public Object Component;
        public Object[] Children = [];
        public T[] GetComponentsInChildren<T>(bool inactive = false)
        {
            IEnumerable<Object> objects = Children;
            if (this is MonoBehaviour root)
                objects = objects.Concat(Scene.OfType<MonoBehaviour>().Where(part =>
                    part.transform.IsChildOf(root.transform) && (inactive || part.gameObject.activeInHierarchy)));
            return objects.Distinct().OfType<T>().ToArray();
        }
        public T GetComponent<T>() where T : class => this as T ?? Component as T ?? Children.OfType<T>().FirstOrDefault();
    }
    internal static partial class Time { public static float unscaledTime { get; set; } }
    internal class Transform : Object
    {
        public Object Owner;
        public GameObject gameObject => (GameObject)Owner;
        public Transform parent => Parent;
        public bool IsChildOf(Transform t) => t == this || (Parent && Parent.IsChildOf(t));
        public Vector3 position;
        public Vector3 forward = new(0, 0, 1);
        public Vector3 lossyScale = new(1, 1, 1);
        public Vector3 TransformPoint(Vector3 point) => new(position.x + point.x * lossyScale.x,
            position.y + point.y * lossyScale.y, position.z + point.z * lossyScale.z);
        public Matrix4x4 localToWorldMatrix => new(1, position, lossyScale);
        public Transform Parent;
        public int Sibling = 1;
        public int GetSiblingIndex() => Sibling;
        public void SetSiblingIndex(int index) => Sibling = index;
        public void SetParent(Transform parent, bool world) => Parent = parent;
    }
    internal partial class GameObject : Object
    {
        public SceneManagement.Scene scene { get; set; }
        public static List<GameObject> Created = [];
        public T[] GetComponents<T>() => Children.OfType<T>().ToArray();
        public Transform transform = new();
        public int layer;
        public T GetComponentInParent<T>() where T : class
        {
            for (var t = transform; t; t = t.Parent)
                if (t.Owner?.GetComponent<T>() is { } found) return found;
            return null;
        }
        public bool activeInHierarchy => isActiveAndEnabled && Alive;
        public string name { get; }
        public GameObject(string name)
        {
            this.name = name;
            transform.Owner = this;
            if (name == "Item highlight") Created.Add(this);
        }
        public void SetActive(bool value)
        {
            if (isActiveAndEnabled == value) return;
            isActiveAndEnabled = value;
            if (value && GetComponent<Outline>() is { } outline)
            {
                if (!outline.instantiateInSetup && outline.Setups == 0) outline.Setup();
                if (!outline.enableOnSetup) outline.SetMaterials();
            }
        }
        public T AddComponent<T>() where T : MonoBehaviour, new()
        {
            var value = new T { gameObject = this };
            Children = [.. Children, value];
            return value;
        }
    }
    internal class Component : Object { }
    internal class MonoBehaviour : Component
    {
        public GameObject gameObject = new("test");
        public Transform transform => gameObject.transform;
        public T GetComponentInParent<T>(bool includeInactive = false) where T : class
        {
            for (var t = transform; t; t = t.Parent)
                if (t.Owner?.GetComponent<T>() is { } found) return found;
            return null;
        }
    }
    internal enum CameraType { Game, SceneView, Preview, Reflection }
    internal enum CameraClearFlags { Skybox, SolidColor, Depth, Nothing }
    internal partial class Camera : MonoBehaviour
    {
        public CameraType cameraType;
        public CameraClearFlags clearFlags;
        public Object targetTexture;
        public bool orthographic;
        public static Camera main;
        public int cullingMask = -1;
        public Matrix4x4 projectionMatrix = new(1, default, default);
        public readonly Dictionary<Rendering.CameraEvent, Rendering.CommandBuffer> Buffers = new();
        public Rendering.CommandBuffer Buffer => Buffers.Values.SingleOrDefault();
        public void AddCommandBuffer(Rendering.CameraEvent stage, Rendering.CommandBuffer commands)
        {
            if (commands.Tone && commands.Pass != (stage == Rendering.CameraEvent.AfterForwardAlpha ? 0 : 1))
                throw new Exception("tone shader pass in wrong stage");
            Buffers.Add(stage, commands);
        }
        public void RemoveCommandBuffer(Rendering.CameraEvent stage, Rendering.CommandBuffer commands)
        {
            if (!Buffers.Remove(stage, out var value) || value != commands) throw new Exception("wrong command buffer");
        }
        public bool stereoEnabled { get; set; }
        public static CameraCallback onPreCull, onPostRender;
        internal class CameraCallback(Action<Camera> callback)
        {
            public Action<Camera> Handler => callback;
            public static implicit operator CameraCallback(Action<Camera> callback) => new(callback);
            public void Invoke(Camera camera) => callback(camera);
        }
    }
    internal record struct Color(float r, float g, float b, float a)
    {
        public static Color white => new(1, 1, 1, 1);
    }
    internal record struct Vector3(float x, float y, float z)
    {
        public static Vector3 up => new(0, 1, 0);
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x+b.x, a.y+b.y, a.z+b.z);
        public static Vector3 one => new(1, 1, 1);
        public static Vector3 operator *(Vector3 v, float f) => new(v.x*f, v.y*f, v.z*f);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x-b.x, a.y-b.y, a.z-b.z);
        public float sqrMagnitude => x*x + y*y + z*z;
    }
    internal record struct Matrix4x4(float m11, Vector3 Origin, Vector3 Scale)
    {
        public static Matrix4x4 identity => new(1, default, Vector3.one);
        public Vector3 MultiplyPoint3x4(Vector3 point) => new(
            Origin.x + Scale.x * point.x, Origin.y + Scale.y * point.y, Origin.z + Scale.z * point.z);
    }
    internal record struct Plane;
    internal record struct Bounds(Vector3 center, Vector3 size);
    internal static class QualitySettings { public static float lodBias = 1; }
    internal static class GeometryUtility
    {
        public static void CalculateFrustumPlanes(Camera camera, Il2CppStructArray<Plane> planes)
        {
            if (!camera || planes.Length != 6) throw new InvalidOperationException();
        }
        public static bool TestPlanesAABB(Il2CppStructArray<Plane> planes, Bounds bounds) =>
            planes.Length == 6 && bounds.center.z + bounds.size.z * .5f >= 0;
    }
    internal class Renderer : MonoBehaviour
    {
        public Bounds bounds = new(default, new(1, 1, 1));
        public Rendering.ShadowCastingMode shadowCastingMode;
        public bool enabled = true, forceRenderingOff = false, allowOcclusionWhenDynamic = true;
    }
    internal class MeshRenderer : Renderer
    {
        public bool isPartOfStaticBatch = false, receiveShadows;
        public Material[] sharedMaterials;
    }
    internal class SkinnedMeshRenderer : Renderer
    {
        public Mesh sharedMesh = new();
        public int Bakes;
        public bool isVisible = true;
        public void BakeMesh(Mesh target, bool useScale)
        {
            if (!target || target == sharedMesh || !target.Dynamic ||
                target.indexFormat != sharedMesh.indexFormat) throw new InvalidOperationException("Invalid bake");
            // Unity 2022.3 keeps the renderer scale in the snapshot unless
            // useScale requests compensation. Track one posed vertex per mesh.
            var p = sharedMesh.Sample;
            var scale = transform.lossyScale;
            target.Sample = useScale ? p : new(p.x * scale.x, p.y * scale.y, p.z * scale.z);
            target.Source = this;
            target.subMeshCount = sharedMesh.subMeshCount;
            target.vertexCount = sharedMesh.vertexCount;
            Bakes++;
        }
    }
    internal record LOD(Renderer[] renderers, float screenRelativeTransitionHeight = 0);
    internal class LODGroup(params LOD[] levels) : MonoBehaviour
    {
        public bool enabled = true;
        public Vector3 localReferencePoint = default;
        public float size = 2;
        public LOD[] GetLODs() => levels;
    }
    internal partial class Mesh : Object
    {
        public string name = "plain";
        public Vector3 Sample = new(.14f, 1.7f, -.22f);
        public bool isReadable = true, Dynamic;
        public int subMeshCount = 1, vertexCount = 3, indexFormat;
        public SkinnedMeshRenderer Source;
        public void MarkDynamic() => Dynamic = true;
        public void Clear(bool keepVertexLayout) { vertexCount = subMeshCount = 0; }
    }
    internal class MeshFilter : MonoBehaviour { public Mesh sharedMesh; }
    internal enum HideFlags { None, HideAndDontSave }
    internal enum FilterMode { Point }
    internal enum RenderTextureFormat { ARGBHalf }
    internal enum RenderTextureReadWrite { Linear }
    internal class AssetBundle : Object
    {
        public static AssetBundle Current;
        public static AssetBundle LoadFromMemory(byte[] data) =>
            data.AsSpan().StartsWith("UnityFS"u8) ? Current = new() : throw new Exception("invalid bundle");
        public T LoadAsset<T>(string path) where T : class => path is "Assets/Tone.shader" or "Assets/Route.shader" ? new Shader() as T : null;
        public void Unload(bool all) { if (all) Current = null; }
    }
    internal sealed class Shader : Object
    {
        public bool isSupported => true;
        public static int PropertyToID(string name) => name.GetHashCode();
    }
    internal class Material : Object
    {
        public Shader shader = new();
        public string Source;
        public HideFlags hideFlags;
        public Material(Shader source) => shader = source;
        public Material() { }
        public Material(Material original) => Source = original.Source;
        public Dictionary<string, float> Numbers = new();
        public Color Tint;
        public int WidthWrites;
        public void SetFloat(string name, float value)
        {
            if (name == "_OutlineWidth") WidthWrites++;
            Numbers[name] = value;
        }
        public void SetColor(string name, Color color) => Tint = color;
        public Vector4 Viewer { get; private set; }
        public void SetVector(string name, Vector4 value)
        {
            if (name != "_Viewer") throw new InvalidOperationException();
            Viewer = value;
        }
        public bool HasDistance = true;
        public float Distance = 2;
        public bool HasProperty(int id) => id == Shader.PropertyToID("_MaxVisDistance") && HasDistance;
        public float GetFloat(int id) => HasProperty(id) ? Distance : throw new InvalidOperationException();
        public void SetFloat(int id, float value)
        {
            if (!HasProperty(id)) throw new InvalidOperationException();
            Distance = value;
        }
    }
    internal class Light : Object
    {
        public float range, intensity, spotAngle;
        public Color color;
    }
}
namespace UnityEngine.Rendering
{
    internal enum ShadowCastingMode { Off, ShadowsOnly }
    internal enum CompareFunction { LessEqual = 4, Always = 8 }
    internal enum CameraEvent { AfterForwardAlpha, AfterImageEffects }
    internal enum BuiltinRenderTextureType { CameraTarget }
    internal record struct RenderTargetIdentifier(int Id)
    {
        public RenderTargetIdentifier(BuiltinRenderTextureType type) : this(-1) { }
    }
    internal class CommandBuffer
    {
        public Material Tone;
        public int Pass;
        private int temporary;
        private bool copied;
        public void GetTemporaryRT(int id, int width, int height, int depth, FilterMode filter, RenderTextureFormat format, RenderTextureReadWrite read)
        {
            if (width != -1 || height != -1 || depth != 0) throw new Exception("invalid HDR target");
            temporary = id;
        }
        public void Blit(RenderTargetIdentifier from, RenderTargetIdentifier to) => copied = from.Id == -1 && to.Id == temporary;
        public void Blit(RenderTargetIdentifier from, RenderTargetIdentifier to, Material material, int pass)
        {
            if (!copied || from.Id != temporary || to.Id != -1 || pass is < 0 or > 1) throw new Exception("invalid tone pass");
            Pass = pass;
            Tone = material;
        }
        public void ReleaseTemporaryRT(int id)
        {
            if (!Tone || temporary != id) throw new Exception("invalid RT cleanup");
            temporary = 0;
        }
        public string name;
        public bool Released;
        public int sizeInBytes => Calls.Count * 8;
        public List<(Mesh Mesh, Matrix4x4 Matrix, Material Material, int Part)> Calls = new();
        public void DrawMesh(Mesh mesh, Matrix4x4 matrix, Material material, int part)
        {
            if (!mesh || (!mesh.Source && mesh.RouteIndices.Length == 0) || part < 0 || part >= mesh.subMeshCount)
                throw new InvalidOperationException();
            Calls.Add((mesh, matrix, material, part));
        }
        public void Release() => Released = true;
        public void Clear() => Calls.Clear();
    }
}
namespace UnityEngine
{
    internal static class Resources
    {
        public static T Load<T>(string path) where T : class => new Material { Source = path } as T;
    }
}
internal partial class SurvivalAzazelBehaviour : MonoBehaviour { }
internal partial class SurvivalDemonBehaviour : MonoBehaviour { }
internal class PurgatoryGhostBehaviour : MonoBehaviour { }
internal class PurgatoryCorpseBehaviour : MonoBehaviour { }
internal class GoatBehaviour : MonoBehaviour
{
    public Photon.Bolt.BoltEntity entity { get; set; }
}
internal class DollBehaviour : GoatBehaviour { public SkinnedMeshRenderer[] HeadRenderers = [new()]; }
internal class DollHeadBehaviour : MonoBehaviour { }
internal class SurvivalRitualBookController : MonoBehaviour { public Outline outline = new(); }
internal class ManorHeadController : MonoBehaviour { public Outline outline = new(); }
internal class SurvivalEggController : MonoBehaviour { public Outline outline = new(); }
internal class SpiderBehaviour : MonoBehaviour { public Photon.Bolt.BoltEntity entity { get; set; } }
internal class MonkeyBehaviour : MonoBehaviour { public Photon.Bolt.BoltEntity entity { get; set; } }
internal class GhostBehaviour : MonoBehaviour { public Photon.Bolt.BoltEntity entity { get; set; } }
internal class CrowBehaviour : MonoBehaviour { public Photon.Bolt.BoltEntity entity { get; set; } }
internal class CorpseBehaviour : MonoBehaviour { public Photon.Bolt.BoltEntity entity { get; set; } }
internal class BoarBehaviour : MonoBehaviour { public Photon.Bolt.BoltEntity entity { get; set; } }
internal class AmplifyOutline : MonoBehaviour { public Color outlineColor = new(1, 1, 1, 1); }
namespace Opsive.UltimateCharacterController.Camera
{
    internal class CameraController : UnityEngine.Object { public UnityEngine.Object Character; }
}
namespace Opsive.UltimateCharacterController.Character.Abilities
{
    internal class Ability : UnityEngine.Object { public CharacterLocomotion m_CharacterLocomotion { get; set; } public bool IsActive; }
    internal class Jump : Ability { public float Force; }
}
namespace Opsive.UltimateCharacterController.Character
{
    internal class CharacterLocomotion : UnityEngine.Component
    {
        public Vector3 MoveDirection, MotorAcceleration, MotorAirborneAcceleration, MotorThrottle;
        public bool Grounded = true, m_UseGravity = true, m_StickToGround = true,
            m_DetectHorizontalCollisions = true, m_DetectVerticalCollisions = true;
        public float MotorDamping = 1, GravityAmount, TimeScale = 1;
        public TestLayers m_CharacterLayerManager = new();
        public class TestLayers : UnityEngine.Object { public LayerMask SolidObjectLayers => new() { value = 1 }; }
        public Vector3? Destination { get; private set; }
        public void SetPosition(Vector3 point, bool immediate) => Destination = point;
    }
    internal class UltimateCharacterLocomotion : CharacterLocomotion
    {
        public Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Opsive.UltimateCharacterController.StateSystem.State> States;
        public Ability[] Abilities;
        public TestLookSource LookSource { get; set; } = new();
    }
    internal class TestLookSource { public GameObject GameObject { get; set; } = new("Look source"); }
}
namespace Photon.Bolt
{
    internal partial class BoltEntity : MonoBehaviour
    {
        public bool IsAttached, HasControl, IsOwner, IsControlled;
        public NetworkId NetworkId;
    }
}
internal partial class CharacterLoader : MonoBehaviour
{
    public NolanBehaviour behaviour;
    public Photon.Bolt.BoltEntity entity;
    public Transform hipsTransform;
    public bool hasLoadedOutfit = true;
    public SkinnedMeshRenderer[] skinnedMeshRenderers = [];
}
internal partial class NolanBehaviour : UnityEngine.Object
{
    public bool Crawling, Knockout, InVent;
    public bool IsInVent() => InVent;
    public State purgatoryState = new();
    public bool IsCrawling() => Crawling;
    public bool IsBeingKnockedOut() => Knockout;
    public UltimateCharacterLocomotion locomotion = new();
    public Ability heightChangeAbility = new(), speedChangeAbility = new();
    public Light flashlightSpot = new();
    public bool UV;
    public bool IsFrying() => UV;
}
internal class State { public bool Active; }
internal class Outline : MonoBehaviour
{
    public enum Mode { OutlineAll, OutlineVisible, OutlineHidden, OutlineAndSilhouette, SilhouetteOnly }
    public Mode OutlineMode = Mode.OutlineVisible, Rendered = Mode.OutlineVisible;
    public Renderer[] renderers = [new Renderer()];
    public Material outlineFillMaterial = new();
    public bool Ready = true;
    public static readonly HashSet<Mesh> registeredMeshes = new();
    public bool useInteractEvents, instantiateInSetup, enableOnSetup;
    public float OutlineWidth;
    public Color OutlineColor;
    public int Setups, MaterialInstalls;
    public void Setup()
    {
        Setups++;
        registeredMeshes.Add(gameObject.GetComponent<MeshFilter>().sharedMesh);
    }
    public void SetMaterials() => MaterialInstalls++;
    public bool IsSetup() => Ready && outlineFillMaterial && renderers != null;
    public void Update() => Rendered = OutlineMode;
}
internal class SurvivalInteractable : ObjectInteractable
{
    public string prefabName { get; set; }
    public bool startingCarry, Available = true;
    public class InteractState { public bool DisableInteract { get; set; } public string Metadata { get; set; } }
    public InteractState interactObjectState { get; set; }
    public InteractState PendingState { get; set; }
    public bool IsInteractable()
    {
        interactObjectState ??= PendingState;
        return Available && interactObjectState?.DisableInteract != true;
    }
}
internal class KeyInteractable : MonoBehaviour { public Outline outline = new(); }
internal class PresentMesh : MonoBehaviour { public Outline outline = new(); }
internal class CollectableInteractable : MonoBehaviour
{
    public Outline outlineOverride;
    public PresentMesh presentMesh;
}
internal class RadialBlur : UnityEngine.Object { public float blurStrength; }
namespace UnityEngine.Rendering.PostProcessing
{
    internal class PostProcessRenderContext { public Camera camera; }
    internal class PostProcessBundle { public PostProcessEffectSettings settings; }
    internal class PostProcessLayer : Object
    {
        public LayerMask volumeLayer;
        public PostProcessBundle Bundle = new();
        public PostProcessBundle GetBundle(Type type) => type == typeof(ColorGrading) ? Bundle : null;
    }
    internal class PostProcessVolume : Object { public PostProcessProfile profileRef; }
    internal class PostProcessProfile : Object { public PostProcessEffectSettings[] settings; }
    internal class PostProcessEffectSettings : Object { public bool active = true; }
    internal class BoolParameter { public bool value; }
    internal class FloatParameter { public float value; }
    internal class ColorGrading : PostProcessEffectSettings
    {
        public BoolParameter enabled = new();
        public bool IsEnabledAndSupported(PostProcessRenderContext context) => enabled.value;
        public FloatParameter saturation = new(), postExposure = new();
    }
    internal class Grain : PostProcessEffectSettings;
    internal class ChromaticAberration : PostProcessEffectSettings;
    internal class DepthOfField : PostProcessEffectSettings;
    internal class LensDistortion : PostProcessEffectSettings;
    internal class Vignette : PostProcessEffectSettings;
    internal class Bloom : PostProcessEffectSettings;
    internal class MotionBlur : PostProcessEffectSettings;
}
