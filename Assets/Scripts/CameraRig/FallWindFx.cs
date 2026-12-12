using Murim.Movement;
using UnityEngine;

namespace Murim.CameraRig
{
    /// <summary>
    /// 아주 높은 곳에서 떨어지거나 높이 솟을 때 화면 가장자리에 바람 줄기(속도선)가 스치고 시야가 넓어진다.
    /// 세기는 위아래 빠르기와 발밑까지 높이로 정한다: 땅이 가까워지면 사라진다.
    /// 땅에서 전력질주할 때도 시야가 조금 넓어지고 옅은 바람 줄기가 스친다 (빠를수록 짙게, 과속이면 더).
    /// </summary>
    public class FallWindFx : MonoBehaviour
    {
        public PlayerMotor motor;
        [Tooltip("이 위아래 빠르기(m/s)부터 바람이 일기 시작")] public float speedStart = 5f;
        [Tooltip("이 빠르기만큼 더 빨라지면 가장 세게")] public float speedRange = 4f;
        [Tooltip("발밑까지 이 높이(m)부터 보이기 시작")] public float heightStart = 2f;
        [Tooltip("이 높이만큼 더 높으면 가장 세게")] public float heightRange = 9f;
        [Tooltip("가장 셀 때 넓어지는 시야각 (도)")] public float fovKick = 9f;
        [Tooltip("바람 줄기 수")] public int streaks = 34;
        [Tooltip("전력질주: 질주 속도의 이 비율부터 바람이 인다")] public float sprintStart = 0.8f;
        [Tooltip("전력질주: 땅에서 가장 셀 때 바람 세기 (과속이면 여기까지)")] public float sprintMax = 0.5f;
        [Tooltip("전력질주: 질주 속도일 때 넓어지는 시야각 (도). 과속이면 더")] public float sprintFov = 6f;

        /// <summary>지금 바람 세기 0~1 (카메라 시야각·자동 점검용)</summary>
        public static float Intensity { get; private set; }
        public static float FovKick => active != null ? Intensity * active.fovKick + Mathf.Min(1f, SprintAmount) * active.sprintFov : 0f;   // 과속 때 넓어지는 시야는 카메라가 따로 더한다
        /// <summary>땅 위 전력질주 정도 (0 = 걷기, 1 = 질주 속도, 과속이면 1.5까지)</summary>
        public static float SprintAmount { get; private set; }
        /// <summary>바람 줄기가 한 번이라도 보였나 (자동 점검용)</summary>
        public static float MaxIntensitySeen { get; set; }

        static FallWindFx active;
        Texture2D streakTex, hazeTex;
        float heightCache = 99f, heightTimer, reshuffle;
        Vector4[] lines;   // 각도, 안쪽 끝 반지름(0~1), 길이(0~1), 굵기(px)
        float phase;

        void OnEnable() { active = this; }
        void OnDisable() { if (active == this) { active = null; Intensity = 0f; } }

        void Awake()
        {
            streakTex = MakeStreak();
            hazeTex = MakeHaze();
            lines = new Vector4[Mathf.Max(1, streaks)];
            Shuffle();
        }

