"""
주인공 전용 동작을 Blender에서 직접 만든다 (경공 도약 · 천천히 내려오는 체공 · 벽 달려 오르기).

- 발은 IK로 땅·벽에 정확히 붙인다. 발 방향도 정해 주므로 발바닥이 땅이나 벽과 평행하다.
- 나머지 관절은 회전(FK)으로 잡는다. 축 약속 (뼈대 공간, 캐릭터는 -Y를 본다, 왼쪽 = +X):
    AX +  : 위로 선 부분(몸통·머리)은 앞으로, 아래로 늘어진 부분(다리·내린 팔)은 뒤로
    AY +  : 왼팔은 내리고 오른팔은 올린다 / 몸통은 왼쪽으로 기운다
    AZ +  : 왼팔은 뒤로, 오른팔은 앞으로 / 몸통은 왼쪽을 보도록 돈다
- 열쇠 자세를 찍은 뒤 매 프레임 '굽는다'(IK 결과를 관절 회전으로 바꿔 저장) → FBX에 그대로 실린다.
"""
import math

import bpy
from mathutils import Matrix, Quaternion, Vector

AX = Vector((1, 0, 0))
AY = Vector((0, 1, 0))
AZ = Vector((0, 0, 1))


def set_action(arm, act):
    if arm.animation_data is None:
        arm.animation_data_create()
    arm.animation_data.action = act
    try:
        arm.animation_data.action_slot = act.slots[0]
    except Exception:
        pass


def rot_joint(arm, bone, axis, deg):
    """뼈를 자기 관절(머리)을 중심으로 뼈대 공간 축 axis 둘레로 deg도 돌린다 (부모부터 순서대로 부를 것)."""
    pb = arm.pose.bones[bone]
    M = pb.matrix.copy()
    T = Matrix.Translation(M.translation)
    pb.matrix = T @ Matrix.Rotation(math.radians(deg), 4, axis) @ T.inverted() @ M
    bpy.context.view_layer.update()


def rot_x(deg):
    return Matrix.Rotation(math.radians(deg), 3, "X")


def rot_z(deg):
    return Matrix.Rotation(math.radians(deg), 3, "Z")


