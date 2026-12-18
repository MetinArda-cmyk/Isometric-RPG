using UnityEngine;
using UnityEngine.Rendering;

namespace IsometricRPG.AI
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class EnemyVisionConeMesh : MonoBehaviour
    {
        [Header("Cone Geometry")]
        [SerializeField, Range(10f, 180f)] private float viewAngle = 75f;
        [SerializeField] private float viewDistance = 10f;
        [SerializeField, Range(12, 90)] private int rayCount = 48;
        [SerializeField] private float raycastHeightOffset = 0.60f;
        [SerializeField] private LayerMask obstacleMask = ~((1 << 2) | (1 << 8) | (1 << 10));

        [Header("Colors")]
        [SerializeField] private Color greenColor = new Color(0.15f, 0.92f, 0.28f, 0.34f);
        [SerializeField] private Color yellowColor = new Color(1.0f, 0.82f, 0.10f, 0.42f);
        [SerializeField] private Color redColor = new Color(0.95f, 0.14f, 0.14f, 0.50f);
        [SerializeField] private float colorTransitionSpeed = 10f;

        private Mesh _mesh;
        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;
        private Material _coneMaterial;
        private Color _targetColor;
        private Color _currentColor;

        private Vector3[] _vertices;
        private int[] _triangles;
        private readonly RaycastHit[] _rayHitBuffer = new RaycastHit[16];

        public float ViewAngle => viewAngle;
        public float ViewDistance => viewDistance;

        private void Awake()
        {
            _meshFilter = GetComponent<MeshFilter>();
            _meshRenderer = GetComponent<MeshRenderer>();

            _mesh = new Mesh { name = "VisionConeMesh" };
            _mesh.MarkDynamic();
            _meshFilter.sharedMesh = _mesh;

            _meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _meshRenderer.receiveShadows = false;
            _meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            _meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

            _targetColor = greenColor;
            _currentColor = greenColor;
            SetupMaterial();
            AllocateMeshBuffers();
        }

        public void Configure(float angle, float distance, LayerMask mask)
        {
            viewAngle = angle;
            viewDistance = distance;
            obstacleMask = mask;
        }

        public void SetVisible(bool visible)
        {
            if (_meshRenderer != null)
            {
                _meshRenderer.enabled = visible;
            }
        }

        public void SetAlertLevelColor(AlertConeLevel level, float suspiciousProgress = 0f)
        {
            switch (level)
            {
                case AlertConeLevel.Green:
                    _targetColor = Color.Lerp(greenColor, yellowColor, Mathf.Clamp01(suspiciousProgress) * 0.45f);
                    break;
                case AlertConeLevel.Yellow:
                    _targetColor = yellowColor;
                    break;
                case AlertConeLevel.Red:
                    _targetColor = redColor;
                    break;
            }
        }

        public bool CanSeeTarget(Transform target, out float distance)
        {
            distance = float.MaxValue;
            if (target == null) return false;
            return CanSeePoint(target.position, out distance);
        }

        public bool CanSeePoint(Vector3 worldPoint, out float distance)
        {
            distance = float.MaxValue;

            Transform originTransform = transform.parent != null ? transform.parent : transform;
            Vector3 originWorld = originTransform.position;
            originWorld.y = transform.position.y + raycastHeightOffset;

            Vector3 targetPos = worldPoint;
            targetPos.y = originWorld.y;

            Vector3 toTarget = targetPos - originWorld;
            distance = toTarget.magnitude;

            if (distance > viewDistance || distance <= 0.001f)
            {
                return false;
            }

            Vector3 forward = originTransform.forward;
            forward.y = 0f;
            forward.Normalize();

            Vector3 dirFlat = toTarget.normalized;
            float angleToTarget = Vector3.Angle(forward, dirFlat);
            if (angleToTarget > viewAngle * 0.5f)
            {
                return false;
            }

            int hitCount = Physics.RaycastNonAlloc(originWorld, dirFlat, _rayHitBuffer, distance, obstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                if (AStarGrid.IsObstacleCollider(_rayHitBuffer[i].collider))
                {
                    return false;
                }
            }

            return true;
        }

        private void LateUpdate()
        {
            if (_meshRenderer == null || !_meshRenderer.enabled) return;

            UpdateConeMesh();
            UpdateMaterialColor();
        }

        private void AllocateMeshBuffers()
        {
            int vertexCount = rayCount + 2;
            _vertices = new Vector3[vertexCount];
            _triangles = new int[rayCount * 3];

            for (int i = 0; i < rayCount; i++)
            {
                _triangles[i * 3] = 0;
                _triangles[i * 3 + 1] = i + 1;
                _triangles[i * 3 + 2] = i + 2;
            }
        }

        private void UpdateConeMesh()
        {
            if (_vertices == null || _vertices.Length != rayCount + 2)
            {
                AllocateMeshBuffers();
            }

            _vertices[0] = Vector3.zero;

            float halfAngle = viewAngle * 0.5f;
            float angleStep = viewAngle / rayCount;
            Vector3 rayOriginWorld = transform.position + Vector3.up * raycastHeightOffset;

            for (int i = 0; i <= rayCount; i++)
            {
                float currentLocalAngle = -halfAngle + angleStep * i;
                Vector3 localDir = Quaternion.Euler(0f, currentLocalAngle, 0f) * Vector3.forward;
                Vector3 worldDir = transform.TransformDirection(localDir);
                worldDir.y = 0f;
                worldDir.Normalize();

                float hitDistance = viewDistance;
                int hitCount = Physics.RaycastNonAlloc(rayOriginWorld, worldDir, _rayHitBuffer, viewDistance, obstacleMask, QueryTriggerInteraction.Ignore);
                for (int h = 0; h < hitCount; h++)
                {
                    if (AStarGrid.IsObstacleCollider(_rayHitBuffer[h].collider) && _rayHitBuffer[h].distance < hitDistance)
                    {
                        hitDistance = _rayHitBuffer[h].distance;
                    }
                }

                _vertices[i + 1] = localDir * hitDistance;
            }

            _mesh.Clear();
            _mesh.vertices = _vertices;
            _mesh.triangles = _triangles;
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
        }

        private void UpdateMaterialColor()
        {
            if (_coneMaterial == null) return;

            _currentColor = Color.Lerp(_currentColor, _targetColor, colorTransitionSpeed * Time.deltaTime);
            ApplyColorToMaterial(_coneMaterial, _currentColor);
        }

        private void SetupMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }

            _coneMaterial = new Material(shader) { name = "RuntimeVisionConeMat" };

            if (shader != null && shader.name.Contains("Universal Render Pipeline"))
            {
                _coneMaterial.SetFloat("_Surface", 1f);
                _coneMaterial.SetFloat("_Blend", 0f);
                _coneMaterial.SetFloat("_Cull", 0f);
                _coneMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                _coneMaterial.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                _coneMaterial.SetInt("_ZWrite", 0);
                _coneMaterial.DisableKeyword("_ALPHATEST_ON");
                _coneMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                _coneMaterial.renderQueue = (int)RenderQueue.Transparent;
            }

            ApplyColorToMaterial(_coneMaterial, _currentColor);
            _meshRenderer.sharedMaterial = _coneMaterial;
        }

        private static void ApplyColorToMaterial(Material mat, Color color)
        {
            if (mat.HasProperty("_BaseColor"))
            {
                mat.SetColor("_BaseColor", color);
            }
            if (mat.HasProperty("_Color"))
            {
                mat.SetColor("_Color", color);
            }
        }

        private void OnDestroy()
        {
            if (_coneMaterial != null) Destroy(_coneMaterial);
            if (_mesh != null) Destroy(_mesh);
        }

        private void OnDrawGizmos()
        {
            if (Application.isPlaying) return;

            Gizmos.color = new Color(0.2f, 0.95f, 0.35f, 0.85f);
            float halfAngle = viewAngle * 0.5f;
            int previewSteps = 16;
            Vector3 prevPoint = transform.position;

            for (int i = 0; i <= previewSteps; i++)
            {
                float angle = -halfAngle + (viewAngle / previewSteps) * i;
                Vector3 dir = transform.TransformDirection(Quaternion.Euler(0f, angle, 0f) * Vector3.forward);
                Vector3 endPoint = transform.position + dir * viewDistance;
                if (i == 0 || i == previewSteps)
                {
                    Gizmos.DrawLine(transform.position, endPoint);
                }
                if (i > 0)
                {
                    Gizmos.DrawLine(prevPoint, endPoint);
                }
                prevPoint = endPoint;
            }
        }
    }

    public enum AlertConeLevel
    {
        Green,
        Yellow,
        Red
    }
}
