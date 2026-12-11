# 정파 무인(Player)과 마교도(Enemy)를 Quaternius UAL1 뼈대(CC0)에 입혀 애니메이션과 함께 내보낸다.
# 실행: blender --background --factory-startup --python Tools/Blender/make_characters.py -- Assets/Models
# 원본: Tools/Blender/Source/UAL1_Standard.fbx (Quaternius Universal Animation Library, CC0)
# 마교도 몸은 뼈마다 하나씩 붙는 저폴리 조각(강체 스키닝), 주인공은 player_outfit.py의 이어진 옷 메시. 정면은 Blender -Y.
import bpy
import bmesh, math, os, sys
from mathutils import Vector, Matrix, Quaternion

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = os.path.abspath(argv[0] if argv else "Assets/Models")
HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, "Source", "UAL1_Standard.fbx")
sys.path.insert(0, HERE)
import importlib
import player_outfit as PO  # 주인공 옷차림 2판·흔들림 뼈
importlib.reload(PO)
import anim_author as AA  # 주인공 전용 동작: 경공 도약·체공·벽 달려 오르기 (발 IK로 굽는다)
importlib.reload(AA)
import sword_author as SA  # 주인공 검법 12동작: 칼 궤적을 직접 설계해 굽는다 (예전 Mixamo 잘라 쓰기 대신)
importlib.reload(SA)
os.makedirs(OUT, exist_ok=True)

# Unity에서 쓸 동작만 남기고 이름을 짧게 바꾼다
KEEP = [
    "Idle_Loop", "Walk_Loop", "Jog_Fwd_Loop", "Sprint_Loop",
    "Jump_Start", "Jump_Loop", "Jump_Land", "Roll",
    "Sword_Attack", "Sword_Idle", "Punch_Cross", "Hit_Chest", "Death01",
]


def mat(name, rgb, rough=0.85, metal=0.0):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.diffuse_color = (rgb[0], rgb[1], rgb[2], 1.0)
    if m.node_tree:
        b = m.node_tree.nodes.get("Principled BSDF")
        if b:
            b.inputs["Base Color"].default_value = (rgb[0], rgb[1], rgb[2], 1.0)
            b.inputs["Roughness"].default_value = rough
            b.inputs["Metallic"].default_value = metal
    return m


class Builder:
    def __init__(self, arm):
        self.arm = arm
        self.parts = []
        mw = arm.matrix_world
        self.head = {b.name: mw @ b.head_local for b in arm.data.bones}
        self.tail = {b.name: mw @ b.tail_local for b in arm.data.bones}

    def _finish(self, o, bone, material):
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
        o.data.materials.clear()
        o.data.materials.append(material)
        vg = o.vertex_groups.new(name=bone)
        vg.add(list(range(len(o.data.vertices))), 1.0, "REPLACE")
        self.parts.append(o)
        return o

    def segment(self, bone, r1, r2, material, a=None, b=None, verts=10, scale_xy=(1, 1)):
        """뼈 머리→꼬리(또는 a→b)를 잇는 원뿔대."""
        p0 = a if a is not None else self.head[bone]
        p1 = b if b is not None else self.tail[bone]
        d = p1 - p0
        bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r1, radius2=r2, depth=d.length, location=(p0 + p1) / 2)
        o = bpy.context.active_object
        o.rotation_mode = "QUATERNION"
        o.rotation_quaternion = Vector((0, 0, 1)).rotation_difference(d.normalized())
        o.scale = (scale_xy[0], scale_xy[1], 1)
        return self._finish(o, bone, material)

    def box(self, bone, size, loc, material, rot=(0, 0, 0)):
        bpy.ops.mesh.primitive_cube_add(size=1, location=loc, rotation=rot)
        o = bpy.context.active_object
        o.scale = size
        return self._finish(o, bone, material)

    def panel(self, bone, top, bot, w1, w2, t, material, side=Vector((1, 0, 0))):
        """top(윗변 가운데)→bot(아랫변 가운데)로 내려가는 사다리꼴 판. 폭은 side 방향, 두께 t. 옷자락·깃 장식용"""
        down = bot - top
        s = side.normalized()
        n = s.cross(down).normalized() * (t / 2)
        v = []
        for p, w in ((top, w1), (bot, w2)):
            for sx in (-1, 1):
                for sn in (-1, 1):
                    v.append(tuple(p + s * (sx * w / 2) + n * sn))
        faces = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
        me = bpy.data.meshes.new("Panel")
        me.from_pydata(v, [], faces)
        bm = bmesh.new()
        bm.from_mesh(me)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(me)
        bm.free()
        o = bpy.data.objects.new("Panel", me)
        bpy.context.scene.collection.objects.link(o)
        bpy.ops.object.select_all(action="DESELECT")
        o.select_set(True)
        bpy.context.view_layer.objects.active = o
        return self._finish(o, bone, material)

    def sphere(self, bone, r, loc, material, scale=(1, 1, 1)):
        bpy.ops.mesh.primitive_uv_sphere_add(segments=12, ring_count=8, radius=r, location=loc)
        o = bpy.context.active_object
        o.scale = scale
        return self._finish(o, bone, material)

    def build(self, name):
        bpy.ops.object.select_all(action="DESELECT")
        for p in self.parts:
            p.select_set(True)
        bpy.context.view_layer.objects.active = self.parts[0]
        bpy.ops.object.join()
        body = bpy.context.active_object
        body.name = name
        body.data.name = name
        mod = body.modifiers.new("Armature", "ARMATURE")
        mod.object = self.arm
        body.parent = self.arm
        body.matrix_parent_inverse = self.arm.matrix_world.inverted()
        return body


# ---------------------------------------------------------------- 무협 전용 동작
# 원본 동작을 프레임마다 샘플링한 뒤, 관절을 "아마추어 공간" 축으로 돌려 새 동작을 만든다.
# 캐릭터는 -Y를 본다(load_rig에서 뼈대 회전을 없앤 뒤 기준). X축 +각도 = 윗부분은 앞으로(-Y), 아래로 늘어진 부분은 뒤로(+Y).
AX = Vector((1, 0, 0))


def _set_action(arm, act):
    arm.animation_data.action = act
    try:
        arm.animation_data.action_slot = act.slots[0]
    except Exception:
        pass


def _rotate_about_joint(arm, bone, axis, deg):
    pb = arm.pose.bones[bone]
    M = pb.matrix.copy()
    T = Matrix.Translation(M.translation)
    pb.matrix = T @ Matrix.Rotation(math.radians(deg), 4, axis) @ T.inverted() @ M
    bpy.context.view_layer.update()


