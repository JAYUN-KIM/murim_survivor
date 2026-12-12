using System;
using UnityEngine;

namespace Murim.Combat
{
    /// <summary>플레이어 체력. 마교도 몸에 닿으면 피해, 피격 후 잠깐 무적.</summary>
    public class PlayerHealth : MonoBehaviour
    {
        public CombatSettings settings;

        public float Hp { get; private set; }
        public float MaxHp => settings.playerMaxHp + MaxHpBonus;
        public float MaxHpBonus { get; set; }
        public float Regen { get; set; }
        public bool Dead { get; private set; }
        public float HurtFlash { get; private set; }
        /// <summary>자동 점검 등에서 죽지 않게.</summary>
        public bool Invincible { get; set; }
        /// <summary>보스를 쓰러뜨린 뒤 돌파가 정산될 때까지는 다치지 않는다 (돌파와 패배가 겹치지 않게)</summary>
        public bool Sheltered { get; set; }

        public event Action Died;
        /// <summary>들어오는 피해를 바꾼다 (받아넘기기·금강부동 비급). 없으면 그대로</summary>
        public Func<float, float> Incoming;
        /// <summary>몸에 닿았을 때 피해 배율 (단계가 오를수록 세진다)</summary>
        public float ContactScale { get; set; } = 1f;
        public float TotalTaken { get; private set; }
        /// <summary>소환단 보호: 남은 흡수량과 남은 시간 (탐험 보상)</summary>
        public float Shield { get; private set; }
        public float ShieldTime { get; private set; }

        /// <summary>보호를 건다. 같은 보호는 더 큰 값으로 갱신하고 시간은 새로</summary>
        public void GiveShield(float amount, float seconds)
        {
            Shield = Mathf.Max(Shield, amount);
            ShieldTime = seconds;
        }

        public void ClearShield() { Shield = 0f; ShieldTime = 0f; }
        /// <summary>맞았을 때 (무적 중에도 움찔 동작용으로 알림)</summary>
        public event Action Hurt;

        float invulnTimer;

        void Start()
        {
            Hp = MaxHp;
        }

        /// <summary>추가 최대 체력을 정한다 (스킬트리·기연). 늘어난 만큼 지금 체력도 채운다</summary>
        public void SetBonus(float bonus)
        {
            float d = bonus - MaxHpBonus;
            MaxHpBonus = bonus;
            if (d > 0f) Hp += d;
            Hp = Mathf.Min(Hp, MaxHp);
        }

        public void HealFull()
        {
            if (!Dead) Hp = MaxHp;
        }

        public void AddMaxHp(float amount)
        {
            MaxHpBonus += amount;
            Hp += amount;
        }

        public void Heal(float amount)
        {
            if (!Dead) Hp = Mathf.Min(MaxHp, Hp + amount);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || Dead) return;
            invulnTimer -= dt;
            HurtFlash = Mathf.Max(0f, HurtFlash - dt * 2.5f);
            if (ShieldTime > 0f) { ShieldTime -= dt; if (ShieldTime <= 0f) Shield = 0f; }
            if (Regen > 0f) Hp = Mathf.Min(MaxHp, Hp + Regen * dt);

            if (invulnTimer > 0f) return;
            Vector3 p = transform.position;
            foreach (var e in Enemy.All)
            {
                if (e.IsSpawning) continue;
                Vector3 d = e.Position - p;
                if (d.y < -0.6f || d.y > 1.6f) continue;
                d.y = 0f;
                float reach = e.IsElite ? 1.25f : 0.9f;
                if (e.IsBoss) reach = 2.0f;
                if (d.sqrMagnitude < reach * reach) { TakeDamage(settings.contactDamage * e.ContactMultiplier * ContactScale); break; }
            }
        }

        public void TakeDamage(float amount)
        {
            if (Dead || invulnTimer > 0f || Sheltered) return;
            invulnTimer = settings.invulnerableTime;
            HurtFlash = 1f;
            Hurt?.Invoke();
            if (Incoming != null) amount = Incoming(amount);
            if (Shield > 0f)
            {
                float a = Mathf.Min(Shield, amount);
                Shield -= a;
                amount -= a;
                if (Shield <= 0f) ShieldTime = 0f;
                if (amount <= 0f) return;
            }
            if (Invincible) return;
            TotalTaken += amount;
            Hp -= amount;
            if (Hp > 0f) return;
            Hp = 0f;
            Dead = true;
            Died?.Invoke();
        }
    }
}
