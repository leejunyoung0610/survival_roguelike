#!/usr/bin/env bash
# Runs every check that does not need the Unity editor. Exit code ≠ 0 on the first failure.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

# Placeholder art is not in git: generate it once (needs rsvg-convert and the fonts in unity/Assets/Resources/Fonts).
if [ ! -f unity/Assets/Resources/Art/sprites.json ]; then
  echo "== placeholder art (tools/art/build_art.py)"
  python3 tools/art/build_art.py | tail -1
fi

echo "== data validator (+ art coverage, font coverage)"
python3 tools/validate.py

echo "== content sheet: game JSON matches content/sheets, converter round trip"
python3 tools/content/sheets.py verify content/sheets
python3 tools/content/sheets.py roundtrip | grep -E "✓|✗"

echo "== content version (content.json up to date)"
python3 tools/content/pack.py manifest --check

echo "== core: netstandard2.1 + C# 9 (Unity-compatible)"
dotnet build sim/CoreCheck -nologo -v q | grep -E "Warn|Error\(s\)"

echo "== unity glue type-check (editor / iOS / Android / 2023+)"
for d in "" UNITY_IOS UNITY_ANDROID UNITY_2023_1_OR_NEWER; do
  printf "  %-22s" "${d:-editor}"
  dotnet build sim/UnityCheck -nologo -v q -p:ExtraDefines="$d" | grep -E "Error\(s\)"
done

echo "== selftest"
dotnet run --project sim -- --selftest | tail -10

echo "== art import: alignment of separately generated expressions (synthetic figure with known drift)"
python3 tools/art/import_private.py --selftest | tail -1

echo "== analytics: synthetic players → metrics script recovers the ground truth"
TMP="$(mktemp -d)"
dotnet run --project sim -- --analytics "$TMP/events.jsonl" --users 300 --days 21 | tail -1
python3 tools/analytics/metrics.py "$TMP/events.jsonl" --truth "$TMP/events.truth.json" | tail -1
rm -rf "$TMP"

echo "== perspective cards (기획서 0-3): flips, turn rates, hidden-perspective leaks (fail), per-profile dominance (warn)"
dotnet run --project sim -- --modes --runs 1000 | grep -E "뒤집힘 판당|반전율 ≥|늘 맞춤|누출|peek|warnings|WARNINGS"

echo "== balance (2000 runs per policy)"
dotnet run --project sim -- --runs 2000 --json sim/out_report.json | grep -E "policy:|dating_|maybe_later|friend_zone|ghosted|broke|burnout|warnings"
