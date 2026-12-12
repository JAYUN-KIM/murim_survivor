using UnityEngine;

namespace Murim.Combat
{
    /// <summary>제목(진영·문파·단계·장비) · 수련(거미줄 스킬트리와 출전 검법) · 일시정지 · 결과 화면</summary>
    public partial class CombatHud
    {
        static readonly string[] RingNumerals = { "", "Ⅰ", "Ⅱ", "Ⅲ", "Ⅳ", "Ⅴ" };
        static readonly Color Panel = new Color(0.07f, 0.07f, 0.08f, 0.92f);
        static readonly Color GoldText = new Color(1f, 0.83f, 0.42f);
        SwordPath treeSect = SwordPath.None;

        void Background(float W, float H, float dim = 0f)
        {
            if (keyArt != null)
            {
                GUI.DrawTexture(new Rect(0, 0, W, H), keyArt, ScaleMode.ScaleAndCrop);
                GUI.DrawTexture(new Rect(0, 0, W, H), shade);
            }
            else Box(new Rect(0, 0, W, H), new Color(0.03f, 0.03f, 0.05f, 0.9f));
            if (dim > 0f) Box(new Rect(0, 0, W, H), new Color(0.02f, 0.02f, 0.03f, dim));
        }

        // ------------------------------------------------------------------ 제목
        void DrawTitle(float W, float H)
        {
            Background(W, H);
            float top = H * 0.03f;
            GUI.Label(new Rect(0, top, W, 76), "천마 토벌", bigTitle);
            GUI.Label(new Rect(0, top + 70, W, 28), "<size=17>산 아래 객잔에서 천마 본전까지 한 단계씩 올라간다 · 단계마다 10분을 버티면 우두머리가 나타난다</size>", center);

            // 진영: 정파 / 마교 (마교는 준비 중)
            float fy = top + 106, fw = 250, fh = 54;
            for (int f = 0; f < 2; f++)
            {
                bool open = f == 0 || GameFlow.DemonicFactionOpen;
                bool sel = flow.Faction == f;
                var r = new Rect(W / 2 - fw - 8 + f * (fw + 16), fy, fw, fh);
                Color fc = f == 0 ? new Color(0.95f, 0.85f, 0.6f) : new Color(0.75f, 0.2f, 0.25f);
                if (sel) Box(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), fc);
                Box(r, open ? (sel ? new Color(0.17f, 0.15f, 0.12f, 0.96f) : Panel) : new Color(0.06f, 0.05f, 0.05f, 0.85f));
                string name = f == 0 ? "정파 <size=15>正派</size>" : "마교 <size=15>魔敎</size>";
                string sub = f == 0 ? "화산 · 종남 · 무당" : "준비 중";
                GUI.Label(new Rect(r.x, r.y + 2, r.width, 30), open ? $"<b>{name}</b>" : $"<color=#777><b>{name}</b></color>", label);
                GUI.Label(new Rect(r.x, r.y + 28, r.width, 22), open ? $"<size=13><color=#bbb>{sub}</color></size>" : "<size=13><color=#a55>준비 중 — 정파로 먼저 천마를 꺾자</color></size>", label);
                if (open && GUI.Button(r, GUIContent.none, GUIStyle.none)) flow.SelectFaction(f);
            }