class Author:
    """열쇠 자세를 찍고 마지막에 매 프레임 굽는다. 다리는 leg_ik()로 IK를 켤 수 있다."""

    def __init__(self, arm, name):
        self.arm = arm
        self.P = arm.pose.bones
        self.name = name
        self.scene = bpy.context.scene
        self.src = bpy.data.actions.new(name + "__src")
        set_action(arm, self.src)
        self.bones = [pb.name for pb in self.P if not pb.name.startswith("spr_")]
        self.limbs = {}
        self.last = 1
        B = arm.data.bones
        self.ankle0 = {s: B[f"foot_{s}"].head_local.copy() for s in ("l", "r")}
        self.foot_rest = {s: B[f"foot_{s}"].matrix_local.to_3x3() for s in ("l", "r")}
        self.hip0 = {s: B[f"thigh_{s}"].head_local.copy() for s in ("l", "r")}
        self.arms = {}
        self.arm_len = (B["upperarm_r"].length, B["lowerarm_r"].length)
        self.palm_off = (B["hand_r"].tail_local - B["hand_r"].head_local).length * 0.45   # 손목 → 손바닥 가운데(칼자루)
        self.warn = 0.0

    # ------------------------------------------------------------------ IK
    def leg_ik(self, side):
        tgt = bpy.data.objects.new(f"AA_foot_{side}", None)
        tgt.rotation_mode = "QUATERNION"
        pole = bpy.data.objects.new(f"AA_knee_{side}", None)
        for o in (tgt, pole):
            self.scene.collection.objects.link(o)
        ik = self.P[f"calf_{side}"].constraints.new("IK")
        ik.target = tgt
        ik.pole_target = pole
        ik.pole_angle = math.radians(-90)   # 이 뼈대에서 무릎이 극점 쪽을 보는 값 (Blender에서 확인)
        ik.chain_count = 2
        cr = self.P[f"foot_{side}"].constraints.new("COPY_ROTATION")
        cr.target = tgt
        cr.owner_space = "WORLD"
        cr.target_space = "WORLD"
        self.limbs[side] = (tgt, pole, ik, cr)

    def arm_ik(self, side):
        """팔 IK: 손목 위치·손 방향을 목표로, 팔꿈치는 극점 쪽으로 (이 뼈대에서 극점 각 -90°)."""
        tgt = bpy.data.objects.new(f"AA_hand_{side}", None)
        tgt.rotation_mode = "QUATERNION"
        pole = bpy.data.objects.new(f"AA_elbow_{side}", None)
        for o in (tgt, pole):
            self.scene.collection.objects.link(o)
        ik = self.P[f"lowerarm_{side}"].constraints.new("IK")
        ik.target = tgt
        ik.pole_target = pole
        ik.pole_angle = math.radians(-90)
        ik.chain_count = 2
        cr = self.P[f"hand_{side}"].constraints.new("COPY_ROTATION")
        cr.target = tgt
        cr.owner_space = "WORLD"
        cr.target_space = "WORLD"
        self.arms[side] = (tgt, pole, ik, cr)

    @staticmethod
    def _elbow(S, W, pole, L1, L2):
        d = W - S
        D = min(max(d.length, 1e-4), L1 + L2 - 1e-4)
        dn = d.normalized()
        a = (L1 * L1 - L2 * L2 + D * D) / (2 * D)
        h = math.sqrt(max(L1 * L1 - a * a, 0.0))
        n = pole - S
        n = n - dn * n.dot(dn)
        n = n.normalized() if n.length > 1e-6 else Vector((0, 0, -1))
        return S + dn * a + n * h

    def _hand_target(self, side, spec):
        """손바닥(칼자루) 위치 palm, 주먹이 가리키는 방향 point(오른손은 칼끝)를 맞추는 손목 위치와 손 방향.
        손등 쪽 축(뼈 방향)은 팔뚝 방향에서 point에 수직인 성분 → 손목이 가장 덜 꺾이는 쥐기."""
        P = self.P
        S = P[f"upperarm_{side}"].head.copy()
        palm = spec["palm"]
        open_hand = spec.get("point") is None     # 빈손: 손목을 곧게, 엄지는 up 쪽 (검결지)
        point = None if open_hand else spec["point"].normalized()
        L1, L2 = self.arm_len
        y = (palm - S).normalized()
        W = palm
        for _ in range(3):
            W = palm - y * self.palm_off
            line = (W - S).normalized()
            bend = spec["bend"] - line * spec["bend"].dot(line)
            pole = (S + W) / 2 + bend.normalized() * 0.6
            E = self._elbow(S, W, pole, L1, L2)
            f = (W - E).normalized()
            if open_hand:
                up = spec.get("up", Vector((0, 0, 1)))
                point = up - f * f.dot(up)
                if point.length < 0.2:
                    point = Vector((0, 1, 0)) - f * f.y
                point.normalize()
                y = f.copy()
            else:
                y = f - point * f.dot(point)
                if y.length < 1e-3:
                    y = Vector((0, 0, 1)) - point * point.z
            y.normalize()
        x = y.cross(point)
        rot = Matrix((x, y, point)).transposed()
        self.warn = max(self.warn, (W - S).length - (L1 + L2))
        return W, rot, pole

    def foot(self, side, ankle, q=None, w=1.0, bend=(0, -1, 0.1)):
        """발목(발 뼈 머리) 위치와 발 방향. q: 쉬는 자세(발바닥이 바닥에 평행, 발끝 -Y)에서 돌릴 회전(3x3).
        bend: 무릎이 나가는 쪽 (뼈대 공간). 실제 극점은 엉덩이-발목 선에 수직으로 잡는다."""
        q = q if q is not None else Matrix.Identity(3)
        return {"ankle": Vector(ankle), "q": q, "w": w, "bend": Vector(bend).normalized()}

    def ground(self, side, x=None, y=0.03, yaw=0.0, w=1.0):
        """땅을 디딘 발: 발바닥이 바닥(z=0)과 평행. yaw: 발끝을 바깥으로 (도)."""
        a0 = self.ankle0[side]
        x = a0.x if x is None else x
        q = rot_z(yaw)
        ankle = Vector((x, y, 0.0)) + q @ Vector((0, 0, a0.z))
        return self.foot(side, ankle, q, w)

    # ------------------------------------------------------------------ 열쇠 자세
    def key(self, frame, pelvis=(0, 0, 0), rots=(), feet=None, hands=None, chest_space=None):
        """hands: {"r"/"l": {"palm", "point", "bend"}} — 가슴 공간 좌표면 chest_space=True (가슴 비틀기·숙이기를 따라간다)."""
        P = self.P
        for tgt, pole, ik, cr in list(self.limbs.values()) + list(self.arms.values()):
            ik.mute = cr.mute = True
        for pb in P:
            pb.matrix_basis = Matrix.Identity(4)
        bpy.context.view_layer.update()
        pb = P["pelvis"]
        pb.matrix = Matrix.Translation(Vector(pelvis)) @ pb.matrix
        bpy.context.view_layer.update()
        for b, ax, deg in rots:
            rot_joint(self.arm, b, ax, deg)
        for name in self.bones:
            pb = P[name]
            pb.keyframe_insert("location", frame=frame)
            pb.keyframe_insert("rotation_quaternion", frame=frame)
        feet = feet or {}
        for side, (tgt, pole, ik, cr) in self.limbs.items():
            spec = feet.get(side)
            if spec is None:
                # IK를 끄는 열쇠: 목표를 지금(FK) 발 자리에 둬서 켜고 끌 때 튀지 않게
                fm = P[f"foot_{side}"].matrix
                tgt.location = fm.translation
                tgt.rotation_quaternion = fm.to_quaternion()
                pole.location = (P[f"thigh_{side}"].head + fm.translation) / 2 + Vector((0, -0.7, 0.1))
                w = 0.0
            else:
                tgt.location = spec["ankle"]
                tgt.rotation_quaternion = (spec["q"] @ self.foot_rest[side]).to_quaternion()
                hip = P[f"thigh_{side}"].head.copy()
                line = (spec["ankle"] - hip).normalized()
                perp = spec["bend"] - line * spec["bend"].dot(line)
                pole.location = (hip + spec["ankle"]) / 2 + perp.normalized() * 0.6
                w = spec["w"]
            tgt.keyframe_insert("location", frame=frame)
            tgt.keyframe_insert("rotation_quaternion", frame=frame)
            pole.keyframe_insert("location", frame=frame)
            ik.influence = w
            cr.influence = w
            ik.keyframe_insert("influence", frame=frame)
            cr.keyframe_insert("influence", frame=frame)
        hands = hands or {}
        if chest_space:
            C = P["spine_03"].matrix @ self.arm.data.bones["spine_03"].matrix_local.inverted()
            C3 = C.to_3x3()

            def to_world(v):
                o = {"palm": C @ v["palm"], "bend": C3 @ v["bend"],
                     "point": None if v.get("point") is None else C3 @ v["point"]}
                if "up" in v:
                    o["up"] = C3 @ v["up"]
                if "mix" in v:
                    o["mix"] = (to_world(v["mix"][0]), v["mix"][1])
                return o
            hands = {k: to_world(v) for k, v in hands.items()}
        for side, (tgt, pole, ik, cr) in self.arms.items():
            spec = hands.get(side)
            if spec is None:
                hm = P[f"hand_{side}"].matrix
                tgt.location = hm.translation
                tgt.rotation_quaternion = hm.to_quaternion()
                pole.location = P[f"lowerarm_{side}"].head + Vector((0, 0.1, -0.5))
                w = 0.0
            else:
                W, rot, pl = self._hand_target(side, spec)
                if "mix" in spec and spec["mix"][1] > 1e-3:   # 두 자세 사이 (예: 검결지 ↔ 칼자루 쥐기)
                    W2, rot2, pl2 = self._hand_target(side, spec["mix"][0])
                    m = spec["mix"][1]
                    W, pl = W.lerp(W2, m), pl.lerp(pl2, m)
                    rot = rot.to_quaternion().slerp(rot2.to_quaternion(), m).to_matrix()
                tgt.location = W
                tgt.rotation_quaternion = rot.to_quaternion()
                pole.location = pl
                w = 1.0
            tgt.keyframe_insert("location", frame=frame)
            tgt.keyframe_insert("rotation_quaternion", frame=frame)
            pole.keyframe_insert("location", frame=frame)
            ik.influence = cr.influence = w
            ik.keyframe_insert("influence", frame=frame)
            cr.keyframe_insert("influence", frame=frame)
        for tgt, pole, ik, cr in list(self.limbs.values()) + list(self.arms.values()):
            ik.mute = cr.mute = False
        self.last = max(self.last, frame)

    # ------------------------------------------------------------------ 굽기
    def bake(self, first=1, last=None):
        last = last or self.last
        P = self.P
        set_action(self.arm, self.src)
        samples, prev = [], {}
        for f in range(first, last + 1):
            self.scene.frame_set(f)
            bpy.context.view_layer.update()
            fr = {}
            for name in self.bones:
                pb = P[name]
                M = self.arm.convert_space(pose_bone=pb, matrix=pb.matrix, from_space="POSE", to_space="LOCAL")
                loc, rot, _ = M.decompose()
                if name in prev and prev[name].dot(rot) < 0:
                    rot = -rot   # 쿼터니언 부호가 뒤집히면 사이 보간이 한 바퀴 돈다
                prev[name] = rot
                fr[name] = (loc, rot)
            samples.append(fr)
        # 정리: 제약·목표·임시 동작
        for parts, (lo, hi) in ((self.limbs, ("calf", "foot")), (self.arms, ("lowerarm", "hand"))):
            for side, (tgt, pole, ik, cr) in parts.items():
                P[f"{lo}_{side}"].constraints.remove(ik)
                P[f"{hi}_{side}"].constraints.remove(cr)
                for o in (tgt, pole):
                    if o.animation_data and o.animation_data.action:
                        bpy.data.actions.remove(o.animation_data.action)
                    bpy.data.objects.remove(o, do_unlink=True)
        self.limbs = {}
        self.arms = {}
        out = bpy.data.actions.new(self.name)
        out.use_fake_user = True
        set_action(self.arm, out)
        for i, fr in enumerate(samples):
            for name, (loc, rot) in fr.items():
                pb = P[name]
                pb.location = loc
                pb.rotation_quaternion = rot
                pb.keyframe_insert("location", frame=i + 1)
                pb.keyframe_insert("rotation_quaternion", frame=i + 1)
        out.use_frame_range = True
        out.frame_start = 1
        out.frame_end = len(samples)
        bpy.data.actions.remove(self.src)
        self.arm.animation_data.action = None
        for pb in P:
            pb.matrix_basis = Matrix.Identity(4)
        bpy.context.view_layer.update()
        print(f"[anim_author] {self.name}: {len(samples)} frames ({(len(samples) - 1) / 30:.2f}s)")
        return out


