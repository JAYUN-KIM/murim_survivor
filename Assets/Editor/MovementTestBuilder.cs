using System.Collections.Generic;
using System.IO;
using System.Linq;
using Murim;
using Murim.CameraRig;
using Murim.Combat;
using Murim.DebugTools;
using Murim.Movement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

/// <summary>
/// 이동 테스트 씬을 코드로 다시 만든다. 메뉴: Murim > 이동 테스트 씬 다시 만들기.
/// MovementSettings 에셋은 이미 있으면 덮어쓰지 않는다(조정한 값 보존).
/// 맵 치수(m): 골목 폭 2.7, 낮은 담 높이 2.0·두께 0.6, 높은 담 높이 5.0·두께 0.8.
/// </summary>
public static partial class MovementTestBuilder
{
    const string ScenePath = "Assets/Scenes/Sanmun.unity";
    const string SettingsPath = "Assets/Settings/MovementSettings.asset";
    const string CombatSettingsPath = "Assets/Settings/CombatSettings.asset";
    const string EnemyPrefabPath = "Assets/Prefabs/Enemy.prefab";
    const string ModelDir = "Assets/Models";
    const string MatDir = "Assets/Materials";
    const string TexPath = "Assets/Textures/Paving.png";
    const string BuildExe = "Build/Demo/MurimSurvivor.exe";

    public const float LowH = 2.0f, LowT = 0.6f, TallH = 5.0f, TallT = 0.8f;
    static readonly Vector3 Spawn = new Vector3(-13f, 0.05f, -1.65f);

    [MenuItem("Murim/산문 씬 다시 만들기")]
    public static void BuildScene()
    {
        EnsureFolder("Assets/Scenes");
        EnsureFolder("Assets/Settings");
        EnsureFolder(MatDir);
        archCache = null; // 건물 텍스처 재질은 장면을 만들 때마다 새로 맞춘다
        EnsureFolder("Assets/Textures");
        EnsureFolder("Assets/Prefabs");
        EnsureEnemyLayer();
        EnsureLayer(GameLayers.SeeThrough, "SeeThrough");

        var settings = AssetDatabase.LoadAssetAtPath<MovementSettings>(SettingsPath);
        if (settings == null)
        {
            settings = ScriptableObject.CreateInstance<MovementSettings>();
            AssetDatabase.CreateAsset(settings, SettingsPath);
        }

        var combatSettings = AssetDatabase.LoadAssetAtPath<CombatSettings>(CombatSettingsPath);
        if (combatSettings == null)
        {
            combatSettings = ScriptableObject.CreateInstance<CombatSettings>();
            AssetDatabase.CreateAsset(combatSettings, CombatSettingsPath);
        }

        var mGround = GroundMaterial();
        var mPlaster = Lit("Plaster", new Color(0.86f, 0.82f, 0.74f));
        var mStone = Lit("Stone", new Color(0.50f, 0.49f, 0.46f));
        var mRoof = Lit("RoofTile", new Color(0.22f, 0.24f, 0.28f));
        var mWood = Lit("Wood", new Color(0.45f, 0.30f, 0.18f));
        var mFx = Unlit("FxAdditive");
        var mSteel = Lit("Steel", new Color(0.82f, 0.86f, 0.92f));
        mSteel.SetFloat("_Metallic", 0.8f);
        mSteel.SetFloat("_Glossiness", 0.75f);
        var mOrb = Lit("XpOrb", new Color(0.35f, 0.9f, 0.65f));
        mOrb.EnableKeyword("_EMISSION");
        mOrb.SetColor("_EmissionColor", new Color(0.2f, 0.75f, 0.45f) * 1.6f);
        mOrb.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        CharacterAnimationSetup.Prepare();
        var enemyPrefab = BuildEnemyPrefab();

        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        // 조명·분위기: 해 질 녘 산문
        var sun = GameObject.Find("Directional Light").GetComponent<Light>();
        sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
        sun.color = new Color(1f, 0.92f, 0.80f);
        sun.intensity = 1.15f;
        sun.shadows = LightShadows.Soft;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.62f, 0.68f, 0.80f);
        RenderSettings.ambientEquatorColor = new Color(0.55f, 0.52f, 0.48f);
        RenderSettings.ambientGroundColor = new Color(0.30f, 0.27f, 0.24f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.72f, 0.74f, 0.78f);
        RenderSettings.fogStartDistance = 45f;
        RenderSettings.fogEndDistance = 170f;

