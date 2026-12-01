from pathlib import Path
from math import sin, cos, pi
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[2] / "Assets/_Game/UI/Overhaul/Resources/UiOverhaul"
ROOT.mkdir(parents=True, exist_ok=True)
SIZE = 256


def save(image, name):
    image.save(ROOT / f"{name}.png")


def line_image(name, strokes, size=SIZE):
    image = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)
    for points, width in strokes:
        draw.line(points, fill=(229, 233, 229, 255), width=width, joint="curve")
        for point in (points[0], points[-1]):
            x, y = point
            draw.ellipse((x - width / 2, y - width / 2, x + width / 2, y + width / 2), fill=(229, 233, 229, 255))
    save(image, name)


def circle(draw, box, width=8, fill=(229, 233, 229, 255)):
    draw.ellipse(box, outline=fill, width=width)


image = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
pixels = image.load()
for y in range(SIZE):
    for x in range(SIZE):
        dx, dy = (x - 127.5) / 127.5, (y - 127.5) / 127.5
        distance = min(1, (dx * dx + dy * dy) ** .5)
        alpha = int(190 * (1 - distance) ** 1.6)
        pixels[x, y] = (3, 15, 18, alpha)
save(image, "SoftShade")

image = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
pixels = image.load()
for y in range(SIZE):
    for x in range(SIZE):
        dx, dy = (x - 127.5) / 127.5, (y - 127.5) / 127.5
        distance = min(1, (dx * dx + dy * dy) ** .5)
        alpha = int(90 * (1 - distance) ** 2)
        pixels[x, y] = (229, 233, 229, alpha)
save(image, "SoftGlow")

image = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
d = ImageDraw.Draw(image)
circle(d, (12, 12, 244, 244), 7)
save(image, "Ring")
image = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
d = ImageDraw.Draw(image)
d.ellipse((5, 5, 251, 251), fill=(229, 233, 229, 255))
save(image, "Disc")

image = Image.new("RGBA", (512, 320), (0, 0, 0, 0))
d = ImageDraw.Draw(image)
d.rounded_rectangle((5, 5, 506, 314), radius=24, outline=(229, 233, 229, 255), width=5)
save(image, "RoundedFrame")
image = Image.new("RGBA", (512, 320), (0, 0, 0, 0))
d = ImageDraw.Draw(image)
d.rounded_rectangle((3, 3, 508, 316), radius=24, fill=(229, 233, 229, 255))
save(image, "RoundedSurface")

image = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
d = ImageDraw.Draw(image)
for radius, alpha in ((116, 210), (79, 100), (40, 85)):
    d.ellipse((128 - radius, 128 - radius, 128 + radius, 128 + radius), outline=(229, 233, 229, alpha), width=3)
d.line((128, 9, 128, 247), fill=(229, 233, 229, 110), width=3)
d.line((9, 128, 247, 128), fill=(229, 233, 229, 110), width=3)
d.polygon(((128, 94), (115, 145), (128, 137), (141, 145)), fill=(229, 233, 229, 240))
for i in range(48):
    a = i * 2 * pi / 48
    r0, r1 = (105, 116) if i % 4 == 0 else (110, 116)
    d.line((128 + sin(a) * r0, 128 - cos(a) * r0, 128 + sin(a) * r1, 128 - cos(a) * r1), fill=(229, 233, 229, 140), width=2)
save(image, "Radar")

line_image("Person", [
    ([(128, 50)], 1),
], 8) if False else None
image = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
d = ImageDraw.Draw(image)
circle(d, (91, 30, 165, 104), 8)
d.arc((47, 101, 209, 245), 190, 350, fill=(229, 233, 229, 255), width=9)
d.line((56, 194, 56, 222, 200, 222, 200, 194), fill=(229, 233, 229, 255), width=8)
save(image, "Person")

image = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
d = ImageDraw.Draw(image)
points = [(128, 217), (45, 130), (35, 96), (43, 59), (71, 40), (103, 43), (128, 69), (153, 43), (185, 40), (213, 59), (221, 96), (211, 130), (128, 217)]
d.line(points, fill=(229, 233, 229, 255), width=9, joint="curve")
save(image, "Heart")

line_image("Oxygen", [([(40, 170), (216, 170)], 7), ([(58, 105), (58, 170)], 7), ([(198, 105), (198, 170)], 7)])
image = Image.open(ROOT / "Oxygen.png")
d = ImageDraw.Draw(image)
circle(d, (61, 40, 195, 174), 8)
d.line((89, 211, 167, 211), fill=(229, 233, 229, 255), width=8)
save(image, "Gauge")

line_image("OxygenText", [([(32, 205), (224, 205)], 0)]) if False else None
image = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
d = ImageDraw.Draw(image)
d.text((38, 56), "O", fill=(229, 233, 229, 255), stroke_width=3, font_size=128)
d.text((145, 135), "2", fill=(229, 233, 229, 255), stroke_width=2, font_size=64)
save(image, "Oxygen")

image = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
d = ImageDraw.Draw(image)
circle(d, (96, 39, 160, 103), 8)
for offset in (-1, 1):
    d.arc((65 if offset < 0 else 125, 93, 131 if offset < 0 else 191, 203), 80 if offset < 0 else 100, 280 if offset < 0 else 300, fill=(229, 233, 229, 255), width=9)
for i in range(4):
    d.arc((25 + i * 8, 112 + i * 18, 231 - i * 8, 232 + i * 8), 190, 350, fill=(229, 233, 229, 255), width=7)
save(image, "Kraken")

image = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
d = ImageDraw.Draw(image)
d.arc((43, 30, 213, 197), 185, 355, fill=(229, 233, 229, 255), width=8)
d.arc((43, 30, 213, 197), 5, 175, fill=(229, 233, 229, 255), width=8)
for x in (77, 179):
    d.line((x, 126, x, 198), fill=(229, 233, 229, 255), width=8)
    d.line((x, 198, x - 18, 225), fill=(229, 233, 229, 255), width=7)
    d.line((x, 198, x + 18, 225), fill=(229, 233, 229, 255), width=7)
d.line((43, 124, 21, 142), fill=(229, 233, 229, 255), width=7)
d.line((213, 124, 235, 142), fill=(229, 233, 229, 255), width=7)
save(image, "Enemy")

image = Image.new("RGBA", (128, 128), (0, 0, 0, 0))
d = ImageDraw.Draw(image)
d.polygon(((64, 9), (103, 114), (64, 96), (25, 114)), outline=(229, 233, 229, 255), width=5)
save(image, "Tooth")

image = Image.new("RGBA", (384, 384), (0, 0, 0, 0))
d = ImageDraw.Draw(image)
points = []
for i in range(90):
    t = i / 89
    angle = -pi * .55 + t * pi * 1.75
    radius = 42 + t * 105
    x = 192 + cos(angle) * radius
    y = 192 + sin(angle) * radius
    points.append((x, y))
for i in range(len(points) - 1):
    width = max(3, int(23 * (1 - i / 100)))
    blend = i / (len(points) - 1)
    color = (int(229 - 30 * blend), int(233 + 5 * blend), int(229 + 4 * blend), 255)
    d.line((points[i], points[i + 1]), fill=color, width=width)
save(image, "Tentacle")

print(ROOT)
