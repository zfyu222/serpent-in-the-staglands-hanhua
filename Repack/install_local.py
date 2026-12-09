"""Install source-bound resources and font support into the local Steam game."""
import argparse
import csv
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile

PROJECT = Path(__file__).resolve().parents[1]
EXECUTABLE = "Serpent in the Staglands.exe"
DATA_DIRECTORY = "Serpent in the Staglands_Data"
MANAGED_FILES = {"Assembly-CSharp.dll", "Staglands.ChineseLabels.dll", "Staglands.Charset.txt"}


def sha256(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def ensure_closed():
    active = subprocess.run(
        ["tasklist.exe", "/FI", f"IMAGENAME eq {EXECUTABLE}", "/FO", "CSV", "/NH"],
        check=True, stdout=subprocess.PIPE, text=True, errors="replace",
    )
    if any(row and row[0].casefold() == EXECUTABLE.casefold()
           for row in csv.reader(active.stdout.splitlines())):
        raise RuntimeError("Close Serpent in the Staglands before installing")


def write_verified(source, destination, expected):
    with tempfile.NamedTemporaryFile(dir=destination.parent, prefix=".staglands-", delete=False) as stream:
        stage = Path(stream.name)
    try:
        shutil.copyfile(source, stage)
        if sha256(stage) != expected:
            raise ValueError(f"Copy verification failed: {destination}")
        os.replace(stage, destination)
    finally:
        stage.unlink(missing_ok=True)


def install(game, resources, labels, validation, backup, dry_run=False, previous_build=None):
    game, backup = game.resolve(), backup.resolve()
    data = game / DATA_DIRECTORY
    if not (game / EXECUTABLE).is_file() or backup.is_relative_to(game) or game.is_relative_to(backup):
        raise ValueError("Expected the game root and a separate original-file backup directory")
    body = read_json(validation)
    assets = read_json(resources / "RESOURCE_BUILD.json")
    fonts = read_json(labels / "LABEL_BUILD.json")
    if (
        body["status"] != "passed" or body["semantic_review"] != "full"
        or body["records"] != assets["records"]
        or body["source_sha256"] != assets["source_sha256"]
        or body["translation_sha256"] != assets["translation_sha256"]
        or body["translation_sha256"] != fonts["translation_sha256"]
        or assets["unity_version"] != "5.4.2f2"
        or not assets["image_manifest_sha256"]
    ):
        raise ValueError("The complete validated translation, image payload and build files must match")
    if not assets["files"] or {file["path"] for file in fonts["files"]} != MANAGED_FILES:
        raise ValueError("Unexpected build file set")
    previous = {}
    if previous_build:
        for folder, manifest, prefix in (("resources", "RESOURCE_BUILD.json", Path()),
                                         ("managed", "LABEL_BUILD.json", Path("Managed"))):
            directory = previous_build.resolve() / folder
            for file in read_json(directory / manifest)["files"]:
                path = Path(file["path"])
                if len(path.parts) != 1 or path.name != file["path"] or prefix / path in previous:
                    raise ValueError(f"Invalid previous build path: {path}")
                previous[prefix / path] = (directory / path, file)
    ensure_closed()
    plan = {}
    for build, prefix, folder in ((assets, Path(), resources), (fonts, Path("Managed"), labels)):
        for file in build["files"]:
            name = file["path"]
            if prefix == Path() and not re.fullmatch(r"(?:[A-Za-z0-9]+\.assets|level\d+)", name):
                raise ValueError(f"Unexpected Unity asset name: {name}")
            relative = prefix / name
            target, original, payload = data / relative, backup / relative, folder / name
            if relative in plan or target.resolve() != target or original.resolve() != original:
                raise ValueError(f"Duplicate or redirected install target: {relative}")
            before, after = file["original_sha256"], file["sha256"]
            actual = sha256(target) if target.exists() else None
            if sha256(payload) != after:
                raise ValueError(f"Payload or installed file does not match: {relative}")
            rollback = original
            if actual not in (before, after):
                previous_path, previous_file = previous.get(relative, (None, {}))
                if (not previous_path or previous_file["original_sha256"] != before
                        or actual != previous_file["sha256"] or sha256(previous_path) != actual):
                    raise ValueError(f"Installed file does not match a supported build: {relative}")
                rollback = previous_path
            if original.exists() and (not before or sha256(original) != before):
                raise ValueError(f"Original backup differs from the build: {relative}")
            if before and actual != before and not original.is_file():
                raise ValueError(f"Installed file is missing its original backup: {relative}")
            plan[relative] = (target, original, payload, before, after, actual, rollback)
    if dry_run:
        print(f"Verified {len(plan)} files for local deployment.")
        return

    for target, original, _, before, _, actual, _ in plan.values():
        if before and actual == before and not original.exists():
            original.parent.mkdir(parents=True, exist_ok=True)
            write_verified(target, original, before)
    ensure_closed()
    changed = []
    try:
        for item in plan.values():
            target, _, payload, _, after, actual, _ = item
            if actual != after:
                write_verified(payload, target, after)
                changed.append(item)
        if any(sha256(target) != after for target, _, _, _, after, _, _ in plan.values()):
            raise ValueError("Installed file read-back failed")
    except (OSError, ValueError) as error:
        restore_changed(changed, error)
        raise
    report = dict(game=str(game), backup=str(backup), translation_sha256=body["translation_sha256"],
                  image_manifest_sha256=assets["image_manifest_sha256"],
                  files={str(path): info[4] for path, info in plan.items()})
    (backup / "INSTALL_VERIFIED.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(f"Verified {len(plan)} installed files, {len(changed)} updated.")


def restore_changed(changed, installation_error):
    for target, _, _, _, _, actual, rollback in reversed(changed):
        try:
            if actual is None:
                target.unlink()
            else:
                write_verified(rollback, target, actual)
        except (OSError, ValueError) as rollback_error:
            installation_error.add_note(f"Rollback failed for {target}: {rollback_error}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", type=Path, default=PROJECT / "Game")
    parser.add_argument("--resources", type=Path, required=True)
    parser.add_argument("--labels", type=Path, required=True)
    parser.add_argument("--validation", type=Path, default=PROJECT / "TranslateFiles/reports/final_validation.json")
    parser.add_argument("--backup", type=Path, required=True)
    parser.add_argument("--previous-build", type=Path, help="Verified previous local resource and font build")
    parser.add_argument("--dry-run", action="store_true")
    install(**vars(parser.parse_args()))
