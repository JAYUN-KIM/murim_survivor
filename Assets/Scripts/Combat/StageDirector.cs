using System;
using System.Collections.Generic;
using Murim.Movement;
using UnityEngine;

namespace Murim.Combat
{
    /// <summary>
    /// 단계 하나의 진행: 10분을 버티면 잔챙이가 사라지고 보스가 나온다. 보스를 잡으면 단계 끝.
    /// 그 사이 맵 곳곳에 보물 상자(무기), 금빛 테두리의 에픽 몬스터(잡으면 무기), 기연 자리(기연)가 나타난다.
    /// 적을 잡을 때마다 공적(스킬트리 재화)이 쌓인다.
    /// </summary>
    public class StageDirector : MonoBehaviour
    {
        public CombatSettings settings;
        public EnemySpawner spawner;
        public PlayerCombat combat;
        public PlayerHealth health;

        [Header("단계 맵")]
        public StageMap[] maps;
        [Tooltip("자동 점검·연습용 원래 맵 (단계 맵을 켜면 끈다)")] public GameObject practiceLevel;
        public Light sun;
        public Murim.CameraRig.ThirdPersonCamera cameraRig;
        public StageMap Map { get; private set; }

        /// <summary>그 단계의 맵만 켜고, 빛·안개·등장 범위·내비메시·출발 자리를 맞춘다. 0이면 원래 수련장</summary>
        public void UseMap(int stage)
        {
            StageMap pick = null;
            if (maps != null)
                foreach (var m in maps)
                {
                    if (m == null) continue;
                    bool on = m.stage == stage;
                    m.gameObject.SetActive(on);
                    if (on) pick = m;
                }
            if (practiceLevel != null) practiceLevel.SetActive(pick == null);
            Map = pick;
            StageMap.SetActive(pick);
            ClearPickups();
            if (pick == null)
            {
                if (practiceDefaults.valid) { practiceDefaults.lighting.ApplyLighting(sun); spawner.UseArea(null, practiceDefaults.min, practiceDefaults.max, practiceDefaults.nav); }
                combat.motor.FallLimit = -30f;
                return;
            }
            if (!practiceDefaults.valid) RememberPractice();
            pick.ApplyLighting(sun);
            spawner.UseArea(pick, pick.areaMin, pick.areaMax, pick.navBounds);
            combat.motor.FallLimit = pick.fallY;
            combat.motor.Place(pick.spawn.position, pick.spawn.rotation);
            if (cameraRig != null) { cameraRig.Yaw = pick.spawn.eulerAngles.y; cameraRig.Pitch = 16f; }
        }

        struct PracticeDefaults { public bool valid; public Vector2 min, max; public Bounds nav; public StageMap lighting; }
        PracticeDefaults practiceDefaults;

        /// <summary>처음 단계 맵으로 바꾸기 전에 수련장 설정을 적어 둔다 (자동 점검이 돌아올 때 쓴다)</summary>
        void RememberPractice()
        {
            var go = new GameObject("PracticeLighting");
            go.transform.SetParent(transform);
            var l = go.AddComponent<StageMap>();
            if (sun != null) { l.sunEuler = sun.transform.eulerAngles; l.sunColor = sun.color; l.sunIntensity = sun.intensity; }
            l.ambientSky = RenderSettings.ambientSkyColor; l.ambientEquator = RenderSettings.ambientEquatorColor; l.ambientGround = RenderSettings.ambientGroundColor;
            l.fogColor = RenderSettings.fogColor; l.fogStart = RenderSettings.fogStartDistance; l.fogEnd = RenderSettings.fogEndDistance;
            l.skybox = RenderSettings.skybox;
            practiceDefaults = new PracticeDefaults { valid = true, min = spawner.areaMin, max = spawner.areaMax, nav = spawner.navBounds, lighting = l };
        }