def derive(arm, new_name, base_name, frames, edits, steady=None):
    """base 동작의 frames를 샘플링하고 edits=[(뼈, 축, 각도)]를 부모→자식 순서로 적용해 new_name 동작으로 굽는다."""
    base = bpy.data.actions[base_name]
    scene = bpy.context.scene
    bones = [b for b, _, _ in edits]
    touched = list(dict.fromkeys(bones))
    samples = []
    for f in frames:
        _set_action(arm, base)
        scene.frame_set(f)
        for b, ax, deg in edits:
            _rotate_about_joint(arm, b, ax, deg)
        samples.append({b: (arm.pose.bones[b].rotation_mode, arm.pose.bones[b].rotation_quaternion.copy(), arm.pose.bones[b].rotation_euler.copy()) for b in touched})
    # steady={뼈: 비율}: 프레임마다 흔들리는 회전을 평균 쪽으로 당겨 흔들림을 줄인다 (팔을 뒤로 고정하는 데 사용)
    for b, w in (steady or {}).items():
        qs = [smp[b][1] for smp in samples]
        mean = Quaternion((0, 0, 0, 0))
        for q in qs:
            mean = mean + (q if q.dot(qs[0]) >= 0 else -q)
        mean.normalize()
        for smp in samples:
            mode, q, e = smp[b]
            q2 = q.slerp(mean, w)
            smp[b] = (mode, q2, q2.to_euler(e.order) if mode != "QUATERNION" else e)
    act = base.copy()
    act.name = new_name
    act.use_fake_user = True
    # 원본 구간 [frames[0], frames[-1]]만 남기고 1번 프레임부터 시작하도록 옮긴다
    shift = frames[0] - 1
    for fc in _fcurves(act):
        pts = [(k.co.x - shift, k.co.y) for k in fc.keyframe_points if frames[0] - 0.01 <= k.co.x <= frames[-1] + 0.01]
        while len(fc.keyframe_points):
            fc.keyframe_points.remove(fc.keyframe_points[0])
        for x, y in pts:
            fc.keyframe_points.insert(x, y)
    _set_action(arm, act)
    for i in range(len(frames)):
        out_f = i + 1
        for b in touched:
            mode, q, e = samples[i][b]
            pb = arm.pose.bones[b]
            if mode == "QUATERNION":
                pb.rotation_quaternion = q
                pb.keyframe_insert("rotation_quaternion", frame=out_f)
            else:
                pb.rotation_euler = e
                pb.keyframe_insert("rotation_euler", frame=out_f)
    act.use_frame_range = True
    act.frame_start = 1
    act.frame_end = max(2, len(frames))
    print("[make_characters] derived", new_name, "from", base_name, len(frames), "frames")
    return act


def _fcurves(act):  # Blender 4.4+ 레이어 동작과 예전 동작 모두
    try:
        return list(act.fcurves)
    except Exception:
        out = []
        for layer in act.layers:
            for strip in layer.strips:
                for bag in strip.channelbags:
                    out.extend(bag.fcurves)
        return out


def bake(arm, new_name, base_name, frames, edits=()):
    """base 동작을 frames 순서대로(거꾸로·건너뛰기 가능) 모든 뼈를 샘플링해 새 동작으로 굽는다.
    edits=[(뼈, 축, 각도)]는 매 프레임 아마추어 공간에서 더한다."""
    base = bpy.data.actions[base_name]
    scene = bpy.context.scene
    samples = []
    for f in frames:
        _set_action(arm, base)
        scene.frame_set(f)
        for bn, ax, deg in edits:
            _rotate_about_joint(arm, bn, ax, deg)
        samples.append({pb.name: (pb.location.copy(), pb.rotation_quaternion.copy(), pb.rotation_euler.copy()) for pb in arm.pose.bones})
    act = bpy.data.actions.new(new_name)
    act.use_fake_user = True
    _set_action(arm, act)
    for i, smp in enumerate(samples):
        for pb in arm.pose.bones:
            loc, q, e = smp[pb.name]
            pb.location = loc
            pb.keyframe_insert("location", frame=i + 1)
            if pb.rotation_mode == "QUATERNION":
                pb.rotation_quaternion = q
                pb.keyframe_insert("rotation_quaternion", frame=i + 1)
            else:
                pb.rotation_euler = e
                pb.keyframe_insert("rotation_euler", frame=i + 1)
    act.use_frame_range = True
    act.frame_start = 1
    act.frame_end = max(2, len(frames))
    print("[make_characters] baked", new_name, "from", base_name, len(frames), "frames")
    return act


AZ = Vector((0, 0, 1))
# 칼자루에서 왼손이 쥐는 자리: T자 자세에서 오른손 손바닥 중심 + Y 0.15 (칼날은 -Y로 뻗는다. make_body와 맞출 것)
LEFT_GRIP_OFFSET = Vector((0, 0.15, 0))


