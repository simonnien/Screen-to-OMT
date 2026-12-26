"""Check every native component's CPU slices and minimum macOS version."""
import struct
import sys
from pathlib import Path

CPUS = {0x01000007: "x86_64", 0x0100000C: "arm64"}


def slices(data):
    magic = struct.unpack_from(">I", data)[0]
    if magic in (0xCAFEBABE, 0xCAFEBABF):
        count = struct.unpack_from(">I", data, 4)[0]
        size = 32 if magic == 0xCAFEBABF else 20
        for index in range(count):
            record = 8 + index * size
            cpu = struct.unpack_from(">I", data, record)[0]
            offset = struct.unpack_from(">Q" if size == 32 else ">I", data, record + 8)[0]
            yield CPUS.get(cpu, str(cpu)), offset
    else:
        yield CPUS.get(struct.unpack_from("<I", data, 4)[0], "unknown"), 0


def inspect(path):
    data = path.read_bytes()
    found = {}
    for cpu, offset in slices(data):
        if struct.unpack_from("<I", data, offset)[0] != 0xFEEDFACF:
            raise ValueError(f"Unsupported Mach-O: {path.name}")
        commands = struct.unpack_from("<I", data, offset + 16)[0]
        cursor = offset + 32
        minimum = None
        for _ in range(commands):
            command, length = struct.unpack_from("<II", data, cursor)
            if length < 8 or cursor + length > len(data):
                raise ValueError("Invalid Mach-O command")
            if command in (0x32, 0x24):
                value = struct.unpack_from("<I", data, cursor + (12 if command == 0x32 else 8))[0]
                minimum = (value >> 16, (value >> 8) & 255, value & 255)
            cursor += length
        if minimum is None or minimum > (13, 0, 0):
            raise ValueError(f"{path.name} ({cpu}) requires macOS {minimum}, above the app's macOS 13 target")
        found[cpu] = minimum
    return found


def verify(app):
    contents = app / "Contents"
    icon = (contents / "Resources" / "ScreenToOMT.icns").read_bytes()
    if icon[:4] != b"icns" or struct.unpack_from(">I", icon, 4)[0] != len(icon):
        raise ValueError("Application icon missing or invalid")
    common = [contents / "MacOS" / "ScreenToOMT", *sorted((contents / "Frameworks").glob("*.dylib"))]
    if len(common) < 3:
        raise ValueError("OMT native libraries missing")
    for path in common:
        if not {"arm64", "x86_64"}.issubset(inspect(path)):
            raise ValueError(f"Missing universal CPU slice: {path.name}")
    for cpu in ("arm64", "x86_64"):
        for name in ("adb", "scrcpy"):
            path = contents / "Resources" / "Runtime" / cpu / name
            if cpu not in inspect(path):
                raise ValueError(f"Wrong CPU for bundled {cpu}/{name}")
    print("PASS: app, OMT, scrcpy and ADB CPU slices and macOS 13 deployment targets")


if __name__ == "__main__":
    verify(Path(sys.argv[1]))
