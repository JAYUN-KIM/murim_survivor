using Murim.CameraRig;
using UnityEngine;

namespace Murim.Combat
{
    /// <summary>
    /// 전투 화면: 처치 카운터, 체력·경험치 바, 배운 무공, 장로 체력바, 무공 선택 카드,
    /// 그리고 GameFlow의 제목·일시정지·클리어·패배 화면.
    /// </summary>
    public class CombatHud : MonoBehaviour
    {
        public CombatSettings settings;
        public PlayerCombat combat;
        public PlayerHealth health;
        public Experience experience;
        public EnemySpawner spawner;
        public GameFlow flow;

        Font font;
        GUIStyle label, small, title, bigTitle, cardTitle, cardBody, center, button;
        Texture2D white, keyArt, shade;
        readonly System.Collections.Generic.Dictionary<SwordPath, Texture2D> emblems = new System.Collections.Generic.Dictionary<SwordPath, Texture2D>();
        readonly System.Collections.Generic.Dictionary<SkillId, Texture2D> icons = new System.Collections.Generic.Dictionary<SkillId, Texture2D>();
        Camera cam;
        string learnedText, bannerText;
        float learnedTimer, bannerTimer;
        int lastKillMilestone;

        void Start()
        {
            font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Segoe UI", "Arial" }, 16);
            white = Texture2D.whiteTexture;
            // 나노바나나로 만든 그림 (Assets/Resources/Art, 없으면 그림 없이 그린다)
            keyArt = Resources.Load<Texture2D>("Art/Title_KeyArt");
            // 위는 옅고 아래로 갈수록 어두워지는 막 (키아트 위 글자·카드가 읽히도록)
            shade = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
            {
                float t = 1f - y / 63f; // 텍스처 y=0이 화면 아래
                shade.SetPixel(0, y, new Color(0.02f, 0.02f, 0.04f, Mathf.Lerp(0.3f, 0.72f, Mathf.SmoothStep(0f, 1f, t))));
            }
            shade.Apply();
            emblems[SwordPath.Hwasan] = Resources.Load<Texture2D>("Art/Sect_Hwasan");
            emblems[SwordPath.Jongnam] = Resources.Load<Texture2D>("Art/Sect_Jongnam");
            emblems[SwordPath.Mudang] = Resources.Load<Texture2D>("Art/Sect_Mudang");
            foreach (var d in SkillBook.All) icons[d.id] = Resources.Load<Texture2D>("Art/Icon_Skill_" + d.id);
            cam = Camera.main;
            combat.SkillLearned += OnSkillLearned;
            spawner.EliteSpawned += OnEliteSpawned;
        }

        void OnDestroy()
        {
            if (combat != null) combat.SkillLearned -= OnSkillLearned;
            if (spawner != null) spawner.EliteSpawned -= OnEliteSpawned;
        }

        void OnSkillLearned(SkillId id, int lv)
        {
            var d = SkillBook.Get(id);
            learnedText = $"{d.name}  Lv{lv}";
            learnedTimer = 1.6f;
        }

        void OnEliteSpawned(Enemy e)
        {
            Banner("마교 장로가 나타났다!");
        }

        void Banner(string text, float time = 2.2f)
        {
            bannerText = text;
            bannerTimer = time;
        }

        void Update()
        {
            if (combat.ChoosingSkill)
            {
                for (int i = 0; i < combat.Choices.Count && i < 9; i++)
                    if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i)) { Pick(i); break; }
            }

            // 25명마다 중간 알림
            int milestone = spawner.Kills / 25;
            if (milestone > lastKillMilestone && spawner.Kills < settings.killGoal)
            {
                lastKillMilestone = milestone;
                Banner($"마교도 {milestone * 25}명 처치 — 남은 {settings.killGoal - spawner.Kills}명", 1.8f);
            }

