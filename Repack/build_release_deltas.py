"""Build source-bound Windows MSDelta payloads from a verified local build."""
import argparse
import ctypes as ct
import hashlib
import json
from pathlib import Path
import struct


CHUNK_BYTES = 8 * 1024 * 1024


class DeltaInput(ct.Structure):
    _fields_ = [('data', ct.c_void_p), ('size', ct.c_size_t), ('editable', ct.c_int)]


class DeltaOutput(ct.Structure):
    _fields_ = [('data', ct.c_void_p), ('size', ct.c_size_t)]


def sha(data):
    return hashlib.sha256(data).hexdigest()


def read_json(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def write_json(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')


def chunked_delta(source, target, create, apply):
    result = bytearray(b'ZMS1')
    for offset in range(0, max(len(source), len(target)), CHUNK_BYTES):
        old = source[offset:offset + CHUNK_BYTES]
        new = target[offset:offset + CHUNK_BYTES]
        delta = create(old, new) if new else b''
        if new and apply(old, delta) != new:
            raise ValueError(f'Delta round trip failed at offset {offset}')
        result.extend(struct.pack('<III', len(old), len(new), len(delta)))
        result.extend(delta)
    return result


def codec():
    lib = ct.WinDLL('msdelta', use_last_error=True)
    lib.CreateDeltaB.argtypes = [ct.c_longlong] * 3 + [DeltaInput] * 5 + [
        ct.c_void_p, ct.c_uint, ct.POINTER(DeltaOutput)]
    lib.ApplyDeltaB.argtypes = [ct.c_longlong, DeltaInput, DeltaInput, ct.POINTER(DeltaOutput)]
    lib.DeltaFree.argtypes = [ct.c_void_p]

    def process(function, values, source, other, options=()):
        source_buffer = ct.create_string_buffer(source)
        other_buffer = ct.create_string_buffer(other)
        out = DeltaOutput()
        if not function(*values, DeltaInput(ct.addressof(source_buffer), len(source), 0),
                        DeltaInput(ct.addressof(other_buffer), len(other), 0), *options, ct.byref(out)):
            raise ct.WinError(ct.get_last_error())
        try:
            return ct.string_at(out.data, out.size)
        finally:
            lib.DeltaFree(out.data)

    def create(source, target):
        return process(lib.CreateDeltaB, (1, 0, 0), source, target, (DeltaInput(),) * 3 + (None, 32))

    def apply(source, delta):
        return process(lib.ApplyDeltaB, (0,), source, delta)

    return create, apply


def build(original, final, output, launcher):
    resources = read_json(final / 'resources/RESOURCE_BUILD.json')
    labels = read_json(final / 'managed/LABEL_BUILD.json')
    if resources['translation_sha256'] != labels['translation_sha256']:
        raise ValueError('Build manifests refer to different translations')
    create, apply = codec()
    output.mkdir(parents=True)
    entries, originals = [], []
    data = Path('Serpent in the Staglands_Data')
    for folder, prefix, manifest in (('resources', Path(), resources), ('managed', Path('Managed'), labels)):
        for item in manifest['files']:
            path = prefix / item['path']
            target = (final / folder / item['path']).read_bytes()
            if sha(target) != item['sha256']:
                raise ValueError(f'Patched data differs from its build manifest: {path}')
            original_hash = item['original_sha256']
            delta = target
            if original_hash:
                source = (original / path).read_bytes()
                if sha(source) != original_hash:
                    raise ValueError(f'Original does not match the build manifest: {path}')
                originals.append({'path': (data / path).as_posix(), 'sha256': original_hash})
                delta = chunked_delta(source, target, create, apply)
            destination = (data / path).as_posix()
            stage = output / 'payload' / destination
            stage.parent.mkdir(parents=True, exist_ok=True)
            stage.write_bytes(delta)
            entries.append({'path': destination, 'target_sha256': item['sha256'], 'size': len(target),
                            'original_sha256': original_hash, 'payload_sha256': sha(delta)})
            print(destination, len(delta), '/', len(target), flush=True)
    write_json(output / 'result_hashes.json', {'translation_sha256': resources['translation_sha256'], 'files': entries})
    write_json(output / 'installer.json', {'exe': launcher.name, 'exe_sha256': sha(launcher.read_bytes()),
               'steam_app_id': '335120', 'strict_original_hashes': True, 'originals': originals, 'legacy': []})


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    for option in ('original', 'final', 'output', 'launcher'):
        parser.add_argument('--' + option, required=True, type=Path)
    build(**vars(parser.parse_args()))
