using System.Collections.Generic;
using UnityEngine;

namespace Murim.Combat
{
    /// <summary>
    /// 3단계 녹림 산채 「빼앗긴 표물」: 탐험처 셋(장로의 북보 · 녹림의 분배장 · 연기 없는 봉화대)과
    /// 돌발 사건 셋(북을 잠재워라 · 녹림의 배신자 · 산채의 밥 짓는 연기).
    /// 맵: 아래 마당(높이 0, z &lt; -8) · 가운데 단(3) · 윗단(6, z &gt; 14), 돌망대 다섯 · 망루 둘.
    /// </summary>
    public partial class Exploration
    {
        void BuildStage3()
        {
            Sites.Add(new DrumScore());
            Sites.Add(new SpoilsDepot());
            Sites.Add(new ColdBeacon());
            Incidents.Add(new SilenceDrums());
            Incidents.Add(new TraitorTokens());
            Incidents.Add(new RiceSmoke());
        }

        /// <summary>북의 가속이 걸리지 않는 남은 시간 (북을 잠재워라 · 둘 다 막음)</summary>
        public float DrumQuietTime => drumQuietOn ? Mathf.Max(0f, drumQuietEnd - clockNow) : 0f;
        float drumQuietEnd;
        bool drumQuietOn;

        /// <summary>북이 울린다: 둘레 일반 적이 빨라진다 (북을 잠재운 동안은 걸리지 않음)</summary>
        internal int DrumBeat(Vector3 at, float radius, float seconds)
        {
            SwordFx.GroundRing(at + Vector3.up * 0.1f, radius * 0.5f, new Color(1f, 0.3f, 0.2f), Combat.Glow);
            HitFeel.Spark(at + Vector3.up * 1.4f, Vector3.up, new Color(1f, 0.35f, 0.2f), 1.5f, false);
            if (DrumQuietTime > 0f) return 0;
            int n = 0;
            foreach (var e in Enemy.All)
            {
                if (e == null || !e.Alive || e.IsElite || e.Kind == EnemyKind.Boss) continue;
                if ((e.Position - at).sqrMagnitude > radius * radius) continue;
                e.Haste(1.35f, seconds);
                n++;
            }
            return n;
        }

        static Transform Drum(Transform parent, Vector3 lp)
        {
            var d = new GameObject("북").transform;
            d.SetParent(parent, false);
            d.localPosition = lp;
            ExploreProps.Part(d, "Cylinder.fbx", new Vector3(0f, 0.9f, 0f), new Vector3(1.2f, 0.45f, 1.2f), new Color(0.55f, 0.16f, 0.12f), false, new Vector3(90f, 0f, 0f));
            ExploreProps.Part(d, "Cylinder.fbx", new Vector3(0f, 0.9f, 0.46f), new Vector3(1.05f, 0.01f, 1.05f), new Color(0.86f, 0.78f, 0.6f), false, new Vector3(90f, 0f, 0f));
            ExploreProps.Part(d, "Cube.fbx", new Vector3(0.45f, 0.3f, 0f), new Vector3(0.08f, 0.6f, 0.08f), ExploreProps.Wood, false);
            ExploreProps.Part(d, "Cube.fbx", new Vector3(-0.45f, 0.3f, 0f), new Vector3(0.08f, 0.6f, 0.08f), ExploreProps.Wood, false);
            return d;
        }

        /// <summary>짐 한 더미 (짐짝 둘 + 자루)</summary>
        static Transform Bundle(Transform parent, Vector3 lp, float yaw)
        {
            var b = new GameObject("짐더미").transform;
            b.SetParent(parent, false);
            b.localPosition = lp;
            b.localRotation = Quaternion.Euler(0f, yaw, 0f);
            Color box = new Color(0.5f, 0.38f, 0.24f), sack = new Color(0.78f, 0.72f, 0.56f);
            ExploreProps.Part(b, "Cube.fbx", new Vector3(0f, 0.35f, 0f), new Vector3(0.9f, 0.7f, 0.7f), box, false);
            ExploreProps.Part(b, "Cube.fbx", new Vector3(0.75f, 0.28f, 0.1f), new Vector3(0.6f, 0.56f, 0.6f), box * 0.9f, false, new Vector3(0f, 20f, 0f));
            ExploreProps.Part(b, "Sphere.fbx", new Vector3(-0.1f, 0.85f, 0f), new Vector3(0.7f, 0.4f, 0.5f), sack, false);
            return b;
        }