        void Update()
        {
            if (motor == null) { motor = FindAnyObjectByType<PlayerMotor>(); if (motor == null) return; }
            float dt = Time.unscaledDeltaTime;
            heightTimer -= dt;
            if (heightTimer <= 0f) { heightTimer = 0.08f; heightCache = motor.HeightAboveGround(); }
            float target = 0f;
            bool flying = motor.State == PlayerMotor.MoveState.Airborne || motor.State == PlayerMotor.MoveState.Dash;
            if (flying)
            {
                float sp = Mathf.Clamp01((Mathf.Abs(motor.Velocity.y) - speedStart) / speedRange);
                float hi = Mathf.Clamp01((heightCache - heightStart) / heightRange);
                target = sp * hi;
            }
            // 전력질주: 질주 속도에 가까울수록 시야가 넓어지고 옅은 바람 줄기
            float run = Mathf.Max(1f, motor.settings.runSpeed);
            float hs = motor.State == PlayerMotor.MoveState.Grounded || motor.State == PlayerMotor.MoveState.Airborne ? motor.HorizontalSpeed : 0f;
            float sprintTarget = Mathf.Clamp((hs / run - sprintStart) / (1f - sprintStart), 0f, 1.5f);
            SprintAmount = Mathf.Lerp(SprintAmount, sprintTarget, 1f - Mathf.Exp(-(sprintTarget > SprintAmount ? 4f : 6f) * dt));
            target = Mathf.Max(target, Mathf.Min(sprintMax, SprintAmount * sprintMax * 0.75f));
            // 들어올 때는 빠르게, 사라질 때는 조금 천천히
            float k = 1f - Mathf.Exp(-(target > Intensity ? 10f : 6f) * dt);
            Intensity = Mathf.Lerp(Intensity, target, k);
            MaxIntensitySeen = Mathf.Max(MaxIntensitySeen, Intensity);
            reshuffle -= dt;
            if (reshuffle <= 0f) { reshuffle = 0.045f; Shuffle(); }
            phase += dt;
        }

        void Shuffle()
        {
            for (int i = 0; i < lines.Length; i++)
            {
                float a = (i + Random.Range(-0.45f, 0.45f)) / lines.Length * Mathf.PI * 2f;
                lines[i] = new Vector4(a, Random.Range(0.55f, 0.85f), Random.Range(0.25f, 0.6f), Random.Range(1.5f, 4.5f));
            }
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || Intensity < 0.02f) return;
            float w = Screen.width, h = Screen.height;
            Vector2 c = new Vector2(w * 0.5f, h * 0.5f);
            float R = Mathf.Sqrt(c.x * c.x + c.y * c.y);
            Color old = GUI.color;
            // 가장자리를 흐리게 덮는 바람 안개
            GUI.color = new Color(0.92f, 0.95f, 1f, Intensity * 0.35f);
            GUI.DrawTexture(new Rect(0, 0, w, h), hazeTex, ScaleMode.StretchToFill);
            // 가장자리에서 가운데로 향하는 바람 줄기
            Matrix4x4 m0 = GUI.matrix;
            for (int i = 0; i < lines.Length; i++)
            {
                Vector4 L = lines[i];
                if (Random.value > 0.35f + 0.65f * Intensity) continue;   // 약할 때는 듬성듬성
                float inner = L.y * R, len = L.z * R * (0.6f + 0.4f * Intensity);
                Vector2 dir = new Vector2(Mathf.Cos(L.x), Mathf.Sin(L.x));
                Vector2 p = c + dir * inner;
                float ang = L.x * Mathf.Rad2Deg;
                GUI.matrix = m0;
                GUIUtility.RotateAroundPivot(ang, p);
                GUI.color = new Color(1f, 1f, 1f, Intensity * 0.55f);
                GUI.DrawTexture(new Rect(p.x, p.y - L.w * 0.5f, len, L.w), streakTex, ScaleMode.StretchToFill);
            }
            GUI.matrix = m0;
            GUI.color = old;
        }

        static Texture2D MakeStreak()
        {
            const int W = 128, H = 8;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "WindStreak" };
            for (int x = 0; x < W; x++)
                for (int y = 0; y < H; y++)
                {
                    float u = x / (W - 1f), v = Mathf.Abs(y / (H - 1f) - 0.5f) * 2f;
                    float along = Mathf.Clamp01(u * 4f) * Mathf.Clamp01((1f - u) * 1.3f);   // 안쪽 끝은 가늘게 사라지고 바깥쪽이 짙다
                    float across = Mathf.Clamp01(1f - v * v);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, along * across));
                }
            t.Apply();
            return t;
        }

        static Texture2D MakeHaze()
        {
            const int S = 64;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "WindHaze" };
            for (int x = 0; x < S; x++)
                for (int y = 0; y < S; y++)
                {
                    float dx = x / (S - 1f) * 2f - 1f, dy = y / (S - 1f) * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / 1.414f;
                    float a = Mathf.Clamp01((d - 0.45f) / 0.55f);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            t.Apply();
            return t;
        }
    }
}
