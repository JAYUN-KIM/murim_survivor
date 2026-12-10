using System.Collections.Generic;
using UnityEngine;

namespace Murim.CameraRig
{
    /// <summary>
    /// 높은 담: 카메라가 뚫고 지나갈 수 있고, 카메라와 캐릭터 사이에 끼면 그 부근 조각만 반투명해진다.
    /// 씬 빌더가 담 줄마다 붙이고, 원래 재질(opaque)과 반투명 재질(faded)을 짝지어 넣는다.
    /// 카메라(ThirdPersonCamera)가 매 프레임 MarkBetween 을 불러 가리는 담을 알려 준다.
    /// </summary>
    [DefaultExecutionOrder(100)] // 카메라가 먼저 가리는 담을 표시한 뒤 반영
    public class SeeThroughWall : MonoBehaviour
    {
        public Material[] opaque;
        public Material[] faded;

        [Tooltip("반투명할 때 불투명도 (0~1)")] public float fadedAlpha = 0.22f;
        [Tooltip("투명해지고 돌아오는 속도")] public float fadeSpeed = 10f;

        static readonly List<SeeThroughWall> all = new List<SeeThroughWall>();
        static readonly int ColorId = Shader.PropertyToID("_Color");

        class Piece
        {
            public Renderer r;
            public Material[] opaqueMats, fadedMats;
            public Color[] baseColors;
            public float alpha = 1f, target = 1f;
            public bool usingFaded;
        }

        readonly List<Piece> pieces = new List<Piece>();
        MaterialPropertyBlock mpb;

        /// <summary>지금 반투명한 조각 수 (자동 점검용)</summary>
        public static int FadedPieceCount
        {
            get
            {
                int n = 0;
                foreach (var w in all) foreach (var p in w.pieces) if (p.alpha < 0.9f) n++;
                return n;
            }
        }

        /// <summary>pos에서 range 안에 있는 반투명 조각 수 (자동 점검용: 타고 오르는 담이 투명해졌는지)</summary>
        public static int FadedNear(Vector3 pos, float range)
        {
            int n = 0;
            foreach (var w in all) foreach (var p in w.pieces) if (p.alpha < 0.9f && p.r.bounds.SqrDistance(pos) < range * range) n++;
            return n;
        }

        /// <summary>반투명한 조각 이름 (자동 점검 보고용)</summary>
        public static string FadedNames()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var w in all) foreach (var p in w.pieces) if (p.alpha < 0.9f) sb.Append(w.name).Append('/').Append(p.r.bounds.center.ToString("0.0")).Append(' ');
            return sb.ToString();
        }

        void Awake()
        {
            mpb = new MaterialPropertyBlock();
            var map = new Dictionary<Material, Material>();
            for (int i = 0; i < Mathf.Min(opaque?.Length ?? 0, faded?.Length ?? 0); i++)
                if (opaque[i] != null && faded[i] != null) map[opaque[i]] = faded[i];

            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                var src = r.sharedMaterials;
                var p = new Piece { r = r, opaqueMats = src, fadedMats = new Material[src.Length], baseColors = new Color[src.Length] };
                for (int i = 0; i < src.Length; i++)
                {
                    p.fadedMats[i] = src[i] != null && map.TryGetValue(src[i], out var f) ? f : src[i];
                    p.baseColors[i] = p.fadedMats[i] != null && p.fadedMats[i].HasProperty(ColorId) ? p.fadedMats[i].color : Color.white;
                }
                pieces.Add(p);
            }
        }

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        /// <summary>from(카메라)→to(캐릭터) 선분에 가까운 높은 담 조각을 이번 프레임 반투명으로.</summary>
        public static void MarkBetween(Vector3 from, Vector3 to, float radius, Vector3 player)
        {
            foreach (var w in all) if (w.Separates(from, player)) w.Mark(from, to, radius);
        }

        /// <summary>
        /// 카메라와 캐릭터가 이 담의 서로 다른 쪽에 있는지 (카메라가 담 두께 안에 있어도 참).
        /// 같은 쪽이면 캐릭터가 타고 오르는 담이므로 투명하게 하지 않는다. 담 줄의 앞(z)축이 두께 방향.
        /// </summary>
        bool Separates(Vector3 cam, Vector3 player)
        {
            Vector3 n = transform.forward;
            float dc = Vector3.Dot(cam - transform.position, n);
            float dp = Vector3.Dot(player - transform.position, n);
            return dc * dp < 0f || Mathf.Abs(dc) < halfThickness;
        }

        [Tooltip("담 두께의 절반 (m). 씬 빌더가 채운다")] public float halfThickness = 0.4f;

        /// <summary>카메라 바로 옆(range 안)의 높은 담 조각을 반투명으로 — 화면 앞을 크게 가리는 것을 막는다.</summary>
        public static void MarkNear(Vector3 pos, float range, Vector3 player)
        {
            float r2 = range * range;
            foreach (var w in all)
                if (w.Separates(pos, player))
                    foreach (var p in w.pieces)
                    if (p.r.bounds.SqrDistance(pos) < r2) p.target = w.fadedAlpha;
        }

        void Mark(Vector3 from, Vector3 to, float radius)
        {
            foreach (var p in pieces)
            {
                var b = p.r.bounds;
                b.Expand(radius);
                // 캐릭터 바로 앞 1m는 제외: 타고 오르는 담까지 투명해지지 않게
                if (b.IntersectRay(new Ray(from, to - from), out float dist) && dist <= (to - from).magnitude - 1f)
                    p.target = fadedAlpha;
            }
        }

        void LateUpdate()
        {
            float k = 1f - Mathf.Exp(-fadeSpeed * Time.unscaledDeltaTime);
            foreach (var p in pieces)
            {
                p.alpha = Mathf.Lerp(p.alpha, p.target, k);
                if (Mathf.Abs(p.alpha - p.target) < 0.01f) p.alpha = p.target;
                p.target = 1f; // 매 프레임 다시 표시되어야 반투명 유지

                bool fade = p.alpha < 0.995f;
                if (fade != p.usingFaded)
                {
                    p.usingFaded = fade;
                    p.r.sharedMaterials = fade ? p.fadedMats : p.opaqueMats;
                    if (!fade) p.r.SetPropertyBlock(null);
                }
                if (!fade) continue;
                for (int i = 0; i < p.fadedMats.Length; i++)
                {
                    var c = p.baseColors[i];
                    c.a = p.alpha;
                    p.r.GetPropertyBlock(mpb, i);
                    mpb.SetColor(ColorId, c);
                    p.r.SetPropertyBlock(mpb, i);
                }
            }
        }
    }
}
