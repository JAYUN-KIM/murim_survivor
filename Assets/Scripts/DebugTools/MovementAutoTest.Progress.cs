using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Murim.Combat;
using Murim.Movement;
using UnityEngine;
using UnityEngine.AI;

namespace Murim.DebugTools
{
    /// <summary>
    /// 진행·저장 점검 (보스 등장, 보상 다시 시도, 단계 시계, 개발용 건너뛰기, 정산 한 번)과
    /// 따로 켜는 측정 모드: -bench (1·5·6단계 성능·적 밀도, -bench10 이면 정상 10분 진행까지), -hudshots (전투 화면), -savetest (시험 저장 분리).
    /// </summary>
    public partial class MovementAutoTest
    {
        bool benchAttack;

        void Teleport(Vector3 p)
        {
            var cc = motor.GetComponent<CharacterController>();
            cc.enabled = false;
            motor.transform.position = p;
            cc.enabled = true;
        }

        static bool PathOk(Vector3 a, Vector3 b)
        {
            if (!NavMesh.SamplePosition(a, out NavMeshHit ha, 2f, NavMesh.AllAreas)) return false;
            var path = new NavMeshPath();
            return NavMesh.CalculatePath(ha.position, b, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
        }

        static int BossCount()
        {
            int n = 0;
            foreach (var e in Enemy.All) if (e.IsBoss && e.Alive) n++;
            return n;
        }

        static float Flat(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }

        /// <summary>출발 자리에서 가장 가까운 다리의, 출발 쪽 끝 (다리 바닥 위)</summary>
        static bool FindBridgeEnd(StageMap map, out Vector3 end)
        {
            end = default;
            Transform best = null;
            float bd = float.MaxValue;
            foreach (var t in map.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("RopeBridge") && !t.name.StartsWith("PlankBridge")) continue;
                float d = Flat(t.position, map.spawn.position);
                if (d < bd) { bd = d; best = t; }
            }
            if (best == null) return false;
            var b = new Bounds(best.position, Vector3.zero);
            foreach (var r in best.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            Vector3 f = best.forward; f.y = 0f; f.Normalize();
            float half = Mathf.Abs(f.x) * b.extents.x + Mathf.Abs(f.z) * b.extents.z;
            Vector3 e1 = best.position + f * (half - 1.2f), e2 = best.position - f * (half - 1.2f);
            end = Flat(e1, map.spawn.position) < Flat(e2, map.spawn.position) ? e1 : e2;
            if (Physics.Raycast(end + Vector3.up * 6f, Vector3.down, out RaycastHit h, 20f, GameLayers.World, QueryTriggerInteraction.Ignore)) end = h.point;
            return true;
        }

        Vector3 FarthestFallback(StageMap map)
        {
            Vector3 best = map.spawn.position;
            float bd = -1f;
            foreach (var p in spawner.Fallbacks)
            {
                float d = Flat(p, map.spawn.position);
                if (d > bd) { bd = d; best = p; }
            }
            return best;
        }

        // ------------------------------------------------------------------ P0-1 보스 등장
        /// <summary>그 자리(공중이면 12m 위)에서 위치 찾기 두 번을 일부러 실패시키고 보스를 부른다</summary>
        IEnumerator BossProbe(int s, string label, Vector3 stand, bool airborne)
        {
            director.Begin(s, false);
            spawner.ClearAll();
            Teleport(stand + Vector3.up * (airborne ? 12f : 0.4f));
            if (!airborne) { yield return WaitGrounded(2f); yield return new WaitForSeconds(0.4f); }
            else yield return null;
            bool airAtCall = motor.State != PlayerMotor.MoveState.Grounded;
            int retry0 = director.BossRetries, fb0 = spawner.FallbackUses;
            spawner.DebugFailSearches = 2;
            Enemy boss = null;
            for (int k = 0; k < 8 && boss == null; k++)
            {
                boss = director.SummonBoss();
                if (boss == null) yield return new WaitForSeconds(0.5f);
            }
            spawner.DebugFailSearches = 0;
            bool one = boss != null && BossCount() == 1 && director.SummonBoss() == boss && BossCount() == 1;
            bool onNav = boss != null && boss.OnNavMesh;
            yield return WaitGrounded(5f);
            float d0 = boss != null ? Flat(boss.Position, motor.transform.position) : 0f;
            bool path = boss != null && PathOk(boss.Position, spawner.PlayerGround());
            yield return new WaitForSeconds(2.5f);
            float d1 = boss != null && boss.Alive ? Flat(boss.Position, motor.transform.position) : 99f;
            bool fight = d1 < d0 - 1.5f || d1 < 5f;
            bool cleared = false;
            if (boss != null)
            {
                boss.TakeDamage(9999999f, Vector3.forward, 1f);
                yield return null;
                cleared = director.BossDefeated && director.ClearPending;
            }
            director.Stop();
            spawner.ClearAll();
            Check($"{s}단계 보스 · {label}: 첫 위치 찾기 두 번을 실패시켜도 한 명이 바닥에 서고, 다가와 싸우고, 잡으면 돌파",
                  one && onNav && path && fight && cleared,
                  $"한 명={one} 바닥={onNav} 길={path} 거리 {d0:0.0}→{d1:0.0}m 잡음→돌파={cleared}, 예비 자리 {spawner.FallbackUses - fb0}번, 다시 시도 {director.BossRetries - retry0}번{(airborne ? $", 부를 때 공중={airAtCall}" : "")}");
        }

        // ------------------------------------------------------------------ P0-2 상자·에픽·기연
        /// <summary>보상 일곱 개 각각 처음 세 번의 위치 찾기를 실패시킨다 → 1초 간격 다시 시도, 세 번째에 예비 자리</summary>
        IEnumerator EventProbe(int s)
        {
            var map = director.Map;
            Teleport(map.spawn.position + Vector3.up * 0.4f);
            yield return WaitGrounded(2f);
            int ann = 0;
            System.Action<string, Color> onAnn = (txt, c) => { if (txt.Contains("보물 상자가 나타") || txt.Contains("에픽 마교도가 나타") || txt.Contains("기연의 기운")) ann++; };
            director.Announced += onAnn;
            var st = spawner.settings;
            var evs = new List<float>();
            evs.AddRange(st.chestTimes);
            evs.AddRange(st.epicTimes);
            evs.AddRange(st.boonTimes);
            evs.Sort();
            spawner.DebugFailSearches = 3;
            director.Begin(s, true);
            int fb0 = spawner.FallbackUses;
            var times = new StringBuilder();
            foreach (float t in evs)
            {
                int before = director.ChestsSpawned + director.EpicsSpawned + director.BoonSitesSpawned;
                if (t > 0f) { spawner.DebugFailSearches = 3; spawner.DebugSetElapsed(t + 0.05f); }
                float r0 = Time.time;
                yield return WaitUntilOrTimeout(() => director.ChestsSpawned + director.EpicsSpawned + director.BoonSitesSpawned > before, 6f);
                times.Append($"{t:0}초→{Time.time - r0:0.0}초 뒤 ");
            }
            yield return new WaitForSeconds(1.5f);
            director.Timeline = false;
            director.Announced -= onAnn;
            spawner.DebugFailSearches = 0;
            Vector3 me = spawner.PlayerGround();
            int reach = 0, total = 0;
            foreach (var p in director.PickupPositions()) { total++; if (PathOk(p, me)) reach++; }
            foreach (var e in Enemy.All) if (e.IsEpic) { total++; if (e.OnNavMesh && PathOk(e.Position, me)) reach++; }
            bool exact = director.ChestsSpawned == st.chestTimes.Length && director.EpicsSpawned == st.epicTimes.Length && director.BoonSitesSpawned == st.boonTimes.Length;
            Check($"{s}단계 보상: 위치 찾기를 일부러 실패시켜도 상자 {st.chestTimes.Length}·에픽 {st.epicTimes.Length}·기연 {st.boonTimes.Length}이 정확히, 알림도 한 번씩, 모두 걸어서 닿는 곳",
                  exact && ann == evs.Count && director.EventRetries == evs.Count * 2 && reach == total && total == evs.Count,
                  $"상자 {director.ChestsSpawned} 에픽 {director.EpicsSpawned} 기연 {director.BoonSitesSpawned}, 알림 {ann}, 다시 시도 {director.EventRetries}번(1초 간격), 예비 자리 {spawner.FallbackUses - fb0}번, 닿음 {reach}/{total} · {times}");
            director.Stop();
            spawner.ClearAll();
            director.ClearPickups();
        }

        // ------------------------------------------------------------------ P1-4 단계 시계
        IEnumerator ClockTests()
        {
            Log("--- 단계 시계 (일시정지·선택 화면을 뺀 실제로 싸운 시간) ---");
            yield return Reset(0f);
            director.Begin(flow.PlayedStage, false);
            combat.SetPath(SwordPath.Hwasan);
            float oldRate = spawner.settings.spawnRateStart;
            spawner.settings.spawnRateStart = 0f;   // 시계만 본다: 자동 등장은 멈추고 앞에 적을 계속 세운다
            spawner.AutoSpawn = true;
            combat.AttackInputOverride = () => { bool p = attackPressed; attackPressed = false; return (p, attackHeld); };
            yield return Reset(0f);
            float e0 = spawner.Elapsed, s0 = spawner.ScaledElapsed, real = 0f;
            int stop0 = HitFeel.StopCount;
            attackHeld = true;
            while (real < 6f)
            {
                if (Enemy.All.Count < 3) { SpawnAhead(1.8f); SpawnAhead(2.0f, 0.7f); SpawnAhead(2.2f, -0.7f); }
                real += Time.unscaledDeltaTime;
                yield return null;
            }
            attackHeld = false;
            float dE = spawner.Elapsed - e0, dS = spawner.ScaledElapsed - s0;
            int stops = HitFeel.StopCount - stop0;
            Check("계속 베어 타격 멈춤이 잦아도 단계 시계는 실제 시간대로 (게임 시간으로 세던 예전 방식은 늦어짐)",
                  Mathf.Abs(dE - real) < 0.15f && stops >= 3 && dS < real * 0.98f,   // 타격 멈춤이 실제로 있었는지는 예전 방식이 2% 넘게 늦었는지로
                  $"실제 {real:0.00}초 → 단계 시계 {dE:0.00}초, 예전 방식 {dS:0.00}초 ({dS / real * 100f:0.0}%), 타격 멈춤 {stops}번");
            spawner.ClearAll();

            // 9분 59초에 일시정지 → 재개
            director.Timeline = true;
            director.SkipTimeTo(director.StageDuration - 1f);
            yield return null;
            flow.Pause(true);
            float ep = spawner.Elapsed;
            yield return new WaitForSecondsRealtime(2f);
            float ep2 = spawner.Elapsed;
            bool held = Mathf.Abs(ep2 - ep) < 0.001f && !director.BossOut;
            flow.Pause(false);
            float r0 = Time.realtimeSinceStartup, w = 0f;
            while (!director.BossOut && w < 4f) { w += Time.unscaledDeltaTime; yield return null; }
            float wait = Time.realtimeSinceStartup - r0;
            Check("9분 59초에 일시정지 → 멈춘 동안 시계·보스 그대로, 재개하고 1초 뒤 보스 (HUD 00:00과 같은 순간)",
                  held && director.BossOut && Mathf.Abs(director.BossClock - director.StageDuration) < 0.25f && Mathf.Abs(wait - (director.StageDuration - ep)) < 0.3f && BossCount() == 1 && director.Remaining <= 0f,
                  $"멈춘 2초 동안 시계 {ep:0.00} → {ep2:0.00}, 재개 {wait:0.00}초 뒤 보스, 보스 시각 {director.BossClock:0.00}초, 남은 시간 표시 {director.Remaining:0.00}");
            if (director.Boss != null) director.Boss.Cancel();
            spawner.settings.spawnRateStart = oldRate;
            spawner.AutoSpawn = false;
            spawner.ClearAll();
            director.Begin(flow.PlayedStage, false);
        }

        // ------------------------------------------------------------------ P0-3 개발용 건너뛰기 · 정산 한 번
        IEnumerator DevAndSettleTests()
        {
            Log("--- 개발용 건너뛰기 · 정산은 한 번만 ---");
            int sk0 = director.EventsSkipped;
            float dur = director.StageDuration;
            flow.DevSkipToBoss();
            yield return null;
            bool none = director.ChestsSpawned + director.EpicsSpawned + director.BoonSitesSpawned == 0 && director.ChestsOnMap == 0 && director.BoonsOnMap == 0;
            int skipped = director.EventsSkipped - sk0;
            Check("개발용 F10: 9분 59초로 건너뛰어도 지나간 상자·에픽·기연을 한꺼번에 만들지 않는다",
                  Mathf.Abs(spawner.Elapsed - (dur - 1f)) < 0.1f && skipped == 7 && none,
                  $"시계 {spawner.Elapsed:0.0}초, 건너뛴 보상 {skipped}개, 생긴 보상 {director.ChestsSpawned + director.EpicsSpawned + director.BoonSitesSpawned}개");
            director.Timeline = true;
            spawner.AutoSpawn = true;
            float w = 0f;
            while (!director.BossOut && w < 4f) { w += Time.unscaledDeltaTime; yield return null; }
            yield return new WaitForSeconds(0.5f);
            Check("F10 → 1초 뒤 보스 한 명, 그 사이 보상은 생기지 않음",
                  director.BossOut && BossCount() == 1 && director.ChestsSpawned + director.EpicsSpawned + director.BoonSitesSpawned == 0,
                  $"{w:0.00}초 뒤 보스, 보스 {BossCount()}명");
            int set0 = GameFlow.Settlements, merit0 = Progress.Data.merit;
            if (director.Boss != null) director.Boss.TakeDamage(9999999f, Vector3.forward, 1f);
            yield return null;
            health.Invincible = false;
            health.TakeDamage(999999f);
            bool alive = !health.Dead;
            yield return WaitUntilOrTimeout(() => flow.State == GameFlow.Phase.Tree, 4f);
            yield return new WaitForSecondsRealtime(2f);
            Check("보스를 잡은 직후 쓰러질 만큼 맞아도 패배가 끼어들지 않고 돌파 한 번만 정산",
                  alive && flow.State == GameFlow.Phase.Tree && GameFlow.Settlements == set0 + 1 && Progress.Data.merit == merit0 + flow.BankedMerit,
                  $"살아 있음={alive}, state={flow.State}, 정산 {GameFlow.Settlements - set0}번, 공적 {merit0} → {Progress.Data.merit} (+{flow.BankedMerit})");
            health.Invincible = true;
        }

        IEnumerator AfterDevRestart()
        {
            yield return new WaitForSeconds(0.8f);
            int c0 = Progress.Data.cleared, set0 = GameFlow.Settlements, played = flow.PlayedStage;
            flow.DevSkipStage();
            yield return null;
            bool ok = flow.State == GameFlow.Phase.Tree && flow.AfterClear && Progress.Data.cleared == Mathf.Max(c0, played) && GameFlow.Settlements == set0 + 1;
            flow.DevSkipStage();   // 수련 화면에선 아무 일 없다
            yield return null;
            Check("개발용 F9: 지금 단계를 바로 돌파 → 수련 화면 (정산 한 번)", ok && GameFlow.Settlements == set0 + 1,
                  $"출전 {played}단계 → state={flow.State}, 돌파 {c0} → {Progress.Data.cleared}, 정산 {GameFlow.Settlements - set0}번");
            Check("그냥 실행한 배포판은 개발 모드가 꺼짐 (F9·F10·이동 수치 없음), 자동 점검 진행은 메모리에만",
                  !DevMode.On && Progress.Volatile, $"개발 모드={DevMode.On}, 저장 키 {Progress.KeyInUse}");
            Finish();
        }

        // ------------------------------------------------------------------ -savetest : 개발 모드의 시험 저장이 실제 저장과 갈라지는가
        IEnumerator SaveTest()
        {
            bool verify = System.Environment.CommandLine.Contains("-verify");
            string beforeFile = Path.Combine(outDir, "savetest_real_before.txt");
            string devFile = Path.Combine(outDir, "savetest_dev_after.txt");
            string reportFile = Path.Combine(outDir, "savetest_report.txt");
            string real = PlayerPrefs.GetString(Progress.RealKeyName, "<없음>");
            yield return new WaitForSecondsRealtime(1.5f);
            string DevLine() => $"{Progress.Data.cleared}|{Progress.Data.merit}|{Progress.Data.weapon}|{string.Join(",", Progress.Data.boons)}|{string.Join(",", Progress.Data.arts)}|{Progress.Data.runs}";
            if (!verify)
            {
                File.WriteAllText(beforeFile, real, Encoding.UTF8);
                var sb = new StringBuilder();
                sb.AppendLine($"[1차 실행] 개발 모드={DevMode.On}, 쓰는 저장={Progress.KeyInUse}, 실제 저장 있음={PlayerPrefs.HasKey(Progress.RealKeyName)}");
                string dev0 = DevLine();
                flow.BeginPlay();
                yield return new WaitForSecondsRealtime(1.5f);
                flow.DevSkipToBoss();
                yield return new WaitForSecondsRealtime(2.5f);
                bool boss = director.BossOut;
                int chests = director.ChestsSpawned, epics = director.EpicsSpawned, boons = director.BoonSitesSpawned;
                flow.DevSkipStage();
                yield return new WaitForSecondsRealtime(0.5f);
                File.WriteAllText(devFile, DevLine(), Encoding.UTF8);
                bool realSame = PlayerPrefs.GetString(Progress.RealKeyName, "<없음>") == real;
                sb.AppendLine($"F10 → 보스={boss} (그 사이 상자 {chests}·에픽 {epics}·기연 {boons}), F9 → {flow.State}");
                sb.AppendLine($"시험 저장: {dev0} → {DevLine()}  (돌파|공적|무기|기연|검법|출전 수)");
                sb.AppendLine($"실제 저장 그대로: {realSame}");
                File.WriteAllText(reportFile, sb.ToString(), Encoding.UTF8);
            }
            else
            {
                string realBefore = File.Exists(beforeFile) ? File.ReadAllText(beforeFile, Encoding.UTF8) : "?";
                string devAfter = File.Exists(devFile) ? File.ReadAllText(devFile, Encoding.UTF8) : "?";
                bool realSame = real == realBefore;
                bool devKept = DevLine() == devAfter;
                File.AppendAllText(reportFile,
                    $"[다시 실행] 실제 저장이 작업 전과 같음: {realSame} · 시험 저장의 진행이 다시 켜도 남음: {devKept} ({DevLine()})\n" +
                    $"RESULT: {(realSame && devKept ? "PASS" : "FAIL")}\n", Encoding.UTF8);
            }
            yield return null;
            Application.Quit(0);
        }

        // ------------------------------------------------------------------ -bench : 1·5·6단계 성능·적 밀도 (상한 120 / 220)
        IEnumerator Bench()
        {
            var sb = new StringBuilder();
            string file = Path.Combine(outDir, "bench_report.txt");
            void Out(string line)
            {
                sb.AppendLine(line);
                Debug.Log("[Bench] " + line);
                File.WriteAllText(file, sb.ToString(), Encoding.UTF8);
            }
            Out($"성능·적 밀도 측정  {System.DateTime.Now}  화면 {Screen.width}x{Screen.height}  {SystemInfo.processorType} / {SystemInfo.graphicsDeviceName}");
            yield return new WaitForSeconds(1f);
            combat.AttackInputOverride = () => (false, benchAttack);
            combat.SetPath(SwordPath.Hwasan);
            int oldCap = spawner.settings.maxAlive;
            foreach (int s in new[] { 1, 5, 6 })
                foreach (int cap in new[] { 120, 220 })
                {
                    director.UseMap(s);
                    yield return WaitGrounded(3f);
                    director.Begin(s, false);
                    spawner.settings.maxAlive = cap;
                    // 1) 첫 교전: 출발 자리에 가만히 서서, 첫 적이 닿을 때까지 (단계 시계)
                    spawner.ClearAll();
                    spawner.AutoSpawn = true;
                    float t = 0f, contact = -1f;
                    while (t < 30f && contact < 0f)
                    {
                        foreach (var e in Enemy.All) if (e.Alive && Flat(e.Position, motor.transform.position) < 2.4f) { contact = spawner.Elapsed; break; }
                        t += Time.unscaledDeltaTime;
                        yield return null;
                    }
                    // 2) 후반: 8분 40초부터 45초 동안, 달리며(섬 맵은 제자리) 계속 벤다
                    spawner.ClearAll();
                    director.SkipTimeTo(520f);
                    benchAttack = true;
                    bool moving = s != 5;
                    var frames = new List<float>();
                    int samples = 0, aliveMax = 0, badPath = 0, pathSamples = 0, stuckMax = 0, clusterMax = 0, hitches = 0;
                    long aliveSum = 0;
                    var last = new Dictionary<Enemy, Vector3>();
                    float sampleT = 0f, stuckT = 0f;
                    t = 0f;
                    while (t < 45f)
                    {
                        float udt = Time.unscaledDeltaTime;
                        t += udt;
                        if (moving) { Move(0, 1); frame.sprint = (int)(t / 6f) % 2 == 0; cameraRig.Yaw += 35f * udt; }
                        if (t > 5f) { frames.Add(udt); if (udt > 0.05f) hitches++; }
                        sampleT += udt;
                        stuckT += udt;
                        if (sampleT >= 0.5f && t > 5f)
                        {
                            sampleT = 0f;
                            samples++;
                            int n = spawner.AliveCount;
                            aliveSum += n;
                            aliveMax = Mathf.Max(aliveMax, n);
                            var cells = new Dictionary<Vector2Int, int>();
                            foreach (var e in Enemy.All)
                            {
                                pathSamples++;
                                if (e.PathStatus != NavMeshPathStatus.PathComplete) badPath++;
                                if (Flat(e.Position, motor.transform.position) > 6f)
                                {
                                    var k = new Vector2Int(Mathf.FloorToInt(e.Position.x / 3f), Mathf.FloorToInt(e.Position.z / 3f));
                                    cells.TryGetValue(k, out int c);
                                    cells[k] = c + 1;
                                }
                            }
                            foreach (var c in cells.Values) clusterMax = Mathf.Max(clusterMax, c);
                        }
                        if (stuckT >= 3f)
                        {
                            stuckT = 0f;
                            int stuck = 0;
                            foreach (var e in Enemy.All)
                                if (last.TryGetValue(e, out Vector3 p0) && Flat(e.Position, motor.transform.position) > 6f && Flat(e.Position, p0) < 0.4f) stuck++;
                            last.Clear();
                            foreach (var e in Enemy.All) last[e] = e.Position;
                            stuckMax = Mathf.Max(stuckMax, stuck);
                        }
                        yield return null;
                    }
                    benchAttack = false;
                    Move(0, 0);
                    spawner.AutoSpawn = false;
                    float sum = 0f;
                    foreach (var f in frames) sum += f;
                    frames.Sort();
                    float avgFps = sum > 0f ? frames.Count / sum : 0f;
                    float p99 = frames.Count > 0 ? frames[Mathf.Min(frames.Count - 1, (int)(frames.Count * 0.99f))] * 1000f : 0f;
                    float worst = frames.Count > 0 ? frames[frames.Count - 1] * 1000f : 0f;
                    Out($"{s}단계 「{Stages.Get(s).name}」 상한 {cap}{(moving ? " (달리며)" : " (제자리)")}: 첫 교전 {(contact < 0f ? "30초 넘음" : contact.ToString("0.0") + "초")} · " +
                        $"후반 동시 적 평균 {(samples > 0 ? aliveSum / (float)samples : 0f):0} 최대 {aliveMax} · 평균 {avgFps:0} FPS · 느린 프레임(99%) {p99:0.0}ms · 최악 {worst:0}ms · 50ms 넘는 끊김 {hitches}번 · " +
                        $"길 못 찾음 {(pathSamples > 0 ? badPath * 100f / pathSamples : 0f):0.0}% · 3초 동안 안 움직인 적 최대 {stuckMax}명 · 3m 칸 하나에 몰린 최대 {clusterMax}명");
                    spawner.ClearAll();
                    yield return null;
                }
            spawner.settings.maxAlive = oldCap;
            if (System.Environment.CommandLine.Contains("-bench10")) yield return TenMinuteRun(Out);
            Out("끝");
            Application.Quit(0);
        }

        /// <summary>정상 10분 진행: 1단계를 처음부터 실제 시간으로 (달리며 계속 베기). 보상 시각·보스 시각·돌파를 적는다</summary>
        IEnumerator TenMinuteRun(System.Action<string> Out)
        {
            director.UseMap(1);
            yield return WaitGrounded(3f);
            director.Begin(1, true);
            spawner.AutoSpawn = true;
            var events = new StringBuilder();
            System.Action<string, Color> onAnn = (txt, c) =>
            {
                if (txt.Contains("상자가 나타") || txt.Contains("에픽 마교도가 나타") || txt.Contains("기연의 기운") || txt.Contains("나타났다!"))
                    events.Append($"[{spawner.Elapsed:0.0}초] {txt} / ");
            };
            director.Announced += onAnn;
            float real = 0f, active = 0f;
            int modalFrames = 0;
            benchAttack = true;
            while (!director.BossOut && real < 700f)
            {
                float udt = Time.unscaledDeltaTime;
                real += udt;
                if (!GameUi.Modal && !GameUi.PanelOpen) active += udt; else modalFrames++;
                Move(0, 1);
                frame.sprint = (int)(real / 6f) % 2 == 0;
                cameraRig.Yaw += 30f * udt;
                yield return null;
            }
            benchAttack = false;
            Move(0, 0);
            director.Announced -= onAnn;
            Out($"정상 10분 진행 (1단계, 달리며 계속 베기, 상한 {spawner.settings.maxAlive}): 보스 — 단계 시계 {director.BossClock:0.00}초 · 실제 활동 시간 {active:0.00}초 · 벽시계 {real:0.00}초 (선택 화면 {modalFrames}프레임) · 예전 방식(게임 시간) {director.BossScaledClock:0.00}초");
            Out($"  보상: 상자 {director.ChestsSpawned} · 에픽 {director.EpicsSpawned} · 기연 {director.BoonSitesSpawned} · 보상 다시 시도 {director.EventRetries} · 보스 다시 시도 {director.BossRetries} · 처치 {spawner.Kills}");
            Out("  " + events);
            if (director.Boss != null) director.Boss.TakeDamage(9999999f, Vector3.forward, 1f);
            yield return new WaitForSecondsRealtime(3.5f);
            Out($"  보스 격파 → {flow.State} (돌파 {Progress.Data.cleared}, 정산 {GameFlow.Settlements}번)");
        }

        // ------------------------------------------------------------------ -hudshots : 전투 화면 (밝은 객잔 · 어두운 관문), 보상 표시와 HUD 겹침
        IEnumerator HudShots()
        {
            var sb = new StringBuilder();
            string tag = $"{Screen.width}x{Screen.height}";
            yield return new WaitForSeconds(1f);
            combat.SetPath(SwordPath.Hwasan);
            foreach (int s in new[] { 1, 4 })
            {
                director.UseMap(s);
                yield return WaitGrounded(3f);
                director.Begin(s, s == 1);
                if (s == 1 && director.Explore != null)
                {
                    director.Explore.ForceIncident(0);
                    director.Explore.Give("점검", ExploreReward.Appraisal, ExploreReward.Vision);
                }
                combat.SetPath(SwordPath.Hwasan);
                combat.SetWeapon(Grade.Legend);
                var rng = new System.Random(3);
                var b0 = Gear.RollBoon(Boon.None, Boon.None, rng);
                combat.SetBoon(0, b0);
                combat.SetBoon(1, Gear.RollBoon(b0, Boon.None, rng));
                cameraRig.Pitch = 16f;
                yield return new WaitForSeconds(0.3f);
                for (int k = 0; k < 5; k++) SpawnAhead(7f + k, k - 2f);
                Vector3 f = cameraRig.transform.forward; f.y = 0f; f.Normalize();
                Vector3 r = new Vector3(f.z, 0f, -f.x);
                director.SpawnChestAt(motor.transform.position - f * 14f + r * 10f);
                yield return new WaitForSeconds(1.2f);
                yield return Shot($"40_hud_stage{s}_{tag}");
                int overlaps = 0, frames = 0;
                Rect[] huds = CombatHud.HudRects(Screen.width, Screen.height);
                for (int k = 0; k < 60; k++)
                {
                    cameraRig.Yaw += 6f;
                    yield return null;
                    yield return null;
                    frames++;
                    bool hit = false;
                    foreach (var mk in CombatHud.Markers)
                    {
                        for (int hi = 0; hi < huds.Length && !hit; hi++)
                            if (huds[hi].Overlaps(mk)) { hit = true; if (overlaps < 3) sb.AppendLine($"  겹침: 표시 {mk} · HUD {hi} {huds[hi]}"); }
                        if (hit) break;
                    }
                    if (hit) overlaps++;
                }
                sb.AppendLine($"{s}단계 {tag}: 카메라를 한 바퀴 돌리는 {frames}번 중 보상·탐험·사건 표시(최대 {CombatHud.Markers.Count}개)가 HUD와 겹친 번 {overlaps}");
                if (s == 1)
                {
                    hud.ShowHelp(true);
                    yield return new WaitForSeconds(0.2f);
                    yield return Shot($"42_help_{tag}");
                    hud.ShowHelp(false);
                }
                director.Stop();
                spawner.ClearAll();
                director.ClearPickups();
            }
            File.WriteAllText(Path.Combine(outDir, $"hud_report_{tag}.txt"), sb.ToString(), Encoding.UTF8);
            yield return null;
            Application.Quit(0);
        }
    }
}
