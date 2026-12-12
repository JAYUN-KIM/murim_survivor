using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

namespace Murim.Combat
{
    /// <summary>
    /// 산문 전투의 적 등장. 시작할 때 지형으로 내비메시를 굽고,
    /// 시간이 갈수록 마교도를 훨씬 더 자주 무리 지어 보낸다 (9분이면 1분의 열 배쯤). 단계가 오를수록 체력·빈도가 세진다.
    /// 60초부터(2단계부터는 처음부터) 혈귀(빠름), 90초부터 마교 장로(정예). 처치 수·경과 시간도 여기서 센다.
    /// 보스가 나오면(BossPhase) 더 보내지 않는다.
    /// </summary>
    public class EnemySpawner : MonoBehaviour
    {
        public CombatSettings settings;
        public Enemy enemyPrefab;
        public Transform player;
        public Experience experience;
        [Tooltip("등장 가능한 바닥 영역 (외곽 담 안쪽)")] public Vector2 areaMin = new Vector2(-25f, -11.4f);
        public Vector2 areaMax = new Vector2(25f, 33.4f);
        [Tooltip("내비메시를 구울 범위")] public Bounds navBounds = new Bounds(new Vector3(0f, 4f, 11f), new Vector3(60f, 12f, 52f));

        /// <summary>GameFlow가 '전투 중'일 때만 켠다.</summary>
        public bool AutoSpawn { get; set; }
        /// <summary>이번 단계 (체력·등장 빈도 배율)</summary>
        public StageDef Stage { get; set; } = Stages.Get(1);
        /// <summary>보스전: 잔챙이를 더 보내지 않는다 (시간은 그대로 센다)</summary>
        public bool BossPhase { get; set; }
        /// <summary>지금 초당 등장 수 (자동 점검·HUD)</summary>
        public float CurrentRate => settings.spawnRateStart * Stage.rate * RateCurve(Elapsed / 60f);
        public float RateCurve(float minutes) => 1f + settings.spawnRateGrowth * minutes + settings.spawnRateGrowth2 * minutes * minutes;
        public int Kills { get; private set; }
        public int EliteKills { get; private set; }
        /// <summary>
        /// 단계 시계 (초): 일시정지·선택 화면·설정 창을 뺀 실제로 싸운 시간. 보스까지 남은 시간·보상 시각·적 증가가 모두 이것을 본다.
        /// 타격 멈춤(히트스톱)이 게임 시간을 늦춰도 시계는 실제 시간대로 간다 → 많이 베어도 10분은 10분.
        /// </summary>
        public float Elapsed { get; private set; }
        /// <summary>같은 동안 흐른 게임 시간 (타격 멈춤만큼 느리다). 비교·측정용</summary>
        public float ScaledElapsed { get; private set; }

        /// <summary>개발용: 흐른 시간을 t초로 건너뛴다 (보스 바로 보기)</summary>
        public void SkipTo(float t) { if (t > Elapsed) { ScaledElapsed += t - Elapsed; Elapsed = t; nextEliteTime = Mathf.Max(nextEliteTime, t); } }
        public int AliveCount => Enemy.All.Count;
        public int Spawned { get; private set; }

        public event Action<Enemy> EliteSpawned;

        readonly List<Enemy> pool = new List<Enemy>();
        float spawnBudget, nextEliteTime;
        NavMeshDataInstance navInstance;

        void Awake()
        {
            BuildNavMesh();
            BuildFallbacks(player != null ? player.position : Vector3.zero);
            Enemy.All.Clear();
            Enemy.Killed += OnKilled;
            nextEliteTime = settings.eliteStartTime;
        }

        void OnDestroy()
        {
            Enemy.Killed -= OnKilled;
            Enemy.All.Clear();
            if (navInstance.valid) navInstance.Remove();
        }

        /// <summary>단계 맵으로 바꿀 때: 등장 범위·내비메시를 그 맵에 맞춰 다시 만든다. map = null 이면 원래 수련장</summary>
        public void UseArea(StageMap map, Vector2 min, Vector2 max, Bounds nav)
        {
            ClearAll();
            Map = map;
            areaMin = min;
            areaMax = max;
            navBounds = nav;
            if (navInstance.valid) navInstance.Remove();
            Physics.SyncTransforms();
            BuildNavMesh();
            BuildFallbacks(map != null ? map.spawn.position : player.position);
        }

        /// <summary>지금 쓰는 단계 맵 (없으면 수련장: 높이 0 바닥에만 나온다)</summary>
        public StageMap Map { get; private set; }
        NavMeshPath probePath;

