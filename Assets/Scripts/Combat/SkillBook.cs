using System.Collections.Generic;
using UnityEngine;

namespace Murim.Combat
{
    /// <summary>문파: 판을 시작하기 전에 고른다. 문파마다 검법(연환 구성·속도·무게)이 다르다.</summary>
    public enum SwordPath
    {
        None,
        Hwasan,  // 화산파 매화검법: 빠른 쾌속검, 5타 연환
        Jongnam, // 종남파 천하삼십육검: 양손으로 무겁고 진중하게, 한 방 한 방이 강함
        Mudang,  // 무당파 태극검: 물 흐르듯 끊김 없이 이어지며, 이어 갈수록 빨라짐
    }

    public enum SkillId
    {
        // 공통 검술
        SwordPower,    // 검력: 피해
        SwordSpeed,    // 쾌속: 휘두르는 속도
        SwordReach,    // 검세: 범위
        QiWave,        // 검기: 베면 초승달 검기가 날아감
        // 화산
        HwasanPetal,   // 매화낙영: 벤 자리에 매화 잎이 한 번 더 벤다
        HwasanStep,    // 암향표: 마무리 때 앞으로 돌진하며 벤다
        // 종남
        JongnamQuake,  // 태산압정: 마무리 충격파
        JongnamPlunge, // 파천추: 공중에서 내려찍기
        // 무당
        MudangVortex,  // 태극혜검: 휘두를 때마다 주변 적을 끌어들임
        MudangFlow,    // 유수행운: 흐름이 더 쌓이고, 가득 차면 물결이 퍼짐
        // 경공 연계·신체
        FallingFlower, // 낙화검: 벽을 탄 뒤 착지하면 원형 검기
        SwallowDash,   // 비연섬: 공중 대시 경로의 적을 벤다
        LightBody,     // 능공허도: 이동 속도, 공중 대시 추가
        IronBody,      // 금강불괴: 최대 체력, 회복
        QiMagnet,      // 흡기공: 경험치 끌어오는 범위
    }

    /// <summary>판 안 레벨업(로그라이크)에서 오르는 능력치: 이 넷뿐이다 (기술은 스킬트리·검법에서)</summary>
    public enum RunStat { Move, SwordSpeed, Qi, Lightness }

    public class RunStatDef
    {
        public RunStat id;
        public string name, summary, perLevel, icon;
        public int maxLevel = 8;
    }

    public class SectDef
    {
        public SwordPath id;
        public string name;      // 화산파
        public string art;       // 매화검법
        public string summary;
        public string traits;
        public Color color;
    }

    public class SkillDef
    {
        public SkillId id;
        public string name;
        public string summary;
        public int maxLevel = 5;
        public SwordPath path;            // None이 아니면 그 문파에서만 나온다
        public bool movementLinked;       // 경공과 맞물리는 무공 (선택 화면에 표시)
        public System.Func<int, string> levelText; // 해당 레벨이 되면 얻는 것
    }

    /// <summary>
    /// 문파 목록, 판 안 능력치(레벨업), 숨은 무공 효과 목록.
    /// 숨은 무공(SkillId)은 이제 레벨업에 나오지 않는다: 검법·기연·자동 점검이 켜는 효과의 이름표로만 쓴다.
    /// </summary>
    public static class SkillBook
    {
        public static readonly SectDef[] Sects =
        {
            new SectDef { id = SwordPath.Hwasan, name = "화산파", art = "매화검법", color = new Color(1f, 0.55f, 0.7f),
                summary = "매화가 흩날리듯 빠르게. 누구보다 먼저 벤다",
                traits = "휘두르는 속도 +15% · 짧게 멈췄다가 검끝을 터뜨린다 · 찌르기와 매화" },
            new SectDef { id = SwordPath.Jongnam, name = "종남파", art = "천하삼십육검", color = new Color(1f, 0.62f, 0.3f),
                summary = "양손으로 검을 쥐고 무겁고 진중하게. 한 방 한 방이 강하다",
                traits = "피해 +60% · 범위 +25% · 크게 밀쳐냄 · 속도 -15% · 땅을 울리는 충격파" },
            new SectDef { id = SwordPath.Mudang, name = "무당파", art = "태극검", color = new Color(0.55f, 0.85f, 1f),
                summary = "물 흐르듯 부드럽게. 멈추지 않고 이어 갈수록 빨라진다",
                traits = "원을 그리며 끊김 없이 순환 · 이어 벨 때마다 흐름 +1 (속도·피해 +6%씩, 최대 5) · 받아넘기기" },
        };

        public static SectDef Sect(SwordPath p)
        {
            foreach (var s in Sects) if (s.id == p) return s;
            return null;
        }

        public static string PathName(SwordPath p) => Sect(p)?.name ?? "무명 검객";

        /// <summary>문파 해금 여부 (정파 세 문파는 모두 열림)</summary>
        public static bool SectUnlocked(SwordPath p) => true;

        public static readonly RunStatDef[] Stats =
        {
            new RunStatDef { id = RunStat.Move, name = "신법", summary = "사람의 속도: 걷고 달리는 몸이 가벼워진다", perLevel = "이동 속도 +6%", icon = "LightBody" },
            new RunStatDef { id = RunStat.SwordSpeed, name = "검속", summary = "검의 속도: 칼이 더 빨리 돌아온다", perLevel = "휘두르는 속도 +7%", icon = "SwordSpeed" },
            new RunStatDef { id = RunStat.Qi, name = "기", summary = "기의 크기: 검이 닿는 범위와 검기가 커진다", perLevel = "사거리 +8%, 각도 +6°, 검기 크기 +8%", icon = "SwordReach" },
            new RunStatDef { id = RunStat.Lightness, name = "경공", summary = "경공의 높이: 더 높이 뛰고 더 높이 솟는다", perLevel = "점프·경공 도약 높이 +8%", icon = "FallingFlower" },
        };

