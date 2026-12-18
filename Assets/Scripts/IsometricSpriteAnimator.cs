using UnityEngine;

namespace IsometricRPG
{
    /// <summary>
    /// Renders a 16-direction pre-rendered isometric character using billboarded SpriteRenderers.
    /// Automatically picks the direction (000..337) from the character's world forward vector
    /// relative to the active camera, and plays Idle / Walk / Run / Attack / Hit / Death clips.
    /// </summary>
    public class IsometricSpriteAnimator : MonoBehaviour
    {
        [Header("Sprite Data")]
        [SerializeField] private IsometricSpriteSet spriteSet;

        [Header("Renderers")]
        [SerializeField] private Transform visualRoot;
        [SerializeField] private SpriteRenderer bodyRenderer;
        [SerializeField] private SpriteRenderer shadowRenderer;

        [Header("Visual Placement")]
        [SerializeField] private Vector3 visualLocalOffset = new Vector3(0f, 0.12f, 0f);
        [SerializeField] private float visualScale = 2.1f;
        [SerializeField] private float shadowDepthOffset = 0.02f;
        [SerializeField] private int bodySortingOrder = 10;
        [SerializeField] private int shadowSortingOrder = 5;

        [Header("Orthographic Ground-Clip Prevention")]
        [SerializeField] private float cameraPullOffset = 0.45f;
        [SerializeField] private float deadCameraPullOffset = 2.25f;

        [Header("Locomotion Hysteresis")]
        [SerializeField] private float walkEnterThreshold = 0.22f;
        [SerializeField] private float walkExitThreshold = 0.10f;
        [SerializeField] private float runEnterThreshold = 3.5f;
        [SerializeField] private float runExitThreshold = 2.9f;
        [SerializeField] private float idleDebounceDuration = 0.09f;

        [Header("Direction Stability")]
        [SerializeField] private float directionHysteresisDegrees = 4.5f;

        private Camera _mainCamera;
        private IsometricAnimState _currentState = IsometricAnimState.Idle;
        private IsometricAnimState _locomotionState = IsometricAnimState.Idle;
        private int _currentDirIndex = 8; // Default facing camera (180 deg)
        private bool _hasInitializedDirection;
        private float _frameTimer;
        private int _frameIndex;
        private bool _isDead;
        private bool _isPlayingOneShot;
        private float _lowSpeedTimer;
        private float _currentCameraPull;

        public IsometricSpriteSet SpriteSet => spriteSet;
        public IsometricAnimState CurrentState => _currentState;
        public bool HasValidSpriteSet => spriteSet != null && (spriteSet.idle != null || spriteSet.walk != null);

        public void Configure(
            IsometricSpriteSet newSpriteSet,
            Transform newVisualRoot,
            SpriteRenderer newBodyRenderer,
            SpriteRenderer newShadowRenderer,
            float scale = 2.1f,
            Vector3? localOffset = null)
        {
            spriteSet = newSpriteSet;
            visualRoot = newVisualRoot;
            bodyRenderer = newBodyRenderer;
            shadowRenderer = newShadowRenderer;
            visualScale = scale;
            if (localOffset.HasValue)
            {
                visualLocalOffset = localOffset.Value;
            }

            _currentCameraPull = _isDead ? deadCameraPullOffset : cameraPullOffset;
            ApplyVisualTransformSettings();
            ApplyCurrentFrame();
        }

        private void Awake()
        {
            _mainCamera = Camera.main;
            _currentCameraPull = cameraPullOffset;
            EnsureVisualHierarchy();
            ApplyVisualTransformSettings();
        }

        private void Start()
        {
            UpdateDirectionIndex();
            ApplyCurrentFrame();
        }

        private void Update()
        {
            if (spriteSet == null) return;

            if (!_isDead)
            {
                UpdateDirectionIndex();
            }

            AdvanceAnimation(Time.deltaTime);
            ApplyCurrentFrame();
        }