            // 문파 카드
            int n = SkillBook.Sects.Length;
            float cw = Mathf.Min(300, (W - 80) / n - 20), ch = Mathf.Clamp(H * 0.36f, 220, 290), gap = 18;
            float x0 = W / 2 - (n * cw + (n - 1) * gap) / 2, y0 = fy + fh + 18;
            for (int i = 0; i < n; i++)
            {
                var s = SkillBook.Sects[i];
                bool sel = flow.SelectedSect == s.id;
                var r = new Rect(x0 + i * (cw + gap), y0, cw, ch);
                if (sel) Box(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), s.color);
                Box(r, sel ? new Color(0.16f, 0.14f, 0.12f, 0.95f) : new Color(0.08f, 0.08f, 0.09f, 0.9f));
                Box(new Rect(r.x, r.y, r.width, 5), s.color);
                var em = Emblem(s.id);
                float ey = r.y + 10;
                float es = Mathf.Min(80, ch * 0.28f);
                if (em != null)
                {
                    Tex(new Rect(r.x + cw / 2 - es / 2, ey, es, es), em, sel ? Color.white : new Color(1, 1, 1, 0.7f));
                    ey += es + 2;
                }
                GUI.Label(new Rect(r.x, ey, cw, 30), $"<color=#{Hex(s.color)}>{s.name}</color>", cardTitle);
                GUI.Label(new Rect(r.x + 12, ey + 30, cw - 24, 40), $"<size=14>{s.summary}</size>", cardBody);
                var art = SwordArts.Get(s.id, Progress.Equipped(s.id));
                int known = 0;
                for (int k = 1; k <= 6; k++) if (Progress.Knows(s.id, k)) known++;
                GUI.Label(new Rect(r.x + 12, ey + 72, cw - 24, 22), $"<size=14>출전 검법 <color=#ffd36b>{art.name}</color></size>", cardBody);
                GUI.Label(new Rect(r.x + 12, ey + 94, cw - 24, 22), $"<size=13><color=#aaa>익힌 검법 {known} / 6</color></size>", cardBody);
                GUI.Label(new Rect(r.x, r.yMax - 24, cw, 22), $"<size=13>[{i + 1}]</size>", cardBody);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) flow.SelectSect(s.id);
            }

            // 단계 줄: 1~6 (돌파한 다음 단계까지 열림)
            float sy = y0 + ch + 16;
            DrawStageStrip(W, sy);

            // 장비·공적
            float iy = sy + 70;
            Grade g = Progress.Weapon;
            string boons = "";
            for (int s = 0; s < 2; s++)
            {
                var b = Gear.Get(Progress.BoonAt(s));
                boons += b != null ? $"<color=#{Hex(b.color)}>{b.name}</color>  " : "<color=#666>빈 칸</color>  ";
            }
            GUI.Label(new Rect(0, iy, W, 24),
                $"<size=16>공적 <color=#ffd36b><b>{Progress.Data.merit}</b></color>     무기 {Gear.Label(g)}     기연 {boons}</size>", center);

            // 버튼
            float by = iy + 32, bw = 220;
            var sect = SkillBook.Sect(flow.SelectedSect);
            if (GUI.Button(new Rect(W / 2 - bw * 1.5f - 12, by, bw, 48), "수련 · 스킬트리 (K)", button)) flow.OpenTree();
            if (GUI.Button(new Rect(W / 2 - bw / 2, by, bw, 48), $"<b>{flow.SelectedStage}단계 출전</b> (Enter)", button)) flow.BeginPlay();
            if (GUI.Button(new Rect(W / 2 + bw / 2 + 12, by, bw, 48), "종료", button)) flow.Quit();
            GUI.Label(new Rect(0, by + 52, W, 22), $"<size=13><color=#aaa>{sect?.name} · 좌클릭 연환 · W 걷기 · Shift 질주 · Space 점프 · Ctrl+Space 경공</color></size>", center);
        }

        void DrawStageStrip(float W, float y)
        {
            int open = Mathf.Min(Stages.Count, Progress.Data.cleared + 1);
            float d = 40, gap = 58;
            float x0 = W / 2 - (Stages.Count * d + (Stages.Count - 1) * gap) / 2;
            for (int i = 1; i <= Stages.Count; i++)
            {
                var c = new Vector2(x0 + (i - 1) * (d + gap) + d / 2, y + d / 2);
                if (i < Stages.Count)
                    Line(new Vector2(c.x + d / 2 + 4, c.y), new Vector2(c.x + d / 2 + gap - 4, c.y),
                         i <= Progress.Data.cleared ? GoldText : new Color(0.4f, 0.4f, 0.4f, 0.6f), 3);
                bool cleared = i <= Progress.Data.cleared, sel = flow.SelectedStage == i, can = i <= open;
                var r = new Rect(c.x - d / 2, c.y - d / 2, d, d);
                if (sel) Tex(new Rect(r.x - 6, r.y - 6, d + 12, d + 12), ring, GoldText);
                Tex(r, disc, cleared ? new Color(0.75f, 0.55f, 0.2f) : can ? new Color(0.3f, 0.25f, 0.2f) : new Color(0.15f, 0.15f, 0.15f));
                GUI.Label(r, can ? $"<b>{i}</b>" : $"<color=#666>{i}</color>", label);
                GUI.Label(new Rect(c.x - 60, c.y + d / 2 + 2, 120, 20), $"<size=12>{(can ? Stages.Get(i).name : "???")}</size>", label);
                if (can && GUI.Button(r, GUIContent.none, GUIStyle.none)) flow.SelectStage(i);
            }
        }

        // ------------------------------------------------------------------ 수련 (스킬트리)
        void DrawTree(float W, float H)
        {
            Background(W, H, 0.6f);
            if (treeSect == SwordPath.None) treeSect = flow.SelectedSect == SwordPath.None ? SwordPath.Hwasan : flow.SelectedSect;
            var sect = SkillBook.Sect(treeSect);
            float panelW = Mathf.Min(360, W * 0.3f);
            if (flow.AfterClear)
            {
                // 단계 돌파 → 곧장 수련: 위에 돌파 결과 한 줄
                var st = Stages.Get(flow.PlayedStage);
                bool final = flow.PlayedStage >= Stages.Count;
                var hs = new GUIStyle(title) { fontSize = 30 };
                hs.normal.textColor = GoldText;
                GUI.Label(new Rect(0, 6, W - panelW, 40), final ? "천마를 꺾었다 · 수련" : $"{st.number}단계 돌파 · 수련", hs);
                string boons = "";
                foreach (var b in combat.Boons) { var d = Gear.Get(b); if (d != null) boons += $" <color=#{Hex(d.color)}>{d.name}</color>"; }
                GUI.Label(new Rect(0, 42, W - panelW, 24), $"<size=15>{st.boss}을(를) 꺾었다 · 처치 {spawner.Kills} · 공적 <color=#ffd36b>+{flow.BankedMerit}</color> · 들고 가는 장비 {Gear.Label(combat.Weapon)}{boons}</size>", center);
                string open = flow.NewlyOpenedArt != null ? $"새 검법 <color=#9ff0c8><b>{flow.NewlyOpenedArt.name}</b></color>을(를) 익힐 수 있다 · " : "";
                GUI.Label(new Rect(0, 64, W - panelW, 24), $"<size=15>{open}남은 공적 <color=#ffd36b><b>{Progress.Data.merit}</b></color></size>", center);
                var ex = director != null ? director.Explore : null;
                if (ex != null && ex.StoryFound && ex.StoryText != null)
                    GUI.Label(new Rect(0, 88, W - panelW, 22), $"<size=14><color=#8fb8ff>푸른 매듭</color>  <color=#cfe0ff>{ex.StoryText}</color></size>", center);
            }
            else
            {
                GUI.Label(new Rect(0, 8, W, 46), "수련 · 공적으로 무공을 쌓는다", title);
                GUI.Label(new Rect(0, 50, W, 24), $"<size=16>공적 <color=#ffd36b><b>{Progress.Data.merit}</b></color>   ·   가운데에서 이어진 칸만 익힐 수 있다   ·   검법 갈래는 단계를 돌파해야 열린다</size>", center);
            }

            Vector2 c = new Vector2((W - panelW) * 0.5f, H * 0.56f);
            float R = Mathf.Min(H * 0.36f, (W - panelW) * 0.4f);
            // 첫 겹을 가운데에서 넉넉히 띄우고 바깥으로 고르게 (가운데가 뭉치지 않게)
            Vector2 Pos(TreeNode nd) => nd.ring == 0 ? c : c + new Vector2(Mathf.Cos(nd.angle * Mathf.Deg2Rad), -Mathf.Sin(nd.angle * Mathf.Deg2Rad))
                                                          * (R * (0.3f + 0.7f * (nd.ring - 1) / (SkillTree.Rings - 1)));

            // 거미줄 선
            foreach (var nd in SkillTree.Nodes.Values)
                foreach (var l in nd.links)
                {
                    if (string.CompareOrdinal(nd.id, l) > 0) continue;
                    var o = SkillTree.Nodes[l];
                    bool a = SkillTree.Owned(nd, treeSect), b = SkillTree.Owned(o, treeSect);
                    Color lc = a && b ? new Color(1f, 0.82f, 0.45f, 0.9f) : a || b ? new Color(0.75f, 0.68f, 0.55f, 0.45f) : new Color(0.5f, 0.5f, 0.55f, 0.22f);
                    Line(Pos(nd), Pos(o), lc, a && b ? 3f : 2f);
                }

            // 갈래 이름
            foreach (TreeBranch br in System.Enum.GetValues(typeof(TreeBranch)))
            {
                TreeNode outer = null;
                foreach (var nd in SkillTree.Nodes.Values) if (nd.branch == br && nd.ring == SkillTree.Rings && nd.id != SkillTree.Core) outer = nd;
                if (outer == null) continue;
                Vector2 dir = (Pos(outer) - c).normalized;
                Vector2 p = Pos(outer) + dir * 42;
                var st = new GUIStyle(label) { fontSize = 16, fontStyle = FontStyle.Bold };
                st.normal.textColor = SkillTree.BranchColor(br);
                GUI.Label(new Rect(p.x - 70, p.y - 12, 140, 24), SkillTree.BranchName(br), st);
            }

            // 칸
            TreeNode hover = null;
            Vector2 mouse = Event.current.mousePosition;
            foreach (var nd in SkillTree.Nodes.Values)
            {
                Vector2 p = Pos(nd);
                bool owned = SkillTree.Owned(nd, treeSect);
                string why = owned ? null : SkillTree.Blocked(nd, treeSect);
                bool buyable = !owned && why == null;
                bool reach = false;
                if (!owned) foreach (var l in nd.links) reach |= SkillTree.Owned(SkillTree.Nodes[l], treeSect);
                float s = nd.ring == 0 ? 56 : nd.branch == TreeBranch.Art ? 38 : nd.ring == SkillTree.Rings ? 36 : 28;
                Color bc = nd.ring == 0 ? GoldText : SkillTree.BranchColor(nd.branch);
                var r = new Rect(p.x - s / 2, p.y - s / 2, s, s);
                if (buyable)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f);
                    Tex(new Rect(r.x - 7, r.y - 7, s + 14, s + 14), ring, new Color(bc.r, bc.g, bc.b, 0.4f + 0.5f * pulse));
                }
                Tex(new Rect(r.x - 2, r.y - 2, s + 4, s + 4), disc, new Color(0, 0, 0, 0.8f));
                Color fill = owned ? bc : reach ? new Color(bc.r * 0.35f, bc.g * 0.35f, bc.b * 0.35f, 1f) : new Color(0.13f, 0.13f, 0.14f, 1f);
                Tex(r, disc, fill);
                Tex(r, ring, owned ? Color.white : reach ? new Color(bc.r, bc.g, bc.b, 0.8f) : new Color(0.35f, 0.35f, 0.38f, 1f));
                string mark = nd.ring == 0 ? "心" : nd.branch == TreeBranch.Art ? (SkillTree.ArtIndex(nd) == 6 ? "秘" : "劍") : RingNumerals[nd.ring];
                GUI.Label(r, owned ? $"<color=#1a1208><b>{mark}</b></color>" : $"<color=#{(reach ? "ddd" : "666")}>{mark}</color>", label);
                if (nd.ring > 0 && nd.branch == TreeBranch.Art && (owned || reach))
                {
                    var a = SwordArts.Get(treeSect, SkillTree.ArtIndex(nd));
                    GUI.Label(new Rect(p.x + s / 2 + 2, p.y - 11, 130, 22), $"<size=13>{(owned ? a.name : $"<color=#999>{a.name}</color>")}</size>", small);
                }
                if ((mouse - p).sqrMagnitude <= (s * 0.6f) * (s * 0.6f)) hover = nd;
            }

            if (hover != null) DrawNodeTip(hover, Pos(hover), W, H);
            if (hover != null && Event.current.type == EventType.MouseDown && Event.current.button == 0)
            {
                if (SkillTree.Buy(hover, treeSect))
                {
                    if (hover.branch == TreeBranch.Art && !SwordArts.Get(treeSect, SkillTree.ArtIndex(hover)).IsUltimate)
                        Progress.Equip(treeSect, SkillTree.ArtIndex(hover));   // 새로 익힌 검법을 바로 출전 검법으로
                    Banner(hover.branch == TreeBranch.Art ? $"{SwordArts.Get(treeSect, SkillTree.ArtIndex(hover)).name} 습득!" : "수련 완료", 1.6f, SkillTree.BranchColor(hover.branch));
                }
                Event.current.Use();
            }
            if (bannerTimer > 0f)
            {
                var st = new GUIStyle(title) { fontSize = 24 };
                st.normal.textColor = bannerColor;
                GUI.Label(new Rect(0, H - 80, W - panelW, 40), bannerText, st);
            }

            DrawArtPanel(new Rect(W - panelW - 16, 86, panelW, H - 160), sect);
            // 아래: 돌아가기 · 다음 단계 출전
            float hb = (panelW - 8) / 2;
            if (GUI.Button(new Rect(W - panelW - 16, H - 62, hb, 44), flow.AfterClear ? "제목으로 <size=13>(Esc)</size>" : "돌아가기 <size=13>(Esc)</size>", button)) flow.CloseTree();
            if (GUI.Button(new Rect(W - panelW - 16 + hb + 8, H - 62, hb, 44), $"<b>{flow.SelectedStage}단계 출전</b> <size=13>(Enter)</size>", button)) flow.BeginPlay();
        }

        void DrawNodeTip(TreeNode nd, Vector2 p, float W, float H)
        {
            float tw = 300, th = 132;
            var r = new Rect(Mathf.Min(p.x + 26, W - tw - 380), Mathf.Clamp(p.y - th / 2, 80, H - th - 10), tw, th);
            Box(r, new Color(0.04f, 0.04f, 0.05f, 0.96f));
            Color bc = nd.ring == 0 ? GoldText : SkillTree.BranchColor(nd.branch);
            Box(new Rect(r.x, r.y, 4, r.height), bc);
            if (nd.ring == 0)
            {
                GUI.Label(new Rect(r.x + 14, r.y + 8, tw - 20, 26), "<b>심법 입문</b>", small);
                GUI.Label(new Rect(r.x + 14, r.y + 36, tw - 20, 60), "<size=14>모든 수련은 여기서 시작한다. 문파를 고르면 입문 검법을 익힌 채 출발한다.</size>", new GUIStyle(small) { wordWrap = true, alignment = TextAnchor.UpperLeft });
                return;
            }
            string head = nd.branch == TreeBranch.Art ? SwordArts.Get(treeSect, SkillTree.ArtIndex(nd)).name : $"{SkillTree.BranchName(nd.branch)} {RingNumerals[nd.ring]}";
            GUI.Label(new Rect(r.x + 14, r.y + 6, tw - 20, 26), $"<b><color=#{Hex(bc)}>{head}</color></b>", small);
            var wrap = new GUIStyle(small) { wordWrap = true, alignment = TextAnchor.UpperLeft, fontSize = 14 };
            string body = SkillTree.Effect(nd, treeSect);
            if (nd.branch == TreeBranch.Art) body = SwordArts.Get(treeSect, SkillTree.ArtIndex(nd)).move;
            GUI.Label(new Rect(r.x + 14, r.y + 32, tw - 24, 56), body, wrap);
            bool owned = SkillTree.Owned(nd, treeSect);
            string why = owned ? null : SkillTree.Blocked(nd, treeSect);
            string foot = owned ? "<color=#9ff0c8>익혔다</color>"
                        : why == null ? $"<color=#ffd36b>공적 {SkillTree.Cost(nd)}</color> — 눌러서 익힌다"
                        : $"<color=#ffd36b>공적 {SkillTree.Cost(nd)}</color>  <color=#f88>{why}</color>";
            GUI.Label(new Rect(r.x + 14, r.yMax - 40, tw - 20, 36), $"<size=14>{foot}</size>", wrap);
        }

        /// <summary>오른쪽: 문파 고르기 · 출전 검법 (익힌 것 중 하나) · 최종 비기 · 수련 합계</summary>
        void DrawArtPanel(Rect r, SectDef sect)
        {
            Box(r, Panel);
            float y = r.y + 10;
            // 문파 탭
            float tw = (r.width - 24) / 3f;
            for (int i = 0; i < SkillBook.Sects.Length; i++)
            {
                var s = SkillBook.Sects[i];
                var tr = new Rect(r.x + 8 + i * (tw + 4), y, tw, 30);
                bool sel = treeSect == s.id;
                Box(tr, sel ? new Color(s.color.r * 0.45f, s.color.g * 0.45f, s.color.b * 0.45f, 1f) : new Color(0.12f, 0.12f, 0.13f));
                GUI.Label(tr, sel ? $"<b>{s.name}</b>" : $"<color=#999>{s.name}</color>", tiny);
                if (GUI.Button(tr, GUIContent.none, GUIStyle.none)) treeSect = s.id;
            }
            y += 40;
            GUI.Label(new Rect(r.x + 12, y, r.width - 24, 24), $"<color=#{Hex(sect.color)}><b>{sect.name} 검법</b></color>  <size=13><color=#aaa>출전할 검법을 고른다</color></size>", small);
            y += 28;
            int equipped = Progress.Equipped(treeSect);
            var wrap = new GUIStyle(small) { wordWrap = true, alignment = TextAnchor.UpperLeft, fontSize = 12 };
            float rowH = Mathf.Clamp((r.height - 260) / 6f, 40, 58);
            for (int i = 1; i <= 6; i++)
            {
                var a = SwordArts.Get(treeSect, i);
                bool known = Progress.Knows(treeSect, i);
                var rr = new Rect(r.x + 8, y, r.width - 16, rowH - 4);
                bool sel = equipped == i && !a.IsUltimate;
                Box(rr, sel ? new Color(0.3f, 0.24f, 0.12f, 1f) : known ? new Color(0.13f, 0.13f, 0.14f) : new Color(0.09f, 0.09f, 0.1f));
                if (sel) Box(new Rect(rr.x, rr.y, 3, rr.height), GoldText);
                string tag = a.IsUltimate ? "비기" : $"{i}";
                string nm = known ? $"<b>{a.name}</b> <size=11><color=#aaa>{a.hanja}</color></size>" : $"<color=#666>{a.name}</color>";
                string st = a.IsUltimate ? (known ? "<color=#ff9a8a>연환 마무리에서 발동</color>" : $"<color=#777>5단계 돌파 · 다섯 검법</color>")
                          : known ? (sel ? "<color=#ffd36b>출전 중</color>" : "<color=#aaa>눌러서 출전</color>")
                          : $"<color=#777>{(SwordArts.StageGate(i) > 0 ? $"{SwordArts.StageGate(i)}단계 돌파 · " : "")}공적 {SwordArts.Cost(i)}</color>";
                GUI.Label(new Rect(rr.x + 10, rr.y + 2, rr.width - 20, 22), $"<size=12><color=#ffd36b>{tag}</color></size>  {nm}", new GUIStyle(small) { fontSize = 15 });
                GUI.Label(new Rect(rr.x + 10, rr.y + 22, rr.width - 20, rowH - 26), $"{st}  <color=#888>{(known ? a.use : "")}</color>", wrap);
                if (known && !a.IsUltimate && GUI.Button(rr, GUIContent.none, GUIStyle.none)) Progress.Equip(treeSect, i);
                y += rowH;
            }
            y += 8;
            GUI.Label(new Rect(r.x + 12, y, r.width - 24, 22), "<b>수련 합계</b>", small);
            y += 24;
            string sum = $"검의 피해 ×{SkillTree.DamageMul:0.00}   휘두르기 ×{SkillTree.SwingSpeedMul:0.00}\n" +
                         $"최대 체력 +{SkillTree.BonusHp:0}   이동 ×{SkillTree.MoveMul:0.00}   공적 ×{SkillTree.MeritMul:0.00}";
            GUI.Label(new Rect(r.x + 12, y, r.width - 24, 44), $"<size=13>{sum}</size>", new GUIStyle(small) { wordWrap = true, alignment = TextAnchor.UpperLeft });
        }

        // ------------------------------------------------------------------ 일시정지 · 결과
        void DrawPause(float W, float H)
        {
            Box(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.6f));
            GUI.Label(new Rect(0, H * 0.24f, W, 50), "일시정지", title);
            if (director != null)
                GUI.Label(new Rect(0, H * 0.24f + 48, W, 26), $"{director.Stage.number}단계 · {director.Stage.name}   이번 판 공적 +{director.RunMerit}", center);
            float x = W / 2 - 150, y = H * 0.24f + 96;
            if (GUI.Button(new Rect(x, y, 300, 46), "계속 (Esc)", button)) flow.Pause(false);
            if (GUI.Button(new Rect(x, y + 54, 300, 46), "포기 <size=14>(공적은 남고 무기·기연을 잃음)</size>", button)) flow.GiveUp();
            if (GUI.Button(new Rect(x, y + 108, 300, 40), "종료", button)) flow.Quit();
        }

        void DrawResult(float W, float H, bool won)
        {
            Box(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.7f));
            var st = Stages.Get(flow.PlayedStage);
            bool final = won && flow.PlayedStage >= Stages.Count;
            string head = final ? "천마를 꺾었다" : won ? $"{st.number}단계 돌파" : "쓰러졌다";
            var ts = new GUIStyle(bigTitle) { fontSize = 54 };
            ts.normal.textColor = won ? GoldText : new Color(0.9f, 0.4f, 0.35f);
            float y = H * 0.14f;
            GUI.Label(new Rect(0, y, W, 66), head, ts);
            y += 66;
            GUI.Label(new Rect(0, y, W, 28), won ? $"{st.boss}을(를) 꺾었다" : $"{st.number}단계 · {st.name}에서 {Clock(spawner.Elapsed)} 버텼다", center);
            y += 44;
            GUI.Label(new Rect(0, y, W, 28), $"처치 <b>{spawner.Kills}</b>     경지 <b>{experience.Level}</b>     공적 <color=#ffd36b><b>+{flow.BankedMerit}</b></color>  <size=15>(모은 공적 {Progress.Data.merit})</size>", center);
            y += 34;
            if (won)
            {
                string boons = "";
                foreach (var b in combat.Boons) { var d = Gear.Get(b); if (d != null) boons += $"  <color=#{Hex(d.color)}>{d.name}</color>"; }
                GUI.Label(new Rect(0, y, W, 28), $"<size=16>들고 가는 장비  {Gear.Label(combat.Weapon)}{boons}</size>", center);
                y += 32;
                if (flow.NewlyOpenedArt != null)
                {
                    var a = flow.NewlyOpenedArt;
                    GUI.Label(new Rect(0, y, W, 30), $"<color=#9ff0c8>새 검법을 수련할 수 있다 · <b>{a.name}</b>  (공적 {SwordArts.Cost(a.index)})</color>", center);
                    y += 34;
                }
            }
            else
            {
                GUI.Label(new Rect(0, y, W, 28), "<size=16><color=#f99>들고 있던 무기와 기연을 잃었다.</color> 공적은 남는다 — 수련으로 더 강해지자</size>", center);
                y += 34;
            }
            y += 16;
            float bw = 230, x = W / 2 - bw * 1.5f - 12;
            string go = final ? "6단계 다시 (Enter)" : won ? $"{Mathf.Min(Stages.Count, flow.PlayedStage + 1)}단계 출전 (Enter)" : "다시 도전 (Enter)";
            if (GUI.Button(new Rect(x, y, bw, 50), $"<b>{go}</b>", button)) flow.BeginPlay();
            if (GUI.Button(new Rect(x + bw + 12, y, bw, 50), "수련 · 스킬트리 (K)", button)) flow.OpenTree();
            if (GUI.Button(new Rect(x + 2 * (bw + 12), y, bw, 50), "제목으로 (T)", button)) flow.ToTitle();
        }
    }
}
