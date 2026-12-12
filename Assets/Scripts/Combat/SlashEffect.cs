﻿using UnityEngine;

namespace Murim.Combat
{
    /// <summary>
    /// 베는 순간 칼이 지나간 자리에 남는 초승달 검기 (원형이면 고리).
    /// 칼이 지나가는 방향으로 한순간에 그어지며 펼쳐지고(앞쪽이 두툼하고 뒤끝은 바늘처럼 가늘다), 뒤끝부터 사라진다.
    /// 세 겹: 넓고 옅은 빛무리 · 문파 색 초승달 · 바깥 가장자리의 가늘고 하얀 날.
    /// 빛을 더하는 재질(FxGlow)로 그려 겹칠수록 밝다. 색은 정점 색에 담아 매 프레임 옅어진다.
    /// </summary>
    public class SlashEffect : MonoBehaviour
    {
        MeshFilter mf;
        Color[] baseCols, cols;
        float[] along;        // 정점마다 칼이 지나간 순서 (0 = 뒤끝, 1 = 앞끝)
        int[] layer;          // 0 빛무리, 1 초승달, 2 하얀 날
        Vector3 drift;
        float t, duration;
        bool ring;

        const float RevealPart = 0.3f;   // 수명의 앞 30% 동안 그어진다

        /// <param name="roll">앞 방향을 축으로 초승달을 기울이는 각 (도). 칼날이 비스듬히 지나가면 그 면에 맞춘다</param>
        /// <param name="sweep">칼끝이 지나간 방향 (월드). 이쪽으로 그어진다. 없으면 오른쪽으로</param>
        public static void Spawn(Vector3 center, Vector3 dir, float radius, float arcDeg, Color color, Material mat,
                                 float duration = 0.2f, float roll = 0f, Vector3 sweep = default, float thickness = 1f)
        {
            var go = new GameObject("Slash");
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) dir = Vector3.forward;
            var rot = Quaternion.LookRotation(dir.normalized) * Quaternion.Euler(0f, 0f, roll);
            go.transform.SetPositionAndRotation(center, rot);
            var s = go.AddComponent<SlashEffect>();
            s.mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = FxLib.Pair(FxLib.Trace, mat);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            s.duration = duration * 1.6f;
            s.ring = arcDeg >= 359f;
            float sign = 1f;
            if (sweep.sqrMagnitude > 1e-4f && Vector3.Dot(sweep, rot * Vector3.right) < 0f) sign = -1f;
            s.mf.sharedMesh = Build(radius, Mathf.Clamp(arcDeg, 5f, 360f), color, sign, thickness, out s.baseCols, out s.along, out s.layer);
            s.cols = new Color[s.baseCols.Length];
            // 초승달은 베는 쪽으로 조금 밀려 나가며 퍼진다
            s.drift = s.ring ? Vector3.zero : dir.normalized * radius * 0.12f;
            s.Apply(0f);
        }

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

        /// <summary>
        /// 날아가는 검기용 초승달 (정점 색, 앞끝·뒤끝이 같은 대칭형). 가운데가 원점에 오도록 반지름만큼 뒤로 옮겨 둔다.
        /// </summary>
        public static Mesh CrescentMesh(float radius, float arcDeg, Color color)
        {
            var m = Build(radius, arcDeg, color, 0f, 1.2f, out _, out _, out _);
            var v = m.vertices;
            for (int i = 0; i < v.Length; i++) v[i].z -= radius;
            m.vertices = v;
            m.RecalculateBounds();
            return m;
        }

        /// <summary>날아가는 검기·초승달에 입힐 재질 (빛줄기 그림)</summary>
        public static Material TracedMaterial(Material glow) => FxLib.Get(FxLib.Trace, glow);

        static Color Vivid(Color c)
        {
            float mx = Mathf.Max(c.r, Mathf.Max(c.g, c.b, 1e-3f));
            return new Color(Mathf.Pow(c.r / mx, 1.5f), Mathf.Pow(c.g / mx, 1.5f), Mathf.Pow(c.b / mx, 1.5f), c.a);
        }

