"""주인공 옷차림 2판 (2026-12-10) — 기준 그림(흰 도포, 청회색 단, 넓은 허리띠, 검은 토시·장화, 머리띠 끈)을 따른다.

make_characters.py 가 불러 쓴다.
- 조각을 뼈 하나에 붙이던 1판과 달리, 몸통·소매·바지·도포 자락을 이어진 면(로프트)으로 만들고
  관절 근처는 두 뼈에 나눠 실어 자연스럽게 굽힌다.
- 흔들림 뼈(spr_*): 도포 자락 8줄, 머리띠 끈 2줄, 옆머리 2줄. 게임(Unity ClothSpring)이 중력·관성·다리 충돌로 움직인다.
  각 줄 끝에는 _end 뼈를 두어 Unity에서 끝 위치를 알 수 있게 한다.
- 경공 도약(Qinggong_Leap): 깊게 웅크렸다(준비) 박차 오르고 두 팔을 날개처럼 펼치는 동작.
좌표: T자 쉬는 자세, 캐릭터 정면 -Y, 왼쪽 +X, 위 +Z (미터).
"""
import math

import bmesh
import bpy
from mathutils import Matrix, Vector

AX, AY, AZ = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))


# ---------------------------------------------------------------- 메시 도우미
def mesh_part(B, name, verts, faces, weights, mats, face_mats=None, solid=0.0):
    """정점·면·정점별 뼈 가중치({뼈: 값})로 조각을 만들어 B.parts 에 넣는다. solid>0 이면 두께를 준다(양면)."""
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(v) for v in verts], [], faces)
    for m in mats:
        me.materials.append(m)
    if face_mats:
        for poly, mi in zip(me.polygons, face_mats):
            poly.material_index = mi
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    groups = {}
    for vi, wd in enumerate(weights):
        for bn, w in wd.items():
            if w <= 1e-4:
                continue
            g = groups.get(bn)
            if g is None:
                g = groups[bn] = o.vertex_groups.new(name=bn)
            g.add([vi], w, "ADD")
    if solid > 0:
        bpy.ops.object.select_all(action="DESELECT")
        o.select_set(True)
        bpy.context.view_layer.objects.active = o
        mod = o.modifiers.new("Solid", "SOLIDIFY")
        mod.thickness = solid
        mod.offset = 0.0
        bpy.ops.object.modifier_apply(modifier=mod.name)
    B.parts.append(o)
    return o


def loft(B, name, rings, weights, mat, closed=True, cap0=False, cap1=False, mats=None, face_mat=None, solid=0.0):
    """rings: [[점...], ...] 같은 개수의 고리를 차례로 잇는다. weights: 고리마다 {뼈: 값} 또는 정점마다 목록."""
    n = len(rings[0])
    verts, wts, faces = [], [], []
    for i, ring in enumerate(rings):
        for j, p in enumerate(ring):
            verts.append(p)
            w = weights[i]
            wts.append(w[j] if isinstance(w, list) else w)
    seg = n if closed else n - 1
    fm = []
    for i in range(len(rings) - 1):
        for j in range(seg):
            a, b = i * n + j, i * n + (j + 1) % n
            faces.append((a, b, b + n, a + n))
            fm.append(face_mat(i, j) if face_mat else 0)
    for cap, idx in ((cap0, 0), (cap1, len(rings) - 1)):
        if not cap:
            continue
        c = sum((Vector(p) for p in rings[idx]), Vector()) / n
        verts.append(c)
        w = weights[idx]
        wts.append(w[0] if isinstance(w, list) else w)
        ci = len(verts) - 1
        for j in range(n):
            faces.append((idx * n + j, idx * n + (j + 1) % n, ci))
            fm.append(0)
    return mesh_part(B, name, verts, faces, wts, mats or [mat], fm if face_mat else None, solid)


