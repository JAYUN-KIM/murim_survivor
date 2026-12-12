using System.Collections.Generic;
using UnityEngine;

namespace Murim.Combat
{
    /// <summary>
    /// 탐험처·돌발 사건의 소품을 외부 파일 없이 만든다: 기본 도형(상자·원기둥·공) + 빛나는 정점 색, 빛기둥, 제비, 무늬,
    /// 그리고 마교도 모델을 빌려 만든 사람(표사·척후·노인). 임시 모양이고, 정식 모델은 Blender 작업 때 바꾼다.
    /// </summary>
    public static class ExploreProps
    {
        static Material baseMat, glow;
        static readonly Dictionary<Color, Material> solids = new Dictionary<Color, Material>();
        static readonly Dictionary<string, Mesh> glowMeshes = new Dictionary<string, Mesh>();

        public static Material Glow => glow;
        public static readonly Color Wood = new Color(0.42f, 0.27f, 0.15f);

        public static void Init(PlayerCombat c)
        {
            if (glow == null) glow = c.Glow;
            if (baseMat == null) baseMat = c.bladeMaterial != null ? c.bladeMaterial : new Material(Shader.Find("Standard"));
        }

        public static Material Solid(Color c)
        {
            if (solids.TryGetValue(c, out var m) && m != null) return m;
            m = new Material(baseMat) { color = c };
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.2f);
            solids[c] = m;
            return m;
        }

        static Mesh Builtin(string n) => Resources.GetBuiltinResource<Mesh>(n);

        static Mesh Colored(string mesh, Color c)
        {
            string key = mesh + c;
            if (glowMeshes.TryGetValue(key, out var m) && m != null) return m;
            m = mesh == "Triangle" ? TriangleMesh() : Object.Instantiate(Builtin(mesh));
            var cols = new Color[m.vertexCount];
            for (int i = 0; i < cols.Length; i++) cols[i] = c;
            m.colors = cols;
            glowMeshes[key] = m;
            return m;
        }

