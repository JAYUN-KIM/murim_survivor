using UnityEngine;

namespace Murim.Combat
{
    /// <summary>
    /// 타격감 한곳 모음: 맞는 순간 멈춤(히트스톱), 화면 흔들림, 불똥, 효과음.
    /// 씬에 따로 놓지 않아도 처음 부를 때 스스로 생긴다. 효과음은 외부 파일 없이 코드로 합성한다.
    /// </summary>
    public class HitFeel : MonoBehaviour
    {
        static HitFeel inst;
        public static bool Enabled = true;
        /// <summary>효과음. 사용자 요청으로 꺼 둠 (2026-12-09, 나중에 제대로 넣는다)</summary>
        public static bool Sound = false;

        // 멈춤
        static float stopRemain, stopGap;
        static float slowRemain, slowScale = 1f;   // 마무리 베기 순간의 느린 화면
        static float punch;                         // 카메라가 앞으로 훅 들어갔다 빠지는 양
        static float swingRoll;                     // 칼이 지나가는 쪽으로 카메라가 살짝 기우는 각 (도)
        static Vector3 swingKick;                   // 칼이 지나가는 쪽으로 카메라가 살짝 끌려가는 양
        /// <summary>휘두를 때마다 카메라를 움직인 횟수 (자동 점검용)</summary>
        public static int SwingCamCount { get; private set; }
        public static int SlowCount { get; private set; }
        static bool stopping;
        const float StopScale = 0.03f;
        /// <summary>지금까지 멈춘 횟수 (자동 점검용)</summary>
        public static int StopCount { get; private set; }
        public static int SparkCount { get; private set; }

        // 흔들림
        static float trauma;
        static Vector3 kick;     // 맞은 방향으로 툭 밀리는 카메라
        static float seed;

        // 불똥
        ParticleSystem sparks;
        int burstsThisFrame;
        static Material sparkMat;

        // 소리
        AudioSource[] voices;
        int nextVoice;
        AudioClip[] swish, hit, heavy, kill;
        float lastHitSound;

        public static HitFeel I
        {
            get
            {
                if (inst == null)
                {
                    var go = new GameObject("HitFeel");
                    inst = go.AddComponent<HitFeel>();
                }
                return inst;
            }
        }

        /// <summary>불똥에 쓸 재질 (가산 반투명, 정점 색). 전투 쪽이 넘겨준다</summary>
        public static void SetMaterial(Material m) { if (m != null) sparkMat = m; }

        void Awake()
        {
            inst = this;
            seed = Random.value * 100f;
            BuildSparks();
            BuildAudio();
        }

        void OnDestroy()
        {
            if (inst == this)
            {
                inst = null;
                if ((stopping || slowRemain > 0f) && Time.timeScale > 0f) Time.timeScale = 1f;
                stopping = false;
                slowRemain = 0f;
                punch = 0f;
                swingRoll = 0f;
                swingKick = Vector3.zero;
                trauma = 0f;
                kick = Vector3.zero;
            }
        }

        // ------------------------------------------------------------------ 바깥에서 부르는 것
        /// <summary>
        /// 칼이 적에게 닿았다. weight 0.4(가벼운 1타)~1(마무리)~1.5(종남 마무리). hits = 이번에 맞은 적 수.
        /// </summary>
        public static void Impact(Vector3 dir, float weight, int hits)
        {
            if (!Enabled || hits <= 0) return;
            var h = I;
            float w = Mathf.Clamp(weight, 0.2f, 2f);
            // 멈춤: 가벼우면 짧게, 무거울수록·많이 맞을수록 길게 (너무 길면 답답하다)
            float stop = 0.045f + 0.06f * w + 0.006f * Mathf.Min(hits - 1, 5);
            HitStop(Mathf.Min(stop, 0.16f));
            Shake(0.16f + 0.22f * w, dir * (0.05f + 0.07f * w));
            h.PlayHit(w);
        }