        // ================================================================== 탐험처 A: 장로의 북보 (박자 기억)
        class DrumScore : Site
        {
            Vector3 drum;
            readonly Vector3[] pads = new Vector3[2];
            readonly Transform[] padGlow = new Transform[2];
            readonly int[] beat = new int[3];
            int input, onPad = -1;
            float show = -1f;

            public DrumScore() { name = "장로의 북보"; }

            public override bool Build()
            {
                var spots = new[] { new Vector3(-36f, 3f, 6f), new Vector3(40f, 3f, 6f), new Vector3(-8f, 3f, 4f) };
                foreach (var lp in spots)
                {
                    if (!x.Floor(x.L(lp.x, lp.y, lp.z), 3f, out drum)) continue;
                    if (!x.Floor(drum + new Vector3(-2.6f, 0f, -1.6f), 0.6f, out pads[0]) || !x.Floor(drum + new Vector3(2.6f, 0f, -1.6f), 0.6f, out pads[1])) continue;
                    if (Mathf.Abs(pads[0].y - drum.y) > 0.4f || Mathf.Abs(pads[1].y - drum.y) > 0.4f) continue;
                    var r = Keep(ExploreProps.Root("버려진북", drum)).transform;
                    Drum(r, Vector3.zero);
                    for (int i = 0; i < 2; i++)
                    {
                        var p = Keep(ExploreProps.Root(i == 0 ? "왼쪽패" : "오른쪽패", pads[i])).transform;
                        ExploreProps.Part(p, "Cube.fbx", new Vector3(0f, 0.04f, 0f), new Vector3(1.4f, 0.08f, 1.4f), ExploreProps.Wood, false);
                        padGlow[i] = ExploreProps.Part(p, "Cube.fbx", new Vector3(0f, 0.1f, 0f), new Vector3(1.3f, 0.02f, 1.3f), new Color(1f, 0.85f, 0.4f, 0.9f), true);
                        // 북 옆 나무패 (서 있는 것) — 바닥패와 같은 쪽이 빛난다
                        ExploreProps.Part(r, "Cube.fbx", new Vector3(i == 0 ? -1.1f : 1.1f, 0.9f, 0f), new Vector3(0.5f, 0.8f, 0.06f), ExploreProps.Wood, false);
                    }
                    for (int k = 0; k < 3; k++) beat[k] = x.rng.Next(2);
                    if (beat[0] == beat[1] && beat[1] == beat[2]) beat[1] = 1 - beat[1];
                    return true;
                }
                return false;
            }

            public override void Tick(float dt)
            {
                if (!found && x.Near(drum, 14f, -4f, 4f)) found = true;
                // 가까이 오면 박자를 보여 준다 (세 번, 0.7초씩)
                if (show == -1f && input == 0 && x.Near(drum, 9f, -2f, 3f)) show = 0f;   // -2 = 다 보여 줌 (멀어지면 -1로)
                int lit = -1;
                if (show >= 0f)
                {
                    show += dt;
                    int k = (int)(show / 0.7f);
                    if (k >= 4) show = -2f;   // 다 보여 줬다 (다시 보이려면 틀리거나 멀어졌다 돌아온다)
                    else if (k >= 1 && show - k * 0.7f < 0.5f) lit = beat[k - 1];
                }
                for (int i = 0; i < 2; i++) padGlow[i].gameObject.SetActive(lit == i);
                if (show == -2f && !x.Near(drum, 14f, -4f, 4f) && input == 0) show = -1f;

                int now = -1;
                for (int i = 0; i < 2; i++) if (x.Near(pads[i], 0.85f, -0.6f, 1.6f)) now = i;
                if (now != onPad && now >= 0 && show < 0f)
                {
                    if (now == beat[input])
                    {
                        input++;
                        SwordFx.GroundRing(pads[now] + Vector3.up * 0.12f, 0.9f, new Color(1f, 0.85f, 0.4f), x.Combat.Glow);
                        if (input >= 3)
                        {
                            x.Give(name, ExploreReward.Merit15, ExploreReward.Vision);
                            x.SiteDone(this);
                            Cleanup();
                            return;
                        }
                    }
                    else
                    {
                        input = 0;
                        show = 0f;
                        x.director.Announce("박자가 어긋났다 — 북이 다시 울린다", new Color(0.9f, 0.75f, 0.5f));
                    }
                }
                onPad = now;
            }

