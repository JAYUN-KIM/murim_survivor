using UnityEngine;

namespace Murim.Combat
{
    /// <summary>한 번 휘두를 때 여러 번 맞히면 맞힐 때마다 모양이 바뀌는 검세</summary>
    public enum HitPattern
    {
        None,
        Split,      // 칠매검 마무리: 왼쪽·오른쪽으로 갈라지는 두 검격
        Plum24,     // 이십사수매화검법: 정면 찌르기 → 좌우 교차 → 넓은 부채꼴 개화
        Heaven36,   // 천하삼십육검: 정면 깊게 → 양옆 → 사방
        TaijiWisdom,// 태극혜검: 안쪽 원으로 끌어당기고 → 바깥 원으로 쓸어냄
    }

    /// <summary>좌클릭 연환의 한 동작</summary>
    public struct SwingDef
    {
        public string anim;   // 애니메이터 상태 이름 (Blender sword_author.py가 굽는 Atk_*)
        public float arc, range, damage, time, hitAt, knockback;
        public float gap;     // 한 번 휘두를 때 여러 번 맞히면 판정 사이 (휘두르는 시간 대비)
        public int hits;
        public bool thrust;   // 찌르기: 좁고 길게, 초승달 대신 빛의 바늘
        public bool spin;     // 몸을 한 바퀴 돌리는 원형 베기
        public float side;    // 옆으로 밀어내는 정도 (분령검·양의환검: 적을 좌우로 갈라 길을 낸다)
        public HitPattern pattern;
        public bool slam;     // 내려찍기: 맞힌 자리에 땅 충격파
        public bool parry;    // 받아넘기기 구간이 있는 동작 (회류반검)
    }

    /// <summary>문파 검법 하나 = 좌클릭 연환 전체. 문파마다 일반 5개 + 최종 비기 1개.</summary>
    public class SwordArt
    {
        public SwordPath sect;
        public int index;        // 1~5 일반 검법, 6 최종 비기
        public string name, hanja;
        public string move;      // 검의 움직임 (한 줄)
        public string use;       // 판정과 쓰임 (한 줄)
        public SwingDef[] swings;
        public bool loops;       // 마무리 뒤 쉬지 않고 1타로 (무당)
        public bool airFinisher; // 낙화검: 공중 좌클릭 = 마지막 사선 베기, 착지하면 원형 검기
        public bool airPlunge;   // 낙봉검: 공중 좌클릭 = 내려찍기, 착지 충격파
        public bool echo;        // 암향잔매검: 지나간 선에 0.2초 뒤 잔검
        public bool dashThrust;  // 암향잔매검: 공중 대시 뒤 첫 찌르기가 대시 방향으로 길게
        public bool triangle;    // 매화삼릉검: 칼끝이 정면에 삼각형
        public bool vLines;      // 천강봉로검: 바닥 V자 검흔 → 두 줄 충격파
        public float cooldown;   // 최종 비기 재사용 대기
        public bool IsUltimate => index == 6;
        /// <summary>연출 단계: 입문 1 ~ 비기 6. 낮을수록 수수하게, 배울수록 화려하게</summary>
        public int Tier => index;
        public string Id => $"{sect}:{index}";
    }

    public static class SwordArts
    {
        static SwingDef S(string anim, float arc, float dmg, float time = 1f, float range = 1f, float kb = 1f, float hitAt = 0.5f,
                          int hits = 1, float gap = 0.28f, bool thrust = false, bool spin = false, float side = 0f,
                          HitPattern pattern = HitPattern.None, bool slam = false, bool parry = false)
            => new SwingDef
            {
                anim = anim, arc = arc, damage = dmg, time = time, range = range, knockback = kb, hitAt = hitAt, hits = hits, gap = gap,
                thrust = thrust, spin = spin, side = side, pattern = pattern, slam = slam, parry = parry,
            };

