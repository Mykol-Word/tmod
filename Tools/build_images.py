"""draws the surfaces players put on what they build, for gmod's own whose files no server sends

usage: build_images.py <output folder>
"""

import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

from material_images import grid, noise

SIZE = 512
DARK = (30, 31, 33)


# returns an image of a colour made lighter or darker by a grid, where 1 is as it is
def tint(colour, light, alpha=None):
	pixels = np.array(colour, float) * light[..., None] if len(np.shape(colour)) == 1 else colour * light[..., None]
	solid = np.ones(light.shape) if alpha is None else alpha
	return Image.fromarray(np.concatenate([np.clip(pixels, 0, 255), np.clip(solid, 0, 1)[..., None] * 255], axis=2).round().astype(np.uint8), "RGBA")


# returns two colours mixed by a grid of shares
def mix(first, second, share):
	share = np.clip(share, 0, 1)[..., None]
	return np.array(first, float) * (1 - share) + np.array(second, float) * share


# returns a grid of light for a surface lit from above, given how high it is
def relief(height, depth=1.0):
	down = np.roll(height, -1, 0) - np.roll(height, 1, 0)
	across = np.roll(height, -1, 1) - np.roll(height, 1, 1)
	return 1 + (down + across * 0.5) * depth


# returns how far each place is from the nearest line of a repeating grid, in pixels
def seams(across, down, shift=0.0):
	x, y = grid(SIZE)
	row = np.floor(y * down)
	x = (x + row * shift) * across % 1
	y = y * down % 1
	return np.minimum(np.minimum(x, 1 - x) * SIZE / across, np.minimum(y, 1 - y) * SIZE / down)


