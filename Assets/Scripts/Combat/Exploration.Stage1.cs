using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Murim.Combat
{
    /// <summary>
    /// 1단계 산 아래 객잔 「사라진 표사들」: 탐험처 셋(처마 위의 표기 · 우물에 비친 등불 · 외상 장부의 마지막 장)과
    /// 돌발 사건 셋(표사의 부탁 · 불붙은 객잔 · 취선의 술내기). 좌표는 1단계 맵 기준(맵 원점에서), 실제 자리는 놓을 때 바닥을 확인한다.
    /// 돌발 사건은 플레이어 가까이(길로 이어진 바닥, 대개 10~25m)에 놓는다.
    /// </summary>
    public partial class Exploration
    {
        void BuildStage(int stage)
        {
            switch (stage)
            {
                case 1:
                    Sites.Add(new EaveSign());
                    Sites.Add(new WellLantern());
                    Sites.Add(new InnLedger());
                    Incidents.Add(new EscortPlea());
                    Incidents.Add(new InnFire());
                    Incidents.Add(new WineCups());
                    break;
                case 2:
                    BuildStage2();
                    break;
                case 3:
                    BuildStage3();
                    break;
                // 4~6단계 탐험처·사건은 다음 작업 (기획안 순서: 계곡·잔도 → 산채·관문 → 본전)
            }
            foreach (var s in Sites) s.x = this;
            foreach (var i in Incidents) i.x = this;
        }

        static float FlatDist(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }
        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        /// <summary>술기운 (취선의 술내기): 45초 동안 공중 대시 뒤 첫 착지에서 둘레 5m 구슬을 끌어온다</summary>
        internal void GiveSweep(string from, bool bonus)
        {
            SweepTime = 45f;
            RewardsGiven++;
            RewardLog.Add("Sweep");
            if (bonus) Give(from + " · 술기운 45초", ExploreReward.Merit15);
            else director.Announce(from + " · 술기운 45초 (공중 대시 뒤 착지하면 둘레 구슬을 모은다)", Jade);
        }

        // ================================================================== 탐험처 A: 처마 위의 표기 (경공과 관찰)
        class EaveSign : Site
        {
            Vector3 flag, circle, mark, markStand, flyFrom;
            Transform bird, cloth;
            int step;           // 0 맴돌기 · 1 처마로 날아감 · 2 깃발 기다림 · 3 늑대 자국
            float t, fly;

            public EaveSign() { name = "처마 위의 표기"; }

            public override bool Build()
            {
                bool ok = false;
                float baseY = x.director.Map.transform.position.y;
                foreach (float lx in new[] { 7f, -7f })
                {
                    if (Physics.Raycast(x.L(lx, 14f, 7.2f), Vector3.down, out RaycastHit h, 14f, GameLayers.World, QueryTriggerInteraction.Ignore)
                        && h.point.y - baseY > 3f && h.normal.y > 0.8f) { flag = h.point; ok = true; break; }
                }
                if (!ok) return false;
                circle = x.L(0f, 5.8f, 2.5f);
                var f = Keep(ExploreProps.Root("표국깃발", flag)).transform;
                ExploreProps.Part(f, "Cube.fbx", new Vector3(0f, 0.8f, 0f), new Vector3(0.06f, 1.6f, 0.06f), ExploreProps.Wood, false);
                cloth = ExploreProps.Part(f, "Cube.fbx", new Vector3(0.28f, 1.3f, 0f), new Vector3(0.5f, 0.55f, 0.02f), new Color(0.2f, 0.38f, 0.85f), false);
                ExploreProps.Part(f, "Cube.fbx", new Vector3(0.28f, 1.3f, 0f), new Vector3(0.54f, 0.59f, 0.012f), new Color(0.4f, 0.65f, 1f, 0.35f), true);
                ExploreProps.Beam(f, Blue, 3f, 0.3f);
                bird = ExploreProps.Bird();
                bird.position = circle;
                Keep(bird.gameObject);
                return true;
            }

            public override void Tick(float dt)
            {
                t += dt;
                ExploreProps.Flap(bird, t);
                if (cloth != null) cloth.localRotation = Quaternion.Euler(0f, Mathf.Sin(t * 2.3f) * 14f, 0f);
                switch (step)
                {
                    case 0:   // 객잔 앞을 맴돈다 (출발 자리에서도 보인다)
                        bird.position = circle + new Vector3(Mathf.Cos(t * 1.6f) * 2.6f, Mathf.Sin(t * 3.1f) * 0.3f, Mathf.Sin(t * 1.6f) * 2.6f);
                        bird.rotation = Quaternion.LookRotation(new Vector3(-Mathf.Sin(t * 1.6f), 0f, Mathf.Cos(t * 1.6f)));
                        if (x.Near(circle, 17f, -12f, 12f)) { step = 1; fly = 0f; flyFrom = bird.position; found = true; }
                        break;
                    case 1:   // 처마의 깃발로 날아가 앉는다
                        {
                            fly += dt / 1.8f;
                            Vector3 to = flag + Vector3.up * 1.68f;
                            float k = Mathf.SmoothStep(0f, 1f, fly);
                            Vector3 p = Vector3.Lerp(flyFrom, to, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 1.2f;
                            Vector3 d = Flat(p - bird.position);
                            if (d.sqrMagnitude > 1e-5f) bird.rotation = Quaternion.LookRotation(d);
                            bird.position = p;
                            if (fly >= 1f) step = 2;
                            break;
                        }
                    case 2:
                        bird.position = flag + Vector3.up * (1.68f + Mathf.Abs(Mathf.Sin(t * 3f)) * 0.03f);
                        if (x.Near(flag, 1.9f, -1.3f, 2.6f)) RevealMark();
                        break;
                    case 3:
                        bird.position += (Vector3.up * 3f + bird.forward * 5f) * dt;
                        if (x.Near(mark, 3f, -2.5f, 3f))
                        {
                            x.Give(name, ExploreReward.Merit15, ExploreReward.Vision);
                            x.SiteDone(this);
                            Cleanup();
                        }
                        break;
                }
            }

            /// <summary>깃발을 스치면 마당 바깥 돌담 한 곳에 흰 늑대 자국이 드러난다 (판마다 다른 담)</summary>
            void RevealMark()
            {
                step = 3;
                found = true;
                var cands = new List<Vector4> { new Vector4(-14f, -20.5f, 0f, 1f), new Vector4(-22.5f, 8f, 1f, 0f), new Vector4(22.5f, -6f, -1f, 0f) };
                for (int i = cands.Count - 1; i > 0; i--) { int j = x.rng.Next(i + 1); var tmp = cands[i]; cands[i] = cands[j]; cands[j] = tmp; }
                bool placed = false;
                foreach (var c in cands)
                {
                    Vector3 n = new Vector3(c.z, 0f, c.w);
                    Vector3 from = x.L(c.x, 1.0f, c.y) + n * 3f;
                    if (!Physics.Raycast(from, -n, out RaycastHit h, 5f, GameLayers.World, QueryTriggerInteraction.Ignore)) continue;
                    if (!x.Floor(h.point + n * 1.4f - Vector3.up * 0.9f, 2f, out markStand)) continue;
                    Place(h.point + h.normal * 0.04f, h.normal);
                    placed = true;
                    break;
                }
                if (!placed)
                {
                    // 담을 못 찾으면 마당 바닥에 흰 돌 표식
                    x.FloorAround(x.PlayerPos, 8f, 16f, out markStand);
                    Place(markStand + Vector3.up * 1f, Vector3.back);
                }
                x.director.Announce("깃발을 스치자 마당 바깥 돌담에 흰 늑대 자국이 드러났다", Blue);
            }

            void Place(Vector3 at, Vector3 normal)
            {
                mark = at;
                var m = Keep(ExploreProps.Root("늑대자국", at)).transform;
                m.rotation = Quaternion.LookRotation(-normal);
                for (int k = -1; k <= 1; k++)
                    ExploreProps.Part(m, "Cube.fbx", new Vector3(k * 0.2f, 0.1f, 0f), new Vector3(0.07f, 0.75f, 0.02f), new Color(1f, 1f, 1f, 0.9f), true, new Vector3(0f, 0f, 22f));
                var b = Keep(ExploreProps.Root("늑대자국빛", markStand)).transform;
                ExploreProps.Beam(b, Color.white, 3.5f, 0.35f);
            }

            public override bool Marker(out Vector3 p)
            {
                p = step == 3 ? mark : step == 2 ? flag : circle;
                return true;
            }

            public override string Goal => step == 2 ? "처마 위 푸른 표국 깃발을 스친다 (담·수레를 밟고 오른다)" : step == 3 ? "흰 늑대 자국이 난 돌담으로" : null;

            public override bool DebugTarget(int choice, out Vector3 p)
            {
                p = step == 3 ? markStand : flag + Vector3.up * 0.1f;
                return true;
            }
        }

        // ================================================================== 탐험처 B: 우물에 비친 등불 (작은 수수께끼)
        class WellLantern : Site
        {
            class Lantern { public Vector3 pos; public Transform lamp, emblem; public int shape; public bool wrong; }
            Vector3 well, wellStand;
            Transform glint, sign;
            int shape, step;
            float t;
            readonly List<Lantern> lanterns = new List<Lantern>();

            public WellLantern() { name = "우물에 비친 등불"; }

            public override bool Build()
            {
                well = x.L(-6f, 0f, -13.5f);
                if (!x.Floor(well + Vector3.right * 2.2f, 1.5f, out wellStand)) return false;
                var g = Keep(ExploreProps.Root("우물빛", well + Vector3.up * 0.95f)).transform;
                glint = ExploreProps.Part(g, "Sphere.fbx", Vector3.zero, Vector3.one * 0.35f, new Color(1f, 0.85f, 0.5f, 0.8f), true);
                ExploreProps.Beam(g, new Color(1f, 0.85f, 0.5f), 2.5f, 0.25f);
                return true;
            }

            public override void Tick(float dt)
            {
                t += dt;
                if (glint != null) glint.localScale = Vector3.one * (0.3f + 0.08f * Mathf.Sin(t * 4f));
                if (sign != null) sign.Rotate(0f, 70f * dt, 0f, Space.World);
                foreach (var l in lanterns) if (l.emblem != null) l.emblem.Rotate(0f, 70f * dt, 0f, Space.World);
                if (step == 0)
                {
                    if (x.Near(well, 3.2f)) Reveal();
                    return;
                }
                foreach (var l in lanterns)
                {
                    if (l.wrong || !x.Near(l.pos, 1.3f)) continue;
                    if (l.shape == shape)
                    {
                        x.Give(name, ExploreReward.Pill);
                        x.SiteDone(this);
                        Cleanup();
                        return;
                    }
                    // 틀린 등롱: 물방울 무늬가 떠오르고 다시 고를 수 있다
                    l.wrong = true;
                    if (l.lamp != null) l.lamp.gameObject.SetActive(false);
                    SwordFx.GroundRing(l.pos + Vector3.up * 0.05f, 1.6f, new Color(0.5f, 0.75f, 1f), x.Combat.Glow);
                    x.director.Announce("물방울 무늬 — 이 등롱이 아니다", new Color(0.6f, 0.8f, 1f));
                }
            }

            void Reveal()
            {
                step = 1;
                found = true;
                shape = x.rng.Next(3);
                var s = Keep(ExploreProps.Root("우물무늬", well + Vector3.up * 2.1f)).transform;
                sign = ExploreProps.Emblem(s, shape, Vector3.zero, 0.55f, new Color(1f, 0.9f, 0.6f, 0.9f));
                // 등롱 셋: 우물 둘레 6~13m, 서로 4.5m 넘게
                var order = new List<int> { 0, 1, 2 };
                for (int i = 2; i > 0; i--) { int j = x.rng.Next(i + 1); int tmp = order[i]; order[i] = order[j]; order[j] = tmp; }
                foreach (int sh in order)
                {
                    if (!x.FloorAround(well, 6f, 13f, out Vector3 p, q => Far(q, 4.5f)) && !x.FloorAround(well, 4f, 18f, out p, q => Far(q, 3.5f))) continue;
                    var root = Keep(ExploreProps.Root("등롱", p)).transform;
                    ExploreProps.Part(root, "Cube.fbx", new Vector3(0f, 1.25f, 0f), new Vector3(0.1f, 2.5f, 0.1f), ExploreProps.Wood, false);
                    ExploreProps.Part(root, "Cube.fbx", new Vector3(0.3f, 2.45f, 0f), new Vector3(0.65f, 0.06f, 0.06f), ExploreProps.Wood, false);
                    var lamp = ExploreProps.Part(root, "Cube.fbx", new Vector3(0.55f, 2.1f, 0f), new Vector3(0.32f, 0.42f, 0.32f), new Color(1f, 0.45f, 0.2f, 0.9f), true);
                    var em = ExploreProps.Emblem(root, sh, new Vector3(0.55f, 1.55f, 0f), 0.38f, new Color(1f, 0.9f, 0.6f, 0.9f));
                    lanterns.Add(new Lantern { pos = p, lamp = lamp, emblem = em, shape = sh });
                }
                bool any = false;
                foreach (var l in lanterns) if (l.shape == shape) any = true;
                if (!any && lanterns.Count > 0) { shape = lanterns[0].shape; Object.Destroy(sign.gameObject); sign = ExploreProps.Emblem(s, shape, Vector3.zero, 0.55f, new Color(1f, 0.9f, 0.6f, 0.9f)); }
                x.director.Announce($"우물에 비친 등불 하나가 거꾸로 흔들린다 — {ExploreProps.EmblemNames[shape]} 무늬", new Color(1f, 0.85f, 0.5f));
            }

            bool Far(Vector3 q, float d)
            {
                if (FlatDist(q, well) < 4f) return false;
                foreach (var l in lanterns) if (FlatDist(q, l.pos) < d) return false;
                return true;
            }

            public override bool Marker(out Vector3 p)
            {
                p = well;
                if (step == 0) return true;
                float best = float.MaxValue;
                foreach (var l in lanterns)
                {
                    if (l.wrong) continue;
                    float d = FlatDist(l.pos, x.PlayerPos);
                    if (d < best) { best = d; p = l.pos; }
                }
                return true;
            }

            public override string Goal => step == 1 ? $"우물에 비친 {ExploreProps.EmblemNames[shape]} 무늬와 같은 등롱 아래로" : null;

            public override bool DebugTarget(int choice, out Vector3 p)
            {
                p = wellStand;
                if (step == 0) return true;
                Lantern right = null, wrong = null;
                foreach (var l in lanterns) { if (l.shape == shape) right = l; else if (!l.wrong && wrong == null) wrong = l; }
                bool triedWrong = false;
                foreach (var l in lanterns) if (l.wrong) triedWrong = true;
                if (choice == 1 && !triedWrong && wrong != null) { p = wrong.pos; return true; }
                if (right == null) return false;
                p = right.pos;
                return true;
            }

            public override void Cleanup() { base.Cleanup(); lanterns.Clear(); glint = sign = null; }
        }

        // ================================================================== 탐험처 C: 외상 장부의 마지막 장 (갈림길)
        class InnLedger : Site
        {
            Vector3 table, tableStand, cart, shop;
            Transform book;
            readonly List<Transform> seals = new List<Transform>();
            int step;
            float t;

            public InnLedger() { name = "외상 장부의 마지막 장"; }

            public override bool Build()
            {
                if (!Physics.Raycast(x.L(6.5f, 5f, -6.5f), Vector3.down, out RaycastHit h, 6f, GameLayers.World, QueryTriggerInteraction.Ignore)) return false;
                table = h.point;
                if (!x.Floor(x.L(6.5f, 0f, -8.4f), 2f, out tableStand)) tableStand = table;
                if (!x.Floor(x.L(-9.2f, 0f, -11.2f), 2.5f, out cart)) return false;    // 짐수레 곁
                if (!x.Floor(x.L(-12.4f, 0f, 7f), 2.5f, out shop)) return false;       // 서쪽 민가 = 뒤뜰 약방
                var b = Keep(ExploreProps.Root("외상장부", table + Vector3.up * 0.05f)).transform;
                book = b;
                ExploreProps.Part(b, "Cube.fbx", Vector3.zero, new Vector3(0.36f, 0.07f, 0.27f), new Color(0.18f, 0.3f, 0.7f), false, new Vector3(0f, 20f, 0f));
                ExploreProps.Part(b, "Cube.fbx", new Vector3(0f, 0.005f, 0f), new Vector3(0.33f, 0.072f, 0.25f), new Color(0.92f, 0.88f, 0.78f), false, new Vector3(0f, 20f, 0f));
                ExploreProps.Beam(b, Blue, 2.6f, 0.25f);
                return true;
            }

            public override void Tick(float dt)
            {
                t += dt;
                foreach (var s in seals) if (s != null) s.Rotate(0f, 90f * dt, 0f, Space.World);
                if (step == 0)
                {
                    if (x.Near(table, 1.9f)) Pick();
                    return;
                }
                if (book != null) book.position = x.PlayerPos + Vector3.up * (2.15f + Mathf.Sin(t * 3f) * 0.05f);
                if (x.Near(cart, 2.4f)) Deliver("수레에 돌려주었다", ExploreReward.Appraisal);
                else if (x.Near(shop, 2.4f)) Deliver("약방에 전했다", ExploreReward.Affinity);
            }

            void Pick()
            {
                step = 1;
                found = true;
                foreach (Transform c in book) if (c.name == "Beam") c.gameObject.SetActive(false);
                foreach (var at in new[] { cart, shop })
                {
                    var s = Keep(ExploreProps.Root("도장", at + Vector3.up * 2.3f)).transform;
                    var spin = ExploreProps.Part(s, "Cube.fbx", Vector3.zero, new Vector3(0.5f, 0.5f, 0.05f), new Color(1f, 0.3f, 0.25f, 0.9f), true);
                    seals.Add(spin);
                    var bm = Keep(ExploreProps.Root("도장빛", at)).transform;
                    ExploreProps.Beam(bm, new Color(1f, 0.35f, 0.3f), 4f, 0.35f);
                }
                x.director.Announce("장부를 주웠다 — 같은 도장이 짐수레와 약방에 떠올랐다", Blue);
            }

            void Deliver(string what, ExploreReward r)
            {
                x.Give($"{name} · {what}", r);
                x.SiteDone(this);
                Cleanup();
            }

            public override bool Marker(out Vector3 p)
            {
                p = table;
                if (step == 0) return true;
                p = FlatDist(cart, x.PlayerPos) < FlatDist(shop, x.PlayerPos) ? cart : shop;
                return true;
            }

            public override string Goal => step == 1 ? "장부를 짐수레(감정) 또는 약방(인연) 한 곳에 전한다" : null;

            public override bool DebugTarget(int choice, out Vector3 p)
            {
                p = step == 0 ? tableStand : choice == 1 ? shop : cart;
                return true;
            }

            public override void Cleanup() { base.Cleanup(); seals.Clear(); book = null; }
        }

        // ================================================================== 사건 ①: 표사의 부탁 (구출과 추격 중 택일)
        class EscortPlea : Incident
        {
            Vector3 escortPos;
            Transform escort, knot, scout;
            Animator scoutAnim;
            readonly List<Vector3> route = new List<Vector3>();
            readonly List<int> stops = new List<int>();
            int ci, stopsDone;
            float wait, hold;

            public EscortPlea() { name = "표사의 부탁"; Line = "“장부를 되찾아 주시오… 아니, 먼저 사형을!”"; }

            public override bool Prepare()
            {
                route.Clear(); stops.Clear(); ci = 0; stopsDone = 0; wait = 0f; hold = 0f;
                Vector3 me = x.Spawner.PlayerGround();
                if (!x.FloorAround(me, 12f, 20f, out escortPos)) return false;
                Vector3 dirE = Flat(escortPos - me).normalized;
                if (!x.FloorAround(me, 10f, 16f, out Vector3 s0, p => Vector3.Angle(Flat(p - me), dirE) > 70f)) return false;
                // 큰길: 앞 자리보다 플레이어에게서 멀어지는 쪽으로 세 번
                var wps = new List<Vector3> { s0 };
                Vector3 cur = s0;
                for (int k = 0; k < 3; k++)
                {
                    Vector3 c0 = cur;
                    if (!x.FloorAround(c0, 9f, 15f, out Vector3 nx, p => FlatDist(p, me) > FlatDist(c0, me) + 3f)) break;
                    wps.Add(nx);
                    cur = nx;
                }
                if (wps.Count < 3) return false;
                var path = new NavMeshPath();
                route.Add(wps[0]);
                for (int i = 0; i + 1 < wps.Count; i++)
                {
                    if (!NavMesh.CalculatePath(wps[i], wps[i + 1], NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) return false;
                    for (int k = 1; k < path.corners.Length; k++) route.Add(path.corners[k]);
                    if (i < 2) stops.Add(route.Count - 1);   // 두 번 멈춘다
                }

                // 쓰러진 표사와 풀어야 할 매듭
                escort = ExploreProps.Figure(x.Spawner.enemyPrefab, new Color(0.55f, 0.7f, 1f), out var ea);
                Keep(escort.gameObject);
                escort.position = escortPos + Vector3.up * 0.18f;
                escort.rotation = Quaternion.Euler(-90f, x.rng.Next(360), 0f);
                if (ea != null) ea.speed = 0f;
                var k0 = Keep(ExploreProps.Root("매듭", escortPos + Vector3.up * 0.45f)).transform;
                knot = ExploreProps.Part(k0, "Cylinder.fbx", Vector3.zero, new Vector3(0.7f, 0.02f, 0.7f), new Color(0.45f, 0.75f, 1f, 0.9f), true);
                ExploreProps.Beam(k0, Blue, 4f, 0.4f);

                // 장부를 들고 달아나는 붉은 두건의 척후
                scout = ExploreProps.Figure(x.Spawner.enemyPrefab, new Color(1f, 0.9f, 0.85f), out scoutAnim);
                Keep(scout.gameObject);
                scout.position = route[0];
                ExploreProps.OnHead(scout, "Sphere.fbx", new Vector3(0f, 0.08f, 0f), new Vector3(0.34f, 0.26f, 0.36f), new Color(0.8f, 0.1f, 0.08f));
                var sb = ExploreProps.Part(scout, "Cube.fbx", new Vector3(0f, 2.4f, 0f), new Vector3(0.36f, 0.07f, 0.27f), new Color(0.18f, 0.3f, 0.7f), false);
                ExploreProps.Beam(scout, new Color(1f, 0.35f, 0.3f), 3.5f, 0.35f);
                return true;
            }

            public override void Tick(float dt)
            {
                // 매듭: 곁에 0.5초 머물면 풀린다
                if (x.Near(escortPos, 1.6f)) hold += dt; else hold = Mathf.Max(0f, hold - dt);
                if (knot != null) knot.localScale = new Vector3(0.7f, 0.02f, 0.7f) * Mathf.Lerp(1f, 0.3f, hold / 0.5f);
                if (hold >= 0.5f)
                {
                    escort.rotation = Quaternion.Euler(0f, escort.eulerAngles.y, 0f);
                    escort.position = escortPos;
                    x.Give(name + " · 표사를 구했다", ExploreReward.Pill, ExploreReward.Merit15);
                    Finished = true;
                    return;
                }
                // 척후: 큰길을 달리다 두 번 멈춘다
                float speed = 0f;
                if (wait > 0f) wait -= dt;
                else if (ci < route.Count)
                {
                    Vector3 to = route[ci];
                    Vector3 d = to - scout.position;
                    float step = 6.2f * dt;
                    if (d.magnitude <= step)
                    {
                        scout.position = to;
                        if (stops.Contains(ci) && stopsDone < 2) { wait = 2.5f; stopsDone++; }
                        ci++;
                    }
                    else scout.position += d.normalized * step;
                    if (Flat(d).sqrMagnitude > 1e-4f) scout.rotation = Quaternion.LookRotation(Flat(d));
                    speed = 6.2f;
                }
                if (scoutAnim != null) scoutAnim.SetFloat("Speed", speed, 0.1f, dt);
                if (x.Near(scout.position, 1.8f, -2f, 2.5f))
                {
                    x.Give(name + " · 장부를 되찾았다", ExploreReward.Appraisal, ExploreReward.Merit15);
                    Finished = true;
                }
            }

            public override bool Marker(out Vector3 p)
            {
                p = FlatDist(escortPos, x.PlayerPos) < FlatDist(scout.position, x.PlayerPos) ? escortPos : scout.position;
                return true;
            }

            public override string Goal => "쓰러진 표사의 매듭 풀기(소환단) 또는 달아나는 척후 붙잡기(감정)";

            public override bool DebugTarget(int choice, out Vector3 p)
            {
                p = choice == 1 && scout != null ? scout.position : escortPos;
                return true;
            }
        }

        // ================================================================== 사건 ②: 불붙은 객잔 (동선 바꾸기)
        class InnFire : Incident
        {
            readonly Vector3[] barrels = new Vector3[3];
            readonly Transform[] flames = new Transform[3];
            readonly Transform[] glows = new Transform[3];
            readonly bool[] lit = new bool[3], doused = new bool[3];
            readonly List<Vector3> waters = new List<Vector3>();
            Transform aura;
            int out_;
            bool hasWater, rewarded2, extraBucket;
            float t;

            public InnFire() { name = "불붙은 객잔"; Line = "취화꾼이 술독에 불을 질렀다!"; }

            public override bool Prepare()
            {
                t = 0f; out_ = 0; hasWater = rewarded2 = extraBucket = false;
                waters.Clear();
                for (int i = 0; i < 3; i++) { lit[i] = doused[i] = false; flames[i] = glows[i] = null; }
                Vector3 me = x.Spawner.PlayerGround();
                for (int i = 0; i < 3; i++)
                {
                    int n = i;
                    if (!x.FloorAround(me, 8f, 18f, out barrels[i], p => { for (int k = 0; k < n; k++) if (FlatDist(p, barrels[k]) < 6f) return false; return true; })) return false;
                }
                // 물: 가까운 우물(길로 30m 안), 없으면 물동이
                Vector3 well = x.L(-6f, 0f, -13.5f);
                if (x.StageNumber == 1 && FlatDist(well, me) < 30f && x.Floor(well + Vector3.right * 2.2f, 1.5f, out Vector3 ws) && x.PathOk(ws, me)) waters.Add(ws);
                else
                {
                    if (!x.FloorAround(me, 4f, 8f, out Vector3 bk)) return false;
                    AddBucket(bk);
                }
                for (int i = 0; i < 3; i++)
                {
                    var b = Keep(ExploreProps.Root("술독", barrels[i])).transform;
                    ExploreProps.Part(b, "Cylinder.fbx", new Vector3(0f, 0.5f, 0f), new Vector3(0.8f, 0.5f, 0.8f), new Color(0.45f, 0.3f, 0.18f), false);
                    ExploreProps.Part(b, "Cylinder.fbx", new Vector3(0f, 0.82f, 0f), new Vector3(0.84f, 0.06f, 0.84f), new Color(0.65f, 0.15f, 0.1f), false);
                    glows[i] = ExploreProps.Part(b, "Cylinder.fbx", new Vector3(0f, 0.5f, 0f), new Vector3(0.86f, 0.52f, 0.86f), new Color(1f, 0.4f, 0.1f, 0.5f), true);
                    glows[i].gameObject.SetActive(false);
                    flames[i] = ExploreProps.Part(b, "Sphere.fbx", new Vector3(0f, 1.3f, 0f), new Vector3(0.6f, 1f, 0.6f), new Color(1f, 0.55f, 0.15f, 0.85f), true);
                    flames[i].gameObject.SetActive(false);
                }
                return true;
            }

            void AddBucket(Vector3 at)
            {
                waters.Add(at);
                var b = Keep(ExploreProps.Root("물동이", at)).transform;
                ExploreProps.Part(b, "Cylinder.fbx", new Vector3(0f, 0.3f, 0f), new Vector3(0.6f, 0.3f, 0.6f), ExploreProps.Wood, false);
                ExploreProps.Part(b, "Cylinder.fbx", new Vector3(0f, 0.58f, 0f), new Vector3(0.52f, 0.02f, 0.52f), new Color(0.4f, 0.7f, 1f, 0.9f), true);
                ExploreProps.Beam(b, new Color(0.4f, 0.7f, 1f), 3f, 0.3f);
            }

            public override void Tick(float dt)
            {
                t += dt;
                for (int i = 0; i < 3; i++)
                {
                    float at = 1.5f + 5f * i;    // 차례로 달아오른다
                    if (!lit[i] && !doused[i] && t >= at)
                    {
                        lit[i] = true;
                        glows[i].gameObject.SetActive(true);
                        flames[i].gameObject.SetActive(true);
                    }
                    if (lit[i] && flames[i] != null)
                    {
                        float f = 1f + 0.18f * Mathf.Sin(t * 17f + i) + 0.1f * Mathf.Sin(t * 29f + i * 2f);
                        flames[i].localScale = new Vector3(0.6f, 1f * f, 0.6f);
                    }
                }
                if (!extraBucket && t >= 16f)
                {
                    // 중간에 술독 곁에 물동이가 하나 더 생긴다
                    extraBucket = true;
                    Vector3 c = (barrels[0] + barrels[1] + barrels[2]) / 3f;
                    if (x.FloorAround(c, 2f, 6f, out Vector3 bk)) AddBucket(bk);
                }
                if (!hasWater)
                {
                    foreach (var w in waters)
                        if (x.Near(w, 2.4f))
                        {
                            hasWater = true;
                            if (aura == null)
                            {
                                aura = Keep(ExploreProps.Root("물기운", x.PlayerPos)).transform;
                                ExploreProps.Part(aura, "Cylinder.fbx", Vector3.zero, new Vector3(1.6f, 0.01f, 1.6f), new Color(0.4f, 0.7f, 1f, 0.6f), true);
                            }
                            aura.gameObject.SetActive(true);
                            break;
                        }
                }
                if (aura != null) { aura.position = x.PlayerPos + Vector3.up * 0.08f; aura.Rotate(0f, 120f * dt, 0f); }
                if (hasWater)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        if (!lit[i] || doused[i] || !x.Near(barrels[i], 2.1f)) continue;
                        doused[i] = true; lit[i] = false; out_++;
                        hasWater = false;
                        if (aura != null) aura.gameObject.SetActive(false);
                        flames[i].gameObject.SetActive(false);
                        glows[i].gameObject.SetActive(false);
                        HitFeel.Spark(barrels[i] + Vector3.up * 1.1f, Vector3.up, Color.white, 1.2f, false);
                        SwordFx.GroundRing(barrels[i] + Vector3.up * 0.05f, 1.8f, new Color(0.6f, 0.8f, 1f), x.Combat.Glow);
                        break;
                    }
                }
                if (out_ >= 2 && !rewarded2) { rewarded2 = true; x.Give(name + " · 불씨 둘을 껐다", ExploreReward.Training); }
                if (out_ >= 3) { x.Give(name + " · 셋 다 껐다", ExploreReward.Merit15); Finished = true; }
            }

            public override bool Marker(out Vector3 p)
            {
                p = default;
                float best = float.MaxValue;
                if (!hasWater) { foreach (var w in waters) { float d = FlatDist(w, x.PlayerPos); if (d < best) { best = d; p = w; } } return best < float.MaxValue; }
                for (int i = 0; i < 3; i++)
                {
                    if (doused[i]) continue;
                    float d = FlatDist(barrels[i], x.PlayerPos) + (lit[i] ? 0f : 100f);
                    if (d < best) { best = d; p = barrels[i]; }
                }
                return best < float.MaxValue;
            }

            public override string Goal => hasWater ? $"물기운을 두른 채 불붙은 술독 곁을 지난다 ({out_}/3)" : $"우물·물동이에서 물기운을 얻는다 ({out_}/3)";

            public override bool DebugTarget(int choice, out Vector3 p)
            {
                if (!hasWater) { p = waters[0]; return true; }
                for (int i = 0; i < 3; i++) if (lit[i] && !doused[i]) { p = barrels[i]; return true; }
                p = x.PlayerPos;
                return true;
            }

            public override void Cleanup() { base.Cleanup(); aura = null; }
        }

        // ================================================================== 사건 ③: 취선의 술내기 (경공 시합)
        class WineCups : Incident
        {
            readonly Vector3[] cups = new Vector3[3];
            readonly Transform[] cupT = new Transform[3];
            int next;
            bool touched;
            float t;

            public WineCups() { name = "취선의 술내기"; Line = "“내 술잔 하나 못 건드리면서 천하제일을 논하는가?”"; }

            public override bool Prepare()
            {
                next = 0; touched = false; t = 0f;
                Vector3 me = x.Spawner.PlayerGround();
                // 둘레의 높은 곳(담·수레·처마·지붕 끝)을 모은다
                var spots = new List<Vector3>();
                void Try(Vector3 c)
                {
                    if (!x.HighSpot(c, out Vector3 s)) return;
                    foreach (var o in spots) if ((o - s).sqrMagnitude < 2.25f) return;
                    spots.Add(s);
                }
                // 가까운 물건(담·수레·집) 윗면 가운데부터: 얇은 담도 놓치지 않게
                foreach (var col in Physics.OverlapSphere(me, 26f, GameLayers.World, QueryTriggerInteraction.Ignore))
                {
                    if (spots.Count >= 60) break;
                    var bb = col.bounds;
                    if (bb.size.x > 14f || bb.size.z > 14f || col.GetComponentInParent<WalkFloor>() != null) continue;
                    Try(bb.center);
                }
                for (int k = 0; k < 200 && spots.Count < 60; k++)
                {
                    float a = (float)(x.rng.NextDouble() * Mathf.PI * 2.0), r = Mathf.Lerp(3f, 26f, (float)x.rng.NextDouble());
                    Try(me + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
                }
                for (int i = spots.Count - 1; i > 0; i--) { int j = x.rng.Next(i + 1); var tmp = spots[i]; spots[i] = spots[j]; spots[j] = tmp; }
                // 잔 셋: 첫 잔은 5~16m, 다음 잔은 앞 잔에서 3.5~12m
                foreach (var a in spots)
                {
                    float d0 = FlatDist(a, me);
                    if (d0 < 5f || d0 > 16f) continue;
                    foreach (var b in spots)
                    {
                        float ab = FlatDist(a, b);
                        if (ab < 3.5f || ab > 12f) continue;
                        foreach (var c in spots)
                        {
                            float bc = FlatDist(b, c);
                            if (bc < 3.5f || bc > 12f || FlatDist(a, c) < 5f) continue;
                            cups[0] = a; cups[1] = b; cups[2] = c;
                            Place(me);
                            return true;
                        }
                    }
                }
                return false;
            }

            void Place(Vector3 me)
            {
                for (int i = 0; i < 3; i++)
                {
                    var r = Keep(ExploreProps.Root("술잔", cups[i])).transform;
                    cupT[i] = r;
                    ExploreProps.Part(r, "Cylinder.fbx", new Vector3(0f, 0.09f, 0f), new Vector3(0.22f, 0.08f, 0.22f), new Color(1f, 0.97f, 0.9f, 0.95f), true);
                    ExploreProps.Part(r, "Cylinder.fbx", new Vector3(0f, 0.02f, 0f), new Vector3(1f, 0.005f, 1f), new Color(1f, 0.95f, 0.75f, 0.35f), true);
                    ExploreProps.Beam(r, new Color(1f, 0.95f, 0.75f), 2.2f, 0.22f);
                }
                // 삿갓 쓴 노인: 첫 잔 아래 바닥
                if (x.Floor(cups[0] + (me - cups[0]).normalized * 1.5f, 3f, out Vector3 g))
                {
                    var old = ExploreProps.Figure(x.Spawner.enemyPrefab, new Color(0.85f, 0.8f, 0.65f), out _);
                    Keep(old.gameObject);
                    old.position = g;
                    Vector3 look = Flat(me - g);
                    if (look.sqrMagnitude > 0.01f) old.rotation = Quaternion.LookRotation(look);
                    ExploreProps.OnHead(old, "Cylinder.fbx", new Vector3(0f, 0.16f, 0f), new Vector3(0.8f, 0.04f, 0.8f), new Color(0.78f, 0.66f, 0.4f));
                    ExploreProps.OnHead(old, "Cylinder.fbx", new Vector3(0f, 0.22f, 0f), new Vector3(0.36f, 0.08f, 0.36f), new Color(0.78f, 0.66f, 0.4f));
                }
            }

            public override void Tick(float dt)
            {
                t += dt;
                for (int i = next; i < 3; i++) if (cupT[i] != null) cupT[i].Rotate(0f, 60f * dt, 0f);
                // 첫 잔을 밟은 뒤 마당·길 바닥을 딛으면 '땅을 밟지 않고'는 깨진다 (그래도 마지막 잔부터 이어 간다)
                if (next > 0 && next < 3 && x.OnWalkFloor()) touched = true;
                if (next < 3 && x.Near(cups[next], 1.15f, -0.6f, 1.6f))
                {
                    if (cupT[next] != null) cupT[next].gameObject.SetActive(false);
                    SwordFx.GroundRing(cups[next] + Vector3.up * 0.05f, 1.2f, new Color(1f, 0.95f, 0.75f), x.Combat.Glow);
                    next++;
                    if (next == 3)
                    {
                        x.GiveSweep(name + (touched ? " · 완주" : " · 땅을 밟지 않고 완주"), !touched);
                        Finished = true;
                    }
                }
            }

            public override bool Marker(out Vector3 p)
            {
                p = cups[Mathf.Min(next, 2)];
                return next < 3;
            }

            public override string Goal => $"술잔 {Mathf.Min(next + 1, 3)}/3 — 담·수레·처마의 잔을 차례로 밟는다" + (next > 0 && !touched ? " (땅을 밟지 않으면 공적)" : "");

            public override bool DebugTarget(int choice, out Vector3 p)
            {
                p = cups[Mathf.Min(next, 2)] + Vector3.up * 0.05f;
                return next < 3;
            }
        }
    }
}
