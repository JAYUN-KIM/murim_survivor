using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Player.fbx / Enemy.fbx (Quaternius UAL1 뼈대, Generic)의 가져오기 설정과
/// 애니메이터 컨트롤러·상체 마스크를 코드로 만든다. MovementTestBuilder가 호출한다.
/// 상태 이름은 PlayerAnimator.cs, Enemy.cs와 맞춘다.
/// </summary>
public static class CharacterAnimationSetup
{
    const string Dir = "Assets/Animation";
    // Blender sword_author.py가 굽는 검법 (기본 B1~3, 화산 H1~5, 종남 J1~3, 무당 M1~4).
    // *1L = 마무리 직후 곧바로 1타로 돌아올 때 쓰는 1타 (시작 자세가 마무리 끝 자세)
    /// <summary>검 동작 이름: Blender가 동작과 함께 내보내는 Resources/AttackClips.txt에서 읽는다 (검법을 늘려도 여기는 그대로)</summary>
    static string[] AttackClipNames
    {
        get
        {
            var list = new System.Collections.Generic.List<string>();
            var ta = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Resources/AttackClips.txt");
            if (ta != null)
                foreach (var line in ta.text.Split('\n'))
                {
                    var f = line.Trim().Split('\t', ' ', ',');
                    if (f.Length > 0 && f[0].StartsWith("Atk_") && !list.Contains(f[0])) list.Add(f[0]);
                }
            if (list.Count == 0) list.AddRange(new[] { "Atk_B1", "Atk_B2", "Atk_B3", "Atk_B1L" });
            return list.ToArray();
        }
    }

    public static RuntimeAnimatorController PlayerController { get; private set; }
    public static RuntimeAnimatorController EnemyController { get; private set; }

    public static void Prepare()
    {
        if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets", "Animation");
        PlayerController = Build("Player", isEnemy: false);
        EnemyController = Build("Enemy", isEnemy: true);
    }