def strip(B, name, pts, widths, thick, mat, weights, side=None, normals=None):
    """중심선 pts를 따라가는 띠(깃·머리띠 끈·옆머리). normals를 주면 그 면에 붙고, 아니면 side 방향으로 폭을 낸다."""
    n = len(pts)
    verts, wts, faces = [], [], []
    for i, p in enumerate(pts):
        t = (pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized()
        if normals is not None:
            nrm = normals[i].normalized()
            s = nrm.cross(t).normalized()
        else:
            s = (side - t * side.dot(t)).normalized()
            nrm = s.cross(t).normalized()
        w = widths[i] / 2
        for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            verts.append(p + s * a * w + nrm * b * thick / 2)
            wts.append(weights[i])
    for i in range(n - 1):
        for k in range(4):
            a, b = i * 4 + k, i * 4 + (k + 1) % 4
            faces.append((a, b, b + 4, a + 4))
    faces.append((0, 1, 2, 3))
    faces.append(((n - 1) * 4 + 3, (n - 1) * 4 + 2, (n - 1) * 4 + 1, (n - 1) * 4))
    return mesh_part(B, name, verts, faces, wts, [mat])


def seg_w(v, knots):
    """v 위치에서의 뼈 가중치. knots=[(위치, 뼈)...] 오름차순. 이웃한 매듭의 뼈가 다르면 그 사이에서 섞는다."""
    if v <= knots[0][0]:
        return {knots[0][1]: 1.0}
    for (a, ba), (b, bb) in zip(knots, knots[1:]):
        if v <= b:
            if ba == bb:
                return {ba: 1.0}
            t = (v - a) / (b - a)
            t = t * t * (3 - 2 * t)
            return {ba: 1 - t, bb: t}
    return {knots[-1][1]: 1.0}


def ellipse(cx, cy, z, rx, ry, n, a0=0.0):
    """수평 타원 고리. 각도 0 = 정면(-Y), +각도 = 왼쪽(+X)."""
    out = []
    for k in range(n):
        a = a0 + 2 * math.pi * k / n
        out.append(Vector((cx + rx * math.sin(a), cy - ry * math.cos(a), z)))
    return out


def ring_x(x, cy, cz, ry, rz, n):
    """X축(팔 방향)에 수직인 고리."""
    return [Vector((x, cy + ry * math.cos(2 * math.pi * k / n), cz + rz * math.sin(2 * math.pi * k / n))) for k in range(n)]


def lerp_table(table, z):
    """table=[(z, a, b, c...)] z 오름차순. 선형 보간한 값 튜플."""
    if z <= table[0][0]:
        return table[0][1:]
    for r0, r1 in zip(table, table[1:]):
        if z <= r1[0]:
            t = (z - r0[0]) / (r1[0] - r0[0])
            return tuple(a + (b - a) * t for a, b in zip(r0[1:], r1[1:]))
    return table[-1][1:]


# 문파마다 확연히 다른 옷차림 (색은 make_characters.py의 팔레트)
#  hem: 도포 밑단 높이 / sleeve: 소매 굵기 배율, drop: 소매 자락 처짐 배율 / head: 머리 모양 / emblem: 등 무늬 / sword: 검 모양
STYLES = {
    # 화산파: 검은 무복에 매화빛 단. 무릎까지 오는 짧은 자락·좁은 소매로 날렵하게, 높이 묶은 말총머리에 붉은 댕기, 등에 매화
    "Hwasan": dict(hem=0.55, sleeve=0.82, drop=0.35, head="ponytail", emblem="plum", sword="plum", shoulder=False, belt="sash"),
    # 종남파: 짙은 남색 도포에 황토빛 단. 넓은 삿갓, 가죽 어깨받이, 쇠 장식 가죽띠, 폭 넓은 무거운 검
    "Jongnam": dict(hem=0.33, sleeve=1.0, drop=0.8, head="hat", emblem=None, sword="broad", shoulder=True, belt="leather"),
    # 무당파: 옅은 청회색 도복이 발목까지. 아주 넓은 소매, 상투에 도관(관), 등까지 내려오는 긴 머리, 등에 태극
    "Mudang": dict(hem=0.16, sleeve=1.32, drop=1.6, head="crown", emblem="taiji", sword="jade", shoulder=False, belt="sash"),
}


# 몸통 단면 (z, 가로 반지름, 앞뒤 반지름, 앞뒤 중심)
TORSO = [
    (0.90, 0.160, 0.120, 0.012),
    (1.05, 0.150, 0.110, 0.012),
    (1.17, 0.158, 0.114, 0.008),
    (1.31, 0.178, 0.124, 0.004),
    (1.40, 0.186, 0.116, 0.012),
    (1.448, 0.178, 0.104, 0.018),   # 어깨 끝
    (1.482, 0.146, 0.088, 0.020),   # 어깨선이 목 쪽으로 완만하게 올라간다
    (1.502, 0.104, 0.074, 0.020),
    (1.516, 0.064, 0.060, 0.018),
]
TORSO_KNOTS = [(0.95, "pelvis"), (1.06, "spine_01"), (1.13, "spine_01"), (1.22, "spine_02"), (1.28, "spine_02"),
               (1.38, "spine_03"), (1.47, "spine_03"), (1.53, "neck_01")]


def torso_point(x, z, off=0.012, back=False):
    rx, ry, cy = lerp_table(TORSO, z)
    u = max(-0.97, min(0.97, x / rx))
    y = cy + (1 if back else -1) * ry * math.sqrt(1 - u * u)
    nrm = Vector((x / (rx * rx), (y - cy) / (ry * ry), 0)).normalized()
    return Vector((x, y, z)) + nrm * off, nrm


# 도포 자락 단면 (z, 가로, 앞뒤, 중심)
SKIRT = [
    (0.14, 0.302, 0.282, -0.012),   # 발목까지 오는 긴 자락(무당) — 흔들림 줄은 0.33까지, 그 아래는 마지막 마디를 따른다
    (0.33, 0.285, 0.266, -0.012),
    (0.52, 0.262, 0.248, -0.013),
    (0.70, 0.240, 0.212, -0.005),
    (0.90, 0.205, 0.158, 0.012),
    (1.04, 0.168, 0.128, 0.012),
]
SKIRT_CHAINS = [15 + 30 * k if k < 6 else 15 + 30 * k - 360 for k in range(12)]   # 줄마다 각도 (0=정면, +=왼쪽): 15, 45 … 165, -165 … -15
SKIRT_GAP = 30.0                                                               # 이웃한 줄 사이 각도
SKIRT_JOINTS = [1.04, 0.80, 0.57, 0.33]                                    # 줄의 관절 높이 (뼈 3개)


# 머리 단면 (머리 중심 hc 기준 z, 가로 반지름, 앞뒤 반지름, 앞뒤 중심). 각진 타원(HEAD_SQ>2)이라 얼굴 앞면이 평평하고 턱이 갸름하다
HEAD = [
    (-0.120, 0.026, 0.016, -0.070),   # 턱 끝
    (-0.104, 0.052, 0.038, -0.058),
    (-0.080, 0.075, 0.066, -0.034),
    (-0.048, 0.092, 0.088, -0.015),   # 턱선
    (-0.015, 0.100, 0.104, -0.006),   # 광대
    (0.020, 0.105, 0.112, 0.000),     # 눈
    (0.055, 0.104, 0.114, 0.006),
    (0.088, 0.096, 0.108, 0.010),     # 이마
    (0.116, 0.078, 0.092, 0.014),
    (0.136, 0.048, 0.060, 0.018),
    (0.146, 0.014, 0.018, 0.020),     # 정수리
]
HEAD_SQ = 2.5
# 머리카락이 시작하는 높이 (앞=0°에서 뒤=180°까지 각도별). 이마는 드러나고 귀 위로 돌아 목덜미까지
HAIRLINE = [(0, 0.094), (12, 0.092), (26, 0.09), (48, 0.072), (68, 0.032), (80, -0.012), (92, 0.026), (108, -0.03), (130, -0.068), (155, -0.088), (180, -0.096)]


def _sq(u, e):
    return math.copysign(abs(u) ** (2.0 / e), u)


def head_point(hc, a_deg, z, grow=0.0):
    """머리 겉면의 점: a_deg 0=정면, +=왼쪽. grow만큼 바깥으로 (머리카락·머리띠 두께)."""
    rx, ry, cy = lerp_table(HEAD, z)
    a = math.radians(a_deg)
    return hc + Vector(((rx + grow) * _sq(math.sin(a), HEAD_SQ), cy - (ry + grow) * _sq(math.cos(a), HEAD_SQ), z))


def face_y(hc, x, z):
    """얼굴 앞면에서 가로 x(머리 중심 기준), 높이 z인 곳의 y (월드)."""
    rx, ry, cy = lerp_table(HEAD, z)
    u = min(0.995, abs(x) / rx)
    return hc.y + cy - ry * (1 - u ** HEAD_SQ) ** (1 / HEAD_SQ)


def face_normal(hc, x, z):
    rx, ry, cy = lerp_table(HEAD, z)
    u = min(0.995, abs(x) / rx)
    v = (1 - u ** HEAD_SQ) ** (1 / HEAD_SQ)
    return Vector((math.copysign(u ** (HEAD_SQ - 1) / rx, x), -(v ** (HEAD_SQ - 1)) / ry, 0.25 / ry)).normalized()


def head_normal(hc, a_deg, z, grow=0.0):
    """머리 겉면의 바깥 방향 (가닥이 머리에 붙어 눕게)."""
    p = head_point(hc, a_deg, z, grow)
    ta = head_point(hc, a_deg + 2, z, grow) - head_point(hc, a_deg - 2, z, grow)
    tz = head_point(hc, a_deg, z + 0.004, grow) - head_point(hc, a_deg, z - 0.004, grow)
    n = ta.cross(tz)
    if n.dot(p - (hc + Vector((0, 0, z * 0.3)))) < 0:
        n = -n
    return n.normalized()


def hairline(a_deg):
    a = abs(((a_deg + 180) % 360) - 180)
    return lerp_table(HAIRLINE, a)[0]


def hair_grow(a_deg, z):
    """머리카락 두께: 뒤통수와 정수리 쪽이 더 부풀었다."""
    a = math.radians(a_deg)
    return 0.012 + 0.012 * max(0.0, -math.cos(a)) + 0.008 * max(0.0, min(1.0, (z - 0.06) / 0.08))


# 소매 단면 (어깨에서 손 쪽 거리 x, 앞뒤 반지름, 위아래 반지름, 아래로 늘어진 길이). 손목 쪽이 넓게 벌어지고 아래로 처진다
SLEEVE = [   # (x, 앞뒤 반지름, 팔 위로 반지름, 팔 아래로 반지름, 아래로 늘어진 길이): 윗면은 팔에 붙고 아랫면만 넓게 처진다
    (0.11, 0.052, 0.030, 0.050, 0.0),
    (0.16, 0.058, 0.036, 0.058, 0.0),
    (0.23, 0.064, 0.042, 0.068, 0.0),
    (0.32, 0.070, 0.046, 0.078, 0.0),
    (0.42, 0.079, 0.050, 0.088, 0.012),
    (0.50, 0.088, 0.054, 0.096, 0.06),
    (0.56, 0.097, 0.058, 0.103, 0.11),
    (0.605, 0.105, 0.062, 0.110, 0.15),
]
SLEEVE_DROP = 0.15


def sleeve_ring(sx, x, cy, cz, grow=0.0, n=12, wide=1.0, dropk=1.0):
    """소매 고리: 점들, 점마다 늘어진 비율(0~1). 아랫부분이 늘어져 넓은 소매 자락이 된다.
    wide: 앞뒤·아래 반지름 배율(어깨 쪽은 덜), dropk: 늘어진 길이 배율."""
    ry, rt, rb, drop = lerp_table(SLEEVE, x)
    t = min(1.0, max(0.0, (x - 0.2) / 0.4))
    wk = 1.0 + (wide - 1.0) * (0.35 + 0.65 * t)
    ry, rb, drop = ry * wk, rb * wk, drop * dropk
    pts, fr = [], []
    for k in range(n):
        ph = 2 * math.pi * k / n
        c, sn = math.cos(ph), math.sin(ph)
        d = drop * (-sn) ** 1.5 if sn < 0 else 0.0
        rz = rt if sn >= 0 else rb
        pts.append(Vector((sx * (x + d * 0.15), cy + (ry + grow) * c, cz + (rz + grow) * sn - d)))
        fr.append(min(1.0, d / (SLEEVE_DROP * max(0.2, dropk))))
    return pts, fr


def skirt_point(theta_deg, z, scale=1.0):
    rx, ry, cy = lerp_table(SKIRT, z)
    a = math.radians(theta_deg)
    return Vector((rx * scale * math.sin(a), cy - ry * scale * math.cos(a), z))


# ---------------------------------------------------------------- 흔들림 뼈
def head_center(arm):
    return arm.data.bones["Head"].head_local + Vector((0, -0.01, 0.11))


def spring_chains(arm):
    """(줄 이름, 부모 뼈, 관절 점들) 목록. 점 n개 = 뼈 n-1개."""
    hc = head_center(arm)
    chains = []
    for k, th in enumerate(SKIRT_CHAINS):
        chains.append((f"spr_skirt{k}", "pelvis", [skirt_point(th, z) for z in SKIRT_JOINTS]))
    # 머리띠 끈: 뒤통수 왼쪽 매듭에서 등 위로 길게
    knot = hc + Vector((0.024, 0.152, 0.1))
    chains.append(("spr_bandA", "Head", [knot + Vector(v) for v in
                   ((0, 0, 0), (0.01, 0.03, -0.1), (0.016, 0.042, -0.2), (0.02, 0.048, -0.3), (0.024, 0.05, -0.4))]))
    chains.append(("spr_bandB", "Head", [knot + Vector(v) for v in
                   ((-0.022, 0, 0), (-0.02, 0.028, -0.09), (-0.017, 0.04, -0.18), (-0.014, 0.046, -0.28))]))
    # 넓은 소매 자락: 팔꿈치 아래에서 손목 쪽으로 늘어진 부분 (팔뚝에 매달려 중력·관성으로 흔들린다)
    B = arm.data.bones
    for s, sx in (("l", 1), ("r", -1)):
        sh = B[f"upperarm_{s}"].head_local
        cy, cz = sh.y, sh.z - 0.004
        chains.append((f"spr_sleeve{s}", f"lowerarm_{s}", [Vector((sx * x, cy, cz + z)) for x, z in
                       ((0.47, -0.082), (0.54, -0.16), (0.60, -0.245))]))
    # 옆머리: 관자놀이에서 턱 아래까지
    for s, sx in (("l", 1), ("r", -1)):
        chains.append((f"spr_lock{s}", "Head", [head_point(hc, sx * 56, 0.052, 0.024),
                       hc + Vector((sx * 0.113, -0.068, -0.03)), hc + Vector((sx * 0.098, -0.062, -0.122))]))
    return chains


def add_spring_bones(arm):
    chains = spring_chains(arm)
    bpy.ops.object.select_all(action="DESELECT")
    arm.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="EDIT")
    eb = arm.data.edit_bones
    for name, parent, pts in chains:
        prev = eb[parent]
        for i in range(len(pts) - 1):
            b = eb.new(f"{name}_{i + 1}")
            b.head, b.tail = pts[i], pts[i + 1]
            b.parent = prev
            b.use_connect = i > 0
            prev = b
        d = (pts[-1] - pts[-2]).normalized()
        e = eb.new(f"{name}_end")
        e.head, e.tail = pts[-1], pts[-1] + d * 0.03
        e.parent = prev
        e.use_connect = True
    bpy.ops.object.mode_set(mode="OBJECT")
    print("[player_outfit] spring chains:", len(chains))
    return chains


