"""draws the surfaces, trails, light patterns, overlays and pictures gmod's own tools offer, so that none of gmod's are needed

usage: material_images.py <output folder> <material symbols font of the engine>
"""

import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageEnhance, ImageFilter, ImageFont, ImageOps

SCALE = 4
SURFACE = 256
ICON = 128
WHITE = (255, 255, 255)
INK = (44, 50, 60)
BLUE = (64, 148, 226)
RED = (214, 62, 52)
GOLD = (242, 196, 64)


# returns two grids of places from 0 to 1, across and down
def grid(width, height=None):
	height = height or width
	return np.meshgrid((np.arange(width) + 0.5) / width, (np.arange(height) + 0.5) / height)


# returns smooth random hills between 0 and 1 that repeat at the edges
def noise(size, cells, seed, layers=4):
	total = np.zeros((size, size))
	x, y = grid(size)

	for layer in range(layers):
		count = cells * 2 ** layer
		dots = np.random.default_rng(seed + layer).random((count, count))
		left, top = (x * count).astype(int), (y * count).astype(int)
		across, down = x * count - left, y * count - top
		across, down = across * across * (3 - 2 * across), down * down * (3 - 2 * down)
		right, bottom = (left + 1) % count, (top + 1) % count
		upper = dots[top, left] * (1 - across) + dots[top, right] * across
		lower = dots[bottom, left] * (1 - across) + dots[bottom, right] * across
		total += (upper * (1 - down) + lower * down) / 2 ** layer

	return (total - total.min()) / (total.max() - total.min())


# returns an image that goes from one colour to another by a grid of shares, with a grid or a number for how solid it is
def blend(share, first, second, alpha=1.0):
	share = np.clip(share, 0, 1)[..., None]
	colours = np.array(first, float) * (1 - share) + np.array(second, float) * share
	solid = np.broadcast_to(np.clip(alpha, 0, 1), share.shape[:2])[..., None] * 255
	return Image.fromarray(np.concatenate([colours, solid], axis=2).round().astype(np.uint8), "RGBA")


# returns an image drawn larger than it is saved, so that edges come out smooth
def sketch(width, height, draw, back=None):
	image = Image.new("RGBA", (width * SCALE, height * SCALE), back + (255,) if back else (255, 255, 255, 0))
	draw(ImageDraw.Draw(image), width * SCALE, height * SCALE)
	return image.convert("RGBa").resize((width, height), Image.BOX).convert("RGBA")


