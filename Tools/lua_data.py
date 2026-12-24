"""writes Assets/lua: the values of gmod's enums, and every engine function lua can call on a client

usage: python Tools/lua_data.py <folder to keep wiki pages in> <globals dumped by Tools/dump_globals.lua>
"""

import json
import re
import sys
import time
import urllib.parse
import urllib.request
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
WIKI = "https://wiki.facepunch.com/gmod/"
CONNECTIONS = 6
PAUSE = 0.3

MEMBER = re.compile(r"^\w+[.:]\w+$")
ENUM_ITEM = re.compile(r'<item key="([\w.]+)" value="(-?\d+)"')
RESULT = re.compile(r'<ret [^>]*type="([^"{|<]+)')
CONSTANT = re.compile(r"^(?:([A-Z][A-Z0-9]*(_|\.)\w+|kRenderFx\w+|D_\w+)|NODOCK|FILL|LEFT|RIGHT|TOP|BOTTOM|CENTER)$")

# owners whose members gmod calls on the addon's code rather than the other way round
HOOK_OWNERS = {"GM", "SANDBOX", "ENTITY", "WEAPON", "PANEL", "EFFECT", "TOOL", "NEXTBOT", "PLAYER", "DRIVE", "gameevent"}

# classes that gmod writes in lua
LUA_OWNERS = re.compile(r"^(D[A-Z]\w*|SpawnIcon|IconEditor|MatSelect|PropSelect|ImageCheckBox|WorkshopFileBase|Tool|Material|COLOR)$")

# constants that gmod's own lua sets
LUA_CONSTANTS = re.compile(r"^(FORCE_|TERRYS_|VERSION)")


# returns a wiki page, downloading it the first time
def read_page(folder, address):
    path = folder / (address.replace(":", "~").replace("/", "%") + ".json")

    if not path.exists():
        with urllib.request.urlopen(f"{WIKI}{urllib.parse.quote(address)}?format=json", timeout=60) as response:
            path.write_bytes(response.read())

        time.sleep(PAUSE)

    return json.loads(path.read_text(encoding="utf-8"))


# returns the wiki's pages about functions and enums
def read_wiki(folder):
    with urllib.request.urlopen(f"{WIKI}~pagelist?format=json", timeout=60) as response:
        addresses = [page["address"] for page in json.load(response)]

    wanted = [address for address in addresses if MEMBER.match(address) or address.startswith("Enums/")]

    with ThreadPoolExecutor(CONNECTIONS) as pool:
        return list(pool.map(lambda address: read_page(folder, address), wanted))


# returns the numbers of every enum, preferring what a real server says over the wiki
def find_constants(pages, dump):
    constants = {}

    for page in pages:
        if page["address"].startswith("Enums/"):
            constants.update(ENUM_ITEM.findall(page["markup"]))

    for line in dump:
        kind, name, *value = line.split(" ")

        if kind == "V" and value[0] == "number" or kind == "N":
            constants[name] = value[-1]

    return {name: value for name, value in constants.items() if CONSTANT.match(name) and not LUA_CONSTANTS.match(name)}


# returns the engine functions clients have, with the type of what they give
def find_members(pages):
    members = {}

    for page in pages:
        address = page["address"]
        tags = (page.get("tags") or "").split()
        owner = re.split("[.:]", address)[0]

        # functions of gmod's own lua say which file they are in
        if not MEMBER.match(address) or "function" not in tags or "realm-client" not in tags or owner in HOOK_OWNERS or LUA_OWNERS.match(owner) or "<file " in page["markup"]:
            continue

        result = RESULT.search(page["markup"])
        members[address] = result.group(1) if result else ""

    return members


def main():
    pages = read_wiki(Path(sys.argv[1]))
    dump = Path(sys.argv[2]).read_text(encoding="utf-8").splitlines()
    folder = ROOT / "Assets" / "lua"
    folder.mkdir(exist_ok=True)

    for name, values in (("constants", find_constants(pages, dump)), ("members", find_members(pages))):
        lines = [f"{key} {value}".strip() for key, value in sorted(values.items())]
        (folder / f"{name}.txt").write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\r\n")
        print(f"{len(lines)} {name}")


main()
