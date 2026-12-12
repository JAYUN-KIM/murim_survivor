"""
검법 동작을 Blender에서 직접 설계해 굽는다 (화산 5타 · 종남 3타 · 무당 4타).

예전에는 Mixamo 검 동작을 잘라 이어 붙였는데, 동작마다 시작·끝 자세가 달라 타와 타 사이가 끊기고
방패 든 왼팔이 옆으로 뻗는 등 어색했다. 여기서는 칼이 그리는 궤적을 직접 설계한다.

- 한 타 = 준비(칼을 끌어당겨 잠깐 멈춤) → 베기(가속하며 원호를 그림, 판정 순간이 가장 빠름)
         → 마무리(감속) → 다음 타 시작 자세에서 멈춤 → (이어 베지 않으면) 기본 자세로 돌아옴
- 한 타의 끝 자세 = 다음 타의 시작 자세 → 연환이 끊김 없이 흐른다
- 몸은 허리가 먼저 돌고 가슴·팔·칼이 뒤따른다 (채찍처럼). 베는 순간 무게를 싣고(무릎을 굽혀 내려앉음) 앞발을 내딛는다
- 왼손은 검결지(칼 반대쪽으로 균형) 또는 양손 쥐기(종남). 두 손과 두 발은 IK, 나머지는 관절 회전
- 게임의 휘두르는 시간·판정 시각에 맞춰 만든다 (재생 속도 1 = 기본 속도). Resources/AttackClips.txt에 길이·판정 시각을 쓴다.

좌표: 뼈대 공간, 캐릭터는 -Y를 본다, 왼쪽 = +X, 위 = +Z. 손 위치·칼끝 방향은 '가슴 공간'(쉬는 자세 기준)으로 적고,
가슴이 비틀리고 숙여지는 만큼 따라 움직인다.
"""
import copy
import math
import os

import bpy
from mathutils import Quaternion, Vector

import anim_author as AA

AX, AY, AZ = AA.AX, AA.AY, AA.AZ
FPS = 30


def V(x, y, z):
    return Vector((x, y, z))


def N(x, y, z):
    return Vector((x, y, z)).normalized()


# ---------------------------------------------------------------- 자세 모음 (가슴 공간)
# 칼자루를 쥔 오른손 손바닥 위치, 칼끝 방향. 오른 어깨 (-0.19, 0.065, 1.44)에서 0.56 m 안 (팔이 닿는 곳)
def P_(x, y, z, tx, ty, tz):
    return dict(palm=V(x, y, z), tip=N(tx, ty, tz))


GUARD = P_(-0.20, -0.30, 1.06, 0.12, -0.78, 0.62)          # 기본 자세: 칼을 앞으로, 칼끝은 위로
HIGH_R = P_(-0.32, 0.12, 1.86, 0.30, 0.60, 0.74)           # 오른 어깨 위로 높이 감아 든 칼 (칼끝은 머리 뒤 왼쪽)
HIT_DOWN = P_(-0.06, -0.44, 1.30, 0.35, -0.90, -0.25)      # 사선 내려베기 판정: 팔을 앞으로 뻗음
LOW_L = P_(0.14, -0.24, 1.08, 0.58, -0.36, -0.73)          # 왼 허리 아래로 베어 내림: 칼끝은 앞아래를 겨눈 채 (늘어뜨리지 않는다)
LOW_L2 = P_(0.16, -0.12, 1.06, 0.45, 0.62, -0.64)          # 왼쪽 아래로 감아 낮춘 칼 (올려베기 준비)
HIT_UP = P_(-0.10, -0.46, 1.36, -0.30, -0.90, 0.32)        # 올려베기 판정
HIGH_R_END = P_(-0.42, -0.16, 1.74, -0.50, -0.20, 0.84)    # 오른쪽 위로 베어 올림
SIDE_R = P_(-0.56, 0.12, 1.36, -0.20, 0.97, 0.12)          # 오른쪽으로 눕혀 뒤로 끈 칼 (가로베기 준비)
HIT_SIDE = P_(-0.10, -0.48, 1.32, 0.10, -0.99, 0.05)       # 가로베기 판정
SIDE_L = P_(0.22, -0.26, 1.28, 0.80, 0.58, 0.12)           # 왼쪽으로 베어 지나감
DRAW = P_(-0.26, 0.14, 1.14, 0.02, -0.99, 0.10)            # 찌르기 준비: 오른 허리로 끌어당김
THRUST = P_(-0.12, -0.48, 1.30, 0.03, -1.0, 0.02)          # 찌르기: 팔을 곧게 (멀리는 내딛고 숙여서)
COIL_L = P_(0.14, -0.14, 1.20, 0.86, 0.46, 0.20)           # 회전베기 준비: 왼쪽으로 감아 모음
OUT_R = P_(-0.60, -0.22, 1.34, -0.75, -0.64, 0.14)         # 회전베기: 오른쪽으로 뻗어 펼침
OVERHEAD = P_(-0.08, 0.10, 1.90, 0.04, 0.56, 0.83)         # 양손으로 머리 위
SLAM = P_(-0.06, -0.32, 1.06, 0.0, -0.55, -0.84)           # 내려찍기 끝 (숙이고 내려앉아 땅까지)

OFF_FRONT = V(0.10, -0.26, 1.18)       # 검결지: 가슴 앞에 세움 (기본 자세의 왼손)
OFF_BACK = V(0.40, 0.24, 1.16)         # 검결지: 왼쪽 뒤로 뻗어 균형
OFF_SIDE = V(0.58, -0.05, 1.30)        # 검결지: 옆으로 펼침 (회전베기)
ELB_DOWN = N(-0.35, 0.25, -1.0)        # 오른 팔꿈치 아래·바깥
ELB_OUT = N(-1.0, 0.15, 0.25)          # 오른 팔꿈치 옆·위 (칼을 높이 들었을 때)
ELB_LOW_IN = N(0.1, 0.3, -1.0)         # 왼쪽 아래로 베고 난 뒤
LELB_DOWN = N(0.4, 0.25, -1.0)         # 왼 팔꿈치
IDLE_LEAN, IDLE_DROP = 3.0, 0.06       # 기본 자세: 살짝 숙이고 무릎을 굽힘 (주인공 Sword_Idle과 같은 자세)

STANCES = {   # 디딤발: (x, y, 발끝을 돌린 각 — 왼발 +는 바깥, 오른발 -는 바깥). 자세가 바뀔 때 한 발씩 옮긴다
    "ready": ((0.12, -0.04, 10), (-0.13, 0.09, -20)),       # 기본 자세: 왼발 조금 앞, 오른발 뒤로 벌려 섬
    "step_r": ((0.12, -0.04, 14), (-0.14, -0.16, -8)),      # 오른발 반 걸음 내딛음
    "lunge_r": ((0.12, -0.04, 26), (-0.15, -0.36, -4)),     # 오른발 크게 내딛음 (궁보)
    "step_l": ((0.12, -0.24, 6), (-0.13, 0.09, -20)),       # 왼발 반 걸음 내딛음
    "wide": ((0.12, -0.04, 16), (-0.24, 0.08, -26)),        # 오른발을 옆으로 벌려 낮게 (회전베기)
}
READY_MID = ((STANCES["ready"][0][0] + STANCES["ready"][1][0]) / 2, (STANCES["ready"][0][1] + STANCES["ready"][1][1]) / 2)


