using System;
using UnityEngine;

namespace Murim.Movement
{
    /// <summary>한 프레임 입력. 키보드·마우스 또는 자동 테스트가 채운다.</summary>
    public struct MoveInputFrame
    {
        public Vector2 move;      // x=좌우, y=앞뒤 (카메라 기준)
        public bool jumpPressed;
        public bool jumpHeld;
        public bool dashPressed;
        public bool sprint;           // Shift를 누르고 있음 = 전력질주 (아니면 걷기)
        public bool qinggongPressed;  // Ctrl+스페이스 = 경공 도약
    }

    /// <summary>
    /// 경공 이동: 달리기, 점프, 공중 대시, 벽타기, 턱 넘기/담 뛰어넘기, 벽 점프.
    /// CharacterController 기반이며 transform.position은 발 위치다.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [DefaultExecutionOrder(-10)]
    public class PlayerMotor : MonoBehaviour
    {
        public enum MoveState { Grounded, Airborne, Dash, WallClimb, Mantle }

        public struct LandingInfo
        {
            public Vector3 position;
            public float fallHeight;
            public float airTime;
            public bool enhanced;        // 벽을 탄 뒤의 착지 → 2주차에 '첫 검기 확산' 조건
            public bool dashedSinceWall; // 벽 → 대시 → 착지 연계
            public bool qinggong;        // 경공 도약 뒤 천천히 내려와 착지
        }

        public MovementSettings settings;
        public Transform cameraTransform;

        /// <summary>자동 테스트 등이 입력을 대신 넣을 때 사용. null이면 키보드·마우스.</summary>
        public Func<MoveInputFrame> InputOverride;

        public MoveState State { get; private set; } = MoveState.Airborne;
        public Vector3 Velocity => velocity;
        public float HorizontalSpeed => Flat(velocity).magnitude;
        public int AirDashesLeft => airDashesLeft;
        public bool IsDashing => State == MoveState.Dash;
        public bool IsVaulting => vaultTimer > 0f;
        /// <summary>지금 달리기 최고 속도 (무공·기세 배율 포함)</summary>
        public float CurrentRunSpeed => RunSpeed;
        /// <summary>과속 포함 최고 속도 한계</summary>
        public float MaxSpeed => RunSpeed * settings.maxSpeedMultiplier;
        public int ChainJumpCount { get; private set; }
        /// <summary>Ctrl+스페이스를 눌러 경공 도약 준비 동작 중</summary>
        public bool InJumpSquat => squatTimer > 0f;
        /// <summary>경공 도약(Ctrl+스페이스) 횟수 (자동 점검용)</summary>
        public int SquatJumpCount { get; private set; }
        /// <summary>지금(또는 마지막) 도약 준비 시간 (초)</summary>
        public float SquatDuration { get; private set; }
        /// <summary>경공 도약으로 높이 솟는 중 (꼭대기에서 잠깐 머문다)</summary>
        public bool InQinggong => qinggong && State == MoveState.Airborne;
        /// <summary>높은 곳(주인공 키의 4배 이상)에서 천천히 내려오는 중</summary>
        public bool InGlide => gliding && State == MoveState.Airborne && velocity.y <= 0f;
        public bool InQinggongFloat => InGlide;
        /// <summary>벽을 타고 내려가는 중</summary>
        public bool IsWallSliding => State == MoveState.WallClimb && climbVy < -0.5f;
        /// <summary>벽에 붙어 버티는 중 (오르지도 내려가지도 않음)</summary>
        public bool IsClinging => State == MoveState.WallClimb && Mathf.Abs(climbVy) <= 0.5f;
        public float ClimbBudget01 => 1f;   // 벽은 높이 제한이 없다
        /// <summary>Shift 전력질주 중 (아니면 걷기)</summary>
        public bool Sprinting => input.sprint;
        public float WalkSpeed => settings.walkSpeed * SpeedMultiplier;
        public int DoubleJumpCount { get; private set; }
        public int DoubleJumpsLeft => doubleJumpsLeft;
        public LandingInfo LastLanding { get; private set; }
        public int WallClimbCount { get; private set; }
        public int DashCount { get; private set; }
        public int EnhancedLandingCount { get; private set; }
        public int ComboCount { get; private set; }

        /// <summary>무공(능공허도 등)이 주는 이동 속도 배율.</summary>
        public float SpeedMultiplier { get; set; } = 1f;
        /// <summary>무공이 주는 추가 공중 대시 횟수.</summary>
        public int BonusAirDashes { get; set; }
        /// <summary>점프·더블 점프·경공 도약 높이 배율 (판 안 '경공' 능력치)</summary>
        public float JumpMultiplier { get; set; } = 1f;
        int MaxAirDashes => settings.airDashCount + BonusAirDashes;
        float RunSpeed => settings.runSpeed * SpeedMultiplier;