        /// <summary>문파를 고르기 전 (자동 점검의 기본 3타)</summary>
        public static readonly SwordArt Basic = new SwordArt
        {
            sect = SwordPath.None, index = 0, name = "기본 검법", hanja = "",
            swings = new[]
            {
                S("Atk_B1", 120f, 1.0f, hitAt: 0.46f),
                S("Atk_B2", 140f, 1.1f, hitAt: 0.46f),
                S("Atk_B3", 360f, 1.8f, time: 1.45f, range: 1.15f, kb: 2.6f, spin: true, hitAt: 0.42f),
            },
        };

        // ================================================================== 화산 · 쾌검과 매화 (휘두르는 속도 ×1.15)
        public static readonly SwordArt[] Hwasan =
        {
            new SwordArt { sect = SwordPath.Hwasan, index = 1, name = "육합검", hanja = "六合劍",
                move = "사선 내려베기 → 정면 찌르기 → 짧은 올려베기. 세 동작 모두 고른 박자",
                use = "짧은 베기와 긴 칼끝의 거리 차이를 익히는 입문검",
                swings = new[]
                {
                    S("Atk_HA1", 110f, 1.0f, time: 1.05f),
                    S("Atk_HA2", 45f, 1.0f, time: 1.05f, range: 1.3f, thrust: true),
                    S("Atk_HA3", 110f, 1.15f, time: 1.05f),
                } },
            new SwordArt { sect = SwordPath.Hwasan, index = 2, name = "낙화검", hanja = "落花劍", airFinisher = true,
                move = "짧은 찌르기 → 바깥에서 안으로 베기 → 꽃잎을 떨구듯 사선 내려베기. 공중 좌클릭 = 사선 베기",
                use = "공중에서 벤 뒤 착지하면 발밑으로 작은 원형 검기. 담을 넘어 무리를 긁고 빠져나간다",
                swings = new[]
                {
                    S("Atk_HB1", 45f, 0.95f, time: 0.95f, range: 1.2f, thrust: true),
                    S("Atk_HB2", 130f, 1.0f, time: 0.95f),
                    S("Atk_HB3", 140f, 1.4f, time: 1.05f, kb: 1.4f),
                } },
            new SwordArt { sect = SwordPath.Hwasan, index = 3, name = "매화삼릉검", hanja = "梅花三凌劍", triangle = true,
                move = "오른쪽 아래→왼쪽 위 올려베기 → 반대 사선 내려베기 → 교차점으로 길게 찌르기",
                use = "칼끝이 정면에 삼각형을 그린다. 마지막 찌르기는 일렬로 선 적을 꿰뚫는다",
                swings = new[]
                {
                    S("Atk_HC1", 100f, 1.0f, time: 0.88f),
                    S("Atk_HC2", 100f, 1.0f, time: 0.88f),
                    S("Atk_HC3", 40f, 1.7f, time: 0.95f, range: 1.5f, kb: 1.5f, thrust: true),
                } },
            new SwordArt { sect = SwordPath.Hwasan, index = 4, name = "칠매검", hanja = "七梅劍",
                move = "찌르기 → 짧은 내려베기 → 두 번 찌르기 → 올려베기 → 좌우로 갈라지는 두 검격 (5동작 7타)",
                use = "칼끝을 좁게 모았다가 마지막에 양옆으로 벌려 전방 부채꼴을 덮는다",
                swings = new[]
                {
                    S("Atk_H1", 50f, 1.0f, range: 1.25f, kb: 1.2f, thrust: true),
                    S("Atk_H2", 110f, 0.9f),
                    S("Atk_H3", 50f, 0.8f, range: 1.25f, hits: 2, gap: 0.28f, thrust: true),
                    S("Atk_H4", 120f, 0.95f),
                    S("Atk_H5", 100f, 1.0f, time: 1.2f, range: 1.15f, kb: 1.6f, hitAt: 0.36f, hits: 2, gap: 0.2f, pattern: HitPattern.Split),
                } },
            new SwordArt { sect = SwordPath.Hwasan, index = 5, name = "암향잔매검", hanja = "暗香殘梅劍", echo = true, dashThrust = true,
                move = "낮게 찌르기 → 몸을 틀며 짧게 베기 → 반대편 올려베기 → 거두며 한 번 더 찌르기",
                use = "베고 0.2초 뒤 지나간 선에 잔검이 따라온다. 공중 대시 뒤 첫 찌르기는 길게 뻗는다",
                swings = new[]
                {
                    S("Atk_HE1", 45f, 1.0f, time: 0.9f, range: 1.3f, thrust: true),
                    S("Atk_HE2", 110f, 1.0f, time: 0.9f),
                    S("Atk_HE3", 120f, 1.05f, time: 0.9f),
                    S("Atk_HE4", 45f, 1.4f, time: 0.95f, range: 1.4f, kb: 1.4f, thrust: true),
                } },
            new SwordArt { sect = SwordPath.Hwasan, index = 6, name = "이십사수매화검법", hanja = "二十四手梅花劍法", cooldown = 10f,
                move = "칼끝을 한 박자 접었다가 정면 찌르기 → 좌우 교차 베기 → 넓은 부채꼴 개화",
                use = "연환의 마무리에서 발동. 붉은 검영이 스물네 갈래로 피어나 무리를 한꺼번에 덮는다",
                swings = new[]
                {
                    S("Atk_HS1", 170f, 2.0f, time: 1.75f, range: 1.6f, kb: 2.2f, hitAt: 0.3f, hits: 3, gap: 0.22f, pattern: HitPattern.Plum24),
                } },
        };

