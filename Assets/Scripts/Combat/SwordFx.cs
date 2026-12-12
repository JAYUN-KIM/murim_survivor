using UnityEngine;

namespace Murim.Combat
{
    /// <summary>
    /// 문파마다 다른 검기·기의 발산 효과. 메시는 코드로 즉석에서 만들고 정점 색으로 옅어진다 (외부 파일 없음).
    ///  - 화산: 찌를 때마다 칼끝에서 곧게 뻗는 빛의 바늘(Stab), 흩날리는 매화 꽃잎(Petals), 마무리에 피어나는 매화(Bloom)
    ///  - 무당: 마무리 때 발밑에 퍼지며 도는 태극(Taiji)
    ///  - 종남: 땅을 따라 번지는 충격파 고리(GroundRing)
    /// </summary>
    public class SwordFx : MonoBehaviour
    {
        enum Kind { Stab, Bloom, Taiji, Ring }

        Kind kind;
        MeshFilter mf;
        Color[] baseCols, cols;
        float t, life, size, spin;
        Vector3 axisDir;   // 바늘: 뻗는 방향
        float width = 1f;  // 바늘 굵기 배율
        bool flat;         // 땅에 눕힌 검흔 (카메라를 보지 않는다)

        /// <summary>지금까지 만든 효과 수 (자동 점검용)</summary>
        public static int StabCount { get; private set; }
        public static int BloomCount { get; private set; }
        public static int TaijiCount { get; private set; }
        public static int RingCount { get; private set; }
        public static int PetalCount { get; private set; }

        static SwordFx Make(string name, Kind kind, Mesh mesh, Material mat, Vector3 pos, Quaternion rot, float life)
        {
            var go = new GameObject(name);
            go.transform.SetPositionAndRotation(pos, rot);
            var fx = go.AddComponent<SwordFx>();
            fx.kind = kind;
            fx.mf = go.AddComponent<MeshFilter>();
            fx.mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            if (kind == Kind.Stab) mr.sharedMaterials = FxLib.Pair(FxLib.Trace, mat); else mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            fx.baseCols = mesh.colors;
            fx.cols = new Color[fx.baseCols.Length];
            fx.life = life;
            return fx;
        }

        static Color Vivid(Color c, float a = 1f)
        {
            float mx = Mathf.Max(c.r, Mathf.Max(c.g, c.b, 1e-3f));
            return new Color(Mathf.Pow(c.r / mx, 1.5f), Mathf.Pow(c.g / mx, 1.5f), Mathf.Pow(c.b / mx, 1.5f), a);
        }

        // ------------------------------------------------------------------ 화산: 빛의 바늘 (찌르기)
        /// <summary>from에서 dir 쪽으로 length만큼 곧게 뻗는 빛의 바늘. 한순간에 뻗었다가 가늘어지며 사라진다</summary>
        public static void Stab(Vector3 from, Vector3 dir, float length, Color color, Material mat, float width = 1f, float life = 0.2f)
        {
            if (dir.sqrMagnitude < 1e-4f) return;
            dir.Normalize();
            var fx = Make("Stab", Kind.Stab, StabMesh(color), mat, from, Quaternion.LookRotation(dir), life);
            fx.axisDir = dir;
            fx.size = length;
            fx.width = width;
            fx.Billboard();
            fx.Animate(0f);
            StabCount++;
        }

