using UnityEditor;
using UnityEngine;

/// <summary>
/// 문파 맵 (2026-12-10): 원래 시험장(골목·산문·외원 마당, x -26~26 · z -12~34)을 그대로 두고
/// 사방으로 넓혀 약 5배(120m x 100m)의 한 문파로 꾸민다.
///   서쪽 아래  숙소촌 (제자 숙소, 우물)      동쪽 아래  매화림과 매화장 말뚝, 대장간
///   가운데 위  대연무장 (비무대, 목인장, 병기대, 종루·고루) → 축대 위 대전
///   서쪽 위    연못 정원과 장경각            동쪽 위    후산 바위 언덕(꼭대기 정자)과 7층 탑
/// 건물 모습은 Tools/Blender/make_assets.py, 콜라이더 치수는 여기서 맞춘다. Blender 모델의 정면은 Unity +Z.
/// </summary>
public static partial class MovementTestBuilder
{
    public static readonly Vector2 SectMin = new Vector2(-60f, -12f);
    public static readonly Vector2 SectMax = new Vector2(60f, 88f);

    struct Box { public Vector3 c, s; public Box(Vector3 c, Vector3 s) { this.c = c; this.s = s; } }
    static Box B(float cx, float cy, float cz, float sx, float sy, float sz) => new Box(new Vector3(cx, cy, cz), new Vector3(sx, sy, sz));

    /// <summary>모델 하나 + 상자 콜라이더 여러 개 (콜라이더는 회전만 따르고 모델 크기와는 따로 준다)</summary>
    static GameObject Prop(Transform parent, GameObject model, string name, Vector3 pos, float yaw, Vector3 scale, params Box[] boxes)
    {
        var root = new GameObject(name);
        root.transform.SetParent(parent);
        root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        root.isStatic = true;
        foreach (var b in boxes)
        {
            var bc = root.AddComponent<BoxCollider>();
            bc.center = b.c;
            bc.size = b.s;
        }
        if (model != null)
        {
            var go = Spawn3D(model, root.transform);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = scale;
        }
        return root;
    }