def chain_w(name, i, nbones, frac):
    """줄의 i번째 관절(0=뿌리)에서 frac(0~1)만큼 다음 관절 쪽 점의 가중치."""
    if i >= nbones:
        return {f"{name}_{nbones}": 1.0}
    if frac <= 0.0 and i > 0:
        return {f"{name}_{i}": 0.5, f"{name}_{i + 1}": 0.5}
    return {f"{name}_{i + 1}": 1.0}


# ---------------------------------------------------------------- 몸
def build_head(B, arm, pal, hc, st):
    """머리 3판: 각진 타원 단면으로 깎은 얼굴(갸름한 턱, 평평한 얼굴 앞면), 아몬드 눈·각진 눈썹·콧날·입선,
    이마선이 있는 머리카락(뒷머리 끝은 뾰족한 가닥), 이마를 덮는 앞머리 가닥, 상투·끈·비녀, 머리띠."""
    trim, trim2, skin, hair = pal["trim"], pal["trim_dark"], pal["skin"], pal["hair"]
    HW = {"Head": 1.0}
    nk = B.head["neck_01"]
    loft(B, "Neck", [ellipse(0, nk.y, z, 0.054, 0.053, 8) for z in (1.47, 1.53, 1.60)],
         [{"neck_01": 1.0}, {"neck_01": 1.0}, {"neck_01": 0.4, "Head": 0.6}], skin)
    # 얼굴·머리통: 14각 고리 11개
    angles = [360.0 * k / 14 for k in range(14)]
    rings = [[head_point(hc, a, z) for a in angles] for z, *_ in HEAD]
    loft(B, "Face", rings, [HW] * len(rings), skin, cap0=True, cap1=True)

    def on_face(x, z, lift):
        return Vector((hc.x + x, face_y(hc, x, z) - lift, hc.z + z))

    for side in (1, -1):
        # 눈: 바깥 끝이 살짝 올라간 아몬드 흰자, 검은 눈동자, 빛 한 점, 굵은 윗눈꺼풀 선
        ex, ez = side * 0.040, 0.016

        def eye_poly(name, shape, lift, mat, mirror=True):
            pts = [on_face(ex + (side if mirror else 1) * u, ez + v, lift) for u, v in shape]
            if side < 0 and mirror:
                pts.reverse()
            mesh_part(B, name, pts, [tuple(range(len(pts)))], [HW] * len(pts), [mat], solid=0.002)

        eye_poly(f"EyeWhite_{side}", [(-0.021, -0.001), (-0.012, 0.008), (0.002, 0.0105), (0.016, 0.0085), (0.023, 0.004),
                                      (0.014, -0.005), (0.0, -0.0075), (-0.012, -0.006)], 0.0012, pal["eye_white"])
        eye_poly(f"Eye_{side}", [(-0.0068 * math.cos(math.radians(a)) + 0.001, 0.0016 + 0.0086 * math.sin(math.radians(a)))
                                 for a in range(0, 360, 45)], 0.0022, pal["eye"])
        eye_poly(f"EyeLight_{side}", [(0.0012, 0.0042), (0.0048, 0.0042), (0.0048, 0.0078), (0.0012, 0.0078)], 0.0032,
                 pal["eye_white"], mirror=False)
        lid = [(-0.022, 0.0), (-0.012, 0.0095), (0.002, 0.012), (0.016, 0.0098), (0.027, 0.0064)]
        lpts = [on_face(ex + side * u, ez + v, 0.003) for u, v in lid]
        strip(B, f"EyeLid_{side}", lpts, [0.0015, 0.0036, 0.0042, 0.0036, 0.0016], 0.003, hair, [HW] * 5,
              normals=[face_normal(hc, ex + side * u, ez + v) for u, v in lid])
        # 눈썹: 안쪽은 낮고 바깥으로 치켜 올라간 굵은 눈썹
        bx = [(0.015, 0.041), (0.040, 0.049), (0.068, 0.052)]
        pts = [on_face(side * x, z, 0.003) for x, z in bx]
        strip(B, f"Brow_{side}", pts, [0.012, 0.011, 0.005], 0.006, hair, [HW] * 3,
              normals=[face_normal(hc, side * x, z) for x, z in bx])
        # 귀
        rx, ry, cy = lerp_table(HEAD, -0.008)
        B.box("Head", (0.016, 0.03, 0.044), hc + Vector((side * (rx + 0.004), cy + 0.012, 0.0)), skin)
    # 콧날: 미간에서 코끝으로 내려오는 쐐기
    top, tip = on_face(0, 0.022, 0.001), on_face(0, -0.022, 0.017)
    wl, wr, bot = on_face(0.012, -0.027, 0.005), on_face(-0.012, -0.027, 0.005), on_face(0, -0.032, 0.006)
    mesh_part(B, "Nose", [top, tip, wl, wr, bot], [(0, 1, 2), (0, 3, 1), (1, 4, 2), (1, 3, 4), (0, 2, 4, 3)], [HW] * 5, [skin])
    # 입: 가는 선
    mx = [(-0.016, -0.0615), (0.0, -0.063), (0.016, -0.0615)]
    strip(B, "Mouth", [on_face(x, z, 0.001) for x, z in mx], [0.0035] * 3, 0.003, pal["mouth"], [HW] * 3,
          normals=[face_normal(hc, x, z) for x, z in mx])

    # 머리카락: 이마선에서 정수리까지 7고리, 뒷머리 끝은 뾰족한 가닥
    ha = [360.0 * k / 18 for k in range(18)]
    rings = []
    for k in range(7):
        t = k / 6
        ring = []
        for j, a in enumerate(ha):
            z0 = hairline(a)
            z = z0 + (0.152 - z0) * t ** 1.1
            if k == 0 and abs(((a + 180) % 360) - 180) > 118:
                z += -0.017 if j % 2 == 0 else 0.004
            ring.append(head_point(hc, a, min(z, 0.146), hair_grow(a, z)) + Vector((0, 0, max(0.0, z - 0.146))))
        rings.append(ring)
    loft(B, "HairCap", rings, [HW] * len(rings), hair, cap1=True)
    head = st["head"]
    knot = hc + Vector((0.024, 0.152, 0.1))
    if head == "ponytail":
        # 화산: 뒤통수 높이 묶은 말총머리 (머리카락은 흔들림 줄 spr_bandA를 따른다). 묶은 자리에 붉은 끈
        B.sphere("Head", 0.04, hc + Vector((0, 0.1, 0.125)), hair, scale=(1, 0.9, 0.9))
        B.segment("Head", 0.032, 0.03, trim, a=hc + Vector((0, 0.128, 0.11)), b=hc + Vector((0, 0.148, 0.096)), verts=10)
    elif head == "crown":
        # 무당: 정수리 상투에 은빛 도관(위가 넓은 관)과 옥 비녀. 긴 머리는 등까지 (spr_bandA)
        B.sphere("Head", 0.044, hc + Vector((0, 0.022, 0.17)), hair, scale=(1, 1, 0.86))
        rings = []
        for z, rx, ry in ((0.150, 0.036, 0.046), (0.19, 0.044, 0.052), (0.225, 0.05, 0.058)):
            rings.append(ellipse(0, 0.022 + hc.y, hc.z + z, rx, ry, 8))
        loft(B, "Crown", [[p + Vector((hc.x, 0, 0)) for p in r] for r in rings], [HW] * 3, pal["brass"], cap0=True, cap1=True)
        B.box("Head", (0.016, 0.11, 0.05), hc + Vector((0, 0.022, 0.215)), pal["brass"])   # 관 가운데 등줄
        pin_a, pin_b = hc + Vector((-0.085, 0.022, 0.19)), hc + Vector((0.09, 0.022, 0.19))
        B.segment("Head", 0.0055, 0.0045, pal["jade"], a=pin_a, b=pin_b, verts=6)
        B.sphere("Head", 0.011, pin_a, pal["jade"])
    else:
        # 상투: 정수리의 둥근 머리 묶음 + 끈 + 금빛 비녀 (삿갓 속)
        B.sphere("Head", 0.046, hc + Vector((0, 0.03, 0.176)), hair, scale=(1, 1, 0.86))
        B.segment("Head", 0.04, 0.035, trim, a=hc + Vector((0, 0.028, 0.144)), b=hc + Vector((0, 0.03, 0.161)), verts=10)
    if head in ("hat", "band"):
        # 머리띠: 이마는 피부 위, 옆·뒤는 머리카락 위를 감는다. 앞이 낮고 뒤가 조금 높다
        rings = []
        for dz in (0.0, 0.03):
            ring = []
            for a in ha:
                z = 0.058 + 0.03 * (1 - math.cos(math.radians(a))) / 2 + dz
                g = (hair_grow(a, z) if z + 0.01 > hairline(a) else 0.0) + 0.004
                ring.append(head_point(hc, a, z, g))
            rings.append(ring)
        loft(B, "Headband", rings, [HW, HW], trim2, solid=0.006)
        B.box("Head", (0.046, 0.028, 0.038), knot + Vector((0, 0.008, 0)), trim2)
    if head == "hat":
        # 종남: 넓은 삿갓 (대나무 결 고리 셋, 꼭지, 테두리 띠, 턱끈)
        apex, brim_z, R = hc + Vector((0, 0.01, 0.27)), hc.z + 0.085, 0.31
        rings = []
        for t in (0.0, 0.18, 0.45, 0.75, 1.0):
            r = R * t
            z = apex.z + (brim_z - apex.z) * (t ** 0.85)
            rings.append(ellipse(apex.x, apex.y, z, max(r, 0.004), max(r, 0.004) * 0.97, 20))
        loft(B, "Hat", rings, [HW] * len(rings), pal["hat"], cap0=True, solid=0.012)
        for t, mt in ((0.42, pal["hat_dark"]), (0.7, pal["hat_dark"])):
            r = R * t
            z = apex.z + (brim_z - apex.z) * (t ** 0.85) + 0.004
            loft(B, f"HatRib{t}", [ellipse(apex.x, apex.y, z, r + 0.004, (r + 0.004) * 0.97, 20),
                                    ellipse(apex.x, apex.y, z - 0.008, r + 0.012, (r + 0.012) * 0.97, 20)], [HW, HW], mt, solid=0.004)
        loft(B, "HatRim", [ellipse(apex.x, apex.y, brim_z + 0.004, R + 0.002, (R + 0.002) * 0.97, 20),
                           ellipse(apex.x, apex.y, brim_z - 0.012, R + 0.008, (R + 0.008) * 0.97, 20)], [HW, HW], pal["hat_dark"], solid=0.006)
        B.sphere("Head", 0.018, apex + Vector((0, 0, 0.008)), pal["hat_dark"])
        for sx in (1, -1):   # 턱끈: 삿갓 안쪽에서 귀 앞을 지나 턱 아래로
            pts = [hc + Vector((sx * 0.1, -0.005, 0.07)), hc + Vector((sx * 0.106, -0.02, 0.0)),
                   hc + Vector((sx * 0.084, -0.045, -0.075)), hc + Vector((sx * 0.03, -0.068, -0.118))]
            strip(B, f"HatCord{sx}", pts, [0.008] * 4, 0.006, pal["hat_dark"], [HW] * 4, side=AY)


