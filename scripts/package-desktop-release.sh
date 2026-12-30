#!/bin/bash
# Stage both native players on Mac so that app signatures, file modes and symlinks survive the ZIP.
set -euo pipefail

die() { echo "Desktop packaging: $*" >&2; exit 1; }
[[ $# == 4 ]] || die "Usage: $0 X.Y.Z windows-build mac-build output-directory"
version=$1
windows=$2
app="$3/ScholayGame.app"
output=$4
[[ $version =~ ^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$ ]] || die "Expected X.Y.Z."
windows_zip="ScholayGame-$version-windows-x64.zip"
mac_zip="ScholayGame-$version-macos-universal.zip"
license="$(dirname "$0")/../unity/ScholayGame/Assets/_Game/Resources/Fonts/LXGWWenKai-OFL.txt"
test -s "$license" || die "Missing LXGW WenKai font notice."

# A packed (LZ4HC) player keeps its settings and scenes in one data.unity3d; an unpacked one has them as loose files.
check_data() {
    local platform=$1 data=$2 file
    [[ -s $data/data.unity3d ]] && return
    for file in globalgamemanagers level0 level1; do
        [[ -s $data/$file ]] || die "Missing $platform player data: data.unity3d, or $file of an unpacked build"
    done
}

for file in ScholayGame.exe UnityPlayer.dll; do
    [[ -s $windows/$file ]] || die "Missing Windows player file: $file"
done
check_data Windows "$windows/ScholayGame_Data"
windows_type=$(/usr/bin/file -b "$windows/ScholayGame.exe")
[[ $windows_type == *PE32+* && $windows_type == *x86-64* ]] || die "Unexpected Windows executable: $windows_type"

plist="$app/Contents/Info.plist"
binary=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleExecutable' "$plist")
app_version=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleShortVersionString' "$plist")
[[ $app_version == "$version" ]] || die "macOS bundle version is $app_version (expected $version)."
[[ -x $app/Contents/MacOS/$binary ]] || die "Missing macOS player executable."
check_data macOS "$app/Contents/Resources/Data"
for arch in x86_64 arm64; do   # one at a time: the lipo of Xcode from 2026-12-17 on takes a single arch
    lipo "$app/Contents/MacOS/$binary" -verify_arch "$arch" || die "macOS player lacks $arch."
    lipo "$app/Contents/Frameworks/UnityPlayer.dylib" -verify_arch "$arch" || die "UnityPlayer.dylib lacks $arch."
done

# Take only distributable files. Keep the font license beside the app and exe in both archives.
stage=$(mktemp -d)
trap 'rm -rf -- "$stage"' EXIT
mkdir -p "$stage/mac/LICENSES" "$stage/windows/LICENSES"
rsync -a --exclude='*DoNotShip*' --exclude='*BackUpThisFolder*' "$windows/" "$stage/windows/"
ditto "$app" "$stage/mac/ScholayGame.app"
app="$stage/mac/ScholayGame.app"
# A Linux cross-build can have missing/stale nested signatures. Seal the staged app on macOS.
if ! codesign --verify --deep --strict "$app" 2>/dev/null; then
    codesign --force --deep --sign - "$app"
fi
codesign --verify --deep --strict --verbose=2 "$app"
for platform in windows mac; do
    cp "$license" "$stage/$platform/LICENSES/LXGWWenKai-OFL.txt"
done

mkdir "$output"
ditto -c -k --norsrc "$stage/windows" "$output/$windows_zip"
ditto -c -k --sequesterRsrc "$stage/mac" "$output/$mac_zip"
for archive in "$output/$windows_zip" "$output/$mac_zip"; do
    unzip -tq "$archive"
    unzip -p "$archive" LICENSES/LXGWWenKai-OFL.txt | cmp -s - "$license" || die "Packaged font notice is incomplete."
done
(cd "$output" && shasum -a 256 "$windows_zip" "$mac_zip" > SHA256SUMS)
