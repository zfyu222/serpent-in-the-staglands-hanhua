"""Build localized Unity data files from the source-bound occurrence mapping."""
import argparse
from collections import defaultdict
from copy import deepcopy
import hashlib
import json
from pathlib import Path
import xml.etree.ElementTree as ET

import UnityPy

from extract_text import PROJECT, PPtr, TypeTreeGenerator, TypeTreeHelper, fixed_tree
from repack_images import apply_texture, approved_textures, verify_texture
from Repack.unity5_assets import object_directory, repack
from Repack.build_display_strings import loading_tips, race_trait_field
from Repack.composed_captions import apply_captions, read_captions
from Repack.display_audit import apply_audited_display, read_audited_display
from Repack.world_quips import apply_world_quips, read_world_quips
from workflow_resource_occurrences import project_resolutions


NAME_PLACEHOLDERS = {
    "sharedassets4.assets#9829/mText",
    "sharedassets4.assets#12142/fsm/states/0/actionData/fsmPropertyParams/1/StringParameter/value",
}
CHARACTER_STATE_OBJECTS = {11751, 12025, 12028, 12032, 12033, 12038, 12041}
CHARACTER_STATES = {"Male", "Female", "Ameythevian", "Lachovinian", "Taratorith", "Varuchov", "Pasaaren"}
LOADING_TIPS_FILE = "sharedassets4.assets"
LOADING_TIPS_ID = 13556


def xml_table(payload, changes, resolve):
    source = payload["m_Script"]
    body = source.rstrip("\0")
    parser = ET.XMLParser(target=ET.TreeBuilder(insert_comments=True, insert_pis=True))
    root = ET.fromstring(body, parser=parser)
    rows = [row for row in root if isinstance(row.tag, str)]
    for resource, locator in changes:
        _, row_index, field_index, tag, *suffix = locator
        fields = [child for child in rows[int(row_index)] if isinstance(child.tag, str)]
        field = fields[int(field_index)]
        if field.tag != tag:
            raise ValueError(f"XML field identity changed: {resource}")
        if suffix:
            index = int(suffix[0])
            segments = (field.text or "").split(",")
            translated = resolve(resource, segments[index])
            if "," in translated:
                raise ValueError(f"Translation contains a combat-bark delimiter: {resource}")
            segments[index] = translated
            field.text = ",".join(segments)
        else:
            field.text = resolve(resource, field.text or "")
    payload["m_Script"] = (
        ET.tostring(root, encoding="utf-8", xml_declaration=True).decode("utf-8")
        + source[len(body):]
    )


def settings_status(obj, payload):
    owner = PPtr(assetsfile=obj.assets_file, **payload["m_GameObject"])
    while owner:
        game_object = owner.read()
        if game_object.m_Name == "Settings GO":
            return True
        transform, = (ptr for _, ptr in game_object.m_Component if ptr.deref().type.name == "Transform")
        father = transform.read().m_Father
        owner = father.read().m_GameObject if father else None
    return False


def component(obj, payload, changes, resolve, counts):
    is_settings = None
    for resource, locator in changes:
        node = payload
        for step in locator[:-1]:
            node = node[int(step)] if isinstance(node, list) else node[step]
        field = locator[-1]
        original = node[field]
        localized = resolve(resource, original)
        if resource in NAME_PLACEHOLDERS:
            if original != "Type Name Here":
                raise ValueError(f"Character name placeholder changed: {resource}")
            localized = original
            counts["name_placeholder"] += 1
        elif race_trait_field(resource):
            localized = original
            counts["race_traits"] += 1
        elif (resource.startswith("sharedassets4.assets#")
                and obj.path_id in CHARACTER_STATE_OBJECTS and original in CHARACTER_STATES):
            localized = original
            counts["character_states"] += 1
            if resource == "sharedassets4.assets#12038/mText":
                if payload["mOverflow"] != 1 or payload["mMaxLineCount"] != 1:
                    raise ValueError("Unexpected character race label layout")
                payload["mOverflow"] = 0  # UILabel.Overflow.ShrinkContent
        elif original.lower() in {"on", "off", "high", "low"} and is_status_text(payload, locator):
            if is_settings is None:
                is_settings = settings_status(obj, payload)
            if is_settings:
                # Several settings FSMs read the same UILabel.text to decide the next state.
                localized = original
                counts[original.lower()] += 1
        node[field] = localized


