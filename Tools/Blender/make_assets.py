# 무협 이동 테스트용 저폴리 모델 생성 스크립트 (Blender 5.x)
# 실행: blender --background --factory-startup --python Tools/Blender/make_assets.py -- Assets/Models
# 만드는 것: Player(정파 신입 무인), WallLow(낮은 담 4m), WallTall(높은 담 4m), Gate(산문), Crate(나무 상자)
# 규칙: 단위 m, 바닥 중심이 원점, 캐릭터 정면은 Blender -Y. Unity 쪽 콜라이더 크기는 MovementTestBuilder.cs와 맞춘다.
import bpy, math, os, sys
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = os.path.abspath(argv[0] if argv else "Assets/Models")
os.makedirs(OUT, exist_ok=True)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def mat(name, rgb, rough=0.85, metal=0.0):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
    m.diffuse_color = (rgb[0], rgb[1], rgb[2], 1.0)
    if m.node_tree:
        bsdf = m.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = (rgb[0], rgb[1], rgb[2], 1.0)
            bsdf.inputs["Roughness"].default_value = rough
            bsdf.inputs["Metallic"].default_value = metal
    return m


def _finish(o, name, material):
    o.name = name
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    o.data.materials.clear()
    o.data.materials.append(material)
    return o


def box(name, size, loc, material, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc, rotation=rot)
    o = bpy.context.active_object
    o.scale = size
    return _finish(o, name, material)


def cone(name, r1, r2, depth, loc, material, verts=10, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r1, radius2=r2, depth=depth, location=loc, rotation=rot)
    return _finish(bpy.context.active_object, name, material)


def sphere(name, r, loc, material, scale=(1, 1, 1), seg=12, rings=8):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg, ring_count=rings, radius=r, location=loc)
    o = bpy.context.active_object
    o.scale = scale
    return _finish(o, name, material)


def join(name, parts):
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts:
        p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    o = bpy.context.active_object
    o.name = name
    o.data.name = name
    bpy.context.scene.cursor.location = (0, 0, 0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    return o


def export(filename):
    path = os.path.join(OUT, filename)
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=False,
        object_types={"MESH", "EMPTY"},
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        use_mesh_modifiers=True,
    )
    print("[make_assets] exported", path)


# ---------------------------------------------------------------- Player
def make_player():
    reset()
    robe = mat("Robe_White", (0.88, 0.90, 0.92))
    robe2 = mat("Robe_Blue", (0.30, 0.45, 0.70))
    dark = mat("Cloth_Dark", (0.10, 0.12, 0.18))
    skin = mat("Skin", (0.93, 0.76, 0.62))
    hair = mat("Hair", (0.05, 0.05, 0.06))
    steel = mat("Steel", (0.78, 0.80, 0.84), rough=0.3, metal=0.9)
    gold = mat("Brass", (0.80, 0.62, 0.25), rough=0.4, metal=0.7)

    p = []
    p.append(box("BootL", (0.13, 0.24, 0.16), (0.1, -0.03, 0.08), dark))
    p.append(box("BootR", (0.13, 0.24, 0.16), (-0.1, -0.03, 0.08), dark))
    p.append(cone("RobeSkirt", 0.33, 0.22, 0.82, (0, 0, 0.56), robe))
    p.append(cone("RobeHem", 0.335, 0.33, 0.08, (0, 0, 0.19), robe2))
    p.append(cone("Torso", 0.22, 0.25, 0.55, (0, 0, 1.22), robe))
    p.append(cone("Belt", 0.24, 0.24, 0.10, (0, 0, 0.97), robe2))
    p.append(box("BeltKnot", (0.10, 0.06, 0.12), (0, -0.24, 0.95), robe2))
    p.append(box("Collar", (0.58, 0.28, 0.12), (0, 0, 1.47), robe))
    p.append(box("CollarTrim", (0.08, 0.02, 0.30), (0, -0.25, 1.36), robe2, rot=(0, 0, 0)))
    for side in (1, -1):
        p.append(cone("Sleeve", 0.12, 0.08, 0.56, (0.34 * side, 0, 1.16), robe, rot=(0, math.radians(-10 * side), 0)))
        p.append(cone("Cuff", 0.122, 0.121, 0.06, (0.385 * side, 0, 0.89), robe2, rot=(0, math.radians(-10 * side), 0)))
        p.append(sphere("Hand", 0.06, (0.39 * side, 0, 0.82), skin))
    p.append(cone("Neck", 0.06, 0.06, 0.12, (0, 0, 1.56), skin, verts=8))
    p.append(sphere("Head", 0.13, (0, 0, 1.69), skin))
    p.append(sphere("HairCap", 0.14, (0, 0.025, 1.75), hair, scale=(1, 1, 0.72)))
    p.append(cone("Headband", 0.137, 0.137, 0.035, (0, 0.01, 1.725), robe2, verts=14))
    p.append(sphere("Topknot", 0.06, (0, 0.03, 1.87), hair))
    p.append(box("BandTail", (0.03, 0.18, 0.02), (0.05, 0.17, 1.70), robe2, rot=(math.radians(-35), 0, 0)))
    # 등에 멘 검 (정면이 -Y 이므로 등은 +Y)
    tilt = (0, math.radians(35), 0)
    p.append(box("Blade", (0.05, 0.015, 0.85), (0.02, 0.27, 1.22), steel, rot=tilt))
    p.append(box("Guard", (0.16, 0.04, 0.03), (-0.21, 0.27, 1.50), gold, rot=tilt))
    p.append(box("Hilt", (0.035, 0.035, 0.22), (-0.28, 0.27, 1.61), dark, rot=tilt))
    p.append(box("Strap", (0.05, 0.02, 0.62), (0, 0.235, 1.25), dark, rot=(0, math.radians(-40), 0)))
    join("Body", p)

    bpy.ops.object.empty_add(type="PLAIN_AXES", location=(0, -0.4, 1.0))
    bpy.context.active_object.name = "FrontMarker"
    export("Player.fbx")


# ---------------------------------------------------------------- Walls
def make_crate():
    reset()
    wood = mat("Wood_Light", (0.62, 0.45, 0.28))
    trim = mat("Wood_Dark", (0.24, 0.16, 0.10))
    p = [box("Crate", (1.0, 1.0, 1.0), (0, 0, 0.5), wood)]
    for z in (0.08, 0.92):
        p.append(box("BandH", (1.02, 1.02, 0.1), (0, 0, z), trim))
    for x in (-0.46, 0.46):
        for y in (-0.46, 0.46):
            p.append(box("BandV", (0.1, 0.1, 1.02), (x, y, 0.5), trim))
    join("Crate", p)
    export("Crate.fbx")


