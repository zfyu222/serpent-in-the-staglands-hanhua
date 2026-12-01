"""Clean and redraw the three tk2d text animations without changing their UVs."""
import argparse
from pathlib import Path
import sys

import cv2
import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFont
from fontTools.ttLib import TTFont

PROJECT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(PROJECT.parents[1] / "Tools" / "image_text"))
from core import digest, load_image, pixel_hash, read_json, write_json
from staged_patch import check_cleanup

ROWS = {"serpent_anim": 4, "Intro_SerpentText": 5, "Pixel_Vol_DeathText_SS": 9}


def orient(image, frame):
    if frame["tk2d_flipped"] == 1:
        return image.transpose(Image.Transpose.TRANSVERSE)
    if frame["tk2d_flipped"] != 0:
        raise ValueError("Unexpected tk2d frame orientation")
    return image


def patch_ink(frame, mask):
    rgba = np.array(frame)
    rgba[..., :3] = cv2.inpaint(
        np.ascontiguousarray(rgba[..., :3]), mask, 4, cv2.INPAINT_TELEA
    )
    return Image.fromarray(rgba)


def clean_frame(frame, name, paper):
    if name != "serpent_anim":
        return paper
    # The ornate S on the left and the ink bottle on the right are part of the art.
    clip = np.zeros((frame.height, frame.width), np.uint8)
    points = np.asarray([
        (215, 114), (421, 114), (421, 153), (409, 153), (409, 186),
        (196, 186), (196, 177), (207, 157), (209, 145),
    ], dtype=np.int32)
    cv2.fillPoly(clip, [points], 255)
    luminance = np.asarray(frame.convert("L"))
    ink = (luminance < 55).astype(np.uint8) * 255
    mask = cv2.dilate(ink, np.ones((3, 3), np.uint8), iterations=2) & clip
    return patch_ink(frame, mask)


def cleanup(work, seed, output):
    if output.exists():
        raise FileExistsError(output)
    seed_data = read_json(seed)
    if seed_data.get("mode") != "texture" or seed_data.get("look") != "matched":
        raise ValueError("Expected a formal image translation build")
    animations = read_json(PROJECT / "ImageText" / "animation_sprites.json")["animations"]
    manifest = dict(schema=1, stage="cleanup", look="matched", mode="texture",
                    installed=False, status="awaiting_cleanup_qa", files=[], entries=[])
    output.mkdir(parents=True)
    (output / "images").mkdir()
    (output / "erase_masks").mkdir()
    for animation in animations:
        name = animation["name"]
        row = ROWS[name]
        anchor, = (e for e in seed_data["entries"] if e["csv_row"] == row)
        source = work / "images" / (anchor["image_id"] + ".png")
        provenance = anchor["sources"][0]["provenance"]
        atlas = load_image(source)
        if (
            provenance["asset_file"] != animation["asset_file"]
            or provenance["path_id"] != animation["texture_path_id"]
            or pixel_hash(atlas) != anchor["image_id"]
            or list(atlas.size) != animation["size"]
        ):
            raise ValueError(f"Animation source changed: {name}")
        manual_mask = Image.new("L", atlas.size)
        clean = atlas.copy()
        frames = animation["frames"]
        paper = orient(atlas.crop(frames[0]["box"]), frames[0])
        if name == "Pixel_Vol_DeathText_SS":
            # The first parchment frame has just the initial brush mark.
            luminance = np.asarray(paper)[..., 0]
            stroke = np.zeros(luminance.shape, np.uint8)
            stroke[4:15, 4:12] = (luminance[4:15, 4:12] < 175).astype(np.uint8) * 255
            paper = patch_ink(paper, cv2.dilate(stroke, np.ones((3, 3), np.uint8)))
        occupied = Image.new("L", atlas.size)
        for i, frame in enumerate(frames):
            box = frame["box"]
            x0, y0, x1, y1 = box
            if i != frame["frame"] or not 0 <= x0 < x1 <= atlas.width or not 0 <= y0 < y1 <= atlas.height:
                raise ValueError(f"Invalid sprite frame: {name} {i}")
            if occupied.crop(box).getbbox():
                raise ValueError(f"Overlapping sprite frames: {name} {i}")
            occupied.paste(255, box)
            original = atlas.crop(box)
            canonical = orient(original, frame)
            if canonical.size != paper.size:
                raise ValueError(f"Different frame dimensions: {name} {i}")
            replacement = orient(clean_frame(canonical, name, paper), frame)
            change = ImageChops.difference(original, replacement)
            mask = Image.fromarray((np.any(np.asarray(change), axis=2).astype(np.uint8) * 255))
            manual_mask.paste(mask, (x0, y0))
            clean.paste(replacement, (x0, y0))
            manifest["entries"].append(dict(anchor, box=box, animation=name, frame=frame,
                                            rendering={"background_mode": "animation_frame"}))
        key = anchor["image_id"]
        target, mask = f"images/{key}.png", f"erase_masks/{key}.png"
        clean.save(output / target)
        manual_mask.save(output / mask)
        manifest["files"].append(dict(image_id=key, path=target, source=str(source.resolve()),
                                      sha256=digest((output / target).read_bytes()),
                                      source_sha256=digest(source.read_bytes()), mask=mask,
                                      mask_sha256=digest((output / mask).read_bytes())))
    manifest["seed_manifest_sha256"] = digest(seed.read_bytes())
    write_json(output / "IMAGE_PATCH_MANIFEST.json", manifest)


