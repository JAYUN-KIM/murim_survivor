using UnityEngine;

namespace Murim.Combat
{
    /// <summary>부채꼴(또는 원형) 검기 잔상. 메시를 즉석에서 만들고 0.2초 동안 퍼지며 사라진다.</summary>
    public class SlashEffect : MonoBehaviour
    {
        MeshRenderer mr;
        MeshFilter mf;
        MaterialPropertyBlock block;
        Color color;
        float t, duration;

        public static void Spawn(Vector3 center, Vector3 dir, float radius, float arcDeg, Color color, Material mat, float duration = 0.2f)
        {
            var go = new GameObject("Slash");
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) dir = Vector3.forward;
            go.transform.SetPositionAndRotation(center, Quaternion.LookRotation(dir.normalized));
            var s = go.AddComponent<SlashEffect>();
            s.mf = go.AddComponent<MeshFilter>();
            s.mr = go.AddComponent<MeshRenderer>();
            s.mr.sharedMaterial = mat;
            s.mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            s.mr.receiveShadows = false;
            s.mf.sharedMesh = BuildArc(radius, Mathf.Clamp(arcDeg, 5f, 360f));
            s.block = new MaterialPropertyBlock();
            s.color = color;
            s.duration = duration;
            s.Apply(0f);
        }

        static Mesh BuildArc(float radius, float arcDeg)
        {
            int seg = Mathf.Max(6, Mathf.CeilToInt(arcDeg / 6f));
            float inner = radius * 0.55f;
            var verts = new Vector3[(seg + 1) * 2];
            var cols = new Color[verts.Length];
            var tris = new int[seg * 6];
            float start = -arcDeg * 0.5f;
            for (int i = 0; i <= seg; i++)
            {
                float a = (start + arcDeg * i / seg) * Mathf.Deg2Rad;
                Vector3 d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                verts[i * 2] = d * inner;
                verts[i * 2 + 1] = d * radius;
                // 끝자락은 흐리게, 바깥 가장자리는 진하게
                float edge = arcDeg >= 359f ? 1f : Mathf.Sin(Mathf.PI * i / seg);
                cols[i * 2] = new Color(1f, 1f, 1f, 0f);
                cols[i * 2 + 1] = new Color(1f, 1f, 1f, edge);
                if (i < seg)
                {
                    int v = i * 2, k = i * 6;
                    tris[k] = v; tris[k + 1] = v + 1; tris[k + 2] = v + 3;
                    tris[k + 3] = v; tris[k + 4] = v + 3; tris[k + 5] = v + 2;
                }
            }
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
            transform.localScale = Vector3.one * Mathf.Lerp(0.8f, 1.05f, 1f - (1f - x) * (1f - x));
            Color c = color;
            c.a = color.a * (1f - x * x);
            block.SetColor("_Color", c);
            mr.SetPropertyBlock(block);
        }
    }
}