# ---------------------------------------------------------------- Enemy (마교도)
def make_enemy():
    reset()
    robe = mat("Cult_Black", (0.10, 0.08, 0.10))
    red = mat("Cult_Red", (0.62, 0.08, 0.08))
    dark = mat("Cloth_Dark", (0.05, 0.05, 0.06))
    skin = mat("Skin_Pale", (0.78, 0.70, 0.66))
    mask = mat("Mask_Bone", (0.85, 0.82, 0.74))
    steel = mat("Steel_Dark", (0.45, 0.45, 0.50), rough=0.35, metal=0.9)

    p = []
    p.append(box("BootL", (0.14, 0.24, 0.16), (0.11, -0.03, 0.08), dark))
    p.append(box("BootR", (0.14, 0.24, 0.16), (-0.11, -0.03, 0.08), dark))
    p.append(cone("RobeSkirt", 0.36, 0.24, 0.84, (0, 0, 0.56), robe))
    p.append(cone("RobeHem", 0.365, 0.36, 0.08, (0, 0, 0.18), red))
    p.append(cone("Torso", 0.25, 0.28, 0.56, (0, 0, 1.22), robe))
    p.append(cone("Sash", 0.265, 0.265, 0.13, (0, 0, 0.98), red))
    p.append(box("SashTail", (0.08, 0.04, 0.42), (0.12, -0.27, 0.78), red))
    for side in (1, -1):
        p.append(box("Pauldron", (0.24, 0.30, 0.10), (0.30 * side, 0, 1.47), dark, rot=(0, math.radians(-18 * side), 0)))
        p.append(cone("Sleeve", 0.13, 0.09, 0.56, (0.36 * side, 0, 1.15), robe, rot=(0, math.radians(-10 * side), 0)))
        p.append(sphere("Hand", 0.065, (0.41 * side, 0, 0.82), skin))
    p.append(cone("Neck", 0.065, 0.065, 0.12, (0, 0, 1.56), skin, verts=8))
    p.append(sphere("Head", 0.135, (0, 0, 1.69), skin))
    p.append(cone("Hood", 0.20, 0.04, 0.42, (0, 0.03, 1.80), robe, verts=10))
    p.append(box("Mask", (0.22, 0.04, 0.12), (0, -0.125, 1.70), mask))
    p.append(box("EyeSlit", (0.16, 0.02, 0.025), (0, -0.147, 1.715), red))
    # 오른손 언월도
    p.append(box("SaberGrip", (0.035, 0.035, 0.18), (-0.41, -0.02, 0.80), dark))
    p.append(box("SaberBlade", (0.03, 0.09, 0.62), (-0.41, -0.10, 0.44), steel, rot=(math.radians(-12), 0, 0)))
    join("Body", p)

    bpy.ops.object.empty_add(type="PLAIN_AXES", location=(0, -0.4, 1.0))
    bpy.context.active_object.name = "FrontMarker"
    export("Enemy.fbx")


# ================================================================ 문파 (2026-12-10)
# 맵을 약 5배로 넓혀 한 문파처럼 꾸미는 건물·소품. 각진 로우폴리(면이 보이는 플랫 셰이딩).
# 치수는 Unity 쪽 콜라이더(MovementTestBuilder.Sect.cs)와 맞춘다. 바닥 중심이 원점.

def ico(name, r, loc, material, scale=(1, 1, 1), sub=1, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=sub, radius=r, location=loc, rotation=rot)
    o = bpy.context.active_object
    o.scale = scale
    return _finish(o, name, material)


def cyl(name, r, depth, loc, material, verts=8, rot=(0, 0, 0)):
    return cone(name, r, r, depth, loc, material, verts=verts, rot=rot)


def palette():
    return dict(
        stone=mat("Stone", (0.45, 0.44, 0.42)),
        stone_l=mat("Stone_Light", (0.62, 0.60, 0.56)),
        plaster=mat("Plaster", (0.86, 0.82, 0.74)),
        trim=mat("Wood_Dark", (0.24, 0.16, 0.10)),
        wood=mat("Wood_Light", (0.62, 0.45, 0.28)),
        roof=mat("RoofTile", (0.20, 0.22, 0.26), rough=0.7),
        lacquer=mat("Lacquer_Red", (0.55, 0.12, 0.08), rough=0.5),
        gold=mat("Brass", (0.80, 0.62, 0.25), rough=0.4, metal=0.7),
        paper=mat("Paper", (0.93, 0.88, 0.74)),
        green=mat("Jade_Roof", (0.22, 0.42, 0.36), rough=0.6),
        paint_g=mat("Paint_Green", (0.20, 0.46, 0.40)),
        paint_b=mat("Paint_Blue", (0.17, 0.30, 0.50)),
    )


# ================================================================ 건축 부재 (2026-12-11: "진짜 건물처럼")
# 같은 치수(콜라이더)는 그대로 두고, 구조를 실제 목조 건축처럼 쌓는다:
#   기단(마름돌) → 초석 + 둥근 기둥 → 창호(문살) · 회벽 + 하방 돌 → 창방·평방(단청) → 공포(두공) → 서까래 → 휘어 오른 기와지붕(기와골·용마루·추녀마루·치미)
# 텍스처 좌표는 실제 크기(1 = 1m)로 넣는다. Unity가 재질 이름을 보고 Assets/Textures/Arch 텍스처 재질로 바꿔 끼운다.
P_TILE = 0.35  # 기와골 간격 (텍스처 RoofTile.png 가로 1.4m = 4골)
WOODY = ("Wood_Dark", "Wood_Light", "Lacquer_Red", "Paint_Green", "Paint_Blue")


def world_uv(o):
    """면마다 가장 가까운 축으로 실제 크기 투영. 나무는 결이 부재의 긴 방향을 따르게"""
    me = o.data
    if not me.uv_layers:
        me.uv_layers.new(name="UVMap")
    uv = me.uv_layers.active.data
    mw = o.matrix_world
    cos = [mw @ v.co for v in me.vertices]
    if not cos:
        return
    ext = [max(c[i] for c in cos) - min(c[i] for c in cos) for i in range(3)]
    longest = ext.index(max(ext))
    woody = len(me.materials) > 0 and me.materials[0] is not None and me.materials[0].name.split(".")[0] in WOODY
    rot = mw.to_3x3()
    for poly in me.polygons:
        n = rot @ poly.normal
        d = max(range(3), key=lambda i: abs(n[i]))
        a, b = {0: (1, 2), 1: (0, 2), 2: (0, 1)}[d]
        if woody and longest != d and longest in (a, b):
            b = longest
            a = ({0, 1, 2} - {d, longest}).pop()
        for li in poly.loop_indices:
            c = cos[me.loops[li].vertex_index]
            uv[li].uv = (c[a], c[b])


def _finish(o, name, material):
    o.name = name
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    o.data.materials.clear()
    o.data.materials.append(material)
    world_uv(o)
    return o


def mesh_obj(name, verts, faces, material, uvs=None, smooth=False):
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(v) for v in verts], [], faces)
    me.update()
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    me.materials.append(material)
    if uvs is not None:
        lay = me.uv_layers.new(name="UVMap")
        for poly in me.polygons:
            for li in poly.loop_indices:
                lay.data[li].uv = uvs[me.loops[li].vertex_index]
    else:
        world_uv(o)
    if smooth:
        for poly in me.polygons:
            poly.use_smooth = True
    return o


def beam(name, a, b, w, hgt, material):
    """a→b 를 잇는 각재 (단면 w x hgt, hgt는 위쪽)"""
    a, b = Vector(a), Vector(b)
    d = b - a
    bpy.ops.mesh.primitive_cube_add(size=1, location=(a + b) / 2)
    o = bpy.context.active_object
    o.rotation_mode = "QUATERNION"
    o.rotation_quaternion = d.to_track_quat("X", "Z")
    o.scale = (d.length, w, hgt)
    return _finish(o, name, material)


def rod(name, a, b, r, material, verts=8):
    """a→b 둥근 부재 (기둥·서까래)"""
    a, b = Vector(a), Vector(b)
    d = b - a
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=r, depth=d.length, location=(a + b) / 2)
    o = bpy.context.active_object
    o.rotation_mode = "QUATERNION"
    o.rotation_quaternion = d.to_track_quat("Z", "Y")
    return _finish(o, name, material)


def _quad_faces(cols, rows, base, flip):
    f = []
    for i in range(cols):
        for j in range(rows):
            a = base + i * (rows + 1) + j
            q = (a, a + rows + 1, a + rows + 2, a + 1)
            f.append(q[::-1] if flip else q)
    return f