# ====================================================================== 동작들
ARMS_DOWN = [("upperarm_l", AY, 72), ("upperarm_r", AY, -72), ("lowerarm_l", AX, -12), ("lowerarm_r", AX, -12)]


def rise_pose(arms_up=0.0, t=0.0):
    """솟아오르는 자세 (비연: 제비가 차고 오르듯): 앞무릎을 가슴까지 끌어올려 발꿈치를 엉덩이에 붙이고,
    뒷다리는 길게 뒤아래로 뻗어 발끝을 편다. 두 팔은 뒤로 젖힌 날개 (arms_up 1이면 머리 위로)."""
    up = arms_up
    s = 0.5 - 0.5 * math.cos(2 * math.pi * t)
    return [
        ("spine_01", AX, 9), ("spine_02", AX, 3), ("neck_01", AX, -10), ("Head", AX, 2),
        ("thigh_l", AX, -104 + 4 * s), ("thigh_l", AZ, 6), ("calf_l", AX, 128), ("foot_l", AX, 42),
        ("thigh_r", AX, 26 - 3 * s), ("calf_r", AX, 12), ("foot_r", AX, 62),
        ("upperarm_l", AY, -6 - 50 * up + 4 * s), ("upperarm_l", AZ, 30 - 14 * up),
        ("upperarm_r", AY, 6 + 50 * up - 4 * s), ("upperarm_r", AZ, -30 + 14 * up),
        ("lowerarm_l", AZ, 14), ("lowerarm_r", AZ, -14), ("hand_l", AY, -18), ("hand_r", AZ, -150)]