        private void LateUpdate()
        {
            if (visualRoot == null) return;

            if (_mainCamera == null)
            {
                _mainCamera = Camera.main;
            }

            float targetPull = _isDead ? deadCameraPullOffset : cameraPullOffset;
            _currentCameraPull = Mathf.MoveTowards(_currentCameraPull, targetPull, 10f * Time.deltaTime);

            Vector3 basePos = transform.position + visualLocalOffset;
            if (_mainCamera != null)
            {
                // Pulling along -cam.forward in an orthographic camera causes zero screen-space shift
                // while lifting the billboard quad above the ground plane so fallen sprites never clip.
                visualRoot.position = basePos - _mainCamera.transform.forward * _currentCameraPull;
                visualRoot.rotation = _mainCamera.transform.rotation;
            }
            else
            {
                visualRoot.position = basePos;
            }
        }

        public void SetLocomotion(float horizontalSpeed, bool forceSprint, bool immediateIdle = false)
        {
            if (_isDead) return;

            IsometricAnimState desired = _locomotionState;

            if (immediateIdle && horizontalSpeed < walkExitThreshold)
            {
                _lowSpeedTimer = 0f;
                desired = IsometricAnimState.Idle;
            }
            else
            {
                switch (_locomotionState)
                {
                    case IsometricAnimState.Idle:
                        _lowSpeedTimer = 0f;
                        if (horizontalSpeed > walkEnterThreshold)
                        {
                            desired = (forceSprint || horizontalSpeed >= runEnterThreshold)
                                ? IsometricAnimState.Run
                                : IsometricAnimState.Walk;
                        }
                        break;

                    case IsometricAnimState.Walk:
                        if (horizontalSpeed < walkExitThreshold)
                        {
                            _lowSpeedTimer += Time.deltaTime;
                            if (_lowSpeedTimer >= idleDebounceDuration)
                            {
                                desired = IsometricAnimState.Idle;
                                _lowSpeedTimer = 0f;
                            }
                        }
                        else
                        {
                            _lowSpeedTimer = 0f;
                            if (forceSprint || horizontalSpeed >= runEnterThreshold)
                            {
                                desired = IsometricAnimState.Run;
                            }
                        }
                        break;

                    case IsometricAnimState.Run:
                        if (horizontalSpeed < walkExitThreshold)
                        {
                            _lowSpeedTimer += Time.deltaTime;
                            if (_lowSpeedTimer >= idleDebounceDuration)
                            {
                                desired = IsometricAnimState.Idle;
                                _lowSpeedTimer = 0f;
                            }
                        }
                        else
                        {
                            _lowSpeedTimer = 0f;
                            if (!forceSprint && horizontalSpeed < runExitThreshold)
                            {
                                desired = IsometricAnimState.Walk;
                            }
                        }
                        break;

                    default:
                        desired = IsometricAnimState.Idle;
                        break;
                }
            }

            IsometricAnimState previousLocomotion = _locomotionState;
            _locomotionState = desired;

            if (!_isPlayingOneShot && _currentState != desired)
            {
                bool preservePhase =
                    (previousLocomotion == IsometricAnimState.Walk && desired == IsometricAnimState.Run) ||
                    (previousLocomotion == IsometricAnimState.Run && desired == IsometricAnimState.Walk);
                PlayState(desired, isOneShot: false, preserveNormalizedPhase: preservePhase);
            }
        }

        public void TriggerAttack()
        {
            if (_isDead || spriteSet == null) return;
            PlayState(IsometricAnimState.Attack, isOneShot: true, preserveNormalizedPhase: false);
        }

        public void TriggerHit()
        {
            if (_isDead || spriteSet == null) return;
            if (_currentState == IsometricAnimState.Attack && _isPlayingOneShot) return;
            PlayState(IsometricAnimState.Hit, isOneShot: true, preserveNormalizedPhase: false);
        }

        public void SetDead(bool dead)
        {
            if (_isDead == dead) return;
            _isDead = dead;

            if (_isDead)
            {
                _isPlayingOneShot = false;
                _lowSpeedTimer = 0f;
                PlayState(IsometricAnimState.Death, isOneShot: false, preserveNormalizedPhase: false);
            }
            else
            {
                _isPlayingOneShot = false;
                PlayState(_locomotionState, isOneShot: false, preserveNormalizedPhase: false);
            }
        }

