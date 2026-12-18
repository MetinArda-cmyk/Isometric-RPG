using System.Collections.Generic;
using IsometricRPG.Combat;
using IsometricRPG.Dialogue;
using UnityEngine;

namespace IsometricRPG.AI
{
    public enum EnemyMindState
    {
        Patrol,
        Glance,
        Suspicious,
        AreaSearch,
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
        [SerializeField] private float companionInstantRedDistance = 1.4f;
        [SerializeField, Range(0.1f, 1f)] private float companionAwarenessMultiplier = 0.35f;
        [SerializeField] private float suspiciousThreshold = 0.35f;
        [SerializeField] private float awarenessFillNearRate = 1.4f;
        [SerializeField] private float awarenessFillFarRate = 0.45f;
        [SerializeField] private float awarenessDecayRate = 0.25f;
        [SerializeField] private float glanceDuration = 2.0f;
        [SerializeField] private float investigateWaitDuration = 3.2f;
        [SerializeField] private float alertSearchTimeout = 5.0f;

        [Header("Group Coordination & Corpse Alert")]
        [SerializeField] private float corpseReportDelay = 1.5f;
        [SerializeField] private float playerSpotReportDelay = 1.5f;
        [SerializeField] private float groupSearchMinRadius = 3.5f;
        [SerializeField] private float groupSearchMaxRadius = 10.5f;
        [SerializeField] private float groupSearchDuration = 11.0f;
        [SerializeField] private float groupSearchPointWaitTime = 1.6f;
        [SerializeField] private float alertSoundRadius = 9.0f;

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

        private bool _corpseReported;
        private bool _isReportingCorpse;
        private float _corpseReportTimer;
        private EnemyStealthAI _discoveredCorpse;

        private bool _hasBroadcastPlayerSighting;
        private float _playerReportTimer;

        private readonly List<Vector3> _radialSearchPoints = new List<Vector3>(3);
        private int _radialSearchIndex;
        private float _groupSearchTimer;
        private float _radialPointWaitTimer;
        private Vector3 _groupSearchCenter;
        private bool _hasActiveGroupSearchCircle;

        [Header("Editor Debug Gizmos")]
        [SerializeField] private bool drawAlwaysGizmos = true;

        private CharacterAnimationDriver _animDriver;

        private List<Vector3> _currentPath = new List<Vector3>();
        private int _pathIndex;

        public EnemyMindState State => _state;
        public float CurrentHealth => _currentHealth;
        public float MaxHealth => maxHealth;
        public float Awareness => _awareness;
        public bool IsAlive => _state != EnemyMindState.Dead;
        public AlertActionType CurrentAlertAction => _alertStateMachine != null ? _alertStateMachine.CurrentAlertAction : AlertActionType.ChasePlayer;

        public bool CanSeeWorldPoint(Vector3 worldPoint)
        {
            return IsAlive && visionCone != null && visionCone.CanSeePoint(worldPoint, out _);
        }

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
            _animDriver = GetComponent<CharacterAnimationDriver>();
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
            bool canSeeCompanion = false;
            float distToCompanion = float.MaxValue;
            LarryNPC companion = GetActiveCompanion();

            if (visionCone != null)
            {
                if (playerTarget != null)
                {
                    canSeePlayer = visionCone.CanSeeTarget(playerTarget, out distToPlayer);
                }

                if (companion != null)
                {
                    canSeeCompanion = visionCone.CanSeeTarget(companion.transform, out distToCompanion);
                }
            }

            bool canSeeAnyHostile = canSeePlayer || canSeeCompanion;
            Transform activeTarget = ResolveCombatTarget(companion, canSeePlayer, distToPlayer, canSeeCompanion, distToCompanion, out float distToActiveTarget);

            UpdatePerception(canSeePlayer, distToPlayer, canSeeCompanion, distToCompanion, companion);
            UpdateCorpseDetection(canSeeAnyHostile);
            TickState(canSeeAnyHostile, activeTarget, distToActiveTarget);
            UpdateVisionConeVisual();
        }

        private LarryNPC GetActiveCompanion()
        {
            LarryNPC larry = LarryNPC.Instance;
            if (larry == null || !larry.IsAlive) return null;
            LarryCompanionAI companionAI = larry.GetComponent<LarryCompanionAI>();
            if (companionAI != null && companionAI.IsActiveCompanion)
            {
                return larry;
            }
            return larry.Attitude == LarryAttitude.GratefulAlly ? larry : null;
        }

