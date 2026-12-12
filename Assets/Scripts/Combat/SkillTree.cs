using System.Collections.Generic;
using UnityEngine;

namespace Murim.Combat
{
    public enum TreeBranch { Art, Attack, SwordSpeed, Body, Move, Merit }

    /// <summary>스킬트리 노드 하나. 가운데(심법 입문)에서 시작해 거미줄처럼 뻗는다.</summary>
    public class TreeNode
    {
        public string id;
        public TreeBranch branch;
        public int ring;          // 1(가운데 가까이) ~ 5(바깥)
        public float angle;       // 도 (위 = 90)
        public readonly List<string> links = new List<string>();
    }

    /// <summary>
    /// 거미줄 스킬트리: 여섯 갈래(검법·검력·검속·금강·신법·재물)가 다섯 겹으로 뻗고, 같은 겹끼리 이웃 갈래와 이어진다.
    /// 이어진 노드 하나라도 가지고 있으면 살 수 있다. 검법 갈래는 단계를 돌파해야 열리고 순서대로 배운다.
    /// </summary>
    public static class SkillTree
    {
        public const string Core = "core";
        public const int Rings = 5;

        static readonly (TreeBranch b, string key, float angle)[] Spokes =
        {
            (TreeBranch.Art, "art", 90f),
            (TreeBranch.Attack, "atk", 30f),
            (TreeBranch.SwordSpeed, "swd", -30f),
            (TreeBranch.Body, "hp", -90f),
            (TreeBranch.Move, "spd", -150f),
            (TreeBranch.Merit, "mer", 150f),
        };

        static readonly int[] StatCost = { 40, 90, 180, 320, 520 };

        public static readonly Dictionary<string, TreeNode> Nodes = Build();

        static Dictionary<string, TreeNode> Build()
        {
            var d = new Dictionary<string, TreeNode>();
            var core = new TreeNode { id = Core, ring = 0 };
            d[Core] = core;
            for (int s = 0; s < Spokes.Length; s++)
                for (int r = 1; r <= Rings; r++)
                {
                    var (b, key, ang) = Spokes[s];
                    // 검법 갈래는 2~6 (입문 검법 1은 문파를 고를 때 배운다)
                    string id = b == TreeBranch.Art ? $"art{r + 1}" : $"{key}{r}";
                    d[id] = new TreeNode { id = id, branch = b, ring = r, angle = ang };
                }
            void Link(string a, string b) { d[a].links.Add(b); d[b].links.Add(a); }
            for (int s = 0; s < Spokes.Length; s++)
            {
                for (int r = 1; r <= Rings; r++)
                {
                    string me = IdOf(s, r);
                    Link(me, r == 1 ? Core : IdOf(s, r - 1));
                    Link(me, IdOf((s + 1) % Spokes.Length, r));   // 같은 겹의 이웃 갈래 (거미줄)
                }
            }
            return d;
        }

        static string IdOf(int spoke, int ring) => Spokes[spoke].b == TreeBranch.Art ? $"art{ring + 1}" : $"{Spokes[spoke].key}{ring}";

        public static string BranchName(TreeBranch b) => b switch
        {
            TreeBranch.Art => "검법",
            TreeBranch.Attack => "검력",
            TreeBranch.SwordSpeed => "검속",
            TreeBranch.Body => "금강",
            TreeBranch.Move => "신법",
            TreeBranch.Merit => "재물",
            _ => "",
        };

        public static Color BranchColor(TreeBranch b) => b switch
        {
            TreeBranch.Attack => new Color(1f, 0.45f, 0.35f),
            TreeBranch.SwordSpeed => new Color(1f, 0.85f, 0.35f),
            TreeBranch.Body => new Color(0.55f, 0.9f, 0.55f),
            TreeBranch.Move => new Color(0.45f, 0.75f, 1f),
            TreeBranch.Merit => new Color(1f, 0.7f, 0.95f),
            _ => new Color(1f, 1f, 1f),
        };

        public static int ArtIndex(TreeNode n) => n.branch == TreeBranch.Art ? n.ring + 1 : 0;

        // ------------------------------------------------------------------ 노드 효과 (한 칸, 가장 바깥 칸은 두 배)
        static float Step(TreeNode n) => n.ring == Rings ? 2f : 1f;

        public static string Effect(TreeNode n, SwordPath sect)
        {
            float k = Step(n);
            switch (n.branch)
            {
                case TreeBranch.Attack: return $"검의 피해 +{6 * k:0}%";
                case TreeBranch.SwordSpeed: return $"휘두르는 속도 +{4 * k:0}%";
                case TreeBranch.Body: return $"최대 체력 +{15 * k:0}";
                case TreeBranch.Move: return $"이동 속도 +{4 * k:0}%";
                case TreeBranch.Merit: return $"얻는 공적 +{15 * k:0}%";
                case TreeBranch.Art:
                    var a = SwordArts.Get(sect, ArtIndex(n));
                    return a.IsUltimate ? $"최종 비기 · {a.name}" : $"검법 · {a.name}";
            }
            return "";
        }

        public static int Cost(TreeNode n) => n.branch == TreeBranch.Art ? SwordArts.Cost(ArtIndex(n)) : StatCost[n.ring - 1];

        public static bool Owned(TreeNode n, SwordPath sect)
            => n.id == Core || (n.branch == TreeBranch.Art ? Progress.Knows(sect, ArtIndex(n)) : Progress.Owns(n.id));

        /// <summary>살 수 있으면 null, 아니면 이유</summary>
        public static string Blocked(TreeNode n, SwordPath sect)
        {
            if (Owned(n, sect)) return "이미 익혔다";
            bool linked = false;
            foreach (var l in n.links) linked |= Owned(Nodes[l], sect);
            if (!linked) return "이어진 칸을 먼저 익혀야 한다";
            if (n.branch == TreeBranch.Art)
            {
                int idx = ArtIndex(n);
                int gate = SwordArts.StageGate(idx);
                if (Progress.Data.cleared < gate) return $"{gate}단계를 돌파하면 수련할 수 있다";
                if (!Progress.Knows(sect, idx - 1)) return "앞의 검법을 먼저 익혀야 한다";
                if (idx == 6)
                    for (int i = 1; i <= 5; i++) if (!Progress.Knows(sect, i)) return "다섯 검법을 모두 익혀야 전수받는다";
            }
            if (Progress.Data.merit < Cost(n)) return "공적이 모자라다";
            return null;
        }

        public static bool Buy(TreeNode n, SwordPath sect)
        {
            if (Blocked(n, sect) != null) return false;
            Progress.Data.merit -= Cost(n);
            if (n.branch == TreeBranch.Art) Progress.LearnArt(sect, ArtIndex(n));
            else Progress.Data.nodes.Add(n.id);
            Progress.Save();
            return true;
        }

        // ------------------------------------------------------------------ 합계 (전투에 적용)
        static float Sum(TreeBranch b)
        {
            float s = 0f;
            foreach (var n in Nodes.Values)
                if (n.branch == b && n.id != Core && Progress.Owns(n.id)) s += Step(n);
            return s;
        }

        public static float DamageMul => 1f + 0.06f * Sum(TreeBranch.Attack);
        public static float SwingSpeedMul => 1f + 0.04f * Sum(TreeBranch.SwordSpeed);
        public static float BonusHp => 15f * Sum(TreeBranch.Body);
        public static float MoveMul => 1f + 0.04f * Sum(TreeBranch.Move);
        public static float MeritMul => 1f + 0.15f * Sum(TreeBranch.Merit);
    }
}