def bake_two_hand(arm, new_name, src_name):
    """한손 동작 src_name을 그대로 두고, 왼팔을 IK로 칼자루(오른손 바로 아래)에 붙여 양손 쥐기 동작으로 굽는다."""
    P = arm.pose.bones
    rb = arm.data.bones["hand_r"]
    grip_rest = rb.head_local.lerp(rb.tail_local, 0.45) + LEFT_GRIP_OFFSET
    grip_local = rb.matrix_local.inverted() @ grip_rest   # 오른손 뼈 공간의 왼손 자리
    # 왼손 뼈 머리(손목)를 손 중심보다 손목 쪽으로 당겨 둔다
    lb = arm.data.bones["hand_l"]
    wrist_back = (lb.head_local - lb.head_local.lerp(lb.tail_local, 0.45)).length

    tgt = bpy.data.objects.new("grip_target", None)
    pole = bpy.data.objects.new("elbow_pole", None)
    bpy.context.scene.collection.objects.link(tgt)
    bpy.context.scene.collection.objects.link(pole)
    ik = P["lowerarm_l"].constraints.new("IK")
    ik.target = tgt
    ik.pole_target = pole
    ik.pole_angle = math.radians(-90)
    ik.chain_count = 2
    src = bpy.data.actions[src_name]
    n = int(src.frame_end)
    scene = bpy.context.scene
    samples = []
    for f in range(1, n + 1):
        _set_action(arm, src)
        ik.mute = True
        scene.frame_set(f)
        bpy.context.view_layer.update()
        hr = P["hand_r"].matrix
        grip = hr @ grip_local
        # 손목은 칼자루를 따라 칼날 반대쪽(자루 끝)으로 조금 더
        along = (hr.to_3x3() @ (rb.matrix_local.inverted().to_3x3() @ Vector((0, 1, 0)))).normalized()
        tgt.location = grip + along * wrist_back * 0.3
        # 팔꿈치는 몸 바깥 아래쪽으로
        sh = P["upperarm_l"].head
        pole.location = (sh + grip) / 2 + Vector((0.35, 0, -0.45))
        ik.mute = False
        bpy.context.view_layer.update()
        m_up = P["upperarm_l"].matrix.copy()
        m_low = P["lowerarm_l"].matrix.copy()
        # 왼손은 오른손과 같은 방향으로 자루를 감싼다
        m_hand = hr.to_3x3().to_4x4()
        ik.mute = True
        bpy.context.view_layer.update()
        P["upperarm_l"].matrix = m_up
        bpy.context.view_layer.update()
        P["lowerarm_l"].matrix = m_low
        bpy.context.view_layer.update()
        m_hand.translation = P["hand_l"].matrix.translation
        P["hand_l"].matrix = m_hand
        bpy.context.view_layer.update()
        samples.append({pb.name: (pb.location.copy(), pb.rotation_quaternion.copy(), pb.rotation_euler.copy()) for pb in P})
    P["lowerarm_l"].constraints.remove(ik)
    bpy.data.objects.remove(tgt, do_unlink=True)
    bpy.data.objects.remove(pole, do_unlink=True)
    act = bpy.data.actions.new(new_name)
    act.use_fake_user = True
    _set_action(arm, act)
    for i, smp in enumerate(samples):
        for pb in P:
            loc, q, e = smp[pb.name]
            pb.location = loc
            pb.keyframe_insert("location", frame=i + 1)
            if pb.rotation_mode == "QUATERNION":
                pb.rotation_quaternion = q
                pb.keyframe_insert("rotation_quaternion", frame=i + 1)
            else:
                pb.rotation_euler = e
                pb.keyframe_insert("rotation_euler", frame=i + 1)
    act.use_frame_range = True
    act.frame_start = 1
    act.frame_end = max(2, n)
    print("[make_characters] two-hand", new_name, "from", src_name, n, "frames")
    return act


def make_combo_actions(arm):
    # 원본 검 휘두르기(Sword_Attack): 1~10 검을 어깨 뒤로 들어 올림, 10~14 크게 내리벰, 14~26 자세 유지, 이후 돌아옴.
    # 1타 내리베기: 들어 올린 자세에서 바로 내리벤 뒤 짧게 멈춤
    bake(arm, "Slash_1", "Sword_Attack", [5, 7, 9, 10, 11, 12, 13, 14, 15, 17, 20, 23])
    # 2타 올려베기: 같은 구간을 거꾸로 — 낮게 뻗은 검을 비스듬히 끌어올려 어깨 뒤로. 상체를 반대쪽으로 비틀어 궤적을 바꾼다
    bake(arm, "Slash_2", "Sword_Attack", [20, 16, 14, 13, 12, 11, 10, 9, 8, 7, 7, 7],
         [("spine_02", AZ, -18), ("spine_03", AZ, -14)])
    # 3타 마무리: 더 크게 들어 올렸다가 깊게 벤다 (게임에서 몸 전체를 한 바퀴 돌려 회전베기로 보인다)
    bake(arm, "Slash_3", "Sword_Attack", [1, 3, 5, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 18, 20, 22, 24, 26])
    # 종남 양손 검법: 같은 궤적을 왼손까지 칼자루에 얹어 두 손으로 내리친다
    for i in (1, 2, 3):
        bake_two_hand(arm, f"Slash_{i + 3}", f"Slash_{i}")


# ---------------------------------------------------------------- Mixamo 검 동작 옮겨 굽기
# 사용자가 받아 둔 Mixamo 동작(Tools/Blender/Source/Mixamo)을 이 캐릭터 뼈대로 옮긴다.
# 두 뼈대 모두 쉬는 자세가 T자이므로, 뼈마다 "쉬는 자세에서 얼마나 돌았는가(월드 기준)"를 그대로 옮긴다.
MIXAMO_DIR = os.path.join(HERE, "Source", "Mixamo")
MX_MAP = [  # (Mixamo, 이 뼈대) — 부모가 먼저
    ("Hips", "pelvis"), ("Spine", "spine_01"), ("Spine1", "spine_02"), ("Spine2", "spine_03"),
    ("Neck", "neck_01"), ("Head", "Head"),
    ("LeftShoulder", "clavicle_l"), ("LeftArm", "upperarm_l"), ("LeftForeArm", "lowerarm_l"), ("LeftHand", "hand_l"),
    ("RightShoulder", "clavicle_r"), ("RightArm", "upperarm_r"), ("RightForeArm", "lowerarm_r"), ("RightHand", "hand_r"),
    ("LeftUpLeg", "thigh_l"), ("LeftLeg", "calf_l"), ("LeftFoot", "foot_l"), ("LeftToeBase", "ball_l"),
    ("RightUpLeg", "thigh_r"), ("RightLeg", "calf_r"), ("RightFoot", "foot_r"), ("RightToeBase", "ball_r"),
]
# 연환에 쓰는 동작: (새 이름, Mixamo 파일, 시작 초, 끝 초). 시작~끝은 원본 동작에서 잘라 쓰는 구간
# (준비 동작 끝무렵 → 칼이 가장 빠른 순간 → 짧은 마무리). 구간은 mixamo_segments()가 칼끝 속도로 정한다.
MX_CLIPS = [
    # 화산 — 빠른 한손 연격 5타 (마지막은 크게 휘돌아 찌르듯 들어감)
    ("Atk_H1", "sword and shield attack (4)"),
    ("Atk_H2", "sword and shield slash"),
    ("Atk_H3", "X Bot@Stable Sword Outward Slash"),
    ("Atk_H4", "sword and shield slash (5)"),
    ("Atk_H5", "sword and shield attack (3)"),
    # 종남 — 무거운 양손 3타
    ("Atk_J1", "great sword attack"),
    ("Atk_J2", "great sword slash (3)"),
    ("Atk_J3", "great sword slash"),
    # 무당 — 흐르듯 이어지는 4타 (끝없이 돈다)
    ("Atk_M1", "X Bot@Stable Sword Outward Slash"),
    ("Atk_M2", "sword and shield slash (4)"),
    ("Atk_M3", "sword and shield slash (3)"),
    ("Atk_M4", "great sword high spin attack"),
]
TWO_HAND = ("Atk_J1", "Atk_J2", "Atk_J3", "Atk_M4")
OUT_FPS = 30
MX_REPORT = {}


