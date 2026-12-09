"""Read and apply approved display-only PlayMaker BuildString literals."""
from collections import defaultdict
import json
import re


PROTECTED_LAYOUT = re.compile(r"_{2,}|@+|\r\n|\n|\b(?:Vrosk|Maen)\b")
CAPTION_OBJECTS = {8834, 9512, 9810, 10114, 10610, 13552}


def read_captions(project):
    content = json.loads((project / "Repack/composed_captions.json").read_text(encoding="utf-8"))
    by_object = defaultdict(list)
    seen = set()
    for entry in content:
        path_id = entry["path_id"]
        position = (path_id, entry["state"], entry["param"])
        source, localized = entry["source"], entry["translation"]
        if path_id not in CAPTION_OBJECTS or position in seen:
            raise ValueError(f"Unexpected or duplicate composed text field: {position}")
        if not localized.strip() or PROTECTED_LAYOUT.findall(source) != PROTECTED_LAYOUT.findall(localized):
            raise ValueError(f"Invalid translated layout markers for {position}")
        seen.add(position)
        by_object[path_id].append(entry)
    if by_object.keys() != CAPTION_OBJECTS:
        raise ValueError("A confirmed composed-text interface is missing")
    return by_object


def apply_captions(payload, entries):
    for entry in entries:
        state = payload["fsm"]["states"][entry["state"]]
        action = state["actionData"]
        slot = entry["param"]
        value = action["fsmStringParams"][slot]
        ranges = [*action["actionStartIndex"], len(action["paramName"])]
        consumers = [
            (name, action["paramName"][j], i)
            for i, name in enumerate(action["actionNames"])
            for j in range(ranges[i], ranges[i + 1])
            if action["paramDataType"][j] == 18 and action["paramDataPos"][j] == slot
        ]
        expected = ("HutongGames.PlayMaker.Actions.BuildString", "")
        if entry.get("direct_feed"):
            expected = ("HutongGames.PlayMaker.Actions.SetFsmString", "setValue")
        if (state["name"] != entry["state_name"] or value["useVariable"] or value["value"] != entry["source"]
                or len(consumers) != 1 or consumers[0][:2] != expected):
            raise ValueError(f"Original composed text field changed: {entry['path_id']} / {state['name']} / {slot}")
        if entry.get("direct_feed"):
            i = consumers[0][2]
            destinations = {action["paramName"][j]: action["fsmStringParams"][action["paramDataPos"][j]]["value"]
                            for j in range(ranges[i], ranges[i + 1]) if action["paramDataType"][j] == 18}
            if destinations.get("fsmName") != "Game Feed" or destinations.get("variableName") != "New Text":
                raise ValueError(f"Original game feed target changed: {entry['path_id']} / {state['name']}")
        value["value"] = entry["translation"]
