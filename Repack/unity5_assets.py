"""Preserve Unity 5.4 object metadata while repacking object payloads."""
import struct

from UnityPy.files.SerializedFile import SerializedType
from UnityPy.streams import EndianBinaryReader


def object_directory(file, contents):
    """Read v15 records, including the script index stored separately for each object."""
    if file.header.version != 15:
        raise ValueError(f"Expected a Unity serialized file v15, got v{file.header.version}")
    reader = EndianBinaryReader(contents, endian=file.header.endian)
    reader.Position = 20
    if reader.read_string_to_null() != file.unity_version:
        raise ValueError("Unity version differs from the original file header")
    reader.read_int()  # Target platform
    reader.read_boolean()  # Type tree flag
    for _ in range(reader.read_int()):
        SerializedType(reader, file, False)
    directory = {}
    for _ in range(reader.read_int()):
        reader.align_stream()
        path_id = reader.read_long()
        offset_position = reader.Position
        offset, size = reader.read_u_int(), reader.read_u_int()
        obj = file.objects[path_id]
        if (offset + file.header.data_offset, size) != (obj.byte_start, obj.byte_size):
            raise ValueError(f"Original object directory differs at {path_id}")
        reader.read_int()  # Serialized type ID
        reader.read_u_short()  # Class ID
        script_index = reader.read_short()
        reader.read_byte()  # Stripped status
        directory[path_id] = (offset_position, script_index)
    if directory.keys() != file.objects.keys() or reader.Position > file.header.data_offset:
        raise ValueError("Could not read the complete object directory")
    return directory


def repack(file, original):
    # UnityPy associates the per-object index with the shared type and writes the
    # last object's index into every record of that type in serialized files v15.
    directory = object_directory(file, original)
    header_end = file.header.data_offset
    header = bytearray(original[:header_end])
    rebuilt = bytearray()
    original_view = memoryview(original)
    for path_id, obj in sorted(file.objects.items(), key=lambda item: item[1].byte_start):
        rebuilt.extend(b"\0" * (-len(rebuilt) % 8))
        payload = obj.data
        if payload is None:
            payload = original_view[obj.byte_start:obj.byte_start + obj.byte_size]
        struct.pack_into(file.header.endian + "II", header, directory[path_id][0], len(rebuilt), len(payload))
        rebuilt.extend(payload)
    struct.pack_into(">I", header, 4, header_end + len(rebuilt))
    return bytes(header + rebuilt)
