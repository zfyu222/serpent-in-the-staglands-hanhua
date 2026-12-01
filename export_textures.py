"""Export original-size Steam Unity textures with engine provenance for OCR."""
import argparse
import json
from pathlib import Path
import re

import UnityPy

PROJECT = Path(__file__).resolve().parent


def export(data_dir, output, provenance_path):
    if provenance_path.exists():
        raise FileExistsError(provenance_path)
    output.mkdir(parents=True)
    provenance = {}
    for path in sorted(data_dir.iterdir()):
        if path.suffix != ".assets" and not re.fullmatch(r"level\d+", path.name):
            continue
        asset = UnityPy.load(str(path)).file
        for obj in asset.objects.values():
            if obj.type.name != "Texture2D":
                continue
            texture = obj.read()
            if not texture.m_Width or not texture.m_Height:
                continue
            name = f"{path.name}__{obj.path_id}.png"
            texture.image.save(output / name)
            provenance[name] = {
                "asset_file": path.name, "path_id": obj.path_id, "name": texture.m_Name,
            }
    with provenance_path.open("x", encoding="utf-8") as result:
        json.dump(provenance, result, ensure_ascii=False, indent=2)
        result.write("\n")
    print(f"Exported {len(provenance)} textures.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--data", type=Path, default=PROJECT / "Game" / "Serpent in the Staglands_Data")
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--provenance", required=True, type=Path)
    args = parser.parse_args()
    export(args.data, args.output, args.provenance)