    static void BuildSect(Transform level, GameObject low, GameObject tall, GameObject gate, GameObject crate,
                          Material mPlaster, Material mStone, Material mWood, Material mRoof)
    {
        var mStoneLight = Lit("StoneLight", new Color(0.66f, 0.64f, 0.60f));
        var mWater = Lit("Water", new Color(0.20f, 0.36f, 0.42f));
        mWater.SetFloat("_Glossiness", 0.85f);

        GameObject house = LoadModel("House"), hall = LoadModel("Hall"), pagoda = LoadModel("Pagoda"), drum = LoadModel("DrumTower");
        GameObject pavilion = LoadModel("Pavilion"), library = LoadModel("Library"), plum = LoadModel("TreePlum"), pine = LoadModel("TreePine");
        GameObject rock = LoadModel("Rock"), dummy = LoadModel("Dummy"), rack = LoadModel("WeaponRack"), lantern = LoadModel("Lantern");
        GameObject post = LoadModel("PlumPost"), well = LoadModel("Well");

        float x0 = SectMin.x, x1 = SectMax.x, z0 = SectMin.y, z1 = SectMax.y;

        // ── 바깥 담 (높은 담, 카메라는 뚫고 반투명) ──
        var outer = Group(level, "Perimeter_외곽");
        WallLine(outer, "South", tall, mPlaster, new Vector3(x0, 0, z0), new Vector3(x1, 0, z0), TallH, TallT, true);
        WallLine(outer, "North", tall, mPlaster, new Vector3(x0, 0, z1), new Vector3(x1, 0, z1), TallH, TallT, true);
        WallLine(outer, "West", tall, mPlaster, new Vector3(x0, 0, z0), new Vector3(x0, 0, z1), TallH, TallT, true);
        WallLine(outer, "East", tall, mPlaster, new Vector3(x1, 0, z0), new Vector3(x1, 0, z1), TallH, TallT, true);

        // ── 구역 사이 낮은 담 (넘어 다닐 수 있고, 군데군데 길이 트여 있음) ──
        var inner = Group(level, "InnerWalls_구역담");
        WallLine(inner, "West_A", low, mPlaster, new Vector3(-26f, 0, -12f), new Vector3(-26f, 0, 4f), LowH, LowT);
        WallLine(inner, "West_B", low, mPlaster, new Vector3(-26f, 0, 12f), new Vector3(-26f, 0, 34f), LowH, LowT);
        WallLine(inner, "East_A", low, mPlaster, new Vector3(26f, 0, -12f), new Vector3(26f, 0, 14f), LowH, LowT);
        WallLine(inner, "East_B", low, mPlaster, new Vector3(26f, 0, 22f), new Vector3(26f, 0, 34f), LowH, LowT);
        WallLine(inner, "North_W", low, mPlaster, new Vector3(-26f, 0, 34f), new Vector3(-2.3f, 0, 34f), LowH, LowT);
        WallLine(inner, "North_E", low, mPlaster, new Vector3(2.3f, 0, 34f), new Vector3(26f, 0, 34f), LowH, LowT);
        WallLine(inner, "North_Z", low, mPlaster, new Vector3(-60f, 0, 34f), new Vector3(-36f, 0, 34f), LowH, LowT);
        WallLine(inner, "North_Z2", low, mPlaster, new Vector3(36f, 0, 34f), new Vector3(60f, 0, 34f), LowH, LowT);
        WallLine(inner, "UpperWest_A", low, mPlaster, new Vector3(-26f, 0, 34f), new Vector3(-26f, 0, 44f), LowH, LowT);
        WallLine(inner, "UpperWest_B", low, mPlaster, new Vector3(-26f, 0, 52f), new Vector3(-26f, 0, 88f), LowH, LowT);
        WallLine(inner, "UpperEast_A", low, mPlaster, new Vector3(26f, 0, 34f), new Vector3(26f, 0, 52f), LowH, LowT);
        WallLine(inner, "UpperEast_B", low, mPlaster, new Vector3(26f, 0, 60f), new Vector3(26f, 0, 88f), LowH, LowT);
        // 내문: 외원 → 대연무장
        PlaceGate(inner, gate, mWood, new Vector3(0f, 0f, 34f));

        // ── 서쪽 아래: 숙소촌 ──
        var dorm = Group(level, "Dorms_숙소촌");
        Box[] houseCol = { B(0, 1.6f, 0, 8.3f, 3.2f, 6.3f), B(0, 3.7f, 0, 9.0f, 1.0f, 7.0f), B(0, 4.6f, 0, 6.5f, 0.8f, 2.6f) };
        foreach (float hz in new[] { -5f, 7f, 19f, 29f })
        {
            Prop(dorm, house, "House", new Vector3(-52f, 0, hz), 90f, Vector3.one, houseCol);
            Prop(dorm, house, "House", new Vector3(-40f, 0, hz), 90f, Vector3.one, houseCol);
        }
        Prop(dorm, well, "Well_우물", new Vector3(-31f, 0, 14f), 0f, Vector3.one, B(0, 0.4f, 0, 2.4f, 0.8f, 2.4f), B(-1.1f, 1.1f, 0, 0.2f, 2.2f, 0.2f), B(1.1f, 1.1f, 0, 0.2f, 2.2f, 0.2f));
        PlaceCrate(dorm, crate, mWood, new Vector3(-34f, 0, -6f), 2);
        PlaceCrate(dorm, crate, mWood, new Vector3(-35.2f, 0, -6f), 1);
        PlaceCrate(dorm, crate, mWood, new Vector3(-46f, 0, 24.5f), 1);
        foreach (var t in new[] { new Vector3(-30f, 0, -9f), new Vector3(-57f, 0, 13f), new Vector3(-30f, 0, 30f) })
            Prop(dorm, pine, "Pine", t, Hash01(t) * 360f, Vector3.one, B(0, 2.5f, 0, 0.4f, 5f, 0.4f));

        // ── 동쪽 아래: 매화림 · 매화장 · 대장간 ──
        var grove = Group(level, "PlumGrove_매화림");
        float[] heights = { 1.0f, 1.4f, 1.8f, 2.2f, 2.6f };
        for (int i = 0; i < 7; i++)
            for (int j = 0; j < 5; j++)
            {
                float h = heights[(i + j * 2) % heights.Length];
                var p = new Vector3(34f + i * 2.4f, 0, 0f + j * 2.4f);
                Prop(grove, post, "PlumPost_매화장", p, 0f, new Vector3(1f, h, 1f), B(0, h * 0.5f, 0, 0.55f, h, 0.55f));
            }
        Prop(grove, house, "Smithy_대장간", new Vector3(51f, 0, 26f), -90f, Vector3.one, houseCol);
        PlaceCrate(grove, crate, mWood, new Vector3(45f, 0, 22f), 1);
        PlaceCrate(grove, crate, mWood, new Vector3(45f, 0, 23.2f), 2);
        foreach (var t in new[] { new Vector3(30f, 0, -8f), new Vector3(38f, 0, -7f), new Vector3(47f, 0, -9f), new Vector3(56f, 0, -4f),
                                  new Vector3(56f, 0, 8f), new Vector3(30f, 0, 18f), new Vector3(36f, 0, 24f), new Vector3(31f, 0, 30f), new Vector3(57f, 0, 18f) })
            Prop(grove, plum, "Plum", t, Hash01(t) * 360f, Vector3.one * (0.9f + 0.3f * Hash01(t + Vector3.one)), B(0, 1.2f, 0, 0.45f, 2.4f, 0.45f));

        // ── 가운데 위: 대연무장 ──
        var plaza = Group(level, "Plaza_대연무장");
        // 연무장 바닥: 화강암 판석 텍스처를 1.5배 큰 판석으로, 조금 밝게 (텍스처가 없으면 예전 박석)
        var mPaving = Lit("PlazaPaving", new Color(1.05f, 1.02f, 0.96f));
        var pav = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArchTexDir}/Paving.png");
        mPaving.mainTexture = pav != null ? pav : AssetDatabase.LoadAssetAtPath<Texture2D>(TexPath);
        mPaving.mainTextureScale = pav != null ? new Vector2(50f / 6f, 30f / 6f) : new Vector2(50f / 8f, 30f / 8f);
        var pavN = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArchTexDir}/Paving_n.png");
        if (pav != null && pavN != null) { mPaving.SetTexture("_BumpMap", pavN); mPaving.SetFloat("_BumpScale", 0.7f); mPaving.EnableKeyword("_NORMALMAP"); }
        EditorUtility.SetDirty(mPaving);
        Block(plaza, "Paving_박석", mPaving, new Vector3(0f, -0.48f, 50f), new Vector3(50f, 0.5f, 30f), collider: false);
        Block(plaza, "Stage_비무대", mStone, new Vector3(0f, 0, 50f), new Vector3(11f, 1.0f, 11f));
        Block(plaza, "StageTrim", mWood, new Vector3(0f, 1.0f, 50f), new Vector3(11.4f, 0.12f, 11.4f), collider: false);
        for (int i = 0; i < 4; i++)
            for (int j = 0; j < 2; j++)
            {
                var d = new Vector3(-19f + i * 2.6f, 0, 39f + j * 3f);
                Prop(plaza, dummy, "Dummy_목인장", d, 180f, Vector3.one, B(0, 0.85f, 0, 0.45f, 1.7f, 0.45f));
                var d2 = new Vector3(11f + i * 2.6f, 0, 39f + j * 3f);
                Prop(plaza, dummy, "Dummy_목인장", d2, 180f, Vector3.one, B(0, 0.85f, 0, 0.45f, 1.7f, 0.45f));
            }
        foreach (float rz in new[] { 37.5f, 40.5f, 64.5f }) // 옆 담 트인 곳(z 44~60)은 비워 둔다
        {
            Prop(plaza, rack, "WeaponRack_병기대", new Vector3(-24.6f, 0, rz), 90f, Vector3.one, B(0, 0.8f, 0, 2.4f, 1.6f, 0.45f));
            Prop(plaza, rack, "WeaponRack_병기대", new Vector3(24.6f, 0, rz), -90f, Vector3.one, B(0, 0.8f, 0, 2.4f, 1.6f, 0.45f));
        }
        Box[] towerCol = { B(0, 1.75f, 0, 5f, 3.5f, 5f), B(0, 6.9f, 0, 6.2f, 1.4f, 6.2f),
                           B(2.1f, 4.9f, 2.1f, 0.3f, 2.6f, 0.3f), B(-2.1f, 4.9f, 2.1f, 0.3f, 2.6f, 0.3f), B(2.1f, 4.9f, -2.1f, 0.3f, 2.6f, 0.3f), B(-2.1f, 4.9f, -2.1f, 0.3f, 2.6f, 0.3f) };
        Prop(plaza, drum, "BellTower_종루", new Vector3(-19f, 0, 60f), 180f, Vector3.one, towerCol);
        Prop(plaza, drum, "DrumTower_고루", new Vector3(19f, 0, 60f), 180f, Vector3.one, towerCol);
        // 내문에서 대전 계단까지 길 양옆 석등 (비무대는 x ±5.5 안쪽)
        foreach (float lz in new[] { 38f, 44f, 50f, 56f, 62f })
            foreach (float lx in new[] { -7.5f, 7.5f })
                Prop(plaza, lantern, "Lantern_석등", new Vector3(lx, 0, lz), 0f, Vector3.one, B(0, 0.95f, 0, 0.5f, 1.9f, 0.5f));

        // ── 대전 (축대 1.5m + 계단) ──
        var hallG = Group(level, "MainHall_대전");
        Block(hallG, "Terrace_축대", mStone, new Vector3(0f, 0, 76f), new Vector3(34f, 1.5f, 18f));
        Block(hallG, "TerraceTrim", mStoneLight, new Vector3(0f, 1.5f, 76f), new Vector3(34.4f, 0.1f, 18.4f), collider: false);
        for (int k = 1; k <= 5; k++)
            Block(hallG, "Step_" + k, mStoneLight, new Vector3(0f, 0, 67f - (5 - k) * 0.5f - 0.25f), new Vector3(10f, 0.3f * k, 0.5f));
        Prop(hallG, hall, "Hall_대전", new Vector3(0f, 1.5f, 77.5f), 180f, Vector3.one,
             B(0, 3.25f, 0, 22f, 6.5f, 11f), B(0, 7.7f, 0, 24.4f, 1.4f, 13.4f), B(0, 9.6f, 0, 14f, 2.2f, 6f), B(0, 11.0f, 0, 16.4f, 1.2f, 8.4f));
        foreach (float lx in new[] { -15f, 15f })
            Prop(hallG, lantern, "Lantern_석등", new Vector3(lx, 1.5f, 70f), 0f, Vector3.one, B(0, 0.95f, 0, 0.5f, 1.9f, 0.5f));

        // ── 서쪽 위: 연못 정원 · 장경각 ──
        var garden = Group(level, "Garden_연못정원");
        Block(garden, "Pond_연못", mWater, new Vector3(-43f, -0.47f, 52f), new Vector3(16f, 0.5f, 12f), collider: false);
        Block(garden, "PondRim_S", mStone, new Vector3(-43f, 0, 45.7f), new Vector3(16.6f, 0.35f, 0.6f));
        Block(garden, "PondRim_N", mStone, new Vector3(-43f, 0, 58.3f), new Vector3(16.6f, 0.35f, 0.6f));
        Block(garden, "PondRim_W", mStone, new Vector3(-51.3f, 0, 52f), new Vector3(0.6f, 0.35f, 12f));
        Block(garden, "PondRim_E", mStone, new Vector3(-34.7f, 0, 52f), new Vector3(0.6f, 0.35f, 12f));
        Block(garden, "Bridge_다리", mWood, new Vector3(-43f, 0, 52f), new Vector3(2.0f, 0.3f, 13f));
        Prop(garden, pavilion, "Pavilion_정자", new Vector3(-31f, 0, 42f), 0f, Vector3.one,
             B(0, 0.15f, 0, 4.2f, 0.3f, 4.2f), B(1.8f, 1.7f, 1.8f, 0.25f, 2.8f, 0.25f), B(-1.8f, 1.7f, 1.8f, 0.25f, 2.8f, 0.25f),
             B(1.8f, 1.7f, -1.8f, 0.25f, 2.8f, 0.25f), B(-1.8f, 1.7f, -1.8f, 0.25f, 2.8f, 0.25f), B(0, 3.6f, 0, 5.2f, 1.0f, 5.2f));
        Prop(garden, library, "Library_장경각", new Vector3(-46f, 0, 76f), 180f, Vector3.one,
             B(0, 0.3f, 0, 11f, 0.6f, 11f), B(0, 2.2f, 0, 10f, 3.2f, 10f), B(0, 5.4f, 0, 8.5f, 3.2f, 8.5f), B(0, 9.3f, 0, 7f, 4.6f, 7f));
        foreach (var t in new[] { new Vector3(-56f, 0, 40f), new Vector3(-56f, 0, 64f), new Vector3(-33f, 0, 64f), new Vector3(-30f, 0, 84f), new Vector3(-57f, 0, 85f) })
            Prop(garden, pine, "Pine", t, Hash01(t) * 360f, Vector3.one * (1f + 0.25f * Hash01(t + Vector3.one)), B(0, 2.5f, 0, 0.4f, 5f, 0.4f));
        foreach (var t in new[] { new Vector3(-37f, 0, 40f), new Vector3(-49f, 0, 40f) })
            Prop(garden, plum, "Plum", t, Hash01(t) * 360f, Vector3.one, B(0, 1.2f, 0, 0.45f, 2.4f, 0.45f));
        foreach (var t in new[] { new Vector3(-36f, 0, 47f), new Vector3(-50f, 0, 57f), new Vector3(-40f, 0, 70f), new Vector3(-52f, 0, 70f) })
            Prop(garden, lantern, "Lantern_석등", t, 0f, Vector3.one, B(0, 0.95f, 0, 0.5f, 1.9f, 0.5f));

        // ── 동쪽 위: 후산 바위 언덕 · 7층 탑 ──
        var hill = Group(level, "BackHill_후산");
        // (위치, 크기): 1.6m씩 높아지는 바위를 밟고 꼭대기 정자로
        var steps = new[]
        {
            (new Vector3(31f, 0, 40f), new Vector3(6f, 1.6f, 6f)),
            (new Vector3(37f, 0, 45f), new Vector3(7f, 3.2f, 7f)),
            (new Vector3(44f, 0, 50f), new Vector3(8f, 4.8f, 8f)),
            (new Vector3(52f, 0, 57f), new Vector3(11f, 6.4f, 11f)),
            (new Vector3(50f, 0, 44f), new Vector3(5f, 2.4f, 5f)),
            (new Vector3(36f, 0, 56f), new Vector3(5f, 2.0f, 6f)),
        };
        foreach (var (pos, size) in steps)
            RockProp(hill, rock, "Rock_바위", pos, size);
        Prop(hill, pavilion, "Pavilion_꼭대기정자", new Vector3(52f, 6.4f, 57f), 225f, Vector3.one,
             B(0, 0.15f, 0, 4.2f, 0.3f, 4.2f), B(1.8f, 1.7f, 1.8f, 0.25f, 2.8f, 0.25f), B(-1.8f, 1.7f, 1.8f, 0.25f, 2.8f, 0.25f),
             B(1.8f, 1.7f, -1.8f, 0.25f, 2.8f, 0.25f), B(-1.8f, 1.7f, -1.8f, 0.25f, 2.8f, 0.25f), B(0, 3.6f, 0, 5.2f, 1.0f, 5.2f));
        var pagodaCol = new Box[8];
        pagodaCol[0] = B(0, 0.3f, 0, 9f, 0.6f, 9f);
        for (int i = 0; i < 7; i++)
        {
            float w = 8f - i;
            pagodaCol[i + 1] = B(0, 0.6f + 2.4f * i + 1.2f, 0, w, 2.4f, w);
        }
        Prop(hill, pagoda, "Pagoda_칠층탑", new Vector3(42f, 0, 76f), 180f, Vector3.one, pagodaCol);
        foreach (var t in new[] { new Vector3(31f, 0, 66f), new Vector3(30f, 0, 84f), new Vector3(55f, 0, 84f), new Vector3(57f, 0, 70f), new Vector3(33f, 0, 75f), new Vector3(52f, 0, 76f) })
            Prop(hill, pine, "Pine", t, Hash01(t) * 360f, Vector3.one * (1f + 0.3f * Hash01(t + Vector3.one)), B(0, 2.5f, 0, 0.4f, 5f, 0.4f));
        foreach (var t in new[] { new Vector3(28.5f, 0, 47f), new Vector3(57f, 0, 38f), new Vector3(41f, 0, 38f) })
            RockProp(hill, rock, "Rock_작은바위", t, new Vector3(1.6f, 1.1f, 1.4f));

        // ── 외원 마당에도 매화 몇 그루 ──
        var yardTrees = Group(level, "Courtyard_Trees");
        foreach (var t in new[] { new Vector3(-22f, 0, 30f), new Vector3(22f, 0, 30f), new Vector3(-22f, 0, 2.5f), new Vector3(22f, 0, 3f) })
            Prop(yardTrees, plum, "Plum", t, Hash01(t) * 360f, Vector3.one, B(0, 1.2f, 0, 0.45f, 2.4f, 0.45f));
    }

    /// <summary>윗면이 평평한 바위. 모델(밑지름 1.12m, 높이 1m)을 size에 맞춰 늘리고 볼록 메시 콜라이더를 붙인다</summary>
    static void RockProp(Transform parent, GameObject model, string name, Vector3 pos, Vector3 size)
    {
        var root = Prop(parent, model, name, pos, Hash01(pos) * 360f, new Vector3(size.x / 1.12f, size.y, size.z / 1.12f));
        if (model == null) { Block(root.transform, "RockMesh", null, pos, size); return; }
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
        {
            var mc = mf.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
            mc.convex = true;
        }
    }

    /// <summary>위치로 정해지는 0~1 값 (다시 만들어도 같은 모습)</summary>
    static float Hash01(Vector3 p)
    {
        float h = Mathf.Sin(p.x * 12.9898f + p.z * 78.233f + p.y * 37.719f) * 43758.5453f;
        return h - Mathf.Floor(h);
    }
}
