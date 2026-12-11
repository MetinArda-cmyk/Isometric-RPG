using System.Collections.Generic;
using UnityEngine;

namespace IsometricRPG.AI
{
    public enum EnemyMindState
    {
        Patrol,
        Glance,
        Suspicious,
        Alert,
        Dead
    }

    public class EnemyStealthAI : MonoBehaviour
    {
        private static readonly List<EnemyStealthAI> ActiveEnemies = new List<EnemyStealthAI>();
        public static IReadOnlyList<EnemyStealthAI> All => ActiveEnemies;

        [Header("Health & Combat")]
        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private float attackRange = 1.9f;
        [SerializeField] private float attackDamage = 20f;
        [SerializeField] private float attackCooldown = 1.35f;

        [Header("Movement & Steering")]
        [SerializeField] private float patrolSpeed = 2.2f;
        [SerializeField] private float suspiciousSpeed = 2.5f;
        [SerializeField] private float alertSpeed = 4.6f;
        [SerializeField] private float turnSpeed = 8f;
        [SerializeField] private float glanceTurnSpeed = 6f;
        [SerializeField] private float separationRadius = 1.4f;
        [SerializeField] private float separationWeight = 2.0f;
        [SerializeField] private float groundOffset = 1f;

        [Header("Patrol")]
        [SerializeField] private Vector3[] patrolPoints;
        [SerializeField] private float waypointWaitTime = 1.2f;
        [SerializeField] private float waypointReachDist = 0.25f;

        [Header("Vision & Awareness")]
        [SerializeField] private EnemyVisionConeMesh visionCone;
        [SerializeField] private float closeInstantRedDistance = 3.5f;
        [SerializeField] private float suspiciousThreshold = 0.35f;
        [SerializeField] private float awarenessFillNearRate = 1.4f;
        [SerializeField] private float awarenessFillFarRate = 0.45f;
        [SerializeField] private float awarenessDecayRate = 0.25f;
        [SerializeField] private float glanceDuration = 2.0f;
        [SerializeField] private float investigateWaitDuration = 3.2f;
        [SerializeField] private float alertSearchTimeout = 5.0f;

        [Header("References")]
        [SerializeField] private AStarGrid aStarGrid;
        [SerializeField] private Transform playerTarget;

        private EnemyMindState _state = EnemyMindState.Patrol;
        private EnemyStateMachine _alertStateMachine;
        private EnemyDecisionContext _decisionContext;

        private float _currentHealth;
        private float _awareness;
        private float _stateTimer;
        private float _attackTimer;
        private float _pathRecalcTimer;
        private float _timeSinceLastSawPlayer;

        private int _patrolIndex;
        private bool _sawPlayerBrieflyInGreen;
        private Vector3 _lastSeenOrHeardPosition;

        private List<Vector3> _currentPath = new List<Vector3>();
        private int _pathIndex;

        public EnemyMindState State => _state;
        public float CurrentHealth => _currentHealth;
        public float MaxHealth => maxHealth;
        public float Awareness => _awareness;
        public bool IsAlive => _state != EnemyMindState.Dead;
        public AlertActionType CurrentAlertAction => _alertStateMachine != null ? _alertStateMachine.CurrentAlertAction : AlertActionType.ChasePlayer;

        private void OnEnable()
        {
            if (!ActiveEnemies.Contains(this))
            {
                ActiveEnemies.Add(this);
            }
        }

        private void OnDisable()
        {
            ActiveEnemies.Remove(this);
        }

        private void Awake()
        {
            _currentHealth = maxHealth;
            _alertStateMachine = new EnemyStateMachine();
            _decisionContext = new EnemyDecisionContext();

            if (visionCone == null)
            {
                visionCone = GetComponentInChildren<EnemyVisionConeMesh>();
            }
        }

        private void Start()
        {
            if (aStarGrid == null)
            {
                aStarGrid = FindAnyObjectByType<AStarGrid>();
            }

            if (playerTarget == null)
            {
                GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
                if (playerObj != null) playerTarget = playerObj.transform;
            }

            if (patrolPoints == null || patrolPoints.Length == 0)
            {
                patrolPoints = new[]
                {
                    transform.position,
                    transform.position + transform.forward * 6f
                };
            }

            RequestPathTo(patrolPoints[_patrolIndex]);
        }

        public void ConfigurePatrol(Vector3[] waypoints, AStarGrid grid, Transform player)
        {
            patrolPoints = waypoints;
            aStarGrid = grid;
            playerTarget = player;
        }

