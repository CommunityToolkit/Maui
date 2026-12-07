#!/usr/bin/env bash
# Usage: check-material3-device-test-app.sh
# Run after an eng/devices buildOnly with /p:CtmDeviceTestsMaterial3=true. The build already fails when the app would not build with
# UseMaterial3; this checks the outputs too, so an app without MAUI's IsMaterial3Enabled switch cannot pass the tests as a Material 3 one.
set -euo pipefail

app="$(cd "$(dirname "$0")/../.." && pwd)/src/CommunityToolkit.Maui.DeviceTests"

fail() {
    echo "::error::$1"
    exit 1
}

markers=$(find "$app/obj" -name ctm-device-tests-material3.txt -exec grep -lx -- true {} + 2>/dev/null || true)
[ -n "$markers" ] || fail "No ctm-device-tests-material3.txt with 'true' under $app/obj: the build did not use /p:CtmDeviceTestsMaterial3=true."
echo "$markers"

configs=$(find "$app/bin" "$app/obj" -path '*-android*' -name 'CommunityToolkit.Maui.DeviceTests.runtimeconfig.json' 2>/dev/null || true)
[ -n "$configs" ] || fail "No Android CommunityToolkit.Maui.DeviceTests.runtimeconfig.json under $app: cannot check the Material 3 switch."
while IFS= read -r config; do
    grep -Eq '"Microsoft.Maui.RuntimeFeature.IsMaterial3Enabled": *true' "$config" || fail "$config does not turn Material 3 on."
    echo "$config: Material 3 on"
done <<< "$configs"
