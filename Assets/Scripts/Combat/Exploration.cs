using System.Collections.Generic;
using System.Text;
using Murim.Movement;
using UnityEngine;
using UnityEngine.AI;

namespace Murim.Combat
{
    public enum ExploreReward { Pill, Training, Merit15, Merit25, Appraisal, Affinity, Vision }

    /// <summary>
    /// 탐험처와 돌발 사건 (P2 탐험·랜덤 이벤트 기획안 v1).
    /// - 탐험처: 단계마다 셋 중 둘이 열린다. 단서를 따라 스스로 찾아가고, 9분 30초까지 다시 찾아갈 수 있다. 보상은 판당 한 번.
    /// - 돌발 사건: 단계마다 셋 중 둘(직전 판에 빠진 사건 먼저). 2:05 · 6:35에 시작해 40초. 시계는 단계 시계(실제 활동 시간)를 쓴다.
    /// - 기본 상자 3 · 에픽 3 · 기연 1 · 보스는 탐험과 상관없이 그대로. 보스가 나오면 남은 사건·목표는 정리된다.
    /// 이 파일은 공통 틀이고, 단계별 장소·사건은 Exploration.Stage1.cs 처럼 따로 둔다.
    /// </summary>
    public partial class Exploration : MonoBehaviour
    {
        public StageDirector director;

        public const float FirstIncident = 125f, SecondIncident = 395f, IncidentLength = 40f, SiteDeadline = 570f;
        static readonly float[] IncidentTimes = { FirstIncident, SecondIncident };

        public static readonly Color Blue = new Color(0.45f, 0.72f, 1f);
        public static readonly Color Amber = new Color(1f, 0.66f, 0.28f);
        static readonly Color Jade = new Color(0.4f, 1f, 0.75f);

        static readonly string[] Story =
        {
            "찻잔은 여섯인데, 객잔에 남은 짐은 하나뿐이었다.",
            "여섯 표사는 바람에 젖지 않도록 같은 편지를 나눠 품었다.",
            "산채 장부에는 금은 한 냥 없이 사람 이름만 빼곡했다.",
            "꽃물에 적신 종이 위로, 마교에 끌려간 이들의 고향이 떠올랐다.",
            "전령은 다섯 번 돌아왔다. 여섯 번째에는 그림자만 돌아왔다.",
            "표물이란, 끝내 집에 돌아가지 못한 이들의 이름이었다.",
        };

        internal PlayerCombat Combat => director.combat;
        internal PlayerHealth Health => director.health;
        internal EnemySpawner Spawner => director.spawner;
        internal Experience Exp { get; private set; }
        internal PlayerMotor Motor { get; private set; }
        internal readonly System.Random rng = new System.Random();
        internal Transform root;

        public int StageNumber { get; private set; }
        public bool Active { get; private set; }
        public readonly List<Site> Sites = new List<Site>();
        public readonly List<Incident> Incidents = new List<Incident>();
        public readonly List<Incident> Picked = new List<Incident>();
        public Incident Current { get; private set; }
        int nextIncident, devIncident;
        bool sitesClosed;

        // 지닌 보상
        public bool HasAppraisal { get; private set; }
        public bool HasAffinity { get; private set; }
        public int VisionLeft { get; private set; }
        public string VisionName { get; private set; }
        public float SweepTime { get; private set; }
        bool sweepArmed, visionOn;
        float visionTick;
        readonly List<Vector3> walls = new List<Vector3>();

        // 점검용 기록
        public int RewardsGiven { get; private set; }
        public readonly List<string> RewardLog = new List<string>();
        public int AppraisalsUsed { get; private set; }
        public int AffinitiesUsed { get; private set; }
        public int VisionShown { get; private set; }
        public int OrbsSwept { get; private set; }
        public int IncidentsStarted { get; private set; }
        public int IncidentsDone { get; private set; }
        public int IncidentsExpired { get; private set; }
        public int IncidentsReplaced { get; private set; }
        public int IncidentsSkipped { get; private set; }

        // 이야기 (청연표국의 마지막 표행)
        public string StoryText { get; private set; }
        public float StoryTimer { get; private set; }
        public bool StoryFound { get; private set; }
        public bool StoryFolded { get; private set; }

