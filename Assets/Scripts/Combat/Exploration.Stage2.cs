using System.Collections.Generic;
using UnityEngine;

namespace Murim.Combat
{
    /// <summary>
    /// 2단계 출렁다리 계곡 「바람 속의 전언」: 탐험처 셋(거꾸로 우는 풍경 · 답수객의 물길 · 벼랑솔의 약낭)과
    /// 돌발 사건 셋(역풍표행 · 백학의 길 · 잠잠해진 협곡). 맵: 남쪽 둑(높이 0) · 물길(바닥 -4, 여울 비탈 넷씩) · 북쪽 둑(0) · 고원(4),
    /// 다리 셋(가운데·서쪽 출렁다리, 동쪽 널다리). 바람은 동쪽(+x)으로 분다.
    /// </summary>
    public partial class Exploration
    {
        static readonly float[] Stage2Bridges = { 0f, -44f, 46f };
        static readonly Vector3 Wind = Vector3.right;

        void BuildStage2()
        {
            Sites.Add(new WindChimes());
            Sites.Add(new FordStones());
            Sites.Add(new PinePouch());
            Incidents.Add(new LetterRun());
            Incidents.Add(new CranePath());
            Incidents.Add(new StillCanyon());
        }

        /// <summary>계곡의 어느 둑인가: 북쪽(+1) · 남쪽(-1)</summary>
        int Bank(Vector3 p) => p.z - director.Map.transform.position.z > 0f ? 1 : -1;

        float NearestBridge(Vector3 p)
        {
            float lx = p.x - director.Map.transform.position.x, best = Stage2Bridges[0];
            foreach (float b in Stage2Bridges) if (Mathf.Abs(b - lx) < Mathf.Abs(best - lx)) best = b;
            return best;
        }

        /// <summary>바닥 높이 (위에서 내려다봐 처음 닿는 곳)</summary>
        bool Drop(Vector3 at, out Vector3 hit)
        {
            hit = default;
            if (!Physics.Raycast(new Vector3(at.x, at.y + 12f, at.z), Vector3.down, out RaycastHit h, 30f, GameLayers.World, QueryTriggerInteraction.Ignore)) return false;
            hit = h.point;
            return true;
        }

        /// <summary>공중 대시 +1 (백학의 길): 단계 시계 기준으로 끝난다</summary>
        public float DashBonusTime => dashOn ? Mathf.Max(0f, dashEnd - clockNow) : 0f;
        float dashEnd, clockNow;
        bool dashOn;

        internal void GiveDashBonus(string from, float seconds)
        {
            dashEnd = Mathf.Max(dashEnd, clockNow + seconds);
            dashOn = true;
            Combat.ExploreAirDashes = 1;
            Combat.ApplyPassives();
            RewardsGiven++;
            RewardLog.Add("Dash");
            director.Announce($"{from} · {seconds:0}초 동안 공중 대시 +1", Jade);
        }

        void TickDashBonus()
        {
            if (dashOn && clockNow >= dashEnd) ClearDashBonus();
        }

        void ClearDashBonus()
        {
            dashOn = false;
            dashEnd = 0f;
            if (Combat == null || Combat.ExploreAirDashes == 0) return;
            Combat.ExploreAirDashes = 0;
            Combat.ApplyPassives();
        }

        /// <summary>깃털·리본 같은 천 조각 (기운 방향 = dir)</summary>
        static Transform Ribbon(Transform parent, Vector3 lp, Vector3 dir, Color c, float len = 0.7f)
        {
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            var r = ExploreProps.Part(parent, "Cube.fbx", lp, new Vector3(0.05f, 0.12f, len), c, false, new Vector3(18f, yaw, 0f));
            r.localPosition += Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * len * 0.5f;
            return r;
        }

        // ================================================================== 탐험처 A: 거꾸로 우는 풍경 (신호 읽기)
        class WindChimes : Site
        {
            class Chime { public Vector3 pos; public Transform bell, cloth; public bool reverse, warned; }
            readonly List<Chime> chimes = new List<Chime>();
            float t;

            public WindChimes() { name = "거꾸로 우는 풍경"; }

