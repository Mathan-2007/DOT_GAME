"""Cut the Dot Board wrap out of the shop banner and make the app's logo images.

    python make_logo.py            (needs numpy + opencv-python-headless)

Reads  Tools~/banner_source.png (the shop banner photo) and Assets/Resources/UI/stone.png.
Writes Assets/Resources/UI/logo_wrap.png   wrap with a transparent background (game UI)
       Assets/Art/AppIcon.png              1024 px app icon: wrap on stone
       ../admin/public/logo-wrap.png, favicon.png, banner.jpg, stone.png   (admin panel)
"""
import os
import cv2
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
GAME = os.path.dirname(HERE)
ADMIN = os.path.join(GAME, '..', 'admin', 'public')

src = cv2.imread(os.path.join(HERE, 'banner_source.png'))
stone = cv2.imread(os.path.join(GAME, 'Assets', 'Resources', 'UI', 'stone.png'))

# the board without the black bars around the photo
g = cv2.cvtColor(src, cv2.COLOR_BGR2GRAY)
rows = np.where(g.mean(1) > 12)[0]
cols = np.where(g.mean(0) > 12)[0]
board = src[rows[0] + 3: rows[-1] - 2, cols[0] + 3: cols[-1] - 2]

# the wrap: gold lines and orange dot have colour, the stone does not
left = board[:, : int(board.shape[1] * 0.27)].astype(np.float32)
chroma = left.max(2) - left.min(2)
alpha = np.maximum(np.clip((chroma - 28) / 40, 0, 1), np.clip((left.mean(2) - 150) / 60, 0, 1))
alpha = cv2.GaussianBlur(alpha, (3, 3), 0)
ys, xs = np.where(alpha > 0.5)
x0, x1, y0, y1 = xs.min() - 6, xs.max() + 6, ys.min() - 6, ys.max() + 6
wrap = np.dstack([left[y0:y1, x0:x1].astype(np.uint8), (alpha[y0:y1, x0:x1] * 255).astype(np.uint8)])


def fit_height(img, h):
    return cv2.resize(img, (int(img.shape[1] * h / img.shape[0]), h), interpolation=cv2.INTER_AREA)


def paste(bg, img, cx, cy, h):
    im = fit_height(img, h)
    ih, iw = im.shape[:2]
    x, y = cx - iw // 2, cy - ih // 2
    a = im[:, :, 3:4] / 255.0
    roi = bg[y:y + ih, x:x + iw].astype(np.float32)
    bg[y:y + ih, x:x + iw] = (im[:, :, :3] * a + roi * (1 - a)).astype(np.uint8)
    return bg


ui = fit_height(wrap, 600)
cv2.imwrite(os.path.join(GAME, 'Assets', 'Resources', 'UI', 'logo_wrap.png'), ui)
icon = paste(np.tile(stone, (2, 2, 1))[:1024, :1024].copy(), wrap, 512, 520, 640)  # inside the adaptive-icon safe zone
os.makedirs(os.path.join(GAME, 'Assets', 'Art'), exist_ok=True)
cv2.imwrite(os.path.join(GAME, 'Assets', 'Art', 'AppIcon.png'), icon)
if os.path.isdir(ADMIN):
    cv2.imwrite(os.path.join(ADMIN, 'logo-wrap.png'), ui)
    cv2.imwrite(os.path.join(ADMIN, 'favicon.png'), cv2.resize(icon, (192, 192), interpolation=cv2.INTER_AREA))
    cv2.imwrite(os.path.join(ADMIN, 'banner.jpg'), board[:, :1478], [cv2.IMWRITE_JPEG_QUALITY, 88])  # stops before the printer's mark
    cv2.imwrite(os.path.join(ADMIN, 'stone.png'), stone)
print('logo images written')
