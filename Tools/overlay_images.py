"""draws the paint, dirt, plants, signs and rubbish that show in place of the pictures gmod's maps lay over walls and roads

usage: overlay_images.py <output folder> <fonts folder of the engine>
"""

import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

from material_images import SCALE, blend, grid, noise, sketch
from plant_images import LEAF_DARK, LEAF_LIGHT, TWIG, leaf, mix

SIZE = 512
BLACK, WHITE, PAPER = (24, 24, 26), (236, 236, 232), (222, 216, 200)
YELLOW, RED, BLUE, GREEN = (226, 180, 44), (176, 30, 28), (28, 84, 150), (24, 110, 66)

# letters as strokes, from the top left to the bottom right
LETTERS = {
	"A": [[(0, 1), (0.5, 0), (1, 1)], [(0.1, 0.66), (0.95, 0.58)]],
	"D": [[(0.1, 0), (0.05, 1)], [(0, 0.05), (0.9, 0.3), (0.8, 0.8), (0, 1)]],
	"E": [[(0.9, 0), (0.1, 0.1), (0.05, 0.9), (1, 1)], [(0.05, 0.5), (0.75, 0.46)]],
	"F": [[(1, 0), (0.1, 0.08), (0.05, 1.05)], [(0.05, 0.5), (0.75, 0.46)]],
	"I": [[(0.5, 0), (0.45, 1)]],
	"K": [[(0.1, 0), (0.05, 1)], [(0.95, 0), (0.1, 0.55), (1, 1.05)]],
	"L": [[(0.15, 0), (0.05, 0.95), (1, 0.95)]],
	"M": [[(0, 1), (0.15, 0), (0.5, 0.6), (0.85, 0), (1, 1)]],
	"N": [[(0, 1), (0.1, 0), (0.85, 1), (1, 0)]],
	"O": [[(0.6, 0), (0.05, 0.3), (0.2, 0.95), (0.9, 0.75), (0.85, 0.15), (0.45, 0)]],
	"P": [[(0.1, 0), (0.05, 1.05)], [(0, 0.05), (0.95, 0.15), (0.8, 0.5), (0.1, 0.58)]],
	"R": [[(0.1, 0), (0.05, 1)], [(0, 0.05), (0.95, 0.15), (0.75, 0.48), (0.15, 0.55), (1, 1.05)]],
	"S": [[(0.95, 0.1), (0.3, 0), (0.15, 0.35), (0.85, 0.6), (0.7, 0.95), (0, 0.95)]],
	"T": [[(0, 0.08), (1, 0)], [(0.5, 0.02), (0.45, 1.05)]],
	"U": [[(0.05, 0), (0.1, 0.85), (0.55, 1), (0.9, 0.75), (0.95, 0)]],
	"V": [[(0, 0), (0.45, 1), (1, -0.1)]],
	"W": [[(0, 0), (0.25, 1), (0.5, 0.35), (0.75, 1), (1, -0.05)]],
	"X": [[(0, 0), (1, 1)], [(1, -0.05), (0, 1.05)]],
	"Z": [[(0, 0.05), (0.95, 0), (0.05, 0.95), (1.05, 0.95)]],
}


# returns smooth random hills of any size
def hills(width, height, cells, seed, layers=4):
	side = max(width, height)
	small = Image.fromarray((noise(256, cells, seed, layers) * 255).astype(np.uint8)) if side < SIZE else Image.fromarray((noise(SIZE, cells, seed, layers) * 255).astype(np.uint8))
	return np.array(small.resize((side, side), Image.BICUBIC))[:height, :width] / 255


# returns an image with its alpha multiplied by a grid
def fade(image, share):
	image = image.copy()
	image.putalpha(Image.fromarray((np.array(image.getchannel("A")) * np.clip(share, 0, 1)).astype(np.uint8)))
	return image


# returns an image with its light multiplied by a grid
def shade(image, light):
	pixels = np.array(image).astype(float)
	pixels[..., :3] = np.clip(pixels[..., :3] * light[..., None], 0, 255)
	return Image.fromarray(pixels.astype(np.uint8), "RGBA")


# wears paint off in patches and fine specks
def wear(image, amount, seed):
	width, height = image.size
	patches = hills(width, height, 6, seed, 5) * 0.65 + hills(width, height, 64, seed + 50, 2) * 0.35
	return fade(image, (patches - amount) * 9)


# dirties a thing all over and more towards its edges
def grime(image, seed, amount=0.5):
	width, height = image.size
	x, y = grid(width, height)
	edge = np.clip(np.minimum(np.minimum(x, 1 - x), np.minimum(y, 1 - y)) * 8, 0, 1)
	return shade(image, 1 - amount * (0.7 * hills(width, height, 5, seed, 5) + 0.3 * (1 - edge)))


def font(name, size):
	return ImageFont.truetype(str(Path(sys.argv[2]) / f"{name}.ttf"), round(size))


# writes a line as large as fits in a box
def write(d, box, text, colour, name="RobotoCondensed-Bold"):
	left, top, right, bottom = box
	size = (bottom - top) * 1.3
	size = min(size, size * (right - left) / font(name, size).getlength(text))
	d.text(((left + right) / 2, (top + bottom) / 2), text, colour, font(name, size), "mm")


# returns places along a smooth line through points
def curve(points, steps=24):
	points = [points[0], *points, points[-1]]
	places = []

	for i in range(len(points) - 3):
		a, b, c, e = (np.array(point, float) for point in points[i:i + 4])

		for t in np.linspace(0, 1, steps):
			places.append(0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - e) * t * t + (3 * b - a - 3 * c + e) * t ** 3))

	return places


# road paint

def paint_road(width, height, draw, colour, seed, amount=0.2):
	return wear(shade(sketch(width, height, lambda d, w, h: draw(d, w, h, colour)), 0.8 + hills(width, height, 24, seed + 9) * 0.3), amount, seed)