        public StageDef Stage { get; private set; } = Stages.Get(1);
        public bool Running { get; private set; }
        /// <summary>시간이 흘러 일이 일어나는가 (자동 점검은 끄고 직접 부른다)</summary>
        public bool Timeline { get; set; } = true;
        public float Remaining => Mathf.Max(0f, settings.stageDuration - spawner.Elapsed);
        public bool BossOut { get; private set; }
        public Enemy Boss { get; private set; }
        public bool BossDefeated { get; private set; }
        public int RunMerit => Mathf.FloorToInt(merit);
        public int ChestsOpened { get; private set; }
        public int WeaponsFound { get; private set; }
        public int DismissedAtBoss { get; private set; }
        /// <summary>기연을 하나 골라야 한다 (두 칸이 다 찼을 때)</summary>
        public Boon PendingBoon { get; private set; } = Boon.None;
        public bool ChoosingBoon => PendingBoon != Boon.None;

        public event Action<string, Color> Announced;
        public event Action Cleared;

        float merit, clearTimer = -1f;
        int nextChest, nextEpic, nextBoon;
        readonly System.Random rng = new System.Random();
        readonly List<Pickup> pickups = new List<Pickup>();
        Material glow, wood;

        static readonly Color Gold = new Color(1f, 0.82f, 0.3f);
        static readonly Color Jade = new Color(0.4f, 1f, 0.75f);

        void OnEnable() { Enemy.Killed += OnKilled; }
        void OnDisable() { Enemy.Killed -= OnKilled; }

        /// <summary>단계를 시작한다. 들고 온 무기·기연을 손에 쥔다</summary>
        public void Begin(int stage, bool timeline)
        {
            Stage = Stages.Get(stage);
            Timeline = timeline;
            spawner.Stage = Stage;
            spawner.ResetRun();
            health.ContactScale = Stage.damage;
            merit = 0f;
            clearTimer = -1f;
            BossOut = BossDefeated = false;
            Boss = null;
            nextChest = nextEpic = nextBoon = 0;
            ChestsOpened = WeaponsFound = 0;
            PendingBoon = Boon.None;
            combat.SetWeapon(Progress.Weapon);
            combat.SetBoon(0, Progress.BoonAt(0));
            combat.SetBoon(1, Progress.BoonAt(1));
            combat.ResetRun();
            health.HealFull();
            Running = true;
        }

        public void Stop() { Running = false; }

        void Update()
        {
            if (!Running) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            float t = spawner.Elapsed;
            if (Timeline)
            {
                if (nextChest < settings.chestTimes.Length && t >= settings.chestTimes[nextChest]) { nextChest++; SpawnChest(); }
                if (nextEpic < settings.epicTimes.Length && t >= settings.epicTimes[nextEpic]) { nextEpic++; SpawnEpic(); }
                if (nextBoon < settings.boonTimes.Length && t >= settings.boonTimes[nextBoon]) { nextBoon++; SpawnBoonSite(); }
                if (!BossOut && t >= settings.stageDuration) SummonBoss();
            }
            UpdatePickups(dt);
            if (clearTimer >= 0f)
            {
                clearTimer -= dt;
                if (clearTimer < 0f) { Running = false; Cleared?.Invoke(); }
            }
        }

        // ------------------------------------------------------------------ 공적
        void OnKilled(Enemy e)
        {
            if (!Running) return;
            int b = e.IsBoss ? settings.meritBoss : e.IsEpic ? settings.meritEpic : e.Kind == EnemyKind.Elite ? settings.meritElite : settings.meritNormal;
            merit += b * Stage.merit * SkillTree.MeritMul * (combat.HasBoon(Boon.Hyangnang) ? 1.5f : 1f);
            if (e.IsEpic) DropWeapon(e.Position, Gear.Roll(Stage.number, true, rng));
            if (e.IsBoss && !BossDefeated)
            {
                BossDefeated = true;
                Announced?.Invoke($"{Stage.boss} 격파!", Gold);
                HitFeel.Shake(0.6f, Vector3.down * 0.2f);
                clearTimer = 2.5f;
            }
        }

        public void AddMerit(float m) => merit += m;