def _rot(m):
    q = m.to_3x3().normalized().to_quaternion()
    return q.to_matrix()


def retarget_mixamo(arm, new_name, fbx_name, pre=0.42, post=0.3):
    """Mixamo 동작 하나를 읽어 칼끝(오른손) 속도가 가장 빠른 순간 앞뒤 구간만 이 뼈대로 옮겨 굽는다.
    pre: 그 순간 이전(준비 동작), post: 이후(마무리). 결과 동작은 30fps, 1번 프레임부터."""
    path = os.path.join(MIXAMO_DIR, fbx_name + ".fbx")
    before_objs = set(bpy.data.objects)
    before_acts = set(bpy.data.actions)
    bpy.ops.import_scene.fbx(filepath=path)
    new_objs = [o for o in bpy.data.objects if o not in before_objs]
    src = next(o for o in new_objs if o.type == "ARMATURE")
    act = next(a for a in bpy.data.actions if a not in before_acts)
    src.animation_data_create()
    src.animation_data.action = act
    try:
        src.animation_data.action_slot = act.slots[0]
    except Exception:
        pass
    scene = bpy.context.scene
    fps = scene.render.fps
    src_fps = 60 if "X Bot@" in fbx_name else 30   # Stable·Thrust 동작은 60fps로 받은 파일
    f0, f1 = int(act.frame_range[0]), int(act.frame_range[1])
    SP = src.pose.bones
    Ms = src.matrix_world

    def mx(n):
        return SP["mixamorig:" + n]

    # 1) 오른손 속도가 가장 빠른 프레임 (= 칼이 맞는 순간)
    prev, best, best_f = None, -1.0, f0
    for fr in range(f0, f1 + 1):
        scene.frame_set(fr)
        h = Ms @ mx("RightHand").head
        if prev is not None:
            sp = (h - prev).length
            if sp > best:
                best, best_f = sp, fr
        prev = h
    t_peak = (best_f - f0) / src_fps
    t0 = max(0.0, t_peak - pre)
    t1 = min((f1 - f0) / src_fps, t_peak + post)
    n = max(2, int(round((t1 - t0) * OUT_FPS)) + 1)

    # 2) 쉬는 자세(T자) 기준값
    src_rest = {m: _rot(Ms @ src.data.bones["mixamorig:" + m].matrix_local) for m, _ in MX_MAP}
    tgt_rest = {t: _rot(arm.matrix_world @ arm.data.bones[t].matrix_local) for _, t in MX_MAP}
    hips_rest = Ms @ src.data.bones["mixamorig:Hips"].head_local
    pel_rest = arm.matrix_world @ arm.data.bones["pelvis"].head_local
    scale = pel_rest.z / max(0.01, hips_rest.z)
    P = arm.pose.bones

    # 3) 몸통(엉덩이)이 도는 각도: 한 바퀴 도는 동작은 게임 코드(Spin)가 몸을 돌리므로 여기서는 빼 둔다
    def hips_yaw(world_rot):
        f = (world_rot @ src_rest["Hips"].inverted()) @ Vector((0, -1, 0))
        return math.atan2(f.x, -f.y)
    yaws, prev_y, acc = [], None, 0.0
    for i in range(n):
        sf = f0 + (t0 + i / OUT_FPS) * src_fps
        scene.frame_set(int(sf), subframe=sf - int(sf))
        y = hips_yaw(_rot(Ms @ mx("Hips").matrix))
        if prev_y is not None:
            d = (y - prev_y + math.pi) % (2 * math.pi) - math.pi
            acc += d
        prev_y = y
        yaws.append(acc)
    sweep = math.degrees(max(yaws) - min(yaws))
    strip_yaw = sweep > 200
    # 4) 프레임마다 옮기기
    samples = []
    for i in range(n):
        t = t0 + i / OUT_FPS
        sf = f0 + t * src_fps
        scene.frame_set(int(sf), subframe=sf - int(sf))
        C = Matrix.Rotation(-yaws[i], 3, "Z") if strip_yaw else Matrix.Identity(3)
        world = {m: C @ _rot(Ms @ mx(m).matrix) for m, _ in MX_MAP}
        hips = Ms @ mx("Hips").head
        arm.animation_data.action = None
        for pb in P:
            pb.matrix_basis = Matrix.Identity(4)
        bpy.context.view_layer.update()
        for m, tname in MX_MAP:
            delta = world[m] @ src_rest[m].inverted()
            R = delta @ tgt_rest[tname]
            pb = P[tname]
            M = R.to_4x4()
            M.translation = pb.matrix.translation
            if tname == "pelvis":
                d = (hips - hips_rest) * scale
                # 제자리에서 휘두른다: 앞뒤·좌우 이동은 버리고(이동은 게임 코드가 함) 높낮이만 남긴다
                M.translation = pel_rest + Vector((0, 0, d.z))
            pb.matrix = M
            bpy.context.view_layer.update()
        samples.append({tname: (P[tname].location.copy(), P[tname].rotation_quaternion.copy(), P[tname].rotation_euler.copy())
                        for _, tname in MX_MAP})
    # 5) 새 동작으로 굽기
    out = bpy.data.actions.new(new_name)
    out.use_fake_user = True
    _set_action(arm, out)
    for pb in P:
        pb.matrix_basis = Matrix.Identity(4)
    for i, smp in enumerate(samples):
        for tname, (loc, q, e) in smp.items():
            pb = P[tname]
            pb.location = loc
            pb.keyframe_insert("location", frame=i + 1)
            if pb.rotation_mode == "QUATERNION":
                pb.rotation_quaternion = q
                pb.keyframe_insert("rotation_quaternion", frame=i + 1)
            else:
                pb.rotation_euler = e
                pb.keyframe_insert("rotation_euler", frame=i + 1)
    out.use_frame_range = True
    out.frame_start = 1
    out.frame_end = n
    # 정리: 가져온 Mixamo 오브젝트·동작 지우기
    for o in new_objs:
        bpy.data.objects.remove(o, do_unlink=True)
    bpy.data.actions.remove(act)
    impact = (t_peak - t0) / max(1e-3, (n - 1) / OUT_FPS)
    MX_REPORT[new_name] = ((n - 1) / OUT_FPS, impact, strip_yaw)
    print(f"[make_characters] mixamo {new_name} <- {fbx_name}: {n} frames, {(n - 1) / OUT_FPS:.2f}s, impact at {impact:.2f}, 몸통 회전 {sweep:.0f}도{' (뺌)' if strip_yaw else ''}")
    return out


