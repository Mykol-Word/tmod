"""writes the prop spawnlists from s&box's sandbox mode as one json file

usage: spawnlists.py <sandbox addon folder> <output json>
"""

import json
import sys
from pathlib import Path

PREFIX = "mount:mount://"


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
    source, output = Path(sys.argv[1]), Path(sys.argv[2])
    lists = []
    for path in sorted((source / "Assets/spawnlists/garrysmod").rglob("*.spawn")):
        title = json.loads(path.read_text(encoding="utf-8-sig"))["Title"]
        groups = read_items(path)
        if groups:
            lists.append({"Title": title, "Groups": groups})
    output.write_text(json.dumps(lists, indent="\t"), encoding="utf-8")
    print(f"{len(lists)} lists, {sum(len(g['Models']) for l in lists for g in l['Groups'])} models")


main()
