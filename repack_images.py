"""Load visually approved image replacements for the Windows Unity build."""
from collections import defaultdict
import csv
import hashlib
import json
from pathlib import Path
import re
import sys

from PIL import Image

IMAGE_TOOLS = Path(__file__).resolve().parents[2] / "Tools" / "image_text"
sys.path.insert(0, str(IMAGE_TOOLS))
from core import pixel_hash


def approved_textures(manifest_path, translation):
    manifest = json.loads(manifest_path.read_text(encoding="utf-8-sig"))
    if (
        manifest.get("status") != "ready_for_engine_adapter"
        or manifest.get("mode") != "texture"
        or manifest.get("visual_review", {}).get("status") != "static_pass"
    ):
        raise ValueError("Collect final visual approvals before building game textures")
    digest = hashlib.sha256(translation.read_bytes()).hexdigest()
    if digest != manifest["translation_csv_sha256"]:
        raise ValueError("Formal image translation has changed since approval")
    with translation.open(newline="", encoding="utf-8-sig") as stream:
        rows = list(csv.reader(stream))
    if any(len(row) != 1 for row in rows):
        raise ValueError("Image translation must be a single-column CSV")

    sources_by_id = defaultdict(dict)
    for entry in manifest["entries"]:
        row_numbers = entry.get("source_csv_rows", [entry["csv_row"]])
        if not row_numbers or any(type(n) is not int or not 1 <= n <= len(rows) for n in row_numbers):
            raise ValueError("Approved texture contains an invalid translation row")
        if "".join(rows[n - 1][0] for n in row_numbers) != entry["text"]:
            raise ValueError("Approved texture differs from formal translation")
        for source in entry["sources"]:
            if source["image_id"] != entry["image_id"]:
                raise ValueError("Texture origin has a different pixel identity")
            meta = source["provenance"]
            file, path_id = meta["asset_file"], meta["path_id"]
            if not re.fullmatch(r"(?:[A-Za-z0-9]+\.assets|level\d+)", file) or type(path_id) is not int:
                raise ValueError("Invalid texture location")
            sources_by_id[entry["image_id"]][file, path_id] = meta["name"]

    textures = defaultdict(dict)
    seen = set()
    base = manifest_path.resolve().parent
    for record in manifest["files"]:
        image_id = record["image_id"]
        if image_id in seen or not sources_by_id.get(image_id):
            raise ValueError("Texture has duplicate ID or missing engine provenance")
        if record["visual_evidence"]["decision"]["decision"] != "pass":
            raise ValueError("Texture visual inspection has not passed")
        seen.add(image_id)
        path = (base / record["path"]).resolve()
        if not path.is_relative_to(base) or hashlib.sha256(path.read_bytes()).hexdigest() != record["sha256"]:
            raise ValueError("Approved texture PNG changed")
        with Image.open(path) as image:
            localized = image.convert("RGBA")
        for (file, path_id), name in sources_by_id[image_id].items():
            if path_id in textures[file]:
                raise ValueError(f"Two approved PNGs target {file}#{path_id}")
            textures[file][path_id] = (name, image_id, localized)
    if seen != set(sources_by_id):
        raise ValueError("Approved regions and texture files differ")
    return textures


def apply_texture(obj, name, source_id, localized):
    if obj.type.name != "Texture2D":
        raise ValueError(f"Asset is no longer Texture2D: {obj.path_id}")
    texture = obj.read()
    original = texture.image.convert("RGBA")
    if texture.m_Name != name or pixel_hash(original) != source_id or original.size != localized.size:
        raise ValueError(f"Texture name, source pixels or dimensions changed: {obj.path_id}")
    if texture.m_TextureFormat != 5 or texture.m_MipCount != 1:
        raise ValueError(f"Unexpected texture format or mipmaps: {obj.path_id}")

    # UnityPy's general writer converts this format to RGBA32. Keep the game's
    # ARGB32 ordering and bottom-up rows when making the new image inline.
    red, green, blue, alpha = localized.transpose(Image.Transpose.FLIP_TOP_BOTTOM).split()
    texture.image_data = Image.merge("RGBA", (alpha, red, green, blue)).tobytes()
    texture.m_CompleteImageSize = len(texture.image_data)
    if texture.m_StreamData is not None:
        texture.m_StreamData.path = ""
        texture.m_StreamData.offset = 0
        texture.m_StreamData.size = 0
    texture.save()


def verify_texture(obj, name, localized):
    texture = obj.read()
    image = texture.image.convert("RGBA")
    if (
        texture.m_Name != name
        or texture.m_TextureFormat != 5
        or texture.m_MipCount != 1
        or image.size != localized.size
        or image.tobytes() != localized.tobytes()
    ):
        raise ValueError(f"Texture read-back mismatch: {obj.path_id}")
