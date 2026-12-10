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
        public bool slideHeld;
        public bool slidePressed;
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
        /// <summary>땅에서 미끄러지는 중 (Grounded 상태의 하위 동작)</summary>
        public bool IsSliding => State == MoveState.Grounded && sliding;
        /// <summary>지금 달리기 최고 속도 (무공·기세 배율 포함)</summary>
        public float CurrentRunSpeed => RunSpeed;
        /// <summary>과속 포함 최고 속도 한계</summary>
        public float MaxSpeed => RunSpeed * settings.maxSpeedMultiplier;
        public int ChainJumpCount { get; private set; }
        /// <summary>땅에서 점프하기 전 웅크리는 중 (경공 도약 준비)</summary>
        public bool InJumpSquat => squatTimer > 0f;
        /// <summary>준비 동작을 거친 도약 횟수 (자동 점검용)</summary>
        public int SquatJumpCount { get; private set; }
        public int SlideCount { get; private set; }
        public bool IsWallSliding => State == MoveState.WallClimb && climbTime >= settings.climbMaxTime;
        public float ClimbBudget01 => settings.climbMaxTime <= 0f ? 0f : Mathf.Clamp01(1f - climbTime / settings.climbMaxTime);
        public LandingInfo LastLanding { get; private set; }
        public int WallClimbCount { get; private set; }
        public int DashCount { get; private set; }
        public int EnhancedLandingCount { get; private set; }
        public int ComboCount { get; private set; }

        /// <summary>무공(능공허도 등)이 주는 이동 속도 배율.</summary>
        public float SpeedMultiplier { get; set; } = 1f;
        /// <summary>무공이 주는 추가 공중 대시 횟수.</summary>
        public int BonusAirDashes { get; set; }
        int MaxAirDashes => settings.airDashCount + BonusAirDashes;
        /// <summary>기세가 주는 이동 속도 배율 (Momentum이 채운다).</summary>
        public float MomentumMultiplier { get; set; } = 1f;
        float RunSpeed => settings.runSpeed * SpeedMultiplier * MomentumMultiplier;

        public event Action<LandingInfo> Landed;
        public event Action<MoveState, MoveState> StateChanged;
        /// <summary>착지 순간 점프로 속도를 이어 감 (기세·스타일 판정용)</summary>
        public event Action ChainJumped;
        /// <summary>땅에서 점프 키를 눌러 웅크리기 시작 (애니메이션이 경공 도약을 튼다)</summary>
        public event Action JumpSquatStarted;
        public event Action SlideStarted;
        public event Action SlideEnded;
        public event Action Respawned;

        const float WallNormalMaxY = 0.35f;
        const int Mask = GameLayers.World; // 플레이어(Ignore Raycast)와 적 제외

        CharacterController cc;
        Vector3 velocity;
        MoveInputFrame input;
        Vector3 moveDir;      // 카메라 기준 월드 입력 (길이 0~1)

        float jumpBufferTimer, dashBufferTimer, coyoteTimer, dashTimer, dashCooldownTimer, regrabTimer, groundWallTimer, vaultTimer;
        int airDashesLeft;
        Vector3 dashDir;
        bool jumpCutAllowed;
        float squatTimer, squatSpent, squatHeld, jumpCutGrace;

        float climbTime;
        Vector3 climbNormal, lastClimbNormal, lastWallPoint;
        bool hasLastClimbNormal;

        Vector3 mantleFrom, mantleTo, mantleForward;
        float mantleT;
        bool mantleThenVault;

        float airStartTime, highestY;
        float lastLandTime = -999f, landSpeed;
        bool sliding;
        float slideBoostTimer;
        Vector3 aimDir;
        float aimTimer;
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
            BeginAir();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            ReadInput();
            TickTimers(dt);

            if (transform.position.y < -30f) { Respawn(); return; }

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
                input.jumpPressed = Input.GetKeyDown(KeyCode.Space);
                input.jumpHeld = Input.GetKey(KeyCode.Space);
                input.dashPressed = Input.GetKeyDown(KeyCode.LeftShift); // 우클릭은 궁극기·특수 기술용으로 비워 둔다
                input.slideHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C);
                input.slidePressed = Input.GetKeyDown(KeyCode.LeftControl) || Input.GetKeyDown(KeyCode.C);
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
            if (input.dashPressed) dashBufferTimer = 0.1f;
        }

        void TickTimers(float dt)
        {
            jumpBufferTimer -= dt;
            dashBufferTimer -= dt;
            coyoteTimer -= dt;
            dashCooldownTimer -= dt;
            regrabTimer -= dt;
            vaultTimer -= dt;
            slideBoostTimer -= dt;
            aimTimer -= dt;
        }

        bool HasMoveInput => moveDir.sqrMagnitude > 0.04f;
        bool CanDash => airDashesLeft > 0 && dashCooldownTimer <= 0f;

        // ------------------------------------------------------------------ 지상
        void UpdateGrounded(float dt)
        {
            Vector3 hv = Flat(velocity);
            float speed = hv.magnitude;

            if (!sliding && input.slidePressed && speed >= settings.slideMinStartSpeed)
            {
                StartSlide(0f);
                hv = Flat(velocity); // 가속된 속도로 다시 읽는다
                speed = hv.magnitude;
            }
            if (sliding && (!input.slideHeld || speed < settings.slideEndSpeed)) EndSlide();

            if (sliding)
            {
                // 미끄러지기: 방향은 천천히 꺾이고, 마찰로 조금씩 느려지며, 내리막이면 빨라진다
                if (HasMoveInput) hv = Vector3.RotateTowards(hv, moveDir.normalized * speed, settings.slideTurnRate * Mathf.Deg2Rad * dt, 0f);
                speed = Mathf.Max(0f, speed - settings.slideFriction * dt);
                hv = hv.normalized * speed;
                if (GroundNormal(out Vector3 n))
                {
                    Vector3 downhill = Flat(Vector3.ProjectOnPlane(Vector3.down, n));
                    hv += downhill * settings.gravity * settings.slideSlopeGravity * dt;
                }
                hv = Vector3.ClampMagnitude(hv, MaxSpeed);
            }
            else if (speed > RunSpeed && HasMoveInput)
            {
                // 과속(대시·연속 도약·미끄러지기로 얻은 속도)은 천천히 줄고, 방향은 부드럽게 꺾인다
                float newSpeed = Mathf.Max(RunSpeed, speed - settings.overspeedDecay * dt);
                hv = Vector3.RotateTowards(hv, moveDir.normalized * newSpeed, settings.overspeedTurnRate * Mathf.Deg2Rad * dt, 0f);
                hv = hv.normalized * newSpeed;
            }
            else
            {
                Vector3 target = moveDir * RunSpeed;
                float rate = HasMoveInput ? settings.groundAcceleration : settings.groundDeceleration;
                if (speed > RunSpeed) rate = settings.groundDeceleration;
                hv = Vector3.MoveTowards(hv, target, rate * dt);
            }
            velocity = hv + Vector3.down * 2f;

            // 경공 도약 준비: 웅크리는 시간이 끝나면 박차 오른다
            if (squatTimer > 0f)
            {
                squatTimer -= dt;
                squatSpent += dt;
                if (input.jumpHeld) squatHeld += dt;
                hv *= Mathf.Max(0f, 1f - 3f * dt); // 웅크리는 동안 조금 미끄러지듯 느려진다
                velocity = hv + Vector3.down * 2f;
                if (squatTimer <= 0f) { squatTimer = 0f; Jump(); return; }
            }
            // 벽 쪽으로 점프하면 바로 벽타기
            else if (jumpBufferTimer > 0f)
            {
                if (HasMoveInput && FacingWall(moveDir, out RaycastHit jh)) { jumpBufferTimer = 0f; BeginAir(); StartClimb(jh.normal); return; }
                // 착지 순간·미끄러지는 중의 연속 도약은 박자를 살려 바로, 그 밖에는 웅크렸다가
                bool chain = sliding || Time.time - lastLandTime <= settings.chainJumpWindow;
                float squat = speed > RunSpeed * 0.8f ? settings.jumpSquatTimeRunning : settings.jumpSquatTime;
                if (chain || squat <= 0f) { Jump(); return; }
                squatTimer = squat;
                squatSpent = squatHeld = 0f;
                jumpBufferTimer = 0f;
                JumpSquatStarted?.Invoke();
            }

            if (dashBufferTimer > 0f && settings.allowGroundDash && CanDash) { BeginAir(); StartDash(); return; }

            // 벽 쪽으로 달리면 자동으로 벽타기
            if (settings.autoClimbFromGround && HasMoveInput && FacingWall(moveDir, out RaycastHit wh))
            {
                groundWallTimer += dt;
                if (groundWallTimer >= settings.groundClimbDelay) { BeginAir(); StartClimb(wh.normal); return; }
            }
            else groundWallTimer = 0f;

            Face(hv, dt);
            cc.Move(velocity * dt);

            if (!cc.isGrounded)
            {
                if (squatTimer > 0f) { squatTimer = 0f; Jump(); return; } // 웅크리다 발판을 벗어나면 그 자리에서 뛴다
                SetState(MoveState.Airborne);
                coyoteTimer = settings.coyoteTime;
                velocity.y = 0f;
                jumpCutAllowed = false;
                BeginAir();
            }
        }

        void StartSlide(float fallHeight)
        {
            Vector3 hv = Flat(velocity);
            if (hv.sqrMagnitude < 0.01f) return;
            float speed = Mathf.Max(hv.magnitude, RunSpeed);
            if (slideBoostTimer <= 0f)
            {
                speed += settings.slideBoost;
                slideBoostTimer = settings.slideBoostCooldown;
            }
            speed += Mathf.Min(fallHeight * settings.slideFallToSpeed, 6f);
            hv = hv.normalized * Mathf.Min(speed, MaxSpeed);
            velocity = hv + Vector3.down * 2f;
            sliding = true;
            SlideCount++;
            SlideStarted?.Invoke();
        }

        void EndSlide()
        {
            if (!sliding) return;
            sliding = false;
            SlideEnded?.Invoke();
        }

        bool GroundNormal(out Vector3 normal)
        {
            normal = Vector3.up;
            if (!Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, out RaycastHit hit, 0.8f, Mask, QueryTriggerInteraction.Ignore)) return false;
            normal = hit.normal;
            return true;
        }

        void Jump()
        {
            // 착지 순간(또는 미끄러지는 중) 점프하면 연속 도약: 수평 속도를 살리고 조금 더 가속
            if (State == MoveState.Grounded && (sliding || Time.time - lastLandTime <= settings.chainJumpWindow))
            {
                Vector3 hv = Flat(velocity);
                float baseSpeed = Mathf.Max(hv.magnitude, sliding ? 0f : landSpeed);
                if (baseSpeed >= RunSpeed * 0.7f)
                {
                    Vector3 dir = HasMoveInput ? Vector3.Slerp(hv.normalized, moveDir.normalized, 0.35f).normalized : hv.normalized;
                    if (dir.sqrMagnitude < 0.01f) dir = Flat(transform.forward).normalized;
                    hv = dir * Mathf.Min(baseSpeed * settings.chainJumpBoost, MaxSpeed);
                    velocity.x = hv.x;
                    velocity.z = hv.z;
                    ChainJumpCount++;
                    ChainJumped?.Invoke();
                }
            }
            EndSlide();
            velocity.y = Mathf.Sqrt(2f * settings.gravity * settings.jumpHeight);
            jumpBufferTimer = 0f;
            coyoteTimer = 0f;
            jumpCutAllowed = true;
            // 준비 동작 동안 키를 뗐어도 예전처럼 '그만큼 누른 짧은 점프'가 되게, 웅크린 시간만큼 짧은 점프 판정을 미룬다
            jumpCutGrace = squatSpent > 0f && !input.jumpHeld ? squatHeld : 0f;
            if (squatSpent > 0f) SquatJumpCount++;
            squatSpent = squatHeld = 0f;
            if (State == MoveState.Grounded) BeginAir();
            SetState(MoveState.Airborne);
        }

        // ------------------------------------------------------------------ 공중
        void UpdateAirborne(float dt)
        {
            if (jumpBufferTimer > 0f && coyoteTimer > 0f) Jump();
            if (dashBufferTimer > 0f && CanDash) { StartDash(); return; }

            Vector3 hv = Flat(velocity);
            if (HasMoveInput)
            {
                float speed = hv.magnitude;
                if (speed > RunSpeed)
                {
                    // 대시·벽점프로 얻은 과속은 유지하면서 방향만 조금 꺾는다
                    hv = Vector3.MoveTowards(hv, moveDir.normalized * speed, settings.airAcceleration * dt);
                    hv = Vector3.ClampMagnitude(hv, Mathf.Max(RunSpeed, speed - settings.airDrag * dt));
                }
                else hv = Vector3.MoveTowards(hv, moveDir * RunSpeed, settings.airAcceleration * dt);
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
            if (velocity.y < 0f) g *= settings.fallGravityMultiplier;
            else if (jumpCutAllowed && !input.jumpHeld && jumpCutGrace <= 0f) g *= settings.jumpCutMultiplier;
            jumpCutGrace -= dt;
            velocity.y = Mathf.Max(velocity.y - g * dt, -settings.maxFallSpeed);
        }

        // ------------------------------------------------------------------ 대시
        void StartDash(Vector3? forcedDir = null)
        {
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
            // 다른 벽이면 오르기 시간을 새로 준다 (같은 벽 반복은 미끄러짐만)
            if (!hasLastClimbNormal || Vector3.Dot(n, lastClimbNormal) < 0.7f) climbTime = 0f;
            lastClimbNormal = n;
            hasLastClimbNormal = true;
            climbNormal = n;
            groundWallTimer = 0f;
            jumpCutAllowed = false;
            if (settings.refreshDashOnWall) airDashesLeft = MaxAirDashes;
            MarkWall();
            WallClimbCount++;
            velocity = Vector3.zero;
            transform.rotation = Quaternion.LookRotation(-n);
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

            float towardWall = HasMoveInput ? Vector3.Dot(moveDir.normalized, -climbNormal) : 0f;
            if (towardWall < -0.5f) { Detach(); return; } // 벽 반대쪽 입력 → 손을 놓는다

            if (TryFindLedge(out Vector3 top)) { StartMantle(top); return; }

            climbTime += dt;
            float vy;
            if (climbTime < settings.climbMaxTime && towardWall > 0.3f)
            {
                float t = climbTime / settings.climbMaxTime;
                vy = settings.climbSpeed * Mathf.Lerp(1f, settings.climbEndSpeedRatio, t);
            }
            else vy = -settings.wallSlideSpeed;

            Vector3 lateral = Vector3.ProjectOnPlane(moveDir, climbNormal);
            lateral.y = 0f;
            velocity = Vector3.up * vy + lateral * settings.climbLateralSpeed;

            CollisionFlags flags = cc.Move((velocity - climbNormal * 3f) * dt);
            if ((flags & CollisionFlags.Above) != 0) velocity.y = Mathf.Min(velocity.y, 0f);

            if (!ProbeWall(-climbNormal, out RaycastHit hit))
            {
                // 벽 끝 또는 모서리: 살짝 앞으로 튕겨 나간다
                velocity = -climbNormal * 3f + Vector3.up * Mathf.Max(vy, 0f);
                regrabTimer = 0.15f;
                SetState(MoveState.Airborne);
                return;
            }
            climbNormal = Flat(hit.normal).normalized;
            transform.rotation = Quaternion.LookRotation(-climbNormal);

            if (cc.isGrounded && vy <= 0f) Land();
        }

        void Detach()
        {
            velocity = climbNormal * 2.5f + moveDir * 2f;
            regrabTimer = settings.regrabDelay;
            SetState(MoveState.Airborne);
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
            };
            if (info.enhanced)
            {
                EnhancedLandingCount++;
                if (info.dashedSinceWall) ComboCount++;
                lastWallTime = -999f; // 착지 강화는 한 번 쓰면 소모
            }
            LastLanding = info;
            lastLandTime = Time.time;
            landSpeed = Flat(velocity).magnitude;

            ResetAirResources();
            velocity.y = -2f;
            SetState(MoveState.Grounded);
            Landed?.Invoke(info);
            // 미끄러지기 키를 누른 채 착지하면 떨어진 높이를 앞으로 나가는 속도로 바꾼다
            if (input.slideHeld && landSpeed >= settings.slideMinStartSpeed * 0.6f) StartSlide(fall);
        }

        void ResetAirResources()
        {
            airDashesLeft = MaxAirDashes;
            climbTime = 0f;
            hasLastClimbNormal = false;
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
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(aimDir), 1800f * dt);
                return;
            }
            if (hv.sqrMagnitude < 0.25f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(hv), settings.turnSpeed * dt);
        }

        void SetState(MoveState next)
        {
            if (next == State) return;
            if (State == MoveState.Grounded) squatTimer = 0f; // 대시·벽타기로 땅을 떠나면 도약 준비는 취소
            MoveState prev = State;
            State = next;
            if (prev == MoveState.Grounded && sliding) { sliding = false; SlideEnded?.Invoke(); }
            StateChanged?.Invoke(prev, next);
        }

        public void Respawn()
        {
            cc.enabled = false;
            transform.SetPositionAndRotation(spawnPosition, spawnRotation);
            cc.enabled = true;
            velocity = Vector3.zero;
            ResetAirResources();
            lastWallTime = -999f;
            sliding = false;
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
            if (State == MoveState.Grounded || State == MoveState.Airborne)
                transform.rotation = Quaternion.LookRotation(aimDir);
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
            return true;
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
            WallClimbCount = DashCount = EnhancedLandingCount = ComboCount = ChainJumpCount = SlideCount = SquatJumpCount = 0;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
