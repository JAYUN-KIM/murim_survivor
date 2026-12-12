using Murim.CameraRig;
using UnityEngine;

namespace Murim.Combat
{
    /// <summary>
    /// 전투 화면: 단계·보스까지 남은 시간, 보스 체력, 처치·공적, 체력·경험치, 장비(무기·기연), 검법·비기,
    /// 레벨업 능력치 카드, 기연 고르기, 줍는 것 방향 표시.
    /// 제목·수련(스킬트리)·일시정지·결과 화면은 CombatHud.Menus.cs.
    /// </summary>
    public partial class CombatHud : MonoBehaviour
    {
        public CombatSettings settings;
        public PlayerCombat combat;
        public PlayerHealth health;
        public Experience experience;
        public EnemySpawner spawner;
        public GameFlow flow;
        public StageDirector director;

        Font font;
        GUIStyle label, small, title, bigTitle, cardTitle, cardBody, center, button, tiny;
        Texture2D white, keyArt, shade, disc, ring;
        readonly System.Collections.Generic.Dictionary<SwordPath, Texture2D> emblems = new System.Collections.Generic.Dictionary<SwordPath, Texture2D>();
        readonly System.Collections.Generic.Dictionary<string, Texture2D> icons = new System.Collections.Generic.Dictionary<string, Texture2D>();
        Camera cam;
        string learnedText, bannerText;
        Color bannerColor = Color.white;
        float learnedTimer, bannerTimer;

        void Start()
        {
            font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Segoe UI", "Arial" }, 16);
            white = Texture2D.whiteTexture;
            keyArt = Resources.Load<Texture2D>("Art/Title_KeyArt");
            shade = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
            {
                float t = 1f - y / 63f;
                shade.SetPixel(0, y, new Color(0.02f, 0.02f, 0.04f, Mathf.Lerp(0.3f, 0.72f, Mathf.SmoothStep(0f, 1f, t))));
            }
            shade.Apply();
            disc = Circle(64, false);
            ring = Circle(64, true);
            emblems[SwordPath.Hwasan] = Resources.Load<Texture2D>("Art/Sect_Hwasan");
            emblems[SwordPath.Jongnam] = Resources.Load<Texture2D>("Art/Sect_Jongnam");
            emblems[SwordPath.Mudang] = Resources.Load<Texture2D>("Art/Sect_Mudang");
            foreach (var d in SkillBook.Stats) icons[d.icon] = Resources.Load<Texture2D>("Art/Icon_Skill_" + d.icon);
            cam = Camera.main;
            if (director == null) director = FindAnyObjectByType<StageDirector>();
            combat.StatRaised += OnStatRaised;
            combat.Announce += OnAnnounce;
            spawner.EliteSpawned += OnEliteSpawned;
            if (director != null) director.Announced += OnAnnounce;
        }

        void OnDestroy()
        {
            if (combat != null) { combat.StatRaised -= OnStatRaised; combat.Announce -= OnAnnounce; }
            if (spawner != null) spawner.EliteSpawned -= OnEliteSpawned;
            if (director != null) director.Announced -= OnAnnounce;
        }