def crane_pose(t=0.0):
    """내려오는 자세 (학이 내려앉듯): 오른다리는 곧게 내려 발끝을 아래로, 왼다리는 무릎을 앞옆으로 들어
    발을 오른 무릎 곁에 붙인다. 두 팔은 날개처럼 펴서 천천히 오르내리고, 칼은 뒤로 눕힌다."""
    s = 0.5 - 0.5 * math.cos(2 * math.pi * t)   # 0 → 1 → 0
    return [
        ("spine_01", AX, 5 - 2 * s), ("spine_02", AX, 2), ("neck_01", AX, -4), ("Head", AX, 5),
        ("thigh_r", AX, -8 + 3 * s), ("calf_r", AX, 9), ("foot_r", AX, 62),
        ("thigh_l", AX, -66 + 7 * s), ("thigh_l", AZ, 20), ("calf_l", AX, 116 - 4 * s), ("foot_l", AX, 46),
        ("upperarm_l", AY, 16 - 14 * s), ("upperarm_l", AZ, 16 + 4 * s),
        ("upperarm_r", AY, -16 + 14 * s), ("upperarm_r", AZ, -16 - 4 * s),
        ("lowerarm_l", AZ, 12), ("lowerarm_r", AZ, -12), ("hand_l", AY, -16), ("hand_r", AZ, -150)]


def make_qinggong_leap(arm):
    """경공 도약: 준비(무릎을 깊게 굽히며 두 팔을 뒤로) → 박차기(뒷다리로 땅을 차고 앞무릎을 끌어올리며 팔을 휘둘러 올림)
    → 솟아오르기(앞무릎은 가슴까지, 뒷다리는 길게 뻗음, 팔은 머리 위에서 뒤로 젖힌 날개로)
    → 꼭대기에서 학처럼 내려앉을 자세로 바뀐다.
    30fps. 6프레임(0.17초)에 가장 깊이 웅크리고 8프레임에 땅을 떠난다 — 게임 준비 시간 0.18초와 맞춘다."""
    A = Author(arm, "Qinggong_Leap")
    A.leg_ik("l")
    A.leg_ik("r")
    planted = lambda: {"l": A.ground("l", x=0.12, yaw=8), "r": A.ground("r", x=-0.12, yaw=-8)}
    A.key(1, (0, 0.01, -0.04), ARMS_DOWN + [("spine_01", AX, 4)], planted())
    A.key(4, (0, 0.06, -0.19), [
        ("spine_01", AX, 16), ("spine_02", AX, 6), ("neck_01", AX, -10),
        ("upperarm_l", AY, 62), ("upperarm_l", AZ, 28), ("upperarm_r", AY, -62), ("upperarm_r", AZ, -28),
        ("lowerarm_l", AX, -8), ("lowerarm_r", AX, -8)], planted())
    A.key(6, (0, 0.10, -0.33), [
        ("spine_01", AX, 26), ("spine_02", AX, 10), ("spine_03", AX, 4), ("neck_01", AX, -18), ("Head", AX, -12),
        ("upperarm_l", AY, 48), ("upperarm_l", AZ, 62), ("upperarm_r", AY, -48), ("upperarm_r", AZ, -62),
        ("lowerarm_l", AX, -6), ("lowerarm_r", AX, -6)], planted())
    # 박차기: 뒷다리(오른)는 발끝까지 펴서 땅을 차고, 앞무릎(왼)을 끌어올린다. 두 팔은 앞위로 휘둘러 몸을 끌어올린다
    A.key(8, (0, -0.02, 0.04), [
        ("spine_01", AX, 2), ("spine_02", AX, 0), ("neck_01", AX, -8),
        ("thigh_l", AX, -62), ("calf_l", AX, 84), ("foot_l", AX, 34),
        ("thigh_r", AX, 16), ("calf_r", AX, 6), ("foot_r", AX, 64),
        ("upperarm_l", AY, -34), ("upperarm_l", AZ, -26), ("upperarm_r", AY, 34), ("upperarm_r", AZ, 26),
        ("lowerarm_l", AX, -10), ("lowerarm_r", AX, -10)])
    A.key(12, (0, 0.0, 0.06), rise_pose(arms_up=1.0))
    A.key(17, (0, 0.0, 0.06), rise_pose(arms_up=0.15))
    # 꼭대기를 지나며 학 자세로: 앞무릎이 내려오고 뒷다리가 몸 아래로 모인다
    A.key(22, (0, 0.0, 0.04), crane_pose(0.0))
    return A.bake()


