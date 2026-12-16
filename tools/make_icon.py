# Draws the Nipsis icon: a cyan water drop with a light reflection and a small sparkle, on a transparent background.
#   python tools/make_icon.py        (needs: pip install cairocffi pillow)
# Writes Nipsis/app.ico (16-256 px) and docs/icon.png (256 px).
# Sizes up to 24 px leave out the sparkle and use a thicker reflection so they stay sharp in the taskbar.
import os
import cairocffi as cairo
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def rgb(h):
    return tuple(int(h[i:i + 2], 16) / 255 for i in (1, 3, 5))


def drop(c):
    c.move_to(32, 3)
    c.curve_to(42, 17, 54, 30, 54, 41)
    c.curve_to(54, 53.5, 44.5, 62, 32, 62)
    c.curve_to(19.5, 62, 10, 53.5, 10, 41)
    c.curve_to(10, 30, 22, 17, 32, 3)
    c.close_path()


def sparkle(c, x, y, r):
    k = r * 0.28
    c.move_to(x, y - r)
    c.line_to(x + k, y - k)
    c.line_to(x + r, y)
    c.line_to(x + k, y + k)
    c.line_to(x, y + r)
    c.line_to(x - k, y + k)
    c.line_to(x - r, y)
    c.line_to(x - k, y - k)
    c.close_path()


def draw(size):
    s = cairo.ImageSurface(cairo.FORMAT_ARGB32, size, size)
    c = cairo.Context(s)
    c.scale(size / 64, size / 64)
    small = size <= 24

    g = cairo.LinearGradient(0, 3, 0, 62)
    g.add_color_stop_rgb(0, *rgb("#3EE0F5"))
    g.add_color_stop_rgb(1, *rgb("#0587B0"))
    drop(c)
    c.set_source(g)
    c.fill_preserve()
    c.set_source_rgba(*rgb("#04617E"), 0.55)
    c.set_line_width(1.6 if small else 1.0)
    c.stroke()

    # reflection on the lower left
    c.set_line_cap(cairo.LINE_CAP_ROUND)
    c.set_source_rgba(1, 1, 1, 0.85)
    c.set_line_width(5.5 if small else 4.2)
    c.move_to(19, 41)
    c.curve_to(19, 48.5, 23.5, 53.5, 29.5, 55)
    c.stroke()

    if not small:
        sparkle(c, 39, 36, 8.5)
        c.set_source_rgb(1, 1, 1)
        c.fill()
        sparkle(c, 46.5, 25.5, 3.5)
        c.set_source_rgba(1, 1, 1, 0.9)
        c.fill()

    s.flush()
    img = Image.frombuffer("RGBA", (size, size), bytes(s.get_data()), "raw", "BGRA", 0, 1)
    return img.copy()


def main():
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    imgs = [draw(n) for n in sizes]
    os.makedirs(os.path.join(ROOT, "docs"), exist_ok=True)
    imgs[-1].save(os.path.join(ROOT, "docs", "icon.png"))
    imgs[-1].save(os.path.join(ROOT, "Nipsis", "app.ico"), format="ICO",
                  sizes=[(n, n) for n in sizes], append_images=imgs[:-1])
    print("written Nipsis/app.ico and docs/icon.png")


if __name__ == "__main__":
    main()