# ---------------------------------------------------------------- 보간
def _hermite(p0, p1, m0, m1, s, dt):
    s2, s3 = s * s, s * s * s
    return (2 * s3 - 3 * s2 + 1) * p0 + (s3 - 2 * s2 + s) * dt * m0 + (-2 * s3 + 3 * s2) * p1 + (s3 - s2) * dt * m1


def curve(keys, t):
    """keys: [(시각, 값)] — 값은 실수 또는 Vector. 가운데 열쇠는 앞뒤 기울기(Catmull-Rom), 양 끝은 멈춤."""
    if t <= keys[0][0]:
        return keys[0][1]
    if t >= keys[-1][0]:
        return keys[-1][1]
    i = max(j for j in range(len(keys) - 1) if keys[j][0] <= t)
    (t0, p0), (t1, p1) = keys[i], keys[i + 1]

    def slope(k):
        if k == 0 or k == len(keys) - 1:
            return p0 * 0
        (ta, pa), (tb, pb) = keys[k - 1], keys[k + 1]
        return (pb - pa) / (tb - ta)
    dt = t1 - t0
    return _hermite(p0, p1, slope(i), slope(i + 1), (t - t0) / dt, dt)


def smooth(s):
    s = min(max(s, 0.0), 1.0)
    return s * s * (3 - 2 * s)


def slerp_dir(a, b, u):
    # 방향만 필요하므로 두 방향 사이 최단 회전으로
    q = a.rotation_difference(b)
    return (Quaternion().slerp(q, u) @ a).normalized()


def circle3(A, B, C):
    """세 점을 지나는 원의 중심·반지름. 거의 일직선이면 None."""
    a, b = A - C, B - C
    axb = a.cross(b)
    if axb.length < 1e-6:
        return None
    center = C + ((a.length_squared * b - b.length_squared * a).cross(axb)) / (2 * axb.length_squared)
    return center


class Strike:
    """준비 자세 A(t0) → 판정 자세 B(th) → 끝 자세 C(t1). 손은 세 점을 지나는 원호를 가속·감속하며 지난다.
    판정 순간 속도가 가장 크다. line=True면 직선(찌르기)."""

    def __init__(self, t0, th, t1, A, B, C, line=False, pw=1.6):
        self.t0, self.th, self.t1 = t0, th, t1
        self.pw = pw   # 판정까지 빨라지는 정도: 클수록 준비에서 머물다 확 벤다 (화산), 작으면 처음부터 고르게 흐른다 (무당)
        self.A, self.B, self.C = A, B, C
        self.center = None if line else circle3(A["palm"], B["palm"], C["palm"])
        if self.center is not None:
            ca, cb, cc = (A["palm"] - self.center), (B["palm"] - self.center), (C["palm"] - self.center)
            self.n = ca.cross(cc).normalized() if ca.cross(cc).length > 1e-6 else ca.cross(cb).normalized()
            # A→B→C 방향으로 도는 각
            def ang(u, v):
                a = math.atan2(self.n.dot(u.cross(v)), u.dot(v))
                return a
            ab, bc = ang(ca, cb), ang(cb, cc)
            if ab < 0:
                ab += 2 * math.pi
            if bc < 0:
                bc += 2 * math.pi
            if ab + bc > 2 * math.pi - 1e-3:   # 방향이 뒤집힌 경우: 반대 법선
                self.n = -self.n
                ab, bc = 2 * math.pi - ab, 2 * math.pi - bc
            self.ab, self.ac = ab, ab + bc
            self.ra, self.rb, self.rc = ca.length, cb.length, cc.length
            self.u0 = ca.normalized()
            self.fh = ab / self.ac
        else:
            self.fh = (B["palm"] - A["palm"]).length / max(1e-6, (C["palm"] - A["palm"]).length)
        # 칼끝은 손이 도는 면을 따라 같은 방향으로 돈다 (가장 짧은 회전으로 돌리면 머리 위로 넘어와야 할 칼이 옆으로 눕는다)
        self.tip_ab = self.tip_bc = None
        if self.center is not None:
            self.tip_ab = self._tip_path(A["tip"], B["tip"])
            self.tip_bc = self._tip_path(B["tip"], C["tip"])
        # 판정 순간에 속도가 이어지도록 뒤쪽 감속 지수를 고른다
        v_left = self.fh * pw / max(1e-4, th - t0)
        self.q = min(4.0, max(1.2, v_left * (t1 - th) / max(1e-4, 1 - self.fh)))

    def _tip_path(self, a, b):
        n = self.n
        u = a - n * a.dot(n)
        if u.length < 1e-3:
            return None
        u.normalize()
        w = n.cross(u)

        def dec(v):
            e = math.asin(max(-1.0, min(1.0, v.dot(n))))
            p = v - n * v.dot(n)
            return (math.atan2(p.dot(w), p.dot(u)) if p.length > 1e-6 else 0.0), e
        pa, ea = dec(a)
        pb, eb = dec(b)
        d = pb - pa
        while d <= -math.pi / 3:      # 손과 같은 방향으로 (조금 되감는 건 허용)
            d += 2 * math.pi
        while d > 5 * math.pi / 3:
            d -= 2 * math.pi
        return u, w, pa, d, ea, eb

    def _tip_at(self, path, s):
        u, w, pa, d, ea, eb = path
        phi, e = pa + d * s, ea + (eb - ea) * s
        return (math.cos(e) * (math.cos(phi) * u + math.sin(phi) * w) + math.sin(e) * self.n).normalized()

    def frac(self, t):
        if t <= self.th:
            s = (t - self.t0) / max(1e-4, self.th - self.t0)
            return self.fh * s ** self.pw
        s = (t - self.th) / max(1e-4, self.t1 - self.th)
        return self.fh + (1 - self.fh) * (1 - (1 - min(s, 1.0)) ** self.q)

    def hand(self, t):
        f = self.frac(t)
        # 칼끝은 처음엔 손보다 처지다가(손목이 젖혀진 채 끌려옴) 판정 순간 채찍처럼 따라잡고, 지나간 뒤 감속
        if f <= self.fh:
            u = f / max(1e-4, self.fh)
            s, path, a, b = u ** 1.3, self.tip_ab, self.A["tip"], self.B["tip"]
        else:
            u = (f - self.fh) / max(1e-4, 1 - self.fh)
            s, path, a, b = 1 - (1 - u) ** 1.3, self.tip_bc, self.B["tip"], self.C["tip"]
        tip = self._tip_at(path, s) if path else slerp_dir(a, b, s)
        if self.center is None:
            if f <= self.fh:
                palm = self.A["palm"].lerp(self.B["palm"], f / max(1e-4, self.fh))
            else:
                palm = self.B["palm"].lerp(self.C["palm"], (f - self.fh) / max(1e-4, 1 - self.fh))
            return palm, tip
        th = f * self.ac
        r = self.ra + (self.rb - self.ra) * min(1, th / max(1e-4, self.ab)) if th <= self.ab else \
            self.rb + (self.rc - self.rb) * (th - self.ab) / max(1e-4, self.ac - self.ab)
        q = Quaternion(self.n, th)
        palm = self.center + (q @ self.u0) * r
        return palm, tip