def make_qinggong_float(arm):
    """천천히 내려오는 체공 (반복): 학처럼 한 다리를 곧게 내리고 다른 무릎을 든 채, 두 팔을 날개처럼 펴고 오르내린다."""
    A = Author(arm, "Qinggong_Float_Loop")
    for f, t in ((1, 0.0), (13, 0.25), (25, 0.5), (37, 0.75), (49, 1.0)):
        A.key(f, (0, 0, 0.03 + 0.015 * (0.5 - 0.5 * math.cos(2 * math.pi * t))), crane_pose(t))
    return A.bake()


def make_air_loops(arm):
    """연속 도약·벽 차기 같은 보통 공중 동작도 경공답게: 오를 때(비연)와 내려올 때(학) 두 반복 동작.
    게임은 위아래 속도로 둘을 섞는다."""
    A = Author(arm, "Qinggong_Air_Rise_Loop")
    for f, t in ((1, 0.0), (11, 0.5), (21, 1.0)):
        A.key(f, (0, 0, 0.05), rise_pose(arms_up=0.1, t=t))
    A.bake()
    A = Author(arm, "Qinggong_Air_Fall_Loop")
    for f, t in ((1, 0.0), (13, 0.25), (25, 0.5), (37, 0.75), (49, 1.0)):
        A.key(f, (0, 0, 0.03), crane_pose(t))
    return A.bake()


# 벽 달려 오르기 수치 (게임과 맞출 것: 캡슐 반지름 0.35 + 살갗 0.04 → 발 위치에서 벽까지 0.39 m)
# 발바닥을 벽에 평평하게 대려면 정강이가 벽과 거의 수직이어야 한다. 몸을 곧게 세우면 발목이 꺾여 불가능하므로
# 몸을 25° 뒤로 젖히고 엉덩이를 벽에서 0.83 m 떼어, 엉덩이 높이 언저리 위쪽에서 디딘다
# (발목 -17°~+34°, 엉덩이 굽힘 89°~108°, 무릎 22°~60°로 계산해 고름).
WALL_Y = -0.39          # 벽면 (캐릭터 앞쪽)
ANKLE_H = 0.104         # 발바닥에서 발목까지
WALL_LEAN = 25          # 몸을 뒤로 젖히는 각 (도)
WALL_HIP_GAP = 0.72     # 발목 면에서 엉덩이까지
WALL_HIP_Z = 0.80       # 엉덩이 높이
WALL_TOUCH, WALL_LIFT = 0.38, -0.08   # 디딜 때·뗄 때 발목 높이 (엉덩이 기준)
WALL_STEP = 1.0         # 한 걸음에 몸이 오르는 높이 (m)
WALL_CYCLE = 20         # 두 걸음 프레임 수 (30fps)
WALL_RUN_SPEED = 2 * WALL_STEP / (WALL_CYCLE / 30)   # 이 동작의 기준 오르기 속도 (m/s)