        void BuildNavMesh()
        {
            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(navBounds, GameLayers.World, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
            var build = NavMesh.GetSettingsByID(0);
            build.agentRadius = 0.4f;
            build.agentHeight = 1.8f;
            build.agentClimb = 0.4f;
            build.agentSlope = 45f;
            var data = NavMeshBuilder.BuildNavMeshData(build, sources, navBounds, Vector3.zero, Quaternion.identity);
            navInstance = NavMesh.AddNavMeshData(data);
        }

        void OnKilled(Enemy e)
        {
            Kills++;
            if (e.IsElite) EliteKills++;
            if (experience == null || e.IsBoss) return;
            int xp = e.IsElite ? settings.eliteXp : e.IsFast ? 2 : 1;
            xp = Mathf.Max(1, Mathf.RoundToInt(xp * settings.xpMultiplier));
            if (e.IsElite)
                for (int i = 0; i < xp; i++) experience.SpawnOrb(e.Position + Vector3.up * 0.5f + Random.insideUnitSphere * 0.8f, 1);
            else experience.SpawnOrb(e.Position + Vector3.up * 0.5f, xp);
        }

        void Update()
        {
            if (Time.deltaTime <= 0f) return;
            TrackReachable();
            if (!AutoSpawn) return;
            if (!GameUi.Modal && !GameUi.PanelOpen) Elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.25f);
            ScaledElapsed += Time.deltaTime;
            if (BossPhase) return;

            if (Elapsed >= nextEliteTime)
            {
                nextEliteTime += Mathf.Max(5f, settings.eliteInterval);
                if (FindSpawnPoint(out Vector3 ep)) EliteSpawned?.Invoke(SpawnAt(ep, EnemyKind.Elite));
            }

            spawnBudget += CurrentRate * Time.deltaTime;
            int group = Random.Range(settings.groupMin, settings.groupMax + 1);
            if (spawnBudget < group) return;
            spawnBudget -= group;
            SpawnGroup(group);
        }