def curved_roof(p, M, W, D, z0, h, rx=None, ry=0.0, lift=0.5, pexp=1.6, amp=0.05, thick=0.16,
                name="Roof", mat=None, ridge=True, hips=True, sides=True, finial=False, period=None, ornaments=True):
    """휘어 오른 기와지붕. W x D = 처마 끝 바깥 크기, z0 = 처마 높이, h = 처마에서 안쪽 끝까지 높이.
    안쪽 끝은 (rx, ry) 사각 (ry=0 이면 용마루, rx=ry=0 이면 모임지붕 꼭짓점, 둘 다 크면 탑의 층 지붕처럼 위층 몸체에 붙는 테).
    경사는 처마 쪽이 완만하고 위로 갈수록 가팔라지며(t^pexp), 네 귀는 lift만큼 들린다(추녀). 기와골은 처마와 수직."""
    mat = mat or M["roof"]
    if rx is None:
        rx = max(0.0, W / 2 - D / 2)
    P = period or P_TILE
    tex = P_TILE / P

    def zf(t, s):
        return z0 + h * t ** pexp + lift * (s ** 4) * (1 - t) ** 2

    slopes = []
    for sy in (-1, 1):
        slopes.append((lambda s, sy=sy: (s * W / 2, sy * D / 2), lambda s, sy=sy: (s * rx, sy * ry), W / 2, (0, sy)))
    if sides:
        for sx in (-1, 1):
            slopes.append((lambda s, sx=sx: (sx * W / 2, s * D / 2), lambda s, sx=sx: (sx * rx, s * ry), D / 2, (sx, 0)))

    for k, (eave, inner, half, outward) in enumerate(slopes):
        if half < 0.05:
            continue
        ns = max(8, int(math.ceil(2 * half / (P / 4))))
        nt = 10
        ex0, ey0 = eave(0)
        ix0, iy0 = inner(0)
        run = math.hypot(ex0 - ix0, ey0 - iy0)
        slope_len = math.hypot(run, h)
        # 윗면 (기와골 굴곡)
        V, UV = [], []
        for i in range(ns + 1):
            s = -1 + 2 * i / ns
            a = s * half
            ex, ey = eave(s)
            ix, iy = inner(s)
            for j in range(nt + 1):
                t = j / nt
                x, y = ex + (ix - ex) * t, ey + (iy - ey) * t
                bump = abs(math.sin(math.pi * a / P)) ** 0.7
                fade = (1 - abs(s) ** 20) * min(1.0, (1 - t) * 8)
                V.append((x, y, zf(t, abs(s)) + amp * bump * fade))
                UV.append((a * tex, t * slope_len))
        F = _quad_faces(ns, nt, 0, False)
        # 윗면이 위를 보게 감기 방향 맞춤
        v0, v1, v3 = Vector(V[0]), Vector(V[nt + 1]), Vector(V[1])
        if (v1 - v0).cross(v3 - v0).z < 0:
            F = [f[::-1] for f in F]
        p.append(mesh_obj(f"{name}Tiles{k}", V, F, mat, uvs=UV, smooth=True))
        # 밑면 (평평한 처마 안쪽) + 처마 끝 단면
        nb = max(4, int(math.ceil(2 * half / 1.0)))
        VB = []
        for i in range(nb + 1):
            s = -1 + 2 * i / nb
            ex, ey = eave(s)
            ix, iy = inner(s)
            for j in range(nt + 1):
                t = j / nt
                VB.append((ex + (ix - ex) * t, ey + (iy - ey) * t, zf(t, abs(s)) - thick))
        FB = _quad_faces(nb, nt, 0, False)
        v0, v1, v3 = Vector(VB[0]), Vector(VB[nt + 1]), Vector(VB[1])
        if (v1 - v0).cross(v3 - v0).z > 0:
            FB = [f[::-1] for f in FB]
        p.append(mesh_obj(f"{name}Soffit{k}", VB, FB, M["trim"]))
        VF, FF = [], []
        for i in range(ns + 1):
            s = -1 + 2 * i / ns
            a = s * half
            ex, ey = eave(s)
            bump = abs(math.sin(math.pi * a / P)) ** 0.7 * (1 - abs(s) ** 20)
            zt = zf(0, abs(s))
            VF.append((ex, ey, zt + amp * bump + 0.02))
            VF.append((ex, ey, zt - thick))
        for i in range(ns):
            q = (2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2)
            FF.append(q)
        a0, a1, b0 = Vector(VF[0]), Vector(VF[2]), Vector(VF[1])
        nrm = (a1 - a0).cross(b0 - a0)
        if nrm.x * outward[0] + nrm.y * outward[1] < 0:
            FF = [f[::-1] for f in FF]
        p.append(mesh_obj(f"{name}Fascia{k}", VF, FF, mat))

    top = z0 + h
    k = min(1.15, max(0.45, D / 7.0))  # 마루·장식 크기는 지붕 깊이에 비례 (작은 산문 지붕에 큰 치미가 얹히지 않게)
    if ridge and ry == 0 and rx > 0.05:
        # 용마루: 기와를 켜켜이 쌓은 두툼한 마루 + 양 끝 치미
        p.append(beam(name + "Ridge", (-rx - 0.1 * k, 0, top + 0.12 * k), (rx + 0.1 * k, 0, top + 0.12 * k), 0.38 * k, 0.42 * k, mat))
        p.append(beam(name + "RidgeCap", (-rx - 0.15 * k, 0, top + 0.38 * k), (rx + 0.15 * k, 0, top + 0.38 * k), 0.24 * k, 0.12 * k, mat))
        if ornaments:
            for sx in (1, -1):
                x = sx * (rx + 0.1 * k)
                # 치미: 안쪽으로 휜 큰 꼬리 장식 (세 토막으로 휘게)
                p.append(beam(name + "Chimi", (x, 0, top + 0.1 * k), (x - sx * 0.12 * k, 0, top + 0.75 * k), 0.32 * k, 0.5 * k, mat))
                p.append(beam(name + "Chimi2", (x - sx * 0.12 * k, 0, top + 0.7 * k), (x - sx * 0.42 * k, 0, top + 1.05 * k), 0.26 * k, 0.3 * k, mat))
                p.append(beam(name + "Chimi3", (x - sx * 0.42 * k, 0, top + 1.0 * k), (x - sx * 0.58 * k, 0, top + 0.86 * k), 0.2 * k, 0.2 * k, mat))
    if (finial or (rx <= 0.05 and ry <= 0.05)) and ry <= 0.05:
        p.append(cyl(name + "FinialBase", 0.3, 0.25, (0, 0, top + 0.1), mat, verts=8))
        p.append(sphere(name + "Finial", 0.2, (0, 0, top + 0.38), M["gold"], seg=8, rings=6))
        p.append(cone(name + "FinialTip", 0.09, 0.0, 0.5, (0, 0, top + 0.72), M["gold"], verts=6))
    if hips and sides:
        for sx in (1, -1):
            for sy in (1, -1):
                pts = []
                for j in range(9):
                    t = j / 8
                    x = sx * (W / 2 + (rx - W / 2) * t)
                    y = sy * (D / 2 + (ry - D / 2) * t)
                    pts.append((x, y, zf(t, 1.0) + 0.1 * k))
                for a, b in zip(pts[:-1], pts[1:]):
                    p.append(beam(name + "Hip", a, b, 0.26 * k, 0.24 * k, mat))
                # 추녀 끝: 들린 끝을 한 번 더 치켜 올린 장식
                c = Vector(pts[0])
                out = Vector((sx, sy, 0)).normalized()
                p.append(beam(name + "HipTip", c, c + out * 0.45 * k + Vector((0, 0, 0.32 * k)), 0.2 * k, 0.2 * k, mat))


def pbox(p, name, size, c_t, c_n, z, axis, sign, material, depth_center=0.0):
    """벽면 기준 상자: axis='y'면 벽이 x축을 따라 놓이고 바깥이 sign*y. size=(가로 t, 두께 n, 높이)"""
    st, sn, sz = size
    if axis == "y":
        o = box(name, (st, sn, sz), (c_t, sign * c_n, z), material)
    else:
        o = box(name, (sn, st, sz), (sign * c_n, c_t, z), material)
    p.append(o)
    return o


