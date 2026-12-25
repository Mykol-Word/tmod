"""draws the images gmod's own lua expects its engine to have, so that none of gmod's are needed

usage: gmod_images.py <output folder> <material symbols font of the engine>
"""

import colorsys
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter, ImageFont

SIZE = 512
SCALE = 8

INK = (62, 65, 70)
FAINT = (150, 153, 158)
WHITE = (255, 255, 255)
BLUE = (64, 148, 226)
BLUE_LIGHT = (108, 178, 242)
BLUE_DARK = (42, 112, 180)
EDGE = (128, 131, 136)
LIGHT = (238, 239, 241)
LIGHTER = (249, 250, 251)
MIDDLE = (218, 220, 223)
SHADE = (198, 200, 204)

# colours of text and lines, by the 8 pixel column they are in and whether they are in the lower row
MIDNIGHT = (44, 50, 60, 255)
SWATCHES = {
	(0, 0): WHITE, (1, 0): (205, 207, 210),
	(2, 0): INK, (3, 0): BLUE_DARK, (2, 1): WHITE, (3, 1): FAINT,
	(4, 0): INK, (5, 0): BLUE_DARK, (4, 1): INK, (5, 1): FAINT,
	(6, 0): (225, 227, 230), (7, 0): WHITE, (6, 1): WHITE, (7, 1): FAINT,
	(8, 0): (232, 234, 236), (9, 0): WHITE, (8, 1): INK, (9, 1): BLUE,
	(10, 0): SHADE, (11, 0): INK, (10, 1): BLUE_DARK, (11, 1): BLUE_DARK,
	(12, 0): SHADE, (13, 0): BLUE, (12, 1): BLUE_LIGHT, (13, 1): INK,
	(14, 0): LIGHTER, (15, 0): BLUE, (14, 1): (222, 236, 250), (15, 1): SHADE,
	(16, 0): INK, (17, 0): WHITE, (16, 1): INK,
	(18, 1): WHITE, (19, 1): WHITE,
	(20, 0): INK, (21, 0): BLUE_DARK, (20, 1): WHITE, (21, 1): LIGHTER,
	(22, 0): (222, 236, 250), (23, 0): BLUE, (22, 1): INK, (23, 1): BLUE_DARK,
	(24, 0): WHITE, (25, 0): LIGHT, (24, 1): (214, 230, 246), (25, 1): BLUE,
	(26, 1): INK,
}


class Sheet:
	"""an image drawn larger than it is saved, so that edges come out smooth"""

	def __init__(self, width, height):
		self.size = (width, height)
		self.image = Image.new("RGBA", (width * SCALE, height * SCALE), (0, 0, 0, 0))

	def shape(self, draw):
		layer = Image.new("RGBA", self.image.size, (0, 0, 0, 0))
		draw(ImageDraw.Draw(layer))
		self.image.alpha_composite(layer)

	def box(self, x, y, w, h, fill, edge=None, radius=3.0, corners=(True, True, True, True)):
		area = [x * SCALE, y * SCALE, (x + w) * SCALE - 1, (y + h) * SCALE - 1]
		self.shape(lambda d: d.rounded_rectangle(area, radius * SCALE, fill=edge or fill, corners=corners))

		if edge:
			inner = [area[0] + SCALE, area[1] + SCALE, area[2] - SCALE, area[3] - SCALE]
			self.shape(lambda d: d.rounded_rectangle(inner, max(radius - 1, 0) * SCALE, fill=fill, corners=corners))

	def circle(self, x, y, radius, fill):
		self.shape(lambda d: d.ellipse([(x - radius) * SCALE, (y - radius) * SCALE, (x + radius) * SCALE, (y + radius) * SCALE], fill=fill))

	def line(self, points, fill, width=1.6):
		self.shape(lambda d: d.line([(x * SCALE, y * SCALE) for x, y in points], fill=fill, width=int(width * SCALE), joint="curve"))

	def polygon(self, points, fill):
		self.shape(lambda d: d.polygon([(x * SCALE, y * SCALE) for x, y in points], fill=fill))

	def arrow(self, x, y, side, fill, size=3.0):
		"""draws a small triangle around a point, pointing to a side"""
		ahead, across = {"left": ((-1, 0), (0, 1)), "right": ((1, 0), (0, 1)), "up": ((0, -1), (1, 0)), "down": ((0, 1), (1, 0))}[side]
		tip = (x + ahead[0] * size * 0.6, y + ahead[1] * size * 0.6)
		back = (x - ahead[0] * size * 0.6, y - ahead[1] * size * 0.6)
		self.polygon([tip, (back[0] + across[0] * size, back[1] + across[1] * size), (back[0] - across[0] * size, back[1] - across[1] * size)], fill)

	def finish(self):
		# colours are weighed by how solid they are, or edges would turn dark
		return self.image.convert("RGBa").resize(self.size, Image.BOX).convert("RGBA")