    static RuntimeAnimatorController Build(string name, bool isEnemy)
    {
        string fbx = $"Assets/Models/{name}.fbx";
        if (!ConfigureImporter(fbx)) return null;
        var clips = LoadClips(fbx);
        if (clips.Count == 0) { Debug.LogWarning($"[CharacterAnimationSetup] {fbx}에 동작이 없음"); return null; }
        var mask = BuildUpperBodyMask(fbx, $"{Dir}/{name}UpperBody.mask");
        string path = $"{Dir}/{name}.controller";
        AssetDatabase.DeleteAsset(path);
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter(new AnimatorControllerParameter { name = "LocoMul", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        ctrl.AddParameter("VertSpeed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter(new AnimatorControllerParameter { name = "AttackSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        ctrl.AddParameter(new AnimatorControllerParameter { name = "ClimbMul", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        var sm = ctrl.layers[0].stateMachine;

        AnimationClip C(string key) => clips.TryGetValue(key, out var c) ? c : null;

        // 0층: 몸 전체
        var loco = ctrl.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
        tree.blendParameter = "Speed";
        tree.blendType = BlendTreeType.Simple1D;
        tree.useAutomaticThresholds = false;
        // 원본 동작의 발 속도(Blender로 측정): 걷기 0.9, 조깅 1.6, 질주 2.2 m/s.
        // 게임 속도가 훨씬 빨라 발걸음을 빠르게 돌리되, 너무 빨라 보이지 않게 1.4~1.9배에서 멈춘다.
        tree.AddChild(C("Sword_Idle") ?? C("Idle_Loop"), 0f);
        if (isEnemy)
        {
            tree.AddChild(C("Walk_Loop"), 1.8f);
            tree.AddChild(C("Jog_Fwd_Loop"), 4.2f);
            tree.AddChild(C("Sprint_Loop"), 7f);
            SetTimeScales(tree, 1f, 1.5f, 1.6f, 1.8f);
        }
        else
        {
            // 걷기 (W): 칼을 낮게 든 걷기, 발이 땅에 멈춰 있는 속도 3.2 m/s (anim_author.py make_walk = MovementSettings.walkSpeed)
            var walk = C("Sword_Walk_Loop") ?? C("Walk_Loop");
            tree.AddChild(walk, 3.2f);
            tree.AddChild(C("Jog_Fwd_Loop"), 5.5f);
            // 전력질주 (Shift): 12 m/s
            tree.AddChild(C("Sprint_Loop"), 12f);
            // 과속(연속 도약·대시로 얻은 속도)일 때: 상체를 숙이고 팔과 검을 뒤로 젖힌 경공 달리기 (Blender에서 만든 전용 동작)
            var qg = C("Qinggong_Run_Loop");
            if (qg != null) { tree.AddChild(qg, 14f); SetTimeScales(tree, 1f, 1f, 1.6f, 1.9f, 2.0f); }
            else SetTimeScales(tree, 1f, 1f, 1.6f, 1.9f);
        }
        loco.speedParameter = "LocoMul";
        loco.speedParameterActive = true;
        sm.defaultState = loco;

        AnimatorState S(string state, string clip, float speed = 1f)
        {
            var s = sm.AddState(state);
            s.motion = C(clip);
            s.speed = speed;
            return s;
        }

        var death = S("Death", "Death01", 1.2f);
        if (!isEnemy)
        {
            // 체공: 오를 때는 무릎을 당긴 자세, 내려올 때는 다리를 뻗은 자세로 수직 속도에 따라 섞는다
            var air = ctrl.CreateBlendTreeInController("Air", out BlendTree airTree, 0);
            airTree.blendParameter = "VertSpeed";
            airTree.blendType = BlendTreeType.Simple1D;
            airTree.useAutomaticThresholds = false;
            airTree.AddChild(C("Qinggong_Air_Fall_Loop") ?? C("Jump_Loop"), -3f);   // 내려올 때: 학처럼 한 다리를 곧게
            airTree.AddChild(C("Qinggong_Air_Rise_Loop") ?? C("Air_Tuck") ?? C("Jump_Loop"), 4f);   // 오를 때: 앞무릎을 끌어올리고 뒷다리는 길게

            // 제자리 도약: 땅을 박차는 장면부터 무릎 당기기까지만
            var takeoff = S("Takeoff", "Takeoff", 1.3f);
            Exit(takeoff, air, 0.8f, 0.15f);
            // 경공 도약: 깊게 웅크렸다가(준비) 박차 올라 앞무릎을 높이 들고 두 팔을 날개처럼 편다 (anim_author.py).
            // 끝 자세(날개)로 머물다가, 꼭대기를 지나면 PlayerAnimator가 천천히 내려오는 체공(Float)으로 넘긴다
            if (C("Qinggong_Leap") != null) S("Leap", "Qinggong_Leap", 1f);
            if (C("Qinggong_Float_Loop") != null) S("Float", "Qinggong_Float_Loop", 1f);
            // 공중 대시·벽 점프 = 앞으로 한 바퀴 공중제비 (몸을 뻗어 뛰어드는 장면부터 웅크려 돌아오는 장면까지)
            var flip = S("Flip", "Flip", 2.0f);
            Exit(flip, air, 0.88f, 0.12f);
            // 더블 점프 = 제자리에서 앞으로 한 바퀴 덤블링 (anim_author.py Air_Flip)
            if (C("Air_Flip") != null) { var df = S("DoubleFlip", "Air_Flip", 1.1f); Exit(df, air, 0.95f, 0.1f); }
            // 턱 오르기: 웅크렸다 밀어 올리는 도약 동작을 빠르게
            S("Mantle", "Takeoff", 1.6f);
            // 벽 달려 오르기: 발바닥을 벽에 평평하게 대고 번갈아 디딘다 (anim_author.py). 오르는 속도에 맞춰 재생해 발이 벽에 멈춰 있게
            if (C("Wall_Run_Loop") != null)
            {
                var climb = S("Climb", "Wall_Run_Loop", 1f);
                climb.speedParameter = "ClimbMul";
                climb.speedParameterActive = true;
            }
            else S("Climb", "Sprint_Loop", 1.35f);
            // 벽에 붙어 버티기: 두 발끝을 벽에 딛고 한 손으로 벽을 짚는다 (멈추거나 내려갈 때)
            if (C("Wall_Cling_Loop") != null) S("Cling", "Wall_Cling_Loop", 1f);
            // 착지: 낮은 곳은 짧게 무릎만 굽혔다 펴고, 높은 곳은 깊게 웅크렸다 일어선다
            var landSoft = S("LandSoft", "Land_Soft", 1.7f);
            Exit(landSoft, loco, 0.75f, 0.18f);
            var landHard = S("LandHard", "Land_Hard", 1.25f);
            Exit(landHard, loco, 0.8f, 0.2f);
        }

        // 1층: 상체 (검기 휘두르기, 피격)
        var upper = new AnimatorStateMachine { name = "UpperBody", hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(upper, ctrl);
        var empty = upper.AddState("Empty");
        upper.defaultState = empty;
        var attack = upper.AddState("Attack");
        attack.motion = C("Sword_Attack");
        attack.speed = isEnemy ? 1.5f : 2.2f;
        Exit(attack, empty, 0.8f, 0.15f);
        if (!isEnemy)
        {
            // 검 연환: 1 내리베기 · 2 올려베기 · 3 마무리, 4~6은 같은 동작을 두 손으로 (종남). Blender make_combo_actions.
            // 속도는 PlayerAnimator가 AttackSpeed로 맞춘다
            for (int i = 1; i <= 6; i++)
            {
                var sl = upper.AddState("Slash" + i);
                sl.motion = C("Slash_" + i) ?? C("Slash_" + ((i - 1) % 3 + 1)) ?? C("Sword_Attack");
                sl.speedParameter = "AttackSpeed";
                sl.speedParameterActive = true;
                Exit(sl, empty, 0.95f, 0.12f);
            }
            // 문파 검법 (Blender sword_author.py). 상태 이름 = 동작 이름
            foreach (var n in AttackClipNames)
            {
                var c = C(n);
                if (c == null) continue;
                var st = upper.AddState(n);
                st.motion = c;
                st.speedParameter = "AttackSpeed";
                st.speedParameterActive = true;
                Exit(st, empty, 0.97f, 0.14f);
            }
        }
        var hit = upper.AddState("Hit");
        hit.motion = C("Hit_Chest");
        hit.speed = 1.3f;
        Exit(hit, empty, 0.85f, 0.1f);
        ctrl.AddLayer(new AnimatorControllerLayer
        {
            name = "UpperBody",
            defaultWeight = 1f,
            avatarMask = mask,
            blendingMode = AnimatorLayerBlendingMode.Override,
            stateMachine = upper,
        });

        if (!isEnemy)
        {
            // 2층: 같은 검법을 다리까지 (마스크 없음). 비중은 PlayerAnimator가 서 있을 때만 올린다
            var full = new AnimatorStateMachine { name = "FullBodyAttack", hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(full, ctrl);
            var fEmpty = full.AddState("Empty");
            full.defaultState = fEmpty;
            foreach (var n in AttackClipNames)
            {
                var c = C(n);
                if (c == null) continue;
                var st = full.AddState(n);
                st.motion = c;
                st.speedParameter = "AttackSpeed";
                st.speedParameterActive = true;
                Exit(st, fEmpty, 0.97f, 0.14f);
            }
            ctrl.AddLayer(new AnimatorControllerLayer
            {
                name = "FullBodyAttack",
                defaultWeight = 0f,
                blendingMode = AnimatorLayerBlendingMode.Override,
                stateMachine = full,
            });
        }

        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        Debug.Log($"[CharacterAnimationSetup] {path}: 동작 {clips.Count}개 ({string.Join(", ", clips.Keys)})");
        return ctrl;
    }

    static void SetTimeScales(BlendTree tree, params float[] scales)
    {
        var ch = tree.children;
        for (int i = 0; i < ch.Length && i < scales.Length; i++) ch[i].timeScale = scales[i];
        tree.children = ch;
    }

    static void Exit(AnimatorState from, AnimatorState to, float exitTime, float duration)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = true;
        t.exitTime = exitTime;
        t.duration = duration;
    }

    static bool ConfigureImporter(string fbx)
    {
        var mi = AssetImporter.GetAtPath(fbx) as ModelImporter;
        if (mi == null) { Debug.LogWarning($"[CharacterAnimationSetup] {fbx} 없음"); return false; }
        mi.animationType = ModelImporterAnimationType.Generic;
        mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        mi.bakeAxisConversion = true;
        mi.importAnimation = true;
        mi.importCameras = false;
        mi.importLights = false;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        var clips = mi.defaultClipAnimations.ToList();
        foreach (var c in clips)
        {
            string key = Key(c.name);
            c.name = key;
            c.loopTime = key.EndsWith("_Loop") || key == "Sword_Idle";
            c.lockRootRotation = c.lockRootHeightY = c.lockRootPositionXZ = true;
        }
        // 원본 동작에서 필요한 구간만 잘라 쓰는 동작 (프레임은 Blender 기준 1부터, 30fps)
        foreach (var (name, src, from, to, loop) in SubClips)
        {
            var b = clips.FirstOrDefault(c => c.name == src);
            if (b == null) continue;
            clips.Add(new ModelImporterClipAnimation
            {
                name = name,
                takeName = b.takeName,
                firstFrame = b.firstFrame + (from - 1),
                lastFrame = Mathf.Min(b.lastFrame, b.firstFrame + (to - 1)),
                loopTime = loop,
                lockRootRotation = true, lockRootHeightY = true, lockRootPositionXZ = true,
            });
        }
        mi.clipAnimations = clips.ToArray();
        mi.SaveAndReimport();
        return true;
    }

    static readonly (string name, string src, int from, int to, bool loop)[] SubClips =
    {
        ("Air_Tuck", "Jump_Start", 10, 13, true), // 무릎을 당긴 상승 자세
        ("Takeoff", "Jump_Start", 3, 12, false),  // 박차고 뛰어올라 무릎 당기기
        ("Flip", "Roll", 4, 28, false),           // 뛰어들어 한 바퀴 돌고 웅크림
        ("Land_Soft", "Jump_Land", 3, 18, false), // 무릎만 살짝 굽혔다 폄
        ("Land_Hard", "Jump_Land", 2, 30, false), // 깊게 웅크렸다 일어섬
    };

    static string Key(string clipName) => clipName.Split('|').Last();

    static Dictionary<string, AnimationClip> LoadClips(string fbx)
    {
        var map = new Dictionary<string, AnimationClip>();
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(fbx))
            if (o is AnimationClip c && !c.name.StartsWith("__preview__"))
                map[Key(c.name)] = c;
        return map;
    }

    /// <summary>spine_02 아래(가슴·팔·머리)만 켜는 Generic 마스크.</summary>
    static AvatarMask BuildUpperBodyMask(string fbx, string path)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
        var paths = new List<string>();
        foreach (var t in model.GetComponentsInChildren<Transform>(true))
            if (t != model.transform) paths.Add(AnimationUtility.CalculateTransformPath(t, model.transform));
        var mask = new AvatarMask { transformCount = paths.Count };
        for (int i = 0; i < paths.Count; i++)
        {
            mask.SetTransformPath(i, paths[i]);
            mask.SetTransformActive(i, paths[i].Contains("/spine_02"));
        }
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mask, path);
        return mask;
    }
}
