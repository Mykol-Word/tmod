"""packs the silk icons, which gmod knows as icon16, into one image and a list of their names

usage: icon_sheet.py <folder of icons> <output image> <output list>
"""

import sys
from pathlib import Path

from PIL import Image

SIZE = 16
COLUMNS = 32


def main():
	icons = sorted(Path(sys.argv[1]).glob("*.png"))
	rows = -(-len(icons) // COLUMNS)
	sheet = Image.new("RGBA", (COLUMNS * SIZE, rows * SIZE))

	for i, path in enumerate(icons):
		icon = Image.open(path).convert("RGBA")
		sheet.paste(icon.crop((0, 0, SIZE, SIZE)), (i % COLUMNS * SIZE, i // COLUMNS * SIZE))

	sheet.save(sys.argv[2], optimize=True)
	Path(sys.argv[3]).write_text("".join(f"{path.stem}\n" for path in icons), newline="\n")


main()