# returns one of google's material symbols, which are under the apache licence
def symbol(name, size, ink=WHITE, back=None, share=0.8, turn=0):
	font = ImageFont.truetype(sys.argv[2], round(size * SCALE * share))

	if font.getlength(name) > font.size * 1.5:
		raise ValueError(f"no symbol {name}")

	image = Image.new("RGBA", (size * SCALE, size * SCALE), ink + (0,))
	ImageDraw.Draw(image).text((size * SCALE / 2, size * SCALE / 2), name, ink, font, "mm")
	image = image.rotate(turn, Image.BICUBIC).resize((size, size), Image.LANCZOS)

	if back is None:
		return image

	tile = sketch(size, size, lambda d, w, h: d.rounded_rectangle((0, 0, w - 1, h - 1), w // 10, back))
	tile.alpha_composite(image)
	return tile


# surfaces

def metal(colour, seed, seams=0, rivets=False):
	x, y = grid(SURFACE)
	streaks = np.random.default_rng(seed).random(SURFACE)[None, :].repeat(SURFACE, 0)
	light = 0.5 + (noise(SURFACE, 4, seed) - 0.5) * 0.35 + (streaks - 0.5) * 0.08

	if seams:
		edge = np.minimum(np.minimum(x * seams % 1, 1 - x * seams % 1), np.minimum(y * seams % 1, 1 - y * seams % 1)) / seams * SURFACE
		light = np.where(edge < 1.5, light - 0.3, np.where(edge < 3, light + 0.15, light))

		if rivets:
			away = np.hypot(np.minimum(x * seams % 1, 1 - x * seams % 1) - 0.1, np.minimum(y * seams % 1, 1 - y * seams % 1) - 0.1)
			light = np.where(away < 0.03, light + 0.2, light)

	return blend(light, [part * 0.45 for part in colour], [min(part * 1.15 + 20, 255) for part in colour])


def wood(colour, seed, planks=4):
	x, y = grid(SURFACE)
	plank = (x * planks).astype(int)
	shade = np.random.default_rng(seed).random(planks)[plank]
	grain = np.sin((x * 60 + noise(SURFACE, 3, seed, 2) * 9 + shade * 20) * 2) * 0.5 + 0.5
	light = 0.35 + grain * 0.25 + shade * 0.2 + noise(SURFACE, 8, seed + 9) * 0.2
	return blend(np.where((x * planks % 1) < 0.02 * planks / 4, 0, light), [part * 0.4 for part in colour], [min(part * 1.25, 255) for part in colour])


def brick():
	x, y = grid(SURFACE)
	row = (y * 8).astype(int)
	along = x * 4 + row % 2 * 0.5
	shade = np.random.default_rng(3).random((8, 4))[row, along.astype(int) % 4]
	is_mortar = (along % 1 < 0.05) | (y * 8 % 1 < 0.1)
	return Image.composite(
		blend(noise(SURFACE, 16, 5), (128, 122, 112), (176, 170, 158)),
		blend(shade * 0.6 + noise(SURFACE, 16, 4) * 0.4, (104, 44, 32), (176, 86, 62)),
		Image.fromarray(is_mortar.astype(np.uint8) * 255))


def board(colour):
	def draw(d, w, h):
		line = tuple(min(int(part * 1.7) + 25, 255) for part in colour)
		random = np.random.default_rng(11)

		for i in range(16):
			x, y = (i + 0.5) * w / 16, random.integers(0, 16) * h / 16
			turn = random.integers(3, 12) * h / 16
			side = w / 16 * random.choice([-1, 1])
			d.line([(x, 0), (x, y), (x + side, y + h / 16), (x + side, y + turn), (x, y + turn + h / 16), (x, h)], line, w // 90)
			d.ellipse([x - w / 70, y - w / 70, x + w / 70, y + w / 70], GOLD)

		for x, y, wide, high in ((0.12, 0.2, 0.25, 0.2), (0.6, 0.12, 0.2, 0.3), (0.35, 0.62, 0.35, 0.22)):
			d.rectangle([x * w, y * h, (x + wide) * w, (y + high) * h], (28, 30, 32))

			for i in range(8):
				pin = (x + wide * (i + 0.5) / 8) * w
				d.line([(pin, (y - 0.03) * h), (pin, y * h)], (200, 202, 206), w // 80)
				d.line([(pin, (y + high) * h), (pin, (y + high + 0.03) * h)], (200, 202, 206), w // 80)

	return sketch(SURFACE, SURFACE, draw, colour)


def stripes():
	x, y = grid(SURFACE)
	return blend((((x + y) * 4 % 1) > 0.5) * 0.85 + noise(SURFACE, 8, 2) * 0.15, (28, 28, 30), (236, 188, 40))


def plates():
	x, y = grid(SURFACE)
	tile = ((x * 8).astype(int) + (y * 8).astype(int)) % 2
	across, down = x * 8 % 1 - 0.5, y * 8 % 1 - 0.5
	along, side = np.where(tile, across + down, across - down), np.where(tile, across - down, across + down)
	bump = np.clip(1.3 - (along / 0.55) ** 2 - (side / 0.14) ** 2, 0, 1)
	return blend(0.35 + noise(SURFACE, 6, 8) * 0.2 + bump * 0.4, (52, 54, 58), (190, 194, 200))


def wires(cells, colour, thick=0.035):
	x, y = grid(SURFACE)
	across, down = x * cells % 1, y * cells % 1
	near = np.minimum(np.minimum(np.minimum(across, 1 - across), np.minimum(down, 1 - down)), abs(across - down) / 1.414)
	return blend(np.ones_like(x), colour, colour, np.clip((thick - near) * SURFACE / cells + 0.5, 0, 1))


def energy(first, second, seed, alpha=0.8, cells=4):
	veins = 1 - np.abs(noise(SURFACE, cells, seed) - noise(SURFACE, cells, seed + 50)) * 5
	return blend(np.clip(veins, 0, 1) ** 2, first, second, alpha * (0.35 + 0.65 * np.clip(veins, 0, 1)))


def chrome():
	x, y = grid(SURFACE)
	sky = blend(y * 2, (70, 120, 190), (226, 238, 250))
	ground = blend(y * 2 - 1, (92, 84, 74), (190, 182, 170))
	return Image.composite(sky, ground, Image.fromarray((y < 0.5 + noise(SURFACE, 4, 6)[0][None, :] * 0.08).astype(np.uint8) * 255))


def cloth():
	x, y = grid(SURFACE)
	weave = np.sin(x * np.pi * 128) * np.sin(y * np.pi * 128) * 0.15
	return blend(0.4 + weave + noise(SURFACE, 6, 21) * 0.35, (70, 58, 44), (178, 158, 128))


def flat_panel(colour, seed, dots=False):
	x, y = grid(SURFACE)
	edge = np.minimum(np.minimum(x, 1 - x), np.minimum(y, 1 - y)) * SURFACE
	light = 0.5 + (noise(SURFACE, 8, seed) - 0.5) * 0.12 + np.where(edge < 4, 0.2, np.where(edge < 8, -0.2, 0))

	if dots:
		light += np.where(np.hypot(x * 8 % 1 - 0.5, y * 8 % 1 - 0.5) < 0.18, -0.12, 0)

	return blend(light, [part * 0.5 for part in colour], [min(part * 1.3, 255) for part in colour])


def gear():
	def draw(d, w, h):
		middle = w / 2
		points = []

		for i in range(24):
			for part, away in ((0.15, 0.44), (0.4, 0.44), (0.5, 0.36), (0.95, 0.36)):
				turn = (i + part) / 24 * 2 * np.pi
				points.append((middle + np.cos(turn) * away * w, middle + np.sin(turn) * away * w))

		d.polygon(points, (150, 154, 160))
		d.ellipse([w * 0.2, h * 0.2, w * 0.8, h * 0.8], (118, 122, 128))
		d.ellipse([w * 0.42, h * 0.42, w * 0.58, h * 0.58], (52, 54, 58))

	return ImageChops.multiply(sketch(SURFACE, SURFACE, draw, (74, 77, 82)), blend(noise(SURFACE, 6, 14), (190, 190, 190), WHITE))


# returns a surface with a soft pattern of water light over a colour
def ripples(first, second, seed, alpha=1.0):
	hills = noise(SURFACE, 4, seed)
	return blend(0.5 + np.sin(hills * 30) * 0.5, first, second, alpha)


def draw_surfaces():
	return {
		"brick/brick_model": brick(),
		"debug/env_cubemap_model": chrome(),
		"hunter/myplastic": flat_panel((196, 200, 206), 1),
		"models/effects/comball_sphere": energy((60, 110, 190), (236, 246, 255), 31),
		"models/effects/comball_tape": energy((40, 90, 170), (190, 224, 255), 41, cells=2),
		"models/effects/splodearc_sheet": energy((230, 120, 20), (255, 244, 190), 51, cells=3),
		"models/effects/vol_light001": blend(np.zeros((64, 64)), WHITE, WHITE, 0.18),
		"models/flesh": ripples((112, 24, 24), (190, 74, 66), 61),
		"models/player/shared/gold_player": metal((228, 176, 52), 71),
		"models/player/shared/ice_player": energy((150, 204, 236), (240, 250, 255), 81, 1.0, 3),
		"models/props_c17/fisheyelens": blend(np.hypot(*(part * 2 - 1 for part in grid(SURFACE))), (232, 240, 248), (90, 110, 130), 0.35),
		"models/props_c17/frostedglass_01a": blend(noise(SURFACE, 32, 91), (196, 212, 220), (236, 244, 248), 0.6),
		"models/props_c17/furniturefabric003a": cloth(),
		"models/props_c17/furnituremetal001a": metal((122, 128, 130), 101),
		"models/props_c17/paper01": blend(noise(SURFACE, 12, 111), (206, 196, 170), (242, 236, 218)),
		"models/props_combine/com_shield001a": energy((30, 90, 160), (170, 220, 255), 121, 0.6, 6),
		"models/props_combine/portalball001_sheet": energy((20, 70, 120), (140, 220, 255), 131, 0.9, 3),
		"models/props_combine/stasisshield_sheet": energy((120, 160, 190), (240, 250, 255), 141, 0.5, 8),
		"models/props_combine/tprings_globe": energy((40, 60, 120), (200, 210, 255), 151, 0.8, 2),
		"models/props_foliage/tree_deciduous_01a_trunk": blend(np.abs(np.sin(grid(SURFACE)[0] * 40 + noise(SURFACE, 4, 161) * 12)) * 0.6 + noise(SURFACE, 16, 162) * 0.4, (52, 42, 32), (134, 114, 92)),
		"models/props_lab/tank_glass001": blend(noise(SURFACE, 4, 171), (96, 130, 110), (170, 204, 180), 0.45),
		"models/props_pipes/guttermetal01a": metal((136, 132, 124), 181, 2),
		"models/props_pipes/pipesystem01a_skin3": metal((158, 72, 48), 191),
		"models/props_wasteland/wood_fence01a": wood((138, 112, 84), 201),
		"models/rendertarget": blend(np.zeros((16, 16)), (24, 26, 30), WHITE),
		"models/screenspace": blend(np.zeros((16, 16)), (90, 94, 100), WHITE),
		"models/overlay_rendertarget": blend(np.zeros((16, 16)), WHITE, WHITE, 0.0),
		"models/shadertest/shader3": ripples((120, 150, 170), (226, 238, 244), 211, 0.55),
		"models/shadertest/shader4": ripples((60, 120, 90), (190, 236, 200), 221, 0.55),
		"models/shadertest/shader5": ripples((40, 70, 140), (150, 200, 250), 231, 0.7),
		"models/spawn_effect": energy((70, 150, 230), (230, 246, 255), 241, 0.8),
		"models/weapons/v_toolgun/screen_bg": blend(grid(SURFACE)[1], (32, 62, 96), (14, 26, 42)),
		"models/weapons/v_toolgun/screen": blend(grid(SURFACE)[1], (32, 62, 96), (14, 26, 42)),
		"models/wireframe": wires(8, WHITE),
		"models/xqm/lightlinesred_tool": Image.alpha_composite(flat_panel((58, 60, 66), 251), blend(np.zeros((SURFACE, SURFACE)), (255, 60, 40), WHITE, np.clip(1.5 - np.abs(grid(SURFACE)[0] * 4 % 1 - 0.5) * 24, 0, 1))),
		"phoenix_storms/bluemetal": metal((70, 104, 156), 261),
		"phoenix_storms/cube": flat_panel((170, 172, 176), 271),
		"phoenix_storms/dome": metal((176, 178, 184), 281, 4),
		"phoenix_storms/gear": gear(),
		"phoenix_storms/metalfloor_2-3": plates(),
		"phoenix_storms/metalset_1-2": metal((140, 144, 150), 291, 2, True),
		"phoenix_storms/plastic": flat_panel((214, 216, 220), 301, True),
		"phoenix_storms/stripes": stripes(),
		"phoenix_storms/wire/pcb_blue": board((22, 52, 120)),
		"phoenix_storms/wire/pcb_green": board((20, 88, 48)),
		"phoenix_storms/wire/pcb_red": board((124, 26, 26)),
		"phoenix_storms/wood": wood((176, 130, 78), 311, 3),
	}


# trails and ropes, which run from top to bottom

def rope(first, second, turns=4, width=32):
	x, y = grid(width, 128)
	side = x * 2 - 1
	strand = np.abs(np.sin((y * turns + side * 0.35) * np.pi))
	round_light = np.sqrt(np.clip(1 - side ** 2, 0, 1))
	return blend(strand * 0.65 * round_light + round_light * 0.25, first, second, (1 - np.abs(side)) * width / 3)


def trail(colour, power=1.0, seed=None):
	x, y = grid(64, 256)
	solid = np.clip(1 - np.abs(x * 2 - 1), 0, 1) ** power

	if seed is not None:
		wisps = np.array(Image.fromarray((noise(256, 4, seed) * 255).astype(np.uint8)).resize((64, 256))) / 255
		solid = solid * (0.25 + wisps * 0.95)

	return blend(solid ** 2, colour, WHITE if seed is None else colour, solid)


def bolt(colour, seed):
	x, y = grid(64, 256)
	path = np.zeros(256)

	for i in range(1, 7):
		path += np.sin(y[:, 0] * 2 * np.pi * i * 2 + seed * i * 1.7) * 0.22 / i ** 0.8

	away = np.abs(x * 2 - 1 - path[:, None])
	return blend(np.clip(1 - away * 9, 0, 1), colour, WHITE, np.clip(1 - away * 9, 0, 1) + np.clip(1 - away * 2, 0, 1) ** 2 * 0.5)


# returns a trail of a mark that repeats
def marks(draw_mark, colour, count=4):
	def draw(d, w, h):
		for i in range(count):
			draw_mark(d, w / 2, (i + 0.5) * h / count, w * 0.4, colour)

	return sketch(64, 256, draw)


def arrow_mark(d, x, y, size, colour):
	d.polygon([(x, y - size), (x + size, y), (x + size, y + size * 0.7), (x, y - size * 0.3), (x - size, y + size * 0.7), (x - size, y)], colour)


def heart_mark(d, x, y, size, colour):
	turn = np.linspace(0, 2 * np.pi, 64)
	across = 16 * np.sin(turn) ** 3
	down = -(13 * np.cos(turn) - 5 * np.cos(2 * turn) - 2 * np.cos(3 * turn) - np.cos(4 * turn))
	d.polygon([(x + a * size / 17, y + b * size / 17) for a, b in zip(across, down)], colour)


def word_mark(d, x, y, size, colour):
	d.text((x, y), "LOL", colour, ImageFont.load_default(size * 1.1), "mm")


def link_mark(d, x, y, size, colour):
	d.rounded_rectangle([x - size * 0.45, y - size * 1.1, x + size * 0.45, y + size * 1.1], size * 0.45, outline=colour, width=int(size * 0.25))


def draw_trails():
	return {
		"cable/cable": rope((22, 22, 24), (88, 90, 94), 1),
		"cable/cable2": rope((18, 18, 20), (96, 98, 104), 1),
		"cable/new_cable_lit": rope((22, 22, 24), (88, 90, 94), 1),
		"cable/rope": rope((84, 62, 36), (214, 178, 124)),
		"cable/chain": marks(link_mark, (150, 154, 160)),
		"cable/smoke": trail((214, 216, 220), 0.8, 5),
		"cable/redlaser": trail((255, 40, 30), 1.4),
		"cable/blue_elec": bolt((70, 140, 255), 1),
		"cable/physbeam": trail((60, 170, 255), 1.2),
		"cable/hydra": bolt((80, 255, 120), 2),
		"cable/xbeam": trail((255, 170, 60), 1.2),
		"trails/plasma": bolt((110, 170, 255), 3),
		"trails/electric": bolt((150, 190, 255), 4),
		"trails/smoke": trail((222, 224, 228), 0.8, 6),
		"trails/physbeam": trail((60, 170, 255), 1.2),
		"trails/love": marks(heart_mark, (240, 70, 100)),
		"trails/lol": marks(word_mark, WHITE),
		"effects/arrowtrail_blu": marks(arrow_mark, (90, 160, 240)),
		"effects/arrowtrail_red": marks(arrow_mark, (230, 80, 70)),
		"effects/australiumtrail_red": trail((250, 200, 70), 0.9, 7),
		"effects/beam001_blu": trail((90, 160, 240), 1),
		"effects/beam001_red": trail((230, 80, 70), 1),
		"effects/beam001_white": trail(WHITE, 1),
		"effects/beam_generic01": trail(WHITE, 1.6),
		"effects/repair_claw_trail_blue": trail((90, 170, 250), 0.7, 8),
		"effects/repair_claw_trail_red": trail((250, 100, 70), 0.7, 9),
	}


# what lamps throw, which is dark where no light goes

def beam(light):
	light = np.clip(light, 0, 1)
	return blend(light, (0, 0, 0), WHITE)


def draw_lights():
	x, y = grid(SURFACE)
	away = np.hypot(x * 2 - 1, y * 2 - 1)
	edge = np.clip((0.95 - away) * 30, 0, 1)
	soft = np.clip(1.1 - away, 0, 1) ** 0.8
	square = np.maximum(np.abs(x * 2 - 1), np.abs(y * 2 - 1))
	veins = np.clip(1 - np.abs(noise(SURFACE, 5, 401) - noise(SURFACE, 5, 451)) * 4, 0, 1) ** 2
	pane = np.minimum(np.abs(x - 0.5), np.abs(y - 0.5))
	logo = np.array(symbol("bolt", SURFACE, share=0.7).getchannel("A")) / 255
	eye = np.array(symbol("photo_camera", SURFACE, share=0.7).getchannel("A")) / 255
	view = np.array(symbol("visibility", SURFACE, share=0.8).getchannel("A")) / 255
	lines = ((np.abs((x * 12) % 1 - 0.5) < 0.05) | (np.abs((y * 12) % 1 - 0.5) < 0.05)).astype(float)
	return {
		"effects/flashlight001": beam(np.clip(edge * (0.55 + 0.45 * np.clip(1.2 - away * 1.4, 0, 1)), 0, 1)),
		"effects/flashlight/soft": beam(np.clip(1 - away, 0, 1) ** 1.2),
		"effects/flashlight/hard": beam(edge),
		"effects/flashlight/gradient": beam(edge * (1 - y)),
		"effects/flashlight/bars": beam(edge * ((x * 7 % 1) > 0.35)),
		"effects/flashlight/circles": beam(edge * (0.5 + 0.5 * np.sin(away * 40))),
		"effects/flashlight/caustics": beam(edge * (0.2 + veins * 0.9)),
		"effects/flashlight/slit": beam(np.clip((0.12 - np.abs(x - 0.5)) * 40, 0, 1) * np.clip((0.95 - np.abs(y * 2 - 1)) * 20, 0, 1)),
		"effects/flashlight/square": beam(np.clip((0.85 - square) * 30, 0, 1)),
		"effects/flashlight/window": beam(np.clip((0.75 - square) * 30, 0, 1) * np.clip((pane - 0.02) * 80, 0, 1)),
		"effects/flashlight/tech": beam(soft * (0.35 + lines * 0.65)),
		"effects/flashlight/logo": beam(edge * (0.15 + logo * 0.85)),
		"effects/flashlight/camera": beam(edge * (0.15 + eye * 0.85)),
		"effects/flashlight/view": beam(edge * (0.15 + view * 0.85)),
		"effects/lamp_beam": blend(np.zeros((64, 64)), WHITE, WHITE, (1 - grid(64)[1]) ** 2 * (1 - np.abs(grid(64)[0] * 2 - 1))),
	}


# what covers the whole screen

def rim(colour, start=0.55, seed=None, most=0.8):
	x, y = grid(SURFACE)
	away = np.hypot(x * 2 - 1, y * 2 - 1) / 1.414

	if seed is not None:
		away = away + (noise(SURFACE, 5, seed) - 0.5) * 0.35

	return blend(np.zeros_like(x), colour, WHITE, np.clip((away - start) / (1 - start), 0, 1) * most)


def tint(colour, alpha, seed=None):
	return blend(np.zeros((SURFACE, SURFACE)) if seed is None else noise(SURFACE, 4, seed), colour, WHITE if seed is None else [part * 0.6 for part in colour], alpha)


def goggles():
	x, y = grid(SURFACE)
	lines = ((y * 64 % 1) < 0.5) * 0.12
	frame = np.clip((np.hypot((x * 2 - 1) * 0.8, (y * 2 - 1)) - 0.7) * 3, 0, 1)
	return blend(np.zeros_like(x), (24, 60, 80), WHITE, 0.15 + lines + frame * 0.75)


def draw_overlays():
	grain = np.random.default_rng(501).random((SURFACE, SURFACE))
	return {
		"effects/bleed_overlay": rim((150, 10, 10), 0.35, 511),
		"effects/bombinomicon_distortion": tint((90, 60, 130), 0.25, 521),
		"effects/combine_binocoverlay": goggles(),
		"effects/distortion_normal001": tint((190, 200, 210), 0.12, 531),
		"effects/dodge_overlay": rim((240, 220, 160), 0.5, None, 0.6),
		"effects/invuln_overlay_blue": rim((60, 120, 240), 0.2, 541, 0.7),
		"effects/invuln_overlay_red": rim((230, 60, 50), 0.2, 551, 0.7),
		"effects/jarate_overlay": rim((230, 200, 60), 0.1, 561, 0.7),
		"effects/strider_pinch_dudv": tint((120, 140, 170), 0.15, 571),
		"effects/tp_eyefx/tpeye": rim((90, 200, 255), 0.15, 581),
		"effects/tp_eyefx/tpeye2": rim((255, 160, 80), 0.15, 591),
		"effects/tp_eyefx/tpeye3": rim((160, 255, 140), 0.15, 601),
		"effects/tvscreen_noise002a": blend(grain, (20, 22, 24), (230, 232, 236), 0.35),
		"effects/water_warp": tint((60, 110, 130), 0.35, 611),
		"effects/water_warp01": tint((60, 110, 130), 0.35, 611),
	}


# a small landscape that shows what a screen effect does

def landscape():
	def draw(d, w, h):
		d.ellipse([w * 0.66, h * 0.12, w * 0.84, h * 0.3], (255, 250, 224))
		d.polygon([(0, h * 0.7), (w * 0.3, h * 0.36), (w * 0.62, h * 0.7)], (104, 122, 150))
		d.polygon([(w * 0.34, h * 0.7), (w * 0.72, h * 0.44), (w, h * 0.64), (w, h * 0.7)], (126, 144, 168))
		d.rectangle([0, h * 0.66, w, h], (106, 142, 72))
		d.polygon([(w * 0.36, h), (w * 0.47, h * 0.66), (w * 0.53, h * 0.66), (w * 0.72, h)], (186, 170, 138))
		d.rectangle([w * 0.12, h * 0.52, w * 0.34, h * 0.8], (196, 92, 66))
		d.polygon([(w * 0.08, h * 0.53), (w * 0.23, h * 0.38), (w * 0.38, h * 0.53)], (112, 56, 46))
		d.rectangle([w * 0.2, h * 0.64, w * 0.27, h * 0.8], (70, 48, 40))

	picture = sketch(ICON, ICON, draw)
	sky = blend(grid(ICON)[1] * 1.5, (76, 140, 214), (206, 228, 246))
	sky.alpha_composite(picture)
	return sky.convert("RGB")


def draw_effects():
	scene = landscape()
	x, y = grid(ICON)
	soft = scene.filter(ImageFilter.GaussianBlur(4))
	band = Image.fromarray((np.clip((np.abs(y - 0.6) - 0.12) * 6, 0, 1) * 255).astype(np.uint8))
	near = Image.fromarray((np.clip((0.75 - y) * 4, 0, 1) * 255).astype(np.uint8))
	bright = Image.fromarray(np.clip(np.array(scene, float) * 1.6 - 200, 0, 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(8))
	away = np.hypot(x - 0.75, y - 0.21)
	rays = np.clip(1 - away * 1.2, 0, 1) * (0.55 + 0.45 * np.sin(np.arctan2(y - 0.21, x - 0.75) * 18))
	edges = ImageOps.invert(ImageOps.autocontrast(scene.convert("L").filter(ImageFilter.FIND_EDGES).crop((2, 2, ICON - 2, ICON - 2)).resize((ICON, ICON)))).convert("RGB")
	moved = scene

	for i in range(1, 6):
		moved = Image.blend(moved, ImageChops.offset(scene, i * 3, 0), 1 / (i + 1))

	red, green, blue = scene.split()
	return {
		"gui/postprocess/bloom": ImageChops.screen(scene, bright),
		"gui/postprocess/colourmod": ImageEnhance.Color(scene).enhance(2.4),
		"gui/postprocess/dof": Image.composite(soft, scene, near),
		"gui/postprocess/superdof": Image.composite(scene.filter(ImageFilter.BoxBlur(6)), scene, near),
		"gui/postprocess/toytown": ImageEnhance.Color(Image.composite(soft, scene, band)).enhance(1.4),
		"gui/postprocess/sharpen": scene.filter(ImageFilter.UnsharpMask(2, 260, 0)),
		"gui/postprocess/sobel": edges,
		"gui/postprocess/accummotionblur": moved,
		"gui/postprocess/frame_blend": Image.blend(scene, ImageChops.offset(scene, 10, 0), 0.5),
		"gui/postprocess/stereoscopy": Image.merge("RGB", (ImageChops.offset(red, 5, 0), green, ImageChops.offset(blue, -5, 0))),
		"gui/postprocess/sunrays": ImageChops.screen(scene, blend(rays, (0, 0, 0), (255, 236, 170)).convert("RGB")),
	}


# patterns for eight shades from dark at the top to bright at the bottom

def shades(get_colour, size=64):
	image = Image.new("RGB", (size, size * 8))
	x, y = grid(size)

	for row in range(8):
		image.paste(blend(np.clip(get_colour(x, y, (row + 0.5) / 8, row), 0, 1), *SHADE_COLOURS).convert("RGB"), (0, row * size))

	return image


SHADE_COLOURS = ((18, 18, 20), (244, 244, 240))


def tones(colours, size=64):
	image = Image.new("RGB", (size, size * 8))

	for row, colour in enumerate(colours):
		image.paste(colour, (0, row * size, size, (row + 1) * size))

	return image


def draw_patterns():
	bayer = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16
	rainbow = [(48, 20, 84), (52, 56, 168), (40, 126, 206), (44, 172, 120), (150, 196, 60), (244, 206, 60), (246, 140, 50), (250, 240, 230)]
	pinko = [(40, 8, 34), (92, 16, 74), (148, 26, 108), (204, 44, 136), (236, 88, 164), (246, 140, 194), (252, 192, 222), (255, 238, 246)]
	return {
		"pp/texturize/plain": tones([(row * 255 // 7,) * 3 for row in range(8)]),
		"pp/texturize/rainbow": tones(rainbow),
		"pp/texturize/pinko": tones(pinko),
		"pp/texturize/pattern1": shades(lambda x, y, light, row: light > np.tile(bayer, (16, 16)).repeat(1, 0) + 0.03),
		"pp/texturize/lines": shades(lambda x, y, light, row: ((x + y) * 8 % 1) < light * 1.05),
		"pp/texturize/squaredo": shades(lambda x, y, light, row: np.maximum(np.abs(x * 8 % 1 - 0.5), np.abs(y * 8 % 1 - 0.5)) * 2 < light * 1.05),
	}


# what emitters put out, on dark tiles

def burst(colour, count, seed, spread=0.42, length=0.14, glow=0.0, fall=0.0, width=2):
	random = np.random.default_rng(seed)

	def draw(d, w, h):
		for _ in range(count):
			turn, away = random.random() * 2 * np.pi, random.random() ** 0.7 * spread
			x, y = w / 2 + np.cos(turn) * away * w, h / 2 + np.sin(turn) * away * h + away * fall * h
			tip = (x + np.cos(turn) * length * w, y + np.sin(turn) * length * h + fall * length * h)
			d.line([(x, y), tip], tuple(colour), int(width * SCALE * (0.5 + random.random())))

	tile = Image.new("RGBA", (ICON, ICON), (34, 38, 46, 255))

	if glow:
		x, y = grid(ICON)
		tile.alpha_composite(blend(np.zeros_like(x), colour, WHITE, np.clip(glow - np.hypot(x - 0.5, y - 0.5) * 2, 0, 1)))

	tile.alpha_composite(sketch(ICON, ICON, draw).filter(ImageFilter.GaussianBlur(0.6)))
	return tile


def cloud(colour, seed, spread=0.46):
	x, y = grid(ICON)
	hills = np.array(Image.fromarray((noise(256, 4, seed) * 255).astype(np.uint8)).resize((ICON, ICON))) / 255
	tile = Image.new("RGBA", (ICON, ICON), (34, 38, 46, 255))
	tile.alpha_composite(blend(hills, [part * 0.6 for part in colour], colour, np.clip((spread - np.hypot(x - 0.5, y - 0.5)) * 5, 0, 1) * (0.4 + hills)))
	return tile


def shells(colour, count, size):
	def draw(d, w, h):
		for i in range(count):
			x, y = w * (i + 0.5) / count, h * (0.5 + 0.12 * (-1) ** i)
			d.rounded_rectangle([x - size * w / 2, y - size * h * 1.2, x + size * w / 2, y + size * h * 1.2], w // 60, colour)
			d.rectangle([x - size * w * 0.6, y + size * h, x + size * w * 0.6, y + size * h * 1.25], tuple(int(part * 0.7) for part in colour))

	return sketch(ICON, ICON, draw, (34, 38, 46))


def draw_emitters():
	fire, spark, water, blood = (255, 150, 50), (255, 214, 120), (160, 206, 240), (170, 24, 20)
	return {f"gui/effects/{name}": image for name, image in {
		"default": symbol("auto_awesome", ICON, WHITE, (34, 38, 46), 0.6),
		"ar2explosion": burst((130, 200, 255), 40, 1, glow=0.7),
		"ar2impact": burst((130, 200, 255), 18, 2, 0.25, glow=0.4),
		"bloodimpact": burst(blood, 30, 3, 0.3, 0.06, fall=0.3, width=5),
		"bloodspray": cloud(blood, 4),
		"cball_bounce": burst((210, 230, 255), 24, 5, 0.3, glow=0.45),
		"cball_explode": burst((210, 230, 255), 60, 6, glow=0.8),
		"dirtywatersplash": burst((150, 140, 110), 50, 7, 0.36, 0.08, fall=0.3, width=4),
		"explosion": burst(fire, 50, 8, glow=0.95, width=4),
		"glassimpact": burst((206, 226, 234), 34, 9, 0.36, 0.05, width=6),
		"helicoptermegabomb": burst((255, 120, 40), 80, 10, glow=1.1, width=5),
		"manhacksparks": burst(spark, 26, 11, 0.3, 0.2, fall=0.4),
		"muzzleeffect": burst((255, 220, 130), 12, 12, 0.12, 0.3, glow=0.6, width=6),
		"rifleshells": shells((206, 168, 82), 3, 0.09),
		"shells": shells((214, 180, 96), 4, 0.08),
		"shotgunshells": shells((190, 44, 40), 3, 0.14),
		"smoke": cloud((206, 208, 212), 13),
		"sparks": burst(spark, 40, 14, 0.36, 0.16, glow=0.3, fall=0.3),
		"striderblood": burst((70, 140, 150), 30, 15, 0.3, 0.08, fall=0.3, width=5),
		"stunstickimpact": burst((180, 210, 255), 22, 16, 0.3, 0.12, glow=0.5),
		"thumperdust": cloud((176, 156, 124), 17, 0.5),
		"waterexplosion": burst(water, 90, 18, 0.42, 0.1, glow=0.4, width=4),
		"watersplash": burst(water, 46, 19, 0.32, 0.08, fall=0.3, width=4),
	}.items()}


# pictures of the menus and of what helps to aim tools

def frame(edge, width, radius=8):
	return sketch(ICON, ICON, lambda d, w, h: d.rounded_rectangle([0, 0, w - 1, h - 1], radius * SCALE, outline=edge, width=width * SCALE))


def content_frame(edge, width):
	"""returns what lies over a picture in the spawn menu, darker at the bottom where its name is"""
	x, y = grid(ICON)
	picture = blend(np.zeros_like(x), (0, 0, 0), WHITE, np.clip((y - 0.7) * 4, 0, 1) * 0.75)
	picture.alpha_composite(frame(edge, width))
	mask = sketch(ICON, ICON, lambda d, w, h: d.rounded_rectangle([0, 0, w - 1, h - 1], 8 * SCALE, WHITE)).getchannel("A")
	picture.putalpha(ImageChops.multiply(picture.getchannel("A"), mask))
	return picture


def crosshair(d, w, h):
	for x, y in ((0, 1), (0, -1), (1, 0), (-1, 0)):
		d.line([(w / 2 + x * w * 0.14, h / 2 + y * h * 0.14), (w / 2 + x * w * 0.42, h / 2 + y * h * 0.42)], WHITE, w // 24)


def brackets(d, w, h):
	reach = w * 0.22

	for x, y in ((0, 0), (1, 0), (0, 1), (1, 1)):
		at = (x * (w - 1), y * (h - 1))
		d.line([(at[0] + (reach if x == 0 else -reach), at[1]), at, (at[0], at[1] + (reach if y == 0 else -reach))], WHITE, w // 20)


def hand(d, w, h):
	d.rounded_rectangle([w * 0.28, h * 0.46, w * 0.72, h * 0.94], w * 0.1, WHITE)

	for x, top in ((0.33, 0.16), (0.445, 0.08), (0.56, 0.12), (0.67, 0.24)):
		d.rounded_rectangle([w * (x - 0.048), h * top, w * (x + 0.048), h * 0.6], w * 0.05, WHITE)

	d.line([(w * 0.34, h * 0.78), (w * 0.14, h * 0.5)], WHITE, int(w * 0.1))
	d.ellipse([w * 0.09, h * 0.45, w * 0.19, h * 0.55], WHITE)


def scratch(alpha, colour):
	x, y = grid(256, 64)
	return blend(np.zeros_like(x), colour, WHITE, alpha(x, y))


def draw_menus():
	x, y = grid(ICON)
	cover = lambda a, b: np.clip(np.abs(a * 2 - 1) ** 4 * 0.8 + np.clip(0.12 - b, 0, 1) * 3, 0, 1)
	images = {
		"gui/contenticon-normal": content_frame((20, 22, 26), 2),
		"gui/contenticon-hovered": content_frame(BLUE, 4),
		"gui/ps_hover": frame(BLUE, 5, 4),
		"gui/dupe_bg": blend(y, (72, 122, 178), (24, 48, 80)),
		"gui/crosshair": sketch(64, 64, crosshair),
		"gui/crosshair_bg": landscape().resize((512, 512), Image.LANCZOS),
		"gui/crosshair_bg2": ImageEnhance.Brightness(landscape()).enhance(0.35).resize((512, 512), Image.LANCZOS),
		"gui/cross": symbol("close", 32, RED),
		"gui/faceposer_indicator": sketch(ICON, ICON, brackets),
		"gui/hand_human_left": sketch(256, 256, hand),
		"gui/numberscratch_under": scratch(lambda a, b: np.ones_like(a), (236, 238, 241)),
		"gui/numberscratch_cover": scratch(cover, (30, 33, 38)),
		"gui/progress_cog": symbol("settings", ICON),
		"gui/workshop_rocket": symbol("rocket_launch", ICON),
		"gui/steamworks_header": blend(grid(512, 64)[0], (24, 44, 70), (44, 92, 146)),
		"gui/speech_lid": sketch(32, 32, lambda d, w, h: d.polygon([(0, 0), (w, 0), (0, h)], WHITE)),
		"icon32/muted": symbol("volume_off", 32, RED),
		"icon32/unmuted": symbol("volume_up", 32),
		"icon32/wand": symbol("wand_stars", 32, INK),
		"icon32/hand_point_090": symbol("arrow_forward", 32, INK),
		"icon32/hand_point_180": symbol("arrow_downward", 32, INK),
		"icon32/hand_property": symbol("pan_tool_alt", 32, INK),
		"icon32/color_picker": symbol("colorize", 32, INK),
		"vgui/gmod_camera": symbol("photo_camera", 256),
		"vgui/gmod_tool": symbol("construction", 256),
		"vgui/minixhair": sketch(16, 16, lambda d, w, h: (d.ellipse([w * 0.15, h * 0.15, w * 0.85, h * 0.85], outline=INK, width=w // 6), d.ellipse([w * 0.22, h * 0.22, w * 0.78, h * 0.78], outline=WHITE, width=w // 10))),
		"gmod/recording": symbol("radio_button_checked", 64, RED),
		"gmod/edit_fog": symbol("foggy", ICON, WHITE, (84, 100, 120)),
		"gmod/edit_sky": symbol("cloud", ICON, WHITE, (70, 140, 210)),
		"gmod/edit_sun": symbol("sunny", ICON, WHITE, (226, 160, 50)),
		"widgets/arrow": sketch(ICON, 32, lambda d, w, h: (d.rectangle([0, h * 0.4, w * 0.8, h * 0.6], WHITE), d.polygon([(w * 0.76, h * 0.1), (w - 1, h * 0.5), (w * 0.76, h * 0.9)], WHITE))),
		"widgets/scale": sketch(ICON, 32, lambda d, w, h: (d.rectangle([0, h * 0.4, w * 0.8, h * 0.6], WHITE), d.rectangle([w * 0.8, h * 0.12, w - 1, h * 0.88], WHITE))),
		"widgets/bone": sketch(ICON, 32, lambda d, w, h: d.polygon([(0, h * 0.5), (w * 0.16, h * 0.08), (w - 1, h * 0.5), (w * 0.16, h * 0.92)], WHITE)),
		"widgets/bone_small": sketch(32, 32, lambda d, w, h: d.ellipse([w * 0.1, h * 0.1, w * 0.9, h * 0.9], WHITE)),
		"widgets/disc": sketch(256, 256, lambda d, w, h: d.ellipse([w * 0.02, h * 0.02, w * 0.98, h * 0.98], outline=WHITE, width=w // 24)),
		"sprites/grip": sketch(64, 64, lambda d, w, h: d.ellipse([w * 0.2, h * 0.2, w * 0.8, h * 0.8], outline=WHITE, width=w // 14)),
		"sprites/grip_hover": sketch(64, 64, lambda d, w, h: (d.ellipse([w * 0.12, h * 0.12, w * 0.88, h * 0.88], outline=WHITE, width=w // 10), d.ellipse([w * 0.38, h * 0.38, w * 0.62, h * 0.62], WHITE))),
	}
	faces = {
		"angry_eyebrows": "sentiment_extremely_dissatisfied", "clear": "block", "close_eyes": "visibility_off", "grin": "sentiment_very_satisfied",
		"normal_eyebrows": "sentiment_neutral", "open_eyes": "visibility", "sad": "sentiment_dissatisfied", "smile": "sentiment_satisfied",
		"sorry_eyebrows": "sentiment_stressed"
	}
	return images | {f"vgui/face/{name}": symbol(shown, 64, INK, (244, 206, 90), 0.85) for name, shown in faces.items()}


# what the paint tool leaves on walls

def draw_paint():
	def cross(d, w, h):
		d.line([(w * 0.15, h * 0.15), (w * 0.85, h * 0.85)], WHITE, w // 9)
		d.line([(w * 0.85, h * 0.15), (w * 0.15, h * 0.85)], WHITE, w // 9)

	def lattice(d, w, h):
		for i in (1, 2):
			d.line([(w * i / 3, h * 0.05), (w * i / 3, h * 0.95)], WHITE, w // 24)
			d.line([(w * 0.05, h * i / 3), (w * 0.95, h * i / 3)], WHITE, w // 24)

	ring = lambda d, w, h: d.ellipse([w * 0.12, h * 0.12, w * 0.88, h * 0.88], outline=WHITE, width=w // 9)
	x, y = grid(ICON)
	spot = np.clip(1 - np.hypot(x * 2 - 1, y * 2 - 1), 0, 1)
	return {
		"decals/cross": sketch(ICON, ICON, cross),
		"decals/nought": sketch(ICON, ICON, ring),
		"decals/noughtsncrosses": sketch(ICON, ICON, lattice),
		"decals/smile": symbol("sentiment_satisfied", ICON, WHITE, share=0.95),
		"decals/eye": symbol("visibility", ICON, WHITE, share=0.95),
		"decals/dark": blend(np.zeros_like(x), (0, 0, 0), WHITE, spot),
		"decals/light": blend(np.zeros_like(x), WHITE, WHITE, spot),
	}


def draw_particles():
	x, y = grid(64)
	away = np.hypot(x * 2 - 1, y * 2 - 1)
	hills = np.array(Image.fromarray((noise(256, 4, 701) * 255).astype(np.uint8)).resize((64, 64))) / 255
	puff = np.clip(1.05 - away, 0, 1) ** 0.8 * (0.35 + hills * 0.75)
	return {
		"particles/smokey": blend(hills, (170, 172, 176), WHITE, puff),
		"particle/smokestack": blend(hills, (170, 172, 176), WHITE, puff),
		"particle/smokesprites_0001": blend(hills, (170, 172, 176), WHITE, puff),
		"particles/balloon_bit": sketch(32, 32, lambda d, w, h: d.polygon([(w * 0.2, h * 0.1), (w * 0.85, h * 0.3), (w * 0.7, h * 0.9), (w * 0.3, h * 0.7)], WHITE)),
		"sprites/bubble": blend(np.zeros_like(x), WHITE, WHITE, np.clip(1 - np.abs(away - 0.8) * 7, 0, 1) * 0.9 + np.clip(1 - np.hypot(x - 0.36, y - 0.32) * 10, 0, 1) + (away < 0.8) * 0.12),
		"sprites/heatwave": blend(np.zeros_like(x), WHITE, WHITE, np.clip(1 - away, 0, 1) * 0.06),
	}


# what glows, burns and splashes, on nothing

def glow(colour, size=64):
	x, y = grid(size)
	light = np.clip(1 - np.hypot(x * 2 - 1, y * 2 - 1), 0, 1)
	return blend(light ** 3, colour, WHITE, light ** 1.8)


# a ball of flame that is hottest in the middle and frayed at its edge
def flame(hot, warm, seed, rise=0.0):
	x, y = grid(ICON)
	hills = np.array(Image.fromarray((noise(256, 4, seed) * 255).astype(np.uint8)).resize((ICON, ICON))) / 255
	width = 1 - rise * (1 - y)
	heat = np.clip(1.15 - np.hypot((x * 2 - 1) / np.maximum(width, 0.1), (y * 2 - 1) * (1 - rise * 0.2)) - hills * 0.7, 0, 1)
	return blend(heat * 1.8, warm, hot, heat * 2.4)


def flash(colour, points, seed):
	x, y = grid(ICON)
	x, y = x * 2 - 1, y * 2 - 1
	random = np.random.default_rng(seed)
	turn, away = np.arctan2(y, x), np.hypot(x, y)
	reach = sum(np.clip(np.cos(turn - start), 0, 1) ** 40 * length for start, length in zip(np.arange(points) * 2 * np.pi / points + random.random(points) * 0.3, 0.45 + random.random(points) * 0.5))
	light = np.clip(1 - away / (0.28 + reach), 0, 1)
	return blend(light * 1.6, colour, WHITE, light * 2)


# a torn puddle with loose drops around it
def splatter(colour, count, seed, spread=0.42, size=0.022):
	x, y = grid(ICON)
	hills = np.array(Image.fromarray((noise(256, 7, seed) * 255).astype(np.uint8)).resize((ICON, ICON))) / 255
	middle = np.clip((0.95 - np.hypot(x * 2 - 1, y * 2 - 1) * 1.15 - hills) * 9, 0, 1)
	random = np.random.default_rng(seed)

	def draw(d, w, h):
		for _ in range(count):
			turn, away, wide = random.random() * 2 * np.pi, (0.4 + 0.6 * random.random()) * spread, size * random.random() + 0.004
			px, py = w * (0.5 + np.cos(turn) * away), h * (0.5 + np.sin(turn) * away)
			d.ellipse([px - w * wide, py - h * wide, px + w * wide, py + h * wide], colour)

	image = blend(hills, [part * 0.6 for part in colour], colour, middle)
	image.alpha_composite(sketch(ICON, ICON, draw))
	return image


def fleck(colour, seed):
	random = np.random.default_rng(seed)
	points = [(0.5 + np.cos(turn) * (0.22 + random.random() * 0.24), 0.5 + np.sin(turn) * (0.22 + random.random() * 0.24)) for turn in np.arange(6) * np.pi / 3]
	return sketch(32, 32, lambda d, w, h: d.polygon([(w * x, h * y) for x, y in points], colour))


# cracks that run out from one point
def crack(seed, count=9):
	random = np.random.default_rng(seed)

	def draw(d, w, h):
		for i in range(count):
			turn, x, y = i * 2 * np.pi / count + random.random() * 0.5, 0.5, 0.5

			for step in range(5):
				turn += random.random() * 0.7 - 0.35
				near, (x, y) = (x, y), (x + np.cos(turn) * 0.085, y + np.sin(turn) * 0.085)
				d.line([(near[0] * w, near[1] * h), (x * w, y * h)], (226, 234, 238), max(1, (5 - step) * SCALE // 3))

		d.ellipse([w * 0.47, h * 0.47, w * 0.53, h * 0.53], (30, 32, 34))

	return sketch(ICON, ICON, draw)


def draw_splats():
	return {
		"decals/paint_pink": splatter((236, 84, 160), 34, 951),
		"decals/paint_green": splatter((92, 196, 70), 34, 961),
		"decals/paint_blue": splatter((56, 116, 226), 34, 971),
		"decals/paint_beer": splatter((176, 132, 60), 30, 981),
		"decals/paint_wet": splatter((74, 80, 86), 40, 991),
		"decals/paint_white": splatter((232, 232, 224), 12, 1001),
		"decals/cut": sketch(128, 32, lambda d, w, h: d.polygon([(0, h * 0.5), (w * 0.4, h * 0.36), (w, h * 0.46), (w * 0.5, h * 0.62)], (24, 22, 20))),
		"decals/crack": crack(1011),
	}


def draw_sprites():
	x, y = grid(ICON)
	away = np.hypot(x * 2 - 1, y * 2 - 1)
	fire, ember = (255, 236, 170), (232, 92, 20)
	return {
		"sprites/glow_orange": glow((255, 140, 40)),
		"sprites/glow_yellow": glow((255, 216, 80)),
		"sprites/glow_red": glow((255, 50, 40)),
		"sprites/glow_green": glow((80, 255, 90)),
		"sprites/glow_blue": glow((70, 140, 255)),
		"effects/fire_cloud1": flame(fire, ember, 801),
		"effects/fire_cloud2": flame(fire, ember, 811),
		"sprites/flamelet1": flame(fire, ember, 821, 0.7),
		"effects/muzzleflash1": flash((255, 176, 70), 5, 831),
		"effects/muzzleflash2": flash((255, 176, 70), 7, 841),
		"effects/combinemuzzle1": flash((90, 170, 255), 6, 851),
		"effects/blood_core": splatter((112, 10, 10), 26, 861),
		"effects/blood_drop": splatter((112, 10, 10), 14, 871, 0.34),
		"effects/splash1": splatter((222, 234, 242), 70, 881, 0.46, 0.016),
		"effects/slime1": splatter((96, 150, 40), 16, 891),
		"effects/fleck_cement1": fleck((150, 148, 142), 901),
		"effects/fleck_wood1": fleck((134, 98, 60), 911),
		"effects/fleck_glass1": fleck((206, 226, 234), 921),
		"particle/snow": blend(np.zeros_like(x), WHITE, WHITE, np.clip(1.2 - away * 1.6, 0, 1)),
		"particle/rain": blend(np.zeros_like(x), (200, 214, 226), WHITE, np.clip(1 - np.abs(x - 0.5) * 40, 0, 1) * np.sin(y * np.pi) * 0.6),
		"particle/particle_noisesphere": blend(noise(ICON, 6, 931), (120, 120, 120), WHITE, np.clip((1 - away) * 6, 0, 1)),
	}


def main():
	folder = Path(sys.argv[1])

	for draw in (draw_surfaces, draw_trails, draw_lights, draw_overlays, draw_effects, draw_patterns, draw_emitters, draw_menus, draw_paint, draw_particles, draw_sprites, draw_splats):
		for name, image in draw().items():
			path = folder / f"{name}.png"
			path.parent.mkdir(parents=True, exist_ok=True)
			image.save(path, optimize=True)


if __name__ == "__main__":
	main()
