using UnityEngine;

namespace Murim.Combat
{
    /// <summary>
    /// 베는 순간 퍼지는 초승달 검기 (원형이면 고리). 메시를 즉석에서 만들고 짧은 시간 동안 퍼지며 사라진다.
    /// 두 겹: 가운데가 두툼하고 양 끝이 뾰족한 문파 색 초승달 + 바깥 가장자리를 따라 하얗게 달아오른 날.
    /// 빛을 더하는 재질(FxGlow)로 그려 겹칠수록 밝다. 색은 정점 색에 담아 매 프레임 옅어진다.
    /// </summary>
    public class SlashEffect : MonoBehaviour
    {
        MeshFilter mf;
        Color color;
        Color[] baseCols, cols;
        Vector3 drift;
        float t, duration;

        /// <summary>칼끝이 sweep 방향으로 지나갈 때, 앞(fwd)을 축으로 칼날 면이 수평에서 기운 각 (-80~80도)</summary>
        public static float RollFor(Vector3 fwd, Vector3 sweep)
        {
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f || sweep.sqrMagnitude < 1e-4f) return 0f;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 s = sweep - fwd * Vector3.Dot(sweep, fwd);
            if (s.sqrMagnitude < 1e-4f) return 0f;
            float a = Mathf.Atan2(Vector3.Dot(s, Vector3.up), Vector3.Dot(s, right)) * Mathf.Rad2Deg;
            if (a > 90f) a -= 180f; else if (a < -90f) a += 180f;   // 초승달은 좌우 대칭이라 반 바퀴 돌려도 같다
            return Mathf.Clamp(a, -80f, 80f);
        }

        /// <param name="roll">앞 방향을 축으로 초승달을 기울이는 각 (도). 칼날이 비스듬히 지나가면 그 면에 맞춘다</param>
        public static void Spawn(Vector3 center, Vector3 dir, float radius, float arcDeg, Color color, Material mat, float duration = 0.2f, float roll = 0f)
        {
            var go = new GameObject("Slash");
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) dir = Vector3.forward;
            go.transform.SetPositionAndRotation(center, Quaternion.LookRotation(dir.normalized) * Quaternion.Euler(0f, 0f, roll));
            var s = go.AddComponent<SlashEffect>();
            s.mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            s.color = color;
            s.duration = duration * 1.25f;
            bool ring = arcDeg >= 359f;
            s.mf.sharedMesh = BuildArc(radius, Mathf.Clamp(arcDeg, 5f, 360f), color, out s.baseCols);
            s.cols = new Color[s.baseCols.Length];
            // 초승달은 베는 쪽으로 조금 밀려 나가며 퍼진다
            s.drift = ring ? Vector3.zero : dir.normalized * radius * 0.18f;
            s.Apply(0f);
        }

        static Mesh BuildArc(float radius, float arcDeg, Color color, out Color[] colsOut)
        {
            bool ring = arcDeg >= 359f;
            int seg = Mathf.Max(8, Mathf.CeilToInt(arcDeg / 5f));
            int per = seg + 1;
            // 두 겹: 문파 색 초승달(안쪽 v0 → 바깥 v1), 하얀 날(v2 → v3, 바깥 가장자리)
            var verts = new Vector3[per * 4];
            var cols = new Color[verts.Length];
            var tris = new int[seg * 12];
            float start = -arcDeg * 0.5f;
            float mx = Mathf.Max(color.r, Mathf.Max(color.g, color.b, 1e-3f));
            color = new Color(Mathf.Pow(color.r / mx, 1.6f), Mathf.Pow(color.g / mx, 1.6f), Mathf.Pow(color.b / mx, 1.6f), color.a);   // 진하게
            Color hot = Color.Lerp(color, Color.white, 0.25f);
            for (int i = 0; i <= seg; i++)
            {
                float u = (float)i / seg;
                float a = (start + arcDeg * u) * Mathf.Deg2Rad;
                Vector3 d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                // 가운데가 두툼하고 양 끝이 뾰족한 초승달 (고리는 고르게)
                float body = ring ? 1f : Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * u)), 0.8f); // sin(π)는 아주 작은 음수 → 음수의 0.8제곱은 NaN이라 0으로 막는다
                float thick = radius * (ring ? 0.28f : 0.42f) * body;
                float outer = radius * (ring ? 1f : 0.96f + 0.04f * body);
                verts[i * 4] = d * (outer - thick);
                verts[i * 4 + 1] = d * outer;
                verts[i * 4 + 2] = d * (outer - Mathf.Max(0.02f, thick * 0.22f));
                verts[i * 4 + 3] = d * (outer + radius * 0.015f);
                float edge = ring ? 1f : Mathf.Clamp01(body * 1.3f);
                cols[i * 4] = new Color(color.r, color.g, color.b, 0f);
                cols[i * 4 + 1] = new Color(hot.r, hot.g, hot.b, 0.9f * edge);
                cols[i * 4 + 2] = new Color(hot.r, hot.g, hot.b, 0f);
                cols[i * 4 + 3] = new Color(1f, 1f, 1f, edge);
                if (i < seg)
                {
                    int k = i * 12;
                    for (int layer = 0; layer < 2; layer++)
                    {
                        int v = i * 4 + layer * 2, n = v + 4, q = k + layer * 6;
                        tris[q] = v; tris[q + 1] = v + 1; tris[q + 2] = n + 1;
                        tris[q + 3] = v; tris[q + 4] = n + 1; tris[q + 5] = n;
                    }
                }
            }
            colsOut = cols;
            var m = new Mesh { vertices = verts, colors = cols, triangles = tris };
            m.RecalculateBounds();
            return m;
        }

        void Update()
        {
            t += Time.deltaTime / duration;
            if (t >= 1f)
            {
                Destroy(mf.sharedMesh);
                Destroy(gameObject);
                return;
            }
            Apply(t);
        }

        void Apply(float x)
        {
            float grow = 1f - (1f - x) * (1f - x);
            transform.localScale = Vector3.one * Mathf.Lerp(0.82f, 1.1f, grow);
            if (x > 0f) transform.position += drift * (Time.deltaTime / duration);
            // 하얀 날은 먼저 꺼지고, 문파 색 빛무리는 조금 더 남는다
            float aGlow = color.a * (1f - x * x);
            float aCore = Mathf.Clamp01(1f - x * 1.8f);
            for (int i = 0; i < baseCols.Length; i++)
            {
                var c = baseCols[i];
                c.a *= (i % 4) < 2 ? aGlow : aCore;
                cols[i] = c;
            }
            mf.sharedMesh.colors = cols;
        }
    }
}