        private Transform ResolveCombatTarget(
            LarryNPC companion,
            bool canSeePlayer,
            float distToPlayer,
            bool canSeeCompanion,
            float distToCompanion,
            out float bestDistance)
        {
            bool playerAlive = playerTarget != null;
            if (playerAlive)
            {
                PlayerCombatAndStealth pc = playerTarget.GetComponent<PlayerCombatAndStealth>();
                if (pc != null && !pc.IsAlive) playerAlive = false;
            }

            if (companion == null)
            {
                bestDistance = distToPlayer;
                return playerTarget;
            }

            float flatPlayerDist = playerAlive ? Vector3.Distance(transform.position, playerTarget.position) : float.MaxValue;
            float flatCompanionDist = Vector3.Distance(transform.position, companion.transform.position);

            if (!playerAlive)
            {
                bestDistance = canSeeCompanion ? distToCompanion : flatCompanionDist;
                return companion.transform;
            }

            // In combat (Alert), target whichever living ally is closer (so Larry can draw aggro when covering Alto)
            if (_state == EnemyMindState.Alert)
            {
                if (flatCompanionDist + 0.6f < flatPlayerDist)
                {
                    bestDistance = flatCompanionDist;
                    return companion.transform;
                }

                bestDistance = flatPlayerDist;
                return playerTarget;
            }

            if (canSeePlayer)
            {
                bestDistance = distToPlayer;
                return playerTarget;
            }

            if (canSeeCompanion)
            {
                bestDistance = distToCompanion;
                return companion.transform;
            }

            bestDistance = distToPlayer;
            return playerTarget;
        }

        private void UpdatePerception(bool canSeePlayer, float distToPlayer, bool canSeeCompanion, float distToCompanion, LarryNPC companion)
        {
            bool sawTarget = canSeePlayer || (canSeeCompanion && companion != null);

            if (sawTarget)
            {
                bool primaryIsPlayer = canSeePlayer;
                Vector3 seenPos = primaryIsPlayer ? playerTarget.position : companion.transform.position;
                float seenDist = primaryIsPlayer ? distToPlayer : distToCompanion;
                float awarenessMult = primaryIsPlayer ? 1f : companionAwarenessMultiplier;
                float instantRedDist = primaryIsPlayer ? closeInstantRedDistance : companionInstantRedDistance;

                _lastSeenOrHeardPosition = seenPos;
                _timeSinceLastSawPlayer = 0f;

                if (!_hasBroadcastPlayerSighting && (primaryIsPlayer || _awareness >= suspiciousThreshold))
                {
                    _playerReportTimer += Time.deltaTime * awarenessMult;
                    if (_playerReportTimer >= playerSpotReportDelay)
                    {
                        _hasBroadcastPlayerSighting = true;
                        BroadcastPlayerSpotted(seenPos);
                    }
                }

                if (seenDist <= instantRedDist)
                {
                    _awareness = 1f;
                    EnterAlertState();
                    return;
                }

                float distanceFactor = 1f - Mathf.Clamp01((seenDist - instantRedDist) /
                    Mathf.Max(0.1f, visionCone.ViewDistance - instantRedDist));
                float fillRate = Mathf.Lerp(awarenessFillFarRate, awarenessFillNearRate, distanceFactor) * awarenessMult;
                _awareness = Mathf.Clamp01(_awareness + fillRate * Time.deltaTime);

                if (_awareness >= 1f)
                {
                    EnterAlertState();
                }
                else if (_awareness >= suspiciousThreshold)
                {
                    if (_state == EnemyMindState.Patrol || _state == EnemyMindState.Glance || _state == EnemyMindState.AreaSearch)
                    {
                        EnterSuspiciousState(_lastSeenOrHeardPosition);
                    }
                    else if (_state == EnemyMindState.Suspicious)
                    {
                        _stateTimer = investigateWaitDuration;
                    }
                }
                else if (_state == EnemyMindState.Patrol && primaryIsPlayer)
                {
                    // Spotted briefly at far edge of green cone
                    _sawPlayerBrieflyInGreen = true;
                }
            }
            else
            {
                _timeSinceLastSawPlayer += Time.deltaTime;

                if (_state == EnemyMindState.Patrol)
                {
                    _playerReportTimer = 0f;
                    _hasBroadcastPlayerSighting = false;
                }

                // If player briefly entered green cone at a distance and left -> Glance, then resume same patrol
                if (_state == EnemyMindState.Patrol && _sawPlayerBrieflyInGreen)
                {
                    _sawPlayerBrieflyInGreen = false;
                    EnterGlanceState(_lastSeenOrHeardPosition);
                    return;
                }

                if (_state != EnemyMindState.Alert && _state != EnemyMindState.AreaSearch)
                {
                    _awareness = Mathf.Max(0f, _awareness - awarenessDecayRate * Time.deltaTime);
                }
            }
        }

