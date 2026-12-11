using UnityEngine;

namespace IsometricRPG.AI
{
    public class AStarNode
    {
        public bool Walkable;
        public Vector3 WorldPosition;
        public int GridX;
        public int GridY;

        public int GCost;
        public int HCost;
        public AStarNode Parent;

        public int FCost => GCost + HCost;

        public AStarNode(bool walkable, Vector3 worldPosition, int gridX, int gridY)
        {
            Walkable = walkable;
            WorldPosition = worldPosition;
            GridX = gridX;
            GridY = gridY;
        }
    }
}