        public event Action<LandingInfo> Landed;
        public event Action<MoveState, MoveState> StateChanged;
        /// <summary>착지 순간 점프로 속도를 이어 감 (기세·스타일 판정용)</summary>
        public event Action ChainJumped;
        /// <summary>Ctrl+스페이스로 웅크리기 시작 (애니메이션이 경공 도약을 튼다)</summary>
        public event Action JumpSquatStarted;
        /// <summary>공중에서 한 번 더 뜀 (애니메이션이 덤블링을 튼다)</summary>
        public event Action DoubleJumped;
        public event Action Respawned;

        const float WallNormalMaxY = 0.35f;
        const int Mask = GameLayers.World; // 플레이어(Ignore Raycast)와 적 제외

        CharacterController cc;
        Vector3 velocity;
        MoveInputFrame input;
        Vector3 moveDir;      // 카메라 기준 월드 입력 (길이 0~1)

        float qinggongBufferTimer, glideCheckTimer, climbVy;
        int doubleJumpsLeft;
        bool gliding;
        float jumpBufferTimer, dashBufferTimer, coyoteTimer, dashTimer, dashCooldownTimer, regrabTimer, groundWallTimer, vaultTimer;
        int airDashesLeft;
        Vector3 dashDir;
        bool jumpCutAllowed;
        float squatTimer, jumpCutGrace;
        bool qinggong;
        bool chainCarry;   // 연속 도약으로 얻은 속도: 착지할 때까지 공중에서 깎이지 않는다 (이어 뛸수록 쌓인다)

        Vector3 climbNormal, lastClimbNormal, lastWallPoint;

        Vector3 mantleFrom, mantleTo, mantleForward;
        float mantleT;
        bool mantleThenVault;

        float airStartTime, highestY;
        float lastLandTime = -999f, landSpeed;
        Vector3 aimDir;
        float aimTimer;
        // 검을 휘두를 때 내딛는 한 걸음 (StepIn)
        Vector3 stepDir;
        float stepDist, stepTime, stepTimer;
        float lastWallTime = -999f;
        bool dashedSinceWall;

        Vector3 spawnPosition;
        Quaternion spawnRotation;

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            spawnPosition = transform.position;
            spawnRotation = transform.rotation;
            airDashesLeft = MaxAirDashes;
            doubleJumpsLeft = settings.doubleJumpCount;
            BeginAir();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            ReadInput();
            TickTimers(dt);

            if (transform.position.y < FallLimit) { if (hasSafe) RecoverFall(); else Respawn(); return; }
            if (State == MoveState.Grounded)
            {
                safeTimer += dt;
                if (safeTimer > 0.35f) { lastSafe = transform.position; hasSafe = true; safeTimer = 0f; }
            }
            else safeTimer = 0f;

            switch (State)
            {
                case MoveState.Grounded: UpdateGrounded(dt); break;
                case MoveState.Airborne: UpdateAirborne(dt); break;
                case MoveState.Dash: UpdateDash(dt); break;
                case MoveState.WallClimb: UpdateClimb(dt); break;
                case MoveState.Mantle: UpdateMantle(dt); break;
            }

            if (State != MoveState.Grounded) highestY = Mathf.Max(highestY, transform.position.y);
        }

        // ------------------------------------------------------------------ 입력
        void ReadInput()
        {
            if (InputOverride != null) input = InputOverride();
            else if (GameUi.Modal) input = default;
            else
            {
                input.move = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
                bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                bool space = Input.GetKeyDown(KeyCode.Space);
                input.qinggongPressed = space && ctrl;   // Ctrl+스페이스 = 경공 도약
                input.jumpPressed = space && !ctrl;
                input.jumpHeld = Input.GetKey(KeyCode.Space);
                input.sprint = Input.GetKey(KeyCode.LeftShift);         // 누르고 있으면 전력질주
                input.dashPressed = Input.GetKeyDown(KeyCode.LeftShift); // 공중에서 누르면 대시. 우클릭은 궁극기·특수 기술용으로 비워 둔다
                if (Input.GetKeyDown(KeyCode.R)) Respawn();
            }

            Vector3 f = Vector3.forward, r = Vector3.right;
            if (cameraTransform != null)
            {
                f = Flat(cameraTransform.forward).normalized;
                r = Flat(cameraTransform.right).normalized;
            }
            moveDir = Vector3.ClampMagnitude(f * input.move.y + r * input.move.x, 1f);

            if (input.jumpPressed) jumpBufferTimer = settings.jumpBufferTime;
            if (input.qinggongPressed) qinggongBufferTimer = settings.jumpBufferTime;
            if (input.dashPressed && State != MoveState.Grounded) dashBufferTimer = 0.1f;   // 땅에서 Shift는 전력질주
        }