        var level = new GameObject("Level").transform;

        // 바닥
        var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.name = "Ground";
        ground.transform.SetParent(level);
        // 문파 전체 (약 5배): 바깥 담 x -60~60, z -12~88
        ground.transform.position = new Vector3(0f, -0.5f, 38f);
        ground.transform.localScale = new Vector3(130f, 1f, 110f);
        ground.GetComponent<Renderer>().sharedMaterial = mGround;
        ground.isStatic = true;

        var low = LoadModel("WallLow");
        var tall = LoadModel("WallTall");
        var gate = LoadModel("Gate");
        var crate = LoadModel("Crate");

        // ── 골목: 북쪽 낮은 담(마당 경계, 가운데 산문) / 남쪽 높은 담 ──
        var alley = Group(level, "Alley_골목");
        WallLine(alley, "LowWall_West", low, mPlaster, new Vector3(-16f, 0, 0), new Vector3(-2.3f, 0, 0), LowH, LowT);
        WallLine(alley, "LowWall_East", low, mPlaster, new Vector3(2.3f, 0, 0), new Vector3(16f, 0, 0), LowH, LowT);
        WallLine(alley, "TallWall_South", tall, mPlaster, new Vector3(-16.4f, 0, -3.4f), new Vector3(16.4f, 0, -3.4f), TallH, TallT, true);
        WallLine(alley, "TallWall_WestCap", tall, mPlaster, new Vector3(-16.4f, 0, -3.0f), new Vector3(-16.4f, 0, 0.3f), TallH, TallT, true);
        PlaceGate(alley, gate, mWood, new Vector3(0f, 0f, 0f));

        // ── 문파: 바깥 담, 외원과 다른 구역 사이 담, 숙소촌·매화림·연무장·대전·장경각·후산 (MovementTestBuilder.Sect.cs) ──
        BuildSect(level, low, tall, gate, crate, mPlaster, mStone, mWood, mRoof);

        // ── 마당 ──
        var yard = Group(level, "Courtyard_마당");
        // 낮은 담 두 줄로 만든 두 번째 골목 (폭 2.4m)
        WallLine(yard, "LowAlley_A", low, mPlaster, new Vector3(-15f, 0, 19f), new Vector3(-5f, 0, 19f), LowH, LowT);
        WallLine(yard, "LowAlley_B", low, mPlaster, new Vector3(-15f, 0, 22f), new Vector3(-5f, 0, 22f), LowH, LowT);
        // 혼자 선 낮은 담 (왕복 넘기 연습)
        WallLine(yard, "LoneLowWall", low, mPlaster, new Vector3(4f, 0, 10f), new Vector3(12f, 0, 10f), LowH, LowT);
        // 돌 단상 1m
        Block(yard, "StonePlatform_1m", mStone, new Vector3(-2f, 0, 14f), new Vector3(6f, 1f, 6f));
        // 누각 5m (두꺼워서 넘지 않고 올라선다)
        Block(yard, "Pavilion_5m", mPlaster, new Vector3(14f, 0, 24f), new Vector3(6f, 5f, 6f));
        Block(yard, "Pavilion_Roof", mRoof, new Vector3(14f, 5f, 24f), new Vector3(7f, 0.35f, 7f), collider: false);
        // 망루 7m (현재 설정으로 한 번에 오를 수 있는지 확인용)
        Block(yard, "Watchtower_7m", mStone, new Vector3(-20f, 0, 8f), new Vector3(3f, 7f, 3f));
        // 상자
        PlaceCrate(yard, crate, mWood, new Vector3(7f, 0, 4f), 1);
        PlaceCrate(yard, crate, mWood, new Vector3(8.2f, 0, 4f), 2);
        PlaceCrate(yard, crate, mWood, new Vector3(-8f, 0, 6f), 1);

