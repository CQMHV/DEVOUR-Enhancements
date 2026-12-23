// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace UnityEngine
{
    internal record struct Vector4(float x, float y, float z, float w);
    internal struct LayerMask
    {
        public int value { get; set; }
        public static int NameToLayer(string layer) => layer switch
        {
            "Default" => 0, "Water" => 4, "DoorFrame" => 11, "TranslucentObstacle" => 12,
            "IgnoreAudioOcclusion" => 18, "StairsSlope" => 21, "StairsStep" => 22, "MovingPlatform" => 27,
            _ => -1
        };
        public static int GetMask(string[] names) => names.Aggregate(0, (mask, name) =>
            NameToLayer(name) >= 0 ? mask | 1 << NameToLayer(name) : mask);
    }

    internal partial class Mesh
    {
        public Vector3[] RouteVertices { get; private set; } = [];
        public Vector2[] RouteUV { get; private set; } = [];
        public int[] RouteIndices { get; private set; } = [];
        public void SetVertices(Il2CppStructArray<Vector3> values, int start, int count)
        {
            RouteVertices = values.AsSpan().Slice(start, count).ToArray();
            vertexCount = count;
        }
        public void SetUVs(int channel, Il2CppStructArray<Vector2> values, int start, int count)
        {
            if (channel != 0 || count != vertexCount) throw new InvalidOperationException();
            RouteUV = values.AsSpan().Slice(start, count).ToArray();
        }
        public void SetTriangles(Il2CppStructArray<int> values, int start, int count, int part, bool calculate, int first)
        {
            RouteIndices = values.AsSpan().Slice(start, count).ToArray();
            if (part != 0 || !calculate || first != 0 || count % 3 != 0 || RouteIndices.Any(i => i < 0 || i >= vertexCount))
                throw new InvalidOperationException("Invalid ribbon");
            subMeshCount = 1;
        }
    }
}

namespace Il2CppSystem.Collections.Generic
{
    internal class List<T> : System.Collections.Generic.List<T> { }
}

namespace Pathfinding
{
    internal class CompletedPath { public ushort pathID = 1; }
    internal class Seeker { public CompletedPath prevPath = new(); }
    internal class AIBase : MonoBehaviour
    {
        public bool updatePosition = true;
        public Vector3 simulatedPosition;
    }
    internal class RichAI : AIBase
    {
        public float maxSpeed = 1;
        public Seeker seeker = new();
        public bool hasPath { get; set; } = true;
        public bool pathPending { get; set; }
        public bool isStopped { get; set; }
        public bool reachedEndOfPath { get; set; }
        public bool traversingOffMeshLink { get; set; }
        public bool Stale { get; set; }
        public int Queries { get; private set; }
        public Vector3[] Corners { get; set; } = [];
        public void GetRemainingPath(Il2CppSystem.Collections.Generic.List<Vector3> points, out bool stale)
        {
            Queries++;
            stale = Stale;
            points.AddRange(Corners);
        }
    }
}

namespace BehaviorDesigner.Runtime.Tasks
{
    internal enum TaskStatus { Inactive, Failure, Success, Running }
}

namespace BehaviorDesigner.Runtime.Tasks.Movement.AstarPathfindingProject
{
    internal class AnnaPursue : Task
    {
        public Behavior Owner;
        public nint Pointer => GetHashCode();
        public AttributeValue<GameObject> target = new();
        public SharedBool isSeekingUnreachablePlayer = new();
        public SurvivalAzazelBehaviour azazelBehaviour { get; set; }
        public Pathfinding.RichAI richAI { get; set; }
        public void OnStart() { }
        public TaskStatus OnUpdate() => TaskStatus.Running;
        public void OnEnd() { }
    }
    internal class AnnaWander : Task
    {
        public SharedBool isSeekingHidingSpot = new();
    }
    internal class GoatFlee : Task { public Behavior Owner; }
    internal class AdvancedSeek : Task
    {
        public Behavior Owner;
        public SharedFloat arriveDistance = new();
        public AttributeValue<GameObject> target = new();
        public AttributeValue<Vector3> targetPosition = new();
    }
}

namespace BehaviorDesigner.Runtime.Tasks.Movement
{
    internal class CanSeePlayer
    {
        public nint Pointer { get; set; }
        public GameObject gameObject { get; set; }
        public AttributeValue<GameObject> returnedObject = new();
    }
    internal class CanSeeOtherSurvivalPlayer
    {
        public nint Pointer { get; set; }
        public GameObject gameObject { get; set; }
        public AttributeValue<GameObject> otherPlayerToChase = new();
    }
}
