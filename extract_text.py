"""Extract display fields from the Steam Unity 5.4.2f2 build."""
import argparse
from collections import Counter
import json
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET

import UnityPy
from UnityPy.classes.PPtr import PPtr
from UnityPy.enums import ClassIDType
from UnityPy.files.ObjectReader import get_typetree_node
from UnityPy.helpers import TypeTreeHelper
from UnityPy.helpers.TypeTreeGenerator import TypeTreeGenerator

PROJECT = Path(__file__).resolve().parent
sys.path.insert(0, str(PROJECT.parents[1] / "Tools" / "localization"))
from workflow_resource_occurrences import export_occurrences

XML_FIELDS = {
    "Aptitudes": {"name", "description"},
    "Books": {"name", "text"},
    "Combat": {"name", "wpntype", "description", "synergies"},
    "NPC": {"Name", "Quips"},
    "Party": {"Name", "Quips", "Incantation"},
    "Spell": {"name", "description"},
}
COMPONENT_FIELDS = {
    "UILabel": "mText",
    "Text": "m_Text",
}
TEXT_ACTIONS = {
    "GUILabel", "GUILayoutLabel", "GUILayoutTextLabel", "SetGUIText",
    "Tk2dTextMeshSetText",
}
TEXT_PROPERTIES = {"UILabel", "tk2dTextMesh", "Text", "TextMesh", "GUIText"}
ITEM_FIELDS = ("itemName", "itemDesc")
FSM_COMPONENTS = {"PlayMakerFSM", "FsmTemplate"}
TEXT_COMPONENTS = set(COMPONENT_FIELDS) | {"NGUIItemDatabase", "tk2dTextMesh"} | FSM_COMPONENTS


def repair_script_tree(node):
    # TypeTreeGenerator 0.0.10 gives string[] the same type name as a string.
    if node.m_Type == "string" and node.m_Children:
        children = node.m_Children[0].m_Children
        if len(children) == 2 and children[1].m_Type == "string":
            node.m_Type = "vector"
    for child in node.m_Children:
        repair_script_tree(child)


def fixed_tree(obj):
    node = obj._get_typetree_node()
    node.m_Children[:4] = get_typetree_node(
        ClassIDType.MonoBehaviour, obj.version
    ).m_Children
    repair_script_tree(node)
    return node


def xml_fields(asset):
    source = asset.m_Script.rstrip("\0")
    dialogue = "<dialogue" in source
    if not dialogue and asset.m_Name not in XML_FIELDS:
        return
    root = ET.fromstring(source)
    for row_index, row in enumerate(root):
        row_id = row.get("number") or row.get("ID") or row.get("Name_DB") or ""
        for field_index, field in enumerate(row):
            field_name = field.tag
            if dialogue:
                if field_name != "speaker" and not re.fullmatch(r"answer[1-5]", field_name):
                    continue
                text_type = "NPC dialogue" if field_name == "speaker" else "player dialogue option"
            elif field_name in XML_FIELDS[asset.m_Name] or (
                asset.m_Name in {"Combat", "Spell"} and re.fullmatch(r"skill\d+", field_name)
            ):
                text_type = field_name
            else:
                continue
            if list(field):
                raise ValueError(f"Unexpected nested XML in {asset.m_Name}, {row_id}, {field_name}")
            source_text = field.text or ""
            if field_name == "Quips":
                # The engine treats commas as separators for random combat barks.
                for index, quip in enumerate(source_text.split(",")):
                    yield (
                        f"xml/{row_index}/{field_index}/{field_name}/{index}", quip,
                        text_type, f"{asset.m_Name}, row {row_id}, combat bark {index + 1}",
                    )
            else:
                yield (
                    f"xml/{row_index}/{field_index}/{field_name}", source_text,
                    text_type, f"{asset.m_Name}, row {row_id}",
                )


def fsm_fields(data):
    fsm = data["fsm"]
    for state_index, state in enumerate(fsm["states"]):
        action = state["actionData"]
        starts = [*action["actionStartIndex"], len(action["paramName"])]
        used = set()
        for i, name in enumerate(action["actionNames"]):
            if not action["actionEnabled"][i]:
                continue
            name = name.rsplit(".", 1)[-1]
            for param in range(starts[i], starts[i + 1]):
                param_name = action["paramName"][param]
                param_type = action["paramDataType"][param]
                index = action["paramDataPos"][param]
                if name in TEXT_ACTIONS and param_name == "text" and param_type == 18:
                    string = action["fsmStringParams"][index]
                    field = f"fsmStringParams/{index}/value"
                elif name == "SetProperty" and param_name == "targetProperty" and param_type == 36:
                    prop = action["fsmPropertyParams"][index]
                    target = prop["TargetTypeName"].split(",", 1)[0].rsplit(".", 1)[-1]
                    if prop["PropertyName"] != "text" or target not in TEXT_PROPERTIES:
                        continue
                    string = prop["StringParameter"]
                    field = f"fsmPropertyParams/{index}/StringParameter/value"
                else:
                    continue
                if string["useVariable"] or field in used:
                    continue
                used.add(field)
                yield (
                    f"fsm/states/{state_index}/actionData/{field}",
                    string["value"], "scripted display text",
                    f"{fsm['name']} / {state['name']} / {name}",
                )


