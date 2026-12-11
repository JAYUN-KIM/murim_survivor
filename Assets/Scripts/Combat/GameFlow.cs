using System.Collections;
using System.Collections.Generic;
using Murim.CameraRig;
using Murim.Movement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Murim.Combat
{
    /// <summary>
    /// 한 판의 흐름: 제목(문파 선택) → 전투 → 클리어(처치 목표 달성) 또는 패배(체력 0) → 결과 → 바로 다시 시작.
    /// Esc로 일시정지. 다시 시작하면 제목을 건너뛰고 지난번 문파로 시작한다. 결과 화면에서 문파를 바꿀 수 있다.
    /// </summary>
    public class GameFlow : MonoBehaviour
    {
        public enum Phase { Title, Playing, Paused, Cleared, Defeated }

        public CombatSettings settings;
        public EnemySpawner spawner;
        public PlayerHealth health;
        public PlayerCombat combat;
        public Experience experience;
        public PlayerMotor motor;

        public Phase State { get; private set; }
        public float BestClearTime { get; private set; }
        public bool NewRecord { get; private set; }
        public float IntroTimer { get; private set; }

        /// <summary>다시 시작으로 씬을 다시 불렀을 때 제목 화면을 건너뛰기 위한 표시.</summary>
        static bool skipTitle;

        const string BestKey = "murim.bestClearTime";
        const string SectKey = "murim.sect";

        /// <summary>이번 판에 고른 문파 (제목 화면에서 고르고, 다음 판에도 기억한다)</summary>
        public SwordPath SelectedSect { get; private set; } = SwordPath.Hwasan;

        public void SelectSect(SwordPath p)
        {
            if (p == SwordPath.None || !SkillBook.SectUnlocked(p)) return;
            SelectedSect = p;
        }

        public static bool AutoTestRun => System.Environment.CommandLine.Contains("-autotest");

        void Awake()
        {
            // 건물 텍스처 재질(노멀 맵)과 담의 반투명 재질은 처음 화면에 나올 때 셰이더를 컴파일하느라 한순간 멈춘다
            // (벽을 타며 카메라가 담을 뚫는 순간 등) → 시작할 때 미리 다 불러 둔다
            Shader.WarmupAllShaders();
            BestClearTime = PlayerPrefs.GetFloat(BestKey, 0f);
            var saved = (SwordPath)PlayerPrefs.GetInt(SectKey, (int)SwordPath.Hwasan);
            if (saved != SwordPath.None && SkillBook.Sect(saved) != null) SelectedSect = saved;
            Time.timeScale = 1f;
            GameUi.Modal = false;
            GameUi.PanelOpen = false;
        }

        void Start()
        {
            health.Died += OnDied;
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
        }

        public void BeginPlay()
        {
            State = Phase.Playing;
            SetModal(false);
            // 자동 점검은 문파 없이(기본 3타) 시작하고, 점검마다 문파를 직접 정한다
            if (!AutoTestRun)
            {
                combat.SetPath(SelectedSect);
                PlayerPrefs.SetInt(SectKey, (int)SelectedSect);
                PlayerPrefs.Save();
            }
            spawner.AutoSpawn = !AutoTestRun;
            IntroTimer = 3f;
            ThirdPersonCamera.SetCursorLocked(true);
        }

        void Update()
        {
            IntroTimer -= Time.unscaledDeltaTime;
            switch (State)
            {
                case Phase.Title:
                    for (int i = 0; i < SkillBook.Sects.Length; i++)
                        if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i)) SelectSect(SkillBook.Sects[i].id);
                    if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) CycleSect(-1);
                    if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) CycleSect(1);
                    if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space)) BeginPlay();
                    break;
                case Phase.Playing:
                    if (dying) break;
                    if (Input.GetKeyDown(KeyCode.Escape) && !combat.ChoosingSkill && !GameUi.Modal && !GameUi.PanelOpen) Pause(true);
                    else if (spawner.Kills >= settings.killGoal && !combat.ChoosingSkill) Clear();
                    break;
                case Phase.Paused:
                    if (Input.GetKeyDown(KeyCode.Escape)) Pause(false);
                    else if (Input.GetKeyDown(KeyCode.R)) Restart();
                    break;
                case Phase.Cleared:
                case Phase.Defeated:
                    if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.R)) Restart();
                    else if (Input.GetKeyDown(KeyCode.T)) ToTitle();
                    break;
            }
        }

        void CycleSect(int step)
        {
            int n = SkillBook.Sects.Length, i = 0;
            for (int k = 0; k < n; k++) if (SkillBook.Sects[k].id == SelectedSect) i = k;
            for (int k = 1; k <= n; k++)
            {
                var s = SkillBook.Sects[((i + step * k) % n + n) % n];
                if (SkillBook.SectUnlocked(s.id)) { SelectedSect = s.id; return; }
            }
        }

        public void Pause(bool on)
        {
            if (on && State != Phase.Playing) return;
            if (!on && State != Phase.Paused) return;
            State = on ? Phase.Paused : Phase.Playing;
            SetModal(on);
            if (!on) ThirdPersonCamera.SetCursorLocked(true);
        }

        void Clear()
        {
            State = Phase.Cleared;
            spawner.AutoSpawn = false;
            float t = spawner.Elapsed;
            if (!AutoTestRun && (BestClearTime <= 0f || t < BestClearTime))
            {
                NewRecord = true;
                BestClearTime = t;
                PlayerPrefs.SetFloat(BestKey, t);
                PlayerPrefs.Save();
            }
            SetModal(true);
        }

        bool dying;

        void OnDied()
        {
            if (State == Phase.Cleared || dying) return;
            dying = true;
            spawner.AutoSpawn = false;
            motor.enabled = false;
            StartCoroutine(DefeatAfterDeathAnimation());
        }

        IEnumerator DefeatAfterDeathAnimation()
        {
            yield return new WaitForSecondsRealtime(1.4f); // 쓰러지는 동작을 보여 준 뒤 결과 화면
            State = Phase.Defeated;
            SetModal(true);
        }

        void SetModal(bool on)
        {
            GameUi.Modal = on;
            Time.timeScale = on ? 0f : 1f;
        }

        public void Restart()
        {
            skipTitle = true;
            Time.timeScale = 1f;
            GameUi.Modal = false;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        /// <summary>자동 점검용: 씬을 다시 부르지 않고 제목 화면을 띄운다</summary>
        public void DebugShowTitle()
        {
            State = Phase.Title;
            SetModal(true);
        }

        /// <summary>제목 화면으로 (문파를 다시 고른다)</summary>
        public void ToTitle()
        {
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

        /// <summary>결과 화면에 보여 줄 배운 무공 목록.</summary>
        public List<string> LearnedSkills()
        {
            var list = new List<string> { SkillBook.PathName(combat.Path) };
            foreach (var d in SkillBook.All)
            {
                int lv = combat.Level(d.id);
                if (lv > 0) list.Add($"{d.name} Lv{lv}");
            }
            return list;
        }
    }
}
