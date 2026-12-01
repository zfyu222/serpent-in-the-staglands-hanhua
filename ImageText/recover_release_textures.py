"""Recover the approved texture build inputs from a locally patched v1.0 game."""
import argparse
import hashlib
import json
from pathlib import Path

import UnityPy


def recover(data, output):
    template = Path(__file__).with_name("release_texture_bindings.json")
    manifest = json.loads(template.read_text(encoding="utf-8"))
    output.mkdir(parents=True)
    environments = {}
    for record in manifest["files"]:
        asset = record.pop("release_asset")
        expected_pixels = record.pop("release_rgba_sha256")
        name = asset["asset_file"]
        if name not in environments:
            environments[name] = UnityPy.load(str(data / name))
        obj = environments[name].file.objects[asset["path_id"]]
        if obj.type.name != "Texture2D":
            raise ValueError(f"Unexpected object class for {asset}")
        texture = obj.read()
        image = texture.image.convert("RGBA")
        if texture.m_Name != asset["name"] or hashlib.sha256(image.tobytes()).hexdigest() != expected_pixels:
            raise ValueError(f"Use game data with the v1.0 patch installed: {asset}")
        path = (output / record["path"]).resolve()
        if not path.is_relative_to(output.resolve()):
            raise ValueError(f"Invalid texture output path: {path}")
        path.parent.mkdir(parents=True, exist_ok=True)
        image.save(path)
        record["sha256"] = hashlib.sha256(path.read_bytes()).hexdigest()
    (output / "IMAGE_PATCH_MANIFEST.json").write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"Recovered {len(manifest['files'])} host-local textures.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--data", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    recover(**vars(parser.parse_args()))