class Attack:
    """한 타. hand_keys: 원호 밖 손 열쇠 [(시각, 자세)], strike: Strike, body: 몸 열쇠들, off: 왼손 열쇠."""

    def __init__(self, name, length, hit, tail=0.28, two=False):
        self.name, self.length, self.hit, self.tail, self.two = name, length, hit, tail, two
        self.pre = []        # 준비: [(시각, 자세)] (첫 열쇠 = 시작 자세)
        self.strike = None
        self.post = []       # 마무리 뒤 자리 잡기: [(시각, 자세)] (첫 열쇠 = strike 끝)
        self.body = {k: [] for k in ("yaw", "lean", "side", "drop", "sx", "sy")}
        self.off = []        # 왼손(검결지) 위치 [(시각, Vector)]
        self.elbow = []      # 오른 팔꿈치 방향 [(시각, Vector)]
        self.stance = []     # [(시각, 이름)]
        self.grip = []       # 양손 쥐기 비중 [(시각, 0~1)] (two=True일 때, 비우면 처음부터 쥠)

    def B(self, t, yaw=None, lean=None, side=None, drop=None, sx=None, sy=None):
        for k, v in (("yaw", yaw), ("lean", lean), ("side", side), ("drop", drop), ("sx", sx), ("sy", sy)):
            if v is not None:
                self.body[k].append((t, v))
        return self

    # -------------------------------------------------- 시각 t의 손(칼)
    def hand(self, t):
        st = self.strike
        if t <= st.t0:
            keys = self.pre + [(st.t0, st.A)]
            return self._seg(keys, t)
        if t <= st.t1:
            return st.hand(t)
        keys = [(st.t1, st.C)] + self.post
        return self._seg(keys, t)

    @staticmethod
    def _seg(keys, t):
        # 열쇠 사이는 멈췄다 움직이는 부드러운 보간 (준비 자세에서 잠깐 머문 뒤 벤다)
        if t <= keys[0][0]:
            return keys[0][1]["palm"], keys[0][1]["tip"]
        for (ta, a), (tb, b) in zip(keys, keys[1:]):
            if t <= tb:
                s = smooth((t - ta) / max(1e-4, tb - ta))
                return a["palm"].lerp(b["palm"], s), slerp_dir(a["tip"], b["tip"], s)
        return keys[-1][1]["palm"], keys[-1][1]["tip"]

    def value(self, k, t, default=0.0):
        keys = self.body[k]
        return curve(keys, t) if keys else default


def feet_at(att, t):
    """디딤발 위치: 자세가 바뀌면 발을 들어(살짝) 옮겨 디딘다."""
    ks = att.stance
    out = {}
    for si, side in ((0, "l"), (1, "r")):
        prev = ks[0]
        cur = None
        for (ta, na), (tb, nb) in zip(ks, ks[1:]):
            if ta <= t <= tb:
                cur = (ta, na, tb, nb)
        if cur is None:
            name = ks[-1][1] if t > ks[-1][0] else ks[0][1]
            x, y, yaw = STANCES[name][si]
            lift = 0.0
        else:
            ta, na, tb, nb = cur
            a, b = STANCES[na][si], STANCES[nb][si]
            s = smooth((t - ta) / max(1e-4, tb - ta))
            x, y, yaw = (a[i] + (b[i] - a[i]) * s for i in range(3))
            moved = math.hypot(b[0] - a[0], b[1] - a[1])
            lift = 0.07 * math.sin(math.pi * s) if moved > 0.03 else 0.0
        out[side] = (x, y, yaw, lift)
    return out


SHOULDER_R = V(-0.192, 0.065, 1.441)
SHOULDER_L = V(0.192, 0.065, 1.441)
REACH = 0.56   # 어깨 → 손바닥(칼자루) 최대 거리 (팔 0.547 + 손바닥 0.048, 조금 덜 펴서 팔꿈치가 살짝 굽게)


def reach(palm, shoulder=SHOULDER_R, r=REACH):
    """닿지 않는 자리면 어깨 쪽으로 당긴다 (방향은 그대로). 찌르기처럼 멀리 뻗는 건 몸을 숙이고 내딛어 채운다."""
    d = palm - shoulder
    return shoulder + d * min(1.0, r / max(1e-6, d.length))


def pose_key(A, f, palm, tip, elbow, body, off, grip, ft):
    """한 프레임: 칼 쥔 오른손(palm·tip), 몸(yaw·lean·side·drop·hip_yaw·sx·sy), 왼손(검결지 위치 off, 양손 쥐기 비중 grip), 디딤발 ft."""
    palm = reach(palm)
    yaw, lean, side, drop = body["yaw"], body["lean"], body["side"], body["drop"]
    hip_yaw = body["hip_yaw"]
    chest_yaw = yaw - hip_yaw
    rots = [("pelvis", AZ, hip_yaw),
            ("spine_01", AZ, chest_yaw * 0.30), ("spine_01", AX, lean * 0.45), ("spine_01", AY, side * 0.5),
            ("spine_02", AZ, chest_yaw * 0.38), ("spine_02", AX, lean * 0.35), ("spine_02", AY, side * 0.3),
            ("spine_03", AZ, chest_yaw * 0.32), ("spine_03", AX, lean * 0.20), ("spine_03", AY, side * 0.2),
            ("neck_01", AZ, -yaw * 0.45), ("neck_01", AX, -lean * 0.45), ("Head", AZ, -yaw * 0.3), ("Head", AX, -lean * 0.25)]
    # 쇄골: 칼을 높이 들면 어깨를 올리고, 앞으로 뻗으면 어깨를 내민다
    raise_r = max(0.0, min(22.0, (palm.z - 1.42) * 70))
    reach_r = max(0.0, min(18.0, (-palm.y - 0.42) * 80))
    rots += [("clavicle_r", AY, raise_r), ("clavicle_r", AZ, reach_r)]
    hands = {"r": {"palm": palm, "point": tip, "bend": elbow}}
    off_spec = {"palm": reach(off, SHOULDER_L), "point": None, "up": V(0, 0, 1), "bend": LELB_DOWN}
    if grip > 1e-3:
        lp = palm - tip * 0.105
        if (lp - SHOULDER_L).length > REACH:   # 왼손이 못 닿으면 두 손을 같이 왼쪽으로 당긴다
            fix = (reach(lp, SHOULDER_L) - lp) * grip
            palm, lp = palm + fix, lp + fix
            hands["r"]["palm"] = palm
        grip_spec = {"palm": lp, "point": tip, "bend": LELB_DOWN}
        hands["l"] = grip_spec if grip > 0.999 else dict(off_spec, mix=(grip_spec, smooth(grip)))
        rots += [("clavicle_l", AZ, -min(14.0, reach_r + 6) * grip)]
    else:
        hands["l"] = off_spec
    feet = {}
    for s_, (x, y, fy, lift) in ft.items():
        spec = A.ground(s_, x=x, y=y, yaw=fy)
        spec["ankle"] = spec["ankle"] + Vector((0, 0, lift))
        feet[s_] = spec
    # 무게 중심은 디딤발 가운데를 따라간다
    mx = (ft["l"][0] + ft["r"][0]) / 2 - READY_MID[0]
    my = (ft["l"][1] + ft["r"][1]) / 2 - READY_MID[1]
    A.key(f, (body["sx"] + mx * 0.6, body["sy"] + my * 0.6, -drop), rots, feet, hands, chest_space=True)


