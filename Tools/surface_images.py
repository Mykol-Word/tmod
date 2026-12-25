"""draws the surfaces of buildings that show in place of maps' materials whose files are not here

usage: surface_images.py <output folder>
"""

import sys
from pathlib import Path

import numpy as np
from PIL import Image

from material_images import grid, noise

SIZE = 512

# how many pixels of depth full height stands for
DEPTH = 6.0


# a surface being drawn: its colour, how far it stands out, and how much it shines
class Surface:
	def __init__(self, colour, height, width=SIZE):
		self.x, self.y = np.meshgrid(np.arange(width) + 0.5, np.arange(SIZE) + 0.5)
		self.colour = colour[:, :width].copy()
		self.height = height[:, :width].copy()
		self.shine = np.zeros((SIZE, width))

	# covers a box, given in pixels, with a colour at a height
	def box(self, left, top, right, bottom, colour, height, shine=0.0, grain=0.0):
		inside = (self.x >= left) & (self.x < right) & (self.y >= top) & (self.y < bottom)
		light = 1 + (noise(SIZE, 16, 71)[:, :self.x.shape[1]] - 0.5) * grain
		self.colour[inside] = (np.array(colour, float) * light[..., None])[inside]
		self.height[inside] = height
		self.shine[inside] = shine

	# darkens what is under an edge, as dirt and shade do
	def shade(self, left, top, right, bottom, share):
		inside = (self.x >= left) & (self.x < right) & (self.y >= top) & (self.y < bottom)
		fall = 1 - share * np.clip(1 - (self.y - top) / (bottom - top), 0, 1)
		self.colour[inside] *= fall[inside][..., None]

	def save(self, folder, name):
		alpha = self.shine[..., None] * 255
		colour = np.concatenate([np.clip(self.colour, 0, 255), alpha], axis=2)
		Image.fromarray(colour.round().astype(np.uint8), "RGBA").save(folder / f"{name}_color.png", optimize=True)

		across = (np.roll(self.height, -1, 1) - np.roll(self.height, 1, 1)) * DEPTH / 2
		down = (np.roll(self.height, -1, 0) - np.roll(self.height, 1, 0)) * DEPTH / 2
		normal = np.stack([-across, down, np.ones_like(across)], axis=2)
		normal /= np.linalg.norm(normal, axis=2, keepdims=True)
		Image.fromarray(((normal * 0.5 + 0.5) * 255).round().astype(np.uint8), "RGB").save(folder / f"{name}_normal.png", optimize=True)


def paint(colour, light):
	return np.array(colour, float) * light[..., None]


def plaster(seed):
	rough = noise(SIZE, 32, seed, 4)
	stains = noise(SIZE, 4, seed + 10, 3)
	return Surface(paint((178, 172, 162), 0.8 + stains * 0.22 + rough * 0.1), rough * 0.35)


def bricks(seed):
	x, y = grid(SIZE)
	row = (y * 32).astype(int)
	along = x * 16 + row % 2 * 0.5
	random = np.random.default_rng(seed).random((32, 16))[row, along.astype(int) % 16]
	is_mortar = (along % 1 < 0.06) | (y * 32 % 1 < 0.12)
	grain = noise(SIZE, 32, seed + 1)
	brick = paint((168, 128, 110), 0.68 + random * 0.34 + grain * 0.18)
	mortar = paint((172, 164, 152), 0.8 + grain * 0.2)
	return Surface(np.where(is_mortar[..., None], mortar, brick), np.where(is_mortar, 0, 0.7 + grain * 0.25))


def panels(seed):
	x, y = grid(SIZE)
	seam = np.minimum(np.minimum(x * 2 % 1, 1 - x * 2 % 1), np.minimum(y * 4 % 1, 1 - y * 4 % 1) / 2) * SIZE / 2
	shade = np.random.default_rng(seed).random((4, 2))[(y * 4).astype(int), (x * 2).astype(int)]
	grain = noise(SIZE, 32, seed + 1)
	surface = Surface(paint((176, 172, 164), 0.8 + shade * 0.12 + grain * 0.12), 0.8 + grain * 0.12)
	surface.colour[seam < 1.5] *= 0.55
	surface.height[seam < 1.5] = 0.3
	return surface


# adds a window with panes, a frame around it and a sill below
def add_window(surface, left, top, right, bottom, across, down, frame, seed):
	random = np.random.default_rng(seed)
	surface.box(left - 12, top - 14, right + 12, bottom + 4, (188, 184, 174), 1.0, grain=0.2)
	surface.box(left, top, right, bottom, frame, 0.1, grain=0.2)
	width, height = (right - left) / across, (bottom - top) / down

	for column in range(across):
		for row in range(down):
			dark = random.uniform(0.75, 1.15)
			x, y = left + column * width, top + row * height
			surface.box(x + 5, y + 5, x + width - 5, y + height - 5, (52 * dark, 62 * dark, 70 * dark), 0, 1)

	# a blind pulled down some of the way
	if random.random() < 0.6:
		surface.colour[int(top) + 5:int(top + (bottom - top) * random.uniform(0.15, 0.45)), int(left) + 5:int(right) - 5] *= 1.9

	surface.shade(left, top, right, top + 26, 0.55)
	surface.box(left - 20, bottom, right + 20, bottom + 14, (194, 190, 180), 1.4, grain=0.2)
	surface.shade(left - 14, bottom + 14, right + 14, bottom + 70, 0.28)