def text_layer(size, lines, font, px, position, color, spacing):
    canvas = Image.new("RGBA", (size[0] * 4, size[1] * 4))
    face = ImageFont.truetype(str(font), px * 4)
    face.set_variation_by_axes([700])
    draw = ImageDraw.Draw(canvas)
    x, y = position
    for i, line in enumerate(lines):
        draw.text((x * 4, (y + i * spacing) * 4), line, font=face, fill=color, anchor="lt")
    return canvas.resize(size, Image.Resampling.LANCZOS)


def reveal(layer, lines, boxes, portion):
    visible = Image.new("RGBA", layer.size)
    remaining = min(1, portion) * sum(map(len, lines))
    for line, (x0, y0, x1, y1) in zip(lines, boxes):
        fraction = max(0, min(1, remaining / len(line)))
        limit = round(x0 + fraction * (x1 - x0))
        if limit > x0:
            visible.paste(layer.crop((x0, y0, limit, y1)), (x0, y0))
        remaining -= len(line)
    return visible


def draw(clean, qa, font, output):
    if output.exists():
        raise FileExistsError(output)
    manifest, snapshot = check_cleanup(clean, qa)
    with TTFont(font) as face:
        glyphs = face.getBestCmap()
    needed = {c for entry in manifest["entries"] for c in entry["text"] if not c.isspace()}
    if any(ord(c) not in glyphs for c in needed):
        raise ValueError("Animation font has missing glyphs")
    output.mkdir(parents=True)
    (output / "images").mkdir()
    files = []
    for record in manifest["files"]:
        entries = [e for e in manifest["entries"] if e["image_id"] == record["image_id"]]
        name, text = entries[0]["animation"], entries[0]["text"]
        atlas = load_image(clean / record["path"])
        size = orient(atlas.crop(entries[0]["box"]), entries[0]["frame"]).size
        if name == "serpent_anim":
            layer = text_layer(size, [text], font, 45, (217, 127), (18, 16, 15, 255), 49)
            boxes, lines, duration = [], [text], 1
        elif name == "Intro_SerpentText":
            layer = text_layer(size, [text], font, 48, (14, 23), (40, 25, 21, 255), 53)
            boxes, lines, duration = [(11, 10, 210, 82)], [text], len(entries) - 4
        else:
            lines = [text[:6], text[6:14], text[14:]]
            if any(not line or line.startswith("，") or len(line) > 8 for line in lines):
                raise ValueError("Recheck the death text line breaks after translation changes")
            layer = text_layer(size, lines, font, 13, (6, 8), (69, 37, 12, 255), 17)
            boxes = [(4, 5 + 17 * i, 8 + 13 * len(line), 22 + 17 * i) for i, line in enumerate(lines)]
            duration = len(entries) - 2
        for entry in entries:
            box, frame = entry["box"], entry["frame"]
            image = orient(atlas.crop(box), frame)
            portion = frame["frame"] / duration
            painted = layer if name == "serpent_anim" else reveal(layer, lines, boxes, portion)
            replacement = Image.alpha_composite(image, painted)
            atlas.paste(orient(replacement, frame), tuple(box[:2]))
            entry["rendering"] = dict(background_mode="animation_frame",
                                      font_size=13 if name == "Pixel_Vol_DeathText_SS" else 45,
                                      reveal_fraction=1.0 if name == "serpent_anim" else min(1.0, portion))
        target = output / record["path"]
        atlas.save(target)
        files.append(dict(image_id=record["image_id"], path=record["path"],
                          sha256=digest(target.read_bytes())))
    manifest.update(stage="final", files=files, status="awaiting_final_qa",
                    cleanup_qa_snapshot=snapshot["snapshot_hash"],
                    cleanup_manifest_sha256=digest((clean / "IMAGE_PATCH_MANIFEST.json").read_bytes()),
                    font_sha256=digest(font.read_bytes()))
    write_json(output / "IMAGE_PATCH_MANIFEST.json", manifest)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="stage", required=True)
    clean_parser = commands.add_parser("cleanup")
    clean_parser.add_argument("--work", type=Path, required=True)
    clean_parser.add_argument("--seed", type=Path, required=True)
    draw_parser = commands.add_parser("draw")
    draw_parser.add_argument("--clean", type=Path, required=True)
    draw_parser.add_argument("--qa", type=Path, required=True)
    draw_parser.add_argument("--font", type=Path, required=True)
    for command in (clean_parser, draw_parser):
        command.add_argument("--output", type=Path, required=True)
    options = vars(parser.parse_args())
    stage = options.pop("stage")
    (cleanup if stage == "cleanup" else draw)(**options)