def make_mixamo_actions(arm):
    if not os.path.isdir(MIXAMO_DIR):
        print("[make_characters] Mixamo 폴더 없음 — 건너뜀")
        return
    for new_name, fbx in MX_CLIPS:
        pre, post = 0.42, 0.3
        if new_name in ("Atk_J3", "Atk_M4", "Atk_H5"):
            pre, post = 0.55, 0.35   # 마무리는 준비 동작을 조금 더 길게 (힘이 실려 보이게)
        retarget_mixamo(arm, new_name, fbx, pre, post)
    for name in TWO_HAND:
        if name in bpy.data.actions:
            src = bpy.data.actions[name]
            src.name = name + "_raw"
            bake_two_hand(arm, name, name + "_raw")
            bpy.data.actions.remove(bpy.data.actions[name + "_raw"])
    # 게임이 칼 맞는 순간을 동작에 맞추도록: 이름 길이(초) 맞는순간(0~1) 회전뺌(0/1)
    rep = os.path.join(os.path.dirname(OUT), "Resources", "AttackClips.txt")
    os.makedirs(os.path.dirname(rep), exist_ok=True)
    with open(rep, "w", encoding="utf-8") as fp:
        for k, (ln, imp, sy) in MX_REPORT.items():
            fp.write(f"{k} {ln:.4f} {imp:.4f} {int(sy)}" + "\n")
    print("[make_characters] wrote", rep)


def _fcurve_owners(act):
    """(fcurve를 지울 수 있는 컬렉션, fcurve) 목록. 레이어 동작과 예전 동작 모두."""
    try:
        return [(act.fcurves, fc) for fc in list(act.fcurves)]
    except Exception:
        out = []
        for layer in act.layers:
            for strip in layer.strips:
                for bag in strip.channelbags:
                    out.extend((bag.fcurves, fc) for fc in list(bag.fcurves))
        return out


def make_custom_actions(arm):
    # 경공 달리기: 질주 동작에서 상체를 숙이고, 고개는 앞을 보고, 두 팔(검 든 손 포함)을 뒤로 젖혀 바람을 가르듯
    derive(arm, "Qinggong_Run_Loop", "Sprint_Loop", list(range(1, 22)), [
        ("spine_01", AX, 9), ("spine_02", AX, 10), ("spine_03", AX, 8),
        ("neck_01", AX, -14), ("Head", AX, -10),
        ("upperarm_l", AX, 48), ("upperarm_r", AX, 48),
        ("lowerarm_l", AX, -15), ("lowerarm_r", AX, -15),
    ], steady={"upperarm_l": 0.7, "upperarm_r": 0.7, "lowerarm_l": 0.6, "lowerarm_r": 0.6})


def load_rig(with_mixamo=True):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=SRC)
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    # 원본 뼈대 오브젝트는 Z축으로 180° 돌아 있어 실제 정면이 월드 +Y가 된다.
    # 몸 조각·정면 표시는 -Y를 정면으로 붙이므로, 회전을 없애 아마추어 공간 = 월드로 맞춘다 (뒤로 달리던 원인)
    arm.rotation_euler = (0.0, 0.0, 0.0)
    bpy.context.view_layer.update()
    for o in list(bpy.data.objects):
        if o.type == "MESH":
            bpy.data.objects.remove(o, do_unlink=True)
    # 동작 정리
    for act in list(bpy.data.actions):
        short = act.name.split("|")[-1]
        if short in KEEP:
            act.name = short
            act.use_fake_user = True
        else:
            bpy.data.actions.remove(act)
    # 원본 동작마다 뼈대 '오브젝트' 회전(Z 180°) 키가 들어 있다. 남겨 두면 동작이 재생될 때마다
    # 몸 전체가 쉬는 자세와 반대로 돌아, 쉬는 자세 기준으로 붙인 칼·옷 장식과 어긋난다 (검이 뒤로 꽂혀 보이던 원인).
    # 뼈 키만 남긴다.
    for act in bpy.data.actions:
        for coll, fc in _fcurve_owners(act):
            if not fc.data_path.startswith("pose.bones"):
                coll.remove(fc)
    if arm.animation_data is None:
        arm.animation_data_create()
    make_custom_actions(arm)
    make_combo_actions(arm)
    if with_mixamo:
        make_mixamo_actions(arm)
    arm.animation_data.action = None
    # 쉬는 자세(T자)에서 조각을 붙인다
    for pb in arm.pose.bones:
        pb.matrix_basis = Matrix.Identity(4)
    bpy.context.view_layer.update()
    return arm


def mid(a, b, t=0.5):
    return a.lerp(b, t)


