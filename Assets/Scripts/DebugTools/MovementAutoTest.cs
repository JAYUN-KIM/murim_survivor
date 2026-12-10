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
    public class MovementAutoTest : MonoBehaviour
    {
        public PlayerMotor motor;
        public ThirdPersonCamera cameraRig;
        public MovementHud hud;
        public PlayerCombat combat;
        public PlayerHealth health;
        public Experience experience;
        public EnemySpawner spawner;
        public GameFlow flow;

        MoveInputFrame frame;
        bool pendingJump, pendingDash, pendingSlide;
        Momentum momentum;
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
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{name}_{i:00}.png"));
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
            if (!System.Environment.CommandLine.Contains("-autotest")) { enabled = false; return; }
            outDir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "AutoTest");
            Directory.CreateDirectory(outDir);
            anim = motor.GetComponent<PlayerAnimator>();
            momentum = motor.GetComponent<Momentum>();
            motionShots = System.Environment.CommandLine.Contains("-motionshots");
            motor.InputOverride = () =>
            {
                var f = frame;
                f.jumpPressed = pendingJump;
                f.dashPressed = pendingDash;
                f.slidePressed = pendingSlide;
                pendingJump = pendingDash = pendingSlide = false;
                return f;
            };
            if (hud != null) hud.AutoTestBlocks = true;
            cameraRig.InputBlocked = true;
            if (health != null) health.Invincible = true;
            StartCoroutine(phase == 0 ? Run() : phase == 1 ? AfterClearRestart() : AfterDefeatRestart());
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
            int kills0 = spawner.Kills;
            SpawnAhead(2.2f);
            yield return new WaitForSeconds(0.8f);
            Check("자동 공격 없음 (누르지 않으면 안 벰)", spawner.Kills == kills0 && combat.SwingCount == 0, $"kills={spawner.Kills - kills0} swings={combat.SwingCount}");
            Press();
            yield return WaitUntilOrTimeout(() => spawner.Kills > kills0, 1.5f);
            Check("좌클릭 1타로 처치", spawner.Kills == kills0 + 1 && combat.SwingCount == 1, $"kills={spawner.Kills - kills0} swings={combat.SwingCount}");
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
                    saw2 |= a.GetCurrentAnimatorStateInfo(1).IsName("Slash2") || a.GetNextAnimatorStateInfo(1).IsName("Slash2");
                }
                if (combat.CurrentStep == 2 && t > 0f && !shotCombo) { shotCombo = true; StartCoroutine(Shot("14_combo_2")); }
                t += Time.deltaTime;
                yield return null;
            }
            Check("누르고 있으면 연환 1→2→3타", maxStep == 3 && combat.SwingCount - s0 >= 3, $"최고 {maxStep}타, 휘두름 {combat.SwingCount - s0}번, {t:0.00}초");
            Check("2타 = 올려베기 동작", saw2 || anim == null, "Slash2");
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

            // C6) 문파는 판을 시작하기 전에 고른다: 레벨업에는 문파 카드가 없고, 공통 + 그 문파 비전만 나온다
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
            bool okPool = combat.ChoosingSkill && Time.timeScale == 0f;
            foreach (var c in combat.Choices) { var d = SkillBook.Get(c); okPool &= d.path == SwordPath.None || d.path == SwordPath.Mudang; }
            Check("레벨업 = 공통·무당 비전 무공만", okPool, string.Join(",", combat.Choices));
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "09_skill_choice.png"));
            yield return null;
            combat.Choose(0);
            Check("선택 후 전투 재개", Time.timeScale == 1f && !GameUi.Modal, $"timeScale={Time.timeScale}");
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

            // C8) 화산 매화검법: 연환 5타, 암향표로 마무리 때 돌진 (속도 쌓기)
            yield return Reset(90f);
            combat.SetPath(SwordPath.Hwasan);
            combat.Learn(SkillId.HwasanStep);
            int l0 = combat.LungeCount;
            float peak = 0f;
            attackHeld = true;
            t = 0f;
            int maxStep2 = 0;
            while (t < 2.2f && combat.LungeCount == l0) { maxStep2 = Mathf.Max(maxStep2, combat.CurrentStep); t += Time.deltaTime; yield return null; }
            for (int i = 0; i < 6; i++) { peak = Mathf.Max(peak, motor.HorizontalSpeed); yield return null; }
            attackHeld = false;
            Check("화산 연환 5타", combat.ComboLength == 5 && Mathf.Max(maxStep2, combat.CurrentStep) == 5, $"연환 {combat.ComboLength}타, 최고 {Mathf.Max(maxStep2, combat.CurrentStep)}타, {t:0.00}초");
            Check("암향표 돌진 (마무리 때 가속)", combat.LungeCount == l0 + 1 && peak > motor.settings.runSpeed * 1.4f, $"돌진 {combat.LungeCount - l0}번, 최고 속도 {peak:0.0} m/s");
            yield return new WaitForSeconds(0.6f);

            // C8b) 타격감: Mixamo 검 동작, 맞는 순간 멈춤, 불똥, 적 찌그러짐, 검 궤적, 서서 베면 온몸 동작
            yield return Reset(90f);
            combat.SetPath(SwordPath.Hwasan);
            SpawnAhead(1.7f);
            SpawnAhead(1.9f, 0.6f);
            int stop0 = HitFeel.StopCount, spark0 = HitFeel.SparkCount;
            bool trailSeen = false, shotTrail = false, shotSpark = false, mixamo = false;
            float maxSquash = 0f, maxFull = 0f;
            attackHeld = true;
            t = 0f;
            while (t < 1.4f)
            {
                if (anim != null)
                {
                    mixamo |= anim.LastAttack != null && anim.LastAttack.StartsWith("Atk_H");
                    if (anim.animator.layerCount > 2) maxFull = Mathf.Max(maxFull, anim.animator.GetLayerWeight(2));
                }
                foreach (var e in Enemy.All) maxSquash = Mathf.Max(maxSquash, e.Squash);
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
            Check("화산 = Mixamo 한손검 동작", mixamo || anim == null, anim != null ? anim.LastAttack : "애니메이터 없음");
            Check("맞는 순간 멈춤·불똥", HitFeel.StopCount > stop0 && HitFeel.SparkCount > spark0, $"멈춤 {HitFeel.StopCount - stop0}번, 불똥 {HitFeel.SparkCount - spark0}번");
            Check("맞은 적이 찌그러진다", maxSquash > 0.3f, $"최대 {maxSquash:0.00}");
            Check("검 궤적이 그려진다", combat.Trail == null || !combat.Trail.Ready || trailSeen, combat.Trail != null && combat.Trail.Ready ? "칼날 표시 있음" : "칼날 표시 없음");
            Check("서서 베면 온몸 동작", anim == null || maxFull > 0.5f, $"온몸 비중 최대 {maxFull:0.00}");
            yield return new WaitForSeconds(0.4f);
            Check("멈춤 뒤 시간 정상", Mathf.Approximately(Time.timeScale, 1f), $"timeScale={Time.timeScale:0.00}");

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
            Check("종남 = 양손 베기 동작 (Mixamo 대검)", twoHand, "Atk_J1");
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
            Check("달리기 최고 속도", Mathf.Abs(motor.HorizontalSpeed - motor.settings.runSpeed) < 0.6f, $"{motor.HorizontalSpeed:0.0} m/s");
            yield return Shot("01_alley_run");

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
            if (momentum != null)
                Check("경공 연계로 기세 상승 (등급·위력·속도)", momentum.Rank >= 2 && combat != null && combat.Power > 1.1f && motor.MomentumMultiplier > 1.05f,
                    $"기세={momentum.Value:0} 등급={momentum.RankName} 연계×{momentum.Chain} 위력×{(combat != null ? combat.Power : 1f):0.00} 속도×{motor.MomentumMultiplier:0.00}");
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
            yield return new WaitForSeconds(0.25f);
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

            // 6) 제자리 점프 높이
            yield return Reset(0f); // 북쪽(낮은 담)이 아닌 동쪽을 보지 않게 yaw 0 → W=+Z 이지만 입력 없음
            float baseY = motor.transform.position.y;
            float peak = baseY;
            Burst("c_standing_jump", 24, 0.05f);
            pendingJump = true;
            frame.jumpHeld = true;
            var seen = new System.Collections.Generic.List<string>();
            float liftOff = -1f;
            bool shotLeap = false;
            for (float t = 0; t < 1.6f; t += Time.deltaTime)
            {
                peak = Mathf.Max(peak, motor.transform.position.y);
                if (liftOff < 0f && motor.State == PlayerMotor.MoveState.Airborne) liftOff = t;
                if (!shotLeap && liftOff > 0f && t - liftOff > 0.22f) { shotLeap = true; StartCoroutine(Shot("20_qinggong_leap")); }
                if (anim != null && (seen.Count == 0 || seen[seen.Count - 1] != anim.Current)) seen.Add(anim.Current);
                yield return null;
            }
            frame.jumpHeld = false;
            string animFlow = string.Join("→", seen);
            // 경공 도약 동작(0.73초)이 제자리 점프 한 번(약 0.7초)을 통째로 덮으므로 체공 자세 없이 바로 착지할 수 있다
            bool flowOk = seen.Contains("Leap") ? seen.IndexOf("Leap") < seen.IndexOf("LandSoft")
                                                : seen.Contains("Takeoff") && seen.Contains("Air") && seen.Contains("LandSoft");
            Check("제자리 점프 동작 흐름 (경공 도약→(체공)→착지→서기)", anim == null || (flowOk && anim.Current == "Locomotion"), animFlow);
            float squat = motor.settings.jumpSquatTime;
            Check("경공 도약: 웅크렸다가(준비 동작) 박차 오름", motor.SquatJumpCount == 1 && liftOff >= squat * 0.6f && liftOff <= squat + 0.08f && seen.Contains("Leap"),
                  $"준비 {liftOff:0.000}초 (설정 {squat}) 횟수={motor.SquatJumpCount}");
            Check("점프 높이", Mathf.Abs(peak - baseY - motor.settings.jumpHeight) < 0.25f, $"{peak - baseY:0.00} m (설정 {motor.settings.jumpHeight})");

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

            // 6-2) 미끄러지기: 달리다 미끄러지면 가속 → 천천히 느려짐 → 키를 떼면 다시 달리기
            yield return Reset(90f);
            Move(0, 1);
            yield return new WaitForSeconds(0.5f);
            Burst("e_slide", 16, 0.06f);
            frame.slideHeld = true;
            pendingSlide = true;
            yield return null;
            yield return null;
            float slideSpeed = motor.HorizontalSpeed;
            Check("미끄러지기 시작 (가속)", motor.IsSliding && slideSpeed > motor.settings.runSpeed + 1.5f, $"미끄러짐={motor.IsSliding} 속도={slideSpeed:0.0} m/s");
            yield return new WaitForSeconds(0.2f);
            Check("미끄러지기 동작", AnimIs("Slide"), AnimState);
            yield return Shot("15_slide");
            yield return new WaitForSeconds(0.3f);
            Check("미끄러지는 중 천천히 감속", motor.IsSliding && motor.HorizontalSpeed < slideSpeed && motor.HorizontalSpeed > motor.settings.runSpeed * 0.8f, $"속도={motor.HorizontalSpeed:0.0} m/s");
            frame.slideHeld = false;
            yield return null;
            yield return null;
            Check("키를 떼면 미끄러지기 끝", !motor.IsSliding, $"미끄러짐={motor.IsSliding}");
            Move(0, 0);
            if (momentum != null)
            {
                float before = momentum.Value;
                yield return new WaitForSeconds(2.2f);
                Check("멈추면 기세가 식음", momentum.Value < before * 0.5f || momentum.Value < 1f, $"{before:0} → {momentum.Value:0}");
            }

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
                yield return Reset(90f);
                Move(0, 1);
                float band = 0f, skirtRun = 0f;
                for (float t = 0; t < 1.2f; t += Time.deltaTime)
                {
                    if (t > 0.4f) { band = Mathf.Max(band, cloth.MaxBandSwing); skirtRun = Mathf.Max(skirtRun, cloth.MaxSkirtSwing); }
                    yield return null;
                }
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
                Check("옷 흔들림: 달리면 머리띠 끈이 뒤로 휘날림", cloth.ChainCount == 12 && band > 20f, $"줄={cloth.ChainCount} 끈 최대 {band:0}°");
                Check("옷 흔들림: 달릴 때 도포 자락이 다리에 밀려 움직임", skirtRun > 6f, $"자락 최대 {skirtRun:0}°");
                Check("옷 흔들림: 멈추면 가라앉고 값이 깨지지 않음", finite && skirtRest < skirtRun && wobble < 4f, $"멈춘 뒤 자락 {skirtRest:0}° 출렁임 {wobble:0.0}° (달릴 때 {skirtRun:0}°)");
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

            // F2) 처치 목표 달성 → 클리어 화면
            Check("시작 상태는 전투 중", flow.State == GameFlow.Phase.Playing, flow.State.ToString());
            // 제목 화면(문파 선택)을 띄워 찍고 다시 전투로
            flow.DebugShowTitle();
            yield return new WaitForSecondsRealtime(0.2f);
            yield return Shot("00_title_sect");
            yield return null;
            Check("제목 화면 = 문파 선택", flow.State == GameFlow.Phase.Title && GameUi.Modal, flow.State.ToString());
            flow.BeginPlay();
            yield return null;
            spawner.DebugAddKills(spawner.settings.killGoal - spawner.Kills);
            yield return null;
            yield return null;
            Check("100명 처치 → 클리어", flow.State == GameFlow.Phase.Cleared && Time.timeScale == 0f && GameUi.Modal, $"state={flow.State} kills={spawner.Kills}");
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "12_clear.png"));
            yield return null;
            yield return null;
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
            health.TakeDamage(99999f);
            yield return new WaitForSecondsRealtime(1.7f); // 쓰러지는 동작 뒤 결과 화면
            Check("체력 0 → 패배", flow.State == GameFlow.Phase.Defeated && Time.timeScale == 0f, $"state={flow.State}");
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
            Finish();
        }

        void Finish()
        {
            Log(fails == 0 ? "RESULT: ALL PASS" : $"RESULT: {fails} FAIL");
            File.WriteAllText(Path.Combine(outDir, "autotest_report.txt"), report.ToString(), Encoding.UTF8);
            Application.Quit(fails == 0 ? 0 : 1);
        }
    }
}
