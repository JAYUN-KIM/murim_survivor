using System;
using System.Collections.Generic;
using Murim.Movement;
using UnityEngine;

namespace Murim.Combat
{
    /// <summary>
    /// 검술: 좌클릭으로 휘두르는 연환(콤보). 누르고 있으면 계속 이어진다.
    /// 판을 시작하기 전에 고른 문파(화산·종남·무당)에 따라 휘두르는 방식·속도·무게가 바뀌고,
    /// 레벨업 무공으로 점점 강해진다. 경공과 맞물리는 무공(낙화검·비연섬·암향표·파천추)도 여기서 처리한다.
    /// 우클릭은 궁극기·특수 기술용으로 비워 둔다.
    /// </summary>
    public class PlayerCombat : MonoBehaviour
    {
        public CombatSettings settings;
        public PlayerMotor motor;
        public PlayerHealth health;
        public Experience experience;
        public PlayerVisual visual;
        public Material fxMaterial;
        [Tooltip("빛을 더하는 재질 (검 궤적·초승달 검기). 없으면 fxMaterial")] public Material glowMaterial;
        Material Glow => glowMaterial != null ? glowMaterial : fxMaterial;
        public Material bladeMaterial;

        public readonly int[] Levels = new int[SkillBook.All.Length];
        public List<SkillId> Choices { get; private set; } = new List<SkillId>();
        public bool ChoosingSkill => Choices.Count > 0;
        /// <summary>이번 판의 문파 (판을 시작할 때 GameFlow가 정함)</summary>
        public SwordPath Path { get; private set; }

        // 점검·HUD용 기록
        public int LastBurstHits { get; private set; }
        public int BurstCount { get; private set; }
        public int SwingCount { get; private set; }
        public int LastSwingHits { get; private set; }
        public int WavesFired { get; private set; }
        public int LungeCount { get; private set; }
        public int PlungeCount { get; private set; }
        public int LastPlungeHits { get; private set; }
        public int LastPulled { get; private set; }
        /// <summary>마지막으로 내디딘 베는 걸음 거리 (m, 자동 점검용)</summary>
        public float LastStepIn { get; private set; }
        /// <summary>지금 휘두르는 타 (1부터). 쉬는 중이면 0</summary>
        public int CurrentStep => swinging ? curIndex + 1 : 0;
        public int ComboLength => swings.Length;
        /// <summary>지금 휘두르는 타가 몇 번 맞히나 (동작 재생 빠르기를 맞출 때)</summary>
        public int CurrentHits => swinging ? cur.hits : 1;
        public bool IsSwinging => swinging;
        /// <summary>무당 흐름: 끊지 않고 이어 벤 수 (속도·피해 +6%씩)</summary>
        public int Flow { get; private set; }
        public int MaxFlow => 5 + 2 * Level(SkillId.MudangFlow);

        public event Action<SkillId, int> SkillLearned;
        /// <summary>검을 휘두를 때 (동작 번호, 휘두르는 시간). 1~3 한손, 4~6 양손. 애니메이션용</summary>
        public event Action<string, float, float> Swung; // 동작 이름, 휘두르는 시간, 판정 시각(0~1)

        /// <summary>자동 점검용 입력 (눌림, 누르고 있음). null이면 마우스 왼쪽 버튼</summary>
        public Func<(bool pressed, bool held)> AttackInputOverride;

        // ------------------------------------------------------------------ 연환 정의
        struct Swing
        {
            public float arc, range, damage, time, hitAt, knockback;
            public float gap;     // 한 번 휘두를 때 여러 번 맞힐 때 판정 사이 (휘두르는 시간 대비)
            public bool thrust;   // 찌르기: 부채꼴이 좁고 길며, 초승달 대신 빛의 바늘이 뻗는다
            public string anim;   // 애니메이터 상태: Slash1~3(기본) 또는 Atk_*(Mixamo 문파 검법)
            public bool spin;     // 몸을 한 바퀴 돌리는 원형 베기
            public int hits;      // 한 번 휘두를 때 맞히는 횟수
        }

        static Swing S(string anim, float arc, float dmg, float time = 1f, float range = 1f, float kb = 1f, bool spin = false, int hits = 1, float hitAt = 0.35f,
                       float gap = 0.28f, bool thrust = false)
            => new Swing { anim = anim, arc = arc, damage = dmg, time = time, range = range, knockback = kb, spin = spin, hits = hits, hitAt = hitAt, gap = gap, thrust = thrust };