        // ------------------------------------------------------------------ 보스
        /// <summary>10분: 잔챙이는 물러나고 보스가 나온다</summary>
        public Enemy SummonBoss()
        {
            BossOut = true;
            spawner.BossPhase = true;
            DismissedAtBoss = spawner.DismissAll();
            Vector3 p;
            if (!spawner.FindSpawnPoint(out p, 11f, 16f) && !spawner.FindSpawnPoint(out p, 6f, 24f)) p = combat.transform.position + combat.transform.forward * 10f;
            Boss = spawner.SpawnAt(p, EnemyKind.Boss);
            Boss.Title = Stage.boss;
            SwordFx.GroundRing(Boss.Position, 6f, new Color(1f, 0.2f, 0.2f, 0.9f), combat.Glow);
            HitFeel.Shake(0.5f, Vector3.down * 0.15f);
            Announced?.Invoke($"{Stage.boss}이(가) 나타났다!", new Color(1f, 0.35f, 0.3f));
            return Boss;
        }

        // ------------------------------------------------------------------ 에픽 몬스터
        public Enemy SpawnEpic()
        {
            if (!spawner.FindSpawnPoint(out Vector3 p)) return null;
            var e = spawner.SpawnAt(p, EnemyKind.Epic);
            Announced?.Invoke("금빛 기운을 두른 에픽 마교도가 나타났다", Gold);
            return e;
        }

        // ------------------------------------------------------------------ 줍는 것 (상자·무기·기연)
        enum PickKind { Chest, Weapon, Boon }

        class Pickup
        {
            public PickKind kind;
            public Grade grade;
            public Transform root, spin, lid;
            public float t, openTimer = -1f;
            public bool done;
        }

        /// <summary>줍지 않은 상자 수 (HUD·점검)</summary>
        public int ChestsOnMap { get { int n = 0; foreach (var p in pickups) if (p.kind == PickKind.Chest && p.openTimer < 0f) n++; return n; } }
        public int WeaponsOnMap { get { int n = 0; foreach (var p in pickups) if (p.kind == PickKind.Weapon) n++; return n; } }
        public int BoonsOnMap { get { int n = 0; foreach (var p in pickups) if (p.kind == PickKind.Boon) n++; return n; } }
        /// <summary>가장 가까운 줍는 것의 위치 (HUD 방향 표시)</summary>
        public bool NearestPickup(out Vector3 pos, out Color color)
        {
            pos = default; color = Gold;
            float best = float.MaxValue;
            foreach (var p in pickups)
            {
                if (p.done || p.openTimer >= 0f) continue;
                float d = (p.root.position - combat.transform.position).sqrMagnitude;
                if (d < best) { best = d; pos = p.root.position; color = p.kind == PickKind.Boon ? Jade : p.kind == PickKind.Weapon ? Gear.GradeColor(p.grade) : Gold; }
            }
            return best < float.MaxValue;
        }

        Material GlowMat()
        {
            if (glow == null) glow = combat.Glow;
            return glow;
        }

        Material WoodMat()
        {
            if (wood == null)
            {
                wood = new Material(combat.bladeMaterial != null ? combat.bladeMaterial : new Material(Shader.Find("Standard")));
                wood.color = new Color(0.42f, 0.24f, 0.12f);
                wood.SetFloat("_Metallic", 0f);
                wood.SetFloat("_Glossiness", 0.25f);
            }
            return wood;
        }

        public void SpawnChest()
        {
            if (!spawner.FindSpawnPoint(out Vector3 p, 9f, 22f)) return;
            SpawnChestAt(p);
            Announced?.Invoke("어딘가에 보물 상자가 나타났다", Gold);
        }