def make_wall_run(arm):
    """벽 달려 오르기 (반복): 몸을 뒤로 젖힌 채 발바닥을 벽에 평평하게 대고 번갈아 디디며 오른다.
    디딘 발은 몸이 오르는 만큼 벽을 따라 내려간다 → 게임에서 오르는 속도 ÷ WALL_RUN_SPEED로 재생하면 발이 벽에 멈춰 있다.
    발을 뗄 때도 발바닥째 떼고(뒤꿈치부터 들지 않는다), 다리를 마저 펴며 벽을 박찬다."""
    A = Author(arm, "Wall_Run_Loop")
    A.leg_ik("l")
    A.leg_ik("r")
    wa = WALL_Y + ANKLE_H
    stance = (WALL_TOUCH - WALL_LIFT) / (2 * WALL_STEP)    # 한 발이 벽에 붙어 있는 비율 (한 바퀴 기준)
    lean = math.radians(WALL_LEAN)
    bend = Vector((0, -math.cos(lean), math.sin(lean)))    # 무릎이 나가는 쪽 = 젖힌 몸의 앞
    # 골반 이동: 엉덩이(넓적다리 머리)가 (wa + 간격, 엉덩이 높이)에 오도록
    pel = arm.data.bones["pelvis"].head_local
    hip_rest = arm.data.bones["thigh_l"].head_local
    rel = Matrix.Rotation(-lean, 3, "X") @ (hip_rest - pel)
    pel_off = Vector((0, wa + WALL_HIP_GAP - (pel.y + rel.y), WALL_HIP_Z - (pel.z + rel.z)))
    smooth = lambda v: v * v * (3 - 2 * v)
    for f in range(1, WALL_CYCLE + 2):
        feet = {}
        for side, x, off in (("l", 0.12, 0.0), ("r", -0.12, 0.5)):
            u = ((f - 1) / WALL_CYCLE - off) % 1.0
            toe_out = Matrix.Rotation(math.radians(8 if side == "l" else -8), 3, "Y")
            if u < stance:          # 벽을 디딘 중: 발바닥 평평, 발끝 위
                v = u / stance
                dz = WALL_TOUCH + (WALL_LIFT - WALL_TOUCH) * v
                y, tilt = wa, -90.0
            else:                   # 떼서 다시 위로: 박찬 뒤 무릎을 끌어올리며 크게 돌아온다
                v = (u - stance) / (1 - stance)
                if v < 0.25:        # 박차기 마무리: 벽에서 떨어지며 다리를 편다
                    k = v / 0.25
                    dz = WALL_LIFT - 0.12 * math.sin(k * math.pi / 2)
                    y = wa + 0.16 * smooth(k)
                    tilt = -90 + 25 * k
                else:               # 무릎을 가슴 쪽으로 접었다가 위쪽 벽으로 뻗는다
                    k = (v - 0.25) / 0.75
                    dz = (WALL_LIFT - 0.12) + (WALL_TOUCH - WALL_LIFT + 0.12) * smooth(k)
                    y = wa + 0.16 + 0.10 * math.sin(k * math.pi) - 0.16 * smooth(k)
                    tilt = -65 - 25 * smooth(k)
            q = toe_out @ rot_x(tilt)
            feet[side] = A.foot(side, (x, y, WALL_HIP_Z + dz), q, 1.0, bend)
        ph = 2 * math.pi * (f - 1) / WALL_CYCLE
        sw = math.cos(ph)                 # 왼발이 디딜 때 +1
        A.key(f, tuple(pel_off + Vector((0, 0, 0.02 * math.cos(2 * ph)))), [
            ("spine_01", AX, 12), ("spine_02", AX, 8), ("spine_01", AZ, -8 * sw), ("spine_03", AZ, -5 * sw),
            ("neck_01", AX, -22), ("Head", AX, -20),
            # 팔: 두 팔을 뒤로 젖혀 날개처럼 (경공), 디딘 발 쪽으로 조금씩 번갈아 흔든다. 검 든 오른손은 칼끝을 뒤로
            ("upperarm_l", AY, 62), ("upperarm_l", AX, 38 - 14 * sw), ("lowerarm_l", AX, -18),
            ("upperarm_r", AY, -62), ("upperarm_r", AX, 38 + 14 * sw), ("lowerarm_r", AX, -18),
            ("hand_r", AZ, -150),
            ("pelvis", AZ, 6 * sw), ("pelvis", AX, -WALL_LEAN)], feet)
    return A.bake()


# 걷기 수치 (게임 MovementSettings.walkSpeed와 맞출 것). 이 뼈대는 다리가 짧아(엉덩이→발목 0.83 m)
# 자연스러운 보폭이 작다: 두 걸음 25프레임(0.83초)에 1.6 m/s면 무릎을 다 펴는 곳까지 쓴다.
WALK_CYCLE = 18       # 0.6초에 두 걸음 (빠른 걸음)
WALK_SPEED = 2.6
WALK_STANCE = 0.62      # 한 발이 땅에 붙어 있는 비율
WALK_HEEL, WALK_TOE = 15.0, 35.0   # 뒤꿈치 닿을 때 발끝 드는 각, 앞꿈치로 찰 때 뒤꿈치 드는 각
WALK_HEEL0 = -0.36      # 뒤꿈치가 닿는 자리 (엉덩이 앞, 뼈대 y)
WALK_DROP = 0.09        # 골반을 낮추는 높이 (무릎에 여유)
# 발 모양 (발목 기준): 뒤꿈치 바닥, 앞꿈치(볼) 바닥
HEEL = Vector((0, 0.05, -0.104))
BALL = Vector((0, -0.149, -0.089))