def draw_windows(s):
	for x, title in ((0, (52, 55, 60, 255)), (128, (76, 79, 84, 250))):
		s.box(x, 0, 127, 127, (92, 95, 100, 250), (34, 36, 40, 255), 4)
		s.box(x + 1, 1, 125, 23, title, None, 3, (True, True, False, False))

	icons = {32: "close", 128: "mini", 224: "maxi"}
	for start, icon in icons.items():
		for i, back in enumerate((None, (205, 62, 56) if icon == "close" else (110, 114, 120), (160, 42, 38) if icon == "close" else BLUE_DARK)):
			for y, kind in ((448, icon), (480, "restore")) if icon == "maxi" else ((448, icon),):
				x = start + i * 32
				if back:
					s.box(x + 3, y + 4, 25, 16, back + (255,), None, 3)
				ink = (235, 236, 238, 255)
				if kind == "close":
					s.line([(x + 12, y + 8.5), (x + 19, y + 15.5)], ink)
					s.line([(x + 19, y + 8.5), (x + 12, y + 15.5)], ink)
				elif kind == "mini":
					s.line([(x + 11.5, y + 14.5), (x + 19.5, y + 14.5)], ink)
				else:
					s.line([(x + 12, y + 8.5), (x + 19, y + 8.5), (x + 19, y + 15.5), (x + 12, y + 15.5), (x + 12, y + 7.8)], ink, 1.3)


def draw_panels(s):
	for x, y, fill in ((256, 0, LIGHT), (320, 0, LIGHTER), (256, 64, (112, 115, 120)), (320, 64, (190, 218, 246))):
		s.box(x, y, 63, 63, fill, EDGE, 3)
	s.box(256, 128, 127, 127, LIGHTER, EDGE, 3)
	s.box(384, 32, 31, 31, BLUE + (90,), BLUE + (255,), 2)
	s.box(384, 64, 31, 31, (255, 247, 214), (150, 138, 92), 3)
	s.box(384, 0, 31, 31, SHADE, EDGE, 3)
	s.box(416, 0, 31, 31, (92, 186, 92), (58, 134, 58), 3)

	blurred = Image.new("RGBA", s.image.size, (0, 0, 0, 0))
	ImageDraw.Draw(blurred).rounded_rectangle([452 * SCALE, 4 * SCALE, 475 * SCALE, 27 * SCALE], 4 * SCALE, fill=(0, 0, 0, 120))
	s.image.alpha_composite(blurred.crop((448 * SCALE, 0, 479 * SCALE, 31 * SCALE)).filter(ImageFilter.GaussianBlur(2 * SCALE)), (448 * SCALE, 0))


def draw_buttons(s):
	states = ((LIGHT, EDGE), (LIGHTER, BLUE), (MIDDLE, SHADE), (BLUE, BLUE_DARK))
	for i, (fill, edge) in enumerate(states):
		s.box(480, i * 32, 31, 31, fill, edge, 3)

	marks = (INK, BLUE_DARK, WHITE, FAINT)
	order = (states[0], states[1], states[3], states[2])
	for i, ((fill, edge), mark) in enumerate(zip(order, marks)):
		s.box(384, 336 + i * 32, 127, 31, fill, edge, 3)
		s.arrow(503.5, 279.5 + i * 16, "down", mark)
		s.arrow(387.5 + i * 8, 115.5, "up", mark, 2.4)
		s.arrow(387.5 + i * 8, 123.5, "down", mark, 2.4)
		s.box(419.5, 32.5 + i * 16, 8, 14, fill, edge, 2.5)
		s.box(432.5, 35.5 + i * 16, 14, 8, fill, edge, 2.5)

	s.box(384, 208, 15, 127, (208, 210, 214), None, 3)
	s.box(384, 128, 127, 15, (208, 210, 214), None, 3)
	for i, (fill, edge) in enumerate(order):
		s.box(400 + i * 16, 208, 15, 127, fill, edge, 3)
		s.box(384, 144 + i * 16, 127, 15, fill, edge, 3)

	for i, side in enumerate(("left", "up", "right", "down")):
		for x, y, state, mark in ((464, 208, 0, INK), (480, 208, 1, BLUE_DARK), (464, 272, 2, WHITE)):
			fill, edge = order[state]
			s.box(x, y + i * 16, 15, 15, fill, edge, 2)
			s.arrow(x + 7.5, y + i * 16 + 7.5, side, mark)