def is_status_text(payload, locator):
    if locator == ["mText"]:
        return True
    if (locator[:2] != ["fsm", "states"] or locator[-4] != "fsmPropertyParams"
            or locator[-2:] != ["StringParameter", "value"]):
        return False
    fsm = payload["fsm"]
    props = fsm["states"][int(locator[2])]["actionData"]["fsmPropertyParams"]
    prop = props[int(locator[-3])]
    return fsm["name"] in {"Settings", "Volume"} and prop["TargetTypeName"] == "UILabel"


def group_mapping(mapping):
    assets = defaultdict(lambda: defaultdict(list))
    for resource in mapping:
        location, *locator = resource.split("/")
        file, path_id = location.split("#", 1)
        if not locator or Path(file).name != file:
            raise ValueError(f"Invalid occurrence location: {resource}")
        assets[file][int(path_id)].append((resource, locator))
    return assets


def build(data_dir, source, translated, destination, image_manifest=None, image_translation=None):
    resolver = project_resolutions(PROJECT, source, translated)
    if not resolver.mapping:
        raise ValueError("A complete resource mapping is required")
    assets = group_mapping(resolver.mapping)
    captions = read_captions(PROJECT)
    tips = loading_tips(PROJECT)
    world_quips = read_world_quips(PROJECT)
    audited, _, _ = read_audited_display(PROJECT)
    textures = approved_textures(image_manifest, image_translation) if image_manifest else {}
    generator = TypeTreeGenerator("5.4.2f2")
    generator.load_local_dll_folder(str(data_dir / "Managed"))
    TypeTreeHelper.read_typetree_boost = None
    staged = []
    settings = defaultdict(int)
    for file in sorted(assets.keys() | textures.keys() | world_quips.keys() | audited.keys() | {LOADING_TIPS_FILE}):
        objects = assets.get(file, {})
        image_objects = textures.get(file, {})
        environment = UnityPy.load(str(data_dir / file))
        environment.typetree_generator = generator
        original_file = environment.file
        if original_file.unity_version != "5.4.2f2":
            raise ValueError(f"Unexpected Unity version in {file}")
        updates = {}
        composed = captions if file == "sharedassets4.assets" else {}
        quips = world_quips.get(file, {})
        audited_objects = audited.get(file, {})
        tip_objects = {LOADING_TIPS_ID} if file == LOADING_TIPS_FILE else set()
        for path_id in sorted(objects.keys() | composed.keys() | quips.keys() | audited_objects.keys() | tip_objects):
            changes = objects.get(path_id, [])
            obj = original_file.objects[path_id]
            raw = obj.get_raw_data()
            tree = fixed_tree(obj) if obj.type.name == "MonoBehaviour" else None
            if obj.type.name not in {"TextAsset", "MonoBehaviour"}:
                raise ValueError(f"Unexpected asset class in {file}#{path_id}")
            payload = obj.read_typetree(nodes=tree)
            if obj.save_typetree(deepcopy(payload), nodes=tree) != raw:
                raise ValueError(f"Unmodified asset fails byte round trip: {file}#{path_id}")
            if obj.type.name == "TextAsset":
                xml_table(payload, changes, resolver.resolve)
            else:
                component(obj, payload, changes, resolver.resolve, settings)
                apply_captions(payload, composed.get(path_id, ()))
                apply_world_quips(payload, quips.get(path_id, ()))
                apply_audited_display(payload, audited_objects.get(path_id, ()))
                if path_id in tip_objects:
                    if (payload["referenceName"] != "Tips" or payload["preFillCount"] != len(tips)
                            or payload["preFillStringList"] != [entry["source"] for entry in tips]):
                        raise ValueError(f"Loading tip list changed in {file}#{path_id}")
                    payload["preFillStringList"] = [entry["translation"] for entry in tips]
            obj.save_typetree(payload, nodes=tree)
            updates[path_id] = (tree, payload)
        for path_id, (name, source_id, localized) in image_objects.items():
            apply_texture(original_file.objects[path_id], name, source_id, localized)
        original = (data_dir / file).read_bytes()
        rebuilt = repack(original_file, original)
        checked = UnityPy.load(rebuilt).file
        if checked.objects.keys() != original_file.objects.keys():
            raise ValueError(f"Object table changed in {file}")
        if object_directory(checked, rebuilt) != object_directory(original_file, original):
            raise ValueError(f"Per-object script metadata changed in {file}")
        for path_id, (tree, payload) in updates.items():
            if checked.objects[path_id].read_typetree(nodes=tree) != payload:
                raise ValueError(f"Read-back mismatch in {file}#{path_id}")
        for path_id, (name, _, localized) in image_objects.items():
            verify_texture(checked.objects[path_id], name, localized)
        original_hash = hashlib.sha256(original).hexdigest()
        staged.append((file, rebuilt, original_hash))
    resolver.finish()
    if settings.pop("name_placeholder", 0) != len(NAME_PLACEHOLDERS):
        raise ValueError("Could not preserve both character name placeholders")
    if settings.pop("race_traits", 0) != 15:
        raise ValueError("Could not preserve the 15 race trait identifiers")
    destination.mkdir(parents=True)
    files = []
    for file, rebuilt, original in staged:
        (destination / file).write_bytes(rebuilt)
        files.append(dict(path=file, original_sha256=original,
                          sha256=hashlib.sha256(rebuilt).hexdigest()))
    manifest = dict(
        unity_version="5.4.2f2", files=files, records=len(resolver.seen),
        source_sha256=hashlib.sha256(source.read_bytes()).hexdigest(),
        translation_sha256=hashlib.sha256(translated.read_bytes()).hexdigest(),
        image_manifest_sha256=hashlib.sha256(image_manifest.read_bytes()).hexdigest() if image_manifest else None,
        settings_status_labels=dict(settings),
        loading_tips=len(tips),
        world_quips=sum(len(entries) for objects in world_quips.values() for entries in objects.values()),
        audited_display_fields=sum(len(entries) for objects in audited.values() for entries in objects.values()),
    )
    (destination / "RESOURCE_BUILD.json").write_text(
        json.dumps(manifest, indent=2) + "\n", encoding="utf-8"
    )
    print(f"Built and verified {len(staged)} resource files, {len(resolver.seen)} occurrences.")
    print(f"Verified {sum(settings.values())} settings status fields for display-time localization.")
    print(f"Verified all {len(tips)} loading tips.")
    print(f"Verified {manifest['world_quips']} world inspection descriptions.")
    print(f"Verified {manifest['audited_display_fields']} audited display fields.")
    if image_manifest:
        print(f"Verified {sum(map(len, textures.values()))} localized Texture2D objects.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--data", type=Path, default=PROJECT / "Game" / "Serpent in the Staglands_Data")
    parser.add_argument("--source", type=Path, default=PROJECT / f"{PROJECT.name}_text.csv")
    parser.add_argument("--translated", type=Path, default=PROJECT / f"{PROJECT.name}_text_translated.csv")
    parser.add_argument("--destination", type=Path, required=True)
    parser.add_argument("--image-manifest", type=Path)
    parser.add_argument(
        "--image-translation", type=Path,
        default=PROJECT / f"{PROJECT.name}_images_text_translated.csv",
    )
    args = parser.parse_args()
    if args.destination.exists():
        raise FileExistsError(args.destination)
    build(args.data, args.source, args.translated, args.destination, args.image_manifest, args.image_translation)


if __name__ == "__main__":
    main()