        private void Update()
        {
            if (_state == EnemyMindState.Dead) return;

            if (_attackTimer > 0f)
            {
                _attackTimer -= Time.deltaTime;
            }

            if (playerTarget == null)
            {
                GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
                if (playerObj != null) playerTarget = playerObj.transform;
            }

            bool canSeePlayer = false;
            float distToPlayer = float.MaxValue;

            if (visionCone != null && playerTarget != null)
            {
                canSeePlayer = visionCone.CanSeeTarget(playerTarget, out distToPlayer);
            }

            UpdatePerception(canSeePlayer, distToPlayer);
            TickState(canSeePlayer, distToPlayer);
            UpdateVisionConeVisual();
        }

        private void UpdatePerception(bool canSeePlayer, float distToPlayer)
        {
            if (canSeePlayer)
            {
                _lastSeenOrHeardPosition = playerTarget.position;
                _timeSinceLastSawPlayer = 0f;

                if (distToPlayer <= closeInstantRedDistance)
                {
                    _awareness = 1f;
                    EnterAlertState();
                    return;
                }

                float distanceFactor = 1f - Mathf.Clamp01((distToPlayer - closeInstantRedDistance) /
                    Mathf.Max(0.1f, visionCone.ViewDistance - closeInstantRedDistance));
                float fillRate = Mathf.Lerp(awarenessFillFarRate, awarenessFillNearRate, distanceFactor);
                _awareness = Mathf.Clamp01(_awareness + fillRate * Time.deltaTime);

                if (_awareness >= 1f)
                {
                    EnterAlertState();
                }
                else if (_awareness >= suspiciousThreshold)
                {
                    if (_state == EnemyMindState.Patrol || _state == EnemyMindState.Glance)
                    {
                        EnterSuspiciousState(_lastSeenOrHeardPosition);
                    }
                    else if (_state == EnemyMindState.Suspicious)
                    {
                        _stateTimer = investigateWaitDuration;
                    }
                }
                else if (_state == EnemyMindState.Patrol)
                {
                    // Spotted briefly at far edge of green cone
                    _sawPlayerBrieflyInGreen = true;
                }
            }
            else
            {
                _timeSinceLastSawPlayer += Time.deltaTime;

                // If player briefly entered green cone at a distance and left -> Glance, then resume same patrol
                if (_state == EnemyMindState.Patrol && _sawPlayerBrieflyInGreen)
                {
                    _sawPlayerBrieflyInGreen = false;
                    EnterGlanceState(_lastSeenOrHeardPosition);
                    return;
                }

                if (_state != EnemyMindState.Alert)
                {
                    _awareness = Mathf.Max(0f, _awareness - awarenessDecayRate * Time.deltaTime);
                }
            }
        }

        private void TickState(bool canSeePlayer, float distToPlayer)
        {
            switch (_state)
            {
                case EnemyMindState.Patrol:
                    TickPatrol();
                    break;
                case EnemyMindState.Glance:
                    TickGlance();
                    break;
                case EnemyMindState.Suspicious:
                    TickSuspicious(canSeePlayer);
                    break;
                case EnemyMindState.Alert:
                    TickAlert(canSeePlayer, distToPlayer);
                    break;
            }
        }

        private void TickPatrol()
        {
            if (patrolPoints == null || patrolPoints.Length == 0) return;

            if (_stateTimer > 0f)
            {
                _stateTimer -= Time.deltaTime;
                if (_stateTimer <= 0f)
                {
                    _patrolIndex = (_patrolIndex + 1) % patrolPoints.Length;
                    RequestPathTo(patrolPoints[_patrolIndex]);
                }
                return;
            }

            if (FollowCurrentPath(patrolSpeed))
            {
                _stateTimer = waypointWaitTime;
            }
        }

        private void TickGlance()
        {
            RotateTowards(_lastSeenOrHeardPosition, glanceTurnSpeed);
            _stateTimer -= Time.deltaTime;

            if (_stateTimer <= 0f)
            {
                _state = EnemyMindState.Patrol;
                _stateTimer = 0f;
                RequestPathTo(patrolPoints[_patrolIndex]);
            }
        }

