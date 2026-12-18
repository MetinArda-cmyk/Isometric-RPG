using System.Collections.Generic;
using IsometricRPG.Combat;
using IsometricRPG.Dialogue;
using UnityEngine;

namespace IsometricRPG.AI
{
    public enum CompanionState
    {
        Inactive,
        FollowPlayer,
        TakeCoverFromCone,
        CombatAssist,
        RearguardRetreat
    }

    /// <summary>
    /// A* companion AI for Larry once rescued as an ally.
    /// - Stays comfortably within a relaxed perimeter around the player (does not crowd the player's heels).
    /// - Matches slow walk speed; sprints only when no unaware enemies are nearby to hear/spot it.
    /// - If the player is in stealth and an enemy enters yellow/suspicious while spotting Larry,
    ///   immediately prioritizes ducking behind the nearest obstacle / out of the vision cone.
    /// - If an enemy enters Alert, rushes in to fight alongside the player.
    /// - If the player flees combat, fights for 1-2s as rearguard, then disengages and follows the player.
    /// </summary>
    public class LarryCompanionAI : MonoBehaviour
    {
        [Header("Activation")]
        [SerializeField] private bool alwaysFollowForTesting = false;

        [Header("Movement & Relaxed Perimeter Follow")]
        [SerializeField] private float walkSpeed = 3.2f;
        [SerializeField] private float sprintSpeed = 6.2f;
        [SerializeField] private float coverEscapeSpeed = 4.6f;
        [SerializeField] private float turnSpeed = 10f;
        [SerializeField] private float followRadius = 4.2f;
        [SerializeField] private float startFollowDistance = 6.5f;
        [SerializeField] private float stopFollowDistance = 4.0f;
        [SerializeField] private float catchUpSprintDistance = 9.0f;
        [SerializeField] private float waypointReachDist = 0.28f;
        [SerializeField] private float pathRecalcInterval = 0.30f;
        [SerializeField] private float groundOffset = 1f;

        [Header("Stealth-Safe Sprint & Cone Evasion")]
        [SerializeField] private float stealthSprintSafeRadius = 10.5f;
        [SerializeField] private float suspicionEscapeThreshold = 0.25f;
        [SerializeField] private float coverHoldDuration = 1.6f;
        [SerializeField] private float maxCoverWaitPlayerDist = 11.5f;

        [Header("Combat Support & Rearguard")]
        [SerializeField] private float combatAssistRadius = 18f;
        [SerializeField] private float attackRange = 2.2f;
        [SerializeField] private float attackDamage = 30f;
        [SerializeField] private float attackCooldown = 0.85f;
        [SerializeField] private float playerFleeDistance = 7.5f;
        [SerializeField] private float rearguardDuration = 1.6f;
        [SerializeField] private float disengageCooldownDuration = 3.0f;

        [Header("References")]
        [SerializeField] private AStarGrid aStarGrid;
        [SerializeField] private Transform playerTarget;

        private LarryNPC _larry;
        private ClickToMoveController _playerMove;
        private PlayerCombatAndStealth _playerCombat;
        private CharacterAnimationDriver _animDriver;

        private CompanionState _state = CompanionState.Inactive;
        private List<Vector3> _currentPath = new List<Vector3>();
        private int _pathIndex;
        private float _pathRecalcTimer;
        private float _attackTimer;
        private float _rearguardTimer;
        private float _disengageCooldown;
        private float _coverHoldTimer;
        private EnemyStealthAI _combatTarget;
        private EnemyStealthAI _suspiciousThreat;
        private Vector3 _coverPoint;
        private bool _hasCoverPoint;
        private Vector3 _lastPlayerPos;
        private Vector3 _playerVelocity;

        public CompanionState State => _state;
        public bool IsMoving => _currentPath != null && _pathIndex < _currentPath.Count;
        public bool IsActiveCompanion =>
            _larry != null &&
            _larry.IsAlive &&
            (_larry.Attitude == LarryAttitude.GratefulAlly || alwaysFollowForTesting);

        private void Awake()
        {
            _larry = GetComponent<LarryNPC>();
            _animDriver = GetComponent<CharacterAnimationDriver>();
        }

        private void Start()
        {
            ResolveReferences();
            if (playerTarget != null)
            {
                _lastPlayerPos = playerTarget.position;
            }
        }