def lattice(p, M, c_t, wall_n, axis, sign, z0, w, hgt, door=True, bar=0.24):
    """문살 창호: 창호지 + 울거미(테) + 살. door면 아래 0.5m는 머름(나무 판)"""
    n_out = wall_n + 0.02
    zb = z0
    if door:
        pbox(p, "DoorSill", (w, 0.12, 0.5), c_t, wall_n + 0.04, z0 + 0.25, axis, sign, M["trim"])
        zb = z0 + 0.5
    hh = hgt - (zb - z0)
    pbox(p, "LatticePaper", (w - 0.1, 0.03, hh - 0.1), c_t, n_out, zb + hh / 2, axis, sign, M["paper"])
    fr = 0.09
    for zz in (zb + fr / 2, zb + hh - fr / 2):
        pbox(p, "LatticeFrameH", (w, 0.1, fr), c_t, n_out + 0.03, zz, axis, sign, M["trim"])
    for tt in (c_t - w / 2 + fr / 2, c_t + w / 2 - fr / 2):
        pbox(p, "LatticeFrameV", (fr, 0.1, hh), tt, n_out + 0.03, zb + hh / 2, axis, sign, M["trim"])
    nv = max(2, int(round((w - 2 * fr) / bar)))
    for k in range(1, nv):
        tt = c_t - w / 2 + fr + (w - 2 * fr) * k / nv
        pbox(p, "LatticeBarV", (0.035, 0.05, hh - 2 * fr), tt, n_out + 0.03, zb + hh / 2, axis, sign, M["trim"])
    nh = max(2, int(round((hh - 2 * fr) / bar)))
    for k in range(1, nh):
        zz = zb + fr + (hh - 2 * fr) * k / nh
        pbox(p, "LatticeBarH", (w - 2 * fr, 0.05, 0.035), c_t, n_out + 0.03, zz, axis, sign, M["trim"])


def bracket_set(p, M, x, y, z, nx, ny, scale=1.0):
    """공포(두공) 한 조: 주두(받침) → 첨차(벽 따라) + 살미(바깥으로) → 소로 → 두 번째 첨차·살미. 높이 약 0.7 x scale"""
    s = scale
    out = Vector((nx, ny, 0))
    tan = Vector((-ny, nx, 0))
    base = Vector((x, y, z))

    def blk(name, off_out, dz, size, material):
        c = base + out * off_out + Vector((0, 0, dz))
        sx, sy = (size[1], size[0]) if abs(nx) > 0.5 else (size[0], size[1])
        p.append(box(name, (sx, sy, size[2]), tuple(c), material))

    blk("Judu", 0.0, 0.1 * s, (0.38 * s, 0.38 * s, 0.2 * s), M["paint_g"])
    p.append(beam("Cheomcha", tuple(base + tan * 0.5 * s + Vector((0, 0, 0.29 * s))), tuple(base - tan * 0.5 * s + Vector((0, 0, 0.29 * s))), 0.15 * s, 0.18 * s, M["paint_b"]))
    p.append(beam("Salmi", tuple(base + Vector((0, 0, 0.29 * s)) - out * 0.15 * s), tuple(base + out * 0.6 * s + Vector((0, 0, 0.32 * s))), 0.15 * s, 0.18 * s, M["paint_g"]))
    blk("Soro", 0.5 * s, 0.46 * s, (0.28 * s, 0.28 * s, 0.16 * s), M["lacquer"])
    c2 = base + out * 0.5 * s + Vector((0, 0, 0.6 * s))
    p.append(beam("Cheomcha2", tuple(c2 + tan * 0.65 * s), tuple(c2 - tan * 0.65 * s), 0.15 * s, 0.18 * s, M["paint_b"]))
    p.append(beam("Salmi2", tuple(base + Vector((0, 0, 0.6 * s))), tuple(base + out * 1.05 * s + Vector((0, 0, 0.66 * s))), 0.15 * s, 0.18 * s, M["paint_g"]))


def column(p, M, x, y, z0, z1, r, material=None):
    """초석(주춧돌) 위 둥근 기둥"""
    p.append(cyl("Choseok", r * 1.55, 0.22, (x, y, z0 + 0.11), M["stone_l"], verts=8))
    p.append(rod("Column", (x, y, z0 + 0.2), (x, y, z1), r, material or M["lacquer"], verts=12))


def frame_ring(p, M, w, d, z, size, material, name="Beam", inset=0.0):
    """사방을 두르는 수평 부재 (창방·평방·중방)"""
    hw, hd = w / 2 - inset, d / 2 - inset
    sw, sh = size
    p.append(beam(name, (-hw - sw / 2, -hd, z), (hw + sw / 2, -hd, z), sw, sh, material))
    p.append(beam(name, (-hw - sw / 2, hd, z), (hw + sw / 2, hd, z), sw, sh, material))
    p.append(beam(name, (-hw, -hd, z), (-hw, hd, z), sw, sh, material))
    p.append(beam(name, (hw, -hd, z), (hw, hd, z), sw, sh, material))


def rafters(p, M, w, d, z, out, spacing=0.42, r=0.065, drop=0.18):
    """서까래: 벽 위에서 처마 밖으로 내민 둥근 부재 (끝은 단청). 네 귀는 비운다"""
    for axis, half_len, half_off in (("y", w / 2, d / 2), ("x", d / 2, w / 2)):
        n = int((2 * half_len - 1.0) / spacing)
        for k in range(n + 1):
            tt = -half_len + 0.5 + k * (2 * half_len - 1.0) / max(1, n)
            for sign in (1, -1):
                if axis == "y":
                    a = (tt, sign * (half_off - 0.2), z)
                    b = (tt, sign * (half_off + out), z - drop)
                else:
                    a = (sign * (half_off - 0.2), tt, z)
                    b = (sign * (half_off + out), tt, z - drop)
                p.append(rod("Rafter", a, b, r, M["wood"], verts=6))
                bv = Vector(b)
                p.append(rod("RafterEnd", tuple(bv), tuple(bv + (bv - Vector(a)).normalized() * 0.03), r * 1.02, M["paint_g"], verts=6))


def stone_platform(p, M, w, d, hgt, steps_front=True, step_w=2.4):
    """기단: 마름돌 몸 + 갑석(위 테두리 돌) + 앞 계단"""
    p.append(box("Gidan", (w, d, hgt - 0.08), (0, 0, (hgt - 0.08) / 2), M["stone"]))
    p.append(box("Gapseok", (w + 0.12, d + 0.12, 0.1), (0, 0, hgt - 0.05), M["stone_l"]))
    if steps_front and hgt > 0.25:
        n = max(1, int(round(hgt / 0.2)))
        for k in range(n):
            sh = hgt * (k + 1) / n
            p.append(box("Step", (step_w, 0.32, sh), (0, -d / 2 - 0.16 - (n - 1 - k) * 0.32, sh / 2), M["stone_l"]))


