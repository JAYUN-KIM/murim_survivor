using System.Collections;
using System.Collections.Generic;
using System.Text;
using Murim.Combat;
using UnityEngine;

namespace Murim.DebugTools
{
    /// <summary>
    /// 탐험처·돌발 사건 점검 (1단계 객잔): 뽑기(셋 중 둘, 빠진 사건 먼저), 탐험처 셋을 끝까지, 사건 셋(갈림길 둘 다),
    /// 감정·인연·소환단 보호·비전·술기운 적용, 2:05·6:35 시작과 40초 만료, 보스·쓰러짐·개발용 건너뛰기 뒤 정리.
    /// 플레이어를 단서 자리로 옮겨 가며 진행한다 (실제 이동 경로·높이는 손으로 해 볼 것).
    /// </summary>
    public partial class MovementAutoTest
    {
        IEnumerator ExploreTests()
        {
            if (director == null || director.maps == null || director.maps.Length == 0) yield break;
            Log("--- 탐험처 · 돌발 사건 (1단계 산 아래 객잔) ---");
            Vector3 homePos = motor.transform.position;
            Quaternion homeRot = motor.transform.rotation;
            director.UseMap(1);
            yield return WaitGrounded(3f);
            var map = director.Map;
            Vector3 home = map.spawn.position + Vector3.up * 0.4f;
            Teleport(home);
            yield return WaitGrounded(2f);
            bool inv0 = health.Invincible;
            health.Invincible = true;

            // 1) 뽑기
            director.Begin(1, true);
            var ex = director.Explore;
            Check("출전하면 탐험처 셋 중 둘이 열리고, 돌발 사건 셋 중 둘이 겹치지 않게 뽑힌다",
                  ex != null && ex.Active && Opened(ex) == 2 && ex.Picked.Count == 2 && ex.Picked[0] != ex.Picked[1],
                  $"탐험처 {SiteNames(ex)} / 사건 {IncNames(ex)}");
            float nearest = float.MaxValue;
            foreach (var s in ex.Sites) if (s.open && s.Marker(out Vector3 mp)) nearest = Mathf.Min(nearest, Flat(mp, home));
            Check("출발 자리에서 첫 단서가 보이는 거리 (15초 안에 보이게, 35m 안)", nearest < 35f, $"가장 가까운 단서 {nearest:0.0}m");
            string missed = null;
            foreach (var inc in ex.Incidents) if (!ex.Picked.Contains(inc)) missed = inc.name;
            string first = ex.Picked[0].name;
            int okMissed = 0, sameFirst = 0, runs = 8;
            var seen = new Dictionary<string, int>();
            for (int k = 0; k < runs; k++)
            {
                director.Begin(1, true);
                bool has = false;
                foreach (var p in ex.Picked) { if (p.name == missed) has = true; seen[p.name] = (seen.TryGetValue(p.name, out int c) ? c : 0) + 1; }
                if (has) okMissed++;
                if (ex.Picked[0].name == first) sameFirst++;
                missed = null;
                foreach (var inc in ex.Incidents) if (!ex.Picked.Contains(inc)) missed = inc.name;
                first = ex.Picked[0].name;
            }
            var sb = new StringBuilder();
            foreach (var kv in seen) sb.Append($"{kv.Key} {kv.Value}번 ");
            Check("직전 판에 빠진 사건은 다음 판에 꼭 들어가고, 같은 사건이 연달아 첫 자리에 오지 않는다",
                  okMissed == runs && sameFirst == 0, $"{runs}판: 빠진 사건 포함 {okMissed}, 같은 첫 사건 {sameFirst} · {sb}");

            // 2) 탐험처 셋을 끝까지
            director.Begin(1, true);
            ex.OpenAllSites();
            combat.SetBoon(0, Boon.None);
            combat.SetBoon(1, Boon.None);
            foreach (var site in ex.Sites)
            {
                Teleport(home);
                yield return WaitGrounded(2f);
                int r0 = ex.RewardsGiven, steps = 0;
                int choice = site.name == "우물에 비친 등불" ? 1 : 0;   // 우물: 틀린 등롱부터 들러 본다
                var log = new StringBuilder();
                while (!site.done && steps < 10)
                {
                    if (!site.DebugTarget(choice, out Vector3 p)) break;
                    Teleport(p + Vector3.up * 0.3f);
                    log.Append($"{p - map.transform.position:F0} ");
                    yield return new WaitForSeconds(site.name == "처마 위의 표기" ? 2.4f : 0.6f);
                    steps++;
                }
                string want = site.name == "처마 위의 표기" ? "Merit15,Vision" : site.name == "우물에 비친 등불" ? "Pill" : "Appraisal";
                string got = string.Join(",", ex.RewardLog.GetRange(r0, ex.RewardsGiven - r0));
                Check($"탐험처 「{site.name}」 단서를 따라 끝까지 → 보상 한 번 ({want})", site.done && got == want, $"{steps}걸음 {log}→ {got}");
                yield return new WaitForSeconds(0.3f);
            }
            Check("탐험처를 처음 끝내면 이야기 한 줄 (청연표국)", ex.StoryFound && ex.StoryText != null && ex.StoryText.Contains("찻잔"), ex.StoryText ?? "없음");
            Check("소환단: 체력이 가득이면 그만큼 보호막 (60초)", health.Shield > 0f && health.ShieldTime > 50f, $"보호막 {health.Shield:0} · {health.ShieldTime:0}초");
            float sh0 = health.Shield;
            health.TakeDamage(10f);
            Check("보호막이 피해를 먼저 받는다", Mathf.Abs(health.Shield - (sh0 - 10f)) < 0.01f, $"{sh0:0} → {health.Shield:0}");
            Check("비전 「돌담의 흔적」: 보스의 첫 두 돌진에 쓰인다", ex.VisionLeft == 2 && ex.VisionName == "돌담의 흔적", $"{ex.VisionName} {ex.VisionLeft}번");

            // 감정 → 다음 상자 두 번 뽑기
            Vector3 fwd = motor.transform.forward;
            Teleport(home);
            yield return WaitGrounded(2f);
            bool hadApp = ex.HasAppraisal;
            director.SpawnChestAt(motor.transform.position + fwd * 0.8f);
            yield return new WaitForSeconds(0.5f);
            Check("감정: 다음 기본 상자에서 두 번 뽑아 높은 등급 (한 번 쓰면 사라짐)", hadApp && ex.AppraisalsUsed == 1 && !ex.HasAppraisal, $"감정 {hadApp} → 쓴 횟수 {ex.AppraisalsUsed}");

            // 인연 → 4분 기연을 두 후보 중 고르기
            ex.Give("점검", ExploreReward.Affinity);
            director.SpawnBoonAt(motor.transform.position + fwd * 0.8f);
            yield return WaitUntilOrTimeout(() => director.ChoosingBoonOption, 2f);
            var opts = director.BoonOptions;
            bool distinct = opts != null && opts[0] != opts[1] && opts[0] != Boon.None && opts[1] != Boon.None;
            Boon pick = opts != null ? opts[1] : Boon.None;
            if (opts != null) director.ChooseBoonOption(1);
            yield return null;
            Check("인연: 4분 기연을 주우면 서로 다른 두 후보 중 하나를 고른다", distinct && combat.Boons[0] == pick && !GameUi.Modal && Time.timeScale == 1f,
                  opts != null ? $"{opts[0]} / {opts[1]} → {combat.Boons[0]}" : "고르기 창이 안 떴다");
            ex.Give("점검", ExploreReward.Affinity);
            Check("이미 기연을 주운 판의 인연은 공적 15로", !ex.HasAffinity, ex.RewardLog[ex.RewardLog.Count - 1]);
            director.ClearPickups();

            // 3) 돌발 사건 셋 (갈림길 둘 다)
            yield return RunIncident(ex, 0, 0, "표사의 부탁 → 매듭을 풀어 표사 구하기", "Pill,Merit15", home);
            yield return RunIncident(ex, 0, 1, "표사의 부탁 → 달아나는 척후 붙잡기", "Appraisal,Merit15", home);
            yield return RunIncident(ex, 1, 0, "불붙은 객잔 → 물기운으로 술독 셋 끄기", "Training,Merit15", home);
            yield return RunIncident(ex, 2, 0, "취선의 술내기 → 술잔 셋을 땅을 밟지 않고", "Sweep,Merit15", home);
            Check("술기운: 45초 동안 공중 대시 뒤 착지하면 둘레 5m 구슬을 끌어온다", ex.SweepTime > 40f, $"남은 {ex.SweepTime:0.0}초");
            Vector3 me = motor.transform.position;
            for (int k = 0; k < 6; k++) experience.SpawnOrb(me + Quaternion.Euler(0f, k * 60f, 0f) * Vector3.forward * 4.2f, 1);
            int orbs0 = experience.OrbCount;
            int pulled = experience.PullOrbs(me, 5f);
            yield return new WaitForSeconds(1.2f);
            Check("  (구슬 끌어오기) 자석 거리 밖 4.2m 구슬 6개를 끌어와 모은다", pulled >= 6 && experience.OrbCount <= orbs0 - 6, $"끌어옴 {pulled}, 남은 구슬 {orbs0} → {experience.OrbCount}");

            // 4) 만료 · 정리
            Teleport(home);
            yield return WaitGrounded(2f);
            int exp0 = ex.IncidentsExpired, rw0 = ex.RewardsGiven;
            ex.ForceIncident(1);
            yield return new WaitForSeconds(0.3f);
            spawner.DebugSetElapsed(spawner.Elapsed + Exploration.IncidentLength + 0.5f);
            yield return null;
            yield return null;
            Check("40초가 지나면 사건이 끝나고 현장(술독·물동이)이 정리된다, 보상 없음", ex.Current == null && ex.IncidentsExpired == exp0 + 1 && ex.RewardsGiven == rw0 && GameObject.Find("술독") == null,
                  $"만료 {ex.IncidentsExpired - exp0}, 보상 {ex.RewardsGiven - rw0}");

            director.Begin(1, true);
            ex.OpenAllSites();
            ex.ForceIncident(0);
            yield return null;
            int objs = ex.ObjectCount;
            bool during = ex.Current != null;
            float w = 0f;
            while (!director.BossOut && w < 4f) { director.SummonBoss(); w += Time.unscaledDeltaTime; yield return null; }
            yield return null;
            Check("사건이 한창일 때 보스가 나오면 남은 사건·탐험 목표가 정리된다 (보스전에 따라오지 않음)", during && director.BossOut && ex.Current == null && ex.ObjectCount == 0 && ex.Objective == null,
                  $"보스 {director.BossOut}, 소품 {objs} → {ex.ObjectCount}");
            if (director.Boss != null) director.Boss.Cancel();
            spawner.ClearAll();

            director.Begin(1, true);
            ex.ForceIncident(2);
            yield return null;
            director.Stop();     // 쓰러짐·포기·돌파 모두 Stop으로 판을 닫는다
            yield return null;
            Check("판이 끝나면(쓰러짐·포기·단계 전환) 사건 소품이 남지 않는다", ex.Current == null && GameObject.Find("Exploration") == null && GameObject.Find("술잔") == null, "");

            // 5) 시각: 2:05 시작 → 40초 뒤 끝, 6:35 시작
            director.Begin(1, true);
            director.Timeline = true;
            spawner.DebugSetElapsed(Exploration.FirstIncident + 0.05f);
            yield return WaitUntilOrTimeout(() => ex.Current != null, 2f);
            var c1 = ex.Current;
            float end1 = c1 != null ? c1.EndTime : -1f;
            spawner.DebugSetElapsed(Exploration.FirstIncident + Exploration.IncidentLength + 0.05f);
            yield return null; yield return null;
            bool ended = ex.Current == null;
            spawner.DebugSetElapsed(Exploration.SecondIncident + 0.05f);
            yield return WaitUntilOrTimeout(() => ex.Current != null, 2f);
            var c2 = ex.Current;
            Check("돌발 사건은 2:05에 시작해 2:45에 끝나고, 두 번째는 6:35에 다른 사건으로",
                  c1 != null && Mathf.Abs(end1 - 165f) < 0.01f && ended && c2 != null && c2 != c1 && Mathf.Abs(c2.EndTime - 435f) < 0.01f,
                  $"첫 {c1?.name} ~{end1:0}초, 끝남 {ended}, 둘째 {c2?.name} ~{c2?.EndTime:0}초 (대체 {ex.IncidentsReplaced}, 건너뜀 {ex.IncidentsSkipped})");
            director.Stop();
            spawner.ClearAll();
            director.ClearPickups();
            health.Invincible = inv0;
            health.ClearShield();
            combat.SetBoon(0, Boon.None);
            director.UseMap(0);
            motor.Place(homePos, homeRot);
            director.Begin(flow.PlayedStage, false);
            yield return WaitGrounded(2f);
        }

