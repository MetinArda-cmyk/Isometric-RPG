using System.Collections.Generic;
using IsometricRPG.Dialogue;
using UnityEngine;

namespace IsometricRPG.AI
{
    public class AStarGrid : MonoBehaviour
    {
        [Header("Grid Settings")]
        [SerializeField] private Vector2 gridWorldSize = new Vector2(50f, 50f);
        [SerializeField] private float nodeRadius = 0.5f;
        [SerializeField] private LayerMask obstacleMask = ~((1 << 2) | (1 << 8) | (1 << 10));
        [SerializeField] private float obstacleCheckScale = 0.85f;
        [SerializeField] private bool drawDebugGizmos = true;

        private AStarNode[,] _grid;
        private float _nodeDiameter;
        private int _gridSizeX;
        private int _gridSizeY;

        public LayerMask ObstacleMask => obstacleMask;
        public float NodeRadius => nodeRadius;

        private void Awake()
        {
            BuildGrid();
        }

        public void Configure(Vector2 worldSize, float radius, LayerMask mask)
        {
            gridWorldSize = worldSize;
            nodeRadius = radius;
            obstacleMask = mask;
            BuildGrid();
        }

        public static bool IsObstacleCollider(Collider col)
        {
            if (col == null || col.isTrigger) return false;
            GameObject go = col.gameObject;
            if (go.layer == 2 || go.layer == 8 || go.layer == 10) return false;
            if (go.CompareTag("Player") || go.GetComponentInParent<ClickToMoveController>() != null) return false;
            if (go.GetComponentInParent<EnemyStealthAI>() != null) return false;
            if (go.GetComponentInParent<LarryNPC>() != null) return false;
            return true;
        }

        [ContextMenu("Rebuild A* Grid")]
        public void BuildGrid()
        {
            Physics.SyncTransforms();

            _nodeDiameter = nodeRadius * 2f;
            _gridSizeX = Mathf.Max(1, Mathf.RoundToInt(gridWorldSize.x / _nodeDiameter));
            _gridSizeY = Mathf.Max(1, Mathf.RoundToInt(gridWorldSize.y / _nodeDiameter));

            _grid = new AStarNode[_gridSizeX, _gridSizeY];
            Vector3 worldBottomLeft = transform.position
                                      - Vector3.right * (gridWorldSize.x * 0.5f)
                                      - Vector3.forward * (gridWorldSize.y * 0.5f);

            float checkRadius = nodeRadius * obstacleCheckScale;

            for (int x = 0; x < _gridSizeX; x++)
            {
                for (int y = 0; y < _gridSizeY; y++)
                {
                    Vector3 worldPoint = worldBottomLeft
                                         + Vector3.right * (x * _nodeDiameter + nodeRadius)
                                         + Vector3.forward * (y * _nodeDiameter + nodeRadius);

                    Collider[] hits = Physics.OverlapSphere(
                        worldPoint + Vector3.up * 0.65f,
                        checkRadius,
                        obstacleMask,
                        QueryTriggerInteraction.Ignore);

                    bool blocked = false;
                    for (int h = 0; h < hits.Length; h++)
                    {
                        if (IsObstacleCollider(hits[h]))
                        {
                            blocked = true;
                            break;
                        }
                    }

                    _grid[x, y] = new AStarNode(!blocked, worldPoint, x, y);
                }
            }
        }

        public AStarNode NodeFromWorldPoint(Vector3 worldPosition)
        {
            if (_grid == null)
            {
                BuildGrid();
            }

            Vector3 localPos = worldPosition - transform.position;
            float percentX = Mathf.Clamp01((localPos.x + gridWorldSize.x * 0.5f) / gridWorldSize.x);
            float percentY = Mathf.Clamp01((localPos.z + gridWorldSize.y * 0.5f) / gridWorldSize.y);

            int x = Mathf.Clamp(Mathf.FloorToInt(percentX * _gridSizeX), 0, _gridSizeX - 1);
            int y = Mathf.Clamp(Mathf.FloorToInt(percentY * _gridSizeY), 0, _gridSizeY - 1);
            return _grid[x, y];
        }

        public AStarNode FindNearestWalkableNode(Vector3 worldPosition, int maxSearchRadius = 6)
        {
            AStarNode origin = NodeFromWorldPoint(worldPosition);
            if (origin.Walkable) return origin;

            AStarNode best = null;
            float bestDistSqr = float.MaxValue;

            for (int r = 1; r <= maxSearchRadius; r++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    for (int dy = -r; dy <= r; dy++)
                    {
                        if (Mathf.Abs(dx) != r && Mathf.Abs(dy) != r) continue;

                        int checkX = origin.GridX + dx;
                        int checkY = origin.GridY + dy;
                        if (!IsInBounds(checkX, checkY)) continue;

                        AStarNode candidate = _grid[checkX, checkY];
                        if (!candidate.Walkable) continue;

                        float distSqr = (candidate.WorldPosition - worldPosition).sqrMagnitude;
                        if (distSqr < bestDistSqr)
                        {
                            bestDistSqr = distSqr;
                            best = candidate;
                        }
                    }
                }

                if (best != null) return best;
            }

            return origin;
        }

        public List<AStarNode> GetNeighbours(AStarNode node)
        {
            List<AStarNode> neighbours = new List<AStarNode>(8);

            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    if (dx == 0 && dy == 0) continue;

                    int checkX = node.GridX + dx;
                    int checkY = node.GridY + dy;

                    if (!IsInBounds(checkX, checkY)) continue;

                    AStarNode candidate = _grid[checkX, checkY];
                    if (!candidate.Walkable) continue;

                    // Prevent cutting diagonally across obstacle corners
                    if (dx != 0 && dy != 0)
                    {
                        if (!_grid[node.GridX + dx, node.GridY].Walkable ||
                            !_grid[node.GridX, node.GridY + dy].Walkable)
                        {
                            continue;
                        }
                    }

                    neighbours.Add(candidate);
                }
            }

            return neighbours;
        }

        private bool IsInBounds(int x, int y)
        {
            return x >= 0 && x < _gridSizeX && y >= 0 && y < _gridSizeY;
        }

        private void OnDrawGizmosSelected()
        {
            if (!drawDebugGizmos) return;

            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(transform.position, new Vector3(gridWorldSize.x, 0.2f, gridWorldSize.y));

            if (_grid == null) return;

            foreach (AStarNode node in _grid)
            {
                if (!node.Walkable)
                {
                    Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.4f);
                    Gizmos.DrawCube(node.WorldPosition + Vector3.up * 0.05f, Vector3.one * (_nodeDiameter - 0.1f));
                }
            }
        }
    }
}
