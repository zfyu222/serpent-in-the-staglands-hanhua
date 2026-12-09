"""Generate display-only translations and the Toolkit font character set."""
import argparse
import csv
import hashlib
import json
from pathlib import Path
import re

if __package__:
    from .composed_captions import read_captions
    from .display_audit import read_audited_display
    from .world_quips import read_world_quips
else:
    from composed_captions import read_captions
    from display_audit import read_audited_display
    from world_quips import read_world_quips


def rows(path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        return [value for (value,) in csv.reader(stream)]


def race_trait_field(resource):
    return re.fullmatch(
        r"sharedassets4\.assets#11987/fsm/states/[4-8]/actionData/fsmPropertyParams/[0-2]/StringParameter/value",
        resource,
    ) is not None


def loading_tips(project):
    path = project / "Repack/loading_tips.json"
    entries = json.loads(path.read_text(encoding="utf-8"))
    if (len(entries) != 22 or len({entry["source"] for entry in entries}) != 22
            or any(not entry["source"].strip() or not re.search(r"[\u3400-\u9fff]", entry["translation"])
                   for entry in entries)):
        raise ValueError("Expected 22 distinct, translated loading tips")
    return entries


def write_lookup(output, name, translations):
    pairs = "\n".join(
        "        { " + json.dumps(english, ensure_ascii=False) + ", " +
        json.dumps(chinese, ensure_ascii=False) + " },"
        for english, chinese in sorted(translations.items()) if english != chinese)
    (output / f"{name}.cs").write_text(
        f"using System.Collections.Generic;\n\ninternal static class {name}\n{{\n"
        "    internal static readonly Dictionary<string, string> Translations = new Dictionary<string, string>\n"
        "    {\n" + pairs + "\n    };\n}\n", encoding="utf-8")


def scroll_translations(project):
    path = project / "Repack/character_creation_scroll.json"
    translations = json.loads(path.read_text(encoding="utf-8"))
    if not translations:
        raise ValueError("Character creation scroll has no translations")
    colors = re.compile(r"\[[0-9a-fA-F]{6}\]")
    for english, chinese in translations.items():
        if (english != english.strip() or not re.search(r"[\u3400-\u9fff]", chinese)
                or colors.findall(english) != colors.findall(chinese)):
            raise ValueError(f"Invalid character creation scroll translation: {english[:75]}")
    return translations


def build(project, translation, output):
    stem = project.name
    official = project / f"{stem}_text_translated.csv"
    source = project / f"{stem}_text.csv"
    report = json.loads((project / "TranslateFiles/reports/final_validation.json").read_text(encoding="utf-8-sig"))
    if (report["status"] != "passed"
            or hashlib.sha256(official.read_bytes()).hexdigest() != report["translation_sha256"]
            or hashlib.sha256(source.read_bytes()).hexdigest() != report["source_sha256"]):
        raise ValueError("NPC captions must come from the validated translation export")
    context = json.loads((project / f"{stem}_text.context.json").read_text(encoding="utf-8-sig"))
    names = {}
    quick_names = {}
    traits = {}
    for index, (english, chinese) in enumerate(zip(rows(source), rows(official), strict=True), 1):
        metadata = context[str(index)]
        group = metadata["group"]
        if group in {"Spell", "Combat", "Aptitudes"} and metadata["text_type"] == "name":
            key = group + "/" + english.strip()
            if quick_names.setdefault(key, chinese) != chinese:
                raise ValueError(f"Ambiguous quick-slot caption: {key}")
        if race_trait_field(metadata["resource"]):
            if traits.setdefault(english, chinese) != chinese:
                raise ValueError(f"Ambiguous race trait caption: {english}")
        if metadata["group"] != "NPC" or metadata["text_type"] != "Name":
            continue
        if names.setdefault(english, chinese) != chinese:
            raise ValueError(f"Ambiguous NPC caption: {english}")
    write_lookup(output, "RuntimeNpcNames", names)
    if len(traits) != 15:
        raise ValueError("Expected 15 source-bound race trait names")
    write_lookup(output, "RuntimeRaceTraits", traits)
    write_lookup(output, "RuntimeQuickNames", quick_names)
    scroll = scroll_translations(project)
    write_lookup(output, "RuntimeScrollText", scroll)
    audited, places, encounter_types = read_audited_display(project)
    write_lookup(output, "RuntimeMapPlaces", places)
    write_lookup(output, "RuntimeEncounterTypes", encounter_types)
    text = rows(translation)
    text.extend(names.values())
    text.extend(scroll.values())
    text.extend(entry["translation"] for entry in loading_tips(project))
    text.extend(places.values())
    text.extend(encounter_types.values())
    text.extend(translation for objects in audited.values() for entries in objects.values() for _, _, translation in entries)
    text.extend(
        entry["translation"]
        for objects in read_world_quips(project).values()
        for entries in objects.values()
        for entry in entries
    )
    text.extend(
        entry["translation"]
        for entries in read_captions(project).values()
        for entry in entries
    )
    text.append((project / "Repack/RuntimeDisplayText.cs").read_text(encoding="utf-8"))
    text.append("国")
    characters = sorted({ch for entry in text for ch in entry if 127 < ord(ch) <= 65535 and ch.isprintable()})
    (output / "Staglands.Charset.txt").write_text("".join(characters), encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("project", "translation", "output"):
        parser.add_argument("--" + name, required=True, type=Path)
    build(**vars(parser.parse_args()))
