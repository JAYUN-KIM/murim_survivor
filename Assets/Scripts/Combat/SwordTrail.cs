using System.Collections.Generic;
using UnityEngine;

namespace Murim.Combat
{
    /// <summary>
    /// 검 궤적(검기): 칼날 밑동(BladeBase)과 끝(BladeTip)이 지나간 자리를 이어 띠 모양 잔상을 그린다.
    /// 세 겹으로 그려 게임처럼 또렷하게 빛난다 (빛을 더하는 재질이라 겹칠수록 밝다):
    ///  - 빛무리: 칼날보다 조금 넓은 문파 색 띠. 오래 남으며 끝부터 옅어진다
    ///  - 심: 칼끝 쪽 가장자리를 따라 가늘고 하얗게 달아오른 선. 금방 사라진다
    ///  - 불티: 칼끝에서 문파 색 불티가 흩어지고, 칼끝 둘레를 잠깐 비춘다
    /// 칼이 빠르게 움직일 때만 생긴다. 프레임 사이는 곡선으로 메워 매끄럽게.
    /// 표시(BladeBase/BladeTip)는 Blender make_characters.py가 오른손 뼈에 붙여 내보낸다.
    /// </summary>
    public class SwordTrail : MonoBehaviour
    {
        public PlayerCombat combat;
        public Material material;
        [Tooltip("빛무리가 남아 있는 시간 (초)")] public float life = 0.24f;
        [Tooltip("하얀 심이 남아 있는 시간 (초)")] public float coreLife = 0.11f;
        [Tooltip("칼끝이 이 속도(m/s)보다 빠를 때만 그린다")] public float minTipSpeed = 3.5f;
        [Tooltip("프레임 사이를 몇 조각으로 메울지")] public int subdivide = 4;
        [Tooltip("칼끝 1m 지날 때마다 튀는 불티 수")] public float embersPerMeter = 4f;
        [Tooltip("칼끝을 비추는 빛의 세기")] public float flashIntensity = 1.6f;
        public Color color = new Color(0.75f, 0.9f, 1f, 1f);

        struct Sample { public Vector3 a, b; public float t; }
        readonly List<Sample> raw = new List<Sample>();
        readonly List<Sample> smooth = new List<Sample>();
        Transform bladeBase, bladeTip;
        Mesh glowMesh, coreMesh;
        GameObject holder;
        ParticleSystem embers;
        Light flash;
        Vector3 lastTip;
        bool hasLast, wasEmitting;
        float emberDebt;
        Vector3[] gv = new Vector3[0], cv = new Vector3[0];
        Color[] gc = new Color[0], cc = new Color[0];
        Vector2[] gu = new Vector2[0], cu = new Vector2[0];
        int[] tris = new int[0];

        /// <summary>지금 궤적을 그리고 있나 (자동 점검용)</summary>
        public bool Drawing => smooth.Count > 1;
        /// <summary>궤적을 이루는 점 수 (자동 점검용: 길게 그려졌을 때 화면을 찍는다)</summary>
        public int SampleCount => raw.Count;
        public bool Ready => bladeTip != null;
        /// <summary>지금까지 튄 불티 수 (자동 점검용)</summary>
        public int EmberCount { get; private set; }
        /// <summary>칼끝이 움직이는 속도 (m/s, 월드). 베는 방향으로 카메라를 틀고 검기 초승달을 칼날 면에 맞출 때 쓴다</summary>
        public Vector3 TipVelocity { get; private set; }

