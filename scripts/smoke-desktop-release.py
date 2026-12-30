#!/usr/bin/env python3
"""Unpack a release on its native OS and verify the Unity player enters gameplay.

--cycle 2 starts the fresh profile at the second playthrough's camp instead and walks that playthrough's whole first
chapter, its boss included (0.2.0 acceptance, planning/0.2.0版本计划.md M6). The player finishes every enemy itself.

--updates FOLDER first clicks through the lobby's 更新内容 page and leaves a screenshot of every page in FOLDER. It
checks that every note of the changelog is on some page word for word, that each note fits its text box and stays
above the page's buttons, and that the keyboard focus frame is drawn on every page. Whether the glyphs are all there
and how the page looks is for a person to see in the screenshots. This run opens a 1280x720 window (they need one).

--continue-save FILE puts a copy of that solo save (campaign.json) in the profile instead of starting a new adventure:
单人游戏 and 继续游戏 are pressed in the lobby, the save's place, hero and study record must arrive in play
unchanged (a study record left from an earlier playthrough must give way to one that starts from nothing), and the
hero stands in the room the save stands at (a save at camp: 出发, then out of camp into chapter 1). The file itself is not touched.
"""

import argparse
from pathlib import Path
import plistlib
import re
import shutil
import subprocess
import sys
import tempfile
import zipfile


PASS = "[ReleaseSmoke] PASS lobby, gameplay scene and player"
# Lines the player prints on the way to PASS: the lobby's version line, then a new solo adventure's first fight.
STEPS = ("[ReleaseSmoke] lobby version ", "[ReleaseSmoke] chapter 1 fight started: ")
# --cycle 2: the same, started at the second playthrough's camp, then the rest of its first chapter through the boss.
CYCLE_STEPS = ("[ReleaseSmoke] starting playthrough 2 at camp", "[ReleaseSmoke] playthrough 2 boss ",
               "[ReleaseSmoke] playthrough 2 chapter 1 walked: ")
# --updates: the 更新内容 page was turned to its last page: every note on some page and inside its box, the focus drawn.
UPDATES_STEP = "[ReleaseSmoke] 更新内容 walked: "
# --continue-save: the save as the lobby describes it, as it arrived in play, and the room it leads to.
CONTINUE_STEPS = ("[ReleaseSmoke] save found: ", "[ReleaseSmoke] continued: ", "[ReleaseSmoke] the save's room: ")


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


def smoke(archive, cycle=1, updates=None, save=None):
    steps = STEPS[:1] + ((UPDATES_STEP,) if updates else ())
    steps += CONTINUE_STEPS if save else STEPS[1:] + (CYCLE_STEPS if cycle == 2 else ())
    timeout = (300 if cycle == 2 else 180 if save else 120) + (60 if updates else 0)
    with tempfile.TemporaryDirectory(prefix="scholay-release-") as tmp:
        root = Path(tmp).resolve()
        player = unpack_player(archive, root / "package")
        profile = root / "profile"
        profile.mkdir()
        if save:
            shutil.copyfile(save, profile / "campaign.json")
        log = root / "player.log"
        # Screenshots need a graphics device: with --updates the player runs in a window instead of headless.
        display = (["-screen-fullscreen", "0", "-screen-width", "1280", "-screen-height", "720",
                    "-release-smoke-updates", updates] if updates else ["-batchmode", "-nographics"])
        command = [player, *display, "-release-smoke", "-scholayDataPath", profile, "-logFile", log]
        if cycle != 1:
            command += ["-release-smoke-cycle", str(cycle)]
        if save:
            command.append("-release-smoke-continue")
        try:
            result = subprocess.run(command, cwd=player.parent, timeout=timeout)
            status = f"exit code {result.returncode}"
            ok = result.returncode == 0
        except subprocess.TimeoutExpired:
            status = f"timed out after {timeout} seconds"
            ok = False
        output = log.read_text(encoding="utf-8", errors="replace") if log.is_file() else ""
        exception = re.search(r"^(?:Unhandled [Ee]xception|[\w.]*Exception):.*", output, re.MULTILINE)
        lines = output.splitlines()
        missing = [step for step in steps if not any(line.startswith(step) for line in lines)]
        if not ok or PASS not in lines or missing or exception:
            print("\n".join(output.splitlines()[-60:]), file=sys.stderr)
            detail = exception.group() if exception else f"missing {missing}" if missing else "check the player log above"
            raise RuntimeError(f"Release smoke failed ({status}, {detail}).")
        for line in lines:
            if line.startswith(steps) or (cycle == 2 and line.startswith("[ReleaseSmoke] playthrough 2 ")):
                print(f"{archive.name}: {line}")
        print(f"{archive.name}: {PASS}")


if __name__ == "__main__":
    # The player's lines are Chinese; a Windows console defaults to a legacy code page that cannot print them.
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    sys.stderr.reconfigure(encoding="utf-8", errors="replace")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", type=Path, help="the packaged Windows or macOS release ZIP")
    parser.add_argument("--cycle", type=int, choices=(1, 2), default=1,
                        help="2: start at the second playthrough's camp and walk its first chapter through the boss")
    parser.add_argument("--updates", type=Path, metavar="FOLDER",
                        help="click through the 更新内容 page first, check each note's text, its box and the focus frame, "
                             "and save a screenshot of every page here (opens a window)")
    parser.add_argument("--continue-save", type=Path, metavar="FILE",
                        help="continue a copy of this solo save through the lobby instead of starting a new adventure")
    args = parser.parse_args()
    if args.continue_save and args.cycle != 1:
        parser.error("--continue-save continues the save where it stands; leave --cycle out")
    if args.continue_save and not args.continue_save.is_file():
        parser.error(f"no such save: {args.continue_save}")
    try:
        smoke(args.archive.resolve(), args.cycle, args.updates.resolve() if args.updates else None,
              args.continue_save.resolve() if args.continue_save else None)
    except (OSError, RuntimeError, KeyError, plistlib.InvalidFileException,
            subprocess.CalledProcessError, zipfile.BadZipFile) as error:
        sys.exit(str(error))