        private void PlayState(IsometricAnimState state, bool isOneShot, bool preserveNormalizedPhase)
        {
            float normalizedPhase = 0f;
            if (preserveNormalizedPhase && spriteSet != null)
            {
                IsometricSpriteClip oldClip = spriteSet.GetClip(_currentState);
                DirectionalSpriteFrames oldDir = oldClip != null ? oldClip.GetDirection(_currentDirIndex) : null;
                if (oldDir != null && oldDir.bodyFrames != null && oldDir.bodyFrames.Length > 0)
                {
                    normalizedPhase = (float)_frameIndex / oldDir.bodyFrames.Length;
                }
            }

            _currentState = state;
            _isPlayingOneShot = isOneShot;
            _frameTimer = 0f;

            if (preserveNormalizedPhase && spriteSet != null)
            {
                IsometricSpriteClip newClip = spriteSet.GetClip(_currentState);
                DirectionalSpriteFrames newDir = newClip != null ? newClip.GetDirection(_currentDirIndex) : null;
                if (newDir != null && newDir.bodyFrames != null && newDir.bodyFrames.Length > 0)
                {
                    _frameIndex = Mathf.Clamp(
                        Mathf.FloorToInt(normalizedPhase * newDir.bodyFrames.Length),
                        0,
                        newDir.bodyFrames.Length - 1);
                }
                else
                {
                    _frameIndex = 0;
                }
            }
            else
            {
                _frameIndex = 0;
            }

            ApplyCurrentFrame();
        }

        private void AdvanceAnimation(float deltaTime)
        {
            IsometricSpriteClip clip = spriteSet.GetClip(_currentState);
            if (clip == null) return;

            DirectionalSpriteFrames dirFrames = clip.GetDirection(_currentDirIndex);
            if (dirFrames == null || dirFrames.bodyFrames == null || dirFrames.bodyFrames.Length == 0)
            {
                return;
            }

            int frameCount = dirFrames.bodyFrames.Length;
            float fps = Mathf.Max(1f, clip.framesPerSecond);
            float frameDuration = 1f / fps;

            _frameTimer += deltaTime;
            while (_frameTimer >= frameDuration)
            {
                _frameTimer -= frameDuration;
                _frameIndex++;

                if (_frameIndex >= frameCount)
                {
                    if (_isPlayingOneShot)
                    {
                        _isPlayingOneShot = false;
                        _currentState = _locomotionState;
                        _frameIndex = 0;
                        _frameTimer = 0f;
                        break;
                    }
                    else if (clip.loop && !_isDead)
                    {
                        _frameIndex = 0;
                    }
                    else
                    {
                        _frameIndex = frameCount - 1;
                        _frameTimer = 0f;
                        break;
                    }
                }
            }
        }

        private void UpdateDirectionIndex()
        {
            if (_mainCamera == null)
            {
                _mainCamera = Camera.main;
            }

            Vector3 facing = transform.forward;
            facing.y = 0f;
            if (facing.sqrMagnitude < 0.0001f) return;
            facing.Normalize();

            Vector3 camForward;
            Vector3 camRight;
            if (_mainCamera != null)
            {
                camForward = _mainCamera.transform.forward;
                camForward.y = 0f;
                if (camForward.sqrMagnitude < 0.0001f) camForward = new Vector3(1f, 0f, 1f);
                camForward.Normalize();

                camRight = _mainCamera.transform.right;
                camRight.y = 0f;
                if (camRight.sqrMagnitude < 0.0001f) camRight = new Vector3(1f, 0f, -1f);
                camRight.Normalize();
            }
            else
            {
                camForward = new Vector3(1f, 0f, 1f).normalized;
                camRight = new Vector3(1f, 0f, -1f).normalized;
            }

            // Sprite convention verified from assets:
            // 000 = facing screen UP (away from camera)
            // 090 = facing screen RIGHT
            // 180 = facing screen DOWN (toward camera)
            // 270 = facing screen LEFT
            float screenX = Vector3.Dot(facing, camRight);
            float screenY = Vector3.Dot(facing, camForward);
            float angleDeg = Mathf.Atan2(screenX, screenY) * Mathf.Rad2Deg;
            if (angleDeg < 0f) angleDeg += 360f;

            if (!_hasInitializedDirection)
            {
                _currentDirIndex = Mathf.RoundToInt(angleDeg / 22.5f) % 16;
                _hasInitializedDirection = true;
                return;
            }

            float currentCenterAngle = _currentDirIndex * 22.5f;
            float angleDelta = Mathf.Abs(Mathf.DeltaAngle(currentCenterAngle, angleDeg));
            if (angleDelta > 11.25f + directionHysteresisDegrees)
            {
                _currentDirIndex = Mathf.RoundToInt(angleDeg / 22.5f) % 16;
            }
        }