            public override bool Marker(out Vector3 p) { p = drum; return true; }
            public override string Goal => found ? $"나무패가 빛난 차례대로 바닥패를 밟는다 ({input}/3)" : null;

            public override bool DebugTarget(int choice, out Vector3 p)
            {
                if (show >= 0f) { p = drum + new Vector3(0f, 0f, -2.6f); return true; }   // 박자를 다 볼 때까지 북 앞
                int want = beat[Mathf.Min(input, 2)];
                p = onPad == want ? drum + new Vector3(0f, 0f, -2.8f) : pads[want];
                return true;
            }
        }

        // ================================================================== 탐험처 B: 녹림의 분배장 (물자 선택)
        class SpoilsDepot : Site
        {
            Vector3 seal;
            Transform sealT;
            readonly List<(Vector3 pos, int kind)> doors = new List<(Vector3, int)>();   // 0 약재 · 1 병장기 · 2 다른 무늬
            int shape;
            bool carrying;
            readonly HashSet<int> warned = new HashSet<int>();

            public SpoilsDepot() { name = "녹림의 분배장"; }

            public override bool Build()
            {
                doors.Clear(); warned.Clear(); carrying = false;
                if (!x.Floor(x.L(-14f, 0f, -24f), 3f, out seal) && !x.Floor(x.L(14f, 0f, -24f), 3f, out seal)) return false;
                shape = x.rng.Next(3);
                var b = Keep(ExploreProps.Root("짐짝", seal)).transform;
                Bundle(b, Vector3.zero, 30f);
                sealT = Keep(ExploreProps.Root("반쪽인장", seal + Vector3.up * 1.35f)).transform;
                ExploreProps.Emblem(sealT, shape, Vector3.zero, 0.4f, Blue);
                ExploreProps.Beam(sealT, Blue, 2.2f, 0.3f);

                // 가운데 단에 하나, 윗단에 하나 (어느 쪽이 약재인지는 판마다)
                var mid = new[] { new Vector3(-14f, 3f, 2f), new Vector3(18f, 3f, -1f), new Vector3(-36f, 3f, -2f) };
                var up = new[] { new Vector3(-8f, 6f, 22f), new Vector3(24f, 6f, 20f), new Vector3(-28f, 6f, 24f) };
                int medTier = x.rng.Next(2);
                if (!Door(mid, medTier == 0 ? 0 : 1) || !Door(up, medTier == 0 ? 1 : 0)) return false;
                // 무늬가 다른 창고 하나 (헷갈리게, 가운데 단)
                Door(mid, 2);
                return true;
            }

            bool Door(Vector3[] cands, int kind)
            {
                foreach (int i in x.Shuffled(cands.Length))
                {
                    if (!x.Floor(x.L(cands[i].x, cands[i].y, cands[i].z), 3f, out Vector3 p)) continue;
                    bool near = false;
                    foreach (var d in doors) if (FlatDist(d.pos, p) < 6f) near = true;
                    if (near) continue;
                    var r = Keep(ExploreProps.Root(kind == 0 ? "약재창고" : kind == 1 ? "병장기창고" : "창고", p)).transform;
                    Color c = kind == 0 ? new Color(0.3f, 0.6f, 0.35f) : kind == 1 ? new Color(0.45f, 0.45f, 0.5f) : new Color(0.5f, 0.4f, 0.3f);
                    ExploreProps.Part(r, "Cube.fbx", new Vector3(-0.9f, 1.2f, 0f), new Vector3(0.18f, 2.4f, 0.18f), ExploreProps.Wood, false);
                    ExploreProps.Part(r, "Cube.fbx", new Vector3(0.9f, 1.2f, 0f), new Vector3(0.18f, 2.4f, 0.18f), ExploreProps.Wood, false);
                    ExploreProps.Part(r, "Cube.fbx", new Vector3(0f, 2.45f, 0f), new Vector3(2.3f, 0.22f, 0.3f), ExploreProps.Wood, false);
                    ExploreProps.Part(r, "Cube.fbx", new Vector3(0f, 1.1f, 0.05f), new Vector3(1.6f, 2.2f, 0.06f), c, false);
                    int s = kind == 2 ? (shape + 1 + x.rng.Next(2)) % 3 : shape;
                    ExploreProps.Emblem(r, s, new Vector3(0f, 2.9f, 0f), 0.35f, Blue);
                    // 문 앞에 무엇이 쌓였나: 약초 다발 / 창 두 자루
                    if (kind == 0) for (int k = 0; k < 3; k++) ExploreProps.Part(r, "Cube.fbx", new Vector3(-0.5f + k * 0.5f, 0.2f, -0.6f), new Vector3(0.06f, 0.4f, 0.06f), new Color(0.35f, 0.75f, 0.35f), false, new Vector3(0f, 0f, (k - 1) * 20f));
                    if (kind == 1) for (int k = 0; k < 2; k++) ExploreProps.Part(r, "Cube.fbx", new Vector3(-0.3f + k * 0.6f, 0.9f, -0.5f), new Vector3(0.05f, 1.8f, 0.05f), new Color(0.6f, 0.6f, 0.65f), false, new Vector3(0f, 0f, (k - 0.5f) * 24f));
                    doors.Add((p, kind));
                    return true;
                }
                return false;
            }

