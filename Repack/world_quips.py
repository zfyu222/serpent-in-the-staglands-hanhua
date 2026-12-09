"""Bind translated inspection descriptions to PlayMaker scene variables."""
from collections import defaultdict
import json
import re

INCANTATION = "paaria morc!"


def read_world_quips(project):
    entries = json.loads((project / "Repack/world_quips.json").read_text(encoding="utf-8"))
    by_file = defaultdict(lambda: defaultdict(list))
    seen = set()
    for entry in entries:
        file, path_id, index = (entry[key] for key in ("file", "path_id", "index"))
        field = file, path_id, index
        if (field in seen or not re.fullmatch(r"level\d+", file)
                or entry["name"] not in {"~Quip Text Aptitude", "~Quip Text No Aptitude"}
                or not entry["source"].strip() or not entry["translation"].strip()
                or entry["source"].count(INCANTATION) != entry["translation"].count(INCANTATION)):
            raise ValueError(f"Invalid world inspection text: {field}")
        seen.add(field)
        by_file[file][path_id].append(entry)
    if not seen:
        raise ValueError("No translated world inspection text")
    return by_file


def apply_world_quips(payload, entries):
    for entry in entries:
        fsm = payload["fsm"]
        variable = fsm["variables"]["stringVariables"][entry["index"]]
        if (fsm["name"] != "Interactions" or not variable["useVariable"]
                or variable["name"] != entry["name"] or variable["value"] != entry["source"]):
            raise ValueError(f"World inspection variable changed: {entry['file']}#{entry['path_id']}/{entry['index']}")
        variable["value"] = entry["translation"]