def _author(arm, name):
    A = AA.Author(arm, name)
    for side in ("l", "r"):
        A.leg_ik(side)
        A.arm_ik(side)
    return A


def make_idle(arm, period=2.4):
    """주인공 기본 자세 Sword_Idle: 검을 앞으로 겨눈 채 숨 쉬듯 살짝 들썩인다 (원본 동작을 대신한다).
    검법의 시작·끝 자세와 같아서 서서 휘두르고 멈출 때 다리·팔이 튀지 않는다."""
    old = bpy.data.actions.get("Sword_Idle")
    if old is not None:
        bpy.data.actions.remove(old)
    A = _author(arm, "Sword_Idle")
    n = int(round(period * FPS)) + 1
    ready = {s_: (*STANCES["ready"][i], 0.0) for i, s_ in enumerate(("l", "r"))}
    for f in range(1, n + 1):
        ph = 2 * math.pi * (f - 1) / (n - 1)
        b = math.sin(ph)
        body = dict(yaw=0.0, hip_yaw=0.0, lean=IDLE_LEAN + 1.2 * b, side=0.0, drop=IDLE_DROP + 0.008 * math.sin(ph - 0.7), sx=0.0, sy=0.0)
        tip = (Quaternion((0, 0, 1), math.radians(2.5 * math.sin(ph + 0.9))) @ GUARD["tip"]).normalized()
        palm = GUARD["palm"] + V(0.0, 0.0, 0.008 * b)
        pose_key(A, f, palm, tip, ELB_DOWN, body, OFF_FRONT + V(0, 0, 0.006 * b), 0.0, ready)
    act = A.bake()
    print(f"[sword_author] Sword_Idle: {(n - 1) / FPS:.1f}s 숨쉬기")
    return act


def finalize(att):
    """끝 디딤: 베고 난 뒤 기본 자세로 한 걸음 되돌아온다. 양손검은 끝에 왼손을 놓는다."""
    end = att.length + att.tail
    last_t, last_n = att.stance[-1]
    if last_n != "ready":
        att.stance[-1] = (min(last_t, att.length + 0.04), last_n)
        att.stance.append((end - 0.03, "ready"))
    if att.two and not att.grip:
        att.grip = [(0.0, 1.0), (att.length, 1.0), (end - 0.05, 0.0)]


# 몸을 더 크게 쓴다: 칼은 팔이 아니라 허리로 벤다 (참고: 무게는 허리·발에서 나오고, 허리가 먼저 돌고 가슴·팔·칼이 뒤따른다)
YAW_GAIN, LEAN_GAIN = 1.3, 1.15
HIP_LEAD, HIP_SHARE = 0.05, 0.5
OFF_COUNTER = (0.35, 0.3)   # 왼손이 칼 쥔 손과 반대로 움직이는 정도 (좌우, 앞뒤): 균형을 잡는다


def bake_attack(arm, att):
    finalize(att)
    A = _author(arm, att.name)
    total = att.length + att.tail
    n = int(round(total * FPS)) + 1
    for f in range(1, n + 1):
        t = (f - 1) / FPS
        palm, tip = att.hand(t)
        body = dict(yaw=att.value("yaw", t) * YAW_GAIN, lean=att.value("lean", t) * LEAN_GAIN, side=att.value("side", t),
                    drop=att.value("drop", t), sx=att.value("sx", t), sy=att.value("sy", t),
                    hip_yaw=att.value("yaw", t + HIP_LEAD) * YAW_GAIN * HIP_SHARE)    # 허리가 가슴보다 먼저 돈다
        off = curve(att.off, t) if att.off else OFF_FRONT
        if not att.two:
            # 검결지 손은 칼 쥔 손과 반대쪽으로 움직여 몸의 균형을 잡는다 (칼이 오른쪽으로 가면 왼손은 왼쪽으로)
            d = palm - GUARD["palm"]
            off = off + V(-d.x * OFF_COUNTER[0], -d.y * OFF_COUNTER[1], 0.0)
        grip = min(1.0, max(0.0, curve(att.grip, t))) if att.grip else 0.0
        elbow = curve(att.elbow, t) if att.elbow else ELB_DOWN
        pose_key(A, f, palm, tip, elbow, body, off, grip, feet_at(att, t))
    act = A.bake()
    if A.warn > 0.01:
        print(f"[sword_author] {att.name}: 팔이 {A.warn * 100:.1f}cm 모자란 자세가 있음")
    return act


# ====================================================================== 검법 설계
def _std(a, L, tc, tf, start_yaw, cock_yaw, hit_yaw, end_yaw, lean=(0, -3, 6, 10), drop=(0.02, 0.03, 0.06, 0.08), side=None):
    """몸 열쇠: 시작 → 준비 끝(tc) → 판정(hit) → 베기 끝(tf) → 자리 잡음(L) → 기본 자세(L + tail)"""
    H = a.hit
    a.B(0, yaw=start_yaw, lean=lean[0], drop=drop[0]).B(tc, yaw=cock_yaw, lean=lean[1], drop=drop[1]) \
     .B(H, yaw=hit_yaw, lean=lean[2], drop=drop[2]).B(tf, yaw=end_yaw, lean=lean[3], drop=drop[3]) \
     .B(L, yaw=end_yaw * 0.93, lean=lean[3] * 0.9, drop=drop[3] * 0.9).B(L + a.tail, yaw=0, lean=IDLE_LEAN, drop=IDLE_DROP)
    if side:
        for t_, v in side:
            a.B(t_, side=v)


def _settle(pose, k=0.96):
    """베기 끝 자세에서 살짝 되돌아온 자리 (반동)"""
    return dict(palm=pose["palm"].lerp(GUARD["palm"], 1 - k), tip=pose["tip"])


