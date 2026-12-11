using UnityEngine;

namespace Murim.Movement
{
    /// <summary>
    /// 이동·카메라 조정값. Play 중 Inspector나 게임 안 F1 패널에서 바꾸면 바로 반영된다.
    /// 에디터에서 바꾼 값은 에셋에 그대로 남는다(Play를 꺼도 유지).
    /// </summary>
    [CreateAssetMenu(menuName = "Murim/Movement Settings", fileName = "MovementSettings")]
    public class MovementSettings : ScriptableObject
    {
        [Header("걷기·전력질주")]
        [Tooltip("방향키만 누르고 걷는 속도 (m/s). Blender로 만든 걷기 동작(Sword_Walk_Loop)의 발 속도와 같게")] public float walkSpeed = 1.6f;
        [Tooltip("Shift를 누른 전력질주 최고 속도 (m/s)")] public float runSpeed = 10.5f;
        [Tooltip("입력이 있을 때 가속 (m/s²)")] public float groundAcceleration = 40f;
        [Tooltip("입력이 없을 때 감속 (m/s²)")] public float groundDeceleration = 60f;
        [Tooltip("몸 돌리는 속도 (도/초)")] public float turnSpeed = 900f;

        [Header("점프·중력")]
        [Tooltip("스페이스 점프 최고 높이 (m). 앞뒤로 밀지 않고 위로만 (달리던 속도는 그대로)")] public float jumpHeight = 1.6f;
        [Tooltip("공중에서 한 번 더 뛰는 높이 (m). 앞으로 한 바퀴 덤블링하며 위로만 오른다")] public float doubleJumpHeight = 2.0f;
        [Tooltip("착지 전까지 더블 점프 횟수")] public int doubleJumpCount = 1;
        [Tooltip("Ctrl+스페이스 경공 도약의 준비 동작 시간 (초)")] public float jumpSquatTime = 0.07f;
        [Tooltip("Ctrl+스페이스 경공 도약 최고 높이 (m). 주인공 키(1.8m)의 7배쯤")] public float qinggongJumpHeight = 13f;
        [Tooltip("경공 도약 꼭대기 근처(수직 속도가 ±qinggongApexSpeed 안)의 중력 배율. 작을수록 잠깐 떠 머문다")] public float qinggongApexGravity = 0.45f;
        [Tooltip("경공 도약에서 꼭대기로 보는 수직 속도 폭 (m/s)")] public float qinggongApexSpeed = 2f;
        [Tooltip("내려오기 시작할 때 발밑 땅이 이 높이(m) 이상이면 천천히 내려온다 (주인공 키의 4배). 더 낮으면 그냥 떨어진다")] public float glideMinHeight = 7.2f;
        [Tooltip("천천히 내려올 때 중력 배율")] public float glideGravity = 0.4f;
        [Tooltip("천천히 내려올 때 최대 낙하 속도 (m/s)")] public float glideMaxFallSpeed = 9f;
        [Tooltip("기본 중력 (m/s²)")] public float gravity = 30f;
        [Tooltip("떨어질 때 중력 배율. 높을수록 착지가 빠르고 묵직하다")] public float fallGravityMultiplier = 1.6f;
        [Tooltip("점프 키를 일찍 떼면 곱해지는 중력 배율 (짧은 점프)")] public float jumpCutMultiplier = 2.5f;
        [Tooltip("최대 낙하 속도 (m/s)")] public float maxFallSpeed = 30f;
        [Tooltip("발판을 벗어난 뒤에도 점프를 받아주는 시간 (초)")] public float coyoteTime = 0.12f;
        [Tooltip("착지 직전 누른 점프를 기억하는 시간 (초)")] public float jumpBufferTime = 0.12f;
        [Tooltip("공중 방향 전환 가속 (m/s²)")] public float airAcceleration = 25f;
        [Tooltip("공중에서 입력이 없거나 과속일 때 감속 (m/s²)")] public float airDrag = 3f;

        [Header("공중 대시")]
        [Tooltip("대시 중 속도 (m/s)")] public float dashSpeed = 22f;
        [Tooltip("대시 지속 시간 (초)")] public float dashDuration = 0.18f;
        [Tooltip("대시가 끝난 뒤 남는 수평 속도 (m/s)")] public float dashExitSpeed = 12f;
        [Tooltip("대시 중 위로 뜨는 속도 (m/s)")] public float dashUpward = 1.5f;
        [Tooltip("착지 전까지 쓸 수 있는 공중 대시 횟수")] public int airDashCount = 1;
        [Tooltip("대시 재사용 대기 (초)")] public float dashCooldown = 0.1f;
        [Tooltip("벽에 붙으면 공중 대시 횟수 회복")] public bool refreshDashOnWall = true;
        [Tooltip("지상에서도 대시 허용")] public bool allowGroundDash = false;

