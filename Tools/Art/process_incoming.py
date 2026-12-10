# Art/Incoming 의 나노바나나 이미지를 게임용으로 다듬어 Assets/Resources/Art 에 넣는다.
# 실행: python Tools/Art/process_incoming.py
# - 문장(Sect_*): 크로마 배경(#00FF00 초록 / #FF00FF 자홍)을 빼서 투명하게, 가장자리 색 번짐 제거,
#   제미나이 반짝이 표시처럼 본 그림과 떨어진 조각은 지우고, 원에 맞게 잘라 512px로.
# - 타이틀(Title_KeyArt): 오른쪽 아래 반짝이 표시를 주변 색으로 메우고 1920x1080으로.
# - 무공 아이콘(Icon_Skill_*): 반짝이를 지우고 바깥 여백·붓 테두리를 잘라 256px 정사각형으로.
import os
import numpy as np
from PIL import Image
from scipy import ndimage

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "Art", "Incoming")
DST = os.path.join(ROOT, "Assets", "Resources", "Art")
os.makedirs(DST, exist_ok=True)


def key_out(path, out, size=512):
    im = np.asarray(Image.open(path).convert("RGB")).astype(np.float32)
    r, g, b = im[..., 0], im[..., 1], im[..., 2]
    corner = im[4, 4]
    magenta = corner[0] > 200 and corner[2] > 200 and corner[1] < 80
    # 배경색다움: 초록이면 g-max(r,b), 자홍이면 min(r,b)-g
    s = (np.minimum(r, b) - g) if magenta else (g - np.maximum(r, b))
    alpha = 1.0 - np.clip((s - 40.0) / (140.0 - 40.0), 0.0, 1.0)
    # 본 그림(가장 큰 덩어리)만 남긴다: 반짝이 표시 등 떨어진 조각 제거
    lab, n = ndimage.label(alpha > 0.5)
    if n > 1:
        sizes = ndimage.sum(np.ones_like(alpha), lab, range(1, n + 1))
        keep = lab == (1 + int(np.argmax(sizes)))
        keep = ndimage.binary_fill_holes(keep)
        keep = ndimage.binary_dilation(keep, iterations=3)
        alpha = np.where(keep, alpha, 0.0)
    # 가장자리 색 번짐 제거: 배경색 성분을 나머지 채널 수준으로 누른다
    edge = alpha < 0.999
    if magenta:
        spill = np.where(edge, np.clip(np.minimum(r, b) - g, 0, None), 0)
        r, b = r - spill, b - spill
    else:
        g = np.where(edge, np.minimum(g, np.maximum(r, b)), g)
    rgba = np.dstack([r, g, b, alpha * 255.0]).clip(0, 255).astype(np.uint8)
    img = Image.fromarray(rgba, "RGBA")
    ys, xs = np.nonzero(alpha > 0.05)
    x0, x1, y0, y1 = xs.min(), xs.max(), ys.min(), ys.max()
    side = max(x1 - x0, y1 - y0) + 8
    cx, cy = (x0 + x1) // 2, (y0 + y1) // 2
    img = img.crop((cx - side // 2, cy - side // 2, cx - side // 2 + side, cy - side // 2 + side))
    img = img.resize((size, size), Image.LANCZOS)
    img.save(out)
    print("emblem", os.path.basename(out), "magenta" if magenta else "green", "pieces", n)


def remove_sparkle(img):
    """제미나이가 오른쪽 아래(가장자리에서 약 121px)에 찍는 반짝이 표시를 주변 색으로 메운다."""
    a = np.asarray(img).astype(np.float32)
    h, w = a.shape[:2]
    cx, cy, R = w - 121, h - 121, 56
    x0, y0 = cx - R, cy - R
    box = a[y0:y0 + 2 * R, x0:x0 + 2 * R]
    bg = np.stack([ndimage.median_filter(box[..., c], size=71) for c in range(3)], -1)
    excess = (box - bg).mean(-1)
    yy, xx = np.mgrid[0:2 * R, 0:2 * R]
    near = (xx - R) ** 2 + (yy - R) ** 2 < (R - 6) ** 2
    mask = ndimage.binary_dilation((np.abs(excess) > 8) & near, iterations=4)
    soft = ndimage.gaussian_filter(mask.astype(np.float32), 1.5)[..., None]
    a[y0:y0 + 2 * R, x0:x0 + 2 * R] = box * (1 - soft) + bg * soft
    return Image.fromarray(a.clip(0, 255).astype(np.uint8))


def key_art(path, out):
    img = remove_sparkle(Image.open(path).convert("RGB"))
    img = img.resize((1920, 1080), Image.LANCZOS)
    img.save(out)
    print("keyart", os.path.basename(out))


def icon(path, out, size=256):
    """무공 아이콘: 반짝이 표시를 지우고, 바깥의 흰 여백·거친 붓 테두리를 잘라 어두운 정사각형만 남긴다."""
    img = remove_sparkle(Image.open(path).convert("RGB"))
    a = np.asarray(img).astype(np.float32)
    lum = a.mean(-1)
    dark = lum < 150
    h, w = dark.shape
    rf, cf = dark.mean(1), dark.mean(0)
    rows = np.nonzero(rf > 0.5 * rf.max())[0]
    cols = np.nonzero(cf > 0.5 * cf.max())[0]
    if len(rows) and len(cols) and (rows[-1] - rows[0]) > h * 0.3:
        y0, y1, x0, x1 = rows[0], rows[-1], cols[0], cols[-1]
    else:
        y0, y1, x0, x1 = 0, h - 1, 0, w - 1
    # 거친 붓 테두리가 남지 않게 안쪽으로 4% 들여 자르고 정사각형으로
    side = min(x1 - x0, y1 - y0)
    inset = int(side * 0.04)
    cx, cy = (x0 + x1) // 2, (y0 + y1) // 2
    half = side // 2 - inset
    img = img.crop((cx - half, cy - half, cx + half, cy + half)).resize((size, size), Image.LANCZOS)
    img.save(out)
    print("icon", os.path.basename(out), (x0, y0, x1, y1))


import glob
for p in sorted(glob.glob(os.path.join(SRC, "Icon_Skill_*.png"))):
    icon(p, os.path.join(DST, os.path.basename(p)))

for name in ("Sect_Hwasan", "Sect_Jongnam", "Sect_Mudang"):
    p = os.path.join(SRC, name + ".png")
    if os.path.exists(p):
        key_out(p, os.path.join(DST, name + ".png"))
p = os.path.join(SRC, "Title_KeyArt.png")
if os.path.exists(p):
    key_art(p, os.path.join(DST, "Title_KeyArt.png"))
