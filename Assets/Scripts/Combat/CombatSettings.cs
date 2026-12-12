using UnityEngine;

namespace Murim.Combat
{
    /// <summary>
    /// 전투 템포 조정값: 적이 몰려오는 속도, 무공을 배우는 간격, 검술 기본 수치.
    /// Play 중 Inspector나 F1 패널 '전투' 항목에서 바꾸면 바로 반영된다.
    /// </summary>
    [CreateAssetMenu(menuName = "Murim/Combat Settings", fileName = "CombatSettings")]
    public class CombatSettings : ScriptableObject
    {
        [Header("단계")]
        [Tooltip("보스가 나오기까지 버티는 시간 (초). 10분")] public float stageDuration = 600f;
        [Tooltip("보스 체력 (졸개 첫 체력 대비 배율, 단계 배율이 또 곱해짐)")] public float bossHpMultiplier = 60f;
        [Tooltip("에픽 몬스터가 나오는 시각 (초)")] public float[] epicTimes = { 90f, 270f, 450f };
        [Tooltip("보물 상자가 나타나는 시각 (초). 0이면 시작할 때")] public float[] chestTimes = { 0f, 180f, 360f };
        [Tooltip("기연 자리가 나타나는 시각 (초)")] public float[] boonTimes = { 240f };

        [Header("마교도 등장")]
        [Tooltip("시작 시 초당 등장 수")] public float spawnRateStart = 1.3f;
        [Tooltip("분마다 늘어나는 비율 (1차). 등장 수 = 시작 × (1 + 1차×분 + 2차×분²)")] public float spawnRateGrowth = 0.25f;
        [Tooltip("분마다 늘어나는 비율 (2차). 9분이면 1분보다 열 배쯤")] public float spawnRateGrowth2 = 0.09f;
        [Tooltip("한 번에 묶여 나오는 최소/최대 인원")] public int groupMin = 3;
        public int groupMax = 7;
        [Tooltip("동시에 살아 있을 수 있는 최대 수")] public int maxAlive = 220;
        [Tooltip("플레이어로부터 등장 거리 (m)")] public float spawnDistanceMin = 16f;
        public float spawnDistanceMax = 26f;

        [Header("마교도 능력치")]
        public float enemyHp = 20f;
        [Tooltip("1분마다 체력 증가 비율")] public float enemyHpGrowthPerMinute = 0.15f;
        [Tooltip("이동 속도 (m/s). 플레이어 달리기는 9")] public float enemySpeed = 4.2f;
        [Tooltip("몸에 닿았을 때 피해")] public float contactDamage = 8f;
        [Tooltip("빠른 마교도(혈귀)가 나오기 시작하는 시간 (초)")] public float fastEnemyStartTime = 60f;
        [Tooltip("빠른 마교도 비율 (0~1)")] [Range(0f, 1f)] public float fastEnemyChance = 0.25f;

        [Header("마교 장로 (정예)")]
        [Tooltip("처음 등장하는 시간 (초)")] public float eliteStartTime = 90f;
        [Tooltip("이후 등장 간격 (초)")] public float eliteInterval = 45f;
        [Tooltip("졸개 대비 체력 배율")] public float eliteHpMultiplier = 8f;
        [Tooltip("졸개 대비 속도 배율")] public float eliteSpeedMultiplier = 0.8f;
        [Tooltip("처치 시 경험치")] public int eliteXp = 6;

        [Header("공적 (스킬트리 재화)")]
        [Tooltip("졸개 한 명")] public int meritNormal = 1;
        [Tooltip("마교 장로")] public int meritElite = 8;
        [Tooltip("에픽 몬스터")] public int meritEpic = 20;
        [Tooltip("보스")] public int meritBoss = 150;

        [Header("플레이어")]
        public float playerMaxHp = 100f;
        [Tooltip("피격 후 무적 시간 (초)")] public float invulnerableTime = 0.6f;

        [Header("경험치·무공")]
        [Tooltip("첫 레벨업에 필요한 경험치")] public int xpBase = 5;
        [Tooltip("레벨마다 늘어나는 필요 경험치")] public int xpGrowth = 4;
        [Tooltip("처치당 얻는 경험치 배율")] public float xpMultiplier = 1f;
        [Tooltip("경험치 구슬을 끌어오는 반경 (m)")] public float magnetRadius = 2.5f;
        [Tooltip("레벨업 때 보여 줄 능력치 수 (넷 중에서)")] public int choicesPerLevel = 3;

        [Header("검술 (좌클릭 연환)")]
        [Tooltip("1타 기본 피해 (마교도 첫 체력 20)")] public float slashDamage = 20f;
        [Tooltip("1타를 휘두르는 시간 (초). 쾌속·쾌검이면 짧아짐")] public float swingTime = 0.5f;
        [Tooltip("사거리 (m)")] public float slashRange = 3.0f;
        [Tooltip("부채꼴 각도 (도)")] public float slashArc = 120f;
        public float slashKnockback = 3f;
        [Tooltip("한 번 휘두른 뒤 다음 타로 이어지는 여유 시간 (초). 넘으면 1타부터")] public float comboWindow = 0.45f;
        [Tooltip("다음 타 입력을 받기 시작하는 시점 (휘두르는 시간 대비)")] [Range(0.2f, 1f)] public float cancelPoint = 0.7f;
        [Tooltip("조준 보정: 카메라 정면에서 이 각도 안의 적 쪽으로 휘두름")] public float aimAssistAngle = 50f;
        [Tooltip("조준 보정 거리 (사거리 배율)")] public float aimAssistRange = 1.8f;

        [Header("검기의 길")]
        [Tooltip("검기 피해 (1타 피해 대비)")] public float qiWaveDamage = 0.7f;
        [Tooltip("검기 속도 (m/s)")] public float qiWaveSpeed = 24f;
        [Tooltip("검기가 날아가는 거리 (m)")] public float qiWaveRange = 10f;

        [Header("낙화검 (벽을 탄 뒤 착지하면 원형 검기)")]
        [Tooltip("기본 검기 대비 피해 배율. 반경은 이동 설정의 '착지 강화 검기 범위'")] public float burstDamageMultiplier = 2f;
        public float burstKnockback = 9f;
    }
}
