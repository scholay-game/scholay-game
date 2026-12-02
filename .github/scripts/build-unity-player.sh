#!/usr/bin/env bash
# Run in the pinned Linux GameCI image. Keep authentication diagnostics outside the workspace.
set -uo pipefail
PROJECT="$PWD/unity/ScholayGame"
LOGS="$PWD/ci-logs"
mkdir -p "$LOGS" || exit 1
log() { echo "::group::$1"; }
endlog() { echo "::endgroup::"; }

# ---------------------------------------------------------------- license
SERIAL_ACTIVATED=0
PERSONAL_ACTIVATED=0
CLIENT=/opt/unity/Editor/Data/Resources/Licensing/Client/Unity.Licensing.Client
LICENSE_TMP=

activate_personal() {
  local code attempt
  [[ -x "$CLIENT" ]] || { echo "::error::Unity Licensing Client is missing from the editor image."; exit 2; }
  LICENSE_TMP=$(mktemp -d /tmp/unity-ci-license.XXXXXX) || exit 2
  # Keep the client's raw responses outside both the workspace and Actions output.
  # It accepts credentials as arguments, so the build need not inherit them.
  export -n UNITY_EMAIL UNITY_PASSWORD
  for attempt in 1 2 3; do
    echo "Requesting a Unity Personal seat (attempt $attempt)."
    timeout -k 10s 120s "$CLIENT" --activate-all --include-personal \
      --username "$UNITY_EMAIL" --password "$UNITY_PASSWORD" > "$LICENSE_TMP/client.log" 2>&1
    code=$?
    if grep -qiE 'No seats? available|No available seats?|No license activation found for this computer' "$LICENSE_TMP/client.log"; then
      echo "::error::Unity did not assign a seat. Check available seats on the CI account."; exit 2
    fi
    if [[ $code -eq 0 ]]; then PERSONAL_ACTIVATED=1; return 0; fi
    if grep -qiE 'two.?factor|verification code|unauthorized|invalid (username|password|credentials)' "$LICENSE_TMP/client.log"; then
      echo "::error::Unity rejected the credentials or requested interactive verification."; exit 2
    fi
    if [[ $attempt -lt 3 ]] && grep -qF 'TimeoutPolicy did not complete' "$LICENSE_TMP/client.log"; then
      sleep 20
      continue
    fi
    echo "::error::Unity Personal activation failed (client exit $code)."; exit 2
  done
}

activate() {
  if [[ -n "${UNITY_SERIAL:-}" ]]; then
    if [[ -z "${UNITY_EMAIL:-}" || -z "${UNITY_PASSWORD:-}" ]]; then
      echo "::error::UNITY_SERIAL is set but UNITY_EMAIL or UNITY_PASSWORD is missing."; exit 2
    fi
    mkdir -p /tmp/blank/Assets
    for attempt in 1 2 3; do
      log "Activate Unity with serial (attempt $attempt)"
      unity-editor -logFile /dev/null -quit -projectPath /tmp/blank \
        -serial "$UNITY_SERIAL" -username "$UNITY_EMAIL" -password "$UNITY_PASSWORD" >/dev/null 2>&1
      code=$?
      endlog
      if [[ $code -eq 0 ]]; then SERIAL_ACTIVATED=1; return; fi
      sleep 20
    done
    echo "::error::Unity serial activation failed."; exit 2
  elif [[ -n "${UNITY_LICENSE:-}" ]]; then
    # Restore a supplied license file.
    local dir="$HOME/.local/share/unity3d/Unity"
    mkdir -p "$dir" && printf '%s' "$UNITY_LICENSE" | tr -d '\r' > "$dir/Unity_lic.ulf" \
      || { echo "::error::Could not write the license file to $dir."; exit 2; }
    echo "Wrote the UNITY_LICENSE file."
  elif [[ -n "${UNITY_EMAIL:-}" && -n "${UNITY_PASSWORD:-}" ]]; then
    activate_personal
  else
    echo "::error::Set UNITY_EMAIL and UNITY_PASSWORD for Personal, add UNITY_SERIAL for Pro, or provide UNITY_LICENSE."
    exit 2
  fi
}

