using UnityEngine;

namespace Murim.Combat
{
    /// <summary>무기 등급: 종류 없이 등급만. 등급이 오를수록 공격력이 오르고 칼에 이펙트가 붙는다.</summary>
    public enum Grade { Normal, Rare, Epic, Legend, Myth }

    /// <summary>기연: 칸 2개. 하나하나가 강한 고유 효과.</summary>
    public enum Boon
    {
        None = -1,
        Gongcheong,   // 공청석유: 최대 체력 +60, 바로 가득 회복
        Seolsam,      // 천년설삼: 벨 때마다 체력 회복
        Jaha,         // 자하구결: 마무리 때 초승달 검기가 날아간다
        Geumgang,     // 금강부동 비급: 받는 피해 -30%
        Hyangnang,    // 사향매화 향낭: 공적 +50%, 기운 구슬을 멀리서 끌어옴
        Neunggong,    // 능공허도 구결: 공중 대시 +1, 이동 속도 +10%
        Taeeul,       // 태을신수: 초당 체력 회복 +1.5
    }

    public class BoonDef
    {
        public Boon id;
        public string name, hanja, effect, lore;
        public Color color;
    }

    public static class Gear
    {
        public static readonly string[] GradeNames = { "노말", "레어", "에픽", "전설", "신화" };
        public static readonly string[] WeaponNames = { "철검", "청강검", "자운검", "금룡검", "혈하신검" };
        public static readonly Color[] GradeColors =
        {
            new Color(0.72f, 0.72f, 0.74f),   // 회색
            new Color(0.3f, 0.6f, 1f),        // 파랑
            new Color(0.72f, 0.38f, 1f),      // 보라
            new Color(1f, 0.8f, 0.25f),       // 황금
            new Color(1f, 0.22f, 0.2f),       // 빨강
        };
        /// <summary>등급별 공격력 배율</summary>
        public static readonly float[] DamageMul = { 1f, 1.25f, 1.55f, 1.9f, 2.4f };

        public static string GradeName(Grade g) => GradeNames[(int)g];
        public static Color GradeColor(Grade g) => GradeColors[(int)g];
        public static string WeaponName(Grade g) => WeaponNames[(int)g];
        public static string Hex(Grade g) => ColorUtility.ToHtmlStringRGB(GradeColor(g));
        public static string Label(Grade g) => $"<color=#{Hex(g)}>{GradeName(g)} · {WeaponName(g)}</color>";

        /// <summary>등급 뽑기. 상자보다 에픽 몬스터가 좋고, 단계가 오를수록 높은 등급이 잘 나온다.</summary>
        public static Grade Roll(int stage, bool epicMonster, System.Random rng)
        {
            float[] w = epicMonster ? new[] { 0f, 45f, 38f, 13f, 4f } : new[] { 60f, 28f, 9f, 2.5f, 0.5f };
            float boost = 1f + 0.3f * Mathf.Max(0, stage - 1);
            float sum = 0f;
            for (int g = 0; g < w.Length; g++) { w[g] *= Mathf.Pow(boost, g); sum += w[g]; }
            double r = rng.NextDouble() * sum;
            for (int g = 0; g < w.Length; g++)
            {
                r -= w[g];
                if (r <= 0) return (Grade)g;
            }
            return Grade.Myth;
        }

        public static readonly BoonDef[] Boons =
        {
            new BoonDef { id = Boon.Gongcheong, name = "공청석유", hanja = "空靑石乳", color = new Color(0.5f, 0.9f, 1f),
                effect = "최대 체력 +60, 얻는 순간 체력이 가득 찬다", lore = "천 년 묵은 종유석에서 떨어진 한 방울" },
            new BoonDef { id = Boon.Seolsam, name = "천년설삼", hanja = "千年雪蔘", color = new Color(0.85f, 1f, 0.85f),
                effect = "적을 벨 때마다 체력 +0.8 (한 번 휘두를 때 최대 3명)", lore = "설산 깊은 곳에서 캔 영약" },
            new BoonDef { id = Boon.Jaha, name = "자하구결", hanja = "紫霞口訣", color = new Color(0.8f, 0.55f, 1f),
                effect = "연환 마무리마다 초승달 검기가 앞으로 날아가 꿰뚫는다", lore = "보랏빛 노을처럼 기가 뻗는 심법의 한 구절" },
            new BoonDef { id = Boon.Geumgang, name = "금강부동 비급", hanja = "金剛不動", color = new Color(1f, 0.85f, 0.45f),
                effect = "받는 피해 -30%", lore = "어떤 칼끝에도 흔들리지 않는 몸" },
            new BoonDef { id = Boon.Hyangnang, name = "사향매화 향낭", hanja = "麝香梅花", color = new Color(1f, 0.6f, 0.75f),
                effect = "공적 +50%, 기운 구슬을 두 배 멀리서 끌어온다", lore = "지니고 다니면 좋은 인연이 따른다" },
            new BoonDef { id = Boon.Neunggong, name = "능공허도 구결", hanja = "凌空虛道", color = new Color(0.6f, 0.85f, 1f),
                effect = "공중 대시 +1회, 이동 속도 +10%", lore = "허공을 밟고 오르는 경공의 요결" },
            new BoonDef { id = Boon.Taeeul, name = "태을신수", hanja = "太乙神水", color = new Color(0.45f, 1f, 0.8f),
                effect = "초당 체력 회복 +1.5", lore = "마르지 않는 샘에서 길어 온 물" },
        };

        public static BoonDef Get(Boon b) => b == Boon.None ? null : Boons[(int)b];

        public static Boon RollBoon(Boon a, Boon b, System.Random rng)
        {
            // 이미 가진 기연은 다시 나오지 않는다
            var open = new System.Collections.Generic.List<Boon>();
            foreach (var d in Boons) if (d.id != a && d.id != b) open.Add(d.id);
            return open[rng.Next(open.Count)];
        }
    }
}