def basic():
    """기본 검법 (문파를 고르기 전): 사선 내려베기 → 올려베기 → 몸을 돌리며 펼쳐 베기 (한손검).
    게임: 0.5초 판정 0.23초 / 0.55초 판정 0.253초 / 0.725초 판정 0.3045초 (swingTime 0.5 × 1.0·1.1·1.45, hitAt 0.46·0.46·0.42)."""
    out = []
    L, H = 0.5, 0.23
    a = Attack("Atk_B1", L, H)
    a.pre = [(0.0, GUARD)]
    a.strike = Strike(0.11, H, 0.33, HIGH_R, HIT_DOWN, LOW_L)
    a.post = [(L, _settle(LOW_L)), (L + a.tail, GUARD)]
    _std(a, L, 0.11, 0.33, 0, -30, 4, 32, lean=(IDLE_LEAN, -4, 8, 14), drop=(IDLE_DROP, 0.05, 0.08, 0.10))
    a.off = [(0, OFF_FRONT), (0.11, V(0.14, -0.30, 1.30)), (0.33, OFF_BACK), (L + a.tail, OFF_FRONT)]
    a.elbow = [(0, ELB_DOWN), (0.11, ELB_OUT), (H, ELB_DOWN), (0.33, ELB_LOW_IN), (L + a.tail, ELB_DOWN)]
    a.stance = [(0, "ready"), (0.13, "ready"), (0.29, "step_r"), (L + a.tail, "step_r")]
    out.append(a)
    L, H = 0.55, 0.253
    a = Attack("Atk_B2", L, H)
    a.pre = [(0.0, _settle(LOW_L))]
    a.strike = Strike(0.12, H, 0.37, LOW_L2, HIT_UP, HIGH_R_END)
    a.post = [(L, _settle(HIGH_R_END)), (L + a.tail, GUARD)]
    _std(a, L, 0.12, 0.37, 30, 38, 0, -28, lean=(13, 14, 4, -5), drop=(0.09, 0.10, 0.06, 0.03))
    a.off = [(0, OFF_BACK), (0.12, V(0.10, -0.30, 1.18)), (0.37, V(0.42, 0.12, 1.14)), (L + a.tail, OFF_FRONT)]
    a.elbow = [(0, ELB_LOW_IN), (0.12, ELB_LOW_IN), (H, ELB_DOWN), (0.37, ELB_OUT), (L + a.tail, ELB_DOWN)]
    a.stance = [(0, "step_r"), (0.15, "step_r"), (0.33, "ready"), (L + a.tail, "ready")]
    out.append(a)
    # 3타(마무리): 위로 올린 칼을 왼쪽으로 감아 내렸다가, 몸이 한 바퀴 도는 동안(게임 코드가 돌림) 오른쪽으로 펼쳐 벤다
    L, H = 0.725, 0.3045
    a = Attack("Atk_B3", L, H, tail=0.32)
    a.pre = [(0.0, _settle(HIGH_R_END))]
    a.strike = Strike(0.17, H, 0.43, COIL_L, P_(-0.26, -0.44, 1.30, -0.35, -0.93, 0.08), OUT_R)
    a.post = [(0.55, dict(palm=OUT_R["palm"] + V(0, 0, 0.04), tip=N(-0.76, -0.60, 0.22))), (L, _settle(OUT_R)), (L + a.tail, GUARD)]
    _std(a, L, 0.17, 0.43, -26, 40, -4, -16, lean=(-5, 4, 8, 10), drop=(0.03, 0.08, 0.10, 0.12), side=((0.43, -7), (L, -5), (L + 0.32, 0)))
    a.off = [(0, V(0.42, 0.12, 1.14)), (0.17, V(0.18, -0.20, 1.24)), (0.43, OFF_SIDE), (L, OFF_SIDE), (L + a.tail, OFF_FRONT)]
    a.elbow = [(0, ELB_OUT), (0.17, ELB_LOW_IN), (H, ELB_DOWN), (0.43, N(-0.6, 0.3, -0.8)), (L + a.tail, ELB_DOWN)]
    a.stance = [(0, "ready"), (0.15, "ready"), (0.38, "wide"), (L + a.tail, "wide")]
    out.append(a)
    return out


THRUST_HI = P_(-0.10, -0.46, 1.42, 0.05, -0.97, 0.22)     # 위로 겨눈 찌르기 (목)
THRUST_LO = P_(-0.12, -0.46, 1.18, 0.02, -0.97, -0.22)    # 아래로 겨눈 찌르기 (배)
THRUST_L = P_(-0.02, -0.46, 1.32, 0.26, -0.96, 0.04)      # 왼쪽으로 찌르기
THRUST_R = P_(-0.26, -0.42, 1.32, -0.24, -0.96, 0.04)     # 오른쪽으로 찌르기
HALF = P_(-0.22, -0.16, 1.26, 0.02, -0.99, 0.08)          # 찌른 칼을 반쯤 거둔 자리 (연속 찌르기 사이)
FLICK_HI = P_(-0.30, -0.18, 1.66, 0.10, -0.20, 0.97)      # 짧게 세워 든 칼 (작게 튕겨 내려베기 준비)
MID_L = P_(0.06, -0.34, 1.14, 0.55, -0.70, -0.45)         # 왼쪽 허리 앞에서 멈춘 칼 (크게 휘두르지 않는다)
FLICK_LO = P_(0.10, -0.26, 1.02, 0.50, -0.60, -0.62)      # 왼쪽 아래 (작게 튕겨 올려베기 준비)
FLICK_UP_END = P_(-0.34, -0.26, 1.62, -0.40, -0.45, 0.80) # 오른쪽 위에서 멈춘 칼
BLOOM_END = P_(-0.40, -0.20, 1.10, -0.55, -0.60, -0.58)   # 매화만개 뒤 칼을 오른쪽 아래로 털어 냄


