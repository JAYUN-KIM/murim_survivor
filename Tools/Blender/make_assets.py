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


# 캐릭터(Player, Enemy)는 make_characters.py 가 뼈대·애니메이션과 함께 만든다
make_wall_low()
make_wall_tall()
make_gate()
make_crate()
print("[make_assets] done")
