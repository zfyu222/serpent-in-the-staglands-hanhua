"""Build localized Unity data files from the source-bound occurrence mapping."""
import argparse
from collections import defaultdict
from copy import deepcopy
import hashlib
import json
from pathlib import Path
import xml.etree.ElementTree as ET

import UnityPy

from extract_text import PROJECT, TypeTreeGenerator, TypeTreeHelper, fixed_tree
from repack_images import apply_texture, approved_textures, verify_texture
from workflow_resource_occurrences import project_resolutions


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


def component(payload, changes, resolve):
    for resource, locator in changes:
        node = payload
        for step in locator[:-1]:
            node = node[int(step)] if isinstance(node, list) else node[step]
        field = locator[-1]
        node[field] = resolve(resource, node[field])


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
    textures = approved_textures(image_manifest, image_translation) if image_manifest else {}
    generator = TypeTreeGenerator("5.4.2f2")
    generator.load_local_dll_folder(str(data_dir / "Managed"))
    TypeTreeHelper.read_typetree_boost = None
    staged = []
    for file in sorted(assets.keys() | textures.keys()):
        objects = assets.get(file, {})
        image_objects = textures.get(file, {})
        environment = UnityPy.load(str(data_dir / file))
        environment.typetree_generator = generator
        original_file = environment.file
        if original_file.unity_version != "5.4.2f2":
            raise ValueError(f"Unexpected Unity version in {file}")
        updates = {}
        for path_id, changes in objects.items():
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
                component(payload, changes, resolver.resolve)
            obj.save_typetree(payload, nodes=tree)
            updates[path_id] = (tree, payload)
        for path_id, (name, source_id, localized) in image_objects.items():
            apply_texture(original_file.objects[path_id], name, source_id, localized)
        rebuilt = original_file.save()
        checked = UnityPy.load(rebuilt).file
        if checked.objects.keys() != original_file.objects.keys():
            raise ValueError(f"Object table changed in {file}")
        for path_id, (tree, payload) in updates.items():
            if checked.objects[path_id].read_typetree(nodes=tree) != payload:
                raise ValueError(f"Read-back mismatch in {file}#{path_id}")
        for path_id, (name, _, localized) in image_objects.items():
            verify_texture(checked.objects[path_id], name, localized)
        with (data_dir / file).open("rb") as stream:
            original_hash = hashlib.file_digest(stream, "sha256").hexdigest()
        staged.append((file, rebuilt, original_hash))
    resolver.finish()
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
    )
    (destination / "RESOURCE_BUILD.json").write_text(
        json.dumps(manifest, indent=2) + "\n", encoding="utf-8"
    )
    print(f"Built and verified {len(staged)} resource files, {len(resolver.seen)} occurrences.")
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