def hwasan():
    """화산 매화검법 = 쾌검: 곧게 찌르고 짧게 튕겨 벤다. 크게 휘두르지 않고 칼끝이 직선으로 오가며 뚝뚝 끊어 친다.
    찌르기 → 짧은 내려베기 → 두 번 찌르기 → 짧은 올려베기 → 매화만개(부채꼴로 다섯 번 찌르기, 마무리).
    0.435초에 한 타, 판정 0.217초 (게임: swingTime 0.5 × 1.0 / 1.15). 마무리 0.609초, 판정 0.2초부터 0.0667초마다."""
    L, H = 0.4348, 0.2174
    out = []
    # 1타: 칼을 오른 허리로 끌어당겼다가 오른발을 내딛으며 곧게 찌르기 (왼손은 뒤로 뻗어 균형)
    a = Attack("Atk_H1", L, H)
    a.pre = [(0.0, GUARD)]
    a.strike = Strike(0.11, H, 0.27, DRAW, dict(palm=DRAW["palm"].lerp(THRUST["palm"], 0.8), tip=THRUST["tip"]), THRUST, line=True, pw=2.2)
    a.post = [(L, _settle(THRUST, 0.97)), (L + a.tail, GUARD)]
    _std(a, L, 0.11, 0.27, 0, -22, 6, 10, lean=(IDLE_LEAN, -2, 12, 16), drop=(IDLE_DROP, 0.05, 0.11, 0.13))
    a.B(0, sy=0).B(0.11, sy=0.04).B(H, sy=-0.05).B(0.27, sy=-0.07).B(L, sy=-0.06).B(L + a.tail, sy=0)
    a.off = [(0, OFF_FRONT), (0.11, V(0.10, -0.30, 1.28)), (0.27, V(0.44, 0.34, 1.30)), (L + a.tail, OFF_FRONT)]
    a.elbow = [(0, ELB_DOWN), (0.11, ELB_DOWN), (0.27, N(-0.2, 0.3, -1.0)), (L + a.tail, ELB_DOWN)]
    a.stance = [(0, "ready"), (0.10, "ready"), (0.23, "lunge_r"), (L + a.tail, "lunge_r")]
    out.append(a)
    # 2타: 찌른 칼을 짧게 세웠다가 손목으로 튕겨 사선 내려베기 (허리 앞에서 딱 멈춘다)
    a = Attack("Atk_H2", L, H)
    a.pre = [(0.0, _settle(THRUST, 0.97))]
    a.strike = Strike(0.12, H, 0.27, FLICK_HI, HIT_DOWN, MID_L, pw=2.2)
    a.post = [(L, _settle(MID_L)), (L + a.tail, GUARD)]
    _std(a, L, 0.12, 0.27, 10, -14, 4, 18, lean=(14, 4, 10, 12), drop=(0.11, 0.07, 0.09, 0.10))
    a.off = [(0, V(0.44, 0.34, 1.30)), (0.12, V(0.14, -0.28, 1.30)), (0.27, OFF_BACK), (L + a.tail, OFF_FRONT)]
    a.elbow = [(0, ELB_DOWN), (0.12, ELB_OUT), (H, ELB_DOWN), (0.27, ELB_LOW_IN), (L + a.tail, ELB_DOWN)]
    a.stance = [(0, "lunge_r"), (L + a.tail, "lunge_r")]
    out.append(a)
    # 3타: 두 번 찌르기 — 목을 겨눠 찌르고, 반쯤 거뒀다가 배를 겨눠 다시 찌른다
    H3b = 0.3392
    a = Attack("Atk_H3", L, H)
    a.pre = [(0.0, _settle(MID_L))]
    a.strike = Strike(0.10, H, 0.25, DRAW, dict(palm=DRAW["palm"].lerp(THRUST_HI["palm"], 0.8), tip=THRUST_HI["tip"]), THRUST_HI, line=True, pw=2.2)
    a.post = [(0.285, HALF), (H3b, THRUST_LO), (L, _settle(THRUST_LO, 0.97)), (L + a.tail, GUARD)]
    _std(a, L, 0.10, 0.25, 16, -16, 4, 8, lean=(12, 0, 12, 16), drop=(0.10, 0.06, 0.11, 0.13))
    a.B(0, sy=-0.03).B(0.10, sy=0.03).B(H, sy=-0.05).B(H3b, sy=-0.07).B(L + a.tail, sy=0)
    a.off = [(0, OFF_BACK), (0.10, V(0.10, -0.30, 1.28)), (0.25, V(0.44, 0.34, 1.30)), (L + a.tail, OFF_FRONT)]
    a.elbow = [(0, ELB_LOW_IN), (0.10, ELB_DOWN), (0.25, N(-0.2, 0.3, -1.0)), (L + a.tail, ELB_DOWN)]
    a.stance = [(0, "lunge_r"), (L + a.tail, "lunge_r")]
    out.append(a)
    # 4타: 왼쪽 아래로 짧게 낮췄다가 튕겨 사선 올려베기 (오른쪽 위에서 딱 멈춘다)
    a = Attack("Atk_H4", L, H)
    a.pre = [(0.0, _settle(THRUST_LO, 0.97))]
    a.strike = Strike(0.12, H, 0.27, FLICK_LO, HIT_UP, FLICK_UP_END, pw=2.2)
    a.post = [(L, _settle(FLICK_UP_END)), (L + a.tail, GUARD)]
    _std(a, L, 0.12, 0.27, 8, 20, 0, -18, lean=(14, 14, 6, 2), drop=(0.11, 0.11, 0.07, 0.05))
    a.off = [(0, V(0.44, 0.34, 1.30)), (0.12, V(0.10, -0.30, 1.18)), (0.27, V(0.42, 0.12, 1.14)), (L + a.tail, OFF_FRONT)]
    a.elbow = [(0, ELB_DOWN), (0.12, ELB_LOW_IN), (H, ELB_DOWN), (0.27, ELB_OUT), (L + a.tail, ELB_DOWN)]
    a.stance = [(0, "lunge_r"), (0.12, "lunge_r"), (0.26, "ready"), (L + a.tail, "ready")]
    out.append(a)
    # 5타(마무리) 매화만개: 칼을 허리로 끌어당겼다가 크게 내딛으며 부채꼴로 다섯 번 찌른다 (2프레임마다 한 번, 사이에 반쯤 거둠)
    L5, H5 = 0.6087, 0.2
    a = Attack("Atk_H5", L5, H5, tail=0.32)
    a.pre = [(0.0, _settle(FLICK_UP_END)), (0.08, DRAW)]
    a.strike = Strike(0.12, H5, 0.2001, DRAW, dict(palm=DRAW["palm"].lerp(THRUST["palm"], 0.75), tip=THRUST["tip"]), THRUST, line=True, pw=2.0)
    g = 2 / FPS
    stabs = [THRUST_L, THRUST_HI, THRUST_R, THRUST_LO]
    a.post = []
    for n, st in enumerate(stabs):
        a.post.append((H5 + g * n + g * 0.5, HALF))
        a.post.append((H5 + g * (n + 1), st))
    a.post += [(0.54, BLOOM_END), (L5, _settle(BLOOM_END, 0.98)), (L5 + a.tail, GUARD)]
    a.B(0, yaw=-18, lean=2, drop=0.05).B(0.12, yaw=-24, lean=-2, drop=0.06).B(H5, yaw=6, lean=14, drop=0.13) \
     .B(0.47, yaw=4, lean=17, drop=0.15).B(0.54, yaw=-10, lean=12, drop=0.13).B(L5, yaw=-10, lean=11, drop=0.12) \
     .B(L5 + a.tail, yaw=0, lean=IDLE_LEAN, drop=IDLE_DROP)
    a.B(0, sy=0).B(0.12, sy=0.05).B(H5, sy=-0.06).B(0.47, sy=-0.09).B(L5 + a.tail, sy=0)
    a.off = [(0, V(0.42, 0.12, 1.14)), (0.12, V(0.10, -0.30, 1.28)), (H5, V(0.44, 0.34, 1.30)), (L5, V(0.44, 0.30, 1.26)), (L5 + a.tail, OFF_FRONT)]
    a.elbow = [(0, ELB_OUT), (0.12, ELB_DOWN), (H5, N(-0.2, 0.3, -1.0)), (0.47, N(-0.2, 0.3, -1.0)), (L5 + a.tail, ELB_DOWN)]
    a.stance = [(0, "ready"), (0.10, "ready"), (0.19, "lunge_r"), (L5 + a.tail, "lunge_r")]
    out.append(a)
    return out


