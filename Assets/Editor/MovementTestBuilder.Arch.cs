using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 건물 재질 (2026-12-11 "진짜 건물처럼"): Blender 모델의 재질 이름(Plaster, Stone, RoofTile …)을 보고
/// Assets/Textures/Arch 텍스처(Tools/Art/make_arch_textures.py) 재질로 바꿔 끼운다.
/// 모델의 텍스처 좌표는 실제 크기(1 = 1m)라서, 재질 반복값 = 1 / 텍스처 한 장이 덮는 크기(m).
/// Unity 기본 상자(Block)도 같은 실제 크기 좌표로 다시 만들어 같은 재질을 쓴다.
/// </summary>
public static partial class MovementTestBuilder
{
    const string ArchTexDir = "Assets/Textures/Arch";
    const string ArchMatDir = "Assets/Materials/Arch";

    struct ArchSpec
    {
        public string tex, normal;
        public Vector2 tiling;
        public Color tint;
        public float normalScale, gloss;
        public ArchSpec(string tex, float tu, float tv, Color tint, string normal = null, float normalScale = 1f, float gloss = 0.08f)
        {
            this.tex = tex; this.normal = normal; tiling = new Vector2(tu, tv); this.tint = tint; this.normalScale = normalScale; this.gloss = gloss;
        }
    }

    static readonly Dictionary<string, ArchSpec> ArchTable = new Dictionary<string, ArchSpec>
    {
        // Blender 재질 이름 → (텍스처, 반복 u, v, 색, 노멀, 노멀 세기, 윤기)
        { "Plaster",     new ArchSpec("Plaster", 0.5f, 0.5f, new Color(0.93f, 0.91f, 0.88f), "Plaster_n", 0.6f, 0.04f) },
        { "Stone",       new ArchSpec("Stone", 0.5f, 0.5f, new Color(0.82f, 0.82f, 0.82f), "Stone_n", 1.0f, 0.1f) },
        { "Stone_Light", new ArchSpec("Stone", 0.5f, 0.5f, new Color(1f, 0.99f, 0.95f), "Stone_n", 0.8f, 0.1f) },
        { "Wood_Dark",   new ArchSpec("Wood", 1f, 0.5f, new Color(0.47f, 0.43f, 0.41f), "Wood_n", 0.5f, 0.12f) },
        { "Wood_Light",  new ArchSpec("Wood", 1f, 0.5f, Color.white, "Wood_n", 0.5f, 0.1f) },
        { "Lacquer_Red", new ArchSpec("Lacquer", 1f, 0.5f, Color.white, "Lacquer_n", 0.4f, 0.32f) },
        { "RoofTile",    new ArchSpec("RoofTile", 1f / 1.4f, 1f / 1.2f, Color.white, "RoofTile_n", 1.0f, 0.18f) },
        { "Jade_Roof",   new ArchSpec("RoofTile", 1f / 1.4f, 1f / 1.2f, new Color(0.75f, 1f, 0.9f), "RoofTile_n", 1.0f, 0.2f) },
        { "Paper",       new ArchSpec("Paper", 1f, 1f, Color.white) },
        { "Paint_Green", new ArchSpec("PaintGreen", 1f, 1f, Color.white, null, 1f, 0.15f) },
        { "Paint_Blue",  new ArchSpec("PaintBlue", 1f, 1f, Color.white, null, 1f, 0.15f) },
        // 단계 맵 (2026-12-12)
        { "Dirt",        new ArchSpec("Dirt", 0.25f, 0.25f, Color.white, "Dirt_n", 0.8f, 0.05f) },
        { "Grass",       new ArchSpec("Grass", 0.25f, 0.25f, Color.white, "Grass_n", 0.6f, 0.04f) },
        { "Rock",        new ArchSpec("Rock", 0.25f, 0.25f, new Color(0.62f, 0.62f, 0.65f), "Rock_n", 1.0f, 0.08f) },
        { "Cobble",      new ArchSpec("Cobble", 1f / 3f, 1f / 3f, Color.white, "Cobble_n", 0.9f, 0.08f) },
        { "Paving",      new ArchSpec("Paving", 0.25f, 0.25f, new Color(0.62f, 0.60f, 0.60f), "Paving_n", 0.7f, 0.12f) },
        { "Stone_Dark",  new ArchSpec("Stone", 0.5f, 0.5f, new Color(0.42f, 0.42f, 0.45f), "Stone_n", 1.0f, 0.08f) },
        { "Wood_Plank",  new ArchSpec("Wood", 1f, 0.5f, new Color(0.82f, 0.76f, 0.70f), "Wood_n", 0.5f, 0.08f) },
        { "Bark_Dark",   new ArchSpec("Wood", 1f, 0.5f, new Color(0.38f, 0.32f, 0.28f), "Wood_n", 0.8f, 0.05f) },
        { "Plaster_Dark", new ArchSpec("Plaster", 0.5f, 0.5f, new Color(0.30f, 0.26f, 0.26f), "Plaster_n", 0.6f, 0.04f) },
    };