        IEnumerator RunIncident(Exploration ex, int index, int choice, string label, string want, Vector3 home, int stage = 1)
        {
            director.Begin(stage, true);
            Teleport(home);
            yield return WaitGrounded(2f);
            int r0 = ex.RewardsGiven, d0 = ex.IncidentsDone;
            bool ok = ex.ForceIncident(index);
            var inc = ex.Current;
            float t = 0f;
            int moves = 0;
            while (ok && ex.Current == inc && t < 30f)
            {
                if (inc.DebugTarget(choice, out Vector3 p)) { Teleport(p + Vector3.up * 0.3f); moves++; }
                yield return new WaitForSeconds(0.6f);
                t += 0.6f;
            }
            string got = string.Join(",", ex.RewardLog.GetRange(r0, ex.RewardsGiven - r0));
            Check($"돌발 「{label}」 → {want}", ok && ex.IncidentsDone == d0 + 1 && got == want && ex.Current == null, $"준비 {ok}, {t:0.0}초 {moves}번 이동 → {got}");
        }

        /// <summary>2단계 출렁다리 계곡: 탐험처 셋(바람 읽기·여울 경주·벼랑솔)과 사건 셋(서신·백학·상승 기류)</summary>
        IEnumerator ExploreStage2Tests()
        {
            if (director == null || director.maps == null || director.maps.Length < 3) yield break;
            Log("--- 탐험처 · 돌발 사건 (2단계 출렁다리 계곡) ---");
            Vector3 homePos = motor.transform.position;
            Quaternion homeRot = motor.transform.rotation;
            director.UseMap(2);
            yield return WaitGrounded(3f);
            var map = director.Map;
            Vector3 home = map.spawn.position + Vector3.up * 0.4f;
            Teleport(home);
            yield return WaitGrounded(2f);
            bool inv0 = health.Invincible;
            health.Invincible = true;

            director.Begin(2, true);
            var ex = director.Explore;
            Check("2단계: 탐험처 셋 중 둘, 사건 셋 중 둘", ex.Active && Opened(ex) == 2 && ex.Picked.Count == 2 && ex.Sites.Count == 3 && ex.Incidents.Count == 3,
                  $"탐험처 {SiteNames(ex)} / 사건 {IncNames(ex)}");
            ex.OpenAllSites();
            Check("2단계 탐험처 셋이 모두 맵 위에 놓인다", Opened(ex) == 3, SiteNames(ex));
            foreach (var site in ex.Sites)
            {
                if (!site.open) continue;
                Teleport(home);
                yield return WaitGrounded(2f);
                int r0 = ex.RewardsGiven, steps = 0;
                int choice = site.name == "거꾸로 우는 풍경" ? 1 : 0;   // 풍경: 바람 따라 기운 풍경부터 들러 본다
                var log = new StringBuilder();
                while (!site.done && steps < 10)
                {
                    if (!site.DebugTarget(choice, out Vector3 p)) break;
                    Teleport(p + Vector3.up * 0.3f);
                    log.Append($"{p - map.transform.position:F0} ");
                    yield return new WaitForSeconds(0.6f);
                    steps++;
                }
                string want = site.name == "거꾸로 우는 풍경" ? "Training,Vision" : site.name == "답수객의 물길" ? "Affinity" : "Pill,Merit15";
                string got = string.Join(",", ex.RewardLog.GetRange(r0, ex.RewardsGiven - r0));
                Check($"탐험처 「{site.name}」 → 보상 한 번 ({want})", site.done && got == want, $"{steps}걸음 {log}→ {got}");
            }
            Check("2단계 비전 이름 「풍문청음」", ex.VisionName == "풍문청음", ex.VisionName ?? "없음");

            yield return RunIncident(ex, 0, 0, "역풍표행 → 15초 안에 건너편 등불", "Merit15,Appraisal", home, 2);
            int dash0 = motor.BonusAirDashes;
            yield return RunIncident(ex, 1, 0, "백학의 길 → 깃털 셋", "Training,Dash", home, 2);
            Check("깃털 셋: 45초 동안 공중 대시 +1, 끝나면 돌아온다", motor.BonusAirDashes == dash0 + 1 && ex.DashBonusTime > 40f, $"공중 대시 보너스 {dash0} → {motor.BonusAirDashes}, {ex.DashBonusTime:0}초");
            spawner.DebugSetElapsed(spawner.Elapsed + 46f);
            yield return null; yield return null;
            Check("  (학의 깃 끝) 공중 대시가 원래대로", motor.BonusAirDashes == dash0 && ex.DashBonusTime == 0f, $"{motor.BonusAirDashes}");

            // 상승 기류: 실제로 떠오르는지
            director.Begin(2, true);
            Teleport(home);
            yield return WaitGrounded(2f);
            bool ok = ex.ForceIncident(2);
            float rise = 0f;
            if (ok && ex.Current.Marker(out Vector3 draft))
            {
                Teleport(draft + Vector3.up * 0.3f);
                float w = 0f, y0 = draft.y;
                while (w < 1.5f) { rise = Mathf.Max(rise, motor.transform.position.y - y0); w += Time.deltaTime; yield return null; }
            }
            Check("잠잠해진 협곡: 기류 밑동에 서면 옥고리 높이(7.5~8.5m)까지 솟는다", ok && rise > 8.6f, $"최고 {rise:0.0}m");
            yield return RunIncident(ex, 2, 0, "잠잠해진 협곡 → 옥고리 둘", "Appraisal,Merit15", home, 2);

            director.Stop();
            spawner.ClearAll();
            director.ClearPickups();
            health.Invincible = inv0;
            health.ClearShield();
            director.UseMap(0);
            motor.Place(homePos, homeRot);
            director.Begin(flow.PlayedStage, false);
            yield return WaitGrounded(2f);
        }