def _walk_foot(u, x):
    """한 발의 발목 위치와 발 회전 (u: 0=뒤꿈치가 닿음, 걸음 한 바퀴). 디딘 동안 닿은 점은 몸에 대해 일정한 빠르기로 뒤로 간다."""
    T = WALK_CYCLE / 30.0
    s = WALK_STANCE
    hp, tp = 0.12, 0.40           # 뒤꿈치로 구르기 끝, 앞꿈치로 구르기 시작
    def stance(u):
        c = WALK_HEEL0 + WALK_SPEED * T * u      # 뒤꿈치가 닿은 점 (몸 기준으로 뒤로)
        if u < hp:                               # 뒤꿈치를 축으로 발끝을 내린다
            th = -WALK_HEEL * (1 - u / hp)
            R = rot_x(th)
            return Vector((x, c, 0)) - R @ HEEL, th
        if u < tp:
            return Vector((x, c, 0)) - HEEL, 0.0
        k = (u - tp) / (s - tp)                  # 앞꿈치를 축으로 뒤꿈치를 든다
        th = WALK_TOE * k * k
        R = rot_x(th)
        ball = Vector((x, WALK_HEEL0 + WALK_SPEED * T * tp, 0)) - HEEL + BALL + Vector((0, WALK_SPEED * T * (u - tp), 0))
        ball.z = 0.0
        return ball - R @ BALL, th
    if u < s:
        a, th = stance(u)
        return a, th
    # 떼서 앞으로: 앞꿈치로 찬 자리에서 다음 뒤꿈치 닿는 자리까지, 무릎을 굽혀 발을 들고 온다
    a0, th0 = stance(s - 1e-4)
    a1, th1 = stance(0.0)
    k = (u - s) / (1 - s)
    e = k * k * (3 - 2 * k)
    a = a0.lerp(a1, e)
    a.z += 0.12 * math.sin(math.pi * min(1.0, k * 1.1))
    th = th0 + (th1 - th0) * e - 12 * math.sin(math.pi * k)    # 지나가는 동안 발끝을 살짝 든다
    return a, th


def make_walk(arm):
    """자연스러운 걷기 (반복): 뒤꿈치로 닿고 → 발바닥 → 앞꿈치로 찬다. 디딘 발은 땅에 멈춰 있다(게임 걷기 속도 = WALK_SPEED).
    골반은 디딘 발 쪽으로 조금 쏠리고 위아래로 살짝 오르내리며, 걷는 발 쪽 골반이 앞으로 돈다. 어깨는 반대로 돈다.
    왼팔은 다리와 엇갈려 흔들고, 오른손은 칼을 낮게 들어 칼끝이 앞아래를 본다 (하단세로 걷기)."""
    A = Author(arm, "Sword_Walk_Loop")
    A.leg_ik("l")
    A.leg_ik("r")
    A.arm_ik("r")
    for f in range(1, WALK_CYCLE + 2):
        u = (f - 1) / WALK_CYCLE
        feet = {}
        for side, x, off in (("l", 0.10, 0.0), ("r", -0.10, 0.5)):
            a, th = _walk_foot((u - off) % 1.0, x)
            feet[side] = A.foot(side, a, rot_x(th), 1.0, (0, -1, 0.05))
        ph = 2 * math.pi * u                     # 왼발 뒤꿈치가 닿을 때 0
        c = math.cos(ph)
        mid = math.cos(2 * math.pi * (u - 0.31))  # 왼발 디딤 가운데에서 +1
        bob = -WALK_DROP + 0.018 * math.cos(4 * math.pi * (u - 0.31) )
        sway = 0.022 * mid
        # 오른손(칼): 허리 옆에서 걸음 따라 조금 앞뒤로
        palm = Vector((-0.27, -0.10 - 0.05 * c, 0.86 + bob + 0.01 * c))
        A.key(f, (sway, 0.0, bob), [
            ("pelvis", AZ, -5 * c), ("pelvis", AY, 2.5 * mid),
            ("spine_01", AX, 7), ("spine_02", AZ, 8 * c), ("spine_03", AZ, 3 * c),
            ("neck_01", AZ, -6 * c), ("neck_01", AX, -3),
            ("upperarm_l", AY, 72), ("upperarm_l", AZ, 24 * c), ("lowerarm_l", AX, -14 - 8 * max(0.0, -c)),
            ("upperarm_r", AY, -60)], feet,
            hands={"r": {"palm": palm, "point": Vector((0.12, -0.75, -0.65)), "bend": Vector((-0.6, 0.5, -0.4))}})
    return A.bake()


