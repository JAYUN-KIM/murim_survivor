using UnityEngine;

namespace Murim.Movement
{
    /// <summary>
    /// 애니메이션이 붙기 전까지 쓰는 절차적 연출: 기울기, 달리기 들썩임, 착지 눌림, 대시 잔상,
    /// 착지 강화 링(2주차 '넓게 퍼지는 첫 검기'의 범위 미리보기).
    /// </summary>
    public class PlayerVisual : MonoBehaviour
    {
        public PlayerMotor motor;
        public Transform model;
        public Material burstMaterial;
        public Momentum momentum;
        public TrailRenderer trail;
        /// <summary>착지 강화 링 반경. 전투가 붙으면 무공 레벨이 반영된 값을 준다.</summary>
        public System.Func<float> burstRadiusProvider;

        Quaternion baseRot;
        Vector3 baseScale, basePos;
        Vector3 lastHv;
        float leanX, leanZ, squash, bobPhase;
        bool animated;
        float visYaw;
        float dip, dipVel; // 착지 때 몸이 내려앉았다 돌아오는 스프링 (애니메이션 캐릭터용)
        bool yawReady;
        float spinTime, spinDuration;

        /// <summary>회전베기: duration 동안 겉모습만 한 바퀴 돈다 (빠르게 돌다가 끝에서 느려짐)</summary>
        public void Spin(float duration)
        {
            spinDuration = Mathf.Max(0.05f, duration);
            spinTime = 0f;
        }

        void Start()
        {
            baseRot = model.localRotation;
            baseScale = model.localScale;
            basePos = model.localPosition;
            animated = model.GetComponentInChildren<Animator>() != null; // 동작이 있으면 들썩임은 애니메이션에 맡긴다
            motor.Landed += OnLanded;
        }

        void OnDestroy()
        {
            if (motor != null) motor.Landed -= OnLanded;
        }

        void LateUpdate()
        {
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            Vector3 v = motor.Velocity;
            Vector3 hv = new Vector3(v.x, 0f, v.z);
            Vector3 localV = transform.InverseTransformDirection(hv);
            Vector3 localA = transform.InverseTransformDirection((hv - lastHv) / dt);
            lastHv = hv;

            float run = motor.settings.runSpeed;
            float tx = Mathf.Clamp(localV.z / run, -1f, 1f) * 9f;
            float tz = -Mathf.Clamp(localA.x / 60f, -1f, 1f) * 14f;
            if (animated) tx *= 0.5f; // 질주 동작 자체가 앞으로 숙이므로 덜 기울인다
            switch (motor.State)
            {
                case PlayerMotor.MoveState.WallClimb: tx = motor.IsWallSliding ? -6f : (animated ? 6f : 14f); tz = 0f; break;
                case PlayerMotor.MoveState.Mantle: tx = animated ? 12f : 25f; tz = 0f; break;
                case PlayerMotor.MoveState.Dash: tx = animated ? 0f : 28f; break; // 공중제비 동작이 회전을 맡는다
                case PlayerMotor.MoveState.Airborne: tx += Mathf.Clamp(-v.y * 0.8f, -10f, 10f) * (animated ? 0.5f : 1f); break;
            }
            // 착지 눌림 스프링: 내려앉는 만큼 상체도 앞으로 숙인다
            dipVel += (-170f * dip - 14f * dipVel) * dt;
            dip = Mathf.Clamp(dip + dipVel * dt, -0.38f, 0.06f);
            tx += -dip * 45f;

            float k = 1f - Mathf.Exp(-14f * dt);
            leanX = Mathf.Lerp(leanX, tx, k);
            leanZ = Mathf.Lerp(leanZ, tz, k);
            // 대시·벽타기·벽 점프 때 몸이 한 프레임에 홱 돌지 않게 겉모습만 짧게 따라 돌린다
            float yaw = transform.eulerAngles.y;
            if (!yawReady) { visYaw = yaw; yawReady = true; }
            visYaw = Mathf.LerpAngle(visYaw, yaw, 1f - Mathf.Exp(-20f * dt));
            float lag = Mathf.Clamp(Mathf.DeltaAngle(yaw, visYaw), -120f, 120f);
            visYaw = yaw + lag;
            float spin = 0f;
            if (spinTime < spinDuration)
            {
                spinTime += dt;
                float t = Mathf.Clamp01(spinTime / spinDuration);
                spin = -360f * (1f - (1f - t) * (1f - t)); // 시계 방향, 끝에서 느려짐
            }
            model.localRotation = Quaternion.Euler(0f, lag + spin, 0f) * Quaternion.Euler(leanX, 0f, leanZ) * baseRot;

            squash = Mathf.MoveTowards(squash, 0f, dt * 3.5f);
            float stretch = motor.IsDashing ? 0.15f : 0f;
            model.localScale = Vector3.Scale(baseScale, new Vector3(1f + squash * 0.18f, 1f - squash * 0.28f - stretch * 0.4f, 1f + stretch));

            float bob = 0f;
            if (!animated && motor.State == PlayerMotor.MoveState.Grounded && hv.magnitude > 1f)
            {
                bobPhase += dt * (6f + hv.magnitude * 0.9f);
                bob = Mathf.Abs(Mathf.Sin(bobPhase)) * 0.07f;
            }
            model.localPosition = basePos + Vector3.up * (bob + dip);

            if (trail != null)
            {
                // 기세가 절정 이상이면 빠르게 움직이는 동안 늘 잔상이 남는다 (등급 색)
                bool fast = motor.HorizontalSpeed > motor.settings.runSpeed * 1.05f || motor.IsSliding;
                bool styled = momentum != null && momentum.Rank >= 3 && fast;
                trail.emitting = motor.IsDashing || motor.IsVaulting || styled;
                if (momentum != null && momentum.Rank >= 3)
                {
                    Color c = momentum.Rank >= 4 ? new Color(1f, 0.5f, 0.25f) : new Color(1f, 0.85f, 0.35f);
                    trail.startColor = new Color(c.r, c.g, c.b, 0.6f);
                    trail.endColor = new Color(c.r, c.g, c.b, 0f);
                }
                else
                {
                    trail.startColor = new Color(0.7f, 0.85f, 1f, 0.55f);
                    trail.endColor = new Color(0.4f, 0.6f, 1f, 0f);
                }
            }
        }

        void OnLanded(PlayerMotor.LandingInfo info)
        {
            if (animated)
            {
                // 늘이고 누르는 고무 같은 변형 대신 무릎을 굽혀 내려앉는 느낌. 서서 착지하면 착지 동작이 웅크리므로 약하게
                bool moving = motor.HorizontalSpeed > 2.5f;
                float impulse = Mathf.Clamp(0.8f + info.fallHeight * 0.75f, 0f, 4.8f) * (moving ? 1f : 0.35f);
                if (info.fallHeight > 0.2f) dipVel -= impulse;
            }
            else squash = Mathf.Clamp01(info.fallHeight / 4f) * 0.8f + 0.15f;
            if (info.enhanced)
                LandingBurst.Spawn(info.position, burstRadiusProvider != null ? burstRadiusProvider() : motor.settings.landingBurstRadius, info.dashedSinceWall ? new Color(1f, 0.55f, 0.15f) : new Color(1f, 0.85f, 0.3f), burstMaterial, 0.45f);
            else if (info.fallHeight > 2.5f)
                LandingBurst.Spawn(info.position, 1.5f, new Color(1f, 1f, 1f, 0.6f), burstMaterial, 0.3f);
        }
    }
}
