#!/bin/zsh
set -euo pipefail

readonly unity_bin=/Applications/Unity/Hub/Editor/6000.3.22f1/Unity.app/Contents/MacOS/Unity
readonly mode=${1:-editmode}
readonly repo_root=${0:A:h:h}

if [[ "$mode" != "editmode" && "$mode" != "playmode" ]]; then
  print -u2 "usage: $0 [editmode|playmode]"
  exit 64
fi

if [[ ! -x "$unity_bin" ]]; then
  print -u2 "Unity 6000.3.22f1 is not installed at $unity_bin"
  exit 69
fi

mkdir -p "$repo_root/TestResults"

"$unity_bin" -batchmode \
  -projectPath "$repo_root/Game" \
  -runTests \
  -testPlatform "$mode" \
  -testResults "$repo_root/TestResults/${mode}.xml" \
  -logFile "$repo_root/TestResults/${mode}.log"
