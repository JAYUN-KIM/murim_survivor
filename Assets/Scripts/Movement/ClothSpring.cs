using System.Collections.Generic;
using UnityEngine;

namespace Murim
{
    /// <summary>
    /// 옷자락·머리띠 끈·옆머리·소매 자락 흔들림. Blender(player_outfit.py)가 넣은 spr_* 뼈 줄을 찾아
    /// 중력·관성·공기 저항·바람으로 움직이고, 다리·몸통·머리에 부딪히면 밀려난다.
    /// - 줄 이름: spr_skirt0~11(도포 자락), spr_bandA/B(머리띠 끈), spr_lockl/r(옆머리), spr_sleevel/r(넓은 소매 자락).
    ///   뼈는 _1, _2 … 끝은 _end.
    /// - 도포 자락 줄은 이웃한 줄과 일정 거리 이상 벌어지지 않게 묶는다: 다리가 줄 사이로 밀고 나와 자락이 갈라지지 않게.
    ///   다만 앞섶과 양옆 트임은 원래 열리는 곳이라 묶지 않는다: 앞자락 두 쪽과 뒷자락이 따로 펄럭인다
    ///   (통으로 묶으면 무릎이 앞자락을 들 때 옆·뒷자락까지 앞으로 끌려와 다리가 드러난다).
    /// - 바람: 약한 산들바람 + 가끔 세지는 돌풍, 방향은 천천히 바뀌고 줄·관절마다 조금씩 다르게 펄럭인다
    ///   (도포 자락은 이웃 줄끼리 비슷하게 흔들려 물결이 허리를 따라 돈다).
    /// - 끈·머리·소매는 애니메이션이 정한 자세를 '쉬는 방향'으로 삼아 그쪽으로 조금씩 돌아가려 한다(강성).
    /// - 도포 자락의 '가려는 자세'는 매 프레임 새로 만든다: 골반이 기울어도 자락은 중력 쪽으로 늘어지고(기운 만큼의 일부만 따라감),
    ///   달리는 바람·자연 바람 쪽으로 기울고(밑단일수록 더), 다리(허벅지·무릎·종아리)를 바깥·위로 덮어 넘는다.
    ///   흔들림 계산은 이 자세를 쫓으며 관성·충돌을 더한다: 무릎을 높이 올려 달려도 앞자락이 무릎을 타고 넘는다.
    /// - 도포 자락이 다리에 밀릴 때는 그 줄이 매달린 세로 면 안에서만 밀린다: 옆으로 비키면 이웃 줄과 갈라지고,
    ///   허벅지 쪽으로 밀면 허벅지를 따라 앞으로 튕겨 나가 자락이 날개처럼 들린다.
    /// - 빠르게 달리면 뒤로 휘날리고, 멈추면 출렁이다 가라앉는다.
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
            [Tooltip("바람을 받는 정도 (넓고 가벼운 천일수록 크게)")] public float wind = 1f;
            [Tooltip("공기 저항이 낼 수 있는 최대 가속 (m/s²). 게임 속도(달리기 9m/s, 낙하 10m/s 넘음)가 과장돼 있어서, 이보다 세면 옷이 뒤집힌다")] public float maxDrag = 6f;
            [Tooltip("애니메이션 자세에서 벌어질 수 있는 최대 각도 (뼈마다 쌓이지 않는 절대 한계). 넘으면 옷이 우산처럼 뒤집힌다")] public float maxAngleAbs = 180f;
        }

        // 감쇠(몸에 대한 출렁임이 가라앉는 빠르기)를 크게 잡아 걸음마다 다리에 차여 깃발처럼 잘게 퍼덕이지 않게 한다.
        // 큰 움직임은 '가려는 자세'(달리는 바람·느린 큰 물결·내려올 때 퍼짐·천천히 내려앉기)가 만든다
        public Group skirt = new Group { stiffness = 0.1f, damping = 0.6f, airDrag = 0.035f, gravity = 9.8f, maxAngle = 60f, radius = 0.03f, wind = 1.25f, maxDrag = 6f, maxAngleAbs = 80f };
        public Group band = new Group { stiffness = 0.012f, damping = 0.3f, airDrag = 0.05f, gravity = 7f, maxAngle = 165f, radius = 0.02f, wind = 3f, maxDrag = 40f, maxAngleAbs = 180f };   // 끈은 가벼워 바람을 많이 받는다
        public Group hair = new Group { stiffness = 0.16f, damping = 0.3f, airDrag = 0.04f, gravity = 5f, maxAngle = 55f, radius = 0.015f, wind = 1.6f, maxDrag = 6f, maxAngleAbs = 70f };
        public Group sleeve = new Group { stiffness = 0.03f, damping = 0.22f, airDrag = 0.05f, gravity = 9.8f, maxAngle = 120f, radius = 0.025f, wind = 2.4f, maxDrag = 8f, maxAngleAbs = 150f };
        [Tooltip("늘 부는 약한 바람 (m/s²)")] public float breeze = 0.6f;
        [Tooltip("가끔 세지는 돌풍의 최대 세기 (m/s²)")] public float gust = 1.8f;
        [Tooltip("0 이상이면 돌풍 세기(0~1)를 이 값으로 고정 (점검용)")] public float gustOverride = -1f;
        [Tooltip("바람이 주로 불어 가는 방향 (월드)")] public Vector3 windHeading = new Vector3(1f, 0f, 0.35f);
        [Tooltip("도포 자락 이웃 줄이 쉬는 자세 거리의 몇 배까지 벌어질 수 있나 (앞섶은 frontOpen)")] public float skirtSpread = 1.3f;
        [Tooltip("여며 입은 앞섶은 무릎이 나올 때 벌어진다 (앞자락 두 쪽은 따로 펄럭인다)")] public float frontOpen = 3.5f;
        [Tooltip("도포 자락이 다리에 밀리거나 이웃 줄에 끌려 옮겨진 만큼 중 속도로 남는 비율. 다 남기면 무릎에 차인 자락이 날아가며 이웃 줄을 끌고 돈다")] [Range(0f, 1f)] public float skirtPushKeep = 0.25f;
        [Tooltip("골반이 기울 때 도포 자락이 따라 기우는 비율 (나머지는 중력 쪽으로 늘어진다). 크게 뒤집히면(공중제비) 점점 다 따라간다")] [Range(0f, 1f)] public float skirtTiltFollow = 0.3f;
        [Tooltip("달리는 속도 1m/s마다 도포 자락이 뒤로 받는 바람 (m/s²)")] public float skirtRunLean = 0.7f;
        [Tooltip("달리는 바람의 최대 (m/s²): 중력 9.8과 견줘 뒤로 기우는 각도가 정해진다 (6 → 밑단 약 30°)")] public float skirtRunLeanMax = 6f;
        [Tooltip("도포 자락이 가려는 자세가 다리 겉면에서 더 떨어지는 여유 (m)")] public float skirtLegClear = 0.02f;
        [Tooltip("윗마디가 밀린 만큼 아랫마디가 가려는 방향도 따라 도는 비율")] [Range(0f, 1f)] public float skirtChainFollow = 0.3f;
        [Tooltip("도포 자락이 다리·바람에 들릴 때 따라가는 시간 (초): 짧으면 다리를 바로 덮는다")] public float skirtLiftTime = 0.05f;
        [Tooltip("도포 자락이 다시 내려앉는 시간 (초): 길수록 무거운 천처럼 천천히 가라앉아 걸음마다 퍼덕이지 않는다")] public float skirtSettleTime = 0.32f;
        [Tooltip("달리는 바람이 바뀌는 시간 (초)")] public float runWindTime = 0.25f;
        [Tooltip("달릴 때 밑단을 타고 흐르는 큰 물결의 세기 (달리는 바람에 대한 비율)")] public float billowAmount = 0.35f;
        [Tooltip("큰 물결이 한 번 지나가는 빠르기 (번/초). 느릴수록 묵직하게 펄럭인다")] public float billowFreq = 0.8f;
        [Tooltip("내려올 때 아래에서 받는 바람으로 밑단이 퍼지는 세기 (떨어지는 속도 1m/s마다, m/s²)")] public float fallFlare = 0.55f;
        [Tooltip("내려올 때 밑단이 퍼지는 바람의 최대 (m/s²)")] public float fallFlareMax = 3.2f;

        public static ClothSpring Active { get; private set; }
        public int ChainCount => chains.Count;
        /// <summary>도포 자락 옆트임 수 (자동 점검용: 양옆 둘)</summary>
        public int SkirtSlits { get { int n = 0; if (slit != null) foreach (bool b in slit) if (b) n++; return n; } }
        /// <summary>최근 프레임에 쉬는 방향에서 가장 많이 벌어진 각도 (자동 점검용)</summary>
        public float MaxSkirtSwing { get; private set; }
        public float MaxBandSwing { get; private set; }
        public float MaxHairSwing { get; private set; }
        public float MaxSleeveSwing { get; private set; }
        /// <summary>도포 자락 뼈들이 쉬는 방향에서 벌어진 평균 각도 (바람 점검용)</summary>
        public float MeanSkirtSwing { get; private set; }
        /// <summary>도포 자락 이웃 줄 사이가 쉬는 자세보다 가장 많이 벌어진 비율 (자동 점검용)</summary>
        public float MaxSkirtGap { get; private set; }
        /// <summary>지금 부는 바람 (m/s², 자동 점검용)</summary>
        public Vector3 WindNow { get; private set; }
        /// <summary>도포 자락 밑단이 애니메이션 자세에서 밀려난 평균 (수평, m, 자동 점검용)</summary>
        public Vector3 SkirtDriftVec { get; private set; }
        /// <summary>머리띠 끈 끝이 애니메이션 자세에서 밀려난 평균 (m, 자동 점검용)</summary>
        public Vector3 BandDriftVec { get; private set; }
        /// <summary>도포 자락 밑단·머리띠 끈 끝이 골반(머리)에 대해 도는 빠르기 (°/초, 자동 점검용). 클수록 깃발처럼 퍼덕인다</summary>
        public float SkirtFlapRate { get; private set; }
        public float BandFlapRate { get; private set; }
        /// <summary>도포 자락 밑단이 허리(줄 뿌리)보다 평균 얼마나 아래 있나 (m, 자동 점검용). 자락이 허리까지 뒤집히면 작아진다</summary>
        public float SkirtHemDrop { get; private set; }

        class Chain
        {
            public string name;
            public Group g;
            public int kind; // 0 자락, 1 끈, 2 머리, 3 소매
            public float seed;
            public Vector3 lastRel;      // 지난 프레임 끝마디 방향 (부모 뼈 기준, 퍼덕임 빠르기 재기)
            public Vector3 rootNow;
            public Quaternion parentNow;
            public Transform[] bones;   // n개 + 끝(_end)
            public Quaternion[] initLocal;
            public Vector3[] axis;      // 뼈 공간에서 다음 관절 쪽 방향
            public float[] len;
            public Vector3[] pos, prev;
            public Vector3[] anim;      // 이번 프레임 애니메이션 자세의 관절 위치
            public Vector3[] tgt;       // 도포 자락: 가려는 자세의 관절 위치
            public Vector3[] smoothDir; // 도포 자락: 천천히 따라가는 가려는 방향 (들릴 땐 빨리, 내려앉을 땐 천천히)
            public bool smoothReady;
            public Vector3[] tgtDir;    // 마디마다 가려는 방향 (끈·머리·소매는 애니메이션 그대로, 도포 자락은 BuildSkirtTargets가 만든다). 절대 각도 한계의 기준
            public Vector3 radial, side, outward; // 도포 자락: 몸 중심에서 이 줄 쪽(수평), 허리 둘레 방향, 다리에 밀릴 때 넘어갈 쪽(바깥·위)
            public Vector3 lastRoot;
            public Quaternion lastParent;
            public bool ready;
        }

        struct Capsule { public Transform a, b; public Vector3 offA, offB; public float fa, fb, r; public int mask; }

        readonly List<Chain> chains = new List<Chain>();
        readonly List<Capsule> capsules = new List<Capsule>();
        Vector3[] capA = new Vector3[0], capB = new Vector3[0];   // 이번 프레임 충돌체 양 끝 (월드, fa·fb 적용)
        readonly List<Chain> ring = new List<Chain>();   // 도포 자락 줄, 각도 순서 (0=앞 왼쪽 … 마지막=앞 오른쪽)
        Vector3 bodyPrev, bodyVel;   // 몸(이 오브젝트)의 위치·속도: 게임 중력으로 떨어지는 몸을 옷이 따라 떨어지게
        bool bodyReady;
        float bodyFall;              // 몸이 실제 중력(9.8)보다 더 빨리 떨어지는 만큼 (m/s², 0 이상)
        Vector3 runWind;             // 도포 자락이 받는 달리는 바람 (부드럽게 바뀐다)
        float fallWind;              // 내려올 때 아래에서 받는 바람 (m/s, 부드럽게)
        float simDt, flapClock, simAcc;
        const float StepTime = 1f / 120f;
        const int MaxSteps = 4;
        float[][] restGap;                                // ring[a]와 ring[a+1]의 관절별 쉬는 거리 (골반 크기 1 기준)
        bool[] slit;                                      // ring[a]와 ring[a+1] 사이가 옆트임인가
        Transform ringParent;
        Vector3 pelvisUpLocal;                            // 골반 뼈 공간에서 '몸의 위' (기본 자세에서 모델 위쪽)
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
                c.kind = prefix.StartsWith("spr_skirt") ? 0 : prefix.StartsWith("spr_band") ? 1 : prefix.StartsWith("spr_sleeve") ? 3 : 2;
                int m = list.Count - 1;
                c.initLocal = new Quaternion[m];
                c.axis = new Vector3[m];
                c.len = new float[m];
                c.pos = new Vector3[m];
                c.anim = new Vector3[m];
                c.tgtDir = new Vector3[m];
                c.tgt = new Vector3[m];
                c.smoothDir = new Vector3[m];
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
            for (int i = 0; i < chains.Count; i++) chains[i].seed = i * 1.37f;

            // 도포 자락 고리: 번호 순서가 곧 각도 순서다
            foreach (var c in chains) if (c.kind == 0) ring.Add(c);
            ring.Sort((a, b) => SkirtIndex(a.name).CompareTo(SkirtIndex(b.name)));
            if (ring.Count > 2)
            {
                ringParent = ring[0].bones[0].parent;
                float sc = Mathf.Max(1e-4f, ringParent.lossyScale.x);
                restGap = new float[ring.Count][];
                for (int a = 0; a < ring.Count; a++)
                {
                    var A = ring[a]; var Bc = ring[(a + 1) % ring.Count];
                    int m = Mathf.Min(A.pos.Length, Bc.pos.Length);
                    restGap[a] = new float[m];
                    for (int i = 0; i < m; i++) restGap[a][i] = Vector3.Distance(A.bones[i + 1].position, Bc.bones[i + 1].position) / sc;
                }
                pelvisUpLocal = Quaternion.Inverse(ringParent.rotation) * transform.up;
                // 옆트임: 두 줄 뿌리의 가운데가 몸 바로 옆에 가장 가까운 곳, 왼쪽·오른쪽 하나씩.
                // 기준은 허리 고리의 가운데 (골반 뼈는 고리 가운데보다 뒤에 있어 그걸 기준으로 하면 옆이 앞쪽으로 쏠린다)
                slit = new bool[ring.Count];
                int best = -1, worstSide = -1;
                float hi = -2f, lo = 2f;
                Vector3 ringMid = Vector3.zero;
                foreach (var c in ring) ringMid += c.bones[0].position;
                ringMid /= ring.Count;
                for (int a = 0; a < ring.Count; a++)
                {
                    Vector3 mid = (ring[a].bones[0].position + ring[(a + 1) % ring.Count].bones[0].position) * 0.5f;
                    Vector3 dir = Vector3.ProjectOnPlane(mid - ringMid, transform.up);
                    if (dir.sqrMagnitude < 1e-8f) continue;
                    float side = Vector3.Dot(dir.normalized, transform.right);
                    if (side > hi) { hi = side; best = a; }
                    if (side < lo) { lo = side; worstSide = a; }
                }
                if (best >= 0 && hi > 0.8f) slit[best] = true;
                if (worstSide >= 0 && lo < -0.8f) slit[worstSide] = true;
                // 바람 물결: 이웃 줄은 비슷하게, 허리를 따라 조금씩 늦게 펄럭인다 (줄마다 제각각이면 이웃 줄이 갈라진다)
                for (int a = 0; a < ring.Count; a++) ring[a].seed = 50f + a * 0.28f;
            }
            else ring.Clear();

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
                Cap($"calf_{s}", $"calf_{s}", 0.12f, 1);    // 무릎: 굽히면 앞으로 튀어나와 자락을 뚫기 쉬운 곳
                Cap($"calf_{s}", $"foot_{s}", 0.095f, 1);
            }
            Cap("spine_01", "neck_01", 0.13f, 2 | 4 | 8);   // 소매 자락도 몸통을 뚫지 않게
            Cap("Head", "Head", 0.112f, 2 | 4, 0.11f, 0.11f);
            capA = new Vector3[capsules.Count];
            capB = new Vector3[capsules.Count];
            enabled = chains.Count > 0;
        }

        void OnEnable() { Active = this; foreach (var c in chains) c.ready = false; }
        void OnDisable() { if (Active == this) Active = null; }

        Group G(Chain c) => c.kind == 0 ? skirt : c.kind == 1 ? band : c.kind == 3 ? sleeve : hair;

        static int SkirtIndex(string n) => int.TryParse(n.Substring("spr_skirt".Length), out int k) ? k : 0;

        void LateUpdate() => Simulate(Mathf.Min(Time.deltaTime, 1f / 20f));

        /// <summary>이번 프레임의 바람: 약한 산들바람 + 천천히 오르내리는 돌풍, 방향도 천천히 흔들린다.</summary>
        Vector3 UpdateWind()
        {
            float g = Mathf.PerlinNoise(time * 0.33f, 0.71f);
            g = gustOverride >= 0f ? Mathf.Clamp01(gustOverride) : Mathf.Clamp01(g * g * 1.7f);
            float ang = (Mathf.PerlinNoise(time * 0.05f, 3.3f) - 0.5f) * 140f;
            Vector3 dir = windHeading.sqrMagnitude > 1e-6f ? windHeading.normalized : Vector3.right;
            dir = Quaternion.Euler(0f, ang, 0f) * dir;
            float up = (Mathf.PerlinNoise(time * 0.8f, 9.1f) - 0.5f) * 0.5f;
            return dir * (breeze + gust * g) + Vector3.up * up;
        }

        /// <summary>줄·관절마다 조금씩 다르게 펄럭이는 바람 (천의 물결)</summary>
        Vector3 WindAt(Chain c, int i) => WindNow * (0.5f + Mathf.PerlinNoise(time * 0.75f + c.seed, i * 0.61f + 0.3f));

        /// <summary>한 프레임 흔들림 계산. 애니메이션이 이미 이번 프레임 자세를 정한 뒤에 부른다.</summary>
        public void Simulate(float dt)
        {
            time += dt;
            WindNow = UpdateWind();
            // 게임 중력(30~48m/s²)으로 떨어지는 몸을 옷이 실제 중력(9.8)으로만 따라가면 몸에 대해 위로 날려 뒤집힌다:
            // 몸이 실제 중력보다 빨리 떨어지는 만큼은 옷도 같이 떨어지게 더한다 (박차 오를 때의 위쪽 가속은 더하지 않는다)
            if (dt > 0f)
            {
                Vector3 bp = transform.position;
                if (!bodyReady || (bp - bodyPrev).sqrMagnitude > 4f) { bodyPrev = bp; bodyVel = Vector3.zero; bodyReady = true; }
                Vector3 vel = (bp - bodyPrev) / dt;
                float ay = (vel.y - bodyVel.y) / dt;
                bodyFall = Mathf.Clamp(-(ay + 9.8f), 0f, 60f);
                bodyPrev = bp;
                bodyVel = vel;
            }
            foreach (var c in chains)
            {
                Transform root = c.bones[0];
                // 애니메이션이 정한 자세에서 출발 (Animator가 이 뼈들을 쉬는 자세로 덮어쓴다)
                for (int i = 0; i < c.pos.Length; i++) c.bones[i].localRotation = c.initLocal[i];
                for (int i = 0; i < c.pos.Length; i++) c.anim[i] = c.bones[i + 1].position;
                c.rootNow = root.position;
                c.parentNow = root.parent.rotation;
                if (!c.ready || (c.rootNow - c.lastRoot).sqrMagnitude > 4f)
                {
                    for (int i = 0; i < c.pos.Length; i++) c.pos[i] = c.prev[i] = c.bones[i + 1].position;
                    c.lastRoot = c.rootNow;
                    c.lastParent = c.parentNow;
                    c.ready = true;
                    c.smoothReady = false;
                }
                Vector3 from = c.rootNow;
                for (int i = 0; i < c.pos.Length; i++)
                {
                    Vector3 d = c.anim[i] - from;
                    c.tgtDir[i] = d.sqrMagnitude > 1e-10f ? d.normalized : Vector3.down;
                    from = c.anim[i];
                }
            }
            for (int n = 0; n < capsules.Count; n++)
            {
                var cap = capsules[n];
                Vector3 pa = cap.a.TransformPoint(cap.offA), pb = cap.b.TransformPoint(cap.offB);
                capA[n] = Vector3.LerpUnclamped(pa, pb, cap.fa);
                capB[n] = Vector3.LerpUnclamped(pa, pb, cap.fb);
            }
            simDt = dt;
            if (ring.Count > 2) BuildSkirtTargets();
            // 늘 같은 크기(1/120초)로 나눠 계산한다: 화면이 초당 몇 번 그려지든 옷이 똑같이 늘어지고 바람을 받는다.
            // (나누는 크기가 프레임마다 다르면, 자세 쪽으로 당기는 힘은 그 크기에, 중력·바람은 그 제곱에 비례해
            //  프레임이 아주 많을 때 중력·바람이 거의 안 먹었다)
            simAcc += dt;
            int steps = Mathf.Min(MaxSteps, Mathf.FloorToInt(simAcc / StepTime));
            simAcc -= steps * StepTime;
            if (simAcc > StepTime) simAcc = 0f;   // 너무 늦어진 만큼은 버린다
            if (steps > 0)
            {
                float h = StepTime;
                for (int s = 1; s <= steps; s++)
                {
                    float t = (float)s / steps;
                    foreach (var c in chains) Step(c, h, t, steps);
                    if (ring.Count > 2) KeepSkirtTogether(t);
                }
                foreach (var c in chains)
                {
                    c.lastRoot = c.rootNow;
                    c.lastParent = c.parentNow;
                }
            }
            // 뼈에 적용
            float maxS = 0f, maxB = 0f, maxH = 0f, maxV = 0f, sumS = 0f;
            int nS = 0;
            foreach (var c in chains)
            {
                // 이번 프레임에 계산을 건너뛰었으면 마지막 계산 뒤 몸이 움직인 만큼 옮겨 보인다 (옷이 몸에서 떨어져 보이지 않게)
                Vector3 lag = c.rootNow - c.lastRoot;
                for (int i = 0; i < c.pos.Length; i++)
                {
                    Transform b = c.bones[i];
                    b.localRotation = c.initLocal[i];
                    Vector3 cur = b.rotation * c.axis[i];
                    Vector3 want = c.pos[i] + lag - b.position;
                    if (want.sqrMagnitude < 1e-8f) continue;
                    float ang = Vector3.Angle(cur, want);
                    if (c.kind == 0) { maxS = Mathf.Max(maxS, ang); sumS += ang; nS++; }
                    else if (c.kind == 1) maxB = Mathf.Max(maxB, ang);
                    else if (c.kind == 3) maxV = Mathf.Max(maxV, ang);
                    else maxH = Mathf.Max(maxH, ang);
                    b.rotation = Quaternion.FromToRotation(cur, want) * b.rotation;
                }
            }
            flapClock += dt;
            if (dt > 0f && flapClock >= 1f / 30f)   // 1/30초마다 재서 프레임이 아주 짧을 때의 잔떨림은 빼고 눈에 보이는 펄럭임만
            {
                float span = flapClock;
                flapClock = 0f;
                float rs = 0f, rb = 0f;
                int ns = 0, nb = 0;
                foreach (var c in chains)
                {
                    if (c.kind != 0 && c.kind != 1) continue;
                    int e = c.pos.Length - 1;
                    Vector3 from = e > 0 ? c.pos[e - 1] : c.rootNow;
                    Vector3 rel = Quaternion.Inverse(c.parentNow) * (c.pos[e] - from).normalized;
                    if (c.lastRel.sqrMagnitude > 0.5f)
                    {
                        float r = Vector3.Angle(c.lastRel, rel) / span;
                        if (c.kind == 0) { rs += r; ns++; } else { rb += r; nb++; }
                    }
                    c.lastRel = rel;
                }
                SkirtFlapRate = ns > 0 ? rs / ns : 0f;
                BandFlapRate = nb > 0 ? rb / nb : 0f;
            }
            MaxSkirtSwing = maxS;
            MaxBandSwing = maxB;
            MaxHairSwing = maxH;
            MaxSleeveSwing = maxV;
            MeanSkirtSwing = nS > 0 ? sumS / nS : 0f;
            {
                Vector3 bd = Vector3.zero;
                int nbd = 0;
                foreach (var c in chains)
                    if (c.kind == 1) { int e = c.pos.Length - 1; bd += c.pos[e] - c.anim[e]; nbd++; }
                BandDriftVec = nbd > 0 ? bd / nbd : Vector3.zero;
            }
            if (ring.Count > 0)
            {
                Vector3 drift = Vector3.zero;
                float drop = 0f;
                foreach (var c in ring)
                {
                    drift += c.pos[c.pos.Length - 1] - c.anim[c.pos.Length - 1];
                    drop += c.rootNow.y - c.pos[c.pos.Length - 1].y;
                }
                SkirtDriftVec = Vector3.ProjectOnPlane(drift / ring.Count, Vector3.up);
                SkirtHemDrop = drop / ring.Count;
            }
            if (ring.Count > 2)
            {
                float sc = Mathf.Max(1e-4f, ringParent.lossyScale.x), worst = 0f;
                for (int a = 0; a + 1 < ring.Count; a++)   // 앞섶(마지막↔처음)·옆트임은 원래 열리는 곳이라 뺀다
                {
                    if (slit[a]) continue;
                    for (int i = 0; i < restGap[a].Length; i++)
                        worst = Mathf.Max(worst, Vector3.Distance(ring[a].pos[i], ring[a + 1].pos[i]) / (restGap[a][i] * sc));
                }
                MaxSkirtGap = worst;
            }
        }

        /// <summary>한 줄을 작은 시간 h만큼: 관성(Verlet) → 감쇠·공기 저항 → 중력·바람 → 애니메이션 자세 쪽으로 → 길이·각도·충돌</summary>
        void Step(Chain c, float h, float t, int steps)
        {
            var g = G(c);
            float k = 1f - Mathf.Pow(1f - g.stiffness, h * 60f);
            float damp = 1f - Mathf.Pow(1f - g.damping, h * 60f);
            float drag = 1f - Mathf.Pow(1f - g.airDrag, h * 60f);
            Vector3 head = Vector3.Lerp(c.lastRoot, c.rootNow, t);
            Vector3 headPrev = Vector3.Lerp(c.lastRoot, c.rootNow, t - 1f / steps);
            Quaternion boneRot = Quaternion.Slerp(c.lastParent, c.parentNow, t) * c.initLocal[0];
            Vector3 anchorDelta = head - headPrev;
            Vector3 lastDir = Vector3.zero;
            for (int i = 0; i < c.pos.Length; i++)
            {
                Vector3 restDir = boneRot * c.axis[i];
                if (c.kind == 0)
                {
                    // 도포 자락: 매 프레임 만든 '가려는 자세'로. 윗마디가 밀려 있으면 그만큼 아랫마디도 따라 돈다 (천이 이어져 있으니까)
                    restDir = c.tgtDir[i];
                    if (i > 0 && lastDir.sqrMagnitude > 0.5f)
                        restDir = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(c.tgtDir[i - 1], lastDir), skirtChainFollow) * restDir;
                }
                Vector3 v = c.pos[i] - c.prev[i];
                v -= (v - anchorDelta) * damp;   // 몸에 대해 출렁임이 가라앉는다
                // 공기 저항: 몸이 빨리 움직이면 뒤로 처진다. 위아래는 반만, 세기는 maxDrag까지 (떨어질 때 뒤집히지 않게)
                Vector3 dv = v * drag;
                dv.y *= 0.5f;
                float maxDv = g.maxDrag * h * h;
                if (dv.sqrMagnitude > maxDv * maxDv) dv = dv.normalized * maxDv;
                v -= dv;
                c.prev[i] = c.pos[i];
                Vector3 acc = Vector3.down * (g.gravity + bodyFall) + WindAt(c, i) * g.wind;
                Vector3 p = c.pos[i] + v + acc * (h * h);
                p += (head + restDir * c.len[i] - p) * k;
                p = Solve(c, g, i, head, restDir, p, out Vector3 pushed);
                // 도포 자락: 다리에 밀린 만큼은 대부분 속도로 남기지 않는다 (무릎에 차여 날아가지 않게)
                if (c.kind == 0) c.prev[i] += pushed * (1f - skirtPushKeep);
                c.pos[i] = p;
                Vector3 dir = p - head;
                lastDir = dir.sqrMagnitude > 1e-10f ? dir.normalized : Vector3.zero;
                Quaternion actual = Quaternion.FromToRotation(restDir, dir) * boneRot;
                if (i + 1 < c.pos.Length) boneRot = actual * c.initLocal[i + 1];
                head = p;
            }
        }

        /// <summary>도포 자락 이웃 줄이 너무 벌어지면 서로 끌어당긴다 (천이 이어져 있으니까).
        /// 그다음 줄마다 길이를 다시 맞추고 다리에 다시 부딪혀 본다: 다리가 밀면 이웃 줄도 같이 끌려 나간다. 세 번 되풀이해 밀림을 이웃에 나눈다.</summary>
        void KeepSkirtTogether(float t)
        {
            for (int it = 0; it < 3; it++)
            {
                RingLimit(false);
                foreach (var c in ring)
                {
                    Vector3 head = Vector3.Lerp(c.lastRoot, c.rootNow, t);
                    for (int i = 0; i < c.pos.Length; i++)
                    {
                        Vector3 d = c.pos[i] - head;
                        Vector3 p = head + (d.sqrMagnitude > 1e-10f ? d.normalized : Vector3.down) * c.len[i];
                        Vector3 q = LimitAbs(c, skirt, i, head, Collide(c, skirt, i, head, p));
                        c.prev[i] += (q - p) * (1f - skirtPushKeep);
                        c.pos[i] = q;
                        head = q;
                    }
                }
            }
        }

        /// <summary>이웃 줄 관절 사이가 쉬는 자세 거리의 skirtSpread(앞섶은 frontOpen)배를 넘지 않게 양쪽에서 반씩 당긴다.
        /// targets: 흔들림 위치(pos) 대신 가려는 자세(tgt)에.</summary>
        void RingLimit(bool targets)
        {
            int n = ring.Count;
            float sc = Mathf.Max(1e-4f, ringParent.lossyScale.x);
            for (int a = 0; a < n; a++)
            {
                if (slit[a]) continue;   // 옆트임은 허리까지 트여 있어 묶지 않는다 (묶으면 무릎이 앞자락을 들 때 뒷자락까지 끌려온다)
                int b = (a + 1) % n;
                float limit = b == 0 ? frontOpen : skirtSpread;
                var A = targets ? ring[a].tgt : ring[a].pos;
                var B = targets ? ring[b].tgt : ring[b].pos;
                var Ap = ring[a].prev; var Bp = ring[b].prev;
                for (int i = 0; i < restGap[a].Length; i++)
                {
                    Vector3 d = B[i] - A[i];
                    float L = d.magnitude, max = restGap[a][i] * sc * limit;
                    if (L <= max || L < 1e-6f) continue;
                    Vector3 corr = d * ((L - max) / L * 0.5f);
                    A[i] += corr;
                    B[i] -= corr;
                    if (!targets)
                    {
                        // 이웃 줄에 끌려 옮겨진 만큼도 대부분 속도로 남기지 않는다 (한 줄이 차이면 자락 전체가 빙 돌던 것)
                        Ap[i] += corr * (1f - skirtPushKeep);
                        Bp[i] -= corr * (1f - skirtPushKeep);
                    }
                }
            }
        }

        /// <summary>길이 유지 → 각도 제한 → 몸과 충돌 → 다시 길이.
        /// 충돌은 관절 점만이 아니라 뼈 한 마디(앞 관절→이 관절) 전체로 본다: 무릎이 두 관절 사이로 뚫고 나오지 않게.</summary>
        Vector3 Solve(Chain c, Group g, int i, Vector3 head, Vector3 restDir, Vector3 p, out Vector3 pushed)
        {
            Vector3 d = p - head;
            if (d.sqrMagnitude < 1e-10f) d = restDir;
            d.Normalize();
            float ang = Vector3.Angle(restDir, d);
            if (ang > g.maxAngle) d = Vector3.Slerp(restDir, d, g.maxAngle / ang).normalized;
            p = LimitAbs(c, g, i, head, head + d * c.len[i]);
            Vector3 q = LimitAbs(c, g, i, head, Collide(c, g, i, head, p));
            pushed = q - p;
            return q;
        }

        /// <summary>가려는 방향(tgtDir)에서 maxAngleAbs 넘게 벌어지지 않게 (뼈마다 쌓이지 않는 한계: 옷이 우산처럼 뒤집히지 않게)</summary>
        Vector3 LimitAbs(Chain c, Group g, int i, Vector3 head, Vector3 p)
        {
            if (g.maxAngleAbs >= 179f) return p;
            Vector3 want = c.tgtDir[i];
            Vector3 d = p - head;
            if (want.sqrMagnitude < 0.5f || d.sqrMagnitude < 1e-10f) return p;
            float ang = Vector3.Angle(want, d);
            if (ang <= g.maxAngleAbs) return p;
            d = Vector3.Slerp(want, d.normalized, g.maxAngleAbs / ang).normalized;
            return head + d * c.len[i];
        }

        /// <summary>도포 자락이 가려는 자세: 중력 쪽으로 늘어지고 → 달리는 바람·자연 바람 쪽으로 기울고 → 다리를 덮어 넘는다.
        /// 위 마디부터 차례로: 무릎에 걸친 마디 아래는 무릎 앞에서 다시 늘어진다.</summary>
        void BuildSkirtTargets()
        {
            Vector3 upNow = ringParent.rotation * pelvisUpLocal;
            float tilt = Vector3.Angle(Vector3.up, upNow);
            // 골반이 앞으로 숙거나 뒤로 젖혀도 자락은 그 일부만 따라 기운다. 공중제비처럼 크게 뒤집히면 몸을 다 따라간다
            float follow = Mathf.Lerp(skirtTiltFollow, 1f, Mathf.InverseLerp(50f, 110f, tilt));
            Quaternion swing = Quaternion.FromToRotation(Vector3.up, upNow);
            Quaternion unTilt = Quaternion.Slerp(Quaternion.identity, swing, follow) * Quaternion.Inverse(swing);
            Vector3 runNow = Vector3.ClampMagnitude(-Vector3.ProjectOnPlane(bodyVel, Vector3.up) * skirtRunLean, skirtRunLeanMax);
            float kw = simDt > 0f ? 1f - Mathf.Exp(-simDt / Mathf.Max(0.01f, runWindTime)) : 0f;
            runWind = Vector3.Lerp(runWind, runNow, kw);
            fallWind = Mathf.Lerp(fallWind, Mathf.Clamp(-bodyVel.y * fallFlare, 0f, fallFlareMax), kw);
            Vector3 run = runWind;
            float runMag = run.magnitude;
            Vector3 center = Vector3.zero;   // 허리 고리의 가운데 (골반 뼈는 그보다 뒤에 있다)
            foreach (var c in ring) center += c.rootNow;
            center /= ring.Count;
            float clear = skirt.radius + skirtLegClear;
            for (int a = 0; a < ring.Count; a++)
            {
                var c = ring[a];
                Vector3 rad = Vector3.ProjectOnPlane(c.rootNow - center, upNow);
                if (rad.sqrMagnitude > 1e-8f) c.radial = rad.normalized;
                c.side = Vector3.Cross(upNow, c.radial).normalized;
                // 넘어갈 쪽: 몸 바깥, 애매하면 조금 위로 (위를 크게 섞으면 뒷자락이 앞으로 든 허벅지에 밀릴 때 앞·뒤가 애매해져 몸 안으로 접힌다)
                c.outward = (c.radial + upNow * 0.15f).normalized;
                Vector3 start = c.rootNow;
                int n = c.pos.Length;
                for (int i = 0; i < n; i++)
                {
                    Vector3 d = unTilt * c.tgtDir[i];
                    // 바람(달리는 바람 + 자연 바람)을 받아 기운다: 중력과 견준 각도만큼, 밑단으로 갈수록 더
                    // 큰 물결: 허리를 따라 돌며 밑단 쪽으로 천천히 흘러내린다 (달릴수록 크게)
                    float wave = Mathf.Sin(2f * Mathf.PI * billowFreq * time - i * 0.9f - a * 0.55f);
                    Vector3 F = (run * (1f + billowAmount * wave) + Vector3.up * (billowAmount * 0.3f * runMag * wave)
                                 + c.radial * fallWind + WindAt(c, i) * skirt.wind) * ((i + 1f) / n);
                    d = Quaternion.FromToRotation(Vector3.down, Vector3.down * Mathf.Max(1f, skirt.gravity) + F) * d;
                    Vector3 end = PushSkirt(c, start, start + d * c.len[i], clear, true);
                    c.tgt[i] = end;
                    start = end;
                }
            }
            // 가려는 자세도 천처럼 이웃 줄과 묶는다: 다리가 한 줄만 밀어내면 이웃 줄도 같이 들려 천막처럼 (줄마다 따로면 자세끼리 갈라져 흔들림 계산이 서로 당긴다).
            // 한 번 묶을 때마다 넘친 거리가 반씩 줄어든다: 여섯 번이면 무릎을 높이 들어도 거의 맞는다
            for (int it = 0; it < 6; it++)
            {
                RingLimit(true);
                foreach (var c in ring)
                {
                    Vector3 start = c.rootNow;
                    for (int i = 0; i < c.pos.Length; i++)
                    {
                        Vector3 d = c.tgt[i] - start;
                        Vector3 p = start + (d.sqrMagnitude > 1e-10f ? d.normalized : Vector3.down) * c.len[i];
                        c.tgt[i] = p = PushSkirt(c, start, p, clear, true);
                        start = p;
                    }
                }
            }
            // 무거운 천처럼: 다리·바람에 들릴 때(아래에서 멀어질 때)는 빨리 따라가고, 다시 내려앉을 때는 천천히.
            // 걸음마다 다리가 자락을 차 올렸다 놓아도 자락이 곧바로 떨어지지 않아 깃발처럼 퍼덕이지 않는다
            float kUp = simDt > 0f ? 1f - Mathf.Exp(-simDt / Mathf.Max(0.005f, skirtLiftTime)) : 1f;
            float kDown = simDt > 0f ? 1f - Mathf.Exp(-simDt / Mathf.Max(0.005f, skirtSettleTime)) : 1f;
            foreach (var c in ring)
            {
                Vector3 start = c.rootNow;
                for (int i = 0; i < c.pos.Length; i++)
                {
                    Vector3 d = c.tgt[i] - start;
                    if (d.sqrMagnitude > 1e-10f) c.tgtDir[i] = d.normalized;
                    start = c.tgt[i];
                    if (!c.smoothReady) c.smoothDir[i] = c.tgtDir[i];
                    float aNew = Vector3.Angle(Vector3.down, c.tgtDir[i]), aOld = Vector3.Angle(Vector3.down, c.smoothDir[i]);
                    c.smoothDir[i] = Vector3.Slerp(c.smoothDir[i], c.tgtDir[i], aNew > aOld ? kUp : kDown).normalized;
                    c.tgtDir[i] = c.smoothDir[i];
                }
                c.smoothReady = true;
            }
        }

        /// <summary>도포 자락 마디(head→p)를 다리 충돌체 밖으로 민다. 그 줄이 매달린 세로 면 안에서만, 다리 축에 수직으로:
        /// 옆(허리 둘레 방향)으로 비키면 이웃 줄과 갈라지고, 다리 축을 따라 밀면 허벅지를 타고 앞으로 튕겨 나간다.
        /// preferOut: 늘 바깥·위로 넘긴다 (다리는 늘 자락 안쪽에 있다). 아니면 깊이 파고들었을 때만 바깥으로, 얕으면 지금 있는 쪽으로.</summary>
        Vector3 PushSkirt(Chain c, Vector3 head, Vector3 p, float extra, bool preferOut)
        {
            float len = Vector3.Distance(head, p);
            if (len < 1e-6f) return p;
            for (int iter = 0; iter < 3; iter++)
            {
                bool hit = false;
                for (int n = 0; n < capsules.Count; n++)
                {
                    var cap = capsules[n];
                    if ((cap.mask & 1) == 0) continue;
                    Vector3 a = capA[n], b = capB[n];
                    float R = cap.r + extra;
                    // 뿌리가 이미 충돌체 안이면 마디 전체로는 못 민다(끝만 크게 튄다): 끝점만 밖으로
                    bool rootIn = DistToSeg(head, a, b) < R;
                    float sp = 1f;
                    Vector3 onSeg = p, onAxis;
                    if (rootIn)
                    {
                        Vector3 ab0 = b - a;
                        float tt = ab0.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - a, ab0) / ab0.sqrMagnitude) : 0f;
                        onAxis = a + ab0 * tt;
                    }
                    else
                    {
                        ClosestSegSeg(head, p, a, b, out sp, out float sc);
                        onSeg = head + (p - head) * sp;
                        onAxis = a + (b - a) * sc;
                    }
                    Vector3 off = onSeg - onAxis;
                    float dist2 = off.sqrMagnitude;
                    if (dist2 >= R * R) continue;
                    Vector3 ax = b - a;
                    Vector3 axP = ax - c.side * Vector3.Dot(ax, c.side);
                    Vector3 perp;
                    if (ax.sqrMagnitude > 1e-8f && axP.sqrMagnitude > 0.5f * ax.sqrMagnitude)
                    {
                        // 다리가 이 면을 따라 놓였다(45° 안쪽) → 면 안에서 다리 축에 수직인 쪽 (다리 위로 덮거나 아래로 빠지거나).
                        // 더 가파르게 면을 뚫으면 이 방향이 작은 나머지에서 나와 엉뚱해진다(옆자락이 앞으로 든 허벅지에 앞·위로 접히던 것)
                        perp = Vector3.Cross(c.side, axP).normalized;
                        float o = Vector3.Dot(off, perp);
                        if (preferOut || Mathf.Abs(o) < 0.3f * R) { if (Vector3.Dot(perp, c.outward) < 0f) perp = -perp; }
                        else if (o < 0f) perp = -perp;
                    }
                    else
                    {
                        // 무릎(공 모양)이거나 다리가 이 면을 가파르게 뚫는다 → 면 안에서 다리가 뚫은 곳에서 떨어지는 쪽으로
                        Vector3 offP = off - c.side * Vector3.Dot(off, c.side);
                        perp = offP.sqrMagnitude > 1e-6f ? offP.normalized : c.outward;
                        if (preferOut && Vector3.Dot(perp, c.outward) < 0f) perp = c.outward;
                    }
                    // 축에서 R만큼 떨어질 때까지 perp 쪽으로 (원기둥 단면에서 정확히)
                    float bb = Vector3.Dot(off, perp);
                    float s = -bb + Mathf.Sqrt(Mathf.Max(0f, bb * bb - (dist2 - R * R)));
                    // 마디의 sp 지점을 s만큼 옮기려면 끝점은 1/sp 배 (뿌리 근처는 너무 튀지 않게 제한)
                    p += perp * Mathf.Min(s / Mathf.Max(sp, 0.35f), 0.15f);
                    p = head + (p - head).normalized * len;
                    hit = true;
                }
                if (!hit) break;
            }
            return p;
        }

        /// <summary>마디(head→p)가 몸 충돌체에 들어가 있으면 밖으로 밀고 길이를 다시 맞춘다.</summary>
        Vector3 Collide(Chain c, Group g, int i, Vector3 head, Vector3 p)
        {
            if (c.kind == 0) return PushSkirt(c, head, p, g.radius, true);
            int bit = 1 << c.kind;
            for (int iter = 0; iter < 2; iter++)
            {
                for (int n = 0; n < capsules.Count; n++)
                {
                    var cap = capsules[n];
                    if ((cap.mask & bit) == 0) continue;
                    Vector3 a = capA[n], b = capB[n];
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
                    float push = r - dist;
                    // 마디의 sp 지점을 밀어내려면 끝점은 1/sp 배만큼 움직여야 한다 (뿌리 근처는 너무 튀지 않게 제한)
                    p += nrm * Mathf.Min(push / Mathf.Max(sp, 0.35f), 0.12f);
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
