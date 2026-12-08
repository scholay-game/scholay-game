#!/usr/bin/env python3
"""Check the staged public source tree, including the actual Git blobs behind LFS filters.

Media inside the Unity project's Assets folder is published under ASSETS-LICENSE.md, which must be present.
Effect and sound packs that may not be redistributed as files must not appear there (RESTRICTED_PACKS).
To publish any other media file, register its exact repository path in .github/public-media.json
with nonempty "source" and "license" strings and the "sha256" of its licensed bytes.
Keep the corresponding license notice in the repository when its terms require it.
Run from the repository root with Python 3 and Bash. No Unity installation is needed.
"""
import hashlib
import json
import re
import subprocess
import sys
from pathlib import PurePosixPath as Path

PROJECT = "unity/ScholayGame/"
ASSETS = PROJECT + "Assets/"
ASSETS_NOTICE = "ASSETS-LICENSE.md"
MEDIA_LIST = ".github/public-media.json"
# Packs the desktop release uses that may ship in a built game but not as files.
RESTRICTED_PACKS = (b"KanaWorks", b"Walrus Sound Queen", b"DeerwCat", b"alamRooth", b'"source": "kana:', b'"source": "walrus:')
MIT_BODY_SHA256 = "fe2a9817987f862eaced948f0468c7f51d2fedfc48c5c505b246a49a3870e9a5"
MEDIA = set("""
.png .jpg .jpeg .gif .bmp .webp .tga .psd .tif .tiff .exr .svg .ico .icns .avif .heic .dds .ktx
.wav .wave .mp3 .ogg .aif .aiff .flac .m4a .aac .mid .midi .mp4 .webm .mov .avi .wmv .mkv
.ttf .ttc .otf .woff .woff2 .fbx .blend .obj .gltf .glb .dae .stl .pdf
""".split())
ARCHIVES = set("""
.zip .tar .tgz .gz .bz2 .xz .zst .7z .rar .unitypackage .dmg .pkg .appimage .exe .dll .pdb
.apk .aab .ipa .so .dylib .p12 .pfx .jks .keystore .pem .key .ulf .alf .mobileprovision
""".split())
PRIVATE_ROOTS = {"asset-library", "game-assets", "outputs", "builds", "scratch", "private"}
UNITY_CACHE = {"Library", "Temp", "obj", "Build", "Builds", "Logs", "UserSettings"}
CREDENTIAL = re.compile(
    rb"-----BEGIN (?:[A-Z0-9]+ )*PRIVATE KEY-----|"
    rb"\bgh[pousr]_[A-Za-z0-9]{32,}\b|\bgithub_pat_[A-Za-z0-9_]{40,}\b|"
    rb"\bAKIA[0-9A-Z]{16}\b"
)


def staged_files():
    records = subprocess.check_output(["git", "ls-files", "--stage", "-z"]).split(b"\0")
    files = {}
    for record in filter(None, records):
        header, name = record.split(b"\t", 1)
        mode, oid, stage = header.decode().split()
        path = name.decode("utf-8")
        if stage != "0" or mode not in ("100644", "100755"):
            raise ValueError(f"{path}: expected a regular tracked file")
        files[path] = oid
    return files


def read_blob(oid):
    return subprocess.check_output(["git", "cat-file", "blob", oid])


def require(condition, message):
    if not condition:
        raise ValueError(message)


