"""writes Assets/lua/maps.txt: what the names of maps start with or are, and the game or gamemode they are listed under

usage: python Tools/map_names.py <the garrysmod folder of a clone of https://github.com/Facepunch/garrysmod>
"""

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
HIDDEN = "-"

NAME = re.compile(r'^\s*MapNames\[ "([^"]+)" \] = "([^"]+)"', re.MULTILINE)
PATTERN = re.compile(r'^\s*MapPatterns\[ "\^([\w-]+)" \] = "([^"]+)"', re.MULTILINE)
GROUP = re.compile(r'local (\w+) = \{([^}]*)\}\s*for _, map in ipairs\( \1 \) do MapNames\[ map \] = "([^"]+)"')
IGNORED = re.compile(r'\[ "([^"]+)" \] = true|^\s*"\^(\w+)",$', re.MULTILINE)


def main():
    text = (Path(sys.argv[1]) / "lua/menu/getmaps.lua").read_text(encoding="utf-8").replace("\r", "")
    names = dict(PATTERN.findall(text)) | dict(NAME.findall(text))

    for _, maps, category in GROUP.findall(text):
        names |= dict.fromkeys(re.findall(r'"([^"]+)"', maps), category)

    names |= dict.fromkeys((name or start for name, start in IGNORED.findall(text)), HIDDEN)
    target = ROOT / "Assets/lua/maps.txt"
    target.write_text("".join(f"{name} {category}\n" for name, category in sorted(names.items())), encoding="utf-8", newline="\r\n")
    print(f"{len(names)} names")


main()
