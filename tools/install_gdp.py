"""Install only the GDP plugin matching the pinned Windows GStreamer runtime.

Uses the bundled zstd library to read the verified MSYS2 archive; no pip or
system-wide installation. Third-party source/license: docs/DEPENDENCIES.md.
"""
import ctypes
import hashlib
import io
from pathlib import Path
import tarfile
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
URL = "https://repo.msys2.org/mingw/ucrt64/mingw-w64-ucrt-x86_64-gst-plugins-bad-1.28.1-1-any.pkg.tar.zst"
SHA256 = "026cf734ebc3b4bef6b61e9dddc11bbbc30f7b839417fb2ec10e4ea6ff713453"
PLUGIN_SHA256 = "b78488c674375368cbd78e5367eee6c72df12e7ce809087964cae49076c5397c"


def install():
    with urllib.request.urlopen(URL, timeout=60) as response:
        archive = response.read(16 * 1024 * 1024)
    if hashlib.sha256(archive).hexdigest() != SHA256:
        raise RuntimeError("GStreamer GDP archive checksum mismatch")
    zstd = ctypes.CDLL(str(ROOT / "vendor/uxplay/libzstd.dll"))
    zstd.ZSTD_decompress.argtypes = [ctypes.c_void_p, ctypes.c_size_t, ctypes.c_void_p, ctypes.c_size_t]
    zstd.ZSTD_decompress.restype = ctypes.c_size_t
    zstd.ZSTD_isError.argtypes = [ctypes.c_size_t]
    zstd.ZSTD_isError.restype = ctypes.c_uint
    output = ctypes.create_string_buffer(64 * 1024 * 1024)
    size = zstd.ZSTD_decompress(output, len(output), archive, len(archive))
    if zstd.ZSTD_isError(size) or size > len(output):
        raise RuntimeError("GStreamer GDP archive decompression failed")
    with tarfile.open(fileobj=io.BytesIO(output.raw[:size])) as package:
        # Read one known member; never extract paths supplied by an archive.
        member = package.getmember("ucrt64/lib/gstreamer-1.0/libgstgdp.dll")
        if not member.isfile() or member.size > 1024 * 1024:
            raise RuntimeError("Unexpected GDP plugin entry")
        data = package.extractfile(member).read()
    if hashlib.sha256(data).hexdigest() != PLUGIN_SHA256:
        raise RuntimeError("GDP plugin checksum mismatch")
    destination = ROOT / "vendor/uxplay/lib/gstreamer-1.0/libgstgdp.dll"
    destination.write_bytes(data)
    print(f"Installed {destination}")


if __name__ == "__main__":
    install()
