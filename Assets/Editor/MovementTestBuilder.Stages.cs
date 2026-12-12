using System.Collections.Generic;
using Murim;
using Murim.Combat;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 단계 맵 6개 (2026-12-12, 기획자가 보낸 참고 그림 6장을 바탕으로). 처음 만든 크기에서 가로세로 약 3배로 넓혔다.
///   1 산 아래 객잔 (140x130) : 2층 객잔 마당을 가운데 두고 둘레에 마을·숲·폐허, 동서남 흙길
///   2 출렁다리 계곡 (160x150): 계곡 물길 위 출렁다리 둘·널다리 하나, 돌계단·비탈 위 목책 관문과 망루, 그 뒤 산채
///   3 녹림 산채 (170x170)    : 세 단 축대 마을, 돌계단·비탈 넷씩, 돌 망대, 산채 집, 목책·거마·화로
///   4 흑암 관문 (190x170)    : 깊은 벼랑 위 다리 다섯, 검은 성벽과 관문, 비계, 횃불 길, 군영
///   5 쇠사슬 잔도 (190x180)  : 구름 바다 위 돌기둥 섬 열일곱을 출렁다리로 잇고, 끝에 요새, 쇠사슬
///   6 천마 본전 (200x190)    : 산꼭대기 큰 광장, 의식진, 향로·석상·패루·사당, 높은 단 위 본전, 양옆 뜰
/// 가운데는 손으로 짜고 바깥은 StageFill(구역 채우기)로 채운다. 맵마다 서로 1000m씩 떨어진 곳에 만들고 꺼 둔다. 출전하면 StageDirector.UseMap 이 그 단계 맵만 켠다.
/// 모델은 Tools/Blender/make_stage_assets.py (Assets/Models/Stage). 정면은 Unity +Z.
/// </summary>
public static partial class MovementTestBuilder
{
    const string StageModelDir = "Assets/Models/Stage";
    const string StageMatDir = "Assets/Materials/Stage";
    public const float StageSpacing = 1000f;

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
        ApplyStageMaterials(g, withLight && lightBudget-- > 0);   // 불빛(점광원)은 맵마다 수를 아낀다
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
        kept.Clear();
        lightBudget = 18;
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

}