def make_body(B, pal, enemy):
    H, T = B.head, B.tail
    robe, trim, dark, skin, hair = pal["robe"], pal["trim"], pal["dark"], pal["skin"], pal["hair"]

    # 다리: 바지 + 장화
    for s in ("l", "r"):
        B.segment(f"thigh_{s}", 0.095, 0.08, pal["pants"])
        B.segment(f"calf_{s}", 0.075, 0.065, pal["pants"])
        foot = H[f"foot_{s}"]
        if not enemy:
            # 종아리 중간까지 올라오는 갈색 가죽 장화 + 감은 끈
            ca, ft = H[f"calf_{s}"], H[f"foot_{s}"]
            B.segment(f"calf_{s}", 0.078, 0.072, pal["leather"], a=mid(ca, ft, 0.45), b=ft + Vector((0, 0, -0.02)))
            for t in (0.55, 0.72, 0.88):
                B.segment(f"calf_{s}", 0.081, 0.081, pal["wrap"], a=mid(ca, ft, t), b=mid(ca, ft, t + 0.04))
            B.box(f"foot_{s}", (0.12, 0.26, 0.11), foot + Vector((0, -0.07, -0.045)), pal["leather"])
            B.box(f"foot_{s}", (0.125, 0.265, 0.025), foot + Vector((0, -0.07, -0.095)), pal["wrap"])
        else:
            B.box(f"foot_{s}", (0.12, 0.26, 0.12), foot + Vector((0, -0.07, -0.04)), dark)
        # 도포 자락(허벅지에 붙어 걸을 때 함께 흔들림)
        th, ca = H[f"thigh_{s}"], H[f"calf_{s}"]
        side = 1 if s == "l" else -1
        # 종아리 중간까지 내려오며 아래로 넓어지는 앞·뒤·옆 자락. 앞자락 안쪽 가장자리와 밑단에 청색 단
        bz = mid(ca, H[f"foot_{s}"], 0.4).z
        X, Y, up = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 0.055))
        t = 0.022
        for fy, w1, w2 in ((-1, 0.17, 0.23), (1, 0.18, 0.24)):
            top = Vector((th.x + side * 0.02, th.y + fy * 0.105, th.z - 0.02))
            bot = Vector((th.x + side * 0.045, th.y + fy * 0.135, bz))
            B.panel(f"thigh_{s}", top, bot, w1, w2, t, robe, side=X)
            B.panel(f"thigh_{s}", bot + up, bot, w2 + 0.004, w2 + 0.004, t + 0.008, trim, side=X)
            if fy < 0:  # 앞자락 여밈 선
                edge = Vector((0, fy * 0.003, 0))
                B.panel(f"thigh_{s}", top - X * side * (w1 / 2 - 0.016) + edge, bot - X * side * (w2 / 2 - 0.016) + edge, 0.032, 0.032, t + 0.006, trim, side=X)
        top = Vector((th.x + side * 0.115, th.y, th.z - 0.02))
        bot = Vector((th.x + side * 0.155, th.y, bz))
        B.panel(f"thigh_{s}", top, bot, 0.19, 0.25, t, robe, side=Y)
        B.panel(f"thigh_{s}", bot + up, bot, 0.254, 0.254, t + 0.008, trim, side=Y)

    # 허리·몸통
    pel = H["pelvis"]
    B.segment("pelvis", 0.2, 0.17, robe, a=pel + Vector((0, 0, -0.12)), b=H["spine_01"], scale_xy=(1.1, 0.85))
    B.segment("spine_01", 0.17, 0.18, trim, a=H["spine_01"] + Vector((0, 0, -0.03)), b=H["spine_01"] + Vector((0, 0, 0.08)), scale_xy=(1.15, 0.9))
    B.segment("spine_02", 0.17, 0.2, robe, a=H["spine_02"] - Vector((0, 0, 0.05)), b=H["spine_03"], scale_xy=(1.15, 0.85))
    B.segment("spine_03", 0.2, 0.17, robe, a=H["spine_03"], b=H["neck_01"], scale_xy=(1.3, 0.85))
    if not enemy:
        # 여민 깃: 양쪽에서 가슴 가운데로 모이는 V자 청색 깃
        for side in (1, -1):
            B.box("spine_03", (0.05, 0.02, 0.26), H["spine_03"] + Vector((side * 0.055, -0.165, 0.06)), trim, rot=(0, math.radians(side * 24), 0))
        # 청색 허리끈 위에 갈색 가죽 허리띠와 놋쇠 버클, 앞으로 늘어진 허리끈 꼬리
        sp = H["spine_01"]
        B.segment("spine_01", 0.185, 0.185, pal["leather"], a=sp + Vector((0, 0, -0.065)), b=sp + Vector((0, 0, -0.03)), scale_xy=(1.15, 0.9))
        B.box("spine_01", (0.07, 0.02, 0.05), sp + Vector((0, -0.17, -0.045)), pal["brass"])
        B.box("pelvis", (0.05, 0.02, 0.3), pel + Vector((-0.07, -0.19, -0.1)), trim, rot=(0, math.radians(6), 0))
        B.box("pelvis", (0.04, 0.02, 0.24), pel + Vector((-0.02, -0.19, -0.08)), trim, rot=(0, math.radians(-4), 0))
    else:
        for s, side in (("l", 1), ("r", -1)):
            B.box(f"clavicle_{s}", (0.24, 0.28, 0.08), H[f"upperarm_{s}"] + Vector((side * 0.02, 0, 0.08)), dark)

    # 팔: 넓은 소매
    for s in ("l", "r"):
        B.segment(f"upperarm_{s}", 0.075, 0.085, robe)
        if not enemy:
            uh, ut = H[f"upperarm_{s}"], T[f"upperarm_{s}"]
            B.segment(f"upperarm_{s}", 0.088, 0.09, trim, a=mid(uh, ut, 0.04), b=mid(uh, ut, 0.13))
            lh, lt = H[f"lowerarm_{s}"], T[f"lowerarm_{s}"]
            B.segment(f"lowerarm_{s}", 0.085, 0.09, robe, a=lh, b=mid(lh, lt, 0.5))
            B.segment(f"lowerarm_{s}", 0.092, 0.092, trim, a=mid(lh, lt, 0.44), b=mid(lh, lt, 0.52))
            B.segment(f"lowerarm_{s}", 0.068, 0.062, pal["leather"], a=mid(lh, lt, 0.5), b=lt)
            for t in (0.62, 0.8):
                B.segment(f"lowerarm_{s}", 0.07, 0.07, pal["wrap"], a=mid(lh, lt, t), b=mid(lh, lt, t + 0.05))
        else:
            B.segment(f"lowerarm_{s}", 0.085, 0.13, robe)
            B.segment(f"lowerarm_{s}", 0.132, 0.132, trim, a=T[f"lowerarm_{s}"].lerp(H[f"lowerarm_{s}"], 0.08), b=T[f"lowerarm_{s}"])
        B.sphere(f"hand_{s}", 0.055, mid(H[f"hand_{s}"], T[f"hand_{s}"], 0.5), skin, scale=(1.3, 0.9, 0.7))

    # 목·머리
    B.segment("neck_01", 0.055, 0.055, skin, a=H["neck_01"], b=H["Head"] + Vector((0, 0, 0.03)))
    head_c = H["Head"] + Vector((0, -0.01, 0.11))
    B.sphere("Head", 0.12, head_c, skin, scale=(0.95, 1.0, 1.1))
    if not enemy:
        B.sphere("Head", 0.128, head_c + Vector((0, 0.02, 0.05)), hair, scale=(1, 1, 0.75))
        B.segment("Head", 0.126, 0.126, trim, a=head_c + Vector((0, 0.005, 0.035)), b=head_c + Vector((0, 0.005, 0.065)), verts=14)
        B.sphere("Head", 0.055, head_c + Vector((0, 0.03, 0.17)), hair)
        B.sphere("Head", 0.118, head_c + Vector((0, 0.035, -0.015)), hair, scale=(0.98, 0.9, 0.92))  # 뒷머리
        for side in (1, -1):
            B.box("Head", (0.018, 0.035, 0.085), head_c + Vector((side * 0.104, -0.05, -0.006)), hair, rot=(math.radians(-8), math.radians(side * 4), 0))  # 옆머리 (관자놀이에서 광대까지)
            B.box("Head", (0.03, 0.012, 0.019), head_c + Vector((side * 0.042, -0.108, -0.01)), pal["eye"])  # 눈
            B.box("Head", (0.046, 0.012, 0.011), head_c + Vector((side * 0.046, -0.105, 0.022)), hair, rot=(0, math.radians(-side * 12), 0))  # 눈썹 (안쪽이 낮게 = 결연한 눈매)
        B.box("Head", (0.018, 0.02, 0.03), head_c + Vector((0, -0.121, -0.035)), skin)  # 코
        # 뒤로 길게 늘어진 머리띠 끈 두 가닥
        # (매듭은 뒤통수, 끈은 뒤·아래로: X축 +각도면 위쪽 끝이 앞으로 가므로 아래쪽 끝이 뒤로 늘어진다)
        B.box("Head", (0.035, 0.015, 0.3), head_c + Vector((0.035, 0.2, -0.08)), trim, rot=(math.radians(32), math.radians(8), 0))
        B.box("Head", (0.03, 0.015, 0.24), head_c + Vector((-0.02, 0.185, -0.06)), trim, rot=(math.radians(22), math.radians(-10), 0))
    else:
        B.segment("Head", 0.17, 0.03, robe, a=head_c + Vector((0, 0.02, -0.04)), b=head_c + Vector((0, 0.04, 0.3)))
        B.box("Head", (0.2, 0.04, 0.11), head_c + Vector((0, -0.115, 0.0)), pal["mask"])
        B.box("Head", (0.15, 0.02, 0.022), head_c + Vector((0, -0.137, 0.015)), pal["trim"])

    # 오른손 무기. T자 자세에서 엄지가 앞(-Y)을 보므로 칼날은 -Y 방향
    hand = mid(H["hand_r"], T["hand_r"], 0.45)
    steel = pal["steel"]
    if not enemy:
        # 기준 그림의 직검(劍). 칼날 폭은 X, 두께는 Z, 칼끝은 -Y
        Yd = Vector((0, 1, 0))
        brass, wrap = pal["brass"], pal["wrap"]
        B.segment("hand_r", 0.021, 0.021, dark, a=hand + Yd * -0.075, b=hand + Yd * 0.205, verts=8)       # 손잡이 (두 손으로 쥘 만큼)
        for k in range(6):                                                                                 # 감은 끈
            y = -0.055 + k * 0.045
            B.segment("hand_r", 0.0235, 0.0235, wrap, a=hand + Yd * y, b=hand + Yd * (y + 0.016), verts=8)
        B.segment("hand_r", 0.026, 0.03, brass, a=hand + Yd * 0.2, b=hand + Yd * 0.235, verts=8)          # 자루끝
        B.sphere("hand_r", 0.022, hand + Yd * 0.245, brass, scale=(1, 0.8, 1))
        pom = hand + Yd * 0.25
        B.box("hand_r", (0.007, 0.007, 0.07), pom + Vector((0, 0.008, -0.045)), pal["tassel"])             # 수술 끈
        B.sphere("hand_r", 0.014, pom + Vector((0, 0.008, -0.085)), pal["jade"])                           # 옥구슬
        B.segment("hand_r", 0.007, 0.026, pal["tassel"], a=pom + Vector((0, 0.008, -0.095)), b=pom + Vector((0, 0.008, -0.22)), verts=6)  # 붉은 수술
        g = hand + Yd * -0.092
        B.box("hand_r", (0.055, 0.04, 0.05), g, brass)                                                     # 코등이 가운데 (금)
        for side in (1, -1):                                                                               # 칼끝 쪽으로 휜 옥 날개 + 금 테
            B.box("hand_r", (0.062, 0.026, 0.034), g + Vector((side * 0.048, -0.014, 0)), pal["jade"], rot=(0, 0, math.radians(-24 * side)))
            B.box("hand_r", (0.014, 0.03, 0.038), g + Vector((side * 0.074, -0.026, 0)), brass, rot=(0, 0, math.radians(-24 * side)))
        for fz in (1, -1):                                                                                 # 양면에 옥
            B.box("hand_r", (0.024, 0.024, 0.008), g + Vector((0, 0, fz * 0.026)), pal["jade"], rot=(0, 0, math.radians(45)))
        B.segment("hand_r", 0.03, 0.026, brass, a=hand + Yd * -0.112, b=hand + Yd * -0.13, verts=4, scale_xy=(1, 0.45))   # 칼날 밑 테
        B.segment("hand_r", 0.026, 0.021, steel, a=hand + Yd * -0.13, b=hand + Yd * -0.86, verts=4, scale_xy=(1, 0.24))   # 칼날 (가운데 등이 선 마름모)
        B.segment("hand_r", 0.021, 0.0006, steel, a=hand + Yd * -0.86, b=hand + Yd * -0.955, verts=4, scale_xy=(1, 0.24))  # 칼끝
    else:
        B.box("hand_r", (0.04, 0.18, 0.04), hand + Vector((0, 0.02, 0)), dark)
        B.box("hand_r", (0.1, 0.62, 0.016), hand + Vector((-0.02, -0.4, 0)), steel, rot=(0, 0, math.radians(4)))
        # 허리 띠 꼬리
        B.box("pelvis", (0.07, 0.03, 0.36), pel + Vector((0.1, -0.2, -0.12)), trim)


