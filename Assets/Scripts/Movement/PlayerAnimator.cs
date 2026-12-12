using Murim.Combat;
using UnityEngine;

namespace Murim.Movement
{
    /// <summary>
    /// 이동 상태 → 애니메이터 상태. 상태 이름은 CharacterAnimationSetup이 만드는 Player.controller와 맞춘다.
    /// 0층: Locomotion(대기·걷기·조깅·질주), Takeoff(제자리 도약), Air(상승 웅크림↔하강, VertSpeed로 섞음),
    ///      Leap(경공 도약: 준비→박차 오름), Float(경공 도약 뒤 천천히 내려오기),
    ///      Flip(공중 대시·벽 점프 공중제비), Climb(벽 달려 오르기), Mantle, LandSoft, LandHard, Death
    ///      Locomotion은 과속(12.5 m/s 이상)이면 전용 경공 달리기로 넘어간다
    /// 1층(상체): Empty, Slash1~6, Atk_*(Blender에서 칼 궤적을 직접 설계한 문파 검법), Hit
    /// 2층(온몸 베기): 같은 Atk_* 동작을 다리까지. 서 있을수록 비중이 커져 발을 디디고 베는 자세가 나온다
    /// 검 동작은 "칼이 가장 빠른 순간"이 판정 시각과 겹치도록 재생 속도와 시작 지점을 맞춘다 (Resources/AttackClips.txt)
    /// 달리며 착지할 때는 착지 동작 대신 PlayerVisual의 몸 눌림만 쓰고 달리기 동작을 끊지 않는다.
    /// </summary>
    public class PlayerAnimator : MonoBehaviour
    {
        public PlayerMotor motor;
        public PlayerCombat combat;
        public PlayerHealth health;
        public Animator animator;

        [Tooltip("이 속도(m/s) 이상으로 움직이며 착지하면 착지 동작 없이 계속 달린다")] public float runLandSpeed = 2.5f;
        [Tooltip("이 높이(m) 이상에서 떨어지면 깊게 웅크리는 착지")] public float hardLandHeight = 2.8f;
        [Tooltip("이 높이(m)보다 낮은 착지는 동작 없이 몸 눌림만")] public float softLandHeight = 0.5f;

        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int LocoMulId = Animator.StringToHash("LocoMul");
        static readonly int VertId = Animator.StringToHash("VertSpeed");
        static readonly int AttackSpeedId = Animator.StringToHash("AttackSpeed");
        static readonly int ClimbMulId = Animator.StringToHash("ClimbMul");
        // anim_author.py와 맞출 것: Qinggong_Leap은 0.17초에 가장 깊이 웅크리고 0.2초에 박찬다,
        // Wall_Run_Loop는 2걸음(20프레임)에 몸이 2 m 오르는 동작 = 3 m/s
        const float LeapDriveTime = 0.2f;
        const float WallRunClipSpeed = 3f;
        // Blender에서 구운 연환 동작 길이 (초, 30fps): Slash_1·4 12프레임, Slash_2·5 12프레임, Slash_3·6 18프레임 (4~6은 양손)
        static readonly float[] SlashClipLength = { 11f / 30f, 11f / 30f, 17f / 30f, 11f / 30f, 11f / 30f, 17f / 30f };
        [Tooltip("검 동작을 이보다 빨리 돌리지 않는다. 넘치면 준비 동작 앞부분을 건너뛴다")] public float maxAttackSpeed = 1.8f;

        struct ClipInfo { public float length, impact; }
        static System.Collections.Generic.Dictionary<string, ClipInfo> clipInfo;
        const int FullLayer = 2;
        float fullWeight;
        /// <summary>지금 휘두르는 검 동작 이름 (자동 점검용)</summary>
        public string LastAttack { get; private set; }
        /// <summary>마지막 검 동작으로 넘어갈 때 섞은 시간 (자동 점검용)</summary>
        public float LastAttackFade { get; private set; }
        // 마무리 직후 곧바로 1타로 돌아오면, 시작 자세가 마무리 끝 자세인 1타(*1L)를 쓴다 (검법마다: HA1L, JB1L, M1L …)