def component_fields(script, data, owner):
    if script in COMPONENT_FIELDS:
        field = COMPONENT_FIELDS[script]
        yield field, data[field], "UI label", owner
    elif script == "tk2dTextMesh":
        if data["data"]["version"] == 1:
            yield "data/text", data["data"]["text"], "2D Toolkit label", owner
        else:
            yield "_text", data["_text"], "2D Toolkit label", owner
    elif script == "NGUIItemDatabase":
        for index, item in enumerate(data["items"]):
            if item["ID"] != 0:
                for field in ITEM_FIELDS:
                    yield f"items/{index}/{field}", item[field], field, item["itemName"]
    elif script in FSM_COMPONENTS:
        yield from fsm_fields(data)


def collect(data_dir):
    gen = TypeTreeGenerator("5.4.2f2")
    gen.load_local_dll_folder(str(data_dir / "Managed"))
    # The Python reader respects corrected string-array nodes in this Unity 5 build.
    TypeTreeHelper.read_typetree_boost = None
    records, errors, counts = [], [], Counter()
    trees = {}
    for path in sorted(data_dir.iterdir()):
        if path.suffix != ".assets" and not re.fullmatch(r"level\d+", path.name):
            continue
        env = UnityPy.load(str(path))
        env.typetree_generator = gen
        scripts = {}
        for obj in env.objects:
            kind = obj.type.name
            asset_id = f"{path.name}#{obj.path_id}"
            group = kind
            try:
                if kind == "TextAsset":
                    asset = obj.read()
                    group = asset.m_Name if "<dialogue" not in asset.m_Script else "Dialogue"
                    fields = list(xml_fields(asset))
                elif kind == "MonoBehaviour":
                    obj.reset()
                    # Unity 5.4: GameObject PPtr (12 bytes), aligned enabled flag (4),
                    # then the MonoScript PPtr. Read the pointer without decoding the object.
                    obj.reader.Position += 16
                    file_id = obj.reader.read_int()
                    path_id = obj.reader.read_long()
                    if not path_id:
                        continue
                    key = (file_id, path_id)
                    if key not in scripts:
                        script_ptr = PPtr(m_FileID=file_id, m_PathID=path_id, assetsfile=obj.assets_file)
                        script = script_ptr.read()
                        scripts[key] = (script.m_AssemblyName, script.m_Namespace, script.m_ClassName)
                    type_key = scripts[key]
                    group = type_key[-1]
                    if group not in TEXT_COMPONENTS:
                        continue
                    if group in FSM_COMPONENTS:
                        raw = obj.get_raw_data()
                        if not any(("." + name).encode() in raw for name in TEXT_ACTIONS | {"SetProperty"}):
                            continue
                    if type_key not in trees:
                        trees[type_key] = fixed_tree(obj)
                    node = trees[type_key]
                    data = obj.read_typetree(nodes=node)
                    owner_ptr = PPtr(assetsfile=obj.assets_file, **data["m_GameObject"])
                    is_label = group in COMPONENT_FIELDS or group == "tk2dTextMesh"
                    owner = owner_ptr.read().m_Name if is_label and owner_ptr else ""
                    fields = list(component_fields(group, data, owner))
                else:
                    continue
            except (EOFError, ValueError, KeyError, ET.ParseError) as exc:
                errors.append({"asset": asset_id, "type": group, "error": str(exc)})
                continue
            for field, source, text_type, note in fields:
                if not re.search(r"[A-Za-z]", source):
                    continue
                if group == "tk2dTextMesh" and re.fullmatch(r"[;\t ]*(?:(?:alksdjf|laskdjf|alskdj|askdjf)[;\t ]*){3,}", source):
                    continue
                resource = f"{asset_id}/{field}"
                records.append((
                    {"source": source, "resource": resource},
                    {"group": group, "resource": resource, "text_type": text_type, "note": note},
                ))
                counts[group] += 1
        print(f"{path.name}: {len(records)} records, {len(errors)} parser errors", file=sys.stderr)
    # The Toolkit labels were added during coverage review. Keep existing CSV
    # ordinals stable to make differences and source hashes easy to verify.
    records.sort(key=lambda entry: entry[1]["group"] == "tk2dTextMesh")
    rows = [row for row, _ in records]
    context = {str(i): meta for i, (_, meta) in enumerate(records, 1)}
    return rows, context, dict(counts), errors


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--data", type=Path, default=PROJECT / "Game" / "Serpent in the Staglands_Data")
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    output = args.output
    mapping = output.with_suffix(".mapping.json")
    context_file = output.with_suffix(".context.json")
    report_file = output.with_suffix(".extraction.json")
    for path in (output, mapping, context_file, report_file):
        if path.exists():
            raise FileExistsError(path)
    rows, context, counts, errors = collect(args.data)
    count = export_occurrences(rows, output, mapping)
    for path, data in (
        (context_file, context),
        (report_file, {"records": count, "counts": counts, "errors": errors}),
    ):
        path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"records": count, "counts": counts, "errors": len(errors)}, ensure_ascii=False))


if __name__ == "__main__":
    main()
