using System;
using UnityEngine;

namespace IsometricRPG.AI
{
    public enum AlertActionType
    {
        ChasePlayer,
        MeleeAttack,
        SearchLastKnownPosition
    }

    public class EnemyDecisionContext
    {
        public EnemyStealthAI Owner;
        public Transform Player;
        public bool CanSeePlayer;
        public float DistanceToPlayer;
        public float AttackRange;
        public float HealthRatio;
        public float TimeSinceLostSight;
        public float GiveUpChaseDuration;
    }

    public interface IDecisionNode
    {
        AlertActionType Evaluate(EnemyDecisionContext context);
    }

    public class ConditionDecisionNode : IDecisionNode
    {
        private readonly Func<EnemyDecisionContext, bool> _predicate;
        private readonly IDecisionNode _trueBranch;
        private readonly IDecisionNode _falseBranch;

        public ConditionDecisionNode(
            Func<EnemyDecisionContext, bool> predicate,
            IDecisionNode trueBranch,
            IDecisionNode falseBranch)
        {
            _predicate = predicate;
            _trueBranch = trueBranch;
            _falseBranch = falseBranch;
        }

        public AlertActionType Evaluate(EnemyDecisionContext context)
        {
            return _predicate(context)
                ? _trueBranch.Evaluate(context)
                : _falseBranch.Evaluate(context);
        }
    }

    public class ActionDecisionNode : IDecisionNode
    {
        private readonly AlertActionType _action;

        public ActionDecisionNode(AlertActionType action)
        {
            _action = action;
        }

        public AlertActionType Evaluate(EnemyDecisionContext context) => _action;
    }

    /// <summary>
    /// Modular Decision Tree + State Machine driver for Alert (Red) state.
    /// Easily extendable with Evade, CallBackup, or RangedAttack branches later.
    /// </summary>
    public class EnemyStateMachine
    {
        private readonly IDecisionNode _rootTree;

        public AlertActionType CurrentAlertAction { get; private set; } = AlertActionType.ChasePlayer;

        public EnemyStateMachine()
        {
            // Decision Tree:
            // CanSeePlayer?
            //   YES -> Distance <= AttackRange ? MeleeAttack : ChasePlayer
            //   NO  -> TimeSinceLostSight <= GiveUpChaseDuration ? SearchLastKnownPosition : Chase/Drop
            _rootTree = new ConditionDecisionNode(
                ctx => ctx.CanSeePlayer,
                new ConditionDecisionNode(
                    ctx => ctx.DistanceToPlayer <= ctx.AttackRange,
                    new ActionDecisionNode(AlertActionType.MeleeAttack),
                    new ActionDecisionNode(AlertActionType.ChasePlayer)
                ),
                new ActionDecisionNode(AlertActionType.SearchLastKnownPosition)
            );
        }

        public AlertActionType Tick(EnemyDecisionContext context)
        {
            CurrentAlertAction = _rootTree.Evaluate(context);
            return CurrentAlertAction;
        }
    }
}