        private void Update()
        {
            ResolveReferences();

            if (!IsActiveCompanion || playerTarget == null)
            {
                _state = CompanionState.Inactive;
                _currentPath.Clear();
                return;
            }

            if (DialogueUIController.IsDialogueActive)
            {
                _currentPath.Clear();
                return;
            }

            if (_attackTimer > 0f) _attackTimer -= Time.deltaTime;
            if (_disengageCooldown > 0f) _disengageCooldown -= Time.deltaTime;

            // Track player horizontal velocity for flee detection
            if (Time.deltaTime > 0.0001f)
            {
                Vector3 playerDelta = playerTarget.position - _lastPlayerPos;
                playerDelta.y = 0f;
                _playerVelocity = playerDelta / Time.deltaTime;
                _lastPlayerPos = playerTarget.position;
            }

            // If player is dead, stand down and stay near player
            if (_playerCombat != null && !_playerCombat.IsAlive)
            {
                _combatTarget = null;
                _suspiciousThreat = null;
                _state = CompanionState.FollowPlayer;
                TickFollowPlayer();
                return;
            }

            if (_state == CompanionState.Inactive)
            {
                _state = CompanionState.FollowPlayer;
            }

            switch (_state)
            {
                case CompanionState.FollowPlayer:
                    TickFollowPlayer();
                    break;
                case CompanionState.TakeCoverFromCone:
                    TickTakeCoverFromCone();
                    break;
                case CompanionState.CombatAssist:
                    TickCombatAssist();
                    break;
                case CompanionState.RearguardRetreat:
                    TickRearguardRetreat();
                    break;
            }
        }

        private void TickFollowPlayer()
        {
            // 1. Highest priority: if player was caught (Alert enemy), rush to help!
            if (_disengageCooldown <= 0f)
            {
                EnemyStealthAI alertEnemy = FindClosestAlertEnemy();
                if (alertEnemy != null && !IsPlayerFleeingFrom(alertEnemy))
                {
                    _combatTarget = alertEnemy;
                    _state = CompanionState.CombatAssist;
                    _pathRecalcTimer = 0f;
                    return;
                }
            }

            // 2. Stealth priority: if player is in stealth and an enemy spots Larry (yellow/suspicious),
            // immediately duck behind the nearest obstacle / out of its vision cone!
            if (IsPlayerInStealth())
            {
                EnemyStealthAI suspiciousSpotter = FindSuspiciousEnemySpottingSelf();
                if (suspiciousSpotter != null)
                {
                    EnterCoverFromCone(suspiciousSpotter);
                    return;
                }
            }

            // 3. Red-cone escape check: even if player shook off the enemy and stopped sprinting,
            // Larry must NEVER stop or slow-walk while still inside a red (Alert/AreaSearch) cone!
            EnemyStealthAI redConeSpotter = FindRedConeEnemySeeingSelf();
            bool inRedCone = redConeSpotter != null;

            float distToPlayer = FlatDistance(transform.position, playerTarget.position);

            if (distToPlayer <= stopFollowDistance)
            {
                if (inRedCone)
                {
                    EnterCoverFromCone(redConeSpotter);
                    return;
                }

                _currentPath.Clear();
                _pathIndex = 0;
                return;
            }

            bool hasActivePath = _currentPath != null && _pathIndex < _currentPath.Count;
            if (!hasActivePath && distToPlayer < startFollowDistance && !inRedCone)
            {
                return;
            }

            _pathRecalcTimer -= Time.deltaTime;
            if (_pathRecalcTimer <= 0f || !hasActivePath)
            {
                Vector3 followAnchor = ComputeFollowAnchorAroundPlayer();
                RequestPathTo(followAnchor);
                _pathRecalcTimer = pathRecalcInterval;
            }

            bool playerSprinting = _playerMove != null && _playerMove.IsSprinting;
            bool wantsSprint = inRedCone
                               || (playerSprinting && distToPlayer >= startFollowDistance)
                               || distToPlayer >= catchUpSprintDistance
                               || _disengageCooldown > 0f;
            bool canSprintSafely = inRedCone || (wantsSprint && (IsSafeToSprint() || _disengageCooldown > 0f));

            float moveSpeed = canSprintSafely ? sprintSpeed : walkSpeed;
            FollowCurrentPath(moveSpeed);
        }