        private void ApplyCurrentFrame()
        {
            if (spriteSet == null || bodyRenderer == null) return;

            IsometricSpriteClip clip = spriteSet.GetClip(_currentState);
            if (clip == null) return;

            DirectionalSpriteFrames dirFrames = clip.GetDirection(_currentDirIndex);
            if (dirFrames == null || dirFrames.bodyFrames == null || dirFrames.bodyFrames.Length == 0)
            {
                return;
            }

            int clampedIdx = Mathf.Clamp(_frameIndex, 0, dirFrames.bodyFrames.Length - 1);
            bodyRenderer.sprite = dirFrames.bodyFrames[clampedIdx];

            if (shadowRenderer != null)
            {
                if (dirFrames.shadowFrames != null && dirFrames.shadowFrames.Length > 0)
                {
                    int shadowIdx = Mathf.Clamp(_frameIndex, 0, dirFrames.shadowFrames.Length - 1);
                    shadowRenderer.sprite = dirFrames.shadowFrames[shadowIdx];
                    shadowRenderer.enabled = shadowRenderer.sprite != null;
                }
                else
                {
                    shadowRenderer.sprite = null;
                    shadowRenderer.enabled = false;
                }
            }
        }

        private void EnsureVisualHierarchy()
        {
            if (visualRoot == null)
            {
                Transform existing = transform.Find("SpriteVisual");
                if (existing != null)
                {
                    visualRoot = existing;
                }
                else
                {
                    GameObject rootObj = new GameObject("SpriteVisual");
                    rootObj.transform.SetParent(transform, false);
                    visualRoot = rootObj.transform;
                }
            }

            if (bodyRenderer == null)
            {
                Transform bodyTf = visualRoot.Find("Body");
                if (bodyTf != null)
                {
                    bodyRenderer = bodyTf.GetComponent<SpriteRenderer>();
                }

                if (bodyRenderer == null)
                {
                    GameObject bodyObj = new GameObject("Body");
                    bodyObj.transform.SetParent(visualRoot, false);
                    bodyRenderer = bodyObj.AddComponent<SpriteRenderer>();
                }
            }

            if (shadowRenderer == null)
            {
                Transform shadowTf = visualRoot.Find("Shadow");
                if (shadowTf != null)
                {
                    shadowRenderer = shadowTf.GetComponent<SpriteRenderer>();
                }

                if (shadowRenderer == null)
                {
                    GameObject shadowObj = new GameObject("Shadow");
                    shadowObj.transform.SetParent(visualRoot, false);
                    shadowRenderer = shadowObj.AddComponent<SpriteRenderer>();
                }
            }
        }

        private void ApplyVisualTransformSettings()
        {
            if (visualRoot != null)
            {
                visualRoot.localScale = Vector3.one * visualScale;

                Camera cam = _mainCamera != null ? _mainCamera : Camera.main;
                if (cam != null)
                {
                    visualRoot.position = transform.position + visualLocalOffset - cam.transform.forward * _currentCameraPull;
                    visualRoot.rotation = cam.transform.rotation;
                }
                else
                {
                    visualRoot.localPosition = visualLocalOffset;
                }
            }

            if (bodyRenderer != null)
            {
                bodyRenderer.transform.localPosition = Vector3.zero;
                bodyRenderer.sortingOrder = bodySortingOrder;
            }

            if (shadowRenderer != null)
            {
                shadowRenderer.transform.localPosition = new Vector3(0f, 0f, shadowDepthOffset);
                shadowRenderer.sortingOrder = shadowSortingOrder;
            }
        }
    }
}