def jongnam():
    """종남 천하삼십육검: 두 손으로 크게 들어 무겁게 내리치는 3타. 마무리는 머리 위에서 땅으로 내려찍기.
    0.647초에 한 타, 판정 0.336초 / 마무리 0.882초, 판정 0.485초 (게임: 0.5 × 1.1 / 0.85, 0.5 × 1.5 / 0.85)."""
    L, H = 0.6471, 0.3365
    out = []
    a = Attack("Atk_J1", L, H, two=True, tail=0.3)
    a.pre = [(0.0, GUARD)]
    a.grip = [(0.0, 0.0), (0.16, 1.0), (L, 1.0), (L + a.tail - 0.05, 0.0)]
    a.strike = Strike(0.21, H, 0.46, P_(-0.26, 0.10, 1.84, 0.30, 0.58, 0.76), P_(-0.04, -0.42, 1.28, 0.30, -0.90, -0.30), LOW_L)
    a.post = [(L, _settle(LOW_L)), (L + a.tail, GUARD)]
    _std(a, L, 0.21, 0.46, 0, -32, 4, 28, lean=(IDLE_LEAN, -7, 10, 20), drop=(IDLE_DROP, 0.04, 0.10, 0.16))
    a.elbow = [(0, ELB_DOWN), (0.21, ELB_OUT), (H, ELB_DOWN), (0.46, ELB_LOW_IN), (L + a.tail, ELB_DOWN)]
    a.stance = [(0, "ready"), (0.24, "ready"), (0.42, "lunge_r"), (L + a.tail, "lunge_r")]
    out.append(a)
    a = Attack("Atk_J2", L, H, two=True, tail=0.3)
    a.pre = [(0.0, _settle(LOW_L))]
    a.strike = Strike(0.20, H, 0.46, LOW_L2, P_(-0.10, -0.44, 1.36, -0.30, -0.88, 0.36), HIGH_R_END)
    a.post = [(L, _settle(HIGH_R_END)), (L + a.tail, GUARD)]
    _std(a, L, 0.20, 0.46, 26, 36, 0, -28, lean=(18, 14, 5, -6), drop=(0.14, 0.12, 0.08, 0.03))
    a.elbow = [(0, ELB_LOW_IN), (0.2, ELB_LOW_IN), (H, ELB_DOWN), (0.46, ELB_OUT), (L + a.tail, ELB_DOWN)]
    a.stance = [(0, "lunge_r"), (0.2, "lunge_r"), (0.42, "wide"), (L + a.tail, "wide")]
    out.append(a)
    L3, H3 = 0.8824, 0.4853
    a = Attack("Atk_J3", L3, H3, tail=0.34, two=True)
    a.pre = [(0.0, _settle(HIGH_R_END)), (0.20, P_(-0.18, 0.06, 1.84, -0.10, 0.40, 0.91))]
    a.strike = Strike(0.33, H3, 0.58, OVERHEAD, P_(-0.06, -0.44, 1.30, 0.0, -0.96, -0.28), SLAM)
    a.post = [(L3, _settle(SLAM, 0.98)), (L3 + a.tail, GUARD)]
    a.B(0, yaw=-26, lean=-5, drop=0.03).B(0.33, yaw=-6, lean=-12, drop=-0.03).B(H3, yaw=0, lean=18, drop=0.17) \
     .B(0.58, yaw=0, lean=30, drop=0.26).B(L3, yaw=0, lean=27, drop=0.24).B(L3 + a.tail, yaw=0, lean=IDLE_LEAN, drop=IDLE_DROP)
    a.elbow = [(0, ELB_OUT), (0.33, N(-0.9, -0.3, 0.3)), (H3, ELB_DOWN), (0.58, N(-0.6, 0.2, -0.8)), (L3 + a.tail, ELB_DOWN)]
    a.stance = [(0, "wide"), (0.30, "wide"), (0.46, "lunge_r"), (L3 + a.tail, "lunge_r")]
    out.append(a)
    return out


