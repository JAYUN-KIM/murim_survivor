using System.Collections.Generic;
using Murim;
using Murim.Combat;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 넓힌 단계 맵의 바깥을 채우는 도구 (2026-12-12, 맵을 가로세로 약 3배로 넓히며).
/// 손으로 짠 가운데(핵심 구역)는 그대로 두고, 둘레를 칸(약 26m)으로 나눠 칸마다 그 맵에 맞는 작은 구역 하나를 놓는다:
///   마을(집·헛간·울타리·짐) · 숲 · 바위 무더기 · 폐허 · 산채 야영지 · 군영 · 사당.
/// 비워 두는 칸도 섞어 싸울 자리를 남긴다. 지켜야 할 곳(길·다리·계단·핵심 구역)은 Keep으로 막는다.
/// </summary>
public static partial class MovementTestBuilder
{
    enum Zone { Hamlet, Grove, Outcrop, Ruins, Camp, MilCamp, Shrine }

    static readonly List<Rect> kept = new List<Rect>();
    static int lightBudget;

    /// <summary>구역을 놓지 않을 곳 (맵 좌표 직사각형)</summary>
    static void Keep(float x0, float x1, float z0, float z1) => kept.Add(Rect.MinMaxRect(Mathf.Min(x0, x1), Mathf.Min(z0, z1), Mathf.Max(x0, x1), Mathf.Max(z0, z1)));

    static bool Free(float x, float z, float r)
    {
        foreach (var b in kept)
            if (x > b.xMin - r && x < b.xMax + r && z > b.yMin - r && z < b.yMax + r) return false;
        return true;
    }

    /// <summary>
    /// 칸마다 구역 하나. groundY(x, z) = 그 자리 바닥 높이 (놓을 수 없으면 NaN). 칸 네 귀퉁이 높이가 같아야 놓는다.
    /// </summary>
    static void FillZones(float w, float d, float cell, System.Func<float, float, float> groundY, float emptyChance, GameObject[] trees, params (Zone kind, float weight)[] kinds)
    {
        float total = 0f;
        foreach (var k in kinds) total += k.weight;
        for (float gx = -w / 2 + cell / 2; gx <= w / 2 - cell / 2 + 0.01f; gx += cell)
            for (float gz = -d / 2 + cell / 2; gz <= d / 2 - cell / 2 + 0.01f; gz += cell)
            {
                float cx = gx + Rnd(-cell * 0.18f, cell * 0.18f), cz = gz + Rnd(-cell * 0.18f, cell * 0.18f);
                if (srng.NextDouble() < emptyChance) continue;
                if (!Free(cx, cz, 8.5f)) continue;
                float y = groundY(cx, cz);
                if (float.IsNaN(y)) continue;
                bool flat = true;
                foreach (var o in new[] { new Vector2(7, 7), new Vector2(-7, 7), new Vector2(7, -7), new Vector2(-7, -7) })
                {
                    float yy = groundY(cx + o.x, cz + o.y);
                    if (float.IsNaN(yy) || Mathf.Abs(yy - y) > 0.05f) { flat = false; break; }
                }
                if (!flat) continue;
                float pick = Rnd(0f, total);
                Zone kind = kinds[0].kind;
                foreach (var k in kinds) { if (pick < k.weight) { kind = k.kind; break; } pick -= k.weight; }
                float yaw = 90f * srng.Next(4) + Rnd(-12f, 12f);
                PlaceZone(kind, cx, y, cz, yaw, trees);
                Keep(cx - 8.5f, cx + 8.5f, cz - 8.5f, cz + 8.5f);
            }
    }

    /// <summary>구역 가운데 기준 (ox, oz)만큼 떨어진 자리 (구역이 yaw만큼 돌아 있다)</summary>
    static Vector3 ZP(float cx, float y, float cz, float yaw, float ox, float oz)
    {
        var v = Quaternion.Euler(0, yaw, 0) * new Vector3(ox, 0, oz);
        return W(cx + v.x, y + 0.02f, cz + v.z);
    }

    static readonly Box ColBarrel = B(0, 0.45f, 0, 0.75f, 0.9f, 0.75f);
    static readonly Box ColJar = B(0, 0.42f, 0, 0.7f, 0.85f, 0.7f);
    static readonly Box ColTable = B(0, 0.42f, 0, 1.9f, 0.85f, 2.0f);
    static readonly Box ColCheval = B(0, 0.6f, 0, 2.6f, 1.2f, 1.6f);
    static readonly Box ColTorch = B(0, 1.1f, 0, 0.3f, 2.2f, 0.3f);
    static readonly Box ColBrazier = B(0, 0.7f, 0, 1.1f, 1.4f, 1.1f);
    static readonly Box ColRubble = B(0, 0.25f, 0, 1.6f, 0.5f, 1.6f);
    static readonly Box ColTrunk = B(0, 1.7f, 0, 0.5f, 3.4f, 0.5f);
    static readonly Box ColStatue0 = B(0, 0.6f, 0, 2.2f, 1.2f, 2.2f);
    static readonly Box ColStatue1 = B(0, 2.9f, 0, 1.4f, 3.4f, 1.0f);
    static readonly Box ColLantern = B(0, 0.95f, 0, 0.5f, 1.9f, 0.5f);
    static readonly Box ColRack = B(0, 0.8f, 0, 2.4f, 1.6f, 0.45f);