            public override bool Build()
            {
                chimes.Clear();
                int rev = x.rng.Next(Stage2Bridges.Length);
                for (int i = 0; i < Stage2Bridges.Length; i++)
                {
                    if (!x.Floor(x.L(Stage2Bridges[i] - 3.8f, 0f, -8.8f), 2.5f, out Vector3 p)) continue;
                    var root = Keep(ExploreProps.Root("풍경", p)).transform;
                    ExploreProps.Part(root, "Cube.fbx", new Vector3(0f, 1.4f, 0f), new Vector3(0.1f, 2.8f, 0.1f), ExploreProps.Wood, false);
                    ExploreProps.Part(root, "Cube.fbx", new Vector3(0f, 2.75f, 0.35f), new Vector3(0.06f, 0.06f, 0.8f), ExploreProps.Wood, false);
                    var bell = ExploreProps.Part(root, "Cylinder.fbx", new Vector3(0f, 2.4f, 0.7f), new Vector3(0.24f, 0.16f, 0.24f), new Color(0.55f, 0.45f, 0.25f), false);
                    bool reverse = i == rev;
                    Vector3 lean = reverse ? -Wind : Wind;
                    var cloth = Ribbon(root, new Vector3(0f, 2.15f, 0.7f), lean, new Color(0.85f, 0.85f, 0.95f));
                    chimes.Add(new Chime { pos = p, bell = bell, cloth = cloth, reverse = reverse });
                }
                if (chimes.Count < 2) return false;
                bool any = false;
                foreach (var c in chimes) any |= c.reverse;
                if (!any) chimes[0].reverse = true;
                // 둑의 띠: 바람이 어디로 부는지 보여 준다 (출발 자리 가까이)
                for (int k = 0; k < 3; k++)
                {
                    if (!x.Floor(x.L(-8f + k * 5f, 0f, -16f), 3f, out Vector3 q)) continue;
                    var post = Keep(ExploreProps.Root("바람띠", q)).transform;
                    ExploreProps.Part(post, "Cube.fbx", new Vector3(0f, 0.7f, 0f), new Vector3(0.07f, 1.4f, 0.07f), ExploreProps.Wood, false);
                    Ribbon(post, new Vector3(0f, 1.3f, 0f), Wind, new Color(0.9f, 0.3f, 0.25f), 0.9f);
                }
                return true;
            }

            public override void Tick(float dt)
            {
                t += dt;
                foreach (var c in chimes)
                {
                    if (c.bell != null) c.bell.localRotation = Quaternion.Euler(Mathf.Sin(t * 3f + c.pos.x) * 8f, 0f, 0f);
                    if (!found && x.Near(c.pos, 20f, -6f, 8f)) found = true;
                    if (!x.Near(c.pos, 2f)) continue;
                    if (c.reverse)
                    {
                        x.Give(name, ExploreReward.Training, ExploreReward.Vision);
                        x.SiteDone(this);
                        Cleanup();
                        return;
                    }
                    if (!c.warned) { c.warned = true; x.director.Announce("바람을 따라 기운 풍경이다", new Color(0.8f, 0.85f, 0.95f)); }
                }
            }

            public override bool Marker(out Vector3 p)
            {
                p = default;
                float best = float.MaxValue;
                foreach (var c in chimes)
                {
                    if (c.warned) continue;
                    float d = FlatDist(c.pos, x.PlayerPos);
                    if (d < best) { best = d; p = c.pos; }
                }
                return best < float.MaxValue;
            }

            public override string Goal => "바람을 거슬러 기운 풍경을 찾는다 (둑의 띠가 바람 방향)";

            public override bool DebugTarget(int choice, out Vector3 p)
            {
                p = default;
                foreach (var c in chimes) if (c.reverse == (choice == 0) && !c.warned) { p = c.pos; return true; }
                foreach (var c in chimes) if (c.reverse) { p = c.pos; return true; }
                return false;
            }

            public override void Cleanup() { base.Cleanup(); chimes.Clear(); }
        }

        // ================================================================== 탐험처 B: 답수객의 물길 (여울 경주)
        class FordStones : Site
        {
            readonly Vector3[] stones = new Vector3[3];
            readonly Transform[] glow = new Transform[3];
            Vector3 exit;
            Transform exitT;
            int next;
            float t, timer = -1f;

