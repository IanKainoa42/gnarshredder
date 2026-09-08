#!/bin/zsh
# Archive -> patch BuildMachineOSBuild -> export -> upload to TestFlight.
set -euo pipefail

readonly repo_root=${0:A:h:h}
readonly build_num=$(sed -n 's/.*iPhone: \([0-9]*\)/\1/p' "$repo_root/Game/ProjectSettings/ProjectSettings.asset" | head -n 1)
readonly key_id="8APDGY74BZ"
readonly issuer="7642a25e-aca7-402d-8b7d-de18dfef1756"
readonly key_path="$HOME/.appstoreconnect/private_keys/AuthKey_${key_id}.p8"
readonly stable_os_build="25F80"

print "=== Archiving GnarShredder Wave Lab build ${build_num} ==="
mkdir -p "$repo_root/TestResults/export${build_num}"
cp "$repo_root/TestResults/export25/ExportOptions.plist" "$repo_root/TestResults/export${build_num}/ExportOptions.plist"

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