        /// <summary>"Atk_HA2" → ("Atk_HA", 2). 끝의 L(이어지는 1타)은 뗀다</summary>
        static bool Split(string clip, out string prefix, out int num)
        {
            prefix = null; num = 0;
            if (clip == null || !clip.StartsWith("Atk_")) return false;
            string c = clip.EndsWith("L") ? clip.Substring(0, clip.Length - 1) : clip;
            int i = c.Length;
            while (i > 4 && char.IsDigit(c[i - 1])) i--;
            if (i == c.Length || i <= 4) return false;
            prefix = c.Substring(0, i);
            num = int.Parse(c.Substring(i));
            return true;
        }

        /// <summary>앞 타의 끝 자세가 이번 타의 시작 자세와 같게 만든 이어 베기인가 (HA1→HA2, …, 마무리→*1L)</summary>
        static bool Continues(string prev, string next)
        {
            if (!Split(prev, out var pp, out int pn) || !Split(next, out var np, out int nn)) return false;
            if (next.EndsWith("L")) return true;
            return pp == np && nn == pn + 1;
        }

        static void LoadClipInfo()
        {
            if (clipInfo != null) return;
            clipInfo = new System.Collections.Generic.Dictionary<string, ClipInfo>();
            var ta = Resources.Load<TextAsset>("AttackClips");
            if (ta == null) return;
            foreach (var line in ta.text.Split('\n'))
            {
                var p = line.Trim().Split(' ');
                if (p.Length < 3) continue;
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                clipInfo[p[0]] = new ClipInfo { length = float.Parse(p[1], ci), impact = float.Parse(p[2], ci) };
            }
        }

        /// <summary>지금 재생 중인 0층 상태 이름 (자동 점검·디버그용)</summary>
        public string Current => current;

        string current;
        bool landing;
        bool dead;
        bool hasLeap, hasFloat, hasCling, hasDoubleFlip;
        float sincePlay; // 전환 요청이 애니메이터에 반영되기 전에 이름을 덮어쓰지 않게
        float upperBusy; // 검 휘두르기가 끝나기 전엔 피격 동작으로 끊지 않는다

        // 검 동작 완급: 같은 빠르기로 돌리지 않고, 준비는 느리게 → 베는 순간 확 빠르게 → 지나간 뒤 부드럽게 늦춘다.
        // 판정 시각까지 동작이 나아가는 양은 같아서 칼이 가장 빠른 순간은 그대로 판정 시각에 온다.
        bool warping, warpMulti;
        float warpBase, warpHit, warpT, warpWindup;
        [Tooltip("검 동작 준비(처음) 빠르기 배율. 판정 순간까지 점점 빨라져 3 - 2×이 값이 된다 (평균 1)")] [Range(0.3f, 1f)] public float swingWindupSpeed = 0.6f;
        [Tooltip("벤 뒤 칼이 지나가는 빠르기가 줄어드는 시간 (초)")] public float swingFollowTime = 0.07f;
        /// <summary>지금 검 동작 재생 빠르기 (자동 점검용)</summary>
        public float AttackPlaySpeed { get; private set; }
        /// <summary>이번 타에서 가장 빨랐던 재생 빠르기 / 준비 때 빠르기 (자동 점검용)</summary>
        public float SwingPeakSpeed { get; private set; }
        public float SwingStartSpeed { get; private set; }

        /// <summary>판정 시각까지는 a + b·u² (평균 1, 끝이 가장 빠름), 지난 뒤는 빠르게 줄어 반 빠르기로</summary>
        float WarpMul(float t)
        {
            float a = warpWindup, b = 3f * (1f - a);
            if (t < warpHit)
            {
                float u = t / Mathf.Max(1e-3f, warpHit);
                return a + b * u * u;
            }
            if (warpMulti) return 1f;   // 여러 번 찌르기·베기: 첫 판정 뒤로는 설계한 빠르기 그대로 (뒤 판정 시각이 맞게)
            float peak = a + b, rest = 0.5f;
            return rest + (peak - rest) * Mathf.Exp(-(t - warpHit) / Mathf.Max(0.01f, swingFollowTime));
        }

        void SetAttackSpeed(float v)
        {
            AttackPlaySpeed = v;
            animator.SetFloat(AttackSpeedId, v);
        }

