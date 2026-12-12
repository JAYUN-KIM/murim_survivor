using UnityEngine;

namespace Murim.Combat
{
    /// <summary>
    /// 단계마다 다른 맵 (2026-12-12): 1 산 아래 객잔 마을 → 2 출렁다리 계곡 → 3 녹림 산채 → 4 흑암 관문 → 5 쇠사슬 잔도 → 6 천마 본전.
    /// 단계가 오를수록 넓어진다. 맵마다 출발 자리, 적이 나올 수 있는 범위, 내비메시 범위, 빛·안개·하늘을 가진다.
    /// 씬 빌더(MovementTestBuilder.Stages.cs)가 만들어 둔다. 출전하면 그 단계 맵 하나만 켠다.
    /// </summary>
    public class StageMap : MonoBehaviour
    {
        public int stage;
        public Transform spawn;
        [Tooltip("적이 나올 수 있는 바닥 범위 (월드 XZ)")] public Vector2 areaMin, areaMax;
        public Bounds navBounds;
        [Tooltip("이보다 낮게 떨어지면 마지막으로 딛은 곳으로 돌아온다")] public float fallY = -30f;

        [Header("빛 · 안개 · 하늘")]
        public Vector3 sunEuler = new Vector3(42f, -35f, 0f);
        public Color sunColor = Color.white;
        public float sunIntensity = 1.1f;
        public Color ambientSky = new Color(0.62f, 0.68f, 0.80f), ambientEquator = new Color(0.55f, 0.52f, 0.48f), ambientGround = new Color(0.3f, 0.27f, 0.24f);
        public Color fogColor = new Color(0.72f, 0.74f, 0.78f);
        public float fogStart = 40f, fogEnd = 170f;
        public Material skybox;

        public static StageMap Active { get; private set; }

        public void ApplyLighting(Light sun)
        {
            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(sunEuler);
                sun.color = sunColor;
                sun.intensity = sunIntensity;
            }
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = ambientSky;
            RenderSettings.ambientEquatorColor = ambientEquator;
            RenderSettings.ambientGroundColor = ambientGround;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogStartDistance = fogStart;
            RenderSettings.fogEndDistance = fogEnd;
            if (skybox != null) RenderSettings.skybox = skybox;
            DynamicGI.UpdateEnvironment();
        }

        public static void SetActive(StageMap map) => Active = map;

        public bool Contains(Vector3 p) => p.x >= areaMin.x && p.x <= areaMax.x && p.z >= areaMin.y && p.z <= areaMax.y;
    }
}