        /// <summary>둥근 점·고리 그림 (가장자리를 부드럽게)</summary>
        static Texture2D Circle(int n, bool hollow)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float r = n * 0.5f - 1f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n * 0.5f, n * 0.5f));
                    float a = Mathf.Clamp01(r - d + 0.5f);
                    if (hollow) a *= Mathf.Clamp01(d - (r - 4f) + 0.5f);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            t.Apply();
            return t;
        }

        void OnStatRaised(RunStat s, int lv)
        {
            var d = SkillBook.Stat(s);
            learnedText = $"{d.name}  Lv{lv} · {d.perLevel}";
            learnedTimer = 1.6f;
        }

        void OnAnnounce(string text, Color c) => Banner(text, 2.4f, c);

        void OnEliteSpawned(Enemy e) => Banner("마교 장로가 나타났다!", 2.2f, new Color(1f, 0.6f, 0.5f));

        void Banner(string text, float time = 2.2f, Color? c = null)
        {
            bannerText = text;
            bannerTimer = time;
            bannerColor = c ?? new Color(1f, 0.85f, 0.45f);
        }

        void Update()
        {
            if (combat.ChoosingSkill)
            {
                for (int i = 0; i < combat.Choices.Count && i < 9; i++)
                    if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i)) { Pick(i); break; }
            }
            else if (director != null && director.ChoosingBoonOption)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1)) PickBoonOption(0);
                else if (Input.GetKeyDown(KeyCode.Alpha2)) PickBoonOption(1);
            }
            else if (director != null && director.ChoosingBoon)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1)) PickBoon(0);
                else if (Input.GetKeyDown(KeyCode.Alpha2)) PickBoon(1);
                else if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Escape)) PickBoon(-1);
            }
            learnedTimer -= Time.unscaledDeltaTime;
            bannerTimer -= Time.unscaledDeltaTime;
        }

        void Pick(int i)
        {
            combat.Choose(i);
            if (!GameUi.Modal) ThirdPersonCamera.SetCursorLocked(true);
        }

        void PickBoonOption(int i)
        {
            director.ChooseBoonOption(i);
            if (!GameUi.Modal) ThirdPersonCamera.SetCursorLocked(true);
        }

        void PickBoon(int slot)
        {
            director.ChooseBoon(slot);
            if (!GameUi.Modal) ThirdPersonCamera.SetCursorLocked(true);
        }

        void Styles()
        {
            if (label != null) return;
            label = new GUIStyle(GUI.skin.label) { font = font, fontSize = 18, richText = true, alignment = TextAnchor.MiddleCenter };
            label.normal.textColor = Color.white;
            small = new GUIStyle(label) { fontSize = 15, alignment = TextAnchor.MiddleLeft };
            tiny = new GUIStyle(label) { fontSize = 13 };
            title = new GUIStyle(label) { fontSize = 34, fontStyle = FontStyle.Bold };
            title.normal.textColor = new Color(1f, 0.85f, 0.45f);
            bigTitle = new GUIStyle(title) { fontSize = 64 };
            cardTitle = new GUIStyle(label) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter };
            cardBody = new GUIStyle(label) { fontSize = 16, wordWrap = true, alignment = TextAnchor.UpperCenter };
            center = new GUIStyle(label) { fontSize = 20 };
            button = new GUIStyle(GUI.skin.button) { font = font, fontSize = 20, richText = true };
        }

        void Box(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, white);
            GUI.color = old;
        }

        void Tex(Rect r, Texture t, Color c)
        {
            if (t == null) return;
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, t);
            GUI.color = old;
        }

        /// <summary>두 점을 잇는 선 (화면 좌표)</summary>
        void Line(Vector2 a, Vector2 b, Color c, float width)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.5f) return;
            var m = GUI.matrix;
            float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            GUIUtility.RotateAroundPivot(ang, a);
            Box(new Rect(a.x, a.y - width * 0.5f, len, width), c);
            GUI.matrix = m;
        }

        Texture2D Emblem(SwordPath p) => emblems.TryGetValue(p, out var t) ? t : null;
        Texture2D Icon(string key) => key != null && icons.TryGetValue(key, out var t) ? t : null;
        static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        static string Clock(float seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return $"{s / 60:00}:{s % 60:00}";
        }

        void OnGUI()
        {
            Styles();
            GUI.skin.font = font;
            float W = Screen.width, H = Screen.height;

            if (flow.State == GameFlow.Phase.Title) { DrawTitle(W, H); return; }
            if (flow.State == GameFlow.Phase.Tree) { DrawTree(W, H); return; }

            if (health.HurtFlash > 0f) Box(new Rect(0, 0, W, H), new Color(0.8f, 0f, 0f, health.HurtFlash * 0.22f));
            DrawEliteBars();
            DrawPickupMarker(W, H);
            DrawStageBar(W, H);
            DrawExplore(W, H);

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
            GUI.Label(new Rect(bx + bw + 8, by - 6, 120, 24), $"<size=14>경지 <b>{experience.Level}</b></size>", small);

            // 가운데 조준점
            if (!GameUi.Modal)
            {
                Box(new Rect(W / 2 - 3, H / 2 - 3, 6, 6), new Color(0, 0, 0, 0.5f));
                Box(new Rect(W / 2 - 2, H / 2 - 2, 4, 4), new Color(1, 1, 1, 0.85f));
            }

            DrawGear(W, H);
            DrawArt(W, H);

            if (!GameUi.Modal)
            {
                if (flow.IntroTimer > 0f && director != null)
                {
                    float a = Mathf.Clamp01(flow.IntroTimer / 0.6f);
                    GUI.color = new Color(1, 1, 1, a);
                    GUI.Label(new Rect(0, H * 0.2f, W, 50), $"{director.Stage.number}단계 · {director.Stage.name}", title);
                    GUI.Label(new Rect(0, H * 0.2f + 50, W, 30), $"{Mathf.RoundToInt(settings.stageDuration / 60f)}분을 버티면 {director.Stage.boss}이(가) 나타난다", center);
                    GUI.color = Color.white;
                }
                else if (bannerTimer > 0f)
                {
                    var st = new GUIStyle(title) { fontSize = 28 };
                    st.normal.textColor = bannerColor;
                    GUI.Label(new Rect(0, H * 0.19f, W, 50), bannerText, st);
                }
                if (learnedTimer > 0f) GUI.Label(new Rect(0, H * 0.3f, W, 40), $"<color=#9ff0c8>{learnedText}</color>", center);
            }

            if (combat.ChoosingSkill) DrawChoices(W, H);
            else if (director != null && director.ChoosingBoonOption) DrawBoonOptions(W, H);
            else if (director != null && director.ChoosingBoon) DrawBoonChoice(W, H);
            switch (flow.State)
            {
                case GameFlow.Phase.Paused: DrawPause(W, H); break;
                case GameFlow.Phase.Cleared: DrawResult(W, H, true); break;
                case GameFlow.Phase.Defeated: DrawResult(W, H, false); break;
            }
        }

        /// <summary>위: 단계 이름, 보스까지 남은 시간(막대) 또는 보스 체력, 처치·공적</summary>
        void DrawStageBar(float W, float H)
        {
            if (director == null) return;
            float kw = 560, kx = W / 2 - kw / 2;
            Box(new Rect(kx, 10, kw, 58), new Color(0, 0, 0, 0.55f));
            var st = director.Stage;
            var boss = director.Boss;
            if (director.BossOut && boss != null)
            {
                float f = boss.Alive ? Mathf.Clamp01(boss.Hp / boss.MaxHp) : 0f;
                Box(new Rect(kx + 10, 44, kw - 20, 16), new Color(0.15f, 0, 0, 0.9f));
                Box(new Rect(kx + 10, 44, (kw - 20) * f, 16), new Color(0.85f, 0.15f, 0.15f));
                if (boss.Telegraphing) Box(new Rect(kx + 10, 44, kw - 20, 16), new Color(1f, 1f, 1f, 0.25f));
                GUI.Label(new Rect(kx, 12, kw, 30), $"<color=#ff8070><b>{st.boss}</b></color>   <size=15>{st.number}단계 보스</size>", label);
            }
            else
            {
                float f = Mathf.Clamp01(spawner.Elapsed / settings.stageDuration);
                Box(new Rect(kx + 10, 50, kw - 20, 8), new Color(0.1f, 0.1f, 0.1f, 0.9f));
                Box(new Rect(kx + 10, 50, (kw - 20) * f, 8), Color.Lerp(new Color(1f, 0.75f, 0.3f), new Color(1f, 0.3f, 0.25f), f));
                GUI.Label(new Rect(kx, 12, kw, 34),
                    $"<size=16>{st.number}단계 · {st.name}</size>     보스까지 <size=24><b>{Clock(director.Remaining)}</b></size>", label);
            }
            GUI.Label(new Rect(kx + kw + 10, 14, 260, 24), $"처치 <b>{spawner.Kills}</b>", small);
            GUI.Label(new Rect(kx + kw + 10, 38, 260, 24), $"공적 <color=#ffd36b><b>+{director.RunMerit}</b></color>", small);
        }

        /// <summary>오른쪽 아래 (검법 위): 무기 1칸 · 기연 2칸. 왼쪽 아래는 조작 안내 자리</summary>
        void DrawGear(float W, float H)
        {
            float x = W - 300 - 38, y = H - 128 - 112;
            Grade g = combat.Weapon;
            Color gc = Gear.GradeColor(g);
            Box(new Rect(x, y, 230, 32), new Color(0, 0, 0, 0.66f));
            Box(new Rect(x, y, 5, 32), gc);
            GUI.Label(new Rect(x + 12, y, 220, 32), $"<color=#{Hex(gc)}>{Gear.GradeName(g)}</color> {Gear.WeaponName(g)}  <size=13>공격력 ×{Gear.DamageMul[(int)g]:0.00}</size>", small);
            for (int s = 0; s < 2; s++)
            {
                var b = Gear.Get(combat.Boons[s]);
                float yy = y + 38 + s * 34;
                Box(new Rect(x, yy, 230, 30), new Color(0, 0, 0, 0.62f));
                if (b != null)
                {
                    Box(new Rect(x, yy, 5, 30), b.color);
                    GUI.Label(new Rect(x + 12, yy, 220, 30), $"<color=#{Hex(b.color)}>기연</color> {b.name}", small);
                }
                else GUI.Label(new Rect(x + 12, yy, 220, 30), "<color=#aaaaaa>기연 · 빈 칸</color>", small);
            }
        }

        /// <summary>오른쪽 아래: 문파·출전 검법·비기·흐름·판 안 능력치</summary>
        void DrawArt(float W, float H)
        {
            float lx = W - 300, ly = H - 128;
            Box(new Rect(lx - 44, ly - 4, 344, 100), new Color(0, 0, 0, 0.6f));   // 밝은 바닥에서도 읽히게
            var sect = SkillBook.Sect(combat.Path);
            var em = Emblem(combat.Path);
            if (em != null) GUI.DrawTexture(new Rect(lx - 38, ly, 32, 32), em);
            string sectName = sect != null ? $"<color=#{Hex(sect.color)}>{sect.name}</color>" : "무명 검객";
            GUI.Label(new Rect(lx, ly, 300, 24), $"{sectName}  {combat.Art.name}  <size=13>{combat.ComboLength}동작</size>", small);
            string ult;
            if (combat.Ultimate == null) ult = "<color=#b8b8b8>최종 비기 · 아직 전수받지 못함</color>";
            else if (combat.UltimateReady) ult = $"<color=#ff9a8a>비기 · {combat.Ultimate.name} 준비</color>";
            else ult = $"<color=#c8c8c8>비기 · {combat.Ultimate.name} {combat.UltimateCooldown:0}초</color>";
            GUI.Label(new Rect(lx, ly + 24, 300, 22), $"<size=14>{ult}</size>", small);
            string extra = combat.Path == SwordPath.Mudang ? $"흐름 <color=#8fd8ff>{combat.Flow}/{combat.MaxFlow}</color>   " : "";
            GUI.Label(new Rect(lx, ly + 46, 300, 22), $"<size=14>{extra}</size>", small);
            string stats = "";
            foreach (var d in SkillBook.Stats) stats += $"{d.name} <color=#ffd36b>{combat.RunLevel(d.id)}</color>  ";
            GUI.Label(new Rect(lx, ly + 68, 300, 22), $"<size=14>{stats}</size>", small);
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
                Box(new Rect(x, y, w * Mathf.Clamp01(e.Hp / e.MaxHp), 8), e.IsEpic ? new Color(1f, 0.75f, 0.2f) : new Color(0.85f, 0.2f, 0.25f));
                GUI.Label(new Rect(x - 40, y - 26, w + 80, 24), e.IsEpic ? "<color=#ffd040>에픽 마교도</color>" : "마교 장로", label);
            }
        }

        /// <summary>가장 가까운 상자·무기·기연 쪽을 가리키는 표시 (화면 밖이면 가장자리에)</summary>
        void DrawPickupMarker(float W, float H)
        {
            Markers.Clear();
            if (cam == null || director == null || GameUi.Modal || GameUi.HelpOpen) return;
            var ex = director.Explore;
            if (ex != null && ex.IncidentMarker(out Vector3 ip)) DrawMarker(W, H, ip, Exploration.Amber, "돌발");
            if (ex != null && ex.ClueMarker(out Vector3 cp)) DrawMarker(W, H, cp, Exploration.Blue, "탐험");
            if (director.NearestPickup(out Vector3 pos, out Color c)) DrawMarker(W, H, pos, c, null);
        }

        /// <summary>그린 방향 표시 자리들 (점검: HUD와 겹치는가)</summary>
        public static readonly System.Collections.Generic.List<Rect> Markers = new System.Collections.Generic.List<Rect>();

        void DrawMarker(float W, float H, Vector3 pos, Color c, string tag)
        {
            Vector3 sp = cam.WorldToScreenPoint(pos + Vector3.up * 1.2f);
            bool behind = sp.z < 0f;
            Vector2 p = new Vector2(sp.x, H - sp.y);
            if (behind) p = new Vector2(W - p.x, H - p.y);
            // 표시가 들어갈 수 있는 곳: 위 단계 막대(~70) 아래, 아래쪽 체력·장비·검법·안내(아래 250) 위, 좌우 50 안쪽
            Rect safe = MarkerSafeRect(W, H);
            bool off = behind || !safe.Contains(p);
            if (off)
            {
                Vector2 ctr = safe.center, d = (p - ctr);
                if (behind && d.sqrMagnitude < 1f) d = Vector2.down;
                float k = Mathf.Min((safe.width / 2) / Mathf.Max(1e-3f, Mathf.Abs(d.x)), (safe.height / 2) / Mathf.Max(1e-3f, Mathf.Abs(d.y)));
                p = ctr + d * k;
            }
            LastMarker = new Rect(p.x - 40, p.y - 13, 80, 45);
            Markers.Add(LastMarker);
            float dist = Vector3.Distance(pos, combat.transform.position);
            Tex(new Rect(p.x - 9, p.y - 9, 18, 18), disc, new Color(c.r, c.g, c.b, 0.85f));
            Tex(new Rect(p.x - 13, p.y - 13, 26, 26), ring, new Color(1, 1, 1, 0.8f));
            GUI.Label(new Rect(p.x - 40, p.y + 12, 80, 20), tag != null ? $"<size=13><color=#{Hex(c)}>{tag}</color> {dist:0}m</size>" : $"<size=13>{dist:0}m</size>", label);
        }

        /// <summary>탐험: 위쪽 한 줄 목표, 체력 막대 왼쪽에 지닌 보상, 이야기 한 줄</summary>
        void DrawExplore(float W, float H)
        {
            var ex = director != null ? director.Explore : null;
            if (ex == null || GameUi.HelpOpen) return;
            string obj = ex.Objective;
            if (obj != null)
            {
                var r = ObjectiveRect(W);
                Box(r, new Color(0, 0, 0, 0.6f));
                GUI.Label(r, $"<size=15>{obj}</size>", label);
            }
            string tok = ex.Tokens;
            if (tok != null)
            {
                var r = TokenRect(W, H);
                Box(r, new Color(0, 0, 0, 0.55f));
                GUI.Label(new Rect(r.x + 8, r.y, r.width - 10, r.height), $"<size=14><color=#9ff0c8>{tok}</color></size>", small);
            }
            if (ex.StoryTimer > 0f && ex.StoryText != null && !GameUi.Modal)
            {
                float a = Mathf.Clamp01(ex.StoryTimer / 0.8f);
                var r = new Rect(W / 2 - 330, H * 0.3f, 660, 40);
                Box(r, new Color(0.02f, 0.05f, 0.12f, 0.7f * a));
                Box(new Rect(r.x + 12, r.y + 13, 14, 14), new Color(0.35f, 0.6f, 1f, a));   // 푸른 매듭
                GUI.color = new Color(1, 1, 1, a);
                string line = ex.StoryFolded ? "<color=#8fb8ff>푸른 매듭</color> <size=14><color=#aab>…이미 읽은 이야기</color></size>" : $"<color=#cfe0ff>{ex.StoryText}</color>";
                GUI.Label(new Rect(r.x + 30, r.y, r.width - 36, r.height), $"<size=17>{line}</size>", label);
                GUI.color = Color.white;
            }
        }

        public static Rect ObjectiveRect(float W) => new Rect(W / 2 - 300, 72, 600, 28);
        public static Rect TokenRect(float W, float H)
        {
            float bw = Mathf.Min(620, W - 760); if (bw < 300) bw = 300;
            float bx = W / 2 - bw / 2;
            return new Rect(Mathf.Max(8f, bx - 252f), H - 64, 244, 24);
        }

        void DrawBoonOptions(float W, float H)
        {
            Box(new Rect(0, 0, W, H), new Color(0, 0.04f, 0.03f, 0.62f));
            GUI.Label(new Rect(0, H * 0.12f, W, 50), "인연 — 두 기연 중 하나", title);
            GUI.Label(new Rect(0, H * 0.12f + 48, W, 28), "탐험에서 맺은 인연으로 기연을 골라 얻는다", center);
            float cw = 300, ch = 210;
            for (int i = 0; i < 2; i++)
            {
                var r = new Rect(W / 2 - cw - 14 + i * (cw + 28), H * 0.12f + 100, cw, ch);
                if (BoonCard(r, Gear.Get(director.BoonOptions[i]), $"{i + 1}번 후보", $"[{i + 1}] 이것을 얻는다")) PickBoonOption(i);
            }
        }

        /// <summary>보상 방향 표시가 머무는 안쪽 영역 (HUD와 겹치지 않게)</summary>
        /// <summary>표시 가운데가 머무는 곳: 표시(지름 26)·거리 글씨(아래 32)까지 HUD에 닿지 않게</summary>
        public static Rect MarkerSafeRect(float W, float H) => Rect.MinMaxRect(56f, 114f, W - 56f, H - 282f);
        /// <summary>마지막에 그린 보상 표시 자리 (점검: HUD와 겹치는가)</summary>
        public static Rect LastMarker { get; private set; }
        /// <summary>전투 HUD가 차지하는 자리들 (점검용)</summary>
        public static Rect[] HudRects(float W, float H)
        {
            float bw = Mathf.Min(620, W - 760); if (bw < 300) bw = 300;
            return new[]
            {
                new Rect(W / 2 - 280, 10, 560, 58),                 // 단계·남은 시간
                new Rect(W / 2 + 290, 14, 260, 48),                 // 처치·공적
                new Rect(W / 2 - bw / 2 - 2, H - 64, bw + 130, 46), // 체력·경험치
                new Rect(W - 338, H - 240, 230, 102),               // 무기·기연
                new Rect(W - 344, H - 132, 344, 100),               // 검법·비기
                new Rect(W / 2 - 260, H - 128, 520, 34),            // 첫 출전 안내
                ObjectiveRect(W),                                   // 돌발 사건·탐험 목표 한 줄
                TokenRect(W, H),                                    // 지닌 탐험 보상
            };
        }

        void DrawChoices(float W, float H)
        {
            Box(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.5f));
            GUI.Label(new Rect(0, H * 0.14f, W, 50), $"경지 {experience.Level} — 무엇을 단련할까", title);
            int n = combat.Choices.Count;
            float cw = 280, ch = 330, gap = 26;
            float total = n * cw + (n - 1) * gap;
            float x0 = W / 2 - total / 2, y0 = H / 2 - ch / 2;
            for (int i = 0; i < n; i++)
            {
                var id = combat.Choices[i];
                var def = SkillBook.Stat(id);
                int cur = combat.RunLevel(id);
                var r = new Rect(x0 + i * (cw + gap), y0, cw, ch);
                bool hover = r.Contains(Event.current.mousePosition);
                Box(r, hover ? new Color(0.22f, 0.2f, 0.16f, 0.97f) : new Color(0.12f, 0.11f, 0.1f, 0.95f));
                Color bar = id == RunStat.Move ? new Color(0.45f, 0.75f, 1f) : id == RunStat.SwordSpeed ? new Color(1f, 0.85f, 0.35f)
                          : id == RunStat.Qi ? new Color(0.6f, 1f, 0.8f) : new Color(0.8f, 0.7f, 1f);
                Box(new Rect(r.x, r.y, r.width, 4), bar);
                var ic = Icon(def.icon);
                if (ic != null)
                {
                    Box(new Rect(r.x + cw / 2 - 45, r.y + 18, 90, 90), bar);
                    GUI.DrawTexture(new Rect(r.x + cw / 2 - 43, r.y + 20, 86, 86), ic);
                }
                GUI.Label(new Rect(r.x, r.y + 120, cw, 34), def.name, cardTitle);
                GUI.Label(new Rect(r.x, r.y + 156, cw, 26), $"Lv{cur} → <color=#9ff0c8>Lv{cur + 1}</color>  <size=13>(최대 {def.maxLevel})</size>", cardBody);
                GUI.Label(new Rect(r.x + 16, r.y + 188, cw - 32, 50), def.summary, cardBody);
                GUI.Label(new Rect(r.x + 16, r.y + 244, cw - 32, 40), $"<color=#ffd36b>{def.perLevel}</color>", cardBody);
                GUI.Label(new Rect(r.x, r.y + ch - 30, cw, 24), $"[{i + 1}]", cardBody);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) Pick(i);
            }
        }

        void DrawBoonChoice(float W, float H)
        {
            Box(new Rect(0, 0, W, H), new Color(0, 0.04f, 0.03f, 0.62f));
            var nb = Gear.Get(director.PendingBoon);
            GUI.Label(new Rect(0, H * 0.1f, W, 50), "기연을 만났다", title);
            GUI.Label(new Rect(0, H * 0.1f + 48, W, 28), "기연은 두 개까지만 지닐 수 있다. 무엇을 내려놓을까?", center);
            float cw = 300, ch = 210;
            var nr = new Rect(W / 2 - cw / 2, H * 0.1f + 92, cw, ch);
            BoonCard(nr, nb, "새 기연", null);
            for (int s = 0; s < 2; s++)
            {
                var r = new Rect(W / 2 - cw - 14 + s * (cw + 28), nr.yMax + 24, cw, ch);
                var b = Gear.Get(combat.Boons[s]);
                if (BoonCard(r, b, $"{s + 1}번 칸", $"[{s + 1}] 이것과 바꾼다")) PickBoon(s);
            }
            if (GUI.Button(new Rect(W / 2 - 140, nr.yMax + ch + 40, 280, 42), "[3] 그냥 두고 간다", button)) PickBoon(-1);
        }

        bool BoonCard(Rect r, BoonDef b, string head, string action)
        {
            bool hover = action != null && r.Contains(Event.current.mousePosition);
            Box(r, hover ? new Color(0.16f, 0.22f, 0.2f, 0.97f) : new Color(0.08f, 0.11f, 0.1f, 0.95f));
            Color c = b != null ? b.color : Color.gray;
            Box(new Rect(r.x, r.y, r.width, 4), c);
            GUI.Label(new Rect(r.x, r.y + 10, r.width, 22), $"<size=14><color=#aaa>{head}</color></size>", cardBody);
            if (b != null)
            {
                GUI.Label(new Rect(r.x, r.y + 32, r.width, 32), $"<color=#{Hex(c)}>{b.name}</color> <size=14>{b.hanja}</size>", cardTitle);
                GUI.Label(new Rect(r.x + 14, r.y + 74, r.width - 28, 60), b.effect, cardBody);
                GUI.Label(new Rect(r.x + 14, r.y + 136, r.width - 28, 40), $"<size=13><color=#9aa>{b.lore}</color></size>", cardBody);
            }
            if (action != null) GUI.Label(new Rect(r.x, r.yMax - 28, r.width, 24), $"<size=14><color=#ffd36b>{action}</color></size>", cardBody);
            return action != null && GUI.Button(r, GUIContent.none, GUIStyle.none);
        }
    }
}