        void Start()
        {
            if (animator == null) { enabled = false; return; }
            LoadClipInfo();
            hasLeap = animator.HasState(0, Animator.StringToHash("Leap"));
            hasFloat = animator.HasState(0, Animator.StringToHash("Float"));
            hasCling = animator.HasState(0, Animator.StringToHash("Cling"));
            hasDoubleFlip = animator.HasState(0, Animator.StringToHash("DoubleFlip"));
            animator.applyRootMotion = false;
            motor.StateChanged += OnStateChanged;
            motor.Landed += OnLanded;
            motor.JumpSquatStarted += OnJumpSquat;
            motor.DoubleJumped += OnDoubleJump;
            if (combat != null) combat.Swung += OnSwung;
            if (health != null) { health.Died += OnDied; health.Hurt += OnHurt; }
            Play("Locomotion", 0f);
        }

        void OnDestroy()
        {
            if (motor != null) { motor.StateChanged -= OnStateChanged; motor.Landed -= OnLanded; motor.JumpSquatStarted -= OnJumpSquat; motor.DoubleJumped -= OnDoubleJump; }
            if (combat != null) combat.Swung -= OnSwung;
            if (health != null) { health.Died -= OnDied; health.Hurt -= OnHurt; }
        }

        void Play(string state, float fade, float offsetSeconds = 0f, bool restart = false)
        {
            if (current == state && !restart) return;
            current = state;
            sincePlay = 0f;
            animator.CrossFadeInFixedTime(state, fade, 0, offsetSeconds);
        }

        void OnStateChanged(PlayerMotor.MoveState from, PlayerMotor.MoveState to)
        {
            if (dead) return;
            landing = false;
            switch (to)
            {
                case PlayerMotor.MoveState.Grounded:
                    // 착지라면 바로 뒤 Landed가 덮어쓴다. 턱 오르기 끝·기타는 달리기로
                    Play("Locomotion", from == PlayerMotor.MoveState.Mantle ? 0.2f : 0.12f);
                    break;
                case PlayerMotor.MoveState.Airborne:
                    if (from == PlayerMotor.MoveState.Dash) { } // 공중제비를 마저 돌고 컨트롤러가 체공으로 넘긴다
                    else if (from == PlayerMotor.MoveState.WallClimb && motor.Velocity.y > 5f) Play("Flip", 0.06f, 0.05f, true); // 벽 점프
                    else if (motor.IsVaulting) Play("Air", 0.12f); // 담 넘기: 무릎 당긴 채 넘어간다
                    else if (from == PlayerMotor.MoveState.Grounded && motor.Velocity.y > 2f && current == "Leap") { } // 경공 도약: 웅크린 동작에서 그대로 박차 오른다
                    else if (from == PlayerMotor.MoveState.Grounded && motor.Velocity.y > 2f)
                    {
                        // 제자리 점프는 박차는 동작부터, 달리며 점프하면 바로 무릎 당긴 체공 자세로
                        if (motor.HorizontalSpeed < runLandSpeed) Play("Takeoff", 0.05f);
                        else Play("Air", 0.1f);
                    }
                    else Play("Air", 0.22f); // 떨어지기 시작 / 벽에서 손 놓기
                    break;
                case PlayerMotor.MoveState.Dash:
                    Play("Flip", 0.05f, 0f, true); // 연속 대시도 처음부터
                    break;
                case PlayerMotor.MoveState.WallClimb:
                    // 달려오던 동작에서 벽 오르기로 천천히 섞어 한 번에 바뀌어 보이지 않게
                    Play(ClimbState(), from == PlayerMotor.MoveState.Grounded ? 0.28f : 0.18f);
                    break;
                case PlayerMotor.MoveState.Mantle:
                    Play("Mantle", 0.08f);
                    break;
            }
        }

        void OnLanded(PlayerMotor.LandingInfo info)
        {
            if (dead) return;
            bool moving = motor.HorizontalSpeed > runLandSpeed;
            if (moving || info.fallHeight < softLandHeight)
            {
                // 달리며 착지: 달리기 동작을 이어 가고 몸 눌림(PlayerVisual)만
                Play("Locomotion", 0.08f);
                return;
            }
            landing = true;
            // 경공 도약 뒤에는 천천히 내려앉으므로 높이와 상관없이 가볍게
            Play(info.fallHeight >= hardLandHeight && !info.qinggong ? "LandHard" : "LandSoft", 0.05f, 0f, true);
        }