    static bool Chance(double p) => srng.NextDouble() < p;

    static void PlaceZone(Zone kind, float cx, float y, float cz, float yaw, GameObject[] trees)
    {
        GameObject Tree() => trees[srng.Next(trees.Length)];
        switch (kind)
        {
            case Zone.Hamlet:
            {
                // 집 한 채(또는 헛간) + 작은 헛간 + 울타리 + 짐 + 나무
                if (Chance(0.55)) SP(LoadModel("House"), "House_민가", ZP(cx, y, cz, yaw, -1.5f, 2f), yaw + 180f, HouseCol);
                else SP(SM("Hut"), "Hut_헛간", ZP(cx, y, cz, yaw, -1.5f, 2f), yaw + 180f, HutCol);
                if (Chance(0.5)) SP(SM("Hut"), "Hut_헛간", ZP(cx, y, cz, yaw, 6.5f, 1f), yaw + 90f, HutCol);
                for (int k = 0; k < 2; k++)
                    SP(SM("Fence"), "Fence_울타리", ZP(cx, y, cz, yaw, -4f + 4.2f * k, -6.5f), yaw + Rnd(-5, 5), ColFence);
                if (Chance(0.6)) SP(SM("TableBench"), "TableBench_탁자", ZP(cx, y, cz, yaw, 4f, -4f), yaw + Rnd(-20, 20), ColTable);
                SP(SM("Barrel"), "Barrel_술통", ZP(cx, y, cz, yaw, -6.5f, -2.5f), Rnd(0, 360), ColBarrel);
                SP(SM("Jar"), "Jar_항아리", ZP(cx, y, cz, yaw, -6.2f, -1.2f), Rnd(0, 360), ColJar);
                if (Chance(0.4)) SP(SM("Cart"), "Cart_수레", ZP(cx, y, cz, yaw, 6f, -6f), yaw + Rnd(-40, 40), B(0, 0.75f, 0, 1.8f, 1.5f, 2.6f));
                SP(Tree(), "Tree_나무", ZP(cx, y, cz, yaw, 7.5f, 7f), Rnd(0, 360), Vector3.one * Rnd(0.9f, 1.3f), ColTrunk);
                break;
            }
            case Zone.Grove:
            {
                int n = srng.Next(5, 10);
                for (int k = 0; k < n; k++)
                {
                    float a = Rnd(0, Mathf.PI * 2), r = Rnd(1.5f, 8f);
                    SP(Tree(), "Tree_숲", ZP(cx, y, cz, 0, Mathf.Cos(a) * r, Mathf.Sin(a) * r), Rnd(0, 360), Vector3.one * Rnd(0.9f, 1.6f), ColTrunk);
                }
                if (Chance(0.4)) RockProp(cur, LoadModel("Rock"), "Rock_바위", ZP(cx, y, cz, yaw, Rnd(-3, 3), Rnd(-3, 3)), new Vector3(Rnd(1.5f, 2.5f), Rnd(0.8f, 1.4f), Rnd(1.5f, 2.5f)));
                break;
            }
            case Zone.Outcrop:
            {
                var rock = LoadModel("Rock");
                int n = srng.Next(2, 4);
                for (int k = 0; k < n; k++)
                    RockProp(cur, rock, "Rock_바위", ZP(cx, y - 0.02f, cz, yaw, Rnd(-5, 5), Rnd(-5, 5)), new Vector3(Rnd(2f, 4f), Rnd(1.2f, 2.6f), Rnd(2f, 3.5f)));
                SP(SM("Rubble"), "Rubble_돌무더기", ZP(cx, y, cz, yaw, Rnd(-6, 6), Rnd(-6, 6)), Rnd(0, 360), ColRubble);
                if (Chance(0.6)) SP(SM("PineCliff"), "PineCliff_벼랑솔", ZP(cx, y, cz, yaw, Rnd(-6, 6), Rnd(-6, 6)), Rnd(0, 360), B(0, 1.5f, 0, 0.5f, 3f, 0.5f));
                break;
            }
            case Zone.Ruins:
            {
                // ㄱ자로 허물어진 돌담 + 돌무더기 + 쓰러진 깃발대
                for (int k = 0; k < 3; k++)
                    SP(SM("RuinWall"), "RuinWall_돌담", ZP(cx, y, cz, yaw, -4f + 4f * k, 4f), yaw + Rnd(-6, 6), ColRuin);
                for (int k = 0; k < 2; k++)
                    SP(SM("RuinWall"), "RuinWall_돌담", ZP(cx, y, cz, yaw, -6.2f, 1.8f - 4f * k), yaw + 90f + Rnd(-6, 6), ColRuin);
                SP(SM("Rubble"), "Rubble_돌무더기", ZP(cx, y, cz, yaw, 3f, -2f), Rnd(0, 360), ColRubble);
                SP(SM("Rubble"), "Rubble_돌무더기", ZP(cx, y, cz, yaw, -2f, -5f), Rnd(0, 360), ColRubble);
                if (Chance(0.5)) SP(Tree(), "Tree_나무", ZP(cx, y, cz, yaw, 5f, 6f), Rnd(0, 360), Vector3.one * Rnd(0.9f, 1.3f), ColTrunk);
                break;
            }
            case Zone.Camp:
            {
                // 산채 야영지: 판잣집(가끔 산채 집) + 반쯤 두른 목책 + 화로 + 거마 + 깃발 + 짐
                if (Chance(0.3)) SP(SM("Lodge"), "Lodge_산채집", ZP(cx, y, cz, yaw, 0f, 3f), yaw + 180f, LodgeCol);
                else SP(SM("Hut"), "Hut_판잣집", ZP(cx, y, cz, yaw, 0f, 3f), yaw + 180f, HutCol);
                for (int k = 0; k < 3; k++)
                    SP(SM("Palisade"), "Palisade_목책", ZP(cx, y, cz, yaw, 8f, 4f - 4.2f * k), yaw + 90f + Rnd(-4, 4), ColPalisade);
                Fire(SM("Brazier"), "Brazier_화로", ZP(cx, y, cz, yaw, -2f, -4f), Chance(0.35), ColBrazier);
                SP(SM("Cheval"), "Cheval_거마", ZP(cx, y, cz, yaw, -6f, -6.5f), yaw + Rnd(-25, 25), ColCheval);
                SP(SM("BannerPole"), "Banner_깃발", ZP(cx, y, cz, yaw, 4.5f, -3f), Rnd(-30, 30), ColPole);
                PlaceCrate(cur, LoadModel("Crate"), null, ZP(cx, y, cz, yaw, -6.5f, 2f), 1 + srng.Next(2));
                SP(SM("Barrel"), "Barrel_술통", ZP(cx, y, cz, yaw, -6.5f, 3.6f), 0f, ColBarrel);
                break;
            }
            case Zone.MilCamp:
            {
                // 군영: 망루 또는 비계 + 거마 줄 + 횃불 + 병기대 + 깃발 + 짐
                if (Chance(0.5)) SP(SM("Watchtower"), "Watchtower_망루", ZP(cx, y, cz, yaw, 3f, 3f), yaw + 180f, WatchtowerCol);
                else SP(SM("Scaffold"), "Scaffold_비계", ZP(cx, y, cz, yaw, 3f, 3f), yaw + 180f, ScaffoldCol);
                for (int k = 0; k < 3; k++)
                    SP(SM("Cheval"), "Cheval_거마", ZP(cx, y, cz, yaw, -5f + 3.2f * k, -6.5f), yaw + Rnd(-10, 10), ColCheval);
                Fire(SM("StandTorch"), "Torch_횃불", ZP(cx, y, cz, yaw, -4f, 0f), Chance(0.3), ColTorch);
                Fire(SM("StandTorch"), "Torch_횃불", ZP(cx, y, cz, yaw, 7.5f, -3f), false, ColTorch);
                SP(LoadModel("WeaponRack"), "WeaponRack_병기대", ZP(cx, y, cz, yaw, -5f, 4f), yaw, ColRack);
                SP(SM("BannerPole"), "Banner_깃발", ZP(cx, y, cz, yaw, -7f, -2f), Rnd(-30, 30), ColPole);
                PlaceCrate(cur, LoadModel("Crate"), null, ZP(cx, y, cz, yaw, 7f, 6f), 2);
                break;
            }
            case Zone.Shrine:
            {
                // 사당: 수문 석상 둘 + 화로 + 석등 + 깃발 (마교 광장)
                for (int s = -1; s <= 1; s += 2)
                {
                    SP(SM("Statue"), "Statue_석상", ZP(cx, y, cz, yaw, s * 4f, 2f), yaw + 180f, ColStatue0, ColStatue1);
                    SP(LoadModel("Lantern"), "Lantern_석등", ZP(cx, y, cz, yaw, s * 4f, -2.5f), 0f, ColLantern);
                    SP(SM("BannerPole"), "Banner_깃발", ZP(cx, y, cz, yaw, s * 7f, 4f), yaw, ColPole);
                }
                Fire(SM(Chance(0.5) ? "Cauldron" : "Brazier"), "Fire_향로", ZP(cx, y, cz, yaw, 0f, 0f), Chance(0.4), B(0, 0.9f, 0, 1.8f, 1.8f, 1.8f));
                break;
            }
        }
    }
}