        void TickTimers(float dt)
        {
            jumpBufferTimer -= dt;
            qinggongBufferTimer -= dt;
            dashBufferTimer -= dt;
            coyoteTimer -= dt;
            dashCooldownTimer -= dt;
            regrabTimer -= dt;
            vaultTimer -= dt;
            aimTimer -= dt;
        }

        bool HasMoveInput => moveDir.sqrMagnitude > 0.04f;
        bool CanDash => airDashesLeft > 0 && dashCooldownTimer <= 0f;

        // ------------------------------------------------------------------ 지상
        void UpdateGrounded(float dt)
        {
            Vector3 hv = Flat(velocity);
            float speed = hv.magnitude;
            float targetSpeed = input.sprint ? RunSpeed : WalkSpeed;

            if (speed > RunSpeed && HasMoveInput)
            {
                // 과속(대시·연속 도약으로 얻은 속도)은 천천히 줄고, 방향은 부드럽게 꺾인다
                float newSpeed = Mathf.Max(RunSpeed, speed - settings.overspeedDecay * dt);
                hv = Vector3.RotateTowards(hv, moveDir.normalized * newSpeed, settings.overspeedTurnRate * Mathf.Deg2Rad * dt, 0f);
                hv = hv.normalized * newSpeed;
            }
            else
            {
                // 걷기 ↔ 전력질주: Shift를 떼면 걷는 속도로 부드럽게 줄어든다
                Vector3 target = moveDir * targetSpeed;
                float rate = HasMoveInput && speed <= targetSpeed + 0.1f ? settings.groundAcceleration : settings.groundDeceleration;
                hv = Vector3.MoveTowards(hv, target, rate * dt);
            }
            velocity = hv + Vector3.down * 2f;

            // Ctrl+스페이스 경공 도약: 아주 짧게 웅크렸다가 높이 박차 오른다
            if (squatTimer > 0f)
            {
                squatTimer -= dt;
                if (squatTimer <= 0f) { squatTimer = 0f; QinggongJump(); return; }
            }
            else if (qinggongBufferTimer > 0f)
            {
                qinggongBufferTimer = jumpBufferTimer = 0f;
                SquatDuration = settings.jumpSquatTime;
                if (SquatDuration <= 0f) { QinggongJump(); return; }
                squatTimer = SquatDuration;
                JumpSquatStarted?.Invoke();
            }
            // 스페이스: 바로 뛴다 (벽 쪽으로 뛰면 벽에 붙는다)
            else if (jumpBufferTimer > 0f)
            {
                if (HasMoveInput && FacingWall(moveDir, out RaycastHit jh)) { jumpBufferTimer = 0f; BeginAir(); StartClimb(jh.normal); return; }
                Jump();
                return;
            }

            if (dashBufferTimer > 0f && settings.allowGroundDash && CanDash) { BeginAir(); StartDash(); return; }

            // 벽 쪽으로 전력질주하면 그대로 벽을 달려 오른다 (걸어서 닿으면 멈춘다)
            if (settings.autoClimbFromGround && HasMoveInput && input.sprint && speed > WalkSpeed * 1.3f && FacingWall(moveDir, out RaycastHit wh))
            {
                groundWallTimer += dt;
                if (groundWallTimer >= settings.groundClimbDelay) { BeginAir(); StartClimb(wh.normal); return; }
            }
            else groundWallTimer = 0f;

            Face(hv, dt);
            cc.Move((velocity + StepVelocity(dt)) * dt);

            if (!cc.isGrounded)
            {
                if (squatTimer > 0f) { squatTimer = 0f; QinggongJump(); return; } // 웅크리다 발판을 벗어나면 그 자리에서 뛴다
                SetState(MoveState.Airborne);
                coyoteTimer = settings.coyoteTime;
                velocity.y = 0f;
                jumpCutAllowed = false;
                BeginAir();
            }
        }

        void Jump()
        {
            // 착지 순간 점프하면 연속 도약: 수평 속도를 살리고 조금 더 가속
            if (State == MoveState.Grounded && Time.time - lastLandTime <= settings.chainJumpWindow)
            {
                Vector3 hv = Flat(velocity);
                float baseSpeed = Mathf.Max(hv.magnitude, landSpeed);
                if (baseSpeed >= RunSpeed * 0.7f)
                {
                    Vector3 dir = HasMoveInput ? Vector3.Slerp(hv.normalized, moveDir.normalized, 0.35f).normalized : hv.normalized;
                    if (dir.sqrMagnitude < 0.01f) dir = Flat(transform.forward).normalized;
                    hv = dir * Mathf.Min(baseSpeed * settings.chainJumpBoost, MaxSpeed);
                    velocity.x = hv.x;
                    velocity.z = hv.z;
                    chainCarry = true;
                    ChainJumpCount++;
                    ChainJumped?.Invoke();
                }
            }
            // 스페이스 점프는 위로만 (수평 속도는 건드리지 않는다)
            Launch(settings.jumpHeight, false);
            jumpCutAllowed = true;
        }

