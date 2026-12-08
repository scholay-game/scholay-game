#!/usr/bin/env bash
# Windows packaging works on Linux or macOS. Sign and package the Mac app on macOS.
set -euo pipefail
die() { echo "Desktop packaging: $*" >&2; exit 1; }
[[ $# == 4 ]] || die "Usage: $0 X.Y.Z windows|mac build-directory output-directory"
version=$1
platform=$2
build=$3
[[ $version =~ ^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$ ]] || die "Expected X.Y.Z."
repo=$(cd "$(dirname "$0")/.." && pwd -P)
mkdir -p "$4"
output=$(cd "$4" && pwd -P)
stage=$(mktemp -d)
trap 'rm -rf -- "$stage"' EXIT

case $platform in
    windows)
        archive="$output/ScholayGame-$version-windows-x64.zip"
        for file in ScholayGame.exe UnityPlayer.dll ScholayGame_Data/globalgamemanagers ScholayGame_Data/level0 ScholayGame_Data/level1; do
            [[ -s $build/$file ]] || die "Missing Windows player file: $file"
        done
        windows_type=$(file -b "$build/ScholayGame.exe")
        [[ $windows_type == *PE32+* && $windows_type == *x86-64* ]] || die "Unexpected Windows executable: $windows_type"
        rsync -a --exclude='*DoNotShip*' --exclude='*BackUpThisFolder*' "$build/" "$stage/"
        ;;
    mac)
        archive="$output/ScholayGame-$version-macos-universal.zip"
        app="$stage/ScholayGame.app"
        ditto "$build/ScholayGame.app" "$app"
        plist="$app/Contents/Info.plist"
        binary=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleExecutable' "$plist")
        app_version=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleShortVersionString' "$plist")
        [[ $app_version == "$version" ]] || die "macOS bundle version is $app_version (expected $version)."
        [[ -x $app/Contents/MacOS/$binary ]] || die "Missing macOS player executable."
        for file in globalgamemanagers level0 level1; do
            [[ -s $app/Contents/Resources/Data/$file ]] || die "Missing macOS player data: $file"
        done
        lipo "$app/Contents/MacOS/$binary" -verify_arch x86_64 arm64
        lipo "$app/Contents/Frameworks/UnityPlayer.dylib" -verify_arch x86_64 arm64
        if ! codesign --verify --deep --strict "$app" 2>/dev/null; then
            codesign --force --deep --sign - "$app"
        fi
        codesign --verify --deep --strict --verbose=2 "$app"
        ;;
    *) die "Unknown target: $platform" ;;
esac
[[ ! -e $archive ]] || die "Output already exists: $archive"
mkdir -p "$stage/LICENSES"
cp "$repo/LICENSE" "$repo/LICENSE-IP.md" "$repo/ASSETS-LICENSE.md" "$stage/LICENSES/"
cp "$repo/unity/ScholayGame/Assets/_Game/Resources/Fonts/LXGWWenKai-OFL.txt" "$stage/LICENSES/"
if [[ $platform == windows ]]; then
    (cd "$stage" && zip -q -r "$archive" .)
else
    ditto -c -k --sequesterRsrc "$stage" "$archive"
fi
unzip -tq "$archive"
for notice in LICENSE LICENSE-IP.md ASSETS-LICENSE.md; do
    unzip -p "$archive" "LICENSES/$notice" | cmp -s - "$repo/$notice" || die "Packaged $notice differs from source."
done