        static readonly Swing[] BaseCombo =
        {
            S("Atk_B1", 120f, 1.0f, hitAt: 0.46f),
            S("Atk_B2", 140f, 1.1f, hitAt: 0.46f),
            S("Atk_B3", 360f, 1.8f, time: 1.45f, range: 1.15f, kb: 2.6f, spin: true, hitAt: 0.42f),
        };
        // 화산 매화검법 = 쾌검: 곧게 찌르고 짧게 튕겨 벤다 (한손검). 찌르기는 좁고 멀리 닿는다.
        // 찌르기 → 짧은 내려베기 → 두 번 찌르기 → 짧은 올려베기 → 매화만개(부채꼴로 다섯 번 찌르기)
        static readonly Swing[] HwasanCombo =
        {
            S("Atk_H1", 50f, 1.0f, range: 1.25f, kb: 1.2f, hitAt: 0.5f, thrust: true),
            S("Atk_H2", 110f, 0.9f, hitAt: 0.5f),
            S("Atk_H3", 50f, 0.8f, range: 1.25f, kb: 1f, hits: 2, hitAt: 0.5f, gap: 0.28f, thrust: true),
            S("Atk_H4", 120f, 0.95f, hitAt: 0.5f),
            S("Atk_H5", 80f, 0.75f, time: 1.4f, range: 1.35f, kb: 1.6f, hits: 5, hitAt: 0.3286f, gap: 0.1095f, thrust: true),
        };
        // 매화만개 다섯 번 찌르기의 방향 (가운데 → 왼쪽 → 위 → 오른쪽 → 아래; 좌우 도, 위아래 도)
        static readonly Vector2[] BloomStabs = { new Vector2(0f, 0f), new Vector2(-13f, 0f), new Vector2(0f, 9f), new Vector2(13f, 0f), new Vector2(0f, -9f) };
        // 종남 천하삼십육검: 양손으로 무겁게, 마무리는 내려찍어 충격파 (몸은 돌지 않고 사방이 맞는다)
        static readonly Swing[] JongnamCombo =
        {
            S("Atk_J1", 160f, 1.0f, time: 1.1f, kb: 1.4f, hitAt: 0.52f),
            S("Atk_J2", 180f, 1.15f, time: 1.1f, kb: 1.4f, hitAt: 0.52f),
            S("Atk_J3", 360f, 2.0f, time: 1.5f, range: 1.15f, kb: 3f, hitAt: 0.55f),
        };
        // 무당 태극검: 넓은 원을 그리는 4타가 끊김 없이 순환 (마무리 뒤에도 쉬지 않고 1타로)
        static readonly Swing[] MudangCombo =
        {
            S("Atk_M1", 200f, 0.85f, time: 0.95f, hitAt: 0.5f),
            S("Atk_M2", 200f, 0.85f, time: 0.95f, hitAt: 0.5f),
            S("Atk_M3", 220f, 0.9f, time: 0.95f, hitAt: 0.5f),
            S("Atk_M4", 360f, 1.1f, time: 1.15f, range: 1.1f, kb: 0.6f, spin: true, hitAt: 0.45f),
        };

        Swing[] swings = BaseCombo;
        bool Loops => Path == SwordPath.Mudang;

        // ------------------------------------------------------------------ 상태
        bool swinging, isLast, queued, plunging;
        int curIndex, nextIndex, hitsDone;
        float swingElapsed, swingDuration, comboTimer, lungeTimer;
        Vector3 swingDir, lastPos;
        float aimTargetDist = float.PositiveInfinity;   // 조준한 적까지 거리 (없으면 무한)
        Swing cur;
        bool cursorWasLocked;
        Camera cam;
        int lastDashCount;
        readonly HashSet<Enemy> dashHits = new HashSet<Enemy>();
        readonly HashSet<Enemy> lungeHits = new HashSet<Enemy>();
        readonly List<Enemy> hitList = new List<Enemy>();
        readonly System.Random rng = new System.Random();
        readonly List<Enemy> scratch = new List<Enemy>();

        static readonly Color BaseColor = new Color(0.85f, 0.92f, 1f, 0.9f);
        static readonly Color PetalColor = new Color(1f, 0.6f, 0.75f, 0.9f);
        static readonly Color BurstColor = new Color(1f, 0.8f, 0.35f, 0.95f);
        static readonly Color CutColor = new Color(1f, 0.97f, 0.92f, 1f);

        Color PathColor
        {
            get
            {
                var s = SkillBook.Sect(Path);
                if (s == null) return BaseColor;
                var c = s.color; c.a = 0.9f;
                return c;
            }
        }

        void Awake()
        {
            Levels[(int)SkillId.FallingFlower] = 1;
            if (visual != null) visual.burstRadiusProvider = () => BurstRadius;
        }

        void OnEnable()
        {
            motor.Landed += OnLanded;
            motor.Respawned += ResetCombo;
            experience.LevelUp += OnLevelUp;
        }

        void OnDisable()
        {
            motor.Landed -= OnLanded;
            motor.Respawned -= ResetCombo;
            experience.LevelUp -= OnLevelUp;
        }