def draw_marks(s):
	for y, fill, edge, mark in ((32, WHITE, EDGE, BLUE_DARK), (48, MIDDLE, SHADE, FAINT)):
		for x in (448, 464):
			s.box(x, y, 15, 15, fill, edge, 2)
			s.circle(x + 7.5, y + 39.5, 7, edge)
			s.circle(x + 7.5, y + 39.5, 6, fill)
		s.line([(451, y + 7.5), (454.3, y + 10.8), (460, y + 4.2)], mark, 2)
		s.circle(455.5, y + 39.5, 3.2, mark)

	for x in (448, 464):
		s.box(x + 1, 97, 13, 13, WHITE, EDGE, 2)
		s.line([(x + 4, 103.5), (x + 11, 103.5)], INK, 1.3)
	s.line([(455.5, 100), (455.5, 107)], INK, 1.3)
	s.line([(451, 119.5), (454.3, 122.8), (460, 116.2)], INK, 2)
	s.arrow(471.5, 119.5, "right", INK)


def draw_fields(s):
	s.box(0, 128, 127, 21, LIGHT, None, 0)
	s.box(0, 148, 127, 1, SHADE, None, 0)
	s.box(0, 150, 127, 21, WHITE, EDGE, 2)
	s.box(0, 172, 127, 21, WHITE, BLUE, 2)
	s.box(0, 194, 127, 21, MIDDLE, SHADE, 2)
	s.box(128, 128, 127, 63, LIGHTER, EDGE, 3)
	s.box(129, 129, 22, 61, LIGHT, None, 2)
	s.box(128, 192, 127, 63, LIGHTER, EDGE, 3)
	s.box(128, 256, 127, 31, (206, 227, 248), (150, 194, 236), 3)
	s.box(128, 288, 127, 3, SHADE, None, 0)


def draw_tabs(s):
	s.box(0, 256, 127, 127, LIGHT, EDGE, 3)
	s.box(128, 352, 127, 31, (92, 95, 100), None, 0)
	tabs = ((0, 384, 63, 31, (1, 1, 0, 0)), (0, 416, 63, 31, (0, 0, 1, 1)), (64, 384, 31, 63, (1, 0, 0, 1)), (96, 384, 31, 63, (0, 1, 1, 0)))
	for x, y, w, h, corners in tabs:
		s.box(x, y, w, h, LIGHT, EDGE, 4, corners)
		s.box(x + 128, y, w, h, (112, 115, 120), (70, 73, 78), 4, corners)


def draw_lists(s):
	s.box(256, 256, 63, 127, LIGHTER, EDGE, 3)
	for x, y, fill in ((320, 256, BLUE), (320, 288, BLUE), (320, 320, (214, 230, 246)), (352, 256, LIGHT), (352, 288, LIGHTER)):
		s.box(x, y, 31, 31, fill, None, 0)
	s.box(256, 384, 63, 63, LIGHT, EDGE, 3)
	s.box(320, 352, 63, 31, BLUE, BLUE_DARK, 3)
	s.box(320, 384, 63, 63, LIGHTER, BLUE_DARK, 3)
	s.box(320, 384, 63, 20, BLUE, BLUE_DARK, 3, (True, True, False, False))


def draw_skin():
	s = Sheet(SIZE, SIZE)
	for draw in (draw_windows, draw_panels, draw_buttons, draw_marks, draw_fields, draw_tabs, draw_lists):
		draw(s)
	for (column, row), colour in SWATCHES.items():
		s.box(column * 8, 504 - row * 8, 8, 8, colour, None, 0)
	return s.finish()


def make_image(width, height, alpha, colour=WHITE):
	"""returns an image whose alpha is given by a function of the place in it, from 0 to 1"""
	image = Image.new("RGBA", (width, height))
	image.putdata([colour + (round(min(max(alpha((x + 0.5) / width, (y + 0.5) / height), 0), 1) * 255),) for y in range(height) for x in range(width)])
	return image