        void SpawnGroup(int count)
        {
            if (!FindSpawnPoint(out Vector3 center)) return;
            for (int i = 0; i < count && AliveCount < settings.maxAlive; i++)
            {
                Vector2 jitter = Random.insideUnitCircle * 2.2f;
                Vector3 p = center + new Vector3(jitter.x, 0f, jitter.y);
                if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 1.5f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - center.y) > 0.6f) hit.position = center;
                bool fast = (Elapsed >= settings.fastEnemyStartTime || Stage.number >= 2) && Random.value < settings.fastEnemyChance;
                SpawnAt(hit.position, fast ? EnemyKind.Fast : EnemyKind.Normal);
            }
        }

        public bool FindSpawnPoint(out Vector3 point) => FindSpawnPoint(out point, settings.spawnDistanceMin, settings.spawnDistanceMax);

        /// <summary>자동 점검용: 다음 n번의 위치 찾기를 일부러 실패시킨다 (예비 위치로 이어지는지 본다)</summary>
        public int DebugFailSearches { get; set; }

        /// <summary>플레이어에서 dmin~dmax 떨어진 바닥 (담·누각 위 제외)</summary>
        public bool FindSpawnPoint(out Vector3 point, float dmin, float dmax)
        {
            if (DebugFailSearches > 0) { DebugFailSearches--; point = default; return false; }
            for (int attempt = 0; attempt < 12; attempt++)
            {
                Vector2 dir = Random.insideUnitCircle.normalized;
                float dist = Random.Range(dmin, dmax);
                Vector3 p = new Vector3(player.position.x + dir.x * dist, 0f, player.position.z + dir.y * dist);
                if (p.x < areaMin.x || p.x > areaMax.x || p.z < areaMin.y || p.z > areaMax.y) continue;
                if (Map != null)
                {
                    if (FloorPoint(p, out point)) return true;
                    continue;
                }
                // 바닥(높이 0 근처)에만. 담·누각 위의 섬은 제외
                if (NavMesh.SamplePosition(p, out NavMeshHit hit, 1.2f, NavMesh.AllAreas) && hit.position.y < 0.5f)
                {
                    point = hit.position;
                    return true;
                }
            }
            point = default;
            return false;
        }

        /// <summary>단계 맵: 위에서 내려다봐 처음 닿는 곳이 바닥(WalkFloor)이고, 내비메시가 있고, 플레이어 쪽으로 길이 이어지는 곳</summary>
        bool FloorPoint(Vector3 p, out Vector3 point)
        {
            point = default;
            float top = navBounds.max.y + 5f;
            if (!Physics.Raycast(new Vector3(p.x, top, p.z), Vector3.down, out RaycastHit rh, navBounds.size.y + 20f, GameLayers.World, QueryTriggerInteraction.Ignore)) return false;
            if (rh.collider.GetComponentInParent<WalkFloor>() == null) return false;
            if (!NavMesh.SamplePosition(rh.point, out NavMeshHit hit, 1.0f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - rh.point.y) > 0.6f) return false;
            // 끊긴 섬(지붕 위, 막힌 마당)에 나오면 다가오지 못한다.
            // 플레이어가 지붕·공중(경공)에 있으면 마지막으로 딛은 길찾기 바닥을 기준으로 본다
            if (!PathTo(hit.position, PlayerGround())) return false;
            point = hit.position;
            return true;
        }

        bool PathTo(Vector3 from, Vector3 to)
        {
            if (probePath == null) probePath = new NavMeshPath();
            return NavMesh.CalculatePath(from, to, NavMesh.AllAreas, probePath) && probePath.status == NavMeshPathStatus.PathComplete;
        }

        // ------------------------------------------------------------------ 플레이어가 마지막으로 딛은 길찾기 바닥 · 예비 위치
        Vector3 reachable;
        bool hasReachable;
        float reachTimer;
        readonly List<Vector3> fallbacks = new List<Vector3>();
        /// <summary>이 맵에서 미리 확인해 둔 예비 등장 자리 (출발 자리와 길이 이어진 바닥)</summary>
        public IReadOnlyList<Vector3> Fallbacks => fallbacks;
        /// <summary>예비 자리를 쓴 횟수 (점검·측정)</summary>
        public int FallbackUses { get; private set; }

        /// <summary>플레이어 발밑 길찾기 바닥. 공중·지붕 위면 마지막으로 딛은 바닥</summary>
        public Vector3 PlayerGround()
        {
            if (NavMesh.SamplePosition(player.position, out NavMeshHit h, 1.6f, NavMesh.AllAreas) && Mathf.Abs(h.position.y - player.position.y) < 1.4f) return h.position;
            if (hasReachable) return reachable;
            if (NavMesh.SamplePosition(player.position, out h, 4f, NavMesh.AllAreas)) return h.position;
            return player.position;
        }

        void TrackReachable()
        {
            reachTimer -= Time.unscaledDeltaTime;
            if (reachTimer > 0f || player == null) return;
            reachTimer = 0.2f;
            if (NavMesh.SamplePosition(player.position, out NavMeshHit h, 1.2f, NavMesh.AllAreas) && Mathf.Abs(h.position.y - player.position.y) < 1.2f)
            {
                reachable = h.position;
                hasReachable = true;
            }
        }

        /// <summary>맵을 바꿀 때: 맵 곳곳의 바닥 중 출발 자리와 길이 이어진 곳을 예비 자리로 적어 둔다</summary>
        void BuildFallbacks(Vector3 home)
        {
            fallbacks.Clear();
            hasReachable = NavMesh.SamplePosition(home, out NavMeshHit hh, 3f, NavMesh.AllAreas);
            if (hasReachable) reachable = hh.position;
            if (!hasReachable) return;
            float w = areaMax.x - areaMin.x, d = areaMax.y - areaMin.y;
            float step = Mathf.Max(6f, Mathf.Max(w, d) / 16f);
            for (float x = areaMin.x + step * 0.5f; x < areaMax.x; x += step)
                for (float z = areaMin.y + step * 0.5f; z < areaMax.y; z += step)
                {
                    Vector3 p = new Vector3(x, 0f, z);
                    Vector3 q;
                    if (Map != null)
                    {
                        float top = navBounds.max.y + 5f;
                        if (!Physics.Raycast(new Vector3(x, top, z), Vector3.down, out RaycastHit rh, navBounds.size.y + 20f, GameLayers.World, QueryTriggerInteraction.Ignore)) continue;
                        if (rh.collider.GetComponentInParent<WalkFloor>() == null) continue;
                        if (!NavMesh.SamplePosition(rh.point, out NavMeshHit nh, 1.0f, NavMesh.AllAreas) || Mathf.Abs(nh.position.y - rh.point.y) > 0.6f) continue;
                        q = nh.position;
                    }
                    else
                    {
                        if (!NavMesh.SamplePosition(p, out NavMeshHit nh, 1.2f, NavMesh.AllAreas) || nh.position.y > 0.5f) continue;
                        q = nh.position;
                    }
                    if (PathTo(q, reachable)) fallbacks.Add(q);
                }
        }

        /// <summary>
        /// 예비 자리: 플레이어에서 dmin~dmax에 가까운 순으로, 지금 플레이어(또는 마지막으로 딛은 바닥)까지 길이 이어지는 곳.
        /// 그래도 없으면 플레이어 발밑 바닥 둘레.
        /// </summary>
        public bool FallbackPoint(out Vector3 point, float dmin, float dmax)
        {
            Vector3 me = PlayerGround();
            float want = (dmin + dmax) * 0.5f;
            var order = new List<Vector3>(fallbacks);
            order.Sort((a, b) => Score(a).CompareTo(Score(b)));
            float Score(Vector3 a)
            {
                float dd = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(me.x, me.z));
                return dd < dmin * 0.5f ? 1e6f + dd : Mathf.Abs(dd - want);
            }
            int tries = 0;
            foreach (var a in order)
            {
                if (++tries > 40) break;
                if (!PathTo(a, me)) continue;
                point = a;
                FallbackUses++;
                return true;
            }
            // 예비 자리도 막혔다: 발밑 바닥에서 몇 걸음 떨어진 곳
            for (int k = 0; k < 16; k++)
            {
                float ang = k * 0.785f, r = 4f + (k / 8) * 3f;
                Vector3 c = me + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                if (NavMesh.SamplePosition(c, out NavMeshHit h, 2f, NavMesh.AllAreas) && PathTo(h.position, me)) { point = h.position; FallbackUses++; return true; }
            }
            point = me;
            FallbackUses++;
            return NavMesh.SamplePosition(me, out _, 1f, NavMesh.AllAreas);
        }

        /// <summary>자동 점검용: 맵에서 적이 나올 수 있는 곳 하나 (플레이어 거리 무관)</summary>
        public bool DebugFloorPoint(Vector3 p, out Vector3 point) => FloorPoint(p, out point);

        /// <summary>지정 위치에 마교도 한 명. 자동 점검과 디버그에서도 쓴다.</summary>
        public Enemy SpawnAt(Vector3 pos, EnemyKind kind = EnemyKind.Normal)
        {
            if (NavMesh.SamplePosition(pos, out NavMeshHit hit, 2f, NavMesh.AllAreas)) pos = hit.position;
            Enemy e = null;
            foreach (var p in pool)
                if (!p.gameObject.activeSelf) { e = p; break; }
            if (e == null)
            {
                e = Instantiate(enemyPrefab, pos, Quaternion.identity, transform);
                pool.Add(e);
            }
            float minutes = Elapsed / 60f;
            float hp = settings.enemyHp * Stage.hp * (1f + settings.enemyHpGrowthPerMinute * minutes);
            float speed = settings.enemySpeed;
            switch (kind)
            {
                case EnemyKind.Fast: hp *= 0.6f; speed *= 1.55f; break;
                case EnemyKind.Elite: hp *= settings.eliteHpMultiplier; speed *= settings.eliteSpeedMultiplier; break;
                case EnemyKind.Epic: hp *= settings.eliteHpMultiplier * 1.5f; speed *= 0.95f; break;
                case EnemyKind.Boss:
                    hp = settings.enemyHp * Stage.hp * settings.bossHpMultiplier;
                    speed *= 0.75f;
                    break;
            }
            e.Activate(pos, player, hp, speed, kind);
            Spawned++;
            return e;
        }

        /// <summary>보스가 나올 때: 살아 있는 잔챙이를 보상 없이 물린다</summary>
        public int DismissAll()
        {
            int n = 0;
            for (int i = Enemy.All.Count - 1; i >= 0; i--)
            {
                var e = Enemy.All[i];
                if (e.IsBoss) continue;
                e.Dismiss();
                n++;
            }
            return n;
        }

        /// <summary>새 단계: 시간·처치 수를 처음부터</summary>
        public void ResetRun()
        {
            Elapsed = ScaledElapsed = 0f;
            Kills = EliteKills = 0;
            spawnBudget = 0f;
            nextEliteTime = settings.eliteStartTime;
            BossPhase = false;
        }

        /// <summary>자동 점검용: 시간을 건너뛴다</summary>
        public void DebugSetElapsed(float t) { Elapsed = t; ScaledElapsed = t; }

        public void ClearAll()
        {
            foreach (var p in pool) p.gameObject.SetActive(false);
            Enemy.All.Clear();
        }

        /// <summary>자동 점검용: 처치 수만 올린다.</summary>
        public void DebugAddKills(int n) => Kills += n;
    }
}
