using UnityEngine;

namespace Murim.Movement
{
    /// <summary>기세(속도 쌓기·스타일 등급) 조정값. 게임 안 F1 패널에서도 바꿀 수 있다.</summary>
    [CreateAssetMenu(menuName = "Murim/Momentum Settings", fileName = "MomentumSettings")]
    public class MomentumSettings : ScriptableObject
    {
        [Header("등급 (기세 0~100)")]
        [Tooltip("등급이 오르는 기세 값")] public float[] rankThresholds = { 0f, 15f, 35f, 60f, 85f };
        [Tooltip("등급 이름")] public string[] rankNames = { "삼류", "이류", "일류", "절정", "화경" };

        [Header("동작별로 오르는 기세")]
        public float wallClimb = 8f;
        public float dash = 7f;
        public float mantle = 5f;
        public float vault = 10f;
        public float wallJump = 12f;
        public float enhancedLanding = 12f;
        [Tooltip("벽 → 대시 → 착지 연계")] public float combo = 20f;
        [Tooltip("착지 순간 다시 뛰기")] public float chainJump = 7f;
        public float slide = 6f;
        [Tooltip("공중·미끄러지는 중 적 처치 1명당")] public float airKill = 1.5f;
        [Tooltip("검 연환 마무리가 적을 맞혔을 때")] public float comboFinisher = 4f;

        [Header("다양성 (스타일)")]
        [Tooltip("최근 동작 몇 개까지 기억해 반복을 판정할지")] public int varietyMemory = 4;
        [Tooltip("최근에 안 한 동작일 때 배율")] public float varietyBonus = 1.2f;
        [Tooltip("최근에 같은 동작을 한 번 할 때마다 곱해지는 배율")] public float repeatPenalty = 0.6f;

        [Header("식는 속도")]
        [Tooltip("마지막 동작 후 식기 시작할 때까지 (초)")] public float decayGrace = 0.8f;
        [Tooltip("빠르게 달리는 중 초당 감소")] public float decayRunning = 4f;
        [Tooltip("느리거나 멈췄을 때 초당 감소")] public float decayIdle = 30f;
        [Tooltip("맞았을 때 잃는 비율 (0~1)")] public float hitLoss = 0.3f;

        [Header("효과 (기세 최대일 때)")]
        [Tooltip("달리기 속도 +비율")] public float speedBonus = 0.3f;
        [Tooltip("무공 위력 +비율")] public float powerBonus = 0.6f;
        [Tooltip("무공 범위 +비율")] public float areaBonus = 0.3f;
    }
}