        /// <summary>적 한 명이 맞은 자리에서 불똥. dir = 칼이 지나가는 방향</summary>
        public static void Spark(Vector3 at, Vector3 dir, Color color, float weight, bool killed)
        {
            if (!Enabled) return;
            var h = I;
            if (h.burstsThisFrame >= 10) return;
            h.burstsThisFrame++;
            SparkCount++;
            h.EmitSparks(at, dir, color, weight, killed);
        }

        public static void Kill()
        {
            if (!Enabled) return;
            Shake(0.12f, Vector3.zero);
            I.Play(I.kill, 0.55f, Random.Range(0.92f, 1.08f));
        }

        public static void Swish(float weight)
        {
            if (!Enabled) return;
            var h = I;
            float pitch = Mathf.Lerp(1.25f, 0.78f, Mathf.InverseLerp(0.4f, 1.5f, weight)) * Random.Range(0.94f, 1.06f);
            h.Play(h.swish, Mathf.Lerp(0.28f, 0.45f, weight * 0.66f), pitch);
        }

        /// <summary>마무리 연출: 멈춤이 풀린 뒤 seconds(실제 시간) 동안 scale 배속으로 느리게, 카메라는 앞으로 훅</summary>
        public static void Finisher(float seconds, float scale, float camPunch)
        {
            if (!Enabled) return;
            if (Time.timeScale <= 0f && !stopping) return;
            _ = I;
            slowRemain = Mathf.Max(slowRemain, seconds);
            slowScale = scale;
            punch = Mathf.Max(punch, camPunch);
            SlowCount++;
            if (!stopping) Time.timeScale = scale;
        }

        /// <summary>
        /// 칼을 휘두르는 순간 (맞지 않아도): 칼끝이 지나가는 쪽으로 카메라가 살짝 끌려가며 기울고, 앞으로 조금 들어간다.
        /// sweep = 칼끝 속도(월드), weight = 이번 타의 무게 (0.4 가벼운 1타 ~ 1.5 종남 마무리)
        /// </summary>
        public static void SwingCamera(Vector3 sweep, float weight)
        {
            if (!Enabled) return;
            _ = I;
            var cam = Camera.main;
            if (cam == null || sweep.sqrMagnitude < 1e-4f) return;
            float w = Mathf.Clamp(weight, 0.3f, 1.6f);
            Vector3 d = sweep.normalized;
            // 화면 위에서 칼이 지나가는 방향 (가로·세로)
            float sx = Vector3.Dot(d, cam.transform.right), sy = Vector3.Dot(d, cam.transform.up);
            swingKick += (cam.transform.right * sx + cam.transform.up * sy * 0.6f) * 0.045f * w;
            swingRoll = Mathf.Clamp(swingRoll - sx * 1.6f * w, -3f, 3f);   // 오른쪽으로 베면 화면이 시계 방향으로 살짝
            punch = Mathf.Max(punch, 0.05f + 0.07f * w);
            SwingCamCount++;
        }

        /// <summary>카메라만 앞으로 훅 (느린 화면 없이)</summary>
        public static void CameraPunch(float amount)
        {
            if (!Enabled) return;
            _ = I;
            punch = Mathf.Max(punch, amount);
        }

        public static void HitStop(float seconds)
        {
            if (!Enabled) return;
            if (Time.timeScale <= 0f && !stopping) return; // 일시정지·무공 선택 중엔 건드리지 않는다
            if (!stopping && stopGap > 0f && seconds < 0.075f) return;  // 연달아 너무 자주 멈추지 않게 (무거운 타격은 예외)
            I.enabled = true;
            stopRemain = Mathf.Max(stopRemain, seconds);
            stopping = true;
            Time.timeScale = StopScale;
            StopCount++;
        }

        public static void Shake(float amount, Vector3 push)
        {
            if (!Enabled) return;
            _ = I;
            trauma = Mathf.Min(1f, trauma + amount);
            kick += push;
        }