        private void TickSuspicious(bool canSeePlayer)
        {
            if (canSeePlayer)
            {
                _pathRecalcTimer -= Time.deltaTime;
                if (_pathRecalcTimer <= 0f)
                {
                    RequestPathTo(_lastSeenOrHeardPosition);
                    _pathRecalcTimer = 0.35f;
                }
            }

            bool arrived = FollowCurrentPath(suspiciousSpeed);
            if (arrived)
            {
                // Look around the sound / last-seen area
                float scanAngle = Mathf.Sin(Time.time * 2.2f) * 35f;
                Vector3 baseDir = (_lastSeenOrHeardPosition - transform.position);
                baseDir.y = 0f;
                if (baseDir.sqrMagnitude < 0.01f) baseDir = transform.forward;
                Vector3 scanDir = Quaternion.Euler(0f, scanAngle, 0f) * baseDir.normalized;
                RotateTowards(transform.position + scanDir, glanceTurnSpeed);

                if (!canSeePlayer)
                {
                    _stateTimer -= Time.deltaTime;
                    if (_stateTimer <= 0f)
                    {
                        _awareness = 0f;
                        _state = EnemyMindState.Patrol;
                        _stateTimer = 0f;
                        RequestPathTo(patrolPoints[_patrolIndex]);
                    }
                }
            }
        }

        private void TickAlert(bool canSeePlayer, float distToPlayer)
        {
            _decisionContext.Owner = this;
            _decisionContext.Player = playerTarget;
            _decisionContext.CanSeePlayer = canSeePlayer;
            _decisionContext.DistanceToPlayer = distToPlayer;
            _decisionContext.AttackRange = attackRange;
            _decisionContext.HealthRatio = _currentHealth / Mathf.Max(1f, maxHealth);
            _decisionContext.TimeSinceLostSight = _timeSinceLastSawPlayer;
            _decisionContext.GiveUpChaseDuration = alertSearchTimeout;

            AlertActionType action = _alertStateMachine.Tick(_decisionContext);

            switch (action)
            {
                case AlertActionType.MeleeAttack:
                    RotateTowards(playerTarget.position, turnSpeed * 1.5f);
                    if (_attackTimer <= 0f)
                    {
                        _attackTimer = attackCooldown;
                        Debug.Log($"[Enemy AI] {name} performed alert melee strike ({attackDamage} dmg)!");
                    }
                    break;

                case AlertActionType.ChasePlayer:
                    _pathRecalcTimer -= Time.deltaTime;
                    if (_pathRecalcTimer <= 0f)
                    {
                        RequestPathTo(playerTarget.position);
                        _pathRecalcTimer = 0.25f;
                    }
                    FollowCurrentPath(alertSpeed);
                    break;

                case AlertActionType.SearchLastKnownPosition:
                    if (_timeSinceLastSawPlayer > alertSearchTimeout)
                    {
                        _awareness = suspiciousThreshold + 0.1f;
                        EnterSuspiciousState(_lastSeenOrHeardPosition);
                        return;
                    }

                    bool reachedLastKnown = FollowCurrentPath(alertSpeed * 0.85f);
                    if (reachedLastKnown)
                    {
                        transform.Rotate(Vector3.up, 110f * Time.deltaTime);
                    }
                    break;
            }
        }

        public void OnHearNoise(Vector3 noisePosition)
        {
            if (_state == EnemyMindState.Dead || _state == EnemyMindState.Alert)
            {
                return;
            }

            _sawPlayerBrieflyInGreen = false;
            _awareness = Mathf.Max(_awareness, suspiciousThreshold + 0.15f);
            EnterSuspiciousState(noisePosition);
        }