def check_tree():
    files = staged_files()

    def contents(path):
        require(path in files, f"Missing tracked file: {path}")
        return read_blob(files[path])

    def text(path):
        return contents(path).decode("utf-8-sig")

    license_text = text("LICENSE")
    grant = "Permission is hereby granted"
    require("MIT License" in license_text and grant in license_text, "Missing MIT license grant")
    body = " ".join(license_text[license_text.index(grant):].split())
    require(hashlib.sha256(body.encode()).hexdigest() == MIT_BODY_SHA256, "MIT license text is incomplete or modified")
    require("社区创作许可" in text("LICENSE-IP.md"), "Missing community creation license")
    notice = text(ASSETS_NOTICE)
    require("社区创作许可" in notice and "CC0" in notice and "Open Font License" in notice,
            f"{ASSETS_NOTICE} must state the licences of the project's art, audio and font")
    require(ASSETS + "_Game/Resources/Fonts/LXGWWenKai-OFL.txt" in files, "Missing the LXGW WenKai font licence")
    media = json.loads(text(MEDIA_LIST))
    require(isinstance(media, dict), f"{MEDIA_LIST} must map exact paths to media notices")
    for name, notice in media.items():
        require(name in files and isinstance(notice, dict), f"Invalid media entry: {name}")
        for field in ("source", "license", "sha256"):
            require(isinstance(notice.get(field), str) and notice[field].strip(), f"{name}: missing {field}")

    # Inspect committed/index bytes even when the checkout has locally hydrated media.
    with subprocess.Popen(["git", "cat-file", "--batch"], stdin=subprocess.PIPE, stdout=subprocess.PIPE) as blobs:
        for name, oid in files.items():
            path = Path(name)
            suffix = path.suffix.lower()
            require(path.parts[0] not in PRIVATE_ROOTS, f"{name}: private or generated directory")
            require(not (name.startswith(PROJECT) and name[len(PROJECT):].split("/")[0] in UNITY_CACHE),
                    f"{name}: generated Unity directory")
            require(not (path.name == ".env" or path.name.startswith(".env.") and path.name != ".env.example"
                         or suffix in ARCHIVES or path.name.lower() in {"id_rsa", "id_ed25519", ".ds_store"}),
                    f"{name}: archive, build output or local configuration")
            blobs.stdin.write(oid.encode() + b"\n")
            blobs.stdin.flush()
            size = int(blobs.stdout.readline().split()[2])
            data = blobs.stdout.read(size)
            blobs.stdout.read(1)
            require(not data.startswith(b"version https://git-lfs.github.com/spec/"), f"{name}: Git LFS pointer")
            require(not data.startswith((b"PK\x03\x04", b"PK\x05\x06", b"PK\x07\x08", b"7z\xbc\xaf\x27\x1c", b"Rar!")),
                    f"{name}: archive content")
            require(not CREDENTIAL.search(data), f"{name}: possible credential or private key")
            if name.startswith(ASSETS):
                for pack in RESTRICTED_PACKS:
                    require(pack not in data, f"{name}: names or is built from a pack that may not be redistributed")
            elif suffix in MEDIA or b"\0" in data or name in media:
                require(name in media, f"{name}: licensed media notice and hash required in {MEDIA_LIST}")
                require(hashlib.sha256(data).hexdigest() == media[name]["sha256"], f"{name}: media hash differs")
            if suffix == ".py":
                compile(data, name, "exec")
            if suffix in {".sh", ".bash"}:
                subprocess.run(["/bin/bash", "-n"], input=data, check=True)
        blobs.stdin.close()

    version = text(PROJECT + "ProjectSettings/ProjectVersion.txt")
    require(re.search(r"(?m)^m_EditorVersion: \d+\.\d+\.\d+[abfp]\d+\s*$", version), "Invalid Unity Editor version")
    packages = json.loads(text(PROJECT + "Packages/manifest.json"))
    require(isinstance(packages.get("dependencies"), dict), "Missing Unity package dependencies")
    require("PlayerSettings:" in text(PROJECT + "ProjectSettings/ProjectSettings.asset"), "Missing Unity PlayerSettings")
    settings = text(PROJECT + "ProjectSettings/EditorBuildSettings.asset")
    scenes = re.findall(r"(?m)^\s*- enabled: 1\s*\n\s*path: (Assets/[^\r\n]+\.unity)\s*\n\s*guid: ([0-9a-f]{32})$", settings)
    require(scenes and len(scenes) == len(re.findall(r"(?m)^\s*- enabled: 1\s*$", settings)), "Invalid enabled Unity build scenes")
    for scene, guid in scenes:
        require(text(PROJECT + scene).startswith("%YAML"), f"{scene}: missing Unity YAML scene")
        require(f"guid: {guid}" in text(PROJECT + scene + ".meta").splitlines(), f"{scene}: build GUID differs from .meta")
    print(f"Checked {len(files)} tracked files, {len(media)} registered media files, {len(scenes)} enabled scenes.")


if __name__ == "__main__":
    try:
        check_tree()
    except (ValueError, OSError, SyntaxError, subprocess.CalledProcessError) as error:
        sys.exit(f"Public source check failed: {error}")
