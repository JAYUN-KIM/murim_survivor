using System.Collections;
using Murim.CameraRig;
using Murim.Movement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Murim.Combat
{
    /// <summary>
    /// 한 판의 흐름: 제목(진영·문파·단계 고르기) ⇄ 수련(스킬트리) → 출전(10분 버티기 → 보스) → 돌파 또는 패배 → 결과.
    /// 돌파하면 무기·기연을 들고 다음 단계로, 패배하면 무기·기연을 잃는다. 공적(스킬트리 재화)은 어느 쪽이든 남는다.
    /// Esc로 일시정지. 결과 화면에서 바로 다음 단계·다시 도전·수련으로 갈 수 있다.
    /// </summary>
    public class GameFlow : MonoBehaviour
    {
        public enum Phase { Title, Tree, Playing, Paused, Cleared, Defeated }

        public CombatSettings settings;
        public EnemySpawner spawner;
        public PlayerHealth health;
        public PlayerCombat combat;
        public Experience experience;
        public PlayerMotor motor;
        public StageDirector director;

        public Phase State { get; private set; }
        public float IntroTimer { get; private set; }
        /// <summary>이번 판에서 얻어 저장한 공적 (결과 화면)</summary>
        public int BankedMerit { get; private set; }
        /// <summary>이번 판에 출전한 단계</summary>
        public int PlayedStage { get; private set; }
        /// <summary>이번 돌파로 새로 수련할 수 있게 된 검법 (없으면 null)</summary>
        public SwordArt NewlyOpenedArt { get; private set; }

        /// <summary>다시 불렀을 때 제목 화면을 건너뛰고 바로 출전</summary>
        static bool skipTitle;
        /// <summary>이 씬에서 이미 한 판을 치렀는가 (다시 출전하려면 씬을 새로 부른다)</summary>
        bool used;

        /// <summary>고른 진영 (0 정파, 1 마교 — 마교는 아직 잠김)</summary>
        public int Faction { get; private set; }
        public static bool DemonicFactionOpen => false;

        public SwordPath SelectedSect => (SwordPath)Progress.Data.sect;
        public int SelectedStage => Mathf.Clamp(Progress.Data.stage, 1, Mathf.Min(Stages.Count, Progress.Data.cleared + 1));

        public void SelectSect(SwordPath p)
        {
            if (p == SwordPath.None || !SkillBook.SectUnlocked(p)) return;
            Progress.Data.sect = (int)p;
            Progress.Save();
        }

        public void SelectFaction(int f)
        {
            if (f == 1 && !DemonicFactionOpen) return;
            Faction = f;
        }

        public void SelectStage(int n)
        {
            if (n < 1 || n > Mathf.Min(Stages.Count, Progress.Data.cleared + 1)) return;
            Progress.Data.stage = n;
            Progress.Save();
        }

        public static bool AutoTestRun => System.Environment.CommandLine.Contains("-autotest");

        void Awake()
        {
            // 건물 텍스처 재질(노멀 맵)과 담의 반투명 재질은 처음 화면에 나올 때 셰이더를 컴파일하느라 한순간 멈춘다
            // (벽을 타며 카메라가 담을 뚫는 순간 등) → 시작할 때 미리 다 불러 둔다
            Shader.WarmupAllShaders();
            Progress.Volatile = AutoTestRun;
            Progress.Load();
            if (director == null) director = GetComponent<StageDirector>();
            Time.timeScale = 1f;
            GameUi.Modal = false;
            GameUi.PanelOpen = false;
        }

        void Start()
        {
            health.Died += OnDied;
            if (director != null) director.Cleared += OnStageCleared;
            if (skipTitle || AutoTestRun) BeginPlay();
            else
            {
                State = Phase.Title;
                SetModal(true);
            }
            skipTitle = false;
        }

        void OnDestroy()
        {
            if (health != null) health.Died -= OnDied;
            if (director != null) director.Cleared -= OnStageCleared;
        }

        /// <summary>출전: 고른 문파·출전 검법으로 고른 단계를 시작한다</summary>
        public void BeginPlay()
        {
            if (used) { Relaunch(); return; }
            used = true;
            State = Phase.Playing;
            SetModal(false);
            PlayedStage = SelectedStage;
            BankedMerit = 0;
            NewlyOpenedArt = null;
            // 자동 점검은 문파 없이(기본 3타) 시작하고, 점검마다 문파를 직접 정한다
            if (!AutoTestRun) combat.SetPath(SelectedSect);
            if (director != null && !AutoTestRun) director.UseMap(PlayedStage);   // 단계마다 다른 맵
            if (director != null) director.Begin(PlayedStage, !AutoTestRun);
            spawner.AutoSpawn = !AutoTestRun;
            IntroTimer = 3.5f;
            Progress.Data.runs++;
            ThirdPersonCamera.SetCursorLocked(true);
        }

        void Relaunch()
        {
            skipTitle = true;
            Time.timeScale = 1f;
            GameUi.Modal = false;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        void Update()
        {
            IntroTimer -= Time.unscaledDeltaTime;
            switch (State)
            {
                case Phase.Title:
                    if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) SelectSect(SwordPath.Hwasan);
                    if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) SelectSect(SwordPath.Jongnam);
                    if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3)) SelectSect(SwordPath.Mudang);
                    if (Input.GetKeyDown(KeyCode.LeftArrow)) SelectStage(SelectedStage - 1);
                    if (Input.GetKeyDown(KeyCode.RightArrow)) SelectStage(SelectedStage + 1);
                    if (Input.GetKeyDown(KeyCode.K) || Input.GetKeyDown(KeyCode.Tab)) OpenTree();
                    if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space)) BeginPlay();
                    break;
                case Phase.Tree:
                    if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.K) || Input.GetKeyDown(KeyCode.Tab)) CloseTree();
                    else if (Input.GetKeyDown(KeyCode.Return)) BeginPlay();
                    break;
                case Phase.Playing:
                    if (dying) break;
                    if (Input.GetKeyDown(KeyCode.Escape) && !GameUi.Modal && !GameUi.PanelOpen) Pause(true);
                    // 개발 모드에서만: F9 = 이 단계를 바로 돌파하고 수련 화면 → 다음 단계, F10 = 곧장 보스
                    if (DevMode.On && Input.GetKeyDown(KeyCode.F9)) DevSkipStage();
                    if (DevMode.On && Input.GetKeyDown(KeyCode.F10)) DevSkipToBoss();
                    // F8 = 이 단계의 돌발 사건을 차례로 바로 일으킨다, Shift+F8 = 탐험처 셋을 모두 연다
                    if (DevMode.On && Input.GetKeyDown(KeyCode.F8) && director != null && director.Explore != null)
                    {
                        if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) director.Explore.OpenAllSites();
                        else director.Explore.DevNextIncident();
                    }
                    break;
                case Phase.Paused:
                    if (Input.GetKeyDown(KeyCode.Escape)) Pause(false);
                    break;
                case Phase.Cleared:
                case Phase.Defeated:
                    if (Input.GetKeyDown(KeyCode.Return)) BeginPlay();
                    else if (Input.GetKeyDown(KeyCode.K) || Input.GetKeyDown(KeyCode.Tab)) OpenTree();
                    else if (Input.GetKeyDown(KeyCode.T)) ToTitle();
                    break;
            }
        }

        public void OpenTree()
        {
            State = Phase.Tree;
            SetModal(true);
        }

        /// <summary>수련 화면을 닫는다. 단계를 돌파하고 넘어온 경우엔 제목 화면으로</summary>
        public void CloseTree()
        {
            if (AfterClear) { AfterClear = false; ToTitle(); return; }
            State = Phase.Title;
            SetModal(true);
        }

        /// <summary>단계를 돌파해서 수련 화면으로 넘어왔다 (위에 돌파 결과를 보여 준다)</summary>
        public bool AfterClear { get; private set; }

        public void Pause(bool on)
        {
            if (on && State != Phase.Playing) return;
            if (!on && State != Phase.Paused) return;
            State = on ? Phase.Paused : Phase.Playing;
            SetModal(on);
            if (!on) ThirdPersonCamera.SetCursorLocked(true);
        }

        /// <summary>공적을 저장한다 (판이 어떻게 끝나든)</summary>
        /// <summary>이번 판이 이미 정산됐는가 (돌파·패배는 한 판에 한 번만)</summary>
        public bool Settled { get; private set; }
        /// <summary>정산한 횟수 (점검용)</summary>
        public static int Settlements { get; private set; }

        void Bank()
        {
            if (director == null) return;
            Settled = true;
            Settlements++;
            BankedMerit = director.RunMerit;
            Progress.Data.merit += BankedMerit;
            Progress.Data.totalKills += spawner.Kills;
            director.Stop();
            spawner.AutoSpawn = false;
        }

        void OnStageCleared()
        {
            if ((State != Phase.Playing && State != Phase.Paused) || Settled || dying) return;
            Bank();
            int before = Progress.Data.cleared;
            Progress.Data.cleared = Mathf.Max(Progress.Data.cleared, PlayedStage);
            Progress.Data.stage = Mathf.Min(Stages.Count, PlayedStage + 1);
            // 돌파하면 무기·기연을 들고 다음 단계로
            Progress.Weapon = combat.Weapon;
            Progress.SetBoon(0, combat.Boons[0]);
            Progress.SetBoon(1, combat.Boons[1]);
            if (Progress.Data.cleared > before)
            {
                int idx = Progress.Data.cleared + 1;   // n단계 돌파 → n+1번째 검법 (5단계 돌파 → 최종 비기)
                if (idx <= 6) NewlyOpenedArt = SwordArts.Get(SelectedSect, idx);
            }
            Progress.Save();
            // 단계는 여기서 끝: 곧장 수련(스킬트리)으로 넘어가 공적을 쓰고, 다음 단계(다음 맵)로 출전한다
            AfterClear = true;
            State = Phase.Tree;
            SetModal(true);
        }

        /// <summary>개발용 (F9): 보스를 잡은 것처럼 이 단계를 바로 돌파한다 → 수련 화면 → Enter로 다음 단계(다음 맵)</summary>
        public void DevSkipStage()
        {
            if (!DevMode.On && !AutoTestRun) return;
            if (State != Phase.Playing && State != Phase.Paused) return;
            DevSkips++;
            if (State == Phase.Paused) Pause(false);
            spawner.ClearAll();
            OnStageCleared();
        }

        /// <summary>개발용 (F10): 시간을 10분으로 돌려 곧장 보스가 나오게 한다</summary>
        public void DevSkipToBoss()
        {
            if (!DevMode.On && !AutoTestRun) return;
            if (State != Phase.Playing || director.BossOut) return;
            // 건너뛴 9분 59초 사이의 상자·에픽·기연은 만들지 않는다 (한꺼번에 쏟아지지 않게)
            director.SkipTimeTo(settingsDuration - 1f);
        }

        float settingsDuration => director.StageDuration;

        /// <summary>개발용 건너뛰기를 쓴 횟수 (자동 점검용)</summary>
        public static int DevSkips { get; private set; }

        /// <summary>포기 (일시정지 화면): 패배와 같다</summary>
        public void GiveUp()
        {
            if (State != Phase.Paused) return;
            Lose();
        }

        bool dying;

        void OnDied()
        {
            if ((State != Phase.Playing && State != Phase.Paused) || dying) return;
            dying = true;
            spawner.AutoSpawn = false;
            if (director != null) director.Stop();   // 쓰러진 뒤엔 돌파가 끼어들지 않는다
            motor.enabled = false;
            StartCoroutine(DefeatAfterDeathAnimation());
        }

        IEnumerator DefeatAfterDeathAnimation()
        {
            yield return new WaitForSecondsRealtime(1.4f); // 쓰러지는 동작을 보여 준 뒤 결과 화면
            Lose();
        }

        void Lose()
        {
            if (Settled) return;
            Bank();
            Progress.LoseGear();
            Progress.Save();
            State = Phase.Defeated;
            SetModal(true);
        }

        void SetModal(bool on)
        {
            GameUi.Modal = on;
            Time.timeScale = on ? 0f : 1f;
            if (on) ThirdPersonCamera.SetCursorLocked(false);
        }

        /// <summary>같은 설정으로 바로 다시 출전</summary>
        public void Restart() => Relaunch();

        /// <summary>자동 점검용: 씬을 다시 부르지 않고 제목 화면을 띄운다</summary>
        public void DebugShowTitle()
        {
            State = Phase.Title;
            SetModal(true);
        }

        /// <summary>자동 점검용: 출전 상태로 돌아온다</summary>
        public void DebugResume()
        {
            State = Phase.Playing;
            SetModal(false);
        }

        /// <summary>제목 화면으로</summary>
        public void ToTitle()
        {
            if (!used) { State = Phase.Title; SetModal(true); return; }
            skipTitle = false;
            Time.timeScale = 1f;
            GameUi.Modal = false;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        public void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