        // ------------------------------------------------------------------ 한 판의 시작과 끝
        public void Begin(int stage, bool timeline)
        {
            End();
            if (Exp == null) Exp = Spawner.experience != null ? Spawner.experience : Combat.GetComponent<Experience>();
            if (Motor == null && Combat.motor != null)
            {
                Motor = Combat.motor;
                Motor.Landed += OnLanded;
                Motor.StateChanged += OnState;
            }
            ExploreProps.Init(Combat);
            StageNumber = stage;
            HasAppraisal = HasAffinity = false;
            VisionLeft = 0; VisionName = null; visionOn = false;
            SweepTime = 0f; sweepArmed = false;
            ClearDashBonus();
            ClearDrumQuiet();
            RewardsGiven = 0; RewardLog.Clear();
            AppraisalsUsed = AffinitiesUsed = VisionShown = OrbsSwept = 0;
            IncidentsStarted = IncidentsDone = IncidentsExpired = IncidentsReplaced = IncidentsSkipped = 0;
            StoryText = null; StoryTimer = 0f; StoryFound = StoryFolded = false;
            Health.ClearShield();
            nextIncident = 0; devIncident = 0; sitesClosed = false; Current = null; retrySlot = -1;
            Sites.Clear(); Incidents.Clear(); Picked.Clear();
            if (!timeline || director.Map == null) return;

            root = new GameObject("Exploration").transform;
            walls.Clear();
            foreach (var t in director.Map.GetComponentsInChildren<Transform>())
                if (t.name.StartsWith("RuinWall")) walls.Add(t.position);
            BuildStage(stage);
            if (Sites.Count == 0 && Incidents.Count == 0) return;
            Active = true;

            // 탐험처: 셋 중 둘 (만들 수 없는 곳은 건너뛴다)
            var order = Shuffled(Sites.Count);
            int opened = 0;
            foreach (int i in order)
            {
                if (opened >= 2) break;
                if (OpenSite(Sites[i])) opened++;
            }
            PickIncidents();
            var sb = new StringBuilder($"[탐험] {stage}단계 탐험처:");
            foreach (var s in Sites) if (s.open) sb.Append(' ').Append(s.name);
            sb.Append(" / 돌발 사건:");
            foreach (var p in Picked) sb.Append(' ').Append(p.name);
            Debug.Log(sb.ToString());
        }

        /// <summary>판이 끝났다 (돌파·패배·포기·단계 전환): 남은 사건과 장소를 모두 거둔다</summary>
        public void End()
        {
            Active = false;
            if (Current != null) { Current.Cleanup(); Current = null; }
            foreach (var s in Sites) s.Cleanup();
            if (root != null) Destroy(root.gameObject);
            root = null;
            SweepTime = 0f; sweepArmed = false;
            ClearDashBonus();
            ClearDrumQuiet();
        }

        bool OpenSite(Site s)
        {
            if (s.open) return true;
            s.x = this;
            if (!s.Build()) { s.Cleanup(); return false; }
            s.open = true;
            return true;
        }

        void PickIncidents()
        {
            int n = Incidents.Count;
            for (int i = 0; i < n; i++) Incidents[i].index = i;
            if (n == 0) return;
            int missed = PlayerPrefs.GetInt(PrefKey("missed"), 0);
            int lastFirst = PlayerPrefs.GetInt(PrefKey("first"), -1);
            var idx = Shuffled(n);
            // 직전 판에 빠진 사건을 먼저
            idx.Sort((a, b) => (((missed >> a) & 1) == 1 ? 0 : 1).CompareTo(((missed >> b) & 1) == 1 ? 0 : 1));
            for (int k = 0; k < Mathf.Min(2, n); k++) Picked.Add(Incidents[idx[k]]);
            // 같은 사건이 연달아 같은 시각(첫 자리)에 나오면 순서를 바꾼다
            if (Picked.Count == 2 && Picked[0].index == lastFirst) { var t = Picked[0]; Picked[0] = Picked[1]; Picked[1] = t; }
            int nowMissed = 0;
            foreach (var inc in Incidents) if (!Picked.Contains(inc)) nowMissed |= 1 << inc.index;
            PlayerPrefs.SetInt(PrefKey("missed"), nowMissed);
            PlayerPrefs.SetInt(PrefKey("first"), Picked[0].index);
            PlayerPrefs.Save();
        }

        string PrefKey(string what) => $"murim.explore{(DevMode.On ? ".dev" : "")}.s{StageNumber}.{what}";

