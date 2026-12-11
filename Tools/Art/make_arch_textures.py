# 건물 재질 텍스처 생성 (외부 파일 없이 계산으로 만든다)
# 실행: python Tools/Art/make_arch_textures.py  → Assets/Textures/Arch/*.png
# 모든 텍스처는 이음매 없이 반복된다 (주기 잡음 = 푸리에 공간에서 거른 잡음).
# 한 장이 덮는 실제 크기(m)는 Unity 재질 반복값과 맞춘다 (MovementTestBuilder.ArchMaterial):
#   Plaster 2x2, Stone 2x2, Paving 4x4, Wood 1x2, Lacquer 1x2, RoofTile 1.4x1.2, Paper 1x1, PaintGreen·PaintBlue 1x1
# 이름이 _n 으로 끝나는 것은 노멀 맵 (Unity 가져오기 설정에서 Normal map으로 바꾼다)
import os
import numpy as np
from PIL import Image

OUT = os.path.join(os.path.dirname(__file__), "..", "..", "Assets", "Textures", "Arch")
OUT = os.path.abspath(OUT)
os.makedirs(OUT, exist_ok=True)
rng = np.random.default_rng(11)


def noise(h, w, beta=2.0, seed=None, stretch=1.0):
    """주기 잡음 (0~1). beta가 클수록 큰 얼룩. stretch>1 이면 세로로 길쭉한 무늬 (나뭇결)"""
    r = np.random.default_rng(seed) if seed is not None else rng
    white = r.standard_normal((h, w))
    fy = np.fft.fftfreq(h)[:, None]
    fx = np.fft.fftfreq(w)[None, :]
    f = np.sqrt(fx * fx + (fy * stretch) ** 2)
    f[0, 0] = 1.0
    spec = np.fft.fft2(white) / f ** (beta / 2)
    spec[0, 0] = 0
    n = np.real(np.fft.ifft2(spec))
    n = (n - n.min()) / (n.max() - n.min())
    return n


def save_rgb(name, rgb):
    img = np.clip(rgb * 255, 0, 255).astype(np.uint8)
    Image.fromarray(img, "RGB").save(os.path.join(OUT, name + ".png"))
    print("[arch_tex]", name)


def save_normal(name, height, strength):
    """높이 → 노멀 (주기 경계로 이어지게 roll 사용). Unity 노멀: R=+X(오른쪽), G=+Y(위쪽)"""
    dx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * 0.5 * strength
    dy = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) * 0.5 * strength
    # 이미지 행은 아래로 갈수록 커지지만 텍스처 v는 위로 커진다 → dy 부호 반대
    nx, ny, nz = -dx, dy, np.ones_like(height)
    l = np.sqrt(nx * nx + ny * ny + nz * nz)
    rgb = np.stack([nx / l, ny / l, nz / l], -1) * 0.5 + 0.5
    save_rgb(name, rgb)


def tint(gray, c0, c1):
    g = gray[..., None]
    return np.array(c0)[None, None, :] * (1 - g) + np.array(c1)[None, None, :] * g