            public FordStones() { name = "답수객의 물길"; }

            public override bool Build()
            {
                // 여울 한 쌍 (남쪽 비탈 x, 북쪽 비탈 x) 중 하나
                var pairs = new[] { new Vector2(-28f, -20f), new Vector2(26f, 32f), new Vector2(-66f, -58f), new Vector2(64f, 72f) };
                var pr = pairs[x.rng.Next(pairs.Length)];
                var at = new[] { new Vector3(pr.x + 1.5f, 0f, -1.6f), new Vector3((pr.x + pr.y) * 0.5f, 0f, 0.6f), new Vector3(pr.y - 1.5f, 0f, -0.4f) };
                for (int i = 0; i < 3; i++)
                {
                    if (!x.Drop(x.L(at[i].x, 0f, at[i].z), out stones[i])) return false;
                    var s = Keep(ExploreProps.Root("여울돌", stones[i])).transform;
                    ExploreProps.Part(s, "Cylinder.fbx", new Vector3(0f, 0.45f, 0f), new Vector3(1f, 0.45f, 1f), new Color(0.82f, 0.82f, 0.78f), false);
                    glow[i] = ExploreProps.Part(s, "Cylinder.fbx", new Vector3(0f, 0.92f, 0f), new Vector3(1.05f, 0.02f, 1.05f), new Color(1f, 1f, 1f, 0.9f), true);
                }
                if (!x.Floor(x.L(pr.y, 0f, 7f), 2.5f, out exit)) return false;
                exitT = Keep(ExploreProps.Root("건너편둑", exit)).transform;
                ExploreProps.Beam(exitT, Blue, 3f, 0.35f);
                exitT.gameObject.SetActive(false);
                return true;
            }

            public override void Tick(float dt)
            {
                t += dt;
                if (!found && x.Near(stones[0], 25f, -8f, 8f)) found = true;
                if (timer < 0f)
                {
                    // 흰 돌 셋이 차례로 번쩍인다 → 첫 돌을 밟으면 12초
                    int lit = (int)(t / 0.6f) % 4;
                    for (int i = 0; i < 3; i++) glow[i].gameObject.SetActive(lit == i);
                    if (x.Near(stones[0], 1.4f, -1.5f, 2f))
                    {
                        timer = 12f; next = 1;
                        glow[0].gameObject.SetActive(false);
                        glow[1].gameObject.SetActive(true);
                        exitT.gameObject.SetActive(true);
                    }
                    return;
                }
                timer -= dt;
                if (next < 3 && x.Near(stones[next], 1.4f, -1.5f, 2f))
                {
                    glow[next].gameObject.SetActive(false);
                    next++;
                    if (next < 3) glow[next].gameObject.SetActive(true);
                }
                if (next >= 3 && x.Near(exit, 2.6f, -1.2f, 3f))
                {
                    x.Give(name, ExploreReward.Affinity);
                    x.SiteDone(this);
                    Cleanup();
                    return;
                }
                if (timer <= 0f)
                {
                    timer = -1f; next = 0; t = 0f;
                    exitT.gameObject.SetActive(false);
                    x.director.Announce("때를 놓쳤다 — 흰 돌이 다시 빛난다", new Color(0.8f, 0.85f, 0.95f));
                }
            }

            public override bool Marker(out Vector3 p)
            {
                p = timer < 0f ? stones[0] : next < 3 ? stones[next] : exit;
                return true;
            }

            public override string Goal => timer < 0f ? null : next < 3 ? $"흰 돌을 차례로 밟는다 ({next}/3) {Mathf.CeilToInt(timer)}초" : $"건너편 둑으로 오른다 {Mathf.CeilToInt(timer)}초";

            public override bool DebugTarget(int choice, out Vector3 p)
            {
                p = timer < 0f ? stones[0] : next < 3 ? stones[next] : exit;
                return true;
            }
        }

        // ================================================================== 탐험처 C: 벼랑솔의 약낭 (높이 탐험)
        class PinePouch : Site
        {
            Vector3 pouch, tree;
            Transform pouchT;
            readonly List<Vector3> herbs = new List<Vector3>();
            int step;
            float t;

            public PinePouch() { name = "벼랑솔의 약낭"; }

