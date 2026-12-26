"""Prepare the portable MP3 library and its corresponding source (no OS install)."""
import ctypes
import hashlib
import io
from pathlib import Path
import tarfile
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
BINARY_URL = "https://mirror.msys2.org/mingw/ucrt64/mingw-w64-ucrt-x86_64-lame-3.100-3-any.pkg.tar.zst"
BINARY_SHA = "6bc4bf7d2f39a941a695b228818a8c846a53c43c20117e0707e08977b0dd0da9"
DLL_SHA = "7ae709bf841478222fc468d6aa08cdb47a683feb40ff13fe9fb36359333d4559"
SOURCE_URL = "https://mirror.msys2.org/mingw/sources/mingw-w64-lame-3.100-3.src.tar.zst"
SOURCE_SHA = "dfd51143ea25aa0b67f5d355127b8a89a27379b1b128f0b2f9eed7c3327656ab"


def fetch(url, expected):
    with urllib.request.urlopen(url, timeout=60) as response:
        data = response.read(16 * 1024 * 1024)
    if hashlib.sha256(data).hexdigest() != expected:
        raise RuntimeError("MP3 dependency checksum mismatch")
    return data


def install():
    archive = fetch(BINARY_URL, BINARY_SHA)
    zstd = ctypes.CDLL(str(ROOT / "vendor/uxplay/libzstd.dll"))
    zstd.ZSTD_decompress.argtypes = [ctypes.c_void_p, ctypes.c_size_t, ctypes.c_void_p, ctypes.c_size_t]
    zstd.ZSTD_decompress.restype = ctypes.c_size_t
    zstd.ZSTD_isError.argtypes = [ctypes.c_size_t]
    zstd.ZSTD_isError.restype = ctypes.c_uint
    output = ctypes.create_string_buffer(8 * 1024 * 1024)
    size = zstd.ZSTD_decompress(output, len(output), archive, len(archive))
    if zstd.ZSTD_isError(size) or size > len(output):
        raise RuntimeError("MP3 dependency decompression failed")
    with tarfile.open(fileobj=io.BytesIO(output.raw[:size])) as package:
        member = package.getmember("ucrt64/bin/libmp3lame-0.dll")
        if not member.isfile() or member.size > 2 * 1024 * 1024:
            raise RuntimeError("Unexpected MP3 library member")
        data = package.extractfile(member).read()
    if hashlib.sha256(data).hexdigest() != DLL_SHA:
        raise RuntimeError("MP3 library checksum mismatch")
    (ROOT / "vendor/uxplay/libmp3lame-0.dll").write_bytes(data)
    source = ROOT / "vendor/lame-source"
    source.mkdir(exist_ok=True)
    (source / "mingw-w64-lame-3.100-3.src.tar.zst").write_bytes(fetch(SOURCE_URL, SOURCE_SHA))
    print("Prepared portable LAME 3.100 library and corresponding MSYS2 build source")


if __name__ == "__main__":
    install()