        List<int> Shuffled(int n)
        {
            var l = new List<int>();
            for (int i = 0; i < n; i++) l.Add(i);
            for (int i = n - 1; i > 0; i--) { int j = rng.Next(i + 1); int t = l[i]; l[i] = l[j]; l[j] = t; }
            return l;
        }

        // ------------------------------------------------------------------ 매 프레임 (단계 시계 t)
        public void Tick(float t, float dt)
        {
            clockNow = t;
            if (StoryTimer > 0f) StoryTimer -= dt;
            if (SweepTime > 0f) { SweepTime -= dt; if (SweepTime <= 0f) { SweepTime = 0f; sweepArmed = false; } }
            TickVision(dt);
            TickDashBonus();
            if (!Active) return;
            if (!sitesClosed)
            {
                if (t >= SiteDeadline) CloseSites("탐험 마감 — 남은 단서가 바람에 흩어졌다");
                else foreach (var s in Sites) if (s.open && !s.done) s.Tick(dt);
            }
            if (Current != null)
            {
                Current.Remaining = Current.EndTime - t;
                Current.Tick(dt);                       // 제한 시각 전의 마지막 성공을 먼저 본다
                if (Current.Finished) FinishIncident(true);
                else if (t >= Current.EndTime) FinishIncident(false);
            }
            else if (retrySlot >= 0)
            {
                // 둘 자리가 없었다: 1.5초마다 다시 (지붕 위·좁은 곳에서 내려오면 생긴다), 12초 지나면 건너뜀
                if (director.BossOut) retrySlot = -1;
                else if (t >= retryAt)
                {
                    bool last = t >= retryEnd - IncidentLength + RetryWindow;
                    if (StartIncident(retrySlot, retryEnd, last) || last) retrySlot = -1;
                    else retryAt = t + 1.5f;
                }
            }
            else if (nextIncident < Picked.Count && !director.BossOut && t >= IncidentTimes[nextIncident])
            {
                float at = IncidentTimes[nextIncident];
                int slot = nextIncident++;
                if (!StartIncident(slot, at + IncidentLength, false)) { retrySlot = slot; retryEnd = at + IncidentLength; retryAt = t + 1.5f; }
            }
        }

        int retrySlot = -1;
        float retryAt, retryEnd;
        public const float RetryWindow = 12f;
        public int IncidentRetries { get; private set; }

        bool StartIncident(int slot, float endTime, bool giveUp)
        {
            var inc = Picked[slot];
            inc.x = this;
            if (!inc.Prepare())
            {
                inc.Cleanup();
                // 둘 자리가 없으면 이번 판에 뽑히지 않은 사건으로 바꾼다
                Incident alt = null;
                foreach (var o in Incidents)
                {
                    if (Picked.Contains(o)) continue;
                    o.x = this;
                    if (o.Prepare()) { alt = o; break; }
                    o.Cleanup();
                }
                if (alt == null)
                {
                    if (giveUp) { IncidentsSkipped++; Debug.Log($"[탐험] {inc.name}: {RetryWindow:0}초 동안 둘 자리가 없어 건너뜀"); }
                    else IncidentRetries++;
                    return false;
                }
                IncidentsReplaced++;
                Picked[slot] = alt;
                inc = alt;
            }
            Launch(inc, endTime);
            return true;
        }

        void Launch(Incident inc, float endTime)
        {
            Current = inc;
            inc.EndTime = endTime;
            inc.Remaining = endTime - Spawner.Elapsed;
            inc.Finished = false;
            IncidentsStarted++;
            director.Announce($"돌발 · {inc.name}" + (string.IsNullOrEmpty(inc.Line) ? "" : $"  {inc.Line}"), Amber);
            Debug.Log($"[탐험] 돌발 사건 시작: {inc.name} ({Spawner.Elapsed:0.0}초 ~ {endTime:0.0}초)");
        }

        void FinishIncident(bool success)
        {
            var inc = Current;
            Current = null;
            inc.Cleanup();
            if (success) IncidentsDone++;
            else
            {
                IncidentsExpired++;
                director.Announce($"{inc.name} — 때를 놓쳤다", new Color(0.8f, 0.8f, 0.8f));
            }
        }

        void CloseSites(string message)
        {
            if (sitesClosed) return;
            sitesClosed = true;
            bool left = false;
            foreach (var s in Sites) { if (s.open && !s.done) left = true; s.Cleanup(); }
            if (left && message != null) director.Announce(message, new Color(0.75f, 0.8f, 0.9f));
        }

