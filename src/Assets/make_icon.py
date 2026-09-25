"""Generates app.ico (folder with zipper and download arrow). Requires Pillow."""
from pathlib import Path
from PIL import Image, ImageDraw

S = 1024  # draw large, then downsample for smooth edges


def draw() -> Image.Image:
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    # folder back + tab
    d.rounded_rectangle((80, 170, 470, 330), 50, fill=(224, 160, 32))
    d.rounded_rectangle((80, 240, 944, 880), 70, fill=(224, 160, 32))
    # folder front
    d.rounded_rectangle((80, 320, 944, 880), 70, fill=(252, 196, 60))

    # zipper stripe
    zx = 300
    d.rectangle((zx - 34, 320, zx + 34, 880), fill=(120, 84, 20))
    for i, y in enumerate(range(340, 860, 52)):
        off = -40 if i % 2 == 0 else 40
        d.rounded_rectangle((zx + off - 34, y, zx + off + 34, y + 30), 8, fill=(200, 200, 205))
    # zipper pull
    d.rounded_rectangle((zx - 52, 330, zx + 52, 470), 20, fill=(90, 90, 100))
    d.rounded_rectangle((zx - 22, 370, zx + 22, 440), 12, fill=(252, 196, 60))

    # green download arrow
    g = (34, 160, 80)
    ax = 650
    d.rounded_rectangle((ax - 70, 400, ax + 70, 640), 24, fill=g)
    d.polygon([(ax - 170, 610), (ax + 170, 610), (ax, 800)], fill=g)
    return img


def main() -> None:
    img = draw()
    out = Path(__file__).with_name("app.ico")
    sizes = [(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)]
    img.resize((256, 256), Image.LANCZOS).save(out, sizes=sizes)
    img.resize((256, 256), Image.LANCZOS).save(out.with_name("app.png"))
    print(out)


if __name__ == "__main__":
    main()