        // ================================================================== 종남 · 양손 중검과 충격파 (×0.85, 피해 ×1.6)
        public static readonly SwordArt[] Jongnam =
        {
            new SwordArt { sect = SwordPath.Jongnam, index = 1, name = "중악검", hanja = "重岳劍",
                move = "어깨 위에서 사선 내려베기 → 반대 사선으로 들어 올리기 → 정면 내려찍기",
                use = "마지막 내려찍기가 좁고 깊게 땅을 울려 정면의 적을 밀친다",
                swings = new[]
                {
                    S("Atk_J1", 150f, 1.0f, time: 1.1f, kb: 1.4f, hitAt: 0.52f),
                    S("Atk_J2", 170f, 1.1f, time: 1.1f, kb: 1.4f, hitAt: 0.52f),
                    S("Atk_J3", 70f, 1.8f, time: 1.5f, range: 1.15f, kb: 3f, hitAt: 0.55f, slam: true),
                } },
            new SwordArt { sect = SwordPath.Jongnam, index = 2, name = "분령검", hanja = "分嶺劍",
                move = "허리 높이로 크게 횡베기 → 검의 무게를 반대 다리로 받아 더 넓게 되베기",
                use = "적을 좌우로 밀어내 정면에 길을 낸다. 몰려든 적을 뚫고 나갈 때",
                swings = new[]
                {
                    S("Atk_JA1", 200f, 1.1f, time: 1.1f, range: 1.2f, kb: 1.6f, hitAt: 0.5f, side: 1f),
                    S("Atk_JA2", 240f, 1.5f, time: 1.3f, range: 1.35f, kb: 2.4f, hitAt: 0.5f, side: 1f),
                } },
            new SwordArt { sect = SwordPath.Jongnam, index = 3, name = "유운검법", hanja = "流雲劍法",
                move = "낮은 사선에서 들어 올리고 → 그 관성으로 어깨 위를 돌아 반대쪽 베기 → 골반을 돌려 길게 밀어 찌르기",
                use = "종남에서 연결이 가장 매끄럽다. 마지막 찌르기는 일렬로 겹친 적에 강하다",
                swings = new[]
                {
                    S("Atk_JB1", 150f, 1.0f, time: 0.95f, kb: 1.2f),
                    S("Atk_JB2", 170f, 1.05f, time: 0.95f, kb: 1.3f),
                    S("Atk_JB3", 45f, 1.7f, time: 1.0f, range: 1.5f, kb: 2.4f, thrust: true),
                } },
            new SwordArt { sect = SwordPath.Jongnam, index = 4, name = "낙봉검", hanja = "落峰劍", airPlunge = true,
                move = "아래에서 대검을 들어 올리고 → 양손으로 수직 내려찍기. 공중 좌클릭 = 발밑으로 내리꽂기",
                use = "착지점 가까이 강하고 바깥으로 갈수록 약한 충격파. 지붕과 담을 타는 이유",
                swings = new[]
                {
                    S("Atk_JC1", 140f, 1.1f, time: 1.1f, kb: 1.4f, hitAt: 0.52f),
                    S("Atk_JC2", 60f, 2.0f, time: 1.25f, range: 1.2f, kb: 3f, hitAt: 0.55f, slam: true),
                } },
            new SwordArt { sect = SwordPath.Jongnam, index = 5, name = "천강봉로검", hanja = "天罡封路劍", vLines = true,
                move = "왼쪽에서 가운데로 내려긋기 → 오른쪽에서 가운데로 내려긋기 → 두 검흔이 만나는 곳을 가로베기",
                use = "바닥에 V자 검흔이 생기고, 마지막 베기에 두 줄 충격파가 앞으로 뻗는다. 좁은 길을 틀어막는다",
                swings = new[]
                {
                    S("Atk_JD1", 90f, 1.1f, time: 1.05f, kb: 1.6f, hitAt: 0.52f),
                    S("Atk_JD2", 90f, 1.1f, time: 1.05f, kb: 1.6f, hitAt: 0.52f),
                    S("Atk_JD3", 200f, 1.6f, time: 1.2f, range: 1.15f, kb: 2.6f, hitAt: 0.52f),
                } },
            new SwordArt { sect = SwordPath.Jongnam, index = 6, name = "천하삼십육검", hanja = "天下三十六劍", cooldown = 12f,
                move = "대검을 어깨 높이로 끌어올려 체중을 싣고 → 몸통 전체를 돌려 넓게 베고 → 땅을 찍는다",
                use = "정면 깊게 → 양옆 → 사방으로 세 번의 충격. 바닥에 서른여섯 방위의 검흔이 번진다",
                swings = new[]
                {
                    S("Atk_JS1", 360f, 2.2f, time: 2.2f, range: 1.4f, kb: 3.4f, hitAt: 0.42f, hits: 3, gap: 0.14f, spin: true, pattern: HitPattern.Heaven36, slam: true),
                } },
        };