        public void SpawnChestAt(Vector3 p)
        {
            var root = new GameObject("Chest").transform;
            root.position = p;
            root.rotation = Quaternion.Euler(0f, rng.Next(360), 0f);
            Box(root, new Vector3(0f, 0.28f, 0f), new Vector3(0.9f, 0.56f, 0.6f), WoodMat());
            var lidPivot = new GameObject("LidPivot").transform;
            lidPivot.SetParent(root, false);
            lidPivot.localPosition = new Vector3(0f, 0.56f, -0.3f);
            Box(lidPivot, new Vector3(0f, 0.1f, 0.3f), new Vector3(0.94f, 0.2f, 0.64f), WoodMat());
            var trim = new Material(WoodMat()) { color = new Color(0.95f, 0.75f, 0.3f) };
            trim.SetFloat("_Metallic", 0.8f);
            Box(root, new Vector3(0f, 0.28f, 0.305f), new Vector3(0.95f, 0.08f, 0.02f), trim);
            Box(root, new Vector3(0f, 0.45f, 0.31f), new Vector3(0.12f, 0.14f, 0.03f), trim);
            Beam(root, Gold, 7f, 0.55f);
            pickups.Add(new Pickup { kind = PickKind.Chest, root = root, lid = lidPivot });
        }

        void DropWeapon(Vector3 at, Grade g)
        {
            var root = new GameObject("WeaponDrop").transform;
            at.y = Mathf.Max(at.y, 0f);
            root.position = at;
            var spin = new GameObject("Spin").transform;
            spin.SetParent(root, false);
            spin.localPosition = Vector3.up * 0.9f;
            var mf = spin.gameObject.AddComponent<MeshFilter>();
            mf.sharedMesh = BladeMesh(Gear.GradeColor(g));
            var mr = spin.gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GlowMat();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Beam(root, Gear.GradeColor(g), 5f + (int)g, 0.45f + 0.08f * (int)g);
            pickups.Add(new Pickup { kind = PickKind.Weapon, grade = g, root = root, spin = spin });
            Announced?.Invoke($"{Gear.Label(g)}이(가) 떨어졌다", Gear.GradeColor(g));
        }

        public void SpawnBoonSite()
        {
            if (!spawner.FindSpawnPoint(out Vector3 p, 10f, 22f)) return;
            SpawnBoonAt(p);
            Announced?.Invoke("기연의 기운이 느껴진다", Jade);
        }

        public void SpawnBoonAt(Vector3 p)
        {
            var root = new GameObject("BoonSite").transform;
            root.position = p;
            var spin = new GameObject("Orb").transform;
            spin.SetParent(root, false);
            spin.localPosition = Vector3.up * 1.1f;
            var mf = spin.gameObject.AddComponent<MeshFilter>();
            mf.sharedMesh = OrbMesh(Jade);
            var mr = spin.gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GlowMat();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Beam(root, Jade, 9f, 0.7f);
            SwordFx.GroundRing(p, 2.2f, Jade, GlowMat());
            pickups.Add(new Pickup { kind = PickKind.Boon, root = root, spin = spin });
        }

        void UpdatePickups(float dt)
        {
            Vector3 me = combat.transform.position;
            for (int i = pickups.Count - 1; i >= 0; i--)
            {
                var p = pickups[i];
                p.t += dt;
                if (p.spin != null)
                {
                    p.spin.Rotate(0f, 90f * dt, 0f, Space.World);
                    p.spin.localPosition = new Vector3(0f, (p.kind == PickKind.Boon ? 1.1f : 0.9f) + Mathf.Sin(p.t * 2.2f) * 0.12f, 0f);
                }
                if (p.openTimer >= 0f)
                {
                    // 상자: 뚜껑이 젖혀지고 잠시 뒤 사라진다
                    p.openTimer += dt;
                    if (p.lid != null) p.lid.localRotation = Quaternion.Euler(-110f * Mathf.Clamp01(p.openTimer / 0.25f), 0f, 0f);
                    if (p.openTimer > 1.6f) { Destroy(p.root.gameObject); pickups.RemoveAt(i); }
                    continue;
                }
                Vector3 d = p.root.position - me;
                if (Mathf.Abs(d.y) > 2.5f) continue;
                d.y = 0f;
                if (d.sqrMagnitude > 1.8f * 1.8f || health.Dead) continue;
                switch (p.kind)
                {
                    case PickKind.Chest:
                        p.openTimer = 0f;
                        ChestsOpened++;
                        foreach (Transform c in p.root) if (c.name == "Beam") c.gameObject.SetActive(false);
                        Grade g = Gear.Roll(Stage.number, false, rng);
                        SwordFx.GroundRing(p.root.position, 2.4f, Gear.GradeColor(g), GlowMat());
                        HitFeel.Spark(p.root.position + Vector3.up * 0.8f, Vector3.up, Gear.GradeColor(g), 1.4f, true);
                        TakeWeapon(g);
                        break;
                    case PickKind.Weapon:
                        TakeWeapon(p.grade);
                        SwordFx.GroundRing(p.root.position, 2f, Gear.GradeColor(p.grade), GlowMat());
                        Destroy(p.root.gameObject);
                        pickups.RemoveAt(i);
                        break;
                    case PickKind.Boon:
                        if (ChoosingBoon) break;
                        Destroy(p.root.gameObject);
                        pickups.RemoveAt(i);
                        OfferBoon(Gear.RollBoon(combat.Boons[0], combat.Boons[1], rng));
                        break;
                }
            }
        }

