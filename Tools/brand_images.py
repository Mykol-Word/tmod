"""draws the logo, the bridge's icon and the pictures for the game's page

usage: brand_images.py <project folder> [<folder with a screenshot of the menu's scene for each picture, by its name> <folder with poppins>]
"""

import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageEnhance, ImageFilter, ImageFont

GREEN = (47, 191, 91)
DEEP = (24, 143, 66)
SIZE = 1024
SCALE = 4

# the letter on a grid of 100, then moved so that what is seen of it is in the middle
STEM = (38, 14, 58, 66)
BAR = (22, 31, 78, 48)
FOOT = (38, 42, 82, 86)
FOOT_WIDTH = 20

# the size of each picture, whose screenshot has the same shape
PAGE = {"thumb": (512, 512), "thumb_wide": (910, 512), "thumb_tall": (512, 910)}


# returns the letter as a mask, with its middle in the middle of the picture
def letter(size, share):
	mask = Image.new("L", (size, size), 0)
	draw = ImageDraw.Draw(mask)
	unit = size / 100
	at = lambda box: tuple(value * unit for value in box)
	draw.rounded_rectangle(at(STEM), 3 * unit, fill=255)
	draw.rectangle(at((STEM[0], BAR[1], STEM[2], (FOOT[1] + FOOT[3]) / 2)), fill=255)
	draw.rounded_rectangle(at(BAR), 3 * unit, fill=255)
	draw.arc(at(FOOT), 90, 180, fill=255, width=round(FOOT_WIDTH * unit))
	middle = (FOOT[0] + FOOT[2]) / 2
	draw.rounded_rectangle(at((middle, FOOT[3] - FOOT_WIDTH, 76, FOOT[3])), 3 * unit, fill=255)
	draw.rectangle(at((middle - 2, FOOT[3] - FOOT_WIDTH, middle + 6, FOOT[3])), fill=255)
	glyph = mask.crop(mask.getbbox())
	height = round(size * share)
	glyph = glyph.resize((round(glyph.width * height / glyph.height), height), Image.LANCZOS)
	placed = Image.new("L", (size, size), 0)
	placed.paste(glyph, ((size - glyph.width) // 2, (size - glyph.height) // 2))
	return placed


# returns the logo: a white letter on a green square with round corners, or on a full one
def logo(size, corner=0.17, share=0.68):
	big = SIZE * SCALE
	fade = Image.linear_gradient("L").resize((big, big))
	square = Image.composite(Image.new("RGB", (big, big), DEEP), Image.new("RGB", (big, big), GREEN), fade.point(lambda value: value * 0.6))
	square.paste((255, 255, 255), mask=letter(big, share))
	shape = Image.new("L", (big, big), 0)
	ImageDraw.Draw(shape).rounded_rectangle((0, 0, big - 1, big - 1), big * corner, fill=255)
	square.putalpha(shape)
	return square.resize((size, size), Image.LANCZOS)


# darkens a picture towards its top, where the words go
def shade(picture, reach):
	fade = Image.linear_gradient("L").transpose(Image.FLIP_TOP_BOTTOM).resize((picture.width, round(picture.height * reach)))
	mask = Image.new("L", picture.size, 0)
	mask.paste(fade.point(lambda value: value * 0.72), (0, 0))
	picture.paste((5, 18, 10), mask=mask)


# puts the logo and the name next to each other on a picture, in its middle or from its left
def title(picture, font, mark_size, place, is_centred):
	face = ImageFont.truetype(str(font), round(mark_size * 0.62))
	name = "terry's mod"
	box = ImageDraw.Draw(picture).textbbox((0, 0), name, font=face)
	gap = mark_size // 5
	left = (picture.width - mark_size - gap - (box[2] - box[0])) // 2 if is_centred else place[0]
	mark = logo(mark_size)
	shadow = Image.new("L", picture.size, 0)
	spot = (left + mark_size + gap - box[0], place[1] + mark_size // 2 - (face.getbbox("t")[1] + face.getbbox("t")[3]) // 2)
	ImageDraw.Draw(shadow).text(spot, name, font=face, fill=160)
	picture.paste((0, 0, 0), mask=shadow.filter(ImageFilter.GaussianBlur(6)))
	picture.paste(mark, (left, place[1]), mark)
	ImageDraw.Draw(picture).text(spot, name, font=face, fill=(255, 255, 255))


def main():
	project = Path(sys.argv[1])
	logo(512).save(project / "Assets/ui/logo.png")
	logo(256).save(project / "Bridge/bridge.ico", sizes=[(size, size) for size in (16, 24, 32, 48, 64, 128, 256)])

	if len(sys.argv) < 4:
		return

	page = project / "docs/store"
	page.mkdir(parents=True, exist_ok=True)
	font = Path(sys.argv[3]) / "Poppins-Bold.ttf"

	for name, size in PAGE.items():
		shot = Image.open(Path(sys.argv[2]) / f"{name}.png").convert("RGB").resize(size, Image.LANCZOS)
		picture = ImageEnhance.Color(ImageEnhance.Brightness(shot).enhance(1.18)).enhance(1.12)
		shade(picture, 0.5)
		is_wide = name == "thumb_wide"
		title(picture, font, 84, (40, 36) if is_wide else (0, 34), not is_wide)
		picture.save(page / f"{name}.png")

	logo(512, 0).convert("RGB").save(page / "logo.png")


if __name__ == "__main__":
	main()
