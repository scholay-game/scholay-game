#!/usr/bin/env python3
"""Unpack a release on its native OS and verify the Unity player enters gameplay."""

import argparse
from pathlib import Path
import plistlib
import re
import subprocess
import sys
import tempfile
import zipfile


PASS = "[ReleaseSmoke] PASS lobby, gameplay scene and player"


def unpack_player(archive, destination):
    if sys.platform == "darwin":
        # The app contains executable bits and can contain framework symlinks.
        subprocess.run(["/usr/bin/ditto", "-x", "-k", archive, destination], check=True)
        contents = destination / "ScholayGame.app" / "Contents"
        with (contents / "Info.plist").open("rb") as stream:
            name = plistlib.load(stream)["CFBundleExecutable"]
        return contents / "MacOS" / name

    if sys.platform != "win32":
        raise RuntimeError("Run this check on Windows or macOS with the matching ZIP.")
    with zipfile.ZipFile(archive) as package:
        package.extractall(destination)
    players = [exe for exe in destination.rglob("*.exe") if exe.with_name(exe.stem + "_Data").is_dir()]
    if len(players) != 1:
        raise RuntimeError(f"Expected one Windows player with its _Data directory, found {len(players)}.")
    return players[0]


def smoke(archive):
    with tempfile.TemporaryDirectory(prefix="scholay-release-") as tmp:
        root = Path(tmp).resolve()
        player = unpack_player(archive, root / "package")
        profile = root / "profile"
        profile.mkdir()
        log = root / "player.log"
        command = [player, "-batchmode", "-nographics", "-release-smoke",
                   "-scholayDataPath", profile, "-logFile", log]
        try:
            result = subprocess.run(command, cwd=player.parent, timeout=120)
            status = f"exit code {result.returncode}"
            ok = result.returncode == 0
        except subprocess.TimeoutExpired:
            status = "timed out after 120 seconds"
            ok = False
        output = log.read_text(encoding="utf-8", errors="replace") if log.is_file() else ""
        exception = re.search(r"^(?:Unhandled [Ee]xception|[\w.]*Exception):.*", output, re.MULTILINE)
        if not ok or PASS not in output.splitlines() or exception:
            print("\n".join(output.splitlines()[-60:]), file=sys.stderr)
            detail = exception.group() if exception else "check the player log above"
            raise RuntimeError(f"Release smoke failed ({status}, {detail}).")
        print(f"{archive.name}: {PASS}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", type=Path, help="the packaged Windows or macOS release ZIP")
    try:
        smoke(parser.parse_args().archive.resolve())
    except (OSError, RuntimeError, KeyError, plistlib.InvalidFileException,
            subprocess.CalledProcessError, zipfile.BadZipFile) as error:
        sys.exit(str(error))
