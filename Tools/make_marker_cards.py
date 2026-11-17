"""Generates the printed marker cards for AR image tracking (S7-T01).

Writes four desk card images and four ground card images (S7-T06) into Assets/RealityForge/AR/Markers/ (used by the
reference image library), a printable A4 sheet of the desk cards and a four-page A4 PDF with one big ground card per
page into Docs/Markers/ (PNG and PDF at 300 dpi). The output is deterministic: the same script gives the same cards,
so a printed sheet keeps working after a rebuild. Ground cards have their own patterns: the trackers trust the printed
size given in the library, so a desk card printed big would be placed at the wrong distance.

Usage: python Tools/make_marker_cards.py
Check quality with ARCore's tool (75 or more is good):
  Library/PackageCache/com.unity.xr.arcore@*/Tools~/Windows/arcoreimg.exe eval-img --input_image_path=<card.png>
"""

from __future__ import annotations

import math
import random
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parent.parent
CARD_DIR = ROOT / "Assets" / "RealityForge" / "AR" / "Markers"
SHEET_DIR = ROOT / "Docs" / "Markers"

CARDS = ["A", "B", "C", "D"]

# Pattern seed per card. D's first pattern scored 55 in arcoreimg; "-v1" scores 100.
SEED_SUFFIX = {"D": "-v1"}
CARD_PX = 1024
CARD_CM = 9.0  # must match MarkerCardLibrary.CardSizeMeters in the editor script
GROUND_CARD_CM = 18.0  # must match MarkerCardLibrary.GroundCardSizeMeters; fits A4 inside printer margins
DPI = 300
A4_PX = (2480, 3508)


def font(size: int) -> ImageFont.ImageFont:
    for name in ("arialbd.ttf", "DejaVuSans-Bold.ttf", "Arial Bold.ttf"):
        try:
            return ImageFont.truetype(name, size)
        except OSError:
            pass
    return ImageFont.load_default(size=size)


def card(letter: str, ground: bool = False) -> Image.Image:
    """A busy, non-repeating black-on-white pattern with the letter in the middle and a thick frame."""
    seed = ("realityforge-ground-card-" if ground else "realityforge-card-") + letter
    rng = random.Random(seed + ("" if ground else SEED_SUFFIX.get(letter, "")))
    img = Image.new("L", (CARD_PX, CARD_PX), 255)
    d = ImageDraw.Draw(img)
    frame = 48
    inner = (frame + 16, frame + 16, CARD_PX - frame - 16, CARD_PX - frame - 16)

    for _ in range(170):
        kind = rng.random()
        cx = rng.uniform(inner[0], inner[2])
        cy = rng.uniform(inner[1], inner[3])
        r = rng.uniform(14, 70)
        fill = 0 if rng.random() < 0.75 else 255
        if kind < 0.35:
            a = rng.uniform(0, math.pi)
            w, h = r, r * rng.uniform(0.25, 1.0)
            pts = [
                (cx + math.cos(a) * w - math.sin(a) * h, cy + math.sin(a) * w + math.cos(a) * h),
                (cx - math.cos(a) * w - math.sin(a) * h, cy - math.sin(a) * w + math.cos(a) * h),
                (cx - math.cos(a) * w + math.sin(a) * h, cy - math.sin(a) * w - math.cos(a) * h),
                (cx + math.cos(a) * w + math.sin(a) * h, cy + math.sin(a) * w - math.cos(a) * h),
            ]
            d.polygon(pts, fill=fill)
        elif kind < 0.6:
            d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=fill)
        elif kind < 0.85:
            pts = [(cx + r * math.cos(rng.uniform(0, 2 * math.pi)), cy + r * math.sin(rng.uniform(0, 2 * math.pi))) for _ in range(3)]
            d.polygon(pts, fill=fill)
        else:
            d.line((cx, cy, cx + rng.uniform(-150, 150), cy + rng.uniform(-150, 150)), fill=0, width=int(rng.uniform(6, 18)))

    # Letter on a white disc, readable for people, and a unique feature cluster for the tracker.
    c = CARD_PX // 2
    d.ellipse((c - 150, c - 150, c + 150, c + 150), fill=255, outline=0, width=14)
    f = font(260)
    box = d.textbbox((0, 0), letter, font=f)
    d.text((c - (box[0] + box[2]) / 2, c - (box[1] + box[3]) / 2), letter, font=f, fill=0)

    # Corner mark so the card's orientation is unambiguous. Ground cards also get a second mark, so people can tell
    # the two sets apart.
    d.rectangle((frame + 20, frame + 20, frame + 120, frame + 120), fill=0)
    if ground:
        d.ellipse((CARD_PX - frame - 120, frame + 20, CARD_PX - frame - 20, frame + 120), fill=0)
    d.rectangle((0, 0, CARD_PX - 1, CARD_PX - 1), outline=0, width=frame)
    return img.convert("RGB")