        static Mesh StabMesh(Color color)
        {
            // 길이 1(+Z), 폭은 X. 빛줄기 그림(FxLib.Trace)을 입힌 띠 세 겹: 넓은 빛무리 · 문파 색 몸통 · 하얀 심.
            // 그림 가로 = 길이 방향 (밝은 머리가 칼끝 쪽 2/3), 세로 = 폭.
            Color v = Vivid(color);
            Color hot = Color.Lerp(v, Color.white, 0.45f);
            var verts = new System.Collections.Generic.List<Vector3>();
            var uvs = new System.Collections.Generic.List<Vector2>();
            var cols = new System.Collections.Generic.List<Color>();
            var tris = new System.Collections.Generic.List<int>();
            void Band(float w, Color c, float vh)
            {
                int o = verts.Count;
                verts.Add(new Vector3(-w, 0f, -0.05f)); uvs.Add(new Vector2(0.02f, 0.5f - vh));
                verts.Add(new Vector3(w, 0f, -0.05f)); uvs.Add(new Vector2(0.02f, 0.5f + vh));
                verts.Add(new Vector3(w, 0f, 1f)); uvs.Add(new Vector2(0.98f, 0.5f + vh));
                verts.Add(new Vector3(-w, 0f, 1f)); uvs.Add(new Vector2(0.98f, 0.5f - vh));
                for (int k = 0; k < 4; k++) cols.Add(c);
                tris.AddRange(new[] { o, o + 2, o + 1, o, o + 3, o + 2 });
            }
            float a0 = Mathf.Clamp01(color.a);
            Band(0.5f, new Color(v.r, v.g, v.b, 0.6f * a0), 0.2f);
            Band(0.2f, new Color(hot.r, hot.g, hot.b, a0), 0.1f);
            Band(0.08f, new Color(1f, 1f, 1f, Mathf.Min(1f, a0 + 0.2f)), 0.07f);
            var m = new Mesh { name = "Stab" };
            m.SetVertices(verts); m.SetUVs(0, uvs); m.SetColors(cols); m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>땅에 눕힌 검흔: from에서 dir 쪽으로 길게 그어지고 천천히 사라진다 (천강봉로검 V자, 천하삼십육검 방위)</summary>
        public static void GroundStreak(Vector3 from, Vector3 dir, float length, Color color, Material mat, float width = 1.4f, float life = 0.6f)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) return;
            dir.Normalize();
            var fx = Make("Streak", Kind.Stab, StabMesh(color), mat, from + Vector3.up * 0.06f, Quaternion.LookRotation(dir, Vector3.up), life);
            fx.axisDir = dir;
            fx.size = length;
            fx.width = width;
            fx.flat = true;
            fx.Animate(0f);
            StreakCount++;
        }

        public static int StreakCount { get; private set; }

        /// <summary>바늘·매화는 길이 방향을 축으로 카메라 쪽을 본다</summary>
        void Billboard()
        {
            if (flat) return;
            var cam = Camera.main;
            if (cam == null) return;
            if (kind == Kind.Stab)
            {
                Vector3 toCam = cam.transform.position - transform.position;
                Vector3 up = toCam - axisDir * Vector3.Dot(toCam, axisDir);
                if (up.sqrMagnitude < 1e-4f) up = Vector3.up;
                transform.rotation = Quaternion.LookRotation(axisDir, up);
            }
        }

        // ------------------------------------------------------------------ 화산: 매화 (마무리)
        /// <summary>at에서 face 쪽을 보는 다섯 잎 매화 테두리가 피어났다 진다</summary>
        public static void Bloom(Vector3 at, Vector3 face, float radius, Color color, Material mat)
        {
            face.y = 0f;
            if (face.sqrMagnitude < 1e-4f) face = Vector3.forward;
            var fx = Make("PlumBloom", Kind.Bloom, BloomMesh(color), mat, at, Quaternion.LookRotation(face.normalized), 0.42f);
            fx.size = radius;
            fx.spin = 90f;
            fx.Animate(0f);
            BloomCount++;
        }