        /// <summary>무기를 손에 쥔다: 지금보다 좋으면 바꾸고, 아니면 공적으로 바꾼다</summary>
        public void TakeWeapon(Grade g)
        {
            WeaponsFound++;
            if (g > combat.Weapon)
            {
                combat.SetWeapon(g);
                Announced?.Invoke($"{Gear.Label(g)} 획득!  공격력 ×{Gear.DamageMul[(int)g]:0.00}", Gear.GradeColor(g));
            }
            else
            {
                int m = Mathf.RoundToInt(8f * ((int)g + 1) * Stage.merit);
                merit += m;
                Announced?.Invoke($"{Gear.Label(g)} — 지금 검이 낫다. 공적 +{m}", Gear.GradeColor(g));
            }
        }

        /// <summary>기연을 얻는다: 빈 칸이 있으면 바로, 두 칸이 다 찼으면 바꿀 칸을 고른다</summary>
        public void OfferBoon(Boon b)
        {
            var d = Gear.Get(b);
            for (int s = 0; s < 2; s++)
                if (combat.Boons[s] == Boon.None)
                {
                    combat.SetBoon(s, b);
                    Announced?.Invoke($"기연 · {d.name} — {d.effect}", d.color);
                    return;
                }
            PendingBoon = b;
            GameUi.Modal = true;
            Time.timeScale = 0f;
        }

        /// <summary>기연 고르기: 0·1 = 그 칸과 바꾼다, -1 = 두고 간다</summary>
        public void ChooseBoon(int slot)
        {
            if (!ChoosingBoon) return;
            if (slot == 0 || slot == 1)
            {
                var d = Gear.Get(PendingBoon);
                combat.SetBoon(slot, PendingBoon);
                Announced?.Invoke($"기연 · {d.name} — {d.effect}", d.color);
            }
            PendingBoon = Boon.None;
            GameUi.Modal = false;
            Time.timeScale = 1f;
        }

        // ------------------------------------------------------------------ 모양 만들기 (외부 파일 없이)
        static Transform Box(Transform parent, Vector3 localPos, Vector3 size, Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = m;
            return go.transform;
        }