    /// <summary>Unity 쪽 단색 재질(Lit) 이름 → 바꿔 낄 건물 재질 이름 (Block 용)</summary>
    static readonly Dictionary<string, string> BlockToArch = new Dictionary<string, string>
    {
        { "Stone", "Stone" }, { "StoneLight", "Stone_Light" }, { "Plaster", "Plaster" }, { "Wood", "Wood_Light" }, { "RoofTile", "RoofTile" },
    };

    static Dictionary<string, Material> archCache;

    static void PrepareArchTextures()
    {
        EnsureFolder(ArchMatDir);
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { ArchTexDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
            bool normal = path.EndsWith("_n.png");
            var want = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != want || ti.wrapMode != TextureWrapMode.Repeat || ti.anisoLevel != 4)
            {
                ti.textureType = want;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.mipmapEnabled = true;
                ti.anisoLevel = 4;
                ti.sRGBTexture = !normal;
                ti.SaveAndReimport();
            }
        }
        archCache = new Dictionary<string, Material>();
    }

    static Material ArchMaterial(string key)
    {
        if (archCache == null) PrepareArchTextures();
        if (archCache.TryGetValue(key, out var cached)) return cached;
        if (!ArchTable.TryGetValue(key, out var spec)) return null;
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArchTexDir}/{spec.tex}.png");
        if (tex == null) { archCache[key] = null; return null; } // 텍스처를 아직 안 만들었으면 원래 단색 재질 그대로
        string p = $"{ArchMatDir}/Arch_{key}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (m == null) { m = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(m, p); }
        m.shader = Shader.Find("Standard");
        m.mainTexture = tex;
        m.mainTextureScale = spec.tiling;
        m.color = spec.tint;
        m.SetFloat("_Glossiness", spec.gloss);
        m.SetFloat("_Metallic", 0f);
        var nrm = spec.normal != null ? AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArchTexDir}/{spec.normal}.png") : null;
        if (nrm != null)
        {
            m.SetTexture("_BumpMap", nrm);
            m.SetFloat("_BumpScale", spec.normalScale);
            m.EnableKeyword("_NORMALMAP");
        }
        else
        {
            m.SetTexture("_BumpMap", null);
            m.DisableKeyword("_NORMALMAP");
        }
        EditorUtility.SetDirty(m);
        archCache[key] = m;
        return m;
    }

    /// <summary>모델 재질을 이름으로 건물 재질로 바꾼다 (Brass·Bark 처럼 표에 없는 것은 그대로)</summary>
    static void ApplyArchMaterials(GameObject go)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                var a = ArchMaterial(mats[i].name);
                if (a != null) { mats[i] = a; changed = true; }
            }
            if (changed) r.sharedMaterials = mats;
        }
    }

    /// <summary>Unity 상자에 실제 크기 텍스처 좌표를 준다 (기본 상자는 면마다 0~1이라 큰 축대에서 텍스처가 늘어난다).
    /// 옆면은 v = 높이, 윗면은 바닥 좌표. 월드 위치를 더해 이웃 상자와 무늬가 이어진다.</summary>
    static void MeterBoxUV(GameObject cube, Vector3 size)
    {
        var mf = cube.GetComponent<MeshFilter>();
        var src = mf.sharedMesh;
        var verts = src.vertices;
        var normals = src.normals;
        var uv = new Vector2[verts.Length];
        Vector3 o = cube.transform.position;
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 w = Vector3.Scale(verts[i], size) + o;
            Vector3 n = normals[i];
            if (Mathf.Abs(n.y) > 0.5f) uv[i] = new Vector2(w.x, w.z);
            else if (Mathf.Abs(n.x) > 0.5f) uv[i] = new Vector2(w.z, w.y);
            else uv[i] = new Vector2(w.x, w.y);
        }
        var mesh = Object.Instantiate(src);
        mesh.name = cube.name + "_MeterUV";
        mesh.uv = uv;
        mesh.RecalculateTangents();
        mf.sharedMesh = mesh;
    }
}