        /// <summary>Ctrl+스페이스 경공 도약: 아주 높이 솟아 꼭대기에서 잠깐 머문다. 내려올 때는 높이에 따라 천천히</summary>
        void QinggongJump()
        {
            Launch(settings.qinggongJumpHeight, true);
            jumpCutAllowed = false;
            SquatJumpCount++;
        }

        void Launch(float height, bool isQinggong)
        {
            qinggong = isQinggong;
            gliding = false;
            glideCheckTimer = 0f;
            velocity.y = Mathf.Sqrt(2f * settings.gravity * height * JumpMultiplier);
            jumpBufferTimer = qinggongBufferTimer = 0f;
            coyoteTimer = 0f;
            jumpCutGrace = 0f;
            if (State == MoveState.Grounded) BeginAir();
            SetState(MoveState.Airborne);
        }

        /// <summary>더블 점프: 앞뒤로 밀지 않고 위로만 한 번 더 (덤블링 동작)</summary>
        void DoubleJump()
        {
            doubleJumpsLeft--;
            DoubleJumpCount++;
            qinggong = false;
            gliding = false;
            glideCheckTimer = 0f;
            velocity.y = Mathf.Sqrt(2f * settings.gravity * settings.doubleJumpHeight * JumpMultiplier);
            jumpBufferTimer = qinggongBufferTimer = 0f;
            jumpCutAllowed = false;
            DoubleJumped?.Invoke();
        }

        // ------------------------------------------------------------------ 공중
        void UpdateAirborne(float dt)
        {
            if (coyoteTimer > 0f && qinggongBufferTimer > 0f) QinggongJump();
            else if (jumpBufferTimer > 0f && coyoteTimer > 0f) Jump();
            else if ((jumpBufferTimer > 0f || qinggongBufferTimer > 0f) && doubleJumpsLeft > 0) DoubleJump();
            if (dashBufferTimer > 0f && CanDash) { StartDash(); return; }

            // 내려오기 시작할 때 발밑이 주인공 키의 4배보다 높으면 천천히 내려온다 (더 낮으면 그냥 떨어진다)
            if (!gliding && velocity.y <= 0f)
            {
                glideCheckTimer -= dt;
                if (glideCheckTimer <= 0f)
                {
                    glideCheckTimer = 0.1f;
                    if (HeightAboveGround() >= settings.glideMinHeight) gliding = true;
                }
            }

            Vector3 hv = Flat(velocity);
            if (HasMoveInput)
            {
                float speed = hv.magnitude;
                if (speed > RunSpeed)
                {
                    // 대시·벽점프로 얻은 과속은 유지하면서 방향만 조금 꺾는다
                    hv = Vector3.MoveTowards(hv, moveDir.normalized * speed, settings.airAcceleration * dt);
                    hv = Vector3.ClampMagnitude(hv, chainCarry ? Mathf.Min(speed, MaxSpeed) : Mathf.Max(RunSpeed, speed - settings.airDrag * dt));
                }
                // 걷다 뛰면 걷는 속도까지만, 전력질주 중이면 질주 속도까지 (공중에서 Shift를 떼도 갖고 있던 속도는 그대로)
                else hv = Vector3.MoveTowards(hv, moveDir * Mathf.Max(input.sprint ? RunSpeed : WalkSpeed, speed), settings.airAcceleration * dt);
            }
            else hv = Vector3.MoveTowards(hv, Vector3.zero, settings.airDrag * dt);
            velocity.x = hv.x;
            velocity.z = hv.z;
            ApplyGravity(dt);

            // 입력 방향에 벽이 있으면 붙는다
            if (regrabTimer <= 0f && HasMoveInput && FacingWall(moveDir, out RaycastHit wh)) { StartClimb(wh.normal); return; }

            Face(hv, dt);
            CollisionFlags flags = cc.Move(velocity * dt);
            if ((flags & CollisionFlags.Above) != 0 && velocity.y > 0f) velocity.y = 0f;
            if (cc.isGrounded && velocity.y <= 0f) Land();
        }

