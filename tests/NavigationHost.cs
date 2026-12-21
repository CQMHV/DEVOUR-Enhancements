// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;

namespace UnityEngine
{
    internal static class LayerMask
    {
        public static int NameToLayer(string layer) => layer switch
        {
            "Default" => 0, "Water" => 4, "DoorFrame" => 11, "TranslucentObstacle" => 12,
            "IgnoreAudioOcclusion" => 18, "StairsSlope" => 21, "StairsStep" => 22, "MovingPlatform" => 27,
            _ => -1
        };
        public static int GetMask(string[] names) => names.Aggregate(0, (mask, name) =>
            NameToLayer(name) >= 0 ? mask | 1 << NameToLayer(name) : mask);
    }
}

namespace Il2CppSystem.Collections.Generic
{
    internal class List<T> : System.Collections.Generic.List<T> { }
}

namespace Pathfinding
{
    internal class RichAI : MonoBehaviour
    {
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

namespace BehaviorDesigner.Runtime.Tasks.Movement.AstarPathfindingProject
{
    internal class AnnaPursue : Task
    {
        public AttributeValue<GameObject> target = new();
        public SharedBool isSeekingUnreachablePlayer = new();
    }
    internal class AnnaWander : Task
    {
        public SharedBool isSeekingHidingSpot = new();
    }
    internal class AdvancedSeek : Task
    {
        public AttributeValue<GameObject> target = new();
        public AttributeValue<Vector3> targetPosition = new();
    }
}
