"""writes the prop spawnlists from s&box's sandbox mode as one json file

usage: spawnlists.py <sandbox addon folder> <output json>
"""

import json
import sys
from pathlib import Path

PREFIX = "mount:mount://"
# gmod itself keeps the lists under this one at the top
FLAT = "garrys_mod.spawn"


def read_items(path):
    """returns the model paths in a spawnlist, grouped under its headings"""
    groups = []
    for item in json.loads(path.read_text(encoding="utf-8-sig"))["Items"]:
        if item["Kind"] == "Title":
            groups.append({"Title": item["Title"], "Models": []})
        elif (item["Ident"] or "").startswith(PREFIX):
            if not groups:
                groups.append({"Title": "", "Models": []})
            # the first part names the game it comes from
            groups[-1]["Models"].append(item["Ident"][len(PREFIX):].split("/", 1)[1].lower())
    return [group for group in groups if group["Models"]]


def main():
    source, output = Path(sys.argv[1]) / "Assets", Path(sys.argv[2])
    paths = (source / "spawnlists/garrysmod").rglob("*.spawn")
    about = {path.relative_to(source).as_posix(): json.loads(path.read_text(encoding="utf-8-sig")) for path in paths}
    lists = []
    for path, entry in sorted(about.items(), key=lambda item: item[1]["Order"]):
        groups = read_items(source / path)
        if groups:
            parent = (entry["Parent"] or {}).get("Path", "")
            is_top = not parent or parent.endswith("/" + FLAT)
            lists.append({"Title": entry["Title"], "Parent": None if is_top else about[parent]["Title"], "Icon": entry["Icon"], "Groups": groups})
    output.write_text(json.dumps(lists, indent="\t"), encoding="utf-8")
    print(f"{len(lists)} lists, {sum(len(g['Models']) for l in lists for g in l['Groups'])} models")


main()
