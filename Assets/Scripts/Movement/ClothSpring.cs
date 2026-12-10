using System.Collections.Generic;
using UnityEngine;

namespace Murim
{
    /// <summary>
    /// 옷자락·머리띠 끈·옆머리 흔들림. Blender(player_outfit.py)가 넣은 spr_* 뼈 줄을 찾아
    /// 중력·관성·공기 저항으로 움직이고, 다리·몸통·머리에 부딪히면 밀려난다.
    /// - 줄 이름: spr_skirt0~7(도포 자락), spr_bandA/B(머리띠 끈), spr_lockl/r(옆머리). 뼈는 _1, _2 … 끝은 _end.
    /// - 애니메이션이 정한 자세를 '쉬는 방향'으로 삼아 그쪽으로 조금씩 돌아가려 한다(강성).
    /// - 빠르게 달리면 공기 저항 때문에 뒤로 휘날리고, 멈추면 출렁이다 가라앉는다.
    /// - 타격 멈춤(Time.timeScale)이면 옷도 함께 멈춘다.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public class ClothSpring : MonoBehaviour
    {
        [System.Serializable]
        public class Group
        {
            [Tooltip("애니메이션 자세로 돌아가려는 힘 (1/60초당 비율)")] [Range(0f, 1f)] public float stiffness = 0.08f;
            [Tooltip("몸에 대한 출렁임 감쇠 (1/60초당)")] [Range(0f, 1f)] public float damping = 0.12f;
            [Tooltip("공기 저항: 클수록 움직일 때 뒤로 휘날린다 (1/60초당)")] [Range(0f, 1f)] public float airDrag = 0.03f;
            [Tooltip("중력 (m/s²)")] public float gravity = 9.8f;
            [Tooltip("쉬는 방향에서 벌어질 수 있는 최대 각도")] public float maxAngle = 70f;
            [Tooltip("관절 점의 충돌 반지름 (m)")] public float radius = 0.03f;
        }

        public Group skirt = new Group { stiffness = 0.06f, damping = 0.16f, airDrag = 0.035f, gravity = 9.8f, maxAngle = 72f, radius = 0.03f };
        public Group band = new Group { stiffness = 0.012f, damping = 0.05f, airDrag = 0.07f, gravity = 7f, maxAngle = 165f, radius = 0.02f };
        public Group hair = new Group { stiffness = 0.16f, damping = 0.18f, airDrag = 0.04f, gravity = 5f, maxAngle = 55f, radius = 0.015f };
        [Tooltip("옷이 바람 없이도 조금씩 나부끼게 (m/s²)")] public float breeze = 0.6f;

        public static ClothSpring Active { get; private set; }
        public int ChainCount => chains.Count;
        /// <summary>최근 프레임에 쉬는 방향에서 가장 많이 벌어진 각도 (자동 점검용)</summary>
        public float MaxSkirtSwing { get; private set; }
        public float MaxBandSwing { get; private set; }
        public float MaxHairSwing { get; private set; }

        class Chain
        {
            public string name;
            public Group g;
            public int kind; // 0 자락, 1 끈, 2 머리
            public Transform[] bones;   // n개 + 끝(_end)
            public Quaternion[] initLocal;
            public Vector3[] axis;      // 뼈 공간에서 다음 관절 쪽 방향
            public float[] len;
            public Vector3[] pos, prev;
            public Vector3 lastRoot;
            public Quaternion lastParent;
            public bool ready;
        }

        struct Capsule { public Transform a, b; public Vector3 offA, offB; public float fa, fb, r; public int mask; }

        readonly List<Chain> chains = new List<Chain>();
        readonly List<Capsule> capsules = new List<Capsule>();
        float time;

        void Awake()
        {
            var all = new Dictionary<string, Transform>();
            foreach (var t in GetComponentsInChildren<Transform>(true)) all[t.name] = t;
            foreach (var kv in all)
            {
                string n = kv.Key;
                if (!n.StartsWith("spr_") || !n.EndsWith("_1")) continue;
                string prefix = n.Substring(0, n.Length - 2);
                var list = new List<Transform>();
                for (int i = 1; all.TryGetValue($"{prefix}_{i}", out var b); i++) list.Add(b);
                if (!all.TryGetValue($"{prefix}_end", out var end)) continue;
                list.Add(end);
                var c = new Chain { name = prefix, bones = list.ToArray() };
                c.kind = prefix.StartsWith("spr_skirt") ? 0 : prefix.StartsWith("spr_band") ? 1 : 2;
                int m = list.Count - 1;
                c.initLocal = new Quaternion[m];
                c.axis = new Vector3[m];
                c.len = new float[m];
                c.pos = new Vector3[m];
                c.prev = new Vector3[m];
                for (int i = 0; i < m; i++)
                {
                    c.initLocal[i] = list[i].localRotation;
                    c.axis[i] = list[i + 1].localPosition.normalized;
                    c.len[i] = Vector3.Distance(list[i].position, list[i + 1].position);
                }
                chains.Add(c);
            }
            chains.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

            // 충돌체: 다리(허벅지·종아리), 골반, 몸통, 머리. mask 비트 0=자락, 1=끈, 2=머리카락
            // up: 모델 기준 위로 얼마나 올린 점인지 (쉬는 자세에서 뼈 공간으로 바꿔 둔다)
            // fa·fb: 두 뼈 사이 어디서부터 어디까지 충돌체로 쓸지 (0=a, 1=b)
            void Cap(string a, string b, float r, int mask, float upA = 0f, float upB = 0f, float fa = 0f, float fb = 1f)
            {
                if (!all.TryGetValue(a, out var ta) || !all.TryGetValue(b, out var tb)) return;
                capsules.Add(new Capsule { a = ta, b = tb, r = r, mask = mask, fa = fa, fb = fb,
                    offA = ta.InverseTransformVector(transform.up * upA), offB = tb.InverseTransformVector(transform.up * upB) });
            }
            foreach (var s in new[] { "l", "r" })
            {
                Cap($"thigh_{s}", $"calf_{s}", 0.11f, 1, fa: 0.15f); // 허벅지 맨 위(골반 속)는 빼서 자락 뿌리가 그 안에 들지 않게
                Cap($"calf_{s}", $"calf_{s}", 0.145f, 1);   // 무릎: 굽히면 앞으로 튀어나와 자락을 뚫기 쉬운 곳
                Cap($"calf_{s}", $"foot_{s}", 0.095f, 1);
            }
            Cap("spine_01", "neck_01", 0.13f, 2 | 4);
            Cap("Head", "Head", 0.112f, 2 | 4, 0.11f, 0.11f);
            enabled = chains.Count > 0;
        }

        void OnEnable() { Active = this; foreach (var c in chains) c.ready = false; }
        void OnDisable() { if (Active == this) Active = null; }

        Group G(Chain c) => c.kind == 0 ? skirt : c.kind == 1 ? band : hair;

        void LateUpdate() => Simulate(Mathf.Min(Time.deltaTime, 1f / 20f));

        /// <summary>한 프레임 흔들림 계산. 애니메이션이 이미 이번 프레임 자세를 정한 뒤에 부른다.</summary>
        public void Simulate(float dt)
        {
            time += dt;
            float maxS = 0f, maxB = 0f, maxH = 0f;
            foreach (var c in chains)
            {
                var g = G(c);
                Transform root = c.bones[0];
                // 애니메이션이 정한 자세에서 출발 (Animator가 이 뼈들을 쉬는 자세로 덮어쓴다)
                for (int i = 0; i < c.pos.Length; i++) c.bones[i].localRotation = c.initLocal[i];
                Vector3 rootNow = root.position;
                Quaternion parentNow = root.parent.rotation;
                if (!c.ready || (rootNow - c.lastRoot).sqrMagnitude > 4f)
                {
                    for (int i = 0; i < c.pos.Length; i++) c.pos[i] = c.prev[i] = c.bones[i + 1].position;
                    c.lastRoot = rootNow;
                    c.lastParent = parentNow;
                    c.ready = true;
                }
                if (dt > 0f)
                {
                    int steps = Mathf.Clamp(Mathf.CeilToInt(dt * 90f), 1, 4);
                    float h = dt / steps;
                    float k = 1f - Mathf.Pow(1f - g.stiffness, h * 60f);
                    float damp = 1f - Mathf.Pow(1f - g.damping, h * 60f);
                    float drag = 1f - Mathf.Pow(1f - g.airDrag, h * 60f);
                    Vector3 wind = new Vector3(Mathf.Sin(time * 1.3f + c.name.Length), 0f, Mathf.Cos(time * 0.9f)) * breeze;
                    Vector3 acc = Vector3.down * g.gravity + wind;
                    for (int s = 1; s <= steps; s++)
                    {
                        float t = (float)s / steps;
                        Vector3 head = Vector3.Lerp(c.lastRoot, rootNow, t);
                        Vector3 headPrev = Vector3.Lerp(c.lastRoot, rootNow, (float)(s - 1) / steps);
                        Quaternion boneRot = Quaternion.Slerp(c.lastParent, parentNow, t) * c.initLocal[0];
                        Vector3 anchorDelta = head - headPrev;
                        for (int i = 0; i < c.pos.Length; i++)
                        {
                            Vector3 restDir = boneRot * c.axis[i];
                            Vector3 v = c.pos[i] - c.prev[i];
                            v -= (v - anchorDelta) * damp;   // 몸에 대해 출렁임이 가라앉는다
                            v *= 1f - drag;                  // 공기 저항: 몸이 빨리 움직이면 뒤로 처진다
                            c.prev[i] = c.pos[i];
                            Vector3 p = c.pos[i] + v + acc * (h * h);
                            p += (head + restDir * c.len[i] - p) * k;
                            p = Solve(c, g, i, head, restDir, p);
                            c.pos[i] = p;
                            Vector3 dir = p - head;
                            Quaternion actual = Quaternion.FromToRotation(restDir, dir) * boneRot;
                            if (i + 1 < c.pos.Length) boneRot = actual * c.initLocal[i + 1];
                            head = p;
                        }
                    }
                    c.lastRoot = rootNow;
                    c.lastParent = parentNow;
                }
                // 뼈에 적용
                for (int i = 0; i < c.pos.Length; i++)
                {
                    Transform b = c.bones[i];
                    b.localRotation = c.initLocal[i];
                    Vector3 cur = b.rotation * c.axis[i];
                    Vector3 want = c.pos[i] - b.position;
                    if (want.sqrMagnitude < 1e-8f) continue;
                    float ang = Vector3.Angle(cur, want);
                    if (c.kind == 0) maxS = Mathf.Max(maxS, ang);
                    else if (c.kind == 1) maxB = Mathf.Max(maxB, ang);
                    else maxH = Mathf.Max(maxH, ang);
                    b.rotation = Quaternion.FromToRotation(cur, want) * b.rotation;
                }
            }
            MaxSkirtSwing = maxS;
            MaxBandSwing = maxB;
            MaxHairSwing = maxH;
        }

        /// <summary>길이 유지 → 각도 제한 → 몸과 충돌 → 다시 길이.
        /// 충돌은 관절 점만이 아니라 뼈 한 마디(앞 관절→이 관절) 전체로 본다: 무릎이 두 관절 사이로 뚫고 나오지 않게.</summary>
        Vector3 Solve(Chain c, Group g, int i, Vector3 head, Vector3 restDir, Vector3 p)
        {
            Vector3 d = p - head;
            if (d.sqrMagnitude < 1e-10f) d = restDir;
            d.Normalize();
            float ang = Vector3.Angle(restDir, d);
            if (ang > g.maxAngle) d = Vector3.Slerp(restDir, d, g.maxAngle / ang).normalized;
            p = head + d * c.len[i];
            int bit = 1 << c.kind;
            for (int iter = 0; iter < 2; iter++)
            {
                for (int n = 0; n < capsules.Count; n++)
                {
                    var cap = capsules[n];
                    if ((cap.mask & bit) == 0) continue;
                    Vector3 pa = cap.a.TransformPoint(cap.offA), pb = cap.b.TransformPoint(cap.offB);
                    Vector3 a = Vector3.LerpUnclamped(pa, pb, cap.fa), b = Vector3.LerpUnclamped(pa, pb, cap.fb);
                    float r = cap.r + g.radius;
                    // 뿌리가 이미 충돌체 안에 있으면 마디 전체로는 못 민다(끝만 크게 튄다): 끝점만 밖으로 민다
                    if (DistToSeg(head, a, b) < r)
                    {
                        Vector3 ab = b - a;
                        float tt = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                        Vector3 q = a + ab * tt, pq = p - q;
                        float dq = pq.magnitude;
                        if (dq < r && dq > 1e-5f) p = q + pq / dq * r;
                        continue;
                    }
                    ClosestSegSeg(head, p, a, b, out float sp, out float sc);
                    Vector3 onSeg = head + (p - head) * sp;
                    Vector3 onAxis = a + (b - a) * sc;
                    Vector3 off = onSeg - onAxis;
                    float dist = off.magnitude;
                    if (dist >= r) continue;
                    Vector3 nrm = dist > 1e-5f ? off / dist : Vector3.ProjectOnPlane(p - onAxis, b - a).normalized;
                    if (nrm.sqrMagnitude < 0.5f) nrm = (p - onAxis).normalized;
                    // 마디의 sp 지점을 밀어내려면 끝점은 1/sp 배만큼 움직여야 한다 (뿌리 근처는 너무 튀지 않게 제한)
                    p += nrm * ((r - dist) / Mathf.Max(sp, 0.35f));
                }
                p = head + (p - head).normalized * c.len[i];
            }
            return p;
        }

        static float DistToSeg(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector3.Distance(p, a + ab * t);
        }

        /// <summary>두 선분 사이 가장 가까운 점의 비율 (s: 첫 선분, t: 둘째 선분)</summary>
        static void ClosestSegSeg(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out float s, out float t)
        {
            Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            if (a <= 1e-8f && e <= 1e-8f) { s = t = 0f; return; }
            if (a <= 1e-8f) { s = 0f; t = Mathf.Clamp01(f / e); return; }
            float c = Vector3.Dot(d1, r);
            if (e <= 1e-8f) { t = 0f; s = Mathf.Clamp01(-c / a); return; }
            float b = Vector3.Dot(d1, d2), denom = a * e - b * b;
            s = denom > 1e-8f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
            t = (b * s + f) / e;
            if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
            else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
        }
    }
}
