using System.IO;
using Murim.CameraRig;
using Murim.Combat;
using Murim.Movement;
using UnityEngine;

namespace Murim.DebugTools
{
    /// <summary>
    /// 플레이 검수용 화면: 상태 표시, 조작 안내, F1 조정 패널.
    /// 조정 패널 값은 MovementSettings 에셋에 바로 쓰인다.
    /// 빌드(exe)에서는 [저장]을 누르면 다음 실행 때도 그 값으로 시작한다.
    /// </summary>
    public class MovementHud : MonoBehaviour
    {
        public PlayerMotor motor;
        public MovementSettings settings;
        public ThirdPersonCamera cameraRig;
        public CombatSettings combat;
        public MomentumSettings momentum;

        bool panelOpen, helpOpen = true;
        string defaultsJson, combatDefaultsJson, bannerText, toastText;
        float bannerTimer, toastTimer;
        Vector2 scroll;
        Font font;
        GUIStyle label, small, header, banner, panelBox;

        static string SavePath => Path.Combine(Application.persistentDataPath, "movement_settings.json");
        static string CombatSavePath => Path.Combine(Application.persistentDataPath, "combat_settings.json");

        void Start()
        {
            defaultsJson = JsonUtility.ToJson(settings);
            if (combat != null) combatDefaultsJson = JsonUtility.ToJson(combat);
#if !UNITY_EDITOR
            if (File.Exists(SavePath)) JsonUtility.FromJsonOverwrite(File.ReadAllText(SavePath), settings);
            if (combat != null && File.Exists(CombatSavePath)) JsonUtility.FromJsonOverwrite(File.ReadAllText(CombatSavePath), combat);
#endif
            font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Segoe UI", "Arial" }, 16);
            motor.Landed += OnLanded;
        }

        void OnDestroy()
        {
            if (motor != null) motor.Landed -= OnLanded;
        }