return_personal() {
  local code attempt
  local confirmed='Successfully returned (ULF license|the entitlement license)|License has been returned'
  # activate-all claims an online seat on this container. Return it on that same
  # machine before trying the file-based and older editor return paths.
  for attempt in 1 2; do
    timeout -k 10s 120s "$CLIENT" --deactivate-all --username "$UNITY_EMAIL" --password "$UNITY_PASSWORD" \
      > "$LICENSE_TMP/client.log" 2>&1
    code=$?
    if [[ $code -eq 0 ]] && grep -qiE 'Deactivation processed successfully|\[2[0-9]{2}\][[:space:]]+REVOKE_SEAT' "$LICENSE_TMP/client.log"; then
      echo 'Unity confirmed online seat deactivation.'; return 0
    fi
    if [[ $attempt -eq 1 ]] && { [[ $code -eq 124 ]] || grep -qF 'TimeoutPolicy did not complete' "$LICENSE_TMP/client.log"; }; then
      sleep 5; continue
    fi
    echo "Online seat deactivation was not confirmed (client exit $code). Checking the license file."
    break
  done
  timeout -k 10s 120s "$CLIENT" --return-ulf > "$LICENSE_TMP/client.log" 2>&1
  code=$?
  if grep -qiE "$confirmed" "$LICENSE_TMP/client.log"; then return 0; fi
  # Some Unity 6 seats are entitlement-based and can only be returned by the editor.
  if grep -qiF 'Ulf license file not found' "$LICENSE_TMP/client.log"; then
    mkdir -p "$LICENSE_TMP/project/Assets" || return 1
    timeout -k 10s 120s unity-editor -quit -returnlicense \
      -projectPath "$LICENSE_TMP/project" -username "$UNITY_EMAIL" -password "$UNITY_PASSWORD" \
      -logFile "$LICENSE_TMP/editor.log" > "$LICENSE_TMP/wrapper.log" 2>&1
    code=$?
    if [[ -f "$LICENSE_TMP/editor.log" ]] && grep -qiE "$confirmed" "$LICENSE_TMP/editor.log"; then return 0; fi
    echo "Entitlement return editor exit: $code."
  fi
  # A successful entitlement return can be followed by a failing, redundant ULF return.
  grep -qiE "$confirmed" "$LICENSE_TMP/client.log" || [[ $code -eq 0 ]]
}

return_license() {
  local status=$?
  if [[ $SERIAL_ACTIVATED -eq 1 ]]; then
    log "Return Unity license"
    unity-editor -logFile /dev/null -quit -returnlicense \
      -username "$UNITY_EMAIL" -password "$UNITY_PASSWORD" >/dev/null 2>&1 || true
    endlog
  elif [[ $PERSONAL_ACTIVATED -eq 1 ]] || { [[ -n "$LICENSE_TMP" ]] && grep -qsF '[200] ASSIGN_SEAT' "$LICENSE_TMP/client.log"; }; then
    echo "Returning the Unity Personal seat."
    if ! return_personal; then
      echo "::error::Unity could not confirm the Personal seat return. Check the CI account for a held seat."
      [[ $status -ne 0 ]] || status=2
    fi
  fi
  [[ -z "$LICENSE_TMP" ]] || rm -rf -- "$LICENSE_TMP"
  exit "$status"
}
trap return_license EXIT

# Bash defers traps during foreground commands. Waiting on a background timeout
# lets a cancelled GitHub job stop the editor and start returning its seat immediately.
editor_job=
run_editor() {
  timeout -k 3s "$@" &
  editor_job=$!
  local status=0
  wait "$editor_job" || status=$?
  editor_job=
  return "$status"
}
cancel() {
  if [[ -n "$editor_job" ]]; then
    kill -TERM "$editor_job" 2>/dev/null || true
    wait "$editor_job" 2>/dev/null || true
  fi
  exit "$1"
}
trap 'cancel 130' INT
trap 'cancel 143' TERM

activate
export -n UNITY_EMAIL UNITY_PASSWORD UNITY_LICENSE UNITY_SERIAL
case ${1:-} in
  mac) method=MacRelease; target=OSXUniversal ;;
  windows) method=WindowsRelease; target=Win64 ;;
  *) echo "::error::Expected mac or windows release target."; exit 2 ;;
esac
[[ -n ${SCHOLAY_BUILD_VERSION:-} ]] || { echo "::error::Release version is required."; exit 2; }
export SCHOLAY_BUILD_OUTPUT="$PWD/builds/raw/$1"
run_editor 5700 unity-editor -quit -projectPath "$PROJECT" -buildTarget "$target" \
  -executeMethod "ScholayGame.EditorTools.BuildGame.$method" -logFile "$LOGS/release.log"
exit $?
