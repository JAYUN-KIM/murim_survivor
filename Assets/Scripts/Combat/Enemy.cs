using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Murim.Combat
{
    public enum EnemyKind { Normal, Fast, Elite }

    /// <summary>
    /// 마교도: 내비메시로 플레이어를 쫓는다. 담을 넘지 못하므로 산문·골목 끝으로 돌아서 온다.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class Enemy : MonoBehaviour
    {
        public static readonly List<Enemy> All = new List<Enemy>();
        public static event Action<Enemy> Killed;

        public Transform model;
        public Animator animator;

        public float Hp { get; private set; }
        public float MaxHp { get; private set; }
        public bool Alive { get; private set; }
        public EnemyKind Kind { get; private set; }
        public bool IsFast => Kind == EnemyKind.Fast;
        public bool IsElite => Kind == EnemyKind.Elite;
        /// <summary>몸에 닿았을 때 피해 배율.</summary>
        public float ContactMultiplier => IsElite ? 2f : 1f;
        public bool IsSpawning => spawnTimer > 0f;
        public Vector3 Position => transform.position;

        NavMeshAgent agent;
        Collider body;
        Transform target;
        Renderer[] renderers;
        MaterialPropertyBlock flashBlock;
        Vector3 baseScale;
        float repathTimer, flashTimer, deathTimer, spawnTimer;
        Vector3 knockVelocity;
        Vector3 deathFling;   // 죽을 때 맞은 방향으로 날아가는 속도
        float squash;         // 맞을 때 몸이 찌그러졌다 돌아오는 정도 (1→0)
        /// <summary>맞아서 찌그러진 정도 (자동 점검용)</summary>
        public float Squash => squash;
        // 맞는 순간 상체가 칼이 들어온 반대쪽으로 툭 젖혀졌다 돌아온다
        float recoil;
        Vector3 recoilAxis;
        Quaternion baseRot = Quaternion.identity;
        /// <summary>맞아서 젖혀진 각 (도, 자동 점검용)</summary>
        public float RecoilAngle { get; private set; }

        const float SpawnRiseTime = 0.35f;
        const float DeathTime = 1.1f;
        const float AttackRange = 1.9f;
        static readonly int SpeedId = Animator.StringToHash("Speed");
        float attackTimer;

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            body = GetComponent<Collider>();
            renderers = GetComponentsInChildren<Renderer>();
            flashBlock = new MaterialPropertyBlock();
            flashBlock.SetColor("_Color", new Color(1f, 0.95f, 0.85f));
            baseScale = model != null ? model.localScale : Vector3.one;
            if (model != null) baseRot = model.localRotation;
        }

        public void Activate(Vector3 pos, Transform chaseTarget, float hp, float speed, EnemyKind kind)
        {
            target = chaseTarget;
            MaxHp = Hp = hp;
            Kind = kind;
            Alive = true;
            gameObject.SetActive(true);
            if (body != null) body.enabled = true;
            agent.enabled = true;
            agent.Warp(pos);
            agent.speed = speed;
            agent.isStopped = false;
            transform.localScale = Vector3.one * (kind == EnemyKind.Fast ? 0.88f : kind == EnemyKind.Elite ? 1.45f : 1f);
            knockVelocity = Vector3.zero;
            repathTimer = UnityEngine.Random.value * 0.2f;
            flashTimer = deathTimer = 0f;
            spawnTimer = SpawnRiseTime;
            deathFling = Vector3.zero;
            squash = 0f;
            recoil = 0f;
            SetFlash(false);
            if (model != null) { model.localScale = baseScale; model.localRotation = baseRot; }
            attackTimer = UnityEngine.Random.Range(0.3f, 1f);
            if (animator != null)
            {
                animator.Play("Locomotion", 0, UnityEngine.Random.value);
                animator.Play("Empty", 1, 0f);
                animator.speed = kind == EnemyKind.Fast ? 1.15f : kind == EnemyKind.Elite ? 0.85f : 1f;
            }
            All.Add(this);
        }

        void OnDisable()
        {
            All.Remove(this);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (!Alive)
            {
                deathTimer += dt;
                // 쓰러지는 동작을 보여 준 뒤 땅으로 가라앉는다
                if (deathTimer > 0.6f) transform.position += Vector3.down * dt * 2.2f;
                // 맞은 방향으로 밀려 나가며 쓰러진다
                transform.position += deathFling * dt;
                deathFling = Vector3.MoveTowards(deathFling, Vector3.zero, 22f * dt);
                UpdateSquash(dt);
                if (deathTimer >= DeathTime) gameObject.SetActive(false);
                return;
            }

            if (spawnTimer > 0f)
            {
                spawnTimer -= dt;
                if (model != null) model.localPosition = Vector3.down * Mathf.Clamp01(spawnTimer / SpawnRiseTime) * 1.8f;
            }
            else if (model != null) model.localPosition = Vector3.zero;

            UpdateSquash(dt);
            if (flashTimer > 0f)
            {
                flashTimer -= dt;
                if (flashTimer <= 0f) SetFlash(false);
            }

            if (knockVelocity.sqrMagnitude > 0.01f)
            {
                agent.Move(knockVelocity * dt);
                knockVelocity = Vector3.MoveTowards(knockVelocity, Vector3.zero, 30f * dt);
            }

            if (animator != null)
            {
                animator.SetFloat(SpeedId, agent.velocity.magnitude, 0.1f, dt);
                attackTimer -= dt;
                if (attackTimer <= 0f && target != null && spawnTimer <= 0f)
                {
                    Vector3 d = target.position - transform.position;
                    d.y = 0f;
                    if (d.sqrMagnitude < AttackRange * AttackRange)
                    {
                        animator.CrossFadeInFixedTime("Attack", 0.06f, 1, 0f);
                        attackTimer = 1.3f;
                    }
                }
            }

            repathTimer -= dt;
            if (repathTimer <= 0f && target != null && agent.isOnNavMesh)
            {
                repathTimer = 0.25f;
                agent.SetDestination(target.position);
            }
        }

        /// <summary>피해를 준다. 죽으면 true.</summary>
        public bool TakeDamage(float damage, Vector3 knockDir, float knockback)
        {
            if (!Alive) return false;
            Hp -= damage;
            knockDir.y = 0f;
            if (knockDir.sqrMagnitude > 0.001f)
            {
                knockVelocity = knockDir.normalized * knockback * (IsElite ? 0.25f : 1f);
                recoilAxis = Vector3.Cross(Vector3.up, knockDir.normalized);
                recoil = Mathf.Clamp(0.55f + 0.1f * knockback, 0.6f, 1f) * (IsElite ? 0.5f : 1f);
            }
            SetFlash(true);
            flashTimer = 0.1f;
            squash = 1f;
            if (Hp > 0f)
            {
                if (animator != null && attackTimer < 1.0f) animator.CrossFadeInFixedTime("Hit", 0.04f, 1, 0f);
                return false;
            }

            Alive = false;
            All.Remove(this);
            agent.isStopped = true;
            agent.enabled = false;
            if (body != null) body.enabled = false;
            SetFlash(false);
            deathFling = knockDir.sqrMagnitude > 0.001f ? knockDir.normalized * Mathf.Clamp(knockback * 0.9f, 3f, 12f) * (IsElite ? 0.4f : 1f) : Vector3.zero;
            if (animator != null)
            {
                animator.CrossFadeInFixedTime("Death", 0.06f, 0, 0f);
                animator.CrossFadeInFixedTime("Empty", 0.06f, 1, 0f);
            }
            Killed?.Invoke(this);
            return true;
        }

        void UpdateSquash(float dt)
        {
            if (model == null) return;
            if (recoil > 0f || RecoilAngle != 0f)
            {
                recoil = Mathf.Max(0f, recoil - dt / 0.24f);
                RecoilAngle = 20f * recoil * recoil;   // 맞는 순간 확 젖혀졌다가 부드럽게 선다
                Quaternion parent = model.parent != null ? model.parent.rotation : Quaternion.identity;
                model.localRotation = Quaternion.Inverse(parent) * Quaternion.AngleAxis(RecoilAngle, recoilAxis) * parent * baseRot;
            }
            if (squash <= 0f) { if (spawnTimer <= 0f) model.localScale = baseScale; return; }
            squash = Mathf.Max(0f, squash - dt / 0.16f);
            float s = squash * squash;
            model.localScale = Vector3.Scale(baseScale, new Vector3(1f + 0.2f * s, 1f - 0.16f * s, 1f + 0.2f * s));
        }

        void SetFlash(bool on)
        {
            foreach (var r in renderers) r.SetPropertyBlock(on ? flashBlock : null);
        }
    }
}
