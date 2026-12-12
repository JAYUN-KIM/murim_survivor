using System;
using System.Collections.Generic;
using Murim.Movement;
using UnityEngine;

namespace Murim.Combat
{
    /// <summary>
    /// 검술: 좌클릭으로 휘두르는 연환(콤보). 누르고 있으면 계속 이어진다.
    /// 연환은 고른 문파의 '출전 검법'이 정한다 (문파마다 일반 검법 5개, 거점 스킬트리에서 배운다).
    /// 최종 비기를 배웠으면 연환의 마무리에서 발동하고, 재사용 대기 중에는 그 검법의 일반 마무리가 나간다.
    /// 판 안 레벨업은 능력치(신법·검속·기·경공)만 올리고, 무기 등급·기연·스킬트리가 위력을 더한다.
    /// 처음 검법은 수수하게, 배울수록 화려하게: 검기·꽃잎·태극 같은 연출은 검법 단계(Tier)에 따라 짙어진다.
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
        public Material Glow => glowMaterial != null ? glowMaterial : fxMaterial;
        public Material bladeMaterial;

        /// <summary>숨은 무공 효과 (기연·자동 점검이 켠다. 레벨업에는 나오지 않는다)</summary>
        public readonly int[] Levels = new int[SkillBook.All.Length];
        /// <summary>판 안 능력치 레벨 (신법·검속·기·경공)</summary>
        public readonly int[] RunLevels = new int[SkillBook.Stats.Length];
        public List<RunStat> Choices { get; private set; } = new List<RunStat>();
        public bool ChoosingSkill => Choices.Count > 0;
        /// <summary>이번 판의 문파 (판을 시작할 때 GameFlow가 정함)</summary>
        public SwordPath Path { get; private set; }
        /// <summary>출전 검법 (좌클릭 연환)</summary>
        public SwordArt Art { get; private set; } = SwordArts.Basic;
        /// <summary>배운 최종 비기 (없으면 null)</summary>
        public SwordArt Ultimate { get; private set; }
        public float UltimateCooldown { get; private set; }
        public bool UltimateReady => Ultimate != null && UltimateCooldown <= 0f;
        public int UltimateCount { get; private set; }
        /// <summary>들고 있는 무기 등급</summary>
        public Grade Weapon { get; private set; }
        /// <summary>기연 2칸</summary>
        public readonly Boon[] Boons = { Boon.None, Boon.None };
        public bool HasBoon(Boon b) => Boons[0] == b || Boons[1] == b;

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
        public int EchoCount { get; private set; }
        public int ParryCount { get; private set; }
        public int AirSlashCount { get; private set; }
        public int SlamCount { get; private set; }
        /// <summary>마지막으로 내디딘 베는 걸음 거리 (m, 자동 점검용)</summary>
        public float LastStepIn { get; private set; }
        /// <summary>지금 휘두르는 타 (1부터). 쉬는 중이면 0</summary>
        public int CurrentStep => swinging ? curIndex + 1 : 0;
        public int ComboLength => swings.Length;
        /// <summary>지금 휘두르는 타가 몇 번 맞히나 (동작 재생 빠르기를 맞출 때)</summary>
        public int CurrentHits => swinging ? cur.hits : 1;
        public bool IsSwinging => swinging;
        /// <summary>지금 휘두르는 동작 이름 (Atk_*)</summary>
        public string CurrentAnim => swinging ? cur.anim : null;
        /// <summary>무당 흐름: 끊지 않고 이어 벤 수 (속도·피해 +6%씩)</summary>
        public int Flow { get; private set; }
        public int MaxFlow => 5 + 2 * Level(SkillId.MudangFlow);
        /// <summary>회류반검: 감아내는 동안 (맞으면 받아넘긴다)</summary>
        public bool ParryActive => swinging && cur.parry && swingElapsed >= swingDuration * 0.15f && swingElapsed <= swingDuration * 0.7f;

        public event Action<RunStat, int> StatRaised;
        public event Action<string, Color> Announce;
        /// <summary>검을 휘두를 때 (동작 이름, 휘두르는 시간, 판정 시각 0~1). 애니메이션용</summary>
        public event Action<string, float, float> Swung;

        /// <summary>자동 점검용 입력 (눌림, 누르고 있음). null이면 마우스 왼쪽 버튼</summary>
        public Func<(bool pressed, bool held)> AttackInputOverride;

        // ------------------------------------------------------------------ 상태
        SwingDef[] swings = SwordArts.Basic.swings;
        bool Loops => Art.loops;

        bool swinging, isLast, queued, plunging, usingUltimate, airSlash, parried;
        int curIndex, nextIndex, hitsDone;
        float swingElapsed, swingDuration, comboTimer, lungeTimer, rangeBoost = 1f, lastDashEnd = -10f;
        Vector3 swingDir, lastPos;
        float aimTargetDist = float.PositiveInfinity;   // 조준한 적까지 거리 (없으면 무한)
        SwingDef cur;
        bool cursorWasLocked;
        Camera cam;
        int lastDashCount;
        bool wasDashing;
        readonly HashSet<Enemy> dashHits = new HashSet<Enemy>();
        readonly HashSet<Enemy> lungeHits = new HashSet<Enemy>();
        readonly List<Enemy> hitList = new List<Enemy>();
        readonly System.Random rng = new System.Random();
        readonly List<Enemy> scratch = new List<Enemy>();

