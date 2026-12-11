using System.Collections.Generic;
using IsometricRPG.AI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace IsometricRPG
{
    public class ClickToMoveController : MonoBehaviour
    {
        [Header("Movement")]
        [SerializeField] private float moveSpeed = 6f;
        [SerializeField] private float rotationSpeed = 12f;
        [SerializeField] private float stoppingDistance = 0.12f;
        [SerializeField] private bool continuousMoveOnHold = false;

        [Header("Ground Detection")]
        [SerializeField] private LayerMask groundLayerMask = ~0;
        [SerializeField] private float maxRayDistance = 500f;
        [SerializeField] private float groundOffset = 1f;

        [Header("A* Pathfinding")]
        [SerializeField] private AStarGrid aStarGrid;
        [SerializeField] private bool showPathLine = true;
        [SerializeField] private float pathRepathIntervalOnHold = 0.12f;

        private Camera _mainCamera;
        private readonly List<Vector3> _waypoints = new List<Vector3>();
        private int _waypointIndex;
        private bool _hasTarget;
        private float _holdRepathTimer;

        private LineRenderer _pathLine;
        private Material _pathLineMaterial;

        private void Awake()
        {
            _mainCamera = Camera.main;
            SetupPathLine();
        }

        private void Start()
        {
            if (aStarGrid == null)
            {
                aStarGrid = FindAnyObjectByType<AStarGrid>();
            }
        }

        private void Update()
        {
            HandleClickInput();
            MoveAlongPath();
            UpdatePathLine();
        }

        public void MoveTo(Vector3 worldGroundPoint)
        {
            if (aStarGrid == null)
            {
                aStarGrid = FindAnyObjectByType<AStarGrid>();
            }

            _waypoints.Clear();
            if (aStarGrid != null)
            {
                List<Vector3> computed = AStarPathfinder.FindPath(aStarGrid, transform.position, worldGroundPoint, true);
                for (int i = 0; i < computed.Count; i++)
                {
                    Vector3 wp = computed[i];
                    wp.y = worldGroundPoint.y + groundOffset;
                    _waypoints.Add(wp);
                }
            }
            else
            {
                _waypoints.Add(new Vector3(worldGroundPoint.x, worldGroundPoint.y + groundOffset, worldGroundPoint.z));
            }

            _waypointIndex = 0;
            _hasTarget = _waypoints.Count > 0;
        }

        public void StopMovement()
        {
            _waypoints.Clear();
            _waypointIndex = 0;
            _hasTarget = false;
            if (_pathLine != null)
            {
                _pathLine.positionCount = 0;
            }
        }

        private void HandleClickInput()
        {
            if (Mouse.current == null)
            {
                return;
            }

            bool clickedThisFrame = Mouse.current.leftButton.wasPressedThisFrame;
            bool held = continuousMoveOnHold && Mouse.current.leftButton.isPressed;

            if (!clickedThisFrame && !held)
            {
                _holdRepathTimer = 0f;
                return;
            }

            if (!clickedThisFrame && held)
            {
                _holdRepathTimer -= Time.deltaTime;
                if (_holdRepathTimer > 0f) return;
                _holdRepathTimer = pathRepathIntervalOnHold;
            }

            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                return;
            }

            if (_mainCamera == null)
            {
                _mainCamera = Camera.main;
                if (_mainCamera == null) return;
            }

            Vector2 mousePosition = Mouse.current.position.ReadValue();
            Ray ray = _mainCamera.ScreenPointToRay(mousePosition);

            if (Physics.Raycast(ray, out RaycastHit hit, maxRayDistance, groundLayerMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.gameObject == gameObject)
                {
                    return;
                }

                MoveTo(hit.point);
            }
        }

        private void MoveAlongPath()
        {
            if (!_hasTarget || _waypointIndex >= _waypoints.Count)
            {
                _hasTarget = false;
                return;
            }

            Vector3 targetWaypoint = _waypoints[_waypointIndex];
            Vector3 toTarget = targetWaypoint - transform.position;
            Vector3 horizontalDirection = new Vector3(toTarget.x, 0f, toTarget.z);

            if (horizontalDirection.sqrMagnitude <= stoppingDistance * stoppingDistance)
            {
                transform.position = targetWaypoint;
                _waypointIndex++;

                if (_waypointIndex >= _waypoints.Count)
                {
                    _hasTarget = false;
                }
                return;
            }

            Quaternion targetRotation = Quaternion.LookRotation(horizontalDirection.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotationSpeed * Time.deltaTime);

            transform.position = Vector3.MoveTowards(transform.position, targetWaypoint, moveSpeed * Time.deltaTime);
        }

        private void SetupPathLine()
        {
            if (!showPathLine) return;

            GameObject lineObj = new GameObject("PlayerPathLine");
            _pathLine = lineObj.AddComponent<LineRenderer>();
            _pathLine.startWidth = 0.08f;
            _pathLine.endWidth = 0.08f;
            _pathLine.numCapVertices = 4;
            _pathLine.shadowCastingMode = ShadowCastingMode.Off;
            _pathLine.receiveShadows = false;
            _pathLine.useWorldSpace = true;

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            _pathLineMaterial = new Material(shader) { color = new Color(0.25f, 0.85f, 1f, 0.75f) };
            _pathLine.sharedMaterial = _pathLineMaterial;
            _pathLine.positionCount = 0;
        }

        private void UpdatePathLine()
        {
            if (_pathLine == null) return;

            if (!showPathLine || !_hasTarget || _waypointIndex >= _waypoints.Count)
            {
                _pathLine.positionCount = 0;
                return;
            }

            int remaining = _waypoints.Count - _waypointIndex;
            _pathLine.positionCount = remaining + 1;
            _pathLine.SetPosition(0, new Vector3(transform.position.x, 0.06f, transform.position.z));

            for (int i = 0; i < remaining; i++)
            {
                Vector3 wp = _waypoints[_waypointIndex + i];
                _pathLine.SetPosition(i + 1, new Vector3(wp.x, 0.06f, wp.z));
            }
        }

        private void OnDestroy()
        {
            if (_pathLine != null) Destroy(_pathLine.gameObject);
            if (_pathLineMaterial != null) Destroy(_pathLineMaterial);
        }
    }
}
