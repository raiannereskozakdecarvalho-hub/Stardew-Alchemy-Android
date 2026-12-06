import hashlib
import json
from pathlib import Path
import sys
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

ORIGINAL_DLL = "ManaBarAPI/ManaBarAPI/ManaBarAPI.dll"
RELEASE_HASH = "77d2302d6fd00bc58a413452172e1566c0157c8442edf3b0bd392ba5e0bf7e46"
MOD_DIR = "ManaBarAPI/ManaBarAPI"
CP_DIR = "ManaBarAPI/[CP] ManaBarAPI"
MANIFEST = f"{MOD_DIR}/manifest.json"
CP_MANIFEST = f"{CP_DIR}/manifest.json"
SOURCE_NOTICE = """Mana Bar API 1.8.0 Android Experimental.2

Source under MPL 2.0:
https://github.com/raiannereskozakdecarvalho-hub/StardewValley/tree/0c1d0504d01744fc1f2d6ce358224066e8d26122

Apply source.patch to that source. Android build project, script and tests:
https://github.com/raiannereskozakdecarvalho-hub/Stardew-Alchemy-Android/tree/android/manabar-source-port/manabar-android

DeepCloner 0.10.4 is distributed under MIT. See DeepCloner-LICENSE.txt.
"""


def files_in(archive):
    if archive.testzip() is not None:
        raise ValueError("Archive CRC check failed.")
    names = [entry.filename for entry in archive.infolist() if not entry.is_dir()]
    if len(names) != len(set(names)):
        raise ValueError("Duplicate ZIP entries.")
    return {name: archive.read(name) for name in names}


def write_entry(archive, name, data):
    info = ZipInfo(name)
    info.create_system = 3
    info.external_attr = 0o100644 << 16
    archive.writestr(info, data, compress_type=ZIP_DEFLATED, compresslevel=6)


def main():
    original, upstream_archive, source, port, built, destination = map(Path, sys.argv[1:])
    with ZipFile(original) as original_zip, ZipFile(upstream_archive) as upstream_zip:
        release = files_in(original_zip)
        if release != files_in(upstream_zip) or len(release) != 11:
            raise ValueError("Kit ZIP contents differ from the pinned upstream release.")
    if hashlib.sha256(release[ORIGINAL_DLL]).hexdigest() != RELEASE_HASH:
        raise ValueError("Unexpected original ManaBarAPI.dll SHA-256.")

    manifest = json.loads(release[MANIFEST])
    content_manifest = json.loads(release[CP_MANIFEST])
    if (manifest["UniqueID"], manifest["Version"], content_manifest["UniqueID"]) != (
        "moonslime.ManaBarAPI", "1.8.0", "moonslime.ManaBarApi.CP"
    ):
        raise ValueError("Unexpected original manifest identities.")
    manifest.update(Version="1.8.0-android.experimental.2", MinimumApiVersion="4.3.2")
    # The Ars build from PR #1 already requires Mana Bar API. Keeping its
    # unused reverse edge would create a manifest dependency cycle.
    manifest["Dependencies"] = [
        dep for dep in manifest["Dependencies"]
        if dep["UniqueID"].casefold() != "heyimamethyst.arsvenefici"
    ]
    payload = dict(release)
    payload[MANIFEST] = (json.dumps(manifest, indent=2, ensure_ascii=False) + "\n").encode()
    payload[ORIGINAL_DLL] = (built / "ManaBarAPI.dll").read_bytes()
    for name, data in {
        "DeepCloner.dll": (built / "DeepCloner.dll").read_bytes(),
        "DeepCloner-LICENSE.txt": (port / "DeepCloner-LICENSE.txt").read_bytes(),
        "LICENSE-MPL-2.0.txt": (source / "LICENSE.txt").read_bytes(),
        "SOURCE.txt": SOURCE_NOTICE.encode(),
        "source.patch": (port / "source.patch").read_bytes(),
    }.items():
        payload[f"{MOD_DIR}/{name}"] = data

    with ZipFile(destination, "w") as archive:
        for name, data in sorted(payload.items()):
            write_entry(archive, name, data)
    with ZipFile(destination) as archive:
        if files_in(archive) != payload:
            raise ValueError("Packaged contents differ from staged inputs.")
    if {name for name in payload if name.endswith(".dll")} != {
        ORIGINAL_DLL, f"{MOD_DIR}/DeepCloner.dll"
    }:
        raise ValueError("Unexpected runtime DLL in the package.")
    print("PASS original 11 ZIP entries match the pinned release")
    print("PASS content pack, textures and translations preserved byte for byte")
    print("PASS two original UniqueIDs, no reference DLLs or config.json")


if __name__ == "__main__":
    main()
