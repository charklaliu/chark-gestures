#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
app="build/Chark Gestures.app"
version=$(plutil -extract CFBundleShortVersionString raw "$app/Contents/Info.plist")
base="dist/CharkGestures-macOS-$version"
signer=${SIGN_UPDATE:-../MacUpdateBlocker/build/sparkle-2.9.6/bin/sign_update}
account=cn.charkla.CharkGestures
if [[ "$("$(dirname "$signer")/generate_keys" --account "$account" -p)" != "$(cat public.key)" ]]; then
    echo "发布密钥与内置公钥不一致，停止发布。" >&2
    exit 1
fi
for file in "$base.zip" "$base.dmg" "$base.pkg"; do
    sig=$("$signer" --account "$account" -p "$file")
    "$signer" --account "$account" --verify "$file" "$sig"
    output="$file.sig"
    printf '%s\n' "$sig" > "$output"
done
./test.sh "$base.zip" "$(cat "$base.zip.sig")"