def emblem_poly(B, name, pts2d, zc, mat, off, back=True, solid=0.003):
    """2D 무늬(가로 u, 세로 v, 미터)를 몸통 겉면(등 또는 가슴)에 붙인 판."""
    pts, ws = [], []
    for u, v in pts2d:
        x = -u if back else u
        p, _ = torso_point(x, zc + v, off, back=back)
        pts.append(p)
        ws.append(seg_w(zc + v, TORSO_KNOTS))
    if not back:
        pts.reverse()
        ws.reverse()
    mesh_part(B, name, pts, [tuple(range(len(pts)))], ws, [mat], solid=solid)


def circle2d(cx, cy, r, n=10, a0=0.0, a1=360.0):
    return [(cx + r * math.cos(math.radians(a0 + (a1 - a0) * k / n)), cy + r * math.sin(math.radians(a0 + (a1 - a0) * k / n)))
            for k in range(n + (0 if a1 - a0 >= 360 else 1))]


def build_emblem(B, pal, kind):
    if kind == "plum":
        # 매화: 꽃잎 다섯 장 + 꽃술. 등 한가운데 크게, 왼가슴에 작게
        for where, zc, sc, back in (("Back", 1.28, 1.0, True), ("Chest", 1.33, 0.42, False)):
            ox = 0.0 if back else 0.075
            emblem_poly(B, f"Plum{where}Base", circle2d(ox, 0, 0.088 * sc, 14), zc, pal["trim_dark"], 0.013 + 0.002 * sc, back)
            for k in range(5):
                a = math.radians(90 + 72 * k)
                emblem_poly(B, f"Plum{where}{k}", circle2d(ox + 0.04 * sc * math.cos(a), 0.04 * sc * math.sin(a), 0.031 * sc, 8),
                            zc, pal["accent"], 0.017 + 0.002 * sc, back)
            emblem_poly(B, f"Plum{where}Core", circle2d(ox, 0, 0.016 * sc, 8), zc, pal["brass"], 0.021 + 0.002 * sc, back)
    elif kind == "taiji":
        # 태극: 어두운 원판 위에 흰 반쪽(S자), 점 둘
        r, zc = 0.085, 1.28
        emblem_poly(B, "TaijiBase", circle2d(0, 0, r + 0.008, 18), zc, pal["trim_dark"], 0.013)
        yang = circle2d(0, 0, r, 10, -90, 90) + circle2d(0, r / 2, r / 2, 8, 90, -90)[1:] + circle2d(0, -r / 2, r / 2, 8, 90, 270)[1:-1]
        emblem_poly(B, "TaijiYang", yang, zc, pal["accent"], 0.017)
        emblem_poly(B, "TaijiDotA", circle2d(0, r / 2, r * 0.13, 8), zc, pal["accent"], 0.019)
        emblem_poly(B, "TaijiDotB", circle2d(0, -r / 2, r * 0.13, 8), zc, pal["trim_dark"], 0.021)