        private void UpdateCorpseDetection(bool canSeePlayer)
        {
            if (canSeePlayer || _state == EnemyMindState.Alert) return;

            if (_isReportingCorpse)
            {
                if (_discoveredCorpse == null || _discoveredCorpse._corpseReported)
                {
                    _isReportingCorpse = false;
                    return;
                }

                RotateTowards(_discoveredCorpse.transform.position, glanceTurnSpeed);
                _corpseReportTimer -= Time.deltaTime;
                if (_corpseReportTimer <= 0f)
                {
                    _isReportingCorpse = false;
                    _discoveredCorpse._corpseReported = true;
                    BroadcastCorpseAlarm(_discoveredCorpse.transform.position);
                }
                return;
            }

            if (_state != EnemyMindState.Patrol && _state != EnemyMindState.Glance && _state != EnemyMindState.Suspicious)
            {
                return;
            }

            if (visionCone == null) return;

            for (int i = 0; i < ActiveEnemies.Count; i++)
            {
                EnemyStealthAI other = ActiveEnemies[i];
                if (other == null || other == this || other.IsAlive || other._corpseReported) continue;

                if (visionCone.CanSeeTarget(other.transform, out _))
                {
                    _discoveredCorpse = other;
                    _isReportingCorpse = true;
                    _corpseReportTimer = corpseReportDelay;
                    _sawPlayerBrieflyInGreen = false;
                    _awareness = Mathf.Max(_awareness, suspiciousThreshold + 0.1f);
                    EnterSuspiciousState(other.transform.position);
                    Debug.Log($"[Enemy AI] {name} spotted fallen ally {other.name}! Alerting squad in {corpseReportDelay:0.0}s...");
                    break;
                }
            }
        }

        private void TickState(bool canSeeAnyHostile, Transform activeTarget, float distToTarget)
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
                    TickSuspicious(canSeeAnyHostile);
                    break;
                case EnemyMindState.AreaSearch:
                    TickAreaSearch(canSeeAnyHostile);
                    break;
                case EnemyMindState.Alert:
                    TickAlert(canSeeAnyHostile, activeTarget, distToTarget);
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

