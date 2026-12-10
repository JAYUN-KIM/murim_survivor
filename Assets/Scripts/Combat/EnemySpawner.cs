using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

namespace Murim.Combat
{
    /// <summary>
    /// 산문 전투의 적 등장. 시작할 때 지형으로 내비메시를 굽고,
    /// 시간이 갈수록 마교도를 더 자주 무리 지어 보낸다. 60초부터 혈귀(빠름), 90초부터 마교 장로(정예).
    /// 처치 수·경과 시간도 여기서 센다.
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
        public int Kills { get; private set; }
        public int EliteKills { get; private set; }
        public float Elapsed { get; private set; }
        public int AliveCount => Enemy.All.Count;
        public int Spawned { get; private set; }

        public event Action<Enemy> EliteSpawned;

        readonly List<Enemy> pool = new List<Enemy>();
        float spawnBudget, nextEliteTime;
        NavMeshDataInstance navInstance;

        void Awake()
        {
            BuildNavMesh();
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
            if (experience == null) return;
            int xp = e.IsElite ? settings.eliteXp : e.IsFast ? 2 : 1;
            xp = Mathf.Max(1, Mathf.RoundToInt(xp * settings.xpMultiplier));
            if (e.IsElite)
                for (int i = 0; i < xp; i++) experience.SpawnOrb(e.Position + Vector3.up * 0.5f + Random.insideUnitSphere * 0.8f, 1);
            else experience.SpawnOrb(e.Position + Vector3.up * 0.5f, xp);
        }

        void Update()
        {
            if (Time.deltaTime <= 0f || !AutoSpawn) return;
            Elapsed += Time.deltaTime;

            if (Elapsed >= nextEliteTime)
            {
                nextEliteTime += Mathf.Max(5f, settings.eliteInterval);
                if (FindSpawnPoint(out Vector3 ep)) EliteSpawned?.Invoke(SpawnAt(ep, EnemyKind.Elite));
            }

            float rate = settings.spawnRateStart + settings.spawnRateGrowth * Elapsed;
            spawnBudget += rate * Time.deltaTime;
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
                if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 1.5f, NavMesh.AllAreas) || hit.position.y > 0.5f) hit.position = center;
                bool fast = Elapsed >= settings.fastEnemyStartTime && Random.value < settings.fastEnemyChance;
                SpawnAt(hit.position, fast ? EnemyKind.Fast : EnemyKind.Normal);
            }
        }

        bool FindSpawnPoint(out Vector3 point)
        {
            for (int attempt = 0; attempt < 12; attempt++)
            {
                Vector2 dir = Random.insideUnitCircle.normalized;
                float dist = Random.Range(settings.spawnDistanceMin, settings.spawnDistanceMax);
                Vector3 p = new Vector3(player.position.x + dir.x * dist, 0f, player.position.z + dir.y * dist);
                if (p.x < areaMin.x || p.x > areaMax.x || p.z < areaMin.y || p.z > areaMax.y) continue;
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
            float hp = settings.enemyHp * (1f + settings.enemyHpGrowthPerMinute * minutes);
            float speed = settings.enemySpeed;
            switch (kind)
            {
                case EnemyKind.Fast: hp *= 0.6f; speed *= 1.55f; break;
                case EnemyKind.Elite: hp *= settings.eliteHpMultiplier; speed *= settings.eliteSpeedMultiplier; break;
            }
            e.Activate(pos, player, hp, speed, kind);
            Spawned++;
            return e;
        }

        public void ClearAll()
        {
            foreach (var p in pool) p.gameObject.SetActive(false);
            Enemy.All.Clear();
        }

        /// <summary>자동 점검용: 처치 수만 올린다.</summary>
        public void DebugAddKills(int n) => Kills += n;
    }
}
