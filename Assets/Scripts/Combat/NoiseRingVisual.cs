using UnityEngine;
using UnityEngine.Rendering;

namespace IsometricRPG.Combat
{
    public class NoiseRingVisual : MonoBehaviour
    {
        private LineRenderer _line;
        private Material _material;
        private float _maxRadius;
        private float _duration;
        private float _elapsed;
        private Color _baseColor;

        private const int Segments = 48;

        public static void Spawn(Vector3 position, float maxRadius, float duration, Color color)
        {
            GameObject go = new GameObject("NoiseRingVisual");
            go.transform.position = new Vector3(position.x, 0.08f, position.z);
            NoiseRingVisual ring = go.AddComponent<NoiseRingVisual>();
            ring.Initialize(maxRadius, duration, color);
        }

        private void Initialize(float maxRadius, float duration, Color color)
        {
            _maxRadius = maxRadius;
            _duration = Mathf.Max(0.1f, duration);
            _baseColor = color;

            _line = gameObject.AddComponent<LineRenderer>();
            _line.loop = true;
            _line.useWorldSpace = false;
            _line.positionCount = Segments;
            _line.startWidth = 0.12f;
            _line.endWidth = 0.12f;
            _line.shadowCastingMode = ShadowCastingMode.Off;
            _line.receiveShadows = false;

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            _material = new Material(shader);
            _line.sharedMaterial = _material;
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_elapsed / _duration);

            float currentRadius = Mathf.Lerp(0.4f, _maxRadius, 1f - Mathf.Pow(1f - t, 2f));
            for (int i = 0; i < Segments; i++)
            {
                float angle = (i / (float)Segments) * Mathf.PI * 2f;
                _line.SetPosition(i, new Vector3(Mathf.Cos(angle) * currentRadius, 0f, Mathf.Sin(angle) * currentRadius));
            }

            if (_material != null)
            {
                Color c = _baseColor;
                c.a = _baseColor.a * (1f - t);
                _material.color = c;
            }

            if (_elapsed >= _duration)
            {
                Destroy(gameObject);
            }
        }

        private void OnDestroy()
        {
            if (_material != null) Destroy(_material);
        }
    }
}
