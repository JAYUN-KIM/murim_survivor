# 무협 이동 테스트용 저폴리 모델 생성 스크립트 (Blender 5.x)
# 실행: blender --background --factory-startup --python Tools/Blender/make_assets.py -- Assets/Models
# 만드는 것: Player(정파 신입 무인), WallLow(낮은 담 4m), WallTall(높은 담 4m), Gate(산문), Crate(나무 상자)
# 규칙: 단위 m, 바닥 중심이 원점, 캐릭터 정면은 Blender -Y. Unity 쪽 콜라이더 크기는 MovementTestBuilder.cs와 맞춘다.
import bpy, math, os, sys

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
def wall_cap(parts, length, width, z, roof, ridge_mat):
    # 기와 지붕 모양 캡: 양쪽 경사면 + 용마루
    slope = math.radians(22)
    half = width / 2
    for side in (1, -1):
        parts.append(box("Tiles", (length + 0.1, half + 0.08, 0.09), (0, side * half * 0.48, z + 0.02), roof, rot=(-slope * side, 0, 0)))
    parts.append(box("Ridge", (length + 0.14, 0.16, 0.14), (0, 0, z + 0.16), ridge_mat))


def make_wall_low():
    reset()
    stone = mat("Stone", (0.45, 0.44, 0.42))
    plaster = mat("Plaster", (0.86, 0.82, 0.74))
    trim = mat("Wood_Dark", (0.24, 0.16, 0.10))
    roof = mat("RoofTile", (0.20, 0.22, 0.26), rough=0.7)
    L, T = 4.0, 0.6
    p = []
    p.append(box("Base", (L, T + 0.06, 0.45), (0, 0, 0.225), stone))
    p.append(box("Body", (L, T, 1.35), (0, 0, 0.45 + 0.675), plaster))
    p.append(box("Band", (L, T + 0.04, 0.08), (0, 0, 1.78), trim))
    wall_cap(p, L, T + 0.22, 1.86, roof, roof)
    # 투각 창 장식
    for x in (-1.0, 1.0):
        for side in (1, -1):
            p.append(box("Lattice", (0.5, 0.02, 0.4), (x, side * (T / 2 + 0.005), 1.2), trim))
    join("WallLow", p)
    export("WallLow.fbx")


def make_wall_tall():
    reset()
    stone = mat("Stone", (0.45, 0.44, 0.42))
    plaster = mat("Plaster", (0.86, 0.82, 0.74))
    trim = mat("Wood_Dark", (0.24, 0.16, 0.10))
    roof = mat("RoofTile", (0.20, 0.22, 0.26), rough=0.7)
    L, T = 4.0, 0.8
    p = []
    p.append(box("Base", (L, T + 0.08, 0.9), (0, 0, 0.45), stone))
    p.append(box("Body", (L, T, 3.7), (0, 0, 0.9 + 1.85), plaster))
    p.append(box("Beam", (L, T + 0.05, 0.16), (0, 0, 4.66), trim))
    for x in (-1.9, 1.9):
        p.append(box("Post", (0.18, T + 0.05, 3.7), (x, 0, 2.75), trim))
    wall_cap(p, L, T + 0.3, 4.82, roof, roof)
    join("WallTall", p)
    export("WallTall.fbx")


