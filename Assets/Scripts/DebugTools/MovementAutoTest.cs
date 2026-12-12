using System.Collections;
using System.IO;
using System.Text;
using Murim.CameraRig;
using Murim.Combat;
using Murim.Movement;
using UnityEngine;

namespace Murim.DebugTools
{
    /// <summary>
    /// 실행 인자 -autotest 일 때만 동작하는 자동 이동 점검.
    /// 정해진 입력으로 담 넘기, 높은 담 오르기, 벽 점프, 공중 대시를 해 보고
    /// 결과를 autotest_report.txt 와 스크린샷으로 남긴 뒤 종료한다.
    /// </summary>
    public partial class MovementAutoTest : MonoBehaviour
    {
        public PlayerMotor motor;
        public ThirdPersonCamera cameraRig;
        public MovementHud hud;
        public PlayerCombat combat;
        public PlayerHealth health;
        public Experience experience;
        public EnemySpawner spawner;
        public GameFlow flow;
        public StageDirector director;

        MoveInputFrame frame;
        bool pendingJump, pendingDash, pendingQinggong;
        // 다시 시작(씬 재로드)을 넘어 점검을 이어가기 위해 static
        static readonly StringBuilder report = new StringBuilder();
        static int fails;
        static int phase;
        string outDir;
        bool manualChoice;
        PlayerAnimator anim;
        bool motionShots;

        string AnimState => anim != null ? anim.Current : "(없음)";
        bool AnimIs(string s) => anim == null || anim.Current == s;

        /// <summary>-motionshots 로 실행하면 동작 흐름을 연속 캡처한다 (AutoTest/motion/이름_00.png ...)</summary>
        void Burst(string name, int count, float interval)
        {
            if (motionShots) StartCoroutine(BurstRoutine(name, count, interval));
        }

        IEnumerator BurstRoutine(string name, int count, float interval)
        {
            string dir = Path.Combine(outDir, "motion");
            Directory.CreateDirectory(dir);
            for (int i = 0; i < count; i++)
            {
                yield return new WaitForEndOfFrame();
                // PNG 압축은 다른 스레드에서: 화면에서 바로 압축하면 건물 텍스처가 들어간 뒤로 한 장에 수십 ms가 걸려
                // 프레임이 떨어지고, 그 사이에 재는 이동 점검(벽 달려 오르기 발바닥 등)이 어긋났다
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                byte[] raw = tex.GetRawTextureData();
                var fmt = tex.graphicsFormat;
                uint w = (uint)tex.width, h = (uint)tex.height;
                Destroy(tex);
                string file = Path.Combine(dir, $"{name}_{i:00}.png");
                System.Threading.Tasks.Task.Run(() => File.WriteAllBytes(file, ImageConversion.EncodeArrayToPNG(raw, fmt, w, h)));
                yield return new WaitForSeconds(interval);
            }
        }

        void Update()
        {
            // 점검 도중 레벨업 창이 뜨면 첫 번째 무공을 골라 넘긴다 (선택 창 점검 때는 제외)
            if (combat != null && combat.ChoosingSkill && !manualChoice) combat.Choose(0);
        }

        void Start()
        {
            bool saveTest = System.Environment.CommandLine.Contains("-savetest");
            if (!System.Environment.CommandLine.Contains("-autotest") && !saveTest) { enabled = false; return; }
            outDir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "AutoTest");
            Directory.CreateDirectory(outDir);
            if (saveTest) { if (director == null) director = FindAnyObjectByType<StageDirector>(); StartCoroutine(SaveTest()); return; }
            anim = motor.GetComponent<PlayerAnimator>();
            motionShots = System.Environment.CommandLine.Contains("-motionshots");
            motor.InputOverride = () =>
            {
                var f = frame;
                f.jumpPressed = pendingJump;
                f.dashPressed = pendingDash;
                f.qinggongPressed = pendingQinggong;
                pendingJump = pendingDash = pendingQinggong = false;
                return f;
            };
            frame.sprint = true;   // 점검은 대부분 Shift 전력질주로 (걷기는 따로 점검)
            if (hud != null) hud.AutoTestBlocks = true;
            cameraRig.InputBlocked = true;
            if (health != null) health.Invincible = true;
            if (director == null) director = FindAnyObjectByType<StageDirector>();
            if (System.Environment.CommandLine.Contains("-bench")) { StartCoroutine(Bench()); return; }
            if (System.Environment.CommandLine.Contains("-hudshots")) { StartCoroutine(HudShots()); return; }
            StartCoroutine(phase == 0 ? Run() : phase == 1 ? AfterClearRestart() : phase == 2 ? AfterDefeatRestart() : AfterDevRestart());
        }

        void Log(string s)
        {
            Debug.Log("[AutoTest] " + s);
            report.AppendLine(s);
        }

        void Check(string name, bool ok, string detail)
        {
            if (!ok) fails++;
            Log($"{(ok ? "PASS" : "FAIL")}  {name}  ({detail})");
        }

        IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, name + ".png"));
        }

        void Move(float x, float y) => frame.move = new Vector2(x, y);

        IEnumerator WaitState(PlayerMotor.MoveState s, float timeout)
        {
            float t = 0f;
            while (motor.State != s && t < timeout) { t += Time.deltaTime; yield return null; }
        }

        IEnumerator WaitGrounded(float timeout) => WaitState(PlayerMotor.MoveState.Grounded, timeout);

        IEnumerator Reset(float yaw)
        {
            Move(0, 0);
            frame.jumpHeld = false;
            if (spawner != null) spawner.ClearAll();
            motor.Respawn();
            cameraRig.Yaw = yaw;
            cameraRig.Pitch = 14f;
            yield return WaitGrounded(2f);
            yield return new WaitForSeconds(0.3f);
            motor.ResetCounters();
        }

        static Transform FindDeep(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        IEnumerator WaitUntilOrTimeout(System.Func<bool> cond, float timeout)
        {
            float t = 0f;
            while (!cond() && t < timeout) { t += Time.deltaTime; yield return null; }
        }

        IEnumerator AlleyCamera(float yaw, string label, float minDist, string shot)
        {
            yield return Reset(yaw);
            yield return new WaitForSeconds(1.0f);
            Vector3 cam = cameraRig.transform.position;
            bool visible = !Physics.Linecast(cam, motor.transform.position + Vector3.up * 1.3f, GameLayers.CameraBlock, QueryTriggerInteraction.Ignore)
                        && !Physics.Linecast(cam, motor.transform.position + Vector3.up * 0.35f, GameLayers.CameraBlock, QueryTriggerInteraction.Ignore);
            float d = cameraRig.CurrentDistance;
            int faded = SeeThroughWall.FadedPieceCount;
            Check($"골목 카메라: {label}", d >= minDist && visible, $"dist={d:0.0}m lift={cameraRig.WallLift:0}° 보임={visible} 반투명 조각={faded}");
            yield return Shot(shot);
            cameraRig.Pitch = 14f;
        }

        // 공격 입력 (좌클릭 대신)
        bool attackPressed, attackHeld;
        void Press() => attackPressed = true;

        /// <summary>마교도를 플레이어 기준 카메라 정면 dist m, 옆으로 side m에 세운다</summary>
        Enemy SpawnAhead(float dist, float side = 0f, EnemyKind kind = EnemyKind.Normal)
        {
            Vector3 f = cameraRig.transform.forward; f.y = 0f; f.Normalize();
            Vector3 r = new Vector3(f.z, 0f, -f.x);
            return spawner.SpawnAt(motor.transform.position + f * dist + r * side, kind);
        }

        IEnumerator CombatTests()
        {
            Log("--- 전투 (좌클릭 연환) ---");
            combat.AttackInputOverride = () => { bool p = attackPressed; attackPressed = false; return (p, attackHeld); };
            combat.SetPath(SwordPath.None); // 문파 없이 기본 3타로 시작

            // C1) 좌클릭 한 번 → 1타로 앞의 마교도를 벤다. 아무것도 안 누르면 베지 않는다(자동 공격 없음)
            yield return Reset(90f);
            int kills0 = spawner.Kills, swing0 = combat.SwingCount; // 앞의 이동 시험(걷고 뛰며 베기)에서 휘두른 횟수는 빼고 센다
            SpawnAhead(2.2f);
            yield return new WaitForSeconds(0.8f);
            Check("자동 공격 없음 (누르지 않으면 안 벰)", spawner.Kills == kills0 && combat.SwingCount == swing0, $"kills={spawner.Kills - kills0} swings={combat.SwingCount - swing0}");
            Press();
            yield return WaitUntilOrTimeout(() => spawner.Kills > kills0, 1.5f);
            Check("좌클릭 1타로 처치", spawner.Kills == kills0 + 1 && combat.SwingCount == swing0 + 1, $"kills={spawner.Kills - kills0} swings={combat.SwingCount - swing0}");
            yield return WaitUntilOrTimeout(() => experience.OrbCount == 0, 2f);
            Check("경험치 구슬 흡수", experience.Xp >= 1 || experience.Level > 1, $"xp={experience.Xp} lv={experience.Level}");

            // C2) 누르고 있으면 1→2→3타로 이어지고, 3타(마무리)는 회전베기
            yield return Reset(90f);
            int s0 = combat.SwingCount, maxStep = 0;
            bool saw2 = false;
            attackHeld = true;
            Burst("f_combo", 24, 0.04f);
            float t = 0f;
            while (t < 1.6f && maxStep < 3)
            {
                maxStep = Mathf.Max(maxStep, combat.CurrentStep);
                if (combat.CurrentStep == 2 && anim != null && anim.animator != null)
                {
                    var a = anim.animator;
                    saw2 |= a.GetCurrentAnimatorStateInfo(1).IsName("Atk_B2") || a.GetNextAnimatorStateInfo(1).IsName("Atk_B2");
                }
                if (combat.CurrentStep == 2 && t > 0f && !shotCombo) { shotCombo = true; StartCoroutine(Shot("14_combo_2")); }
                t += Time.deltaTime;
                yield return null;
            }
            Check("누르고 있으면 연환 1→2→3타", maxStep == 3 && combat.SwingCount - s0 >= 3, $"최고 {maxStep}타, 휘두름 {combat.SwingCount - s0}번, {t:0.00}초");
            Check("2타 = 올려베기 동작", saw2 || anim == null, "Atk_B2");
            // 마무리 도는 동안 사방(뒤 포함)에 세운 적을 한꺼번에
            int k1 = spawner.Kills;
            for (int i = 0; i < 6; i++)
            {
                float ang = i / 6f * Mathf.PI * 2f;
                spawner.SpawnAt(motor.transform.position + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * 2.0f);
            }
            attackHeld = false;
            yield return new WaitForSeconds(0.45f);
            Check("3타 회전베기 = 사방 적중", combat.LastSwingHits >= 5 || spawner.Kills - k1 >= 5, $"hits={combat.LastSwingHits} kills={spawner.Kills - k1}");
            yield return new WaitForSeconds(0.6f);
            int s1 = combat.SwingCount;
            Press();
            yield return null;
            Check("쉬면 다시 1타부터", combat.CurrentStep == 1 && combat.SwingCount == s1 + 1, $"step={combat.CurrentStep}");
            yield return new WaitForSeconds(0.5f);

            // C3) 조준 보정: 등 뒤 가까운 적에게는 몸을 돌려 벤다 (카메라는 서쪽 벽, 적은 골목 쪽)
            yield return Reset(270f);
            var behind = SpawnAhead(-1.8f);
            yield return new WaitForSeconds(0.1f);
            Press();
            yield return WaitUntilOrTimeout(() => !behind.Alive || behind.Hp < behind.MaxHp, 1.2f);
            Check("등 뒤 가까운 적 → 돌아서 벰", !behind.Alive || behind.Hp < behind.MaxHp, $"hp {behind.Hp:0}/{behind.MaxHp:0}");

            // C4) 몸에 닿으면 피해
            yield return Reset(0f);
            health.Invincible = false;
            float hp0 = health.Hp;
            spawner.SpawnAt(motor.transform.position + new Vector3(1.6f, 0f, 0f));
            yield return WaitUntilOrTimeout(() => health.Hp < hp0, 2.5f);
            Check("마교도 접촉 피해", health.Hp < hp0, $"hp {hp0:0} → {health.Hp:0}");
            health.Invincible = true;
            spawner.ClearAll();

            // C5) 낙화검: 담을 넘어 착지하면 원형 검기로 여럿을 한꺼번에
            yield return Reset(90f);
            int k3 = spawner.Kills;
            Move(-1, 0.3f);
            yield return WaitState(PlayerMotor.MoveState.Mantle, 2f);
            yield return WaitState(PlayerMotor.MoveState.Airborne, 1f);
            Vector3 v = motor.Velocity; v.y = 0f;
            Vector3 landGuess = motor.transform.position + v * 0.5f;
            landGuess.y = 0f;
            for (int i = 0; i < 8; i++)
            {
                float a = i / 8f * Mathf.PI * 2f;
                spawner.SpawnAt(landGuess + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 2.4f);
            }
            yield return WaitGrounded(3f);
            Move(0, 0);
            yield return null;
            Check("낙화검 다수 적중", combat.LastBurstHits >= 6, $"hits={combat.LastBurstHits} burst={combat.BurstCount} radius={combat.BurstRadius:0.0}");
            yield return Shot("08_falling_flower_burst");
            yield return new WaitForSeconds(0.3f);
            Check("낙화검 다수 처치", spawner.Kills - k3 >= 6, $"kills={spawner.Kills - k3}");

            // C6) 문파는 판을 시작하기 전에 고른다. 레벨업은 능력치 넷(신법·검속·기·경공)만 올린다
            yield return Reset(90f);
            if (flow != null)
            {
                var before = flow.SelectedSect;
                flow.SelectSect(SwordPath.Jongnam);
                Check("제목 화면 문파 선택", flow.SelectedSect == SwordPath.Jongnam, $"selected={flow.SelectedSect}");
                flow.SelectSect(before);
            }
            combat.SetPath(SwordPath.Mudang);
            manualChoice = true;
            experience.AddXp(experience.XpToNext - experience.Xp);
            yield return null;
            bool okPool = combat.ChoosingSkill && Time.timeScale == 0f && combat.Choices.Count == 3
                          && new System.Collections.Generic.HashSet<RunStat>(combat.Choices).Count == combat.Choices.Count;
            Check("레벨업 = 능력치 넷(신법·검속·기·경공) 중 셋, 기술 추가 없음", okPool, string.Join(",", combat.Choices));
            var picked = combat.Choices[0];
            int pickedLv = combat.RunLevel(picked);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "09_skill_choice.png"));
            yield return null;
            combat.Choose(0);
            Check("선택 후 전투 재개, 고른 능력치가 오름", Time.timeScale == 1f && !GameUi.Modal && combat.RunLevel(picked) == pickedLv + 1,
                  $"timeScale={Time.timeScale} {picked} Lv{combat.RunLevel(picked)}");
            {
                float j0 = motor.JumpMultiplier, m0 = motor.SpeedMultiplier, sp0 = combat.SpeedMul, a0 = combat.Area;
                combat.Raise(RunStat.Lightness); combat.Raise(RunStat.Move); combat.Raise(RunStat.SwordSpeed); combat.Raise(RunStat.Qi);
                Check("능력치: 경공 높이·이동 속도·검 속도·기 크기가 오른다",
                      motor.JumpMultiplier > j0 && motor.SpeedMultiplier > m0 && combat.SpeedMul > sp0 && combat.Area > a0,
                      $"점프 ×{motor.JumpMultiplier:0.00} 이동 ×{motor.SpeedMultiplier:0.00} 검속 {sp0:0.00}→{combat.SpeedMul:0.00} 기 ×{combat.Area:0.00}");
                combat.ResetRun();
            }
            manualChoice = false;

            // C7) 검기(공통 무공): Lv3부터 모든 베기에서 검기가 날아가 먼 적도 벤다
            yield return Reset(90f);
            combat.SetPath(SwordPath.None);
            for (int i = 0; i < 3; i++) combat.Learn(SkillId.QiWave);
            int w0 = combat.WavesFired;
            var far = SpawnAhead(8f);
            Press();
            yield return WaitUntilOrTimeout(() => !far.Alive || far.Hp < far.MaxHp, 2f);
            Check("검기 발사 → 8m 앞 적 적중", combat.WavesFired > w0 && (!far.Alive || far.Hp < far.MaxHp), $"waves={combat.WavesFired - w0} hp {far.Hp:0}/{far.MaxHp:0}");
            yield return Shot("16_qi_wave");
            combat.Levels[(int)SkillId.QiWave] = 0;

            // C8) 화산 칠매검(넷째 검법): 연환 5동작
            yield return Reset(90f);
            combat.SetPath(SwordPath.Hwasan);
            combat.SetArt(4);
            attackHeld = true;
            t = 0f;
            int maxStep2 = 0;
            while (t < 2.6f && maxStep2 < 5) { maxStep2 = Mathf.Max(maxStep2, combat.CurrentStep); t += Time.deltaTime; yield return null; }
            attackHeld = false;
            Check("화산 칠매검 연환 5동작", combat.ComboLength == 5 && maxStep2 == 5, $"연환 {combat.ComboLength}동작, 최고 {maxStep2}동작, {t:0.00}초");
            yield return new WaitForSeconds(0.8f);

            // C8b) 타격감: 화산 검법 동작, 맞는 순간 멈춤, 불똥, 적 찌그러짐, 검 궤적, 서서 베면 온몸 동작
            yield return Reset(90f);
            combat.SetPath(SwordPath.Hwasan);
            SpawnAhead(1.7f);
            SpawnAhead(1.9f, 0.6f);
            int stop0 = HitFeel.StopCount, spark0 = HitFeel.SparkCount;
            bool trailSeen = false, shotTrail = false, shotSpark = false, mixamo = false;
            float maxSquash = 0f, maxFull = 0f, maxRecoil = 0f, warpRatio = 0f;
            int cam0 = HitFeel.SwingCamCount;
            attackHeld = true;
            t = 0f;
            while (t < 1.4f)
            {
                if (anim != null)
                {
                    mixamo |= anim.LastAttack != null && anim.LastAttack.StartsWith("Atk_H");
                    if (anim.animator.layerCount > 2) maxFull = Mathf.Max(maxFull, anim.animator.GetLayerWeight(2));
                }
                foreach (var e in Enemy.All) { maxSquash = Mathf.Max(maxSquash, e.Squash); maxRecoil = Mathf.Max(maxRecoil, e.RecoilAngle); }
                if (anim != null && anim.SwingStartSpeed > 0f) warpRatio = Mathf.Max(warpRatio, anim.SwingPeakSpeed / anim.SwingStartSpeed);
                if (!shotSpark && HitFeel.SparkCount > spark0) { shotSpark = true; StartCoroutine(Shot("19_hit_spark")); }
                if (combat.Trail != null && combat.Trail.Drawing)
                {
                    trailSeen = true;
                    if (!shotTrail && combat.Trail.SampleCount >= 6) { shotTrail = true; StartCoroutine(Shot("18_sword_trail")); }
                }
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            attackHeld = false;
            Check("화산 = 한손검 검법 동작", mixamo || anim == null, anim != null ? anim.LastAttack : "애니메이터 없음");
            Check("맞는 순간 멈춤·불똥", HitFeel.StopCount > stop0 && HitFeel.SparkCount > spark0, $"멈춤 {HitFeel.StopCount - stop0}번, 불똥 {HitFeel.SparkCount - spark0}번");
            Check("맞은 적이 찌그러진다", maxSquash > 0.3f, $"최대 {maxSquash:0.00}");
            Check("맞은 적이 칼 반대쪽으로 젖혀진다", maxRecoil > 8f, $"최대 {maxRecoil:0.0}도");
            Check("검 동작 완급: 준비는 느리게, 베는 순간 빠르게", anim == null || warpRatio > 2.5f, $"가장 빠를 때 / 준비 때 = {warpRatio:0.00}배");
            Check("휘두를 때 카메라가 칼 따라 움직임", HitFeel.SwingCamCount > cam0, $"{HitFeel.SwingCamCount - cam0}번");
            Check("검 궤적이 그려진다", combat.Trail == null || !combat.Trail.Ready || trailSeen, combat.Trail != null && combat.Trail.Ready ? "칼날 표시 있음" : "칼날 표시 없음");
            Check("서서 베면 온몸 동작", anim == null || maxFull > 0.5f, $"온몸 비중 최대 {maxFull:0.00}");
            yield return new WaitForSeconds(0.4f);
            Check("멈춤 뒤 시간 정상", Mathf.Approximately(Time.timeScale, 1f), $"timeScale={Time.timeScale:0.00}");

            // C8b-2) 서서 허공을 베면 몸을 실어 한 걸음 내디딘다
            yield return Reset(90f);
            yield return new WaitForSeconds(0.3f);
            Vector3 stepFrom = motor.transform.position;
            attackHeld = true;
            yield return null;
            attackHeld = false;
            yield return new WaitForSeconds(0.5f);
            Vector3 stepMove = motor.transform.position - stepFrom; stepMove.y = 0f;
            Check("서서 베면 한 걸음 내디딤", combat.LastStepIn > 0.2f && stepMove.magnitude > 0.2f && stepMove.magnitude < 1.2f,
                  $"내디딘 걸음 {combat.LastStepIn:0.00}m, 실제로 움직인 거리 {stepMove.magnitude:0.00}m");
            yield return new WaitForSeconds(0.5f);

            // C8c) 검법 이어짐: 누른 채 두 바퀴. 앞 타의 끝 자세 = 다음 타의 시작 자세라 짧게 섞고,
            //      마무리 직후 1타는 마무리 끝 자세에서 시작하는 1타(*1L)로 이어진다
            if (anim != null)
            {
                foreach (var path in new[] { SwordPath.Hwasan, SwordPath.Mudang })
                {
                    yield return Reset(90f);
                    combat.SetPath(path);
                    combat.SetArt(path == SwordPath.Hwasan ? 4 : 3);   // 칠매검 · 태극검
                    var seq = new System.Collections.Generic.List<string>();
                    int longFades = 0;
                    string last = anim.LastAttack; // 앞 시험에서 남은 이름은 세지 않는다 (첫 타는 기본 자세에서 시작해 길게 섞는 게 맞다)
                    int stab0 = SwordFx.StabCount, bloom0 = SwordFx.BloomCount, taiji0 = SwordFx.TaijiCount, petal0 = SwordFx.PetalCount;
                    attackHeld = true;
                    if (path == SwordPath.Hwasan) Burst("h_hwasan_flow", 40, 0.05f); else Burst("m_mudang_flow", 36, 0.05f);
                    t = 0f;
                    while (t < (path == SwordPath.Hwasan ? 3.6f : 2.4f))
                    {
                        if (anim.LastAttack != last)
                        {
                            last = anim.LastAttack;
                            seq.Add(last);
                            if (seq.Count > 1 && anim.LastAttackFade > 0.1f) longFades++;
                        }
                        t += Time.deltaTime;
                        yield return null;
                    }
                    attackHeld = false;
                    string fin = path == SwordPath.Hwasan ? "Atk_H5" : "Atk_M4", loop1 = path == SwordPath.Hwasan ? "Atk_H1L" : "Atk_M1L";
                    int fi = seq.IndexOf(fin);
                    bool loopOk = fi >= 0 && fi + 1 < seq.Count && seq[fi + 1] == loop1;
                    Check($"{(path == SwordPath.Hwasan ? "화산" : "무당")} 연환이 끊김 없이 이어짐 (마무리 뒤 1타는 이어지는 동작)",
                        loopOk && longFades == 0, $"{string.Join(">", seq).Replace("Atk_", "")}, 길게 섞은 전환 {longFades}번");
                    if (path == SwordPath.Hwasan)
                        Check("화산 칠매검 = 찌르기 빛의 바늘 (매화만개는 비기 몫으로 아낌)", SwordFx.StabCount - stab0 >= 4 && SwordFx.BloomCount == bloom0,
                              $"바늘 {SwordFx.StabCount - stab0}개, 매화 {SwordFx.BloomCount - bloom0}번");
                    else
                        Check("무당 태극검 = 둥근 검기, 마무리 때 발밑에 태극", SwordFx.TaijiCount > taiji0 && SwordFx.StabCount == stab0,
                              $"태극 {SwordFx.TaijiCount - taiji0}번, 바늘 {SwordFx.StabCount - stab0}개");
                    yield return new WaitForSeconds(0.8f);
                }
            }

            // C9) 종남 천하삼십육검: 두 손으로 쥐고 벤다, 공중에서 휘두르면 내려찍기 + 착지 충격파
            yield return Reset(90f);
            combat.SetPath(SwordPath.Jongnam);
            Press();
            bool twoHand = anim == null;
            for (int i = 0; i < 8 && !twoHand; i++)
            {
                var a = anim.animator;
                twoHand |= a.GetCurrentAnimatorStateInfo(1).IsName("Atk_J1") || a.GetNextAnimatorStateInfo(1).IsName("Atk_J1");
                yield return null;
            }
            Check("종남 = 양손 베기 동작", twoHand, "Atk_J1");
            yield return new WaitForSeconds(0.14f);
            yield return Shot("17_jongnam_two_hand");
            yield return new WaitForSeconds(0.6f);
            combat.Learn(SkillId.JongnamPlunge);
            int p0 = combat.PlungeCount;
            frame.jumpHeld = true;
            pendingJump = true;
            yield return WaitState(PlayerMotor.MoveState.Airborne, 0.5f);
            yield return WaitUntilOrTimeout(() => motor.Velocity.y < 1.5f, 1f);
            frame.jumpHeld = false;
            Press();
            yield return null;
            yield return null;
            float vy = motor.Velocity.y;
            Check("파천추 내려찍기", combat.PlungeCount == p0 + 1 && vy < -15f, $"횟수={combat.PlungeCount - p0} 수직 속도={vy:0.0}");
            yield return WaitGrounded(1.5f);
            yield return null;
            Check("내려찍기 착지 충격파", motor.State == PlayerMotor.MoveState.Grounded, $"충격파 적중={combat.LastPlungeHits}");
            yield return new WaitForSeconds(0.5f);

            // C9b) 무당 태극검: 누르고 있으면 마무리 뒤에도 끊김 없이 순환하며 흐름이 쌓여 빨라진다. 태극혜검은 주변 적을 끌어들인다
            yield return Reset(90f);
            combat.SetPath(SwordPath.Mudang);
            combat.SetArt(3);   // 태극검 (4동작 순환)
            combat.Learn(SkillId.MudangVortex);
            var pulled = SpawnAhead(4.5f, 1.5f);
            float d0 = Vector3.Distance(pulled.Position, motor.transform.position);
            int sw0 = combat.SwingCount;
            attackHeld = true;
            float firstSpeed = combat.SpeedMul;
            bool cycled = false; int lastStep = 0, maxFlow = 0, maxPulled = 0;
            t = 0f;
            while (t < 3.2f)
            {
                int st = combat.CurrentStep;
                if (lastStep == 4 && st == 1) cycled = true;
                if (st != 0) lastStep = st;
                maxFlow = Mathf.Max(maxFlow, combat.Flow);
                maxPulled = Mathf.Max(maxPulled, combat.LastPulled);
                t += Time.deltaTime;
                yield return null;
            }
            float flowSpeed = combat.SpeedMul;
            attackHeld = false;
            Check("무당 연환 끊김 없이 순환 (4타 → 1타)", cycled && combat.SwingCount - sw0 >= 6, $"휘두름 {combat.SwingCount - sw0}번 순환={cycled}");
            Check("무당 흐름이 쌓여 빨라짐", maxFlow >= 4 && flowSpeed > firstSpeed * 1.2f, $"흐름 최고 {maxFlow}, 속도 {firstSpeed:0.00} → {flowSpeed:0.00}");
            Check("태극혜검 끌어들이기", maxPulled >= 1, $"끌어들인 적 최고 {maxPulled}명 (처음 거리 {d0:0.0}m)");
            yield return new WaitForSeconds(1.3f);
            Check("손을 떼고 쉬면 흐름 초기화", combat.Flow == 0, $"흐름 {combat.Flow}");
            combat.Levels[(int)SkillId.MudangVortex] = 0;
            combat.Levels[(int)SkillId.JongnamPlunge] = 0;
            yield return ArtTests();
            combat.SetPath(SwordPath.None);
            combat.AttackInputOverride = null;

            // C10) 자동 등장: 무리가 몰려온다
            yield return Reset(0f);
            float oldRate = spawner.settings.spawnRateStart;
            spawner.settings.spawnRateStart = 3f;
            spawner.AutoSpawn = true;
            yield return new WaitForSeconds(5f);
            spawner.settings.spawnRateStart = oldRate;
            Check("마교도 자동 등장", spawner.AliveCount > 0, $"alive={spawner.AliveCount} kills={spawner.Kills}");
            cameraRig.Pitch = 35f;
            yield return Shot("10_horde");
            spawner.AutoSpawn = false;
            yield return MapTests();
            yield return ClockTests();
            yield return ExploreTests();
            yield return ExploreStage2Tests();
            yield return ExploreStage3Tests();
        }

        /// <summary>단계 맵 6개: 출발 자리에 서는지, 적이 맵 곳곳에서 나와 플레이어까지 길을 찾는지, 벼랑에 떨어지면 돌아오는지 + 사진</summary>
        IEnumerator MapTests()
        {
            if (director == null || director.maps == null || director.maps.Length == 0) yield break;
            Log("--- 단계 맵 (단계마다 다른 맵, 점점 넓어진다) ---");
            yield return Reset(0f);
            Vector3 homePos = motor.transform.position;
            Quaternion homeRot = motor.transform.rotation;
            var cam = Camera.main;
            float prevArea = 0f;
            bool growing = true;
            for (int s = 1; s <= 6; s++)
            {
                director.UseMap(s);
                var map = director.Map;
                yield return WaitGrounded(3f);
                yield return new WaitForSeconds(0.3f);
                bool grounded = map != null && motor.State == PlayerMotor.MoveState.Grounded && Mathf.Abs(motor.transform.position.y - map.spawn.position.y) < 1.5f;
                int found = 0;
                for (int k = 0; k < 40; k++) if (spawner.FindSpawnPoint(out _, 6f, 34f)) found++;
                // 적 여섯이 다가오는가
                var foes = new System.Collections.Generic.List<Enemy>();
                // 섬 맵은 가까운 바닥이 좁아 한 번에 못 찾을 때가 있다 → 여러 번 시도
                for (int k = 0; k < 24 && foes.Count < 6; k++)
                    if (spawner.FindSpawnPoint(out Vector3 ep, 8f, 24f)) foes.Add(spawner.SpawnAt(ep));
                float d0 = 0f, d1 = 0f;
                foreach (var e in foes) d0 += Vector3.Distance(e.Position, motor.transform.position);
                yield return new WaitForSeconds(3f);
                int alive = 0;
                foreach (var e in foes) if (e != null && e.gameObject.activeSelf) { d1 += Vector3.Distance(e.Position, motor.transform.position); alive++; }
                bool approach = foes.Count >= 4 && alive > 0 && d1 / alive < d0 / foes.Count - 4f;
                float area = map == null ? 0f : (map.areaMax.x - map.areaMin.x) * (map.areaMax.y - map.areaMin.y);
                if (area <= prevArea) growing = false;
                prevArea = area;
                Check($"{s}단계 맵 「{Stages.Get(s).name}」: 출발 자리에 서고, 적이 곳곳에서 나와 다가온다",
                      grounded && found >= 20 && approach,
                      $"섰음={grounded} 등장 자리 {found}/40, 적 {foes.Count}명 거리 {(foes.Count > 0 ? d0 / foes.Count : 0):0.0} → {(alive > 0 ? d1 / alive : 0):0.0}m, 넓이 {area:0}㎡");
                cameraRig.Pitch = 16f;
                yield return Shot($"30_map{s}");
                // 내려다본 모습
                cameraRig.enabled = false;
                Vector3 c = map.navBounds.center;
                float span = Mathf.Max(map.areaMax.x - map.areaMin.x, map.areaMax.y - map.areaMin.y);
                cam.transform.position = new Vector3(c.x, span * 0.62f, map.areaMin.y - span * 0.32f);
                cam.transform.LookAt(new Vector3(c.x, 0f, c.z + span * 0.06f));
                yield return Shot($"31_map{s}_top");
                yield return null;
                cameraRig.enabled = true;
                // 보스: 첫 위치 찾기를 일부러 실패시켜도 예비 자리로 한 명이 서고 다가와 싸우며, 잡으면 돌파로 이어진다
                yield return BossProbe(s, "출발 자리 위 공중(경공 중)", map.spawn.position, true);
                if (s == 5)
                {
                    if (FindBridgeEnd(map, out Vector3 bridgeEnd)) yield return BossProbe(s, "다리 끝", bridgeEnd, false);
                    yield return BossProbe(s, "가장 먼 섬", FarthestFallback(map), false);
                }
                if (s == 1 || s == 5) yield return EventProbe(s);
                if (s == 5)
                {
                    // 섬 사이 구름 바다로 떨어뜨린다 → 마지막으로 딛은 섬으로 돌아와야 한다
                    var cc = motor.GetComponent<CharacterController>();
                    cc.enabled = false;
                    // 출발 섬 둘레에서 아래에 아무것도 없는(구름 바다) 자리를 찾아 떨어뜨린다
                    Vector3 drop = map.spawn.position + Vector3.up;
                    for (int k = 0; k < 64; k++)
                    {
                        float ang = k * 0.7f, rad = 16f + k * 0.6f;
                        Vector3 cand = map.spawn.position + new Vector3(Mathf.Cos(ang) * rad, 1f, Mathf.Sin(ang) * rad);
                        if (!map.Contains(cand)) continue;
                        if (!Physics.Raycast(cand + Vector3.up * 4f, Vector3.down, 80f, ~0, QueryTriggerInteraction.Ignore)) { drop = cand; break; }
                    }
                    motor.transform.position = drop;
                    cc.enabled = true;
                    yield return new WaitForSeconds(4f);
                    yield return WaitGrounded(2f);
                    Vector3 home = map.spawn.position;
                    Check("벼랑·구름 바다로 떨어지면 마지막으로 딛은 곳으로 돌아온다",
                          motor.transform.position.y > -1f && Vector3.Distance(motor.transform.position, home) < 16f,
                          $"위치 {motor.transform.position - map.transform.position}");
                }
                spawner.ClearAll();
            }
            Check("단계가 오를수록 맵이 넓어진다", growing, $"6단계 넓이 {prevArea:0}㎡");
            director.UseMap(0);
            motor.Place(homePos, homeRot);
            director.Begin(flow.PlayedStage, false);
            yield return WaitGrounded(2f);
        }

        /// <summary>문파 검법 15개 + 최종 비기 3개: 검법을 바꾸면 좌클릭 연환 전체가 바뀌고, 검법마다 고유한 쓰임이 있다</summary>
        IEnumerator ArtTests()
        {
            Log("--- 문파 검법 (검법을 바꾸면 좌클릭 연환이 바뀐다) ---");
            foreach (var path in new[] { SwordPath.Hwasan, SwordPath.Jongnam, SwordPath.Mudang })
            {
                string sect = SkillBook.PathName(path);
                var notes = new StringBuilder();
                bool allPlayed = true, allStates = true;
                var firsts = new System.Collections.Generic.HashSet<string>();
                for (int i = 1; i <= 5; i++)
                {
                    yield return Reset(90f);
                    combat.SetPath(path);
                    combat.SetArt(i);
                    var art = combat.Art;
                    firsts.Add(art.swings[0].anim);
                    var seen = new System.Collections.Generic.HashSet<string>();
                    attackHeld = true;
                    float tt = 0f;
                    while (tt < 3.2f && seen.Count < art.swings.Length) { if (combat.CurrentAnim != null) seen.Add(combat.CurrentAnim); tt += Time.deltaTime; yield return null; }
                    attackHeld = false;
                    bool played = seen.Count == art.swings.Length;
                    bool states = true;
                    if (anim != null)
                        foreach (var sw in art.swings) states &= anim.animator.HasState(1, Animator.StringToHash(sw.anim));
                    allPlayed &= played; allStates &= states;
                    notes.Append($"{art.name} {seen.Count}/{art.swings.Length}{(states ? "" : " 동작없음")} · ");
                    yield return new WaitForSeconds(0.7f);
                }
                Check($"{sect} 검법 다섯: 고를 때마다 좌클릭 연환이 통째로 바뀜", allPlayed && firsts.Count == 5, notes.ToString());
                Check($"{sect} 검법 동작이 모두 들어 있음", allStates, notes.ToString());
            }

            // 입문 검법 비교 사진 (수수함) ↔ 넷째 검법 (화려함)
            foreach (var (path, i, shot) in new[] { (SwordPath.Hwasan, 1, "26_tier1_hwasan"), (SwordPath.Hwasan, 4, "26_tier4_hwasan"),
                                                     (SwordPath.Jongnam, 1, "26_tier1_jongnam"), (SwordPath.Mudang, 1, "26_tier1_mudang") })
            {
                yield return Reset(90f);
                combat.SetPath(path);
                combat.SetArt(i);
                SpawnAhead(1.9f); SpawnAhead(2.1f, 0.8f);
                attackHeld = true;
                yield return WaitUntilOrTimeout(() => combat.CurrentStep == 2 && combat.CurrentHits > 0, 2f);
                yield return new WaitForSeconds(0.17f);
                yield return Shot(shot);
                attackHeld = false;
                yield return new WaitForSeconds(0.8f);
            }

            // 낙화검: 공중에서 좌클릭 = 꽃잎 떨구는 사선 베기, 첫 착지에 발밑 원형 검기
            yield return Reset(90f);
            combat.SetPath(SwordPath.Hwasan);
            combat.SetArt(2);
            int air0 = combat.AirSlashCount, burst0 = combat.BurstCount;
            frame.jumpHeld = true; pendingJump = true;
            yield return WaitState(PlayerMotor.MoveState.Airborne, 0.5f);
            yield return new WaitForSeconds(0.15f);
            frame.jumpHeld = false;
            Press();
            yield return WaitGrounded(2f);
            yield return null;
            Check("낙화검: 공중 베기 → 착지 원형 검기", combat.AirSlashCount == air0 + 1 && combat.BurstCount == burst0 + 1, $"공중 베기 {combat.AirSlashCount - air0}번, 착지 검기 {combat.BurstCount - burst0}번");
            yield return new WaitForSeconds(0.5f);

            // 매화삼릉검: 마무리 찌르기에 칼끝이 그린 삼각형
            yield return Reset(90f);
            combat.SetPath(SwordPath.Hwasan);
            combat.SetArt(3);
            int st0 = SwordFx.StabCount;
            attackHeld = true;
            yield return WaitUntilOrTimeout(() => combat.CurrentStep == 3, 2f);
            yield return new WaitForSeconds(0.25f);
            attackHeld = false;
            Check("매화삼릉검: 마무리 찌르기 + 삼각형", SwordFx.StabCount - st0 >= 4, $"빛의 바늘 {SwordFx.StabCount - st0}개");
            yield return new WaitForSeconds(0.6f);

            // 암향잔매검: 0.2초 뒤 같은 선을 잔검이 다시 긋는다
            yield return Reset(90f);
            combat.SetPath(SwordPath.Hwasan);
            combat.SetArt(5);
            int echo0 = combat.EchoCount;
            attackHeld = true;
            yield return new WaitForSeconds(1.2f);
            attackHeld = false;
            Check("암향잔매검: 지나간 선에 잔검", combat.EchoCount - echo0 >= 2, $"잔검 {combat.EchoCount - echo0}번");
            yield return new WaitForSeconds(0.6f);

            // 낙봉검: 공중 좌클릭 = 내려꽂기, 착지 충격파
            yield return Reset(90f);
            combat.SetPath(SwordPath.Jongnam);
            combat.SetArt(4);
            int pl0 = combat.PlungeCount;
            frame.jumpHeld = true; pendingJump = true;
            yield return WaitState(PlayerMotor.MoveState.Airborne, 0.5f);
            yield return WaitUntilOrTimeout(() => motor.Velocity.y < 1.5f, 1f);
            frame.jumpHeld = false;
            Press();
            yield return WaitGrounded(1.5f);
            Check("낙봉검: 공중에서 내려꽂기", combat.PlungeCount == pl0 + 1, $"내려꽂기 {combat.PlungeCount - pl0}번");
            yield return new WaitForSeconds(0.8f);

            // 천강봉로검: 바닥 V자 검흔 → 두 줄 충격파
            yield return Reset(90f);
            combat.SetPath(SwordPath.Jongnam);
            combat.SetArt(5);
            int sk0 = SwordFx.StreakCount;
            attackHeld = true;
            yield return WaitUntilOrTimeout(() => combat.CurrentStep == 3, 3f);
            yield return new WaitForSeconds(0.5f);
            attackHeld = false;
            Check("천강봉로검: V자 검흔 + 두 줄 충격파", SwordFx.StreakCount - sk0 >= 4, $"검흔 {SwordFx.StreakCount - sk0}줄");
            yield return new WaitForSeconds(0.8f);

            // 회류반검: 감아내는 동안 맞으면 받아넘기고(피해 절반) 되베기가 강해진다
            yield return Reset(90f);
            combat.SetPath(SwordPath.Mudang);
            combat.SetArt(5);
            int pr0 = combat.ParryCount;
            float taken0 = health.TotalTaken;
            Press();
            yield return WaitUntilOrTimeout(() => combat.ParryActive, 1f);
            health.Invincible = false;
            health.TakeDamage(10f);
            health.Invincible = true;
            float taken = health.TotalTaken - taken0;
            health.HealFull();
            Check("회류반검: 감아내며 받아넘기기 (피해 절반)", combat.ParryCount == pr0 + 1 && taken < 6f, $"받아넘김 {combat.ParryCount - pr0}번, 받은 피해 {taken:0.0}/10");
            yield return new WaitForSeconds(1f);

            // 최종 비기: 연환 마무리에서 발동 (재사용 대기 중엔 일반 마무리)
            foreach (var path in new[] { SwordPath.Hwasan, SwordPath.Jongnam, SwordPath.Mudang })
            {
                yield return Reset(90f);
                combat.SetPath(path);
                combat.SetArt(1);
                combat.DebugGrantUltimate(true);
                for (int k = 0; k < 6; k++) SpawnAhead(2f + k * 0.7f, (k % 3 - 1) * 1.6f);
                SpawnAhead(4.6f, 2.5f);
                int u0 = combat.UltimateCount, stab = SwordFx.StabCount, streak = SwordFx.StreakCount, taiji = SwordFx.TaijiCount, maxPull = 0;
                string ultAnim = null;
                attackHeld = true;
                Burst(path == SwordPath.Hwasan ? "u_hwasan" : path == SwordPath.Jongnam ? "u_jongnam" : "u_mudang", 30, 0.06f);
                bool shot = false;
                float tt = 0f;
                while (tt < 5f)
                {
                    if (combat.UltimateCount > u0)
                    {
                        if (ultAnim == null) ultAnim = combat.CurrentAnim;
                        maxPull = Mathf.Max(maxPull, combat.LastPulled);
                        if (!combat.IsSwinging || (ultAnim != null && combat.CurrentAnim != ultAnim)) break;
                    }
                    if (!shot && combat.UltimateCount > u0 && combat.CurrentAnim == ultAnim && Time.timeScale > 0.5f)
                    {
                        shot = true;
                        StartCoroutine(ShotLater($"27_ult_{path.ToString().ToLower()}", 0.75f));
                    }
                    tt += Time.deltaTime;
                    yield return null;
                }
                attackHeld = false;
                string name = SwordArts.Get(path, 6).name;
                bool cd = combat.UltimateCooldown > 0f && !combat.UltimateReady;
                if (path == SwordPath.Hwasan)
                    Check($"최종 비기 {name}: 연환 마무리에서 발동, 스물네 갈래 붉은 검영", combat.UltimateCount == u0 + 1 && SwordFx.StabCount - stab >= 24 && cd,
                          $"발동 {combat.UltimateCount - u0}번 ({ultAnim}), 검영 {SwordFx.StabCount - stab}개, 대기 {combat.UltimateCooldown:0.0}초");
                else if (path == SwordPath.Jongnam)
                    Check($"최종 비기 {name}: 한 바퀴 돌아 내려찍기, 서른여섯 방위 검흔", combat.UltimateCount == u0 + 1 && SwordFx.StreakCount - streak >= 36 && cd,
                          $"발동 {combat.UltimateCount - u0}번 ({ultAnim}), 검흔 {SwordFx.StreakCount - streak}줄");
                else
                    Check($"최종 비기 {name}: 작은 원으로 끌어당기고 큰 원으로 쓸어냄", combat.UltimateCount == u0 + 1 && SwordFx.TaijiCount - taiji >= 2 && maxPull >= 1 && cd,
                          $"발동 {combat.UltimateCount - u0}번 ({ultAnim}), 태극 {SwordFx.TaijiCount - taiji}번, 끌어당김 {maxPull}명");
                // 재사용 대기 중엔 일반 마무리
                if (path == SwordPath.Mudang)
                {
                    int u1 = combat.UltimateCount;
                    attackHeld = true;
                    yield return new WaitForSeconds(2.4f);
                    attackHeld = false;
                    Check("비기 재사용 대기 중엔 그 검법의 일반 마무리", combat.UltimateCount == u1, $"대기 {combat.UltimateCooldown:0.0}초, 추가 발동 {combat.UltimateCount - u1}번");
                }
                combat.DebugGrantUltimate(false);
                yield return new WaitForSeconds(1f);
            }
        }

        IEnumerator ShotLater(string name, float delay)
        {
            yield return new WaitForSeconds(delay);
            yield return Shot(name);
        }

        bool shotCombo;

        IEnumerator Run()
        {
            Log($"Unity {Application.unityVersion}  {System.DateTime.Now}");
            yield return new WaitForSeconds(1.0f);
            // 시작 위치: 골목 서쪽 끝, +X(동쪽)를 바라봄. yaw 90이면 W=+X, A=+Z(낮은 담), D=-Z(높은 담)

            // 1) 달리기
            yield return Reset(90f);
            Move(0, 1);
            yield return new WaitForSeconds(0.8f);
            Check("Shift 전력질주 최고 속도", Mathf.Abs(motor.HorizontalSpeed - motor.settings.runSpeed) < 0.6f, $"{motor.HorizontalSpeed:0.0} m/s");
            yield return Shot("01_alley_run");
            // W만 누르면 걷기: 걷는 속도로 줄고, 걷기 동작
            frame.sprint = false;
            yield return new WaitForSeconds(1.0f);
            float walkV = motor.HorizontalSpeed;
            Check("W만 누르면 자연스럽게 걷기", Mathf.Abs(walkV - motor.settings.walkSpeed) < 0.2f && AnimIs("Locomotion"), $"{walkV:0.00} m/s (걷기 {motor.settings.walkSpeed}) {AnimState}");
            // 걸으며 검 휘두르기: 걸음이 멈추지 않고 다리는 걷기 그대로 (온몸 베기 비중이 거의 없음)
            if (combat != null && anim != null)
            {
                var animator = anim.animator;
                int sw0 = combat.SwingCount;
                float fullMax = 0f, vMin = 99f;
                combat.AttackInputOverride = () => (true, true);
                for (float t = 0; t < 0.6f; t += Time.deltaTime)
                {
                    if (animator.layerCount > 2) fullMax = Mathf.Max(fullMax, animator.GetLayerWeight(2));
                    vMin = Mathf.Min(vMin, motor.HorizontalSpeed);
                    yield return null;
                }
                combat.AttackInputOverride = () => (false, false);
                Check("걸으면서 검 휘두르기 (걸음이 끊기지 않음)", combat.SwingCount > sw0 && vMin > motor.settings.walkSpeed * 0.8f && fullMax < 0.3f,
                      $"휘두름 {combat.SwingCount - sw0}번, 가장 느린 속도 {vMin:0.00} m/s, 온몸 베기 비중 최대 {fullMax:0.00}");
                frame.sprint = true;
                yield return new WaitForSeconds(0.5f);
                sw0 = combat.SwingCount; vMin = 99f; fullMax = 0f;
                combat.AttackInputOverride = () => (true, true);
                for (float t = 0; t < 0.5f; t += Time.deltaTime)
                {
                    if (animator.layerCount > 2) fullMax = Mathf.Max(fullMax, animator.GetLayerWeight(2));
                    vMin = Mathf.Min(vMin, motor.HorizontalSpeed);
                    yield return null;
                }
                combat.AttackInputOverride = () => (false, false);
                Check("뛰면서 검 휘두르기 (질주가 끊기지 않음)", combat.SwingCount > sw0 && vMin > motor.settings.runSpeed * 0.8f && fullMax < 0.1f,
                      $"휘두름 {combat.SwingCount - sw0}번, 가장 느린 속도 {vMin:0.0} m/s, 온몸 베기 비중 최대 {fullMax:0.00}");
                combat.AttackInputOverride = null;
            }
            frame.sprint = true;
            yield return Reset(90f);
            Move(0, 1);
            yield return new WaitForSeconds(0.5f);

            // 2) 골목에서 낮은 담 넘기 → 대시 → 마당 착지
            Move(-1, 0.3f);
            Burst("a_vault_dash_land", 26, 0.05f);
            float y0 = motor.transform.position.y;
            yield return WaitState(PlayerMotor.MoveState.Mantle, 2f);
            Check("낮은 담에 붙어 턱 오르기 시작", motor.State == PlayerMotor.MoveState.Mantle, $"climbs={motor.WallClimbCount}");
            yield return Shot("02_low_wall_mantle");
            yield return WaitState(PlayerMotor.MoveState.Airborne, 1f);
            Check("낮은 담 반대편으로 뛰어넘기", motor.IsVaulting, $"vel={motor.Velocity}");
            yield return null;
            Check("담 넘기 동작 = 무릎 당긴 체공", AnimIs("Air"), AnimState);
            yield return new WaitForSeconds(0.12f);
            pendingDash = true;
            yield return null;
            yield return null;
            Check("공중 대시", motor.State == PlayerMotor.MoveState.Dash, $"dashes={motor.DashCount}");
            Check("공중 대시 동작 = 공중제비", AnimIs("Flip"), AnimState);
            yield return Shot("03_air_dash");
            yield return WaitGrounded(3f);
            var land = motor.LastLanding;
            Check("마당에 착지", motor.transform.position.z > 0.5f, $"pos={motor.transform.position}");
            Check("착지 강화 판정", land.enhanced, $"fall={land.fallHeight:0.00} air={land.airTime:0.00}");
            Check("벽→대시→착지 연계", motor.ComboCount == 1, $"combo={motor.ComboCount}");
            yield return null;
            yield return Shot("04_enhanced_landing");
            Move(0, 0);
            yield return new WaitForSeconds(0.6f);

            // 3) 마당 쪽에서 다시 담을 넘어 골목으로 (왕복 반복성)
            Move(1, 0); // yaw 90 기준 D = -Z (골목 쪽)
            yield return WaitState(PlayerMotor.MoveState.Mantle, 2.5f);
            Check("반대 방향 담 넘기 (마당→골목)", motor.State == PlayerMotor.MoveState.Mantle, $"pos={motor.transform.position}");
            Move(0, 0); // 골목이 좁아서 입력을 놓아야 건너편 높은 담에 다시 붙지 않는다
            yield return WaitGrounded(3f);
            Check("골목에 착지", motor.transform.position.z < -0.3f && motor.transform.position.z > -3.1f, $"pos={motor.transform.position}");
            Move(0, 0);
            yield return new WaitForSeconds(0.4f);

            // 4) 높은 담(5m) 오르기 → 넘어가기
            yield return Reset(90f);
            Move(1, 0.2f);
            yield return WaitState(PlayerMotor.MoveState.WallClimb, 2f);
            Check("높은 담 벽타기 시작", motor.State == PlayerMotor.MoveState.WallClimb, motor.State.ToString());
            // 벽 달려 오르기: 디딘 발의 발바닥이 벽에 평평하게 붙는지 (발목 0.104 m·발볼 0.015 m 떨어져 있으면 평평)
            {
                Transform wfl = FindDeep(motor.transform, "foot_l"), wbl = FindDeep(motor.transform, "ball_l");
                Transform wfr = FindDeep(motor.transform, "foot_r"), wbr = FindDeep(motor.transform, "ball_r");
                int frames = 0, flat = 0;
                bool sawClimb = false; float maxDt = 0f; // 5m 담은 0.7초 안에 다 올라 넘어가므로 오르는 동안 본 동작으로 판정
                float worstIn = 0f, bestErr = 9f, worstAt = 0f;
                Burst("g_wall_run", 16, 0.04f);
                // 발마다 그 높이의 벽면을 따로 잰다 (담장 꼭대기 처마처럼 튀어나온 곳과 헷갈리지 않게). 달리기에서 천천히 섞이는 전환 0.3초는 뺀다
                float Dist(Transform foot, Transform b)
                {
                    Vector3 f = motor.transform.forward;
                    if (!Physics.Raycast(foot.position - f * 0.6f, f, out RaycastHit h, 1.4f, GameLayers.World, QueryTriggerInteraction.Ignore)) return 1f;
                    return Vector3.Dot(b.position - h.point, h.normal);
                }
                for (float t = 0f; t < 0.7f && motor.State == PlayerMotor.MoveState.WallClimb; t += Time.deltaTime)
                {
                    yield return new WaitForEndOfFrame();
                    maxDt = Mathf.Max(maxDt, Time.unscaledDeltaTime);
                    if (wfl == null || t < 0.3f) continue;
                    float al = Dist(wfl, wfl), bl = Dist(wfl, wbl), ar = Dist(wfr, wfr), br = Dist(wfr, wbr);
                    float err = Mathf.Min(Mathf.Max(Mathf.Abs(al - 0.104f), Mathf.Abs(bl - 0.015f)), Mathf.Max(Mathf.Abs(ar - 0.104f), Mathf.Abs(br - 0.015f)));
                    bestErr = Mathf.Min(bestErr, err);
                    float inn = Mathf.Min(Mathf.Min(al, bl), Mathf.Min(ar, br));
                    if (inn < worstIn) { worstIn = inn; worstAt = t; }
                    frames++;
                    if (AnimIs("Climb")) sawClimb = true;
                    if (err < 0.04f) flat++;
                }
                Check("벽 달려 오르기: 디딘 발바닥이 벽과 평행하게 붙음", sawClimb && frames > 5 && flat >= frames * 0.3f && worstIn > -0.04f,
                      $"평평하게 디딘 프레임 {flat}/{frames}, 가장 잘 붙은 오차 {bestErr * 100f:0.0}cm, 가장 깊이 파고든 곳 {worstIn * 100f:0.0}cm({worstAt:0.00}초), 동작={AnimState}, 가장 긴 프레임 {maxDt * 1000f:0}ms");
            }
            yield return Shot("05_tall_wall_climb");
            Check("벽타기 중 오르는 높은 담은 그대로 보임", SeeThroughWall.FadedNear(motor.transform.position, 1.5f) == 0, $"반투명 조각={SeeThroughWall.FadedPieceCount} cam={cameraRig.transform.position} player={motor.transform.position} {SeeThroughWall.FadedNames()}");
            yield return WaitState(PlayerMotor.MoveState.Mantle, 2f);
            Check("높은 담 꼭대기 도달", motor.State == PlayerMotor.MoveState.Mantle, $"y={motor.transform.position.y:0.00}");
            yield return WaitGrounded(4f);
            Check("높은 담 너머 착지", motor.transform.position.z < -4f, $"pos={motor.transform.position} fall={motor.LastLanding.fallHeight:0.0}");

            // 5) 벽 점프 (벽에서 뛰어내리기)
            yield return Reset(90f);
            Move(1, 0);
            yield return WaitState(PlayerMotor.MoveState.WallClimb, 2f);
            yield return new WaitForSeconds(0.2f);
            float zBefore = motor.transform.position.z;
            Burst("b_wall_jump", 22, 0.05f);
            pendingJump = true;
            yield return null;
            Move(0, 0);
            yield return null;
            Check("벽 점프로 바깥쪽 튕김", motor.Velocity.z > 4f && motor.Velocity.y > 4f, $"vel={motor.Velocity}");
            Check("벽 점프 동작 = 공중제비", AnimIs("Flip"), AnimState);
            yield return Shot("06_wall_jump");
            yield return WaitGrounded(3f);
            Check("벽 점프 착지 강화", motor.LastLanding.enhanced, $"fall={motor.LastLanding.fallHeight:0.00}");

            // 5-1) 아무리 높은 벽도: 골목을 막는 30 m 기둥을 세우고 전력질주로 붙어 오른다 → 멈추면 붙어 버티기 → S로 내려가기
            yield return Reset(90f);
            {
                var tower = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tower.name = "AutoTest_Tower";
                Vector3 bp = motor.transform.position;
                tower.transform.position = bp + new Vector3(4.5f, 15f, 0f);
                tower.transform.localScale = new Vector3(1f, 30f, 2.8f);
                Physics.SyncTransforms();
                Move(0, 1);
                float entryVy = 0f;
                yield return WaitState(PlayerMotor.MoveState.WallClimb, 3f);
                entryVy = motor.Velocity.y;
                Check("전력질주로 벽에 닿으면 멈칫하지 않고 그 기세로 달려 오름", motor.State == PlayerMotor.MoveState.WallClimb && entryVy > 2.5f, $"붙는 순간 오르는 속도 {entryVy:0.0} m/s");
                float wy0 = motor.transform.position.y;
                bool slid = false;
                float prevY = wy0;
                for (float t = 0; t < 2.4f; t += Time.deltaTime)
                {
                    if (motor.transform.position.y < prevY - 0.02f) slid = true;
                    prevY = motor.transform.position.y;
                    yield return null;
                }
                float climbed = motor.transform.position.y - wy0;
                Check("높이 제한 없이 계속 오름 (미끄러지지 않음)", motor.State == PlayerMotor.MoveState.WallClimb && climbed > 10f && !slid, $"{climbed:0.0} m 오름, 미끄러짐={slid}");
                Move(0, 0);
                yield return new WaitForSeconds(0.6f);
                float yHold = motor.transform.position.y;
                yield return new WaitForSeconds(1.0f);
                yield return Shot("05b_wall_cling");
                Check("손을 떼면 벽에 붙어 버팀 (그 자리에 멈춤)", motor.State == PlayerMotor.MoveState.WallClimb && Mathf.Abs(motor.transform.position.y - yHold) < 0.05f && AnimIs("Cling"),
                      $"1초 동안 {motor.transform.position.y - yHold:+0.00;-0.00} m, 동작 {AnimState}");
                Move(0, -1);
                yield return new WaitForSeconds(0.8f);
                float down = yHold - motor.transform.position.y;
                Check("S로 벽을 타고 내려감", motor.State == PlayerMotor.MoveState.WallClimb && down > 1.2f, $"{down:0.0} m 내려감");
                // 벽에서 뛰어내리면: 높으니 천천히 내려오고 화면에 바람 줄기
                FallWindFx.MaxIntensitySeen = 0f;
                Move(0, 0);
                pendingJump = true;
                yield return null;
                bool glided = false;
                float maxDownV = 0f;
                for (float t = 0; t < 4f && motor.State != PlayerMotor.MoveState.Grounded; t += Time.deltaTime)
                {
                    glided |= motor.InGlide;
                    if (motor.Velocity.y < 0f) maxDownV = Mathf.Max(maxDownV, -motor.Velocity.y);
                    yield return null;
                }
                Check("벽 높은 곳에서 뛰어내리면 천천히 내려옴 + 바람 줄기", glided && maxDownV <= motor.settings.glideMaxFallSpeed + 0.5f && FallWindFx.MaxIntensitySeen > 0.3f,
                      $"천천히={glided}, 가장 빠른 낙하 {maxDownV:0.0} m/s, 바람 {FallWindFx.MaxIntensitySeen:0.00}");
                Destroy(tower);
                yield return null;
            }

            // 6) 스페이스 점프: 바로 뛰고(준비 동작 없음) 위로만, 낮으니 그냥 떨어진다. 공중에서 한 번 더 = 덤블링 더블 점프
            yield return Reset(0f);
            {
                float by = motor.transform.position.y, top = by, lift = -1f, maxFallV = 0f;
                Vector3 p0 = motor.transform.position;
                pendingJump = true;
                frame.jumpHeld = true;
                for (float t = 0; t < 1.5f; t += Time.deltaTime)
                {
                    top = Mathf.Max(top, motor.transform.position.y);
                    if (lift < 0f && motor.State == PlayerMotor.MoveState.Airborne) lift = t;
                    maxFallV = Mathf.Max(maxFallV, -motor.Velocity.y);
                    if (motor.State == PlayerMotor.MoveState.Grounded && lift > 0f) break;
                    yield return null;
                }
                frame.jumpHeld = false;
                float drift = Vector3.ProjectOnPlane(motor.transform.position - p0, Vector3.up).magnitude;
                Check("스페이스 점프: 바로 위로만 (준비 동작·앞뒤 이동 없음)", lift >= 0f && lift < 0.05f && Mathf.Abs(top - by - motor.settings.jumpHeight) < 0.25f && drift < 0.1f,
                      $"뜨기까지 {lift:0.000}초, 높이 {top - by:0.00} m (설정 {motor.settings.jumpHeight}), 옆으로 {drift:0.00} m");
                Check("낮은 점프는 그냥 뚝 떨어짐 (천천히 내려오지 않음)", maxFallV > motor.settings.glideMaxFallSpeed * 0.9f || maxFallV > 8f, $"가장 빠른 낙하 {maxFallV:0.0} m/s");
            }
            yield return new WaitForSeconds(0.3f);
            {
                Burst("c_standing_jump", 24, 0.05f);
                float by = motor.transform.position.y, top = by;
                Vector3 p0 = motor.transform.position;
                pendingJump = true;
                frame.jumpHeld = true;
                yield return WaitState(PlayerMotor.MoveState.Airborne, 0.3f);
                while (motor.Velocity.y > 0.5f) { yield return null; }
                float firstTop = motor.transform.position.y - by;
                pendingJump = true;   // 꼭대기에서 한 번 더
                yield return null;
                yield return null;
                bool flipAnim = AnimIs("DoubleFlip");
                string a2 = AnimState;
                for (float t = 0; t < 2f && motor.State != PlayerMotor.MoveState.Grounded; t += Time.deltaTime)
                {
                    top = Mathf.Max(top, motor.transform.position.y);
                    yield return null;
                }
                frame.jumpHeld = false;
                float drift = Vector3.ProjectOnPlane(motor.transform.position - p0, Vector3.up).magnitude;
                Check("더블 점프: 공중에서 한 번 더 위로만 + 앞으로 덤블링 동작", motor.DoubleJumpCount == 1 && top - by > firstTop + motor.settings.doubleJumpHeight * 0.85f && drift < 0.1f && flipAnim,
                      $"횟수 {motor.DoubleJumpCount}, 첫 점프 {firstTop:0.00} m → 최고 {top - by:0.00} m, 옆으로 {drift:0.00} m, 동작 {a2}");
            }
            yield return new WaitForSeconds(0.3f);

            // 6-0) Ctrl+스페이스 경공 도약: 아주 짧게 웅크렸다가 매우 높이 (주인공 키의 5배 이상) → 높으니 천천히 내려온다
            yield return Reset(0f);
            float baseY = motor.transform.position.y;
            float peak = baseY;
            FallWindFx.MaxIntensitySeen = 0f;
            pendingQinggong = true;
            var seen = new System.Collections.Generic.List<string>();
            float liftOff = -1f, apexAt = -1f, landAt = -1f, maxDown = 0f;
            bool shotLeap = false, shotFloat = false;
            for (float t = 0; t < 5f; t += Time.deltaTime)
            {
                peak = Mathf.Max(peak, motor.transform.position.y);
                if (liftOff < 0f && motor.State == PlayerMotor.MoveState.Airborne) liftOff = t;
                if (liftOff > 0f && apexAt < 0f && motor.Velocity.y <= 0f) apexAt = t;
                if (apexAt > 0f && landAt < 0f && motor.State == PlayerMotor.MoveState.Grounded) landAt = t;
                if (apexAt > 0f && landAt < 0f) maxDown = Mathf.Max(maxDown, -motor.Velocity.y);
                if (!shotLeap && liftOff > 0f && t - liftOff > 0.3f) { shotLeap = true; StartCoroutine(Shot("20_qinggong_leap")); }
                if (!shotFloat && apexAt > 0f && t - apexAt > 0.6f) { shotFloat = true; StartCoroutine(Shot("22_qinggong_float")); }
                if (anim != null && (seen.Count == 0 || seen[seen.Count - 1] != anim.Current)) seen.Add(anim.Current);
                if (landAt > 0f && t - landAt > 0.8f) break;
                yield return null;
            }
            string animFlow = string.Join("→", seen);
            bool flowOk = seen.Contains("Leap") && seen.Contains("Float") && seen.IndexOf("Leap") < seen.IndexOf("Float");
            Check("경공 도약 동작 흐름 (웅크려 박차기→높이 솟기→학 자세로 천천히 내려오기→착지)", anim == null || (flowOk && anim.Current == "Locomotion"), animFlow);
            float squat = motor.settings.jumpSquatTime;
            Check("Ctrl+스페이스: 아주 짧은 준비 동작 뒤 박차 오름", motor.SquatJumpCount == 1 && liftOff >= squat * 0.5f && liftOff <= squat + 0.06f && seen.Contains("Leap"),
                  $"준비 {liftOff:0.000}초 (설정 {squat}) 횟수={motor.SquatJumpCount}");
            Check("경공 도약 높이 = 주인공 키의 5배 이상", peak - baseY > 1.8f * 5f && Mathf.Abs(peak - baseY - motor.settings.qinggongJumpHeight) < 0.6f,
                  $"{peak - baseY:0.0} m (설정 {motor.settings.qinggongJumpHeight}, 키의 {(peak - baseY) / 1.8f:0.0}배)");
            float descent = landAt - apexAt;
            float normalDescent = Mathf.Sqrt(2f * (peak - baseY) / (motor.settings.gravity * motor.settings.fallGravityMultiplier));
            Check("높은 곳(키의 4배 이상)에서만 천천히 내려옴", landAt > 0f && descent > normalDescent * 1.5f && maxDown <= motor.settings.glideMaxFallSpeed + 0.1f,
                  $"내려오기 {descent:0.00}초 (그냥 떨어지면 {normalDescent:0.00}초), 가장 빠른 낙하 {maxDown:0.0} m/s");
            Check("높이 솟고 내려올 때 화면에 바람 줄기", FallWindFx.MaxIntensitySeen > 0.4f, $"가장 센 바람 {FallWindFx.MaxIntensitySeen:0.00}");

            // 6-1) 연속 도약: 달리다 점프 → 착지 순간 다시 점프하면 속도가 살아서 더 빨라진다
            yield return Reset(90f);
            Move(0, 1);
            yield return new WaitForSeconds(0.5f);
            Burst("d_chain_jump", 26, 0.05f);
            pendingJump = true;
            frame.jumpHeld = true;
            yield return WaitState(PlayerMotor.MoveState.Airborne, 0.5f);
            yield return WaitGrounded(2f);
            pendingJump = true; // 착지한 그 프레임에 다시 점프
            yield return null;
            yield return null;
            float chainSpeed = motor.HorizontalSpeed;
            Check("연속 도약 (착지 순간 점프로 속도 유지·가속)", motor.ChainJumpCount == 1 && chainSpeed > motor.settings.runSpeed * 1.03f, $"횟수={motor.ChainJumpCount} 속도={chainSpeed:0.0} m/s");
            yield return WaitGrounded(2f);
            pendingJump = true;
            yield return null;
            yield return null;
            Check("연속 도약 두 번째 (더 가속)", motor.ChainJumpCount == 2 && motor.HorizontalSpeed > chainSpeed, $"횟수={motor.ChainJumpCount} 속도={motor.HorizontalSpeed:0.0} m/s");
            frame.jumpHeld = false;
            yield return WaitGrounded(2f);

            // 6-3) 앞으로 달리기: 발끝이 달리는 방향을 본다
            yield return Reset(90f);
            Move(0, 1);
            yield return new WaitForSeconds(0.6f);
            {
                // 발끝(ball) 방향이 달리는 방향과 같아야 한다 (뒤로 달리던 문제)
                Transform fl = FindDeep(motor.transform, "foot_l"), bl = FindDeep(motor.transform, "ball_l");
                Transform fr = FindDeep(motor.transform, "foot_r"), br = FindDeep(motor.transform, "ball_r");
                float dot = 0f; int n = 0;
                for (int i = 0; i < 20 && fl != null && bl != null; i++)
                {
                    Vector3 vel = motor.Velocity; vel.y = 0f;
                    Vector3 toe = (bl.position - fl.position) + (br.position - fr.position); toe.y = 0f;
                    if (vel.sqrMagnitude > 1f && toe.sqrMagnitude > 1e-4f) { dot += Vector3.Dot(toe.normalized, vel.normalized); n++; }
                    yield return null;
                }
                float avg = n > 0 ? dot / n : -1f;
                // 진단: 모델 아래 노드 방향과 발끝(플레이어 기준)
                var model = anim != null && anim.animator != null ? anim.animator.transform : null;
                if (model != null)
                {
                    var sb = new StringBuilder("진단 ");
                    sb.Append($"model.localRot={model.localEulerAngles} ");
                    foreach (Transform c in model) sb.Append($"{c.name}:{c.localEulerAngles} ");
                    Transform root = FindDeep(model, "root"), pelvis = FindDeep(model, "pelvis");
                    if (root != null) sb.Append($"root.fwd={motor.transform.InverseTransformDirection(root.forward)} up={motor.transform.InverseTransformDirection(root.up)} ");
                    if (pelvis != null) sb.Append($"pelvis.fwd={motor.transform.InverseTransformDirection(pelvis.forward)} ");
                    if (fl != null) sb.Append($"toeL={motor.transform.InverseTransformDirection(bl.position - fl.position)} toeR={motor.transform.InverseTransformDirection(br.position - fr.position)} ");
                    Log(sb.ToString());
                }
                Check("앞으로 달리기 (발끝 = 달리는 방향)", avg > 0.5f, $"평균 정렬 {avg:0.00} (1=정면, -1=뒤로)");
            }
            // 정면 확인용: 카메라를 반대로 돌리면 캐릭터가 카메라 쪽으로 달려온다 (얼굴이 보여야 함)
            yield return Reset(270f);
            Move(0, -1);
            yield return new WaitForSeconds(0.5f);
            yield return Shot("01b_run_front");
            Move(0, 0);

            // 6-4) 옷자락·머리띠 끈·옆머리 흔들림: 달리면 휘날리고, 서면 가라앉는다
            var cloth = ClothSpring.Active;
            if (cloth != null)
            {
                // 멈춘 뒤 가라앉는지는 바람을 잠깐 끄고 본다 (바람이 불면 늘 조금씩 나부끼니까)
                float breeze0 = cloth.breeze, gust0 = cloth.gust;
                cloth.breeze = 0f; cloth.gust = 0f;
                yield return Reset(90f);
                Move(0, 1);
                float band = 0f, skirtRun = 0f, gapRun = 0f, sleeveRun = 0f, gapSum = 0f, dropSum = 0f, dropMin = 9f, flapS = 0f, flapB = 0f;
                int runN = 0;
                float dropRest = cloth.SkirtHemDrop;
                for (float t = 0; t < 1.2f; t += Time.deltaTime)
                {
                    if (t > 0.4f)
                    {
                        band = Mathf.Max(band, cloth.MaxBandSwing); skirtRun = Mathf.Max(skirtRun, cloth.MaxSkirtSwing);
                        gapRun = Mathf.Max(gapRun, cloth.MaxSkirtGap); sleeveRun = Mathf.Max(sleeveRun, cloth.MaxSleeveSwing);
                        gapSum += cloth.MaxSkirtGap; dropSum += cloth.SkirtHemDrop; dropMin = Mathf.Min(dropMin, cloth.SkirtHemDrop); runN++;
                        flapS += cloth.SkirtFlapRate; flapB += cloth.BandFlapRate;
                    }
                    yield return null;
                }
                float gapMean = gapSum / Mathf.Max(1, runN), dropMean = dropSum / Mathf.Max(1, runN);
                Move(0, 0);
                yield return new WaitForSeconds(2.0f);
                // 칼 든 자세는 다리를 벌려 자락이 늘 조금 밀려 있다: '가라앉음'은 각도가 더 이상 출렁이지 않는 것으로 본다
                float skirtRest = cloth.MaxSkirtSwing, wobble = 0f;
                for (float t = 0; t < 0.5f; t += Time.deltaTime)
                {
                    wobble = Mathf.Max(wobble, Mathf.Abs(cloth.MaxSkirtSwing - skirtRest));
                    yield return null;
                }
                bool finite = true;
                foreach (var tr in cloth.GetComponentsInChildren<Transform>())
                    if (tr.name.StartsWith("spr_") && !(float.IsFinite(tr.position.x) && float.IsFinite(tr.position.y) && float.IsFinite(tr.position.z))) finite = false;
                // 깃발처럼 잘게 퍼덕이지 않고 묵직하게: 밑단·끈 끝이 몸에 대해 도는 빠르기 (1/30초마다 잼)
                flapS /= Mathf.Max(1, runN); flapB /= Mathf.Max(1, runN);
                Check("옷 흔들림: 달려도 자락·끈이 깃발처럼 잘게 퍼덕이지 않음", flapS < 450f && flapB < 1300f,
                    $"밑단 평균 {flapS:0}°/초, 끈 끝 평균 {flapB:0}°/초");
                var outfit = cloth.GetComponent<Murim.Combat.SectOutfit>();
                int shownBodies = 0;
                if (outfit != null)
                    foreach (var r in outfit.GetComponentsInChildren<SkinnedMeshRenderer>()) if (r.name.StartsWith("Body_") && r.enabled) shownBodies++;
                Check("문파 옷차림: 몸 메시 셋 중 고른 문파 하나만 보임", outfit != null && outfit.BodyCount == 3 && shownBodies == 1,
                    outfit == null ? "SectOutfit 없음" : $"몸 메시 {outfit.BodyCount}개, 보이는 것 {shownBodies}개 ({outfit.Shown})");
                Check("옷 흔들림: 달리면 머리띠 끈이 뒤로 휘날림", cloth.ChainCount == 18 && band > 20f, $"줄={cloth.ChainCount} 끈 최대 {band:0}°");
                Check("옷 흔들림: 달릴 때 도포 자락이 다리에 밀려 움직임", skirtRun > 6f, $"자락 최대 {skirtRun:0}°");
                // 무릎이 앞자락을 들 때 밑단이 천막처럼 잠깐 늘어나는 건 괜찮다: 평소(평균)에 묶여 있고, 가장 크게 늘어나도 날개처럼 찢어지지 않으면 된다
                Check("옷 흔들림: 달려도 도포 자락 줄 사이가 갈라지지 않음", gapMean < 1.55f && gapRun < 3.3f,
                    $"이웃 줄 거리 평균 쉬는 자세의 {gapMean:0.00}배, 가장 크게 {gapRun:0.00}배 (앞섶·옆트임 빼고, 묶는 한계 {cloth.skirtSpread:0.0}배)");
                Check("옷 흔들림: 달려도 도포 자락이 허리로 뒤집히지 않고 다리를 덮음", cloth.SkirtSlits == 2 && dropMean > 0.36f && dropMin > 0.2f,
                    $"밑단이 허리보다 평균 {dropMean:0.00}m·가장 높이 들려도 {dropMin:0.00}m 아래 (서 있을 때 {dropRest:0.00}m), 옆트임 {cloth.SkirtSlits}곳");
                Check("옷 흔들림: 넓은 소매 자락이 팔 움직임에 늦게 따라와 흔들림", sleeveRun > 8f, $"소매 자락 최대 {sleeveRun:0}°");
                Check("옷 흔들림: 멈추면 가라앉고 값이 깨지지 않음", finite && skirtRest < skirtRun && wobble < 4f, $"멈춘 뒤 자락 {skirtRest:0}° 출렁임 {wobble:0.0}° (달릴 때 {skirtRun:0}°)");
                // 바람: 서 있어도 돌풍에 자락·끈이 나부낀다 (잔잔할 때와 센 돌풍일 때 밑단 위치를 비교)
                // 바람은 캐릭터 옆에서 분다 (뒤에서 불면 끈이 등에 눌려 움직일 데가 없다: 서 있는 방향에 따라 결과가 바뀌지 않게)
                Vector3 heading0 = cloth.windHeading;
                cloth.windHeading = cloth.transform.right;
                cloth.breeze = 0f; cloth.gust = gust0; cloth.gustOverride = 0f;
                yield return new WaitForSeconds(1.5f);
                Vector3 calm = Vector3.zero;
                float bandCalm = 0f;
                Vector3 bandCalmV = Vector3.zero;
                float bandDrift = 0f;
                int calmN = 0;
                for (float t = 0; t < 0.5f; t += Time.deltaTime)
                {
                    calm += cloth.SkirtDriftVec; calmN++; bandCalmV += cloth.BandDriftVec;
                    bandCalm = Mathf.Max(bandCalm, cloth.MaxBandSwing);
                    yield return null;
                }
                calm /= Mathf.Max(1, calmN);
                bandCalmV /= Mathf.Max(1, calmN);
                cloth.breeze = breeze0; cloth.gustOverride = 1f;
                float driftMax = 0f, bandGust = 0f, maxHi = 0f, gapStand = 0f, windHi = 0f;
                for (float t = 0; t < 2.5f; t += Time.deltaTime)
                {
                    if (t > 0.5f)
                    {
                        driftMax = Mathf.Max(driftMax, (cloth.SkirtDriftVec - calm).magnitude);
                        bandGust = Mathf.Max(bandGust, cloth.MaxBandSwing);
                        bandDrift = Mathf.Max(bandDrift, (cloth.BandDriftVec - bandCalmV).magnitude);
                        maxHi = Mathf.Max(maxHi, cloth.MaxSkirtSwing); gapStand = Mathf.Max(gapStand, cloth.MaxSkirtGap);
                        windHi = Mathf.Max(windHi, cloth.WindNow.magnitude);
                    }
                    yield return null;
                }
                cloth.gustOverride = -1f;
                cloth.windHeading = heading0;
                // 칼 든 자세는 다리를 벌려 자락이 쉬어도 35°쯤 밀려 있다: 돌풍에 20°쯤 더 기울어도 뒤집힘(90° 넘게)과는 멀다
                Check("바람: 서 있어도 돌풍에 자락·끈이 나부낌", driftMax > 0.08f && bandDrift > 0.05f && maxHi < 75f && gapStand < 1.45f,
                    $"돌풍 때 밑단 {driftMax * 100f:0.0}cm·끈 끝 {bandDrift * 100f:0.0}cm 밀림 (자락 가장 큰 {maxHi:0}°, 이웃 줄 {gapStand:0.00}배, 바람 {windHi:0.0}m/s²)");
                // 정면에서 본 옷차림
                yield return Reset(270f);
                yield return new WaitForSeconds(0.6f);
                yield return Shot("21_outfit_front");
            }

            // 7) 골목 카메라: 담과 수직으로 볼 때 카메라가 캐릭터에 붙지 않는지
            yield return AlleyCamera(0f, "뒤가 높은 담 (반투명)", 4.5f, "07_alley_camera_tall");
            yield return AlleyCamera(180f, "뒤가 낮은 담", 3.8f, "07_alley_camera_low");

            if (combat != null) yield return CombatTests();
            if (flow == null) { Finish(); yield break; }

            Log("--- 한 판 흐름 ---");
            // F1) 마교 장로
            yield return Reset(0f);
            var elite = spawner.SpawnAt(motor.transform.position + new Vector3(6f, 0f, 0f), EnemyKind.Elite);
            Check("마교 장로 등장", elite.IsElite && elite.MaxHp >= spawner.settings.enemyHp * 5f, $"hp={elite.MaxHp:0} scale={elite.transform.localScale.x:0.00}");
            yield return new WaitForSeconds(1.2f);
            yield return Shot("11_elite");
            spawner.ClearAll();

            // F2) 제목 화면(진영·문파·단계)과 수련(스킬트리)
            Check("시작 상태는 전투 중", flow.State == GameFlow.Phase.Playing, flow.State.ToString());
            flow.DebugShowTitle();
            yield return new WaitForSecondsRealtime(0.2f);
            yield return Shot("00_title_sect");
            yield return null;
            flow.SelectFaction(1);
            Check("제목 화면 = 정파만 열림 (마교는 준비 중)", flow.State == GameFlow.Phase.Title && GameUi.Modal && flow.Faction == 0, $"state={flow.State} 진영={flow.Faction}");
            {
                var before = flow.SelectedSect;
                flow.SelectSect(SwordPath.Jongnam);
                Check("제목 화면 문파 선택", flow.SelectedSect == SwordPath.Jongnam, $"selected={flow.SelectedSect}");
                flow.SelectSect(SwordPath.Hwasan);
                flow.SelectStage(3);
                Check("돌파 전에는 1단계만 고를 수 있음", flow.SelectedStage == 1, $"단계={flow.SelectedStage}");
            }
            Progress.Data.merit = 400;
            float dm0 = SkillTree.DamageMul;
            bool boughtAtk = SkillTree.Buy(SkillTree.Nodes["atk1"], SwordPath.Hwasan);
            bool farBlocked = SkillTree.Blocked(SkillTree.Nodes["atk3"], SwordPath.Hwasan) != null;
            bool artBlocked = SkillTree.Blocked(SkillTree.Nodes["art2"], SwordPath.Hwasan) != null;
            Check("스킬트리: 가운데에서 이어진 칸만, 검법은 단계 돌파 뒤", boughtAtk && SkillTree.DamageMul > dm0 && farBlocked && artBlocked && Progress.Data.merit == 360,
                  $"검력Ⅰ 구매={boughtAtk} 피해 ×{SkillTree.DamageMul:0.00} 먼 칸 막힘={farBlocked} 검법 막힘={artBlocked} 남은 공적 {Progress.Data.merit}");
            flow.OpenTree();
            yield return new WaitForSecondsRealtime(0.2f);
            yield return Shot("00b_skill_tree");
            Check("수련 화면", flow.State == GameFlow.Phase.Tree, flow.State.ToString());
            flow.CloseTree();
            flow.DebugResume();
            yield return null;

            if (director != null)
            {
                Log("--- 단계 (10분 → 보스, 무기·기연) ---");
                yield return Reset(0f);
                float r1 = spawner.RateCurve(1f), r9 = spawner.RateCurve(9f);
                Check("등장 빈도: 9분이 1분보다 훨씬 많음", r9 > r1 * 3f, $"1분 ×{r1:0.00} → 9분 ×{r9:0.00}");
                Check("단계가 오를수록 적이 강해짐", Stages.Get(6).hp > Stages.Get(1).hp * 5f && Stages.Get(6).damage > Stages.Get(1).damage * 2f && Stages.Get(6).rate > Stages.Get(1).rate,
                      $"6단계 체력 ×{Stages.Get(6).hp} 공격 ×{Stages.Get(6).damage} 빈도 ×{Stages.Get(6).rate}");

                // 상자 → 무기 (등급)
                Vector3 fwd = cameraRig.transform.forward; fwd.y = 0f; fwd.Normalize();
                int ch0 = director.ChestsOpened, wf0 = director.WeaponsFound;
                director.SpawnChestAt(motor.transform.position + fwd * 1.2f);
                yield return new WaitForSeconds(0.3f);
                Check("보물 상자 → 무기", director.ChestsOpened == ch0 + 1 && director.WeaponsFound == wf0 + 1, $"상자 {director.ChestsOpened - ch0}개, 무기 {director.WeaponsFound - wf0}개, 들고 있는 {combat.Weapon}");
                float d0 = combat.Damage;
                director.TakeWeapon(Grade.Epic);
                yield return null;
                yield return null;
                var wfx = combat.GetComponent<WeaponFx>();
                Check("에픽 무기: 공격력 증가 + 칼에 등급 빛", combat.Weapon == Grade.Epic && combat.Damage > d0 * 1.1f && (wfx == null || (wfx.Shown == Grade.Epic && wfx.GlowOn && wfx.AuraOn)),
                      $"공격력 {d0:0} → {combat.Damage:0}, 빛={(wfx != null ? wfx.GlowOn.ToString() : "없음")} 가루={(wfx != null ? wfx.AuraOn.ToString() : "없음")}");
                yield return new WaitForSeconds(0.4f);
                yield return Shot("22_weapon_epic");
                director.TakeWeapon(Grade.Myth);
                yield return new WaitForSeconds(0.5f);
                yield return Shot("22_weapon_myth");

                // 에픽 몬스터 (금빛 테두리) → 잡으면 무기
                var epic = director.SpawnEpic();
                if (epic == null) epic = spawner.SpawnAt(motor.transform.position + fwd * 6f, EnemyKind.Epic);
                epic.transform.position = motor.transform.position + fwd * 5f;
                yield return new WaitForSeconds(0.6f);
                Check("에픽 몬스터 = 금빛 테두리", epic.IsEpic && epic.OutlineOn, $"테두리={epic.OutlineOn} hp={epic.MaxHp:0}");
                yield return Shot("23_epic_monster");
                int wm0 = director.WeaponsOnMap;
                epic.TakeDamage(999999f, fwd, 1f);
                yield return null;
                Check("에픽 몬스터를 잡으면 무기가 떨어짐", director.WeaponsOnMap == wm0 + 1, $"떨어진 무기 {director.WeaponsOnMap - wm0}개");

                // 기연: 두 칸까지, 셋째는 바꿀 칸을 고른다
                var boonLog = new StringBuilder();
                for (int b = 0; b < 3; b++)
                {
                    int had = (combat.Boons[0] != Boon.None ? 1 : 0) + (combat.Boons[1] != Boon.None ? 1 : 0);
                    director.SpawnBoonAt(motor.transform.position + fwd * 1.0f);
                    float bt = Time.realtimeSinceStartup;
                    while (Time.realtimeSinceStartup - bt < 1.5f && !director.ChoosingBoon
                           && (combat.Boons[0] != Boon.None ? 1 : 0) + (combat.Boons[1] != Boon.None ? 1 : 0) == had)
                        yield return null;
                    boonLog.Append($"[{b}] {combat.Boons[0]},{combat.Boons[1]} 남은 자리 {director.BoonsOnMap} 고름={director.ChoosingBoon} ts={Time.timeScale:0.0} ");
                }
                Check("기연 두 칸이 차고, 셋째는 고르기", combat.Boons[0] != Boon.None && combat.Boons[1] != Boon.None && director.ChoosingBoon && GameUi.Modal,
                      boonLog.ToString());
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "24_boon_choice.png"));
                yield return null;
                var keep0 = combat.Boons[0];
                director.ChooseBoon(1);
                Check("기연 바꾸기 뒤 전투 재개", !GameUi.Modal && Time.timeScale == 1f && combat.Boons[0] == keep0 && !director.ChoosingBoon, $"{combat.Boons[0]}, {combat.Boons[1]}");

                // 10분 → 잔챙이 사라지고 보스
                yield return Reset(0f);
                director.ClearPickups();
                for (int k = 0; k < 6; k++) SpawnAhead(6f + k, k - 2.5f);
                yield return null;
                spawner.DebugSetElapsed(spawner.settings.stageDuration);
                var boss = director.SummonBoss();
                yield return null;
                Check("10분 → 잔챙이가 물러나고 보스 등장", boss != null && boss.IsBoss && director.DismissedAtBoss >= 6 && spawner.AliveCount == 1 && spawner.BossPhase,
                      $"물러난 적 {director.DismissedAtBoss}, 남은 적 {spawner.AliveCount}, 보스 hp {boss.MaxHp:0} ({boss.Title})");
                boss.transform.position = motor.transform.position + fwd * 7f;
                yield return new WaitForSeconds(1.2f);
                yield return Shot("25_boss");
                int merit0 = director.RunMerit;
                boss.TakeDamage(9999999f, fwd, 1f);
                yield return WaitUntilOrTimeout(() => flow.State == GameFlow.Phase.Tree, 4f);
                Check("보스를 잡으면 단계 돌파 → 곧장 수련(스킬트리) 화면", flow.State == GameFlow.Phase.Tree && flow.AfterClear && Time.timeScale == 0f && GameUi.Modal && Progress.Data.cleared >= 1,
                      $"state={flow.State} 돌파={Progress.Data.cleared}");
                Check("공적: 적마다 쌓이고 단계가 끝나면 저장", flow.BankedMerit >= merit0 + spawner.settings.meritBoss && Progress.Data.merit >= flow.BankedMerit,
                      $"이번 판 +{flow.BankedMerit}, 모은 공적 {Progress.Data.merit}");
                Check("돌파하면 무기·기연을 들고 감, 다음 검법이 열림", Progress.Weapon == combat.Weapon && Progress.BoonAt(0) == combat.Boons[0]
                      && SkillTree.Blocked(SkillTree.Nodes["art2"], SwordPath.Hwasan) != "1단계를 돌파하면 수련할 수 있다",
                      $"무기 {Progress.Weapon}, 기연 {Progress.BoonAt(0)}, 검법2 {SkillTree.Blocked(SkillTree.Nodes["art2"], SwordPath.Hwasan) ?? "익힐 수 있음"}");
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "12_clear.png"));
                yield return null;
                yield return null;
            }
            phase = 1;
            flow.Restart(); // 씬이 다시 불리고 AfterClearRestart()로 이어진다
        }

        bool FreshRun(out string detail)
        {
            detail = $"state={flow.State} kills={spawner.Kills} hp={health.Hp:0}/{health.MaxHp:0} lv={experience.Level} enemies={Enemy.All.Count} timeScale={Time.timeScale} modal={GameUi.Modal} path={combat.Path}";
            return flow.State == GameFlow.Phase.Playing && spawner.Kills == 0 && Mathf.Approximately(health.Hp, health.MaxHp)
                && experience.Level == 1 && Enemy.All.Count == 0 && Time.timeScale == 1f && !GameUi.Modal && combat.Path == SwordPath.None;
        }

        IEnumerator AfterClearRestart()
        {
            yield return new WaitForSeconds(0.8f);
            Check("클리어 후 다시 하기 → 새 판 (제목 건너뜀)", FreshRun(out string d), d);

            // F3) 체력 0 → 패배 화면
            health.Invincible = false;
            int settle0 = GameFlow.Settlements, merit0 = Progress.Data.merit;
            health.TakeDamage(99999f);
            yield return new WaitForSecondsRealtime(1.7f); // 쓰러지는 동작 뒤 결과 화면
            Check("체력 0 → 패배", flow.State == GameFlow.Phase.Defeated && Time.timeScale == 0f, $"state={flow.State}");
            flow.GiveUp();
            yield return new WaitForSecondsRealtime(0.3f);
            Check("패배는 한 번만 정산", GameFlow.Settlements == settle0 + 1 && Progress.Data.merit == merit0 + flow.BankedMerit,
                  $"정산 {GameFlow.Settlements - settle0}번, 공적 {merit0} → {Progress.Data.merit} (이번 판 +{flow.BankedMerit})");
            Check("패배하면 무기·기연을 잃고 공적은 남음", Progress.Weapon == Grade.Normal && Progress.BoonAt(0) == Boon.None && Progress.Data.merit > 0,
                  $"무기 {Progress.Weapon}, 기연 {Progress.BoonAt(0)}, 공적 {Progress.Data.merit}");
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "13_defeat.png"));
            yield return null;
            yield return null;
            phase = 2;
            flow.Restart();
        }

        IEnumerator AfterDefeatRestart()
        {
            yield return new WaitForSeconds(0.8f);
            Check("패배 후 다시 하기 → 새 판", FreshRun(out string d), d);

            // F4) 일시정지
            flow.Pause(true);
            yield return null;
            Check("일시정지", flow.State == GameFlow.Phase.Paused && Time.timeScale == 0f, $"state={flow.State}");
            flow.Pause(false);
            yield return null;
            Check("일시정지 해제", flow.State == GameFlow.Phase.Playing && Time.timeScale == 1f, $"state={flow.State}");
            yield return DevAndSettleTests();
            phase = 3;
            flow.Restart();
        }

        void Finish()
        {
            Log(fails == 0 ? "RESULT: ALL PASS" : $"RESULT: {fails} FAIL");
            File.WriteAllText(Path.Combine(outDir, "autotest_report.txt"), report.ToString(), Encoding.UTF8);
            Application.Quit(fails == 0 ? 0 : 1);
        }
    }
}
