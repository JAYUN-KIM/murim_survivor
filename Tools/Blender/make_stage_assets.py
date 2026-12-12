# 단계 맵 6개용 저폴리 모델 (2026-12-12) — 외부 파일 없이 계산으로 만든다.
# 실행: blender --background --factory-startup --python Tools/Blender/make_stage_assets.py -- Assets/Models/Stage
# 1 산 아래 객잔 마을  : Inn(2층 객잔) · Cart · TableBench · Barrel · Jar · Fence · RuinWall · Rubble · HangLantern · BannerPole · TreeLeafy
# 2 출렁다리 계곡       : RopeBridge12/20 · Watchtower · Palisade · Cheval · CliffA/B/C
# 3 녹림 산채           : Lodge · Hut · StoneTower · Brazier
# 4 흑암 관문           : FortWall · FortTower · FortGate · PlankBridge · Scaffold · StandTorch · PineCliff
# 5 쇠사슬 잔도         : Mesa(돌기둥 섬) · Chain · Peak(먼 봉우리)
# 6 천마 본전           : Paifang(패루) · Statue(수문 마상) · Cauldron(향로) · Balustrade
# 규칙은 make_assets.py와 같다: 단위 m, 바닥 중심이 원점, 정면은 Blender -Y (= Unity +Z). 재질 이름을 보고 Unity가 텍스처 재질로 바꾼다.
# Unity 쪽 콜라이더는 MovementTestBuilder.Stages.cs 에서 이 치수에 맞춘다.
import bpy, math, os, sys, random
from mathutils import Vector, noise

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
os.environ["ONLY"] = "__none__"   # make_assets.py 의 모델은 만들지 않고 도우미 함수만 빌려 쓴다
import make_assets as A

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = os.path.abspath(argv[0] if argv else "Assets/Models/Stage")
os.makedirs(OUT, exist_ok=True)

box, cyl, cone, sphere, ico, beam, rod, mesh_obj, join = A.box, A.cyl, A.cone, A.sphere, A.ico, A.beam, A.rod, A.mesh_obj, A.join


def pal():
    M = A.palette()
    M.update(
        rock=A.mat("Rock", (0.50, 0.50, 0.48)),
        dstone=A.mat("Stone_Dark", (0.30, 0.30, 0.31)),
        iron=A.mat("Iron", (0.10, 0.10, 0.11), rough=0.5, metal=0.8),
        flame=A.mat("Flame", (1.0, 0.55, 0.15)),
        ember=A.mat("Ember", (0.45, 0.10, 0.04)),
        cloth=A.mat("Banner_Cloth", (0.14, 0.11, 0.11)),
        emblem=A.mat("Banner_Emblem", (0.60, 0.12, 0.08)),
        rope=A.mat("Rope", (0.55, 0.45, 0.30)),
        bronze=A.mat("Bronze", (0.42, 0.32, 0.20), rough=0.45, metal=0.7),
        leaf=A.mat("Leaf", (0.28, 0.42, 0.18)),
        needle=A.mat("Pine_Needle", (0.14, 0.26, 0.16)),
        bark=A.mat("Bark_Dark", (0.25, 0.18, 0.12)),
        lpaper=A.mat("Lantern_Paper", (0.98, 0.85, 0.55)),
        plank=A.mat("Wood_Plank", (0.50, 0.38, 0.25)),
        clay=A.mat("Clay", (0.45, 0.30, 0.20)),
    )
    return M


def reset():
    A.reset()


def export(filename):
    path = os.path.join(OUT, filename)
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=False, object_types={"MESH", "EMPTY"},
                             apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
                             bake_space_transform=True, mesh_smooth_type="FACE", add_leaf_bones=False, use_mesh_modifiers=True)
    print("[stage_assets] exported", path)


def shift(objs, d):
    for o in objs:
        o.location = o.location + Vector(d)


def capture(p, fn):
    """fn(p)이 p에 덧붙인 것들만 돌려준다 (따로 옮기려고)"""
    n = len(p)
    fn(p)
    return p[n:]


def flame(name, z, s=1.0, M=None):
    """불꽃: 원점이 불꽃 밑동이라 Unity에서 크기를 일렁여도 밑은 제자리"""
    parts = []
    for k, (r, h, a, off) in enumerate(((0.30, 0.95, 0, 0.0), (0.22, 0.75, 1.9, 0.12), (0.2, 0.7, 4.0, 0.12))):
        x, y = math.cos(a) * off * s, math.sin(a) * off * s
        parts.append(cone("Flame", r * s, 0.0, h * s, (x, y, z + h * s / 2), M["flame"], verts=6, rot=(0.12 * math.sin(a), 0.12 * math.cos(a), a)))
    o = join(name, parts)
    bpy.context.scene.cursor.location = (0, 0, z)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    bpy.context.scene.cursor.location = (0, 0, 0)
    return o