        // ================================================================== 무당 · 원을 잇는 검과 반격 (이어 벨수록 흐름)
        public static readonly SwordArt[] Mudang =
        {
            new SwordArt { sect = SwordPath.Mudang, index = 1, name = "소청검법", hanja = "小淸劍法", loops = true,
                move = "왼쪽으로 반원 베기 → 검끝을 낮춰 반대쪽 반원 → 아래에서 작은 원을 그리며 올려베기 (첫 자세로 돌아옴)",
                use = "앞쪽 좌우를 번갈아 덮는다. 걸으면서 이어 베어도 한쪽으로 쏠리지 않는다",
                swings = new[]
                {
                    S("Atk_MA1", 160f, 0.85f, time: 0.98f),
                    S("Atk_MA2", 160f, 0.85f, time: 0.98f),
                    S("Atk_MA3", 120f, 1.0f, time: 0.98f),
                } },
            new SwordArt { sect = SwordPath.Mudang, index = 2, name = "양의환검", hanja = "兩儀環劍", loops = true,
                move = "몸 바깥으로 큰 원을 돌리고 → 칼을 안쪽 작은 원으로 거둬 올려베기. 검끝이 누운 8자를 그린다",
                use = "바깥 원은 가까운 적을 옆으로 밀고, 안쪽 원은 파고드는 적을 받아친다",
                swings = new[]
                {
                    S("Atk_MB1", 260f, 0.9f, time: 1.08f, kb: 1.4f, side: 0.8f),
                    S("Atk_MB2", 90f, 1.25f, time: 0.8f, range: 1.1f, kb: 1.6f),
                } },
            new SwordArt { sect = SwordPath.Mudang, index = 3, name = "태극검", hanja = "太極劍", loops = true,
                move = "오→왼 가로 원 → 머리 위로 돌려 반대 가로 원 → 아래에서 감는 원 → 수평 원으로 마무리",
                use = "오래 이어 벨수록 검이 빨라지고, 넷째에 발밑 원형 검기(태극)가 퍼져 옆까지 지킨다",
                swings = new[]
                {
                    S("Atk_M1", 200f, 0.85f, time: 0.95f),
                    S("Atk_M2", 200f, 0.85f, time: 0.95f),
                    S("Atk_M3", 220f, 0.9f, time: 0.95f),
                    S("Atk_M4", 360f, 1.1f, time: 1.15f, range: 1.1f, kb: 0.6f, spin: true, hitAt: 0.45f),
                } },
            new SwordArt { sect = SwordPath.Mudang, index = 4, name = "태청검법", hanja = "太淸劍法",
                move = "아래쪽으로 큰 원을 감고 → 어깨 위로 검끝을 말아 올려 → 정면을 빠르게 꿰뚫음",
                use = "원으로 걷어내던 힘을 정면 한 줄에 모은다. 마지막 찌르기에 푸른 검기가 길게 뻗는다",
                swings = new[]
                {
                    S("Atk_MC1", 200f, 0.9f, time: 1.0f),
                    S("Atk_MC2", 160f, 0.95f, time: 0.92f),
                    S("Atk_MC3", 35f, 1.9f, time: 0.72f, range: 2.0f, kb: 2f, thrust: true),
                } },
            new SwordArt { sect = SwordPath.Mudang, index = 5, name = "회류반검", hanja = "回流返劍", loops = true,
                move = "검을 비스듬히 두고 바깥으로 감아낸 뒤 → 같은 궤적을 거꾸로 그리며 되벤다",
                use = "감아내는 동안 맞으면 피해를 절반 흘리고, 이어지는 되베기가 강해진다",
                swings = new[]
                {
                    S("Atk_MD1", 180f, 0.9f, time: 1.04f, parry: true),
                    S("Atk_MD2", 180f, 1.2f, time: 0.84f, kb: 1.6f),
                } },
            new SwordArt { sect = SwordPath.Mudang, index = 6, name = "태극혜검", hanja = "太極慧劍", cooldown = 10f,
                move = "칼끝을 천천히 몸 안으로 감아 흑백 원을 그리고 → 손목과 몸통을 풀며 큰 역방향 원",
                use = "안쪽 원이 주변 적을 끌어당기고 바깥 원이 모인 적을 쓸어낸다. 받아넘긴 공격이 있으면 더 강해진다",
                swings = new[]
                {
                    S("Atk_MS1", 360f, 1.8f, time: 1.5f, range: 1.7f, kb: 2.4f, hitAt: 0.55f, hits: 2, gap: 0.3f, spin: true, pattern: HitPattern.TaijiWisdom),
                } },
        };

        public static SwordArt[] Of(SwordPath p) => p switch
        {
            SwordPath.Hwasan => Hwasan,
            SwordPath.Jongnam => Jongnam,
            SwordPath.Mudang => Mudang,
            _ => null,
        };

        public static SwordArt Get(SwordPath p, int index)
        {
            var list = Of(p);
            if (list == null) return Basic;
            return list[Mathf.Clamp(index, 1, list.Length) - 1];
        }

        /// <summary>검법 n을 배울 수 있게 되는 단계 (입문 = 0단계, 일반 검법은 1~4단계 돌파, 비기는 5단계 돌파)</summary>
        public static int StageGate(int index) => index <= 1 ? 0 : index - 1;

        /// <summary>검법을 배우는 데 드는 공적</summary>
        public static int Cost(int index) => index switch { 2 => 150, 3 => 350, 4 => 650, 5 => 1000, 6 => 1600, _ => 0 };
    }
}
