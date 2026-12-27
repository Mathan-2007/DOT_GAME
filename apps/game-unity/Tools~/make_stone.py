"""Tileable dark slate-stone texture for the UI (Assets/Resources/UI/stone.png).
Random-phase noise built in frequency space is periodic, so the tile repeats with no seam.
Run: python3 Tools~/make_stone.py  (needs numpy + opencv-python)"""
import numpy as np, cv2, os
N = 512
rng = np.random.default_rng(7)
fy = np.fft.fftfreq(N)[:, None]; fx = np.fft.fftfreq(N)[None, :]
f = np.sqrt(fx * fx + fy * fy); f[0, 0] = 1
def layer(power):
    spec = (rng.normal(size=(N, N)) + 1j * rng.normal(size=(N, N))) / f ** power
    spec[0, 0] = 0
    n = np.real(np.fft.ifft2(spec)); n -= n.mean(); return n / n.std()
n = 0.75 * layer(1.15) + 0.35 * layer(0.6)          # mottled slab + fine grit
n = np.tanh(n * 0.8)
base = np.array([0x27, 0x1E, 0x17], float)          # BGR of #171E27 (brand slate, dark)
img = base[None, None, :] + n[..., None] * np.array([9, 10, 11], float)
out = os.path.join(os.path.dirname(__file__), "..", "Assets", "Resources", "UI", "stone.png")
cv2.imwrite(os.path.abspath(out), np.clip(img, 0, 255).astype(np.uint8))
print("wrote", os.path.abspath(out))