            public override void Tick(float dt)
            {
                if (!carrying)
                {
                    if (!found && x.Near(seal, 16f, -3f, 6f)) found = true;
                    if (x.Near(seal, 1.9f))
                    {
                        carrying = true; found = true;
                        x.director.Announce("반쪽 인장 — 같은 무늬의 창고를 찾는다 (약재 또는 병장기)", Blue);
                    }
                    return;
                }
                sealT.position = x.PlayerPos + Vector3.up * 2.2f;
                for (int i = 0; i < doors.Count; i++)
                {
                    var d = doors[i];
                    if (!x.Near(d.pos, 2.2f, -1f, 3f)) continue;
                    if (d.kind == 2)
                    {
                        if (warned.Add(i)) x.director.Announce("무늬가 맞지 않는 창고다", new Color(0.8f, 0.7f, 0.6f));
                        continue;
                    }
                    x.Give(name + (d.kind == 0 ? " · 약재 창고" : " · 병장기 창고"), d.kind == 0 ? ExploreReward.Pill : ExploreReward.Appraisal);
                    x.SiteDone(this);
                    Cleanup();
                    return;
                }
            }

            public override bool Marker(out Vector3 p)
            {
                p = seal;
                if (!carrying) return true;
                float best = float.MaxValue;
                foreach (var d in doors) { if (d.kind == 2) continue; float dd = FlatDist(d.pos, x.PlayerPos); if (dd < best) { best = dd; p = d.pos; } }
                return true;
            }

            public override string Goal => carrying ? "반쪽 인장과 같은 무늬의 창고로 (약재 = 소환단 · 병장기 = 감정)" : null;

            public override bool DebugTarget(int choice, out Vector3 p)
            {
                p = seal;
                if (!carrying) return true;
                foreach (var d in doors) if (d.kind == choice) { p = d.pos; return true; }
                return false;
            }
        }

        // ================================================================== 탐험처 C: 연기 없는 봉화대 (시야 확보)
        class ColdBeacon : Site
        {
            Vector3 core, tower;
            readonly Vector3[] bundles = new Vector3[3];
            Transform coreT, stampBeam;
            int stamped;
            bool lit;

            public ColdBeacon() { name = "연기 없는 봉화대"; }