def frustum(name, w0, d0, w1, d1, z0, z1, material):
    V = [(-w0 / 2, -d0 / 2, z0), (w0 / 2, -d0 / 2, z0), (w0 / 2, d0 / 2, z0), (-w0 / 2, d0 / 2, z0),
         (-w1 / 2, -d1 / 2, z1), (w1 / 2, -d1 / 2, z1), (w1 / 2, d1 / 2, z1), (-w1 / 2, d1 / 2, z1)]
    F = [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
    return mesh_obj(name, V, F, material)


def railing(p, M, a, b, z0, hgt, material, post_every=1.2, bar=0.0):
    """a→b 난간: 기둥 + 위·아래 가로대 (+ 살)"""
    a, b = Vector(a), Vector(b)
    L = (b - a).length
    n = max(1, int(round(L / post_every)))
    for k in range(n + 1):
        c = a + (b - a) * k / n
        p.append(box("RailPost", (0.1, 0.1, hgt), (c.x, c.y, z0 + hgt / 2), material))
    p.append(beam("RailTop", (a.x, a.y, z0 + hgt), (b.x, b.y, z0 + hgt), 0.12, 0.08, material))
    p.append(beam("RailLow", (a.x, a.y, z0 + 0.25), (b.x, b.y, z0 + 0.25), 0.07, 0.07, material))
    if bar > 0:
        m = int(L / bar)
        for k in range(1, m):
            c = a + (b - a) * k / m
            p.append(box("RailBar", (0.04, 0.04, hgt - 0.3), (c.x, c.y, z0 + 0.25 + (hgt - 0.3) / 2), material))


def hang_lantern(p, M, x, y, ztop, s=1.0):
    p.append(rod("LanternString", (x, y, ztop), (x, y, ztop - 0.3 * s), 0.012, M["trim"], verts=4))
    p.append(cyl("LanternCapT", 0.16 * s, 0.06 * s, (x, y, ztop - 0.33 * s), M["trim"], verts=10))
    p.append(cyl("LanternBody", 0.23 * s, 0.42 * s, (x, y, ztop - 0.57 * s), M["lpaper"], verts=10))
    p.append(cyl("LanternCapB", 0.16 * s, 0.06 * s, (x, y, ztop - 0.81 * s), M["trim"], verts=10))
    p.append(box("LanternTassel", (0.05 * s, 0.05 * s, 0.25 * s), (x, y, ztop - 0.97 * s), M["lacquer"]))


def half_timber(p, M, w, d, z0, z1, xs, ys):
    """회벽 위 검은 목재 뼈대 (기둥·가로대·버팀대)"""
    for sy in (-1, 1):
        for x in xs:
            p.append(box("TimberV", (0.16, 0.08, z1 - z0), (x, sy * (d / 2 + 0.03), (z0 + z1) / 2), M["trim"]))
        for z in (z0 + 0.08, (z0 + z1) / 2, z1 - 0.08):
            p.append(box("TimberH", (w + 0.1, 0.08, 0.14), (0, sy * (d / 2 + 0.035), z), M["trim"]))
        for a, b in ((xs[0], xs[1]), (xs[-2], xs[-1])):
            p.append(beam("TimberBrace", (a, sy * (d / 2 + 0.04), z0 + 0.1), (b, sy * (d / 2 + 0.04), (z0 + z1) / 2), 0.12, 0.08, M["trim"]))
    for sx in (-1, 1):
        for y in ys:
            p.append(box("TimberV", (0.08, 0.16, z1 - z0), (sx * (w / 2 + 0.03), y, (z0 + z1) / 2), M["trim"]))
        for z in (z0 + 0.08, (z0 + z1) / 2, z1 - 0.08):
            p.append(box("TimberH", (0.08, d + 0.1, 0.14), (sx * (w / 2 + 0.035), 0, z), M["trim"]))


def gable_end(p, M, w, d, z0, h, material):
    """맞배지붕 양 끝 박공 (삼각 회벽 + 테두리 목재)"""
    for sx in (-1, 1):
        x = sx * (w / 2)
        V = [(x, -d / 2, z0), (x, d / 2, z0), (x, 0, z0 + h)]
        F = [(0, 1, 2)] if sx > 0 else [(2, 1, 0)]
        p.append(mesh_obj("Gable", V, F, material))
        V2 = [(x - sx * 0.02, -d / 2, z0), (x - sx * 0.02, d / 2, z0), (x - sx * 0.02, 0, z0 + h)]
        p.append(mesh_obj("GableBack", V2, [F[0][::-1]], material))
        p.append(beam("GableTimber", (x + sx * 0.04, -d / 2, z0), (x + sx * 0.04, 0, z0 + h), 0.1, 0.12, M["trim"]))
        p.append(beam("GableTimber", (x + sx * 0.04, d / 2, z0), (x + sx * 0.04, 0, z0 + h), 0.1, 0.12, M["trim"]))
        p.append(box("GableKing", (0.1, 0.12, h), (x + sx * 0.04, 0, z0 + h / 2), M["trim"]))


# ================================================================ 1단계: 산 아래 객잔 마을
def make_inn():
    """2층 객잔: 1층 13x8 (앞 툇마루 y=-5), 둘레 처마 지붕, 2층 12x6.4 + 앞 난간 발코니, 꼭대기 겹처마 지붕.
    Unity 콜라이더(로컬, z=-Blender y): 기단 (0,0.3,0.5) 15x0.6x10.6 · 1층 (0,2.2,0) 13x3.2x8 · 2층 (0,6.2,0.5) 12x2.6x6.4"""
    reset(); M = pal(); p = []
    base = capture(p, lambda q: A.stone_platform(q, M, 15.0, 10.6, 0.6, step_w=3.4))
    shift(base, (0, -0.5, 0))
    cx = A.spread(-6.5, 6.5, 5)
    A.walled_body(p, M, 13.0, 8.0, 0.6, 3.8, cx, A.spread(-4, 4, 2), 0.17, front="doors", back="windows",
                  sides="windows", door_bays=[1, 2, 3], wainscot=0.6)
    # 툇마루 기둥·보·난간
    for x in cx:
        A.column(p, M, x, -5.0, 0.6, 3.8, 0.15)
        p.append(beam("PorchTie", (x, -5.0, 3.62), (x, -4.0, 3.62), 0.14, 0.18, M["trim"]))
    p.append(beam("PorchBeam", (-6.7, -5.0, 3.72), (6.7, -5.0, 3.72), 0.2, 0.26, M["trim"]))
    for a, b in ((cx[0], cx[1]), (cx[-2], cx[-1])):
        railing(p, M, (a + 0.15, -5.0, 0), (b - 0.15, -5.0, 0), 0.6, 0.85, M["trim"], post_every=2.6, bar=0.3)
    # 간판
    p.append(box("Sign", (3.4, 0.1, 0.7), (0, -5.12, 3.25), M["trim"]))
    p.append(box("SignBorder", (3.6, 0.07, 0.86), (0, -5.07, 3.25), M["gold"]))
    # 둘레 처마 지붕 (2층 몸채에 붙는 테)
    skirt = capture(p, lambda q: A.curved_roof(q, M, 15.8, 10.4, 3.85, 1.05, rx=6.2, ry=3.4, lift=0.45, name="RoofSkirt", ridge=False))
    shift(skirt, (0, -0.5, 0))
    # 2층
    up = []
    A.walled_body(up, M, 12.0, 6.4, 4.9, 7.5, A.spread(-6, 6, 5), A.spread(-3.2, 3.2, 2), 0.15, front="doors", back="windows",
                  sides="windows", wainscot=0.0)
    A.eave_band(up, M, 12.0, 6.4, 7.55, A.between(A.spread(-6, 6, 5)), [-1.6, 0, 1.6], col_beam=(0.18, 0.26), scale=0.7, roof_z0=8.1)
    A.rafters(up, M, 12.0, 6.4, 8.1, 1.1, drop=0.28)
    A.curved_roof(up, M, 14.8, 9.2, 8.1, 2.4, rx=4.0, lift=0.55, name="RoofTop")
    # 발코니 (처마 지붕 위로 내민 마루 + 난간 + 받침 보)
    up.append(box("BalconyFloor", (12.4, 1.4, 0.15), (0, -3.9, 4.93), M["wood"]))
    railing(up, M, (-6.2, -4.55, 0), (6.2, -4.55, 0), 5.0, 0.9, M["trim"], post_every=1.55, bar=0.26)
    for sx in (-1, 1):
        railing(up, M, (sx * 6.2, -4.55, 0), (sx * 6.2, -3.25, 0), 5.0, 0.9, M["trim"], post_every=1.3)
    for x in A.spread(-6, 6, 5):
        up.append(beam("BalconyBracket", (x, -3.2, 4.3), (x, -4.5, 4.86), 0.12, 0.14, M["trim"]))
    for x in (-4.8, -1.6, 1.6, 4.8):
        hang_lantern(up, M, x, -4.55, 7.3)
    shift(up, (0, -0.5, 0))
    p += up
    for x in (-5.2, -2.6, 2.6, 5.2):
        hang_lantern(p, M, x, -5.0, 3.6)
    join("Inn", p)
    export("Inn.fbx")


def make_village_props():
    # 수레 (짐칸 2.4x1.3, 바퀴 지름 1.3, 끌채는 -Y로 땅에 닿음)
    reset(); M = pal(); p = []
    p.append(box("Bed", (1.3, 2.4, 0.1), (0, 0, 0.78), M["plank"]))
    for sx in (-1, 1):
        p.append(box("SideBoard", (0.06, 2.4, 0.36), (sx * 0.65, 0, 1.0), M["plank"]))
        p.append(beam("Rail", (sx * 0.45, 1.2, 0.72), (sx * 0.45, -1.3, 0.72), 0.1, 0.1, M["trim"]))
        p.append(beam("Shaft", (sx * 0.45, -1.3, 0.72), (sx * 0.45, -3.1, 0.08), 0.09, 0.09, M["trim"]))
    p.append(box("BackBoard", (1.3, 0.06, 0.36), (0, 1.2, 1.0), M["plank"]))
    p.append(rod("Axle", (-0.85, 0, 0.65), (0.85, 0, 0.65), 0.05, M["trim"]))
    for sx in (-1, 1):
        x = sx * 0.8
        pts = [(x, math.cos(2 * math.pi * k / 14) * 0.62, 0.65 + math.sin(2 * math.pi * k / 14) * 0.62) for k in range(15)]
        for a, b in zip(pts[:-1], pts[1:]):
            p.append(beam("Rim", a, b, 0.08, 0.1, M["trim"]))
        for k in range(8):
            ang = 2 * math.pi * k / 8
            p.append(rod("Spoke", (x, 0, 0.65), (x, math.cos(ang) * 0.6, 0.65 + math.sin(ang) * 0.6), 0.025, M["wood"], verts=5))
        p.append(cyl("Hub", 0.11, 0.16, (x, 0, 0.65), M["trim"], verts=8, rot=(0, math.radians(90), 0)))
    join("Cart", p); export("Cart.fbx")

    # 탁자와 긴 의자 둘
    reset(); M = pal(); p = []
    p.append(box("Top", (1.8, 0.9, 0.08), (0, 0, 0.78), M["plank"]))
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.append(box("Leg", (0.08, 0.08, 0.74), (sx * 0.78, sy * 0.36, 0.37), M["trim"]))
    for sy in (-1, 1):
        p.append(box("Bench", (1.8, 0.28, 0.06), (0, sy * 0.78, 0.45), M["plank"]))
        for sx in (-1, 1):
            p.append(box("BenchLeg", (0.07, 0.22, 0.42), (sx * 0.75, sy * 0.78, 0.21), M["trim"]))
    join("TableBench", p); export("TableBench.fbx")

    # 술통
    reset(); M = pal(); p = []
    for z, r, h in ((0.16, 0.32, 0.3), (0.45, 0.37, 0.3), (0.74, 0.32, 0.3)):
        p.append(cyl("Stave", r, h, (0, 0, z), M["plank"], verts=12))
    for z in (0.2, 0.7):
        p.append(cyl("Hoop", 0.36, 0.05, (0, 0, z), M["iron"], verts=12))
    join("Barrel", p); export("Barrel.fbx")

    # 항아리
    reset(); M = pal(); p = []
    p.append(sphere("Belly", 0.34, (0, 0, 0.36), M["clay"], scale=(1, 1, 1.05), seg=12, rings=8))
    p.append(cyl("Neck", 0.17, 0.16, (0, 0, 0.74), M["clay"], verts=10))
    p.append(cyl("Lip", 0.21, 0.05, (0, 0, 0.83), M["clay"], verts=10))
    join("Jar", p); export("Jar.fbx")

    # 나무 울타리 4m
    reset(); M = pal(); p = []
    rnd = random.Random(3)
    for x in (-2.0, 0.0, 2.0):
        p.append(rod("Post", (x, 0, 0), (x + rnd.uniform(-0.05, 0.05), rnd.uniform(-0.05, 0.05), 1.25), 0.075, M["trim"], verts=6))
    for z in (0.5, 1.0):
        p.append(beam("FenceRail", (-2.1, 0.06, z + rnd.uniform(-0.05, 0.05)), (2.1, 0.06, z + rnd.uniform(-0.05, 0.05)), 0.06, 0.1, M["plank"]))
    join("Fence", p); export("Fence.fbx")

    # 무너진 돌담 4m (가운데가 허물어짐)
    reset(); M = pal(); p = []
    rnd = random.Random(8)
    for row in range(4):
        x = -2.0 + rnd.uniform(0, 0.3) * (row % 2)
        z = 0.2 + row * 0.36
        while x < 2.0:
            L = rnd.uniform(0.35, 0.75)
            c = min(x + L / 2, 2.0 - 0.1)
            broken = row >= 2 and -0.9 < c < 0.7 + 0.4 * (row - 2)
            if not broken:
                p.append(box("WallStone", (L - 0.04, 0.7 + rnd.uniform(-0.06, 0.06), 0.34), (c, rnd.uniform(-0.04, 0.04), z),
                             M["stone"], rot=(0, 0, rnd.uniform(-0.04, 0.04))))
            x += L
    for k in range(7):
        p.append(ico("Fallen", rnd.uniform(0.15, 0.28), (rnd.uniform(-0.8, 0.6), rnd.uniform(-0.9, -0.4), 0.1), M["stone"], sub=1))
    join("RuinWall", p); export("RuinWall.fbx")

    # 돌무더기
    reset(); M = pal(); p = []
    rnd = random.Random(12)
    for k in range(14):
        a = rnd.uniform(0, 2 * math.pi); r = rnd.uniform(0, 1.0)
        p.append(ico("Rubble", rnd.uniform(0.18, 0.45), (math.cos(a) * r, math.sin(a) * r, rnd.uniform(0.05, 0.35)), M["stone"], sub=1,
                     scale=(1, rnd.uniform(0.7, 1.2), rnd.uniform(0.6, 0.9))))
    join("Rubble", p); export("Rubble.fbx")

    # 걸개 등롱 하나 (원점 = 매다는 고리)
    reset(); M = pal(); p = []
    hang_lantern(p, M, 0, 0, 0, 1.2)
    join("HangLantern", p); export("HangLantern.fbx")

    # 깃대와 해진 깃발 (천은 앞뒤 두 겹, 아래가 너덜너덜)
    reset(); M = pal(); p = []
    p.append(rod("Pole", (0, 0, 0), (0, 0, 6.6), 0.07, M["trim"], verts=8))
    p.append(cone("PoleTip", 0.07, 0.0, 0.35, (0, 0, 6.78), M["iron"], verts=6))
    p.append(beam("CrossBar", (-0.05, 0, 6.25), (1.3, 0, 6.25), 0.06, 0.06, M["trim"]))
    rnd = random.Random(5)
    nx, nz = 6, 10
    V = []
    for j in range(nz + 1):
        for i in range(nx + 1):
            x = 0.12 + 1.1 * i / nx
            z = 6.15 - 2.7 * j / nz
            if j == nz:
                z += rnd.uniform(0.0, 0.45) * (1 if i % 2 else 0.4)
            y = 0.08 * math.sin(x * 4.0 + j * 0.5) * (j / nz)
            V.append((x, y, z))
    F = []
    for j in range(nz):
        for i in range(nx):
            a = j * (nx + 1) + i
            F.append((a, a + 1, a + nx + 2, a + nx + 1))
    p.append(mesh_obj("Cloth", V, F, M["cloth"]))
    p.append(mesh_obj("ClothBack", [(v[0], v[1] + 0.006, v[2]) for v in V], [f[::-1] for f in F], M["cloth"]))
    for sy in (-1, 1):
        ring = [(0.67 + 0.3 * math.cos(2 * math.pi * k / 10), sy * 0.03, 4.9 + 0.3 * math.sin(2 * math.pi * k / 10)) for k in range(10)]
        Fe = [tuple(range(10))] if sy < 0 else [tuple(reversed(range(10)))]
        p.append(mesh_obj("Emblem", ring, Fe, M["emblem"]))
    join("BannerPole", p); export("BannerPole.fbx")

    # 활엽수 (마을 어귀)
    reset(); M = pal(); p = []
    p.append(rod("Trunk", (0, 0, 0), (0.15, 0.05, 3.4), 0.22, M["bark"], verts=7))
    for a, l in ((0.3, 1.4), (2.4, 1.2), (4.3, 1.3)):
        p.append(rod("Branch", (0.1, 0.03, 2.6), (math.cos(a) * l, math.sin(a) * l, 3.6), 0.09, M["bark"], verts=5))
    rnd = random.Random(9)
    for k in range(6):
        a = 2 * math.pi * k / 6 + rnd.uniform(-0.3, 0.3)
        r = 1.0 if k else 0.0
        p.append(ico("Leaves", rnd.uniform(1.2, 1.6), (math.cos(a) * r, math.sin(a) * r, 4.2 + rnd.uniform(-0.3, 0.6)), M["leaf"], sub=1,
                     scale=(1, 1, 0.8)))
    p.append(ico("LeavesTop", 1.3, (0.1, 0, 5.3), M["leaf"], sub=1))
    join("TreeLeafy", p); export("TreeLeafy.fbx")


# ================================================================ 2단계: 출렁다리 계곡
def make_rope_bridge(L):
    """출렁다리: 너비 1.9 발판(널빤지 사이 틈), 아래 멍에, 처진 밧줄 난간 (높이 1.1 → 가운데 0.85), 양끝 통나무 기둥.
    원점 = 발판 윗면 가운데, 길이 방향 = Blender Y (Unity Z)"""
    reset(); M = pal(); p = []
    n = int(L / 0.32)
    for k in range(n):
        y = -L / 2 + 0.16 + k * (L - 0.32) / max(1, n - 1)
        p.append(box("Plank", (1.9, 0.24, 0.07), (0, y, -0.035), M["plank"], rot=(0, 0, math.radians(random.uniform(-2, 2)))))
    for sx in (-1, 1):
        p.append(beam("Stringer", (sx * 0.75, -L / 2, -0.12), (sx * 0.75, L / 2, -0.12), 0.12, 0.1, M["trim"]))
        for zt, zm, rr in ((1.1, 0.85, 0.035), (0.5, 0.38, 0.025)):
            pts = []
            for k in range(13):
                t = k / 12
                pts.append((sx * 1.0, -L / 2 + L * t, zt - (zt - zm) * 4 * t * (1 - t)))
            for a, b in zip(pts[:-1], pts[1:]):
                p.append(rod("RopeRail", a, b, rr, M["rope"], verts=5))
        m = int(L / 0.96)
        for k in range(1, m):
            t = k / m
            y = -L / 2 + L * t
            ztop = 1.1 - 0.25 * 4 * t * (1 - t)
            p.append(rod("Hanger", (sx * 1.0, y, ztop), (sx * 0.95, y, -0.05), 0.015, M["rope"], verts=4))
        for sy in (-1, 1):
            p.append(rod("EndPost", (sx * 1.0, sy * L / 2, -0.8), (sx * 1.0, sy * L / 2, 1.4), 0.13, M["trim"], verts=7))
    join(f"RopeBridge{int(L)}", p); export(f"RopeBridge{int(L)}.fbx")


def make_watchtower():
    """나무 망루: 돌 받침 5x5x3 → 통나무 기둥 → 7m 높이 마루(4.6각) + 판자 난간 → 모임지붕"""
    reset(); M = pal(); p = []
    p.append(frustum("Base", 5.0, 5.0, 4.2, 4.2, 0, 3.0, M["stone"]))
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.append(rod("Post", (sx * 1.85, sy * 1.85, 2.9), (sx * 1.75, sy * 1.75, 9.5), 0.16, M["trim"], verts=7))
    for side in range(4):
        ang = side * math.pi / 2
        cx, cy = math.cos(ang), math.sin(ang)
        tx, ty = -cy, cx
        for za, zb in ((3.2, 6.9),):
            a = (cx * 1.82 + tx * 1.8, cy * 1.82 + ty * 1.8, za)
            b = (cx * 1.82 - tx * 1.8, cy * 1.82 - ty * 1.8, zb)
            c = (cx * 1.82 - tx * 1.8, cy * 1.82 - ty * 1.8, za)
            d = (cx * 1.82 + tx * 1.8, cy * 1.82 + ty * 1.8, zb)
            p.append(beam("Brace", a, b, 0.1, 0.12, M["wood"]))
            p.append(beam("Brace", c, d, 0.1, 0.12, M["wood"]))
    p.append(box("Floor", (4.6, 4.6, 0.2), (0, 0, 7.0), M["plank"]))
    for k in range(4):
        ang = k * math.pi / 2
        cx, cy = math.cos(ang), math.sin(ang)
        o = box("Parapet", (4.6 if k % 2 else 0.08, 0.08 if k % 2 else 4.6, 1.1), (cx * 2.26, cy * 2.26, 7.65), M["plank"])
        p.append(o)
    A.curved_roof(p, M, 5.8, 5.8, 9.5, 1.5, rx=0.0, ry=0.0, lift=0.3, name="TowerRoof", ridge=False)
    for k in range(9):   # 사다리 (뒤)
        z = 3.2 + k * 0.45
        p.append(rod("Rung", (-0.3, 2.15, z), (0.3, 2.15, z), 0.03, M["wood"], verts=5))
    for sx in (-1, 1):
        p.append(rod("LadderRail", (sx * 0.32, 2.15, 3.0), (sx * 0.32, 2.15, 7.1), 0.04, M["trim"], verts=5))
    join("Watchtower", p); export("Watchtower.fbx")


def make_palisade_props():
    # 목책 4m: 끝이 뾰족한 통나무 + 가로대 두 줄 + 매듭
    reset(); M = pal(); p = []
    rnd = random.Random(4)
    for k in range(11):
        x = -2.0 + k * 0.4
        h = rnd.uniform(2.3, 2.9)
        p.append(rod("Stake", (x, 0, -0.2), (x, 0, h), 0.13, M["trim"], verts=6))
        p.append(cone("StakeTip", 0.13, 0.0, 0.45, (x, 0, h + 0.22), M["trim"], verts=6))
    for z in (0.6, 1.9):
        p.append(beam("Rail", (-2.1, 0.18, z), (2.1, 0.18, z), 0.12, 0.12, M["wood"]))
    join("Palisade", p); export("Palisade.fbx")

    # 거마 (엇갈린 뾰족 말뚝)
    reset(); M = pal(); p = []
    p.append(rod("Log", (-1.3, 0, 0.55), (1.3, 0, 0.55), 0.12, M["trim"], verts=7))
    for x in (-1.0, 0.0, 1.0):
        for sy in (-1, 1):
            a = Vector((x, -sy * 0.15, 0.0))
            b = Vector((x, sy * 0.95, 1.35))
            p.append(rod("Spike", tuple(a), tuple(b), 0.07, M["wood"], verts=5))
            d = (b - a).normalized()
            p.append(rod("SpikeTip", tuple(b), tuple(b + d * 0.3), 0.04, M["wood"], verts=5))
    join("Cheval", p); export("Cheval.fbx")


def rockmass(name, rx, ry, h, seed, z0=-2.0, nseg=18, nring=12, amp=0.22, taper=0.5, top="dome", M=None, mat=None, flat_top_z=None, widen=0.0):
    """잡음으로 울퉁불퉁한 바위 덩어리. 고리마다 반지름을 흔든다 (각진 로우폴리)"""
    V, F = [], []
    rnd = random.Random(seed)
    off = Vector((rnd.uniform(0, 100), rnd.uniform(0, 100), rnd.uniform(0, 100)))
    for j in range(nring + 1):
        t = j / nring
        z = z0 + (h - z0) * t if flat_top_z is None else z0 + (flat_top_z - z0) * t
        s = 1 - (1 - taper) * t ** 1.3 + widen * t
        for i in range(nseg):
            a = 2 * math.pi * i / nseg
            q = Vector((math.cos(a) * 1.3, math.sin(a) * 1.3, z * 0.16)) + off
            n = noise.noise(q) * 0.55 + noise.noise(q * 2.3) * 0.3 + noise.noise(q * 5.1) * 0.15
            rf = 1 + amp * n
            zz = z + (0 if (j == nring and flat_top_z is not None) or j == 0 else amp * 1.6 * noise.noise(q * 1.7))
            V.append((rx * s * math.cos(a) * rf, ry * s * math.sin(a) * rf, zz))
    for j in range(nring):
        for i in range(nseg):
            a = j * nseg + i
            b = j * nseg + (i + 1) % nseg
            F.append((a, b, b + nseg, a + nseg))
    top_i = len(V)
    if flat_top_z is not None:
        V.append((0, 0, flat_top_z))
    else:
        V.append((rnd.uniform(-0.2, 0.2) * rx, rnd.uniform(-0.2, 0.2) * ry, h + (h - z0) * 0.05))
    for i in range(nseg):
        a = nring * nseg + i
        b = nring * nseg + (i + 1) % nseg
        F.append((a, b, top_i))
    bot_i = len(V)
    V.append((0, 0, z0))
    for i in range(nseg):
        F.append(((i + 1) % nseg, i, bot_i))
    return mesh_obj(name, V, F, mat or M["rock"])


def make_cliffs():
    for k, (rx, ry, h, seed) in enumerate(((8.0, 5.0, 28.0, 21), (9.0, 6.0, 22.0, 34), (6.0, 6.0, 34.0, 47))):
        reset(); M = pal()
        parts = [rockmass("CliffMain", rx, ry, h, seed, M=M, taper=0.35, amp=0.38, nring=16, nseg=20)]
        rnd = random.Random(seed)
        for j in range(3):
            parts.append(rockmass("CliffLobe", rx * 0.65, ry * 0.75, h * rnd.uniform(0.35, 0.75), seed + 10 + j, M=M, taper=0.3, amp=0.4))
            shift([parts[-1]], (rnd.uniform(-rx * 0.7, rx * 0.7), rnd.uniform(-ry * 0.6, ry * 0.6), 0))
        name = "Cliff" + "ABC"[k]
        join(name, parts); export(name + ".fbx")


# ================================================================ 3단계: 녹림 산채
def make_lodge():
    """2층 산채 집: 1층 막돌 8x6x3, 2층 목골 회벽 8.4x6.4 (3~5.6m), 맞배 기와지붕 꼭대기 약 7.9m"""
    reset(); M = pal(); p = []
    p.append(box("StoneFloor", (8.0, 6.0, 3.0), (0, 0, 1.5), M["stone"]))
    p.append(box("Door", (1.5, 0.1, 2.3), (0, -3.02, 1.15), M["trim"]))
    p.append(box("DoorFrame", (1.8, 0.12, 0.18), (0, -3.04, 2.38), M["trim"]))
    for x in (-2.6, 2.6):
        p.append(box("WinDark", (0.9, 0.06, 0.7), (x, -3.01, 1.9), M["trim"]))
        for k in range(4):
            p.append(box("WinBar", (0.05, 0.08, 0.7), (x - 0.33 + k * 0.22, -3.04, 1.9), M["iron"]))
    p.append(box("Upper", (8.4, 6.4, 2.6), (0, 0, 4.3), M["plaster"]))
    half_timber(p, M, 8.4, 6.4, 3.0, 5.6, [-4.2, -2.1, 0.0, 2.1, 4.2], [-3.2, 0.0, 3.2])
    for x in (-2.1, 2.1):
        A.lattice(p, M, x * 0.5 + (0.5 if x > 0 else -0.5), 3.2, "y", -1, 3.7, 1.3, 1.1, door=False, bar=0.22)
    # 2층 앞 툇보와 발코니
    p.append(box("Balcony", (8.4, 1.0, 0.14), (0, -3.7, 3.0), M["plank"]))
    railing(p, M, (-4.1, -4.15, 0), (4.1, -4.15, 0), 3.07, 0.95, M["trim"], post_every=1.37)
    for x in (-4.0, -1.35, 1.35, 4.0):
        p.append(beam("BalconyStrut", (x, -3.0, 2.2), (x, -4.1, 2.95), 0.12, 0.12, M["trim"]))
    A.curved_roof(p, M, 9.8, 8.0, 5.6, 2.2, rx=4.9, ry=0.0, lift=0.18, name="Roof", sides=False, hips=False)
    gable_end(p, M, 8.4, 6.4, 5.6, 2.0, M["plaster"])
    join("Lodge", p); export("Lodge.fbx")


def make_hut():
    """판잣집 5x4: 돌 받침 + 세로 판자 벽 + 작은 맞배 지붕 (꼭대기 약 3.9m)"""
    reset(); M = pal(); p = []
    p.append(box("Footing", (5.2, 4.2, 0.4), (0, 0, 0.2), M["stone"]))
    p.append(box("Core", (4.9, 3.9, 2.3), (0, 0, 1.55), M["plank"]))
    rnd = random.Random(6)
    for sy in (-1, 1):
        for k in range(17):
            x = -2.4 + k * 0.3
            p.append(box("Board", (0.28, 0.05, 2.3 + rnd.uniform(-0.05, 0.05)), (x, sy * 1.98, 1.55), M["plank"]))
    p.append(box("DoorDark", (1.1, 0.06, 1.9), (0.6, -2.02, 1.35), M["trim"]))
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.append(box("CornerPost", (0.16, 0.16, 2.4), (sx * 2.45, sy * 1.95, 1.6), M["trim"]))
    A.curved_roof(p, M, 6.0, 5.4, 2.7, 1.2, rx=3.0, ry=0.0, lift=0.1, name="Roof", sides=False, hips=False)
    gable_end(p, M, 4.9, 3.9, 2.7, 1.1, M["plank"])
    join("Hut", p); export("Hut.fbx")


def make_stone_tower():
    """돌 망대: 돌 몸 4.6→4.0 (0~9m) + 내민 나무 누 (9~11.2m) + 모임지붕"""
    reset(); M = pal(); p = []
    p.append(frustum("Shaft", 4.6, 4.6, 4.0, 4.0, 0, 9.0, M["stone"]))
    for z in (3.5, 6.5):
        for k in range(4):
            ang = k * math.pi / 2
            p.append(box("Slit", (0.25 if k % 2 == 0 else 0.6, 0.6 if k % 2 == 0 else 0.25, 0.9),
                         (math.cos(ang) * 2.15, math.sin(ang) * 2.15, z), M["trim"]))
    p.append(box("Floor", (5.6, 5.6, 0.25), (0, 0, 9.1), M["plank"]))
    for k in range(4):
        ang = k * math.pi / 4 * 2
        cx, cy = math.cos(ang), math.sin(ang)
        p.append(beam("Corbel", (cx * 1.9, cy * 1.9, 8.4), (cx * 2.75, cy * 2.75, 9.0), 0.2, 0.2, M["trim"]))
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.append(rod("Post", (sx * 2.6, sy * 2.6, 9.2), (sx * 2.6, sy * 2.6, 11.3), 0.12, M["trim"], verts=7))
    for k in range(4):
        ang = k * math.pi / 2
        cx, cy = math.cos(ang), math.sin(ang)
        p.append(box("Parapet", (5.3 if k % 2 else 0.08, 0.08 if k % 2 else 5.3, 1.0), (cx * 2.62, cy * 2.62, 9.75), M["plank"]))
    A.curved_roof(p, M, 6.8, 6.8, 11.3, 1.7, rx=0.0, ry=0.0, lift=0.35, name="Roof", ridge=False)
    join("StoneTower", p); export("StoneTower.fbx")


def make_fire_props():
    # 화로 (세 다리 쇠 바구니 + 숯 + 불꽃 따로)
    reset(); M = pal(); p = []
    for k in range(3):
        a = 2 * math.pi * k / 3
        p.append(rod("Leg", (math.cos(a) * 0.45, math.sin(a) * 0.45, 0), (math.cos(a) * 0.22, math.sin(a) * 0.22, 1.0), 0.035, M["iron"], verts=5))
    p.append(cone("Bowl", 0.22, 0.52, 0.35, (0, 0, 1.12), M["iron"], verts=10))
    p.append(cyl("Rim", 0.54, 0.05, (0, 0, 1.3), M["iron"], verts=10))
    p.append(ico("Coal", 0.42, (0, 0, 1.28), M["ember"], scale=(1, 1, 0.35), sub=1))
    join("Brazier", p)
    flame("Flame", 1.3, 0.9, M)
    export("Brazier.fbx")

    # 세운 횃불
    reset(); M = pal(); p = []
    p.append(rod("Pole", (0, 0, 0), (0, 0, 2.1), 0.06, M["trim"], verts=6))
    for k in range(4):
        a = 2 * math.pi * k / 4
        p.append(rod("CageBar", (math.cos(a) * 0.08, math.sin(a) * 0.08, 1.95), (math.cos(a) * 0.2, math.sin(a) * 0.2, 2.35), 0.02, M["iron"], verts=4))
    p.append(cyl("CageRing", 0.21, 0.04, (0, 0, 2.35), M["iron"], verts=8))
    p.append(ico("Coal", 0.16, (0, 0, 2.22), M["ember"], sub=1))
    join("StandTorch", p)
    flame("Flame", 2.25, 0.5, M)
    export("StandTorch.fbx")

    # 청동 향로 (천마 본전)
    reset(); M = pal(); p = []
    for k in range(3):
        a = 2 * math.pi * k / 3 + 0.5
        p.append(cyl("Leg", 0.12, 0.7, (math.cos(a) * 0.65, math.sin(a) * 0.65, 0.35), M["bronze"], verts=7))
    p.append(cone("Belly", 0.75, 1.0, 0.95, (0, 0, 1.15), M["bronze"], verts=12))
    p.append(cyl("Lip", 1.08, 0.12, (0, 0, 1.66), M["bronze"], verts=12))
    p.append(cyl("Band", 1.0, 0.1, (0, 0, 1.0), M["gold"], verts=12))
    for sx in (-1, 1):
        p.append(box("Handle", (0.12, 0.5, 0.6), (sx * 0.9, 0, 1.95), M["bronze"]))
        p.append(box("HandleTop", (0.12, 0.5, 0.12), (sx * 0.9, 0, 2.2), M["bronze"]))
    p.append(ico("Coal", 0.85, (0, 0, 1.62), M["ember"], scale=(1, 1, 0.25), sub=1))
    join("Cauldron", p)
    flame("Flame", 1.65, 1.35, M)
    export("Cauldron.fbx")


# ================================================================ 4단계: 흑암 관문
def crenels(p, M, length, z, y, along="x", every=2.0, mat=None, w=1.1, d=0.55, h=1.2):
    n = int(length / every)
    for k in range(n):
        c = -length / 2 + every * (k + 0.5)
        if along == "x":
            p.append(box("Merlon", (w, d, h), (c, y, z + h / 2), mat))
        else:
            p.append(box("Merlon", (d, w, h), (y, c, z + h / 2), mat))


def make_fort_wall():
    """요새 성벽 10m 조각: 높이 8 (흉벽까지 9.2), 두께 3, 아랫단 넓게, 위에 쇠 가시 줄"""
    reset(); M = pal(); p = []
    p.append(frustum("Plinth", 10.0, 3.8, 10.0, 3.2, 0, 1.4, M["dstone"]))
    p.append(box("Body", (10.0, 3.0, 6.6), (0, 0, 1.4 + 3.3), M["dstone"]))
    p.append(box("Walk", (10.0, 3.1, 0.2), (0, 0, 8.0), M["stone"]))
    crenels(p, M, 10.0, 8.0, -1.25, mat=M["dstone"])
    crenels(p, M, 10.0, 8.0, 1.25, mat=M["dstone"])
    for x in (-3.0, 3.0):
        p.append(box("Slit", (0.22, 0.1, 1.1), (x, -1.52, 5.2), M["trim"]))
    p.append(box("TimberBand", (10.0, 0.14, 0.3), (0, -1.55, 6.8), M["trim"]))
    for x in (-4.5, -1.5, 1.5, 4.5):
        p.append(box("TimberPost", (0.3, 0.14, 2.6), (x, -1.55, 5.6), M["trim"]))
    for k in range(13):
        x = -4.8 + k * 0.8
        p.append(cone("Spike", 0.06, 0.0, 0.9, (x, 0, 8.55), M["iron"], verts=4))
    join("FortWall", p); export("FortWall.fbx")


def make_fort_tower():
    """요새 망루 8x8x13 + 흉벽 + 기둥 위 누각 지붕 (꼭대기 약 18m)"""
    reset(); M = pal(); p = []
    p.append(frustum("Plinth", 8.8, 8.8, 8.0, 8.0, 0, 1.6, M["dstone"]))
    p.append(box("Body", (8.0, 8.0, 11.4), (0, 0, 1.6 + 5.7), M["dstone"]))
    p.append(box("Cornice", (8.6, 8.6, 0.4), (0, 0, 13.1), M["stone"]))
    for along, y in (("x", -3.95), ("x", 3.95), ("y", -3.95), ("y", 3.95)):
        crenels(p, M, 8.0, 13.3, y, along=along, every=1.6, mat=M["dstone"], w=0.9, d=0.5, h=1.1)
    for z in (5.0, 9.0):
        for k in range(4):
            ang = k * math.pi / 2
            p.append(box("Slit", (0.22 if k % 2 == 0 else 0.1, 0.1 if k % 2 == 0 else 0.22, 1.2), (math.cos(ang) * 4.02, math.sin(ang) * 4.02, z), M["trim"]))
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.append(rod("RoofPost", (sx * 3.0, sy * 3.0, 13.3), (sx * 3.0, sy * 3.0, 16.0), 0.18, M["trim"], verts=8))
    p.append(box("RoofBeam", (6.4, 6.4, 0.3), (0, 0, 16.0), M["trim"]))
    A.curved_roof(p, M, 8.8, 8.8, 16.1, 1.9, rx=0.0, ry=0.0, lift=0.4, name="Roof", ridge=False)
    join("FortTower", p); export("FortTower.fbx")


def make_fort_gate():
    """관문: 16x5x11 성문 건물, 6x7.5 큰 나무 문(쇠 띠·징), 위에 창살 창, 흉벽"""
    reset(); M = pal(); p = []
    p.append(box("Left", (5.0, 5.0, 11.0), (-5.5, 0, 5.5), M["dstone"]))
    p.append(box("Right", (5.0, 5.0, 11.0), (5.5, 0, 5.5), M["dstone"]))
    p.append(box("Over", (6.0, 5.0, 3.5), (0, 0, 9.25), M["dstone"]))
    p.append(box("Lintel", (7.2, 0.6, 0.6), (0, -2.55, 7.7), M["trim"]))
    for sx in (-1, 1):
        p.append(box("Jamb", (0.6, 0.6, 7.6), (sx * 3.3, -2.55, 3.8), M["trim"]))
        p.append(box("DoorLeaf", (2.98, 0.3, 7.45), (sx * 1.5, -2.2, 3.73), M["plank"]))
        for z in (1.2, 3.7, 6.2):
            p.append(box("IronBand", (2.9, 0.08, 0.22), (sx * 1.5, -2.38, z), M["iron"]))
            for k in range(6):
                p.append(box("Stud", (0.12, 0.08, 0.12), (sx * (0.3 + k * 0.48), -2.43, z + 0.3), M["iron"]))
        p.append(cyl("Ring", 0.25, 0.06, (sx * 0.45, -2.42, 3.6), M["iron"], verts=10, rot=(math.radians(90), 0, 0)))
    p.append(box("GrilleBack", (3.0, 0.1, 1.2), (0, -2.45, 9.4), M["trim"]))
    for k in range(9):
        p.append(box("Grille", (0.08, 0.1, 1.2), (-1.4 + k * 0.35, -2.52, 9.4), M["iron"]))
    p.append(box("Cornice", (16.4, 5.4, 0.3), (0, 0, 11.0), M["stone"]))
    crenels(p, M, 16.0, 11.15, -2.4, mat=M["dstone"], every=2.0)
    crenels(p, M, 16.0, 11.15, 2.4, mat=M["dstone"], every=2.0)
    join("FortGate", p); export("FortGate.fbx")


def make_plank_bridge():
    """튼튼한 널다리 5x16: 가로 널빤지, 난간, 아래 버팀 다리(10m 아래까지)"""
    reset(); M = pal(); p = []
    L = 16.0
    n = int(L / 0.34)
    for k in range(n):
        y = -L / 2 + 0.17 + k * 0.34
        p.append(box("Plank", (5.0, 0.3, 0.1), (0, y, -0.05), M["plank"]))
    for sx in (-1, 1):
        p.append(beam("Stringer", (sx * 2.1, -L / 2, -0.25), (sx * 2.1, L / 2, -0.25), 0.3, 0.3, M["trim"]))
        railing(p, M, (sx * 2.42, -L / 2, 0), (sx * 2.42, L / 2, 0), 0.0, 1.1, M["trim"], post_every=2.0)
    for y in (-5.0, 0.0, 5.0):
        for sx in (-1, 1):
            p.append(rod("Leg", (sx * 2.1, y, -0.3), (sx * 2.6, y, -11.0), 0.2, M["trim"], verts=7))
        p.append(beam("Cross", (-2.2, y, -2.0), (2.5, y, -8.0), 0.14, 0.16, M["wood"]))
        p.append(beam("Cross", (2.2, y, -2.0), (-2.5, y, -8.0), 0.14, 0.16, M["wood"]))
        p.append(beam("Tie", (-2.3, y, -0.6), (2.3, y, -0.6), 0.2, 0.2, M["trim"]))
    join("PlankBridge", p); export("PlankBridge.fbx")


def make_scaffold():
    """나무 비계 4.4x3.4, 높이 7 마루 + 사다리"""
    reset(); M = pal(); p = []
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.append(rod("Post", (sx * 2.0, sy * 1.5, 0), (sx * 2.0, sy * 1.5, 7.9), 0.11, M["trim"], verts=6))
    for z in (2.5, 5.0, 7.0):
        A.frame_ring(p, M, 4.0, 3.0, z, (0.12, 0.14), M["wood"], name="Ledger")
    for sx in (-1, 1):
        p.append(beam("Brace", (sx * 2.0, -1.5, 0.3), (sx * 2.0, 1.5, 4.8), 0.1, 0.1, M["wood"]))
        p.append(beam("Brace", (sx * 2.0, 1.5, 0.3), (sx * 2.0, -1.5, 4.8), 0.1, 0.1, M["wood"]))
    for k in range(13):
        p.append(box("Deck", (4.4, 0.24, 0.07), (0, -1.6 + k * 0.27, 7.08), M["plank"]))
    railing(p, M, (-2.0, -1.5, 0), (2.0, -1.5, 0), 7.1, 0.9, M["trim"], post_every=2.0)
    for k in range(15):
        p.append(rod("Rung", (-0.3, -1.75, 0.4 + k * 0.45), (0.3, -1.75, 0.4 + k * 0.45), 0.03, M["wood"], verts=4))
    for sx in (-1, 1):
        p.append(rod("LadderRail", (sx * 0.32, -1.75, 0), (sx * 0.32, -1.75, 7.3), 0.04, M["trim"], verts=5))
    join("Scaffold", p); export("Scaffold.fbx")


def make_pine_cliff():
    """벼랑 소나무 (분재처럼 휜 줄기 + 납작한 솔잎 덩이)"""
    reset(); M = pal(); p = []
    pts = [(0, 0, 0), (0.3, 0, 1.2), (1.0, 0.1, 2.1), (1.4, -0.1, 3.0), (1.0, 0, 3.7)]
    for a, b in zip(pts[:-1], pts[1:]):
        p.append(rod("Trunk", a, b, 0.2, M["bark"], verts=6))
    for (x, y, z), s in (((1.9, 0.1, 2.4), 1.3), ((0.6, 0.0, 3.9), 1.5), ((-0.4, 0.2, 3.0), 1.1)):
        p.append(rod("Branch", (1.0, 0, 3.0), (x, y, z), 0.08, M["bark"], verts=5))
        p.append(ico("Needles", 1.0, (x, y, z + 0.15), M["needle"], scale=(s, s * 0.8, 0.38), sub=1))
    join("PineCliff", p); export("PineCliff.fbx")


# ================================================================ 5단계: 쇠사슬 잔도
def make_mesa():
    """돌기둥 섬: 꼭대기는 평평(높이 0), 아래로 45m 내려가며 조금 좁아짐. 반지름 1 기준 → Unity에서 키운다 (x·z 같은 배율, y는 1)"""
    reset(); M = pal()
    o = rockmass("Mesa", 10.0, 10.0, 0.0, 77, z0=-45.0, nseg=22, nring=14, amp=0.22, taper=1.0, widen=0.25, flat_top_z=0.0, M=M)
    join("Mesa", [o]); export("Mesa.fbx")


def make_chain():
    """쇠사슬 20m (X축, -10~10): 고리가 엇갈려 이어진다"""
    reset(); M = pal(); p = []
    n = 54
    for k in range(n):
        x = -10 + 20 * (k + 0.5) / n
        bpy.ops.mesh.primitive_torus_add(major_radius=0.17, minor_radius=0.045, major_segments=8, minor_segments=4,
                                         location=(x, 0, 0), rotation=(math.radians(90) if k % 2 else 0, 0, 0))
        o = bpy.context.active_object
        o.scale = (1.55, 1, 1) if k % 2 == 0 else (1.55, 1, 1)
        p.append(A._finish(o, "Link", M["iron"]))
    join("Chain", p); export("Chain.fbx")


def make_peak():
    """먼 봉우리 (배경): 높이 60, 밑 반지름 18. 뾰족한 덩어리 셋"""
    reset(); M = pal()
    parts = [rockmass("Peak", 18.0, 15.0, 60.0, 101, z0=-5.0, nseg=16, nring=12, amp=0.3, taper=0.06, M=M)]
    parts.append(rockmass("PeakB", 11.0, 10.0, 38.0, 102, z0=-5.0, nseg=14, nring=10, amp=0.3, taper=0.08, M=M))
    shift([parts[-1]], (12.0, 4.0, 0))
    parts.append(rockmass("PeakC", 9.0, 9.0, 30.0, 103, z0=-5.0, nseg=14, nring=10, amp=0.3, taper=0.1, M=M))
    shift([parts[-1]], (-11.0, -3.0, 0))
    join("Peak", parts); export("Peak.fbx")


# ================================================================ 6단계: 천마 본전
def make_paifang():
    """패루(문루) 너비 12: 붉은 기둥 넷, 가운데 칸이 높다, 기와지붕 셋"""
    reset(); M = pal(); p = []
    xs = (-5.0, -1.8, 1.8, 5.0)
    for x in xs:
        tall = abs(x) < 2
        top = 7.4 if tall else 6.0
        p.append(box("PlinthStone", (1.0, 1.0, 0.7), (x, 0, 0.35), M["dstone"]))
        p.append(rod("Pillar", (x, 0, 0.7), (x, 0, top), 0.28, M["lacquer"], verts=10))
        p.append(box("PillarGuard", (0.3, 1.6, 1.6), (x, 0, 1.4), M["dstone"]))
    p.append(box("BeamMid", (4.2, 0.45, 0.6), (0, 0, 6.6), M["paint_g"]))
    p.append(box("BeamMid2", (4.2, 0.4, 0.35), (0, 0, 7.15), M["paint_b"]))
    p.append(box("Plaque", (2.0, 0.18, 0.9), (0, -0.3, 5.75), M["trim"]))
    p.append(box("PlaqueBorder", (2.2, 0.12, 1.08), (0, -0.25, 5.75), M["gold"]))
    for sx in (-1, 1):
        p.append(box("BeamSide", (3.6, 0.4, 0.5), (sx * 3.4, 0, 5.3), M["paint_g"]))
        p.append(box("BeamSide2", (3.6, 0.36, 0.3), (sx * 3.4, 0, 5.8), M["paint_b"]))
    A.curved_roof(p, M, 5.6, 2.8, 7.35, 1.2, rx=1.9, lift=0.45, name="RoofMid")
    for sx in (-1, 1):
        side = capture(p, lambda q: A.curved_roof(q, M, 4.6, 2.5, 6.0, 1.0, rx=1.5, lift=0.4, name="RoofSide"))
        shift(side, (sx * 3.4, 0, 0))
    join("Paifang", p); export("Paifang.fbx")


def make_statue():
    """수문 마상: 받침 2.2각 x 1.2, 위에 뿔 달린 갑옷 무인이 언월도를 짚고 선다 (꼭대기 약 5m)"""
    reset(); M = pal(); p = []
    m = M["dstone"]
    p.append(box("Pedestal", (2.2, 2.2, 1.1), (0, 0, 0.55), m))
    p.append(box("PedestalCap", (2.4, 2.4, 0.16), (0, 0, 1.18), M["stone"]))
    for sx in (-1, 1):
        p.append(frustum("Leg", 0.4, 0.45, 0.5, 0.5, 1.26, 2.5, m)); shift([p[-1]], (sx * 0.32, 0, 0))
        p.append(box("Boot", (0.5, 0.7, 0.3), (sx * 0.32, -0.1, 1.4), m))
    p.append(cone("Skirt", 0.82, 0.58, 0.8, (0, 0, 2.55), m, verts=8))
    p.append(frustum("Torso", 1.0, 0.65, 1.25, 0.75, 2.9, 3.85, m))
    for sx in (-1, 1):
        p.append(ico("Pauldron", 0.42, (sx * 0.78, 0, 3.75), m, scale=(1.1, 1, 0.8), sub=1))
        p.append(rod("Arm", (sx * 0.8, 0, 3.6), (sx * 0.85, -0.35, 2.8), 0.17, m))
    p.append(rod("Forearm", (0.85, -0.35, 2.8), (0.9, -0.45, 3.2), 0.15, m))
    p.append(box("Head", (0.5, 0.5, 0.55), (0, 0, 4.15), m))
    p.append(box("Jaw", (0.42, 0.2, 0.22), (0, -0.25, 3.98), m))
    for sx in (-1, 1):
        p.append(rod("Horn", (sx * 0.22, 0, 4.35), (sx * 0.55, 0.1, 4.95), 0.08, m, verts=6))
        p.append(rod("HornTip", (sx * 0.55, 0.1, 4.95), (sx * 0.5, 0.25, 5.25), 0.05, m, verts=5))
    p.append(rod("Halberd", (0.95, -0.5, 1.26), (0.95, -0.5, 5.3), 0.06, m, verts=6))
    p.append(box("HalberdBlade", (0.08, 0.6, 1.0), (0.95, -0.72, 5.0), M["iron"]))
    join("Statue", p); export("Statue.fbx")


def make_balustrade():
    """돌 난간 4m: 기둥 셋 + 위·아래 난간대 + 동자"""
    reset(); M = pal(); p = []
    m = M["dstone"]
    for x in (-2.0, 0.0, 2.0):
        p.append(box("Post", (0.3, 0.3, 1.15), (x, 0, 0.575), m))
        p.append(box("PostCap", (0.36, 0.36, 0.14), (x, 0, 1.22), M["stone"]))
    p.append(box("Base", (4.0, 0.3, 0.16), (0, 0, 0.08), m))
    p.append(box("TopRail", (4.0, 0.26, 0.14), (0, 0, 1.0), M["stone"]))
    for k in range(12):
        x = -1.83 + k * 0.333
        if abs(x) < 0.2:
            continue
        p.append(cyl("Baluster", 0.07, 0.8, (x, 0, 0.56), m, verts=6))
    join("Balustrade", p); export("Balustrade.fbx")


_ONLY = [x.strip().lower() for x in os.environ.get("STAGE_ONLY", "").split(",") if x.strip()]
for _fn in (make_inn, make_village_props, lambda: make_rope_bridge(12.0), lambda: make_rope_bridge(20.0), make_watchtower,
            make_palisade_props, make_cliffs, make_lodge, make_hut, make_stone_tower, make_fire_props, make_fort_wall,
            make_fort_tower, make_fort_gate, make_plank_bridge, make_scaffold, make_pine_cliff, make_mesa, make_chain,
            make_peak, make_paifang, make_statue, make_balustrade):
    nm = getattr(_fn, "__name__", "")[5:]
    if not _ONLY or nm in _ONLY or (nm == "" and "bridge" in _ONLY):
        _fn()
print("[stage_assets] done")
