using System;
using UnityEngine;

namespace IsometricRPG
{
    public enum IsometricAnimState
    {
        Idle = 0,
        Walk = 1,
        Run = 2,
        Attack = 3,
        Hit = 4,
        Death = 5
    }

    [Serializable]
    public class DirectionalSpriteFrames
    {
        public int angleDegrees;
        public Sprite[] bodyFrames;
        public Sprite[] shadowFrames;
    }

    [Serializable]
    public class IsometricSpriteClip
    {
        public string clipName;
        public float framesPerSecond = 16f;
        public bool loop = true;
        public DirectionalSpriteFrames[] directions = new DirectionalSpriteFrames[16];

        public DirectionalSpriteFrames GetDirection(int dirIndex)
        {
            if (directions == null || directions.Length == 0) return null;
            int idx = ((dirIndex % directions.Length) + directions.Length) % directions.Length;
            return directions[idx];
        }
    }

    [CreateAssetMenu(fileName = "NewIsometricSpriteSet", menuName = "Isometric RPG/Isometric Sprite Set")]
    public class IsometricSpriteSet : ScriptableObject
    {
        public static readonly int[] DirectionAngles =
        {
            0, 22, 45, 67, 90, 112, 135, 157,
            180, 202, 225, 247, 270, 292, 315, 337
        };

        public IsometricSpriteClip idle;
        public IsometricSpriteClip walk;
        public IsometricSpriteClip run;
        public IsometricSpriteClip attack;
        public IsometricSpriteClip hit;
        public IsometricSpriteClip death;

        public IsometricSpriteClip GetClip(IsometricAnimState state)
        {
            switch (state)
            {
                case IsometricAnimState.Idle:
                    return idle ?? walk;
                case IsometricAnimState.Walk:
                    return walk ?? run ?? idle;
                case IsometricAnimState.Run:
                    return run ?? walk ?? idle;
                case IsometricAnimState.Attack:
                    return attack ?? idle;
                case IsometricAnimState.Hit:
                    return hit ?? idle;
                case IsometricAnimState.Death:
                    return death ?? idle;
                default:
                    return idle;
            }
        }
    }
}