        string ClimbState() => !hasCling || motor.Velocity.y > 0.6f ? "Climb" : "Cling";

        /// <summary>더블 점프: 제자리에서 앞으로 한 바퀴 덤블링 (anim_author.py Air_Flip)</summary>
        void OnDoubleJump()
        {
            if (dead) return;
            landing = false;
            Play(hasDoubleFlip ? "DoubleFlip" : "Flip", 0.05f, 0f, true);
        }

        /// <summary>Ctrl+스페이스 경공 도약: 웅크렸다(준비) 박차 오르고 두 팔을 펼치는 경공 도약 (Blender에서 만든 Qinggong_Leap).
        /// 준비 시간이 짧으면(달리며 점프) 동작 앞부분을 건너뛰어, 박차는 장면이 실제로 뜨는 순간과 겹치게 한다</summary>
        void OnJumpSquat()
        {
            if (dead || !hasLeap) return;
            landing = false;
            Play("Leap", 0.06f, Mathf.Max(0f, LeapDriveTime - motor.SquatDuration), true);
        }

        /// <summary>연환 한 타: 동작 길이를 휘두르는 시간에 맞춘다 (끝 15%는 다음 타와 섞이는 여유)</summary>
        void OnSwung(string clip, float duration, float hitAt)
        {
            if (dead) return;
            string prev = LastAttack;
            float since = -upperBusy; // 앞 타가 끝난 뒤 지난 시간 (음수 = 아직 휘두르는 중)
            if (prev != null && since < 0.12f && combat != null && combat.Art.swings.Length > 1
                && clip == combat.Art.swings[0].anim && prev == combat.Art.swings[combat.Art.swings.Length - 1].anim
                && clipInfo != null && clipInfo.ContainsKey(clip + "L"))
                clip += "L";
            // 설계한 이어 베기면 짧게, 앞 동작이 기본 자세로 돌아가는 중이거나 기본 자세에서 시작하면 조금 길게 섞는다
            float fade = since < 0.06f && Continues(prev, clip) ? 0.07f : 0.13f;
            LastAttackFade = fade;
            LastAttack = clip;
            upperBusy = duration;
            if (clipInfo != null && clipInfo.TryGetValue(clip, out var ci))
            {
                // 칼이 가장 빠른 순간(ci.impact)이 판정 시각(hitAt)에 오도록
                float impactSec = ci.impact * ci.length;
                float hitSec = Mathf.Max(0.04f, hitAt * duration);
                float speed = impactSec / hitSec;
                float start = 0f;
                if (speed > maxAttackSpeed)
                {
                    speed = maxAttackSpeed;
                    start = Mathf.Max(0f, impactSec - hitSec * speed); // 준비 동작 앞부분을 건너뛴다
                }
                speed = Mathf.Max(speed, 0.6f);
                warping = true;
                warpBase = speed;
                // 문파마다 완급이 다르다: 화산은 준비에서 머물다 번개처럼, 종남은 무겁게 들었다 내리치고, 무당은 거의 고르게 흐른다
                warpWindup = clip.StartsWith("Atk_H") ? 0.5f : clip.StartsWith("Atk_J") ? 0.45f : clip.StartsWith("Atk_M") ? 0.85f : swingWindupSpeed;
                warpMulti = combat != null && combat.CurrentHits > 1;
                warpHit = hitSec;
                warpT = 0f;
                SwingStartSpeed = speed * WarpMul(0f);
                SwingPeakSpeed = 0f;
                SetAttackSpeed(SwingStartSpeed);
                animator.CrossFadeInFixedTime(clip, fade, 1, start);
                if (animator.layerCount > FullLayer) animator.CrossFadeInFixedTime(clip, fade, FullLayer, start);
                return;
            }
            warping = false;
            int i = Mathf.Clamp(clip.Length > 0 ? clip[clip.Length - 1] - '0' : 1, 1, 6);
            animator.SetFloat(AttackSpeedId, SlashClipLength[i - 1] / Mathf.Max(0.05f, duration * 1.1f));
            animator.CrossFadeInFixedTime("Slash" + i, 0.05f, 1, 0f);
        }

        void OnHurt()
        {
            if (dead || upperBusy > 0f) return;
            animator.CrossFadeInFixedTime("Hit", 0.05f, 1, 0f);
        }

