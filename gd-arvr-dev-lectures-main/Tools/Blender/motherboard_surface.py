"""Generate repeatable PCB print, metal/smoothness and normal maps with Pillow and NumPy."""
from pathlib import Path
import random
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

OUT = Path(__file__).resolve().parents[2] / "Assets/Textures/PCBuilder/Motherboard"
OUT.mkdir(parents=True, exist_ok=True)
S = 2048
random.seed(19)
albedo = Image.new("RGB", (S, S), (24, 34, 32))
metal = Image.new("RGBA", (S, S), (10, 0, 0, 75))
height = Image.new("L", (S, S), 128)
a, m, h = ImageDraw.Draw(albedo), ImageDraw.Draw(metal), ImageDraw.Draw(height)

def pt(x, z):
    return int((x + 0.1) / 0.2 * S), int((0.15 - z) / 0.3 * S)

def label(x, z, text, size=14, colour=(184, 197, 187)):
    a.text(pt(x, z), text, font=ImageFont.truetype("C:/Windows/Fonts/consola.ttf", size), fill=colour)

# Paired signal routes, 45-degree bends and plated vias.
for region in range(8):
    origin_x = -0.084 + (region % 4) * 0.044
    origin_z = -0.132 + (region // 4) * 0.16
    for i in range(14):
        x, z = origin_x + i * 0.0012, origin_z + random.uniform(0, 0.025)
        end_x = max(-0.096, min(0.096, x + random.choice((-1, 1)) * random.uniform(0.01, 0.035)))
        end_z = min(0.142, z + random.uniform(0.04, 0.095))
        points = [pt(x, z), pt(end_x, z + abs(end_x-x)), pt(end_x, end_z)]
        a.line(points, fill=random.choice(((37, 54, 44), (44, 65, 52), (31, 48, 40))), width=2)
        m.line(points, fill=(65, 0, 0, 108), width=2)
        h.line(points, fill=137, width=2)
        px, py = points[-1]
        a.ellipse((px-3, py-3, px+3, py+3), fill=(128, 117, 73), outline=(56, 66, 49))
        m.ellipse((px-3, py-3, px+3, py+3), fill=(190, 0, 0, 155))
        a.ellipse((px-1, py-1, px+1, py+1), fill=(15, 22, 20))

a.rounded_rectangle((18, 18, S-19, S-19), radius=25, outline=(77, 95, 79), width=3)
for x in (-0.088, 0.088):
    for z in (-0.138, 0.138):
        px, py = pt(x, z)
        a.ellipse((px-26, py-18, px+26, py+18), fill=(171, 145, 72))
        a.ellipse((px-11, py-8, px+11, py+8), fill=(16, 23, 21))
        m.ellipse((px-26, py-18, px+26, py+18), fill=(230, 0, 0, 185))

label(-0.053, 0.134, "IRONROCK", 40, (209, 218, 210))
label(-0.053, 0.126, "B520M-HD  /  REV 1.2", 18)
label(-0.017, 0.061, "AX4", 21)
label(0.031, 0.145, "DDR4_A1  DDR4_B1", 12)
label(-0.055, -0.018, "PCIEX16", 16)
label(-0.016, 0.026, "M.2  PCIe 3.0 x4", 14)
label(0.076, 0.102, "ATX_PWR", 13)
label(0.076, -0.059, "SATA 6G", 13)
label(-0.08, -0.123, "HD_AUDIO", 12)
label(0.016, -0.141, "USB   F_PANEL   SYS_FAN", 12)
for i in range(90):
    x, z = random.uniform(-0.09, 0.075), random.uniform(-0.13, 0.13)
    px, py = pt(x, z)
    a.rectangle((px, py, px+22, py+11), outline=(96, 116, 98), width=1)
    label(x, z-0.0022, f"{random.choice(('R', 'C', 'U'))}{100+i}", 8, (126, 143, 128))

# Restrained solder-mask grain and shallow trace relief avoid shimmer in VR.
noise = np.random.default_rng(19).integers(-2, 3, (S, S, 1))
pixels = np.clip(np.asarray(albedo).astype(np.int16) + noise, 0, 255).astype(np.uint8)
Image.fromarray(pixels).save(OUT / "PCB Albedo.png")
metal.save(OUT / "PCB Metal.png")
field = np.asarray(height.filter(ImageFilter.GaussianBlur(0.7)), dtype=np.float32) / 255
dy, dx = np.gradient(field)
normal = np.stack((-dx * 0.7, dy * 0.7, np.ones_like(dx)), axis=-1)
normal /= np.linalg.norm(normal, axis=-1, keepdims=True)
Image.fromarray(np.uint8(np.clip((normal * 0.5 + 0.5) * 255, 0, 255))).save(OUT / "PCB Normal.png")
print("Wrote motherboard surface maps to", OUT)