        /// <summary>보스가 나왔다: 남은 사건과 목표는 보스전에 따라오지 않는다 (비전은 남는다)</summary>
        public void CloseForBoss()
        {
            if (Current != null) { Current.Cleanup(); Current = null; }
            nextIncident = Picked.Count;
            retrySlot = -1;
            CloseSites(null);
        }

        /// <summary>개발용 건너뛰기: 건너뛴 구간의 사건은 일어나지 않은 것으로 친다</summary>
        public void SkipTo(float t)
        {
            while (nextIncident < Picked.Count && IncidentTimes[nextIncident] + IncidentLength <= t) { nextIncident++; IncidentsSkipped++; }
            if (Current != null && t >= Current.EndTime) { Current.Cleanup(); Current = null; IncidentsSkipped++; }
            if (retrySlot >= 0 && t >= retryEnd) { retrySlot = -1; IncidentsSkipped++; }
        }

        /// <summary>돌파: 쓰지 않은 감정은 공적 15로 바꾸고, 인연은 사라진다</summary>
        public void SettleUnused()
        {
            if (HasAppraisal) { HasAppraisal = false; director.Announce("쓰지 않은 감정 — " + Merit(15), Amber); }
            HasAffinity = false;
        }

        // ------------------------------------------------------------------ 개발·점검
        /// <summary>개발용 (F8): 이 단계의 사건을 차례로 바로 일으킨다</summary>
        public bool DevNextIncident() => ForceIncident(devIncident++ % Mathf.Max(1, Incidents.Count));

        public bool ForceIncident(int i)
        {
            if (!Active || i < 0 || i >= Incidents.Count) return false;
            if (Current != null) { Current.Cleanup(); Current = null; }
            var inc = Incidents[i];
            inc.x = this;
            if (!inc.Prepare()) { inc.Cleanup(); director.Announce($"{inc.name} — 여기서는 일어날 자리가 없다", Color.gray); return false; }
            Launch(inc, Spawner.Elapsed + IncidentLength);
            return true;
        }

        /// <summary>개발용 (Shift+F8): 셋 다 연다</summary>
        public void OpenAllSites()
        {
            if (!Active) return;
            sitesClosed = false;
            foreach (var s in Sites) OpenSite(s);
        }

        public int ObjectCount => root != null ? root.GetComponentsInChildren<Transform>(true).Length - 1 : 0;

        // ------------------------------------------------------------------ 보상
        /// <summary>보상을 한꺼번에 주고 한 줄로 알린다</summary>
        internal void Give(string from, params ExploreReward[] rs)
        {
            var sb = new StringBuilder(from);
            foreach (var r in rs) sb.Append(" · ").Append(GiveOne(r));
            director.Announce(sb.ToString(), Jade);
        }

        string GiveOne(ExploreReward r)
        {
            RewardsGiven++;
            RewardLog.Add(r.ToString());
            switch (r)
            {
                case ExploreReward.Pill:
                    {
                        float amt = Health.MaxHp * 0.25f;
                        if (Health.Hp >= Health.MaxHp - 0.5f) { Health.GiveShield(amt, 60f); return $"소환단 보호막 {amt:0}"; }
                        Health.Heal(amt);
                        return $"소환단 체력 +{amt:0}";
                    }
                case ExploreReward.Training:
                    {
                        int xp = Mathf.Max(1, Mathf.RoundToInt(Exp.XpToNext * 0.3f));
                        Exp.AddXp(xp);
                        return $"수련 경험 +{xp}";
                    }
                case ExploreReward.Merit15: return Merit(15);
                case ExploreReward.Merit25: return Merit(25);
                case ExploreReward.Appraisal:
                    if (HasAppraisal || director.ChestsLeft <= 0) return "감정 대신 " + Merit(15);
                    HasAppraisal = true;
                    return "감정 (다음 상자 두 번 뽑기)";
                case ExploreReward.Affinity:
                    if (HasAffinity || director.BoonTaken) return "인연 대신 " + Merit(15);
                    HasAffinity = true;
                    return "인연 (4분 기연 둘 중 고르기)";
                case ExploreReward.Vision:
                    VisionLeft = 2;
                    VisionName = VisionNames[Mathf.Clamp(StageNumber - 1, 0, VisionNames.Length - 1)];
                    return $"비전 「{VisionName}」";
            }
            return "";
        }

        static readonly string[] VisionNames = { "돌담의 흔적", "풍문청음", "청고결", "잔향독해", "답진청음", "역천향" };