def build_pauldrons(B, pal):
    """종남: 가죽 어깨받이 (위쪽 반 바퀴를 덮고 바깥으로 벌어진 세 겹) + 황동 테두리."""
    Hb = B.head
    for s, sx in (("l", 1), ("r", -1)):
        sh = Hb[f"upperarm_{s}"]
        cy, cz = sh.y, sh.z + 0.004
        for layer, (x0, x1, r0, r1) in enumerate(((0.09, 0.2, 0.098, 0.112), (0.15, 0.25, 0.104, 0.118), (0.21, 0.29, 0.106, 0.118))):
            rings, wts = [], []
            for x, r in ((x0, r0), ((x0 + x1) / 2, (r0 + r1) / 2 + 0.004), (x1, r1)):
                ring = []
                for k in range(11):
                    ph = math.radians(-30 + 240 * k / 10)
                    ring.append(Vector((sx * x, cy + r * math.cos(ph), cz + r * 1.05 * math.sin(ph))))
                rings.append(ring)
                w = {f"upperarm_{s}": 1.0} if x > 0.16 else {f"upperarm_{s}": 0.6, f"clavicle_{s}": 0.4}
                wts.append(w)
            loft(B, f"Pauldron{layer}_{s}", rings, wts, pal["leather"], closed=False, solid=0.012)
            ring = []
            for k in range(11):
                ph = math.radians(-30 + 240 * k / 10)
                ring.append(Vector((sx * (x1 + 0.004), cy + (r1 + 0.008) * math.cos(ph), cz + (r1 + 0.008) * 1.05 * math.sin(ph))))
            ring2 = [Vector((p.x - sx * 0.016, p.y, p.z)) for p in ring]
            loft(B, f"PauldronRim{layer}_{s}", [ring2, ring], [{f"upperarm_{s}": 1.0}] * 2, pal["brass"], closed=False, solid=0.006)


