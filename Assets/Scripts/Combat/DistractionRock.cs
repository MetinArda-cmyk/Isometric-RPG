using IsometricRPG.AI;
using UnityEngine;

namespace IsometricRPG.Combat
{
    public class DistractionRock : MonoBehaviour
    {
        private Vector3 _startPos;
        private Vector3 _targetPos;
        private float _flightDuration;
        private float _arcHeight;
        private float _noiseRadius;
        private float _elapsed;
        private bool _landed;

        public static void SpawnAndThrow(Vector3 startPos, Vector3 targetPos, float noiseRadius, float flightDuration = 0.45f, float arcHeight = 2.2f)
        {
            GameObject rockObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            rockObj.name = "DistractionRock";
            rockObj.transform.position = startPos;
            rockObj.transform.localScale = Vector3.one * 0.25f;

            Collider col = rockObj.GetComponent<Collider>();
            if (col != null) Destroy(col);

            Renderer rend = rockObj.GetComponent<Renderer>();
            if (rend != null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                Material mat = new Material(shader);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.75f, 0.72f, 0.65f, 1f));
                else mat.color = new Color(0.75f, 0.72f, 0.65f, 1f);
                rend.sharedMaterial = mat;
            }

            DistractionRock rock = rockObj.AddComponent<DistractionRock>();
            rock.Initialize(startPos, targetPos, noiseRadius, flightDuration, arcHeight);
        }

        private void Initialize(Vector3 startPos, Vector3 targetPos, float noiseRadius, float flightDuration, float arcHeight)
        {
            _startPos = startPos;
            _targetPos = new Vector3(targetPos.x, 0.12f, targetPos.z);
            _noiseRadius = noiseRadius;
            _flightDuration = Mathf.Max(0.15f, flightDuration);
            _arcHeight = arcHeight;
        }

        private void Update()
        {
            if (_landed) return;

            _elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_elapsed / _flightDuration);

            Vector3 pos = Vector3.Lerp(_startPos, _targetPos, t);
            pos.y += Mathf.Sin(t * Mathf.PI) * _arcHeight;
            transform.position = pos;

            if (t >= 1f)
            {
                OnLand();
            }
        }

        private void OnLand()
        {
            _landed = true;
            EmitNoise(_targetPos, _noiseRadius);
            NoiseRingVisual.Spawn(_targetPos, _noiseRadius, 0.85f, new Color(1f, 0.85f, 0.25f, 0.9f));
            Destroy(gameObject, 2.5f);
        }

        private static void EmitNoise(Vector3 origin, float radius)
        {
            int alertedCount = 0;
            for (int i = 0; i < EnemyStealthAI.All.Count; i++)
            {
                EnemyStealthAI enemy = EnemyStealthAI.All[i];
                if (enemy == null || !enemy.IsAlive) continue;

                float dist = Vector3.Distance(
                    new Vector3(origin.x, 0f, origin.z),
                    new Vector3(enemy.transform.position.x, 0f, enemy.transform.position.z));

                if (dist <= radius)
                {
                    enemy.OnHearNoise(origin);
                    alertedCount++;
                }
            }

            Debug.Log($"[Noise] Rock landed at {origin} (radius: {radius}m). Guards alerted: {alertedCount}");
        }
    }
}
