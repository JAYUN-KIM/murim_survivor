using UnityEngine;

namespace Murim.Combat
{
    /// <summary>횃불·화로 불꽃: 크기와 불빛이 일렁인다</summary>
    public class FireFlicker : MonoBehaviour
    {
        public Light lightSource;
        float baseIntensity, seed;
        Vector3 baseScale;

        void Awake()
        {
            seed = Random.value * 100f;
            baseScale = transform.localScale;
            if (lightSource != null) baseIntensity = lightSource.intensity;
        }

        void Update()
        {
            float t = Time.time * 7f + seed;
            float n = Mathf.PerlinNoise(t, seed) * 0.5f + Mathf.PerlinNoise(t * 2.3f, seed + 7f) * 0.5f;
            transform.localScale = new Vector3(baseScale.x * (0.9f + 0.2f * n), baseScale.y * (0.8f + 0.45f * n), baseScale.z * (0.9f + 0.2f * n));
            if (lightSource != null) lightSource.intensity = baseIntensity * (0.75f + 0.5f * n);
        }
    }
}
