"""Verify the Unity 5 asset writer with the original dialogue prefab resource."""
import argparse
from pathlib import Path
import sys

import UnityPy

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
from Repack.unity5_assets import object_directory, repack


def main(path):
    original = path.read_bytes()
    asset = UnityPy.load(original).file
    directory = object_directory(asset, original)
    # Two PlayMaker objects share a serialized type but use different script
    # metadata entries. The second answer loses its hover receiver if collapsed.
    answer, hover = asset.objects[9425], asset.objects[13824]
    assert answer.type_id == hover.type_id
    assert directory[answer.path_id][1] != directory[hover.path_id][1]

    changed = next(obj for obj in asset.objects.values() if obj.type.name == "TextAsset")
    payload = changed.read()
    payload.m_Script += " "
    payload.save()
    rebuilt = repack(asset, original)
    checked = UnityPy.load(rebuilt).file
    assert directory == object_directory(checked, rebuilt)
    assert checked.objects[changed.path_id].read().m_Script == payload.m_Script
    for path_id, obj in asset.objects.items():
        expected = obj.data if obj.data is not None else obj.get_raw_data()
        assert expected == checked.objects[path_id].get_raw_data(), path_id
    print(f"Preserved metadata and payloads for {len(directory)} Unity objects.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("asset", type=Path)
    main(parser.parse_args().asset)
