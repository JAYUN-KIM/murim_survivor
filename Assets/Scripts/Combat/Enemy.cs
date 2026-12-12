using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Murim.Combat
{
    public enum EnemyKind { Normal, Fast, Elite, Epic, Boss }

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
        /// <summary>머리 위 체력바가 붙는 굵직한 적 (마교 장로·에픽 몬스터)</summary>
        public bool IsElite => Kind == EnemyKind.Elite || Kind == EnemyKind.Epic;
        /// <summary>에픽 몬스터: 금빛 테두리, 잡으면 무기를 떨군다</summary>
        public bool IsEpic => Kind == EnemyKind.Epic;
        public bool IsBoss => Kind == EnemyKind.Boss;
        bool Heavy => Kind >= EnemyKind.Elite;
        /// <summary>몸에 닿았을 때 피해 배율.</summary>
        public float ContactMultiplier => IsBoss ? (Charging ? 4.5f : 3f) : IsElite ? 2f : 1f;
        /// <summary>보스 이름 (HUD)</summary>
        public string Title { get; set; }
        /// <summary>보스 돌진: 멈춰 기를 모았다가(빨갛게 번쩍) 한 방향으로 내달린다</summary>
        public bool Charging => bossState == 2;
        public bool Telegraphing => bossState == 1;
        /// <summary>보스가 노리는 돌진 방향 (탐험 보상 '비전' 표시)</summary>
        public Vector3 ChargeDirection => chargeDir;
        public int ChargeCount { get; private set; }
        int bossState;      // 0 쫓기, 1 기 모으기, 2 돌진, 3 숨 고르기
        float bossTimer;
        Vector3 chargeDir;
        GameObject outline;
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
            agent.speed = baseSpeed = speed;
            HasteTime = 0f;
            agent.isStopped = false;
            transform.localScale = Vector3.one * (kind == EnemyKind.Fast ? 0.88f : kind == EnemyKind.Elite ? 1.45f : kind == EnemyKind.Epic ? 1.3f : kind == EnemyKind.Boss ? 2.1f : 1f);
            SetOutline(kind == EnemyKind.Epic);
            bossState = 0;
            bossTimer = 3f;
            Title = null;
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
                animator.speed = kind == EnemyKind.Fast ? 1.15f : kind == EnemyKind.Elite || kind == EnemyKind.Boss ? 0.85f : 1f;
            }
            All.Add(this);
        }

        void OnDisable()
        {
            All.Remove(this);
        }

        /// <summary>북소리 같은 가속: seconds 동안 이동 속도 × mul</summary>
        public float HasteTime { get; private set; }
        float baseSpeed;

        public void Haste(float mul, float seconds)
        {
            if (!Alive || agent == null) return;
            HasteTime = Mathf.Max(HasteTime, seconds);
            agent.speed = baseSpeed * mul;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (HasteTime > 0f) { HasteTime -= dt; if (HasteTime <= 0f && agent != null) { HasteTime = 0f; agent.speed = baseSpeed; } }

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

            if (IsBoss && UpdateBoss(dt)) return;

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
                knockVelocity = knockDir.normalized * knockback * (IsBoss ? 0.04f : Heavy ? 0.25f : 1f);
                recoilAxis = Vector3.Cross(Vector3.up, knockDir.normalized);
                recoil = Mathf.Clamp(0.55f + 0.1f * knockback, 0.6f, 1f) * (IsBoss ? 0.25f : Heavy ? 0.5f : 1f);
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
            deathFling = knockDir.sqrMagnitude > 0.001f ? knockDir.normalized * Mathf.Clamp(knockback * 0.9f, 3f, 12f) * (Heavy ? 0.4f : 1f) : Vector3.zero;
            SetOutline(false);
            if (animator != null)
            {
                animator.CrossFadeInFixedTime("Death", 0.06f, 0, 0f);
                animator.CrossFadeInFixedTime("Empty", 0.06f, 1, 0f);
            }
            Killed?.Invoke(this);
            return true;
        }

        /// <summary>길찾기 바닥 위에 제대로 섰는가 (보스를 세운 뒤 확인)</summary>
        public bool OnNavMesh => agent != null && agent.enabled && agent.isOnNavMesh;
        /// <summary>지금 쫓는 길의 상태 (측정: 길을 못 찾는 적)</summary>
        public NavMeshPathStatus PathStatus => OnNavMesh ? agent.pathStatus : NavMeshPathStatus.PathInvalid;

        /// <summary>세우자마자 거둔다 (설 자리가 아니었을 때). 보상도, 쓰러지는 동작도 없다</summary>
        public void Cancel()
        {
            Alive = false;
            All.Remove(this);
            if (agent != null) agent.enabled = false;
            gameObject.SetActive(false);
        }

        /// <summary>보스가 나오면 잔챙이는 보상 없이 물러난다 (땅으로 가라앉음)</summary>
        public void Dismiss()
        {
            if (!Alive) return;
            Alive = false;
            All.Remove(this);
            agent.isStopped = true;
            agent.enabled = false;
            if (body != null) body.enabled = false;
            SetFlash(false);
            SetOutline(false);
            deathFling = Vector3.zero;
            deathTimer = 0.3f;
            if (animator != null)
            {
                animator.CrossFadeInFixedTime("Death", 0.1f, 0, 0f);
                animator.CrossFadeInFixedTime("Empty", 0.1f, 1, 0f);
            }
        }

        /// <summary>보스: 쫓다가 → 멈춰 기를 모으고(0.8초) → 한 방향으로 돌진(0.55초) → 숨 고르기. 돌진에 닿으면 크게 다친다</summary>
        bool UpdateBoss(float dt)
        {
            if (target == null || !agent.isOnNavMesh) return false;
            bossTimer -= dt;
            switch (bossState)
            {
                case 0:
                    Vector3 d = target.position - transform.position; d.y = 0f;
                    if (bossTimer <= 0f && d.magnitude < 14f)
                    {
                        bossState = 1;
                        bossTimer = 0.8f;
                        agent.isStopped = true;
                        chargeDir = d.sqrMagnitude > 0.01f ? d.normalized : transform.forward;
                        if (animator != null) animator.CrossFadeInFixedTime("Attack", 0.1f, 1, 0f);
                    }
                    return false;
                case 1:
                    flashTimer = 0.05f;
                    SetFlash(Mathf.Repeat(bossTimer, 0.2f) < 0.1f);
                    Vector3 look = target.position - transform.position; look.y = 0f;
                    if (look.sqrMagnitude > 0.01f) chargeDir = Vector3.Slerp(chargeDir, look.normalized, 4f * dt).normalized;
                    transform.rotation = Quaternion.LookRotation(chargeDir);
                    if (bossTimer <= 0f) { bossState = 2; bossTimer = 0.55f; ChargeCount++; SetFlash(false); }
                    return true;
                case 2:
                    agent.Move(chargeDir * 17f * dt);
                    transform.rotation = Quaternion.LookRotation(chargeDir);
                    if (animator != null) animator.SetFloat(SpeedId, 9f);
                    if (bossTimer <= 0f) { bossState = 3; bossTimer = 0.7f; }
                    return true;
                default:
                    if (bossTimer <= 0f) { bossState = 0; bossTimer = UnityEngine.Random.Range(3.5f, 5f); agent.isStopped = false; }
                    return true;
            }
        }

        static Material outlineMat;

        /// <summary>에픽 몬스터 금빛 테두리: 몸 메시를 한 벌 더 그려 뒷면을 부풀린다</summary>
        void SetOutline(bool on)
        {
            if (!on) { if (outline != null) outline.SetActive(false); return; }
            if (outline == null)
            {
                if (outlineMat == null)
                {
                    var sh = Shader.Find("Murim/Outline");
                    if (sh == null) return;
                    outlineMat = new Material(sh);
                    outlineMat.SetColor("_Color", new Color(1f, 0.78f, 0.15f));
                    outlineMat.SetFloat("_Width", 0.007f);
                }
                outline = new GameObject("EpicOutline");
                outline.transform.SetParent(transform, false);
                foreach (var r in renderers)
                {
                    if (r is SkinnedMeshRenderer sk && sk.sharedMesh != null)
                    {
                        var go = new GameObject("Outline_" + sk.name);
                        go.transform.SetParent(sk.transform.parent, false);
                        go.transform.localPosition = sk.transform.localPosition;
                        go.transform.localRotation = sk.transform.localRotation;
                        go.transform.localScale = sk.transform.localScale;
                        go.layer = sk.gameObject.layer;
                        var o = go.AddComponent<SkinnedMeshRenderer>();
                        o.sharedMesh = sk.sharedMesh;
                        o.bones = sk.bones;
                        o.rootBone = sk.rootBone;
                        o.updateWhenOffscreen = false;
                        o.localBounds = sk.localBounds;
                        var mats = new Material[sk.sharedMesh.subMeshCount];
                        for (int i = 0; i < mats.Length; i++) mats[i] = outlineMat;
                        o.sharedMaterials = mats;
                        o.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        o.receiveShadows = false;
                        go.transform.SetParent(outline.transform, true);
                        // 뼈를 따라가야 하므로 부모 계층은 바뀌어도 된다 (스킨드 메시는 뼈 위치로 그린다)
                    }
                }
            }
            outline.SetActive(true);
        }

        /// <summary>테두리가 켜져 있는가 (자동 점검용)</summary>
        public bool OutlineOn => outline != null && outline.activeSelf;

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