        private void EnterCoverFromCone(EnemyStealthAI threat)
        {
            _suspiciousThreat = threat;
            _state = CompanionState.TakeCoverFromCone;
            _coverHoldTimer = coverHoldDuration;
            _hasCoverPoint = TryFindNearestCoverPoint(threat, out _coverPoint);
            if (_hasCoverPoint)
            {
                RequestPathTo(_coverPoint);
                Debug.Log($"[Companion AI] Larry ducking behind cover to escape {threat.name}'s vision cone!");
            }
            else
            {
                // Fallback: move directly away from enemy cone
                Vector3 away = transform.position - threat.transform.position;
                away.y = 0f;
                if (away.sqrMagnitude < 0.001f) away = Vector3.back;
                Vector3 fallback = transform.position + away.normalized * 5.0f;
                fallback.y = groundOffset;
                _coverPoint = fallback;
                _hasCoverPoint = true;
                RequestPathTo(_coverPoint);
            }
        }

        private void TickTakeCoverFromCone()
        {
            // If combat broke out (Alert), drop stealth cover and support Alto!
            if (_disengageCooldown <= 0f)
            {
                EnemyStealthAI alertEnemy = FindClosestAlertEnemy();
                if (alertEnemy != null && !IsPlayerFleeingFrom(alertEnemy))
                {
                    _suspiciousThreat = null;
                    _combatTarget = alertEnemy;
                    _state = CompanionState.CombatAssist;
                    _pathRecalcTimer = 0f;
                    return;
                }
            }

            if (_suspiciousThreat == null || !_suspiciousThreat.IsAlive)
            {
                _state = CompanionState.FollowPlayer;
                _currentPath.Clear();
                return;
            }

            // If we reached cover (or are no longer seen by the threat), hold cover briefly
            bool isRedThreat = _suspiciousThreat.State == EnemyMindState.Alert || _suspiciousThreat.State == EnemyMindState.AreaSearch;
            float escapeSpeed = isRedThreat ? sprintSpeed : coverEscapeSpeed;
            bool arrivedAtCover = !_hasCoverPoint || FollowCurrentPath(escapeSpeed);
            bool stillSeen = _suspiciousThreat.CanSeeWorldPoint(transform.position);

            if (arrivedAtCover)
            {
                if (stillSeen)
                {
                    // Enemy rotated and saw our cover spot too -> pick a new cover spot!
                    _hasCoverPoint = TryFindNearestCoverPoint(_suspiciousThreat, out _coverPoint);
                    if (_hasCoverPoint)
                    {
                        RequestPathTo(_coverPoint);
                        return;
                    }
                }

                _coverHoldTimer -= Time.deltaTime;
                float distToPlayer = FlatDistance(transform.position, playerTarget.position);
                bool threatCalmed = _suspiciousThreat.State == EnemyMindState.Patrol && _suspiciousThreat.Awareness < 0.15f;

                if (threatCalmed || (_coverHoldTimer <= 0f && !stillSeen) || distToPlayer > maxCoverWaitPlayerDist)
                {
                    _suspiciousThreat = null;
                    _state = CompanionState.FollowPlayer;
                    _currentPath.Clear();
                }
            }
        }

        private void TickCombatAssist()
        {
            if (_combatTarget == null || !_combatTarget.IsAlive || _combatTarget.State != EnemyMindState.Alert)
            {
                _combatTarget = FindClosestAlertEnemy();
                if (_combatTarget == null)
                {
                    _state = CompanionState.FollowPlayer;
                    _currentPath.Clear();
                    return;
                }
            }

            // Detect if player is fleeing -> cover for 1-2s then disengage and follow
            if (IsPlayerFleeingFrom(_combatTarget))
            {
                _state = CompanionState.RearguardRetreat;
                _rearguardTimer = rearguardDuration;
                Debug.Log($"[Companion AI] Larry covering Alto's escape for {rearguardDuration:0.0}s...");
                return;
            }

            FightTarget(_combatTarget);
        }