def build_player(B, arm, pal, sect="Jongnam"):
    st = STYLES[sect]
    H, T = B.head, B.tail
    robe, trim, trim2 = pal["robe"], pal["trim"], pal["trim_dark"]
    hc = head_center(arm)

    # ── 바지 (짙은 회색, 장화 속으로) ──
    for s, sx in (("l", 1), ("r", -1)):
        th, ca, ft = H[f"thigh_{s}"], H[f"calf_{s}"], H[f"foot_{s}"]
        knots = [(0.10, f"foot_{s}"), (0.14, f"calf_{s}"), (0.47, f"calf_{s}"), (0.59, f"thigh_{s}"), (0.86, f"thigh_{s}"), (0.98, "pelvis")]
        rings, wts = [], []
        for z, r in ((0.93, 0.082), (0.82, 0.08), (0.68, 0.078), (0.55, 0.075), (0.45, 0.072), (0.37, 0.07)):
            axis = th.lerp(ca, (th.z - z) / (th.z - ca.z)) if z > ca.z else ca.lerp(ft, (ca.z - z) / (ca.z - ft.z))
            rings.append(ellipse(axis.x - sx * 0.004, axis.y, z, r, r * 1.05, 8))
            w = seg_w(z, knots)
            if z > 0.9:
                w = {f"thigh_{s}": 0.6, "pelvis": 0.4}
            wts.append(w)
        loft(B, f"Pants_{s}", rings, wts, pal["pants"])

        # ── 장화 (검정): 목 + 발 ──
        rings, wts = [], []
        for z, r in ((0.40, 0.084), (0.37, 0.074), (0.26, 0.064), (0.15, 0.06), (0.11, 0.062)):
            axis = ca.lerp(ft, (ca.z - z) / (ca.z - ft.z))
            rings.append(ellipse(axis.x, axis.y, z, r, r * 1.08, 8))
            wts.append({f"calf_{s}": 1.0} if z > 0.13 else {f"calf_{s}": 0.6, f"foot_{s}": 0.4})
        loft(B, f"BootShaft_{s}", rings, wts, pal["boot"], cap0=False)
        rings, wts = [], []
        cx = ft.x
        for y, h, hw in ((0.075, 0.13, 0.042), (0.02, 0.135, 0.05), (-0.06, 0.1, 0.052), (-0.14, 0.072, 0.05), (-0.22, 0.058, 0.045), (-0.27, 0.042, 0.035)):
            rings.append([Vector((cx + a * hw, y, b * h)) for a, b in ((-1, 0.0), (1, 0.0), (1.05, 0.55), (0.6, 1.0), (-0.6, 1.0), (-1.05, 0.55))])
            wts.append(seg_w(-y, [(-0.08, f"foot_{s}"), (0.06, f"foot_{s}"), (0.15, f"ball_{s}")]))
        loft(B, f"BootFoot_{s}", rings, wts, pal["boot"], cap0=True, cap1=True)

    # ── 몸통 (흰 속옷·겉옷 윗부분) ──
    rings, wts = [], []
    for z, rx, ry, cy in TORSO:
        rings.append(ellipse(0, cy, z, rx, ry, 12))
        wts.append(seg_w(z, TORSO_KNOTS))
    loft(B, "Torso", rings, wts, robe, cap1=True)

    # ── 목·머리 ──
    build_head(B, arm, pal, hc, st)

    # ── 흔들림 띠: 머리띠 끈, 옆머리 ──
    for name, parent, pts in spring_chains(arm):
        if name.startswith("spr_skirt") or name.startswith("spr_sleeve"):
            continue
        nb = len(pts) - 1
        cpts, cws, widths = [], [], []
        for i in range(nb):
            for f in (0.0, 0.5):
                cpts.append(pts[i].lerp(pts[i + 1], f))
                cws.append(chain_w(name, i, nb, f))
        cpts.append(pts[-1])
        cws.append({f"{name}_{nb}": 1.0})
        m = len(cpts)
        if name.startswith("spr_band"):
            main = name == "spr_bandA"
            if st["head"] == "ponytail" and main:      # 말총머리: 묶은 자리에서 굵게 시작해 끝이 가늘다
                widths = [0.07 - 0.05 * (k / (m - 1)) ** 1.3 for k in range(m)]
                strip(B, name, cpts, widths, 0.034, pal["hair"], cws, side=AX)
            elif st["head"] == "crown" and main:       # 등까지 내려오는 긴 머리: 넓게
                widths = [0.16 - 0.06 * k / (m - 1) for k in range(m)]
                strip(B, name, cpts, widths, 0.024, pal["hair"], cws, side=AX)
            else:                                       # 댕기·관끈·머리띠 끈
                widths = [0.036 - 0.008 * k / (m - 1) for k in range(m)]
                strip(B, name, cpts, widths, 0.008, trim if st["head"] != "hat" else trim2, cws, side=AX)
        else:
            # 옆머리: 가르마 옆에서 머리 위를 쓸어 넘겨(머리에 고정) 머리띠 위를 지나 관자놀이에서 늘어진다(흔들림 뼈)
            sx = 1 if name.endswith("l") else -1
            sweep = [(8, 0.13), (24, 0.116), (39, 0.094), (49, 0.074)]
            spts, snrm = [], []
            for a, z in sweep:
                g = hair_grow(sx * a, z) + 0.009 if z > hairline(sx * a) else 0.02
                spts.append(head_point(hc, sx * a, z, g))
                snrm.append(head_normal(hc, sx * a, z, g))
            s0 = Vector((0.55, sx * 0.83, 0.0))
            cn = []
            for k in range(m):
                t = (cpts[min(k + 1, m - 1)] - cpts[max(k - 1, 0)]).normalized()
                cn.append(t.cross((s0 - t * s0.dot(t)).normalized()))
            widths = [0.02, 0.028, 0.033, 0.036] + [0.037 - 0.033 * (k / (m - 1)) ** 1.2 for k in range(m)]
            strip(B, name, spts + cpts, widths, 0.01, pal["hair"], [{"Head": 1.0}] * len(spts) + cws, normals=snrm + cn)

    # ── 깃: 왼섶이 오른쪽 허리로 내려가 덮는 청회색 깃, 목 뒤를 두르는 깃, 안쪽 흰 깃 ──
    def collar(name, xs_zs, width, mat, off, thick=0.012):
        pts, nrms, ws = [], [], []
        for x, z in xs_zs:
            p, nrm = torso_point(x, z, off)
            pts.append(p)
            nrms.append(nrm)
            ws.append(seg_w(z, TORSO_KNOTS))
        strip(B, name, pts, [width] * len(pts), thick, mat, ws, normals=nrms)

    collar("CollarOuter", [(0.07, 1.49), (0.055, 1.46), (0.02, 1.415), (-0.03, 1.355), (-0.075, 1.28), (-0.11, 1.2), (-0.13, 1.12), (-0.14, 1.05)],
           0.058, trim, 0.014)
    collar("CollarUnder", [(-0.07, 1.49), (-0.055, 1.46), (-0.02, 1.418), (0.012, 1.385)], 0.052, trim, 0.009)
    collar("InnerCollarL", [(0.05, 1.495), (0.032, 1.465), (0.006, 1.432)], 0.03, robe, 0.006)
    collar("InnerCollarR", [(-0.05, 1.495), (-0.032, 1.465), (-0.006, 1.432)], 0.03, robe, 0.006)
    # 목 뒤 깃 (뒤쪽 반 바퀴, 조금 서 있게)
    rings = []
    for z, r in ((1.47, 1.0), (1.52, 0.93)):
        rx, ry, cy = 0.092 * r, 0.08 * r, 0.03
        rings.append([Vector((rx * math.sin(math.radians(a)), cy - ry * math.cos(math.radians(a)), z)) for a in range(60, 301, 20)])
    loft(B, "CollarBack", rings, [{"spine_03": 0.6, "neck_01": 0.4}, {"spine_03": 0.3, "neck_01": 0.7}], trim, closed=False, solid=0.012)

    # ── 허리띠: 세 겹으로 감은 넓은 청회색 띠 + 앞에서 엇갈린 한 겹 ──
    for k, (z0, z1, grow, tilt) in enumerate(((1.02, 1.068, 0.018, 0.012), (1.062, 1.108, 0.022, -0.01), (1.1, 1.148, 0.018, 0.008))):
        rings, wts = [], []
        for z in (z0, z1):
            rx, ry, cy = lerp_table(TORSO, z)
            ring = ellipse(0, cy, z, rx + grow, ry + grow, 14)
            ring = [Vector((p.x, p.y, p.z + tilt * p.x / rx)) for p in ring]
            rings.append(ring)
            wts.append(seg_w(z, TORSO_KNOTS))
        if st["belt"] == "leather":
            loft(B, f"Sash{k}", rings, wts, pal["leather"] if k != 1 else pal["leather_dark"])
        else:
            loft(B, f"Sash{k}", rings, wts, trim if k != 1 else trim2)
    if st["belt"] == "leather":
        # 가죽띠 앞 쇠 장식판과 옆 고리
        p, nrm = torso_point(0.0, 1.085, 0.03)
        B.box("pelvis", (0.11, 0.02, 0.075), p, pal["brass"])
        for x in (0.12, -0.12):
            p, nrm = torso_point(x, 1.085, 0.03)
            B.box("pelvis", (0.03, 0.03, 0.05), p, pal["brass"], rot=(0, 0, math.atan2(nrm.x, -nrm.y)))
    else:
        collar("SashCross", [(-0.11, 1.03), (-0.04, 1.07), (0.03, 1.11), (0.1, 1.145)], 0.045, trim, 0.027)
        # 허리에서 늘어진 띠 끝 두 가닥 (왼옆)
        for k2, (x, ln) in enumerate(((0.14, 0.26), (0.165, 0.2))):
            top, _ = torso_point(x, 1.06, 0.03)
            strip(B, f"SashTail{k2}", [top, top + Vector((0.01, -0.01, -ln * 0.5)), top + Vector((0.016, -0.004, -ln))],
                  [0.045, 0.043, 0.04], 0.008, trim2 if k2 else trim, [{"pelvis": 1.0}] * 3, side=AX)

    # ── 도포 자락: 허리띠 아래에서 정강이까지, 앞에서 왼섶이 오른섶을 덮는다. 흔들림 뼈 12줄에 실린다 ──
    #    양옆이 허리띠 아래까지 트여 있다(옆트임): 앞자락 두 쪽과 뒷자락이 따로 펄럭여, 무릎을 높이 들어도
    #    앞자락만 무릎을 타고 넘고 뒷자락은 뒤로 흐른다. 트임 가장자리도 앞섶처럼 청회색 단을 두른다.
    hem = st["hem"]
    rows = [z for z in (1.04, 0.97, 0.9, 0.8, 0.72, 0.645, 0.57, 0.49, 0.41, 0.33, 0.25) if z > hem + 0.06] + [hem + 0.05, hem]
    ncol = 41
    thetas = [20 - 10 * j for j in range(ncol)]             # 오른섶 끝(+20°)에서 시작해 오른쪽·뒤·왼쪽을 돌아 왼섶 끝(-20°)까지
    last = len(SKIRT_CHAINS) - 1
    front = SKIRT_CHAINS[0]
    # 조각마다 (시작 열, 끝 열, 따르는 줄): 오른 앞자락(+20°→-90°), 뒷자락(-90°→-270°), 왼 앞자락(-270°→-380°)
    panels = [("R", 0, 11, [9, 10, 11, 0]), ("B", 11, 29, [3, 4, 5, 6, 7, 8]), ("L", 29, 40, [0, 1, 2, 11])]
    hem_row = len(rows) - 2

    def skirt_cw(j, z, allowed):
        """열 j(높이 z)가 따를 줄과 비율. 겹치는 앞섶은 앞 두 줄을, 나머지는 자기 조각의 가까운 두 줄을 섞는다."""
        a = ((thetas[j] + 180) % 360) - 180
        # 겹치는 앞섶: 자기 쪽 줄을 주로 따르되 반대쪽 앞 줄도 각도만큼 섞는다.
        # 한 줄만 따르면 반대쪽 허벅지가 앞으로 나올 때 바깥 섶을 뚫고 나온다.
        # 허리 근처에서는 두 섶이 거의 같이 움직여 벌어지지 않고, 밑단으로 갈수록 갈라질 수 있다.
        open_t = min(1.0, max(0.0, (1.04 - z) / 0.6))
        if j <= 4:
            w0 = 0.5 * (a + front) / (2 * front)
            w0 = min(1.0, max(0.0, 0.5 + (w0 - 0.5) * open_t))
            return {last: 1 - w0, 0: w0}
        if j >= 36:
            wl = 0.5 * (front - a) / (2 * front)
            wl = min(1.0, max(0.0, 0.5 + (wl - 0.5) * open_t))
            return {0: 1 - wl, last: wl}
        cw = {}
        for ci in allowed:
            d = abs(((a - SKIRT_CHAINS[ci] + 180) % 360) - 180)
            if d < SKIRT_GAP:
                cw[ci] = 1 - d / SKIRT_GAP
        if not cw:  # 트임 가장자리 너머: 조각 안의 가장 가까운 줄
            ci = min(allowed, key=lambda c: abs(((a - SKIRT_CHAINS[c] + 180) % 360) - 180))
            cw = {ci: 1.0}
        tot = sum(cw.values())
        return {k2: v / tot for k2, v in cw.items()}

    for pname, j0, j1, allowed in panels:
        rings, wts = [], []
        for z in rows:
            ring, wrow = [], []
            for j in range(j0, j1 + 1):
                th = thetas[j]
                scale = 0.975 if j <= 4 else 0.99 if j == 5 else 1.03 if j >= 36 else 1.01 if j == 35 else 1.0
                ring.append(skirt_point(th, z, scale))
                # 높이 가중치: 관절 1.04 / 0.80 / 0.57 / 0.33
                if z >= 1.04 - 1e-4:
                    wrow.append(seg_w(z, TORSO_KNOTS))
                    continue
                cw = skirt_cw(j, z, allowed)
                seg = 0 if z > 0.80 + 1e-4 else 1 if z > 0.57 + 1e-4 else 2
                at_joint = min(abs(z - 0.80), abs(z - 0.57)) < 1e-4
                w = {}
                for ci, v in cw.items():
                    nm = f"spr_skirt{ci}"
                    if at_joint:
                        w[f"{nm}_{seg}"] = w.get(f"{nm}_{seg}", 0) + v * 0.5
                        w[f"{nm}_{seg + 1}"] = w.get(f"{nm}_{seg + 1}", 0) + v * 0.5
                    else:
                        w[f"{nm}_{seg + 1}"] = w.get(f"{nm}_{seg + 1}", 0) + v
                if z > 0.97:  # 허리 바로 아래는 골반에도 조금 실어 허리띠와 벌어지지 않게
                    w = {k2: v * 0.5 for k2, v in w.items()}
                    w["pelvis"] = 0.5
                wrow.append(w)
            rings.append(ring)
            wts.append(wrow)
        nface = j1 - j0

        def skirt_mat(i, jj, nface=nface):
            return 1 if i >= hem_row or jj == 0 or jj == nface - 1 else 0
        loft(B, f"RobeSkirt{pname}", rings, wts, robe, closed=False, mats=[robe, trim], face_mat=skirt_mat, solid=0.011)

    # ── 팔: 어깨에서 비스듬히 이어진 흰 소매 → 손목 쪽으로 넓게 벌어져 아래로 처진 소매 자락(흔들림 뼈 spr_sleeve)
    #        → 청회색 소매 끝 → 검은 토시 → 주먹 ──
    for s, sx in (("l", 1), ("r", -1)):
        knots = [(0.12, f"clavicle_{s}"), (0.21, f"upperarm_{s}"), (0.42, f"upperarm_{s}"), (0.51, f"lowerarm_{s}"),
                 (0.70, f"lowerarm_{s}"), (0.76, f"hand_{s}")]
        sh = H[f"upperarm_{s}"]
        cy, cz = sh.y, sh.z - 0.004
        chain = f"spr_sleeve{s}"

        def sleeve_w(x, f, knots=knots, chain=chain):
            base = seg_w(x, knots)
            if f <= 1e-4:
                return base
            q = min(1.0, max(0.0, (f - 0.4) / 0.6))
            w = {k: v * (1 - f) for k, v in base.items()}
            w[f"{chain}_1"] = w.get(f"{chain}_1", 0) + f * (1 - q)
            w[f"{chain}_2"] = w.get(f"{chain}_2", 0) + f * q
            return w

        rings, wts = [], []
        for x in (0.11, 0.16, 0.23, 0.32, 0.42, 0.47, 0.52, 0.565, 0.605):
            pts, fr = sleeve_ring(sx, x, cy, cz, wide=st["sleeve"], dropk=st["drop"])
            rings.append(pts)
            wts.append([sleeve_w(x, f) for f in fr])
        loft(B, f"Sleeve_{s}", rings, wts, robe, solid=0.006)
        rings, wts = [], []
        for x in (0.586, 0.618):
            pts, fr = sleeve_ring(sx, x, cy, cz, grow=0.005, wide=st["sleeve"], dropk=st["drop"])
            rings.append(pts)
            wts.append([sleeve_w(min(x, 0.605), f) for f in fr])
        loft(B, f"Cuff_{s}", rings, wts, trim, solid=0.004)
        # 토시
        rings, wts = [], []
        for x, r in ((0.6, 0.058), (0.64, 0.056), (0.7, 0.051), (0.745, 0.047)):
            rings.append(ring_x(sx * x, cy - 0.003, cz + 0.001, r, r * 0.92, 8))
            wts.append(seg_w(x, knots))
        loft(B, f"Bracer_{s}", rings, wts, pal["bracer"])
        loft(B, f"BracerBand_{s}", [ring_x(sx * x, cy - 0.003, cz + 0.001, 0.06, 0.056, 8) for x in (0.612, 0.628)],
             [seg_w(0.612, knots)] * 2, pal["bracer_band"])
        # 주먹 (손 뼈 하나에 고정: 칼자루를 감싼 모양)
        hand = H[f"hand_{s}"].lerp(T[f"hand_{s}"], 0.45)
        rings = []
        for x, hw, hh in ((0.742, 0.03, 0.022), (0.765, 0.04, 0.03), (0.81, 0.045, 0.036), (0.85, 0.042, 0.034), (0.868, 0.032, 0.026)):
            rings.append([Vector((sx * x, hand.y + a * hw, hand.z + b * hh)) for a, b in ((-1, -0.6), (1, -0.6), (1.05, 0.5), (0.5, 1), (-0.5, 1), (-1.05, 0.5))])
        loft(B, f"Fist_{s}", rings, [{f"hand_{s}": 1.0}] * len(rings), pal["skin"], cap0=True, cap1=True)
        B.box(f"hand_{s}", (0.04, 0.026, 0.022), Vector((sx * 0.8, hand.y - 0.045, hand.z + 0.018)), pal["skin"],
              rot=(0, 0, math.radians(sx * 20)))  # 엄지

    # ── 문파 표시: 등 무늬, 어깨받이 ──
    if st["emblem"]:
        build_emblem(B, pal, st["emblem"])
    if st["shoulder"]:
        build_pauldrons(B, pal)

    # ── 검: 문파마다 다르다. 칼날 길이(밑동 -0.13 ~ 끝 -0.955)는 같게 둔다 (게임의 검 궤적 표시와 맞춤) ──
    build_sword(B, pal, st["sword"])