def export(name, pal_fn, enemy):
    arm = load_rig(with_mixamo=False)
    if not enemy:
        # 주인공: 경공 도약·체공·벽 달려 오르기, 검법, 옷자락·머리띠·옆머리 흔들림 뼈, 기준 그림 옷차림 (player_outfit.py)
        AA.make_player_actions(arm)
        SA.make_sword_actions(arm, os.path.dirname(OUT))
        PO.add_spring_bones(arm)
    # 재질은 씬을 비운 뒤에 만들어야 한다
    if enemy:
        B = Builder(arm)
        make_body(B, pal_fn(), enemy)
        B.build("Body")
    else:
        # 주인공은 문파마다 옷차림이 다르다: 몸 메시 셋(Body_Hwasan/Jongnam/Mudang)이 같은 뼈대를 쓴다. 게임이 고른 문파 것만 켠다
        for sect in PO.STYLES:
            B = Builder(arm)
            PO.build_player(B, arm, pal_fn(sect), sect)
            B.build(f"Body_{sect}")
    bpy.ops.object.empty_add(type="PLAIN_AXES", location=(0, -0.4, 1.0))
    bpy.context.active_object.name = "FrontMarker"
    # 칼날 밑동·끝 표시: 게임에서 검 궤적(잔상)과 불똥 위치를 잡는다. 오른손 뼈에 붙인다 (쉬는 자세 기준)
    H = {b.name: arm.matrix_world @ b.head_local for b in arm.data.bones}
    T = {b.name: arm.matrix_world @ b.tail_local for b in arm.data.bones}
    hand = mid(H["hand_r"], T["hand_r"], 0.45)
    for nm, off in (("BladeBase", -0.12), ("BladeTip", -0.95 if not enemy else -0.7)):
        e = bpy.data.objects.new(nm, None)
        bpy.context.scene.collection.objects.link(e)
        e.parent = arm
        e.parent_type = "BONE"
        e.parent_bone = "hand_r"
        bpy.context.view_layer.update()
        e.matrix_world = Matrix.Translation(hand + Vector((0, off, 0)))
    path = os.path.join(OUT, name)
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=False,
        object_types={"ARMATURE", "MESH", "EMPTY"},
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        bake_anim=True,
        bake_anim_use_all_actions=True,
        bake_anim_use_nla_strips=False,
        bake_anim_force_startend_keying=True,
        bake_anim_simplify_factor=0.5,
    )
    print("[make_characters] exported", path, "actions:", [a.name for a in bpy.data.actions])