        /// <summary>카메라가 자리 잡은 뒤 더할 흔들림 (ThirdPersonCamera가 부른다)</summary>
        public static void ApplyCamera(Transform cam)
        {
            if (inst == null) return;
            float t = Time.unscaledTime * 38f;
            float a = trauma * trauma;
            if (a > 0.0001f)
            {
                Vector3 off = new Vector3(Mathf.PerlinNoise(seed, t) - 0.5f, Mathf.PerlinNoise(seed + 7f, t) - 0.5f, 0f) * 0.32f * a;
                cam.position += cam.rotation * off + kick;
                float roll = (Mathf.PerlinNoise(seed + 13f, t) - 0.5f) * 5f * a;
                float pitch = (Mathf.PerlinNoise(seed + 21f, t) - 0.5f) * 2.5f * a;
                cam.rotation *= Quaternion.Euler(pitch, 0f, roll);
            }
            else if (kick.sqrMagnitude > 1e-6f) cam.position += kick;
            if (punch > 0.001f) cam.position += cam.forward * punch;
            if (swingKick.sqrMagnitude > 1e-7f) cam.position += swingKick;
            if (Mathf.Abs(swingRoll) > 0.01f) cam.rotation *= Quaternion.Euler(0f, 0f, swingRoll);
        }

        // ------------------------------------------------------------------ 매 프레임
        void Update()
        {
            float udt = Time.unscaledDeltaTime;
            burstsThisFrame = 0;
            if (stopping)
            {
                stopRemain -= udt;
                if (stopRemain <= 0f)
                {
                    stopping = false;
                    stopRemain = 0f;
                    stopGap = 0.06f;
                    if (Time.timeScale > 0f) Time.timeScale = slowRemain > 0f ? slowScale : 1f;
                }
            }
            else
            {
                stopGap = Mathf.Max(0f, stopGap - udt);
                if (slowRemain > 0f)
                {
                    slowRemain -= udt;
                    if (Time.timeScale > 0f)
                        Time.timeScale = slowRemain > 0f ? Mathf.Lerp(1f, slowScale, Mathf.Clamp01(slowRemain / 0.06f)) : 1f; // 끝은 부드럽게 원래 속도로
                }
            }
            punch = Mathf.MoveTowards(punch, 0f, udt * 2.2f);
            trauma = Mathf.Max(0f, trauma - udt * 2.6f);
            kick = Vector3.Lerp(kick, Vector3.zero, 1f - Mathf.Exp(-18f * udt));
            // 휘두름 카메라는 멈춤(히트스톱) 동안엔 그대로 있다가 풀리면 부드럽게 돌아온다
            float sdt = stopping ? 0f : udt;
            swingKick = Vector3.Lerp(swingKick, Vector3.zero, 1f - Mathf.Exp(-11f * sdt));
            swingRoll = Mathf.Lerp(swingRoll, 0f, 1f - Mathf.Exp(-9f * sdt));
        }

        // ------------------------------------------------------------------ 불똥
        void BuildSparks()
        {
            var go = new GameObject("Sparks");
            go.transform.SetParent(transform, false);
            sparks = go.AddComponent<ParticleSystem>();
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = sparks.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 600;
            main.startLifetime = 0.25f;
            main.gravityModifier = 1.2f;
            main.useUnscaledTime = false; // 멈춤 동안 불똥도 같이 멈췄다가 터진다
            var em = sparks.emission;
            em.enabled = false;
            var shape = sparks.shape;
            shape.enabled = false;
            var col = sparks.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.4f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var size = sparks.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.045f;
            r.lengthScale = 1.2f;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sharedMaterial = SparkMaterial();
        }

        Material ownMat;
        /// <summary>둥글고 가장자리가 흐린 점 (네모난 불똥이 보이지 않게)</summary>
        Material SparkMaterial()
        {
            if (ownMat != null) return ownMat;
            var sh = sparkMat != null ? sparkMat.shader : Shader.Find("Sprites/Default");
            if (sh == null) return sparkMat;
            const int S = 64;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "SoftDot" };
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = (x + 0.5f) / S * 2f - 1f, dy = (y + 0.5f) / S * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * (3f - 2f * a); // 가운데가 진하고 바깥으로 부드럽게
                    px[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px);
            tex.Apply();
            ownMat = new Material(sh) { name = "SparkSoft", mainTexture = tex };
            return ownMat;
        }