def build_sword(B, pal, kind):
    H, T = B.head, B.tail
    hand = H["hand_r"].lerp(T["hand_r"], 0.45)
    Yd = Vector((0, 1, 0))
    brass, steel = pal["brass"], pal["steel"]
    grip_r = 0.024 if kind == "broad" else 0.021
    B.segment("hand_r", grip_r, grip_r, pal["grip"], a=hand + Yd * -0.075, b=hand + Yd * 0.205, verts=8)
    for k in range(6):
        y = -0.055 + k * 0.045
        B.segment("hand_r", grip_r + 0.0025, grip_r + 0.0025, pal["grip_wrap"], a=hand + Yd * y, b=hand + Yd * (y + 0.016), verts=8)
    B.segment("hand_r", 0.026, 0.03, brass, a=hand + Yd * 0.2, b=hand + Yd * 0.235, verts=8)
    pom = hand + Yd * 0.245
    if kind == "broad":
        # 종남 대검: 쇠고리 자루끝, 두툼한 일자 코등이, 폭 넓은 칼날
        B.segment("hand_r", 0.04, 0.04, brass, a=pom + Yd * 0.0, b=pom + Yd * 0.012, verts=12)
        B.box("hand_r", (0.17, 0.05, 0.05), hand + Yd * -0.095, brass)
        B.box("hand_r", (0.19, 0.03, 0.03), hand + Yd * -0.118, pal["leather_dark"])
        B.segment("hand_r", 0.05, 0.048, steel, a=hand + Yd * -0.13, b=hand + Yd * -0.83, verts=4, scale_xy=(1, 0.2))
        B.segment("hand_r", 0.048, 0.001, steel, a=hand + Yd * -0.83, b=hand + Yd * -0.955, verts=4, scale_xy=(1, 0.2))
        B.segment("hand_r", 0.012, 0.012, pal["leather_dark"], a=hand + Yd * -0.14, b=hand + Yd * -0.78, verts=4, scale_xy=(1, 0.75))  # 피홈
        return
    B.sphere("hand_r", 0.022, pom, brass, scale=(1, 0.8, 1))
    guard = pal["jade"] if kind == "jade" else brass
    g = hand + Yd * -0.092
    B.box("hand_r", (0.056, 0.042, 0.05), g, guard)
    for side in (1, -1):  # 칼끝 쪽으로 휜 날개 (-각도 = 바깥 끝이 칼끝 -Y 쪽)
        B.box("hand_r", (0.066, 0.028, 0.036), g + Vector((side * 0.05, -0.012, 0)), guard, rot=(0, 0, math.radians(-24 * side)))
        B.box("hand_r", (0.016, 0.032, 0.04), g + Vector((side * 0.079, -0.026, 0)), guard, rot=(0, 0, math.radians(-24 * side)))
    B.segment("hand_r", 0.03, 0.026, guard, a=hand + Yd * -0.112, b=hand + Yd * -0.13, verts=4, scale_xy=(1, 0.45))
    w = 0.023 if kind == "plum" else 0.026
    B.segment("hand_r", w, w * 0.8, steel, a=hand + Yd * -0.13, b=hand + Yd * -0.86, verts=4, scale_xy=(1, 0.24))
    B.segment("hand_r", w * 0.8, 0.0006, steel, a=hand + Yd * -0.86, b=hand + Yd * -0.955, verts=4, scale_xy=(1, 0.24))
    # 자루끝 술: 화산은 매화빛, 무당은 노란 술
    tassel = pal["accent"] if kind == "plum" else pal["tassel"]
    B.box("hand_r", (0.007, 0.007, 0.06), pom + Vector((0, 0.012, -0.04)), tassel)
    B.sphere("hand_r", 0.012, pom + Vector((0, 0.012, -0.075)), pal["jade"] if kind == "jade" else pal["accent"])
    B.segment("hand_r", 0.006, 0.024, tassel, a=pom + Vector((0, 0.012, -0.085)), b=pom + Vector((0, 0.014, -0.21)), verts=6)


