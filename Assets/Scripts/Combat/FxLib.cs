using System.Collections.Generic;
using UnityEngine;

namespace Murim.Combat
{
    /// <summary>
    /// 검기·타격 이펙트에 쓰는 그림(Assets/Resources/Fx, Kenney 파티클 팩 CC0)을 빛을 더하는 재질로 묶어 둔다.
    /// 재질은 검기 재질(FxGlow, Legacy Particles/Additive)의 셰이더를 그대로 빌려 그림만 바꿔 끼운다 → 빌드에도 셰이더가 들어 있다.
    /// </summary>
    public static class FxLib
    {
        public const string Trace = "trace_01_rotated";   // 가로로 긴 빛줄기: 가운데 하얀 심 + 부드러운 빛무리, 양 끝이 뾰족
        public const string Star = "star_04";             // 십자 섬광
        public const string Flare = "flare_01";           // 가로 섬광 + 점
        public const string Twirl = "twirl_01";           // 꼬리가 옅어지는 소용돌이 고리
        public const string Light = "light_01";           // 동그란 빛
        public const string Scratch = "scratch_01";       // 세 줄 칼자국
        public const string Circle = "circle_05";         // 퍼지는 고리
        public const string Spark = "spark_05";           // 번개 같은 불꽃

        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        static readonly Dictionary<string, Material[]> pairs = new Dictionary<string, Material[]>();
        static Material addBase, alphaBase;

        /// <summary>예전 이름 호환: 이제 재질 원본은 Resources/Fx/FxAdd·FxAlpha에서 읽는다</summary>
        public static void UseShader(Material glow) { }

        static Material Base(bool alpha, Material fallback)
        {
            if (alpha) { if (alphaBase == null) alphaBase = Resources.Load<Material>("Fx/FxAlpha"); return alphaBase; }
            if (addBase == null) addBase = Resources.Load<Material>("Fx/FxAdd");
            return addBase != null ? addBase : fallback;
        }

        static Material Make(string tex, bool alpha, float boost, Material fallback)
        {
            string key = tex + (alpha ? "|a" : "|+") + boost;
            if (mats.TryGetValue(key, out var m) && m != null) return m;
            var b = Base(alpha, fallback);
            var t = Resources.Load<Texture2D>("Fx/" + tex);
            if (b == null || t == null) return alpha ? null : fallback;
            m = new Material(b) { name = "Fx_" + key, mainTexture = t };
            // _TintColor 0.5 = 정점 색 그대로. 빛 재질은 조금 더 세게(겹칠수록 하얗게 달아오른다)
            if (m.HasProperty("_TintColor")) m.SetColor("_TintColor", new Color(0.5f * boost, 0.5f * boost, 0.5f * boost, 0.5f));
            mats[key] = m;
            return m;
        }

        /// <summary>그림을 입힌 빛(더하기) 재질. 그림이 없으면 원래 재질</summary>
        public static Material Get(string tex, Material fallbackGlow = null) => Make(tex, false, 1.6f, fallbackGlow);

        /// <summary>
        /// 같은 그림을 두 번 그리는 재질 묶음: 먼저 투명 섞기(밝은 바닥 위에서도 색이 보인다) → 그 위에 빛 더하기(달아오름).
        /// 메시가 한 덩이면 재질 둘이 같은 메시를 차례로 그린다.
        /// </summary>
        public static Material[] Pair(string tex, Material fallbackGlow = null)
        {
            if (pairs.TryGetValue(tex, out var p) && p != null && p[0] != null) return p;
            var add = Get(tex, fallbackGlow);
            var alpha = Make(tex, true, 1f, null);
            p = alpha != null ? new[] { alpha, add } : new[] { add };
            pairs[tex] = p;
            return p;
        }

        /// <summary>
        /// 카메라를 보거나(billboard) 바닥에 눕는 그림 한 장이 잠깐 번쩍이며 커지다 사라진다 (타격 섬광·고리 등).
        /// </summary>
        public static void Flash(string tex, Vector3 at, float size, Color color, float life, float grow = 1.4f,
                                 float spin = 0f, Vector3 normal = default, Material fallback = null)
        {
            var mat = Get(tex, fallback);
            if (mat == null) return;
            var go = new GameObject("Flash_" + tex);
            go.transform.position = at;
            var f = go.AddComponent<FxFlash>();
            f.Init(mat, size, color, life, grow, spin, normal);
        }
    }

    /// <summary>그림 한 장짜리 섬광. FxLib.Flash가 만든다</summary>
    public class FxFlash : MonoBehaviour
    {
        static Mesh quad;
        MeshFilter mf;
        Mesh mesh;
        Color color;
        Color[] cols = new Color[4];
        float t, life, size, grow, spin, angle;
        Vector3 normal;
        bool billboard;

        static Mesh Quad()
        {
            if (quad != null) return quad;
            quad = new Mesh { name = "FxQuad" };
            quad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) };
            quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            quad.triangles = new[] { 0, 2, 1, 0, 3, 2, 0, 1, 2, 0, 2, 3 };   // 양면
            quad.RecalculateBounds();
            return quad;
        }

        public void Init(Material mat, float size, Color color, float life, float grow, float spin, Vector3 normal)
        {
            this.size = size; this.color = color; this.life = Mathf.Max(0.02f, life); this.grow = grow; this.spin = spin;
            this.normal = normal; billboard = normal.sqrMagnitude < 1e-4f;
            angle = Random.Range(0f, 360f);
            mf = gameObject.AddComponent<MeshFilter>();
            mesh = Instantiate(Quad());
            mf.sharedMesh = mesh;
            var mr = gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            Apply();
        }

        void LateUpdate()
        {
            // 멈춤(히트스톱) 중에도 섬광은 실제 시간으로 흐른다
            t += Time.unscaledDeltaTime / life;
            if (t >= 1f) { Destroy(mesh); Destroy(gameObject); return; }
            angle += spin * Time.unscaledDeltaTime;
            Apply();
        }

        void Apply()
        {
            var cam = Camera.main;
            Vector3 n = billboard ? (cam != null ? cam.transform.forward : Vector3.forward) : normal;
            Vector3 up = Mathf.Abs(Vector3.Dot(n.normalized, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up;
            transform.rotation = Quaternion.LookRotation(n, up) * Quaternion.Euler(0f, 0f, angle);
            float e = 1f - (1f - t) * (1f - t);
            transform.localScale = Vector3.one * size * Mathf.Lerp(0.6f, grow, e);
            float a = t < 0.15f ? t / 0.15f : Mathf.Pow(1f - (t - 0.15f) / 0.85f, 1.6f);
            var c = color; c.a *= a;
            for (int i = 0; i < 4; i++) cols[i] = c;
            mesh.colors = cols;
        }
    }
}
