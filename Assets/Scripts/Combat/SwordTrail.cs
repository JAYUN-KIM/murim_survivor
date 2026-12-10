using System.Collections.Generic;
using UnityEngine;

namespace Murim.Combat
{
    /// <summary>
    /// 검 궤적: 칼날 밑동(BladeBase)과 끝(BladeTip)이 지나간 자리를 이어 띠 모양 잔상을 그린다.
    /// 칼이 빠르게 움직일 때만 생기고, 짧은 시간 뒤 끝부터 사라진다. 프레임 사이는 곡선으로 메워 매끄럽게.
    /// 표시(BladeBase/BladeTip)는 Blender make_characters.py가 오른손 뼈에 붙여 내보낸다.
    /// </summary>
    public class SwordTrail : MonoBehaviour
    {
        public PlayerCombat combat;
        public Material material;
        [Tooltip("잔상이 남아 있는 시간 (초)")] public float life = 0.2f;
        [Tooltip("칼끝이 이 속도(m/s)보다 빠를 때만 그린다")] public float minTipSpeed = 3.5f;
        [Tooltip("프레임 사이를 몇 조각으로 메울지")] public int subdivide = 4;

        struct Sample { public Vector3 a, b; public float t; }
        readonly List<Sample> raw = new List<Sample>();
        readonly List<Sample> smooth = new List<Sample>();
        Transform bladeBase, bladeTip;
        Mesh mesh;
        GameObject holder;
        MaterialPropertyBlock block;
        Vector3 lastTip;
        bool hasLast, wasEmitting;
        Vector3[] verts = new Vector3[0];
        Color[] cols = new Color[0];
        int[] tris = new int[0];
        public Color color = new Color(0.75f, 0.9f, 1f, 1f);

        /// <summary>지금 궤적을 그리고 있나 (자동 점검용)</summary>
        public bool Drawing => smooth.Count > 1;
        /// <summary>궤적을 이루는 점 수 (자동 점검용: 길게 그려졌을 때 화면을 찍는다)</summary>
        public int SampleCount => raw.Count;
        public bool Ready => bladeTip != null;

        void Start()
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "BladeBase") bladeBase = t;
                else if (t.name == "BladeTip") bladeTip = t;
            }
            if (bladeBase == null || bladeTip == null) { enabled = false; return; }
            holder = new GameObject("SwordTrailMesh");
            mesh = new Mesh { name = "SwordTrail" };
            mesh.MarkDynamic();
            holder.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = holder.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material != null ? material : new Material(Shader.Find("Sprites/Default"));
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        void OnDestroy()
        {
            if (holder != null) Destroy(holder);
        }

        void LateUpdate()
        {
            float now = Time.time;
            float dt = Time.deltaTime;
            Vector3 a = bladeBase.position, b = bladeTip.position;
            // 밑동은 칼날 중간쯤부터: 손 가까이는 궤적을 그리지 않는다
            a = Vector3.Lerp(a, b, 0.25f);
            float tipSpeed = hasLast && dt > 1e-5f ? (b - lastTip).magnitude / dt : 0f;
            lastTip = b;
            hasLast = true;
            bool swinging = combat == null || combat.IsSwinging;
            bool emit = swinging && tipSpeed > minTipSpeed;
            if (dt > 0f && emit) raw.Add(new Sample { a = a, b = b, t = now });
            else if (dt > 0f && wasEmitting) raw.Add(new Sample { a = a, b = b, t = now - life * 0.5f }); // 끊길 때 끝을 한 번 이어 준다
            if (dt > 0f) wasEmitting = emit;
            while (raw.Count > 0 && now - raw[0].t > life) raw.RemoveAt(0);
            if (raw.Count > 24) raw.RemoveRange(0, raw.Count - 24);
            Build(now);
        }

        static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        void Build(float now)
        {
            smooth.Clear();
            int n = raw.Count;
            for (int i = 0; i < n - 1; i++)
            {
                var p0 = raw[Mathf.Max(0, i - 1)]; var p1 = raw[i]; var p2 = raw[i + 1]; var p3 = raw[Mathf.Min(n - 1, i + 2)];
                for (int k = 0; k < subdivide; k++)
                {
                    float u = (float)k / subdivide;
                    smooth.Add(new Sample
                    {
                        a = CatmullRom(p0.a, p1.a, p2.a, p3.a, u),
                        b = CatmullRom(p0.b, p1.b, p2.b, p3.b, u),
                        t = Mathf.Lerp(p1.t, p2.t, u),
                    });
                }
            }
            if (n > 0) smooth.Add(raw[n - 1]);
            mesh.Clear();
            if (smooth.Count < 2) return;
            int m = smooth.Count;
            if (verts.Length != m * 2) { verts = new Vector3[m * 2]; cols = new Color[m * 2]; }
            if (tris.Length != (m - 1) * 6) tris = new int[(m - 1) * 6];
            for (int i = 0; i < m; i++)
            {
                var s = smooth[i];
                float age = Mathf.Clamp01((now - s.t) / life);
                float fade = (1f - age) * (1f - age);
                verts[i * 2] = s.a;
                verts[i * 2 + 1] = s.b;
                // 칼끝 쪽은 하얗게 밝고 진하게, 안쪽은 문파 색으로 옅게
                cols[i * 2] = new Color(color.r, color.g, color.b, 0.12f * fade);
                cols[i * 2 + 1] = new Color(Mathf.Lerp(color.r, 1f, 0.6f), Mathf.Lerp(color.g, 1f, 0.6f), Mathf.Lerp(color.b, 1f, 0.6f), 0.85f * fade);
                if (i < m - 1)
                {
                    int v = i * 2, k = i * 6;
                    tris[k] = v; tris[k + 1] = v + 1; tris[k + 2] = v + 3;
                    tris[k + 3] = v; tris[k + 4] = v + 3; tris[k + 5] = v + 2;
                }
            }
            mesh.vertices = verts;
            mesh.colors = cols;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
        }
    }
}