        /// <summary>하늘로 솟는 빛기둥 (아래가 짙고 위로 갈수록 옅다). 멀리서도 어디 있는지 보인다</summary>
        void Beam(Transform parent, Color c, float height, float width)
        {
            var go = new GameObject("Beam");
            go.transform.SetParent(parent, false);
            var mf = go.AddComponent<MeshFilter>();
            var vs = new List<Vector3>();
            var cs = new List<Color>();
            var ts = new List<int>();
            for (int k = 0; k < 3; k++)
            {
                float a = k * 60f * Mathf.Deg2Rad;
                Vector3 r = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * width * 0.5f;
                int o = vs.Count;
                Color b = new Color(c.r, c.g, c.b, 0.55f), top = new Color(c.r, c.g, c.b, 0f), edge = new Color(c.r, c.g, c.b, 0f);
                vs.Add(-r); cs.Add(edge);
                vs.Add(Vector3.zero); cs.Add(b);
                vs.Add(r); cs.Add(edge);
                vs.Add(-r * 0.4f + Vector3.up * height); cs.Add(top);
                vs.Add(Vector3.up * height); cs.Add(top);
                vs.Add(r * 0.4f + Vector3.up * height); cs.Add(top);
                int[] q = { 0, 1, 4, 0, 4, 3, 1, 2, 5, 1, 5, 4 };
                foreach (int i in q) ts.Add(o + i);
                for (int i = 0; i < q.Length; i += 3) { ts.Add(o + q[i]); ts.Add(o + q[i + 2]); ts.Add(o + q[i + 1]); } // 뒷면
            }
            var m = new Mesh { name = "Beam" };
            m.SetVertices(vs); m.SetColors(cs); m.SetTriangles(ts, 0);
            m.RecalculateBounds();
            mf.sharedMesh = m;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GlowMat();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        /// <summary>떠서 도는 검 모양 빛 (등급 색)</summary>
        static Mesh BladeMesh(Color c)
        {
            Color w = new Color(1f, 1f, 1f, 0.9f), e = new Color(c.r, c.g, c.b, 0.85f);
            var vs = new[]
            {
                new Vector3(0f, -0.55f, 0f), new Vector3(0.09f, 0.1f, 0f), new Vector3(0f, 0.75f, 0f), new Vector3(-0.09f, 0.1f, 0f),
                new Vector3(0f, 0.1f, 0.09f), new Vector3(0f, 0.1f, -0.09f),
                new Vector3(-0.22f, -0.32f, 0f), new Vector3(0.22f, -0.32f, 0f), new Vector3(0f, -0.28f, 0f),
            };
            var cs = new[] { e, e, w, e, e, e, e, e, w };
            var ts = new[] { 0, 1, 2, 0, 2, 3, 0, 3, 2, 0, 2, 1, 0, 4, 2, 0, 2, 5, 0, 5, 2, 0, 2, 4, 6, 7, 8, 6, 8, 7 };
            var m = new Mesh { name = "Blade", vertices = vs, colors = cs, triangles = ts };
            m.RecalculateBounds();
            return m;
        }

        /// <summary>기연 구슬: 겹친 마름모 빛</summary>
        static Mesh OrbMesh(Color c)
        {
            var vs = new List<Vector3>();
            var cs = new List<Color>();
            var ts = new List<int>();
            for (int k = 0; k < 4; k++)
            {
                float a = k * 45f * Mathf.Deg2Rad;
                Vector3 r = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.38f;
                int o = vs.Count;
                vs.Add(Vector3.up * 0.42f); cs.Add(new Color(c.r, c.g, c.b, 0f));
                vs.Add(r); cs.Add(new Color(c.r, c.g, c.b, 0f));
                vs.Add(Vector3.zero); cs.Add(new Color(1f, 1f, 1f, 0.95f));
                vs.Add(-r); cs.Add(new Color(c.r, c.g, c.b, 0f));
                vs.Add(Vector3.down * 0.42f); cs.Add(new Color(c.r, c.g, c.b, 0f));
                ts.AddRange(new[] { o, o + 1, o + 2, o, o + 2, o + 3, o + 4, o + 2, o + 1, o + 4, o + 3, o + 2 });
                ts.AddRange(new[] { o, o + 2, o + 1, o, o + 3, o + 2, o + 4, o + 1, o + 2, o + 4, o + 2, o + 3 });
            }
            var m = new Mesh { name = "Orb" };
            m.SetVertices(vs); m.SetColors(cs); m.SetTriangles(ts, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>남은 것 정리 (다음 판)</summary>
        public void ClearPickups()
        {
            foreach (var p in pickups) if (p.root != null) Destroy(p.root.gameObject);
            pickups.Clear();
        }
    }
}