def far(x, y):
	"""returns how far a place is from the middle, with 1 at the edges"""
	return ((x * 2 - 1) ** 2 + (y * 2 - 1) ** 2) ** 0.5


def draw_arrow():
	s = Sheet(32, 32)
	s.arrow(16, 16, "down", WHITE, 9)
	return s.finish()


def make_corner(size):
	"""returns the top left corner of a rounded box"""
	return make_image(size, size, lambda x, y: (1 - ((1 - x) ** 2 + (1 - y) ** 2) ** 0.5) * size + 0.5)


def draw_mouse(part):
	"""returns a mouse with one of its buttons marked"""
	image = Image.new("RGBA", (16 * SCALE, 16 * SCALE))
	draw = ImageDraw.Draw(image)
	box = [3 * SCALE, SCALE, 13 * SCALE, 15 * SCALE]
	draw.rounded_rectangle(box, 5 * SCALE, fill=LIGHTER)

	if part != "wheel":
		left = 3 if part == "left" else 8
		mark = Image.new("RGBA", image.size)
		ImageDraw.Draw(mark).rectangle([left * SCALE, SCALE, (left + 5) * SCALE, 7 * SCALE], fill=BLUE)
		image.paste(mark, mask=Image.composite(mark, Image.new("RGBA", image.size), image).getchannel("A"))

	draw.rounded_rectangle(box, 5 * SCALE, outline=INK, width=SCALE)
	draw.line([3 * SCALE, 7 * SCALE, 13 * SCALE, 7 * SCALE], INK, SCALE)
	draw.rounded_rectangle([7 * SCALE, 3 * SCALE, 9 * SCALE, 6 * SCALE], SCALE, fill=BLUE if part == "wheel" else INK)
	return image.resize((16, 16), Image.LANCZOS)


def draw_key(text):
	"""returns a key of the keyboard"""
	image = Image.new("RGBA", (16 * SCALE, 16 * SCALE))
	draw = ImageDraw.Draw(image)
	draw.rounded_rectangle([SCALE, SCALE, 15 * SCALE, 15 * SCALE], 3 * SCALE, fill=LIGHTER, outline=INK, width=SCALE)
	draw.text((8 * SCALE, 8 * SCALE), text, INK, ImageFont.load_default(10 * SCALE), "mm")
	return image.resize((16, 16), Image.LANCZOS)


def draw_hues():
	"""returns every hue from red at the top to red at the bottom"""
	image = Image.new("RGBA", (16, 256))
	image.putdata([tuple(round(part * 255) for part in colorsys.hsv_to_rgb(y / 255, 1, 1)) + (255,) for y in range(256) for _ in range(16)])
	return image