def make_gate():
    reset()
    stone = mat("Stone", (0.45, 0.44, 0.42))
    lacquer = mat("Lacquer_Red", (0.55, 0.12, 0.08), rough=0.5)
    trim = mat("Wood_Dark", (0.24, 0.16, 0.10))
    roof = mat("RoofTile", (0.20, 0.22, 0.26), rough=0.7)
    gold = mat("Brass", (0.80, 0.62, 0.25), rough=0.4, metal=0.7)
    p = []
    for x in (-2.3, 2.3):
        p.append(box("Plinth", (0.8, 0.8, 0.4), (x, 0, 0.2), stone))
        p.append(box("Pillar", (0.5, 0.5, 3.4), (x, 0, 0.4 + 1.7), lacquer))
    p.append(box("Lintel", (5.4, 0.5, 0.4), (0, 0, 3.4), lacquer))
    p.append(box("Bracket", (5.8, 0.9, 0.25), (0, 0, 3.72), trim))
    slope = math.radians(24)
    for side in (1, -1):
        p.append(box("Roof", (6.6, 1.0, 0.14), (0, side * 0.45, 3.98), roof, rot=(-slope * side, 0, 0)))
    p.append(box("Ridge", (6.8, 0.2, 0.2), (0, 0, 4.22), roof))
    for x in (-3.3, 3.3):
        p.append(box("RidgeEnd", (0.25, 0.25, 0.35), (x, 0, 4.35), roof))
    p.append(box("Sign", (1.5, 0.08, 0.55), (0, -0.3, 3.0), trim))
    p.append(box("SignBorder", (1.62, 0.06, 0.67), (0, -0.27, 3.0), gold))
    join("Gate", p)
    export("Gate.fbx")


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
    )


def hip_roof(p, w, d, z, h, overhang, M, ridge_ratio=0.45, name="Roof"):
    """사방으로 기운 팔작 느낌의 지붕: 밑판 + 네 경사면 + 용마루 + 들린 처마 끝"""
    W, D = w + overhang * 2, d + overhang * 2
    p.append(box(name + "Eave", (W, D, 0.18), (0, 0, z + 0.09), M["trim"]))
    slope_y = math.atan2(h, D / 2)
    slope_x = math.atan2(h, W / 2)
    ly = math.hypot(D / 2, h)
    lx = math.hypot(W / 2, h)
    for side in (1, -1):
        p.append(box(name + "S", (W, ly, 0.16), (0, side * D / 4, z + h / 2 + 0.15), M["roof"], rot=(-slope_y * side, 0, 0)))
        p.append(box(name + "E", (ly * 0.9, lx * 0.98, 0.15), (side * W / 4, 0, z + h / 2 + 0.12), M["roof"],
                     rot=(0, slope_x * side, math.radians(90))))
    p.append(box(name + "Ridge", (W * ridge_ratio, 0.3, 0.3), (0, 0, z + h + 0.2), M["roof"]))
    for sx in (1, -1):
        p.append(box(name + "RidgeEnd", (0.35, 0.35, 0.5), (sx * W * ridge_ratio / 2, 0, z + h + 0.35), M["roof"]))
        for sy in (1, -1):
            p.append(box(name + "Corner", (0.3, 0.3, 0.3), (sx * W / 2, sy * D / 2, z + 0.32), M["roof"]))


def make_house():
    """제자 숙소: 8x6, 벽 3.2m, 지붕 꼭대기 약 5m. 콜라이더는 몸체 8x3.2x6 + 지붕 판"""
    reset()
    M = palette()
    p = [box("Base", (8.3, 6.3, 0.4), (0, 0, 0.2), M["stone"]),
         box("Body", (8.0, 6.0, 2.8), (0, 0, 0.4 + 1.4), M["plaster"])]
    for x in (-3.9, -1.3, 1.3, 3.9):
        for y in (-2.95, 2.95):
            p.append(box("Post", (0.22, 0.22, 2.8), (x, y, 1.8), M["lacquer"]))
    p.append(box("Door", (1.4, 0.06, 2.1), (0, -3.02, 1.45), M["trim"]))
    for x in (-2.6, 2.6):
        p.append(box("Window", (1.3, 0.06, 0.9), (x, -3.02, 2.0), M["paper"]))
        p.append(box("WindowFrame", (1.45, 0.05, 1.05), (x, -3.0, 2.0), M["trim"]))
    hip_roof(p, 8.0, 6.0, 3.2, 1.8, 0.6, M)
    join("House", p)
    export("House.fbx")