        void ApplyGravity(float dt)
        {
            float g = settings.gravity;
            float maxFall = settings.maxFallSpeed;
            bool cut = jumpCutAllowed && !input.jumpHeld && jumpCutGrace <= 0f;
            if (InQinggong && Mathf.Abs(velocity.y) < settings.qinggongApexSpeed) g *= settings.qinggongApexGravity; // 꼭대기에서 잠깐 떠 머문다
            else if (gliding && velocity.y <= 0f) { g *= settings.glideGravity; maxFall = settings.glideMaxFallSpeed; }
            else if (velocity.y < 0f) g *= settings.fallGravityMultiplier;
            else if (cut) g *= settings.jumpCutMultiplier;
            jumpCutGrace -= dt;
            // 빠르게 떨어지다 천천히 내려오기로 바뀌면 확 멈추지 않고 몇 분의 1초에 걸쳐 줄인다
            if (velocity.y < -maxFall) velocity.y = Mathf.MoveTowards(velocity.y, -maxFall, 25f * dt);
            else velocity.y = Mathf.Max(velocity.y - g * dt, -maxFall);
        }

        // ------------------------------------------------------------------ 대시
        void StartDash(Vector3? forcedDir = null)
        {
            chainCarry = false;
            gliding = false;
            glideCheckTimer = 0f;
            dashDir = forcedDir ?? (HasMoveInput ? moveDir.normalized : Flat(transform.forward).normalized);
            if (dashDir.sqrMagnitude < 0.01f) dashDir = transform.forward;
            dashTimer = settings.dashDuration;
            dashBufferTimer = 0f;
            airDashesLeft--;
            DashCount++;
            if (Time.time - lastWallTime <= settings.landingComboWindow) dashedSinceWall = true;
            jumpCutAllowed = false;
            transform.rotation = Quaternion.LookRotation(dashDir);
            SetState(MoveState.Dash);
        }

        void UpdateDash(float dt)
        {
            dashTimer -= dt;
            velocity = dashDir * settings.dashSpeed + Vector3.up * settings.dashUpward;
            CollisionFlags flags = cc.Move(velocity * dt);

            // 대시로 벽에 박으면 바로 벽타기
            if ((flags & CollisionFlags.Sides) != 0 && FacingWall(dashDir, out RaycastHit wh, 0.3f))
            {
                velocity = Vector3.zero;
                StartClimb(wh.normal);
                return;
            }

            if (dashTimer <= 0f)
            {
                velocity = dashDir * settings.dashExitSpeed;
                dashCooldownTimer = settings.dashCooldown;
                SetState(MoveState.Airborne);
            }
        }

        // ------------------------------------------------------------------ 벽타기
        void StartClimb(Vector3 wallNormal)
        {
            Vector3 n = Flat(wallNormal).normalized;
            lastClimbNormal = n;
            climbNormal = n;
            groundWallTimer = 0f;
            jumpCutAllowed = false;
            if (settings.refreshDashOnWall) airDashesLeft = MaxAirDashes;
            doubleJumpsLeft = settings.doubleJumpCount;
            gliding = false;
            MarkWall();
            WallClimbCount++;
            // 달려온 기세를 그대로 벽으로: 전력질주로 닿으면 그 힘으로 벽을 달려 오르고, 떨어지다 잡으면 조금 미끄러지다 멈춘다.
            // 몸은 한 번에 돌리지 않고 UpdateClimb에서 벽 쪽으로 돌아간다
            float run = State == MoveState.Grounded ? Mathf.Min(settings.climbSpeed, HorizontalSpeed * 0.75f) : 0f;
            climbVy = Mathf.Clamp(Mathf.Max(velocity.y, run), -settings.climbDownSpeed * 2.5f, settings.climbSpeed * 1.3f);
            velocity = Vector3.up * climbVy;
            SetState(MoveState.WallClimb);

            if (TryFindLedge(out Vector3 top)) StartMantle(top);
        }

        void UpdateClimb(float dt)
        {
            if (jumpBufferTimer > 0f) { WallJump(); return; }

            if (dashBufferTimer > 0f && CanDash)
            {
                Vector3 d = HasMoveInput && Vector3.Dot(moveDir, climbNormal) > -0.2f ? moveDir.normalized : climbNormal;
                regrabTimer = settings.regrabDelay;
                StartDash(d);
                return;
            }

            // 벽에 붙어 버틴다: W(벽 쪽)는 오르기, S(벽 반대쪽)는 내려가기, 손을 떼면 그 자리에 멈춘다. 높이 제한 없음
            float towardWall = HasMoveInput ? Vector3.Dot(moveDir.normalized, -climbNormal) : 0f;
            if ((towardWall > 0.3f || climbVy > 0.5f) && TryFindLedge(out Vector3 top)) { StartMantle(top); return; }

            float targetVy = towardWall > 0.3f ? settings.climbSpeed : towardWall < -0.3f ? -settings.climbDownSpeed : 0f;
            climbVy = Mathf.MoveTowards(climbVy, targetVy, settings.climbAcceleration * dt);

            Vector3 lateral = Vector3.ProjectOnPlane(moveDir, climbNormal);
            lateral.y = 0f;
            velocity = Vector3.up * climbVy + lateral * settings.climbLateralSpeed;

            CollisionFlags flags = cc.Move((velocity - climbNormal * 3f) * dt);
            if ((flags & CollisionFlags.Above) != 0) climbVy = Mathf.Min(climbVy, 0f);

            if (!ProbeWall(-climbNormal, out RaycastHit hit))
            {
                // 벽 끝 또는 모서리: 살짝 앞으로 튕겨 나간다
                velocity = -climbNormal * 3f + Vector3.up * Mathf.Max(climbVy, 0f);
                regrabTimer = 0.15f;
                SetState(MoveState.Airborne);
                return;
            }
            climbNormal = Flat(hit.normal).normalized;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(-climbNormal), settings.climbTurnSpeed * dt);

