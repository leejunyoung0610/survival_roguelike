#!/usr/bin/env bash
# Android test APK for the phone test (기획서 현황 탭: 다음 작업 1순위). Run on the computer that has Unity.
#
#   tools/build_android.sh             → unity/Builds/Android/lovesurvival-test-c<content>-<time>.apk (for testers)
#   tools/build_android.sh --dev       → …/lovesurvival-dev-…apk: Development build, keeps 숨김 정보·판정 확률·저장/불러오기
#   tools/build_android.sh --install   → also installs it on the phone connected over USB (USB debugging on)
# Give testers the test APK only: the hidden-perspective peek and reload would spoil the phone-test questions.
#
# Needs: Unity <version in unity/ProjectSettings/ProjectVersion.txt> with Android Build Support (OpenJDK, Android SDK &
# NDK Tools) from Unity Hub, Python 3, and — only the first time, for the generated placeholder art — rsvg-convert
# (macOS: brew install librsvg). Close the project in the Unity editor first: batch mode cannot open a project that is
# already open. Set UNITY_PATH to use an editor outside the Hub's default folder.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
PROJECT="$ROOT/unity"
INSTALL=0
METHOD=TestApk
for arg in "$@"; do
  case "$arg" in
    --install) INSTALL=1 ;;
    --dev) METHOD=DevApk ;;
    *) echo "usage: tools/build_android.sh [--dev] [--install]" >&2; exit 2 ;;
  esac
done

fail() { echo "✗ $*" >&2; exit 1; }

VERSION="$(awk '/^m_EditorVersion:/ {print $2}' "$PROJECT/ProjectSettings/ProjectVersion.txt")"
[[ -n "$VERSION" ]] || fail "unity/ProjectSettings/ProjectVersion.txt has no editor version"

# ---- find the editor
UNITY="${UNITY_PATH:-}"
if [[ -z "$UNITY" ]]; then
  for c in "/Applications/Unity/Hub/Editor/$VERSION/Unity.app/Contents/MacOS/Unity" \
           "$HOME/Applications/Unity/Hub/Editor/$VERSION/Unity.app/Contents/MacOS/Unity" \
           "$HOME/Unity/Hub/Editor/$VERSION/Editor/Unity" \
           "/c/Program Files/Unity/Hub/Editor/$VERSION/Editor/Unity.exe"; do
    [[ -x "$c" ]] && { UNITY="$c"; break; }
  done
fi
[[ -n "$UNITY" && -x "$UNITY" ]] || fail "Unity $VERSION not found. Unity Hub → Installs → Install Editor $VERSION, with modules:
  Android Build Support (+ OpenJDK, + Android SDK & NDK Tools). Or set UNITY_PATH to the Unity executable."

case "$UNITY" in
  */Unity.app/Contents/MacOS/Unity) EDITOR_DIR="$(cd "$(dirname "$UNITY")/../../.." && pwd)" ;;   # …/Editor/<version>
  *) EDITOR_DIR="$(cd "$(dirname "$UNITY")/.." && pwd)" ;;
esac
ANDROID_PLAYER=""
for p in "$EDITOR_DIR/PlaybackEngines/AndroidPlayer" "$EDITOR_DIR/Editor/Data/PlaybackEngines/AndroidPlayer"; do
  [[ -d "$p" ]] && { ANDROID_PLAYER="$p"; break; }
done
[[ -n "$ANDROID_PLAYER" ]] || fail "Unity $VERSION has no Android Build Support. Unity Hub → Installs → $VERSION → Add modules →
  Android Build Support (with OpenJDK and Android SDK & NDK Tools)."
echo "✓ Unity $VERSION with Android support ($UNITY)"

# ---- placeholder art (generated, not in git)
if [[ ! -f "$PROJECT/Assets/Resources/Art/sprites.json" ]]; then
  command -v rsvg-convert >/dev/null || fail "placeholder art needs rsvg-convert once (macOS: brew install librsvg), then run this again"
  echo "… generating placeholder art (first build only)"
  ( cd "$ROOT" && python3 tools/art/build_art.py ) || fail "tools/art/build_art.py failed (pip install -r tools/requirements.txt?)"
fi
echo "✓ placeholder art"
# Private art (git-ignored): her illustrations and place backgrounds. A part is imported again only when a file in its
# folder is newer than the manifest, because her import aligns 70 images and takes minutes.
MANIFEST="$PROJECT/Assets/Resources/ArtPrivate/sprites.json"
import_part() {   # $1 = her | bg
  local dir="$ROOT/art_private/$1"
  if [[ ! -d "$dir" ]]; then
    echo "· art_private/$1 not found — the build uses placeholder art for it"
  elif [[ -f "$MANIFEST" && -z "$(find "$dir" -name '*.png' -newer "$MANIFEST" -print -quit)" ]]; then
    echo "✓ art_private/$1 (already imported)"
  else
    echo "… importing art_private/$1 (needs numpy, scipy, pillow)"
    ( cd "$ROOT" && python3 tools/art/import_private.py --only "$1" ) \
      || fail "tools/art/import_private.py --only $1 failed (pip install -r tools/requirements.txt?)"
  fi
}
import_part her
import_part bg

# ---- build
mkdir -p "$PROJECT/Builds/Android"
LOG="$PROJECT/Builds/Android/build.log"
echo "… building (IL2CPP; the first build takes several minutes). Log: $LOG"
if ! "$UNITY" -batchmode -quit -projectPath "$PROJECT" -buildTarget Android \
     -executeMethod "LoveSurvival.EditorTools.BuildAndroid.$METHOD" -logFile "$LOG"; then
  grep -E "error|Error|\[BuildAndroid\]" "$LOG" | tail -30 >&2 || true
  fail "build failed — full log: $LOG"
fi
APK="$(ls -t "$PROJECT/Builds/Android/"*.apk 2>/dev/null | head -1)"
[[ -n "$APK" ]] || fail "Unity reported success but no APK is in unity/Builds/Android — see $LOG"
echo "✓ $APK ($(du -h "$APK" | cut -f1))"

# ---- install
if [[ $INSTALL -eq 1 ]]; then
  ADB="$(command -v adb || true)"
  [[ -n "$ADB" ]] || ADB="$ANDROID_PLAYER/SDK/platform-tools/adb"
  [[ -x "$ADB" ]] || fail "adb not found (Unity's Android SDK or Android platform-tools)"
  [[ "$("$ADB" devices | awk 'NR>1 && $2=="device"' | wc -l)" -ge 1 ]] || fail "no phone in 'adb devices' — connect USB, allow USB debugging on the phone"
  "$ADB" install -r "$APK"
  echo "✓ installed on the phone"
else
  echo "  Install: copy the APK to the phone and open it (allow installs from this source), or run with --install"
fi