            public override bool Build()
            {
                lit = false;
                var towers = new[] { new Vector3(33f, 0f, -12.5f), new Vector3(-48f, 0f, -12.5f) };
                foreach (int ti in x.Shuffled(towers.Length))
                {
                    tower = x.L(towers[ti].x, 0f, towers[ti].z);
                    if (!Physics.Raycast(tower + Vector3.up * 30f, Vector3.down, out RaycastHit h, 40f, GameLayers.World, QueryTriggerInteraction.Ignore)) continue;
                    if (h.point.y - tower.y < 6f) continue;
                    core = h.point;
                    // 아래 마당의 짐 세 더미 (망대에서 내려다보이는 곳)
                    bool ok = true;
                    Vector3 yard = x.L(towers[ti].x * 0.45f, 0f, -22f);
                    for (int i = 0; i < 3 && ok; i++)
                    {
                        int k = i;
                        ok = x.FloorAround(yard, 2f, 12f, out bundles[i], q =>
                        {
                            if (Mathf.Abs(q.y - yard.y) > 0.5f) return false;
                            for (int j = 0; j < k; j++) if (FlatDist(q, bundles[j]) < 5f) return false;
                            return true;
                        });
                    }
                    if (!ok) continue;
                    coreT = Keep(ExploreProps.Root("봉화심", core)).transform;
                    ExploreProps.Part(coreT, "Cylinder.fbx", new Vector3(0f, 0.25f, 0f), new Vector3(1.2f, 0.25f, 1.2f), new Color(0.3f, 0.28f, 0.26f), false);
                    ExploreProps.Part(coreT, "Sphere.fbx", new Vector3(0f, 0.6f, 0f), new Vector3(0.5f, 0.4f, 0.5f), new Color(0.25f, 0.2f, 0.18f), false);
                    // 꺼진 봉화: 가는 회색 줄기 (멀리서도 보이게)
                    ExploreProps.Beam(coreT, new Color(0.7f, 0.7f, 0.75f), 6f, 0.25f);
                    stamped = x.rng.Next(3);
                    for (int i = 0; i < 3; i++)
                    {
                        var b = Keep(ExploreProps.Root("짐", bundles[i])).transform;
                        Bundle(b, Vector3.zero, x.rng.Next(360));
                        if (i == stamped)
                        {
                            // 표국 도장 (위에서만 보이는 붉은 네모) + 봉화를 켠 뒤의 빛기둥
                            ExploreProps.Part(b, "Cube.fbx", new Vector3(0f, 0.72f, 0f), new Vector3(0.45f, 0.02f, 0.45f), new Color(0.85f, 0.12f, 0.1f), false);
                            stampBeam = ExploreProps.Beam(b, new Color(1f, 0.85f, 0.4f), 8f, 0.45f);
                            stampBeam.gameObject.SetActive(false);
                        }
                    }
                    return true;
                }
                return false;
            }

            public override void Tick(float dt)
            {
                if (!found && x.Near(tower, 20f, -2f, 14f)) found = true;
                if (!lit)
                {
                    if (x.Near(core, 2f, -1f, 2.6f))
                    {
                        lit = true;
                        found = true;
                        coreT.gameObject.SetActive(false);
                        var fire = Keep(ExploreProps.Root("봉화", core)).transform;
                        ExploreProps.Part(fire, "Sphere.fbx", new Vector3(0f, 0.7f, 0f), new Vector3(0.9f, 1.1f, 0.9f), new Color(1f, 0.55f, 0.2f, 0.9f), true);
                        ExploreProps.Beam(fire, new Color(1f, 0.6f, 0.25f), 10f, 0.6f);
                        if (stampBeam != null) stampBeam.gameObject.SetActive(true);
                        x.director.Announce("봉화가 올랐다 — 아래 마당, 표국 도장이 찍힌 짐이 빛난다", Amber);
                    }
                    return;
                }
                if (x.Near(bundles[stamped], 1.8f))
                {
                    x.Give(name, ExploreReward.Affinity, ExploreReward.Training);
                    x.SiteDone(this);
                    Cleanup();
                }
            }

            public override bool Marker(out Vector3 p) { p = lit ? bundles[stamped] : core; return true; }
            public override string Goal => lit ? "빛나는 표국 짐을 찾아간다" : found ? "돌망대 꼭대기의 꺼진 봉화를 건드린다 (경공 도약)" : null;
            public override bool DebugTarget(int choice, out Vector3 p) { p = lit ? bundles[stamped] : core; return true; }
        }

        // ================================================================== 사건 ①: 북을 잠재워라 (순서 판단)
        class SilenceDrums : Incident
        {
            readonly Vector3[] drums = new Vector3[2];
            readonly Transform[] rims = new Transform[2];
            readonly float[] due = new float[2];
            readonly bool[] stopped = new bool[2], rang = new bool[2];
            float t;
            int blocked;

            public SilenceDrums() { name = "북을 잠재워라"; Line = "산채 북 둘의 테두리가 조여든다 — 첫째 12초, 둘째 20초"; }

