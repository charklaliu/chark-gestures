#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
VERSION=${VERSION:-0.4.21}
BUILD=${BUILD:-61}
APP="build/Chark Gestures.app"
# Explicit source-only builds use a separate output and never read publisher credentials.
local_build=${LOCAL_DEVELOPMENT:-0}
if [[ "$local_build" == 1 ]]; then
    [[ "${1:-}" == "--app-only" ]] || { echo "Use --app-only for local builds" >&2; exit 1; }
    APP="build/Local/Chark Gestures.app"
fi
BIN="$APP/Contents/MacOS"
RES="$APP/Contents/Resources"
ZIP="dist/CharkGestures-macOS-$VERSION.zip"
mkdir -p "$BIN" "$RES" build/AppIcon.iconset dist
if [[ "$local_build" == 1 ]]; then
    identity=-
else
    identity=$(openssl x509 -in signing-cert.pem -noout -fingerprint -sha1 | cut -d= -f2 | tr -d :)
    [[ "$identity" =~ ^[A-Fa-f0-9]{40}$ ]] || exit 1
    if [[ -z "${MAC_APP_KEY:-}" ]]; then
        feed=$(plutil -extract UpdateURL raw "$HOME/Applications/Chark Gestures.app/Contents/Info.plist")
        MAC_APP_KEY=${feed##*appKey=}
    fi
    [[ "$MAC_APP_KEY" =~ ^[a-zA-Z0-9_-]{1,64}$ ]] || exit 1
fi
swift Icon.swift
iconutil -c icns build/AppIcon.iconset -o "$RES/AppIcon.icns"
cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<plist version="1.0"><dict>
<key>CFBundleName</key><string>Chark Gestures</string>
<key>CFBundleIdentifier</key><string>cn.charkla.CharkGestures</string>
<key>CFBundleExecutable</key><string>CharkGestures</string>
<key>CFBundleIconFile</key><string>AppIcon</string>
<key>CFBundleShortVersionString</key><string>$VERSION</string>
<key>CFBundleVersion</key><string>$BUILD</string>
<key>LSMinimumSystemVersion</key><string>13.0</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>LSUIElement</key><true/>
<key>NSHumanReadableCopyright</key><string>© chark</string>
<key>SUPublicEDKey</key><string>$(cat public.key)</string>
</dict></plist>
PLIST
if [[ "$local_build" != 1 ]]; then
    : "${MAC_APP_KEY:?Set MAC_APP_KEY to the macOS release key}"
    plutil -insert UpdateURL -string "https://charkla.cn:47444/api/app-updates?appKey=$MAC_APP_KEY" "$APP/Contents/Info.plist"
fi
for arch in arm64 x86_64; do
    swiftc -O -target "$arch-apple-macos13.0" -D HTTP_TRANSLATION_HELPER \
        Sources/Translation.swift Sources/HTTPHelper/main.swift \
        -Xlinker -sectcreate -Xlinker __TEXT -Xlinker __info_plist -Xlinker Sources/HTTPHelper/Info.plist \
        -o "build/translation-$arch"
    swiftc -O -target "$arch-apple-macos13.0" Sources/*.swift -o "build/app-$arch"
done
lipo -create build/translation-arm64 build/translation-x86_64 -output "$BIN/HTTPTranslation"
codesign --force --timestamp=none --identifier cn.charkla.CharkGestures.HTTPTranslation -s "$identity" "$BIN/HTTPTranslation"
lipo -create build/app-arm64 build/app-x86_64 -output "$BIN/CharkGestures"
clang -arch arm64 -arch x86_64 -mmacosx-version-min=13.0 -fobjc-arc -framework AppKit Sources/install_update.m -o "$BIN/Installer"
codesign --force --timestamp=none --identifier cn.charkla.CharkGestures.Installer -s "$identity" "$BIN/Installer"
codesign --force --timestamp=none -s "$identity" "$APP"
if [[ "$local_build" == 1 ]]; then
    codesign --verify --deep --strict --all-architectures "$APP"
    echo "$APP"
    exit 0
fi
codesign --verify --deep --strict --all-architectures -R "=identifier \"cn.charkla.CharkGestures\" and certificate leaf = H\"$identity\"" "$APP"
if [[ "${1:-}" == "--app-only" ]]; then
    echo "$APP"
    exit 0
fi
ditto -c -k --norsrc --keepParent "$APP" "$ZIP"
echo "$ZIP"
base="dist/CharkGestures-macOS-$VERSION"
image=$(mktemp -d "$PWD/build/dmg.XXXXXX")
ditto "$APP" "$image/Chark Gestures.app"
ln -s /Applications "$image/Applications"
hdiutil create -quiet -ov -fs HFS+ -format UDZO -volname "Chark Gestures" -srcfolder "$image" "$base.dmg"
pkgbuild --component "$APP" --install-location /Applications --identifier cn.charkla.CharkGestures --version "$VERSION" "$base.pkg"

./sign-test.sh