        public static RunStatDef Stat(RunStat s) => Stats[(int)s];

        /// <summary>레벨업 선택지: 네 능력치 중 최고 레벨이 아닌 것에서 무작위 count개</summary>
        public static List<RunStat> RollStats(int[] levels, int count, System.Random rng)
        {
            var open = new List<RunStat>();
            foreach (var d in Stats) if (levels[(int)d.id] < d.maxLevel) open.Add(d.id);
            for (int i = open.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (open[i], open[j]) = (open[j], open[i]);
            }
            if (open.Count > count) open.RemoveRange(count, open.Count - count);
            return open;
        }

        public static readonly SkillDef[] All =
        {
            new SkillDef { id = SkillId.SwordPower, name = "검력", summary = "검에 실리는 힘",
                levelText = l => "피해 +20%" },
            new SkillDef { id = SkillId.SwordSpeed, name = "쾌속", summary = "검을 휘두르는 속도",
                levelText = l => "휘두르는 속도 +12%" },
            new SkillDef { id = SkillId.SwordReach, name = "검세", summary = "검이 닿는 범위",
                levelText = l => "사거리 +12%, 각도 +10°" },
            new SkillDef { id = SkillId.QiWave, name = "검기", summary = "베면 초승달 검기가 앞으로 날아가 꿰뚫는다",
                levelText = l => l == 1 ? "마무리 베기 때 검기 발사" : l == 3 ? "모든 베기가 검기 발사, 피해 +25%" : l == 5 ? "마무리 검기 3줄기, 피해 +25%" : "검기 피해 +25%, 관통 +1" },

            new SkillDef { id = SkillId.HwasanPetal, name = "매화낙영", path = SwordPath.Hwasan, summary = "벤 자리에 매화 잎이 흩날리며 한 번 더 벤다",
                levelText = l => $"벨 때 {15 * l}% 확률로 한 번 더 (60% 피해)" },
            new SkillDef { id = SkillId.HwasanStep, name = "암향표", path = SwordPath.Hwasan, movementLinked = true, summary = "마무리 베기 때 그림자처럼 앞으로 돌진하며 길 위의 적을 벤다",
                levelText = l => l == 1 ? "마무리 때 돌진 (속도 쌓기에도 쓰임)" : "돌진 거리·피해 +20%" },

            new SkillDef { id = SkillId.JongnamQuake, name = "태산압정", path = SwordPath.Jongnam, summary = "마무리 충격파가 커진다",
                levelText = l => "충격파 반경 +20%, 피해 +30%" },
            new SkillDef { id = SkillId.JongnamPlunge, name = "파천추", path = SwordPath.Jongnam, movementLinked = true, summary = "공중에서 베면 땅으로 내리꽂혀 주변을 박살낸다",
                levelText = l => l == 1 ? "공중 공격 = 내려찍기 + 충격파" : "내려찍기 충격파 반경·피해 +20%" },

            new SkillDef { id = SkillId.MudangVortex, name = "태극혜검", path = SwordPath.Mudang, summary = "검이 그리는 원이 주변 적을 부드럽게 끌어들인다",
                levelText = l => $"휘두를 때마다 {4 + l}m 안의 적을 끌어당김 (끌어당긴 적에게 작은 피해)" },
            new SkillDef { id = SkillId.MudangFlow, name = "유수행운", path = SwordPath.Mudang, summary = "흐름이 더 높이 쌓이고, 가득 차면 베는 자리마다 물결이 퍼진다",
                levelText = l => l == 1 ? "최대 흐름 +2, 가득 차면 물결 (반경 원형 피해)" : "최대 흐름 +2, 물결 피해 +20%" },

            new SkillDef { id = SkillId.FallingFlower, name = "낙화검", movementLinked = true, summary = "벽을 탄 뒤 착지하면 원형 검기가 퍼진다",
                levelText = l => l == 3 ? "반경 +15%, 피해 +50%, 밀어내기 강화" : "반경 +15%, 피해 +50%" },
            new SkillDef { id = SkillId.SwallowDash, name = "비연섬", movementLinked = true, summary = "공중 대시가 지나간 길의 적을 벤다",
                levelText = l => l == 1 ? "공중 대시 경로에 피해" : "피해 +50%, 폭 +0.2m" },
            new SkillDef { id = SkillId.LightBody, name = "능공허도", movementLinked = true, summary = "경공 강화",
                levelText = l => l == 3 || l == 5 ? "이동 속도 +7%, 공중 대시 +1회" : "이동 속도 +7%" },
            new SkillDef { id = SkillId.IronBody, name = "금강불괴", summary = "몸을 단련한다",
                levelText = l => "최대 체력 +20, 초당 회복 +0.5" },
            new SkillDef { id = SkillId.QiMagnet, name = "흡기공", summary = "기운을 멀리서 끌어온다",
                levelText = l => "경험치 끌어오는 범위 +40%" },
        };

        public static SkillDef Get(SkillId id) => All[(int)id];

        /// <summary>레벨업 선택지: 공통 + 고른 문파 전용 무공 중 아직 최고 레벨이 아닌 것에서 무작위 count개.</summary>
        public static List<SkillId> RollChoices(int[] levels, SwordPath path, int count, System.Random rng)
        {
            var open = new List<SkillId>();
            foreach (var d in All)
            {
                if (d.path != SwordPath.None && d.path != path) continue;
                if (levels[(int)d.id] < d.maxLevel) open.Add(d.id);
            }
            for (int i = open.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (open[i], open[j]) = (open[j], open[i]);
            }
            if (open.Count > count) open.RemoveRange(count, open.Count - count);
            return open;
        }
    }
}