        struct Echo { public float at; public Vector3 origin, dir; public float range, arc, damage, roll; public Vector3 sweep; }
        readonly List<Echo> echoes = new List<Echo>();

        static readonly Color BaseColor = new Color(0.85f, 0.92f, 1f, 0.9f);
        static readonly Color PetalColor = new Color(1f, 0.6f, 0.75f, 0.9f);
        static readonly Color BurstColor = new Color(1f, 0.8f, 0.35f, 0.95f);
        static readonly Color CutColor = new Color(1f, 0.97f, 0.92f, 1f);
        static readonly Color UltRed = new Color(1f, 0.25f, 0.32f, 0.95f);

        public Color PathColor
        {
            get
            {
                var s = SkillBook.Sect(Path);
                if (s == null) return BaseColor;
                var c = s.color; c.a = 0.9f;
                return c;
            }
        }

        /// <summary>검기 색: 문파 색에 무기 등급 색이 섞인다 (전설·신화는 확 바뀜)</summary>
        Color FxColor
        {
            get
            {
                Color c = usingUltimate && Path == SwordPath.Hwasan ? UltRed : PathColor;
                if (Weapon >= Grade.Legend) c = Color.Lerp(c, Gear.GradeColor(Weapon), Weapon == Grade.Myth ? 0.5f : 0.35f);
                c.a = 0.9f;
                return c;
            }
        }

