// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;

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