            public override bool Build()
            {
                var pines = new List<Vector3> { new Vector3(-12, 0, -6.4f), new Vector3(10, 0, -6.5f), new Vector3(-6, 0, 6.5f), new Vector3(22, 0, 7f), new Vector3(-36, 0, -6.5f), new Vector3(56, 0, 7f) };
                for (int i = pines.Count - 1; i > 0; i--) { int j = x.rng.Next(i + 1); var tmp = pines[i]; pines[i] = pines[j]; pines[j] = tmp; }
                foreach (var lp in pines)
                {
                    tree = x.L(lp.x, 0f, lp.z);
                    if (!x.Floor(tree + new Vector3(0f, 0f, lp.z < 0f ? -2f : 2f), 2f, out _)) continue;
                    pouch = tree + Vector3.up * 3.3f;
                    pouchT = Keep(ExploreProps.Root("약낭", pouch)).transform;
                    ExploreProps.Part(pouchT, "Sphere.fbx", Vector3.zero, new Vector3(0.32f, 0.4f, 0.32f), new Color(0.75f, 0.15f, 0.12f), false);
                    ExploreProps.Part(pouchT, "Cube.fbx", new Vector3(0f, 0.3f, 0f), new Vector3(0.03f, 0.3f, 0.03f), new Color(0.3f, 0.2f, 0.1f), false);
                    ExploreProps.Beam(pouchT, new Color(1f, 0.4f, 0.3f), 2.5f, 0.25f);
                    return true;
                }
                return false;
            }

            public override void Tick(float dt)
            {
                t += dt;
                if (step == 0)
                {
                    if (pouchT != null) pouchT.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 1.7f) * 10f);
                    if (!found && x.Near(tree, 18f, -6f, 8f)) found = true;
                    // 바위나 비탈에서 뛰어올라 약낭을 건드린다 (발이 약낭 2m 아래까지 올라와야)
                    if (x.Near(pouch, 1.6f, -2.0f, 1.5f)) Drop();
                    return;
                }
                foreach (var h in herbs)
                    if (x.Near(h, 1.4f))
                    {
                        x.Give(name, ExploreReward.Pill, ExploreReward.Merit15);
                        x.SiteDone(this);
                        Cleanup();
                        return;
                    }
            }

            void Drop()
            {
                step = 1;
                found = true;
                if (pouchT != null) pouchT.gameObject.SetActive(false);
                Vector3 g = x.Spawner.PlayerGround();
                for (int k = 0; k < 3; k++)
                {
                    if (!x.FloorAround(tree, 2.5f, 7f, out Vector3 h, q => { foreach (var o in herbs) if (FlatDist(o, q) < 1.5f) return false; return true; })
                        && !x.Floor(g + new Vector3(k - 1f, 0f, 1.5f), 2f, out h)) continue;
                    herbs.Add(h);
                    var r = Keep(ExploreProps.Root("약초", h)).transform;
                    for (int s = 0; s < 3; s++)
                        ExploreProps.Part(r, "Cube.fbx", new Vector3((s - 1) * 0.08f, 0.15f, 0f), new Vector3(0.05f, 0.3f, 0.05f), new Color(0.35f, 0.75f, 0.35f), false, new Vector3(0f, 0f, (s - 1) * 18f));
                    ExploreProps.Beam(r, Jade, 1.8f, 0.25f);
                }
                x.director.Announce("약낭이 터져 둑에 약초가 흩어졌다", Jade);
            }

            public override bool Marker(out Vector3 p)
            {
                p = pouch;
                if (step == 0) return true;
                float best = float.MaxValue;
                foreach (var h in herbs) { float d = FlatDist(h, x.PlayerPos); if (d < best) { best = d; p = h; } }
                return best < float.MaxValue;
            }

            public override string Goal => step == 0 ? "벼랑솔 위 붉은 약낭을 건드린다 (바위·비탈에서 도약)" : "둑에 흩어진 약초 한 묶음을 줍는다";

            public override bool DebugTarget(int choice, out Vector3 p)
            {
                p = step == 0 ? pouch - Vector3.up * 1.4f : herbs.Count > 0 ? herbs[0] : pouch;
                return true;
            }