            if (cc.isGrounded && climbVy <= 0f && towardWall <= 0.3f) Land();
        }

        void WallJump()
        {
            Vector3 n = climbNormal;
            Vector3 steer = moveDir;
            if (Vector3.Dot(steer, n) < 0f) steer = Vector3.ProjectOnPlane(steer, n);
            Vector3 hv = n * settings.wallJumpAwaySpeed + steer * settings.wallJumpInputInfluence;
            velocity = hv + Vector3.up * settings.wallJumpUpSpeed;
            jumpBufferTimer = 0f;
            regrabTimer = settings.regrabDelay;
            jumpCutAllowed = false;
            MarkWall();
            transform.rotation = Quaternion.LookRotation(Flat(hv).normalized);
            SetState(MoveState.Airborne);
        }

        // ------------------------------------------------------------------ 턱 넘기 / 뛰어넘기
        void StartMantle(Vector3 top)
        {
            mantleFrom = transform.position;
            mantleTo = top + Vector3.up * 0.02f;
            mantleForward = -climbNormal;
            mantleT = 0f;
            bool holdingForward = HasMoveInput && Vector3.Dot(moveDir.normalized, mantleForward) > 0.3f;
            mantleThenVault = settings.vaultEnabled && holdingForward && IsThinWall(top, mantleForward);
            velocity = Vector3.zero;
            cc.enabled = false;
            MarkWall();
            SetState(MoveState.Mantle);
        }

        void UpdateMantle(float dt)
        {
            mantleT += dt / Mathf.Max(0.01f, settings.mantleDuration);
            float t = Mathf.Clamp01(mantleT);
            float up = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * 1.6f));
            float fwd = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.3f) / 0.7f));
            transform.position = new Vector3(
                Mathf.Lerp(mantleFrom.x, mantleTo.x, fwd),
                Mathf.Lerp(mantleFrom.y, mantleTo.y, up),
                Mathf.Lerp(mantleFrom.z, mantleTo.z, fwd));
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(mantleForward), settings.turnSpeed * dt);

            if (t < 1f) return;

            cc.enabled = true;
            if (mantleThenVault || jumpBufferTimer > 0f)
            {
                // 담 위에서 멈추지 않고 반대편으로 뛰어넘는다
                velocity = mantleForward * settings.vaultForwardSpeed + Vector3.up * settings.vaultUpSpeed;
                vaultTimer = 0.45f;
                jumpBufferTimer = 0f;
                jumpCutAllowed = false;
                regrabTimer = settings.regrabDelay;
                MarkWall();
                SetState(MoveState.Airborne);
            }
            else
            {
                velocity = mantleForward * settings.mantleExitSpeed;
                ResetAirResources();
                SetState(MoveState.Grounded);
            }
        }

        bool IsThinWall(Vector3 top, Vector3 fwd)
        {
            Vector3 chest = top + Vector3.up * 0.5f;
            if (Physics.Raycast(chest, fwd, settings.vaultMaxThickness, Mask, QueryTriggerInteraction.Ignore)) return false;
            Vector3 far = chest + fwd * settings.vaultMaxThickness;
            return !Physics.Raycast(far, Vector3.down, 1.6f, Mask, QueryTriggerInteraction.Ignore);
        }

        // ------------------------------------------------------------------ 착지
        void Land()
        {
            float fall = highestY - transform.position.y;
            bool wallRecent = Time.time - lastWallTime <= settings.landingComboWindow;
            var info = new LandingInfo
            {
                position = transform.position,
                fallHeight = fall,
                airTime = Time.time - airStartTime,
                enhanced = wallRecent && fall >= settings.enhancedLandingMinFall,
                dashedSinceWall = wallRecent && dashedSinceWall,
                qinggong = qinggong || gliding,
            };
            if (info.enhanced)
            {
                EnhancedLandingCount++;
                if (info.dashedSinceWall) ComboCount++;
                lastWallTime = -999f; // 착지 강화는 한 번 쓰면 소모
            }
            LastLanding = info;
            lastLandTime = Time.time;
            chainCarry = false;
            landSpeed = Flat(velocity).magnitude;

            ResetAirResources();
            velocity.y = -2f;
            SetState(MoveState.Grounded);
            Landed?.Invoke(info);
        }

        void ResetAirResources()
        {
            airDashesLeft = MaxAirDashes;
            doubleJumpsLeft = settings.doubleJumpCount;
            gliding = false;
            jumpCutAllowed = false;
            vaultTimer = 0f;
            dashedSinceWall = false;
        }

        void BeginAir()
        {
            airStartTime = Time.time;
            highestY = transform.position.y;
        }

        void MarkWall()
        {
            lastWallTime = Time.time;
            dashedSinceWall = false;
        }

        // ------------------------------------------------------------------ 감지
        bool FacingWall(Vector3 dir, out RaycastHit hit, float minDot = -1f)
        {
            if (minDot < 0f) minDot = settings.climbEnterDot;
            if (!ProbeWall(dir, out hit)) return false;
            return Vector3.Dot(Flat(dir).normalized, -Flat(hit.normal).normalized) >= minDot;
        }

        static readonly float[] ProbeHeights = { 1.1f, 0.5f, 1.6f };

        bool ProbeWall(Vector3 dir, out RaycastHit hit)
        {
            hit = default;
            dir = Flat(dir);
            if (dir.sqrMagnitude < 1e-4f) return false;
            dir.Normalize();
            float dist = cc.radius + settings.wallCheckDistance;
            foreach (float h in ProbeHeights)
            {
                Vector3 o = transform.position + Vector3.up * h;
                if (Physics.Raycast(o, dir, out hit, dist, Mask, QueryTriggerInteraction.Ignore) && Mathf.Abs(hit.normal.y) < WallNormalMaxY)
                {
                    lastWallPoint = hit.point;
                    return true;
                }
            }
            return false;
        }

        bool TryFindLedge(out Vector3 top)
        {
            top = default;
            Vector3 fwd = -climbNormal;
            if (!ProbeWall(fwd, out RaycastHit wallHit)) wallHit.point = lastWallPoint;

            Vector3 column = new Vector3(wallHit.point.x, transform.position.y, wallHit.point.z) + fwd * settings.ledgeForwardProbe;
            Vector3 tangent = Vector3.Cross(Vector3.up, fwd);
            // 정면 자리가 기둥 등에 막히면 옆으로 조금 비켜서 올라선다
            foreach (float off in LedgeSideOffsets)
                if (LedgeAt(column + tangent * off, out top)) return true;
            return false;
        }

        static readonly float[] LedgeSideOffsets = { 0f, 0.35f, -0.35f, 0.7f, -0.7f };

        bool LedgeAt(Vector3 column, out Vector3 top)
        {
            top = default;
            Vector3 origin = column + Vector3.up * settings.ledgeReachHeight;
            if (Physics.CheckSphere(origin, 0.05f, Mask, QueryTriggerInteraction.Ignore)) return false; // 손 닿는 높이보다 벽이 높다

            float maxDown = settings.ledgeReachHeight - 0.3f;
            if (!Physics.SphereCast(origin, 0.1f, Vector3.down, out RaycastHit hit, maxDown, Mask, QueryTriggerInteraction.Ignore)) return false;
            if (hit.normal.y < 0.7f) return false;

            top = new Vector3(column.x, hit.point.y, column.z);
            float r = cc.radius * 0.9f;
            Vector3 p1 = top + Vector3.up * (cc.radius + 0.06f);
            Vector3 p2 = top + Vector3.up * (cc.height - cc.radius);
            return !Physics.CheckCapsule(p1, p2, r, Mask, QueryTriggerInteraction.Ignore);
        }

        // ------------------------------------------------------------------ 기타
        void Face(Vector3 hv, float dt)
        {
            // 검을 휘두르는 동안은 이동 방향 대신 공격 방향을 본다
            if (aimTimer > 0f)
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(aimDir), 1500f * dt);
                return;
            }
            if (hv.sqrMagnitude < 0.25f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(hv), settings.turnSpeed * dt);
        }

        void SetState(MoveState next)
        {
            if (next == State) return;
            if (State == MoveState.Grounded) { squatTimer = 0f; stepTimer = 0f; } // 대시·벽타기로 땅을 떠나면 도약 준비·베는 걸음은 취소
            if (next != MoveState.Airborne) { qinggong = false; gliding = false; }  // 착지·대시·벽타기·턱 오르기로 경공 도약·천천히 내려오기는 끝
            if (next != MoveState.Airborne) chainCarry = false; // 연속 도약으로 얻은 속도 유지도 공중에서만
            MoveState prev = State;
            State = next;
            StateChanged?.Invoke(prev, next);
        }

        /// <summary>이보다 낮게 떨어지면(벼랑·계곡) 마지막으로 딛고 선 곳으로 돌아온다</summary>
        public float FallLimit = -30f;
        public event Action FellOff;
        Vector3 lastSafe;
        bool hasSafe;
        float safeTimer;

        /// <summary>단계 맵 출발 자리로 옮기고, 그 자리를 되살아날 곳으로 삼는다</summary>
        public void Place(Vector3 pos, Quaternion rot)
        {
            spawnPosition = pos;
            spawnRotation = rot;
            hasSafe = false;
            Respawn();
        }

        void RecoverFall()
        {
            cc.enabled = false;
            transform.position = lastSafe + Vector3.up * 0.4f;
            cc.enabled = true;
            velocity = Vector3.zero;
            ResetAirResources();
            qinggong = false;
            BeginAir();
            SetState(MoveState.Airborne);
            FellOff?.Invoke();
        }

        public void Respawn()
        {
            cc.enabled = false;
            transform.SetPositionAndRotation(spawnPosition, spawnRotation);
            cc.enabled = true;
            velocity = Vector3.zero;
            ResetAirResources();
            lastWallTime = -999f;
            qinggong = false;
            BeginAir();
            SetState(MoveState.Airborne);
            Respawned?.Invoke();
        }

        // ------------------------------------------------------------------ 검술이 부르는 이동
        /// <summary>seconds 동안 dir 쪽을 본다 (지상·공중일 때만. 벽타기·대시·턱 오르기는 그대로)</summary>
        public void FaceAim(Vector3 dir, float seconds)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) return;
            aimDir = dir.normalized;
            aimTimer = seconds;
            // 바로 돌려 세우지 않고 Face()가 아주 빠르게 돌린다 (준비 동작 동안 몸을 틀며 돌아선다)
        }

        /// <summary>베는 걸음: time초 동안 dir 쪽으로 distance만큼 내딛는다. 처음이 빠르고 끝에서 멈춘다 (땅에서만)</summary>
        public void StepIn(Vector3 dir, float distance, float time)
        {
            dir.y = 0f;
            if (State != MoveState.Grounded || dir.sqrMagnitude < 1e-4f || distance <= 0.01f || time <= 0.01f) return;
            stepDir = dir.normalized;
            stepDist = distance;
            stepTime = stepTimer = time;
        }

        /// <summary>지금 프레임의 내딛는 속도 (거리 = 처음엔 빠르게, 끝에서 0으로 줄어드는 속도의 합)</summary>
        Vector3 StepVelocity(float dt)
        {
            if (stepTimer <= 0f) return Vector3.zero;
            float u = 1f - stepTimer / stepTime;
            stepTimer -= dt;
            return stepDir * (2f * stepDist / stepTime * (1f - u));
        }

        /// <summary>쾌검 돌진: 수평 속도를 dir 쪽으로 최소 speed까지 올린다. 과속은 평소처럼 천천히 줄어든다</summary>
        public void Lunge(Vector3 dir, float speed)
        {
            if (State != MoveState.Grounded && State != MoveState.Airborne) return;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) return;
            Vector3 hv = dir.normalized * Mathf.Min(MaxSpeed, Mathf.Max(speed, Flat(velocity).magnitude));
            velocity = new Vector3(hv.x, velocity.y, hv.z);
        }

        /// <summary>중검 내려찍기: 공중에서 바로 아래로 내리꽂힌다. 공중이 아니면 false</summary>
        public bool Plunge(float downSpeed)
        {
            if (State != MoveState.Airborne) return false;
            velocity = new Vector3(velocity.x * 0.35f, -downSpeed, velocity.z * 0.35f);
            jumpCutAllowed = false;
            qinggong = false;
            gliding = false;
            return true;
        }

        /// <summary>상승 기류: 위로 떠오른다 (땅·공중에서만, 수평 속도는 그대로)</summary>
        public void Updraft(float upSpeed)
        {
            if (State != MoveState.Grounded && State != MoveState.Airborne) return;
            if (State == MoveState.Grounded) BeginAir();
            velocity.y = Mathf.Max(velocity.y, upSpeed);
            jumpCutAllowed = false;
            qinggong = false;
            gliding = false;
            SetState(MoveState.Airborne);
        }

        /// <summary>발밑 땅까지 높이 (없으면 큰 값)</summary>
        public float HeightAboveGround()
        {
            if (Physics.Raycast(transform.position + Vector3.up * 0.1f, Vector3.down, out RaycastHit hit, 50f, Mask, QueryTriggerInteraction.Ignore))
                return hit.distance - 0.1f;
            return 50f;
        }

        public void ResetCounters()
        {
            WallClimbCount = DashCount = EnhancedLandingCount = ComboCount = ChainJumpCount = SquatJumpCount = DoubleJumpCount = 0;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
