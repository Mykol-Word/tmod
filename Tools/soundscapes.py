"""writes Assets/stand_ins/soundscapes.txt: what the places gmod has by itself sound like, in the order servers number them

usage: python Tools/soundscapes.py <the garrysmod folder of a clone of https://github.com/Facepunch/garrysmod>
"""

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
MARKS = "*#@><^)(}$!?&~`+%"
KEPT = {
    "playlooping": ["volume", "pitch", "position", "attenuation", "soundlevel", "wave"],
    "playrandom": ["volume", "pitch", "position", "attenuation", "soundlevel", "time", "rndwave"],
    "playsoundscape": ["name", "volume", "position", "positionoverride", "ambientpositionoverride"],
}

TOKEN = re.compile(r'"([^"]*)"|([{}])|//[^\n]*|([^\s{}"]+)')


# returns the pairs in a block of one of source's text files
def read_block(tokens):
    pairs = []

    while (key := next(tokens, "}")) != "}":
        value = next(tokens, "")
        pairs.append((key, read_block(tokens) if value == "{" else value))

    return pairs


def read(path):
    text = path.read_text(encoding="latin-1")
    return read_block(match[1] if match[1] is not None else match[2] or match[3] for match in TOKEN.finditer(text) if not match[0].startswith("//"))


# returns a word as the format needs it
def quote(text):
    return text if re.fullmatch(r"[\w./:,-]+", text) else f'"{text}"'


# returns a path without the marks that say how it is played
def clean(path):
    return quote(path.lstrip(MARKS).replace("\\", "/").lower())


def write_entry(name, block):
    values = {key.lower(): value for key, value in reversed(block)}
    parts = []

    for key in KEPT[name]:
        if key not in values:
            continue

        if key == "rndwave":
            parts.append("rndwave { " + " ".join(f"wave {clean(path)}" for _, path in values[key]) + " }")
        else:
            parts.append(f"{key} {clean(values[key]) if key == 'wave' else quote(values[key])}")

    return f"{name} {{ {' '.join(parts)} }}"


def main():
    scripts = Path(sys.argv[1]) / "scripts"
    lines = ["// what the places gmod has by itself sound like, in the order servers number them, written by Tools/soundscapes.py"]

    for _, path in read(scripts / "soundscapes_manifest.txt")[0][1]:
        for name, block in read(scripts.parent / path):
            entries = [write_entry(key.lower(), value) for key, value in block if key.lower() in KEPT]
            lines.append(f'{quote(name)} {{ {" ".join(entries)} }}')

    (ROOT / "Assets" / "stand_ins" / "soundscapes.txt").write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\r\n")
    print(f"{len(lines) - 1} soundscapes")


main()