            public override bool Prepare()
            {
                t = 0f; blocked = 0;
                stopped[0] = stopped[1] = rang[0] = rang[1] = false;
                due[0] = 12f; due[1] = 20f;
                Vector3 me = x.Spawner.PlayerGround();
                // 첫 북은 같은 단 가까이, 둘째 북은 다른 높이
                if (!x.FloorAround(me, 8f, 18f, out drums[0], q => Mathf.Abs(q.y - me.y) < 1f)) return false;
                if (!x.FloorAround(me, 10f, 26f, out drums[1], q => Mathf.Abs(q.y - me.y) > 2f && FlatDist(q, drums[0]) > 10f, 50)
                    && !x.FloorAround(me, 12f, 26f, out drums[1], q => FlatDist(q, drums[0]) > 12f)) return false;
                for (int i = 0; i < 2; i++)
                {
                    var r = Keep(ExploreProps.Root(i == 0 ? "산채북1" : "산채북2", drums[i])).transform;
                    Drum(r, Vector3.zero);
                    ExploreProps.Part(r, "Cube.fbx", new Vector3(0f, 1.55f, 0.1f), new Vector3(0.35f, 0.45f, 0.04f), new Color(0.95f, 0.9f, 0.7f), false);   // 봉인 부적
                    rims[i] = ExploreProps.Part(r, "Cylinder.fbx", new Vector3(0f, 0.05f, 0f), new Vector3(7f, 0.01f, 7f), new Color(1f, 0.3f, 0.2f, 0.6f), true);
                    ExploreProps.Beam(r, new Color(1f, 0.35f, 0.25f), 5f, 0.4f);
                }
                return true;
            }

            public override void Tick(float dt)
            {
                t += dt;
                for (int i = 0; i < 2; i++)
                {
                    if (stopped[i] || rang[i]) continue;
                    float k = Mathf.Clamp01(1f - t / due[i]);
                    rims[i].localScale = new Vector3(1.4f + 5.6f * k, 0.01f, 1.4f + 5.6f * k);
                    if (x.Near(drums[i], 1.7f, -1f, 2.6f))
                    {
                        stopped[i] = true; blocked++;
                        rims[i].gameObject.SetActive(false);
                        SwordFx.GroundRing(drums[i] + Vector3.up * 0.1f, 1.6f, Color.white, x.Combat.Glow);
                        if (blocked == 1) x.Give(name + " · 북 하나를 잠재웠다", ExploreReward.Merit15);
                        else x.GiveDrumQuiet(name + " · 둘 다 잠재웠다", 45f);
                        continue;
                    }
                    if (t >= due[i])
                    {
                        rang[i] = true;
                        rims[i].gameObject.SetActive(false);
                        int n = x.DrumBeat(drums[i], 22f, 20f);
                        x.director.Announce($"북이 울렸다 — 둘레 산적 {n}명이 빨라진다", new Color(1f, 0.45f, 0.35f));
                    }
                }
                if ((stopped[0] || rang[0]) && (stopped[1] || rang[1])) Finished = true;
            }

            public override bool Marker(out Vector3 p)
            {
                p = drums[0];
                float best = float.MaxValue;
                for (int i = 0; i < 2; i++)
                {
                    if (stopped[i] || rang[i]) continue;
                    float left = due[i] - t;
                    if (left < best) { best = left; p = drums[i]; }
                }
                return best < float.MaxValue;
            }

            public override string Goal
            {
                get
                {
                    string a = stopped[0] ? "잠잠" : rang[0] ? "울림" : $"{Mathf.CeilToInt(due[0] - t)}초";
                    string b = stopped[1] ? "잠잠" : rang[1] ? "울림" : $"{Mathf.CeilToInt(due[1] - t)}초";
                    return $"북의 봉인을 건드려 울림을 막는다  첫째 {a} · 둘째 {b}";
                }
            }

            public override bool DebugTarget(int choice, out Vector3 p)
            {
                // choice 1 = 첫 북은 놓치고 둘째만
                for (int i = 0; i < 2; i++)
                {
                    if (stopped[i] || rang[i] || (choice == 1 && i == 0)) continue;
                    p = drums[i];
                    return true;
                }
                p = drums[0];
                return false;
            }
        }

        internal void GiveDrumQuiet(string from, float seconds)
        {
            drumQuietEnd = Mathf.Max(drumQuietEnd, clockNow + seconds);
            drumQuietOn = true;
            RewardsGiven++;
            RewardLog.Add("Quiet");
            director.Announce($"{from} · {Merit(15)} · {seconds:0}초 동안 북소리에 빨라지지 않음", Jade);
        }