        static Mesh BloomMesh(Color color)
        {
            // 다섯 잎 장미 곡선 r = 0.55 + 0.45|cos(2.5θ)| 을 따라 띠 (XY 평면, 반지름 1) + 가운데 꽃술 원
            Color v = Vivid(color);
            Color hot = Color.Lerp(v, Color.white, 0.5f);
            const int N = 160;
            var verts = new Vector3[(N + 1) * 4 + 1 + 25];
            var cols = new Color[verts.Length];
            var tris = new System.Collections.Generic.List<int>();
            for (int i = 0; i <= N; i++)
            {
                float th = i / (float)N * Mathf.PI * 2f;
                float r = 0.55f + 0.45f * Mathf.Abs(Mathf.Cos(2.5f * th));
                Vector3 d = new Vector3(Mathf.Cos(th), Mathf.Sin(th), 0f);
                int b = i * 4;
                verts[b + 0] = d * (r - 0.16f); cols[b + 0] = new Color(v.r, v.g, v.b, 0f);
                verts[b + 1] = d * (r - 0.02f); cols[b + 1] = new Color(hot.r, hot.g, hot.b, 0.9f);
                verts[b + 2] = d * r; cols[b + 2] = new Color(1f, 1f, 1f, 1f);
                verts[b + 3] = d * (r + 0.08f); cols[b + 3] = new Color(v.r, v.g, v.b, 0f);
                if (i < N)
                    for (int k = 0; k < 3; k++)
                    {
                        int a0 = b + k, a1 = b + k + 1, n0 = a0 + 4, n1 = a1 + 4;
                        tris.AddRange(new[] { a0, a1, n1, a0, n1, n0 });
                    }
            }
            // 꽃술: 가운데 작은 빛 원
            int c0 = (N + 1) * 4;
            verts[c0] = Vector3.zero; cols[c0] = new Color(1f, 1f, 0.9f, 0.9f);
            for (int i = 0; i < 25; i++)
            {
                float th = i / 24f * Mathf.PI * 2f;
                verts[c0 + 1 + i] = new Vector3(Mathf.Cos(th), Mathf.Sin(th), 0f) * 0.2f;
                cols[c0 + 1 + i] = new Color(v.r, v.g, v.b, 0f);
                if (i < 24) tris.AddRange(new[] { c0, c0 + 1 + i, c0 + 2 + i });
            }
            var m = new Mesh { name = "PlumBloom", vertices = verts, colors = cols };
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------ 무당: 태극 (마무리)
        /// <summary>발밑에 태극 문양이 돌며 퍼졌다 사라진다</summary>
        public static void Taiji(Vector3 at, float radius, Color color, Material mat)
        {
            var fx = Make("Taiji", Kind.Taiji, TaijiMesh(color), mat, at + Vector3.up * 0.06f, Quaternion.identity, 0.6f);
            fx.size = radius;
            fx.spin = -260f;
            fx.Animate(0f);
            TaijiCount++;
        }

        static void Band(System.Collections.Generic.List<Vector3> vs, System.Collections.Generic.List<Color> cs, System.Collections.Generic.List<int> ts,
                         System.Func<float, Vector3> path, int n, float w, Color c)
        {
            // 땅 위(XZ) 곡선을 따라 가운데가 밝고 양옆이 흐린 띠
            int o = vs.Count;
            for (int i = 0; i <= n; i++)
            {
                float u = i / (float)n;
                Vector3 p = path(u);
                Vector3 q = path(Mathf.Min(1f, u + 1e-3f)) - path(Mathf.Max(0f, u - 1e-3f));
                Vector3 side = Vector3.Cross(Vector3.up, q.normalized);
                vs.Add(p - side * w); cs.Add(new Color(c.r, c.g, c.b, 0f));
                vs.Add(p); cs.Add(c);
                vs.Add(p + side * w); cs.Add(new Color(c.r, c.g, c.b, 0f));
                if (i < n)
                    for (int k = 0; k < 2; k++)
                    {
                        int a0 = o + i * 3 + k, a1 = a0 + 1, n0 = a0 + 3, n1 = a1 + 3;
                        ts.AddRange(new[] { a0, a1, n1, a0, n1, n0 });
                    }
            }
        }

        static Mesh TaijiMesh(Color color)
        {
            Color v = Vivid(color);
            Color hot = Color.Lerp(v, Color.white, 0.45f);
            var vs = new System.Collections.Generic.List<Vector3>();
            var cs = new System.Collections.Generic.List<Color>();
            var ts = new System.Collections.Generic.List<int>();
            const float TAU = Mathf.PI * 2f;
            // 바깥 원
            Band(vs, cs, ts, u => new Vector3(Mathf.Cos(u * TAU), 0f, Mathf.Sin(u * TAU)), 96, 0.045f, new Color(1f, 1f, 1f, 1f));
            Band(vs, cs, ts, u => new Vector3(Mathf.Cos(u * TAU), 0f, Mathf.Sin(u * TAU)) * 1.04f, 96, 0.12f, new Color(v.r, v.g, v.b, 0.5f));
            // 가운데를 가르는 S자: 반지름 0.5 반원 두 개
            Band(vs, cs, ts, u =>
            {
                float a = u * TAU;   // 0~π: 위쪽 반원, π~2π: 아래쪽 반원 (반대로 감김)
                return u < 0.5f ? new Vector3(0.5f * Mathf.Cos(a) - 0.5f, 0f, 0.5f * Mathf.Sin(a))
                                : new Vector3(0.5f - 0.5f * Mathf.Cos(a - Mathf.PI), 0f, -0.5f * Mathf.Sin(a - Mathf.PI));
            }, 96, 0.04f, new Color(hot.r, hot.g, hot.b, 0.95f));
            // 두 눈
            foreach (var cx in new[] { -0.5f, 0.5f })
                Band(vs, cs, ts, u => new Vector3(cx + 0.09f * Mathf.Cos(u * TAU), 0f, 0.09f * Mathf.Sin(u * TAU)), 24, 0.035f, new Color(1f, 1f, 1f, 0.9f));
            var m = new Mesh { name = "Taiji" };
            m.SetVertices(vs); m.SetColors(cs); m.SetTriangles(ts, 0);
            m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------ 종남·낙화검: 땅을 따라 번지는 충격파
        public static void GroundRing(Vector3 at, float radius, Color color, Material mat)
        {
            var fx = Make("GroundRing", Kind.Ring, RingMesh(color), mat, at + Vector3.up * 0.06f, Quaternion.identity, 0.42f);
            fx.size = radius;
            fx.Animate(0f);
            RingCount++;
        }

        static Mesh RingMesh(Color color)
        {
            Color v = Vivid(color);
            var vs = new System.Collections.Generic.List<Vector3>();
            var cs = new System.Collections.Generic.List<Color>();
            var ts = new System.Collections.Generic.List<int>();
            const float TAU = Mathf.PI * 2f;
            Band(vs, cs, ts, u => new Vector3(Mathf.Cos(u * TAU), 0f, Mathf.Sin(u * TAU)), 96, 0.03f, new Color(1f, 1f, 1f, 1f));
            Band(vs, cs, ts, u => new Vector3(Mathf.Cos(u * TAU), 0f, Mathf.Sin(u * TAU)) * 0.94f, 96, 0.14f, new Color(v.r, v.g, v.b, 0.6f));
            Band(vs, cs, ts, u => new Vector3(Mathf.Cos(u * TAU), 0f, Mathf.Sin(u * TAU)) * 0.7f, 96, 0.3f, new Color(v.r, v.g, v.b, 0.18f));
            var m = new Mesh { name = "GroundRing" };
            m.SetVertices(vs); m.SetColors(cs); m.SetTriangles(ts, 0);
            m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------ 화산: 매화 꽃잎
        static ParticleSystem petals;

        /// <summary>at에서 dir 쪽으로 매화 꽃잎이 흩날린다</summary>
        public static void Petals(Vector3 at, Vector3 dir, int count, Color color)
        {
            var ps = PetalSystem();
            if (ps == null) return;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) dir = Vector3.forward;
            dir.Normalize();
            Color light = Color.Lerp(color, Color.white, 0.55f);
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                ep.position = at + Random.insideUnitSphere * 0.15f;
                ep.velocity = dir * Random.Range(1.5f, 5f) + Random.insideUnitSphere * 2.2f + Vector3.up * Random.Range(0.5f, 2.5f);
                ep.startLifetime = Random.Range(0.6f, 1.1f);
                ep.startSize = Random.Range(0.09f, 0.16f);
                ep.rotation3D = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), Random.Range(0f, 360f));
                ep.angularVelocity3D = Random.insideUnitSphere * 540f;
                ep.startColor = Random.value < 0.5f ? color : light;
                ps.Emit(ep, 1);
            }
            PetalCount += count;
        }

        static ParticleSystem PetalSystem()
        {
            if (petals != null) return petals;
            var sh = Shader.Find("Sprites/Default");
            if (sh == null) return null;
            var go = new GameObject("PlumPetals");
            petals = go.AddComponent<ParticleSystem>();
            petals.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = petals.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = 400;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0.25f;
            main.startRotation3D = true;
            var em = petals.emission; em.enabled = false;
            var shape = petals.shape; shape.enabled = false;
            var lim = petals.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.drag = 3.5f;
            var col = petals.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = PetalMesh();
            r.alignment = ParticleSystemRenderSpace.World;
            r.sharedMaterial = new Material(sh) { name = "PlumPetal" };
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return petals;
        }

        static Mesh PetalMesh()
        {
            // 끝이 살짝 패인 둥근 꽃잎 (양면)
            const int N = 14;
            var vs = new Vector3[N + 1];
            var cs = new Color[N + 1];
            vs[0] = new Vector3(0f, 0f, 0.15f); cs[0] = Color.white;
            for (int i = 0; i < N; i++)
            {
                float th = i / (float)N * Mathf.PI * 2f;
                float r = 0.5f * (1f - 0.18f * Mathf.Pow(Mathf.Max(0f, Mathf.Cos(th)), 6f));   // 끝(+Z)이 조금 패인다
                vs[1 + i] = new Vector3(Mathf.Sin(th) * r * 0.72f, 0f, Mathf.Cos(th) * r + 0.5f * 0.3f);
                cs[1 + i] = new Color(1f, 1f, 1f, 0.9f);
            }
            var tris = new int[N * 6];
            for (int i = 0; i < N; i++)
            {
                int a = 1 + i, b = 1 + (i + 1) % N;
                tris[i * 6] = 0; tris[i * 6 + 1] = a; tris[i * 6 + 2] = b;
                tris[i * 6 + 3] = 0; tris[i * 6 + 4] = b; tris[i * 6 + 5] = a;
            }
            var m = new Mesh { name = "Petal", vertices = vs, colors = cs, triangles = tris };
            m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------ 매 프레임
        void LateUpdate()
        {
            t += Time.deltaTime / life;
            if (t >= 1f)
            {
                Destroy(mf.sharedMesh);
                Destroy(gameObject);
                return;
            }
            if (kind == Kind.Stab) Billboard();
            Animate(t);
        }

        void Animate(float x)
        {
            float a;
            switch (kind)
            {
                case Kind.Stab:
                {
                    // 0.04초 만에 끝까지 뻗고, 그 뒤 가늘어지며 앞으로 조금 미끄러진다
                    float grow = 1f - Mathf.Pow(1f - Mathf.Clamp01(x / 0.2f), 3f);
                    float thin = Mathf.Lerp(1f, 0.15f, Mathf.Clamp01((x - 0.25f) / 0.75f));
                    transform.localScale = new Vector3(thin * width, 1f, size * grow);
                    if (!flat) transform.position += axisDir * size * 0.6f * Time.deltaTime / life * (x > 0.2f ? 1f : 0f);
                    a = 1f - Mathf.Clamp01((x - 0.3f) / 0.7f);
                    break;
                }
                case Kind.Bloom:
                {
                    float grow = 1f - Mathf.Pow(1f - Mathf.Clamp01(x / 0.3f), 3f);
                    transform.localScale = Vector3.one * size * Mathf.Lerp(0.25f, 1f, grow) * (1f + 0.1f * x);
                    transform.Rotate(0f, 0f, spin * Time.deltaTime, Space.Self);
                    a = 1f - Mathf.Clamp01((x - 0.35f) / 0.65f);
                    break;
                }
                case Kind.Taiji:
                {
                    float grow = 1f - Mathf.Pow(1f - Mathf.Clamp01(x / 0.35f), 3f);
                    transform.localScale = Vector3.one * size * Mathf.Lerp(0.35f, 1f, grow);
                    transform.Rotate(0f, spin * Time.deltaTime * (1f - x * 0.7f), 0f, Space.World);
                    a = 1f - Mathf.Clamp01((x - 0.4f) / 0.6f);
                    break;
                }
                default:
                {
                    float grow = 1f - Mathf.Pow(1f - x, 2.5f);
                    transform.localScale = Vector3.one * size * Mathf.Lerp(0.15f, 1f, grow);
                    a = 1f - x * x;
                    break;
                }
            }
            a *= a > 0f ? 1f : 0f;
            for (int i = 0; i < baseCols.Length; i++)
            {
                var c = baseCols[i];
                c.a *= a;
                cols[i] = c;
            }
            mf.sharedMesh.colors = cols;
        }
    }
}