# ---------------------------------------------------------------- 경공 도약
def make_leap_action(arm, rotate_fn, set_action_fn):
    """준비(깊게 웅크리며 두 팔을 뒤로) → 박차기(몸을 펴고 팔을 휘둘러 올림) → 날개(앞무릎을 높이, 뒷다리는 뒤로, 두 팔을 펼침).
    30fps. 4프레임(0.1초)에 가장 깊이 웅크린다 — 게임의 도약 준비 시간과 맞춘다."""
    down = [("upperarm_l", AY, 74), ("upperarm_r", AY, -74), ("lowerarm_l", AX, -14), ("lowerarm_r", AX, -14)]
    keys = [
        (1, (0, 0.02, -0.05), down + [
            ("thigh_l", AX, -14), ("thigh_r", AX, -12), ("calf_l", AX, 26), ("calf_r", AX, 24), ("foot_l", AX, -12), ("foot_r", AX, -12),
            ("spine_01", AX, 8)]),
        (4, (0, 0.15, -0.30), down + [
            ("thigh_l", AX, -74), ("thigh_r", AX, -66), ("calf_l", AX, 104), ("calf_r", AX, 98), ("foot_l", AX, -30), ("foot_r", AX, -32),
            ("spine_01", AX, 30), ("spine_02", AX, 12), ("spine_03", AX, 6), ("neck_01", AX, -22), ("Head", AX, -14),
            ("upperarm_l", AX, 22), ("upperarm_r", AX, 22), ("lowerarm_l", AX, 8), ("lowerarm_r", AX, 8)]),
        (7, (0, -0.02, 0.07), [
            ("upperarm_l", AY, -18), ("upperarm_r", AY, 18), ("upperarm_l", AZ, -38), ("upperarm_r", AZ, 38),
            ("thigh_l", AX, -48), ("calf_l", AX, 62), ("thigh_r", AX, 14), ("calf_r", AX, 16), ("foot_r", AX, 38), ("foot_l", AX, 20),
            ("spine_01", AX, -6), ("spine_02", AX, -4), ("neck_01", AX, -8)]),
        (10, (0, 0.0, 0.09), [
            ("upperarm_l", AY, 16), ("upperarm_r", AY, -16), ("upperarm_l", AZ, 26), ("upperarm_r", AZ, -26),
            ("lowerarm_l", AZ, 12), ("lowerarm_r", AZ, -12), ("hand_r", AZ, -150),
            ("thigh_l", AX, -102), ("calf_l", AX, 128), ("foot_l", AX, 24),
            ("thigh_r", AX, 22), ("calf_r", AX, 62), ("foot_r", AX, 32),
            ("spine_01", AX, 8), ("spine_02", AX, 4), ("neck_01", AX, -10)]),
        (16, (0, 0.0, 0.09), [
            ("upperarm_l", AY, 4), ("upperarm_r", AY, -4), ("upperarm_l", AZ, 32), ("upperarm_r", AZ, -32),
            ("lowerarm_l", AZ, 16), ("lowerarm_r", AZ, -16), ("hand_r", AZ, -150),
            ("thigh_l", AX, -92), ("calf_l", AX, 122), ("foot_l", AX, 26),
            ("thigh_r", AX, 30), ("calf_r", AX, 70), ("foot_r", AX, 34),
            ("spine_01", AX, 4), ("spine_02", AX, 2), ("neck_01", AX, -6)]),
        (22, (0, 0.0, 0.04), [
            ("upperarm_l", AY, 40), ("upperarm_r", AY, -40), ("upperarm_l", AZ, 18), ("upperarm_r", AZ, -18),
            ("lowerarm_l", AX, -20), ("lowerarm_r", AX, -20),
            ("thigh_l", AX, -50), ("calf_l", AX, 76), ("thigh_r", AX, -30), ("calf_r", AX, 64), ("foot_l", AX, 10), ("foot_r", AX, 10),
            ("spine_01", AX, 10)]),
    ]
    bones = sorted({b for _, _, rots in keys for b, _, _ in rots} | {"pelvis"})
    act = bpy.data.actions.new("Qinggong_Leap")
    act.use_fake_user = True
    set_action_fn(arm, act)
    P = arm.pose.bones
    for frame, off, rots in keys:
        for pb in P:
            pb.matrix_basis = Matrix.Identity(4)
        bpy.context.view_layer.update()
        pb = P["pelvis"]
        pb.matrix = Matrix.Translation(Vector(off)) @ pb.matrix
        bpy.context.view_layer.update()
        for b, ax, deg in rots:
            rotate_fn(arm, b, ax, deg)
        for name in bones:
            pb = P[name]
            pb.keyframe_insert("location", frame=frame)
            if pb.rotation_mode == "QUATERNION":
                pb.keyframe_insert("rotation_quaternion", frame=frame)
            else:
                pb.keyframe_insert("rotation_euler", frame=frame)
    act.use_frame_range = True
    act.frame_start = 1
    act.frame_end = keys[-1][0]
    for pb in P:
        pb.matrix_basis = Matrix.Identity(4)
    arm.animation_data.action = None
    bpy.context.view_layer.update()
    print("[player_outfit] Qinggong_Leap", act.frame_end, "frames")
    return act
