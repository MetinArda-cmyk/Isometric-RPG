using IsometricRPG.AI;
using IsometricRPG.Dialogue;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace IsometricRPG.Combat
{
    public class PlayerCombatAndStealth : MonoBehaviour
    {
        [Header("Health")]
        [SerializeField] private float maxHealth = 100f;

        [Header("Melee Attack")]
        [SerializeField] private float meleeRange = 2.5f;
        [SerializeField] private float meleeDamage = 50f;
        [SerializeField] private float meleeCooldown = 0.55f;
        [SerializeField] private float meleeMovementLockDuration = 0.48f;

        [Header("Stealth Takedown")]
        [SerializeField] private float takedownRange = 2.6f;
        [SerializeField] private float takedownMovementLockDuration = 0.58f;

        [Header("Distraction Rock")]
        [SerializeField] private float maxThrowRange = 14f;
        [SerializeField] private float rockNoiseRadius = 10f;
        [SerializeField] private float throwCooldown = 0.75f;
        [SerializeField] private LayerMask groundLayerMask = 1 << 8;

        private Camera _mainCamera;
        private ClickToMoveController _moveController;
        private CharacterAnimationDriver _animDriver;
        private float _currentHealth;
        private float _meleeTimer;
        private float _throwTimer;
        private float _movementLockTimer;

        public float CurrentHealth => _currentHealth;
        public float MaxHealth => maxHealth;
        public bool IsAlive => _currentHealth > 0f;
        public bool IsMovementLocked => _movementLockTimer > 0f;
        public EnemyStealthAI AvailableStealthTarget { get; private set; }
        public EnemyStealthAI AvailableMeleeTarget { get; private set; }
        public string LastActionMessage { get; private set; }
        private float _messageTimer;

        private void Awake()
        {
            _currentHealth = maxHealth;
            _mainCamera = Camera.main;
            _moveController = GetComponent<ClickToMoveController>();
            _animDriver = GetComponent<CharacterAnimationDriver>();
        }

        public void TakeDamage(float damage)
        {
            if (!IsAlive) return;
            _currentHealth = Mathf.Max(0f, _currentHealth - damage);
            if (_currentHealth <= 0f)
            {
                if (_moveController != null) _moveController.StopMovement();
            _movementLockTimer = Mathf.Max(_movementLockTimer, takedownMovementLockDuration);
                if (_animDriver != null) _animDriver.SetDead(true);
                Debug.Log("[Combat] Alto defeated!");
            }
            else if (_animDriver != null)
            {
                _animDriver.TriggerHit();
            }
        }

        private void Update()
        {
            if (_meleeTimer > 0f) _meleeTimer -= Time.deltaTime;
            if (_throwTimer > 0f) _throwTimer -= Time.deltaTime;
            if (_movementLockTimer > 0f) _movementLockTimer -= Time.deltaTime;
            if (_messageTimer > 0f)
            {
                _messageTimer -= Time.deltaTime;
                if (_messageTimer <= 0f) LastActionMessage = null;
            }

            if (!IsAlive)
            {
                AvailableStealthTarget = null;
                AvailableMeleeTarget = null;
                return;
            }

            RefreshContextTargets();
            HandleCombatAndStealthInput();
        }

        private void RefreshContextTargets()
        {
            AvailableStealthTarget = FindBestStealthTarget();
            AvailableMeleeTarget = FindClosestEnemyInRange(meleeRange);
        }

        private void HandleCombatAndStealthInput()
        {
            if (!IsAlive || DialogueUIController.IsDialogueActive) return;

            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            if (kb != null && kb.eKey.wasPressedThisFrame)
            {
                TryStealthTakedown();
            }

            if (kb != null && (kb.fKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
            {
                TryMeleeAttack();
            }

            bool throwTriggered = (mouse != null && mouse.rightButton.wasPressedThisFrame)
                                  || (kb != null && kb.gKey.wasPressedThisFrame);

            if (throwTriggered)
            {
                if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                {
                    return;
                }
                TryThrowDistractionRock();
            }
        }

        private void TryStealthTakedown()
        {
            EnemyStealthAI target = FindBestStealthTarget();
            if (target == null)
            {
                SetStatusMessage("Arkadan sessiz öldürme için uygun düşman yok.");
                return;
            }

            if (_moveController != null) _moveController.StopMovement();
            _movementLockTimer = Mathf.Max(_movementLockTimer, takedownMovementLockDuration);

            Vector3 dirToEnemy = target.transform.position - transform.position;
            dirToEnemy.y = 0f;
            if (dirToEnemy.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.LookRotation(dirToEnemy.normalized, Vector3.up);
            }

            if (_animDriver != null) _animDriver.TriggerAttack();
            target.TakeDamage(target.MaxHealth, isStealthTakedown: true, transform.position);
            NoiseRingVisual.Spawn(target.transform.position, 1.3f, 0.35f, new Color(0.3f, 1f, 0.7f, 0.9f));
            SetStatusMessage($"Sessiz Öldürme: {target.name}!");
        }

        private void TryMeleeAttack()
        {
            if (_meleeTimer > 0f) return;

            _meleeTimer = meleeCooldown;
            if (_moveController != null) _moveController.StopMovement();
            _movementLockTimer = Mathf.Max(_movementLockTimer, meleeMovementLockDuration);

            EnemyStealthAI target = FindClosestEnemyInRange(meleeRange);
            Vector3 swingOrigin = transform.position + transform.forward * 1.1f;

            if (target != null)
            {
                Vector3 dirToEnemy = target.transform.position - transform.position;
                dirToEnemy.y = 0f;
                if (dirToEnemy.sqrMagnitude > 0.001f)
                {
                    transform.rotation = Quaternion.LookRotation(dirToEnemy.normalized, Vector3.up);
                    swingOrigin = transform.position + dirToEnemy.normalized * 1.1f;
                }

                target.TakeDamage(meleeDamage, isStealthTakedown: false, transform.position);
                SetStatusMessage($"Yakın Dövüş Saldırısı! ({meleeDamage} hasar)");
            }
            else
            {
                SetStatusMessage("Yakın Dövüş Saldırısı (boşa)");
            }

            if (_animDriver != null) _animDriver.TriggerAttack();
            NoiseRingVisual.Spawn(swingOrigin, 1.5f, 0.25f, new Color(1f, 0.35f, 0.2f, 0.95f));
        }

        private void TryThrowDistractionRock()
        {
            if (_throwTimer > 0f || Mouse.current == null) return;

            if (_mainCamera == null) _mainCamera = Camera.main;
            if (_mainCamera == null) return;

            Ray ray = _mainCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (!Physics.Raycast(ray, out RaycastHit hit, 500f, groundLayerMask, QueryTriggerInteraction.Ignore))
            {
                return;
            }

            Vector3 throwDir = hit.point - transform.position;
            throwDir.y = 0f;
            float dist = throwDir.magnitude;

            Vector3 targetPoint = hit.point;
            if (dist > maxThrowRange && dist > 0.001f)
            {
                targetPoint = transform.position + throwDir.normalized * maxThrowRange;
                targetPoint.y = hit.point.y;
            }

            if (throwDir.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.LookRotation(throwDir.normalized, Vector3.up);
            }

            _throwTimer = throwCooldown;
            Vector3 startPos = transform.position + Vector3.up * 0.4f + transform.forward * 0.5f;
            DistractionRock.SpawnAndThrow(startPos, targetPoint, rockNoiseRadius);
            SetStatusMessage("Taş atıldı! Ses çıkarması bekleniyor...");
        }

        private EnemyStealthAI FindBestStealthTarget()
        {
            EnemyStealthAI best = null;
            float bestDist = float.MaxValue;

            for (int i = 0; i < EnemyStealthAI.All.Count; i++)
            {
                EnemyStealthAI enemy = EnemyStealthAI.All[i];
                if (enemy == null || !enemy.IsAlive) continue;

                if (!enemy.CanBeStealthKilledBy(transform.position, takedownRange)) continue;

                float dist = Vector3.Distance(transform.position, enemy.transform.position);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = enemy;
                }
            }

            return best;
        }

        private EnemyStealthAI FindClosestEnemyInRange(float maxDist)
        {
            EnemyStealthAI best = null;
            float bestDist = maxDist;

            for (int i = 0; i < EnemyStealthAI.All.Count; i++)
            {
                EnemyStealthAI enemy = EnemyStealthAI.All[i];
                if (enemy == null || !enemy.IsAlive) continue;

                Vector3 diff = enemy.transform.position - transform.position;
                diff.y = 0f;
                float dist = diff.magnitude;
                if (dist <= bestDist)
                {
                    bestDist = dist;
                    best = enemy;
                }
            }

            return best;
        }

        private void SetStatusMessage(string msg)
        {
            LastActionMessage = msg;
            _messageTimer = 2.2f;
        }
    }
}