        string Merit(int v)
        {
            int m = Mathf.RoundToInt(v * director.Stage.merit);
            director.AddMerit(m);
            return $"공적 +{m}";
        }

        /// <summary>감정을 쓴다 (기본 상자를 열 때)</summary>
        public bool UseAppraisal()
        {
            if (!HasAppraisal) return false;
            HasAppraisal = false;
            AppraisalsUsed++;
            return true;
        }

        /// <summary>인연을 쓴다 (4분 기연을 주울 때)</summary>
        public bool UseAffinity()
        {
            if (!HasAffinity) return false;
            HasAffinity = false;
            AffinitiesUsed++;
            return true;
        }

        /// <summary>단계에서 처음 탐험처를 끝내면 이야기 한 줄 (이미 읽은 문장은 접어 둔다)</summary>
        internal void SiteDone(Site s)
        {
            s.done = true;
            if (StoryFound || StageNumber < 1 || StageNumber > Story.Length) return;
            StoryFound = true;
            StoryText = Story[StageNumber - 1];
            string k = PrefKey("story").Replace(".dev", "");
            StoryFolded = PlayerPrefs.GetInt(k, 0) == 1;
            PlayerPrefs.SetInt(k, 1);
            PlayerPrefs.Save();
            StoryTimer = StoryFolded ? 3.5f : 7f;
        }

        // ------------------------------------------------------------------ 비전 · 술기운
        void TickVision(float dt)
        {
            if (VisionLeft <= 0 || !director.BossOut || director.Boss == null || !director.Boss.Alive) return;
            var b = director.Boss;
            if (b.Telegraphing)
            {
                if (!visionOn)
                {
                    visionOn = true;
                    VisionShown++;
                    DustNearestWall();
                }
                visionTick -= dt;
                if (visionTick <= 0f)
                {
                    visionTick = 0.1f;
                    SwordFx.GroundStreak(b.Position + Vector3.up * 0.06f, b.ChargeDirection, 12f, new Color(1f, 1f, 1f, 0.85f), Combat.Glow, 1.8f, 0.14f);
                }
            }
            else if (visionOn)
            {
                visionOn = false;
                VisionLeft--;
            }
        }

        /// <summary>비전 「돌담의 흔적」: 가까운 돌담에서 흰 먼지가 인다 (돌진을 받아 낼 담)</summary>
        void DustNearestWall()
        {
            Vector3 me = Combat.transform.position;
            float best = 16f * 16f;
            Vector3 at = default;
            bool found = false;
            foreach (var w in walls)
            {
                float d = (w - me).sqrMagnitude;
                if (d < best) { best = d; at = w; found = true; }
            }
            if (!found) return;
            SwordFx.GroundRing(at + Vector3.up * 0.1f, 1.8f, Color.white, Combat.Glow);
            HitFeel.Spark(at + Vector3.up * 1.2f, Vector3.up, Color.white, 1.2f, false);
        }

        void OnState(PlayerMotor.MoveState from, PlayerMotor.MoveState to)
        {
            if (SweepTime > 0f && to == PlayerMotor.MoveState.Dash && from == PlayerMotor.MoveState.Airborne) sweepArmed = true;
        }

        void OnLanded(PlayerMotor.LandingInfo li)
        {
            if (!sweepArmed) return;
            sweepArmed = false;
            if (SweepTime <= 0f || Exp == null) return;
            OrbsSwept += Exp.PullOrbs(li.position, 5f);
            SwordFx.GroundRing(li.position + Vector3.up * 0.05f, 5f, Blue, Combat.Glow);
        }

        void OnDestroy()
        {
            if (Motor != null) { Motor.Landed -= OnLanded; Motor.StateChanged -= OnState; }
        }

        // ------------------------------------------------------------------ HUD
        /// <summary>가장 가까운 탐험 단서 (멀리 있으면 안 보인다 · 이미 찾은 곳은 늘 보인다)</summary>
        public bool ClueMarker(out Vector3 pos)
        {
            pos = default;
            if (!Active || sitesClosed) return false;
            Vector3 me = Combat.transform.position;
            float best = float.MaxValue;
            foreach (var s in Sites)
            {
                if (!s.open || s.done || !s.Marker(out Vector3 p)) continue;
                float d = (p - me).sqrMagnitude;
                if (!s.found && d > 45f * 45f) continue;
                if (d < best) { best = d; pos = p; }
            }
            return best < float.MaxValue;
        }