def draw_road():
	def bars(d, w, h, colour):
		for i in range(4):
			d.rectangle([w * 0.05, h * (i * 0.25 + 0.03), w * 0.92, h * (i * 0.25 + 0.22)], colour)

	def arrow(d, w, h, colour):
		d.polygon([(0, h * 0.55), (w * 0.66, h * 0.29), (w * 0.66, h * 0.46), (w, h * 0.46), (w, h * 0.64), (w * 0.66, h * 0.64), (w * 0.66, h * 0.81)], colour)

	# two lines with a corner that turns away at the start of each
	def bay(d, w, h, colour):
		wide = w * 0.035
		for y, turn in ((h * 0.08, -1), (h * 0.92, 1)):
			d.rectangle([w * 0.08, y - wide / 2, w, y + wide / 2], colour)
			d.arc([wide, min(y, y + turn * h * 0.14) - wide / 2, w * 0.15, max(y, y + turn * h * 0.14) + wide / 2], 90 if turn < 0 else 180, 180 if turn < 0 else 270, colour, round(wide))

	def line(d, w, h, colour):
		d.rectangle([0, 0, w * 0.08, h], colour)
		d.rectangle([w * 0.92, 0, w, h], colour)

	def stripes(d, w, h, colour):
		for i in range(-3, 10):
			d.polygon([(0, h * (i + 1) / 8), (w, h * (i - 1) / 8), (w, h * (i - 0.5) / 8), (0, h * (i + 1.5) / 8)], colour)

	def target(d, w, h, colour):
		d.ellipse([w * 0.03, h * 0.03, w * 0.97, h * 0.97], outline=colour, width=w // 40)
		d.line([(w * 0.17, h * 0.17), (w * 0.83, h * 0.83)], colour, w // 45)
		d.line([(w * 0.83, h * 0.17), (w * 0.17, h * 0.83)], colour, w // 45)

	def seat(d, w, h, colour):
		d.rectangle([0, 0, w, h], WHITE)
		d.rectangle([w * 0.08, h * 0.08, w * 0.92, h * 0.92], BLUE)
		d.text((w / 2, h * 0.52), "accessible", WHITE, font("MaterialSymbolsRounded-Regular", h * 0.7), "mm")

	white = (206, 206, 200)
	crossing = paint_road(SIZE, SIZE, bars, white, 101)
	parking = paint_road(SIZE, SIZE, bay, YELLOW, 121)
	return {
		"crossing_across": crossing,
		"crossing_along": crossing.transpose(Image.ROTATE_90),
		"arrow": paint_road(256, 256, arrow, white, 111),
		"parking_east": parking,
		"parking_west": parking.transpose(Image.FLIP_LEFT_RIGHT),
		"parking_south": parking.transpose(Image.ROTATE_270),
		"parking_north": parking.transpose(Image.ROTATE_90),
		"parking_lines": paint_road(256, SIZE, line, white, 131),
		"parking_reserved": grime(paint_road(256, 256, seat, WHITE, 141, 0.12), 142, 0.35),
		"stripes": paint_road(256, SIZE, stripes, YELLOW, 151),
		"target": paint_road(SIZE, SIZE, target, YELLOW, 161, 0.25),
	}


# graffiti

# returns a word written with a spray can or a marker in one go, with paint running down
def tag(word, colour, seed, width=SIZE, height=256, thick=0.045, drips=3, soft=1.2):
	random = np.random.default_rng(seed)

	def draw(d, w, h):
		wide, high = w * 0.8 / len(word), h * 0.5
		pen = h * thick

		def stroke(points, start=1.0):
			places = curve(points)

			for i, place in enumerate(places):
				size = pen * (0.55 + 0.3 * np.sin(i / len(places) * np.pi) + 0.15 * start)
				d.ellipse([place[0] - size, place[1] - size, place[0] + size, place[1] + size], colour)

			return places

		for i, letter in enumerate(word):
			grow, lift, turn = random.uniform(0.85, 1.3), random.uniform(-0.12, 0.1), random.uniform(0.05, 0.25)
			place = lambda x, y: (w * 0.08 + (i + x * 1.02) * wide + (0.5 - y) * turn * high, h * 0.2 + (y * grow + lift) * high)

			for line in LETTERS[letter]:
				ends = stroke([place(x + random.uniform(-0.07, 0.07), y + random.uniform(-0.05, 0.05)) for x, y in line])

			if random.random() < drips / len(word):
				x, y = ends[len(ends) * 2 // 3]
				d.line([(x, y), (x, min(h, y + h * random.uniform(0.1, 0.4)))], colour, max(1, int(pen * 0.45)))

		if random.random() < 0.7:
			stroke([(w * 0.95, h * 0.84), (w * 0.5, h * 0.88), (w * 0.12, h * 0.9), (w * 0.3, h * 0.95), (w * 0.6, h * 0.93)], 0.2)

	image = sketch(width, height, draw)
	dust = fade(image.filter(ImageFilter.GaussianBlur(height * 0.03)), 0.35 * hills(width, height, 64, seed + 1, 2))
	flat = Image.new("RGBA", image.size, colour + (0,))
	flat.putalpha(ImageChops.lighter(image.filter(ImageFilter.GaussianBlur(soft)).getchannel("A"), dust.getchannel("A")))
	return wear(flat, 0.12, seed + 2)


# returns a word in fat letters that lean on each other, with a rim around them
def piece(word, low, high, rim, halo, seed, width=SIZE, height=256):
	random = np.random.default_rng(seed)
	w, h = width * 2, height * 2
	size = min(h * 0.8, w * 1.04 / len(word))
	masks = []

	for i, letter in enumerate(word):
		mask = Image.new("L", (w, h))
		ImageDraw.Draw(mask).text((w * (0.17 + 0.66 * i / (len(word) - 1)), h * random.uniform(0.46, 0.54)), letter, 255, font("Poppins-ExtraBold", size * random.uniform(0.95, 1.15)), "mm", stroke_width=round(size * 0.05))
		middle = (w * (0.17 + 0.66 * i / (len(word) - 1)), h / 2)
		masks.append(mask.rotate(random.uniform(-13, 13), Image.BICUBIC, center=middle))

	def grown(mask, by):
		return mask.filter(ImageFilter.GaussianBlur(by)).point(lambda value: 255 if value > 24 else 0).filter(ImageFilter.GaussianBlur(1.5))

	image = Image.new("RGBA", (w, h), halo + (0,))
	whole = masks[0]

	for mask in masks[1:]:
		whole = ImageChops.lighter(whole, mask)

	image.paste(halo + (255,), mask=grown(whole, size * 0.09))
	_, y = grid(w, h)
	speckle = hills(w, h, 40, seed + 3, 2)

	for mask in masks:
		image.paste(rim + (255,), mask=grown(mask, size * 0.035))
		image.paste(blend(np.clip((y - 0.25) * 2 + (speckle - 0.5) * 0.4, 0, 1), high, low), mask=mask)
		lit = ImageChops.subtract(mask.filter(ImageFilter.GaussianBlur(size * 0.012)), ImageChops.offset(mask, round(size * 0.03), round(size * 0.035)))
		image.paste(WHITE + (255,), mask=ImageChops.multiply(lit, mask).point(lambda value: value * 2 // 3))

	# the wall is never flat and neither is the hand
	pixels = np.array(image)
	x, y = np.meshgrid(np.arange(w), np.arange(h))
	bend = (np.sin(x / w * 5 + seed) * h * 0.03).astype(int)
	image = Image.fromarray(pixels[np.clip(y + bend, 0, h - 1), x], "RGBA").convert("RGBa").resize((width, height), Image.BOX).convert("RGBA")
	return wear(image, 0.13, seed + 4)


# returns pictures sprayed through a cut out card
def stencil(names, colour, seed, width=256, height=256, caption=None):
	def draw(d, w, h):
		side = min(w / len(names), h * (0.78 if caption else 1))

		for i, name in enumerate(names):
			d.text((w * (i + 0.5) / len(names), side * 0.5), name, colour, font("MaterialSymbolsSharp-Regular", side * 0.86), "mm")

		if caption:
			write(d, (w * 0.12, h * 0.8, w * 0.88, h * 0.97), caption, colour, "Roboto-Black")

	image = sketch(width, height, draw)
	flat = Image.new("RGBA", image.size, colour + (0,))
	mist = fade(image.filter(ImageFilter.GaussianBlur(9)), 0.45 * hills(width, height, 64, seed, 2))
	flat.putalpha(ImageChops.lighter(image.getchannel("A"), mist.getchannel("A")))
	return wear(flat, 0.2, seed + 1)


# returns several pieces over each other
def pile(width, height, *layers):
	image = Image.new("RGBA", (width, height))

	for layer, box in layers:
		image.alpha_composite(layer.resize((round(box[2] * width), round(box[3] * height)), Image.LANCZOS), (round(box[0] * width), round(box[1] * height)))

	return image


def draw_graffiti():
	red, teal, violet, black, white = (178, 34, 32), (52, 122, 128), (86, 58, 146), (22, 22, 24), (228, 230, 232)
	return {
		"graffiti_wide1": piece("KORO", (30, 92, 92), (92, 190, 170), black, (214, 222, 190), 201),
		"graffiti_wide2": piece("VEXED", (128, 26, 30), (222, 110, 84), black, (226, 218, 208), 211),
		"graffiti_wide3": piece("NOVA", (62, 118, 164), (168, 214, 234), (24, 40, 66), (220, 230, 236), 221),
		"graffiti_wide4": piece("SKEW", (190, 190, 194), (244, 244, 246), black, (120, 90, 160), 231),
		"graffiti_wide5": piece("FUZE", (206, 110, 30), (244, 206, 92), (70, 26, 20), (46, 60, 72), 241),
		"graffiti_wide6": tag("RUSTO", red, 251, thick=0.05),
		"graffiti_wide7": tag("OMEN", black, 261, thick=0.055, drips=5),
		"graffiti_wide8": tag("ZINE", teal, 271),
		"graffiti_wide9": tag("LOOPS", violet, 281),
		"graffiti_square1": tag("MILK", white, 301, 256, 256, 0.035),
		"graffiti_square2": tag("DUX", red, 311, 256, 256, 0.045),
		"graffiti_square3": tag("SNAP", black, 321, 256, 256, 0.04, 5),
		"graffiti_square4": tag("WAX", (44, 110, 150), 331, 256, 256, 0.045),
		"graffiti_square5": stencil(["skull"], (52, 58, 68), 341),
		"graffiti_square6": stencil(["visibility"], black, 351, caption="WE SEE YOU"),
		"graffiti_square7": stencil(["rocket_launch"], red, 361, caption="GET OUT"),
		"graffiti_square8": pile(SIZE, SIZE,
			(tag("KEEN", (120, 150, 170), 371, thick=0.04), (0.0, 0.02, 0.8, 0.34)), (tag("TORO", (150, 60, 60), 372), (0.2, 0.3, 0.8, 0.36)),
			(tag("PAX", black, 373, 256, 256, 0.03), (0.05, 0.5, 0.45, 0.45)), (tag("SOLO", (90, 130, 120), 374), (0.4, 0.62, 0.6, 0.34))),
		"graffiti_square9": pile(SIZE, SIZE,
			(piece("DOPE", (150, 40, 90), (240, 150, 170), black, white, 381), (0.05, 0.42, 0.9, 0.42)), (tag("KNIFE", violet, 382), (0.05, 0.02, 0.7, 0.36)),
			(tag("AXE", teal, 383, 256, 256, 0.03), (0.62, 0.08, 0.36, 0.36)), (tag("ROOTS", red, 384), (0.1, 0.74, 0.8, 0.26))),
		"graffiti_stencils": stencil(["face_6", "face_3", "face_4"], black, 391, SIZE, 256),
	}


# paper

# returns a sheet with a picture, a headline and lines of text on it
def sheet(width, height, ground, ink, seed, words=None, picture=None):
	random = np.random.default_rng(seed)

	def draw(d, w, h):
		top = h * 0.06

		if picture:
			bright = tuple(min(255, int(part * 1.35 + 30)) for part in ground)
			d.ellipse([w * 0.12, h * 0.14, w * 0.88, h * 0.14 + w * 0.76], bright)
			d.text((w / 2, h * 0.14 + w * 0.38), picture, ink, font("MaterialSymbolsSharp-Regular", w * 0.62), "mm")
			top = h * 0.72

		if words:
			write(d, (w * 0.07, top, w * 0.93, top + h * 0.13), words, ink, "Roboto-Black")
			top += h * 0.16

		while top < h * 0.93:
			d.line([(w * 0.1, top), (w * random.uniform(0.55, 0.92), top)], ink, max(1, int(h * 0.008)))
			top += h * random.choice([0.03, 0.03, 0.05])

	image = grime(sketch(width, height, draw, ground), seed + 1, 0.38)

	# torn at the edges
	x, y = grid(width, height)
	edge = np.minimum(np.minimum(x, 1 - x) * width, np.minimum(y, 1 - y) * height)
	return fade(image, edge - np.clip(hills(width, height, 10, seed + 2, 5) - 0.45, 0, 1) * min(34, width * 0.18))


# lays sheets of paper on nothing, each at a place, turned and with a shadow
def scatter(width, height, sheets):
	image = Image.new("RGBA", (width, height))

	for paper, (x, y), turn in sheets:
		paper = paper.rotate(turn, Image.BICUBIC, True)
		left, top = round(x * width - paper.width / 2), round(y * height - paper.height / 2)
		shadow = Image.new("RGBA", image.size)
		shadow.paste((0, 0, 0, 120), (left + 2, top + 3), paper.getchannel("A"))
		image.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(2)))
		whole = Image.new("RGBA", image.size)
		whole.paste(paper, (left, top))
		image.alpha_composite(whole)

	return image


POSTERS = [
	((190, 60, 40), WHITE, "TONIGHT", "music_note"), ((232, 206, 90), BLACK, "CITY RADIO", "radio"), ((60, 96, 130), WHITE, "FERRY LINE", "sailing"),
	((214, 208, 190), RED, "MISSING CAT", "pets"), ((54, 58, 60), YELLOW, "NIGHT RACE", "two_wheeler"), ((94, 134, 96), WHITE, "FRESH TEA", "local_cafe"),
	((222, 150, 60), BLACK, "CIRCUS", "festival"), ((206, 214, 216), BLUE, "WORK ABROAD", "flight"),
]


def poster(number, width, height):
	ground, ink, words, picture = POSTERS[number % len(POSTERS)]
	return sheet(width, height, ground, ink, 500 + number * 7, words, picture)


def wall_of_posters(seed):
	random = np.random.default_rng(seed)
	first = seed % len(POSTERS)
	low = [(poster(first + i, 104, 144), ((i + 0.6) / 5, random.uniform(0.4, 0.6)), random.uniform(-7, 7)) for i in range(5)]
	high = [(poster(first + 5 + i, 92, 128), ((i + 0.8) / 3.4, random.uniform(0.36, 0.64)), random.uniform(-9, 9)) for i in range(3)]
	return scatter(SIZE, 256, low + high)


# returns small sheets thrown about
def papers(width, height, count, colours, seed, size=0.2, spread=0.36, turn=180):
	random = np.random.default_rng(seed)
	sheets = []

	for i in range(count):
		high = round(height * size * random.uniform(0.7, 1.3))
		colour = colours[random.integers(len(colours))]
		sheets.append((sheet(max(8, round(high * 0.74)), high, colour, (70, 70, 74), seed + i), (random.uniform(0.5 - spread, 0.5 + spread), random.uniform(0.5 - spread, 0.5 + spread)), random.uniform(-turn, turn)))

	return scatter(width, height, sheets)


def draw_paper():
	pale = [(214, 210, 196), (196, 204, 178), (206, 200, 160), (186, 200, 208)]
	bills = [(170, 208, 160), (226, 222, 120), (170, 200, 214), (226, 224, 212)]
	return {
		"posters1": wall_of_posters(600),
		"posters2": wall_of_posters(611),
		"posters3": wall_of_posters(622),
		"poster_tall1": poster(4, 256, SIZE),
		"poster_tall2": poster(2, 256, SIZE),
		"poster_wide": grime(pile(SIZE, 256, (poster(7, 170, 256), (0.0, 0, 0.334, 1)), (poster(1, 170, 256), (0.333, 0, 0.334, 1)), (poster(0, 170, 256), (0.666, 0, 0.334, 1))), 641),
		"poster_square": scatter(256, 256, [(poster(3, 170, 230), (0.5, 0.5), 2)]),
		"notices": papers(256, 256, 8, pale, 651, 0.42, 0.28, 7),
		"bills": papers(SIZE, 256, 34, bills, 661, 0.24, 0.42, 9),
		"papers": papers(SIZE, SIZE, 16, pale, 671, 0.22),
	}


# signs

# returns a sign with a heading and lines below, in the lower part of a square like gmod's
def sign(heading, lines, ground, band, ink, seed, top=0.3, bottom=0.99, icon=None):
	def draw(d, w, h):
		high = (bottom - top) * h
		y = top * h
		d.rounded_rectangle([0, y, w, y + high], w // 60, ink)
		d.rounded_rectangle([w * 0.015, y + w * 0.015, w * 0.985, y + high - w * 0.015], w // 70, ground)
		d.rounded_rectangle([w * 0.05, y + high * 0.05, w * 0.95, y + high * 0.36], w // 30, band)
		write(d, (w * 0.12, y + high * 0.08, w * 0.88, y + high * 0.33), heading, WHITE if sum(band) < 330 else BLACK, "Roboto-Black")
		right = 0.7 if icon else 0.95

		for i, line in enumerate(lines):
			step = high * 0.58 / len(lines)
			write(d, (w * 0.05, y + high * 0.39 + i * step + step * 0.08, w * right, y + high * 0.39 + (i + 0.92) * step), line, ink, "Roboto-Bold")

		if icon:
			d.text((w * 0.83, y + high * 0.68), icon, ink, font("MaterialSymbolsSharp-Regular", w * 0.26), "mm")

	image = grime(sketch(256, 256, draw), seed)
	rust = blend(hills(256, 256, 20, seed + 5), (70, 36, 20), (126, 72, 38), np.clip((hills(256, 256, 7, seed + 6, 5) - 0.68) * 8, 0, 1) * np.array(image.getchannel("A")) / 255)
	image.alpha_composite(rust)
	return image


# returns a square or round sign with a symbol
def plate(icon, ground, ink, seed, words=None, rim=None):
	def draw(d, w, h):
		d.rounded_rectangle([0, 0, w, h], w // 20, rim or ink)
		d.rounded_rectangle([w * 0.03, h * 0.03, w * 0.97, h * 0.97], w // 24, ground)
		d.text((w / 2, h * (0.4 if words else 0.52)), icon, ink, font("MaterialSymbolsSharp-Regular", h * (0.62 if words else 0.85)), "mm")

		if words:
			write(d, (w * 0.08, h * 0.76, w * 0.92, h * 0.92), words, ink, "Roboto-Bold")

	return grime(wear(sketch(256, 256, draw), 0.08, seed), seed + 1)


# returns a company's name painted on a wall long ago
def lettering(name, below, colour, seed, height=128, ground=None):
	def draw(d, w, h):
		if ground:
			d.rectangle([0, 0, w, h], ground)

		write(d, (w * 0.02, h * 0.08, w * 0.98, h * 0.66), name, colour, "Roboto-Black")
		write(d, (w * 0.14, h * 0.72, w * 0.86, h * 0.94), below, colour, "RobotoCondensed-Bold")

	return wear(sketch(SIZE, height, draw), 0.22, seed)


def star():
	points = [(0.5 + np.sin(i * np.pi / 5) * (0.48 if i % 2 == 0 else 0.19), 0.52 - np.cos(i * np.pi / 5) * (0.48 if i % 2 == 0 else 0.19)) for i in range(10)]
	return wear(sketch(256, 256, lambda d, w, h: d.polygon([(x * w, y * h) for x, y in points], RED)), 0.24, 741)


def draw_signs():
	grey = (196, 196, 192)
	return {
		"sign_danger1": sign("DANGER", ["LIVE CABLES", "KEEP CLEAR"], WHITE, RED, BLACK, 701, icon="bolt"),
		"sign_danger2": sign("DANGER", ["TOXIC WASTE", "DO NOT ENTER"], YELLOW, RED, BLACK, 706, icon="skull"),
		"sign_danger3": sign("DANGER", ["STAFF WITH", "A PERMIT ONLY"], WHITE, RED, BLACK, 711),
		"sign_caution": sign("CAUTION", ["WEAR A MASK", "IN THIS AREA"], YELLOW, BLACK, BLACK, 716, icon="masks"),
		"sign_notice": sign("NOTICE", ["PRIVATE AREA", "STAFF ONLY"], WHITE, RED, BLACK, 721, 0, 0.77),
		"sign_trespass": sign("KEEP OUT", ["PRIVATE LAND", "NO LOITERING"], (178, 34, 32), (110, 18, 18), WHITE, 726, 0.18, 0.82),
		"sign_parking": sign("PARKING", ["PERMITS ONLY", "OTHERS WILL", "BE TOWED"], WHITE, RED, RED, 731, 0.02, 0.97).resize((160, 256)).transform((256, 256), Image.EXTENT, (-48, 0, 208, 256)),
		"sign_way": plate("directions_run", GREEN, (222, 226, 170), 736),
		"sign_stairs": plate("stairs", GREEN, WHITE, 737),
		"sign_ears": plate("hearing", (216, 200, 90), BLUE, 738, "PROTECT EARS"),
		"sign_block": wear(sketch(256, 256, lambda d, w, h: (d.rectangle([0, 0, w, h], (34, 34, 36)), d.rectangle([w * 0.05, h * 0.05, w * 0.95, h * 0.95], outline=grey, width=w // 80), write(d, (w * 0.1, h * 0.1, w * 0.9, h * 0.22), "CELL BLOCK", grey), write(d, (w * 0.12, h * 0.3, w * 0.88, h * 0.9), "C7", grey, "Roboto-Black"))), 0.16, 739),
		"lettering_dark": lettering("HOLLIS & SONS", "TIMBER AND TOOLS", (44, 44, 46), 751, 256),
		"lettering_pale": lettering("RIVERSIDE GLASS", "SINCE 1931", (186, 188, 190), 752),
		"lettering_boxed": lettering("OAKLEY BROS.", "QUALITY YOU KNOW", (150, 60, 56), 753, 128, (158, 164, 172)),
		"star": star(),
	}


# metal set into walls and floors

RUST, IRON, ALLOY = (116, 74, 46), (92, 88, 82), (150, 152, 150)


# shades a flat drawing as if lit from above, by how high each part is
def emboss(height, colour, alpha, seed, rust=0.4, depth=5.0):
	high, wide = height.shape
	soft = np.array(Image.fromarray((height * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1.2))) / 255
	slope = (np.roll(soft, 1, 0) - np.roll(soft, -1, 0)) * -depth * 0.3 + (np.roll(soft, 1, 1) - np.roll(soft, -1, 1)) * -depth * 0.12
	light = (0.25 + 0.75 * soft) * (0.72 + hills(wide, high, 24, seed) * 0.45) + slope * 0.35
	spots = np.clip((hills(wide, high, 6, seed + 3, 5) - 1 + rust) * 5, 0, 1)[..., None]
	base = np.array(colour, float) * (1 - spots) + np.array(RUST, float) * spots
	pixels = np.concatenate([np.clip(base * light[..., None], 0, 255), np.clip(alpha, 0, 1)[..., None] * 255], axis=2)
	return Image.fromarray(pixels.astype(np.uint8), "RGBA")


# returns how high a drawing in greys stands, as a grid
def relief(width, height, draw):
	image = Image.new("L", (width * SCALE, height * SCALE))
	draw(ImageDraw.Draw(image), width * SCALE, height * SCALE)
	return np.array(image.resize((width, height), Image.BOX)) / 255


def cover(seed, colour, rust, holes=None, lattice=0, bumps=False, side=256):
	x, y = grid(side)
	away = np.hypot(x - 0.5, y - 0.5) * 2
	height = np.where(away > 0.86, 0.9, 0.7)
	height = np.where(np.abs(away - 0.86) < 0.015, 0.15, height)

	if bumps:
		height = np.where((away < 0.8) & ((np.floor(x * 26) + np.floor(y * 26)) % 2 > 0), 0.95, height)

	if holes == "slots":
		slots = (np.abs(x * 14 % 1 - 0.5) < 0.27) & (np.abs(y - 0.5) > 0.03) & (away < 0.76)
		height = np.where(slots, 0.0, height)

	if holes == "mesh":
		height = np.where((np.abs(x * lattice % 1 - 0.5) < 0.33) & (np.abs(y * lattice % 1 - 0.5) < 0.33) & (away < 0.78), 0.0, height)

	return emboss(height, colour, (1 - away) * side / 3, seed, rust)


def draw_metal():
	def grate(d, w, h):
		d.rectangle([0, 0, w, h * 0.75], 170)
		for row in range(2):
			for i in range(9):
				left = w * (0.07 + i * 0.098)
				d.rounded_rectangle([left, h * (0.06 + row * 0.33), left + w * 0.06, h * (0.35 + row * 0.33)], w // 40, 0)

	def lid(d, w, h):
		d.rounded_rectangle([0, h * 0.33, w, h], w // 40, 220)
		d.rounded_rectangle([w * 0.03, h * 0.36, w * 0.97, h * 0.97], w // 50, 150)
		for i in range(18):
			for j in range(11):
				x, y = w * (0.06 + i * 0.052), h * (0.4 + j * 0.052)
				turn = (i + j) % 2
				d.line([(x - w * 0.014, y + (h * 0.014 if turn else -h * 0.014)), (x + w * 0.014, y - (h * 0.014 if turn else -h * 0.014))], 235, w // 90)

	def hatch(d, w, h):
		d.rounded_rectangle([0, 0, w, h], w // 3, 150)
		d.rounded_rectangle([w * 0.13, h * 0.07, w * 0.87, h * 0.93], w // 4, 205)
		for i in range(26):
			turn = i * np.pi / 13
			x, y = w * (0.5 + 0.435 * np.clip(np.cos(turn) * 1.12, -1, 1)), h * (0.5 + 0.465 * np.clip(np.sin(turn) * 1.05, -1, 1))
			d.ellipse([x - w * 0.02, y - w * 0.02, x + w * 0.02, y + w * 0.02], 255)
		d.rectangle([w * 0.38, h * 0.42, w * 0.62, h * 0.47], 90)

	def louvres(d, w, h):
		d.rectangle([w * 0.06, h * 0.04, w * 0.94, h * 0.96], 200)
		for i in range(11):
			top = h * (0.09 + i * 0.076)
			for step in range(8):
				d.rectangle([w * 0.13, top + step * h * 0.0075, w * 0.87, top + (step + 1) * h * 0.0075], 30 + step * 26)

	def panel(d, w, h):
		d.rectangle([w * 0.1, h * 0.1, w * 0.9, h * 0.9], 225)
		for i in range(4):
			for j in range(22):
				left, top = w * (0.15 + i * 0.18), h * (0.15 + j * 0.032)
				d.rectangle([left, top, left + w * 0.155, top + h * 0.016], 40)

	def frame(d, w, h):
		d.rectangle([0, 0, w, h], 220)
		d.rectangle([w * 0.05, h * 0.05, w * 0.95, h * 0.95], 0)

	x, y = grid(256)
	away, turn = np.hypot(x - 0.5, y - 0.5) * 2, np.arctan2(y - 0.5, x - 0.5)
	blade = (turn * 11 / (2 * np.pi) + away * 0.35) % 1
	fan = np.where(away < 0.16, 0.95, np.where(away < 0.84, 0.08 + 0.6 * blade * (blade < 0.72), 0.85))
	dots = np.where((np.hypot((x * 40) % 1 - 0.5, (y * 40) % 1 - 0.5) < 0.3) & (away < 0.76), 0.05, 0.75)
	pane = np.where((np.abs((x - 0.5) * 5 % 1 - 0.5) > 0.43) | (np.abs((y - 0.5) * 5 % 1 - 0.5) > 0.43), 0.7, 0.3)
	solid = lambda draw, w=256, h=256: (relief(w, h, draw), (relief(w, h, draw) > 0.02).astype(float))
	flat, cut = np.ones((256, 256)), (y < 0.75).astype(float)
	grille, lidded, wall = relief(256, 256, grate), solid(lid), solid(louvres, 128, 256)
	door, blinds, trim = solid(hatch, 128, 256), solid(panel), solid(frame)
	pipe = relief(256, 256, lambda d, w, h: (d.ellipse([w * 0.02, h * 0.02, w * 0.98, h * 0.98], 220), d.ellipse([w * 0.14, h * 0.14, w * 0.86, h * 0.86], 0)))
	mesh = np.where((pipe < 0.02) & ((np.abs(x * 30 % 1 - 0.5) > 0.36) | (np.abs(y * 30 % 1 - 0.5) > 0.36)), 0.35, pipe)
	edge = (1 - away) * 85

	outlet = Image.new("RGBA", (256, SIZE))
	outlet.alpha_composite(drip(256, SIZE, (58, 48, 34), 811, 1.6, 0.17))
	outlet.alpha_composite(emboss(pipe, (150, 142, 130), edge, 812, 0.35).resize((112, 112), Image.LANCZOS), (72, 4))

	return {
		"grate_square": emboss(grille, IRON, cut, 801, 0.4),
		"grate_round": cover(802, IRON, 0.55, "slots"),
		"grate_mesh": cover(803, IRON, 0.45, "mesh", 13),
		"manhole": cover(804, (128, 124, 116), 0.3, bumps=True),
		"lid": emboss(lidded[0], (150, 144, 132), lidded[1], 805, 0.3),
		"hatch": emboss(door[0], (92, 98, 88), door[1], 806, 0.25),
		"vent": emboss(wall[0], (164, 160, 150), wall[1], 807, 0.28),
		"vent_panel": emboss(blinds[0], (206, 202, 186), blinds[1], 808, 0.12),
		"fan": emboss(fan, (104, 104, 98), edge, 809, 0.3),
		"speaker": emboss(dots, ALLOY, edge, 810, 0.12),
		"drain": emboss(mesh, (150, 142, 130), edge, 813, 0.45),
		"drain_outlet": outlet,
		"frame": emboss(trim[0], (176, 176, 170), trim[1], 814, 0.1),
		"window_round": emboss(np.where(away > 0.72, 0.85 - np.abs(away - 0.84) * 2, pane), (120, 100, 84), edge, 815, 0.2),
	}


# dirt and damage

# returns what has run down from the top of a wall
def drip(width, height, colour, seed, amount=0.6, spread=0.5):
	x, y = grid(width, height)
	strip = noise(SIZE, 14, seed, 3)[7, :]
	reach = np.interp(x[0] * SIZE, np.arange(SIZE), strip)[None, :]
	fall = np.clip((0.25 + reach * 0.9 - y) * 2.2, 0, 1)
	streaks = np.interp(x[0] * SIZE, np.arange(SIZE), noise(SIZE, 48, seed + 5, 2)[3, :])[None, :]
	side = np.clip((spread - np.abs(x - 0.5)) * 7, 0, 1)
	return blend(hills(width, height, 10, seed + 6), [part * 0.6 for part in colour], colour, fall * side * (0.35 + streaks * 0.75) * amount * (0.6 + 0.5 * hills(width, height, 12, seed + 7)))


# returns a patch that is ragged all around, by how hard its edge is
def patch(dark, light, seed, hard=4.0, width=SIZE, height=SIZE, reach=1.0, amount=1.0, grain=40, cells=5):
	x, y = grid(width, height)
	away = np.hypot(x * 2 - 1, y * 2 - 1) / reach
	solid = np.clip((1.02 - away - (hills(width, height, cells, seed, 6) - 0.3) * 0.95) * hard, 0, 1)
	fine = hills(width, height, grain, seed + 9, 3) * 0.65 + hills(width, height, 8, seed + 19) * 0.35
	return blend(np.clip((fine - 0.5) * 1.7 + 0.5, 0, 1), dark, light, solid * amount)


# returns a strip of dirt along a road
def track(dark, light, seed, amount=0.9, width=0.45, rows=True, fades=False):
	x, y = grid(SIZE)
	fine = hills(SIZE, SIZE, 48, seed, 3) * 0.7 + hills(SIZE, SIZE, 6, seed + 9) * 0.3
	solid = np.clip((width - np.abs(x - 0.5)) * 9 - hills(SIZE, SIZE, 8, seed + 4, 5) * 1.6 + 0.4, 0, 1)

	if rows:
		solid = solid * (0.55 + 0.45 * np.interp(x[0] * SIZE, np.arange(SIZE), noise(SIZE, 10, seed + 5, 3)[9, :])[None, :] * 1.5)

	if fades:
		solid = solid * np.clip(y * 3 - hills(SIZE, SIZE, 8, seed + 6, 5) * 1.2, 0, 1)

	return blend(np.clip((fine - 0.5) * 1.8 + 0.5, 0, 1), dark, light, solid * amount)


# returns stones lying close together, thinning out towards the sides
def gravel(seed, fades=False):
	random = np.random.default_rng(seed)

	def draw(d, w, h):
		for _ in range(9000):
			x, y, size, light = random.random(), random.random(), random.uniform(0.004, 0.011), random.uniform(0.5, 1.15)

			if min(x, 1 - x) < random.random() * 0.09 or fades and y < random.random() * 0.4:
				continue

			d.ellipse([(x - size) * w, (y - size * 0.72 + 0.004) * h, (x + size) * w, (y + size * 0.72 + 0.004) * h], (44, 40, 36))
			d.ellipse([(x - size) * w, (y - size * 0.72) * h, (x + size) * w, (y + size * 0.72) * h], tuple(int(part * light) for part in (142, 130, 112)))

	return sketch(SIZE, SIZE, draw)


# returns litter: cans, wrappers, scraps and leaves on a bed of dirt
def litter(width, height, count, seed, bed=0.7):
	random = np.random.default_rng(seed)
	image = patch((40, 38, 36), (92, 86, 78), seed, 2.0, width, height, 1.1, bed) if bed else Image.new("RGBA", (width, height))
	colours = [(198, 196, 188), (172, 172, 168), (186, 180, 164), (146, 128, 102), (116, 96, 72), (92, 84, 74), (134, 72, 62), (104, 118, 130), (176, 164, 124), (96, 100, 80)]

	def draw(d, w, h):
		for _ in range(count):
			x, y = np.clip(random.normal(0.5, 0.21), 0.04, 0.96) * w, np.clip(random.normal(0.5, 0.21), 0.04, 0.96) * h
			size, turn, light = min(w, h) * random.uniform(0.008, 0.042), random.random() * 6.3, random.uniform(0.6, 1)
			colour = tuple(int(part * light) for part in colours[random.integers(len(colours))])
			corners = [(x + np.cos(turn + i * 1.26) * size * random.uniform(0.5, 1.1), y + np.sin(turn + i * 1.26) * size * random.uniform(0.4, 0.8)) for i in range(5)]
			d.polygon([(px + size * 0.12, py + size * 0.2) for px, py in corners], (20, 20, 20))
			d.polygon(corners, colour)
			d.line([corners[0], corners[2]], tuple(int(part * 0.7) for part in colour), max(1, int(size * 0.08)))

	image.alpha_composite(sketch(width, height, draw))
	return image


# returns a hole in the plaster with what is under it, lit at its edge
def damage(under, seed, width=SIZE, height=SIZE, cells=4):
	x, y = grid(width, height)
	depth = (1.0 - np.hypot(x * 2 - 1, y * 2 - 1) - (hills(width, height, cells, seed, 6) - 0.35) * 1.4) * 10
	image = fade(under.resize((width, height)), depth * 2)
	rim = np.clip(1 - np.abs(depth - 0.7), 0, 1)
	return shade(image, 1 - 0.5 * np.clip(1.6 - depth, 0, 1) + rim * 0.75)


def bricks(seed):
	x, y = grid(SIZE)
	row = (y * 16).astype(int)
	along = x * 8 + row % 2 * 0.5
	tone = np.random.default_rng(seed).random((16, 9))[row, along.astype(int) % 9]
	is_mortar = ((along % 1 < 0.05) | (y * 16 % 1 < 0.12)).astype(float)
	wall = blend(tone * 0.6 + hills(SIZE, SIZE, 32, seed) * 0.4, (108, 52, 40), (172, 98, 76))
	wall.alpha_composite(blend(hills(SIZE, SIZE, 32, seed + 1), (120, 112, 102), (168, 160, 148), is_mortar))
	return wall


# returns drops and a pool of something, denser in the middle
def splash(dark, light, count, seed, width=256, height=256, stretch=1.0):
	random = np.random.default_rng(seed)
	image = patch(dark, light, seed, 9, width, height, 0.62)

	def draw(d, w, h):
		for _ in range(count):
			turn, away, size = random.random() * 6.3, abs(random.normal(0.18, 0.14)) + 0.05, random.uniform(0.002, 0.016)
			x, y = w * (0.5 + np.cos(turn) * away), h * (0.5 + np.sin(turn) * away)
			end = (x + np.cos(turn) * w * size * 3 * stretch, y + np.sin(turn) * h * size * 3 * stretch)
			d.line([(x, y), end], light, max(1, int(w * size)))
			d.ellipse([x - w * size, y - h * size, x + w * size, y + h * size], dark)

	image.alpha_composite(sketch(width, height, draw))
	return image


def tyres():
	def draw(d, w, h):
		for side in (0.3, 0.62):
			for i in range(46):
				x = w * (0.04 + i * 0.02)
				y = h * (side + 0.05 * np.sin(i / 14))
				d.polygon([(x, y), (x + w * 0.012, y), (x + w * 0.02, y + h * 0.07), (x + w * 0.008, y + h * 0.07)], (20, 20, 20))
				d.polygon([(x + w * 0.008, y + h * 0.08), (x + w * 0.02, y + h * 0.08), (x + w * 0.012, y + h * 0.15), (x, y + h * 0.15)], (20, 20, 20))

	x, _ = grid(SIZE, 256)
	return fade(wear(sketch(SIZE, 256, draw), 0.25, 871), 0.75 * np.clip(np.minimum(x, 1 - x) * 5, 0, 1))


def draw_dirt():
	x, _ = grid(128, 64)
	rock = blend(hills(SIZE, SIZE, 20, 901, 5), (92, 86, 78), (176, 168, 154))
	return {
		"track": track((62, 56, 50), (142, 134, 122), 821, 0.8),
		"track_end": track((62, 56, 50), (142, 134, 122), 821, 0.8, fades=True),
		"track_sand": track((38, 42, 40), (84, 88, 80), 826, 0.75),
		"road_dirt": track((46, 40, 34), (134, 122, 106), 831, 0.95, 0.3, False),
		"road_dirt_end": track((46, 40, 34), (134, 122, 106), 831, 0.95, 0.3, False, True),
		"gravel": gravel(836),
		"gravel_end": gravel(836, True),
		"dirt": patch((38, 34, 32), (96, 88, 80), 841, 2.2, amount=0.9),
		"smudge": patch((26, 26, 26), (58, 56, 54), 846, 0.9, reach=0.95, amount=0.6),
		"snow": patch((196, 206, 218), (250, 252, 255), 851, 1.6),
		"rock": patch((70, 66, 58), (150, 142, 126), 856, 3, grain=14),
		"litter1": litter(SIZE, SIZE, 170, 861),
		"litter2": litter(SIZE, SIZE, 210, 862, 0.9),
		"litter_loose": litter(SIZE, SIZE, 60, 863, 0),
		"litter_strip": litter(128, SIZE, 120, 864, 0.8),
		"tyres": tyres(),
		"stain1": drip(SIZE, SIZE, (92, 78, 62), 881, 0.8),
		"stain2": drip(SIZE, SIZE, (70, 72, 62), 882, 0.65),
		"stain_narrow": drip(128, SIZE, (92, 72, 54), 883, 0.8, 0.4),
		"stain_blot": patch((66, 62, 44), (128, 118, 90), 884, 1.6, 256, 256, 0.9, 0.6),
		"puddle": patch((20, 24, 28), (46, 52, 58), 885, 3, reach=0.85, amount=0.7, grain=4),
		"burn": patch((8, 8, 8), (32, 30, 28), 886, 1.2, amount=0.85),
		"splash": splash((82, 78, 60), (112, 106, 84), 60, 887),
		"blood1": splash((58, 4, 4), (104, 10, 8), 190, 888),
		"blood2": splash((58, 4, 4), (104, 10, 8), 260, 889, 256, 256, 2.4),
		"blood_smear": track((50, 4, 4), (110, 14, 10), 890, 0.9, 0.3).transpose(Image.ROTATE_90).resize((SIZE, 128)),
		"hole_concrete": damage(rock, 891),
		"hole_concrete_wide": damage(rock, 892, SIZE, 256),
		"hole_brick": damage(bricks(893), 894),
		"hole_brick_wide": damage(bricks(893), 896, SIZE, 256),
		"edge": blend(np.zeros((64, 128)), (0, 0, 0), (0, 0, 0), x * 0.75),
	}


# plants and cloth

# returns ivy that hangs from the top, or climbs from the bottom
def ivy(seed, count, climbs=False, width=SIZE):
	random = np.random.default_rng(seed)
	image = Image.new("RGBA", (width * SCALE, SIZE * SCALE))
	d = ImageDraw.Draw(image)
	w, h = image.size

	for strand in range(count):
		start = random.uniform(0.02, 0.98)
		length = random.uniform(0.18, 0.5) if random.random() < 0.72 else random.uniform(0.6, 0.95)

		if climbs:
			length = random.uniform(0.75, 1) * (0.2 + 0.75 * max(np.exp(-((start - 0.32) / 0.13) ** 2), 0.5 * np.exp(-((start - 0.8) / 0.1) ** 2)))

		drift = random.uniform(-0.05, 0.05)
		steps = int(length * 58)

		for step in range(steps):
			along = step / max(1, steps)
			across = w * (start + drift * along + 0.012 * np.sin(step * 0.6 + strand))
			down = h * (1 - length * along if climbs else length * along)
			d.line([(across, down), (across + w * 0.004, down + h * 0.018)], TWIG, SCALE * 2)

			for _ in range(3 if along < 0.7 else 2):
				light = np.clip(strand / count * 0.55 + random.random() * 0.4 - along * 0.1, 0, 1)
				colour = mix(LEAF_DARK, LEAF_LIGHT, light) if random.random() > 0.05 else (136, 92, 44)
				place = (across + random.normal(0, w * 0.018), down + random.normal(0, h * 0.012))
				leaf(d, place, np.pi / 2 + random.normal(0, 0.8), h * random.uniform(0.028, 0.045), colour)

	small = np.array(image.convert("RGBa").resize((width, SIZE), Image.BOX).convert("RGBA"))
	small[small[..., 3] < 8, :3] = mix(LEAF_DARK, LEAF_LIGHT, 0.4)
	return Image.fromarray(small, "RGBA")


# returns a woven rug whose pattern mirrors to both sides
def rug(width, height, ground, border, thread, seed):
	random = np.random.default_rng(seed)
	x, y = grid(width, height)
	px, py = np.abs(x - 0.5) * width, np.abs(y - 0.5) * height
	edge = np.minimum(width / 2 - px, height / 2 - py)
	colour = np.broadcast_to(np.array(ground, float), (height, width, 3)).copy()
	diamond = (px + py) % 64
	colour[diamond < 5] = thread
	colour[(diamond > 28) & (diamond < 36) & (np.abs(px - py) % 32 < 12)] = border
	middle = px / width * 2 + py / height * 2
	colour[(middle < 0.5)] = border
	colour[(middle < 0.44) & ((px + py) % 24 > 5)] = ground
	colour[middle < 0.14] = thread
	band = edge < 52
	colour[band] = border
	colour[band & ((np.where(px / width > py / height, y * height, x * width) % 32 - 16) ** 2 + (edge - 30) ** 2 < 90)] = thread
	colour[(np.abs(edge - 52) < 3) | (np.abs(edge - 12) < 3)] = thread
	light = 0.62 + random.random((height, width)) * 0.22 + hills(width, height, 6, seed) * 0.25
	fringe = (x * width < 10) | (x * width > width - 10)
	colour[fringe] = (190, 180, 156)
	alpha = np.where(fringe, (y * height % 7 > 2), 1.0)
	return Image.fromarray(np.concatenate([np.clip(colour * light[..., None], 0, 255), alpha[..., None] * 255], axis=2).astype(np.uint8), "RGBA")


def draw_cloth():
	return {
		"ivy_hanging1": ivy(1001, 90),
		"ivy_hanging2": ivy(1002, 64),
		"ivy_climbing": ivy(1003, 120, True),
		"rug_green": rug(SIZE, 256, (38, 54, 34), (74, 34, 24), (156, 130, 82), 1011),
		"rug_red": rug(SIZE, 256, (104, 24, 26), (70, 18, 22), (150, 98, 72), 1012),
		"rug_blue": rug(SIZE, SIZE, (40, 50, 84), (118, 40, 34), (196, 178, 140), 1013),
	}


DRAWN = (draw_road, draw_graffiti, draw_paper, draw_signs, draw_metal, draw_dirt, draw_cloth)


def save(number):
	for name, image in DRAWN[number]().items():
		image.save(Path(sys.argv[1]) / f"{name}.png", optimize=True)


def main():
	Path(sys.argv[1]).mkdir(parents=True, exist_ok=True)

	with ProcessPoolExecutor(4, initializer=sys.argv.__setitem__, initargs=(slice(None), sys.argv)) as pool:
		list(pool.map(save, range(len(DRAWN))))


if __name__ == "__main__":
	main()