        void Start()
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "BladeBase") bladeBase = t;
                else if (t.name == "BladeTip") bladeTip = t;
            }
            if (bladeBase == null || bladeTip == null) { enabled = false; return; }
            holder = new GameObject("SwordTrailFx");
            var mat = material != null ? material : new Material(Shader.Find("Sprites/Default"));
            // 빛줄기 그림(Kenney trace)을 입혀 새로 지나간 자리는 밝은 머리, 오래된 자리는 가늘게 사라지는 꼬리가 되게 한다
            glowMesh = MakeLayer("Glow", FxLib.Pair(FxLib.Trace, mat));
            coreMesh = MakeLayer("Core", new[] { FxLib.Get(FxLib.Trace, mat) });
            embers = MakeEmbers(mat);
            var lg = new GameObject("TipFlash");
            lg.transform.SetParent(holder.transform, false);
            flash = lg.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.range = 3.2f;
            flash.intensity = 0f;
            flash.shadows = LightShadows.None;
            flash.renderMode = LightRenderMode.ForcePixel;
            flash.enabled = false;
        }

        Mesh MakeLayer(string name, Material[] mats)
        {
            var go = new GameObject(name);
            go.transform.SetParent(holder.transform, false);
            var m = new Mesh { name = "SwordTrail" + name };
            m.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return m;
        }

        ParticleSystem MakeEmbers(Material mat)
        {
            var go = new GameObject("Embers");
            go.transform.SetParent(holder.transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = 300;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.075f);
            main.gravityModifier = 0.35f;
            var em = ps.emission;
            em.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.4f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
            var r = ps.GetComponent<ParticleSystemRenderer>();
            var em2 = new Material(mat) { name = "EmberDot", mainTexture = DotTexture() };
            r.sharedMaterial = em2;
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.04f;
            r.lengthScale = 1.6f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        static Texture2D dot;
        static Texture2D DotTexture()
        {
            if (dot != null) return dot;
            const int n = 32;
            dot = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "EmberDot" };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    a = a * a;
                    dot.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            dot.Apply();
            return dot;
        }

        void OnDestroy()
        {
            if (holder != null) Destroy(holder);
        }

        void LateUpdate()
        {
            float now = Time.time;
            float dt = Time.deltaTime;
            Vector3 a = bladeBase.position, b = bladeTip.position;
            float tipSpeed = hasLast && dt > 1e-5f ? (b - lastTip).magnitude / dt : 0f;
            Vector3 prevTip = lastTip;
            if (hasLast && dt > 1e-5f) TipVelocity = (b - lastTip) / dt;
            lastTip = b;
            bool had = hasLast;
            hasLast = true;
            bool swinging = combat == null || combat.IsSwinging;
            bool emit = swinging && tipSpeed > minTipSpeed;
            if (dt > 0f && emit) raw.Add(new Sample { a = a, b = b, t = now });
            else if (dt > 0f && wasEmitting) raw.Add(new Sample { a = a, b = b, t = now - life * 0.5f }); // 끊길 때 끝을 한 번 이어 준다
            if (dt > 0f) wasEmitting = emit;
            while (raw.Count > 0 && now - raw[0].t > life) raw.RemoveAt(0);
            if (raw.Count > 28) raw.RemoveRange(0, raw.Count - 28);
            Build(now);
            if (dt > 0f && emit && had) Emit(prevTip, b, a, tipSpeed * dt);
            // 칼끝 둘레를 잠깐 비춘다 (빠를수록 밝게)
            float target = emit ? flashIntensity * Mathf.Clamp01((tipSpeed - minTipSpeed) / 12f + 0.35f) : 0f;
            flash.intensity = Mathf.MoveTowards(flash.intensity, target, (target > flash.intensity ? 40f : 14f) * Mathf.Max(dt, 1f / 120f));
            flash.enabled = flash.intensity > 0.02f;
            flash.color = Color.Lerp(color, Color.white, 0.25f);
            flash.transform.position = b;
        }

        void Emit(Vector3 from, Vector3 to, Vector3 baseNow, float dist)
        {
            emberDebt += dist * embersPerMeter;
            int n = Mathf.Min(8, Mathf.FloorToInt(emberDebt));
            emberDebt -= n;
            Vector3 sweep = (to - from).normalized;
            Vector3 blade = (to - baseNow).normalized;
            float mx = Mathf.Max(color.r, Mathf.Max(color.g, color.b, 1e-3f));
            Color vivid = new Color(Mathf.Pow(color.r / mx, 1.6f), Mathf.Pow(color.g / mx, 1.6f), Mathf.Pow(color.b / mx, 1.6f));
            Color hot = Color.Lerp(vivid, Color.white, 0.4f);
            for (int i = 0; i < n; i++)
            {
                float u = Random.value;
                // 칼날 바깥쪽 절반에서, 칼이 지나가는 쪽과 칼날 바깥으로 흩어진다
                Vector3 p = Vector3.Lerp(from, to, u) - blade * Random.Range(0f, 0.35f);
                Vector3 v = sweep * Random.Range(0.4f, 1.6f) + blade * Random.Range(0.2f, 1.2f) + Random.insideUnitSphere * 0.9f;
                var ep = new ParticleSystem.EmitParams
                {
                    position = p,
                    velocity = v,
                    startColor = Random.value < 0.5f ? hot : vivid,
                    applyShapeToPosition = false,
                };
                embers.Emit(ep, 1);
                EmberCount++;
            }
        }

        static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        void Build(float now)
        {
            smooth.Clear();
            int n = raw.Count;
            for (int i = 0; i < n - 1; i++)
            {
                var p0 = raw[Mathf.Max(0, i - 1)]; var p1 = raw[i]; var p2 = raw[i + 1]; var p3 = raw[Mathf.Min(n - 1, i + 2)];
                for (int k = 0; k < subdivide; k++)
                {
                    float u = (float)k / subdivide;
                    smooth.Add(new Sample
                    {
                        a = CatmullRom(p0.a, p1.a, p2.a, p3.a, u),
                        b = CatmullRom(p0.b, p1.b, p2.b, p3.b, u),
                        t = Mathf.Lerp(p1.t, p2.t, u),
                    });
                }
            }
            if (n > 0) smooth.Add(raw[n - 1]);
            glowMesh.Clear();
            coreMesh.Clear();
            if (smooth.Count < 2) return;
            int m = smooth.Count;
            if (gv.Length != m * 2) { gv = new Vector3[m * 2]; cv = new Vector3[m * 2]; gc = new Color[m * 2]; cc = new Color[m * 2]; gu = new Vector2[m * 2]; cu = new Vector2[m * 2]; }
            if (tris.Length != (m - 1) * 6) tris = new int[(m - 1) * 6];
            // 문파 색을 진하게: 가장 밝은 채널을 1로 끌어올리고 나머지는 낮춰 채도를 올린다 (하얗게 바래지 않게)
            float mx = Mathf.Max(color.r, Mathf.Max(color.g, color.b, 1e-3f));
            Color vivid = new Color(Mathf.Pow(color.r / mx, 1.6f), Mathf.Pow(color.g / mx, 1.6f), Mathf.Pow(color.b / mx, 1.6f));
            Color deep = vivid * 0.85f;
            Color hot = Color.Lerp(vivid, Color.white, 0.18f);
            Color white = Color.Lerp(color, Color.white, 0.85f);
            for (int i = 0; i < m; i++)
            {
                var s = smooth[i];
                float age = Mathf.Clamp01((now - s.t) / life);
                float fade = (1f - age) * (1f - age);
                float cage = Mathf.Clamp01((now - s.t) / coreLife);
                float cfade = (1f - cage) * (1f - cage);
                Vector3 d = s.b - s.a;
                // 빛무리: 칼날 3할 지점부터 칼끝 너머 조금까지, 밑동 쪽은 옅게
                gv[i * 2] = s.a + d * 0.3f;
                gv[i * 2 + 1] = s.a + d * 1.1f;
                Color inner = Color.Lerp(deep, color, 0.5f);
                gc[i * 2] = new Color(inner.r, inner.g, inner.b, 0.7f * fade);
                gc[i * 2 + 1] = new Color(hot.r, hot.g, hot.b, 1f * fade);
                // 그림 가로: 막 지나간 자리 = 밝은 머리(0.68), 오래될수록 꼬리(0.04). 세로: 빛의 심이 칼날 8할 지점에 온다
                float tx = Mathf.Lerp(0.68f, 0.04f, age);
                gu[i * 2] = new Vector2(tx, 0.38f);
                gu[i * 2 + 1] = new Vector2(tx, 0.56f);
                float cx = Mathf.Lerp(0.68f, 0.04f, cage);
                cu[i * 2] = new Vector2(cx, 0.42f);
                cu[i * 2 + 1] = new Vector2(cx, 0.58f);
                // 심: 칼끝 쪽 가장자리를 따라 가늘고 하얗게
                cv[i * 2] = s.a + d * 0.82f;
                cv[i * 2 + 1] = s.a + d * 1.02f;
                cc[i * 2] = new Color(white.r, white.g, white.b, cfade);
                cc[i * 2 + 1] = new Color(1f, 1f, 1f, cfade);
                if (i < m - 1)
                {
                    int v = i * 2, k = i * 6;
                    tris[k] = v; tris[k + 1] = v + 1; tris[k + 2] = v + 3;
                    tris[k + 3] = v; tris[k + 4] = v + 3; tris[k + 5] = v + 2;
                }
            }
            glowMesh.vertices = gv;
            glowMesh.colors = gc;
            glowMesh.uv = gu;
            glowMesh.triangles = tris;
            glowMesh.RecalculateBounds();
            coreMesh.vertices = cv;
            coreMesh.colors = cc;
            coreMesh.uv = cu;
            coreMesh.triangles = tris;
            coreMesh.RecalculateBounds();
        }
    }
}