        public bool IncidentMarker(out Vector3 pos)
        {
            pos = default;
            return Current != null && Current.Marker(out pos);
        }

        /// <summary>위쪽 한 줄 목표: 지금 사건, 아니면 진행 중인 탐험</summary>
        public string Objective
        {
            get
            {
                if (Current != null) return $"<color=#ffb060>돌발 · {Current.name}</color>  {Current.Goal}  <b>{Mathf.CeilToInt(Mathf.Max(0f, Current.Remaining))}초</b>";
                if (!Active || sitesClosed) return null;
                foreach (var s in Sites)
                    if (s.open && s.found && !s.done && s.Goal != null) return $"<color=#8fc0ff>탐험 · {s.name}</color>  {s.Goal}";
                return null;
            }
        }

        /// <summary>지닌 탐험 보상 (HUD 한 줄)</summary>
        public string Tokens
        {
            get
            {
                var sb = new StringBuilder();
                if (HasAppraisal) sb.Append("감정  ");
                if (HasAffinity) sb.Append("인연  ");
                if (VisionLeft > 0) sb.Append($"비전 {VisionLeft}  ");
                if (Health.Shield > 0f) sb.Append($"보호막 {Mathf.CeilToInt(Health.Shield)}  ");
                if (SweepTime > 0f) sb.Append($"술기운 {Mathf.CeilToInt(SweepTime)}초  ");
                if (DashBonusTime > 0f) sb.Append($"학의 깃 {Mathf.CeilToInt(DashBonusTime)}초  ");
                if (DrumQuietTime > 0f) sb.Append($"북 잠잠 {Mathf.CeilToInt(DrumQuietTime)}초  ");
                return sb.Length > 0 ? sb.ToString().TrimEnd() : null;
            }
        }

        // ------------------------------------------------------------------ 장소와 사건의 바탕
        public abstract class Site
        {
            public Exploration x;
            public string name;
            public bool open, found, done;
            protected readonly List<GameObject> objs = new List<GameObject>();
            /// <summary>단서와 소품을 놓는다. 놓을 수 없으면 false</summary>
            public abstract bool Build();
            public abstract void Tick(float dt);
            public abstract bool Marker(out Vector3 p);
            public virtual string Goal => null;
            /// <summary>점검용: 지금 서야 할 자리 (choice로 갈림길을 고른다)</summary>
            public abstract bool DebugTarget(int choice, out Vector3 p);
            protected GameObject Keep(GameObject g) { if (x.root != null) g.transform.SetParent(x.root, true); objs.Add(g); return g; }
            public virtual void Cleanup() { foreach (var o in objs) if (o != null) Destroy(o); objs.Clear(); }
        }

        public abstract class Incident
        {
            public Exploration x;
            public string name, Line;
            public int index;
            public float EndTime, Remaining;
            public bool Finished;
            protected readonly List<GameObject> objs = new List<GameObject>();
            /// <summary>플레이어 가까이에 둘 자리를 찾고 소품을 놓는다. 자리가 없으면 false</summary>
            public abstract bool Prepare();
            public abstract void Tick(float dt);
            public abstract bool Marker(out Vector3 p);
            public abstract string Goal { get; }
            public abstract bool DebugTarget(int choice, out Vector3 p);
            protected GameObject Keep(GameObject g) { if (x.root != null) g.transform.SetParent(x.root, true); objs.Add(g); return g; }
            public virtual void Cleanup() { foreach (var o in objs) if (o != null) Destroy(o); objs.Clear(); }
        }

        // ------------------------------------------------------------------ 자리 찾기
        internal Vector3 PlayerPos => Combat.transform.position;
        internal Vector3 L(float lx, float ly, float lz) => director.Map.transform.position + new Vector3(lx, ly, lz);

        /// <summary>플레이어가 p 가까이 (수평 r, 높이 차 dyMin~dyMax)</summary>
        internal bool Near(Vector3 p, float r, float dyMin = -1.6f, float dyMax = 2.4f)
        {
            Vector3 d = PlayerPos - p;
            if (d.y < dyMin || d.y > dyMax) return false;
            d.y = 0f;
            return d.sqrMagnitude <= r * r && !Health.Dead;
        }

        static NavMeshPath probe;

        internal bool PathOk(Vector3 a, Vector3 b)
        {
            if (probe == null) probe = new NavMeshPath();
            return NavMesh.CalculatePath(a, b, NavMesh.AllAreas, probe) && probe.status == NavMeshPathStatus.PathComplete;
        }