        /// <summary>연출 단계: 입문 1 ~ 비기 6 (문파 없는 기본 검법은 3)</summary>
        public int Tier => usingUltimate ? 6 : Art.index <= 0 ? 3 : Art.index;
        /// <summary>연출 세기: 입문 0.6 → 다섯째 검법 1.0 → 비기 1.15</summary>
        float TierK => usingUltimate ? 1.15f : 0.5f + 0.1f * Tier;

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
            health.Incoming = FilterDamage;
        }

        void OnDisable()
        {
            motor.Landed -= OnLanded;
            motor.Respawned -= ResetCombo;
            experience.LevelUp -= OnLevelUp;
            if (health.Incoming == FilterDamage) health.Incoming = null;
        }

        /// <summary>연환을 1타부터 다시 (처음 위치로 돌아갈 때)</summary>
        public void ResetCombo()
        {
            swinging = queued = plunging = usingUltimate = airSlash = false;
            nextIndex = 0;
            comboTimer = 0f;
            lungeTimer = 0f;
            Flow = 0;
            echoes.Clear();
        }

        void Start()
        {
            cam = Camera.main;
            lastPos = transform.position;
            ApplyPassives();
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
                if (usingUltimate) w = 1.25f;
                if (Path == SwordPath.Jongnam) w *= 1.4f;
                else if (Path == SwordPath.Hwasan) w *= 0.85f;
                return w;
            }
        }

        public int Level(SkillId id) => Levels[(int)id];
        public int RunLevel(RunStat s) => RunLevels[(int)s];

        // ------------------------------------------------------------------ 수치
        /// <summary>위력 배율 (예전 기세 자리. 지금은 늘 1)</summary>
        public float Power => 1f;
        /// <summary>범위 배율: 판 안 '기' 능력치</summary>
        public float Area => 1f + 0.08f * RunLevel(RunStat.Qi);

        float FlowMul => 1f + 0.06f * Flow;
        /// <summary>휘두르는 속도 배율 (문파 × 검속 × 스킬트리 × 무당 흐름)</summary>
        public float SpeedMul => (Path == SwordPath.Hwasan ? 1.15f : Path == SwordPath.Jongnam ? 0.85f : 1f)
                                 * (1f + 0.07f * RunLevel(RunStat.SwordSpeed)) * (1f + 0.12f * Level(SkillId.SwordSpeed))
                                 * SkillTree.SwingSpeedMul * FlowMul;
        /// <summary>1타 피해 (문파 × 무기 등급 × 스킬트리 × 흐름)</summary>
        public float Damage => settings.slashDamage * (Path == SwordPath.Jongnam ? 1.6f : Path == SwordPath.Hwasan ? 0.9f : 1f)
                               * Gear.DamageMul[(int)Weapon] * SkillTree.DamageMul
                               * (1f + 0.2f * Level(SkillId.SwordPower)) * FlowMul;
        public float SlashRange => settings.slashRange * (Path == SwordPath.Jongnam ? 1.25f : 1f) * (1f + 0.12f * Level(SkillId.SwordReach)) * Area;
        float ArcBonus => 10f * Level(SkillId.SwordReach) + 6f * RunLevel(RunStat.Qi);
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

            if (UltimateCooldown > 0f) UltimateCooldown = Mathf.Max(0f, UltimateCooldown - dt);
            ReadInput(out bool pressed, out bool held);
            if (pressed) queued = true;
            UpdateCombo(dt, held);
            UpdateLunge(dt);
            UpdateDashSlash();
            UpdateWaves(dt);
            UpdateEchoes();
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
            if (queued || held)
            {
                // 낙화검: 공중에서 휘두르면 꽃잎을 떨구는 사선 베기 (착지하면 발밑 원형 검기)
                if (Art.airFinisher && motor.State == PlayerMotor.MoveState.Airborne && motor.HeightAboveGround() > 0.6f)
                {
                    airSlash = true;
                    AirSlashCount++;
                    StartSwing(swings.Length - 1, chained: false, air: true);
                    return;
                }
                StartSwing(nextIndex, chained: comboTimer > 0f);
            }
        }

        float HitTime(int k) => swingDuration * (cur.hitAt + cur.gap * k);

        void StartSwing(int index, bool chained, bool air = false)
        {
            if (index >= swings.Length) index = 0;
            // 무당 흐름: 끊기지 않고 이어 벨 때마다 +1
            if (Path == SwordPath.Mudang) Flow = chained ? Mathf.Min(MaxFlow, Flow + 1) : 0;
            curIndex = index;
            isLast = index == swings.Length - 1;
            nextIndex = isLast ? 0 : index + 1;
            // 최종 비기: 연환의 마무리에서 발동 (재사용 대기 중이면 일반 마무리)
            usingUltimate = isLast && !air && swings.Length > 1 && UltimateReady;
            if (usingUltimate)
            {
                cur = Ultimate.swings[0];
                UltimateCooldown = Ultimate.cooldown;
                UltimateCount++;
                Announce?.Invoke(Ultimate.name, FxColor);
            }
            else cur = swings[index];
            swingDuration = settings.swingTime * cur.time / SpeedMul;
            swingElapsed = 0f;
            hitsDone = 0;
            swinging = true;
            queued = false;
            rangeBoost = 1f;
            SwingCount++;

            swingDir = AimDirection(SlashRange * cur.range);
            motor.FaceAim(swingDir, swingDuration + 0.08f);
            // 암향잔매검: 공중 대시 직후 첫 찌르기는 대시 방향으로 길게 뻗는다
            if (Art.dashThrust && index == 0 && Time.time - lastDashEnd < 0.6f)
            {
                Vector3 v = motor.Velocity; v.y = 0f;
                if (v.sqrMagnitude > 1f) swingDir = v.normalized;
                motor.Lunge(swingDir, motor.settings.runSpeed * 1.5f);
                lungeTimer = 0.22f;
                lungeHits.Clear();
                rangeBoost = 1.6f;
                LungeCount++;
            }
            else StepIn();
            Swung?.Invoke(cur.anim, swingDuration, cur.hitAt);
            HitFeel.Swish(SwingWeight);
            if (trail != null)
            {
                Color tc = FxColor;
                tc.a *= Mathf.Lerp(0.55f, 1f, (TierK - 0.6f) / 0.55f);
                trail.color = tc;
            }
            if (cur.spin && visual != null)
            {
                // 비기는 모은 뒤 첫 베기가 지나고 나서 돈다 (천하삼십육검: 정면 베기 → 회전, 태극혜검: 작은 원 → 큰 원)
                bool late = cur.pattern == HitPattern.Heaven36 || cur.pattern == HitPattern.TaijiWisdom;
                if (late) visual.Spin(swingDuration * Mathf.Min(0.4f, cur.gap * 1.6f), swingDuration * cur.hitAt);
                else visual.Spin(swingDuration * 0.85f);
            }

            // 공중에서 휘두르면 땅으로 내리꽂힌다 (낙봉검, 숨은 효과 파천추)
            if (!plunging && (Art.airPlunge || Level(SkillId.JongnamPlunge) > 0) && motor.State == PlayerMotor.MoveState.Airborne
                && motor.HeightAboveGround() > 1.2f && motor.Plunge(28f))
            {
                plunging = true;
                PlungeCount++;
            }
            // 숨은 효과 암향표: 마무리 때 앞으로 돌진
            if (isLast && Level(SkillId.HwasanStep) > 0)
            {
                int lv = Level(SkillId.HwasanStep);
                motor.Lunge(swingDir, motor.settings.runSpeed * (1.7f + 0.2f * (lv - 1)));
                lungeTimer = 0.25f;
                lungeHits.Clear();
                LungeCount++;
            }
            // 숨은 효과 태극혜검(끌어들임)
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
            if (cur.thrust) d *= 1.15f;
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

        // ------------------------------------------------------------------ 한 번 맞히기
        /// <summary>k번째 판정의 모양 (여러 번 맞히는 비기는 맞힐 때마다 모양이 바뀐다)</summary>
        void Shape(int k, out float arc, out float range, out Vector3 dir, out bool thrust, out float dmgK)
        {
            arc = cur.spin ? 360f : cur.arc + ArcBonus;
            range = SlashRange * cur.range * rangeBoost;
            dir = swingDir;
            thrust = cur.thrust;
            dmgK = k > 0 ? 0.75f : 1f;
            switch (cur.pattern)
            {
                case HitPattern.Split:
                    dir = Quaternion.Euler(0f, k == 0 ? -32f : 32f, 0f) * swingDir;
                    arc = cur.arc + ArcBonus;
                    dmgK = 1f;
                    break;
                case HitPattern.Plum24:
                    if (k == 0) { thrust = true; arc = 35f; range *= 1.3f; }
                    else if (k == 1) { arc = 220f; range *= 0.85f; }
                    else { arc = cur.arc + ArcBonus; range *= 1.05f; }
                    dmgK = 1f;
                    break;
                case HitPattern.Heaven36:
                    if (k == 0) { arc = 70f; range *= 1.25f; }
                    else if (k == 1) { arc = 360f; range *= 0.95f; }
                    else { arc = 360f; range *= 1.45f; }
                    dmgK = 1f;
                    break;
                case HitPattern.TaijiWisdom:
                    arc = 360f;
                    if (k == 0) { range *= 0.75f; dmgK = 0.4f; }
                    else { range *= 1.1f; dmgK = 1f; }
                    break;
            }
        }

        void DoHit(int k)
        {
            Shape(k, out float arc, out float range, out Vector3 dir, out bool thrust, out float dmgK);
            float dmg = Damage * cur.damage * dmgK;
            if (parried && !cur.parry) { dmg *= 1.8f; }
            float kb = settings.slashKnockback * cur.knockback * KnockMul;

            // 태극혜검: 안쪽 원으로 먼저 주변 적을 끌어당긴다
            if (cur.pattern == HitPattern.TaijiWisdom && k == 0) LastPulled = Pull(range * 3.2f, dmg * 0.3f, 7f);

            int hits = HitArc(transform.position, dir, range, arc, dmg, kb, hitList, cur.side);
            LastSwingHits = hits;
            Vector3 sweep = BladeSweep();
            float roll = cur.spin ? 0f : SlashEffect.RollFor(dir, sweep);
            if (k == 0) HitFeel.SwingCamera(sweep, SwingWeight);
            if (hits > 0)
            {
                float w = SwingWeight * (k > 0 ? 0.8f : 1f);
                HitFeel.Impact(dir, w, hits);
                bool anyKill = false;
                int cuts = 0;
                foreach (var e in hitList)
                {
                    Vector3 toMe = transform.position - e.Position; toMe.y = 0f;
                    Vector3 at = e.Position + Vector3.up * 1.05f + (toMe.sqrMagnitude > 0.01f ? toMe.normalized * 0.35f : Vector3.zero);
                    Vector3 sparkDir = cur.spin ? Vector3.Cross(Vector3.up, -toMe).normalized : dir;
                    HitFeel.Spark(at, sparkDir, PathColor, w, !e.Alive);
                    // 에픽 이상 무기: 등급 색 불똥이 한 번 더 튄다
                    if (Weapon >= Grade.Epic && cuts < 3) HitFeel.Spark(at, sparkDir, Gear.GradeColor(Weapon), w * 0.6f, false);
                    if (Path == SwordPath.Hwasan && Tier >= 2 && cuts < 3) SwordFx.Petals(at, sparkDir, e.Alive ? 3 : 7, FxColor);
                    // 벤 자리: 칼날 면을 따라 적 몸을 가로지르는 짧고 하얀 칼자국
                    if (!thrust && cuts < 4)
                    {
                        Vector3 toE = -toMe.normalized;
                        float cutRoll = cur.spin ? SlashEffect.RollFor(toE, sparkDir) : roll;
                        SlashEffect.Spawn(e.Position + Vector3.up * 1.0f - toE * 0.55f, toE, 0.75f, 80f, CutColor, Glow, 0.09f, cutRoll, sparkDir);
                    }
                    cuts++;
                    anyKill |= !e.Alive;
                }
                if (anyKill) HitFeel.Kill();
                if (isLast && k == 0) HitFeel.CameraPunch(Path == SwordPath.Jongnam ? 0.55f : 0.35f);
                // 천년설삼: 벨 때마다 체력
                if (HasBoon(Boon.Seolsam)) health.Heal(0.8f * Mathf.Min(3, hits));
            }
            SwingFx(k, range, arc, dir, thrust, roll, sweep);

            // 암향잔매검: 지나간 선에 0.2초 뒤 잔검
            if (Art.echo && !usingUltimate)
                echoes.Add(new Echo { at = Time.time + 0.2f, origin = transform.position, dir = dir, range = range, arc = thrust ? 40f : arc, damage = dmg * 0.5f, roll = roll, sweep = sweep });

            // 숨은 효과 매화낙영: 맞은 적을 확률로 한 번 더
            int petal = Level(SkillId.HwasanPetal);
            if (petal > 0)
                foreach (var e in hitList)
                    if (e.Alive && rng.NextDouble() < 0.15 * petal)
                    {
                        e.TakeDamage(dmg * 0.6f * Power, e.Position - transform.position, 1f);
                        SlashEffect.Spawn(e.Position + Vector3.up, swingDir, 1.1f, 70f, PetalColor, Glow, 0.14f);
                    }

            // 내려찍기: 맞힌 자리(정면 앞)에 땅 충격파. 가까울수록 세다
            if (cur.slam && (cur.pattern != HitPattern.Heaven36 || k == 2))
            {
                Vector3 at = cur.pattern == HitPattern.Heaven36 ? transform.position : transform.position + swingDir * range * 0.55f;
                float r = cur.pattern == HitPattern.Heaven36 ? range * 1.2f : range * (Art.index >= 4 ? 1.05f : 0.75f);
                int q = Level(SkillId.JongnamQuake);
                r *= 1f + 0.2f * q;
                Shockwave(at, r, Damage * 0.9f * (1f + 0.3f * q) * (usingUltimate ? 1.6f : 1f), 9f, falloff: true);
                SlamCount++;
            }

            if (k > 0 && cur.pattern != HitPattern.None) { if (k == cur.hits - 1) parried = false; return; }
            if (k > 0) return; // 이하 한 번 휘두를 때 한 번만
            if (!cur.parry) parried = false;

            // 검기: 자하구결(기연)이면 마무리마다, 숨은 효과 검기는 Lv3부터 모든 베기
            int qi = Mathf.Max(Level(SkillId.QiWave), HasBoon(Boon.Jaha) ? 1 : 0);
            if (qi > 0 && (isLast || qi >= 3))
            {
                int n = isLast && qi >= 5 ? 3 : 1;
                for (int i = 0; i < n; i++)
                    FireWave(Quaternion.Euler(0f, (i - (n - 1) * 0.5f) * 14f, 0f) * swingDir, isLast ? 1.35f : 1f);
            }
            // 천강봉로검: 두 검흔을 따라 두 줄 충격파가 앞으로 뻗는다
            if (Art.vLines && isLast && !usingUltimate)
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 d = Quaternion.Euler(0f, s * 14f, 0f) * swingDir;
                    Vector3 a0 = transform.position + Quaternion.Euler(0f, s * 90f, 0f) * swingDir * 0.6f;
                    SegmentHit(a0, a0 + d * 7.5f * Area, 1.1f, Damage * 1.1f, new HashSet<Enemy>());
                    SwordFx.GroundStreak(a0, d, 7.5f * Area, FxColor, Glow, 2.2f, 0.5f);
                }
            // 무당 유수행운(숨은 효과): 흐름이 가득 차면 베는 자리마다 물결
            int flowLv = Level(SkillId.MudangFlow);
            if (flowLv > 0 && Flow >= MaxFlow)
            {
                float r = range * 1.3f;
                HitArc(transform.position, swingDir, r, 360f, Damage * 0.4f * (1f + 0.2f * (flowLv - 1)), 2f, null);
                SlashEffect.Spawn(transform.position + Vector3.up * 0.3f, swingDir, r, 360f, PathColor, Glow, 0.28f);
            }
        }

        /// <summary>
        /// 문파·검법 단계마다 다른 검기. 찌르기는 칼끝에서 곧게 뻗는 빛의 바늘, 베기는 칼이 지나간 면에 그어지는 초승달.
        /// 입문 검법은 옅고 가늘게, 배울수록 짙고 두툼하게, 비기는 문양(매화·검흔·태극)까지.
        /// </summary>
        void SwingFx(int k, float range, float arc, Vector3 dir, bool thrust, float roll, Vector3 sweep)
        {
            Color col = FxColor;
            float tk = TierK;
            Color soft = col; soft.a *= Mathf.Lerp(0.55f, 1f, (tk - 0.6f) / 0.55f);
            if (thrust)
            {
                Vector3 from = Chest + Vector3.up * 0.3f + dir * 0.45f;
                float len = range * 1.05f * (Art.index == 4 && Path == SwordPath.Mudang && isLast ? 1.6f : 1f);
                SwordFx.Stab(from, dir, len, soft, Glow, tk);
                // 매화삼릉검 마무리: 칼끝이 그린 삼각형이 정면에 한순간 빛난다
                if (Art.triangle && isLast && !usingUltimate)
                {
                    Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
                    Vector3 c = Chest + Vector3.up * 0.35f + dir * 1.3f;
                    Vector3 p0 = c + right * 0.75f - Vector3.up * 0.45f, p1 = c - right * 0.75f - Vector3.up * 0.45f, p2 = c + Vector3.up * 0.75f;
                    SwordFx.Stab(p0, p2 - p0, (p2 - p0).magnitude, col, Glow, 0.6f, 0.3f);
                    SwordFx.Stab(p2, p1 - p2, (p1 - p2).magnitude, col, Glow, 0.6f, 0.3f);
                    SwordFx.Stab(p1, p0 - p1, (p0 - p1).magnitude, col, Glow, 0.6f, 0.3f);
                }
                if (cur.pattern == HitPattern.Plum24 && k == 0) Plum24Fan(dir, range * 0.6f, col, 8);
                return;
            }
            float thick = Path == SwordPath.Jongnam ? 1.5f : Path == SwordPath.Mudang ? 0.85f : Path == SwordPath.Hwasan ? 0.8f : 1f;
            float life = cur.spin ? 0.26f : Path == SwordPath.Mudang ? 0.24f : Path == SwordPath.Jongnam ? 0.2f : 0.15f;
            if (cur.pattern == HitPattern.Heaven36 && k == 1) life = 0.3f;
            SlashEffect.Spawn(Chest + Vector3.up * (k * 0.15f), dir, range, arc, soft, Glow, life * Mathf.Lerp(0.8f, 1.15f, tk - 0.6f),
                              Mathf.Clamp(roll, -55f, 55f), sweep, thick * tk);
            switch (cur.pattern)
            {
                case HitPattern.Plum24:
                    if (k == 2)
                    {
                        Plum24Fan(dir, range, col, 16);   // 스물네 갈래 검영 (찌르기 8 + 개화 16)
                        SwordFx.Bloom(Chest + Vector3.up * 0.3f + dir * (range * 0.6f), dir, 1.6f, col, Glow);
                        SwordFx.Petals(Chest + dir * range * 0.5f, dir, 40, col);
                    }
                    break;
                case HitPattern.Heaven36:
                    if (k == 2)
                        for (int i = 0; i < 36; i++)   // 서른여섯 방위 검흔
                        {
                            Vector3 d = Quaternion.Euler(0f, i * 10f, 0f) * dir;
                            SwordFx.GroundStreak(transform.position + d * 0.8f, d, range * (i % 2 == 0 ? 1.35f : 1.0f), col, Glow, 1.2f, 0.7f);
                        }
                    break;
                case HitPattern.TaijiWisdom:
                    SwordFx.Taiji(transform.position, range * (k == 0 ? 0.9f : 1.4f), col, Glow);
                    break;
            }
            // 태극검 마무리: 발밑에 태극 (태극검 이상)
            if (Path == SwordPath.Mudang && isLast && k == 0 && !usingUltimate && Art.index >= 3 && cur.spin)
                SwordFx.Taiji(transform.position, range * 1.1f, col, Glow);
            // 천강봉로검 1·2타: 바닥에 V자를 이루는 검흔
            if (Art.vLines && !isLast)
            {
                Vector3 right = Vector3.Cross(Vector3.up, swingDir).normalized * (curIndex == 0 ? -1f : 1f);
                Vector3 a0 = transform.position + right * 1.6f + swingDir * 0.6f;
                Vector3 b0 = transform.position + swingDir * 2.6f;
                SwordFx.GroundStreak(a0, b0 - a0, (b0 - a0).magnitude + 0.3f, col, Glow, 1.6f, 1.2f);
            }
            // 받아넘긴 뒤의 되베기: 더 짙고 큰 검기
            if (parried && !cur.parry)
                SlashEffect.Spawn(Chest, dir, range * 1.2f, arc, Color.white, Glow, 0.25f, Mathf.Clamp(roll, -55f, 55f), sweep, 1.4f);
        }

        /// <summary>이십사수매화검법: 부채꼴로 피어나는 붉은 검영 n갈래</summary>
        void Plum24Fan(Vector3 dir, float range, Color col, int n)
        {
            for (int i = 0; i < n; i++)
            {
                float u = n == 1 ? 0.5f : i / (float)(n - 1);
                Vector3 d = Quaternion.Euler(0f, Mathf.Lerp(-75f, 75f, u), 0f) * dir;
                d = Quaternion.AngleAxis(-Mathf.Sin(u * Mathf.PI * 3f) * 10f, Vector3.Cross(Vector3.up, d)) * d;
                SwordFx.Stab(Chest + Vector3.up * 0.3f + d * 0.4f, d, range * UnityEngine.Random.Range(0.75f, 1.1f), col, Glow, 0.8f, 0.26f);
            }
        }

        void UpdateEchoes()
        {
            for (int i = echoes.Count - 1; i >= 0; i--)
            {
                var e = echoes[i];
                if (Time.time < e.at) continue;
                echoes.RemoveAt(i);
                HitArc(e.origin, e.dir, e.range, e.arc, e.damage, 1.5f, null);
                Color g = Color.Lerp(PathColor, Color.white, 0.5f); g.a = 0.5f;
                SlashEffect.Spawn(e.origin + Vector3.up * 0.95f, e.dir, e.range, e.arc, g, Glow, 0.14f, Mathf.Clamp(e.roll, -55f, 55f), e.sweep, 0.6f);
                EchoCount++;
            }
        }

        void Shockwave(Vector3 at, float radius, float damage, float knockback, bool falloff = false)
        {
            SwordFx.GroundRing(at, radius, FxColor, Glow);
            int n = HitArc(at, transform.forward, radius, 360f, damage, knockback, null, 0f, falloff);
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

        /// <summary>받아넘기기(회류반검 감아내기 중) · 금강부동 비급</summary>
        float FilterDamage(float dmg)
        {
            if (ParryActive)
            {
                dmg *= 0.5f;
                if (!parried) { ParryCount++; HitFeel.Spark(Chest + transform.forward * 0.5f, transform.forward, Color.white, 1.2f, false); }
                parried = true;
            }
            if (HasBoon(Boon.Geumgang)) dmg *= 0.7f;
            return dmg;
        }

        // ------------------------------------------------------------------ 돌진 (암향잔매검 대시 찌르기, 숨은 효과 암향표)
        void UpdateLunge(float dt)
        {
            if (lungeTimer <= 0f) return;
            lungeTimer -= dt;
            float dmg = Damage * 1.2f;
            SegmentHit(lastPos, transform.position, 1.5f, dmg, lungeHits);
        }

        // ------------------------------------------------------------------ 착지: 낙화검(벽을 탄 뒤 / 공중 사선 베기 뒤), 내려찍기
        void OnLanded(PlayerMotor.LandingInfo info)
        {
            if (plunging)
            {
                plunging = false;
                int lv = Mathf.Max(1, Level(SkillId.JongnamPlunge));
                Shockwave(info.position, 3.6f * (1f + 0.2f * (lv - 1)) * Area, Damage * 2f * (1f + 0.2f * (lv - 1)), 10f, falloff: true);
                Swung?.Invoke(Path == SwordPath.Jongnam ? "Atk_J3" : "Atk_B3", 0.3f, 0.05f);
            }
            if (airSlash)
            {
                // 낙화검: 공중에서 벤 뒤 첫 착지에 발밑으로 작은 원형 검기
                airSlash = false;
                float r = 2.6f * Area;
                LastBurstHits = HitArc(info.position, transform.forward, r, 360f, Damage * 1.3f, 5f, null);
                SwordFx.GroundRing(info.position, r, FxColor, Glow);
                SwordFx.Petals(info.position + Vector3.up * 0.4f, transform.forward, 18, FxColor);
                BurstCount++;
                return;
            }
            if (!info.enhanced || Level(SkillId.FallingFlower) <= 0) return;
            LastBurstHits = HitArc(info.position, transform.forward, BurstRadius, 360f, BurstDamage, BurstKnockback, null);
            SwordFx.GroundRing(info.position, BurstRadius, BurstColor, Glow);
            BurstCount++;
            Swung?.Invoke(Path == SwordPath.Jongnam ? "Atk_J3" : "Atk_B3", 0.35f, 0.05f);
        }

        // ------------------------------------------------------------------ 공중 대시 (숨은 효과 비연섬, 암향잔매검 대시 기억)
        void UpdateDashSlash()
        {
            int lv = Level(SkillId.SwallowDash);
            if (motor.DashCount != lastDashCount) { lastDashCount = motor.DashCount; dashHits.Clear(); }
            if (wasDashing && !motor.IsDashing) lastDashEnd = Time.time;
            wasDashing = motor.IsDashing;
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
            int lv = Mathf.Max(1, Level(SkillId.QiWave));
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
            var tr = go.AddComponent<TrailRenderer>();
            tr.sharedMaterial = Glow;
            tr.time = 0.12f;
            tr.widthMultiplier = 0.9f;
            tr.widthCurve = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);
            Color c = PathColor;
            tr.startColor = new Color(c.r, c.g, c.b, 0.35f);
            tr.endColor = new Color(c.r, c.g, c.b, 0f);
            return go.transform;
        }

        // ------------------------------------------------------------------ 공통
        void Snapshot()
        {
            scratch.Clear();
            foreach (var e in Enemy.All) if (e.Alive) scratch.Add(e);
        }

        /// <summary>
        /// 부채꼴(360이면 원) 안의 적에게 피해. 맞은 수를 돌려주고, list가 있으면 맞은 적을 담는다.
        /// side: 옆으로 밀어내는 정도 (0 = 칼 반대쪽으로, 1 = 정면 줄에서 좌우로 갈라냄). falloff: 가운데가 세고 바깥이 약함
        /// </summary>
        public int HitArc(Vector3 origin, Vector3 dir, float radius, float arcDeg, float damage, float knockback, List<Enemy> list,
                          float side = 0f, bool falloff = false)
        {
            list?.Clear();
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) dir = transform.forward;
            dir.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            float cosHalf = Mathf.Cos(arcDeg * 0.5f * Mathf.Deg2Rad);
            int hits = 0;
            Snapshot();
            foreach (var e in scratch)
            {
                Vector3 d = e.Position - origin;
                if (d.y < -2.5f || d.y > 2.5f) continue;
                d.y = 0f;
                float dist = d.magnitude;
                float reach = radius + (e.IsBoss ? 0.9f : 0.35f);
                if (dist > reach) continue;
                if (arcDeg < 359f && dist > 0.5f && Vector3.Dot(d / dist, dir) < cosHalf) continue;
                Vector3 push = d;
                if (side > 0f)
                {
                    Vector3 lateral = right * (Vector3.Dot(d, right) >= 0f ? 1f : -1f);
                    push = Vector3.Lerp(d.normalized, lateral, side);
                }
                float dm = falloff ? damage * Mathf.Lerp(1f, 0.4f, Mathf.Clamp01(dist / Mathf.Max(0.1f, radius))) : damage;
                e.TakeDamage(dm * Power, push, knockback);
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

        // ------------------------------------------------------------------ 레벨업 (능력치 넷)
        void OnLevelUp()
        {
            if (ChoosingSkill) return;
            RollChoices();
        }

        void RollChoices()
        {
            Choices = SkillBook.RollStats(RunLevels, settings.choicesPerLevel, rng);
            if (Choices.Count == 0)
            {
                // 모든 능력치가 최고 레벨이면 체력 회복으로 대신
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
            Raise(Choices[index]);
            Choices = new List<RunStat>();
            experience.ConsumeLevelUp();
            if (experience.PendingLevelUps > 0) { RollChoices(); return; }
            GameUi.Modal = false;
            Time.timeScale = 1f;
        }

        public void Raise(RunStat s)
        {
            var d = SkillBook.Stat(s);
            RunLevels[(int)s] = Mathf.Min(d.maxLevel, RunLevels[(int)s] + 1);
            ApplyPassives();
            StatRaised?.Invoke(s, RunLevels[(int)s]);
        }

        /// <summary>숨은 무공 효과를 한 단계 올린다 (자동 점검·디버그)</summary>
        public void Learn(SkillId id)
        {
            var def = SkillBook.Get(id);
            Levels[(int)id] = Mathf.Min(def.maxLevel, Levels[(int)id] + 1);
            ApplyPassives();
        }

        // ------------------------------------------------------------------ 문파·검법·장비
        /// <summary>문파를 정한다 (판을 시작할 때). 출전 검법과 배운 비기를 불러온다</summary>
        public void SetPath(SwordPath p)
        {
            Path = p;
            SetArt(p == SwordPath.None ? 0 : Progress.Equipped(p));
        }

        /// <summary>출전 검법을 바꾼다 (1~5). 비기는 배웠으면 저절로 마무리에 붙는다</summary>
        public void SetArt(int index)
        {
            Art = Path == SwordPath.None ? SwordArts.Basic : SwordArts.Get(Path, index);
            swings = Art.swings;
            Ultimate = Path != SwordPath.None && Progress.Knows(Path, 6) ? SwordArts.Get(Path, 6) : null;
            UltimateCooldown = 0f;
            ResetCombo();
        }

        /// <summary>비기를 쓸 수 있게 (자동 점검)</summary>
        public void DebugGrantUltimate(bool on)
        {
            Ultimate = on && Path != SwordPath.None ? SwordArts.Get(Path, 6) : null;
            UltimateCooldown = 0f;
        }

        public void SetWeapon(Grade g)
        {
            Weapon = g;
        }

        public void SetBoon(int slot, Boon b)
        {
            bool fresh = b == Boon.Gongcheong && !HasBoon(Boon.Gongcheong);
            Boons[slot] = b;
            ApplyPassives();
            if (fresh) health.HealFull();
        }

        /// <summary>판을 새로 시작할 때 판 안 능력치를 비운다</summary>
        public void ResetRun()
        {
            Array.Clear(RunLevels, 0, RunLevels.Length);
            Choices = new List<RunStat>();
            ApplyPassives();
        }

        public void ApplyPassives()
        {
            int light = Level(SkillId.LightBody);
            motor.SpeedMultiplier = (1f + 0.06f * RunLevel(RunStat.Move)) * (1f + 0.07f * light) * SkillTree.MoveMul
                                    * (HasBoon(Boon.Neunggong) ? 1.1f : 1f);
            motor.JumpMultiplier = 1f + 0.08f * RunLevel(RunStat.Lightness);
            motor.BonusAirDashes = (light >= 3 ? 1 : 0) + (light >= 5 ? 1 : 0) + (HasBoon(Boon.Neunggong) ? 1 : 0);
            health.Regen = 0.5f * Level(SkillId.IronBody) + (HasBoon(Boon.Taeeul) ? 1.5f : 0f);
            health.SetBonus(SkillTree.BonusHp + 20f * Level(SkillId.IronBody) + (HasBoon(Boon.Gongcheong) ? 60f : 0f));
            experience.MagnetMultiplier = (1f + 0.4f * Level(SkillId.QiMagnet)) * (HasBoon(Boon.Hyangnang) ? 2f : 1f) * (1f + 0.05f * RunLevel(RunStat.Qi));
        }
    }
}
