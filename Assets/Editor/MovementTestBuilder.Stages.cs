using System.Collections.Generic;
using Murim;
using Murim.Combat;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 단계 맵 6개 (2026-12-12, 기획자가 보낸 참고 그림 6장을 바탕으로): 단계가 오를수록 넓어진다.
///   1 산 아래 객잔 (46x42)  : 2층 객잔, 허물어진 돌담·울타리, 수레·탁자, 흙 마당과 막돌 길
///   2 출렁다리 계곡 (72x66) : 계곡 물길 위 출렁다리, 돌계단 위 목책 관문과 나무 망루, 소나무 숲
///   3 녹림 산채 (82x82)     : 세 단 축대 마을, 돌계단, 돌 망대, 산채 집, 목책·거마·화로
///   4 흑암 관문 (92x92)     : 깊은 벼랑 위 널다리·출렁다리, 검은 성벽과 관문, 비계, 횃불
///   5 쇠사슬 잔도 (112x104) : 구름 바다 위 돌기둥 섬들을 출렁다리로 잇고, 끝에 요새, 쇠사슬
///   6 천마 본전 (118x112)   : 산꼭대기 큰 광장, 의식진, 향로·석상·패루, 높은 단 위 본전
/// 맵마다 서로 400m씩 떨어진 곳에 만들고 꺼 둔다. 출전하면 StageDirector.UseMap 이 그 단계 맵만 켠다.
/// 모델은 Tools/Blender/make_stage_assets.py (Assets/Models/Stage). 정면은 Unity +Z.
/// </summary>
public static partial class MovementTestBuilder
{
    const string StageModelDir = "Assets/Models/Stage";
    const string StageMatDir = "Assets/Materials/Stage";
    public const float StageSpacing = 400f;

    static Vector3 O;            // 지금 만드는 맵의 원점
    static int curStage;
    static Transform cur;        // 지금 만드는 맵의 뿌리
    static System.Random srng;
    static readonly Dictionary<string, GameObject> stageModels = new Dictionary<string, GameObject>();

    static GameObject SM(string n)
    {
        if (stageModels.TryGetValue(n, out var g) && g != null) return g;
        g = AssetDatabase.LoadAssetAtPath<GameObject>($"{StageModelDir}/{n}.fbx");
        if (g == null) Debug.LogWarning($"[Stages] {n}.fbx 없음 → Tools/Blender/make_stage_assets.py 를 먼저 실행하세요");
        stageModels[n] = g;
        return g;
    }

    static Vector3 W(float x, float y, float z) => O + new Vector3(x, y, z);
    static float Rnd(float a, float b) => a + (float)srng.NextDouble() * (b - a);