        /// <summary>a 근처의 걸어 다니는 바닥 (r 안)</summary>
        internal bool Floor(Vector3 a, float r, out Vector3 p)
        {
            p = default;
            if (!NavMesh.SamplePosition(a, out NavMeshHit h, r, NavMesh.AllAreas)) return false;
            p = h.position;
            return true;
        }

        /// <summary>center에서 dmin~dmax 떨어진 바닥 (위에서 처음 닿는 곳이 바닥이고, 플레이어까지 길이 이어진다)</summary>
        internal bool FloorAround(Vector3 center, float dmin, float dmax, out Vector3 p, System.Func<Vector3, bool> ok = null, int tries = 30)
        {
            Vector3 me = Spawner.PlayerGround();
            var map = director.Map;
            float top = map.navBounds.max.y + 5f;
            for (int k = 0; k < tries; k++)
            {
                float a = (float)(rng.NextDouble() * Mathf.PI * 2.0), r = Mathf.Lerp(dmin, dmax, (float)rng.NextDouble());
                Vector3 c = center + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                if (!map.Contains(c)) continue;
                if (!Physics.Raycast(new Vector3(c.x, top, c.z), Vector3.down, out RaycastHit rh, map.navBounds.size.y + 20f, GameLayers.World, QueryTriggerInteraction.Ignore)) continue;
                if (rh.collider.GetComponentInParent<WalkFloor>() == null) continue;
                if (!NavMesh.SamplePosition(rh.point, out NavMeshHit h, 1f, NavMesh.AllAreas) || Mathf.Abs(h.position.y - rh.point.y) > 0.6f) continue;
                if (ok != null && !ok(h.position)) continue;
                if (!PathOk(h.position, me)) continue;
                p = h.position;
                return true;
            }
            p = default;
            return false;
        }

        /// <summary>바닥에서 1~5.5m 높은 평평한 곳 (담·수레·처마·지붕 끝). 그 아래 바닥 높이도 준다</summary>
        internal bool HighSpot(Vector3 c, out Vector3 spot)
        {
            spot = default;
            var map = director.Map;
            float top = map.navBounds.max.y + 5f;
            if (!map.Contains(c)) return false;
            if (!Physics.Raycast(new Vector3(c.x, top, c.z), Vector3.down, out RaycastHit rh, map.navBounds.size.y + 20f, GameLayers.World, QueryTriggerInteraction.Ignore)) return false;
            if (rh.normal.y < 0.85f || rh.collider.GetComponentInParent<WalkFloor>() != null) return false;
            if (!NavMesh.SamplePosition(new Vector3(c.x, rh.point.y - 2.5f, c.z), out NavMeshHit gh, 4f, NavMesh.AllAreas)) return false;
            float e = rh.point.y - gh.position.y;
            if (e < 1.0f || e > 5.5f) return false;
            // 발 디딜 만큼 넓고, 머리 위가 트였다
            for (int k = 0; k < 4; k++)
            {
                Vector3 o = new Vector3(k == 0 ? 0.25f : k == 1 ? -0.25f : 0f, 0f, k == 2 ? 0.25f : k == 3 ? -0.25f : 0f);
                if (!Physics.Raycast(rh.point + o + Vector3.up * 1.5f, Vector3.down, out RaycastHit r2, 2.2f, GameLayers.World, QueryTriggerInteraction.Ignore) || Mathf.Abs(r2.point.y - rh.point.y) > 0.15f) return false;
            }
            if (Physics.CheckCapsule(rh.point + Vector3.up * 0.45f, rh.point + Vector3.up * 1.7f, 0.3f, GameLayers.World, QueryTriggerInteraction.Ignore)) return false;
            spot = rh.point;
            return true;
        }

        /// <summary>플레이어가 걸어 다니는 바닥(마당·길)을 딛고 있는가 (담·수레·지붕 위는 아님)</summary>
        internal bool OnWalkFloor()
        {
            if (Motor == null || Motor.State != PlayerMotor.MoveState.Grounded) return false;
            return Physics.Raycast(PlayerPos + Vector3.up * 0.3f, Vector3.down, out RaycastHit h, 0.9f, GameLayers.World, QueryTriggerInteraction.Ignore)
                && h.collider.GetComponentInParent<WalkFloor>() != null;
        }
    }
}
