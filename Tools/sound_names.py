"""writes Assets/lua/sounds.txt: the names gmod's own sounds go by, with how each is played and the paths it is one of

usage: python Tools/sound_names.py <the garrysmod folder of a clone of https://github.com/Facepunch/garrysmod>
"""

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
FILES = [
    "hl2_game_sounds", "hl2_game_sounds_physics", "hl2_game_sounds_player", "hl2_game_sounds_items", "hl2_game_sounds_ui",
    "hl2_game_sounds_vehicles", "hl2_game_sounds_weapons", "hl2_game_sounds_world", "hl2_game_sounds_ambient_generic",
    "game_sounds_weapons_episodic", "game_sounds_weapons_ep2", "game_sounds_vehicles_ep2", "game_sounds_addendum_ep2",
    "cs_game_sounds_weapons", "cs_game_sounds_world", "dod_game_sounds_weapons", "l4d_game_sounds_weapons", "hl1_game_sounds",
]

TOKEN = re.compile(r'"([^"]*)"|([{}])|//[^\n]*|([^\s{}"]+)')
CHANNELS = {"CHAN_REPLACE": -1, "CHAN_AUTO": 0, "CHAN_WEAPON": 1, "CHAN_VOICE": 2, "CHAN_ITEM": 3, "CHAN_BODY": 4, "CHAN_STREAM": 5, "CHAN_STATIC": 6, "CHAN_VOICE2": 7}
LEVELS = {"NONE": 0, "IDLE": 60, "STATIC": 66, "NORM": 75, "TALKING": 80, "GUNFIRE": 140}
WORDS = {"PITCH_NORM": 100, "PITCH_LOW": 95, "PITCH_HIGH": 120, "VOL_NORM": 1}

# lines of the story
SPOKEN = "*vo/"
NORMAL = {"channel": 0, "soundlevel": 75, "volume": 1, "pitch": 100}


# returns the pairs in a block of one of source's text files
def read_block(tokens):
    pairs = []

    while (key := next(tokens, "}")) != "}":
        value = next(tokens, "")
        pairs.append((key, read_block(tokens) if value == "{" else value))

    return pairs


# returns one end of a range as a number
def read_number(text, standard):
    text = text.strip()

    if text in CHANNELS or text in WORDS:
        return CHANNELS.get(text, WORDS.get(text))

    digits = re.search(r"-?\d*\.?\d+", text)
    return LEVELS.get(text.removeprefix("SNDLVL_"), float(digits[0]) if digits else standard)


# returns a value of a sound as one number, or two that it is between
def read_range(text, standard):
    ends = [f"{read_number(part, standard):g}" for part in text.split(",")]
    return ends[0] if ends[0] == ends[-1] else f"{ends[0]},{ends[-1]}"


def main():
    lines = {}

    for name in FILES:
        text = (Path(sys.argv[1]) / "scripts" / "sounds" / f"{name}.txt").read_text(encoding="latin-1")

        tokens = (match[1] if match[1] is not None else match[2] or match[3] for match in TOKEN.finditer(text) if not match[0].startswith("//"))

        for sound, block in read_block(tokens):
            values = {key.lower(): value for key, value in block if isinstance(value, str)}

            # older ones say how fast they fade instead of how far they carry
            if fading := read_number(values.get("compatibilityattenuation", ""), 0):
                values.setdefault("soundlevel", f"{50 + 20 / fading:.0f}")

            waves = [pair for key, value in block if key.lower() == "rndwave" for pair in value] or block
            paths = [value.replace("\\", "/").lower() for key, value in waves if key.lower() == "wave" and value]

            if paths and not paths[0].startswith(SPOKEN) and not any(" " in word for word in (sound, *paths)):
                lines[sound.lower()] = " ".join([sound, *(read_range(values.get(key, ""), standard) for key, standard in NORMAL.items()), *paths])

    path = ROOT / "Assets" / "lua" / "sounds.txt"
    path.write_text("\n".join(sorted(lines.values(), key=str.lower)) + "\n", encoding="utf-8", newline="\r\n")
    print(f"{len(lines)} sounds")


main()
