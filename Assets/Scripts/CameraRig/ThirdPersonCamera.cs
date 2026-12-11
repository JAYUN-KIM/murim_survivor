using Murim.Movement;
using UnityEngine;

namespace Murim.CameraRig
{
    /// <summary>
    /// 3인칭 궤도 카메라. 마우스로 회전, 휠로 거리, 벽에 막히면 앞으로 당겨진다.
    /// 높이 변화(점프·벽타기·착지)는 부드럽게 따라가 화면이 덜컥이지 않게 한다.
    /// 좁은 골목처럼 뒤가 막히면 카메라를 위로 들어 올려(내려다보는 각도) 캐릭터에 붙지 않게 한다.
    /// 높은 담(SeeThrough 레이어)은 부딪히지 않고 뚫고 지나가며, 가리는 부분은 SeeThroughWall이 반투명하게 한다.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class ThirdPersonCamera : MonoBehaviour
    {
        public Transform target;
        public PlayerMotor motor;
        public MovementSettings settings;

        /// <summary>F1 패널이 열렸거나 자동 테스트 중이면 마우스 입력을 받지 않는다.</summary>
        public bool InputBlocked { get; set; }

        public float Yaw { get => yaw; set => yaw = value; }
        public float Pitch { get => pitch; set => pitch = Mathf.Clamp(value, settings.minPitch, settings.maxPitch); }

        Camera cam;
        float yaw, pitch = 18f;
        Vector3 pivot;
        float pivotYVel;
        float currentDistance;
        float lift, liftVel;
        float camDip, camDipVel, smoothY; // 착지 때 화면이 살짝 내려앉는 반동

        /// <summary>지금 카메라 거리 (자동 점검용)</summary>
        public float CurrentDistance => currentDistance;
        /// <summary>벽 때문에 자동으로 더한 내려다보는 각도</summary>
        public float WallLift => lift;

        void Start()
        {
            cam = GetComponent<Camera>();
            yaw = target.eulerAngles.y;
            pivot = target.position + Vector3.up * settings.pivotHeight;
            smoothY = pivot.y;
            currentDistance = settings.cameraDistance;
            cam.fieldOfView = settings.baseFov;
            SetCursorLocked(true);
            if (motor != null) motor.Landed += OnLanded;
        }

        void OnDestroy()
        {
            if (motor != null) motor.Landed -= OnLanded;
        }

        void OnLanded(PlayerMotor.LandingInfo info)
        {
            if (info.fallHeight < 1f) return;
            camDipVel -= Mathf.Clamp(info.fallHeight * 0.45f, 0f, 2.6f) * (info.enhanced ? 1.3f : 1f);
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            HandleCursor();

            if (!InputBlocked && Cursor.lockState == CursorLockMode.Locked)
            {
                float sens = settings.mouseSensitivity;
                yaw += Input.GetAxisRaw("Mouse X") * sens;
                pitch -= Input.GetAxisRaw("Mouse Y") * sens * (settings.invertY ? -1f : 1f);
                float scroll = Input.mouseScrollDelta.y;
                if (Mathf.Abs(scroll) > 0.01f) settings.cameraDistance = Mathf.Clamp(settings.cameraDistance - scroll * 0.6f, 2f, 12f);
            }
            pitch = Mathf.Clamp(pitch, settings.minPitch, settings.maxPitch);

            // 수평은 바로, 수직은 부드럽게
            Vector3 desired = target.position + Vector3.up * settings.pivotHeight;
            pivot.x = desired.x;
            pivot.z = desired.z;
            smoothY = Mathf.SmoothDamp(smoothY, desired.y, ref pivotYVel, settings.verticalFollowSmoothing, Mathf.Infinity, dt);
            camDipVel += (-160f * camDip - 16f * camDipVel) * dt;
            camDip = Mathf.Clamp(camDip + camDipVel * dt, -0.3f, 0.1f);
            pivot.y = smoothY + camDip;

            // 뒤가 막혔으면 담 위로 들어 올릴 각도를 찾는다 (오를 때는 빠르게, 내려올 때는 천천히)
            float targetLift = FindWallLift();
            float smooth = settings.cameraWallLiftSmoothing * (targetLift > lift ? 1f : 2.5f);
            lift = Mathf.SmoothDamp(lift, targetLift, ref liftVel, Mathf.Max(0.01f, smooth), Mathf.Infinity, dt);

            float wanted = settings.cameraDistance;
            float allowed = Probe(Mathf.Min(pitch + lift, MaxLiftPitch), out Quaternion rot, out Vector3 shoulderPivot, out Vector3 back);

            // 막히면 즉시 당기고, 풀리면 천천히 돌아간다
            if (allowed < currentDistance) currentDistance = allowed;
            else currentDistance = Mathf.Lerp(currentDistance, allowed, 1f - Mathf.Exp(-settings.cameraReturnSpeed * dt));

            transform.SetPositionAndRotation(shoulderPivot + back * currentDistance, rot);
            Murim.Combat.HitFeel.ApplyCamera(transform); // 타격 흔들림

            // 카메라와 캐릭터 사이(좌우로 넉넉히)와 카메라 바로 옆의 높은 담은 반투명하게
            Vector3 camPos = transform.position;
            Vector3 feet = target.position;
            Vector3 side = rot * Vector3.right;
            Vector3 body = feet + Vector3.up;
            SeeThroughWall.MarkNear(camPos, 3f, body);
            foreach (float s in SideOffsets)
                foreach (float h in SightHeights)
                    SeeThroughWall.MarkBetween(camPos, feet + side * s + Vector3.up * h, 0.5f, body);

            // 달리기 속도를 넘는 과속(대시·연속 도약)일수록 시야가 넓어져 속도감이 난다
            float speedFov = settings.baseFov + Mathf.Clamp01((motor.HorizontalSpeed - settings.runSpeed) / (settings.runSpeed * 0.9f)) * 11f;
            float targetFov = (motor.IsDashing ? settings.dashFov : speedFov) + FallWindFx.FovKick;   // 높은 곳에서 떨어질 때 시야가 넓어진다
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, 1f - Mathf.Exp(-settings.fovLerpSpeed * dt));
        }