        public bool CanBeStealthKilledBy(Vector3 attackerPosition, float maxRange)
        {
            if (_state == EnemyMindState.Dead || _state == EnemyMindState.Alert)
            {
                return false;
            }

            Vector3 toAttacker = attackerPosition - transform.position;
            toAttacker.y = 0f;
            if (toAttacker.magnitude > maxRange || toAttacker.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            Vector3 forward = transform.forward;
            forward.y = 0f;
            forward.Normalize();

            float dot = Vector3.Dot(forward, toAttacker.normalized);
            return dot < -0.15f;
        }

        public void TakeDamage(float damage, bool isStealthTakedown, Vector3 attackerPosition)
        {
            if (_state == EnemyMindState.Dead) return;

            if (isStealthTakedown)
            {
                _currentHealth = 0f;
                Die(silent: true);
                return;
            }

            _currentHealth -= damage;
            if (_currentHealth <= 0f)
            {
                _currentHealth = 0f;
                Die(silent: false);
                return;
            }

            // Survived melee hit -> immediately Alert and face attacker
            _lastSeenOrHeardPosition = attackerPosition;
            _awareness = 1f;
            EnterAlertState();
            RotateTowards(attackerPosition, 30f);
        }

        private void Die(bool silent)
        {
            _state = EnemyMindState.Dead;
            _currentPath.Clear();

            if (visionCone != null)
            {
                visionCone.SetVisible(false);
            }

            Collider col = GetComponent<Collider>();
            if (col != null)
            {
                col.enabled = false;
            }

            // Tip enemy over on the ground visually
            transform.position = new Vector3(transform.position.x, 0.45f, transform.position.z);
            transform.rotation = Quaternion.Euler(90f, transform.eulerAngles.y, 0f);

            Debug.Log(silent
                ? $"[Stealth] {name} silently eliminated from behind!"
                : $"[Combat] {name} defeated in melee combat!");
        }

        private void EnterGlanceState(Vector3 lookPosition)
        {
            _state = EnemyMindState.Glance;
            _stateTimer = glanceDuration;
            _lastSeenOrHeardPosition = lookPosition;
            _currentPath.Clear();
        }

        private void EnterSuspiciousState(Vector3 investigatePosition)
        {
            _state = EnemyMindState.Suspicious;
            _stateTimer = investigateWaitDuration;
            _lastSeenOrHeardPosition = investigatePosition;
            _pathRecalcTimer = 0.2f;
            RequestPathTo(investigatePosition);
        }

        private void EnterAlertState()
        {
            _state = EnemyMindState.Alert;
            _sawPlayerBrieflyInGreen = false;
            _timeSinceLastSawPlayer = 0f;
            _pathRecalcTimer = 0f;
            if (playerTarget != null)
            {
                RequestPathTo(playerTarget.position);
            }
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

            if (toWaypoint.magnitude <= waypointReachDist)
            {
                _pathIndex++;
                return _pathIndex >= _currentPath.Count;
            }

            Vector3 desiredDir = toWaypoint.normalized;
            Vector3 separation = ComputeSeparationForce();
            Vector3 finalDir = (desiredDir + separation * separationWeight);
            finalDir.y = 0f;
            if (finalDir.sqrMagnitude > 0.001f)
            {
                finalDir.Normalize();
            }
            else
            {
                finalDir = desiredDir;
            }

            RotateTowards(transform.position + desiredDir, turnSpeed);
            Vector3 nextPos = transform.position + finalDir * (speed * Time.deltaTime);
            nextPos.y = groundOffset;
            transform.position = nextPos;
            return false;
        }

        private Vector3 ComputeSeparationForce()
        {
            Vector3 force = Vector3.zero;
            for (int i = 0; i < ActiveEnemies.Count; i++)
            {
                EnemyStealthAI other = ActiveEnemies[i];
                if (other == null || other == this || !other.IsAlive) continue;

                Vector3 diff = transform.position - other.transform.position;
                diff.y = 0f;
                float dist = diff.magnitude;
                if (dist > 0.001f && dist < separationRadius)
                {
                    force += diff.normalized * ((separationRadius - dist) / separationRadius);
                }
            }

            return force;
        }

        private void RotateTowards(Vector3 worldPos, float speed)
        {
            Vector3 dir = worldPos - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return;

            Quaternion targetRot = Quaternion.LookRotation(dir.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, speed * Time.deltaTime);
        }

        private void UpdateVisionConeVisual()
        {
            if (visionCone == null) return;

            switch (_state)
            {
                case EnemyMindState.Patrol:
                case EnemyMindState.Glance:
                    float progress = Mathf.Clamp01(_awareness / Mathf.Max(0.01f, suspiciousThreshold));
                    visionCone.SetAlertLevelColor(AlertConeLevel.Green, progress);
                    break;
                case EnemyMindState.Suspicious:
                    visionCone.SetAlertLevelColor(AlertConeLevel.Yellow);
                    break;
                case EnemyMindState.Alert:
                    visionCone.SetAlertLevelColor(AlertConeLevel.Red);
                    break;
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (patrolPoints == null || patrolPoints.Length == 0) return;

            Gizmos.color = Color.cyan;
            for (int i = 0; i < patrolPoints.Length; i++)
            {
                Vector3 current = patrolPoints[i];
                Vector3 next = patrolPoints[(i + 1) % patrolPoints.Length];
                Gizmos.DrawSphere(current, 0.28f);
                Gizmos.DrawLine(current, next);
            }
        }
    }
}
