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


# 몸통 단면 (z, 가로 반지름, 앞뒤 반지름, 앞뒤 중심)
TORSO = [
    (0.90, 0.160, 0.120, 0.012),
    (1.05, 0.150, 0.110, 0.012),
    (1.17, 0.160, 0.115, 0.008),
    (1.31, 0.180, 0.125, 0.004),
    (1.42, 0.190, 0.112, 0.020),
    (1.48, 0.120, 0.082, 0.020),
    (1.505, 0.068, 0.062, 0.018),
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
    (0.33, 0.285, 0.252, 0.002),
    (0.52, 0.262, 0.230, 0.005),
    (0.70, 0.240, 0.198, 0.009),
    (0.90, 0.205, 0.158, 0.012),
    (1.04, 0.168, 0.128, 0.012),
]
SKIRT_CHAINS = [22.5, 67.5, 112.5, 157.5, -157.5, -112.5, -67.5, -22.5]   # 줄마다 각도 (0=정면, +=왼쪽)
SKIRT_JOINTS = [1.04, 0.80, 0.57, 0.33]                                    # 줄의 관절 높이 (뼈 3개)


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
    knot = hc + Vector((0.035, 0.145, 0.05))
    chains.append(("spr_bandA", "Head", [knot + Vector(v) for v in
                   ((0, 0, 0), (0.01, 0.03, -0.1), (0.016, 0.042, -0.2), (0.02, 0.048, -0.3), (0.024, 0.05, -0.4))]))
    chains.append(("spr_bandB", "Head", [knot + Vector(v) for v in
                   ((-0.022, 0, 0), (-0.02, 0.028, -0.09), (-0.017, 0.04, -0.18), (-0.014, 0.046, -0.28))]))
    # 옆머리: 관자놀이에서 턱 아래까지
    for s, sx in (("l", 1), ("r", -1)):
        chains.append((f"spr_lock{s}", "Head", [hc + Vector(v) for v in
                       ((sx * 0.1, -0.072, 0.055), (sx * 0.109, -0.08, -0.03), (sx * 0.112, -0.076, -0.115))]))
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
def build_player(B, arm, pal):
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
    nk = H["neck_01"]
    loft(B, "Neck", [ellipse(0, nk.y, z, 0.05, 0.048, 8) for z in (1.47, 1.53, 1.60)],
         [{"neck_01": 1.0}, {"neck_01": 1.0}, {"neck_01": 0.4, "Head": 0.6}], pal["skin"])
    B.sphere("Head", 0.12, hc, pal["skin"], scale=(0.93, 1.0, 1.1))
    for side in (1, -1):
        B.box("Head", (0.02, 0.035, 0.05), hc + Vector((side * 0.106, 0.0, -0.01)), pal["skin"])                       # 귀
        B.box("Head", (0.03, 0.012, 0.019), hc + Vector((side * 0.042, -0.108, -0.01)), pal["eye"])                      # 눈
        B.box("Head", (0.046, 0.012, 0.011), hc + Vector((side * 0.046, -0.105, 0.022)), pal["hair"],
              rot=(0, math.radians(-side * 12), 0))                                                                       # 눈썹
    B.box("Head", (0.018, 0.02, 0.03), hc + Vector((0, -0.121, -0.035)), pal["skin"])                                     # 코
    B.box("Head", (0.026, 0.008, 0.006), hc + Vector((0, -0.106, -0.068)), pal["mouth"])                                 # 입
    # 머리카락: 윗머리, 뒷머리(목덜미까지), 상투와 청색 끈
    B.sphere("Head", 0.128, hc + Vector((0, 0.02, 0.05)), pal["hair"], scale=(1, 1, 0.75))
    B.sphere("Head", 0.118, hc + Vector((0, 0.04, -0.02)), pal["hair"], scale=(0.98, 0.9, 0.92))
    B.sphere("Head", 0.052, hc + Vector((0, 0.03, 0.172)), pal["hair"])
    B.segment("Head", 0.04, 0.036, trim, a=hc + Vector((0, 0.026, 0.128)), b=hc + Vector((0, 0.028, 0.148)), verts=10)
    # 가르마에서 양옆으로 넘긴 앞머리 (머리띠 위)
    for side in (1, -1):
        B.panel("Head", hc + Vector((side * 0.012, -0.108, 0.098)), hc + Vector((side * 0.07, -0.098, 0.066)), 0.034, 0.026, 0.012,
                pal["hair"], side=Vector((0, 0, 1)))
    # 머리띠: 이마를 감는 청회색 띠 + 뒤통수 매듭
    band = [ellipse(0, hc.y + 0.02, hc.z + z, 0.133, 0.134, 14) for z in (0.033, 0.068)]
    loft(B, "Headband", band, [{"Head": 1.0}, {"Head": 1.0}], trim)
    B.box("Head", (0.05, 0.03, 0.04), hc + Vector((0.025, 0.15, 0.05)), trim2)

    # ── 흔들림 띠: 머리띠 끈, 옆머리 ──
    for name, parent, pts in spring_chains(arm):
        if name.startswith("spr_skirt"):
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
            widths = [0.036 - 0.008 * k / (m - 1) for k in range(m)]
            strip(B, name, cpts, widths, 0.008, trim, cws, side=AX)
        else:
            widths = [0.038 - 0.02 * k / (m - 1) for k in range(m)]
            strip(B, name, cpts, widths, 0.018, pal["hair"], cws, side=AY)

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
        loft(B, f"Sash{k}", rings, wts, trim if k != 1 else trim2)
    collar("SashCross", [(-0.11, 1.03), (-0.04, 1.07), (0.03, 1.11), (0.1, 1.145)], 0.045, trim, 0.027)

    # ── 도포 자락: 허리띠 아래에서 정강이까지, 앞에서 왼섶이 오른섶을 덮는다. 흔들림 뼈 8줄에 실린다 ──
    rows = [1.04, 0.97, 0.9, 0.8, 0.72, 0.645, 0.57, 0.49, 0.41, 0.385, 0.33]
    ncol = 41
    thetas = [20 - 10 * j for j in range(ncol)]             # 오른섶 끝(+20°)에서 시작해 오른쪽·뒤·왼쪽을 돌아 왼섶 끝(-20°)까지
    rings, wts = [], []
    for z in rows:
        ring, wrow = [], []
        for j, th in enumerate(thetas):
            scale = 0.975 if j <= 4 else 0.99 if j == 5 else 1.03 if j >= 36 else 1.01 if j == 35 else 1.0
            ring.append(skirt_point(th, z, scale))
            # 줄 가중치: 각도로 이웃 두 줄 사이를 섞는다. 겹치는 앞섶은 각자 자기 쪽 줄만 따른다
            a = ((th + 180) % 360) - 180
            # 겹치는 앞섶: 자기 쪽 줄을 주로 따르되 반대쪽 앞 줄도 각도만큼 섞는다.
            # 한 줄만 따르면 반대쪽 허벅지가 앞으로 나올 때 바깥 섶을 뚫고 나온다.
            # 허리 근처에서는 두 섶이 거의 같이 움직여 벌어지지 않고, 밑단으로 갈수록 갈라질 수 있다.
            open_t = min(1.0, max(0.0, (1.04 - z) / 0.6))
            if j <= 4:
                w0 = 0.5 * (a + 22.5) / 45
                w0 = 0.5 + (w0 - 0.5) * open_t
                cw = {7: 1 - w0, 0: w0}
            elif j >= 36:
                w7 = 0.5 * (22.5 - a) / 45
                w7 = 0.5 + (w7 - 0.5) * open_t
                cw = {0: 1 - w7, 7: w7}
            else:
                cw = {}
                for ci, ca in enumerate(SKIRT_CHAINS):
                    d = abs(((a - ca + 180) % 360) - 180)
                    if d < 45:
                        cw[ci] = 1 - d / 45
                tot = sum(cw.values())
                cw = {k2: v / tot for k2, v in cw.items()}
            # 높이 가중치: 관절 1.04 / 0.80 / 0.57 / 0.33
            if z >= 1.04 - 1e-4:
                wrow.append(seg_w(z, TORSO_KNOTS))
                continue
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
    hem_row = len(rows) - 2

    def skirt_mat(i, j):
        return 1 if i >= hem_row or j == ncol - 2 or j == 0 else 0
    loft(B, "RobeSkirt", rings, wts, robe, closed=False, mats=[robe, trim], face_mat=skirt_mat, solid=0.011)

    # ── 팔: 흰 소매(팔꿈치 아래까지 넉넉히) → 청회색 소매 끝 → 검은 토시 → 주먹 ──
    for s, sx in (("l", 1), ("r", -1)):
        knots = [(0.14, f"clavicle_{s}"), (0.22, f"upperarm_{s}"), (0.42, f"upperarm_{s}"), (0.51, f"lowerarm_{s}"),
                 (0.70, f"lowerarm_{s}"), (0.76, f"hand_{s}")]
        sh = H[f"upperarm_{s}"]
        cy, cz = sh.y, sh.z
        rings, wts = [], []
        for x, ry, rz in ((0.15, 0.078, 0.085), (0.22, 0.086, 0.09), (0.32, 0.094, 0.096), (0.42, 0.1, 0.098),
                          (0.49, 0.096, 0.094), (0.56, 0.09, 0.088), (0.605, 0.082, 0.08)):
            rings.append(ring_x(sx * x, cy, cz - 0.004, ry, rz, 10))
            wts.append(seg_w(x, knots))
        loft(B, f"Sleeve_{s}", rings, wts, robe)
        # 어깨 청회색 단 (겉옷 진동둘레)
        loft(B, f"ShoulderTrim_{s}", [ring_x(sx * x, cy, cz - 0.004, 0.084, 0.091, 10) for x in (0.175, 0.205)],
             [seg_w(0.175, knots), seg_w(0.205, knots)], trim)
        loft(B, f"Cuff_{s}", [ring_x(sx * x, cy, cz - 0.004, 0.085, 0.083, 10) for x in (0.585, 0.618)],
             [seg_w(0.585, knots), seg_w(0.618, knots)], trim)
        # 토시
        rings, wts = [], []
        for x, r in ((0.6, 0.058), (0.64, 0.056), (0.7, 0.051), (0.745, 0.047)):
            rings.append(ring_x(sx * x, cy - 0.003, cz - 0.003, r, r * 0.92, 8))
            wts.append(seg_w(x, knots))
        loft(B, f"Bracer_{s}", rings, wts, pal["bracer"])
        loft(B, f"BracerBand_{s}", [ring_x(sx * x, cy - 0.003, cz - 0.003, 0.06, 0.056, 8) for x in (0.612, 0.628)],
             [seg_w(0.612, knots)] * 2, pal["bracer_band"])
        # 주먹 (손 뼈 하나에 고정: 칼자루를 감싼 모양)
        hand = H[f"hand_{s}"].lerp(T[f"hand_{s}"], 0.45)
        rings = []
        for x, hw, hh in ((0.742, 0.03, 0.022), (0.765, 0.04, 0.03), (0.81, 0.045, 0.036), (0.85, 0.042, 0.034), (0.868, 0.032, 0.026)):
            rings.append([Vector((sx * x, hand.y + a * hw, hand.z + b * hh)) for a, b in ((-1, -0.6), (1, -0.6), (1.05, 0.5), (0.5, 1), (-0.5, 1), (-1.05, 0.5))])
        loft(B, f"Fist_{s}", rings, [{f"hand_{s}": 1.0}] * len(rings), pal["skin"], cap0=True, cap1=True)
        B.box(f"hand_{s}", (0.04, 0.026, 0.022), Vector((sx * 0.8, hand.y - 0.045, hand.z + 0.018)), pal["skin"],
              rot=(0, 0, math.radians(sx * 20)))  # 엄지

    # ── 검: 기준 그림의 직검 (금빛 코등이, 감은 갈색 손잡이, 금빛 자루끝) ──
    hand = H["hand_r"].lerp(T["hand_r"], 0.45)
    Yd = Vector((0, 1, 0))
    brass, steel = pal["brass"], pal["steel"]
    B.segment("hand_r", 0.021, 0.021, pal["grip"], a=hand + Yd * -0.075, b=hand + Yd * 0.205, verts=8)
    for k in range(6):
        y = -0.055 + k * 0.045
        B.segment("hand_r", 0.0235, 0.0235, pal["grip_wrap"], a=hand + Yd * y, b=hand + Yd * (y + 0.016), verts=8)
    B.segment("hand_r", 0.026, 0.03, brass, a=hand + Yd * 0.2, b=hand + Yd * 0.235, verts=8)
    B.sphere("hand_r", 0.022, hand + Yd * 0.245, brass, scale=(1, 0.8, 1))
    g = hand + Yd * -0.092
    B.box("hand_r", (0.056, 0.042, 0.05), g, brass)
    for side in (1, -1):  # 칼끝 쪽으로 휜 날개 (-각도 = 바깥 끝이 칼끝 -Y 쪽)
        B.box("hand_r", (0.066, 0.028, 0.036), g + Vector((side * 0.05, -0.012, 0)), brass, rot=(0, 0, math.radians(-24 * side)))
        B.box("hand_r", (0.016, 0.032, 0.04), g + Vector((side * 0.079, -0.026, 0)), brass, rot=(0, 0, math.radians(-24 * side)))
    B.segment("hand_r", 0.03, 0.026, brass, a=hand + Yd * -0.112, b=hand + Yd * -0.13, verts=4, scale_xy=(1, 0.45))
    B.segment("hand_r", 0.026, 0.021, steel, a=hand + Yd * -0.13, b=hand + Yd * -0.86, verts=4, scale_xy=(1, 0.24))
    B.segment("hand_r", 0.021, 0.0006, steel, a=hand + Yd * -0.86, b=hand + Yd * -0.955, verts=4, scale_xy=(1, 0.24))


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