def walled_body(p, M, w, d, z0, z1, cols_x, cols_y, col_r, front="doors", back="windows", sides="plain",
                win_z=None, wainscot=0.6, door_bays=None):
    """회벽 몸채 + 둘레 기둥 + 창호. cols_x: 앞뒤 기둥 x 위치들, cols_y: 옆 기둥 y 위치들(모서리 포함)"""
    hgt = z1 - z0
    p.append(box("Body", (w - 0.06, d - 0.06, hgt), (0, 0, z0 + hgt / 2), M["plaster"]))
    # 하방 돌 (벽 아래 돌 띠)
    if wainscot > 0:
        for axis, half_t, half_n in (("y", w / 2, d / 2), ("x", d / 2, w / 2)):
            for sign in (1, -1):
                pbox(p, "Wainscot", (2 * half_t, 0.06, wainscot), 0, half_n - 0.01, z0 + wainscot / 2, axis, sign, M["stone_l"])
    # 기둥
    seen = set()
    for x in cols_x:
        for y in (-d / 2, d / 2):
            seen.add((round(x, 3), round(y, 3)))
            column(p, M, x, y, z0, z1, col_r)
    for y in cols_y:
        for x in (-w / 2, w / 2):
            if (round(x, 3), round(y, 3)) not in seen:
                column(p, M, x, y, z0, z1, col_r)
    # 중방 (벽 가운데 가로 부재): 문이 있는 면은 문을 가로지르지 않게 뺀다
    zj = z0 + hgt * 0.45
    hw, hd = w / 2 + 0.02, d / 2 + 0.02
    for sy, kind in ((-1, front), (1, back)):
        if kind != "doors":
            p.append(beam("Jungbang", (-hw - 0.05, sy * hd, zj), (hw + 0.05, sy * hd, zj), 0.1, 0.16, M["trim"]))
    for sx in (1, -1):
        p.append(beam("Jungbang", (sx * hw, -hd, zj), (sx * hw, hd, zj), 0.1, 0.16, M["trim"]))
    # 창호
    def bays(cs):
        return [((a + b) / 2, b - a) for a, b in zip(cs[:-1], cs[1:])]
    wz = win_z if win_z is not None else z0 + hgt * 0.52
    for side, kind in ((-1, front), (1, back)):
        for k, (c, bw) in enumerate(bays(cols_x)):
            pw = bw - 2 * col_r - 0.2
            if pw < 0.5:
                continue
            is_door = kind == "doors" and (door_bays is None or k in door_bays)
            if is_door:
                lattice(p, M, c, d / 2, "y", side, z0 + 0.05, pw, min(hgt - 0.35, 2.6 if hgt < 4 else hgt - 0.9), door=True)
            elif kind in ("doors", "windows"):
                lattice(p, M, c, d / 2, "y", side, wz, pw * 0.8, min(1.0, hgt * 0.32), door=False)
    if sides == "windows":
        for side in (1, -1):
            for c, bw in bays(cols_y):
                pw = bw - 2 * col_r - 0.2
                if pw >= 0.5:
                    lattice(p, M, c, w / 2, "x", side, wz, pw * 0.8, min(1.0, hgt * 0.32), door=False)


def eave_band(p, M, w, d, z, brackets_x, brackets_y, col_beam=(0.22, 0.32), scale=1.0, roof_z0=None):
    """기둥 위: 창방(청록) + 평방(파랑) + 공포 줄. roof_z0를 주면 공포가 지붕 기와를 뚫고 나오지 않게 크기를 줄인다"""
    if roof_z0 is not None:
        scale = min(scale, max(0.3, (roof_z0 - (z + 0.2) - 0.02) / 0.66))
    frame_ring(p, M, w + 0.08, d + 0.08, z - col_beam[1] / 2, col_beam, M["paint_g"], name="Changbang")
    frame_ring(p, M, w + 0.16, d + 0.16, z + 0.1, (col_beam[0] + 0.08, 0.2), M["paint_b"], name="Pyeongbang")
    zb = z + 0.2
    for x in brackets_x:
        for sign in (1, -1):
            bracket_set(p, M, x, sign * (d / 2 + 0.05), zb, 0, sign, scale)
    for y in brackets_y:
        for sign in (1, -1):
            bracket_set(p, M, sign * (w / 2 + 0.05), y, zb, sign, 0, scale)


def spread(a, b, n):
    return [a + (b - a) * k / n for k in range(n + 1)]


def between(cs):
    """기둥 사이 가운데 (공포를 기둥 위와 사이에 둔다)"""
    out = list(cs)
    out += [(a + b) / 2 for a, b in zip(cs[:-1], cs[1:])]
    return sorted(out)


def make_house():
    """제자 숙소: 8x6, 벽 3.2m, 지붕 꼭대기 약 5m. 콜라이더는 몸체 8.3x3.2x6.3 + 지붕 판 (MovementTestBuilder.Sect.cs)"""
    reset()
    M = palette()
    p = []
    stone_platform(p, M, 8.6, 6.6, 0.4, step_w=2.0)
    cx = [-3.95, -1.3, 1.3, 3.95]
    walled_body(p, M, 8.0, 6.0, 0.4, 3.05, cx, [-2.95, 0.0, 2.95], 0.14, front="doors", back="windows",
                sides="windows", door_bays=[1], wainscot=0.55)
    frame_ring(p, M, 8.06, 6.06, 2.95, (0.18, 0.24), M["paint_g"], name="Changbang")
    rafters(p, M, 8.0, 6.0, 3.1, 0.75, drop=0.26)
    curved_roof(p, M, 9.5, 7.5, 3.1, 1.85, rx=1.5, lift=0.38, name="Roof")
    join("House", p)
    export("House.fbx")


def make_hall():
    """대전: 몸체 22x11, 벽 6.5m, 겹지붕 꼭대기 약 12m. 축대(1.5m)·계단은 Unity에서 따로 세운다"""
    reset()
    M = palette()
    p = []
    p.append(box("Floor", (22.6, 11.6, 0.2), (0, 0, 0.1), M["stone_l"]))
    cx = spread(-11.0, 11.0, 7)
    walled_body(p, M, 22.0, 11.0, 0.2, 6.0, cx, spread(-5.5, 5.5, 3), 0.32,
                front="doors", back="windows", sides="windows", wainscot=0.8)
    # 문 위 교창(빛 들이는 가로 창)
    for c in [(a + b) / 2 for a, b in zip(cx[:-1], cx[1:])]:
        lattice(p, M, c, 5.5, "y", -1, 5.25, 2.1, 0.6, door=False, bar=0.2)
    eave_band(p, M, 22.0, 11.0, 6.25, between(cx), between(spread(-5.5, 5.5, 3)), scale=1.0, roof_z0=7.0)
    rafters(p, M, 22.0, 11.0, 7.0, 1.7, drop=0.32)
    # 아래 지붕: 위층 몸채(14x6)에 붙는 테 지붕
    curved_roof(p, M, 25.4, 14.4, 7.0, 1.45, rx=7.15, ry=3.15, lift=0.65, name="RoofLow", ridge=False)
    # 위층 (중층) 몸채
    p.append(box("UpperBody", (14, 6, 2.0), (0, 0, 9.4), M["plaster"]))
    ux = spread(-7.0, 7.0, 5)
    for x in ux:
        for sy in (1, -1):
            column(p, M, x, sy * 3.0, 8.4, 10.3, 0.22)
    for x in (-7.0, 7.0):
        column(p, M, x, 0.0, 8.4, 10.3, 0.22)
    for c in [(a + b) / 2 for a, b in zip(ux[:-1], ux[1:])]:
        for sy in (1, -1):
            lattice(p, M, c, 3.0, "y", sy, 8.9, 2.2, 1.0, door=False, bar=0.2)
    eave_band(p, M, 14.0, 6.0, 10.4, between(ux), [-1.5, 0, 1.5], col_beam=(0.18, 0.26), scale=0.8, roof_z0=11.0)
    rafters(p, M, 14.0, 6.0, 11.0, 1.45, drop=0.3)
    curved_roof(p, M, 17.0, 9.0, 11.0, 2.3, rx=4.2, lift=0.6, name="RoofTop")
    # 현판
    p.append(box("Sign", (4.0, 0.2, 1.2), (0, -3.25, 9.6), M["trim"]))
    p.append(box("SignBorder", (4.3, 0.15, 1.45), (0, -3.18, 9.6), M["gold"]))
    join("Hall", p)
    export("Hall.fbx")