SECT_COLORS = {   # 문파별 옷 색 (겉옷, 단, 짙은 단, 바지, 무늬, 토시 띠)
    "Hwasan": dict(robe=(0.10, 0.09, 0.11), trim=(0.70, 0.13, 0.22), trim_dark=(0.42, 0.07, 0.13), pants=(0.08, 0.07, 0.08),
                   accent=(0.98, 0.62, 0.74), bracer_band=(0.70, 0.13, 0.22), grip=(0.42, 0.06, 0.10), grip_wrap=(0.12, 0.05, 0.06)),
    "Jongnam": dict(robe=(0.15, 0.19, 0.33), trim=(0.80, 0.60, 0.25), trim_dark=(0.50, 0.36, 0.14), pants=(0.12, 0.13, 0.17),
                    accent=(0.86, 0.68, 0.30), bracer_band=(0.80, 0.60, 0.25), grip=(0.22, 0.13, 0.08), grip_wrap=(0.34, 0.21, 0.12)),
    "Mudang": dict(robe=(0.78, 0.86, 0.92), trim=(0.20, 0.36, 0.52), trim_dark=(0.12, 0.22, 0.34), pants=(0.86, 0.88, 0.90),
                   accent=(0.96, 0.97, 0.98), bracer_band=(0.20, 0.36, 0.52), grip=(0.90, 0.90, 0.86), grip_wrap=(0.20, 0.36, 0.52)),
}


def PLAYER(sect="Jongnam"):
    c = SECT_COLORS[sect]
    return {
        "robe": mat(f"Robe_{sect}", c["robe"]),
        "trim": mat(f"Trim_{sect}", c["trim"]),
        "trim_dark": mat(f"TrimDark_{sect}", c["trim_dark"]),
        "pants": mat(f"Pants_{sect}", c["pants"]),
        "accent": mat(f"Accent_{sect}", c["accent"], rough=0.6),
        "bracer_band": mat(f"BracerBand_{sect}", c["bracer_band"]),
        "grip": mat(f"Grip_{sect}", c["grip"], rough=0.8),
        "grip_wrap": mat(f"GripWrap_{sect}", c["grip_wrap"], rough=0.8),
        "boot": mat("Boot_Black", (0.07, 0.07, 0.08), rough=0.6),
        "bracer": mat("Bracer_Black", (0.09, 0.09, 0.10), rough=0.6),
        "skin": mat("Skin", (0.93, 0.78, 0.65)),
        "hair": mat("Hair", (0.05, 0.05, 0.06)),
        "eye": mat("Eye_Dark", (0.10, 0.07, 0.05)),
        "eye_white": mat("Eye_White", (0.90, 0.88, 0.84)),
        "mouth": mat("Mouth", (0.62, 0.36, 0.32)),
        "steel": mat("Steel", (0.86, 0.88, 0.93), rough=0.22, metal=0.55),
        "brass": mat("Brass", (0.80, 0.62, 0.25), rough=0.4, metal=0.7),
        "jade": mat("Jade", (0.30, 0.72, 0.55), rough=0.3),
        "tassel": mat("Tassel_Gold", (0.95, 0.76, 0.24), rough=0.7),
        "leather": mat("Leather_Brown", (0.34, 0.21, 0.12), rough=0.7),
        "leather_dark": mat("Leather_Dark", (0.17, 0.11, 0.07), rough=0.7),
        "hat": mat("Hat_Straw", (0.74, 0.62, 0.40), rough=0.9),
        "hat_dark": mat("Hat_Band", (0.20, 0.15, 0.10), rough=0.8),
    }


export("Player.fbx", PLAYER, enemy=False)

def ENEMY(): return {
    "robe": mat("Cult_Black", (0.11, 0.08, 0.10)),
    "trim": mat("Cult_Red", (0.62, 0.08, 0.08)),
    "pants": mat("Cult_Pants", (0.16, 0.12, 0.13)),
    "dark": mat("Cloth_Dark", (0.05, 0.05, 0.06)),
    "skin": mat("Skin_Pale", (0.78, 0.70, 0.66)),
    "hair": mat("Hair", (0.05, 0.05, 0.06)),
    "mask": mat("Mask_Bone", (0.85, 0.82, 0.74)),
    "steel": mat("Steel_Dark", (0.45, 0.45, 0.50), rough=0.35, metal=0.9),
}
export("Enemy.fbx", ENEMY, enemy=True)
print("[make_characters] done")