# returns fine scratches that run along one way
def brushed(seed, along=1, strength=0.16):
	lines = np.random.default_rng(seed).random((SIZE, SIZE))
	blur = np.array(Image.fromarray((lines * 255).astype(np.uint8)).resize((SIZE // 32 if along else SIZE, SIZE if along else SIZE // 32), Image.BOX).resize((SIZE, SIZE), Image.BICUBIC)) / 255
	return 1 + (blur - 0.5) * strength * 4


def steel(colour, seed, along=1, stains=0.16):
	return tint(colour, brushed(seed, along, 0.1) * (1 - stains / 2 + noise(SIZE, 5, seed + 1) * stains))


def concrete(colour, seed, line=None, streaks=0.05):
	light = 0.86 + noise(SIZE, 5, seed, 5) * 0.14 + noise(SIZE, 64, seed + 7, 2) * 0.1
	light *= brushed(seed + 3, 0, streaks)

	if line is not None:
		light = np.where(line < 1.6, light * 0.6, np.where(line < 3, light * 1.08, light))

	return tint(colour, light)


# returns planks, each with its own shade, grain and knots
def planks(colour, count, seed, is_flat=False, knots=0, gap=0.45, spread=0.24):
	x, y = grid(SIZE)
	random = np.random.default_rng(seed)
	number = np.minimum((x * count).astype(int), count - 1)
	tone = 1 - spread / 2 + random.random(count)[number] * spread
	bend = noise(SIZE, 3, seed + 1, 2) * 5 + random.random(count)[number] * 30
	rings = np.zeros((SIZE, SIZE))

	for _ in range(knots):
		kx, ky = (random.integers(count) + random.uniform(0.25, 0.75)) / count, random.random()
		away = np.hypot((x - kx) * 2.2, np.minimum(np.abs(y - ky), 1 - np.abs(y - ky)))
		rings += np.clip(1 - away / 0.035, 0, 1) * 0.55
		bend += np.exp(-(away / 0.06) ** 2) * 2.4

	grain = np.sin((x * 46 + bend) * 6.28) * 0.5 + 0.5
	light = tone * (0.86 + grain * 0.13 + noise(SIZE, 48, seed + 2, 2) * 0.12) * (1 - np.clip(rings, 0, 0.6))
	edge = np.minimum(x * count % 1, 1 - x * count % 1) * SIZE / count
	image = tint(colour, np.where(edge < 1.6, light * gap, np.where(edge < 3.2, light * 0.82, light)))
	return image.transpose(Image.ROTATE_90) if is_flat else image


def bricks():
	x, y = grid(SIZE)
	rows, across = 24, 8
	row = (y * rows).astype(int)
	along = x * across + row % 2 * 0.5
	random = np.random.default_rng(3)
	tone = random.random((rows, across))[row, along.astype(int) % across]
	hue = random.random((rows, across))[row, along.astype(int) % across]
	edge = np.minimum(np.minimum(along % 1, 1 - along % 1) * SIZE / across, np.minimum(y * rows % 1, 1 - y * rows % 1) * SIZE / rows)
	rough = noise(SIZE, 48, 4, 3)
	brick = mix((132, 72, 58), (170, 104, 84), hue) * (0.72 + tone * 0.3 + rough * 0.24)[..., None]
	mortar = np.array((150, 140, 128), float) * (0.75 + rough * 0.3)[..., None]
	pixels = np.where((edge < 1.6)[..., None], mortar, brick)
	return tint(pixels, 0.88 + noise(SIZE, 4, 9, 4) * 0.2)


# returns cells of random shape in two shades, as in stone chips
def chips(first, second, count, seed, gap, line=None):
	random = np.random.default_rng(seed)
	points = random.random((count, 2))
	x, y = grid(SIZE)
	near, next_near, which = np.full((SIZE, SIZE), 9.0), np.full((SIZE, SIZE), 9.0), np.zeros((SIZE, SIZE), int)

	# only what is close to a point can be nearest to it
	reach = 3.2 / np.sqrt(count)

	for number, (px, py) in enumerate(points):
		columns = (np.arange(int((px - reach) * SIZE), int((px + reach) * SIZE)) % SIZE)
		rows = (np.arange(int((py - reach) * SIZE), int((py + reach) * SIZE)) % SIZE)
		part = np.ix_(rows, columns)
		across, down = np.abs(x[part] - px), np.abs(y[part] - py)
		away = np.hypot(np.minimum(across, 1 - across), np.minimum(down, 1 - down))
		closer = away < near[part]
		next_near[part] = np.where(closer, near[part], np.minimum(next_near[part], away))
		near[part] = np.where(closer, away, near[part])
		which[part] = np.where(closer, number, which[part])

	shade = random.random(count)[which]
	edge = (next_near - near) * SIZE
	pixels = mix(second, first, np.clip((edge - gap) * 0.7, 0, 1)) * (0.84 + shade * 0.26)[..., None]
	light = 0.92 + noise(SIZE, 32, seed + 1, 2) * 0.12
	return tint(pixels, light if line is None else np.where(line < 2, light * 0.3, light))


# returns a mosaic of blocks of all sizes, like the parts of a circuit seen from above
def circuit(colour, seed):
	random = np.random.default_rng(seed)
	image = Image.new("RGB", (SIZE * 2, SIZE * 2), tuple(int(part * 0.72) for part in colour))
	d = ImageDraw.Draw(image)

	for _ in range(1500):
		wide, high = random.integers(8, 74), random.integers(6, 40)
		wide, high = (wide, high) if random.random() < 0.5 else (high, wide)
		left, top = random.integers(0, SIZE * 2, 2)
		light = random.choice([0.16, 0.5, 0.8, 1.0, 1.15, 1.6])
		shade = tuple(min(255, int(part * light + max(0, light - 1) * 90)) for part in colour)

		for dx in (0, -SIZE * 2):
			for dy in (0, -SIZE * 2):
				d.rectangle([left + dx, top + dy, left + dx + wide, top + dy + high], shade)

				if light < 0.4:
					d.line([left + dx + wide / 2, top + dy, left + dx + wide / 2, top + dy + high * 2.4], shade, 5)

	return image.resize((SIZE, SIZE), Image.BOX).convert("RGBA")


# returns raised lozenges, each second one turned
def tread(colour, count, seed, frame=False):
	x, y = grid(SIZE)
	turned = ((x * count).astype(int) + (y * count).astype(int)) % 2
	across, down = x * count % 1 - 0.5, y * count % 1 - 0.5
	along, side = np.where(turned, across + down, across - down), np.where(turned, across - down, across + down)
	height = np.clip(1.4 - (along / 0.6) ** 2 - (side / 0.17) ** 2, 0, 1)
	light = relief(height, 0.5) * (0.8 + height * 0.18 + noise(SIZE, 6, seed) * 0.16)

	if frame:
		edge = np.minimum(np.minimum(x, 1 - x), np.minimum(y, 1 - y)) * SIZE
		light = np.where(edge < 26, relief(np.clip(edge / 8, 0, 1) * np.clip((26 - edge) / 8, 0, 1), 1.1) * 0.8, light)

	return tint(colour, light)


# returns rounded squares standing out of a plate
def waffle(colour, count, seed, gap=0.62):
	x, y = grid(SIZE)
	across, down = np.abs(x * count % 1 - 0.5) * 2, np.abs(y * count % 1 - 0.5) * 2
	height = np.clip((gap - (across ** 4 + down ** 4) ** 0.25) * 6 + 0.5, 0, 1)
	light = relief(np.array(Image.fromarray((height * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1.5))) / 255, 1.3)
	return tint(mix(colour, tuple(part * 1.12 for part in colour), height), light * (0.62 + height * 0.3 + noise(SIZE, 12, seed, 4) * 0.2))


# returns a plate with grooves that run like the lines of a circuit
def grooves(colour, seed):
	random = np.random.default_rng(seed)
	image = Image.new("L", (SIZE * 2, SIZE * 2), 200)
	d = ImageDraw.Draw(image)

	for _ in range(16):
		x, y = random.integers(0, 16, 2) * 64
		turn = random.integers(0, 8)
		points = [(x, y)]

		for _ in range(7):
			turn = (turn + random.choice([-1, 0, 1])) % 8
			step = random.choice([64, 128])
			x, y = x + round(np.cos(turn * np.pi / 4) * step), y + round(np.sin(turn * np.pi / 4) * step)
			points.append((x, y))

		for dx in (-SIZE * 2, 0, SIZE * 2):
			for dy in (-SIZE * 2, 0, SIZE * 2):
				d.line([(px + dx, py + dy) for px, py in points], 40, 11, "curve")

	height = np.array(image.resize((SIZE, SIZE), Image.BOX).filter(ImageFilter.GaussianBlur(1))) / 255
	rust = np.clip((noise(SIZE, 5, seed + 1, 5) - 0.5) * 4, 0, 1)
	return tint(mix(colour, (92, 62, 44), rust * 0.6), relief(height, 1.6) * (0.5 + height * 0.55) * (0.86 + noise(SIZE, 32, seed + 2) * 0.24))


# returns paint that has come off in places, with what is under it
def peeling(paint, under, amount, seed, cells=6):
	patches = noise(SIZE, cells, seed, 6)
	bare = np.clip((patches - 1 + amount) * 26, 0, 1)
	rim = np.clip(1 - np.abs(patches - 1 + amount) * 40, 0, 1)
	rough = noise(SIZE, 48, seed + 1, 3)
	pixels = mix(tuple(paint), tuple(under), bare) * (0.82 + rough * 0.26 + noise(SIZE, 4, seed + 2) * 0.12)[..., None]
	return tint(pixels, 1 - rim * 0.4)


def weave(colour, count, strength=0.5):
	x, y = grid(SIZE)
	column, row = (x * count).astype(int), (y * count).astype(int)
	over = (column + row) % 4 < 2
	round_ = np.where(over, np.sin((x * count % 1) * np.pi), np.sin((y * count % 1) * np.pi))
	return tint(colour, 1 - strength / 2 + round_ * strength * np.where(over, 1.15, 0.85))


def plaid():
	x, y = grid(SIZE)
	across, down = np.sin(x * 32 * np.pi) ** 8, np.sin(y * 32 * np.pi) ** 8
	threads = np.random.default_rng(5).random((SIZE, SIZE)) * 0.16
	return tint(mix((86, 88, 140), (44, 42, 88), np.clip(across * 0.6 + down * 0.6, 0, 1)), 0.86 + threads + noise(SIZE, 6, 6) * 0.14)


def newspaper():
	random = np.random.default_rng(8)
	image = Image.new("RGB", (SIZE * 2, SIZE * 2), (206, 202, 190))
	d = ImageDraw.Draw(image)
	d.rectangle([40, 34, 984, 112], (52, 50, 48))
	d.rectangle([64, 52, 700, 94], (190, 186, 176))

	for column in range(4):
		left, top = 40 + column * 240, 136

		while top < 970:
			kind = random.random()

			if kind < 0.16 and top < 760:
				d.rectangle([left, top, left + 216, top + 150], (92, 90, 88))
				d.ellipse([left + 60, top + 30, left + 150, top + 150], (150, 148, 144))
				top += 166
			elif kind < 0.3:
				d.rectangle([left, top, left + random.integers(120, 210), top + 20], (60, 58, 56))
				top += 34
			else:
				for _ in range(random.integers(6, 16)):
					d.line([left, top, left + random.integers(150, 216), top], (128, 126, 120), 4)
					top += 11

				top += 12

	return tint(np.array(image.resize((SIZE, SIZE), Image.BOX), float), 0.86 + noise(SIZE, 5, 9) * 0.2)


def stripes():
	x, y = grid(SIZE)
	paint = ((y - x) * 2 % 1) > 0.5
	worn = np.clip((noise(SIZE, 6, 2, 5) - 0.72) * 14, 0, 1)
	return tint(mix((52, 52, 58), (214, 186, 44), paint * (1 - worn * 0.7)), 0.84 + noise(SIZE, 40, 12, 3) * 0.24)


def checkers():
	x, y = grid(SIZE)
	return tint(mix((34, 34, 36), (222, 222, 218), ((x * 8).astype(int) + (y * 8).astype(int)) % 2), 0.92 + noise(SIZE, 6, 13) * 0.1)


# returns a drawing in greys made into a plate of a colour, lit as if its parts stood out
def plate(colour, seed, draw, depth=1.4):
	image = Image.new("L", (SIZE * 2, SIZE * 2), 150)
	draw(ImageDraw.Draw(image), SIZE * 2)
	height = np.array(image.resize((SIZE, SIZE), Image.BOX).filter(ImageFilter.GaussianBlur(0.8))) / 255
	return tint(colour, relief(height, depth) * (0.4 + height) * (0.88 + noise(SIZE, 6, seed, 5) * 0.2))


def hatch(d, s):
	d.rectangle([0, 0, s, s], 110)
	d.rounded_rectangle([s * 0.05, s * 0.05, s * 0.95, s * 0.95], s // 20, 40)
	d.rounded_rectangle([s * 0.065, s * 0.065, s * 0.935, s * 0.935], s // 24, 140)
	d.line([(s * 0.1, s * 0.1), (s * 0.9, s * 0.9)], 60, s // 9)
	d.line([(s * 0.1, s * 0.1), (s * 0.9, s * 0.9)], 185, s // 14)

	for i in range(2):
		for j in range(5):
			d.rectangle([s * (0.12 + i * 0.18), s * (0.8 + j * 0.022), s * (0.27 + i * 0.18), s * (0.81 + j * 0.022)], 30)


def office(d, s):
	d.rectangle([0, 0, s, s], 120)

	for i in range(64):
		d.rectangle([s * i / 64, s * 0.1, s * (i + 0.5) / 64, s * 0.8], 150)

	d.rectangle([0, 0, s, s * 0.1], 60)
	d.rectangle([0, s * 0.8, s, s], 50)
	d.rectangle([0, s * 0.82, s, s * 0.84], 190)


def console(d, s):
	d.rectangle([0, 0, s, s], 90)
	d.rectangle([s * 0.02, s * 0.04, s * 0.98, s * 0.96], 140)

	for i in range(3):
		d.rectangle([s * (0.05 + i * 0.08), s * 0.12, s * (0.11 + i * 0.08), s * 0.88], 235)
		d.rectangle([s * (0.56 + i * 0.13), s * 0.15, s * (0.64 + i * 0.13), s * 0.85], 50)

		for j in range(3):
			d.rectangle([s * (0.31 + i * 0.07), s * (0.14 + j * 0.27), s * (0.36 + i * 0.07), s * (0.32 + j * 0.27)], 60)


def boxed(d, s):
	d.rectangle([0, 0, s, s], 70)
	d.rectangle([s * 0.03, s * 0.03, s * 0.97, s * 0.97], 170)
	d.rectangle([s * 0.1, s * 0.1, s * 0.9, s * 0.9], 90)
	d.rectangle([s * 0.115, s * 0.115, s * 0.885, s * 0.885], 150)

	for x in (0.065, 0.5, 0.935):
		for y in (0.065, 0.5, 0.935):
			if (x, y) != (0.5, 0.5):
				d.ellipse([s * (x - 0.014), s * (y - 0.014), s * (x + 0.014), s * (y + 0.014)], 240)


def tyre(d, s):
	d.rectangle([0, 0, s, s], 130)

	for i in range(16):
		top = s * i / 16

		for left, right, lean in ((0, 0.3, 0.03), (0.36, 0.64, 0), (0.7, 1, -0.03)):
			d.polygon([(s * left, top + s * max(lean, 0)), (s * right, top + s * max(-lean, 0)), (s * right, top + s * (0.018 + max(-lean, 0))), (s * left, top + s * (0.018 + max(lean, 0)))], 20)

	for x in (0.33, 0.67):
		d.rectangle([s * (x - 0.02), 0, s * (x + 0.02), s], 15)


# returns wires crossing each other, with nothing between them
def fence(count, thick, colour):
	x, y = grid(SIZE)
	near = np.minimum(np.abs((x + y) * count % 1 - 0.5), np.abs((x - y) * count % 1 - 0.5)) * SIZE / count
	return tint(colour, 0.7 + 0.3 * np.clip(near / thick, 0, 1), np.clip(thick - near + 0.5, 0, 1))


def window():
	edge = seams(1, 1)
	return tint(mix((190, 210, 224), (18, 18, 20), edge < 9), np.ones((SIZE, SIZE)), np.where(edge < 9, 1, 0.16))


def road():
	x, _ = grid(SIZE)
	stones = noise(SIZE, 96, 21, 2) * 0.3 + 0.8
	line = (np.abs(x - 0.5) < 0.02) & (noise(SIZE, 24, 22, 3) < 0.72)
	return tint(mix((76, 76, 78), (196, 192, 176), line), stones * (0.86 + noise(SIZE, 4, 23) * 0.2))


def gravel(colour, seed):
	return tint(colour, 0.5 + noise(SIZE, 40, seed, 3) * 0.7 + noise(SIZE, 6, seed + 1) * 0.2)


def flat(colour, seed=31):
	return tint(colour, 0.97 + noise(SIZE, 48, seed, 2) * 0.05)


def draw_props():
	x, y = grid(SIZE)
	return {
		"brick/brick_model": bricks(),
		"hunter/myplastic": concrete((150, 150, 150), 41, seams(4, 4), 0),
		"models/props_c17/furniturefabric003a": plaid(),
		"models/props_c17/furnituremetal001a": peeling((186, 184, 140), (74, 52, 34), 0.24, 51),
		"models/props_c17/paper01": newspaper(),
		"models/props_pipes/guttermetal01a": tint((98, 74, 46), 0.7 + noise(SIZE, 5, 52, 5) * 0.4 + noise(SIZE, 48, 53, 2) * 0.12),
		"models/props_pipes/pipesystem01a_skin3": peeling((160, 56, 46), (96, 78, 60), 0.42, 54, 8),
		"models/props_wasteland/wood_fence01a": planks((112, 104, 94), 8, 55, gap=0.25, spread=0.3),
	}


def draw_metals():
	x, y = grid(SIZE)
	lamps = np.where((y * 4 % 1 > 0.44) & (y * 4 % 1 < 0.56), 1.0, 0.0)
	return {
		"bluemetal": tint((62, 96, 150), np.where(seams(2, 2, 0.5) < 3, 0.3, brushed(61, 1, 0.08) * (0.72 + noise(SIZE, 4, 62, 5) * 0.4 + np.clip(seams(2, 2, 0.5) / 60, 0, 1) * 0.12))),
		"cube": waffle((158, 156, 140), 12, 63),
		"dome": tint((112, 112, 112), np.where(np.abs(y * 9 % 1 - 0.5) > 0.47, 0.5, 1) * (0.86 + noise(SIZE, 6, 64) * 0.18) * brushed(65, 1, 0.05)),
		"gear": steel((148, 150, 154), 66),
		"metalfloor_2-3": tread((76, 88, 102), 28, 67, True),
		"metalset_1-2": grooves((72, 66, 64), 68),
		"grey_steel": steel((112, 112, 112), 69),
		"blue_steel": steel((30, 26, 146), 70),
		"black_chrome": steel((26, 26, 28), 71, stains=0.05),
		"grey_chrome": steel((150, 150, 148), 72, stains=0.05),
		"white_chrome": steel((226, 226, 228), 73, stains=0.05),
		"iron_rails": steel((96, 96, 98), 74),
		"future_vents": plate((70, 72, 76), 75, hatch),
		"metalbox": plate((118, 120, 122), 76, boxed),
		"metalfence004a": fence(10, 5, (128, 130, 130)),
		"officewindow_1-1": plate((78, 90, 100), 77, office),
		"pack2/panel": plate((110, 122, 138), 78, console).resize((SIZE, SIZE // 4), Image.LANCZOS),
		"pack2/train_floor": waffle((122, 128, 110), 16, 79, 0.86),
		"pack2/bluelight": tint(mix((26, 30, 40), (110, 180, 255), lamps), np.ones((SIZE, SIZE))),
		"pack2/redlight": tint(mix((40, 26, 26), (255, 90, 70), lamps), np.ones((SIZE, SIZE))),
		"trains/track_plate": Image.alpha_composite(tint((52, 52, 54), np.ones((SIZE, SIZE))), fence(16, 4, (150, 150, 148))),
		"trains/track_beamtop": tint(mix((206, 212, 214), (110, 84, 62), np.clip((np.abs(y - 0.5) - 0.4) * 14, 0, 1)), brushed(80, 1, 0.08)),
		"mat/mat_phx_carbonfiber": weave((58, 58, 60), 64, 0.9),
	}


def draw_others():
	x, y = grid(SIZE)
	return {
		"plastic": chips((176, 176, 176), (26, 26, 26), 620, 91, 4, seams(2, 2)),
		"stripes": stripes(),
		"wire/pcb_blue": circuit((60, 58, 176), 92),
		"wire/pcb_green": circuit((50, 170, 74), 93),
		"wire/pcb_red": circuit((130, 42, 34), 94),
		"wood": planks((206, 128, 96), 6, 95, knots=16),
		"wood_dome": planks((222, 182, 122), 11, 96, True, spread=0.14),
		"wood_side": planks((196, 150, 96), 4, 97),
		"fender_wood": planks((190, 134, 50), 1, 98, gap=1),
		"concrete0": concrete((128, 127, 124), 101),
		"concrete1": concrete((148, 147, 145), 102, streaks=0.09),
		"concrete2": tint(mix((156, 155, 152), (158, 150, 126), y > 0.74), np.where((np.abs(y - 0.74) < 0.012) | (y < 0.02), 0.45, 0.86 + noise(SIZE, 40, 103, 3) * 0.2)),
		"concrete3": concrete((140, 139, 137), 104, seams(2, 2)),
		"egg": concrete((206, 188, 158), 105, streaks=0.01),
		"white_fps": flat((206, 206, 206)),
		"fender_white": flat((232, 232, 232)),
		"white_brushes": tint((226, 226, 224), brushed(106, 0, 0.1)),
		"black_brushes": tint((40, 40, 42), brushed(107, 0, 0.2)),
		"red": flat((176, 34, 30)),
		"potato": gravel((92, 78, 58), 108),
		"glass": tint((170, 190, 210), np.ones((64, 64)), np.full((64, 64), 0.35)),
		"window": window(),
		"checkers_map": checkers(),
		"indenttiles_1-2": tint((150, 150, 146), relief(np.clip(seams(4, 4) / 8, 0, 1), 1.0) * (0.86 + noise(SIZE, 8, 109) * 0.18)),
		"road": road(),
		"ps_grass": tint(mix((58, 84, 34), (104, 128, 56), noise(SIZE, 12, 110, 4)), 0.6 + np.random.default_rng(111).random((SIZE, SIZE)) * 0.55),
		"mrtire": plate((66, 66, 68), 112, tyre, 0.9),
	}


DRAWN = ((draw_props, ""), (draw_metals, "phoenix_storms/"), (draw_others, "phoenix_storms/"))


def save(number):
	draw, folder = DRAWN[number]

	for name, image in draw().items():
		path = Path(sys.argv[1]) / f"{folder}{name}.png"
		path.parent.mkdir(parents=True, exist_ok=True)
		image.save(path, optimize=True)


def main():
	with ProcessPoolExecutor(3, initializer=sys.argv.__setitem__, initargs=(slice(None), sys.argv)) as pool:
		list(pool.map(save, range(len(DRAWN))))


if __name__ == "__main__":
	main()