def make_pagoda():
    """7층 탑: 층마다 2.4m, 밑변 8m에서 층마다 1m씩 좁아짐 (콜라이더도 같은 계단 모양 → 층층이 타고 오른다)"""
    reset()
    M = palette()
    p = []
    stone_platform(p, M, 9.0, 9.0, 0.6, step_w=2.2)
    z = 0.6
    for i in range(7):
        w = 8.0 - 1.0 * i
        body_mat = M["plaster"]
        p.append(box("Tier", (w - 0.1, w - 0.1, 2.0), (0, 0, z + 1.0), body_mat))
        p.append(box("TierFloor", (w + 0.1, w + 0.1, 0.16), (0, 0, z + 0.08), M["stone_l"]))
        for sx in (1, -1):
            for sy in (1, -1):
                p.append(rod("Corner", (sx * (w / 2 - 0.02), sy * (w / 2 - 0.02), z + 0.1), (sx * (w / 2 - 0.02), sy * (w / 2 - 0.02), z + 1.8), 0.13, M["lacquer"], verts=10))
        # 사방에 문 (가운데) + 양옆 작은 창
        for axis in ("y", "x"):
            for sign in (1, -1):
                lattice(p, M, 0.0, w / 2 - 0.05, axis, sign, z + 0.2, min(1.2, w * 0.25), 1.35, door=False, bar=0.18)
        frame_ring(p, M, w + 0.04, w + 0.04, z + 1.85, (0.14, 0.2), M["paint_g"], name="Changbang")
        bx = [-w / 4, 0.0, w / 4] if w > 4 else [0.0]
        eave_band_lite = 0.55
        for x in bx:
            for sign in (1, -1):
                bracket_set(p, M, x, sign * (w / 2 + 0.03), z + 1.95, 0, sign, eave_band_lite)
                bracket_set(p, M, sign * (w / 2 + 0.03), x, z + 1.95, sign, 0, eave_band_lite)
        top = i == 6
        if top:
            curved_roof(p, M, w + 1.8, w + 1.8, z + 2.3, 1.3, rx=0.0, ry=0.0, lift=0.45, name=f"Eave{i}", ridge=False)
        else:
            nh = (w - 1.0) / 2
            curved_roof(p, M, w + 1.7, w + 1.7, z + 2.3, 0.35, rx=nh, ry=nh, lift=0.4, pexp=1.3, name=f"Eave{i}", ridge=False)
        z += 2.4
    # 상륜 (꼭대기 장식): 기둥 + 보륜 고리 + 보주
    zt = z - 2.4 + 2.3 + 1.3 + 0.5
    p.append(cyl("SpirePole", 0.1, 2.6, (0, 0, zt + 1.3), M["gold"]))
    for k in range(5):
        p.append(cyl("SpireRing", 0.42 - k * 0.06, 0.1, (0, 0, zt + 0.3 + k * 0.38), M["gold"], verts=12))
    p.append(sphere("SpireJewel", 0.22, (0, 0, zt + 2.7), M["gold"], seg=10, rings=8))
    join("Pagoda", p)
    export("Pagoda.fbx")


def make_drum_tower():
    """종루·고루: 돌 축대 3.5m(5x5) 위 기둥 누각"""
    reset()
    M = palette()
    p = [box("Base", (5.0, 5.0, 3.4), (0, 0, 1.7), M["stone"]),
         box("BaseTrim", (5.3, 5.3, 0.2), (0, 0, 3.45), M["stone_l"]),
         box("BaseFoot", (5.25, 5.25, 0.35), (0, 0, 0.175), M["stone_l"])]
    # 축대를 뚫은 홍예문(아치 길) 느낌: 어두운 입구 + 테 돌
    for sign in (1, -1):
        p.append(box("Arch", (1.6, 0.08, 2.2), (0, sign * 2.5, 1.1), M["trim"]))
        p.append(box("ArchTop", (1.6, 0.1, 0.8), (0, sign * 2.5, 2.3), M["trim"]))
        p.append(box("ArchRim", (2.1, 0.12, 0.25), (0, sign * 2.53, 2.82), M["stone_l"]))
        for sx in (1, -1):
            p.append(box("ArchJamb", (0.25, 0.12, 2.8), (sx * 0.93, sign * 2.53, 1.4), M["stone_l"]))
    for sx in (1, -1):
        for sy in (1, -1):
            column(p, M, sx * 2.1, sy * 2.1, 3.55, 5.8, 0.16)
    # 난간: 기둥 사이 아래 띠 + 살
    for axis in ("y", "x"):
        for sign in (1, -1):
            pbox(p, "RailTop", (4.2, 0.1, 0.08), 0, 2.1, 4.35, axis, sign, M["trim"])
            pbox(p, "RailLow", (4.2, 0.1, 0.08), 0, 2.1, 3.75, axis, sign, M["trim"])
            for k in range(9):
                pbox(p, "RailBar", (0.05, 0.06, 0.6), -1.8 + k * 0.45, 2.1, 4.05, axis, sign, M["wood"])
    eave_band(p, M, 4.2, 4.2, 5.95, [-2.1, 0.0, 2.1], [0.0], col_beam=(0.18, 0.24), scale=0.7, roof_z0=6.6)
    rafters(p, M, 4.2, 4.2, 6.6, 1.05, drop=0.27)
    curved_roof(p, M, 6.4, 6.4, 6.6, 1.5, rx=0.6, lift=0.5, name="Roof")
    p.append(rod("Drum", (0, -0.45, 4.6), (0, 0.45, 4.6), 0.7, M["lacquer"], verts=14))
    p.append(rod("DrumSkin", (0, -0.47, 4.6), (0, 0.47, 4.6), 0.62, M["paper"], verts=14))
    p.append(box("DrumStand", (1.6, 0.3, 0.9), (0, 0, 3.95), M["trim"]))
    join("DrumTower", p)
    export("DrumTower.fbx")


def make_pavilion():
    """정자: 4x4, 기둥 2.8m, 모임지붕 (언덕 꼭대기·연못가)"""
    reset()
    M = palette()
    p = []
    stone_platform(p, M, 4.2, 4.2, 0.3, step_w=1.4)
    for sx in (1, -1):
        for sy in (1, -1):
            column(p, M, sx * 1.8, sy * 1.8, 0.3, 2.78, 0.13)
    # 낙양각: 기둥 사이 위쪽 장식 살대
    for axis in ("y", "x"):
        for sign in (1, -1):
            pbox(p, "Frieze", (3.4, 0.06, 0.06), 0, 1.8, 2.35, axis, sign, M["trim"])
            for k in range(13):
                pbox(p, "FriezeBar", (0.04, 0.05, 0.3), -1.5 + k * 0.25, 1.8, 2.52, axis, sign, M["paint_g"])
            if not (axis == "y" and sign == -1):
                # 계자 난간 (앞은 비운다)
                pbox(p, "Rail", (3.4, 0.08, 0.08), 0, 1.8, 0.95, axis, sign, M["trim"])
                for k in range(8):
                    pbox(p, "RailBar", (0.05, 0.06, 0.6), -1.4 + k * 0.4, 1.8, 0.62, axis, sign, M["wood"])
    eave_band(p, M, 3.6, 3.6, 2.88, [-1.8, 0.0, 1.8], [0.0], col_beam=(0.16, 0.22), scale=0.55, roof_z0=3.5)
    rafters(p, M, 3.6, 3.6, 3.5, 0.85, drop=0.26)
    curved_roof(p, M, 5.4, 5.4, 3.5, 1.5, rx=0.0, ry=0.0, lift=0.5, name="Roof", ridge=False)
    p.append(box("Bench", (2.4, 0.5, 0.45), (0, 1.3, 0.52), M["wood"]))
    join("Pavilion", p)
    export("Pavilion.fbx")