        void ClearDrumQuiet() { drumQuietOn = false; drumQuietEnd = 0f; }

        // ================================================================== 사건 ②: 녹림의 배신자 (추론)
        class TraitorTokens : Incident
        {
            readonly Vector3[] tokens = new Vector3[3];
            readonly Transform[] tokenT = new Transform[3];
            readonly bool[] gone = new bool[3];
            int blank;

            public TraitorTokens() { name = "녹림의 배신자"; Line = "“진짜 운송패는 뒷면이 비었소.”"; }

            public override bool Prepare()
            {
                gone[0] = gone[1] = gone[2] = false;
                Vector3 me = x.Spawner.PlayerGround();
                if (!x.FloorAround(me, 7f, 13f, out Vector3 mid, q => Mathf.Abs(q.y - me.y) < 1f)) return false;
                Vector3 face = Flat(me - mid).normalized;
                if (face.sqrMagnitude < 0.01f) face = Vector3.back;
                Vector3 side = Vector3.Cross(Vector3.up, face);
                blank = x.rng.Next(3);
                int shape = x.rng.Next(3);
                for (int i = 0; i < 3; i++)
                {
                    if (!x.Floor(mid + side * ((i - 1) * 3f), 1.2f, out tokens[i])) return false;
                    var r = Keep(ExploreProps.Root("운송패", tokens[i])).transform;
                    r.rotation = Quaternion.LookRotation(face);
                    ExploreProps.Part(r, "Cube.fbx", new Vector3(0f, 0.25f, 0f), new Vector3(0.12f, 0.5f, 0.12f), ExploreProps.Wood, false);
                    ExploreProps.Part(r, "Cube.fbx", new Vector3(0f, 1.0f, 0f), new Vector3(0.9f, 1.1f, 0.08f), new Color(0.62f, 0.48f, 0.3f), false);
                    // 앞면: 모두 같은 무늬
                    ExploreProps.Emblem(r, shape, new Vector3(0f, 1.0f, 0.06f), 0.3f, new Color(0.85f, 0.2f, 0.15f));
                    // 뒷면: 진짜만 비었다
                    if (i != blank) ExploreProps.Emblem(r, (shape + 1 + i) % 3, new Vector3(0f, 1.0f, -0.06f), 0.3f, new Color(0.9f, 0.88f, 0.75f));
                    tokenT[i] = r;
                }
                return true;
            }

            public override void Tick(float dt)
            {
                for (int i = 0; i < 3; i++)
                {
                    if (gone[i] || !x.Near(tokens[i], 1.1f)) continue;
                    if (i == blank)
                    {
                        x.Give(name + " · 뒷면이 빈 운송패", ExploreReward.Appraisal, ExploreReward.Merit15);
                        Finished = true;
                        return;
                    }
                    gone[i] = true;
                    tokenT[i].gameObject.SetActive(false);
                    HitFeel.Spark(tokens[i] + Vector3.up, Vector3.up, new Color(0.7f, 0.55f, 0.35f), 1f, false);
                    x.director.Announce("가짜 패다 — 뒤집혀 사라졌다", new Color(0.8f, 0.7f, 0.6f));
                }
            }

            public override bool Marker(out Vector3 p) { p = tokens[1]; return true; }
            public override string Goal => "뒤로 돌아가거나 위에서 보고, 뒷면이 빈 운송패를 밟는다";

            public override bool DebugTarget(int choice, out Vector3 p)
            {
                if (choice == 1) for (int i = 0; i < 3; i++) if (i != blank && !gone[i]) { p = tokens[i]; return true; }
                p = tokens[blank];
                return true;
            }
        }

        // ================================================================== 사건 ③: 산채의 밥 짓는 연기 (구호)
        class RiceSmoke : Incident
        {
            Vector3 pile;
            readonly Vector3[] stoves = new Vector3[2];
            readonly bool[] fed = new bool[2];
            Transform sack;
            bool carrying;
            int delivered;

            public RiceSmoke() { name = "산채의 밥 짓는 연기"; Line = "징발당한 인부들이 빈 화로 앞에 모여 있다"; }