    // ------------------------------------------------------------------ 재질
    static Material StageLit(string name, Color color, float gloss = 0.1f)
    {
        EnsureFolder(StageMatDir);
        string p = $"{StageMatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (m == null) { m = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(m, p); }
        m.shader = Shader.Find("Standard");
        m.color = color;
        m.SetFloat("_Glossiness", gloss);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material StageGlow(string name, Color albedo, Color emission)
    {
        var m = StageLit(name, albedo);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", emission);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        return m;
    }

    static Material StageMaterialFor(string key) => ArchMaterial(key) ?? StageLit("Plain_" + key, Color.gray);

    static readonly Color[] BannerCloth =
    {
        new Color(0.80f, 0.74f, 0.62f), new Color(0.10f, 0.08f, 0.09f), new Color(0.12f, 0.09f, 0.08f),
        new Color(0.09f, 0.08f, 0.10f), new Color(0.32f, 0.06f, 0.06f), new Color(0.42f, 0.05f, 0.05f),
    };
    static readonly Color[] BannerEmblem =
    {
        new Color(0.55f, 0.25f, 0.15f), new Color(0.70f, 0.12f, 0.08f), new Color(0.75f, 0.15f, 0.08f),
        new Color(0.75f, 0.10f, 0.08f), new Color(0.08f, 0.06f, 0.06f), new Color(0.08f, 0.05f, 0.05f),
    };

    /// <summary>모델의 불꽃·숯·등롱·깃발 재질을 바꾸고, 불꽃은 일렁이게(정적 묶음에서 뺀다)</summary>
    static void ApplyStageMaterials(GameObject go, bool fireLight = false, float lightRange = 9f)
    {
        var flame = StageGlow("StageFlame", new Color(0.1f, 0.05f, 0f), new Color(1f, 0.48f, 0.12f) * 2.6f);
        var ember = StageGlow("StageEmber", new Color(0.2f, 0.05f, 0.02f), new Color(0.9f, 0.22f, 0.04f) * 1.4f);
        var paper = StageGlow("StageLanternPaper", new Color(1f, 0.85f, 0.6f), new Color(1f, 0.62f, 0.28f) * 0.9f);
        int k = Mathf.Clamp(curStage, 1, 6) - 1;
        var cloth = StageLit($"Banner_Cloth_S{k + 1}", BannerCloth[k], 0.05f);
        var emblem = StageLit($"Banner_Emblem_S{k + 1}", BannerEmblem[k], 0.05f);
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                string n = mats[i].name;
                if (n.StartsWith("Flame")) mats[i] = flame;
                else if (n.StartsWith("Ember")) mats[i] = ember;
                else if (n.StartsWith("Lantern_Paper")) mats[i] = paper;
                else if (n.StartsWith("Banner_Cloth")) mats[i] = cloth;
                else if (n.StartsWith("Banner_Emblem")) mats[i] = emblem;
            }
            r.sharedMaterials = mats;
        }
        foreach (var t in go.GetComponentsInChildren<Transform>())
        {
            if (t.name != "Flame") continue;
            t.gameObject.isStatic = false;
            var fl = t.gameObject.AddComponent<FireFlicker>();
            if (!fireLight) continue;
            var lg = new GameObject("FireLight");
            lg.transform.SetParent(t.parent, false);
            lg.transform.position = t.position + Vector3.up * 0.6f;
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.55f, 0.22f);
            l.range = lightRange;
            l.intensity = 1.7f;
            l.shadows = LightShadows.None;
            fl.lightSource = l;
        }
    }

    // ------------------------------------------------------------------ 짓는 도구
    static GameObject SP(GameObject model, string name, Vector3 pos, float yaw, Vector3 scale, params Box[] boxes)
    {
        var g = Prop(cur, model, name, pos, yaw, scale, boxes);
        ApplyStageMaterials(g);
        return g;
    }

    static GameObject SP(GameObject model, string name, Vector3 pos, float yaw, params Box[] boxes) => SP(model, name, pos, yaw, Vector3.one, boxes);

    static GameObject Fire(GameObject model, string name, Vector3 pos, bool withLight, params Box[] boxes)
    {
        var g = Prop(cur, model, name, pos, Hash01(pos) * 360f, Vector3.one, boxes);
        ApplyStageMaterials(g, withLight);
        return g;
    }

    /// <summary>바위처럼 생긴 큰 덩어리: 메시 그대로 충돌 (오목해도 됨)</summary>
    static GameObject Crag(GameObject model, string name, Vector3 pos, float yaw, Vector3 scale, bool collide = true, bool walk = false)
    {
        var g = Prop(cur, model, name, pos, yaw, scale);
        if (collide && model != null)
            foreach (var mf in g.GetComponentsInChildren<MeshFilter>())
                mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
        if (walk) g.AddComponent<WalkFloor>();
        return g;
    }

    /// <summary>바닥·축대 상자 (실제 크기 텍스처). 윗면 높이 top, 두께 thick, 맵 좌표 x0~x1, z0~z1</summary>
    static GameObject SlabTop(string name, string key, float x0, float x1, float z0, float z1, float top, float thick, bool walk = true, bool collider = true)
    {
        var size = new Vector3(x1 - x0, thick, z1 - z0);
        var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
        c.name = name;
        c.transform.SetParent(cur);
        c.transform.position = W((x0 + x1) * 0.5f, top - thick * 0.5f, (z0 + z1) * 0.5f);
        c.transform.localScale = size;
        MeterBoxUV(c, size);
        c.GetComponent<Renderer>().sharedMaterial = StageMaterialFor(key);
        if (!collider) Object.DestroyImmediate(c.GetComponent<Collider>());
        else if (walk) c.AddComponent<WalkFloor>();
        c.isStatic = true;
        return c;
    }

    /// <summary>a에서 b로 오르는 경사로 (윗면이 두 점을 잇는다). 맵 좌표</summary>
    static GameObject Ramp(string name, string key, Vector3 a, Vector3 b, float width, bool walk = false)
    {
        a = O + a; b = O + b;
        Vector3 d = b - a;
        float len = d.magnitude;
        const float thick = 1.2f;
        var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
        c.name = name;
        c.transform.SetParent(cur);
        var rot = Quaternion.LookRotation(d.normalized, Vector3.up);
        c.transform.rotation = rot;
        c.transform.position = (a + b) * 0.5f - rot * Vector3.up * (thick * 0.5f);
        var size = new Vector3(width, thick, len + 0.6f);
        c.transform.localScale = size;
        MeterBoxUV(c, size);
        c.GetComponent<Renderer>().sharedMaterial = StageMaterialFor(key);
        if (walk) c.AddComponent<WalkFloor>();
        c.isStatic = true;
        return c;
    }

    /// <summary>돌계단: x 가운데, z0에서 z1로 오르며 y0 → y1 (단 높이 0.25)</summary>
    static void Stairs(string name, string key, float x, float width, float z0, float z1, float y0, float y1)
    {
        int n = Mathf.Max(1, Mathf.RoundToInt((y1 - y0) / 0.25f));
        float depth = (z1 - z0) / n;
        for (int k = 0; k < n; k++)
        {
            float top = y0 + (y1 - y0) * (k + 1) / n;
            float za = z0 + depth * k, zb = z1;
            if (k < n - 1) zb = za + depth;
            SlabTop($"{name}_{k}", key, x - width / 2, x + width / 2, za, zb, top, top - y0 + 0.5f, walk: false);
        }
        // 양옆 돌 난간 벽
        float sz = Mathf.Sign(z1 - z0);
        for (int s = -1; s <= 1; s += 2)
        {
            var g = Ramp($"{name}_Side", "Stone_Dark", new Vector3(x + s * (width / 2 + 0.3f), y0 + 0.7f, z0), new Vector3(x + s * (width / 2 + 0.3f), y1 + 0.7f, z1), 0.6f);
            g.name = name + "_Cheek";
        }
    }

    /// <summary>a→b 직선으로 같은 조각(4m)을 늘어놓는다. skip(x 또는 z)이 참이면 그 자리는 비운다</summary>
    static void Row(GameObject model, string name, Vector3 a, Vector3 b, float seg, Box col, System.Func<Vector3, bool> skip = null, float yawJitter = 0f, float yawOffset = 0f)
    {
        a = O + a; b = O + b;
        Vector3 d = b - a; d.y = 0;
        int n = Mathf.Max(1, Mathf.RoundToInt(d.magnitude / seg));
        float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg - 90f + yawOffset;
        for (int k = 0; k < n; k++)
        {
            Vector3 p = Vector3.Lerp(a, b, (k + 0.5f) / n);
            if (skip != null && skip(p - O)) continue;
            SP(model, name, p, yaw + Rnd(-yawJitter, yawJitter), Vector3.one, col);
        }
    }

    /// <summary>a와 b (맵 좌표, 같은 높이) 사이에 다리. 줄다리면 길이에 맞춰 늘인다</summary>
    static void Bridge(Vector3 a, Vector3 b, bool rope)
    {
        a = O + a; b = O + b;
        Vector3 d = b - a; d.y = 0;
        float L = d.magnitude;
        float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        float baseL = rope ? (L > 15f ? 20f : 12f) : 16f;
        var model = rope ? SM(L > 15f ? "RopeBridge20" : "RopeBridge12") : SM("PlankBridge");
        float half = rope ? 1.0f : 2.45f, deck = rope ? 1.9f : 5f;
        SP(model, rope ? "RopeBridge_출렁다리" : "PlankBridge_널다리", (a + b) * 0.5f, yaw, new Vector3(1f, 1f, L / baseL),
           B(0, -0.06f, 0, deck, 0.12f, L), B(-half, 0.65f, 0, 0.12f, 1.3f, L), B(half, 0.65f, 0, 0.12f, 1.3f, L));
    }

    /// <summary>쇠사슬을 a에서 b까지 (맵 좌표, 3차원)</summary>
    static void ChainSpan(Vector3 a, Vector3 b)
    {
        a = O + a; b = O + b;
        var root = new GameObject("Chain_쇠사슬");
        root.transform.SetParent(cur);
        root.transform.SetPositionAndRotation((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.right, b - a));
        root.isStatic = true;
        var m = SM("Chain");
        if (m == null) return;
        var g = Spawn3D(m, root.transform);
        g.transform.localPosition = Vector3.zero;
        g.transform.localRotation = Quaternion.identity;
        g.transform.localScale = new Vector3((b - a).magnitude / 20f, 2.2f, 2.2f);
    }

    /// <summary>먼 산 고리 (배경). 반지름 r0~r1, n개</summary>
    static void PeakRing(int n, float r0, float r1, float s0, float s1, float yBase = -10f)
    {
        var peak = SM("Peak");
        for (int k = 0; k < n; k++)
        {
            float a = (k + Rnd(-0.3f, 0.3f)) / n * Mathf.PI * 2f;
            float r = Rnd(r0, r1);
            float s = Rnd(s0, s1);
            var g = Prop(cur, peak, "Peak_먼산", W(Mathf.Cos(a) * r, yBase, Mathf.Sin(a) * r), Rnd(0, 360), new Vector3(s, s * Rnd(0.8f, 1.3f), s));
            foreach (var rr in g.GetComponentsInChildren<Renderer>()) rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    /// <summary>구름 바다: 벼랑 아래를 안개색 평면으로 덮는다</summary>
    static void CloudSea(float y, Color color)
    {
        var m = new Material(Shader.Find("Unlit/Color")) { color = color };
        string p = $"{StageMatDir}/CloudSea_S{curStage}.mat";
        EnsureFolder(StageMatDir);
        AssetDatabase.DeleteAsset(p);
        AssetDatabase.CreateAsset(m, p);
        var q = GameObject.CreatePrimitive(PrimitiveType.Plane);
        q.name = "CloudSea_구름바다";
        q.transform.SetParent(cur);
        q.transform.position = W(0, y, 0);
        q.transform.localScale = new Vector3(120f, 1f, 120f);
        Object.DestroyImmediate(q.GetComponent<Collider>());
        var r = q.GetComponent<Renderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        q.isStatic = true;
    }

    static void Water(float x0, float x1, float z0, float z1, float y)
    {
        var g = SlabTop("Water_물", "Water", x0, x1, z0, z1, y, 0.1f, walk: false, collider: false);
        g.GetComponent<Renderer>().sharedMaterial = StageLit("StageWater", new Color(0.16f, 0.30f, 0.34f), 0.9f);
    }

    /// <summary>맵을 시작한다: 뿌리 + StageMap + 보이지 않는 경계 벽 + 출발 자리</summary>
    static StageMap BeginMap(Transform parent, int stage, string name, float w, float d, Vector3 spawn, float spawnYaw)
    {
        curStage = stage;
        srng = new System.Random(100 + stage);
        O = new Vector3(StageSpacing * stage, 0f, 0f);
        var go = new GameObject($"Stage{stage}_{name}");
        go.transform.SetParent(parent);
        go.transform.position = O;
        cur = go.transform;
        var map = go.AddComponent<StageMap>();
        map.stage = stage;
        map.areaMin = new Vector2(O.x - w / 2 + 1f, O.z - d / 2 + 1f);
        map.areaMax = new Vector2(O.x + w / 2 - 1f, O.z + d / 2 - 1f);
        map.navBounds = new Bounds(O + new Vector3(0, 8f, 0), new Vector3(w + 8f, 48f, d + 8f));
        var sp = new GameObject("Spawn_출발");
        sp.transform.SetParent(cur);
        sp.transform.SetPositionAndRotation(O + spawn, Quaternion.Euler(0, spawnYaw, 0));
        map.spawn = sp.transform;
        // 보이지 않는 경계 (카메라는 뚫고, 이동·적은 막는다)
        var b = new GameObject("Bounds_경계");
        b.transform.SetParent(cur);
        b.transform.position = O;
        b.layer = GameLayers.SeeThrough;
        void Wall(Vector3 c, Vector3 s) { var bc = b.AddComponent<BoxCollider>(); bc.center = c; bc.size = s; }
        Wall(new Vector3(-w / 2 - 1, 30, 0), new Vector3(2, 90, d + 4));
        Wall(new Vector3(w / 2 + 1, 30, 0), new Vector3(2, 90, d + 4));
        Wall(new Vector3(0, 30, -d / 2 - 1), new Vector3(w + 4, 90, 2));
        Wall(new Vector3(0, 30, d / 2 + 1), new Vector3(w + 4, 90, 2));
        return map;
    }

    static void Mood(StageMap m, Vector3 sunEuler, Color sun, float sunI, Color sky, Color eq, Color ground, Color fog, float fogStart, float fogEnd,
                      Color skyTint, Color skyGround, float exposure, float atmosphere)
    {
        m.sunEuler = sunEuler; m.sunColor = sun; m.sunIntensity = sunI;
        m.ambientSky = sky; m.ambientEquator = eq; m.ambientGround = ground;
        m.fogColor = fog; m.fogStart = fogStart; m.fogEnd = fogEnd;
        EnsureFolder(StageMatDir);
        string p = $"{StageMatDir}/Sky_S{m.stage}.mat";
        var sk = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (sk == null) { sk = new Material(Shader.Find("Skybox/Procedural")); AssetDatabase.CreateAsset(sk, p); }
        sk.shader = Shader.Find("Skybox/Procedural");
        sk.SetColor("_SkyTint", skyTint);
        sk.SetColor("_GroundColor", skyGround);
        sk.SetFloat("_Exposure", exposure);
        sk.SetFloat("_AtmosphereThickness", atmosphere);
        sk.SetFloat("_SunSize", 0.02f);
        EditorUtility.SetDirty(sk);
        m.skybox = sk;
    }

    // ------------------------------------------------------------------ 공통 콜라이더
    static readonly Box ColRuin = B(0, 0.65f, 0, 4f, 1.3f, 0.75f);
    static readonly Box ColFence = B(0, 0.6f, 0, 4.2f, 1.2f, 0.2f);
    static readonly Box ColPalisade = B(0, 1.45f, 0, 4.2f, 2.9f, 0.45f);
    static readonly Box ColFortWall = B(0, 4.6f, 0, 10f, 9.2f, 3.2f);
    static readonly Box ColBalustrade = B(0, 0.6f, 0, 4f, 1.2f, 0.3f);
    static readonly Box ColPole = B(0, 3.3f, 0, 0.2f, 6.6f, 0.2f);
    static Box[] HouseCol => new[] { B(0, 1.6f, 0, 8.3f, 3.2f, 6.3f), B(0, 3.7f, 0, 9.0f, 1.0f, 7.0f), B(0, 4.6f, 0, 6.5f, 0.8f, 2.6f) };
    static Box[] HutCol => new[] { B(0, 1.25f, 0, 5.2f, 2.5f, 4.2f), B(0, 3.2f, 0, 5.6f, 1.2f, 4.4f) };
    static Box[] LodgeCol => new[] { B(0, 1.5f, 0, 8f, 3f, 6f), B(0, 4.3f, 0, 8.4f, 2.6f, 6.4f), B(0, 6.5f, 0, 9f, 1.8f, 7f), B(0, 3.03f, 3.7f, 8.4f, 0.14f, 1f) };
    static Box[] WatchtowerCol => new[] { B(0, 1.5f, 0, 5f, 3f, 5f), B(0, 5f, 0, 3.6f, 4f, 3.6f), B(0, 7.0f, 0, 4.6f, 0.2f, 4.6f),
        B(2.26f, 7.65f, 0, 0.1f, 1.1f, 4.6f), B(-2.26f, 7.65f, 0, 0.1f, 1.1f, 4.6f), B(0, 7.65f, 2.26f, 4.6f, 1.1f, 0.1f), B(0, 7.65f, -2.26f, 4.6f, 1.1f, 0.1f), B(0, 10.2f, 0, 5f, 1.4f, 5f) };
    static Box[] StoneTowerCol => new[] { B(0, 4.5f, 0, 4.6f, 9f, 4.6f), B(0, 9.1f, 0, 5.6f, 0.25f, 5.6f),
        B(2.62f, 9.75f, 0, 0.1f, 1f, 5.3f), B(-2.62f, 9.75f, 0, 0.1f, 1f, 5.3f), B(0, 9.75f, 2.62f, 5.3f, 1f, 0.1f), B(0, 9.75f, -2.62f, 5.3f, 1f, 0.1f), B(0, 12f, 0, 6f, 1.4f, 6f) };
    static Box[] FortTowerCol => new[] { B(0, 6.65f, 0, 8f, 13.3f, 8f), B(0, 17f, 0, 8.8f, 2f, 8.8f) };
    static Box[] ScaffoldCol => new[] { B(0, 7.08f, 0, 4.4f, 0.14f, 3.4f), B(2f, 3.95f, 1.5f, 0.22f, 7.9f, 0.22f), B(-2f, 3.95f, 1.5f, 0.22f, 7.9f, 0.22f),
        B(2f, 3.95f, -1.5f, 0.22f, 7.9f, 0.22f), B(-2f, 3.95f, -1.5f, 0.22f, 7.9f, 0.22f) };
    static Box[] InnCol => new[] { B(0, 0.3f, 0.5f, 15f, 0.6f, 10.6f), B(0, 2.2f, 0, 13f, 3.2f, 8f), B(0, 4.15f, 0.5f, 15.8f, 0.5f, 10.4f),
        B(0, 6.2f, 0.5f, 12f, 2.6f, 6.4f), B(0, 8.9f, 0.5f, 13f, 1.6f, 8f), B(0, 4.93f, 4.4f, 12.4f, 0.15f, 1.4f), B(0, 5.45f, 5.05f, 12.4f, 0.9f, 0.1f),
        B(0, 0.1f, 6.6f, 3.4f, 0.2f, 0.32f), B(0, 0.2f, 6.28f, 3.4f, 0.4f, 0.32f), B(0, 0.3f, 5.96f, 3.4f, 0.6f, 0.32f) };

    // ================================================================== 만들기
    static StageMap[] BuildStages(Light sun)
    {
        stageModels.Clear();
        var root = new GameObject("Stages_단계맵").transform;
        var maps = new[] { Stage1(root), Stage2(root), Stage3(root), Stage4(root), Stage5(root), Stage6(root) };
        foreach (var m in maps) m.gameObject.SetActive(false);
        return maps;
    }

    // ------------------------------------------------------------------ 1 산 아래 객잔
    static StageMap Stage1(Transform parent)
    {
        var map = BeginMap(parent, 1, "산아래객잔", 46f, 42f, new Vector3(0, 0.05f, -16f), 0f);
        Mood(map, new Vector3(38f, -32f, 0), new Color(1f, 0.96f, 0.9f), 1.05f,
              new Color(0.66f, 0.70f, 0.74f), new Color(0.58f, 0.58f, 0.54f), new Color(0.32f, 0.30f, 0.26f),
              new Color(0.78f, 0.80f, 0.80f), 28f, 150f, new Color(0.62f, 0.66f, 0.68f), new Color(0.5f, 0.52f, 0.5f), 1.1f, 0.8f);

        SlabTop("Ground_흙마당", "Dirt", -90, 90, -80, 80, 0f, 2f);
        SlabTop("Grass_W", "Grass", -90, -19, -80, 80, 0.02f, 0.06f, walk: true);
        SlabTop("Grass_E", "Grass", 19, 90, -80, 80, 0.02f, 0.06f, walk: true);
        SlabTop("Grass_S", "Grass", -19, 19, -80, -21, 0.02f, 0.06f, walk: true);
        SlabTop("Path_막돌길", "Cobble", -2f, 2f, -30f, 3.8f, 0.03f, 0.08f);
        SlabTop("Path_E", "Cobble", 2f, 12.5f, -1.6f, 1.6f, 0.03f, 0.08f);
        SlabTop("Path_W", "Cobble", -12.5f, -2f, -1.6f, 1.6f, 0.03f, 0.08f);

        SP(SM("Inn"), "Inn_객잔", W(0, 0.02f, 11.5f), 180f, InnCol);
        SP(LoadModel("House"), "House_민가", W(-16.5f, 0.02f, 7f), 90f, HouseCol);
        SP(LoadModel("House"), "House_민가", W(16.5f, 0.02f, 7.5f), -90f, HouseCol);
        SP(SM("Hut"), "Hut_헛간", W(-15.5f, 0.02f, -9f), 70f, HutCol);
        SP(SM("Hut"), "Hut_헛간", W(15.5f, 0.02f, -11f), -100f, HutCol);

        // 허물어진 돌담 (둘레) · 울타리 (뒤)
        Row(SM("RuinWall"), "RuinWall_돌담", new Vector3(-22, 0, -20.5f), new Vector3(22, 0, -20.5f), 4f, ColRuin, p => Mathf.Abs(p.x) < 3f || Mathf.Abs(p.x - 12f) < 2f, 4f);
        Row(SM("RuinWall"), "RuinWall_돌담", new Vector3(-22.5f, 0, -20), new Vector3(-22.5f, 0, 20), 4f, ColRuin, p => Mathf.Abs(p.z + 2f) < 2f, 4f);
        Row(SM("RuinWall"), "RuinWall_돌담", new Vector3(22.5f, 0, -20), new Vector3(22.5f, 0, 20), 4f, ColRuin, p => Mathf.Abs(p.z - 10f) < 2f, 4f);
        Row(SM("Fence"), "Fence_울타리", new Vector3(-22, 0, 20.5f), new Vector3(22, 0, 20.5f), 4f, ColFence, p => Mathf.Abs(p.x) < 2f, 6f);
        foreach (var p in new[] { new Vector3(-2.5f, 0, -21.5f), new Vector3(10.5f, 0, -21f), new Vector3(-23f, 0, -4f), new Vector3(23f, 0, 11f) })
            SP(SM("Rubble"), "Rubble_돌무더기", W(p.x, 0, p.z), Rnd(0, 360), B(0, 0.25f, 0, 1.6f, 0.5f, 1.6f));

        // 마당: 탁자·수레·술통·항아리·우물·상자·깃발
        foreach (var t in new[] { new Vector4(-6, 0, -5, 10), new Vector4(6.5f, 0, -6.5f, -15), new Vector4(9, 0, 2.2f, 80), new Vector4(-8.5f, 0, 2.5f, 95), new Vector4(5, 0, -12, 30) })
            SP(SM("TableBench"), "TableBench_탁자", W(t.x, 0.02f, t.z), t.w, B(0, 0.42f, 0, 1.9f, 0.85f, 2.0f));
        SP(SM("Cart"), "Cart_수레", W(-11f, 0.02f, -13f), 35f, B(0, 0.75f, 0, 1.8f, 1.5f, 2.6f));
        SP(SM("Cart"), "Cart_수레", W(13f, 0.02f, -2.5f), -70f, B(0, 0.75f, 0, 1.8f, 1.5f, 2.6f));
        foreach (var p in new[] { new Vector3(-8.3f, 0, 5.6f), new Vector3(-7.5f, 0, 5.9f), new Vector3(8.2f, 0, 5.8f), new Vector3(12f, 0, -6.5f), new Vector3(-12.6f, 0, -6f) })
            SP(SM("Barrel"), "Barrel_술통", W(p.x, 0.02f, p.z), Rnd(0, 360), B(0, 0.45f, 0, 0.75f, 0.9f, 0.75f));
        foreach (var p in new[] { new Vector3(7.4f, 0, 6.2f), new Vector3(-9.2f, 0, 5.2f), new Vector3(-13.8f, 0, -4.4f), new Vector3(13.6f, 0, 2.2f) })
            SP(SM("Jar"), "Jar_항아리", W(p.x, 0.02f, p.z), Rnd(0, 360), B(0, 0.42f, 0, 0.7f, 0.85f, 0.7f));
        SP(LoadModel("Well"), "Well_우물", W(-6f, 0.02f, -13.5f), 0f, B(0, 0.4f, 0, 2.4f, 0.8f, 2.4f), B(-1.1f, 1.1f, 0, 0.2f, 2.2f, 0.2f), B(1.1f, 1.1f, 0, 0.2f, 2.2f, 0.2f));
        PlaceCrate(cur, LoadModel("Crate"), null, W(14.5f, 0.02f, 13.5f), 2);
        PlaceCrate(cur, LoadModel("Crate"), null, W(13.2f, 0.02f, 13.8f), 1);
        PlaceCrate(cur, LoadModel("Crate"), null, W(-14f, 0.02f, 14f), 1);
        foreach (var p in new[] { new Vector3(-4f, 0, -18f), new Vector3(4f, 0, -18f), new Vector3(-12f, 0, 13f) })
            SP(SM("BannerPole"), "Banner_깃발", W(p.x, 0.02f, p.z), Rnd(-30, 30), ColPole);

        // 나무 (담 안 구석 몇 그루 + 담 밖 숲)
        foreach (var p in new[] { new Vector3(-18.5f, 0, -16), new Vector3(18.5f, 0, 16.5f), new Vector3(-19, 0, 16.5f), new Vector3(19, 0, -17) })
            SP(SM("TreeLeafy"), "Tree_나무", W(p.x, 0.02f, p.z), Rnd(0, 360), Vector3.one * Rnd(0.9f, 1.2f), B(0, 1.7f, 0, 0.5f, 3.4f, 0.5f));
        for (int k = 0; k < 46; k++)
        {
            float a = k / 46f * Mathf.PI * 2f, r = Rnd(27f, 55f);
            var p = W(Mathf.Cos(a) * r, 0.02f, Mathf.Sin(a) * r * 0.9f);
            if (srng.NextDouble() < 0.5) SP(SM("TreeLeafy"), "Tree_숲", p, Rnd(0, 360), Vector3.one * Rnd(1f, 1.6f));
            else SP(LoadModel("TreePine"), "Pine_숲", p, Rnd(0, 360), Vector3.one * Rnd(1.1f, 1.8f));
        }
        PeakRing(12, 120f, 190f, 1.2f, 2.2f);
        return map;
    }

    // ------------------------------------------------------------------ 2 출렁다리 계곡
    static StageMap Stage2(Transform parent)
    {
        var map = BeginMap(parent, 2, "출렁다리계곡", 72f, 60f, new Vector3(-8f, 0.05f, -25f), 15f);
        map.areaMax.y = O.z + 25.5f;
        Mood(map, new Vector3(34f, -60f, 0), new Color(0.92f, 0.94f, 0.98f), 0.9f,
              new Color(0.60f, 0.65f, 0.70f), new Color(0.52f, 0.55f, 0.55f), new Color(0.26f, 0.28f, 0.26f),
              new Color(0.74f, 0.77f, 0.80f), 22f, 125f, new Color(0.58f, 0.63f, 0.68f), new Color(0.45f, 0.48f, 0.5f), 1.0f, 0.9f);

        // 남쪽 둑 · 계곡 · 북쪽 둑 · 축대 위 고원
        SlabTop("SouthBank_Rock", "Rock", -90, 90, -90, -5, 0f, 12f, walk: false);
        SlabTop("SouthBank_풀", "Grass", -90, 90, -90, -5.7f, 0.03f, 0.08f);
        SlabTop("NorthBank_Rock", "Rock", -90, 90, 5, 16, 0f, 12f, walk: false);
        SlabTop("NorthBank_풀", "Grass", -90, 90, 5.7f, 16, 0.03f, 0.08f);
        SlabTop("Plateau_Rock", "Rock", -90, 90, 16, 90, 4f, 16f, walk: false);
        SlabTop("Plateau_흙", "Dirt", -90, 90, 16.4f, 90, 4.03f, 0.08f);
        SlabTop("RiverBed_물길", "Rock", -90, 90, -5, 5, -4f, 6f, walk: false);
        Water(-90, 90, -5, 5, -3.2f);
        // 여울로 내려가는 비탈 (적이 다리 말고도 건너온다)
        Ramp("Ford_SW", "Rock", new Vector3(-28, 0, -5.2f), new Vector3(-28, -4, 3.2f), 5f);
        Ramp("Ford_NW", "Rock", new Vector3(-20, 0, 5.2f), new Vector3(-20, -4, -3.2f), 5f);
        Ramp("Ford_SE", "Rock", new Vector3(26, 0, -5.2f), new Vector3(26, -4, 3.2f), 5f);
        Ramp("Ford_NE", "Rock", new Vector3(32, 0, 5.2f), new Vector3(32, -4, -3.2f), 5f);
        Bridge(new Vector3(0, 0, -6.2f), new Vector3(0, 0, 6.2f), true);
        foreach (var p in new[] { new Vector3(-2.6f, 0, -7.5f), new Vector3(2.6f, 0, -7.5f) })
            SP(SM("BannerPole"), "Banner_깃발", W(p.x, 0.03f, p.z), 0f, ColPole);
        Row(SM("Fence"), "Fence_울타리", new Vector3(-10, 0, -6.4f), new Vector3(-2, 0, -6.4f), 4f, ColFence, null, 5f);
        Row(SM("Fence"), "Fence_울타리", new Vector3(2, 0, -6.4f), new Vector3(10, 0, -6.4f), 4f, ColFence, null, 5f);

        // 고원으로: 돌계단 + 흙 비탈
        Stairs("Stairs_돌계단", "Stone", 12f, 6f, 8f, 16.2f, 0f, 4f);
        Ramp("Slope_비탈", "Dirt", new Vector3(-26, 0.03f, 6f), new Vector3(-26, 4.03f, 16.6f), 6f, walk: false);

        // 목책 관문 · 망루
        Row(SM("Palisade"), "Palisade_목책", new Vector3(-36, 4, 27), new Vector3(36, 4, 27), 4f, ColPalisade, p => Mathf.Abs(p.x - 12f) < 3f, 2f);
        PlaceGate(cur, LoadModel("Gate"), null, W(12f, 4.03f, 27f));
        SP(SM("Watchtower"), "Watchtower_망루", W(4.5f, 4.03f, 30f), 180f, WatchtowerCol);
        SP(SM("Watchtower"), "Watchtower_망루", W(19.5f, 4.03f, 30f), 180f, WatchtowerCol);
        SP(SM("Watchtower"), "Watchtower_망루", W(-24f, 4.03f, 31f), 180f, WatchtowerCol);
        foreach (var p in new[] { new Vector3(-14, 4, 22.5f), new Vector3(-6, 4, 23), new Vector3(26, 4, 22.5f), new Vector3(32, 4, 23.5f) })
            SP(SM("Cheval"), "Cheval_거마", W(p.x, 4.03f, p.z), Rnd(-10, 10), B(0, 0.6f, 0, 2.6f, 1.2f, 1.6f));
        foreach (var p in new[] { new Vector3(8.5f, 4, 25.5f), new Vector3(15.5f, 4, 25.5f), new Vector3(-30, 4, 25.5f) })
            SP(SM("BannerPole"), "Banner_깃발", W(p.x, 4.03f, p.z), 0f, ColPole);
        foreach (var p in new[] { new Vector3(9f, 4, 23.5f), new Vector3(15f, 4, 23.5f) })
            Fire(SM("StandTorch"), "Torch_횃불", W(p.x, 4.03f, p.z), true, B(0, 1.1f, 0, 0.3f, 2.2f, 0.3f));
        PlaceCrate(cur, LoadModel("Crate"), null, W(-4f, 4.03f, 24.5f), 2);
        SP(SM("Barrel"), "Barrel_술통", W(-2.6f, 4.03f, 24.8f), 0f, B(0, 0.45f, 0, 0.75f, 0.9f, 0.75f));

        // 소나무 숲 · 바위 · 벼랑
        var pine = LoadModel("TreePine");
        for (int k = 0; k < 40; k++)
        {
            float x = Rnd(-34f, 34f), z = Rnd(-31f, -10f);
            if (Mathf.Abs(x) < 6f && z > -16f) continue;
            if (Mathf.Abs(x + 8f) < 4f && Mathf.Abs(z + 25f) < 4f) continue;
            if (srng.NextDouble() < 0.55) continue;
            SP(pine, "Pine_소나무", W(x, 0.03f, z), Rnd(0, 360), Vector3.one * Rnd(1.0f, 1.7f), B(0, 2.5f, 0, 0.5f, 5f, 0.5f));
        }
        for (int k = 0; k < 30; k++)
        {
            float a = k / 30f * Mathf.PI * 2f, r = Rnd(40f, 62f);
            SP(pine, "Pine_숲", W(Mathf.Cos(a) * r, Mathf.Sin(a) > 0.3f ? 4.03f : 0.03f, Mathf.Sin(a) * r), Rnd(0, 360), Vector3.one * Rnd(1.3f, 2.2f));
        }
        foreach (var p in new[] { new Vector3(-12, 0, -6.4f), new Vector3(10, 0, -6.5f), new Vector3(-6, 0, 6.5f), new Vector3(22, 0, 7f) })
            SP(SM("PineCliff"), "PineCliff_벼랑솔", W(p.x, 0.03f, p.z), Rnd(0, 360), B(0, 1.5f, 0, 0.5f, 3f, 0.5f));
        var rock = LoadModel("Rock");
        foreach (var p in new[] { new Vector3(-30, 0, -14), new Vector3(24, 0, -20), new Vector3(-18, 0, 11), new Vector3(30, 0, 12) })
            RockProp(cur, rock, "Rock_바위", W(p.x, 0, p.z), new Vector3(Rnd(2f, 3.5f), Rnd(1.2f, 2f), Rnd(2f, 3f)));
        Crag(SM("CliffA"), "Cliff_벼랑", W(-44, -2, -12), 20f, new Vector3(1.6f, 1.2f, 2.2f));
        Crag(SM("CliffB"), "Cliff_벼랑", W(45, -2, -16), -30f, new Vector3(1.6f, 1.3f, 2.0f));
        Crag(SM("CliffC"), "Cliff_벼랑", W(-46, 2, 22), 60f, new Vector3(1.8f, 1.4f, 1.6f));
        Crag(SM("CliffB"), "Cliff_벼랑", W(46, 2, 24), 160f, new Vector3(1.8f, 1.5f, 1.8f));
        Crag(SM("CliffA"), "Cliff_벼랑", W(-10, 2, 48), 0f, new Vector3(3f, 1.6f, 1.5f), collide: false);
        Crag(SM("CliffC"), "Cliff_벼랑", W(24, 2, 52), 0f, new Vector3(3f, 1.9f, 1.5f), collide: false);
        PeakRing(12, 110f, 180f, 1.4f, 2.6f);
        return map;
    }

    // ------------------------------------------------------------------ 3 녹림 산채
    static StageMap Stage3(Transform parent)
    {
        var map = BeginMap(parent, 3, "녹림산채", 82f, 82f, new Vector3(0, 0.05f, -35f), 0f);
        Mood(map, new Vector3(36f, -40f, 0), new Color(0.9f, 0.9f, 0.92f), 0.85f,
              new Color(0.56f, 0.6f, 0.65f), new Color(0.48f, 0.48f, 0.47f), new Color(0.24f, 0.23f, 0.22f),
              new Color(0.68f, 0.70f, 0.72f), 26f, 150f, new Color(0.55f, 0.58f, 0.62f), new Color(0.42f, 0.43f, 0.44f), 0.95f, 1.0f);

        // 세 단 (아래 마당 0m · 가운데 단 3m · 윗단 6m)
        SlabTop("Lower_Rock", "Rock", -90, 90, -90, -8, 0f, 10f, walk: false);
        SlabTop("Lower_흙", "Dirt", -90, 90, -90, -8.2f, 0.03f, 0.08f);
        SlabTop("Mid_축대", "Stone", -90, 90, -8, 14, 3f, 13f, walk: false);
        SlabTop("Mid_흙", "Dirt", -90, 90, -7.8f, 14, 3.03f, 0.08f);
        SlabTop("Upper_축대", "Stone", -90, 90, 14, 90, 6f, 16f, walk: false);
        SlabTop("Upper_막돌", "Cobble", -90, 90, 14.2f, 90, 6.03f, 0.08f);
        Stairs("Stairs_큰계단", "Stone_Light", 0f, 8f, -14f, -7.8f, 0f, 3f);
        Stairs("Stairs_윗계단", "Stone_Light", -10f, 6f, 8f, 14.2f, 3f, 6f);
        Ramp("Ramp_동쪽비탈", "Dirt", new Vector3(30, 0.03f, -21f), new Vector3(30, 3.03f, -7.6f), 6f);
        Ramp("Ramp_윗비탈", "Dirt", new Vector3(27, 3.03f, 1.5f), new Vector3(27, 6.03f, 14.6f), 6f);

        // 단 끝 목책 (계단·비탈 자리는 비운다)
        Row(SM("Palisade"), "Palisade_목책", new Vector3(-40, 3, -7.4f), new Vector3(40, 3, -7.4f), 4f, ColPalisade, p => Mathf.Abs(p.x) < 5f || Mathf.Abs(p.x - 30f) < 4f, 2f);
        Row(SM("Palisade"), "Palisade_목책", new Vector3(-40, 6, 14.6f), new Vector3(40, 6, 14.6f), 4f, ColPalisade, p => Mathf.Abs(p.x + 10f) < 4f || Mathf.Abs(p.x - 27f) < 4f, 2f);

        // 집 · 망대
        SP(SM("Lodge"), "Lodge_산채집", W(-26f, 3.03f, 3f), 90f, LodgeCol);
        SP(SM("Hut"), "Hut_판잣집", W(23f, 3.03f, 3f), -90f, HutCol);
        SP(SM("Hut"), "Hut_판잣집", W(14f, 3.03f, 8f), 180f, HutCol);
        SP(SM("Lodge"), "Lodge_산채집", W(16f, 6.03f, 30f), 180f, LodgeCol);
        SP(SM("Lodge"), "Lodge_산채집", W(-20f, 6.03f, 31f), 180f, LodgeCol);
        SP(SM("Lodge"), "Lodge_산채집", W(-2f, 6.03f, 35f), 180f, LodgeCol);
        SP(SM("Hut"), "Hut_판잣집", W(-28f, 0.03f, -30f), 45f, HutCol);
        SP(SM("Hut"), "Hut_판잣집", W(27f, 0.03f, -32f), -60f, HutCol);
        SP(SM("StoneTower"), "StoneTower_돌망대", W(33f, 0.03f, -12.5f), 0f, StoneTowerCol);
        SP(SM("StoneTower"), "StoneTower_돌망대", W(-34f, 6.03f, 19f), 0f, StoneTowerCol);
        SP(SM("StoneTower"), "StoneTower_돌망대", W(32f, 6.03f, 26f), 0f, StoneTowerCol);
        SP(SM("Watchtower"), "Watchtower_망루", W(-33f, 0.03f, -14f), 0f, WatchtowerCol);

        // 화로 · 깃발 · 거마 · 짐
        foreach (var p in new[] { new Vector3(-5.5f, 0, -16), new Vector3(5.5f, 0, -16), new Vector3(-14, 6, 16.5f), new Vector3(-6, 6, 16.5f), new Vector3(4, 3, -5), new Vector3(-16, 3, 10), new Vector3(10, 6, 24), new Vector3(-12, 0, -26) })
            Fire(SM("Brazier"), "Brazier_화로", W(p.x, p.y + 0.03f, p.z), true, B(0, 0.7f, 0, 1.1f, 1.4f, 1.1f));
        foreach (var p in new[] { new Vector3(-4.6f, 3, -6.6f), new Vector3(4.6f, 3, -6.6f), new Vector3(-13.6f, 6, 15.2f), new Vector3(-6.4f, 6, 15.2f), new Vector3(20, 6, 20), new Vector3(-30, 0, -20), new Vector3(16, 0, -24) })
            SP(SM("BannerPole"), "Banner_깃발", W(p.x, p.y + 0.03f, p.z), Rnd(-20, 20), ColPole);
        foreach (var p in new[] { new Vector3(-18, 0, -18), new Vector3(-10, 0, -20), new Vector3(12, 0, -18), new Vector3(20, 0, -14), new Vector3(-22, 3, -2), new Vector3(8, 3, 2) })
            SP(SM("Cheval"), "Cheval_거마", W(p.x, p.y + 0.03f, p.z), Rnd(-25, 25), B(0, 0.6f, 0, 2.6f, 1.2f, 1.6f));
        foreach (var p in new[] { new Vector3(-21, 3, -3), new Vector3(19, 3, 9.5f), new Vector3(10, 6, 34), new Vector3(-31, 0, -26) })
        {
            PlaceCrate(cur, LoadModel("Crate"), null, W(p.x, p.y + 0.03f, p.z), 2);
            SP(SM("Barrel"), "Barrel_술통", W(p.x + 1.4f, p.y + 0.03f, p.z + 0.4f), 0f, B(0, 0.45f, 0, 0.75f, 0.9f, 0.75f));
        }
        var rack = LoadModel("WeaponRack");
        SP(rack, "WeaponRack_병기대", W(-8f, 3.03f, 12f), 0f, B(0, 0.8f, 0, 2.4f, 1.6f, 0.45f));
        SP(rack, "WeaponRack_병기대", W(6f, 6.03f, 22f), 180f, B(0, 0.8f, 0, 2.4f, 1.6f, 0.45f));
        foreach (var p in new[] { new Vector3(-24, 0, -10), new Vector3(36, 3, 10), new Vector3(-36, 6, 38) })
            SP(SM("Rubble"), "Rubble_돌무더기", W(p.x, p.y + 0.03f, p.z), Rnd(0, 360), B(0, 0.25f, 0, 1.6f, 0.5f, 1.6f));

        // 양옆 · 뒤 벼랑
        Crag(SM("CliffA"), "Cliff_벼랑", W(-48, -2, -20), 10f, new Vector3(1.8f, 1.4f, 2.6f));
        Crag(SM("CliffC"), "Cliff_벼랑", W(-50, 3, 16), 80f, new Vector3(2.2f, 1.5f, 2.2f));
        Crag(SM("CliffB"), "Cliff_벼랑", W(48, -2, -22), -20f, new Vector3(1.8f, 1.4f, 2.4f));
        Crag(SM("CliffA"), "Cliff_벼랑", W(50, 3, 18), 200f, new Vector3(2.2f, 1.6f, 2.2f));
        Crag(SM("CliffB"), "Cliff_벼랑", W(-22, 4, 52), 0f, new Vector3(3f, 1.8f, 1.6f), collide: false);
        Crag(SM("CliffC"), "Cliff_벼랑", W(18, 4, 54), 40f, new Vector3(3f, 2f, 1.6f), collide: false);
        var pine = LoadModel("TreePine");
        for (int k = 0; k < 24; k++)
        {
            float a = k / 24f * Mathf.PI * 2f, r = Rnd(46f, 66f);
            SP(pine, "Pine_숲", W(Mathf.Cos(a) * r, Mathf.Sin(a) * r > 14 ? 6f : Mathf.Sin(a) * r > -8 ? 3f : 0f, Mathf.Sin(a) * r), Rnd(0, 360), Vector3.one * Rnd(1.3f, 2.2f));
        }
        PeakRing(12, 120f, 190f, 1.5f, 2.8f);
        return map;
    }

    // ------------------------------------------------------------------ 4 흑암 관문
    static StageMap Stage4(Transform parent)
    {
        var map = BeginMap(parent, 4, "흑암관문", 92f, 84f, new Vector3(0, 0.05f, -38f), 0f);
        map.areaMax.y = O.z + 36f;
        map.fallY = -14f;
        Mood(map, new Vector3(30f, -20f, 0), new Color(0.68f, 0.72f, 0.82f), 0.6f,
              new Color(0.34f, 0.37f, 0.44f), new Color(0.30f, 0.30f, 0.32f), new Color(0.15f, 0.14f, 0.14f),
              new Color(0.30f, 0.32f, 0.36f), 20f, 125f, new Color(0.28f, 0.3f, 0.36f), new Color(0.2f, 0.2f, 0.22f), 0.55f, 1.3f);

        // 남쪽 고원 · (벼랑) · 관문 앞마당
        SlabTop("South_Rock", "Rock", -90, 90, -90, -10, 0f, 40f, walk: false);
        SlabTop("South_흙", "Dirt", -90, 90, -90, -10.6f, 0.03f, 0.08f);
        SlabTop("Court_Rock", "Rock", -90, 90, 6, 90, 0f, 40f, walk: false);
        SlabTop("Court_막돌", "Cobble", -90, 90, 6.6f, 90, 0.03f, 0.08f);
        CloudSea(-34f, new Color(0.2f, 0.21f, 0.24f));
        Bridge(new Vector3(0, 0, -11.2f), new Vector3(0, 0, 7.2f), false);
        Bridge(new Vector3(-30, 0, -11.5f), new Vector3(-30, 0, 7.5f), true);
        Bridge(new Vector3(30, 0, -11.5f), new Vector3(30, 0, 7.5f), true);

        // 성벽 · 관문 · 망루 · 비계
        SP(SM("FortGate"), "FortGate_관문", W(0, 0.03f, 40f), 180f, B(0, 5.6f, 0, 16f, 11.2f, 5f));
        foreach (float sx in new[] { -1f, 1f })
        {
            SP(SM("FortTower"), "FortTower_성루", W(sx * 12.5f, 0.03f, 40.5f), 180f, FortTowerCol);
            for (int k = 0; k < 4; k++)
                SP(SM("FortWall"), "FortWall_성벽", W(sx * (21.5f + 10f * k), 0.03f, 40.5f), 180f, ColFortWall);
            SP(SM("FortTower"), "FortTower_성루", W(sx * 46.5f, 0.03f, 40.5f), 180f, FortTowerCol);
            SP(SM("Scaffold"), "Scaffold_비계", W(sx * 28f, 0.03f, 36.8f), 180f, ScaffoldCol);
            Fire(SM("Brazier"), "Brazier_화로", W(sx * 6.5f, 0.03f, 35.5f), true, B(0, 0.7f, 0, 1.1f, 1.4f, 1.1f));
            SP(SM("BannerPole"), "Banner_깃발", W(sx * 9f, 0.03f, 36.5f), 0f, ColPole);
        }
        foreach (float z in new[] { -40f, -31f, -22f, -14f, 11f, 18f, 25f, 32f })
            foreach (float sx in new[] { -1f, 1f })
                Fire(SM("StandTorch"), "Torch_횃불", W(sx * 4.2f, 0.03f, z), z > 0 ? sx > 0 : sx < 0, B(0, 1.1f, 0, 0.3f, 2.2f, 0.3f));

        // 고원 양옆 목책·거마·깃발
        Row(SM("Palisade"), "Palisade_목책", new Vector3(-44, 0, -20), new Vector3(-20, 0, -14), 4f, ColPalisade, null, 3f);
        Row(SM("Palisade"), "Palisade_목책", new Vector3(20, 0, -14), new Vector3(44, 0, -20), 4f, ColPalisade, null, 3f);
        foreach (var p in new[] { new Vector3(-12, 0, -26), new Vector3(12, 0, -26), new Vector3(-20, 0, 16), new Vector3(20, 0, 16), new Vector3(-34, 0, 24), new Vector3(34, 0, 24) })
            SP(SM("Cheval"), "Cheval_거마", W(p.x, 0.03f, p.z), Rnd(-25, 25), B(0, 0.6f, 0, 2.6f, 1.2f, 1.6f));
        foreach (var p in new[] { new Vector3(-26, 0, -34), new Vector3(26, 0, -34), new Vector3(-36, 0, -12.5f), new Vector3(36, 0, -12.5f) })
            SP(SM("BannerPole"), "Banner_깃발", W(p.x, 0.03f, p.z), Rnd(-20, 20), ColPole);
        foreach (var p in new[] { new Vector3(-16, 0, 28), new Vector3(18, 0, 30) })
        {
            PlaceCrate(cur, LoadModel("Crate"), null, W(p.x, 0.03f, p.z), 2);
            SP(SM("Barrel"), "Barrel_술통", W(p.x + 1.4f, 0.03f, p.z), 0f, B(0, 0.45f, 0, 0.75f, 0.9f, 0.75f));
        }

        // 양옆 검은 벼랑 + 벼랑 소나무
        foreach (float sx in new[] { -1f, 1f })
        {
            Crag(SM("CliffA"), "Cliff_벼랑", W(sx * 52f, -4, -30), sx * 20f, new Vector3(2f, 1.8f, 2.6f));
            Crag(SM("CliffB"), "Cliff_벼랑", W(sx * 54f, -4, 0), sx * 70f, new Vector3(2f, 2.2f, 2.2f));
            Crag(SM("CliffC"), "Cliff_벼랑", W(sx * 52f, -4, 26), sx * 140f, new Vector3(2.4f, 1.9f, 2.4f));
            Crag(SM("CliffA"), "Cliff_벼랑", W(sx * 30f, -6, 62), 0f, new Vector3(3f, 2.4f, 2f), collide: false);
            Crag(SM("CliffB"), "Cliff_벼랑", W(sx * 26f, -40, -2), sx * 90f, new Vector3(1.6f, 1.3f, 1.2f), collide: false);
            SP(SM("PineCliff"), "PineCliff_벼랑솔", W(sx * 14f, 0.03f, -10.8f), Rnd(0, 360), B(0, 1.5f, 0, 0.5f, 3f, 0.5f));
            SP(SM("PineCliff"), "PineCliff_벼랑솔", W(sx * 40f, 0.03f, 7f), Rnd(0, 360), B(0, 1.5f, 0, 0.5f, 3f, 0.5f));
        }
        Crag(SM("CliffC"), "Cliff_벼랑", W(0, -6, 70), 0f, new Vector3(3.4f, 2.6f, 2f), collide: false);
        PeakRing(12, 110f, 170f, 1.6f, 2.8f, -30f);
        return map;
    }

    // ------------------------------------------------------------------ 5 쇠사슬 잔도
    static StageMap Stage5(Transform parent)
    {
        var map = BeginMap(parent, 5, "쇠사슬잔도", 112f, 104f, Vector3.zero, 0f);
        map.fallY = -12f;
        map.navBounds = new Bounds(O + new Vector3(0, 4f, 0), new Vector3(120f, 40f, 112f));
        Mood(map, new Vector3(28f, 15f, 0), new Color(0.72f, 0.74f, 0.82f), 0.62f,
              new Color(0.36f, 0.38f, 0.44f), new Color(0.32f, 0.32f, 0.34f), new Color(0.16f, 0.15f, 0.15f),
              new Color(0.40f, 0.42f, 0.46f), 18f, 125f, new Color(0.3f, 0.32f, 0.38f), new Color(0.25f, 0.25f, 0.27f), 0.6f, 1.2f);
        CloudSea(-20f, new Color(0.38f, 0.40f, 0.44f));

        // 돌기둥 섬 (x, z, 윗면 반지름)
        var isles = new[] { new Vector3(-38, 0, -36), new Vector3(-6, 0, -34), new Vector3(24, 0, -28), new Vector3(-30, 0, -6), new Vector3(2, 0, -4), new Vector3(34, 0, 2) };
        var radius = new[] { 11f, 9f, 10f, 10f, 12f, 9f };
        var mesa = SM("Mesa");
        for (int i = 0; i < isles.Length; i++)
        {
            float s = radius[i] / 12.5f;
            Crag(mesa, "Mesa_돌기둥섬", W(isles[i].x, 0, isles[i].z), Rnd(0, 360), new Vector3(s, 1f, s), true, true);
        }
        // 끝: 요새 단
        SlabTop("Fort_Rock", "Rock", -48, 48, 24, 64, 0f, 45f, walk: false);
        SlabTop("Fort_박석", "Paving", -48, 48, 24.6f, 64, 0.03f, 0.08f);
        // 다리: 섬 사이 + 섬에서 요새 단
        void Link(int a, int b)
        {
            Vector3 pa = isles[a], pb = isles[b];
            Vector3 d = (pb - pa).normalized;
            Bridge(pa + d * radius[a] * 0.66f, pb - d * radius[b] * 0.66f, true);
        }
        Link(0, 1); Link(1, 2); Link(0, 3); Link(1, 4); Link(2, 5); Link(3, 4); Link(4, 5);
        foreach (int i in new[] { 3, 4, 5 })
            Bridge(new Vector3(isles[i].x, 0, isles[i].z + radius[i] * 0.66f), new Vector3(isles[i].x, 0, 25.4f), true);
        map.spawn.position = W(isles[0].x, 0.05f, isles[0].z);
        map.spawn.rotation = Quaternion.LookRotation((isles[4] - isles[0]).normalized);

        // 섬마다 횃불 · 깃발 · 짐, 가운데 섬엔 망루
        for (int i = 0; i < isles.Length; i++)
        {
            Vector3 c = isles[i];
            float a = Rnd(0, Mathf.PI * 2);
            Fire(SM("StandTorch"), "Torch_횃불", W(c.x + Mathf.Cos(a) * radius[i] * 0.55f, 0.02f, c.z + Mathf.Sin(a) * radius[i] * 0.55f), i % 2 == 0, B(0, 1.1f, 0, 0.3f, 2.2f, 0.3f));
            Fire(SM("StandTorch"), "Torch_횃불", W(c.x - Mathf.Cos(a) * radius[i] * 0.55f, 0.02f, c.z - Mathf.Sin(a) * radius[i] * 0.55f), false, B(0, 1.1f, 0, 0.3f, 2.2f, 0.3f));
            SP(SM("BannerPole"), "Banner_깃발", W(c.x + Mathf.Sin(a) * radius[i] * 0.5f, 0.02f, c.z - Mathf.Cos(a) * radius[i] * 0.5f), Rnd(0, 360), ColPole);
            if (i == 1 || i == 3) SP(SM("Rubble"), "Rubble_돌무더기", W(c.x - Mathf.Sin(a) * 3f, 0.02f, c.z + Mathf.Cos(a) * 3f), Rnd(0, 360), B(0, 0.25f, 0, 1.6f, 0.5f, 1.6f));
        }
        SP(SM("Watchtower"), "Watchtower_망루", W(isles[4].x + 5f, 0.02f, isles[4].z + 3f), 200f, WatchtowerCol);
        SP(SM("Scaffold"), "Scaffold_비계", W(isles[2].x - 3f, 0.02f, isles[2].z + 2f), 30f, ScaffoldCol);

        // 요새
        SP(SM("FortGate"), "FortGate_관문", W(0, 0.03f, 58f), 180f, B(0, 5.6f, 0, 16f, 11.2f, 5f));
        foreach (float sx in new[] { -1f, 1f })
        {
            SP(SM("FortTower"), "FortTower_성루", W(sx * 12.5f, 0.03f, 58.5f), 180f, FortTowerCol);
            for (int k = 0; k < 3; k++) SP(SM("FortWall"), "FortWall_성벽", W(sx * (21.5f + 10f * k), 0.03f, 58.5f), 180f, ColFortWall);
            SP(SM("FortTower"), "FortTower_성루", W(sx * 46.5f, 0.03f, 58.5f), 180f, FortTowerCol);
            SP(SM("Scaffold"), "Scaffold_비계", W(sx * 26f, 0.03f, 54.8f), 180f, ScaffoldCol);
            for (int k = 0; k < 3; k++)
                Fire(SM("StandTorch"), "Torch_횃불", W(sx * (6f + 12f * k), 0.03f, 30f), k == 0, B(0, 1.1f, 0, 0.3f, 2.2f, 0.3f));
            Fire(SM("Brazier"), "Brazier_화로", W(sx * 6.5f, 0.03f, 53.5f), true, B(0, 0.7f, 0, 1.1f, 1.4f, 1.1f));
        }
        Row(SM("Palisade"), "Palisade_목책", new Vector3(-48, 0, 26), new Vector3(-36, 0, 26), 4f, ColPalisade, null, 3f);
        Row(SM("Palisade"), "Palisade_목책", new Vector3(40, 0, 26), new Vector3(48, 0, 26), 4f, ColPalisade, null, 3f);

        // 쇠사슬 (섬에서 먼 바위로) · 아래로 꺼진 돌기둥들 · 먼 봉우리
        ChainSpan(new Vector3(-48, 0.3f, -38), new Vector3(-82, 26, -52));
        ChainSpan(new Vector3(14, 0.3f, -4), new Vector3(46, 22, -40));
        ChainSpan(new Vector3(44, 0.3f, 4), new Vector3(84, 30, 8));
        ChainSpan(new Vector3(-40, 0.3f, -6), new Vector3(-84, 24, 14));
        ChainSpan(new Vector3(-48, 9f, 50), new Vector3(-80, 34, 40));
        for (int k = 0; k < 14; k++)
        {
            float a = k / 14f * Mathf.PI * 2f, r = Rnd(64f, 100f);
            float s = Rnd(0.6f, 1.2f);
            Crag(mesa, "Mesa_먼돌기둥", W(Mathf.Cos(a) * r, Rnd(-14f, 10f), Mathf.Sin(a) * r), Rnd(0, 360), new Vector3(s, 1f, s), false);
        }
        PeakRing(10, 130f, 200f, 1.8f, 3.2f, -25f);
        return map;
    }

    // ------------------------------------------------------------------ 6 천마 본전
    static StageMap Stage6(Transform parent)
    {
        var map = BeginMap(parent, 6, "천마본전", 118f, 112f, new Vector3(0, 0.05f, -50f), 0f);
        map.fallY = -14f;
        Mood(map, new Vector3(14f, -150f, 0), new Color(1f, 0.55f, 0.42f), 0.75f,
              new Color(0.40f, 0.33f, 0.36f), new Color(0.34f, 0.28f, 0.28f), new Color(0.15f, 0.12f, 0.12f),
              new Color(0.36f, 0.30f, 0.32f), 24f, 170f, new Color(0.55f, 0.28f, 0.26f), new Color(0.22f, 0.2f, 0.22f), 0.75f, 1.6f);
        CloudSea(-22f, new Color(0.34f, 0.30f, 0.33f));

        // 광장 · 본전 단 · 계단
        SlabTop("Plaza_Rock", "Stone_Dark", -60, 60, -58, 30, 0f, 30f, walk: false);
        SlabTop("Plaza_박석", "Paving", -60, 60, -58, 30, 0.03f, 0.08f);
        SlabTop("Dais_단", "Stone_Dark", -34, 34, 30, 54, 3f, 33f, walk: false);
        SlabTop("Dais_박석", "Paving", -34, 34, 30, 54, 3.03f, 0.08f);
        SlabTop("BackRock", "Rock", -60, 60, 54, 80, 6f, 40f, walk: false);
        Stairs("Stairs_큰계단", "Stone_Light", 0f, 18f, 24f, 30.1f, 0f, 3f);
        Stairs("Stairs_옆계단", "Stone_Light", -27f, 5f, 24f, 30.1f, 0f, 3f);
        Stairs("Stairs_옆계단", "Stone_Light", 27f, 5f, 24f, 30.1f, 0f, 3f);

        // 의식진
        var ritualTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArchTexDir}/Ritual.png");
        var rm = new Material(Shader.Find("Legacy Shaders/Transparent/Diffuse")) { mainTexture = ritualTex, color = Color.white };
        string rp = $"{StageMatDir}/Ritual.mat";
        AssetDatabase.DeleteAsset(rp);
        AssetDatabase.CreateAsset(rm, rp);
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = "Ritual_의식진";
        q.transform.SetParent(cur);
        q.transform.SetPositionAndRotation(W(0, 0.09f, -8f), Quaternion.Euler(90f, 0f, 0f));
        q.transform.localScale = new Vector3(38f, 38f, 1f);
        Object.DestroyImmediate(q.GetComponent<Collider>());
        q.GetComponent<Renderer>().sharedMaterial = rm;
        q.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // 본전 (어두운 회벽) · 모서리 성루
        var hall = SP(LoadModel("Hall"), "Hall_천마본전", W(0, 3.03f, 43f), 180f,
                      B(0, 3.25f, 0, 22f, 6.5f, 11f), B(0, 7.7f, 0, 24.4f, 1.4f, 13.4f), B(0, 9.6f, 0, 14f, 2.2f, 6f), B(0, 11.0f, 0, 16.4f, 1.2f, 8.4f));
        var darkPlaster = ArchMaterial("Plaster_Dark");
        var plaster = ArchMaterial("Plaster");
        foreach (var r in hall.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) if (mats[i] == plaster) mats[i] = darkPlaster;
            r.sharedMaterials = mats;
        }
        foreach (float sx in new[] { -1f, 1f })
        {
            SP(SM("FortTower"), "FortTower_성루", W(sx * 28f, 3.03f, 48f), 180f, new Vector3(0.7f, 0.7f, 0.7f), B(0, 4.65f, 0, 5.6f, 9.3f, 5.6f), B(0, 11.9f, 0, 6.2f, 1.4f, 6.2f));
            SP(SM("Statue"), "Statue_수문마상", W(sx * 12f, 3.03f, 32.5f), 180f, B(0, 0.6f, 0, 2.2f, 1.2f, 2.2f), B(0, 2.9f, 0, 1.4f, 3.4f, 1.0f));
            SP(SM("Statue"), "Statue_수문마상", W(sx * 14f, 0.03f, -36f), 180f, B(0, 0.6f, 0, 2.2f, 1.2f, 2.2f), B(0, 2.9f, 0, 1.4f, 3.4f, 1.0f));
            Fire(SM("Brazier"), "Brazier_화로", W(sx * 11f, 0.03f, 22.5f), true, B(0, 0.7f, 0, 1.1f, 1.4f, 1.1f));
        }
        // 향로 여섯 (의식진 둘레)
        for (int k = 0; k < 6; k++)
        {
            float a = (30f + 60f * k) * Mathf.Deg2Rad;
            Fire(SM("Cauldron"), "Cauldron_향로", W(Mathf.Cos(a) * 23f, 0.03f, -8f + Mathf.Sin(a) * 23f), true, B(0, 1.0f, 0, 2.2f, 2.0f, 2.2f));
        }
        SP(SM("Paifang"), "Paifang_패루", W(0, 0.03f, -44f), 180f, B(-5f, 3.5f, 0, 1.0f, 7f, 1.6f), B(-1.8f, 3.7f, 0, 1.0f, 7.4f, 1.6f),
           B(1.8f, 3.7f, 0, 1.0f, 7.4f, 1.6f), B(5f, 3.5f, 0, 1.0f, 7f, 1.6f), B(0, 7.4f, 0, 12f, 1.6f, 2.8f));
        foreach (float z in new[] { -46f, -30f, -14f, 2f, 18f })
            foreach (float sx in new[] { -1f, 1f })
                SP(SM("BannerPole"), "Banner_깃발", W(sx * 53f, 0.03f, z), sx > 0 ? 180f : 0f, ColPole);
        foreach (float sx in new[] { -1f, 1f })
            foreach (float z in new[] { 34f, 44f })
                SP(SM("BannerPole"), "Banner_깃발", W(sx * 32f, 3.03f, z), sx > 0 ? 180f : 0f, ColPole);

        // 난간 (광장 둘레 · 단 둘레)
        Row(SM("Balustrade"), "Balustrade_난간", new Vector3(-58, 0, -56.2f), new Vector3(58, 0, -56.2f), 4f, ColBalustrade, p => Mathf.Abs(p.x) < 4f);
        Row(SM("Balustrade"), "Balustrade_난간", new Vector3(-58.2f, 0, -56), new Vector3(-58.2f, 0, 30), 4f, ColBalustrade);
        Row(SM("Balustrade"), "Balustrade_난간", new Vector3(58.2f, 0, -56), new Vector3(58.2f, 0, 30), 4f, ColBalustrade);
        Row(SM("Balustrade"), "Balustrade_난간", new Vector3(-34, 3, 29.8f), new Vector3(34, 3, 29.8f), 4f, ColBalustrade, p => Mathf.Abs(p.x) < 9.5f || Mathf.Abs(Mathf.Abs(p.x) - 27f) < 3f);
        Row(SM("Balustrade"), "Balustrade_난간", new Vector3(-58, 0, 30.2f), new Vector3(-34, 0, 30.2f), 4f, ColBalustrade);
        Row(SM("Balustrade"), "Balustrade_난간", new Vector3(34, 0, 30.2f), new Vector3(58, 0, 30.2f), 4f, ColBalustrade);

        // 쇠사슬 · 뒤 바위 · 먼 봉우리
        ChainSpan(new Vector3(-58, 1.2f, -56), new Vector3(-90, 30, -80));
        ChainSpan(new Vector3(58, 1.2f, -56), new Vector3(90, 32, -78));
        ChainSpan(new Vector3(-58, 1.2f, 28), new Vector3(-92, 28, 50));
        ChainSpan(new Vector3(58, 1.2f, 28), new Vector3(92, 34, 46));
        Crag(SM("CliffC"), "Cliff_뒷바위", W(0, -4, 72), 0f, new Vector3(4f, 2.4f, 2f), collide: false);
        Crag(SM("CliffA"), "Cliff_뒷바위", W(-40, -4, 70), 30f, new Vector3(3f, 2f, 2f), collide: false);
        Crag(SM("CliffB"), "Cliff_뒷바위", W(42, -4, 70), -30f, new Vector3(3f, 2.2f, 2f), collide: false);
        PeakRing(12, 120f, 190f, 1.8f, 3.0f, -30f);
        return map;
    }
}
