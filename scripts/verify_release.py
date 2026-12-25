"""Verify DeskZones Windows SDK files and legal sidecars after publishing."""
import os
from pathlib import Path
import struct
import zlib

ROOT = Path(__file__).resolve().parents[1]
CACHE = Path(os.environ.get("NUGET_PACKAGES", Path.home() / ".nuget" / "packages"))
SDK = CACHE / "microsoft.windows.sdk.net.ref" / "10.0.19041.57" / "lib" / "net8.0"


def bundled_assembly(bundle, name):
    # .NET single-file manifest: offset, size, compressed size, type and
    # a length-prefixed UTF-8 path. These two root names fit in one byte.
    key = bytes([len(name)]) + name.encode("ascii")
    pos = bundle.rfind(key)
    header = struct.Struct("<qqqB")
    if pos < header.size:
        raise ValueError(f"Missing assembly: {name}")
    offset, size, compressed, kind = header.unpack_from(bundle, pos - header.size)
    if kind != 1 or offset <= 0 or size <= 0 or compressed < 0 or offset + (compressed or size) > pos:
        raise ValueError(f"Invalid manifest entry for {name}")
    raw = bundle[offset:offset + (compressed or size)]
    data = zlib.decompress(raw, -15) if compressed else raw
    if len(data) != size:
        raise ValueError(f"Incorrect size for {name}")
    return data


def verify(mode):
    target = ROOT / "artifacts" / mode
    bundle = (target / "DeskZones.exe").read_bytes()
    if not (target / "DeskZones-Recover.exe").is_file():
        raise ValueError("Missing recovery tool")
    for name in ("Microsoft.Windows.SDK.NET.dll", "WinRT.Runtime.dll"):
        data = bundled_assembly(bundle, name)
        if data != (SDK / name).read_bytes():
            raise ValueError(f"{mode}: {name} differs from the original SDK")
        print(f"{mode}: {name} identical ({len(data)} bytes)")
    docs = [ROOT / f for f in ("LICENSE", "EULA.md", "THIRD-PARTY-NOTICES.md")]
    docs.extend((ROOT / "licenses").glob("*.txt"))
    for source in docs:
        packaged = target / source.relative_to(ROOT)
        if not source.stat().st_size or source.read_bytes() != packaged.read_bytes():
            raise ValueError(f"Missing or modified notice: {source.name}")
    print(f"{mode}: {len(docs)} license documents verified")


if __name__ == "__main__":
    for variant in ("portable", "lite"):
        verify(variant)