# 벽에 붙어 버티기: 벽면은 WALL_Y (게임이 발밑 기준 벽까지 거리를 이 값에 맞춰 몸을 옮긴다)
def make_wall_cling(arm):
    """벽에 붙어 버티기 (반복): 몸은 세로로 세우고 벽 쪽으로 조금 숙인 채, 두 발끝을 벽에 딛는다 (왼발은 높이, 오른발은 낮게).
    왼손은 머리 위 벽을 짚고, 오른손은 칼을 쥐고 몸 옆으로 내린다. 숨 쉬듯 조금씩 오르내린다."""
    A = Author(arm, "Wall_Cling_Loop")
    A.leg_ik("l")
    A.leg_ik("r")
    A.arm_ik("l")
    A.arm_ik("r")
    toe = BALL      # 앞꿈치를 벽에
    for f, t in ((1, 0.0), (21, 0.5), (41, 1.0)):
        b = 0.5 - 0.5 * math.cos(2 * math.pi * t)
        pel = (0.0, -0.09, -0.24 + 0.012 * b)
        feet = {}
        for side, x, z, tilt in (("l", 0.13, 0.56, -10), ("r", -0.13, 0.22, -4)):
            q = rot_x(tilt)               # 뒤꿈치를 조금 내린다 (앞꿈치로 딛기)
            ball = Vector((x, WALL_Y + 0.01, z))
            ankle = ball - q @ toe
            feet[side] = A.foot(side, ankle, q, 1.0, (0.25 if side == "l" else -0.25, -1, 0.3))
        A.key(f, pel, [
            ("spine_01", AX, 4), ("spine_02", AX, 2), ("neck_01", AX, -16), ("Head", AX, -10),
            ("spine_02", AZ, 8)], feet,
            hands={"l": {"palm": Vector((0.30, WALL_Y + 0.05, 1.66 + 0.012 * b)), "point": None, "up": Vector((0, -1, 0.3)),
                         "bend": Vector((1, 0.4, -0.6))},
                   "r": {"palm": Vector((-0.30, -0.02, 0.78 + 0.01 * b)), "point": Vector((-0.15, 0.35, -0.92)),
                         "bend": Vector((-0.8, 0.5, 0))}})
    return A.bake()


def make_air_flip(arm):
    """더블 점프 덤블링: 제자리에서 앞으로 한 바퀴 돈다. 몸을 웅크려 무릎을 가슴에 붙이고(팔로 감싸듯) 돌다가
    다 돌면 다리를 펴며 솟아오르는 자세로 돌아온다. 회전 중심은 웅크린 몸의 가운데(골반보다 조금 위·앞)."""
    A = Author(arm, "Air_Flip")
    N = 17
    pel_head = arm.data.bones["pelvis"].head_local
    com = Vector((0, -0.05, 0.16))               # 골반 머리에서 웅크린 몸 가운데까지
    for f in range(1, N + 1):
        t = (f - 1) / (N - 1)
        th = 360.0 * (0.5 - 0.5 * math.cos(math.pi * t)) ** 1.0
        tk = min(1.0, t / 0.22) if t < 0.5 else min(1.0, (1 - t) / 0.25)   # 웅크림 정도
        tk = tk * tk * (3 - 2 * tk)
        R = Matrix.Rotation(math.radians(th), 3, "X")
        off = (Matrix.Identity(3) - R) @ com
        # 펼친 자세 = 공중 체공(비연) 자세와 같게 (앞뒤 동작과 이어지게), 웅크린 자세는 무릎을 가슴에 붙이고 팔로 감싼다
        open_rots = [(b, ax, d * (1 - tk)) for b, ax, d in rise_pose(arms_up=0.1) if b != "hand_r"]
        tuck_rots = [
            ("spine_01", AX, 22 * tk), ("spine_02", AX, 14 * tk), ("spine_03", AX, 6 * tk), ("neck_01", AX, 16 * tk),
            ("thigh_l", AX, -112 * tk), ("calf_l", AX, 120 * tk), ("thigh_r", AX, -128 * tk), ("calf_r", AX, 120 * tk),
            ("upperarm_l", AY, 55 * tk), ("upperarm_l", AZ, -40 * tk), ("lowerarm_l", AZ, 55 * tk),
            ("upperarm_r", AY, -55 * tk), ("upperarm_r", AZ, 40 * tk), ("lowerarm_r", AZ, -55 * tk)]
        rots = open_rots + tuck_rots + [("hand_r", AZ, -150), ("pelvis", AX, th)]   # 몸 전체를 앞으로 (자식 관절을 다 잡은 뒤 마지막에 돌린다)
        A.key(f, tuple(off + Vector((0, 0, 0.04))), rots)
    return A.bake()


def make_player_actions(arm):
    make_qinggong_leap(arm)
    make_qinggong_float(arm)
    make_air_loops(arm)
    make_wall_run(arm)
    make_walk(arm)
    make_wall_cling(arm)
    make_air_flip(arm)
    print(f"[anim_author] 걷기 동작 속도 {WALK_SPEED:.2f} m/s (게임 walkSpeed와 같게)")
    print(f"[anim_author] 벽 달려 오르기 동작 속도 {WALL_RUN_SPEED:.2f} m/s (게임에서 오르는 속도 ÷ 이 값으로 재생)")