        /// <summary>연환을 1타부터 다시 (처음 위치로 돌아갈 때)</summary>
        public void ResetCombo()
        {
            swinging = queued = plunging = false;
            nextIndex = 0;
            comboTimer = 0f;
            lungeTimer = 0f;
            Flow = 0;
        }


        void Start()
        {
            cam = Camera.main;
            lastPos = transform.position;
            ApplyPassives();
            // 타격감: 불똥 재질, 검 궤적
            HitFeel.SetMaterial(fxMaterial);
            trail = GetComponent<SwordTrail>();
            if (trail == null) trail = gameObject.AddComponent<SwordTrail>();
            trail.combat = this;
            trail.material = Glow;
        }

        SwordTrail trail;
        /// <summary>검 궤적 (자동 점검용)</summary>
        public SwordTrail Trail => trail;

        /// <summary>이번 한 타의 무게: 가벼운 1타 0.45 ~ 마무리 1 ~ 종남 마무리 1.5</summary>
        float SwingWeight
        {
            get
            {
                float w = isLast ? 1f : 0.45f + 0.1f * Mathf.Min(curIndex, 3);
                if (Path == SwordPath.Jongnam) w *= 1.4f;
                else if (Path == SwordPath.Hwasan) w *= 0.85f;
                return w;
            }
        }

        public int Level(SkillId id) => Levels[(int)id];

        // ------------------------------------------------------------------ 수치
        /// <summary>위력 배율 (예전 기세 자리. 지금은 늘 1)</summary>
        public float Power => 1f;
        /// <summary>범위 배율 (예전 기세 자리. 지금은 늘 1)</summary>
        public float Area => 1f;

        float FlowMul => 1f + 0.06f * Flow;
        /// <summary>휘두르는 속도 배율 (문파 × 쾌속 × 무당 흐름)</summary>
        public float SpeedMul => (Path == SwordPath.Hwasan ? 1.15f : Path == SwordPath.Jongnam ? 0.85f : 1f)
                                 * (1f + 0.12f * Level(SkillId.SwordSpeed)) * FlowMul;
        /// <summary>1타 피해 (기세 제외)</summary>
        public float Damage => settings.slashDamage * (Path == SwordPath.Jongnam ? 1.6f : Path == SwordPath.Hwasan ? 0.9f : 1f)
                               * (1f + 0.2f * Level(SkillId.SwordPower)) * FlowMul;
        public float SlashRange => settings.slashRange * (Path == SwordPath.Jongnam ? 1.25f : 1f) * (1f + 0.12f * Level(SkillId.SwordReach)) * Area;
        float ArcBonus => 10f * Level(SkillId.SwordReach);
        float KnockMul => Path == SwordPath.Jongnam ? 2f : 1f;

        public float BurstRadius => motor.settings.landingBurstRadius * (1f + 0.15f * (Level(SkillId.FallingFlower) - 1)) * Area;
        float BurstDamage => Damage * (settings.burstDamageMultiplier + 0.5f * (Level(SkillId.FallingFlower) - 1));
        float BurstKnockback => settings.burstKnockback * (Level(SkillId.FallingFlower) >= 3 ? 1.5f : 1f);

        Vector3 Chest => transform.position + Vector3.up * 0.9f;

        // ------------------------------------------------------------------ 매 프레임
        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || health.Dead) { cursorWasLocked = false; return; }