        void EmitSparks(Vector3 at, Vector3 dir, Color color, float weight, bool killed)
        {
            if (sparks == null) return;
            var pr = sparks.GetComponent<ParticleSystemRenderer>();
            if (pr.sharedMaterial == null || pr.sharedMaterial.mainTexture == null) pr.sharedMaterial = SparkMaterial();
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) dir = Vector3.forward;
            dir.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            int n = Mathf.RoundToInt((killed ? 22 : 12) * Mathf.Clamp(weight, 0.5f, 1.6f));
            var ep = new ParticleSystem.EmitParams();
            Color hot = Color.Lerp(Color.white, color, 0.35f);
            for (int i = 0; i < n; i++)
            {
                // 칼이 지나가는 방향으로 부채꼴로 튄다 + 조금 위로
                Vector3 v = dir * Random.Range(5f, 15f) + side * Random.Range(-6f, 6f) + Vector3.up * Random.Range(1f, 6f);
                ep.position = at + Random.insideUnitSphere * 0.12f;
                ep.velocity = v * Mathf.Lerp(0.8f, 1.25f, weight * 0.6f);
                ep.startLifetime = Random.Range(0.12f, 0.3f);
                ep.startSize = Random.Range(0.035f, 0.075f) * (killed ? 1.3f : 1f);
                ep.startColor = i % 3 == 0 ? (Color32)color : (Color32)hot;
                sparks.Emit(ep, 1);
            }
            // 맞는 자리의 섬광: 십자로 번쩍이는 별 + 문파 색 빛무리 + 칼이 지나간 방향의 가로 섬광 (Kenney 파티클 그림)
            float wk = Mathf.Clamp(weight, 0.6f, 1.5f);
            Color glow = color; glow.a = 0.8f;
            FxLib.Flash(FxLib.Light, at, (killed ? 1.9f : 1.3f) * wk, glow, 0.16f, 1.3f, 0f, default, sparkMat);
            FxLib.Flash(FxLib.Star, at, (killed ? 2.1f : 1.4f) * wk, new Color(1f, 1f, 1f, 0.95f), 0.12f, 1.25f, 0f, default, sparkMat);
            FxLib.Flash(FxLib.Flare, at, (killed ? 3.2f : 2.2f) * wk, Color.Lerp(color, Color.white, 0.6f), 0.1f, 1.5f, 0f, default, sparkMat);
            if (killed)
            {
                Color ring = color; ring.a = 0.7f;
                FxLib.Flash(FxLib.Circle, at, 1.6f, ring, 0.28f, 2.2f, 0f, default, sparkMat);
            }
        }

        // ------------------------------------------------------------------ 효과음 (합성)
        void BuildAudio()
        {
            voices = new AudioSource[10];
            for (int i = 0; i < voices.Length; i++)
            {
                var s = gameObject.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                voices[i] = s;
            }
            if (FindAnyObjectByType<AudioListener>() == null)
            {
                var cam = Camera.main;
                (cam != null ? cam.gameObject : gameObject).AddComponent<AudioListener>();
            }
            var rng = new System.Random(7);
            swish = new[] { MakeSwish(rng, 0.2f, 900f, 3800f), MakeSwish(rng, 0.22f, 700f, 3000f), MakeSwish(rng, 0.18f, 1100f, 4500f) };
            hit = new[] { MakeHit(rng, 0.16f, 140f, 2300f, 0.55f), MakeHit(rng, 0.15f, 160f, 2700f, 0.5f), MakeHit(rng, 0.17f, 125f, 1900f, 0.6f) };
            heavy = new[] { MakeHit(rng, 0.3f, 80f, 1300f, 0.9f), MakeHit(rng, 0.32f, 70f, 1100f, 1f) };
            kill = new[] { MakeKill(rng) };
        }

        void Play(AudioClip[] set, float vol, float pitch)
        {
            if (!Sound || set == null || set.Length == 0) return;
            var s = voices[nextVoice];
            nextVoice = (nextVoice + 1) % voices.Length;
            s.pitch = pitch;
            s.PlayOneShot(set[Random.Range(0, set.Length)], vol);
        }

        void PlayHit(float w)
        {
            if (Time.unscaledTime - lastHitSound < 0.035f) return;
            lastHitSound = Time.unscaledTime;
            if (w >= 0.95f) Play(heavy, 0.75f, Random.Range(0.92f, 1.05f) / Mathf.Lerp(1f, 1.2f, Mathf.InverseLerp(1f, 1.5f, w)));
            Play(hit, Mathf.Lerp(0.45f, 0.7f, Mathf.Clamp01(w)), Random.Range(0.93f, 1.08f));
        }

        const int Rate = 44100;

        /// <summary>칼바람: 걸러 낸 잡음이 휙 올라갔다 빠진다</summary>
        static AudioClip MakeSwish(System.Random rng, float len, float f0, float f1)
        {
            int n = (int)(Rate * len);
            var d = new float[n];
            float lp = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                float cut = Mathf.Lerp(f0, f1, Mathf.Sin(t * Mathf.PI)); // 가운데서 가장 밝다
                float a = 1f - Mathf.Exp(-2f * Mathf.PI * cut / Rate);
                float x = (float)(rng.NextDouble() * 2 - 1);
                lp += a * (x - lp);
                lp2 += a * (lp - lp2);
                float band = lp - lp2 * 0.7f;
                float env = Mathf.Pow(Mathf.Sin(Mathf.Pow(t, 0.7f) * Mathf.PI), 2f);
                d[i] = band * env * 1.6f;
            }
            return Clip("swish", d);
        }

        /// <summary>베임: 둔탁한 몸통 울림 + 짧은 쇳소리 + 찢기는 잡음</summary>
        static AudioClip MakeHit(System.Random rng, float len, float thump, float ring, float body)
        {
            int n = (int)(Rate * len);
            var d = new float[n];
            float lp = 0f, phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float s = (float)i / Rate;
                float f = thump * (1f + 1.5f * Mathf.Exp(-s * 40f)); // 높게 시작해 떨어지는 쿵
                phase += 2f * Mathf.PI * f / Rate;
                float th = Mathf.Sin(phase) * Mathf.Exp(-s * 22f) * body;
                float x = (float)(rng.NextDouble() * 2 - 1);
                lp += 0.35f * (x - lp);
                float crack = (x - lp) * Mathf.Exp(-s * 70f) * 0.9f;      // 찢기는 소리 (높은 잡음)
                float tear = lp * Mathf.Exp(-s * 28f) * 0.6f;               // 살을 가르는 거친 소리
                float metal = (Mathf.Sin(2f * Mathf.PI * ring * s) + 0.6f * Mathf.Sin(2f * Mathf.PI * ring * 1.47f * s)
                               + 0.4f * Mathf.Sin(2f * Mathf.PI * ring * 2.13f * s)) * Mathf.Exp(-s * 30f) * 0.18f;
                float attack = Mathf.Clamp01(s * 900f);
                d[i] = (th + crack + tear + metal) * attack;
            }
            return Clip("hit", d);
        }

        static AudioClip MakeKill(System.Random rng)
        {
            int n = (int)(Rate * 0.35f);
            var d = new float[n];
            float lp = 0f, phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float s = (float)i / Rate;
                phase += 2f * Mathf.PI * (60f + 90f * Mathf.Exp(-s * 18f)) / Rate;
                float x = (float)(rng.NextDouble() * 2 - 1);
                lp += 0.08f * (x - lp);
                d[i] = (Mathf.Sin(phase) * Mathf.Exp(-s * 9f) * 0.9f + lp * 2.5f * Mathf.Exp(-s * 12f)) * Mathf.Clamp01(s * 600f);
            }
            return Clip("kill", d);
        }

        static AudioClip Clip(string name, float[] d)
        {
            float peak = 0.0001f;
            foreach (var v in d) peak = Mathf.Max(peak, Mathf.Abs(v));
            float g = 0.9f / peak;
            for (int i = 0; i < d.Length; i++) d[i] *= g;
            var c = AudioClip.Create(name, d.Length, 1, Rate, false);
            c.SetData(d, 0);
            return c;
        }
    }
}
