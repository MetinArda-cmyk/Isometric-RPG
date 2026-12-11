using UnityEngine;
using UnityEngine.InputSystem;

namespace IsometricRPG
{
    public class IsometricCameraFollow : MonoBehaviour
    {
        [Header("Target")]
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 offset = new Vector3(-15f, 15f, -15f);

        [Header("Follow")]
        [SerializeField] private float smoothSpeed = 8f;

        [Header("Zoom")]
        [SerializeField] private bool allowZoom = true;
        [SerializeField] private float minOrthoSize = 4f;
        [SerializeField] private float maxOrthoSize = 15f;
        [SerializeField] private float zoomSpeed = 0.5f;

        private Camera _camera;

        private void Awake()
        {
            _camera = GetComponent<Camera>();
        }

        private void LateUpdate()
        {
            HandleZoom();

            if (target == null) return;

            Vector3 desiredPosition = target.position + offset;
            transform.position = Vector3.Lerp(transform.position, desiredPosition, smoothSpeed * Time.deltaTime);
        }

        private void HandleZoom()
        {
            if (!allowZoom || _camera == null || !_camera.orthographic || Mouse.current == null)
            {
                return;
            }

            float scrollY = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) > 0.01f)
            {
                float targetSize = _camera.orthographicSize - Mathf.Sign(scrollY) * zoomSpeed;
                _camera.orthographicSize = Mathf.Clamp(targetSize, minOrthoSize, maxOrthoSize);
            }
        }

        public void SetTarget(Transform newTarget)
        {
            target = newTarget;
        }
    }
}