# ---------------------------------------------------------------- 회벽 (2m)
def plaster():
    S = 512
    big = noise(S, S, 3.2)
    mid = noise(S, S, 2.0)
    fine = noise(S, S, 0.6)
    g = 0.55 * big + 0.3 * mid + 0.15 * fine
    rgb = tint(g, (0.80, 0.76, 0.68), (0.95, 0.92, 0.85))
    # 물때 얼룩: 아래로 흐른 듯 세로로 길쭉한 잡음
    streak = noise(S, S // 8, 2.4)
    streak = np.repeat(streak, 8, axis=1)
    streak = np.clip((streak - 0.6) * 2.5, 0, 1)
    rgb *= (1 - 0.10 * streak)[..., None]
    save_rgb("Plaster", rgb)
    save_normal("Plaster_n", 0.6 * mid + 0.4 * fine, 6.0)


# ---------------------------------------------------------------- 나무 결 (1m 폭 x 2m 길이, 결은 세로)
def wood(name, c0, c1, ring_count=26, lacquer=False):
    W, H = 256, 512
    y = np.linspace(0, 1, H, endpoint=False)[:, None]
    x = np.linspace(0, 1, W, endpoint=False)[None, :]
    warp = noise(H, W, 3.0, stretch=10.0) * 0.12 + noise(H, W, 1.8, stretch=6.0) * 0.02
    rings = np.sin((x + warp) * ring_count * 2 * np.pi)
    rings = (rings * 0.5 + 0.5) ** 2.2
    fibers = noise(H, W, 1.0, stretch=12.0)
    g = 0.65 * rings + 0.35 * fibers
    if lacquer:
        # 옻칠: 결은 아주 희미하고, 손 닿은 곳은 닳아 바탕 나무색이 비친다
        wear = np.clip((noise(H, W, 2.6) - 0.68) * 4, 0, 1)
        base = tint(0.15 * g + 0.85 * noise(H, W, 2.0), c0, c1)
        under = tint(g, (0.25, 0.14, 0.08), (0.40, 0.26, 0.15))
        rgb = base * (1 - wear[..., None] * 0.6) + under * (wear[..., None] * 0.6)
        save_rgb(name, rgb)
        save_normal(name + "_n", 0.3 * g + 0.7 * wear, 2.0)
    else:
        rgb = tint(g, c0, c1)
        save_rgb(name, rgb)
        save_normal(name + "_n", g, 3.0)


# ---------------------------------------------------------------- 마름돌 쌓기 · 바닥 박석
def ashlar(name, S, meters, row_h, length, base, mortar_c, mortar=5, bevel=7.0, strength=9.0, seed=3, var=(0.88, 1.10), stain=0.12):
    """단마다 높이가 같은 돌을 엇갈려 쌓은 무늬. row_h·length = (최소, 최대) m. 이음매 없이 반복"""
    px = S / meters
    h = np.zeros((S, S))
    col = np.zeros((S, S, 3))
    base_n = noise(S, S, 1.4)
    blot = noise(S, S, 2.8)
    r = np.random.default_rng(seed)
    # 단 높이들 (합이 정확히 한 장 높이)
    ys = [0]
    while True:
        H = int(r.uniform(*row_h) * px)
        if ys[-1] + H >= S - int(row_h[0] * px * 0.7):
            ys.append(S)
            break
        ys.append(ys[-1] + H)
    for y0, y1 in zip(ys[:-1], ys[1:]):
        xs = [0]
        while True:
            L = int(r.uniform(*length) * px)
            if xs[-1] + L >= S - int(length[0] * px * 0.7):
                xs.append(S)
                break
            xs.append(xs[-1] + L)
        shift = int(r.uniform(0, S))
        for a, b in zip(xs[:-1], xs[1:]):
            t = r.uniform(*var)
            warm = r.uniform(-0.03, 0.03)
            cols_idx = (np.arange(a, b) + shift) % S
            dxs = np.minimum(np.arange(a, b) - a, b - 1 - np.arange(a, b))
            for yy in range(y0, y1):
                dy = min(yy - y0, y1 - 1 - yy)
                d = np.minimum(dxs, dy)
                bv = np.clip((d - mortar) / bevel, 0, 1)
                inside = d >= mortar
                h[yy, cols_idx] = np.where(inside, 0.55 + 0.45 * bv, 0.0)
                c = np.array([base[0] + warm, base[1], base[2] - warm]) * t
                col[yy, cols_idx] = np.where(inside[:, None], c[None, :], np.array(mortar_c)[None, :])
    g = 0.7 + 0.3 * base_n
    rgb = col * g[..., None] * (1 - stain + 2 * stain * blot)[..., None]
    save_rgb(name, rgb)
    save_normal(name + "_n", h + 0.15 * base_n, strength)


def stone():
    # 벽·기단 마름돌: 2m 한 장, 단 높이 0.4m, 돌 길이 0.5~1.0m
    ashlar("Stone", 512, 2.0, (0.4, 0.4), (0.5, 1.0), (0.56, 0.54, 0.50), (0.36, 0.34, 0.31))


def paving():
    # 마당 박석: 4m 한 장, 넓적한 화강암 판석 (폭 0.5~0.9m, 길이 0.7~1.5m), 이음매는 가늘고 얼룩·때가 많다
    ashlar("Paving", 1024, 4.0, (0.5, 0.9), (0.7, 1.5), (0.52, 0.51, 0.48), (0.30, 0.29, 0.27),
           mortar=3, bevel=10.0, strength=5.0, seed=21, var=(0.82, 1.12), stain=0.2)


# ---------------------------------------------------------------- 기와 (가로 1.4m = 기와골 4줄, 세로 1.2m = 4단)
def roof_tile():
    W, H = 512, 440
    u = np.linspace(0, 4, W, endpoint=False)[None, :]   # 기와골 번호
    v = np.linspace(0, 4, H, endpoint=False)[:, None]   # 단 번호 (위로)
    fu = u % 1.0
    fv = v % 1.0
    # 수키와(볼록) 줄은 밝게, 암키와 골은 어둡게 (지붕 모델의 골 굴곡과 같은 자리: 골 = 정수 위치)
    ridge = np.abs(np.sin(np.pi * u)) ** 0.7
    # 한 장의 아래 끝(겹치는 곳)은 그늘
    overlap = np.clip(1 - fv / 0.12, 0, 1) ** 1.5
    r = np.random.default_rng(5)
    cell = r.uniform(0.85, 1.12, (4, 4))
    ci = np.floor(u).astype(int) % 4
    cj = np.floor(v).astype(int) % 4
    var = cell[cj * np.ones_like(ci), ci * np.ones_like(cj)]
    n = noise(H, W, 1.6)
    moss = np.clip((noise(H, W, 3.0) - 0.62) * 3, 0, 1) * (1 - ridge) * 0.6
    g = (0.55 + 0.45 * ridge) * (1 - 0.45 * overlap) * var * (0.9 + 0.2 * n)
    rgb = tint(np.clip(g, 0, 1), (0.10, 0.11, 0.13), (0.36, 0.38, 0.42))
    rgb = rgb * (1 - moss[..., None]) + np.array([0.25, 0.30, 0.20])[None, None, :] * moss[..., None]
    save_rgb("RoofTile", rgb)
    height = ridge * 0.6 + (1 - overlap) * 0.4 + 0.1 * n
    save_normal("RoofTile_n", height, 8.0)


# ---------------------------------------------------------------- 창호지 (1m)
def paper():
    S = 256
    g = 0.7 * noise(S, S, 0.8) + 0.3 * noise(S, S, 2.2)
    rgb = tint(g, (0.86, 0.80, 0.66), (0.97, 0.93, 0.82))
    save_rgb("Paper", rgb)


# ---------------------------------------------------------------- 단청 (1m). 부재의 긴 방향 = 텍스처 세로(v)
def paint(name, base, accent):
    """바탕색 + 1m마다 머리초 띠 (흰 선 · 주홍 · 노랑 · 흰 선)"""
    S = 256
    g = 0.6 * noise(S, S, 2.4) + 0.4 * noise(S, S, 0.8)
    rgb = tint(g, tuple(c * 0.86 for c in base), tuple(min(1, c * 1.08) for c in base))
    v = np.linspace(0, 1, S, endpoint=False)[:, None] * np.ones((1, S))
    bands = [(0.40, 0.42, (0.92, 0.90, 0.84)), (0.42, 0.47, accent), (0.47, 0.53, (0.86, 0.66, 0.22)),
             (0.53, 0.58, accent), (0.58, 0.60, (0.92, 0.90, 0.84))]
    for a, b, c in bands:
        m = (v >= a) & (v < b)
        rgb[m] = np.array(c) * (0.9 + 0.1 * g[m])[:, None]
    save_rgb(name, rgb)


plaster()
wood("Wood", (0.40, 0.27, 0.16), (0.62, 0.46, 0.30))
wood("Lacquer", (0.42, 0.08, 0.05), (0.58, 0.13, 0.08), lacquer=True)
stone()
paving()
roof_tile()
paper()
paint("PaintGreen", (0.20, 0.46, 0.40), (0.72, 0.20, 0.12))
paint("PaintBlue", (0.17, 0.30, 0.50), (0.72, 0.20, 0.12))
print("[arch_tex] done ->", OUT)