            learnedTimer -= Time.unscaledDeltaTime;
            bannerTimer -= Time.unscaledDeltaTime;
        }

        void Pick(int i)
        {
            combat.Choose(i);
            if (!GameUi.Modal) ThirdPersonCamera.SetCursorLocked(true);
        }

        void Styles()
        {
            if (label != null) return;
            label = new GUIStyle(GUI.skin.label) { font = font, fontSize = 18, richText = true, alignment = TextAnchor.MiddleCenter };
            label.normal.textColor = Color.white;
            small = new GUIStyle(label) { fontSize = 15, alignment = TextAnchor.MiddleLeft };
            title = new GUIStyle(label) { fontSize = 34, fontStyle = FontStyle.Bold };
            title.normal.textColor = new Color(1f, 0.85f, 0.45f);
            bigTitle = new GUIStyle(title) { fontSize = 64 };
            cardTitle = new GUIStyle(label) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter };
            cardBody = new GUIStyle(label) { fontSize = 16, wordWrap = true, alignment = TextAnchor.UpperCenter };
            center = new GUIStyle(label) { fontSize = 20 };
            button = new GUIStyle(GUI.skin.button) { font = font, fontSize = 20 };
        }

        void Box(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, white);
            GUI.color = old;
        }

        Texture2D Emblem(SwordPath p) => emblems.TryGetValue(p, out var t) ? t : null;
        Texture2D Icon(SkillId id) => icons.TryGetValue(id, out var t) ? t : null;

        static string Clock(float seconds)
        {
            int s = Mathf.FloorToInt(seconds);
            return $"{s / 60}:{s % 60:00}";
        }

        void OnGUI()
        {
            Styles();
            GUI.skin.font = font;
            float W = Screen.width, H = Screen.height;

            if (flow.State == GameFlow.Phase.Title) { DrawTitle(W, H); return; }

            if (health.HurtFlash > 0f) Box(new Rect(0, 0, W, H), new Color(0.8f, 0f, 0f, health.HurtFlash * 0.22f));
            DrawEliteBars();

            // 상단: 처치 카운터
            float kw = 460, kx = W / 2 - kw / 2;
            Box(new Rect(kx, 10, kw, 50), new Color(0, 0, 0, 0.55f));
            float progress = Mathf.Clamp01(spawner.Kills / (float)settings.killGoal);
            Box(new Rect(kx, 56, kw * progress, 4), new Color(1f, 0.75f, 0.3f));
            GUI.Label(new Rect(kx, 10, kw, 46),
                $"마교도 처치 <size=26><b>{spawner.Kills}</b></size> / {settings.killGoal}     {Clock(spawner.Elapsed)}     경지 <b>{experience.Level}</b>", label);

            // 하단: 체력 · 경험치
            float bw = Mathf.Min(620, W - 760), bx = W / 2 - bw / 2;
            if (bw < 300) { bw = 300; bx = W / 2 - 150; }
            float by = H - 62;
            Box(new Rect(bx - 2, by - 2, bw + 4, 24), new Color(0, 0, 0, 0.6f));
            Box(new Rect(bx, by, bw * Mathf.Clamp01(health.Hp / health.MaxHp), 20), new Color(0.78f, 0.16f, 0.14f));
            GUI.Label(new Rect(bx, by - 1, bw, 22), $"체력 {Mathf.CeilToInt(health.Hp)} / {Mathf.CeilToInt(health.MaxHp)}", label);
            by += 28;
            Box(new Rect(bx - 2, by - 2, bw + 4, 16), new Color(0, 0, 0, 0.6f));
            Box(new Rect(bx, by, bw * Mathf.Clamp01(experience.Xp / (float)experience.XpToNext), 12), new Color(0.35f, 0.85f, 0.6f));

            // 가운데 조준점: 검은 이쪽(카메라 정면)으로, 근처 적이 있으면 그쪽으로 휘두른다
            if (!GameUi.Modal)
            {
                Box(new Rect(W / 2 - 3, H / 2 - 3, 6, 6), new Color(0, 0, 0, 0.5f));
                Box(new Rect(W / 2 - 2, H / 2 - 2, 4, 4), new Color(1, 1, 1, 0.85f));
            }

            // 오른쪽 아래: 문파와 배운 무공 (무당은 흐름도)
            int learnedCount = 1;
            foreach (var d in SkillBook.All) if (combat.Level(d.id) > 0) learnedCount++;
            float lx = W - 260, ly = H - 24 - 24 * learnedCount;
            var sect = SkillBook.Sect(combat.Path);
            string sectName = sect != null ? $"<color=#{ColorUtility.ToHtmlStringRGB(sect.color)}>{sect.name}</color> {sect.art}" : SkillBook.PathName(combat.Path);
            string flowText = combat.Path == SwordPath.Mudang ? $"  흐름 <color=#8fd8ff>{combat.Flow}/{combat.MaxFlow}</color>" : "";
            var em = Emblem(combat.Path);
            if (em != null) GUI.DrawTexture(new Rect(lx - 34, ly - 4, 30, 30), em);
            GUI.Label(new Rect(lx, ly, 260, 24), $"{sectName}  {combat.ComboLength}타{flowText}", small);
            int shown = 1;
            foreach (var d in SkillBook.All)
            {
                int lv = combat.Level(d.id);
                if (lv <= 0) continue;
                var ic = Icon(d.id);
                if (ic != null) GUI.DrawTexture(new Rect(lx - 26, ly + 24 * shown + 1, 22, 22), ic);
                GUI.Label(new Rect(lx, ly + 24 * shown, 240, 24), $"{d.name}  <color=#ffd36b>Lv{lv}</color>", small);
                shown++;
            }

            if (!GameUi.Modal)
            {
                if (flow.IntroTimer > 0f)
                {
                    float a = Mathf.Clamp01(flow.IntroTimer / 0.6f);
                    GUI.color = new Color(1, 1, 1, a);
                    GUI.Label(new Rect(0, H * 0.2f, W, 50), "점령당한 산문에 들어섰다", title);
                    GUI.Label(new Rect(0, H * 0.2f + 50, W, 30), $"마교도 {settings.killGoal}명을 처치하라", center);
                    GUI.color = Color.white;
                }
                else if (bannerTimer > 0f) GUI.Label(new Rect(0, H * 0.18f, W, 50), bannerText, title);
                if (learnedTimer > 0f) GUI.Label(new Rect(0, H * 0.3f, W, 40), $"<color=#9ff0c8>무공 습득 · {learnedText}</color>", center);
            }

            if (combat.ChoosingSkill) DrawChoices(W, H);
            switch (flow.State)
            {
                case GameFlow.Phase.Paused: DrawPause(W, H); break;
                case GameFlow.Phase.Cleared: DrawResult(W, H, true); break;
                case GameFlow.Phase.Defeated: DrawResult(W, H, false); break;
            }
        }

        void DrawEliteBars()
        {
            if (cam == null) return;
            foreach (var e in Enemy.All)
            {
                if (!e.IsElite || !e.Alive) continue;
                Vector3 sp = cam.WorldToScreenPoint(e.Position + Vector3.up * 3f);
                if (sp.z < 0f) continue;
                float w = 90f, x = sp.x - w / 2, y = Screen.height - sp.y;
                Box(new Rect(x - 1, y - 1, w + 2, 10), new Color(0, 0, 0, 0.7f));
                Box(new Rect(x, y, w * Mathf.Clamp01(e.Hp / e.MaxHp), 8), new Color(0.85f, 0.2f, 0.25f));
                GUI.Label(new Rect(x - 40, y - 26, w + 80, 24), "마교 장로", label);
            }
        }

        void DrawTitle(float W, float H)
        {
            // 배경: 타이틀 키아트 (화면을 꽉 채우고 넘치는 부분은 자름) + 글자가 읽히도록 어둡게
            if (keyArt != null)
            {
                GUI.DrawTexture(new Rect(0, 0, W, H), keyArt, ScaleMode.ScaleAndCrop);
                GUI.DrawTexture(new Rect(0, 0, W, H), shade);
            }
            else Box(new Rect(0, 0, W, H), new Color(0.03f, 0.03f, 0.05f, 0.72f));

            float top = H * 0.04f;
            GUI.Label(new Rect(0, top, W, 80), "산문 탈환", bigTitle);
            GUI.Label(new Rect(0, top + 76, W, 30), $"마교에게 점령당한 산문에 정파의 신입 무인이 들어선다 · 목표: 마교도 {settings.killGoal}명 처치", center);
            GUI.Label(new Rect(0, top + 106, W, 28), "<size=17>좌클릭으로 검을 휘두른다. 이어 누르거나 누르고 있으면 연환. 우클릭은 궁극기 자리(준비 중)</size>", center);

            // 문파 선택
            GUI.Label(new Rect(0, top + 138, W, 40), "문파를 고르세요", title);
            int n = SkillBook.Sects.Length;
            float cw = Mathf.Min(320, (W - 80) / n - 20), ch = 300, gap = 20;
            float x0 = W / 2 - (n * cw + (n - 1) * gap) / 2, y0 = top + 184;
            for (int i = 0; i < n; i++)
            {
                var s = SkillBook.Sects[i];
                bool open = SkillBook.SectUnlocked(s.id);
                bool sel = flow.SelectedSect == s.id;
                var r = new Rect(x0 + i * (cw + gap), y0, cw, ch);
                if (sel) Box(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), s.color);
                Box(r, sel ? new Color(0.16f, 0.14f, 0.12f, 0.95f) : new Color(0.08f, 0.08f, 0.09f, 0.9f));
                Box(new Rect(r.x, r.y, r.width, 6), s.color);
                var em = Emblem(s.id);
                float ey = r.y + 14;
                if (em != null)
                {
                    var old = GUI.color;
                    if (!sel) GUI.color = new Color(1, 1, 1, 0.75f);
                    GUI.DrawTexture(new Rect(r.x + cw / 2 - 48, ey, 96, 96), em);
                    GUI.color = old;
                    ey += 100;
                }
                GUI.Label(new Rect(r.x, ey, cw, 32), $"<color=#{ColorUtility.ToHtmlStringRGB(s.color)}>{s.name}</color>", cardTitle);
                GUI.Label(new Rect(r.x, ey + 30, cw, 22), $"<size=15>{s.art}</size>", cardBody);
                GUI.Label(new Rect(r.x + 14, ey + 54, cw - 28, 44), $"<size=15>{s.summary}</size>", cardBody);
                GUI.Label(new Rect(r.x + 14, ey + 100, cw - 28, 44), $"<color=#ffd36b><size=13>{s.traits}</size></color>", cardBody);
                GUI.Label(new Rect(r.x, r.y + ch - 24, cw, 22), open ? $"<size=14>[{i + 1}]</size>" : "<color=#888>잠김 — 거점에서 해금</color>", cardBody);
                if (open && GUI.Button(r, GUIContent.none, GUIStyle.none)) flow.SelectSect(s.id);
            }

            float by = y0 + ch + 16;
            if (flow.BestClearTime > 0f) GUI.Label(new Rect(0, by - 4, W, 24), $"<color=#ffd36b>최고 기록  {Clock(flow.BestClearTime)}</color>", center);
            var sel2 = SkillBook.Sect(flow.SelectedSect);
            if (GUI.Button(new Rect(W / 2 - 150, by + 20, 300, 50), $"{sel2.name}로 시작 (Enter)", button)) flow.BeginPlay();
            if (GUI.Button(new Rect(W / 2 - 150, by + 78, 300, 38), "종료", button)) flow.Quit();
        }

        void DrawPause(float W, float H)
        {
            Box(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.55f));
            GUI.Label(new Rect(0, H * 0.3f, W, 50), "일시정지", title);
            float x = W / 2 - 130, y = H * 0.3f + 80;
            if (GUI.Button(new Rect(x, y, 260, 46), "계속 (Esc)", button)) flow.Pause(false);
            if (GUI.Button(new Rect(x, y + 56, 260, 46), "처음부터 다시 (R)", button)) flow.Restart();
            if (GUI.Button(new Rect(x, y + 112, 260, 46), "종료", button)) flow.Quit();
        }

        void DrawResult(float W, float H, bool cleared)
        {
            Box(new Rect(0, 0, W, H), cleared ? new Color(0.05f, 0.04f, 0.02f, 0.72f) : new Color(0.12f, 0, 0, 0.72f));
            GUI.Label(new Rect(0, H * 0.16f, W, 80), cleared ? "산문 탈환" : "쓰러졌다", bigTitle);
            GUI.Label(new Rect(0, H * 0.16f + 80, W, 30), cleared ? $"마교도 {settings.killGoal}명을 베어 산문을 되찾았다" : "마교의 포위를 뚫지 못했다", center);

            var m = flow.motor;
            string record = cleared && flow.NewRecord ? "   <color=#ffd36b>새 기록!</color>" : "";
            string lines =
                $"시간  {Clock(spawner.Elapsed)}{record}\n" +
                $"처치  {spawner.Kills}명 (장로 {spawner.EliteKills})\n" +
                $"경지  {experience.Level}\n" +
                $"벽타기 {m.WallClimbCount} · 착지 강화 {m.EnhancedLandingCount} · 벽→대시→착지 연계 {m.ComboCount}\n" +
                $"무공  {string.Join(", ", flow.LearnedSkills())}";
            GUI.Label(new Rect(W / 2 - 360, H * 0.16f + 130, 720, 170), lines, new GUIStyle(cardBody) { fontSize = 19, alignment = TextAnchor.UpperCenter });
            if (flow.BestClearTime > 0f) GUI.Label(new Rect(0, H * 0.16f + 300, W, 30), $"최고 기록  {Clock(flow.BestClearTime)}", center);

            float x = W / 2 - 130, y = H * 0.7f;
            if (GUI.Button(new Rect(x, y, 260, 52), "같은 문파로 다시 (Enter)", button)) flow.Restart();
            if (GUI.Button(new Rect(x, y + 60, 260, 40), "문파 바꾸기 (T)", button)) flow.ToTitle();
            if (GUI.Button(new Rect(x, y + 108, 260, 40), "종료", button)) flow.Quit();
        }

        void DrawChoices(float W, float H)
        {
            Box(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.5f));
            GUI.Label(new Rect(0, H * 0.14f, W, 50), $"경지 {experience.Level} — 무공을 고르세요", title);
            int n = combat.Choices.Count;
            float cw = 300, ch = 340, gap = 26;
            float total = n * cw + (n - 1) * gap;
            float x0 = W / 2 - total / 2, y0 = H / 2 - ch / 2;
            for (int i = 0; i < n; i++)
            {
                var id = combat.Choices[i];
                var def = SkillBook.Get(id);
                int cur = combat.Level(id);
                var r = new Rect(x0 + i * (cw + gap), y0, cw, ch);
                bool hover = r.Contains(Event.current.mousePosition);
                Box(r, hover ? new Color(0.22f, 0.2f, 0.16f, 0.97f) : new Color(0.12f, 0.11f, 0.1f, 0.95f));
                var owner = SkillBook.Sect(def.path);
                Color bar = owner != null ? owner.color : def.movementLinked ? new Color(0.4f, 0.75f, 1f) : new Color(1f, 0.75f, 0.3f);
                Box(new Rect(r.x, r.y, r.width, 4), bar);
                // 무공 아이콘 (나노바나나 그림, 없으면 건너뜀)
                var ic = Icon(id);
                if (ic != null)
                {
                    Box(new Rect(r.x + cw / 2 - 45, r.y + 13, 90, 90), bar);
                    GUI.DrawTexture(new Rect(r.x + cw / 2 - 43, r.y + 15, 86, 86), ic);
                }
                r.y += 92; // 아이콘 아래로 글을 내린다 (버튼 영역은 아래에서 다시 원래 크기로)
                GUI.Label(new Rect(r.x, r.y + 16, cw, 34), def.name, cardTitle);
                string tag = cur == 0 ? "<color=#9ff0c8>새 무공</color>" : $"Lv{cur} → Lv{cur + 1}";
                if (owner != null) tag += $"  <color=#{ColorUtility.ToHtmlStringRGB(owner.color)}>{owner.name} 비전</color>";
                GUI.Label(new Rect(r.x, r.y + 52, cw, 26), tag, cardBody);
                GUI.Label(new Rect(r.x + 16, r.y + 84, cw - 32, 60), def.summary, cardBody);
                GUI.Label(new Rect(r.x + 16, r.y + 150, cw - 32, 70), $"<color=#ffd36b>{def.levelText(cur + 1)}</color>", cardBody);
                if (def.movementLinked) GUI.Label(new Rect(r.x, r.y + ch - 92 - 54, cw, 24), "<color=#8cc8ff>경공 연계</color>", cardBody);
                GUI.Label(new Rect(r.x, r.y + ch - 92 - 28, cw, 24), $"[{i + 1}]", cardBody);
                r.y -= 92;
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) Pick(i);
            }
        }
    }
}
