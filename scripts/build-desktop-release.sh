#!/bin/bash
set -euo pipefail

die() { echo "Desktop release: $*" >&2; exit 1; }

version_pattern='^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$'
[[ $# -eq 1 && $1 =~ $version_pattern ]] || die "Usage: $0 X.Y.Z"
version=$1
[[ $(uname -s) == Darwin ]] || die "Run on macOS with the Unity Mac and Windows Mono build modules."
cd "$(dirname "$0")/.."
repo=$(pwd -P)
project="$repo/unity/ScholayGame"
unity_version=$(awk '$1 == "m_EditorVersion:" {print $2}' "$project/ProjectSettings/ProjectVersion.txt")
[[ -n $unity_version ]] || die "Missing m_EditorVersion."
editor=${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/$unity_version/Unity.app/Contents/MacOS/Unity}
sha=$(git rev-parse --verify HEAD)
id="$version-${sha:0:12}"
root="$repo/builds/desktop-release"
release="$root/$id"
windows_zip="ScholayGame-$version-windows-x64.zip"
mac_zip="ScholayGame-$version-macos-universal.zip"

dirty=$(git status --porcelain -- unity/ScholayGame scripts/build-desktop-release.sh scripts/package-desktop-release.sh)
[[ -z $dirty ]] || die "Commit Unity project and build script changes before building $sha."
if [[ -e $release ]]; then
    # A previous successful run may be reused only for this exact revision and both archives.
    [[ -s $release/$windows_zip && -s $release/$mac_zip ]] &&
        grep -Fxq "commit=$sha" "$release/build-info.txt" &&
        grep -Fxq "version=$version" "$release/build-info.txt" &&
        (cd "$release" && shasum -a 256 "$windows_zip" "$mac_zip" | cmp -s SHA256SUMS -) ||
        die "Existing output failed verification: $release"
    echo "$release"
    exit 0
fi

[[ -x $editor ]] || die "Unity $unity_version executable not found at $editor"
installed_version=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleShortVersionString' "$(dirname "$editor")/../Info.plist")
[[ ${installed_version#Unity version } == "$unity_version" ]] || die "Expected Unity $unity_version, found $installed_version."
unhydrated=$(git lfs ls-files --include='unity/ScholayGame/**' | awk '$2 == "-" {n++} END {print n+0}')
[[ $unhydrated == 0 ]] || die "$unhydrated Unity project files are Git LFS pointers; hydrate with git lfs pull --include='unity/ScholayGame/**'."

mkdir -p "$root/logs"
logs=$(mktemp -d "$root/logs/$id.XXXXXX")
stage=$(mktemp -d "$root/.build-$id.XXXXXX")
trap 'rm -rf -- "$stage"' EXIT
trap 'exit 129' HUP
trap 'exit 130' INT
trap 'exit 143' TERM
echo "Unity build logs: $logs"
build_player() {
    local method=$1 target=$2 output=$3 log="$logs/$1.log"
    echo "Running BuildGame.$method"
    if ! SCHOLAY_BUILD_VERSION="$version" SCHOLAY_BUILD_OUTPUT="$output" \
        "$editor" -batchmode -nographics -quit -projectPath "$project" -buildTarget "$target" \
        -executeMethod "ScholayGame.EditorTools.BuildGame.$method" -logFile "$log"; then
        if [[ -f $log ]]; then tail -n 80 "$log" >&2; fi
        die "$method failed; see $log"
    fi
}

build_player WindowsRelease Win64 "$stage/windows"
build_player MacRelease OSXUniversal "$stage/mac"
bash scripts/package-desktop-release.sh "$version" "$stage/windows" "$stage/mac" "$stage/packages"
printf '%s\n' "version=$version" "commit=$sha" "unity=$unity_version" > "$stage/packages/build-info.txt"
# The final path appears only after both archives pass. Avoid mv nesting into a racing destination.
python3 - "$stage/packages" "$release" <<'PY'
import os
import sys

os.rename(sys.argv[1], sys.argv[2])
PY
echo "$release"
