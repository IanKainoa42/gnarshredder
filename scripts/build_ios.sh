#!/bin/zsh
set -euo pipefail
setopt local_options null_glob

readonly repo_root=${0:A:h:h}
readonly unity_bin=/Applications/Unity/Hub/Editor/6000.3.22f1/Unity.app/Contents/MacOS/Unity
# `--simulator` exports against the simulator SDK into Game/Builds/iOS-Simulator;
# Unity's Xcode project is single-SDK, so the device export cannot be compiled
# for a simulator destination.
build_method=GnarShredder.WaveLab.Editor.WaveLabBuild.BuildIOS
log_name=build-ios.log
if [[ ${1:-} == --simulator ]]; then
  build_method=GnarShredder.WaveLab.Editor.WaveLabBuild.BuildIOSSimulator
  log_name=build-ios-simulator.log
fi
mkdir -p "$repo_root/TestResults"
readonly manifest_source="$repo_root/Game/Packages/manifest.json"
readonly manifest_backup="$repo_root/.build-temp/manifest.json"
readonly lock_source="$repo_root/Game/Packages/packages-lock.json"
readonly lock_backup="$repo_root/.build-temp/packages-lock.json"
readonly package_cache="$repo_root/Game/Library/PackageCache"
typeset -a staged_packages
mkdir -p "$repo_root/.build-temp"
cp "$manifest_source" "$manifest_backup"
cp "$lock_source" "$lock_backup"
# Unity 6000.3's iOS player TypeDB currently double-registers these editor/test
# package assemblies. They are not runtime dependencies; keep the source files
# intact and omit them only for this export, restoring them in the EXIT trap.
sed -i '' '/"com.unity.test-framework"/d; /"com.unity.visualscripting"/d' "$manifest_source"
rm "$lock_source"
# Keep the editor's test assemblies out of the player TypeDB scan as well.
for package_dir in "$package_cache"/com.unity.test-framework@* "$package_cache"/com.unity.ext.nunit@* "$package_cache"/com.unity.test-framework.performance@*; do
  if [[ -d "$package_dir" ]]; then
    staged_path="$repo_root/.build-temp/${package_dir:t}"
    mv "$package_dir" "$staged_path"
    staged_packages+=("$staged_path|$package_dir")
  fi
done
restore_tests() {
  cp "$manifest_backup" "$manifest_source"
  cp "$lock_backup" "$lock_source"
  for staged in $staged_packages; do
    staged_path=${staged%%|*}
    package_dir=${staged#*|}
    if [[ -d "$staged_path" ]]; then
      # Unity re-resolves packages during the export and recreates the
      # directory; mv into an existing directory nests the copy inside it,
      # and the nested copies produce thousands of GUID conflicts on the
      # next editor start. Replace, never nest.
      [[ -d "$package_dir" ]] && rm -rf "$package_dir"
      mv "$staged_path" "$package_dir"
    fi
  done
}
trap restore_tests EXIT
"$unity_bin" -batchmode -quit -projectPath "$repo_root/Game" \
  -executeMethod "$build_method" \
  -logFile "$repo_root/TestResults/$log_name"
