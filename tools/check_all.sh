#!/usr/bin/env bash
# Runs every check that does not need the Unity editor. Exit code ≠ 0 on the first failure.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

echo "== data validator"
python3 tools/validate.py

echo "== core: netstandard2.1 + C# 9 (Unity-compatible)"
dotnet build sim/CoreCheck -nologo -v q | grep -E "Warn|Error\(s\)"

echo "== unity glue type-check (editor / iOS / Android / 2023+)"
for d in "" UNITY_IOS UNITY_ANDROID UNITY_2023_1_OR_NEWER; do
  printf "  %-22s" "${d:-editor}"
  dotnet build sim/UnityCheck -nologo -v q -p:ExtraDefines="$d" | grep -E "Error\(s\)"
done

echo "== selftest"
dotnet run --project sim -- --selftest | tail -8

echo "== balance (2000 runs per policy)"
dotnet run --project sim -- --runs 2000 --json sim/out_report.json | grep -E "policy:|dating_|maybe_later|friend_zone|ghosted|broke|burnout|warnings"