def make_library():
    """장경각: 3층 누각 10x10 (층마다 3.2m, 1.5m씩 좁아짐)"""
    reset()
    M = palette()
    p = []
    stone_platform(p, M, 11, 11, 0.6, step_w=2.4)
    z = 0.6
    for i in range(3):
        w = 10.0 - 1.5 * i
        cs = spread(-w / 2, w / 2, 3)
        walled_body(p, M, w, w, z, z + 2.25, cs, cs, 0.18, front="doors" if i == 0 else "windows", back="windows",
                    sides="windows", door_bays=[1], wainscot=0.5 if i == 0 else 0.0, win_z=z + 1.0)
        # 몸채 위~지붕 밑 사이 (공포가 앉는 자리)는 회벽 띠로 막는다 (콜라이더는 층 전체 높이)
        p.append(box("Frieze", (w - 0.1, w - 0.1, 0.75), (0, 0, z + 2.6), M["plaster"]))
        eave_band(p, M, w, w, z + 2.3, between(cs), between(cs), col_beam=(0.16, 0.22), scale=0.6, roof_z0=z + 2.95)
        rafters(p, M, w, w, z + 2.95, 0.75, drop=0.25)
        if i < 2:
            nh = (w - 1.5) / 2
            curved_roof(p, M, w + 1.6, w + 1.6, z + 2.95, 0.3, rx=nh, ry=nh, lift=0.35, pexp=1.3, name=f"Roof{i}", ridge=False)
        else:
            curved_roof(p, M, w + 1.8, w + 1.8, z + 2.95, 1.7, rx=0.9, lift=0.5, name=f"Roof{i}")
        z += 3.2
    join("Library", p)
    export("Library.fbx")


def wall_cap(p, M, length, width, z):
    """담장 위 기와: 앞뒤 두 경사 + 용마루 (조각끼리 이어지게 귀·추녀 없이, 기와골 간격은 길이에 딱 맞춤)"""
    period = length / max(1, round(length / P_TILE))
    curved_roof(p, M, length + 0.02, width, z, 0.3, rx=length / 2 + 0.01, ry=0.0, lift=0.0, pexp=1.2, amp=0.04, thick=0.1,
                name="Cap", sides=False, hips=False, ornaments=False, period=period)


def make_wall_low():
    reset()
    M = palette()
    L, T = 4.0, 0.6
    p = []
    p.append(box("Base", (L, T + 0.06, 0.45), (0, 0, 0.225), M["stone"]))
    p.append(box("Body", (L, T, 1.35), (0, 0, 0.45 + 0.675), M["plaster"]))
    p.append(box("Band", (L, T + 0.04, 0.08), (0, 0, 1.78), M["trim"]))
    wall_cap(p, M, L, T + 0.5, 1.84)
    # 꽃담 창: 테 + 살
    for x in (-1.0, 1.0):
        for side in (1, -1):
            lattice(p, M, x, T / 2 - 0.02, "y", side, 0.95, 0.62, 0.5, door=False, bar=0.12)
    join("WallLow", p)
    export("WallLow.fbx")


def make_wall_tall():
    reset()
    M = palette()
    L, T = 4.0, 0.8
    p = []
    p.append(box("Base", (L, T + 0.08, 0.9), (0, 0, 0.45), M["stone"]))
    p.append(box("BaseCap", (L, T + 0.12, 0.08), (0, 0, 0.92), M["stone_l"]))
    p.append(box("Body", (L, T, 3.7), (0, 0, 0.9 + 1.85), M["plaster"]))
    p.append(box("Beam", (L, T + 0.05, 0.16), (0, 0, 4.66), M["trim"]))
    p.append(box("Post", (0.2, T + 0.05, 3.7), (-1.9, 0, 2.75), M["trim"]))
    wall_cap(p, M, L, T + 0.6, 4.78)
    join("WallTall", p)
    export("WallTall.fbx")


def make_gate():
    """산문: 둥근 붉은 기둥 둘 + 버팀돌 + 단청 보 + 공포 + 휘어 오른 지붕 + 현판"""
    reset()
    M = palette()
    p = []
    for x in (-2.3, 2.3):
        p.append(box("Plinth", (0.9, 0.9, 0.4), (x, 0, 0.2), M["stone_l"]))
        p.append(rod("Pillar", (x, 0, 0.35), (x, 0, 3.5), 0.25, M["lacquer"], verts=14))
        for sy in (1, -1):
            p.append(box("Bracer", (0.28, 0.55, 0.9), (x, sy * 0.5, 0.75), M["stone_l"]))
    p.append(beam("Lintel", (-2.75, 0, 3.08), (2.75, 0, 3.08), 0.4, 0.36, M["paint_g"]))
    p.append(beam("Lintel2", (-2.9, 0, 3.38), (2.9, 0, 3.38), 0.5, 0.24, M["paint_b"]))
    for x in (-2.3, -1.15, 0.0, 1.15, 2.3):
        for sy in (1, -1):
            bracket_set(p, M, x, sy * 0.25, 3.5, 0, sy, 0.5)
    curved_roof(p, M, 7.0, 2.6, 3.85, 0.6, rx=2.4, lift=0.4, name="Roof")
    # 현판: 앞뒤 양면 (금테 판 사이에 끼운 검은 판)
    p.append(box("SignBorder", (1.62, 0.36, 0.67), (0, 0, 2.55), M["gold"]))
    for sy in (1, -1):
        p.append(box("Sign", (1.5, 0.04, 0.55), (0, sy * 0.19, 2.55), M["trim"]))
    join("Gate", p)
    export("Gate.fbx")


