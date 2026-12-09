"""Read the source-bound patches for PlayMaker display strings and map labels."""
from collections import defaultdict
import json
import re


LAYOUT = re.compile(r"\[[0-9a-fA-F]{6}\]|\[-\]|_{2,}|@+|\r\n|\n")
PARAMETER = {"BuildString": "", "SetStringValue": "stringValue", "SetFsmString": "setValue"}


def read_audited_display(project):
    data = json.loads((project / "Repack/display_audit.json").read_text(encoding="utf-8"))
    by_file = defaultdict(lambda: defaultdict(list))
    seen = set()
    for entry in data["messages"]:
        source, translation = entry["source"], entry["translation"]
        if not entry["targets"] or not translation.strip() or LAYOUT.findall(source) != LAYOUT.findall(translation):
            raise ValueError(f"Unmapped target or changed display markup: {source!r}")
        for target in entry["targets"]:
            file, path_id, fsm, state, state_name, action_index, action, slot = target
            resource = file, path_id, state, slot
            if resource in seen or not re.fullmatch(r"level\d+|[A-Za-z0-9]+\.assets", file):
                raise ValueError(f"Duplicate or invalid display target: {resource}")
            seen.add(resource)
            by_file[file][path_id].append((target, source, translation))
    places = data["places"]
    if not seen or not places or not all(key.strip() and value.strip() for key, value in places.items()):
        raise ValueError("Missing audited message or map translations")
    return by_file, places, data.get("encounter_types", {})


def apply_audited_display(payload, entries):
    for target, source, translation in entries:
        file, path_id, fsm_name, state, state_name, action_index, action, slot = target
        fsm = payload["fsm"]
        if fsm["name"] != fsm_name:
            raise ValueError(f"PlayMaker display FSM changed: {file}#{path_id}")
        if state == -1:
            variable = fsm["variables"]["stringVariables"][slot]
            valid = variable["name"] == action
        else:
            current = fsm["states"][state]
            data = current["actionData"]
            variable = data["fsmStringParams"][slot]
            offsets = [*data["actionStartIndex"], len(data["paramName"])]
            enabled = data["actionEnabled"]
            consumers = [
                (i, name.rsplit(".", 1)[-1], data["paramName"][j])
                for i, name in enumerate(data["actionNames"]) if enabled[i]
                for j in range(offsets[i], offsets[i + 1])
                if data["paramDataType"][j] == 18 and data["paramDataPos"][j] == slot
            ]
            valid = (current["name"] == state_name and not variable["useVariable"]
                     and consumers == [(action_index, action, PARAMETER[action])])
        if not valid or variable["value"] != source:
            raise ValueError(f"Original display literal changed: {file}#{path_id}/{state}/{slot}")
        variable["value"] = translation
