using Murim.Combat;
using UnityEngine;

namespace Murim.Movement
{
    /// <summary>
    /// 이동 상태 → 애니메이터 상태. 상태 이름은 CharacterAnimationSetup이 만드는 Player.controller와 맞춘다.
    /// 0층: Locomotion(대기·조깅·질주), Takeoff(제자리 도약), Air(상승 웅크림↔하강, VertSpeed로 섞음),
    ///      Flip(공중 대시·벽 점프 공중제비), Climb, Mantle, LandSoft, LandHard, Slide, Death
    ///      Locomotion은 과속(12.5 m/s 이상)이면 전용 경공 달리기로 넘어간다
    /// 1층(상체): Empty, Slash1~6, Atk_*(Mixamo에서 옮겨 온 문파 검법), Hit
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
        // Blender에서 구운 연환 동작 길이 (초, 30fps): Slash_1·4 12프레임, Slash_2·5 12프레임, Slash_3·6 18프레임 (4~6은 양손)
        static readonly float[] SlashClipLength = { 11f / 30f, 11f / 30f, 17f / 30f, 11f / 30f, 11f / 30f, 17f / 30f };
        [Tooltip("검 동작을 이보다 빨리 돌리지 않는다. 넘치면 준비 동작 앞부분을 건너뛴다")] public float maxAttackSpeed = 1.8f;

        struct ClipInfo { public float length, impact; }
        static System.Collections.Generic.Dictionary<string, ClipInfo> clipInfo;
        const int FullLayer = 2;
        float fullWeight;
        /// <summary>지금 휘두르는 검 동작 이름 (자동 점검용)</summary>
        public string LastAttack { get; private set; }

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
        bool hasLeap;
        float sincePlay; // 전환 요청이 애니메이터에 반영되기 전에 이름을 덮어쓰지 않게
        float upperBusy; // 검 휘두르기가 끝나기 전엔 피격 동작으로 끊지 않는다

        void Start()
        {
            if (animator == null) { enabled = false; return; }
            LoadClipInfo();
            hasLeap = animator.HasState(0, Animator.StringToHash("Leap"));
            animator.applyRootMotion = false;
            motor.StateChanged += OnStateChanged;
            motor.Landed += OnLanded;
            motor.SlideStarted += OnSlideStarted;
            motor.SlideEnded += OnSlideEnded;
            motor.JumpSquatStarted += OnJumpSquat;
            if (combat != null) combat.Swung += OnSwung;
            if (health != null) { health.Died += OnDied; health.Hurt += OnHurt; }
            Play("Locomotion", 0f);
        }

        void OnDestroy()
        {
            if (motor != null) { motor.StateChanged -= OnStateChanged; motor.Landed -= OnLanded; motor.SlideStarted -= OnSlideStarted; motor.SlideEnded -= OnSlideEnded; motor.JumpSquatStarted -= OnJumpSquat; }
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
                    Play("Climb", 0.1f);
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
            Play(info.fallHeight >= hardLandHeight ? "LandHard" : "LandSoft", 0.05f, 0f, true);
        }

        /// <summary>땅에서 점프: 웅크렸다(준비) 박차 오르고 두 팔을 펼치는 경공 도약 (Blender에서 만든 Qinggong_Leap)</summary>
        void OnJumpSquat()
        {
            if (dead || !hasLeap) return;
            landing = false;
            Play("Leap", 0.06f, 0f, true);
        }

        void OnSlideStarted()
        {
            if (dead) return;
            landing = false;
            Play("Slide", 0.08f);
        }

        void OnSlideEnded()
        {
            if (dead || motor.State != PlayerMotor.MoveState.Grounded) return;
            Play("Locomotion", 0.15f);
        }

        /// <summary>연환 한 타: 동작 길이를 휘두르는 시간에 맞춘다 (끝 15%는 다음 타와 섞이는 여유)</summary>
        void OnSwung(string clip, float duration, float hitAt)
        {
            if (dead) return;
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
                animator.SetFloat(AttackSpeedId, speed);
                float norm = start / ci.length;
                animator.CrossFadeInFixedTime(clip, 0.06f, 1, start);
                if (animator.layerCount > FullLayer) animator.CrossFade(clip, 0.06f, FullLayer, norm);
                return;
            }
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
            // 온몸 베기 비중: 땅에 서서 휘두를 때만. 달리면 다리는 달리기 그대로
            if (animator.layerCount > FullLayer)
            {
                bool attacking = upperBusy > -0.15f && LastAttack != null && LastAttack.StartsWith("Atk_");
                float target = attacking && grounded ? 1f - Mathf.Clamp01((motor.HorizontalSpeed - 1f) / 3f) : 0f;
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
            if ((current == "Takeoff" || current == "Flip" || current == "Leap") && settled && animator.GetCurrentAnimatorStateInfo(0).IsName("Air"))
                current = "Air";
            // 땅 위에서 대시가 끝나 체공 자세로 넘어갔으면 달리기로
            if (grounded && !landing && current == "Air") Play("Locomotion", 0.15f);

            // 벽 미끄럼은 체공 자세로, 다시 오르면 벽타기
            if (motor.State == PlayerMotor.MoveState.WallClimb)
                Play(motor.IsWallSliding ? "Air" : "Climb", 0.15f);
        }
    }
}