            public override void Cleanup() { base.Cleanup(); herbs.Clear(); }
        }

        // ================================================================== 사건 ①: 역풍표행 (노선 선택)
        class LetterRun : Incident
        {
            Vector3 courier, lantern;
            Transform letter;
            float bridgeX, carried = -1f, gust1 = -1f, gust2 = -1f;
            int side;

            public LetterRun() { name = "역풍표행"; Line = "“이 푸른 서신을 건너편 등불까지!”"; }

            public override bool Prepare()
            {
                carried = -1f; gust1 = gust2 = -1f;
                Vector3 me = x.Spawner.PlayerGround();
                side = x.Bank(me);
                bridgeX = x.NearestBridge(me);
                if (!x.FloorAround(me, 3f, 7f, out courier, p => x.Bank(p) == side)) return false;
                bool ok = false;
                for (int k = 0; k < 8 && !ok; k++)
                {
                    float lx = bridgeX + (float)(x.rng.NextDouble() * 12.0 - 6.0);
                    ok = x.Floor(x.L(lx, 0f, side > 0 ? -11f : 10f), 3f, out lantern) && x.Bank(lantern) != side && x.PathOk(lantern, me);
                }
                if (!ok) return false;
                var fig = ExploreProps.Figure(x.Spawner.enemyPrefab, new Color(0.55f, 0.7f, 1f), out _);
                Keep(fig.gameObject);
                fig.position = courier;
                Vector3 look = Flat(me - courier);
                if (look.sqrMagnitude > 0.01f) fig.rotation = Quaternion.LookRotation(look);
                var l = Keep(ExploreProps.Root("서신", courier + Vector3.up * 1.2f)).transform;
                letter = l;
                ExploreProps.Part(l, "Cube.fbx", Vector3.zero, new Vector3(0.3f, 0.04f, 0.2f), new Color(0.25f, 0.45f, 0.95f), false);
                ExploreProps.Beam(l, Blue, 2.5f, 0.3f);
                var lt = Keep(ExploreProps.Root("등불", lantern)).transform;
                ExploreProps.Part(lt, "Cube.fbx", new Vector3(0f, 0.9f, 0f), new Vector3(0.1f, 1.8f, 0.1f), ExploreProps.Wood, false);
                ExploreProps.Part(lt, "Cube.fbx", new Vector3(0f, 1.95f, 0f), new Vector3(0.35f, 0.45f, 0.35f), new Color(1f, 0.6f, 0.25f, 0.9f), true);
                ExploreProps.Beam(lt, Amber, 5f, 0.4f);
                return true;
            }

            public override void Tick(float dt)
            {
                if (carried < 0f)
                {
                    if (x.Near(courier, 1.8f)) { carried = 0f; gust1 = 3.5f; gust2 = 9.5f; }
                    return;
                }
                carried += dt;
                if (letter != null) letter.position = x.PlayerPos + Vector3.up * 2.1f;
                // 짧은 다리에 낮은 바람이 두 번 지나간다
                Gust(ref gust1, dt);
                Gust(ref gust2, dt);
                if (x.Near(lantern, 2.4f))
                {
                    if (carried <= 15f) x.Give(name + " · 15초 안에 전했다", ExploreReward.Merit15, ExploreReward.Appraisal);
                    else x.Give(name + " · 서신을 전했다", ExploreReward.Merit15);
                    Finished = true;
                }
            }

            void Gust(ref float at, float dt)
            {
                if (at < 0f) return;
                at -= dt;
                if (at > 0f) return;
                at = -1f;
                Vector3 a = x.L(bridgeX, 0.3f, -side * 6.5f), b = x.L(bridgeX, 0.3f, side * 6.5f);
                SwordFx.GroundStreak(a, b - a, 13f, new Color(0.85f, 0.9f, 1f, 0.8f), x.Combat.Glow, 2.2f, 0.9f);
                Vector3 me = x.PlayerPos, rel = me - x.L(bridgeX, 0f, 0f);
                if (Mathf.Abs(rel.x) < 1.4f && Mathf.Abs(rel.z) < 6.5f && x.Motor != null && x.Motor.HeightAboveGround() < 0.6f)
                {
                    x.Health.TakeDamage(8f * x.director.Stage.damage);
                    x.Motor.Lunge(new Vector3(0f, 0f, -side), 6f);
                }
            }

            public override bool Marker(out Vector3 p) { p = carried < 0f ? courier : lantern; return true; }
            public override string Goal => carried < 0f ? "표사에게 푸른 서신을 받는다" : $"건너편 등불로 (다리는 짧지만 낮은 바람, 여울길은 멀다) {Mathf.Max(0f, 15f - carried):0}초 안이면 감정";
            public override bool DebugTarget(int choice, out Vector3 p) { p = carried < 0f ? courier : lantern; return true; }
        }

        // ================================================================== 사건 ②: 백학의 길 (추적)
        class CranePath : Incident
        {
            readonly Vector3[] feathers = new Vector3[3];
            readonly Transform[] featherT = new Transform[3];
            Transform crane;
            Vector3 flyFrom;
            int got, dropping = -1;
            float fly = -1f, fall;

            public CranePath() { name = "백학의 길"; Line = "하늘에서 순백의 학 한 마리가 내려왔다"; }

            public override bool Prepare()
            {
                got = 0; dropping = -1; fly = -1f;
                Vector3 me = x.Spawner.PlayerGround();
                if (!x.FloorAround(me, 7f, 12f, out feathers[0])) return false;
                if (!x.FloorAround(feathers[0], 10f, 16f, out feathers[1], p => FlatDist(p, me) > 8f)) return false;
                if (!x.FloorAround(feathers[1], 10f, 16f, out feathers[2], p => FlatDist(p, feathers[0]) > 10f)) return false;
                crane = Crane();
                Keep(crane.gameObject);
                crane.position = feathers[0] + new Vector3(1.2f, 0f, 0.8f);
                Vector3 look = Flat(me - crane.position);
                if (look.sqrMagnitude > 0.01f) crane.rotation = Quaternion.LookRotation(look);
                for (int i = 0; i < 3; i++)
                {
                    var f = Keep(ExploreProps.Root("깃털", feathers[i] + Vector3.up * 0.3f)).transform;
                    ExploreProps.Part(f, "Cube.fbx", Vector3.zero, new Vector3(0.08f, 0.02f, 0.45f), new Color(1f, 1f, 1f, 0.95f), true, new Vector3(0f, 30f, 0f));
                    ExploreProps.Beam(f, Color.white, 2.5f, 0.25f);
                    featherT[i] = f;
                    f.gameObject.SetActive(i == 0);
                }
                return true;
            }

            static Transform Crane()
            {
                var b = new GameObject("백학").transform;
                Color w = new Color(0.96f, 0.96f, 0.94f), blk = new Color(0.1f, 0.1f, 0.1f), red = new Color(0.85f, 0.1f, 0.1f);
                ExploreProps.Part(b, "Sphere.fbx", new Vector3(0f, 1.1f, 0f), new Vector3(0.5f, 0.45f, 0.9f), w, false);
                ExploreProps.Part(b, "Cube.fbx", new Vector3(0f, 1.6f, 0.45f), new Vector3(0.08f, 0.8f, 0.08f), w, false, new Vector3(20f, 0f, 0f));
                ExploreProps.Part(b, "Sphere.fbx", new Vector3(0f, 2.0f, 0.6f), new Vector3(0.16f, 0.14f, 0.2f), w, false);
                ExploreProps.Part(b, "Sphere.fbx", new Vector3(0f, 2.08f, 0.6f), new Vector3(0.1f, 0.05f, 0.1f), red, false);
                ExploreProps.Part(b, "Cube.fbx", new Vector3(0f, 1.98f, 0.8f), new Vector3(0.03f, 0.03f, 0.25f), new Color(0.75f, 0.65f, 0.4f), false);
                ExploreProps.Part(b, "Cube.fbx", new Vector3(0.1f, 0.45f, 0f), new Vector3(0.04f, 0.9f, 0.04f), blk, false);
                ExploreProps.Part(b, "Cube.fbx", new Vector3(-0.1f, 0.45f, 0f), new Vector3(0.04f, 0.9f, 0.04f), blk, false);
                var l = new GameObject("WingL").transform; l.SetParent(b, false); l.localPosition = new Vector3(0f, 1.2f, 0f);
                var r = new GameObject("WingR").transform; r.SetParent(b, false); r.localPosition = new Vector3(0f, 1.2f, 0f);
                ExploreProps.Part(l, "Cube.fbx", new Vector3(-0.8f, 0f, 0f), new Vector3(1.6f, 0.04f, 0.5f), w, false);
                ExploreProps.Part(l, "Cube.fbx", new Vector3(-1.5f, 0f, -0.1f), new Vector3(0.3f, 0.045f, 0.4f), blk, false);
                ExploreProps.Part(r, "Cube.fbx", new Vector3(0.8f, 0f, 0f), new Vector3(1.6f, 0.04f, 0.5f), w, false);
                ExploreProps.Part(r, "Cube.fbx", new Vector3(1.5f, 0f, -0.1f), new Vector3(0.3f, 0.045f, 0.4f), blk, false);
                return b;
            }

            public override void Tick(float dt)
            {
                ExploreProps.Flap(crane, Time.time, fly >= 0f ? 5f : 0.8f);
                if (fly >= 0f)
                {
                    // 다음 깃털 위로 날아가 떨어뜨린다
                    fly += dt / 2.6f;
                    Vector3 to = feathers[got] + Vector3.up * 7f;
                    float k = Mathf.SmoothStep(0f, 1f, fly);
                    Vector3 p = Vector3.Lerp(flyFrom, to, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 3f;
                    Vector3 d = Flat(p - crane.position);
                    if (d.sqrMagnitude > 1e-5f) crane.rotation = Quaternion.LookRotation(d);
                    crane.position = p;
                    if (fly >= 1f) { fly = -1f; dropping = got; fall = 0f; featherT[got].gameObject.SetActive(true); }
                }
                if (dropping >= 0)
                {
                    fall += dt;
                    featherT[dropping].position = Vector3.Lerp(feathers[dropping] + Vector3.up * 6f, feathers[dropping] + Vector3.up * 0.3f, Mathf.Clamp01(fall / 1.1f));
                    featherT[dropping].Rotate(0f, 200f * dt, 0f);
                    if (fall >= 1.1f) dropping = -1;
                    return;
                }
                if (got < 3 && featherT[got].gameObject.activeSelf && x.Near(feathers[got], 1.5f))
                {
                    featherT[got].gameObject.SetActive(false);
                    SwordFx.GroundRing(feathers[got] + Vector3.up * 0.05f, 1.3f, Color.white, x.Combat.Glow);
                    got++;
                    if (got == 2) x.Give(name + " · 깃털 둘", ExploreReward.Training);
                    if (got == 3) { x.GiveDashBonus(name + " · 깃털 셋", 45f); Finished = true; return; }
                    flyFrom = crane.position;
                    fly = 0f;
                }
            }

            public override bool Marker(out Vector3 p)
            {
                p = got < 3 && featherT[got] != null && featherT[got].gameObject.activeSelf ? feathers[got] : crane.position;
                return true;
            }

            public override string Goal => $"백학이 떨어뜨린 깃털을 줍는다 ({got}/3) — 둘이면 수련, 셋이면 공중 대시 +1";

            public override bool DebugTarget(int choice, out Vector3 p)
            {
                p = got < 3 ? feathers[got] : x.PlayerPos;
                return got < 3 && fly < 0f && dropping < 0;
            }
        }

        // ================================================================== 사건 ③: 잠잠해진 협곡 (환경 변화)
        class StillCanyon : Incident
        {
            Vector3 draft;
            readonly Vector3[] rings = new Vector3[2];
            readonly bool[] passed = new bool[2];
            readonly Transform[] ringT = new Transform[2];
            readonly List<Transform> leaves = new List<Transform>();
            float t, cool;
            public const float UpdraftSpeed = 24f;

            public StillCanyon() { name = "잠잠해진 협곡"; Line = "바람이 멎었다 — 다리 어귀에 가벼운 잎이 위로 떠오른다"; }

            public override bool Prepare()
            {
                t = 0f; cool = 0f; leaves.Clear();
                passed[0] = passed[1] = false;
                Vector3 me = x.Spawner.PlayerGround();
                int side = x.Bank(me);
                float bx = x.NearestBridge(me);
                // 다리 바로 옆 둑 (다리 길은 막지 않는다)
                if (!x.Floor(x.L(bx + 4f, 0f, side > 0 ? 8.5f : -9f), 2.5f, out draft) || !x.PathOk(draft, me)) return false;
                rings[0] = draft + Vector3.up * 7.5f;
                rings[1] = draft + Vector3.up * 8.5f + new Vector3(0f, 0f, -side * 5f);
                var d = Keep(ExploreProps.Root("상승기류", draft)).transform;
                ExploreProps.Part(d, "Cylinder.fbx", new Vector3(0f, 0.03f, 0f), new Vector3(2.6f, 0.01f, 2.6f), new Color(0.6f, 1f, 0.7f, 0.5f), true);
                ExploreProps.Beam(d, new Color(0.6f, 1f, 0.75f), 10f, 1.6f);
                for (int k = 0; k < 10; k++)
                    leaves.Add(ExploreProps.Part(d, "Cube.fbx", Vector3.zero, new Vector3(0.18f, 0.02f, 0.1f), new Color(0.55f, 0.95f, 0.45f, 0.9f), true));
                for (int i = 0; i < 2; i++)
                {
                    var r = Keep(ExploreProps.Root("옥고리", rings[i])).transform;
                    for (int s = 0; s < 10; s++)
                    {
                        float a = s * 36f * Mathf.Deg2Rad;
                        ExploreProps.Part(r, "Cube.fbx", new Vector3(Mathf.Cos(a) * 1.3f, Mathf.Sin(a) * 1.3f, 0f), new Vector3(0.18f, 0.5f, 0.18f), new Color(0.45f, 1f, 0.7f, 0.9f), true, new Vector3(0f, 0f, s * 36f));
                    }
                    ringT[i] = r;
                }
                return true;
            }

            public override void Tick(float dt)
            {
                t += dt;
                for (int k = 0; k < leaves.Count; k++)
                {
                    float u = Mathf.Repeat(t * 0.35f + k * 0.1f, 1f), a = k * 2.4f + t;
                    leaves[k].localPosition = new Vector3(Mathf.Cos(a) * 0.9f, u * 9f, Mathf.Sin(a) * 0.9f);
                    leaves[k].localRotation = Quaternion.Euler(t * 90f + k * 30f, t * 140f, 0f);
                }
                for (int i = 0; i < 2; i++) if (ringT[i] != null && !passed[i]) ringT[i].Rotate(0f, 40f * dt, 0f, Space.World);
                // 기류 안에 들어서면 높이 떠오른다
                cool -= dt;
                // 발이 기류 밑동(땅 가까이)에 들면 약 10m 솟는다 (중력 30 → 초속 24)
                if (cool <= 0f && x.Motor != null && x.Near(draft, 1.6f, -1f, 1.5f))
                {
                    x.Motor.Updraft(UpdraftSpeed);
                    cool = 0.8f;
                }
                Vector3 body = x.PlayerPos + Vector3.up * 0.9f;
                for (int i = 0; i < 2; i++)
                {
                    if (passed[i] || (body - rings[i]).sqrMagnitude > 1.6f * 1.6f) continue;
                    passed[i] = true;
                    ringT[i].gameObject.SetActive(false);
                    HitFeel.Spark(rings[i], Vector3.up, new Color(0.5f, 1f, 0.7f), 1.2f, false);
                }
                if (passed[0] && passed[1])
                {
                    x.Give(name + " · 옥고리 둘을 지났다", ExploreReward.Appraisal, ExploreReward.Merit15);
                    Finished = true;
                }
            }

            public override bool Marker(out Vector3 p) { p = draft; return true; }
            public override string Goal => $"상승 기류를 타고 공중의 옥고리를 지난다 ({(passed[0] ? 1 : 0) + (passed[1] ? 1 : 0)}/2) — 놓치면 둑에 내려와 다시";

            public override bool DebugTarget(int choice, out Vector3 p)
            {
                for (int i = 0; i < 2; i++) if (!passed[i]) { p = rings[i] - Vector3.up * 0.9f; return true; }
                p = draft;
                return false;
            }

            public override void Cleanup() { base.Cleanup(); leaves.Clear(); }
        }
    }
}