                if (!canSeePlayer && !_isReportingCorpse)
                {
                    _stateTimer -= Time.deltaTime;
                    if (_stateTimer <= 0f)
                    {
                        ReturnToPatrol();
                    }
                }
            }
        }

        private void TickAreaSearch(bool canSeePlayer)
        {
            if (canSeePlayer)
            {
                _awareness = 1f;
                EnterAlertState();
                return;
            }

            _groupSearchTimer -= Time.deltaTime;
            if (_groupSearchTimer <= 0f)
            {
                ReturnToPatrol();
                return;
            }

            if (_radialSearchPoints.Count == 0)
            {
                ReturnToPatrol();
                return;
            }

            if (_radialPointWaitTimer > 0f)
            {
                float scanAngle = Mathf.Sin(Time.time * 3.0f) * 55f;
                Vector3 scanDir = Quaternion.Euler(0f, scanAngle, 0f) * transform.forward;
                RotateTowards(transform.position + scanDir, glanceTurnSpeed);

                _radialPointWaitTimer -= Time.deltaTime;
                if (_radialPointWaitTimer <= 0f)
                {
                    _radialSearchIndex = (_radialSearchIndex + 1) % _radialSearchPoints.Count;
                    RequestPathTo(_radialSearchPoints[_radialSearchIndex]);
                }
                return;
            }

            if (FollowCurrentPath(alertSpeed * 0.8f))
            {
                _radialPointWaitTimer = groupSearchPointWaitTime;
            }
        }

        private void TickAlert(bool canSeeAnyHostile, Transform activeTarget, float distToTarget)
        {
            Transform target = activeTarget != null ? activeTarget : playerTarget;
            _decisionContext.Owner = this;
            _decisionContext.Player = target;
            _decisionContext.CanSeePlayer = canSeeAnyHostile;
            _decisionContext.DistanceToPlayer = distToTarget;
            _decisionContext.AttackRange = attackRange;
            _decisionContext.HealthRatio = _currentHealth / Mathf.Max(1f, maxHealth);
            _decisionContext.TimeSinceLostSight = _timeSinceLastSawPlayer;
            _decisionContext.GiveUpChaseDuration = alertSearchTimeout;

            AlertActionType action = _alertStateMachine.Tick(_decisionContext);

            switch (action)
            {
                case AlertActionType.MeleeAttack:
                    if (target == null) break;
                    RotateTowards(target.position, turnSpeed * 1.5f);

                    PlayerCombatAndStealth playerCombat = target.GetComponent<PlayerCombatAndStealth>();
                    LarryNPC larryTarget = target.GetComponent<LarryNPC>();
                    if ((playerCombat != null && !playerCombat.IsAlive) || (larryTarget != null && !larryTarget.IsAlive))
                    {
                        break;
                    }

                    if (_attackTimer <= 0f)
                    {
                        _attackTimer = attackCooldown;
                        if (_animDriver != null) _animDriver.TriggerAttack();
                        if (playerCombat != null)
                        {
                            playerCombat.TakeDamage(attackDamage);
                        }
                        else if (larryTarget != null)
                        {
                            larryTarget.TakeDamage(attackDamage);
                        }
                        Debug.Log($"[Enemy AI] {name} performed alert melee strike ({attackDamage} dmg) on {target.name}!");
                    }
                    break;

                case AlertActionType.ChasePlayer:
                    if (target == null) break;
                    _pathRecalcTimer -= Time.deltaTime;
                    if (_pathRecalcTimer <= 0f)
                    {
                        RequestPathTo(target.position);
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
            if (_animDriver != null) _animDriver.TriggerHit();
            _lastSeenOrHeardPosition = attackerPosition;
            _awareness = 1f;
            EnterAlertState();
            RotateTowards(attackerPosition, 30f);
        }

        private void Die(bool silent)
        {
            _state = EnemyMindState.Dead;
            _isReportingCorpse = false;
            _hasActiveGroupSearchCircle = false;
            _currentPath.Clear();
            if (_animDriver != null) _animDriver.SetDead(true);

            if (visionCone != null)
            {
                visionCone.SetVisible(false);
            }

            Collider col = GetComponent<Collider>();
            if (col != null)
            {
                col.enabled = false;
            }

            // Tip 3D placeholder capsule over only if no 2D sprite death animation is active
            if (_animDriver == null || !_animDriver.HasSpriteAnimator)
            {
                transform.position = new Vector3(transform.position.x, 0.45f, transform.position.z);
                transform.rotation = Quaternion.Euler(90f, transform.eulerAngles.y, 0f);
            }

            Debug.Log(silent
                ? $"[Stealth] {name} silently eliminated from behind!"
                : $"[Combat] {name} defeated in melee combat!");
        }

        private void BroadcastCorpseAlarm(Vector3 corpsePos)
        {
            SoundCueUtility.PlayCorpseAlarm(transform.position);
            NoiseRingVisual.Spawn(transform.position, alertSoundRadius, 0.85f, new Color(1f, 0.55f, 0.1f, 0.95f));
            Debug.Log($"[Enemy AI] {name} raised CORPSE ALARM! Squad searching around {corpsePos}.");

            List<EnemyStealthAI> aliveSquad = new List<EnemyStealthAI>();
            for (int i = 0; i < ActiveEnemies.Count; i++)
            {
                EnemyStealthAI member = ActiveEnemies[i];
                if (member != null && member.IsAlive)
                {
                    aliveSquad.Add(member);
                }
            }

            int total = aliveSquad.Count;
            for (int i = 0; i < total; i++)
            {
                aliveSquad[i].StartRadialGroupSearch(corpsePos, i, total);
            }
        }

        private void BroadcastPlayerSpotted(Vector3 playerPos)
        {
            SoundCueUtility.PlayAlertWhistle(transform.position);
            NoiseRingVisual.Spawn(transform.position, alertSoundRadius, 0.8f, new Color(1f, 0.18f, 0.18f, 0.95f));
            Debug.Log($"[Enemy AI] {name} spotted player & sounded alarm at {transform.position}!");

            for (int i = 0; i < ActiveEnemies.Count; i++)
            {
                EnemyStealthAI ally = ActiveEnemies[i];
                if (ally != null && ally != this && ally.IsAlive)
                {
                    ally.OnAllySpottedPlayer(playerPos);
                }
            }
        }

        public void OnAllySpottedPlayer(Vector3 playerPos)
        {
            if (_state == EnemyMindState.Dead) return;

            _isReportingCorpse = false;
            _hasBroadcastPlayerSighting = true;
            _lastSeenOrHeardPosition = playerPos;
            _awareness = 1f;
            _timeSinceLastSawPlayer = 0f;
            _state = EnemyMindState.Alert;
            RequestPathTo(playerPos);
        }

        public void StartRadialGroupSearch(Vector3 center, int squadIndex, int squadTotal)
        {
            if (_state == EnemyMindState.Dead || _state == EnemyMindState.Alert) return;

            _isReportingCorpse = false;
            _sawPlayerBrieflyInGreen = false;
            _awareness = Mathf.Max(_awareness, suspiciousThreshold + 0.3f);
            _state = EnemyMindState.AreaSearch;
            _groupSearchCenter = center;
            _hasActiveGroupSearchCircle = true;
            _groupSearchTimer = groupSearchDuration;
            _radialPointWaitTimer = 0f;
            _radialSearchIndex = 0;
            _radialSearchPoints.Clear();

            float sectorStep = 360f / Mathf.Max(1, squadTotal);
            float baseAngle = sectorStep * squadIndex;

            // Assign distinct radii & sector angles per enemy so each searches a different part of the circle
            float r1 = Mathf.Lerp(groupSearchMinRadius, groupSearchMaxRadius, (squadIndex % 2 == 0) ? 0.28f : 0.78f);
            float r2 = Mathf.Lerp(groupSearchMinRadius, groupSearchMaxRadius, (squadIndex % 2 == 0) ? 0.88f : 0.38f);
            float r3 = Mathf.Lerp(groupSearchMinRadius, groupSearchMaxRadius, 0.58f);

            AddWalkableRadialPoint(center, baseAngle, r1);
            AddWalkableRadialPoint(center, baseAngle + sectorStep * 0.45f, r2);
            AddWalkableRadialPoint(center, baseAngle - sectorStep * 0.35f, r3);

            if (_radialSearchPoints.Count > 0)
            {
                _lastSeenOrHeardPosition = _radialSearchPoints[0];
                RequestPathTo(_radialSearchPoints[0]);
            }
        }

        private void AddWalkableRadialPoint(Vector3 center, float angleDeg, float radius)
        {
            float rad = angleDeg * Mathf.Deg2Rad;
            Vector3 candidate = center + new Vector3(Mathf.Cos(rad) * radius, 0f, Mathf.Sin(rad) * radius);
            candidate.y = groundOffset;

            if (aStarGrid != null)
            {
                AStarNode node = aStarGrid.FindNearestWalkableNode(candidate, 8);
                if (node != null && node.Walkable)
                {
                    candidate = node.WorldPosition;
                    candidate.y = groundOffset;
                }
            }

            _radialSearchPoints.Add(candidate);
        }

        private void ReturnToPatrol()
        {
            _awareness = 0f;
            _isReportingCorpse = false;
            _hasBroadcastPlayerSighting = false;
            _hasActiveGroupSearchCircle = false;
            _playerReportTimer = 0f;
            _state = EnemyMindState.Patrol;
            _stateTimer = 0f;
            if (patrolPoints != null && patrolPoints.Length > 0)
            {
                RequestPathTo(patrolPoints[_patrolIndex]);
            }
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

            // Skip any initial waypoints we are already standing on so periodic repathing
            // doesn't cause a 1-frame stall or backward twitch.
            while (_currentPath != null && _pathIndex < _currentPath.Count - 1)
            {
                Vector3 diff = _currentPath[_pathIndex] - transform.position;
                diff.y = 0f;
                if (diff.magnitude <= waypointReachDist)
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

            // Advance past any reached waypoints in the same frame so the enemy
            // never stalls for 1 frame at A* corners (which would flicker the run animation).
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
                case EnemyMindState.AreaSearch:
                case EnemyMindState.Alert:
                    visionCone.SetAlertLevelColor(AlertConeLevel.Red);
                    break;
            }
        }

        private void OnDrawGizmos()
        {
            if (!drawAlwaysGizmos) return;
            DrawDebugGizmos(isSelected: false);
        }

        private void OnDrawGizmosSelected()
        {
            DrawDebugGizmos(isSelected: true);
        }

        private void DrawDebugGizmos(bool isSelected)
        {
            // 1. Patrol waypoints & loop
            if (patrolPoints != null && patrolPoints.Length > 0)
            {
                Gizmos.color = isSelected ? Color.cyan : new Color(0f, 0.85f, 1f, 0.55f);
                for (int i = 0; i < patrolPoints.Length; i++)
                {
                    Vector3 current = patrolPoints[i];
                    Vector3 next = patrolPoints[(i + 1) % patrolPoints.Length];
                    Gizmos.DrawSphere(current, isSelected ? 0.30f : 0.22f);
                    Gizmos.DrawLine(current, next);
                }
            }

            if (!Application.isPlaying) return;

            // 2. Active A* path in real-time
            if (_currentPath != null && _currentPath.Count > 0 && _pathIndex < _currentPath.Count)
            {
                Gizmos.color = _state == EnemyMindState.Alert || _state == EnemyMindState.AreaSearch
                    ? new Color(1f, 0.25f, 0.2f, 0.9f)
                    : new Color(1f, 0.92f, 0.2f, 0.85f);

                Vector3 prev = transform.position;
                for (int i = _pathIndex; i < _currentPath.Count; i++)
                {
                    Vector3 wp = _currentPath[i];
                    wp.y = 0.25f;
                    Gizmos.DrawLine(prev, wp);
                    Gizmos.DrawWireSphere(wp, 0.16f);
                    prev = wp;
                }
            }

            // 3. Corpse radial group search circles & assigned sector points
            if (_hasActiveGroupSearchCircle && _state == EnemyMindState.AreaSearch)
            {
                Vector3 center = new Vector3(_groupSearchCenter.x, 0.18f, _groupSearchCenter.z);
                DrawGizmoCircle(center, groupSearchMinRadius, new Color(1f, 0.65f, 0.1f, 0.8f));
                DrawGizmoCircle(center, groupSearchMaxRadius, new Color(1f, 0.18f, 0.18f, 0.85f));
                Gizmos.color = Color.red;
                Gizmos.DrawWireSphere(center, 0.45f);

                for (int i = 0; i < _radialSearchPoints.Count; i++)
                {
                    Vector3 pt = _radialSearchPoints[i];
                    pt.y = 0.25f;
                    bool isCurrentTarget = (i == _radialSearchIndex);
                    Gizmos.color = isCurrentTarget ? new Color(1f, 0.35f, 0f, 1f) : new Color(1f, 0.8f, 0.2f, 0.65f);
                    Gizmos.DrawSphere(pt, isCurrentTarget ? 0.32f : 0.20f);
                    if (isCurrentTarget)
                    {
                        Gizmos.DrawLine(transform.position, pt);
                    }
                }
            }

            // 4. Last heard/seen marker
            if (_state == EnemyMindState.Suspicious || _state == EnemyMindState.Glance || _state == EnemyMindState.Alert)
            {
                Gizmos.color = new Color(1f, 0.5f, 0f, 0.85f);
                Vector3 marker = new Vector3(_lastSeenOrHeardPosition.x, 0.3f, _lastSeenOrHeardPosition.z);
                Gizmos.DrawWireSphere(marker, 0.35f);
            }

#if UNITY_EDITOR
            string stateLabel = $"{name} [{_state}]";
            if (_state == EnemyMindState.AreaSearch)
            {
                stateLabel += $"\nArama: {_groupSearchTimer:0.0}s";
            }
            else if (_isReportingCorpse)
            {
                stateLabel += $"\nCeset Alarmi: {_corpseReportTimer:0.0}s";
            }
            else if (_awareness > 0.05f && _state != EnemyMindState.Dead)
            {
                stateLabel += $"\nFarkindalik: {Mathf.RoundToInt(_awareness * 100f)}%";
            }

            UnityEditor.Handles.Label(transform.position + Vector3.up * 2.35f, stateLabel);
#endif
        }

        private static void DrawGizmoCircle(Vector3 center, float radius, Color color, int segments = 40)
        {
            Gizmos.color = color;
            Vector3 prevPoint = center + new Vector3(radius, 0f, 0f);
            for (int i = 1; i <= segments; i++)
            {
                float angle = (i / (float)segments) * Mathf.PI * 2f;
                Vector3 nextPoint = center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                Gizmos.DrawLine(prevPoint, nextPoint);
                prevPoint = nextPoint;
            }
        }
    }
}