        [Header("벽타기")]
        [Tooltip("땅에서 벽 쪽으로 전력질주하면 자동으로 타기 시작 (걸어서 닿으면 멈춘다. 점프하면 붙는다)")] public bool autoClimbFromGround = true;
        [Tooltip("땅에서 벽에 닿은 뒤 타기 시작까지 걸리는 시간 (초). 낮을수록 즉각적")] public float groundClimbDelay = 0.06f;
        [Tooltip("몸 표면에서 벽을 감지하는 거리 (m). 클수록 벽에 잘 붙는다")] public float wallCheckDistance = 0.45f;
        [Tooltip("입력이 벽을 얼마나 정면으로 향해야 붙는지 (0=옆으로 비스듬히도 OK, 1=정면만)")] [Range(0f, 1f)] public float climbEnterDot = 0.5f;
        [Tooltip("W로 벽을 오르는 속도 (m/s). 높이 제한 없음")] public float climbSpeed = 6f;
        [Tooltip("S로 벽을 내려가는 속도 (m/s)")] public float climbDownSpeed = 4f;
        [Tooltip("벽에서 오르내리는 속도가 바뀌는 빠르기 (m/s²). 낮을수록 부드럽다")] public float climbAcceleration = 22f;
        [Tooltip("벽에 붙을 때 몸을 벽 쪽으로 돌리는 속도 (도/초)")] public float climbTurnSpeed = 540f;
        [Tooltip("벽에 붙은 채 좌우 이동 속도 (m/s)")] public float climbLateralSpeed = 2.5f;
        [Tooltip("벽에서 떨어진 뒤 다시 붙을 수 있을 때까지 (초)")] public float regrabDelay = 0.25f;

        [Header("턱 넘기·담 뛰어넘기")]
        [Tooltip("발에서 손이 닿는 높이 (m). 이 높이 안에 담 윗면이 있으면 올라선다")] public float ledgeReachHeight = 2.4f;
        [Tooltip("담 윗면을 찾을 때 벽 안쪽으로 살피는 거리 (m)")] public float ledgeForwardProbe = 0.3f;
        [Tooltip("턱 위로 올라서는 시간 (초)")] public float mantleDuration = 0.22f;
        [Tooltip("얇은 담은 올라선 뒤 그대로 반대편으로 뛰어넘기")] public bool vaultEnabled = true;
        [Tooltip("이 두께 이하의 담을 '얇은 담'으로 본다 (m)")] public float vaultMaxThickness = 1.2f;
        [Tooltip("뛰어넘을 때 앞으로 나가는 속도 (m/s)")] public float vaultForwardSpeed = 9f;
        [Tooltip("뛰어넘을 때 위로 뜨는 속도 (m/s)")] public float vaultUpSpeed = 5f;
        [Tooltip("두꺼운 턱 위로 올라선 뒤 남는 앞 속도 (m/s)")] public float mantleExitSpeed = 4f;

        [Header("벽 점프 (벽에서 뛰어내리기)")]
        [Tooltip("벽 점프 위 속도 (m/s)")] public float wallJumpUpSpeed = 9f;
        [Tooltip("벽 점프 바깥쪽 속도 (m/s)")] public float wallJumpAwaySpeed = 8f;
        [Tooltip("벽 점프 때 이동 입력이 방향에 섞이는 정도 (m/s)")] public float wallJumpInputInfluence = 4f;

        [Header("속도 쌓기 (4주차)")]
        [Tooltip("최고 속도 한계 = 달리기 속도 × 이 배율")] public float maxSpeedMultiplier = 1.9f;
        [Tooltip("땅에서 과속(달리기 속도 초과)이 줄어드는 속도 (m/s²). 낮을수록 속도가 오래 유지")] public float overspeedDecay = 9f;
        [Tooltip("과속 중 방향을 꺾는 빠르기 (도/초)")] public float overspeedTurnRate = 360f;
        [Tooltip("착지 후 이 시간 안에 점프하면 '연속 도약': 속도 유지 + 가속 (초)")] public float chainJumpWindow = 0.15f;
        [Tooltip("연속 도약 때 수평 속도 배율")] public float chainJumpBoost = 1.08f;

        [Header("착지 강화 (2주차 검기 연결용)")]
        [Tooltip("벽을 탄 뒤 이 시간 안에 착지하면 '착지 강화'로 판정 (초)")] public float landingComboWindow = 2.5f;
        [Tooltip("착지 강화로 인정하는 최소 낙하 높이 (m)")] public float enhancedLandingMinFall = 1.0f;
        [Tooltip("착지 강화 검기 범위 미리보기 반경 (m)")] public float landingBurstRadius = 5f;

        [Header("카메라")]
        [Tooltip("마우스 감도")] public float mouseSensitivity = 2.2f;
        [Tooltip("상하 반전")] public bool invertY = false;
        [Tooltip("캐릭터와 카메라 거리 (m). 휠로도 조절")] public float cameraDistance = 5.5f;
        [Tooltip("카메라가 바라보는 높이 (발 기준, m)")] public float pivotHeight = 1.6f;
        [Tooltip("시점 기준점을 오른쪽으로 비키는 거리 (m)")] public float shoulderOffset = 0.35f;
        public float minPitch = -35f;
        public float maxPitch = 70f;
        [Tooltip("높이 변화를 따라가는 부드러움 (초). 착지·벽타기 때 화면 흔들림을 줄인다")] public float verticalFollowSmoothing = 0.12f;
        [Tooltip("벽에 막혀 당겨진 카메라가 원래 거리로 돌아가는 속도")] public float cameraReturnSpeed = 6f;
        [Tooltip("카메라 충돌 반경 (m)")] public float cameraCollisionRadius = 0.25f;
        [Tooltip("뒤가 벽에 막혀 카메라가 당겨질 때, 담 위로 들어 올려 거리를 확보하는 최대 각도 (도). 0이면 끔")] public float cameraWallLiftMax = 48f;
        [Tooltip("이 비율 이상 거리가 확보되면 더 들어 올리지 않는다 (0~1)")] public float cameraWallLiftGoal = 0.75f;
        [Tooltip("들어 올리는 속도 (초). 클수록 천천히")] public float cameraWallLiftSmoothing = 0.2f;
        public float baseFov = 65f;
        [Tooltip("대시 중 시야각")] public float dashFov = 80f;
        [Tooltip("시야각이 바뀌는 속도")] public float fovLerpSpeed = 8f;
    }
}
