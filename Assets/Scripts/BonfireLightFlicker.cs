using UnityEngine;

namespace IsometricRPG
{
    /// <summary>
    /// Subtle, organic warm firelight flicker for village bonfires and braziers.
    /// </summary>
    [RequireComponent(typeof(Light))]
    public class BonfireLightFlicker : MonoBehaviour
    {
        [SerializeField] private float baseIntensity = 18f;
        [SerializeField] private float flickerAmount = 2.5f;
        [SerializeField] private float flickerSpeed = 6.5f;

        private Light _light;
        private float _seed;

        public void Configure(float intensity, float amount = 2.5f, float speed = 6.5f)
        {
            baseIntensity = intensity;
            flickerAmount = amount;
            flickerSpeed = speed;
            if (_light == null) _light = GetComponent<Light>();
            if (_light != null) _light.intensity = baseIntensity;
        }

        private void Awake()
        {
            _light = GetComponent<Light>();
            if (_light != null && baseIntensity <= 0f)
            {
                baseIntensity = _light.intensity;
            }
            _seed = Random.Range(0f, 100f);
        }

        private void Update()
        {
            if (_light == null) return;
            float noise = Mathf.PerlinNoise(_seed, Time.time * flickerSpeed);
            _light.intensity = baseIntensity + (noise - 0.5f) * 2f * flickerAmount;
        }
    }
}