        /// <summary>탐험처를 단서 자리로 옮겨 가며 끝까지 (choice: 갈림길, want: 바라는 보상)</summary>
        IEnumerator RunSite(Exploration ex, Exploration.Site site, int choice, string want, Vector3 home, int maxSteps = 16)
        {
            Teleport(home);
            yield return WaitGrounded(2f);
            int r0 = ex.RewardsGiven, steps = 0;
            var log = new StringBuilder();
            Vector3 o = director.Map.transform.position;
            while (!site.done && steps < maxSteps)
            {
                if (!site.DebugTarget(choice, out Vector3 p)) break;
                Teleport(p + Vector3.up * 0.3f);
                log.Append($"{p - o:F0} ");
                yield return new WaitForSeconds(0.6f);
                steps++;
            }
            string got = string.Join(",", ex.RewardLog.GetRange(r0, ex.RewardsGiven - r0));
            Check($"탐험처 「{site.name}」 → 보상 한 번 ({want})", site.done && got == want, $"{steps}걸음 {log}→ {got}");
        }

        /// <summary>3단계 녹림 산채: 박자 기억·물자 선택·봉화대, 북 잠재우기(북 가속)·배신자 패·쌀자루 나르기</summary>
        IEnumerator ExploreStage3Tests()
        {
            if (director == null || director.maps == null || director.maps.Length < 4) yield break;
            Log("--- 탐험처 · 돌발 사건 (3단계 녹림 산채) ---");
            Vector3 homePos = motor.transform.position;
            Quaternion homeRot = motor.transform.rotation;
            director.UseMap(3);
            yield return WaitGrounded(3f);
            Vector3 home = director.Map.spawn.position + Vector3.up * 0.4f;
            Teleport(home);
            yield return WaitGrounded(2f);
            bool inv0 = health.Invincible;
            health.Invincible = true;

            director.Begin(3, true);
            var ex = director.Explore;
            Check("3단계: 탐험처 셋 중 둘, 사건 셋 중 둘", ex.Active && Opened(ex) == 2 && ex.Picked.Count == 2 && ex.Sites.Count == 3 && ex.Incidents.Count == 3,
                  $"탐험처 {SiteNames(ex)} / 사건 {IncNames(ex)}");
            ex.OpenAllSites();
            Check("3단계 탐험처 셋이 모두 맵 위에 놓인다", Opened(ex) == 3, SiteNames(ex));
            foreach (var site in ex.Sites)
            {
                if (!site.open) continue;
                if (site.name == "장로의 북보") yield return RunSite(ex, site, 0, "Merit15,Vision", home);
                else if (site.name == "녹림의 분배장") yield return RunSite(ex, site, 1, "Appraisal", home);
                else yield return RunSite(ex, site, 0, "Affinity,Training", home);
            }
            Check("3단계 비전 이름 「청고결」", ex.VisionName == "청고결", ex.VisionName ?? "없음");

            // 북 가속: 울리면 둘레 일반 적이 빨라지고, 둘 다 잠재운 뒤엔 걸리지 않는다
            Teleport(home);
            yield return WaitGrounded(2f);
            for (int k = 0; k < 3; k++) SpawnAhead(5f + k, k - 1f);
            yield return new WaitForSeconds(0.8f);
            int hasted = ex.DrumBeat(motor.transform.position, 22f, 20f);
            bool fast = false;
            foreach (var e in Enemy.All) if (e.Alive && e.HasteTime > 0f) fast = true;
            ex.GiveDrumQuiet("점검", 45f);
            int hasted2 = ex.DrumBeat(motor.transform.position, 22f, 20f);
            Check("북이 울리면 둘레 일반 적이 빨라지고, 북을 잠재운 45초 동안은 걸리지 않는다", hasted >= 1 && fast && hasted2 == 0,
                  $"울림 {hasted}명 → 잠잠한 동안 {hasted2}명 ({ex.DrumQuietTime:0}초)");
            spawner.ClearAll();

            yield return RunIncident(ex, 0, 0, "북을 잠재워라 → 둘 다", "Merit15,Quiet", home, 3);
            yield return RunIncident(ex, 0, 1, "북을 잠재워라 → 첫 북은 울리고 둘째만", "Merit15", home, 3);
            yield return RunIncident(ex, 1, 1, "녹림의 배신자 → 가짜 패를 밟은 뒤 진짜", "Appraisal,Merit15", home, 3);
            yield return RunIncident(ex, 2, 0, "산채의 밥 짓는 연기 → 화로 둘", "Pill,Merit25", home, 3);

            director.Stop();
            spawner.ClearAll();
            director.ClearPickups();
            health.Invincible = inv0;
            health.ClearShield();
            director.UseMap(0);
            motor.Place(homePos, homeRot);
            director.Begin(flow.PlayedStage, false);
            yield return WaitGrounded(2f);
        }

        static int Opened(Exploration ex) { int n = 0; foreach (var s in ex.Sites) if (s.open) n++; return n; }
        static string SiteNames(Exploration ex) { var l = new List<string>(); foreach (var s in ex.Sites) if (s.open) l.Add(s.name); return string.Join("·", l); }
        static string IncNames(Exploration ex) { var l = new List<string>(); foreach (var s in ex.Picked) l.Add(s.name); return string.Join("·", l); }
    }
}
