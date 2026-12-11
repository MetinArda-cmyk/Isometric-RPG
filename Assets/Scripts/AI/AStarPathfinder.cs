using System.Collections.Generic;
using UnityEngine;

namespace IsometricRPG.AI
{
    public static class AStarPathfinder
    {
        public static List<Vector3> FindPath(AStarGrid grid, Vector3 startPos, Vector3 targetPos, bool smoothPath = true)
        {
            List<Vector3> result = new List<Vector3>();
            if (grid == null)
            {
                result.Add(targetPos);
                return result;
            }

            AStarNode startNode = grid.FindNearestWalkableNode(startPos);
            AStarNode targetNode = grid.FindNearestWalkableNode(targetPos);

            if (!startNode.Walkable || !targetNode.Walkable)
            {
                return result;
            }

            if (startNode == targetNode)
            {
                result.Add(targetNode.WorldPosition);
                return result;
            }

            List<AStarNode> openSet = new List<AStarNode>();
            HashSet<AStarNode> closedSet = new HashSet<AStarNode>();

            startNode.GCost = 0;
            startNode.HCost = GetDistanceCost(startNode, targetNode);
            startNode.Parent = null;
            openSet.Add(startNode);

            while (openSet.Count > 0)
            {
                AStarNode currentNode = openSet[0];
                for (int i = 1; i < openSet.Count; i++)
                {
                    if (openSet[i].FCost < currentNode.FCost ||
                        (openSet[i].FCost == currentNode.FCost && openSet[i].HCost < currentNode.HCost))
                    {
                        currentNode = openSet[i];
                    }
                }

                openSet.Remove(currentNode);
                closedSet.Add(currentNode);

                if (currentNode == targetNode)
                {
                    List<Vector3> rawPath = RetracePath(startNode, targetNode);
                    return smoothPath ? SmoothPath(startPos, rawPath, grid.ObstacleMask, grid.NodeRadius * 0.7f) : rawPath;
                }

                foreach (AStarNode neighbour in grid.GetNeighbours(currentNode))
                {
                    if (closedSet.Contains(neighbour)) continue;

                    int newCostToNeighbour = currentNode.GCost + GetDistanceCost(currentNode, neighbour);
                    bool inOpenSet = openSet.Contains(neighbour);

                    if (newCostToNeighbour < neighbour.GCost || !inOpenSet)
                    {
                        neighbour.GCost = newCostToNeighbour;
                        neighbour.HCost = GetDistanceCost(neighbour, targetNode);
                        neighbour.Parent = currentNode;

                        if (!inOpenSet)
                        {
                            openSet.Add(neighbour);
                        }
                    }
                }
            }

            return result;
        }

        private static List<Vector3> RetracePath(AStarNode startNode, AStarNode endNode)
        {
            List<Vector3> path = new List<Vector3>();
            AStarNode current = endNode;

            while (current != startNode && current != null)
            {
                path.Add(current.WorldPosition);
                current = current.Parent;
            }

            path.Reverse();
            return path;
        }

        private static List<Vector3> SmoothPath(Vector3 startPos, List<Vector3> rawPath, LayerMask obstacleMask, float castRadius)
        {
            if (rawPath.Count <= 1) return rawPath;

            List<Vector3> smoothed = new List<Vector3>();
            Vector3 currentOrigin = startPos;
            int nextIndex = 0;

            while (nextIndex < rawPath.Count)
            {
                int furthestVisible = nextIndex;
                for (int candidate = rawPath.Count - 1; candidate > nextIndex; candidate--)
                {
                    if (HasLineOfSight(currentOrigin, rawPath[candidate], obstacleMask, castRadius))
                    {
                        furthestVisible = candidate;
                        break;
                    }
                }

                smoothed.Add(rawPath[furthestVisible]);
                currentOrigin = rawPath[furthestVisible];
                nextIndex = furthestVisible + 1;
            }

            return smoothed;
        }

        private static bool HasLineOfSight(Vector3 from, Vector3 to, LayerMask obstacleMask, float radius)
        {
            Vector3 origin = from + Vector3.up * 0.65f;
            Vector3 dest = to + Vector3.up * 0.65f;
            Vector3 dir = dest - origin;
            float dist = dir.magnitude;

            if (dist <= 0.01f) return true;

            RaycastHit[] hits = Physics.SphereCastAll(origin, radius, dir.normalized, dist, obstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                if (AStarGrid.IsObstacleCollider(hits[i].collider))
                {
                    return false;
                }
            }

            return true;
        }

        private static int GetDistanceCost(AStarNode a, AStarNode b)
        {
            int dstX = Mathf.Abs(a.GridX - b.GridX);
            int dstY = Mathf.Abs(a.GridY - b.GridY);

            if (dstX > dstY)
                return 14 * dstY + 10 * (dstX - dstY);

            return 14 * dstX + 10 * (dstY - dstX);
        }
    }
}
