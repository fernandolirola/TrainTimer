"""Draws release/TrainTimer-thumbnail.png (1024x1024), same look as the PPES and HideoutBackport thumbnails.

Usage: python -I tools/thumbnail.py
"""
import math
import pathlib

from PIL import Image, ImageChops, ImageDraw, ImageFont

ROOT = pathlib.Path(__file__).resolve().parent.parent
S = 4  # supersampling
W = 1024 * S
BG = (17, 17, 17)
ORANGE = (242, 170, 60)
CREAM = (239, 235, 224)
FONT_BOLD = "C:/Windows/Fonts/segoeuib.ttf"
FONT_SEMI = "C:/Windows/Fonts/seguisb.ttf"


def p(v):
    return v * S


# Shared layout for every zezinho thumbnail: same icon height, title size and gaps, so the set looks alike
ICON_H, TITLE_CAP, SUB_CAP, GAP, MAX_TEXT_W = 470, 112, 54, 46, 860


def _cap_size(path, cap):
    """Font size whose capital letters are `cap` px tall at 1x."""
    box = ImageFont.truetype(path, 200).getbbox("H")
    return 200 * cap / (box[3] - box[1])


def _text_ink(parts, spacing):
    """The text on its own transparent layer, cropped to its visible ink so it centres exactly."""
    probe = ImageDraw.Draw(Image.new("RGBA", (1, 1)))
    width = sum(probe.textlength(ch, font=f) for ch, f, _ in parts) + spacing * (len(parts) - 1)
    layer = Image.new("RGBA", (int(width) + p(40), p(300)), (0, 0, 0, 0))
    ld = ImageDraw.Draw(layer)
    x = p(20)
    for ch, font, colour in parts:
        ld.text((x, p(150)), ch, font=font, fill=colour, anchor="lm")
        x += ld.textlength(ch, font=font) + spacing
    return layer.crop(layer.getbbox())


def finish(img, out, title, sub, sub_initials=()):
    """`img` holds only the icon (supersampled). Scales it, sets the title and subtitle under it and saves."""
    box = ImageChops.difference(img, Image.new("RGB", img.size, BG)).getbbox()  # the background is not black
    icon = img.crop(box)
    k = p(ICON_H) / icon.height
    icon = icon.resize((round(icon.width * k), round(icon.height * k)), Image.LANCZOS)
    # keep the icon where it was drawn horizontally, so shapes with a side part (a crown, a button) stay balanced
    icon_x = round(W / 2 + (box[0] - W / 2) * k)

    size = p(_cap_size(FONT_BOLD, TITLE_CAP))
    while True:
        font = ImageFont.truetype(FONT_BOLD, round(size))
        title_img = _text_ink([(ch, font, CREAM) for ch in title], 0)
        if title_img.width <= p(MAX_TEXT_W):
            break
        size *= 0.97

    # the subtitle keeps its wide spacing when it fits; long ones tighten the spacing first, then shrink
    size = p(_cap_size(FONT_SEMI, SUB_CAP))
    while True:
        # the subtitle is bold too: thinner strokes smear when the Forge shrinks the image to a 192px card
        regular, bold = ImageFont.truetype(FONT_BOLD, round(size)), ImageFont.truetype(FONT_BOLD, round(size))
        base = CREAM if sub_initials else ORANGE
        parts = [(ch, bold if i in sub_initials else regular, ORANGE if i in sub_initials else base) for i, ch in enumerate(sub)]
        sub_img = None
        for factor in (0.9, 0.8, 0.7, 0.6, 0.5, 0.4, 0.3, 0.2):
            sub_img = _text_ink(parts, size * factor)
            if sub_img.width <= p(MAX_TEXT_W):
                break
        if sub_img.width <= p(MAX_TEXT_W):
            break
        size *= 0.97

    total = icon.height + title_img.height + sub_img.height + 2 * p(GAP)
    top = (W - total) / 2
    canvas = Image.new("RGB", (W, W), BG)
    canvas.paste(icon, (icon_x, int(top)))
    y = top + icon.height + p(GAP)
    canvas.paste(title_img, (int(W / 2 - title_img.width / 2), int(y)), title_img)
    y += title_img.height + p(GAP)
    canvas.paste(sub_img, (int(W / 2 - sub_img.width / 2), int(y)), sub_img)
    out.parent.mkdir(parents=True, exist_ok=True)
    result = canvas.resize((1024, 1024), Image.LANCZOS)
    result.save(out, optimize=True)
    return result


def main():
    img = Image.new("RGB", (W, W), BG)
    d = ImageDraw.Draw(img)

    # stopwatch dial with its crown and side button
    cx, cy, r, stroke = p(512), p(445), p(228), p(26)  # the middle of the train, rail included
    d.ellipse([cx - r, cy - r, cx + r, cy + r], outline=ORANGE, width=stroke)
    top = cy - r
    d.rounded_rectangle([cx - p(14), top - p(40), cx + p(14), top + p(12)], radius=p(6), fill=ORANGE)
    d.rounded_rectangle([cx - p(44), top - p(70), cx + p(44), top - p(38)], radius=p(12), fill=ORANGE)
    b = math.radians(-45)
    bx, by = cx + (r + p(10)) * math.cos(b), cy + (r + p(10)) * math.sin(b)
    button = Image.new("RGBA", (p(90), p(90)), (0, 0, 0, 0))
    ImageDraw.Draw(button).rounded_rectangle([p(25), p(30), p(65), p(60)], radius=p(8), fill=ORANGE)
    button = button.rotate(-45, resample=Image.BICUBIC)
    img.paste(button, (int(bx - p(45)), int(by - p(45))), button)

    # armored locomotive head on: chamfered armor plate, vision slits, one headlight, buffer beam, rails
    line = p(20)
    # the outline starts mid-edge so the closing joint is straight and leaves no notch at a corner
    body = [(p(512), p(520)), (p(396), p(520)), (p(396), p(350)), (p(436), p(306)), (p(588), p(306)), (p(628), p(350)), (p(628), p(520))]
    d.line(body + [body[0]], fill=CREAM, width=line, joint="curve")
    for sx in ((p(448), p(500)), (p(524), p(576))):
        d.rounded_rectangle([sx[0], p(346), sx[1], p(366)], radius=p(8), fill=CREAM)
    d.line([p(396), p(404), p(628), p(404)], fill=CREAM, width=p(14))
    for rx in (p(424), p(468), p(556), p(600)):
        d.ellipse([rx - p(8), p(432) - p(8), rx + p(8), p(432) + p(8)], fill=CREAM)
    d.ellipse([p(512) - p(24), p(458) - p(24), p(512) + p(24), p(458) + p(24)], fill=ORANGE)
    d.rounded_rectangle([p(380), p(516), p(644), p(540)], radius=p(8), fill=CREAM)
    for wx in (p(436), p(588)):
        d.ellipse([wx - p(22), p(540) - p(22), wx + p(22), p(540) + p(22)], fill=CREAM)
    d.rounded_rectangle([p(372), p(570), p(652), p(584)], radius=p(7), fill=CREAM)

    out = ROOT / "release" / "TrainTimer-thumbnail.png"
    finish(img, out, "TRAIN", "TIMER")
    print(out)


if __name__ == "__main__":
    main()