        private void TickRearguardRetreat()
        {
            _rearguardTimer -= Time.deltaTime;

            if (_combatTarget == null || !_combatTarget.IsAlive || _rearguardTimer <= 0f)
            {
                _combatTarget = null;
                _disengageCooldown = disengageCooldownDuration;
                _state = CompanionState.FollowPlayer;
                _currentPath.Clear();
                _pathRecalcTimer = 0f;
                Debug.Log("[Companion AI] Larry disengaging combat to follow Alto!");
                return;
            }

            // If player comes back to fight, rejoin full combat
            float playerDist = FlatDistance(playerTarget.position, _combatTarget.transform.position);
            if (playerDist < playerFleeDistance * 0.65f && !IsPlayerFleeingFrom(_combatTarget))
            {
                _state = CompanionState.CombatAssist;
                return;
            }

            FightTarget(_combatTarget);
        }

        private void FightTarget(EnemyStealthAI enemy)
        {
            if (enemy == null || !enemy.IsAlive) return;

            float distToEnemy = FlatDistance(transform.position, enemy.transform.position);
            if (distToEnemy <= attackRange)
            {
                _currentPath.Clear();
                RotateTowards(enemy.transform.position, turnSpeed * 1.4f);

                if (_attackTimer <= 0f)
                {
                    _attackTimer = attackCooldown;
                    if (_animDriver != null) _animDriver.TriggerAttack();
                    enemy.TakeDamage(attackDamage, isStealthTakedown: false, transform.position);
                    NoiseRingVisual.Spawn(enemy.transform.position, 1.3f, 0.25f, new Color(0.28f, 0.85f, 1f, 0.85f));
                    Debug.Log($"[Companion AI] Larry struck {enemy.name} for {attackDamage} dmg!");
                }
                return;
            }

            _pathRecalcTimer -= Time.deltaTime;
            if (_pathRecalcTimer <= 0f)
            {
                RequestPathTo(enemy.transform.position);
                _pathRecalcTimer = 0.25f;
            }

            FollowCurrentPath(sprintSpeed);
        }

        private bool IsPlayerInStealth()
        {
            return FindClosestAlertEnemy() == null;
        }

        private EnemyStealthAI FindRedConeEnemySeeingSelf()
        {
            IReadOnlyList<EnemyStealthAI> enemies = EnemyStealthAI.All;
            EnemyStealthAI closest = null;
            float closestDist = float.MaxValue;

            for (int i = 0; i < enemies.Count; i++)
            {
                EnemyStealthAI enemy = enemies[i];
                if (enemy == null || !enemy.IsAlive) continue;

                if (enemy.State != EnemyMindState.Alert && enemy.State != EnemyMindState.AreaSearch)
                {
                    continue;
                }

                if (enemy.CanSeeWorldPoint(transform.position))
                {
                    float dist = FlatDistance(transform.position, enemy.transform.position);
                    if (dist < closestDist)
                    {
                        closestDist = dist;
                        closest = enemy;
                    }
                }
            }

            return closest;
        }

        private EnemyStealthAI FindSuspiciousEnemySpottingSelf()
        {
            IReadOnlyList<EnemyStealthAI> enemies = EnemyStealthAI.All;
            EnemyStealthAI best = null;
            float bestAwareness = -1f;

            for (int i = 0; i < enemies.Count; i++)
            {
                EnemyStealthAI enemy = enemies[i];
                if (enemy == null || !enemy.IsAlive || enemy.State == EnemyMindState.Alert) continue;

                bool isSuspicious = enemy.State == EnemyMindState.Suspicious
                                    || enemy.State == EnemyMindState.Glance
                                    || enemy.Awareness >= suspicionEscapeThreshold;

                if (!isSuspicious) continue;

                if (enemy.CanSeeWorldPoint(transform.position) && enemy.Awareness > bestAwareness)
                {
                    bestAwareness = enemy.Awareness;
                    best = enemy;
                }
            }

            return best;
        }