# adds the ledge between two storeys, which the top and bottom of the picture share
def add_ledge(surface, colour):
	surface.box(0, SIZE - 16, SIZE, SIZE, colour, 1.3, grain=0.2)
	surface.shade(0, 0, SIZE, 34, 0.3)


def draw_facades(folder):
	surface = plaster(1)
	add_window(surface, 72, 120, 184, 360, 2, 3, (206, 202, 192), 1)
	add_window(surface, 328, 120, 440, 360, 2, 3, (206, 202, 192), 4)
	add_ledge(surface, (186, 182, 172))
	surface.save(folder, "facade_plaster")

	surface = bricks(2)
	add_window(surface, 78, 110, 178, 350, 1, 2, (176, 170, 158), 7)
	add_window(surface, 334, 110, 434, 350, 1, 2, (176, 170, 158), 8)
	surface.save(folder, "facade_brick")

	surface = panels(3)
	add_window(surface, 60, 130, 452, 340, 4, 1, (92, 94, 96), 12)
	add_ledge(surface, (170, 166, 158))
	surface.save(folder, "facade_panel")


def draw_openings(folder):
	light = 0.85 + noise(SIZE, 8, 21) * 0.2
	surface = Surface(paint((150, 152, 150), light), np.full((SIZE, SIZE), 0.4), SIZE // 2)
	surface.box(0, 0, 256, 512, (112, 114, 112), 0.2, grain=0.3)
	surface.box(14, 14, 242, 512, (152, 154, 152), 0.7, 0.25, 0.25)
	surface.box(18, 440, 238, 500, (176, 178, 180), 0.8, 0.7, 0.2)
	surface.box(84, 70, 172, 190, (110, 112, 112), 0.9, grain=0.2)
	surface.box(92, 78, 164, 182, (54, 64, 72), 0.3, 1)
	surface.box(200, 262, 224, 316, (186, 188, 190), 1.0, 0.8)
	surface.box(196, 282, 216, 292, (206, 208, 210), 1.3, 0.9)
	surface.save(folder, "door_metal")

	x, _ = grid(SIZE)
	grain = np.sin((x * 90 + noise(SIZE, 4, 31, 2) * 7) * 2) * 0.08 + 0.88 + noise(SIZE, 16, 33) * 0.12
	surface = Surface(paint((166, 124, 84), grain), np.full((SIZE, SIZE), 0.7), SIZE // 2)
	wood = surface.colour.copy()

	for top, bottom in ((36, 200), (230, 286), (316, 476)):
		for left in (32, 140):
			surface.box(left, top, left + 84, bottom, (96, 70, 46), 0.35)
			inner = np.s_[top + 8:bottom - 8, left + 8:left + 76]
			surface.colour[inner] = wood[inner] * 1.06
			surface.height[inner] = 0.6

	surface.box(0, 0, 8, 512, (92, 68, 46), 0.2)
	surface.box(248, 0, 256, 512, (92, 68, 46), 0.2)
	surface.box(0, 0, 256, 8, (92, 68, 46), 0.2)
	surface.box(222, 252, 238, 272, (196, 168, 98), 1.3, 0.9)
	surface.save(folder, "door_wood")

	surface = Surface(paint((150, 148, 142), light), np.full((SIZE, SIZE), 0.9))

	for column in range(4):
		for row in range(4):
			dark = np.random.default_rng(41 + column * 4 + row).uniform(0.8, 1.25)
			surface.box(column * 128 + 8, row * 128 + 8, column * 128 + 120, row * 128 + 120, (58 * dark, 68 * dark, 76 * dark), 0.2, 1)

	surface.save(folder, "window")


def draw_floors(folder):
	x, y = grid(SIZE)
	shade = np.random.default_rng(51).random((2, 2))[(y * 2).astype(int), (x * 2).astype(int)]
	grain, stains = noise(SIZE, 48, 52, 3), noise(SIZE, 5, 55)
	surface = Surface(paint((160, 158, 152), 0.74 + shade * 0.08 + grain * 0.16 + stains * 0.12), 0.8 + grain * 0.18)
	seam = np.minimum(np.minimum(x * 2 % 1, 1 - x * 2 % 1), np.minimum(y * 2 % 1, 1 - y * 2 % 1)) * SIZE / 2
	surface.colour[seam < 2.5] *= 0.6
	surface.height[seam < 2.5] = 0.2
	surface.save(folder, "pavement")

	tufts = np.random.default_rng(61).random((SIZE, SIZE))
	surface = Surface(paint((158, 154, 150), 0.72 + tufts * 0.28 + noise(SIZE, 6, 62) * 0.1), tufts * 0.6)
	surface.save(folder, "carpet")


def main():
	folder = Path(sys.argv[1])
	folder.mkdir(parents=True, exist_ok=True)
	draw_facades(folder)
	draw_openings(folder)
	draw_floors(folder)


if __name__ == "__main__":
	main()