def mudang():
    """무당 태극검 = 원: 칼이 늘 커다란 원을 그리며 멈추지 않는다. 몸통을 크게 돌려 왼쪽·오른쪽으로 번갈아 휘감는다 (8자).
    가로 원 베기(오→왼) → 머리 위로 칼을 돌려 반대로 가로 원 베기(왼→오) → 아래로 원을 그려 올려베기 → 태극 마무리(몸이 돌며 큰 원).
    0.475초에 한 타, 판정 0.2375초 / 마무리 0.575초, 판정 0.259초 (게임: 0.5 × 0.95, 0.5 × 1.15)."""
    L, H = 0.475, 0.2375
    out = []
    E = 1.15   # 판정까지 거의 고른 빠르기로 흐른다 (준비에서 멈추지 않는다)
    # 1타: 허리 높이로 오른쪽 뒤에서 왼쪽 뒤까지 크게 원을 그리는 가로베기
    a = Attack("Atk_M1", L, H)
    side_r = P_(-0.54, 0.10, 1.20, -0.34, 0.94, 0.02)
    end1 = P_(0.40, -0.02, 1.18, 0.92, 0.38, 0.02)
    a.pre = [(0.0, GUARD)]
    a.strike = Strike(0.08, H, 0.40, side_r, P_(-0.10, -0.50, 1.20, 0.10, -0.99, 0.0), end1, pw=E)
    a.post = [(L, end1), (L + a.tail, GUARD)]
    _std(a, L, 0.08, 0.40, 0, -48, 0, 56, lean=(IDLE_LEAN, 2, 6, 4), drop=(IDLE_DROP, 0.09, 0.10, 0.10))
    a.off = [(0, OFF_FRONT), (0.08, V(0.30, -0.10, 1.30)), (0.40, V(-0.10, 0.30, 1.30)), (L + a.tail, OFF_FRONT)]
    a.elbow = [(0, ELB_DOWN), (0.08, N(-0.8, 0.3, -0.5)), (H, ELB_DOWN), (0.40, ELB_LOW_IN), (L + a.tail, ELB_DOWN)]
    a.stance = [(0, "ready"), (0.08, "ready"), (0.30, "wide"), (L + a.tail, "wide")]
    out.append(a)
    # 2타: 왼쪽 뒤의 칼을 머리 위로 크게 돌려(운검) 넘기며 반대로 왼쪽에서 오른쪽 뒤까지 가로 원 베기
    a = Attack("Atk_M2", L, H)
    over = P_(-0.04, -0.04, 1.80, 0.72, 0.30, 0.62)
    start2 = P_(0.40, -0.14, 1.42, 0.86, -0.34, 0.38)
    end2 = P_(-0.52, 0.04, 1.36, -0.88, 0.44, 0.14)
    a.pre = [(0.0, end1), (0.06, over)]
    a.strike = Strike(0.11, H, 0.40, start2, P_(-0.08, -0.50, 1.34, -0.10, -0.99, 0.05), end2, pw=E)
    a.post = [(L, end2), (L + a.tail, GUARD)]
    _std(a, L, 0.11, 0.40, 50, 52, 0, -54, lean=(4, 0, 4, 2), drop=(0.09, 0.08, 0.09, 0.08))
    a.off = [(0, V(-0.10, 0.30, 1.30)), (0.06, V(0.20, 0.10, 1.50)), (0.40, V(0.50, 0.10, 1.30)), (L + a.tail, OFF_FRONT)]
    a.elbow = [(0, ELB_LOW_IN), (0.06, ELB_OUT), (H, ELB_DOWN), (0.40, ELB_OUT), (L + a.tail, ELB_DOWN)]
    a.stance = [(0, "wide"), (0.12, "wide"), (0.34, "ready"), (L + a.tail, "ready")]
    out.append(a)
    # 3타: 오른쪽 뒤의 칼을 아래로 원을 그려 떨어뜨렸다가 앞에서 왼쪽 위로 크게 올려베기
    a = Attack("Atk_M3", L, H)
    low3 = P_(-0.48, -0.04, 1.00, -0.62, 0.56, -0.56)
    end3 = P_(0.26, -0.22, 1.66, 0.58, -0.30, 0.76)
    a.pre = [(0.0, end2)]
    a.strike = Strike(0.07, H, 0.40, low3, P_(-0.06, -0.48, 1.26, 0.0, -0.95, 0.30), end3, pw=E)
    a.post = [(L, end3), (L + a.tail, GUARD)]
    _std(a, L, 0.07, 0.40, -50, -40, 0, 30, lean=(2, 10, 6, -4), drop=(0.08, 0.13, 0.09, 0.04))
    a.off = [(0, V(0.50, 0.10, 1.30)), (0.07, V(0.40, -0.10, 1.20)), (0.40, V(0.30, 0.26, 1.10)), (L + a.tail, OFF_FRONT)]
    a.elbow = [(0, ELB_OUT), (0.07, ELB_DOWN), (H, ELB_DOWN), (0.40, N(0.2, 0.2, -1.0)), (L + a.tail, ELB_DOWN)]
    a.stance = [(0, "ready"), (0.07, "ready"), (0.30, "step_l"), (L + a.tail, "step_l")]
    out.append(a)
    # 4타(마무리) 태극: 왼쪽 위의 칼을 감아 모았다가, 몸이 도는 동안(게임 코드가 돌림) 오른쪽 높이 펼쳐 큰 원을 그린다
    L4, H4 = 0.575, 0.2588
    a = Attack("Atk_M4", L4, H4, tail=0.32)
    a.pre = [(0.0, end3)]
    a.strike = Strike(0.10, H4, 0.40, P_(0.16, -0.10, 1.36, 0.84, 0.50, 0.20), P_(-0.24, -0.44, 1.44, -0.30, -0.94, 0.14), P_(-0.58, -0.22, 1.50, -0.74, -0.64, 0.22), pw=E)
    a.post = [(L4, _settle(P_(-0.56, -0.24, 1.48, -0.68, -0.70, 0.24))), (L4 + a.tail, GUARD)]
    _std(a, L4, 0.10, 0.40, 30, 46, -4, -20, lean=(-4, 2, 4, 6), drop=(0.04, 0.07, 0.08, 0.10), side=((0.40, -6), (L4, -4), (L4 + 0.32, 0)))
    a.off = [(0, V(0.30, 0.26, 1.10)), (0.10, V(0.20, -0.18, 1.30)), (0.40, OFF_SIDE), (L4, OFF_SIDE), (L4 + a.tail, OFF_FRONT)]
    a.elbow = [(0, N(0.2, 0.2, -1.0)), (0.10, ELB_LOW_IN), (H4, ELB_DOWN), (0.40, N(-0.6, 0.3, -0.8)), (L4 + a.tail, ELB_DOWN)]
    a.stance = [(0, "step_l"), (0.10, "step_l"), (0.36, "wide"), (L4 + a.tail, "wide")]
    out.append(a)
    return out


def report_paths():
    for att in basic() + hwasan() + jongnam() + mudang():
        st = att.strike
        if st.tip_ab:
            print(f"[sword_author] {att.name}: 칼끝 회전 준비→판정 {math.degrees(st.tip_ab[3]):.0f}°, 판정→끝 {math.degrees(st.tip_bc[3]):.0f}°, 손 {math.degrees(st.ac):.0f}°")


def stance_at(att, t):
    name = att.stance[0][1]
    for tk, nk in att.stance:
        if tk <= t:
            name = nk
    return name


def loop_entry(opener, fin, name):
    """마무리(fin)를 휘두른 뒤 곧바로 1타(opener)로 돌아올 때 쓰는 1타: 시작 자세 = 마무리 끝 자세.
    (기본 자세에서 시작하는 1타를 그대로 쓰면 팔·다리가 기본 자세로 순간 이동한다)"""
    a = copy.deepcopy(opener)
    a.name = name
    tF = fin.length
    palm, tip = fin.hand(tF)
    a.pre = [(0.0, dict(palm=palm, tip=tip))]
    for k, keys in a.body.items():
        v = fin.value(k, tF)
        if keys and keys[0][0] == 0:
            keys[0] = (0.0, v)
        elif abs(v) > 1e-4:
            keys[:0] = [(0.0, v), (a.strike.t0, 0.0)]
    if a.off and fin.off:
        a.off[0] = (0.0, curve(fin.off, tF))
    if a.elbow and fin.elbow:
        a.elbow[0] = (0.0, curve(fin.elbow, tF))
    a.stance = [(0.0, stance_at(fin, tF))] + [k for k in opener.stance if k[0] >= opener.strike.th]
    if a.two:
        a.grip = [(0.0, 1.0), (a.length, 1.0), (a.length + a.tail - 0.05, 0.0)]
    return a


def make_sword_actions(arm, out_dir):
    """검법 동작을 굽는다: 기본 3 + 문파 검법 기획안의 검법(문파마다 일반 검법 5개 + 최종 비기 1개) + 마무리 뒤 1타(*1L).
    게임이 판정 순간을 맞추도록 AttackClips.txt (이름 길이 판정(0~1) 회전) 를 쓴다. 게임은 이 목록으로 애니메이터를 만든다."""
    import sword_arts
    make_idle(arm)
    lines = []
    Bc, H, J, M = basic(), hwasan(), jongnam(), mudang()
    arts, spins = sword_arts.build(H, J, M)
    # 칠매검 마무리(H5)는 sword_arts가 좌우로 갈라 베는 동작으로 새로 만든다 (예전 매화만개는 비기 이십사수매화검법으로)
    base = Bc + H[:4] + J + M[:4] + [loop_entry(Bc[0], Bc[-1], "Atk_B1L")]
    for att in base + arts:
        act = bake_attack(arm, att)
        length = (act.frame_end - 1) / FPS
        spin = att.name in ("Atk_B3", "Atk_M4") + tuple(spins)
        lines.append(f"{att.name} {length:.4f} {att.hit / length:.4f} {int(spin)}")
        print(f"[sword_author] {att.name}: {length:.2f}s, 판정 {att.hit:.3f}s")
    rep = os.path.join(out_dir, "Resources", "AttackClips.txt")
    os.makedirs(os.path.dirname(rep), exist_ok=True)
    with open(rep, "w", encoding="utf-8") as fp:
        fp.write("\n".join(lines) + "\n")
    print("[sword_author] wrote", rep, len(lines), "동작")
