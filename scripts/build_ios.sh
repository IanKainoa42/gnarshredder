#!/bin/zsh
set -euo pipefail

readonly repo_root=${0:A:h:h}
readonly unity_bin=/Applications/Unity/Hub/Editor/6000.3.22f1/Unity.app/Contents/MacOS/Unity
mkdir -p "$repo_root/TestResults"
"$unity_bin" -batchmode -quit -projectPath "$repo_root/Game" \
  -executeMethod GnarShredder.WaveLab.Editor.WaveLabBuild.BuildIOS \
  -logFile "$repo_root/TestResults/build-ios.log"