            ReadInput(out bool pressed, out bool held);
            if (pressed) queued = true;
            UpdateCombo(dt, held);
            UpdateLunge(dt);
            UpdateDashSlash();
            UpdateWaves(dt);
            if (plunging && motor.State != PlayerMotor.MoveState.Airborne && motor.State != PlayerMotor.MoveState.Grounded) plunging = false;
            lastPos = transform.position;
        }

        void ReadInput(out bool pressed, out bool held)
        {
            if (AttackInputOverride != null)
            {
                var o = AttackInputOverride();
                pressed = o.pressed; held = o.held;
                return;
            }
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            bool usable = locked && cursorWasLocked && !GameUi.Modal && !GameUi.PanelOpen; // 커서를 다시 잡는 클릭은 공격이 아님
            cursorWasLocked = locked;
            pressed = usable && Input.GetMouseButtonDown(0);
            held = usable && Input.GetMouseButton(0);
        }

        void UpdateCombo(float dt, bool held)
        {
            if (swinging)
            {
                swingElapsed += dt;
                while (hitsDone < cur.hits && swingElapsed >= HitTime(hitsDone)) DoHit(hitsDone++);
                bool chainable = (!isLast || Loops) && hitsDone >= cur.hits && swingElapsed >= swingDuration * settings.cancelPoint;
                if (chainable && (queued || held)) { StartSwing(nextIndex, chained: true); return; }
                if (swingElapsed >= swingDuration)
                {
                    swinging = false;
                    comboTimer = isLast && !Loops ? 0f : settings.comboWindow;
                    if (isLast && !Loops) nextIndex = 0;
                }
                return;
            }
            comboTimer -= dt;
            if (comboTimer <= 0f) { nextIndex = 0; Flow = 0; }
            if (queued || held) StartSwing(nextIndex, chained: comboTimer > 0f);
        }

        float HitTime(int k) => swingDuration * (cur.hitAt + cur.gap * k);

        void StartSwing(int index, bool chained)
        {
            if (index >= swings.Length) index = 0;
            // 무당 흐름: 끊기지 않고 이어 벨 때마다 +1
            if (Path == SwordPath.Mudang) Flow = chained ? Mathf.Min(MaxFlow, Flow + 1) : 0;
            cur = swings[index];
            curIndex = index;
            isLast = index == swings.Length - 1;
            nextIndex = isLast ? 0 : index + 1;
            swingDuration = settings.swingTime * cur.time / SpeedMul;
            swingElapsed = 0f;
            hitsDone = 0;
            swinging = true;
            queued = false;
            SwingCount++;

            swingDir = AimDirection(SlashRange * cur.range);
            motor.FaceAim(swingDir, swingDuration + 0.08f);
            StepIn();
            Swung?.Invoke(cur.anim, swingDuration, cur.hitAt);
            HitFeel.Swish(SwingWeight);
            if (trail != null) trail.color = PathColor;
            if (cur.spin && visual != null) visual.Spin(swingDuration * 0.85f);

            // 파천추: 공중에서 휘두르면 땅으로 내리꽂힌다
            if (!plunging && Level(SkillId.JongnamPlunge) > 0 && motor.State == PlayerMotor.MoveState.Airborne
                && motor.HeightAboveGround() > 1.2f && motor.Plunge(28f))
            {
                plunging = true;
                PlungeCount++;
            }
            // 암향표: 마무리 때 앞으로 돌진
            if (isLast && Level(SkillId.HwasanStep) > 0)
            {
                int lv = Level(SkillId.HwasanStep);
                motor.Lunge(swingDir, motor.settings.runSpeed * (1.7f + 0.2f * (lv - 1)));
                lungeTimer = 0.25f;
                lungeHits.Clear();
                LungeCount++;
            }
            // 태극혜검: 검이 그리는 원으로 주변 적을 끌어들인다
            int vortex = Level(SkillId.MudangVortex);
            if (vortex > 0) LastPulled = Pull(4f + vortex, Damage * 0.15f * vortex, 2.5f + 0.5f * vortex);
        }

        /// <summary>
        /// 베는 걸음: 서서 휘두르면 몸을 실어 한 걸음 내디딘다 (칼이 닿는 순간 멈춘다).
        /// 마무리는 크게, 종남은 묵직하게 더 멀리. 적이 코앞이면 부딪히지 않게 덜 디딘다. 걷는 중엔 반만, 뛰는 중엔 안 디딘다.
        /// </summary>
        void StepIn()
        {
            LastStepIn = 0f;
            if (motor.State != PlayerMotor.MoveState.Grounded) return;
            float moving = Mathf.InverseLerp(motor.settings.walkSpeed + 0.6f, 0.3f, motor.HorizontalSpeed); // 서 있으면 1, 걷기 이상이면 0쪽
            if (moving <= 0f) return;
            float d = cur.spin ? 0.5f : isLast ? 0.85f : 0.42f + 0.06f * curIndex;
            d *= Path == SwordPath.Jongnam ? 1.25f : Path == SwordPath.Hwasan ? 1.1f : Path == SwordPath.Mudang ? 0.9f : 1f;
            d *= Mathf.Lerp(0.5f, 1f, moving);
            if (!float.IsPositiveInfinity(aimTargetDist)) d = Mathf.Min(d, Mathf.Max(0f, aimTargetDist - 1.3f));
            if (d < 0.05f) return;
            motor.StepIn(swingDir, d, Mathf.Max(0.1f, swingDuration * cur.hitAt * 0.95f));
            LastStepIn = d;
        }

        /// <summary>지금 칼끝이 지나가는 방향 (궤적에서 잰 속도, 없으면 몸 옆으로)</summary>
        Vector3 BladeSweep()
        {
            if (cur.spin) return Vector3.Cross(Vector3.up, swingDir) * 10f;
            if (trail != null && trail.TipVelocity.sqrMagnitude > 1f) return trail.TipVelocity;
            return Vector3.Cross(Vector3.up, swingDir) * 10f;
        }

        /// <summary>카메라 정면 부채꼴 안의 가까운 적 → 없으면 사거리 안 가장 가까운 적 → 없으면 카메라 정면</summary>
        Vector3 AimDirection(float range)
        {
            Vector3 fwd = cam != null ? cam.transform.forward : transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = transform.forward;
            fwd.Normalize();
            Vector3 pos = transform.position;
            Enemy cone = null, near = null;
            float coneScore = float.MaxValue, nearDist = range + 0.3f;
            float assist = range * settings.aimAssistRange;
            foreach (var e in Enemy.All)
            {
                if (!e.Alive) continue;
                Vector3 d = e.Position - pos;
                if (Mathf.Abs(d.y) > 2.5f) continue;
                d.y = 0f;
                float dist = d.magnitude;
                if (dist > assist) continue;
                float ang = Vector3.Angle(fwd, d);
                if (ang <= settings.aimAssistAngle)
                {
                    float score = dist + ang * 0.04f;
                    if (score < coneScore) { coneScore = score; cone = e; }
                }
                if (dist < nearDist) { nearDist = dist; near = e; }
            }
            Enemy t = cone != null ? cone : near;
            aimTargetDist = float.PositiveInfinity;
            if (t == null) return fwd;
            Vector3 flat = t.Position - pos; flat.y = 0f;
            aimTargetDist = flat.magnitude;
            Vector3 to = t.Position - pos;
            to.y = 0f;
            return to.sqrMagnitude > 0.01f ? to.normalized : fwd;
        }

        void DoHit(int k)
        {
            float range = SlashRange * cur.range;
            float arc = cur.spin ? 360f : cur.arc + ArcBonus;
            float dmg = Damage * cur.damage * (k > 0 ? 0.75f : 1f);
            float kb = settings.slashKnockback * cur.knockback * KnockMul;
            int hits = HitArc(transform.position, swingDir, range, arc, dmg, kb, hitList);
            LastSwingHits = hits;
            Vector3 sweep = BladeSweep();
            float roll = cur.spin ? 0f : SlashEffect.RollFor(swingDir, sweep);
            // 맞든 안 맞든 칼이 지나가는 쪽으로 카메라가 살짝 끌려간다 (마무리·무거운 칼일수록 크게)
            if (k == 0) HitFeel.SwingCamera(sweep, SwingWeight);
            if (hits > 0)
            {
                float w = SwingWeight * (k > 0 ? 0.8f : 1f);
                HitFeel.Impact(swingDir, w, hits);
                bool anyKill = false;
                int cuts = 0;
                foreach (var e in hitList)
                {
                    // 적 가슴 높이, 칼이 들어오는 쪽에서 불똥
                    Vector3 toMe = transform.position - e.Position; toMe.y = 0f;
                    Vector3 at = e.Position + Vector3.up * 1.05f + (toMe.sqrMagnitude > 0.01f ? toMe.normalized * 0.35f : Vector3.zero);
                    Vector3 sparkDir = cur.spin ? Vector3.Cross(Vector3.up, -toMe).normalized : swingDir;
                    HitFeel.Spark(at, sparkDir, PathColor, w, !e.Alive);
                    if (Path == SwordPath.Hwasan && cuts < 3) SwordFx.Petals(at, sparkDir, e.Alive ? 4 : 9, PathColor);
                    // 벤 자리: 칼날 면을 따라 적 몸을 가로지르는 짧고 하얀 칼자국
                    if (!cur.thrust && cuts++ < 4)
                    {
                        Vector3 toE = -toMe.normalized;
                        float cutRoll = cur.spin ? SlashEffect.RollFor(toE, sparkDir) : roll;
                        SlashEffect.Spawn(e.Position + Vector3.up * 1.0f - toE * 0.55f, toE, 0.75f, 80f, CutColor, Glow, 0.09f, cutRoll, sparkDir);
                    }
                    anyKill |= !e.Alive;
                }
                if (anyKill) HitFeel.Kill();
                // 마무리 첫 타: 카메라가 앞으로 훅 들어갔다 빠진다 (느린 화면은 쓰지 않는다 — 사용자 요청)
                if (isLast && k == 0) HitFeel.CameraPunch(Path == SwordPath.Jongnam ? 0.55f : 0.35f);
            }
            SwingFx(k, range, arc, roll, sweep);

            // 매화낙영: 맞은 적을 확률로 한 번 더
            int petal = Level(SkillId.HwasanPetal);
            if (petal > 0)
                foreach (var e in hitList)
                    if (e.Alive && rng.NextDouble() < 0.15 * petal)
                    {
                        e.TakeDamage(dmg * 0.6f * Power, e.Position - transform.position, 1f);
                        SlashEffect.Spawn(e.Position + Vector3.up, swingDir, 1.1f, 70f, PetalColor, Glow, 0.14f);
                    }

            if (k > 0) return; // 이하 한 번 휘두를 때 한 번만

            // 검기 (공통 무공): Lv1~2 마무리 때, Lv3부터 모든 베기. Lv5 마무리 3줄기
            int qi = Level(SkillId.QiWave);
            if (qi > 0 && (isLast || qi >= 3))
            {
                int n = isLast && qi >= 5 ? 3 : 1;
                for (int i = 0; i < n; i++)
                    FireWave(Quaternion.Euler(0f, (i - (n - 1) * 0.5f) * 14f, 0f) * swingDir, isLast ? 1.35f : 1f);
            }
            // 종남 마무리 충격파
            if (isLast && Path == SwordPath.Jongnam)
            {
                int q = Level(SkillId.JongnamQuake);
                float r = range * 1.45f * (1f + 0.2f * q);
                Shockwave(transform.position, r, Damage * 0.9f * (1f + 0.3f * q), 9f);
            }
            // 무당 유수행운: 흐름이 가득 차면 베는 자리마다 물결
            int flowLv = Level(SkillId.MudangFlow);
            if (flowLv > 0 && Flow >= MaxFlow)
            {
                float r = range * 1.3f;
                HitArc(transform.position, swingDir, r, 360f, Damage * 0.4f * (1f + 0.2f * (flowLv - 1)), 2f, null);
                SlashEffect.Spawn(transform.position + Vector3.up * 0.3f, swingDir, r, 360f, PathColor, Glow, 0.28f);
            }
        }

        /// <summary>
        /// 문파마다 다른 검기: 화산 찌르기는 칼끝에서 곧게 뻗는 빛의 바늘(매화만개는 마지막에 매화가 핀다),
        /// 베기는 칼이 지나간 면에 그어지는 초승달 (무당은 넓고 오래, 종남은 두툼하게). 무당 마무리는 발밑에 태극.
        /// </summary>
        void SwingFx(int k, float range, float arc, float roll, Vector3 sweep)
        {
            Color col = PathColor;
            if (cur.thrust)
            {
                Vector3 d = swingDir;
                if (isLast && Path == SwordPath.Hwasan)
                {
                    var o = BloomStabs[Mathf.Clamp(k, 0, BloomStabs.Length - 1)];
                    d = Quaternion.AngleAxis(o.x, Vector3.up) * swingDir;
                    d = Quaternion.AngleAxis(-o.y, Vector3.Cross(Vector3.up, d)) * d;
                }
                Vector3 from = Chest + Vector3.up * 0.3f + swingDir * 0.45f;
                SwordFx.Stab(from, d, range * 1.05f, col, Glow);
                if (isLast && k == cur.hits - 1)
                {
                    SwordFx.Bloom(Chest + Vector3.up * 0.3f + swingDir * (range * 0.6f), swingDir, 1.1f, col, Glow);
                    SwordFx.Petals(Chest + swingDir * range * 0.6f, swingDir, 26, col);
                }
                return;
            }
            float thick = Path == SwordPath.Jongnam ? 1.5f : Path == SwordPath.Mudang ? 0.85f : Path == SwordPath.Hwasan ? 0.8f : 1f;
            float life = cur.spin ? 0.26f : Path == SwordPath.Mudang ? 0.24f : Path == SwordPath.Jongnam ? 0.2f : 0.15f;
            SlashEffect.Spawn(Chest + Vector3.up * (k * 0.15f), swingDir, range, arc, col, Glow, life,
                              Mathf.Clamp(roll, -55f, 55f), sweep, thick); // 큰 초승달은 너무 세우면 땅에 묻힌다
            if (Path == SwordPath.Mudang && isLast && k == 0)
                SwordFx.Taiji(transform.position, range * 1.1f, col, Glow);
        }

        void Shockwave(Vector3 at, float radius, float damage, float knockback)
        {
            SwordFx.GroundRing(at, radius, PathColor, Glow);
            int n = HitArc(at, transform.forward, radius, 360f, damage, knockback, null);
            if (n > 0) HitFeel.Impact(transform.forward, 1.5f, n);
            HitFeel.Shake(0.35f, Vector3.down * 0.12f); // 땅이 울린다
            LastPlungeHits = n;
        }

        /// <summary>radius 안의 적을 플레이어 쪽으로 끌어당긴다 (끌린 수를 돌려준다)</summary>
        int Pull(float radius, float damage, float strength)
        {
            int n = 0;
            Snapshot();
            foreach (var e in scratch)
            {
                Vector3 d = transform.position - e.Position;
                if (Mathf.Abs(d.y) > 2.5f) continue;
                d.y = 0f;
                float dist = d.magnitude;
                if (dist > radius || dist < 1.2f) continue;
                e.TakeDamage(damage * Power, d, strength);
                n++;
            }
            return n;
        }

        // ------------------------------------------------------------------ 암향표 (돌진 경로 베기)
        void UpdateLunge(float dt)
        {
            if (lungeTimer <= 0f) return;
            lungeTimer -= dt;
            int lv = Level(SkillId.HwasanStep);
            float dmg = Damage * 1.2f * (1f + 0.2f * (lv - 1));
            SegmentHit(lastPos, transform.position, 1.5f, dmg, lungeHits);
        }

        // ------------------------------------------------------------------ 낙화검 / 파천추 착지
        void OnLanded(PlayerMotor.LandingInfo info)
        {
            if (plunging)
            {
                plunging = false;
                int lv = Level(SkillId.JongnamPlunge);
                Shockwave(info.position, 3.6f * (1f + 0.2f * (lv - 1)) * Area, Damage * 2f * (1f + 0.2f * (lv - 1)), 10f);
                Swung?.Invoke(Path == SwordPath.Jongnam ? "Atk_J3" : "Atk_B3", 0.3f, 0.05f);
            }
            if (!info.enhanced || Level(SkillId.FallingFlower) <= 0) return;
            LastBurstHits = HitArc(info.position, transform.forward, BurstRadius, 360f, BurstDamage, BurstKnockback, null);
            SwordFx.GroundRing(info.position, BurstRadius, BurstColor, Glow);
            BurstCount++;
            Swung?.Invoke(Path == SwordPath.Jongnam ? "Atk_J3" : "Atk_B3", 0.35f, 0.05f);
        }

        // ------------------------------------------------------------------ 비연섬
        void UpdateDashSlash()
        {
            int lv = Level(SkillId.SwallowDash);
            if (motor.DashCount != lastDashCount) { lastDashCount = motor.DashCount; dashHits.Clear(); }
            if (lv <= 0 || !motor.IsDashing) return;
            float width = 1.4f + 0.2f * (lv - 1);
            float dmg = Damage * (1.1f + 0.5f * (lv - 1));
            if (SegmentHit(lastPos, transform.position, width, dmg, dashHits) > 0 && Time.frameCount % 3 == 0)
                SlashEffect.Spawn(Chest, transform.position - lastPos, width * 1.4f, 70f, PathColor, Glow, 0.15f);
        }

        int SegmentHit(Vector3 a, Vector3 b, float width, float dmg, HashSet<Enemy> done)
        {
            int n = 0;
            Snapshot();
            foreach (var e in scratch)
            {
                if (done.Contains(e)) continue;
                Vector3 p = e.Position;
                if (Mathf.Abs(p.y - b.y) > 2.2f) continue;
                if (DistanceToSegmentXZ(p, a, b) > width) continue;
                done.Add(e);
                e.TakeDamage(dmg * Power, p - b, 5f);
                n++;
            }
            return n;
        }

        // ------------------------------------------------------------------ 검기 (날아가는 초승달)
        class Wave { public Transform t; public Vector3 dir; public float life, damage, halfWidth; public int pierce; public HashSet<Enemy> hit = new HashSet<Enemy>(); }
        readonly List<Wave> waves = new List<Wave>();
        readonly Stack<Transform> wavePool = new Stack<Transform>();

        void FireWave(Vector3 dir, float size)
        {
            int lv = Level(SkillId.QiWave);
            size *= Area;
            Transform t = wavePool.Count > 0 ? wavePool.Pop() : MakeWave();
            t.gameObject.SetActive(true);
            t.localScale = Vector3.one * size;
            t.SetPositionAndRotation(Chest, Quaternion.LookRotation(dir));
            WavesFired++;
            waves.Add(new Wave
            {
                t = t, dir = dir, life = settings.qiWaveRange / settings.qiWaveSpeed, halfWidth = 0.95f * size,
                pierce = 2 + lv, damage = Damage * settings.qiWaveDamage * (1f + 0.25f * (lv - 1)),
            });
        }

        void UpdateWaves(float dt)
        {
            if (waves.Count == 0) return;
            Snapshot();
            for (int i = waves.Count - 1; i >= 0; i--)
            {
                var w = waves[i];
                w.life -= dt;
                w.t.position += w.dir * settings.qiWaveSpeed * dt;
                Vector3 right = new Vector3(w.dir.z, 0f, -w.dir.x);
                foreach (var e in scratch)
                {
                    if (w.pierce <= 0) break;
                    if (w.hit.Contains(e) || !e.Alive) continue;
                    Vector3 d = e.Position + Vector3.up * 0.9f - w.t.position;
                    if (Mathf.Abs(d.y) > 1.6f) continue;
                    if (Mathf.Abs(Vector3.Dot(d, w.dir)) > 0.9f || Mathf.Abs(Vector3.Dot(d, right)) > w.halfWidth + 0.3f) continue;
                    w.hit.Add(e);
                    e.TakeDamage(w.damage * Power, w.dir, 3f);
                    w.pierce--;
                }
                if (w.life <= 0f || w.pierce <= 0)
                {
                    w.t.gameObject.SetActive(false);
                    wavePool.Push(w.t);
                    waves.RemoveAt(i);
                }
            }
        }

        Transform MakeWave()
        {
            // 날아가는 검기: 문파 색 초승달 (가운데가 두툼하고 양 끝이 뾰족) + 지나간 자리에 옅게 남는 꼬리
            var go = new GameObject("QiWave");
            go.layer = GameLayers.Player;
            go.AddComponent<MeshFilter>().sharedMesh = SlashEffect.CrescentMesh(1f, 110f, PathColor);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = Glow;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var trail = go.AddComponent<TrailRenderer>();
            trail.sharedMaterial = Glow;
            trail.time = 0.12f;
            trail.widthMultiplier = 0.9f;
            trail.widthCurve = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);
            Color c = PathColor;
            trail.startColor = new Color(c.r, c.g, c.b, 0.35f);
            trail.endColor = new Color(c.r, c.g, c.b, 0f);
            return go.transform;
        }

        // ------------------------------------------------------------------ 공통
        void Snapshot()
        {
            scratch.Clear();
            foreach (var e in Enemy.All) if (e.Alive) scratch.Add(e);
        }

        /// <summary>부채꼴(360이면 원) 안의 적에게 피해. 맞은 수를 돌려주고, list가 있으면 맞은 적을 담는다.</summary>
        public int HitArc(Vector3 origin, Vector3 dir, float radius, float arcDeg, float damage, float knockback, List<Enemy> list)
        {
            list?.Clear();
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) dir = transform.forward;
            dir.Normalize();
            float cosHalf = Mathf.Cos(arcDeg * 0.5f * Mathf.Deg2Rad);
            int hits = 0;
            Snapshot();
            foreach (var e in scratch)
            {
                Vector3 d = e.Position - origin;
                if (d.y < -2.5f || d.y > 2.5f) continue;
                d.y = 0f;
                float dist = d.magnitude;
                if (dist > radius + 0.35f) continue;
                if (arcDeg < 359f && dist > 0.5f && Vector3.Dot(d / dist, dir) < cosHalf) continue;
                e.TakeDamage(damage * Power, d, knockback);
                list?.Add(e);
                hits++;
            }
            return hits;
        }

        static float DistanceToSegmentXZ(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector2 P = new Vector2(p.x, p.z), A = new Vector2(a.x, a.z), B = new Vector2(b.x, b.z);
            Vector2 ab = B - A;
            float t = ab.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(P - A, ab) / ab.sqrMagnitude);
            return Vector2.Distance(P, A + ab * t);
        }

        // ------------------------------------------------------------------ 레벨업
        void OnLevelUp()
        {
            if (ChoosingSkill) return;
            RollChoices();
        }

        void RollChoices()
        {
            Choices = SkillBook.RollChoices(Levels, Path, settings.choicesPerLevel, rng);
            if (Choices.Count == 0)
            {
                // 모든 무공이 최고 레벨이면 체력 회복으로 대신
                experience.ConsumeLevelUp();
                health.Heal(30f);
                return;
            }
            GameUi.Modal = true;
            Time.timeScale = 0f;
        }

        public void Choose(int index)
        {
            if (!ChoosingSkill || index < 0 || index >= Choices.Count) return;
            Learn(Choices[index]);
            Choices = new List<SkillId>();
            experience.ConsumeLevelUp();
            if (experience.PendingLevelUps > 0) { RollChoices(); return; }
            GameUi.Modal = false;
            Time.timeScale = 1f;
        }

        public void Learn(SkillId id)
        {
            var def = SkillBook.Get(id);
            int lv = Mathf.Min(def.maxLevel, Levels[(int)id] + 1);
            Levels[(int)id] = lv;
            if (id == SkillId.IronBody) { health.AddMaxHp(20f); }
            ApplyPassives();
            SkillLearned?.Invoke(id, lv);
        }

        /// <summary>문파를 정한다 (판을 시작할 때). 연환 구성이 바뀌고 다른 문파 전용 무공은 지운다.</summary>
        public void SetPath(SwordPath p)
        {
            Path = p;
            swings = p switch
            {
                SwordPath.Hwasan => HwasanCombo,
                SwordPath.Jongnam => JongnamCombo,
                SwordPath.Mudang => MudangCombo,
                _ => BaseCombo,
            };
            foreach (var d in SkillBook.All)
                if (d.path != SwordPath.None && d.path != p) Levels[(int)d.id] = 0;
            ResetCombo();
        }

        void ApplyPassives()
        {
            int light = Level(SkillId.LightBody);
            motor.SpeedMultiplier = 1f + 0.07f * light;
            motor.BonusAirDashes = (light >= 3 ? 1 : 0) + (light >= 5 ? 1 : 0);
            health.Regen = 0.5f * Level(SkillId.IronBody);
            experience.MagnetMultiplier = 1f + 0.4f * Level(SkillId.QiMagnet);
        }
    }
}