        /// <summary>도형 하나: mesh = "Cube.fbx" · "Cylinder.fbx" · "Sphere.fbx" · "Triangle"(빛날 때만)</summary>
        public static Transform Part(Transform parent, string mesh, Vector3 localPos, Vector3 size, Color c, bool glowing, Vector3 euler = default)
        {
            var go = new GameObject(mesh.Replace(".fbx", ""));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = size;
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            if (glowing)
            {
                mf.sharedMesh = Colored(mesh, c);
                mr.sharedMaterial = glow;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            else
            {
                mf.sharedMesh = Builtin(mesh);
                mr.sharedMaterial = Solid(c);
            }
            return go.transform;
        }

        static Mesh TriangleMesh()
        {
            float h = 0.866f;
            var v = new[] { new Vector3(-0.5f, -h / 3f, 0f), new Vector3(0.5f, -h / 3f, 0f), new Vector3(0f, h * 2f / 3f, 0f) };
            return new Mesh { name = "Triangle", vertices = v, triangles = new[] { 0, 2, 1, 0, 1, 2 } };
        }

        public static GameObject Root(string name, Vector3 at)
        {
            var go = new GameObject(name);
            go.transform.position = at;
            return go;
        }

        /// <summary>하늘로 솟는 옅은 빛기둥 (멀리서도 어디인지 보인다)</summary>
        public static Transform Beam(Transform parent, Color c, float height, float width)
        {
            var go = new GameObject("Beam");
            go.transform.SetParent(parent, false);
            var vs = new List<Vector3>();
            var cs = new List<Color>();
            var ts = new List<int>();
            for (int k = 0; k < 3; k++)
            {
                float a = k * 60f * Mathf.Deg2Rad;
                Vector3 r = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * width * 0.5f;
                int o = vs.Count;
                Color b = new Color(c.r, c.g, c.b, 0.5f), clear = new Color(c.r, c.g, c.b, 0f);
                vs.Add(-r); cs.Add(clear);
                vs.Add(Vector3.zero); cs.Add(b);
                vs.Add(r); cs.Add(clear);
                vs.Add(-r * 0.4f + Vector3.up * height); cs.Add(clear);
                vs.Add(Vector3.up * height); cs.Add(clear);
                vs.Add(r * 0.4f + Vector3.up * height); cs.Add(clear);
                int[] q = { 0, 1, 4, 0, 4, 3, 1, 2, 5, 1, 5, 4 };
                foreach (int i in q) ts.Add(o + i);
                for (int i = 0; i < q.Length; i += 3) { ts.Add(o + q[i]); ts.Add(o + q[i + 2]); ts.Add(o + q[i + 1]); }
            }
            var m = new Mesh { name = "Beam" };
            m.SetVertices(vs); m.SetColors(cs); m.SetTriangles(ts, 0);
            m.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = glow;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go.transform;
        }

        /// <summary>무늬: 0 원 · 1 세모 · 2 마름모</summary>
        public static Transform Emblem(Transform parent, int shape, Vector3 localPos, float size, Color c)
        {
            var e = new GameObject("Emblem").transform;
            e.SetParent(parent, false);
            e.localPosition = localPos;
            switch (shape)
            {
                case 0: Part(e, "Cylinder.fbx", Vector3.zero, new Vector3(size, 0.02f, size), c, true, new Vector3(90f, 0f, 0f)); break;
                case 1: Part(e, "Triangle", Vector3.zero, Vector3.one * size * 1.15f, c, true); break;
                default: Part(e, "Cube.fbx", Vector3.zero, new Vector3(size * 0.7f, size * 0.7f, 0.03f), c, true, new Vector3(0f, 0f, 45f)); break;
            }
            return e;
        }

        public static readonly string[] EmblemNames = { "원", "세모", "마름모" };

        /// <summary>파란 끈을 문 제비</summary>
        public static Transform Bird()
        {
            var b = new GameObject("제비").transform;
            var dark = new Color(0.12f, 0.13f, 0.18f);
            Part(b, "Sphere.fbx", Vector3.zero, new Vector3(0.16f, 0.13f, 0.34f), dark, false);
            Part(b, "Sphere.fbx", new Vector3(0f, -0.02f, 0.06f), new Vector3(0.12f, 0.09f, 0.18f), new Color(0.9f, 0.85f, 0.8f), false);
            var l = new GameObject("WingL").transform; l.SetParent(b, false);
            var r = new GameObject("WingR").transform; r.SetParent(b, false);
            Part(l, "Cube.fbx", new Vector3(-0.2f, 0f, -0.02f), new Vector3(0.4f, 0.015f, 0.14f), dark, false, new Vector3(0f, -12f, 0f));
            Part(r, "Cube.fbx", new Vector3(0.2f, 0f, -0.02f), new Vector3(0.4f, 0.015f, 0.14f), dark, false, new Vector3(0f, 12f, 0f));
            Part(b, "Cube.fbx", new Vector3(0f, 0f, -0.24f), new Vector3(0.12f, 0.01f, 0.16f), dark, false);
            Part(b, "Cube.fbx", new Vector3(0f, -0.06f, 0.28f), new Vector3(0.02f, 0.02f, 0.28f), Exploration.Blue, true, new Vector3(30f, 0f, 0f));
            return b;
        }

        public static void Flap(Transform bird, float t, float speed = 14f)
        {
            if (bird == null) return;
            float a = Mathf.Sin(t * speed) * 35f;
            var l = bird.Find("WingL"); var r = bird.Find("WingR");
            if (l != null) l.localRotation = Quaternion.Euler(0f, 0f, a);
            if (r != null) r.localRotation = Quaternion.Euler(0f, 0f, -a);
        }

        /// <summary>
        /// 사람 모양: 마교도 모델을 빌려 움직임·충돌·전투 스크립트를 떼고 색만 바꾼다 (전투 대상이 아니다).
        /// </summary>
        public static Transform Figure(Enemy prefab, Color tint, out Animator anim)
        {
            anim = null;
            if (prefab == null) return new GameObject("사람").transform;
            var holder = new GameObject("FigureHolder");
            holder.SetActive(false);
            var go = Object.Instantiate(prefab.gameObject, holder.transform);
            foreach (var e in go.GetComponentsInChildren<Enemy>(true)) Object.DestroyImmediate(e);
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(mb);
            foreach (var a in go.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true)) Object.DestroyImmediate(a);
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(rb);
            go.transform.SetParent(null, false);
            Object.Destroy(holder);
            go.name = "사람";
            go.transform.localScale = Vector3.one;
            var mpb = new MaterialPropertyBlock();
            mpb.SetColor("_Color", tint);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.SetPropertyBlock(mpb);
            anim = go.GetComponentInChildren<Animator>();
            if (anim != null)
            {
                anim.Play("Locomotion", 0, Random.value);
                anim.SetFloat("Speed", 0f);
            }
            return go.transform;
        }

        static Transform Head(Transform fig)
        {
            foreach (var t in fig.GetComponentsInChildren<Transform>())
                if (t.name.EndsWith("Head") || t.name.EndsWith("head")) return t;
            return null;
        }

        /// <summary>머리 위 소품 (두건·삿갓): 머리뼈에 붙여 같이 움직인다. size는 월드 크기</summary>
        public static Transform OnHead(Transform fig, string mesh, Vector3 offset, Vector3 size, Color c)
        {
            var h = Head(fig);
            var p = Part(null, mesh, Vector3.zero, size, c, false);
            p.position = (h != null ? h.position : fig.position + Vector3.up * 1.7f) + offset;
            p.rotation = fig.rotation;
            p.SetParent(h != null ? h : fig, true);
            return p;
        }
    }
}