def sheet(cards: dict[str, Image.Image]) -> Image.Image:
    page = Image.new("RGB", A4_PX, "white")
    d = ImageDraw.Draw(page)
    side = round(CARD_CM / 2.54 * DPI)
    ruler = round(10.0 / 2.54 * DPI)
    gap = 150
    left = (A4_PX[0] - 2 * side - gap) // 2
    top = 330
    title = font(64)
    small = font(40)
    d.text((left, 120), "RealityForge marker cards", font=title, fill="black")
    d.text((left, 210), f"Print at 100% (no 'fit to page'). Each card must measure {CARD_CM:.1f} cm. Cut along the grey lines.", font=small, fill="black")
    for i, letter in enumerate(CARDS):
        x = left + (i % 2) * (side + gap)
        y = top + (i // 2) * (side + gap + 60)
        page.paste(cards[letter].resize((side, side), Image.LANCZOS), (x, y))
        d.rectangle((x - 30, y - 30, x + side + 30, y + side + 30), outline=(170, 170, 170), width=3)
        d.text((x, y + side + 45), "Card " + letter, font=small, fill="black")

    # Ruler to check the print scale.
    ry = A4_PX[1] - 330
    d.line((left, ry, left + ruler, ry), fill="black", width=6)
    for k in range(11):
        tx = left + k * ruler / 10
        d.line((tx, ry - (30 if k in (0, 5, 10) else 16), tx, ry), fill="black", width=4)
    d.text((left, ry + 20), "This line is 10 cm long. If not, change the print scale.", font=small, fill="black")
    return page


def ground_page(letter: str, img: Image.Image) -> Image.Image:
    """One big ground card per A4 page, centred, with its name and a 10 cm ruler to check the print scale."""
    page = Image.new("RGB", A4_PX, "white")
    d = ImageDraw.Draw(page)
    side = round(GROUND_CARD_CM / 2.54 * DPI)
    ruler = round(10.0 / 2.54 * DPI)
    x = (A4_PX[0] - side) // 2
    y = 520
    small = font(40)
    d.text((x, 150), "RealityForge ground card " + letter, font=font(72), fill="black")
    d.text((x, 270), f"Print at 100% (no 'fit to page'). The card must measure {GROUND_CARD_CM:.0f} cm.", font=small, fill="black")
    d.text((x, 330), "Glue it to cardboard so it stays flat outdoors.", font=small, fill="black")
    page.paste(img.resize((side, side), Image.LANCZOS), (x, y))
    d.rectangle((x - 20, y - 20, x + side + 20, y + side + 20), outline=(170, 170, 170), width=3)
    ry = y + side + 260
    d.line((x, ry, x + ruler, ry), fill="black", width=6)
    for k in range(11):
        tx = x + k * ruler / 10
        d.line((tx, ry - (30 if k in (0, 5, 10) else 16), tx, ry), fill="black", width=4)
    d.text((x, ry + 20), "This line is 10 cm long. If not, change the print scale.", font=small, fill="black")
    return page


def main() -> None:
    CARD_DIR.mkdir(parents=True, exist_ok=True)
    SHEET_DIR.mkdir(parents=True, exist_ok=True)
    cards = {letter: card(letter) for letter in CARDS}
    for letter, img in cards.items():
        img.save(CARD_DIR / f"Card_{letter}.png", optimize=True)
    page = sheet(cards)
    page.save(SHEET_DIR / "marker-cards-A4.png", dpi=(DPI, DPI), optimize=True)
    page.save(SHEET_DIR / "marker-cards-A4.pdf", resolution=DPI)

    ground = {letter: card(letter, ground=True) for letter in CARDS}
    for letter, img in ground.items():
        img.save(CARD_DIR / f"Ground_Card_{letter}.png", optimize=True)
    pages = [ground_page(letter, img) for letter, img in ground.items()]
    pages[0].save(SHEET_DIR / "ground-cards-A4.pdf", resolution=DPI, save_all=True, append_images=pages[1:])
    print(f"wrote {len(cards)} desk and {len(ground)} ground cards to {CARD_DIR} and the sheets to {SHEET_DIR}")


if __name__ == "__main__":
    main()