        /// <param name="sign">+1 = 왼쪽에서 오른쪽(+X)으로 그어짐, -1 = 반대, 0 = 좌우 대칭 (날아가는 검기)</param>
        /// <remarks>
        /// 빛줄기 그림(FxLib.Trace)을 활 모양 띠에 입힌다: 그림 가로 = 칼이 지나간 순서(뒤끝 → 앞끝, 밝은 머리가 앞쪽 2/3),
        /// 세로 = 띠 너비(가운데 하얀 심 + 부드러운 빛무리). 세 겹: 넓고 옅은 빛무리 · 문파 색 몸통 · 바깥 가장자리의 하얀 날.
        /// </remarks>
        static Mesh Build(float radius, float arcDeg, Color color, float sign, float thickness,
                          out Color[] colsOut, out float[] alongOut, out int[] layerOut)
        {
            bool ring = arcDeg >= 359f;
            int seg = Mathf.Max(12, Mathf.CeilToInt(arcDeg / 3f));
            int per = seg + 1;
            const int K = 6;   // 한 줄에 정점 6개: 빛무리 안·바깥, 몸통 안·바깥, 날 안·바깥
            var verts = new Vector3[per * K];
            var uvs = new Vector2[verts.Length];
            var cols = new Color[verts.Length];
            var al = new float[verts.Length];
            var ly = new int[verts.Length];
            var tris = new int[seg * 3 * 6];
            float start = -arcDeg * 0.5f;
            Color vivid = Vivid(color);
            Color hot = Color.Lerp(vivid, Color.white, 0.45f);
            float a0 = Mathf.Clamp01(color.a);
            for (int i = 0; i <= seg; i++)
            {
                float u = (float)i / seg;
                float a = (start + arcDeg * u) * Mathf.Deg2Rad;
                Vector3 d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                // 칼이 지나간 순서 (0 = 뒤끝 → 1 = 앞끝)
                float w = sign > 0f ? u : sign < 0f ? 1f - u : 0.5f;
                // 그림 가로 자리: 뒤끝(0.04) → 밝은 머리(0.68) → 앞끝(0.97). 대칭형은 가운데가 머리
                float tx = ring ? 0.68f : sign == 0f ? 0.68f - 0.62f * Mathf.Abs(2f * u - 1f) : Mathf.Lerp(0.04f, 0.97f, w);
                // 두께: 앞쪽이 두툼하고 뒤끝은 가늘게
                float body = ring ? 1f
                    : sign == 0f ? Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * u)), 0.7f)
                    : Mathf.Lerp(0.25f, 1f, Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * Mathf.Pow(w, 1.5f))), 0.8f));
                float thick = radius * (ring ? 0.16f : 0.26f) * body * thickness;
                float R = radius;
                float edgeW = Mathf.Max(0.03f, thick * 0.35f);
                int b = i * K;
                // 빛무리 (넓게) · 몸통 · 하얀 날 — 그림 세로 0.3~0.7 (심이 가운데)
                verts[b + 0] = d * (R - thick * 2.6f); verts[b + 1] = d * (R + thick * 0.9f);
                verts[b + 2] = d * (R - thick * 1.25f); verts[b + 3] = d * (R + thick * 0.25f);
                verts[b + 4] = d * (R - edgeW); verts[b + 5] = d * (R + edgeW);
                for (int k = 0; k < K; k++)
                {
                    float vh = k < 2 ? 0.2f : k < 4 ? 0.11f : 0.08f;   // 빛무리는 그림 세로 0.3~0.7, 몸통·날은 심 둘레만 (꽉 차 보이게)
                    uvs[b + k] = new Vector2(tx, (k & 1) == 0 ? 0.5f - vh : 0.5f + vh);
                    al[b + k] = ring ? u : w;
                    ly[b + k] = k / 2;
                }
                float tail = ring ? 1f : sign == 0f ? 1f : Mathf.Lerp(0.35f, 1f, w);   // 뒤끝은 옅게
                cols[b + 0] = cols[b + 1] = new Color(vivid.r, vivid.g, vivid.b, 0.55f * a0 * tail);
                cols[b + 2] = cols[b + 3] = new Color(hot.r, hot.g, hot.b, 1f * a0 * tail);
                cols[b + 4] = cols[b + 5] = new Color(1f, 1f, 1f, Mathf.Min(1f, 0.9f * a0 + 0.2f) * tail);
                if (i < seg)
                {
                    int q = i * 18, n = b + K;
                    for (int k = 0; k < 3; k++)
                    {
                        int v0 = b + k * 2, v1 = v0 + 1, o = q + k * 6;
                        tris[o] = v0; tris[o + 1] = v1; tris[o + 2] = v1 + K;
                        tris[o + 3] = v0; tris[o + 4] = v1 + K; tris[o + 5] = v0 + K;
                    }
                }
            }
            colsOut = cols;
            alongOut = al;
            layerOut = ly;
            var m = new Mesh { name = "Slash", vertices = verts, uv = uvs, colors = cols, triangles = tris };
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
            transform.localScale = Vector3.one * Mathf.Lerp(0.9f, 1.06f, grow);
            if (x > 0f) transform.position += drift * (Time.deltaTime / duration);
            // 그어지는 앞머리: 처음엔 빠르게, 끝에서 느리게
            float r = Mathf.Clamp01(x / RevealPart);
            float front = 1f - (1f - r) * (1f - r) * (1f - r);
            for (int i = 0; i < baseCols.Length; i++)
            {
                float w = along[i];
                // 아직 칼이 닿지 않은 곳은 보이지 않는다 (앞머리는 부드럽게)
                float reveal = ring ? 1f : Mathf.Clamp01((front * 1.08f - w) * 14f);
                // 뒤끝부터 사라진다: 뒤끝은 수명 30%부터, 앞끝은 55%부터 꺼지기 시작
                float fadeStart = ring ? 0.35f : 0.3f + 0.25f * w;
                float fade = Mathf.Clamp01(1f - (x - fadeStart) / (1f - fadeStart));
                fade *= fade;
                float lay = layer[i] == 2 ? Mathf.Clamp01(1f - x * 1.5f) : layer[i] == 1 ? 1f : Mathf.Clamp01(1.2f - x);
                var c = baseCols[i];
                c.a *= reveal * fade * lay;
                cols[i] = c;
            }
            mf.sharedMesh.colors = cols;
        }
    }
}