        // ── 남쪽 산길 ──
        var path = Group(level, "SouthPath_산길");
        PlaceCrate(path, crate, mWood, new Vector3(-6f, 0, -8f), 1);
        PlaceCrate(path, crate, mWood, new Vector3(-4.8f, 0, -8f), 2);
        PlaceCrate(path, crate, mWood, new Vector3(6f, 0, -7f), 1);
        Block(path, "LowWall_Path", mPlaster, new Vector3(0f, 0, -8f), new Vector3(8f, LowH, LowT));

        // ── 플레이어 ──
        var player = new GameObject("Player");
        player.transform.SetPositionAndRotation(Spawn, Quaternion.Euler(0f, 90f, 0f));
        var cc = player.AddComponent<CharacterController>();
        cc.height = 1.8f;
        cc.radius = 0.35f;
        cc.center = new Vector3(0f, 0.9f, 0f);
        cc.stepOffset = 0.35f;
        cc.slopeLimit = 50f;
        cc.skinWidth = 0.04f;
        cc.minMoveDistance = 0f;

        var model = BuildPlayerModel(player.transform);

        var motor = player.AddComponent<PlayerMotor>();
        motor.settings = settings;

        var trailGo = new GameObject("DashTrail");
        trailGo.transform.SetParent(player.transform, false);
        trailGo.transform.localPosition = new Vector3(0f, 1.1f, 0f);
        var trail = trailGo.AddComponent<TrailRenderer>();
        trail.sharedMaterial = mFx;
        trail.time = 0.22f;
        trail.minVertexDistance = 0.05f;
        trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.9f), new Keyframe(1f, 0f));
        trail.colorGradient = new Gradient
        {
            colorKeys = new[] { new GradientColorKey(new Color(0.7f, 0.85f, 1f), 0f), new GradientColorKey(new Color(0.4f, 0.6f, 1f), 1f) },
            alphaKeys = new[] { new GradientAlphaKey(0.55f, 0f), new GradientAlphaKey(0f, 1f) },
        };
        trail.shadowCastingMode = ShadowCastingMode.Off;
        trail.emitting = false;

        var visual = player.AddComponent<PlayerVisual>();
        visual.motor = motor;
        visual.model = model;
        visual.burstMaterial = mFx;
        visual.trail = trail;

        SetLayerRecursive(player, 2); // Ignore Raycast: 이동·카메라 감지에서 자기 몸 제외

        // ── 카메라 ──
        var camGo = Camera.main.gameObject;
        var cam = camGo.GetComponent<Camera>();
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 300f;
        cam.clearFlags = CameraClearFlags.Skybox;
        var rig = camGo.AddComponent<ThirdPersonCamera>();
        rig.target = player.transform;
        rig.motor = motor;
        rig.settings = settings;
        camGo.AddComponent<Murim.CameraRig.FallWindFx>().motor = motor;   // 아주 높은 곳에서 떨어질 때 바람 줄기
        motor.cameraTransform = camGo.transform;
        camGo.transform.position = Spawn + new Vector3(-5f, 2.5f, 0f);

        // ── 전투 ──
        var health = player.AddComponent<PlayerHealth>();
        health.settings = combatSettings;
        var exp = player.AddComponent<Experience>();
        exp.settings = combatSettings;
        exp.orbMaterial = mOrb;
        player.SetActive(false); // OnEnable 전에 참조를 채운다
        var combat = player.AddComponent<PlayerCombat>();
        combat.settings = combatSettings;
        combat.motor = motor;
        combat.health = health;
        combat.experience = exp;
        combat.visual = visual;
        combat.fxMaterial = mFx;
        combat.glowMaterial = GlowMaterial();
        combat.bladeMaterial = mSteel;
        player.AddComponent<WeaponFx>().combat = combat;   // 무기 등급 빛
        var modelAnimator = model.GetComponent<Animator>();
        if (modelAnimator != null)
        {
            var pa = player.AddComponent<PlayerAnimator>();
            pa.motor = motor;
            pa.combat = combat;
            pa.health = health;
            pa.animator = modelAnimator;
        }
        player.SetActive(true);

        var spawnerGo = new GameObject("EnemySpawner");
        var spawner = spawnerGo.AddComponent<EnemySpawner>();
        spawner.settings = combatSettings;
        spawner.enemyPrefab = enemyPrefab;
        spawner.player = player.transform;
        spawner.experience = exp;
        spawner.areaMin = new Vector2(SectMin.x + 1f, SectMin.y + 0.6f);
        spawner.areaMax = new Vector2(SectMax.x - 1f, SectMax.y - 0.6f);
        spawner.navBounds = new Bounds(new Vector3((SectMin.x + SectMax.x) * 0.5f, 8f, (SectMin.y + SectMax.y) * 0.5f),
                                       new Vector3(SectMax.x - SectMin.x + 4f, 30f, SectMax.y - SectMin.y + 4f));

        // ── 검수용 HUD·자동 테스트 ──
        var tools = new GameObject("PlaytestTools");
        var hud = tools.AddComponent<MovementHud>();
        hud.motor = motor;
        hud.settings = settings;
        hud.cameraRig = rig;
        hud.combat = combatSettings;
        var chud = tools.AddComponent<CombatHud>();
        chud.settings = combatSettings;
        chud.combat = combat;
        chud.health = health;
        chud.experience = exp;
        chud.spawner = spawner;
        var director = tools.AddComponent<StageDirector>();   // 단계: 10분 → 보스, 상자·에픽 몬스터·기연, 공적
        director.settings = combatSettings;
        director.spawner = spawner;
        director.combat = combat;
        director.health = health;
        chud.director = director;
        // 단계 맵 6개 (MovementTestBuilder.Stages.cs): 출전하면 그 단계 맵만 켠다. 원래 맵(Level)은 자동 점검·연습용
        director.maps = BuildStages(sun);
        director.practiceLevel = level.gameObject;
        director.sun = sun;
        director.cameraRig = rig;
        var flow = tools.AddComponent<GameFlow>();
        flow.director = director;
        flow.settings = combatSettings;
        flow.spawner = spawner;
        flow.health = health;
        flow.combat = combat;
        flow.experience = exp;
        flow.motor = motor;
        chud.flow = flow;
        var auto = tools.AddComponent<MovementAutoTest>();
        auto.flow = flow;
        auto.director = director;
        auto.motor = motor;
        auto.cameraRig = rig;
        auto.hud = hud;
        auto.combat = combat;
        auto.health = health;
        auto.experience = exp;
        auto.spawner = spawner;

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

        PlayerSettings.companyName = "Murim";
        PlayerSettings.productName = "MurimSurvivor";
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth = 1600;
        PlayerSettings.defaultScreenHeight = 900;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.runInBackground = true;
        AssetDatabase.SaveAssets();
        Debug.Log("[MovementTestBuilder] 씬 생성 완료: " + ScenePath);
    }

    [MenuItem("Murim/Windows 빌드 (Build/Demo)")]
    public static void BuildWindows()
    {
        if (!File.Exists(ScenePath)) BuildScene();
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = BuildExe,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,
        });
        Debug.Log($"[MovementTestBuilder] 빌드 결과: {report.summary.result}, 오류 {report.summary.totalErrors}, 경로 {BuildExe}");
        // 개발 모드로 켜는 바로가기 (F9·F10, 이동 수치, 시험 저장). 그냥 exe를 켜면 배포판과 같다
        string dir = Path.GetDirectoryName(Path.GetFullPath(BuildExe));
        if (dir != null && Directory.Exists(dir))
            File.WriteAllText(Path.Combine(dir, "개발모드로_실행.bat"), "@echo off\r\nstart \"\" \"%~dp0" + Path.GetFileName(BuildExe) + "\" -dev\r\n", new System.Text.UTF8Encoding(false));
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            throw new System.Exception("빌드 실패");
    }

    /// <summary>배치 모드 진입점: 씬 생성 후 Windows 빌드.</summary>
    public static void BuildAllBatch()
    {
        BuildScene();
        BuildWindows();
    }

    // ------------------------------------------------------------------ 배치 도우미
    static Transform Group(Transform parent, string name)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent);
        return t;
    }

    static GameObject LoadModel(string name)
    {
        var go = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/{name}.fbx");
        if (go == null) Debug.LogWarning($"[MovementTestBuilder] {name}.fbx 없음 → 기본 도형으로 대체. Tools/Blender/make_assets.py 를 먼저 실행하세요.");
        return go;
    }

    static GameObject Spawn3D(GameObject model, Transform parent)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
        foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        go.isStatic = true;
        foreach (Transform t in go.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
        ApplyArchMaterials(go); // 회벽·마름돌·기와·나뭇결 텍스처 재질로
        return go;
    }

    /// <summary>a→b 직선으로 담을 세운다. 충돌은 BoxCollider 하나, 모습은 4m 조각을 늘여 채운다.</summary>
    static void WallLine(Transform parent, string name, GameObject model, Material fallback, Vector3 a, Vector3 b, float h, float t, bool seeThrough = false)
    {
        Vector3 d = b - a;
        float len = d.magnitude;
        var root = new GameObject(name);
        root.transform.SetParent(parent);
        root.transform.SetPositionAndRotation((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.right, d.normalized));
        root.isStatic = true;
        var box = root.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, h * 0.5f, 0f);
        box.size = new Vector3(len, h, t);

        int n = Mathf.Max(1, Mathf.RoundToInt(len / 4f));
        float seg = len / n;
        for (int i = 0; i < n; i++)
        {
            float x = -len * 0.5f + (i + 0.5f) * seg;
            if (model != null)
            {
                var go = Spawn3D(model, root.transform);
                go.transform.localPosition = new Vector3(x, 0f, 0f);
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = new Vector3(seg / 4f, 1f, 1f);
            }
            else
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(c.GetComponent<Collider>());
                c.transform.SetParent(root.transform, false);
                c.transform.localPosition = new Vector3(x, h * 0.5f, 0f);
                c.transform.localScale = new Vector3(seg, h, t);
                c.GetComponent<Renderer>().sharedMaterial = fallback;
            }
        }
        if (seeThrough) MakeSeeThrough(root, t * 0.5f);
    }

    static void Block(Transform parent, string name, Material mat, Vector3 footCenter, Vector3 size, bool collider = true)
    {
        var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
        c.name = name;
        c.transform.SetParent(parent);
        c.transform.position = footCenter + Vector3.up * size.y * 0.5f;
        c.transform.localScale = size;
        // 돌·회벽·나무 상자는 실제 크기 텍스처 좌표 + 건물 재질 (축대·계단·다리가 모델 건물과 같은 질감)
        Material arch = mat != null && BlockToArch.TryGetValue(mat.name, out var key) ? ArchMaterial(key) : null;
        if (arch != null) { MeterBoxUV(c, size); mat = arch; }
        c.GetComponent<Renderer>().sharedMaterial = mat;
        if (!collider) Object.DestroyImmediate(c.GetComponent<Collider>());
        c.isStatic = true;
    }

    static void PlaceCrate(Transform parent, GameObject model, Material fallback, Vector3 pos, int stack)
    {
        for (int i = 0; i < stack; i++)
        {
            var root = new GameObject("Crate");
            root.transform.SetParent(parent);
            root.transform.position = pos + Vector3.up * i;
            root.transform.rotation = Quaternion.Euler(0f, i * 12f, 0f);
            root.isStatic = true;
            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.5f, 0f);
            box.size = Vector3.one;
            if (model != null) Spawn3D(model, root.transform);
            else Block(root.transform, "CrateMesh", fallback, root.transform.position, Vector3.one, false);
        }
    }

    static void PlaceGate(Transform parent, GameObject model, Material fallback, Vector3 pos)
    {
        var root = new GameObject("Gate_산문");
        root.transform.SetParent(parent);
        root.transform.position = pos;
        root.isStatic = true;
        foreach (float x in new[] { -2.3f, 2.3f })
        {
            var p = root.AddComponent<BoxCollider>();
            p.center = new Vector3(x, 1.9f, 0f);
            p.size = new Vector3(0.6f, 3.8f, 0.6f);
        }
        var top = root.AddComponent<BoxCollider>();
        top.center = new Vector3(0f, 3.75f, 0f);
        top.size = new Vector3(5.6f, 0.9f, 1.0f);
        if (model != null) Spawn3D(model, root.transform);
        else
        {
            Block(root.transform, "PostL", fallback, pos + new Vector3(-2.3f, 0, 0), new Vector3(0.5f, 3.8f, 0.5f), false);
            Block(root.transform, "PostR", fallback, pos + new Vector3(2.3f, 0, 0), new Vector3(0.5f, 3.8f, 0.5f), false);
            Block(root.transform, "Top", fallback, pos + new Vector3(0, 3.3f, 0), new Vector3(5.6f, 0.9f, 1f), false);
        }
    }

    /// <summary>
    /// 모델이 reference의 -Z를 보고 있는지. 발목(foot)→발볼(ball) 방향으로 판정한다.
    /// (Blender FBX 내보내기에서 빈 오브젝트 FrontMarker와 뼈대가 서로 다르게 축 변환되어, 표시만 믿으면 뒤로 달렸다)
    /// </summary>
    static bool FacesBackward(Transform model, Transform reference)
    {
        Transform Find(string n) => model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == n);
        Transform fl = Find("foot_l"), bl = Find("ball_l"), fr = Find("foot_r"), br = Find("ball_r");
        if (fl != null && bl != null && fr != null && br != null)
        {
            Vector3 toe = reference.InverseTransformDirection((bl.position - fl.position) + (br.position - fr.position));
            Debug.Log($"[MovementTestBuilder] {model.name} 발끝 방향 {toe}");
            return toe.z < 0f;
        }
        var marker = model.Find("FrontMarker");
        return marker != null && reference.InverseTransformPoint(marker.position).z < 0f;
    }

    static Transform BuildPlayerModel(Transform player)
    {
        var src = LoadModel("Player");
        GameObject go;
        if (src != null)
        {
            go = (GameObject)PrefabUtility.InstantiatePrefab(src, player);
            go.name = "Model";
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);

            // Blender 축 변환 결과와 상관없이 뼈대의 정면(발목→발끝)이 +Z를 보게 맞춘다.
            // 기본 자세는 FBX의 첫 동작(이름순, 지금은 공중제비)이라 발끝이 엉뚱할 수 있다 → 서 있는 동작으로 맞춘 뒤 잰다
            var stand = AssetDatabase.LoadAllAssetsAtPath($"{ModelDir}/Player.fbx").OfType<AnimationClip>()
                .FirstOrDefault(c => c.name == "Sword_Idle" || c.name == "Idle");
            if (stand != null) stand.SampleAnimation(go, 0f);
            if (FacesBackward(go.transform, player))
                go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            var b = new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            Debug.Log($"[MovementTestBuilder] Player 모델 크기 {b.size}, 정면 보정 {(go.transform.localRotation != Quaternion.identity ? "180도" : "없음")}");
            var anim = go.GetComponent<Animator>();
            if (anim != null)
            {
                anim.runtimeAnimatorController = CharacterAnimationSetup.PlayerController;
                anim.applyRootMotion = false;
                foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>()) smr.updateWhenOffscreen = true;
                // 옷자락·머리띠 끈·옆머리 흔들림 (spr_* 뼈가 없으면 스스로 꺼진다)
                go.AddComponent<ClothSpring>();
                // 문파마다 다른 옷차림: 고른 문파의 몸 메시만 켠다
                go.AddComponent<SectOutfit>();
            }
            else if (b.size.y > 0.01f && Mathf.Abs(b.size.y - 1.9f) > 0.3f) go.transform.localScale *= 1.9f / b.size.y; // 정적 모델일 때 키 보정
        }
        else
        {
            go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = "Model";
            go.transform.SetParent(player, false);
            go.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            go.transform.localScale = new Vector3(0.7f, 0.9f, 0.7f);
        }
        return go.transform;
    }

    static void SetLayerRecursive(GameObject go, int layer)
    {
        foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
    }

    static void EnsureEnemyLayer()
    {
        var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = tm.FindProperty("layers");
        var sp = layers.GetArrayElementAtIndex(GameLayers.Enemy);
        if (sp.stringValue != "Enemy")
        {
            sp.stringValue = "Enemy";
            tm.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    static void EnsureLayer(int index, string name)
    {
        var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var sp = tm.FindProperty("layers").GetArrayElementAtIndex(index);
        if (sp.stringValue != name) { sp.stringValue = name; tm.ApplyModifiedPropertiesWithoutUndo(); }
    }

    /// <summary>높은 담을 카메라가 뚫고 지나가며 비춰 보이게 한다: 레이어 지정 + 반투명 재질 짝.</summary>
    static void MakeSeeThrough(GameObject root, float halfThickness)
    {
        SetLayerRecursive(root, GameLayers.SeeThrough);
        var opaque = new List<Material>();
        foreach (var r in root.GetComponentsInChildren<Renderer>())
            foreach (var m in r.sharedMaterials)
                if (m != null && !opaque.Contains(m)) opaque.Add(m);
        var st = root.AddComponent<SeeThroughWall>();
        st.opaque = opaque.ToArray();
        st.faded = opaque.Select(FadeMaterial).ToArray();
        st.halfThickness = halfThickness;
    }

    /// <summary>원래 재질과 같은 색·텍스처의 Standard Fade 재질 (빌드에 반투명 셰이더 변형이 들어가도록 에셋으로 저장).</summary>
    static Material FadeMaterial(Material src)
    {
        string p = $"{MatDir}/Fade_{src.name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (m == null) { m = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(m, p); }
        m.shader = Shader.Find("Standard");
        m.color = src.HasProperty("_Color") ? src.color : Color.white;
        if (src.HasProperty("_MainTex")) { m.mainTexture = src.mainTexture; m.mainTextureScale = src.mainTextureScale; }
        if (src.HasProperty("_BumpMap") && src.GetTexture("_BumpMap") != null)
        {
            m.SetTexture("_BumpMap", src.GetTexture("_BumpMap"));
            m.SetFloat("_BumpScale", src.GetFloat("_BumpScale"));
            m.EnableKeyword("_NORMALMAP");
        }
        m.SetFloat("_Glossiness", src.HasProperty("_Glossiness") ? src.GetFloat("_Glossiness") : 0.1f);
        m.SetFloat("_Mode", 2f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        m.SetInt("_ZWrite", 0);
        m.DisableKeyword("_ALPHATEST_ON");
        m.EnableKeyword("_ALPHABLEND_ON");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Enemy BuildEnemyPrefab()
    {
        var root = new GameObject("Enemy");
        var col = root.AddComponent<CapsuleCollider>();
        col.height = 1.8f;
        col.radius = 0.35f;
        col.center = new Vector3(0f, 0.9f, 0f);
        var rb = root.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        var agent = root.AddComponent<NavMeshAgent>();
        agent.radius = 0.4f;
        agent.height = 1.8f;
        agent.speed = 4.2f;
        agent.acceleration = 30f;
        agent.angularSpeed = 720f;
        agent.stoppingDistance = 0.5f;
        agent.autoBraking = false;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;

        Animator enemyAnimator = null;
        var pivot = new GameObject("ModelPivot").transform;
        pivot.SetParent(root.transform, false);
        var src = LoadModel("Enemy");
        if (src != null)
        {
            var m = (GameObject)PrefabUtility.InstantiatePrefab(src, pivot);
            m.transform.localPosition = Vector3.zero;
            foreach (var c in m.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            if (FacesBackward(m.transform, root.transform))
                m.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            foreach (var r in m.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.On;
            enemyAnimator = m.GetComponent<Animator>();
            if (enemyAnimator != null)
            {
                enemyAnimator.runtimeAnimatorController = CharacterAnimationSetup.EnemyController;
                enemyAnimator.applyRootMotion = false;
                enemyAnimator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            }
        }
        else
        {
            var c = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Object.DestroyImmediate(c.GetComponent<Collider>());
            c.transform.SetParent(pivot, false);
            c.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            c.transform.localScale = new Vector3(0.7f, 0.9f, 0.7f);
            c.GetComponent<Renderer>().sharedMaterial = Lit("EnemyFallback", new Color(0.3f, 0.05f, 0.05f));
        }
        var enemy = root.AddComponent<Enemy>();
        enemy.model = pivot;
        enemy.animator = enemyAnimator;
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = GameLayers.Enemy;

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, EnemyPrefabPath);
        Object.DestroyImmediate(root);
        return prefab.GetComponent<Enemy>();
    }

    // ------------------------------------------------------------------ 재질
    static Material Lit(string name, Color color)
    {
        string p = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (m == null) { m = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(m, p); }
        m.color = color;
        m.SetFloat("_Glossiness", 0.1f);
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>빛을 더하는 재질 (검기·불티): 겹칠수록 밝아진다. 정점 색·알파를 쓴다.</summary>
    static Material GlowMaterial()
    {
        string p = $"{MatDir}/FxGlow.mat";
        var sh = Shader.Find("Legacy Shaders/Particles/Additive") ?? Shader.Find("Mobile/Particles/Additive") ?? Shader.Find("Sprites/Default");
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, p); }
        m.shader = sh;
        if (m.HasProperty("_TintColor")) m.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f)); // 2배로 곱해져 정점 색 그대로
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Unlit(string name)
    {
        string p = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (m == null) { m = new Material(Shader.Find("Sprites/Default")); AssetDatabase.CreateAsset(m, p); }
        return m;
    }

    static Material GroundMaterial()
    {
        if (!File.Exists(TexPath))
        {
            // 1m 크기 박석이 4x4로 깔린 256px 텍스처
            const int size = 256, cell = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
            var rng = new System.Random(7);
            var tints = new float[16];
            for (int i = 0; i < 16; i++) tints[i] = 0.9f + (float)rng.NextDouble() * 0.18f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int cx = x / cell, cy = y / cell;
                int lx = x % cell, ly = y % cell;
                bool mortar = lx < 3 || ly < 3;
                float n = 0.96f + (float)rng.NextDouble() * 0.06f;
                Color baseC = new Color(0.58f, 0.56f, 0.52f) * tints[(cy * 4 + cx) % 16] * n;
                tex.SetPixel(x, y, mortar ? new Color(0.33f, 0.31f, 0.29f) : baseC);
            }
            File.WriteAllBytes(TexPath, tex.EncodeToPNG());
            AssetDatabase.ImportAsset(TexPath);
        }
        var texAsset = AssetDatabase.LoadAssetAtPath<Texture2D>(TexPath);
        var m = Lit("Ground", Color.white);
        m.mainTexture = texAsset;
        // 화강암 판석 (Tools/Art/make_arch_textures.py, 한 장 4m): 있으면 그것으로 + 노멀
        if (archCache == null) PrepareArchTextures();
        var paving = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArchTexDir}/Paving.png");
        var pavingN = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ArchTexDir}/Paving_n.png");
        if (paving != null)
        {
            m.mainTexture = paving;
            m.color = new Color(0.95f, 0.94f, 0.92f);
            m.SetFloat("_Glossiness", 0.12f);
            if (pavingN != null) { m.SetTexture("_BumpMap", pavingN); m.SetFloat("_BumpScale", 0.7f); m.EnableKeyword("_NORMALMAP"); }
        }
        m.mainTextureScale = new Vector2(130f / 4f, 110f / 4f);
        EditorUtility.SetDirty(m);
        return m;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
