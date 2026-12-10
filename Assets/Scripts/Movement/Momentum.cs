using System;
using System.Collections.Generic;
using UnityEngine;

namespace Murim.Movement
{
    /// <summary>
    /// 기세: 경공을 끊김 없이 이어 가면 쌓이고, 멈추거나 맞으면 식는다.
    /// 기세가 높을수록 이동 속도(PlayerMotor.MomentumMultiplier)와 무공 위력·범위(PlayerCombat이 읽음)가 커진다.
    /// 같은 동작만 반복하면 덜 쌓이고, 여러 경공을 섞을수록 많이 쌓인다(스타일).
    /// </summary>
    public class Momentum : MonoBehaviour
    {
        public PlayerMotor motor;
        public MomentumSettings settings;

        /// <summary>0~100</summary>
        public float Value { get; private set; }
        public float Value01 => Value / 100f;
        public int Rank { get; private set; }
        public string RankName => settings.rankNames[Mathf.Clamp(Rank, 0, settings.rankNames.Length - 1)];
        /// <summary>이번 판 최고 등급</summary>
        public int BestRank { get; private set; }
        /// <summary>끊기지 않고 이어진 경공 동작 수</summary>
        public int Chain { get; private set; }
        public int BestChain { get; private set; }

        /// <summary>무공 위력 배율 (기세 최대에서 1 + powerBonus)</summary>
        public float PowerMultiplier => 1f + settings.powerBonus * Value01;
        /// <summary>무공 범위 배율</summary>
        public float AreaMultiplier => 1f + settings.areaBonus * Value01;

        /// <summary>(동작 이름, 실제로 오른 양) — 화면 표시용</summary>
        public event Action<string, float> Gained;
        /// <summary>(이전 등급, 새 등급)</summary>
        public event Action<int, int> RankChanged;

        float graceTimer;
        readonly Queue<string> recent = new Queue<string>();
        float lastSpeedTick;

        void Start()
        {
            motor.StateChanged += OnStateChanged;
            motor.Landed += OnLanded;
            motor.ChainJumped += OnChainJumped;
            motor.SlideStarted += OnSlide;
            motor.Respawned += ResetAll;
        }

        void OnDestroy()
        {
            if (motor == null) return;
            motor.StateChanged -= OnStateChanged;
            motor.Landed -= OnLanded;
            motor.ChainJumped -= OnChainJumped;
            motor.SlideStarted -= OnSlide;
            motor.Respawned -= ResetAll;
        }

        public void ResetAll()
        {
            Value = 0f;
            Chain = 0;
            recent.Clear();
            SetRank(0);
            BestRank = 0;
            BestChain = 0;
            motor.MomentumMultiplier = 1f;
        }

        /// <summary>기세를 올린다. 최근에 같은 동작을 했으면 덜 오른다.</summary>
        public void Add(string label, float amount)
        {
            int repeats = 0;
            foreach (var r in recent) if (r == label) repeats++;
            float mul = repeats == 0 ? settings.varietyBonus : Mathf.Pow(settings.repeatPenalty, repeats);
            float gain = amount * mul;
            recent.Enqueue(label);
            while (recent.Count > settings.varietyMemory) recent.Dequeue();

            Value = Mathf.Min(100f, Value + gain);
            graceTimer = settings.decayGrace;
            Chain++;
            BestChain = Mathf.Max(BestChain, Chain);
            Gained?.Invoke(label, gain);
            UpdateRank();
        }

        /// <summary>맞았을 때 등: 비율로 깎는다.</summary>
        public void Lose(float fraction)
        {
            Value *= Mathf.Clamp01(1f - fraction);
            Chain = 0;
            UpdateRank();
        }

        void OnStateChanged(PlayerMotor.MoveState from, PlayerMotor.MoveState to)
        {
            switch (to)
            {
                case PlayerMotor.MoveState.WallClimb:
                    Add("벽타기", settings.wallClimb);
                    break;
                case PlayerMotor.MoveState.Dash:
                    Add("공중 대시", settings.dash);
                    break;
                case PlayerMotor.MoveState.Mantle:
                    Add("턱 오르기", settings.mantle);
                    break;
                case PlayerMotor.MoveState.Airborne:
                    if (from == PlayerMotor.MoveState.WallClimb && motor.Velocity.y > 5f) Add("벽 박차기", settings.wallJump);
                    else if (from == PlayerMotor.MoveState.Mantle && motor.IsVaulting) Add("담 넘기", settings.vault);
                    break;
            }
        }

        void OnLanded(PlayerMotor.LandingInfo info)
        {
            if (info.enhanced && info.dashedSinceWall) Add("연계: 벽→대시→착지", settings.combo);
            else if (info.enhanced) Add("낙화 착지", settings.enhancedLanding);
        }

        void OnChainJumped() => Add("연속 도약", settings.chainJump);
        void OnSlide() => Add("미끄러지기", settings.slide);

        /// <summary>공중에서 적을 쓰러뜨렸을 때 (PlayerCombat·적 처치 이벤트에서 부른다)</summary>
        public void OnAirKill()
        {
            if (motor.State == PlayerMotor.MoveState.Grounded && !motor.IsSliding) return;
            Add("공중 처치", settings.airKill);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            graceTimer -= dt;
            if (graceTimer <= 0f)
            {
                // 공중·벽·미끄러지기 중엔 식지 않고, 빠르게 달리면 천천히, 느리거나 멈추면 빠르게 식는다
                float decay;
                bool airborne = motor.State != PlayerMotor.MoveState.Grounded;
                if (airborne || motor.IsSliding) decay = 0f;
                else if (motor.HorizontalSpeed >= motor.CurrentRunSpeed * 0.85f) decay = settings.decayRunning;
                else decay = settings.decayIdle;
                if (decay > 0f)
                {
                    Value = Mathf.Max(0f, Value - decay * dt);
                    if (decay >= settings.decayIdle) Chain = 0;
                    UpdateRank();
                }
            }

            motor.MomentumMultiplier = 1f + settings.speedBonus * Value01;
        }

        void UpdateRank()
        {
            int r = 0;
            for (int i = 0; i < settings.rankThresholds.Length; i++)
                if (Value >= settings.rankThresholds[i]) r = i;
            SetRank(r);
        }

        void SetRank(int r)
        {
            if (r == Rank) return;
            int prev = Rank;
            Rank = r;
            BestRank = Mathf.Max(BestRank, r);
            RankChanged?.Invoke(prev, r);
        }
    }
}