def make_hall():
    """대전: 몸체 22x11, 벽 6.5m, 겹지붕 꼭대기 약 11m. 축대(1.5m)는 Unity에서 따로 세운다"""
    reset()
    M = palette()
    p = [box("Body", (22, 11, 6.5), (0, 0, 3.25), M["plaster"])]
    for i in range(8):
        x = -10.5 + i * 3.0
        p.append(box("Pillar", (0.55, 0.55, 6.5), (x, -5.6, 3.25), M["lacquer"]))
        p.append(box("PillarBase", (0.8, 0.8, 0.3), (x, -5.6, 0.15), M["stone_l"]))
    for i in range(7):
        x = -9 + i * 3.0
        p.append(box("Lattice", (2.2, 0.08, 3.6), (x, -5.55, 2.6), M["trim"]))
        p.append(box("LatticePaper", (2.0, 0.06, 3.4), (x, -5.5, 2.6), M["paper"]))
    p.append(box("Bracket", (23, 12, 0.5), (0, 0, 6.75), M["trim"]))
    p.append(box("BracketGreen", (22.6, 11.6, 0.25), (0, 0, 6.4), M["green"]))
    hip_roof(p, 22, 11, 7.0, 2.2, 1.6, M, name="RoofLow")
    p.append(box("UpperBody", (14, 6, 1.6), (0, 0, 9.6), M["plaster"]))
    hip_roof(p, 14, 6, 10.4, 2.0, 1.4, M, ridge_ratio=0.55, name="RoofTop")
    p.append(box("Sign", (4.0, 0.2, 1.2), (0, -6.0, 5.6), M["trim"]))
    p.append(box("SignBorder", (4.3, 0.15, 1.45), (0, -5.95, 5.6), M["gold"]))
    join("Hall", p)
    export("Hall.fbx")


def make_pagoda():
    """7층 탑: 층마다 2.4m, 밑변 8m에서 층마다 1m씩 좁아짐 (콜라이더도 같은 계단 모양 → 층층이 타고 오른다)"""
    reset()
    M = palette()
    p = [box("Base", (9.0, 9.0, 0.6), (0, 0, 0.3), M["stone"])]
    z = 0.6
    for i in range(7):
        w = 8.0 - 1.0 * i
        p.append(box("Tier", (w, w, 2.0), (0, 0, z + 1.0), M["plaster"] if i % 2 == 0 else M["stone_l"]))
        for sx in (1, -1):
            for sy in (1, -1):
                p.append(box("Corner", (0.3, 0.3, 2.0), (sx * (w / 2 - 0.1), sy * (w / 2 - 0.1), z + 1.0), M["lacquer"]))
        p.append(box("Door", (0.9, 0.08, 1.3), (0, -w / 2 - 0.02, z + 0.85), M["trim"]))
        hip_roof(p, w, w, z + 2.0, 0.35, 0.4, M, ridge_ratio=0.2, name=f"Eave{i}")
        z += 2.4
    p.append(cyl("SpirePole", 0.12, 2.6, (0, 0, z + 1.3), M["gold"]))
    for k in range(3):
        p.append(cyl("SpireRing", 0.4 - k * 0.08, 0.12, (0, 0, z + 0.6 + k * 0.6), M["gold"], verts=10))
    join("Pagoda", p)
    export("Pagoda.fbx")


def make_drum_tower():
    """종루·고루: 돌 축대 3.5m(5x5) 위 기둥 정자"""
    reset()
    M = palette()
    p = [box("Base", (5.0, 5.0, 3.5), (0, 0, 1.75), M["stone"]),
         box("BaseTrim", (5.3, 5.3, 0.25), (0, 0, 3.5), M["stone_l"])]
    for sx in (1, -1):
        for sy in (1, -1):
            p.append(box("Pillar", (0.3, 0.3, 2.6), (sx * 2.1, sy * 2.1, 3.6 + 1.3), M["lacquer"]))
    for sx in (1, -1):
        p.append(box("Rail", (0.12, 4.3, 0.12), (sx * 2.1, 0, 4.4), M["trim"]))
    hip_roof(p, 4.6, 4.6, 6.2, 1.5, 0.7, M, ridge_ratio=0.25)
    p.append(cyl("Drum", 0.7, 0.9, (0, 0, 4.6), M["lacquer"], verts=12, rot=(math.radians(90), 0, 0)))
    join("DrumTower", p)
    export("DrumTower.fbx")


