using System.Collections.Generic;
using Murim;
using Murim.Combat;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 단계 맵 6개의 배치 (가로세로 약 3배로 넓힌 판). 가운데는 손으로 짜고, 바깥은 FillZones로 그 맵에 맞는 구역을 채운다.
/// </summary>
public static partial class MovementTestBuilder
{
    // ================================================================== 만들기
    static StageMap[] BuildStages(Light sun)
    {
        stageModels.Clear();
        var root = new GameObject("Stages_단계맵").transform;
        var maps = new[] { Stage1(root), Stage2(root), Stage3(root), Stage4(root), Stage5(root), Stage6(root) };
        foreach (var m in maps) m.gameObject.SetActive(false);
        return maps;
    }

    static GameObject[] LeafyTrees => new[] { SM("TreeLeafy"), LoadModel("TreePine"), SM("TreeLeafy"), LoadModel("TreePlum") };
    static GameObject[] PineTrees => new[] { LoadModel("TreePine"), LoadModel("TreePine"), SM("TreeLeafy") };

    /// <summary>회벽을 어두운 회벽으로 (마교 건물)</summary>
    static void DarkPlaster(GameObject g)
    {
        var dark = ArchMaterial("Plaster_Dark");
        var plaster = ArchMaterial("Plaster");
        foreach (var r in g.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) if (mats[i] == plaster) mats[i] = dark;
            r.sharedMaterials = mats;
        }
    }

    // ------------------------------------------------------------------ 1 산 아래 객잔 (140 x 130)
    static StageMap Stage1(Transform parent)
    {
        var map = BeginMap(parent, 1, "산아래객잔", 140f, 130f, new Vector3(0, 0.05f, -16f), 0f);
        Mood(map, new Vector3(38f, -32f, 0), new Color(1f, 0.96f, 0.9f), 1.05f,
              new Color(0.66f, 0.70f, 0.74f), new Color(0.58f, 0.58f, 0.54f), new Color(0.32f, 0.30f, 0.26f),
              new Color(0.78f, 0.80f, 0.80f), 40f, 230f, new Color(0.62f, 0.66f, 0.68f), new Color(0.5f, 0.52f, 0.5f), 1.1f, 0.8f);

        SlabTop("Ground_흙마당", "Dirt", -100, 100, -90, 90, 0f, 2f);
        SlabTop("Grass_W", "Grass", -100, -19, -90, 90, 0.02f, 0.06f);
        SlabTop("Grass_E", "Grass", 19, 100, -90, 90, 0.02f, 0.06f);
        SlabTop("Grass_S", "Grass", -19, 19, -90, -21, 0.02f, 0.06f);
        SlabTop("Grass_N", "Grass", -19, 19, 21, 90, 0.02f, 0.06f);
        SlabTop("Path_막돌길", "Cobble", -2f, 2f, -30f, 3.8f, 0.03f, 0.08f);
        SlabTop("Path_E", "Cobble", 2f, 12.5f, -1.6f, 1.6f, 0.03f, 0.08f);
        SlabTop("Path_W", "Cobble", -12.5f, -2f, -1.6f, 1.6f, 0.03f, 0.08f);
        // 마을 흙길: 남북 큰길 · 동서 큰길 · 담 옆문에서 나가는 길
        SlabTop("Road_남쪽길", "Dirt", -3f, 3f, -66f, -30f, 0.06f, 0.1f);
        SlabTop("Road_북쪽길", "Dirt", -3f, 3f, 21f, 66f, 0.06f, 0.1f);
        SlabTop("Road_동서큰길", "Dirt", -70f, 70f, -38f, -32f, 0.065f, 0.1f);
        SlabTop("Road_서쪽길", "Dirt", -70f, -23f, -4f, 0f, 0.06f, 0.1f);
        SlabTop("Road_동쪽길", "Dirt", 23f, 70f, 8f, 12f, 0.06f, 0.1f);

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
            SP(SM("Rubble"), "Rubble_돌무더기", W(p.x, 0, p.z), Rnd(0, 360), ColRubble);

        // 마당: 탁자·수레·술통·항아리·우물·상자·깃발
        foreach (var t in new[] { new Vector4(-6, 0, -5, 10), new Vector4(6.5f, 0, -6.5f, -15), new Vector4(9, 0, 2.2f, 80), new Vector4(-8.5f, 0, 2.5f, 95), new Vector4(5, 0, -12, 30) })
            SP(SM("TableBench"), "TableBench_탁자", W(t.x, 0.02f, t.z), t.w, ColTable);
        SP(SM("Cart"), "Cart_수레", W(-11f, 0.02f, -13f), 35f, B(0, 0.75f, 0, 1.8f, 1.5f, 2.6f));
        SP(SM("Cart"), "Cart_수레", W(13f, 0.02f, -2.5f), -70f, B(0, 0.75f, 0, 1.8f, 1.5f, 2.6f));
        foreach (var p in new[] { new Vector3(-8.3f, 0, 5.6f), new Vector3(-7.5f, 0, 5.9f), new Vector3(8.2f, 0, 5.8f), new Vector3(12f, 0, -6.5f), new Vector3(-12.6f, 0, -6f) })
            SP(SM("Barrel"), "Barrel_술통", W(p.x, 0.02f, p.z), Rnd(0, 360), ColBarrel);
        foreach (var p in new[] { new Vector3(7.4f, 0, 6.2f), new Vector3(-9.2f, 0, 5.2f), new Vector3(-13.8f, 0, -4.4f), new Vector3(13.6f, 0, 2.2f) })
            SP(SM("Jar"), "Jar_항아리", W(p.x, 0.02f, p.z), Rnd(0, 360), ColJar);
        SP(LoadModel("Well"), "Well_우물", W(-6f, 0.02f, -13.5f), 0f, B(0, 0.4f, 0, 2.4f, 0.8f, 2.4f), B(-1.1f, 1.1f, 0, 0.2f, 2.2f, 0.2f), B(1.1f, 1.1f, 0, 0.2f, 2.2f, 0.2f));
        PlaceCrate(cur, LoadModel("Crate"), null, W(14.5f, 0.02f, 13.5f), 2);
        PlaceCrate(cur, LoadModel("Crate"), null, W(13.2f, 0.02f, 13.8f), 1);
        PlaceCrate(cur, LoadModel("Crate"), null, W(-14f, 0.02f, 14f), 1);
        foreach (var p in new[] { new Vector3(-4f, 0, -18f), new Vector3(4f, 0, -18f), new Vector3(-12f, 0, 13f) })
            SP(SM("BannerPole"), "Banner_깃발", W(p.x, 0.02f, p.z), Rnd(-30, 30), ColPole);
        foreach (var p in new[] { new Vector3(-18.5f, 0, -16), new Vector3(18.5f, 0, 16.5f), new Vector3(-19, 0, 16.5f), new Vector3(19, 0, -17) })
            SP(SM("TreeLeafy"), "Tree_나무", W(p.x, 0.02f, p.z), Rnd(0, 360), Vector3.one * Rnd(0.9f, 1.2f), ColTrunk);

        // 큰길 가 나무와 횃불
        for (float x = -64f; x <= 64f; x += 10f)
        {
            if (Mathf.Abs(x) < 8f) continue;
            if (Chance(0.65)) SP(SM("TreeLeafy"), "Tree_길가나무", W(x + Rnd(-2, 2), 0.02f, -41f), Rnd(0, 360), Vector3.one * Rnd(0.9f, 1.3f), ColTrunk);
            if (Chance(0.4)) SP(LoadModel("TreePine"), "Pine_길가솔", W(x + Rnd(-2, 2), 0.02f, -29f), Rnd(0, 360), Vector3.one * Rnd(1f, 1.4f), ColTrunk);
        }
        foreach (float x in new[] { -40f, 40f })
            Fire(SM("StandTorch"), "Torch_횃불", W(x, 0.06f, -30.5f), false, ColTorch);

        // 바깥: 마을 · 숲 · 폐허 · 바위
        Keep(-25, 25, -24, 23);
        Keep(-6, 6, -70, -20); Keep(-6, 6, 20, 70); Keep(-72, 72, -43, -27);
        Keep(-72, -22, -7, 3); Keep(22, 72, 5, 15);
        Keep(-12, 4, -31, -19);   // 출발 자리
        FillZones(140f, 130f, 25f, (x, z) => 0.02f, 0.22f, LeafyTrees,
                  (Zone.Hamlet, 0.45f), (Zone.Grove, 0.3f), (Zone.Ruins, 0.1f), (Zone.Outcrop, 0.15f));
        PeakRing(14, 170f, 240f, 1.4f, 2.4f);
        return map;
    }

    // ------------------------------------------------------------------ 2 출렁다리 계곡 (160 x 150)
    static StageMap Stage2(Transform parent)
    {
        var map = BeginMap(parent, 2, "출렁다리계곡", 160f, 150f, new Vector3(-8f, 0.05f, -25f), 15f);
        Mood(map, new Vector3(34f, -60f, 0), new Color(0.92f, 0.94f, 0.98f), 0.9f,
              new Color(0.60f, 0.65f, 0.70f), new Color(0.52f, 0.55f, 0.55f), new Color(0.26f, 0.28f, 0.26f),
              new Color(0.74f, 0.77f, 0.80f), 30f, 200f, new Color(0.58f, 0.63f, 0.68f), new Color(0.45f, 0.48f, 0.5f), 1.0f, 0.9f);

        // 남쪽 둑 · 계곡 · 북쪽 둑 · 축대 위 고원
        SlabTop("SouthBank_Rock", "Rock", -100, 100, -90, -5, 0f, 12f, walk: false);
        SlabTop("SouthBank_풀", "Grass", -100, 100, -90, -5.7f, 0.03f, 0.08f);
        SlabTop("NorthBank_Rock", "Rock", -100, 100, 5, 16, 0f, 12f, walk: false);
        SlabTop("NorthBank_풀", "Grass", -100, 100, 5.7f, 16, 0.03f, 0.08f);
        SlabTop("Plateau_Rock", "Rock", -100, 100, 16, 90, 4f, 16f, walk: false);
        SlabTop("Plateau_흙", "Dirt", -100, 100, 16.4f, 90, 4.03f, 0.08f);
        SlabTop("RiverBed_물길", "Rock", -100, 100, -5, 5, -4f, 6f, walk: false);
        Water(-100, 100, -5, 5, -3.2f);
        // 여울로 내려가는 비탈 (적이 다리 말고도 건너온다)
        foreach (float x in new[] { -66f, -28f, 26f, 64f })
            Ramp("Ford_S", "Rock", new Vector3(x, 0, -5.2f), new Vector3(x, -4, 3.2f), 5f);
        foreach (float x in new[] { -58f, -20f, 32f, 72f })
            Ramp("Ford_N", "Rock", new Vector3(x, 0, 5.2f), new Vector3(x, -4, -3.2f), 5f);
        // 다리 셋: 가운데 출렁다리 · 서쪽 출렁다리 · 동쪽 널다리
        Bridge(new Vector3(0, 0, -6.2f), new Vector3(0, 0, 6.2f), true);
        Bridge(new Vector3(-44, 0, -6.2f), new Vector3(-44, 0, 6.2f), true);
        Bridge(new Vector3(46, 0, -6.6f), new Vector3(46, 0, 6.6f), false);
        foreach (float x in new[] { -2.6f, 2.6f, -46.6f, -41.4f, 42.6f, 49.4f })
            SP(SM("BannerPole"), "Banner_깃발", W(x, 0.03f, -7.5f), 0f, ColPole);
        Row(SM("Fence"), "Fence_울타리", new Vector3(-10, 0, -6.4f), new Vector3(-2, 0, -6.4f), 4f, ColFence, null, 5f);
        Row(SM("Fence"), "Fence_울타리", new Vector3(2, 0, -6.4f), new Vector3(10, 0, -6.4f), 4f, ColFence, null, 5f);

        // 고원으로: 돌계단 둘 + 흙 비탈 둘
        Stairs("Stairs_돌계단", "Stone", 12f, 6f, 8f, 16.2f, 0f, 4f);
        Stairs("Stairs_서쪽돌계단", "Stone", -52f, 6f, 8f, 16.2f, 0f, 4f);
        Ramp("Slope_비탈", "Dirt", new Vector3(-26, 0.03f, 6f), new Vector3(-26, 4.03f, 16.6f), 6f, walk: false);
        Ramp("Slope_동쪽비탈", "Dirt", new Vector3(62, 0.03f, 6f), new Vector3(62, 4.03f, 16.6f), 6f, walk: false);

        // 목책 관문 · 망루 (트인 곳 셋: 관문 x12 · 서쪽 x-40 · 동쪽 x50)
        Row(SM("Palisade"), "Palisade_목책", new Vector3(-78, 4, 27), new Vector3(78, 4, 27), 4f, ColPalisade,
            p => Mathf.Abs(p.x - 12f) < 3f || Mathf.Abs(p.x + 40f) < 3f || Mathf.Abs(p.x - 50f) < 3f, 2f);
        PlaceGate(cur, LoadModel("Gate"), null, W(12f, 4.03f, 27f));
        foreach (float x in new[] { 4.5f, 19.5f, -46f, -34f, 44f, 56f, -70f, 72f })
            SP(SM("Watchtower"), "Watchtower_망루", W(x, 4.03f, 30.5f), 180f, WatchtowerCol);
        foreach (var p in new[] { new Vector3(-14, 4, 22.5f), new Vector3(-6, 4, 23), new Vector3(26, 4, 22.5f), new Vector3(32, 4, 23.5f), new Vector3(-60, 4, 22.5f), new Vector3(66, 4, 23f) })
            SP(SM("Cheval"), "Cheval_거마", W(p.x, 4.03f, p.z), Rnd(-10, 10), ColCheval);
        foreach (var p in new[] { new Vector3(8.5f, 4, 25.5f), new Vector3(15.5f, 4, 25.5f), new Vector3(-30, 4, 25.5f), new Vector3(-43.5f, 4, 25.5f), new Vector3(53.5f, 4, 25.5f) })
            SP(SM("BannerPole"), "Banner_깃발", W(p.x, 4.03f, p.z), 0f, ColPole);
        foreach (var p in new[] { new Vector3(9f, 4, 23.5f), new Vector3(15f, 4, 23.5f), new Vector3(-37f, 4, 23.5f), new Vector3(47f, 4, 23.5f) })
            Fire(SM("StandTorch"), "Torch_횃불", W(p.x, 4.03f, p.z), true, ColTorch);
        PlaceCrate(cur, LoadModel("Crate"), null, W(-4f, 4.03f, 24.5f), 2);
        SP(SM("Barrel"), "Barrel_술통", W(-2.6f, 4.03f, 24.8f), 0f, ColBarrel);

        // 가운데 소나무 숲 · 바위 · 벼랑솔
        var pine = LoadModel("TreePine");
        for (int k = 0; k < 40; k++)
        {
            float x = Rnd(-34f, 34f), z = Rnd(-31f, -10f);
            if (Mathf.Abs(x) < 6f && z > -16f) continue;
            if (Mathf.Abs(x + 8f) < 4f && Mathf.Abs(z + 25f) < 4f) continue;
            if (srng.NextDouble() < 0.55) continue;
            SP(pine, "Pine_소나무", W(x, 0.03f, z), Rnd(0, 360), Vector3.one * Rnd(1.0f, 1.7f), B(0, 2.5f, 0, 0.5f, 5f, 0.5f));
        }
        foreach (var p in new[] { new Vector3(-12, 0, -6.4f), new Vector3(10, 0, -6.5f), new Vector3(-6, 0, 6.5f), new Vector3(22, 0, 7f), new Vector3(-36, 0, -6.5f), new Vector3(56, 0, 7f) })
            SP(SM("PineCliff"), "PineCliff_벼랑솔", W(p.x, 0.03f, p.z), Rnd(0, 360), B(0, 1.5f, 0, 0.5f, 3f, 0.5f));
        var rock = LoadModel("Rock");
        foreach (var p in new[] { new Vector3(-30, 0, -14), new Vector3(24, 0, -20), new Vector3(-18, 0, 11), new Vector3(30, 0, 12) })
            RockProp(cur, rock, "Rock_바위", W(p.x, 0, p.z), new Vector3(Rnd(2f, 3.5f), Rnd(1.2f, 2f), Rnd(2f, 3f)));

        // 양옆 · 뒤 벼랑 (경계 바깥)
        Crag(SM("CliffA"), "Cliff_벼랑", W(-90, -2, -40), 20f, new Vector3(1.6f, 1.2f, 2.2f));
        Crag(SM("CliffB"), "Cliff_벼랑", W(90, -2, -46), -30f, new Vector3(1.6f, 1.3f, 2.0f));
        Crag(SM("CliffC"), "Cliff_벼랑", W(-90, 2, 40), 60f, new Vector3(1.8f, 1.4f, 1.6f));
        Crag(SM("CliffB"), "Cliff_벼랑", W(90, 2, 44), 160f, new Vector3(1.8f, 1.5f, 1.8f));
        Crag(SM("CliffA"), "Cliff_벼랑", W(-20, 2, 88), 0f, new Vector3(3f, 1.6f, 1.5f), collide: false);
        Crag(SM("CliffC"), "Cliff_벼랑", W(34, 2, 92), 0f, new Vector3(3f, 1.9f, 1.5f), collide: false);

        // 바깥: 남쪽 둑은 마을·숲·바위, 목책 뒤 고원은 산채 야영지·숲
        Keep(-36, 36, -33, -8);
        Keep(-100, 100, -10, 34);
        FillZones(160f, 150f, 25f, (x, z) => z < -10f ? 0.03f : float.NaN, 0.2f, PineTrees,
                  (Zone.Hamlet, 0.25f), (Zone.Grove, 0.45f), (Zone.Outcrop, 0.3f));
        FillZones(160f, 150f, 25f, (x, z) => z > 34f ? 4.03f : float.NaN, 0.2f, PineTrees,
                  (Zone.Camp, 0.45f), (Zone.Grove, 0.25f), (Zone.Outcrop, 0.2f), (Zone.Ruins, 0.1f));
        PeakRing(14, 170f, 240f, 1.4f, 2.6f);
        return map;
    }

    // ------------------------------------------------------------------ 3 녹림 산채 (170 x 170)
    static StageMap Stage3(Transform parent)
    {
        var map = BeginMap(parent, 3, "녹림산채", 170f, 170f, new Vector3(0, 0.05f, -35f), 0f);
        Mood(map, new Vector3(36f, -40f, 0), new Color(0.9f, 0.9f, 0.92f), 0.85f,
              new Color(0.56f, 0.6f, 0.65f), new Color(0.48f, 0.48f, 0.47f), new Color(0.24f, 0.23f, 0.22f),
              new Color(0.68f, 0.70f, 0.72f), 34f, 210f, new Color(0.55f, 0.58f, 0.62f), new Color(0.42f, 0.43f, 0.44f), 0.95f, 1.0f);

        // 세 단 (아래 마당 0m · 가운데 단 3m · 윗단 6m)
        SlabTop("Lower_Rock", "Rock", -100, 100, -100, -8, 0f, 10f, walk: false);
        SlabTop("Lower_흙", "Dirt", -100, 100, -100, -8.2f, 0.03f, 0.08f);
        SlabTop("Mid_축대", "Stone", -100, 100, -8, 14, 3f, 13f, walk: false);
        SlabTop("Mid_흙", "Dirt", -100, 100, -7.8f, 14, 3.03f, 0.08f);
        SlabTop("Upper_축대", "Stone", -100, 100, 14, 100, 6f, 16f, walk: false);
        SlabTop("Upper_막돌", "Cobble", -100, 100, 14.2f, 100, 6.03f, 0.08f);
        Stairs("Stairs_큰계단", "Stone_Light", 0f, 8f, -14f, -7.8f, 0f, 3f);
        Stairs("Stairs_서쪽계단", "Stone_Light", -55f, 6f, -14f, -7.8f, 0f, 3f);
        Stairs("Stairs_윗계단", "Stone_Light", -10f, 6f, 8f, 14.2f, 3f, 6f);
        Stairs("Stairs_동쪽윗계단", "Stone_Light", 60f, 6f, 8f, 14.2f, 3f, 6f);
        Ramp("Ramp_동쪽비탈", "Dirt", new Vector3(30, 0.03f, -21f), new Vector3(30, 3.03f, -7.6f), 6f);
        Ramp("Ramp_동쪽아랫비탈", "Dirt", new Vector3(64, 0.03f, -21f), new Vector3(64, 3.03f, -7.6f), 6f);
        Ramp("Ramp_윗비탈", "Dirt", new Vector3(27, 3.03f, 1.5f), new Vector3(27, 6.03f, 14.6f), 6f);
        Ramp("Ramp_서쪽윗비탈", "Dirt", new Vector3(-66, 3.03f, 1.5f), new Vector3(-66, 6.03f, 14.6f), 6f);

        // 단 끝 목책 (계단·비탈 자리는 비운다)
        Row(SM("Palisade"), "Palisade_목책", new Vector3(-82, 3, -7.4f), new Vector3(82, 3, -7.4f), 4f, ColPalisade,
            p => Mathf.Abs(p.x) < 5f || Mathf.Abs(p.x - 30f) < 4f || Mathf.Abs(p.x + 55f) < 4f || Mathf.Abs(p.x - 64f) < 4f, 2f);
        Row(SM("Palisade"), "Palisade_목책", new Vector3(-82, 6, 14.6f), new Vector3(82, 6, 14.6f), 4f, ColPalisade,
            p => Mathf.Abs(p.x + 10f) < 4f || Mathf.Abs(p.x - 27f) < 4f || Mathf.Abs(p.x - 60f) < 4f || Mathf.Abs(p.x + 66f) < 4f, 2f);

        // 집 · 망대 (가운데)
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
        SP(SM("StoneTower"), "StoneTower_돌망대", W(-48f, 0.03f, -12.5f), 0f, StoneTowerCol);
        SP(SM("StoneTower"), "StoneTower_돌망대", W(72f, 6.03f, 19f), 0f, StoneTowerCol);
        SP(SM("Watchtower"), "Watchtower_망루", W(-33f, 0.03f, -14f), 0f, WatchtowerCol);
        SP(SM("Watchtower"), "Watchtower_망루", W(72f, 0.03f, -14f), 0f, WatchtowerCol);

        // 화로 · 깃발 · 거마 · 짐
        foreach (var p in new[] { new Vector3(-5.5f, 0, -16), new Vector3(5.5f, 0, -16), new Vector3(-14, 6, 16.5f), new Vector3(-6, 6, 16.5f), new Vector3(4, 3, -5), new Vector3(-16, 3, 10), new Vector3(10, 6, 24), new Vector3(-12, 0, -26), new Vector3(-59, 0, -16), new Vector3(-51, 0, -16), new Vector3(56, 6, 16.5f), new Vector3(64, 6, 16.5f) })
            Fire(SM("Brazier"), "Brazier_화로", W(p.x, p.y + 0.03f, p.z), true, ColBrazier);
        foreach (var p in new[] { new Vector3(-4.6f, 3, -6.6f), new Vector3(4.6f, 3, -6.6f), new Vector3(-13.6f, 6, 15.2f), new Vector3(-6.4f, 6, 15.2f), new Vector3(20, 6, 20), new Vector3(-30, 0, -20), new Vector3(16, 0, -24) })
            SP(SM("BannerPole"), "Banner_깃발", W(p.x, p.y + 0.03f, p.z), Rnd(-20, 20), ColPole);
        foreach (var p in new[] { new Vector3(-18, 0, -18), new Vector3(-10, 0, -20), new Vector3(12, 0, -18), new Vector3(20, 0, -14), new Vector3(-22, 3, -2), new Vector3(8, 3, 2), new Vector3(-40, 3, 2), new Vector3(46, 3, 0), new Vector3(-74, 3, 4), new Vector3(78, 3, -2) })
            SP(SM("Cheval"), "Cheval_거마", W(p.x, p.y + 0.03f, p.z), Rnd(-25, 25), ColCheval);
        foreach (var p in new[] { new Vector3(-21, 3, -3), new Vector3(19, 3, 9.5f), new Vector3(10, 6, 34), new Vector3(-31, 0, -26) })
        {
            PlaceCrate(cur, LoadModel("Crate"), null, W(p.x, p.y + 0.03f, p.z), 2);
            SP(SM("Barrel"), "Barrel_술통", W(p.x + 1.4f, p.y + 0.03f, p.z + 0.4f), 0f, ColBarrel);
        }
        var rack = LoadModel("WeaponRack");
        SP(rack, "WeaponRack_병기대", W(-8f, 3.03f, 12f), 0f, ColRack);
        SP(rack, "WeaponRack_병기대", W(6f, 6.03f, 22f), 180f, ColRack);

        // 양옆 · 뒤 벼랑 (경계 바깥)
        Crag(SM("CliffA"), "Cliff_벼랑", W(-96, -2, -40), 10f, new Vector3(1.8f, 1.4f, 2.6f));
        Crag(SM("CliffC"), "Cliff_벼랑", W(-96, 3, 34), 80f, new Vector3(2.2f, 1.5f, 2.2f));
        Crag(SM("CliffB"), "Cliff_벼랑", W(96, -2, -42), -20f, new Vector3(1.8f, 1.4f, 2.4f));
        Crag(SM("CliffA"), "Cliff_벼랑", W(96, 3, 36), 200f, new Vector3(2.2f, 1.6f, 2.2f));
        Crag(SM("CliffB"), "Cliff_벼랑", W(-30, 4, 96), 0f, new Vector3(3f, 1.8f, 1.6f), collide: false);
        Crag(SM("CliffC"), "Cliff_벼랑", W(30, 4, 98), 40f, new Vector3(3f, 2f, 1.6f), collide: false);

        // 바깥: 아래 마당과 윗단을 야영지·판잣집 마을·숲·바위·폐허로
        Keep(-44, 44, -42, 42);
        Keep(-100, 100, -12, 18);
        Keep(-61, -49, -22, -6); Keep(57, 71, -26, -6); Keep(-73, -59, 10, 24); Keep(53, 67, 10, 24);
        FillZones(170f, 170f, 25f, (x, z) => z < -12f ? 0.03f : float.NaN, 0.2f, PineTrees,
                  (Zone.Camp, 0.35f), (Zone.Hamlet, 0.15f), (Zone.Grove, 0.3f), (Zone.Outcrop, 0.2f));
        FillZones(170f, 170f, 25f, (x, z) => z > 18f ? 6.03f : float.NaN, 0.2f, PineTrees,
                  (Zone.Camp, 0.4f), (Zone.Grove, 0.25f), (Zone.Outcrop, 0.15f), (Zone.Ruins, 0.2f));
        PeakRing(14, 180f, 250f, 1.5f, 2.8f);
        return map;
    }

    // ------------------------------------------------------------------ 4 흑암 관문 (190 x 170)
    static StageMap Stage4(Transform parent)
    {
        var map = BeginMap(parent, 4, "흑암관문", 190f, 170f, new Vector3(0, 0.05f, -70f), 0f);
        map.areaMax.y = O.z + 71f;
        map.fallY = -14f;
        Mood(map, new Vector3(30f, -20f, 0), new Color(0.68f, 0.72f, 0.82f), 0.6f,
              new Color(0.34f, 0.37f, 0.44f), new Color(0.30f, 0.30f, 0.32f), new Color(0.15f, 0.14f, 0.14f),
              new Color(0.30f, 0.32f, 0.36f), 26f, 190f, new Color(0.28f, 0.3f, 0.36f), new Color(0.2f, 0.2f, 0.22f), 0.55f, 1.3f);

        // 남쪽 고원 · (벼랑) · 관문 앞마당
        SlabTop("South_Rock", "Rock", -100, 100, -100, -10, 0f, 40f, walk: false);
        SlabTop("South_흙", "Dirt", -100, 100, -100, -10.6f, 0.03f, 0.08f);
        SlabTop("Court_Rock", "Rock", -100, 100, 6, 100, 0f, 40f, walk: false);
        SlabTop("Court_막돌", "Cobble", -100, 100, 6.6f, 100, 0.03f, 0.08f);
        CloudSea(-34f, new Color(0.2f, 0.21f, 0.24f));
        Bridge(new Vector3(0, 0, -11.2f), new Vector3(0, 0, 7.2f), false);
        foreach (float x in new[] { -64f, -30f, 30f, 64f })
            Bridge(new Vector3(x, 0, -11.5f), new Vector3(x, 0, 7.5f), true);

        // 성벽 · 관문 · 성루 · 비계 (z 76)
        SP(SM("FortGate"), "FortGate_관문", W(0, 0.03f, 76f), 180f, B(0, 5.6f, 0, 16f, 11.2f, 5f));
        foreach (float sx in new[] { -1f, 1f })
        {
            SP(SM("FortTower"), "FortTower_성루", W(sx * 12.5f, 0.03f, 76.5f), 180f, FortTowerCol);
            for (int k = 0; k < 7; k++)
                SP(SM("FortWall"), "FortWall_성벽", W(sx * (21.5f + 10f * k), 0.03f, 76.5f), 180f, ColFortWall);
            SP(SM("FortTower"), "FortTower_성루", W(sx * 90f, 0.03f, 76.5f), 180f, FortTowerCol);
            SP(SM("FortTower"), "FortTower_성루", W(sx * 48f, 0.03f, 76.5f), 180f, FortTowerCol);
            SP(SM("Scaffold"), "Scaffold_비계", W(sx * 28f, 0.03f, 72.8f), 180f, ScaffoldCol);
            SP(SM("Scaffold"), "Scaffold_비계", W(sx * 62f, 0.03f, 72.8f), 180f, ScaffoldCol);
            Fire(SM("Brazier"), "Brazier_화로", W(sx * 6.5f, 0.03f, 71.5f), true, ColBrazier);
            SP(SM("BannerPole"), "Banner_깃발", W(sx * 9f, 0.03f, 72.5f), 0f, ColPole);
        }
        // 가운데 횃불 길
        foreach (float z in new[] { -82f, -70f, -58f, -46f, -34f, -22f, -14f, 11f, 22f, 33f, 44f, 55f, 66f })
            foreach (float sx in new[] { -1f, 1f })
                Fire(SM("StandTorch"), "Torch_횃불", W(sx * 4.2f, 0.03f, z), (z > 0 ? sx > 0 : sx < 0) && (Mathf.RoundToInt(z) % 2 == 0), ColTorch);

        // 고원 양옆 목책·거마·깃발
        Row(SM("Palisade"), "Palisade_목책", new Vector3(-84, 0, -24), new Vector3(-20, 0, -15), 4f, ColPalisade, p => Mathf.Abs(p.x + 64f) < 4f || Mathf.Abs(p.x + 30f) < 4f, 3f);
        Row(SM("Palisade"), "Palisade_목책", new Vector3(20, 0, -15), new Vector3(84, 0, -24), 4f, ColPalisade, p => Mathf.Abs(p.x - 64f) < 4f || Mathf.Abs(p.x - 30f) < 4f, 3f);
        foreach (var p in new[] { new Vector3(-12, 0, -26), new Vector3(12, 0, -26), new Vector3(-20, 0, 16), new Vector3(20, 0, 16), new Vector3(-34, 0, 24), new Vector3(34, 0, 24) })
            SP(SM("Cheval"), "Cheval_거마", W(p.x, 0.03f, p.z), Rnd(-25, 25), ColCheval);
        foreach (var p in new[] { new Vector3(-26, 0, -34), new Vector3(26, 0, -34), new Vector3(-36, 0, -12.5f), new Vector3(36, 0, -12.5f), new Vector3(-70, 0, -12.5f), new Vector3(70, 0, -12.5f) })
            SP(SM("BannerPole"), "Banner_깃발", W(p.x, 0.03f, p.z), Rnd(-20, 20), ColPole);
        foreach (var p in new[] { new Vector3(-16, 0, 28), new Vector3(18, 0, 30) })
        {
            PlaceCrate(cur, LoadModel("Crate"), null, W(p.x, 0.03f, p.z), 2);
            SP(SM("Barrel"), "Barrel_술통", W(p.x + 1.4f, 0.03f, p.z), 0f, ColBarrel);
        }

        // 검은 벼랑 (경계 바깥) + 벼랑 소나무
        foreach (float sx in new[] { -1f, 1f })
        {
            Crag(SM("CliffA"), "Cliff_벼랑", W(sx * 100f, -4, -50), sx * 20f, new Vector3(2f, 1.8f, 2.6f));
            Crag(SM("CliffB"), "Cliff_벼랑", W(sx * 102f, -4, 0), sx * 70f, new Vector3(2f, 2.2f, 2.2f));
            Crag(SM("CliffC"), "Cliff_벼랑", W(sx * 100f, -4, 46), sx * 140f, new Vector3(2.4f, 1.9f, 2.4f));
            Crag(SM("CliffA"), "Cliff_벼랑", W(sx * 40f, -6, 100), 0f, new Vector3(3f, 2.4f, 2f), collide: false);
            Crag(SM("CliffB"), "Cliff_벼랑", W(sx * 46f, -40, -2), sx * 90f, new Vector3(1.6f, 1.3f, 1.2f), collide: false);
            foreach (float x in new[] { 14f, 46f, 80f })
                SP(SM("PineCliff"), "PineCliff_벼랑솔", W(sx * x, 0.03f, -10.8f), Rnd(0, 360), B(0, 1.5f, 0, 0.5f, 3f, 0.5f));
            SP(SM("PineCliff"), "PineCliff_벼랑솔", W(sx * 40f, 0.03f, 7f), Rnd(0, 360), B(0, 1.5f, 0, 0.5f, 3f, 0.5f));
        }
        Crag(SM("CliffC"), "Cliff_벼랑", W(0, -6, 106), 0f, new Vector3(3.4f, 2.6f, 2f), collide: false);

        // 바깥: 고원과 앞마당을 군영·폐허·바위로
        Keep(-10, 10, -100, 100);
        Keep(-46, 46, -44, 36);
        Keep(-100, 100, -18, 14);
        Keep(-100, 100, 64, 100);
        Keep(-6, 6, -78, -62);
        FillZones(190f, 170f, 25f, (x, z) => z < -18f ? 0.03f : float.NaN, 0.2f, PineTrees,
                  (Zone.MilCamp, 0.3f), (Zone.Outcrop, 0.3f), (Zone.Grove, 0.2f), (Zone.Ruins, 0.2f));
        FillZones(190f, 170f, 25f, (x, z) => z > 14f && z < 64f ? 0.03f : float.NaN, 0.15f, PineTrees,
                  (Zone.MilCamp, 0.55f), (Zone.Ruins, 0.25f), (Zone.Outcrop, 0.2f));
        PeakRing(14, 180f, 250f, 1.6f, 2.8f, -30f);
        return map;
    }

    // ------------------------------------------------------------------ 5 쇠사슬 잔도 (190 x 180)
    static StageMap Stage5(Transform parent)
    {
        var map = BeginMap(parent, 5, "쇠사슬잔도", 190f, 180f, Vector3.zero, 0f);
        map.fallY = -12f;
        map.navBounds = new Bounds(O + new Vector3(0, 4f, 0), new Vector3(198f, 40f, 188f));
        Mood(map, new Vector3(28f, 15f, 0), new Color(0.72f, 0.74f, 0.82f), 0.62f,
              new Color(0.36f, 0.38f, 0.44f), new Color(0.32f, 0.32f, 0.34f), new Color(0.16f, 0.15f, 0.15f),
              new Color(0.40f, 0.42f, 0.46f), 26f, 190f, new Color(0.3f, 0.32f, 0.38f), new Color(0.25f, 0.25f, 0.27f), 0.6f, 1.2f);
        CloudSea(-20f, new Color(0.38f, 0.40f, 0.44f));

        // 돌기둥 섬: 네 줄 (엇갈려 놓아 줄 사이를 지그재그로 잇는다)
        var rows = new (float z, float[] xs)[]
        {
            (-70f, new[] { -64f, -28f, 8f, 44f, 76f }),
            (-38f, new[] { -48f, -12f, 26f, 62f }),
            (-6f, new[] { -70f, -34f, 2f, 38f, 72f }),
            (24f, new[] { -52f, -16f, 20f, 56f }),
        };
        var isles = new List<Vector3>();
        var radius = new List<float>();
        var rowOf = new List<int>();
        var mesa = SM("Mesa");
        for (int r = 0; r < rows.Length; r++)
            foreach (float x in rows[r].xs)
            {
                var c = new Vector3(x + Rnd(-3f, 3f), 0, rows[r].z + Rnd(-3f, 3f));
                float rad = Rnd(10f, 13f);
                isles.Add(c); radius.Add(rad); rowOf.Add(r);
                Crag(mesa, "Mesa_돌기둥섬", W(c.x, 0, c.z), Rnd(0, 360), new Vector3(rad / 12.5f, 1f, rad / 12.5f), true, true);
            }
        // 끝: 요새 단
        SlabTop("Fort_Rock", "Rock", -92, 92, 46, 100, 0f, 45f, walk: false);
        SlabTop("Fort_박석", "Paving", -92, 92, 46.6f, 100, 0.03f, 0.08f);

        // 다리: 같은 줄 이웃끼리 + 아래 줄의 가장 가까운 두 섬 + 마지막 줄에서 요새 단으로
        var linked = new HashSet<(int, int)>();
        void Link(int a, int b)
        {
            if (a > b) { int t = a; a = b; b = t; }
            if (!linked.Add((a, b))) return;
            Vector3 pa = isles[a], pb = isles[b];
            Vector3 dd = (pb - pa).normalized;
            Bridge(pa + dd * radius[a] * 0.66f, pb - dd * radius[b] * 0.66f, true);
        }
        for (int i = 0; i < isles.Count; i++)
        {
            if (i + 1 < isles.Count && rowOf[i + 1] == rowOf[i]) Link(i, i + 1);
            if (rowOf[i] == 0) continue;
            var below = new List<int>();
            for (int j = 0; j < isles.Count; j++) if (rowOf[j] == rowOf[i] - 1) below.Add(j);
            below.Sort((p, q) => Vector3.Distance(isles[p], isles[i]).CompareTo(Vector3.Distance(isles[q], isles[i])));
            for (int k = 0; k < Mathf.Min(2, below.Count); k++) Link(i, below[k]);
        }
        for (int i = 0; i < isles.Count; i++)
            if (rowOf[i] == rows.Length - 1)
                Bridge(new Vector3(isles[i].x, 0, isles[i].z + radius[i] * 0.66f), new Vector3(isles[i].x, 0, 47.4f), true);
        map.spawn.position = W(isles[0].x, 0.05f, isles[0].z);
        map.spawn.rotation = Quaternion.LookRotation((isles[6] - isles[0]).normalized);

        // 섬마다 횃불 · 깃발 · 짐, 몇 섬엔 망루·비계
        for (int i = 0; i < isles.Count; i++)
        {
            Vector3 c = isles[i];
            float rr = radius[i];
            float a = Rnd(0, Mathf.PI * 2);
            Fire(SM("StandTorch"), "Torch_횃불", W(c.x + Mathf.Cos(a) * rr * 0.55f, 0.02f, c.z + Mathf.Sin(a) * rr * 0.55f), i % 3 == 0, ColTorch);
            Fire(SM("StandTorch"), "Torch_횃불", W(c.x - Mathf.Cos(a) * rr * 0.55f, 0.02f, c.z - Mathf.Sin(a) * rr * 0.55f), false, ColTorch);
            SP(SM("BannerPole"), "Banner_깃발", W(c.x + Mathf.Sin(a) * rr * 0.5f, 0.02f, c.z - Mathf.Cos(a) * rr * 0.5f), Rnd(0, 360), ColPole);
            if (i % 4 == 1) SP(SM("Rubble"), "Rubble_돌무더기", W(c.x - Mathf.Sin(a) * 3f, 0.02f, c.z + Mathf.Cos(a) * 3f), Rnd(0, 360), ColRubble);
            if (i % 4 == 3) { PlaceCrate(cur, LoadModel("Crate"), null, W(c.x - Mathf.Sin(a) * 3.5f, 0.02f, c.z + Mathf.Cos(a) * 3.5f), 2); }
            if (i == 7 || i == 12) SP(SM("Watchtower"), "Watchtower_망루", W(c.x + 4f, 0.02f, c.z + 3f), 200f, WatchtowerCol);
            if (i == 3 || i == 10) SP(SM("Scaffold"), "Scaffold_비계", W(c.x - 3f, 0.02f, c.z + 2f), 30f, ScaffoldCol);
        }

        // 요새 (z 84)
        SP(SM("FortGate"), "FortGate_관문", W(0, 0.03f, 84f), 180f, B(0, 5.6f, 0, 16f, 11.2f, 5f));
        foreach (float sx in new[] { -1f, 1f })
        {
            SP(SM("FortTower"), "FortTower_성루", W(sx * 12.5f, 0.03f, 84.5f), 180f, FortTowerCol);
            for (int k = 0; k < 7; k++) SP(SM("FortWall"), "FortWall_성벽", W(sx * (21.5f + 10f * k), 0.03f, 84.5f), 180f, ColFortWall);
            SP(SM("FortTower"), "FortTower_성루", W(sx * 48f, 0.03f, 84.5f), 180f, FortTowerCol);
            SP(SM("FortTower"), "FortTower_성루", W(sx * 90f, 0.03f, 84.5f), 180f, FortTowerCol);
            SP(SM("Scaffold"), "Scaffold_비계", W(sx * 26f, 0.03f, 80.8f), 180f, ScaffoldCol);
            SP(SM("Scaffold"), "Scaffold_비계", W(sx * 62f, 0.03f, 80.8f), 180f, ScaffoldCol);
            for (int k = 0; k < 6; k++)
                Fire(SM("StandTorch"), "Torch_횃불", W(sx * (6f + 14f * k), 0.03f, 52f), k == 0, ColTorch);
            Fire(SM("Brazier"), "Brazier_화로", W(sx * 6.5f, 0.03f, 79.5f), true, ColBrazier);
        }

        // 쇠사슬 (가장자리 섬에서 먼 바위로) · 아래로 꺼진 돌기둥들 · 먼 봉우리
        ChainSpan(new Vector3(-76, 0.3f, -70), new Vector3(-120, 26, -92));
        ChainSpan(new Vector3(88, 0.3f, -70), new Vector3(126, 22, -60));
        ChainSpan(new Vector3(-82, 0.3f, -6), new Vector3(-126, 24, 10));
        ChainSpan(new Vector3(84, 0.3f, -6), new Vector3(126, 30, 14));
        ChainSpan(new Vector3(-90, 9f, 80), new Vector3(-126, 34, 70));
        ChainSpan(new Vector3(90, 9f, 80), new Vector3(126, 30, 96));
        for (int k = 0; k < 16; k++)
        {
            float a = k / 16f * Mathf.PI * 2f, r = Rnd(110f, 160f);
            float s = Rnd(0.6f, 1.2f);
            Crag(mesa, "Mesa_먼돌기둥", W(Mathf.Cos(a) * r, Rnd(-14f, 10f), Mathf.Sin(a) * r), Rnd(0, 360), new Vector3(s, 1f, s), false);
        }

        // 요새 단 안쪽: 군영·폐허
        Keep(-100, 100, -100, 50);
        Keep(-10, 10, 46, 100);
        Keep(-100, 100, 74, 100);
        FillZones(190f, 180f, 22f, (x, z) => z > 50f && z < 74f ? 0.03f : float.NaN, 0.25f, PineTrees,
                  (Zone.MilCamp, 0.5f), (Zone.Ruins, 0.3f), (Zone.Outcrop, 0.2f));
        PeakRing(10, 200f, 270f, 2.0f, 3.4f, -25f);
        return map;
    }

    // ------------------------------------------------------------------ 6 천마 본전 (200 x 190)
    static StageMap Stage6(Transform parent)
    {
        var map = BeginMap(parent, 6, "천마본전", 200f, 190f, new Vector3(0, 0.05f, -84f), 0f);
        map.fallY = -14f;
        Mood(map, new Vector3(14f, -150f, 0), new Color(1f, 0.55f, 0.42f), 0.75f,
              new Color(0.40f, 0.33f, 0.36f), new Color(0.34f, 0.28f, 0.28f), new Color(0.15f, 0.12f, 0.12f),
              new Color(0.36f, 0.30f, 0.32f), 30f, 240f, new Color(0.55f, 0.28f, 0.26f), new Color(0.22f, 0.2f, 0.22f), 0.75f, 1.6f);
        CloudSea(-22f, new Color(0.34f, 0.30f, 0.33f));

        // 광장 · 본전 단 · 양옆 뜰 · 뒤 바위 · 계단
        SlabTop("Plaza_Rock", "Stone_Dark", -100, 100, -100, 30, 0f, 30f, walk: false);
        SlabTop("Plaza_박석", "Paving", -100, 100, -100, 30, 0.03f, 0.08f);
        SlabTop("Dais_단", "Stone_Dark", -50, 50, 30, 62, 3f, 33f, walk: false);
        SlabTop("Dais_박석", "Paving", -50, 50, 30, 62, 3.03f, 0.08f);
        foreach (float sx in new[] { -1f, 1f })
        {
            SlabTop("SideCourt_뜰", "Stone_Dark", sx * 50f, sx * 100f, 30, 100, 0f, 30f, walk: false);
            SlabTop("SideCourt_박석", "Paving", sx * 50f, sx * 100f, 30, 100, 0.03f, 0.08f);
        }
        SlabTop("BackRock", "Rock", -50, 50, 62, 100, 6f, 40f, walk: false);
        Stairs("Stairs_큰계단", "Stone_Light", 0f, 18f, 24f, 30.1f, 0f, 3f);
        Stairs("Stairs_옆계단", "Stone_Light", -40f, 5f, 24f, 30.1f, 0f, 3f);
        Stairs("Stairs_옆계단", "Stone_Light", 40f, 5f, 24f, 30.1f, 0f, 3f);

        // 의식진
        var ritualTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArchTexDir}/Ritual.png");
        var rm = new Material(Shader.Find("Legacy Shaders/Transparent/Diffuse")) { mainTexture = ritualTex, color = Color.white };
        string rp = $"{StageMatDir}/Ritual.mat";
        AssetDatabase.DeleteAsset(rp);
        AssetDatabase.CreateAsset(rm, rp);
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = "Ritual_의식진";
        q.transform.SetParent(cur);
        q.transform.SetPositionAndRotation(W(0, 0.09f, -20f), Quaternion.Euler(90f, 0f, 0f));
        q.transform.localScale = new Vector3(46f, 46f, 1f);
        Object.DestroyImmediate(q.GetComponent<Collider>());
        q.GetComponent<Renderer>().sharedMaterial = rm;
        q.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // 본전 (어두운 회벽) · 성루 · 석상
        var hall = SP(LoadModel("Hall"), "Hall_천마본전", W(0, 3.03f, 46f), 180f,
                      B(0, 3.25f, 0, 22f, 6.5f, 11f), B(0, 7.7f, 0, 24.4f, 1.4f, 13.4f), B(0, 9.6f, 0, 14f, 2.2f, 6f), B(0, 11.0f, 0, 16.4f, 1.2f, 8.4f));
        DarkPlaster(hall);
        foreach (float sx in new[] { -1f, 1f })
        {
            SP(SM("FortTower"), "FortTower_성루", W(sx * 36f, 3.03f, 52f), 180f, new Vector3(0.7f, 0.7f, 0.7f), B(0, 4.65f, 0, 5.6f, 9.3f, 5.6f), B(0, 11.9f, 0, 6.2f, 1.4f, 6.2f));
            SP(SM("Statue"), "Statue_수문마상", W(sx * 12f, 3.03f, 32.5f), 180f, ColStatue0, ColStatue1);
            foreach (float z in new[] { -70f, -58f })
                SP(SM("Statue"), "Statue_수문마상", W(sx * 12f, 0.03f, z), 180f, ColStatue0, ColStatue1);
            Fire(SM("Brazier"), "Brazier_화로", W(sx * 11f, 0.03f, 22.5f), true, ColBrazier);
            Fire(SM("Brazier"), "Brazier_화로", W(sx * 12f, 0.03f, -64f), true, ColBrazier);
            // 양옆 뜰: 어두운 전각 · 정자 · 화로
            var side = SP(LoadModel("House"), "House_곁채", W(sx * 72f, 0.03f, 48f), sx > 0 ? -90f : 90f, HouseCol);
            DarkPlaster(side);
            SP(LoadModel("Pavilion"), "Pavilion_정자", W(sx * 74f, 0.03f, 78f), 0f,
               B(0, 0.15f, 0, 4.2f, 0.3f, 4.2f), B(1.8f, 1.7f, 1.8f, 0.25f, 2.8f, 0.25f), B(-1.8f, 1.7f, 1.8f, 0.25f, 2.8f, 0.25f),
               B(1.8f, 1.7f, -1.8f, 0.25f, 2.8f, 0.25f), B(-1.8f, 1.7f, -1.8f, 0.25f, 2.8f, 0.25f), B(0, 3.6f, 0, 5.2f, 1.0f, 5.2f));
            Fire(SM("Cauldron"), "Cauldron_향로", W(sx * 62f, 0.03f, 64f), true, B(0, 1.0f, 0, 2.2f, 2.0f, 2.2f));
        }
        // 향로 여섯 (의식진 둘레)
        for (int k = 0; k < 6; k++)
        {
            float a = (30f + 60f * k) * Mathf.Deg2Rad;
            Fire(SM("Cauldron"), "Cauldron_향로", W(Mathf.Cos(a) * 28f, 0.03f, -20f + Mathf.Sin(a) * 28f), true, B(0, 1.0f, 0, 2.2f, 2.0f, 2.2f));
        }
        SP(SM("Paifang"), "Paifang_패루", W(0, 0.03f, -76f), 180f, B(-5f, 3.5f, 0, 1.0f, 7f, 1.6f), B(-1.8f, 3.7f, 0, 1.0f, 7.4f, 1.6f),
           B(1.8f, 3.7f, 0, 1.0f, 7.4f, 1.6f), B(5f, 3.5f, 0, 1.0f, 7f, 1.6f), B(0, 7.4f, 0, 12f, 1.6f, 2.8f));
        foreach (float z in new[] { -80f, -60f, -40f, -20f, 0f, 20f })
            foreach (float sx in new[] { -1f, 1f })
                SP(SM("BannerPole"), "Banner_깃발", W(sx * 88f, 0.03f, z), sx > 0 ? 180f : 0f, ColPole);
        foreach (float sx in new[] { -1f, 1f })
            foreach (float z in new[] { 36f, 46f, 56f })
                SP(SM("BannerPole"), "Banner_깃발", W(sx * 46f, 3.03f, z), sx > 0 ? 180f : 0f, ColPole);

        // 난간 (광장 둘레 · 단 둘레)
        Row(SM("Balustrade"), "Balustrade_난간", new Vector3(-92, 0, -93.2f), new Vector3(92, 0, -93.2f), 4f, ColBalustrade, p => Mathf.Abs(p.x) < 4f);
        foreach (float sx in new[] { -1f, 1f })
        {
            Row(SM("Balustrade"), "Balustrade_난간", new Vector3(sx * 92.2f, 0, -93), new Vector3(sx * 92.2f, 0, 93), 4f, ColBalustrade);
            Row(SM("Balustrade"), "Balustrade_난간", new Vector3(sx * 50.2f, 3, 31), new Vector3(sx * 50.2f, 3, 62), 4f, ColBalustrade);
            Row(SM("Balustrade"), "Balustrade_난간", new Vector3(sx * 52f, 0, 93.2f), new Vector3(sx * 92f, 0, 93.2f), 4f, ColBalustrade);
        }
        Row(SM("Balustrade"), "Balustrade_난간", new Vector3(-50, 3, 29.8f), new Vector3(50, 3, 29.8f), 4f, ColBalustrade, p => Mathf.Abs(p.x) < 9.5f || Mathf.Abs(Mathf.Abs(p.x) - 40f) < 3f);

        // 쇠사슬 · 뒤 바위 · 먼 봉우리
        ChainSpan(new Vector3(-92, 1.2f, -93), new Vector3(-130, 30, -120));
        ChainSpan(new Vector3(92, 1.2f, -93), new Vector3(130, 32, -118));
        ChainSpan(new Vector3(-92, 1.2f, 90), new Vector3(-130, 28, 112));
        ChainSpan(new Vector3(92, 1.2f, 90), new Vector3(130, 34, 108));
        Crag(SM("CliffC"), "Cliff_뒷바위", W(0, -4, 112), 0f, new Vector3(4f, 2.4f, 2f), collide: false);
        Crag(SM("CliffA"), "Cliff_뒷바위", W(-50, -4, 108), 30f, new Vector3(3f, 2f, 2f), collide: false);
        Crag(SM("CliffB"), "Cliff_뒷바위", W(52, -4, 108), -30f, new Vector3(3f, 2.2f, 2f), collide: false);

        // 바깥: 광장 네 귀퉁이와 양옆 뜰에 사당·폐허
        Keep(-20, 20, -100, 30);
        Keep(-34, 34, -50, 10);
        Keep(-58, 58, 20, 100);
        Keep(60, 84, 38, 58); Keep(-84, -60, 38, 58);
        Keep(66, 82, 70, 86); Keep(-82, -66, 70, 86);
        Keep(-94, 94, -100, -88); Keep(84, 100, -100, 100); Keep(-100, -84, -100, 100);
        FillZones(200f, 190f, 24f, (x, z) => (z < 26f || Mathf.Abs(x) > 52f) ? 0.03f : float.NaN, 0.35f, new[] { LoadModel("TreePine") },
                  (Zone.Shrine, 0.7f), (Zone.Ruins, 0.3f));
        PeakRing(12, 200f, 270f, 1.8f, 3.0f, -30f);
        return map;
    }
}
