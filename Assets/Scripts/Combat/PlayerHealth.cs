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

        public event Action Died;
        /// <summary>맞았을 때 (무적 중에도 움찔 동작용으로 알림)</summary>
        public event Action Hurt;

        float invulnTimer;

        void Start()
        {
            Hp = MaxHp;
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
                if (d.sqrMagnitude < reach * reach) { TakeDamage(settings.contactDamage * e.ContactMultiplier); break; }
            }
        }

        public void TakeDamage(float amount)
        {
            if (Dead || invulnTimer > 0f) return;
            invulnTimer = settings.invulnerableTime;
            HurtFlash = 1f;
            Hurt?.Invoke();
            if (Invincible) return;
            Hp -= amount;
            if (Hp > 0f) return;
            Hp = 0f;
            Dead = true;
            Died?.Invoke();
        }
    }
}