        private bool TryFindNearestCoverPoint(EnemyStealthAI threat, out Vector3 bestPoint)
        {
            bestPoint = transform.position;
            if (aStarGrid == null || threat == null) return false;

            float[] radii = { 2.8f, 5.2f, 8.0f };
            const int angleSteps = 16;

            bool found = false;
            float bestScore = float.MaxValue;

            for (int r = 0; r < radii.Length; r++)
            {
                float radius = radii[r];
                for (int a = 0; a < angleSteps; a++)
                {
                    float rad = (a * (360f / angleSteps)) * Mathf.Deg2Rad;
                    Vector3 sample = transform.position + new Vector3(Mathf.Cos(rad) * radius, 0f, Mathf.Sin(rad) * radius);
                    AStarNode node = aStarGrid.NodeFromWorldPoint(sample);
                    if (node == null || !node.Walkable) continue;

                    Vector3 candidate = node.WorldPosition;
                    candidate.y = groundOffset;

                    // Must be outside the threatening enemy's vision cone or blocked by an obstacle
                    if (threat.CanSeeWorldPoint(candidate)) continue;

                    float distFromSelf = FlatDistance(transform.position, candidate);
                    float distFromPlayer = playerTarget != null ? FlatDistance(playerTarget.position, candidate) : 0f;

                    float score = distFromSelf + distFromPlayer * 0.25f;

                    // Strong preference for spots right next to an obstacle (true cover behind crate/wall/building)
                    if (IsAdjacentToObstacle(candidate))
                    {
                        score -= 3.5f;
                    }

                    // Bonus if hidden from ALL alive enemies
                    if (!IsSeenByAnyEnemy(candidate))
                    {
                        score -= 2.0f;
                    }

                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestPoint = candidate;
                        found = true;
                    }
                }
            }

            return found;
        }

        private bool IsAdjacentToObstacle(Vector3 worldPos)
        {
            if (aStarGrid == null) return false;
            Collider[] hits = Physics.OverlapSphere(worldPos, 1.45f, aStarGrid.ObstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                if (AStarGrid.IsObstacleCollider(hits[i]))
                {
                    return true;
                }
            }
            return false;
        }

        private bool IsSeenByAnyEnemy(Vector3 worldPos)
        {
            IReadOnlyList<EnemyStealthAI> enemies = EnemyStealthAI.All;
            for (int i = 0; i < enemies.Count; i++)
            {
                EnemyStealthAI enemy = enemies[i];
                if (enemy != null && enemy.IsAlive && enemy.CanSeeWorldPoint(worldPos))
                {
                    return true;
                }
            }
            return false;
        }

