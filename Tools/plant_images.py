"""draws the leaves, needles and bark of the plants that show in place of gmod's

usage: plant_images.py <output folder>
"""

import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

from material_images import SCALE, noise

SIZE = 512
WIDE = SIZE * SCALE
TWIG = (74, 58, 40)
LEAF_DARK, LEAF_LIGHT = (44, 56, 26), (104, 114, 58)
NEEDLE_DARK, NEEDLE_LIGHT = (30, 48, 26), (82, 102, 56)


def mix(first, second, share):
	return tuple(int(a + (b - a) * share) for a, b in zip(first, second))


# returns a place some way from another at an angle
def reach(place, angle, length):
	return place[0] + np.cos(angle) * length, place[1] + np.sin(angle) * length


def leaf(draw, place, angle, length, colour):
	tip = reach(place, angle, length)
	sides = [reach(reach(place, angle, length * along), angle + turn * np.pi / 2, length * wide) for turn in (1, -1) for along, wide in ((0.2, 0.17), (0.45, 0.25), (0.75, 0.15))]
	draw.polygon([place, *sides[:3], tip, *reversed(sides[3:])], fill=colour + (255,))
	draw.line([place, tip], fill=mix(colour, LEAF_LIGHT, 0.4) + (255,), width=SCALE)


# saves a picture at its final size, with the edges' own colour kept behind what is see through
def save(image, folder, name, behind):
	small = np.array(image.convert("RGBa").resize((SIZE, SIZE), Image.BOX).convert("RGBA")).astype(float)
	hidden = small[..., 3:] < 8
	small[..., :3] = np.where(hidden, np.array(behind, float), small[..., :3])
	Image.fromarray(small.round().astype(np.uint8), "RGBA").save(folder / f"{name}_color.png", optimize=True)


# a round cluster of twigs full of leaves, the ones on top lit more
def leaves(folder):
	random = np.random.default_rng(4)
	image = Image.new("RGBA", (WIDE, WIDE), (0, 0, 0, 0))
	draw = ImageDraw.Draw(image)
	middle = (WIDE / 2, WIDE / 2)

	for layer in range(5):
		for twig in range(20):
			angle = (twig + random.random()) / 20 * np.pi * 2
			start = reach(middle, random.random() * np.pi * 2, WIDE * random.uniform(0, 0.24))
			length = WIDE * random.uniform(0.1, 0.2)
			draw.line([start, reach(start, angle, length)], fill=TWIG + (255,), width=SCALE * 2)

			for along in np.linspace(0.1, 1, 6):
				turn = random.choice((-1, 1)) * random.uniform(0.3, 1.1)
				colour = mix(LEAF_DARK, LEAF_LIGHT, min(1, layer / 5 + random.random() * 0.35))
				leaf(draw, reach(start, angle, length * along), angle + turn, WIDE * random.uniform(0.06, 0.095), colour)

	save(image, folder, "leaves", mix(LEAF_DARK, LEAF_LIGHT, 0.4))


# a tuft of grass that stands on the picture's lower edge
def tuft(folder):
	random = np.random.default_rng(12)
	image = Image.new("RGBA", (WIDE, WIDE), (0, 0, 0, 0))
	draw = ImageDraw.Draw(image)

	for blade in range(90):
		foot = WIDE * random.normal(0.5, 0.13)
		height, lean = WIDE * random.uniform(0.35, 0.92), (foot / WIDE - 0.5) * 0.9 + random.uniform(-0.25, 0.25)
		wide = WIDE * random.uniform(0.006, 0.012)
		colour = mix(LEAF_DARK, LEAF_LIGHT, min(1, blade / 90 * 0.7 + random.random() * 0.3))
		spine = [(foot + lean * height * along ** 2, WIDE - height * (along - 0.12 * abs(lean) * along ** 2), wide * (1 - along) ** 0.7) for along in np.linspace(0, 1, 12)]
		draw.polygon([(x - w, y) for x, y, w in spine] + [(x + w, y) for x, y, w in reversed(spine)], fill=colour + (255,))

	save(image, folder, "tuft", mix(LEAF_DARK, LEAF_LIGHT, 0.4))


# a branch that grows from the left, with smaller ones to both sides and needles on all of them
def needles(folder):
	random = np.random.default_rng(9)
	image = Image.new("RGBA", (WIDE, WIDE), (0, 0, 0, 0))
	draw = ImageDraw.Draw(image)

	def twig(place, angle, length, width):
		draw.line([place, reach(place, angle, length)], fill=TWIG + (255,), width=width)

		for along in np.arange(0, length, SCALE * 2.2):
			for side in (-1, 1):
				colour = mix(NEEDLE_DARK, NEEDLE_LIGHT, random.random() * 0.6 + 0.4 * along / length)
				start = reach(place, angle, along)
				draw.line([start, reach(start, angle + side * random.uniform(0.5, 1), WIDE * random.uniform(0.03, 0.05))], fill=colour + (255,), width=int(SCALE * 2.2))

	for along in np.linspace(0.06, 0.85, 17):
		for side in (-1, 1):
			length = WIDE * 0.46 * np.sin(min(1, along * 3 + 0.35) * np.pi / 2) * (1.02 - along) ** 0.7
			twig((WIDE * along, WIDE / 2), side * random.uniform(0.75, 0.95), length * random.uniform(0.85, 1.1), SCALE * 2)

	twig((0, WIDE / 2), 0, WIDE * 0.94, SCALE * 6)
	save(image, folder, "needles", mix(NEEDLE_DARK, NEEDLE_LIGHT, 0.4))


# long ridges that run up a trunk, with a normal map of them
def bark(folder):
	bend = noise(SIZE, 4, 21, 3)
	x = np.arange(SIZE)[None, :] / SIZE
	ridges = np.abs(np.sin((x * 17 + bend * 2.6) * np.pi)) ** 0.6
	height = np.clip(ridges * 0.75 + noise(SIZE, 24, 22, 3) * 0.45 - 0.1, 0, 1)
	colour = np.array((38, 31, 25), float) + (np.array((122, 104, 84), float) - np.array((38, 31, 25), float)) * height[..., None]
	Image.fromarray(np.concatenate([colour, np.zeros((SIZE, SIZE, 1))], axis=2).round().astype(np.uint8), "RGBA").save(folder / "bark_color.png", optimize=True)

	across = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * 4
	down = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) * 4
	normal = np.stack([-across, down, np.ones_like(across)], axis=2)
	normal /= np.linalg.norm(normal, axis=2, keepdims=True)
	Image.fromarray(((normal * 0.5 + 0.5) * 255).round().astype(np.uint8), "RGB").save(folder / "bark_normal.png", optimize=True)


if __name__ == "__main__":
	target = Path(sys.argv[1])
	leaves(target)
	needles(target)
	bark(target)
	tuft(target)