def make_pavilion():
    """정자: 4x4, 기둥 2.8m, 지붕 (언덕 꼭대기·연못가)"""
    reset()
    M = palette()
    p = [box("Floor", (4.2, 4.2, 0.3), (0, 0, 0.15), M["stone_l"])]
    for sx in (1, -1):
        for sy in (1, -1):
            p.append(box("Pillar", (0.25, 0.25, 2.8), (sx * 1.8, sy * 1.8, 1.7), M["lacquer"]))
    hip_roof(p, 3.8, 3.8, 3.1, 1.4, 0.7, M, ridge_ratio=0.15)
    p.append(box("Bench", (2.4, 0.5, 0.45), (0, 1.3, 0.52), M["wood"]))
    join("Pavilion", p)
    export("Pavilion.fbx")


def make_library():
    """장경각: 3층 누각 10x10 (층마다 3.2m, 1.5m씩 좁아짐)"""
    reset()
    M = palette()
    p = [box("Base", (11, 11, 0.6), (0, 0, 0.3), M["stone"])]
    z = 0.6
    for i in range(3):
        w = 10.0 - 1.5 * i
        p.append(box("Floor", (w, w, 2.8), (0, 0, z + 1.4), M["plaster"]))
        for k in range(4):
            x = -w / 2 + w * (k + 0.5) / 4
            p.append(box("Shelf", (w / 4 - 0.4, 0.08, 1.6), (x, -w / 2 - 0.03, z + 1.3), M["trim"]))
        for sx in (1, -1):
            for sy in (1, -1):
                p.append(box("Pillar", (0.35, 0.35, 2.8), (sx * (w / 2 - 0.1), sy * (w / 2 - 0.1), z + 1.4), M["lacquer"]))
        hip_roof(p, w, w, z + 2.8, 0.45 if i < 2 else 1.6, 0.6, M, ridge_ratio=0.25, name=f"Roof{i}")
        z += 3.2
    join("Library", p)
    export("Library.fbx")


def make_trees():
    """매화나무(분홍 꽃)·소나무. 줄기만 콜라이더"""
    for name, crown, crown2 in (("TreePlum", (0.93, 0.62, 0.72), (0.97, 0.80, 0.85)), ("TreePine", (0.16, 0.30, 0.22), (0.22, 0.38, 0.26))):
        reset()
        bark = mat("Bark", (0.28, 0.20, 0.15))
        c1 = mat(name + "_Leaf", crown)
        c2 = mat(name + "_Leaf2", crown2)
        p = [cyl("Trunk", 0.22, 2.4, (0, 0, 1.2), bark, verts=6)]
        if name == "TreePine":
            p.append(cyl("Trunk2", 0.16, 2.6, (0.15, 0, 3.4), bark, verts=6, rot=(0, math.radians(8), 0)))
            for k, (z, r) in enumerate(((3.0, 2.1), (4.4, 1.7), (5.6, 1.2))):
                p.append(ico("Needles", r, (0.2 + 0.2 * k, 0.1 * k, z), c1 if k % 2 == 0 else c2, scale=(1.2, 1.0, 0.45)))
        else:
            p.append(cyl("Branch", 0.12, 1.6, (0.5, 0, 2.6), bark, verts=6, rot=(0, math.radians(35), 0)))
            p.append(cyl("Branch2", 0.12, 1.5, (-0.45, 0.2, 2.5), bark, verts=6, rot=(math.radians(-15), math.radians(-35), 0)))
            for loc, r, m in (((0, 0, 3.2), 1.5, c1), ((1.0, 0.2, 3.1), 1.1, c2), ((-0.9, 0.4, 3.0), 1.1, c1), ((0.2, -0.7, 3.6), 0.9, c2)):
                p.append(ico("Blossom", r, loc, m, scale=(1, 1, 0.8)))
        join(name, p)
        export(name + ".fbx")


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
make_house()
make_hall()
make_pagoda()
make_drum_tower()
make_pavilion()
make_library()
make_trees()
make_rocks()
make_props()
make_wall_low()
make_wall_tall()
make_gate()
make_crate()
print("[make_assets] done")