def make_trees():
    """소나무(굽은 붉은 줄기 + 가지 끝마다 납작한 솔잎 뭉치)·매화나무(검고 굽은 가지 + 잔 꽃송이). 줄기만 콜라이더 (줄기 밑동은 원점)"""
    import random

    def crooked(p, rng, base, top, r0, r1, bark, segs=4, wob=0.18):
        """굽은 줄기: 마디마다 살짝 꺾인 원기둥"""
        pts = [Vector(base)]
        for k in range(1, segs + 1):
            t = k / segs
            q = Vector(base).lerp(Vector(top), t)
            if k < segs:
                q += Vector((rng.uniform(-wob, wob), rng.uniform(-wob, wob), 0))
            pts.append(q)
        for k in range(segs):
            r = r0 + (r1 - r0) * (k + 0.5) / segs
            p.append(rod("Trunk", tuple(pts[k]), tuple(pts[k + 1] + (pts[k + 1] - pts[k]).normalized() * 0.04), r, bark, verts=7))
        return pts

    # ── 소나무 ──
    reset()
    rng = random.Random(4)
    bark = mat("Bark_Pine", (0.42, 0.25, 0.17))
    n1 = mat("TreePine_Leaf", (0.12, 0.22, 0.14))
    n2 = mat("TreePine_Leaf2", (0.17, 0.29, 0.17))
    p = []
    pts = crooked(p, rng, (0, 0, 0), (0.5, 0.2, 5.4), 0.24, 0.1, bark, segs=5, wob=0.22)
    for k, (z, ang, L) in enumerate(((2.6, 20, 1.6), (3.3, 150, 1.5), (3.9, 260, 1.3), (4.4, 80, 1.1), (4.9, 200, 0.9), (5.3, 330, 0.6))):
        c = Vector(pts[0]).lerp(Vector(pts[-1]), (z - 0) / 5.4)
        d = Vector((math.cos(math.radians(ang)), math.sin(math.radians(ang)), 0.18))
        end = c + d * L
        p.append(rod("Branch", tuple(c), tuple(end), 0.07, bark, verts=6))
        # 납작한 솔잎 뭉치 2~3개
        for j in range(3 if L > 1.0 else 2):
            off = Vector((rng.uniform(-0.35, 0.35), rng.uniform(-0.35, 0.35), rng.uniform(-0.05, 0.12)))
            r = (0.55 + 0.35 * L / 1.6) * rng.uniform(0.8, 1.1)
            p.append(ico("Needles", r, tuple(end + off), n1 if (j + k) % 2 == 0 else n2, scale=(1.25, 1.1, 0.42), sub=2,
                         rot=(0, 0, rng.uniform(0, 3.1))))
    p.append(ico("Needles", 0.6, tuple(Vector(pts[-1]) + Vector((0, 0, 0.15))), n2, scale=(1.2, 1.1, 0.5), sub=2))
    join("TreePine", p)
    export("TreePine.fbx")

    # ── 매화나무 ──
    reset()
    rng = random.Random(9)
    bark = mat("Bark", (0.20, 0.15, 0.13))
    c1 = mat("TreePlum_Leaf", (0.93, 0.62, 0.72))
    c2 = mat("TreePlum_Leaf2", (0.98, 0.84, 0.88))
    p = []
    pts = crooked(p, rng, (0, 0, 0), (0.15, -0.1, 2.0), 0.2, 0.13, bark, segs=3, wob=0.15)
    top = Vector(pts[-1])
    for k, ang in enumerate((10, 95, 170, 250, 320)):
        d = Vector((math.cos(math.radians(ang)), math.sin(math.radians(ang)), 0.0))
        mid = top + d * 0.6 + Vector((0, 0, 0.5 + 0.15 * (k % 2)))
        end = mid + d * 0.7 + Vector((rng.uniform(-0.2, 0.2), rng.uniform(-0.2, 0.2), 0.35))
        p.append(rod("Branch", tuple(top), tuple(mid), 0.09, bark, verts=6))
        p.append(rod("Twig", tuple(mid), tuple(end), 0.05, bark, verts=5))
        # 가지를 따라 작은 꽃송이 뭉치
        for j in range(9):
            q = top.lerp(end, 0.3 + 0.7 * j / 8) + Vector((rng.uniform(-0.28, 0.28), rng.uniform(-0.28, 0.28), rng.uniform(-0.05, 0.3)))
            p.append(ico("Blossom", rng.uniform(0.16, 0.28), tuple(q), c1 if (j + k) % 3 else c2, scale=(1, 1, 0.85), sub=1,
                         rot=(rng.uniform(0, 3), rng.uniform(0, 3), 0)))
    join("TreePlum", p)
    export("TreePlum.fbx")


def make_rocks():
    """후산 바위: 윗면이 평평한 7각 기둥 (밑지름 1.12m, 높이 1m). Unity에서 크기를 늘리고 볼록 메시 콜라이더를 붙여 밟고 오른다"""
    reset()
    rock = mat("Rock", (0.48, 0.47, 0.44))
    rock2 = mat("Rock_Dark", (0.38, 0.37, 0.35))
    moss = mat("Moss", (0.33, 0.40, 0.28))
    p = [cone("Rock", 0.56, 0.47, 0.94, (0, 0, 0.47), rock, verts=7),
         cone("Band", 0.565, 0.53, 0.3, (0, 0, 0.15), rock2, verts=7),
         cone("Moss", 0.47, 0.41, 0.06, (0, 0, 0.97), moss, verts=7)]
    join("Rock", p)
    export("Rock.fbx")


def make_props():
    M = palette()
    # 목인장 (나무 인형): 기둥 1.7m + 팔 막대
    reset(); M = palette()
    p = [cyl("Pole", 0.2, 1.7, (0, 0, 0.85), M["wood"], verts=8),
         box("Foot", (0.8, 0.8, 0.12), (0, 0, 0.06), M["trim"])]
    for z, ang in ((1.3, 20), (1.05, -25), (0.6, 0)):
        p.append(cyl("Arm", 0.05, 0.8, (0, -0.4, z), M["trim"], verts=6, rot=(math.radians(90), 0, math.radians(ang))))
    join("Dummy", p); export("Dummy.fbx")
    # 병기대
    reset(); M = palette()
    p = [box("Frame", (2.4, 0.3, 0.12), (0, 0, 1.5), M["trim"]), box("FrameLow", (2.4, 0.3, 0.12), (0, 0, 0.4), M["trim"])]
    for x in (-1.15, 1.15):
        p.append(box("Leg", (0.12, 0.4, 1.6), (x, 0, 0.8), M["trim"]))
    steel = mat("Steel", (0.78, 0.80, 0.84), rough=0.3, metal=0.9)
    for k in range(5):
        x = -0.9 + k * 0.45
        p.append(cyl("Spear", 0.03, 2.4, (x, 0.05, 1.2), M["wood"], verts=5, rot=(math.radians(6), 0, 0)))
        p.append(box("Tip", (0.06, 0.02, 0.25), (x, 0.17, 2.45), steel, rot=(math.radians(6), 0, 0)))
    join("WeaponRack", p); export("WeaponRack.fbx")
    # 석등
    reset(); M = palette()
    p = [box("Foot", (0.6, 0.6, 0.2), (0, 0, 0.1), M["stone"]), cyl("Shaft", 0.13, 0.9, (0, 0, 0.65), M["stone"], verts=6),
         box("Lamp", (0.5, 0.5, 0.45), (0, 0, 1.32), M["paper"]), box("Cap", (0.75, 0.75, 0.15), (0, 0, 1.62), M["stone"]),
         cone("Top", 0.35, 0.05, 0.3, (0, 0, 1.85), M["stone"], verts=4, rot=(0, 0, math.radians(45)))]
    join("Lantern", p); export("Lantern.fbx")
    # 매화장 말뚝 (위 0.6m 사각) — 높이는 Unity에서 늘린다. 1m 기준
    reset(); M = palette()
    p = [box("Post", (0.5, 0.5, 0.95), (0, 0, 0.475), M["wood"]), box("Top", (0.6, 0.6, 0.08), (0, 0, 0.96), M["trim"])]
    join("PlumPost", p); export("PlumPost.fbx")
    # 우물
    reset(); M = palette()
    p = []
    for k in range(8):
        a = k * math.pi / 4
        p.append(box("Ring", (0.9, 0.3, 0.8), (math.cos(a) * 1.0, math.sin(a) * 1.0, 0.4), M["stone"], rot=(0, 0, a + math.pi / 2)))
    for x in (-1.1, 1.1):
        p.append(box("Post", (0.15, 0.15, 2.2), (x, 0, 1.1), M["trim"]))
    p.append(hip_roof_dummy := box("RoofBeam", (2.6, 0.2, 0.15), (0, 0, 2.2), M["trim"]))
    for side in (1, -1):
        p.append(box("RoofTile", (2.8, 0.9, 0.1), (0, side * 0.38, 2.45), M["roof"], rot=(math.radians(-30) * side, 0, 0)))
    p.append(cyl("Water", 0.85, 0.05, (0, 0, 0.6), mat("Water", (0.18, 0.32, 0.38), rough=0.1), verts=10))
    join("Well", p); export("Well.fbx")


# 캐릭터(Player, Enemy)는 make_characters.py 가 뼈대·애니메이션과 함께 만든다
# ONLY=house,hall 처럼 주면 그것만 만든다 (미리보기용)
_ONLY = [x.strip().lower() for x in os.environ.get("ONLY", "").split(",") if x.strip()]
for _fn in (make_house, make_hall, make_pagoda, make_drum_tower, make_pavilion, make_library, make_trees, make_rocks,
            make_props, make_wall_low, make_wall_tall, make_gate, make_crate):
    if not _ONLY or _fn.__name__[5:] in _ONLY:
        _fn()
print("[make_assets] done")