        private bool IsPlayerFleeingFrom(EnemyStealthAI enemy)
        {
            if (enemy == null || playerTarget == null) return false;

            Vector3 enemyToPlayer = playerTarget.position - enemy.transform.position;
            enemyToPlayer.y = 0f;
            float dist = enemyToPlayer.magnitude;

            if (dist >= playerFleeDistance + 2.5f)
            {
                return true;
            }

            if (dist >= playerFleeDistance * 0.78f && _playerVelocity.sqrMagnitude > 1.5f)
            {
                float awayDot = Vector3.Dot(enemyToPlayer.normalized, _playerVelocity.normalized);
                if (awayDot > 0.35f)
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsSafeToSprint()
        {
            IReadOnlyList<EnemyStealthAI> enemies = EnemyStealthAI.All;
            float sqrSafe = stealthSprintSafeRadius * stealthSprintSafeRadius;

            for (int i = 0; i < enemies.Count; i++)
            {
                EnemyStealthAI enemy = enemies[i];
                if (enemy == null || !enemy.IsAlive) continue;

                // Only avoid sprinting near unaware/searching enemies so we don't blow stealth
                if (enemy.State == EnemyMindState.Alert) continue;

                Vector3 diff = enemy.transform.position - transform.position;
                diff.y = 0f;
                if (diff.sqrMagnitude <= sqrSafe)
                {
                    return false;
                }
            }

            return true;
        }

        private EnemyStealthAI FindClosestAlertEnemy()
        {
            IReadOnlyList<EnemyStealthAI> enemies = EnemyStealthAI.All;
            EnemyStealthAI best = null;
            float bestDist = combatAssistRadius;

            for (int i = 0; i < enemies.Count; i++)
            {
                EnemyStealthAI enemy = enemies[i];
                if (enemy == null || !enemy.IsAlive || enemy.State != EnemyMindState.Alert) continue;

                float distToPlayer = FlatDistance(enemy.transform.position, playerTarget.position);
                float distToSelf = FlatDistance(enemy.transform.position, transform.position);
                float relevantDist = Mathf.Min(distToPlayer, distToSelf);

                if (relevantDist <= bestDist)
                {
                    bestDist = relevantDist;
                    best = enemy;
                }
            }

            return best;
        }

        private Vector3 ComputeFollowAnchorAroundPlayer()
        {
            Vector3 back = -playerTarget.forward;
            back.y = 0f;
            if (back.sqrMagnitude < 0.001f) back = Vector3.back;
            back.Normalize();

            Vector3 right = Vector3.Cross(Vector3.up, -back).normalized;

            // Stay in a comfortable perimeter around the player (preferring unseen walkable spots)
            Vector3[] candidates =
            {
                playerTarget.position + (back * 0.75f + right * 0.65f).normalized * followRadius,
                playerTarget.position + (back * 0.75f - right * 0.65f).normalized * followRadius,
                playerTarget.position + back * followRadius,
                playerTarget.position + right * followRadius,
                playerTarget.position - right * followRadius
            };

            if (aStarGrid != null)
            {
                Vector3 bestWalkable = Vector3.zero;
                bool hasWalkable = false;

                for (int i = 0; i < candidates.Length; i++)
                {
                    AStarNode node = aStarGrid.FindNearestWalkableNode(candidates[i], 3);
                    if (node != null && node.Walkable)
                    {
                        Vector3 pos = node.WorldPosition;
                        pos.y = groundOffset;

                        if (!IsSeenByAnyEnemy(pos))
                        {
                            return pos;
                        }

                        if (!hasWalkable)
                        {
                            bestWalkable = pos;
                            hasWalkable = true;
                        }
                    }
                }

                if (hasWalkable) return bestWalkable;
            }

            Vector3 fallback = candidates[0];
            fallback.y = groundOffset;
            return fallback;
        }

        private void RequestPathTo(Vector3 destination)
        {
            if (aStarGrid != null)
            {
                _currentPath = AStarPathfinder.FindPath(aStarGrid, transform.position, destination, true);
            }
            else
            {
                _currentPath = new List<Vector3> { destination };
            }

            _pathIndex = 0;
            while (_currentPath != null && _pathIndex < _currentPath.Count - 1)
            {
                if (FlatDistance(_currentPath[_pathIndex], transform.position) <= waypointReachDist)
                {
                    _pathIndex++;
                }
                else
                {
                    break;
                }
            }
        }

        private bool FollowCurrentPath(float speed)
        {
            if (_currentPath == null || _pathIndex >= _currentPath.Count)
            {
                return true;
            }

            Vector3 targetWaypoint = _currentPath[_pathIndex];
            targetWaypoint.y = groundOffset;
            Vector3 toWaypoint = targetWaypoint - transform.position;
            toWaypoint.y = 0f;

            while (toWaypoint.magnitude <= waypointReachDist)
            {
                _pathIndex++;
                if (_pathIndex >= _currentPath.Count)
                {
                    return true;
                }

                targetWaypoint = _currentPath[_pathIndex];
                targetWaypoint.y = groundOffset;
                toWaypoint = targetWaypoint - transform.position;
                toWaypoint.y = 0f;
            }

            Vector3 moveDir = toWaypoint.normalized;
            RotateTowards(transform.position + moveDir, turnSpeed);

            Vector3 nextPos = transform.position + moveDir * (speed * Time.deltaTime);
            nextPos.y = groundOffset;
            transform.position = nextPos;
            return false;
        }

        private void RotateTowards(Vector3 worldPos, float speed)
        {
            Vector3 dir = worldPos - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return;

            Quaternion targetRot = Quaternion.LookRotation(dir.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, speed * Time.deltaTime);
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private void ResolveReferences()
        {
            if (aStarGrid == null)
            {
                aStarGrid = FindAnyObjectByType<AStarGrid>();
            }

            if (playerTarget == null)
            {
                GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
                if (playerObj != null)
                {
                    playerTarget = playerObj.transform;
                }
            }

            if (playerTarget != null)
            {
                if (_playerMove == null) _playerMove = playerTarget.GetComponent<ClickToMoveController>();
                if (_playerCombat == null) _playerCombat = playerTarget.GetComponent<PlayerCombatAndStealth>();
            }
        }
    }
}
