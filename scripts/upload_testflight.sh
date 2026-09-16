#!/bin/zsh
# Archive -> patch BuildMachineOSBuild -> export -> upload to TestFlight.
set -euo pipefail

readonly repo_root=${0:A:h:h}
readonly build_num=$(/usr/libexec/PlistBuddy -c "Print :CFBundleVersion" "$repo_root/Game/Builds/iOS/Info.plist")
# CFBundleVersion in the Unity export is rewritten mid-archive; a stale or
# non-numeric read once named every artifact after the bundle id (build 26,
# 2026-09-08). Fail loudly rather than shipping into a garbage directory.
if [[ ! "$build_num" =~ ^[0-9]+$ ]]; then
  print -u2 "upload_testflight: build number is not numeric: '$build_num'"
  exit 1
fi

readonly key_id="8APDGY74BZ"
readonly issuer="7642a25e-aca7-402d-8b7d-de18dfef1756"
readonly key_path="$HOME/.appstoreconnect/private_keys/AuthKey_${key_id}.p8"
readonly stable_os_build="25F80"

print "=== Archiving GnarShredder Wave Lab build ${build_num} ==="
mkdir -p "$repo_root/TestResults/export${build_num}"
if [[ -f "$repo_root/TestResults/export25/ExportOptions.plist" ]]; then
  cp "$repo_root/TestResults/export25/ExportOptions.plist" "$repo_root/TestResults/export${build_num}/ExportOptions.plist"
else
  cp "$repo_root/TestResults/ExportOptions_AppStore.plist" "$repo_root/TestResults/export${build_num}/ExportOptions.plist"
fi

xcodebuild archive \
  -project "$repo_root/Game/Builds/iOS/Unity-iPhone.xcodeproj" \
  -scheme Unity-iPhone \
  -destination 'generic/platform=iOS' \
  -archivePath "$repo_root/TestResults/GnarShredder${build_num}.xcarchive" \
  -allowProvisioningUpdates \
  -authenticationKeyPath "$key_path" \
  -authenticationKeyID "$key_id" \
  -authenticationKeyIssuerID "$issuer"

readonly plist="$repo_root/TestResults/GnarShredder${build_num}.xcarchive/Products/Applications/GnarShredderWaveLab.app/Info.plist"
/usr/libexec/PlistBuddy -c "Set :BuildMachineOSBuild $stable_os_build" "$plist"

print "=== Exporting IPA ==="
PATH=/usr/bin:$PATH xcodebuild -exportArchive \
  -archivePath "$repo_root/TestResults/GnarShredder${build_num}.xcarchive" \
  -exportPath "$repo_root/TestResults/export${build_num}" \
  -exportOptionsPlist "$repo_root/TestResults/export${build_num}/ExportOptions.plist" \
  -allowProvisioningUpdates \
  -authenticationKeyPath "$key_path" \
  -authenticationKeyID "$key_id" \
  -authenticationKeyIssuerID "$issuer"

print "=== Uploading build ${build_num} to TestFlight ==="
xcrun altool --upload-app --type ios \
  -f "$repo_root/TestResults/export${build_num}/GnarShredderWaveLab.ipa" \
  --apiKey "$key_id" --apiIssuer "$issuer" 2>&1 | tee "$repo_root/TestResults/upload${build_num}.log"

print "=== Upload of build ${build_num} succeeded ==="