        void OnLanded(PlayerMotor.LandingInfo info)
        {
            if (!info.enhanced) return;
            bannerText = info.dashedSinceWall ? "연계 성공!  벽 → 대시 → 착지" : "착지 강화!";
            bannerTimer = 1.2f;
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.F1) && !GameUi.Modal)
            {
                panelOpen = !panelOpen;
                Time.timeScale = panelOpen ? 0f : 1f; // 설정을 만지는 동안 일시정지
                GameUi.PanelOpen = panelOpen;
                if (!panelOpen) ThirdPersonCamera.SetCursorLocked(true);
            }
            if (Input.GetKeyDown(KeyCode.H)) helpOpen = !helpOpen;
            if (Input.GetKeyDown(KeyCode.F2)) motor.ResetCounters();
            if (cameraRig != null && !AutoTestBlocks) cameraRig.InputBlocked = panelOpen || GameUi.Modal;
            bannerTimer -= Time.unscaledDeltaTime;
            toastTimer -= Time.unscaledDeltaTime;
        }

        public bool AutoTestBlocks { get; set; }

        void BuildStyles()
        {
            if (label != null) return;
            label = new GUIStyle(GUI.skin.label) { font = font, fontSize = 17, richText = true };
            label.normal.textColor = Color.white;
            small = new GUIStyle(label) { fontSize = 15 };
            header = new GUIStyle(label) { fontSize = 19, fontStyle = FontStyle.Bold };
            banner = new GUIStyle(label) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            banner.normal.textColor = new Color(1f, 0.82f, 0.35f);
            panelBox = new GUIStyle(GUI.skin.box);
            var bg = new Texture2D(1, 1);
            bg.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.62f));
            bg.Apply();
            panelBox.normal.background = bg;
        }

        void OnGUI()
        {
            BuildStyles();
            GUI.skin.font = font;
            if (!GameUi.Modal)
            {
                DrawStatus();
                if (helpOpen) DrawHelp();
            }
            if (panelOpen) DrawPanel();
            if (bannerTimer > 0f && !GameUi.Modal)
            {
                var c = banner.normal.textColor;
                banner.normal.textColor = new Color(c.r, c.g, c.b, Mathf.Clamp01(bannerTimer / 0.4f));
                GUI.Label(new Rect(0, Screen.height * 0.22f, Screen.width, 50), bannerText, banner);
                banner.normal.textColor = c;
            }
            if (toastTimer > 0f) GUI.Label(new Rect(Screen.width - 520, Screen.height - 40, 500, 30), toastText, small);
        }

        static string StateName(PlayerMotor m)
        {
            switch (m.State)
            {
                case PlayerMotor.MoveState.Grounded: return m.IsSliding ? "미끄러지기" : "지상";
                case PlayerMotor.MoveState.Airborne: return m.IsVaulting ? "담 넘기" : "공중";
                case PlayerMotor.MoveState.Dash: return "공중 대시";
                case PlayerMotor.MoveState.WallClimb: return m.IsWallSliding ? "벽 미끄럼" : "벽타기";
                case PlayerMotor.MoveState.Mantle: return "턱 오르기";
            }
            return m.State.ToString();
        }

        void DrawStatus()
        {
            GUILayout.BeginArea(new Rect(12, 12, 330, 250), panelBox);
            GUILayout.Label($"<b>상태</b>  {StateName(motor)}", header);
            GUILayout.Label($"수평 속도  {motor.HorizontalSpeed:0.0} m/s    높이  {motor.transform.position.y:0.0} m", small);
            GUILayout.Label($"공중 대시  {motor.AirDashesLeft}/{settings.airDashCount}    벽 오르기  {Mathf.RoundToInt(motor.ClimbBudget01 * 100)}%", small);
            GUILayout.Space(4);
            GUILayout.Label($"벽타기 {motor.WallClimbCount}   대시 {motor.DashCount}   연속 도약 {motor.ChainJumpCount}   미끄러지기 {motor.SlideCount}", small);
            GUILayout.Label($"착지 강화 {motor.EnhancedLandingCount}   <color=#ffb347>연계 성공 {motor.ComboCount}</color>", small);
            var l = motor.LastLanding;
            if (l.airTime > 0f)
                GUILayout.Label($"마지막 착지  낙하 {l.fallHeight:0.0}m · 체공 {l.airTime:0.00}s{(l.enhanced ? " · <color=#ffd34d>강화</color>" : "")}", small);
            GUILayout.EndArea();
        }

        void DrawHelp()
        {
            const float w = 330, h = 330;
            GUILayout.BeginArea(new Rect(12, Screen.height - h - 12, w, h), panelBox);
            GUILayout.Label("<b>조작</b>", header);
            GUILayout.Label("WASD  이동 (카메라 기준)\n마우스  시점 · 휠  거리\nSpace  점프 / 벽에서 뛰어내리기\nShift  공중 대시\nCtrl · C  미끄러지기 (누른 채 착지하면 가속)\n착지 순간 Space  연속 도약 (속도 유지)\n벽 쪽으로 달리기  벽타기 → 담 넘기\n벽에서 반대 방향  손 놓기\n좌클릭  검 연환 (누르고 있으면 계속)\n1/2/3  무공 선택 (제목 화면에선 문파)\nR  처음 위치 · F2  횟수 초기화\nF1  설정 · H  안내 숨기기 · Esc  일시정지", small);
            GUILayout.EndArea();
        }

        float S(string name, float v, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(name, small, GUILayout.Width(190));
            v = GUILayout.HorizontalSlider(v, min, max, GUILayout.Width(180));
            GUILayout.Label(v.ToString("0.00"), small, GUILayout.Width(56));
            GUILayout.EndHorizontal();
            return v;
        }

        bool T(string name, bool v) => GUILayout.Toggle(v, " " + name, small);

        void DrawPanel()
        {
            float w = 480, h = Mathf.Min(Screen.height - 24, 760);
            GUILayout.BeginArea(new Rect(Screen.width - w - 12, 12, w, h), panelBox);
            GUILayout.Label("<b>설정</b>  (일시정지 중 · F1 닫기 · 값은 바로 적용)", header);
            scroll = GUILayout.BeginScrollView(scroll);
            var s = settings;
            GUILayout.Label("<b>달리기·점프</b>", label);
            s.runSpeed = S("달리기 속도", s.runSpeed, 3f, 20f);
            s.jumpHeight = S("점프 높이", s.jumpHeight, 0.5f, 4f);
            s.gravity = S("중력", s.gravity, 10f, 60f);
            s.fallGravityMultiplier = S("낙하 중력 배율", s.fallGravityMultiplier, 1f, 3f);
            s.airAcceleration = S("공중 방향 전환", s.airAcceleration, 0f, 60f);
            GUILayout.Label("<b>공중 대시</b>", label);
            s.dashSpeed = S("대시 속도", s.dashSpeed, 8f, 40f);
            s.dashDuration = S("대시 시간", s.dashDuration, 0.05f, 0.5f);
            s.dashExitSpeed = S("대시 후 남는 속도", s.dashExitSpeed, 0f, 25f);
            s.dashUpward = S("대시 상승", s.dashUpward, -2f, 6f);
            s.airDashCount = Mathf.RoundToInt(S("공중 대시 횟수", s.airDashCount, 0f, 3f));
            s.refreshDashOnWall = T("벽에 닿으면 대시 회복", s.refreshDashOnWall);
            s.allowGroundDash = T("지상 대시 허용", s.allowGroundDash);
            GUILayout.Label("<b>벽타기</b>", label);
            s.autoClimbFromGround = T("벽으로 달리면 자동으로 타기", s.autoClimbFromGround);
            s.groundClimbDelay = S("벽 닿고 타기까지 시간", s.groundClimbDelay, 0f, 0.4f);
            s.wallCheckDistance = S("벽 감지 거리", s.wallCheckDistance, 0.1f, 1.2f);
            s.climbEnterDot = S("벽 정면 판정 (0~1)", s.climbEnterDot, 0f, 1f);
            s.climbSpeed = S("오르는 속도", s.climbSpeed, 2f, 15f);
            s.climbMaxTime = S("오를 수 있는 시간", s.climbMaxTime, 0.2f, 2f);
            s.wallSlideSpeed = S("벽 미끄럼 속도", s.wallSlideSpeed, 0f, 8f);
            GUILayout.Label("<b>턱 오르기·담 넘기</b>", label);
            s.ledgeReachHeight = S("손 닿는 높이", s.ledgeReachHeight, 1.2f, 4f);
            s.mantleDuration = S("턱 오르는 시간", s.mantleDuration, 0.05f, 0.6f);
            s.vaultEnabled = T("얇은 담은 넘어가기", s.vaultEnabled);
            s.vaultForwardSpeed = S("담 넘기 앞 속도", s.vaultForwardSpeed, 2f, 18f);
            s.vaultUpSpeed = S("담 넘기 위 속도", s.vaultUpSpeed, 0f, 12f);
            GUILayout.Label("<b>벽 점프</b>", label);
            s.wallJumpUpSpeed = S("위 속도", s.wallJumpUpSpeed, 2f, 16f);
            s.wallJumpAwaySpeed = S("바깥 속도", s.wallJumpAwaySpeed, 0f, 16f);
            GUILayout.Label("<b>속도 쌓기</b>", label);
            s.maxSpeedMultiplier = S("최고 속도 한계 (달리기 배율)", s.maxSpeedMultiplier, 1f, 3f);
            s.overspeedDecay = S("과속이 줄어드는 속도", s.overspeedDecay, 0f, 40f);
            s.chainJumpBoost = S("연속 도약 가속 배율", s.chainJumpBoost, 1f, 1.4f);
            s.slideBoost = S("미끄러지기 시작 가속", s.slideBoost, 0f, 8f);
            s.slideFriction = S("미끄러지기 마찰", s.slideFriction, 0f, 20f);
            if (momentum != null)
            {
                var m = momentum;
                GUILayout.Label("<b>기세</b>", label);
                m.speedBonus = S("기세 최대 속도 +", m.speedBonus, 0f, 1f);
                m.powerBonus = S("기세 최대 위력 +", m.powerBonus, 0f, 2f);
                m.areaBonus = S("기세 최대 범위 +", m.areaBonus, 0f, 1f);
                m.decayRunning = S("달리는 중 식는 속도", m.decayRunning, 0f, 30f);
                m.decayIdle = S("멈췄을 때 식는 속도", m.decayIdle, 0f, 80f);
                m.repeatPenalty = S("같은 동작 반복 배율", m.repeatPenalty, 0f, 1f);
            }
            GUILayout.Label("<b>착지 강화</b>", label);
            s.landingComboWindow = S("벽 이후 인정 시간", s.landingComboWindow, 0.5f, 6f);
            s.landingBurstRadius = S("검기 범위 미리보기", s.landingBurstRadius, 1f, 10f);
            GUILayout.Label("<b>카메라</b>", label);
            s.mouseSensitivity = S("마우스 감도", s.mouseSensitivity, 0.3f, 6f);
            s.cameraDistance = S("거리", s.cameraDistance, 2f, 12f);
            s.pivotHeight = S("바라보는 높이", s.pivotHeight, 0.8f, 2.6f);
            s.shoulderOffset = S("어깨 오프셋", s.shoulderOffset, -1f, 1f);
            s.verticalFollowSmoothing = S("높이 따라가기 부드러움", s.verticalFollowSmoothing, 0f, 0.4f);
            s.cameraWallLiftMax = S("막히면 들어 올리기 (도)", s.cameraWallLiftMax, 0f, 60f);
            s.baseFov = S("기본 시야각", s.baseFov, 45f, 90f);
            s.dashFov = S("대시 시야각", s.dashFov, 45f, 100f);
            s.invertY = T("상하 반전", s.invertY);
            if (combat != null)
            {
                var c = combat;
                GUILayout.Label("<b>전투 템포</b>", label);
                c.spawnRateStart = S("시작 등장 수 (초당)", c.spawnRateStart, 0f, 4f);
                c.spawnRateGrowth = S("등장 수 증가 (초마다)", c.spawnRateGrowth, 0f, 0.05f);
                c.maxAlive = Mathf.RoundToInt(S("동시 최대 수", c.maxAlive, 10f, 250f));
                c.enemySpeed = S("마교도 속도", c.enemySpeed, 1f, 9f);
                c.enemyHp = S("마교도 체력", c.enemyHp, 5f, 80f);
                c.contactDamage = S("닿았을 때 피해", c.contactDamage, 0f, 30f);
                c.xpBase = Mathf.RoundToInt(S("첫 레벨업 경험치", c.xpBase, 1f, 20f));
                c.xpGrowth = Mathf.RoundToInt(S("레벨마다 증가", c.xpGrowth, 0f, 15f));
                c.magnetRadius = S("구슬 끌어오기 반경", c.magnetRadius, 0.5f, 8f);
                c.slashDamage = S("검 피해", c.slashDamage, 1f, 40f);
                c.swingTime = S("휘두르는 시간 (초)", c.swingTime, 0.12f, 0.8f);
                c.slashRange = S("검 사거리", c.slashRange, 1f, 8f);
                c.comboWindow = S("연환 이어지는 여유 (초)", c.comboWindow, 0.1f, 1.2f);
                c.burstDamageMultiplier = S("낙화검 피해 배율", c.burstDamageMultiplier, 1f, 5f);
            }
            GUILayout.EndScrollView();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("시작 값으로"))
            {
                JsonUtility.FromJsonOverwrite(defaultsJson, settings);
                if (combat != null) JsonUtility.FromJsonOverwrite(combatDefaultsJson, combat);
                Toast("시작할 때 값으로 되돌렸습니다");
            }
            if (GUILayout.Button("값 복사")) { GUIUtility.systemCopyBuffer = "movement:\n" + JsonUtility.ToJson(settings, true) + (combat != null ? "\ncombat:\n" + JsonUtility.ToJson(combat, true) : ""); Toast("설정값을 클립보드에 복사했습니다"); }
            if (GUILayout.Button("저장")) { File.WriteAllText(SavePath, JsonUtility.ToJson(settings, true)); if (combat != null) File.WriteAllText(CombatSavePath, JsonUtility.ToJson(combat, true)); Toast("저장: " + SavePath); }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        void Toast(string t)
        {
            toastText = t;
            toastTimer = 3f;
        }
    }
}