def draw_checks():
	"""returns the squares shown behind see-through colours"""
	image = Image.new("RGBA", (128, 128), WHITE)
	draw = ImageDraw.Draw(image)

	for i in range(256):
		if (i % 16 + i // 16) % 2:
			draw.rectangle([i % 16 * 8, i // 16 * 8, i % 16 * 8 + 7, i // 16 * 8 + 7], (190, 192, 196))

	return image


# what the pictures of trouble in terrorist town, which comes with gmod, show here
TTT = {
	"beacon": "cell_tower", "binoc": "visibility", "c4": "timer", "c4warn": "warning", "cbar": "construction",
	"cse": "camera_indoor", "deagle": "target", "defuser": "content_cut", "flare": "local_fire_department", "glock": "target",
	"health": "medical_services", "id": "badge", "knife": "swords", "launch": "air", "m16": "my_location", "m249": "my_location",
	"mac": "my_location", "nades": "explosion", "pistol": "target", "polter": "gavel", "radio": "radio", "scout": "center_focus_strong",
	"shotgun": "grain", "silenced": "volume_off", "tport": "switch_access_shortcut", "ump": "bolt", "wtester": "fingerprint",
	"armor": "shield", "disguise": "theater_comedy", "radar": "radar", "head": "face", "fall": "south", "splode": "explosion",
	"bullet": "target", "code": "pin", "corpse": "skull", "skull": "skull", "det": "search", "fire": "local_fire_department",
	"foot": "footprint", "halp": "sos", "inno": "person", "lastid": "badge", "list": "list", "rock": "landscape", "rpg": "rocket_launch",
	"time": "schedule", "traitor": "skull"
}
TTT_MARKS = {
	"c4_bomb": "timer", "c4_cut": "content_cut", "custom_marker": "flag", "det_beacon": "cell_tower", "sample_scan": "fingerprint",
	"sprite_traitor": "skull", "tbut_hand_filled": "back_hand", "tbut_hand_line": "touch_app"
}


# returns one of google's material symbols, in white and with a tile behind it if that has a colour
def draw_symbol(name, size, tile=None):
	font = ImageFont.truetype(sys.argv[2], round(size * SCALE * (0.72 if tile else 0.95)))
	image = Image.new("RGBA", (size * SCALE, size * SCALE), (255, 255, 255, 0))
	draw = ImageDraw.Draw(image)

	if tile:
		draw.rounded_rectangle((0, 0, size * SCALE - 1, size * SCALE - 1), size * SCALE // 10, tile)

	if font.getlength(name) > font.size * 1.5:
		raise ValueError(f"no symbol {name}")

	draw.text((size * SCALE / 2, size * SCALE / 2), name, WHITE, font, "mm")
	return image.resize((size, size), Image.LANCZOS)


def main():
	folder = Path(sys.argv[1])
	images = {
		"gwenskin/gmoddefault": draw_skin(),
		"vgui/white": make_image(8, 8, lambda x, y: 1),
		"vgui/gradient-l": make_image(256, 8, lambda x, y: 1 - x),
		"vgui/gradient-r": make_image(256, 8, lambda x, y: x),
		"vgui/gradient-u": make_image(8, 256, lambda x, y: 1 - y),
		"vgui/gradient-d": make_image(8, 256, lambda x, y: y),
		"gui/gradient": make_image(256, 8, lambda x, y: 1 - x),
		"gui/gradient_up": make_image(8, 256, lambda x, y: y),
		"gui/gradient_down": make_image(8, 256, lambda x, y: 1 - y),
		"gui/center_gradient": make_image(256, 8, lambda x, y: 1 - abs(x * 2 - 1)),
		"gui/sm_hover": make_image(64, 64, lambda x, y: (max(abs(x * 2 - 1), abs(y * 2 - 1)) ** 6) * 0.8, BLUE_LIGHT),
		"gui/icorner8": make_image(8, 8, lambda x, y: ((1 - x) ** 2 + (1 - y) ** 2) ** 0.5 * 8 - 7.5),
		"gui/alpha_grid": draw_checks(),
		"gui/colors": draw_hues(),
		"gui/lmb": draw_mouse("left"),
		"gui/rmb": draw_mouse("right"),
		"gui/mwheel": draw_mouse("wheel"),
		"gui/e": draw_key("E"),
		"gui/r": draw_key("R"),
		"vgui/arrow": draw_arrow(),
		"vgui/ttt/c4_wire": make_image(128, 32, lambda x, y: (0.2 - abs(y - 0.5)) * 16),
		"vgui/ttt/c4_wire_cut": make_image(128, 32, lambda x, y: min((0.2 - abs(y - 0.5)) * 16, (abs(x - 0.5) - 0.08) * 32)),
		"vgui/ttt/slotcap": make_image(64, 64, lambda x, y: 0.4, INK),
		"sprites/light_glow": make_image(128, 128, lambda x, y: max(1 - far(x, y), 0) ** 2),
		"sprites/spot": make_image(64, 64, lambda x, y: (1 - far(x, y)) * 32),
		"sprites/ring": make_image(128, 128, lambda x, y: 1 - abs(far(x, y) - 0.86) * 12),
		"sprites/beam": make_image(64, 8, lambda x, y: 1 - abs(x * 2 - 1)),
	}
	images |= {f"gui/corner{size}": make_corner(size) for size in (8, 16, 32, 64, 512)}

	images |= {f"vgui/ttt/icon_{name}": draw_symbol(symbol, 64, MIDNIGHT) for name, symbol in TTT.items()}
	images |= {f"vgui/ttt/{name}": draw_symbol(symbol, 64) for name, symbol in TTT_MARKS.items()}

	images["vgui/ttt/score_logo"] = Image.new("RGBA", (256, 256), (255, 255, 255, 0))
	images["vgui/ttt/score_logo"].paste(draw_symbol("skull", 88), (20, 4))

	for name, image in images.items():
		path = folder / f"{name}.png"
		path.parent.mkdir(parents=True, exist_ok=True)
		image.save(path, optimize=True)


main()