            public override bool Prepare()
            {
                fed[0] = fed[1] = false; carrying = false; delivered = 0;
                Vector3 me = x.Spawner.PlayerGround();
                if (!x.FloorAround(me, 4f, 9f, out pile)) return false;
                if (!x.FloorAround(pile, 9f, 18f, out stoves[0])) return false;
                if (!x.FloorAround(pile, 9f, 20f, out stoves[1], q => FlatDist(q, stoves[0]) > 10f)) return false;
                var pr = Keep(ExploreProps.Root("쌀가마", pile)).transform;
                for (int k = 0; k < 4; k++)
                    ExploreProps.Part(pr, "Sphere.fbx", new Vector3((k % 2 - 0.5f) * 0.6f, 0.3f + (k / 2) * 0.4f, 0f), new Vector3(0.6f, 0.4f, 0.45f), new Color(0.85f, 0.8f, 0.66f), false);
                ExploreProps.Beam(pr, new Color(0.95f, 0.92f, 0.8f), 3f, 0.35f);
                for (int i = 0; i < 2; i++)
                {
                    var s = Keep(ExploreProps.Root("화로", stoves[i])).transform;
                    ExploreProps.Part(s, "Cylinder.fbx", new Vector3(0f, 0.35f, 0f), new Vector3(1.1f, 0.35f, 1.1f), new Color(0.25f, 0.22f, 0.2f), false);
                    ExploreProps.Part(s, "Sphere.fbx", new Vector3(0f, 0.75f, 0f), new Vector3(1.0f, 0.4f, 1.0f), new Color(0.15f, 0.14f, 0.13f), false);
                    for (int w = 0; w < 2; w++)
                    {
                        var fig = ExploreProps.Figure(x.Spawner.enemyPrefab, new Color(0.75f, 0.62f, 0.48f), out _);
                        Keep(fig.gameObject);
                        Vector3 off = Quaternion.Euler(0f, 60f + w * 150f + i * 40f, 0f) * Vector3.forward * 1.6f;
                        fig.position = stoves[i] + off;
                        fig.rotation = Quaternion.LookRotation(-off);
                        fig.localScale *= 0.92f;
                    }
                }
                return true;
            }

            public override void Tick(float dt)
            {
                if (!carrying)
                {
                    if (x.Near(pile, 1.8f))
                    {
                        carrying = true;
                        sack = Keep(ExploreProps.Root("쌀자루", x.PlayerPos)).transform;
                        ExploreProps.Part(sack, "Sphere.fbx", Vector3.zero, new Vector3(0.55f, 0.4f, 0.4f), new Color(0.85f, 0.8f, 0.66f), false);
                    }
                    return;
                }
                sack.position = x.PlayerPos + Vector3.up * 2.1f;
                for (int i = 0; i < 2; i++)
                {
                    if (fed[i] || !x.Near(stoves[i], 2f)) continue;
                    fed[i] = true; carrying = false; delivered++;
                    Object.Destroy(sack.gameObject);
                    var smoke = Keep(ExploreProps.Root("밥짓는연기", stoves[i])).transform;
                    ExploreProps.Beam(smoke, new Color(0.95f, 0.95f, 0.95f), 9f, 0.9f);
                    ExploreProps.Part(smoke, "Sphere.fbx", new Vector3(0f, 1f, 0f), new Vector3(0.7f, 0.5f, 0.7f), new Color(1f, 0.55f, 0.2f, 0.9f), true);
                    if (delivered == 1) x.Give(name + " · 첫 화로", ExploreReward.Pill);
                    else { x.Give(name + " · 둘째 화로", ExploreReward.Merit25); Finished = true; }
                    return;
                }
            }

            public override bool Marker(out Vector3 p)
            {
                p = pile;
                if (!carrying) return true;
                float best = float.MaxValue;
                for (int i = 0; i < 2; i++) { if (fed[i]) continue; float d = FlatDist(stoves[i], x.PlayerPos); if (d < best) { best = d; p = stoves[i]; } }
                return true;
            }

            public override string Goal => carrying ? $"쌀자루를 빈 화로로 ({delivered}/2)" : $"쌀가마에서 쌀자루를 받는다 ({delivered}/2)";

            public override bool DebugTarget(int choice, out Vector3 p)
            {
                p = pile;
                if (!carrying) return true;
                for (int i = 0; i < 2; i++) if (!fed[i]) { p = stoves[i]; return true; }
                return false;
            }
        }
    }
}
