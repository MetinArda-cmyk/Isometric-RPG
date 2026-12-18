using IsometricRPG.AI;
using UnityEngine;

namespace IsometricRPG
{
    /// <summary>
    /// Drives either a standard Animator or an IsometricSpriteAnimator
    /// from transform motion and combat events (Idle, Walk, Run, Attack, Hit, Death).
    /// </summary>
    public class CharacterAnimationDriver : MonoBehaviour
    {
        [SerializeField] private Animator animator = null;
        [SerializeField] private IsometricSpriteAnimator spriteAnimator = null;
        [SerializeField] private float speedDampTime = 0.1f;

        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int IsMovingHash = Animator.StringToHash("IsMoving");
        private static readonly int IsSprintingHash = Animator.StringToHash("IsSprinting");
        private static readonly int IsDeadHash = Animator.StringToHash("IsDead");
        private static readonly int AttackHash = Animator.StringToHash("Attack");

        private Vector3 _lastPosition;
        private ClickToMoveController _playerMove;
        private LarryCompanionAI _companionMove;
        private float _smoothedSpeed;
        private bool _isDead;

        public bool HasSpriteAnimator => spriteAnimator != null && spriteAnimator.HasValidSpriteSet;

        public void SetAnimator(Animator targetAnimator)
        {
            animator = targetAnimator;
        }

        public void SetSpriteAnimator(IsometricSpriteAnimator targetSpriteAnimator)
        {
            spriteAnimator = targetSpriteAnimator;
        }

        public void TriggerAttack()
        {
            if (_isDead) return;

            if (animator != null)
            {
                animator.SetTrigger(AttackHash);
            }

            if (spriteAnimator != null)
            {
                spriteAnimator.TriggerAttack();
            }
        }

        public void TriggerHit()
        {
            if (_isDead) return;

            if (spriteAnimator != null)
            {
                spriteAnimator.TriggerHit();
            }
        }

        public void SetDead(bool dead)
        {
            _isDead = dead;

            if (animator != null)
            {
                animator.SetBool(IsDeadHash, dead);
            }

            if (spriteAnimator != null)
            {
                spriteAnimator.SetDead(dead);
            }
        }

        private void Awake()
        {
            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
            }

            if (spriteAnimator == null)
            {
                spriteAnimator = GetComponent<IsometricSpriteAnimator>();
            }

            _playerMove = GetComponent<ClickToMoveController>();
            _companionMove = GetComponent<LarryCompanionAI>();
            _lastPosition = transform.position;
        }

        private void LateUpdate()
        {
            if (animator == null && spriteAnimator == null) return;

            Vector3 delta = transform.position - _lastPosition;
            delta.y = 0f;
            float rawSpeed = Time.deltaTime > 0.0001f ? delta.magnitude / Time.deltaTime : 0f;
            _lastPosition = transform.position;

            bool explicitlyStopped =
                (_playerMove != null && !_playerMove.IsMoving) ||
                (_companionMove != null && !_companionMove.IsMoving);

            if (explicitlyStopped && rawSpeed < 0.05f)
            {
                _smoothedSpeed = 0f;
            }
            else
            {
                float smoothRate = rawSpeed < 0.05f ? 28f : 14f;
                float smoothFactor = 1f - Mathf.Exp(-smoothRate * Time.deltaTime);
                _smoothedSpeed = Mathf.Lerp(_smoothedSpeed, rawSpeed, smoothFactor);
            }

            bool isMoving = !explicitlyStopped && _smoothedSpeed > 0.15f;
            bool isSprinting = _playerMove != null && _playerMove.IsSprinting && isMoving;

            if (animator != null)
            {
                animator.SetFloat(SpeedHash, _smoothedSpeed, speedDampTime, Time.deltaTime);
                animator.SetBool(IsMovingHash, isMoving);
                if (_playerMove != null)
                {
                    animator.SetBool(IsSprintingHash, isSprinting);
                }
            }

            if (spriteAnimator != null)
            {
                spriteAnimator.SetLocomotion(_smoothedSpeed, isSprinting, immediateIdle: explicitlyStopped);
            }
        }
    }
}