        void OnDied()
        {
            dead = true;
            current = null;
            Play("Death", 0.1f);
            animator.CrossFadeInFixedTime("Empty", 0.1f, 1);
            if (animator.layerCount > FullLayer) animator.SetLayerWeight(FullLayer, 0f);
        }

        void Update()
        {
            if (dead) return;
            float dt = Time.deltaTime;
            bool grounded = motor.State == PlayerMotor.MoveState.Grounded;
            float hs = grounded ? motor.HorizontalSpeed : 0f;
            animator.SetFloat(SpeedId, hs, 0.1f, dt);
            // 능공허도 등으로 최고 속도를 넘으면 발걸음도 조금 더 빠르게
            animator.SetFloat(LocoMulId, Mathf.Clamp(hs / Mathf.Max(1f, motor.settings.runSpeed), 1f, 1.35f));
            animator.SetFloat(VertId, motor.Velocity.y, 0.06f, dt);
            upperBusy -= dt;
            sincePlay += dt;
            if (warping)
            {
                warpT += dt;
                float v = warpBase * WarpMul(warpT);
                SwingPeakSpeed = Mathf.Max(SwingPeakSpeed, v);
                SetAttackSpeed(v);
                if (warpT > warpHit + 6f * swingFollowTime && !warpMulti) warping = false;
                if (warpMulti && warpT > warpHit + 1f) warping = false;   // 이후로는 반 빠르기 그대로 마무리 자세로
            }
            // 온몸 베기 비중: 땅에 서서 휘두를 때만. 달리면 다리는 달리기 그대로
            if (animator.layerCount > FullLayer)
            {
                bool attacking = upperBusy > -0.15f && LastAttack != null && LastAttack.StartsWith("Atk_");
                // 걷거나 뛰며 휘두르면 다리는 걷기·달리기 그대로 (거의 멈춰 서 있을 때만 발을 디딘 베기 자세)
                float target = attacking && grounded ? 1f - Mathf.Clamp01((motor.HorizontalSpeed - 0.3f) / 0.7f) : 0f;
                fullWeight = Mathf.MoveTowards(fullWeight, target, dt * 8f);
                animator.SetLayerWeight(FullLayer, fullWeight);
            }
            bool settled = sincePlay > 0.1f && !animator.IsInTransition(0);

            // 착지 동작 중 움직이기 시작하면 바로 달리기로 (발이 묶여 보이지 않게)
            if (landing && grounded && motor.HorizontalSpeed > 1.5f)
            {
                landing = false;
                Play("Locomotion", 0.15f);
            }
            if (landing && settled && animator.GetCurrentAnimatorStateInfo(0).IsName("Locomotion"))
            {
                landing = false;
                current = "Locomotion";
            }
            // 컨트롤러가 Takeoff/Flip 다음 체공으로 넘겼으면 이름을 맞춘다
            if ((current == "Takeoff" || current == "Flip" || current == "Leap" || current == "DoubleFlip") && settled && animator.GetCurrentAnimatorStateInfo(0).IsName("Air"))
                current = "Air";
            // 땅 위에서 대시가 끝나 체공 자세로 넘어갔으면 달리기로
            if (grounded && !landing && current == "Air") Play("Locomotion", 0.15f);

            // 높은 곳(주인공 키의 4배 이상)에서 내려올 때만 날개를 편 학 자세로 천천히. 낮으면 보통 체공
            if (motor.State == PlayerMotor.MoveState.Airborne && hasFloat)
            {
                if (motor.InGlide && (current == "Leap" || current == "Air")) Play("Float", 0.35f);
                else if (!motor.InGlide && current == "Float") Play("Air", 0.2f);
            }

            // 벽: 오르면 발바닥을 벽에 대고 달려 오르기(오르는 속도만큼 발을 굴려 디딘 발이 벽에 멈춰 있게), 멈추거나 내려가면 벽에 붙어 버티는 자세
            if (motor.State == PlayerMotor.MoveState.WallClimb)
            {
                Play(ClimbState(), 0.22f);
                animator.SetFloat(ClimbMulId, Mathf.Clamp(motor.Velocity.y / WallRunClipSpeed, 0.5f, 3f));
            }
        }
    }
}