        const float MaxLiftPitch = 80f;
        static readonly float[] SideOffsets = { -2f, 0f, 2f };
        static readonly float[] SightHeights = { 0.2f, 1.0f, 1.9f };

        /// <summary>주어진 상하 각도에서 카메라를 얼마나 멀리 둘 수 있는지 (구 충돌).</summary>
        float Probe(float p, out Quaternion rot, out Vector3 shoulderPivot, out Vector3 back)
        {
            rot = Quaternion.Euler(p, yaw, 0f);
            shoulderPivot = pivot + rot * Vector3.right * settings.shoulderOffset;
            back = rot * Vector3.back;

            // 어깨 오프셋이 벽에 파묻히지 않게
            Vector3 shoulderDir = shoulderPivot - pivot;
            float sd = shoulderDir.magnitude;
            if (sd > 0.001f && Physics.SphereCast(pivot, settings.cameraCollisionRadius, shoulderDir / sd, out RaycastHit sh, sd, GameLayers.World, QueryTriggerInteraction.Ignore))
                shoulderPivot = pivot + shoulderDir / sd * Mathf.Max(0f, sh.distance - 0.05f);

            float wanted = settings.cameraDistance;
            float allowed = wanted;
            if (Physics.SphereCast(shoulderPivot, settings.cameraCollisionRadius, back, out RaycastHit hit, wanted, GameLayers.CameraBlock, QueryTriggerInteraction.Ignore))
                allowed = Mathf.Max(0.6f, hit.distance - 0.05f);

            // 높은 담: 카메라가 담 너머로 확실히(0.8m 이상) 빠져나가면 뚫고 지나가 반투명으로 비춘다.
            // 담을 스치거나 담 속에 멈추게 되면(타고 오르는 담 옆 등) 보통 벽처럼 막는다.
            const int seeThroughMask = 1 << GameLayers.SeeThrough;
            if (Physics.SphereCast(shoulderPivot, settings.cameraCollisionRadius, back, out RaycastHit wall, allowed, seeThroughMask, QueryTriggerInteraction.Ignore))
            {
                Vector3 end = shoulderPivot + back * allowed;
                bool passes = wall.collider.Raycast(new Ray(end, -back), out RaycastHit exit, allowed) && exit.distance >= 0.8f;
                if (!passes) allowed = Mathf.Max(0.6f, wall.distance - 0.05f);
            }
            return allowed;
        }

        /// <summary>
        /// 지금 각도로 충분히 떨어질 수 있으면 0. 아니면 8도씩 올려 보며 목표 거리를 처음 확보하는 각도,
        /// 끝내 못 찾으면 가장 멀리 둘 수 있는 각도를 고른다 (높은 담 앞 골목 → 위에서 내려다보기).
        /// </summary>
        float FindWallLift()
        {
            float max = settings.cameraWallLiftMax;
            if (max <= 0f) return 0f;
            float goal = settings.cameraDistance * settings.cameraWallLiftGoal;
            float bestScore = Score(pitch, goal, out bool ok);
            if (ok) return 0f;
            float best = 0f;
            for (float b = 6f; b <= max + 0.01f; b += 6f)
            {
                float p = Mathf.Min(pitch + b, MaxLiftPitch);
                float sc = Score(p, goal, out ok);
                if (ok) return b;
                if (sc > bestScore + 0.25f) { bestScore = sc; best = b; }
                if (p >= MaxLiftPitch) break;
            }
            return best;
        }

        /// <summary>거리가 목표 이상이고 무릎까지 담에 가리지 않으면 ok. 점수는 확보 거리(허리가 가리면 깎음).</summary>
        float Score(float p, float goal, out bool ok)
        {
            float d = Probe(p, out _, out Vector3 sp, out Vector3 back);
            Vector3 camPos = sp + back * d;
            Vector3 waist = target.position + Vector3.up * 0.35f; // 무릎 높이까지 보이게
            bool waistSeen = !Physics.Linecast(camPos, waist, GameLayers.CameraBlock, QueryTriggerInteraction.Ignore);
            ok = d >= goal && waistSeen;
            return waistSeen ? d : d * 0.5f;
        }

        void HandleCursor()
        {
            if (InputBlocked) { if (Cursor.lockState != CursorLockMode.None) SetCursorLocked(false); return; }
            if (Input.GetKeyDown(KeyCode.Escape)) SetCursorLocked(false);
            else if (Cursor.lockState != CursorLockMode.Locked && Input.GetMouseButtonDown(0)) SetCursorLocked(true);
        }

        public static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
