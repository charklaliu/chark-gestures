#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
work=$(mktemp -d "$PWD/build/installer.XXXXXX")
clang -fobjc-arc -framework AppKit Sources/install_update.m -o "$work/Installer"
cd "$work"
cat > stub.m <<'OBJC'
#import <AppKit/AppKit.h>
int main(void) {
    @autoreleasepool {
        if ([NSBundle.mainBundle.bundleIdentifier hasSuffix:@"bad"]) return 1;
        NSApplication *app = NSApplication.sharedApplication;
        [app setActivationPolicy:NSApplicationActivationPolicyProhibited];
        [NSTimer scheduledTimerWithTimeInterval:1 repeats:NO block:^(NSTimer *timer){[app terminate:nil];}];
        [app run];
    }
}
OBJC
clang -fobjc-arc -framework AppKit stub.m -o stub
make_stub(){
    mkdir -p "$1/Contents/MacOS"
    cp stub "$1/Contents/MacOS/stub"
    echo "<plist version=\"1.0\"><dict><key>CFBundleIdentifier</key><string>cn.charkla.test.$nonce.$2</string><key>CFBundleExecutable</key><string>stub</string><key>CFBundlePackageType</key><string>APPL</string><key>LSUIElement</key><true/></dict></plist>" > "$1/Contents/Info.plist"
    codesign -fs - "$1" 2>/dev/null
}
for kind in good bad; do
    nonce=$(uuidgen)
    old="$PWD/$kind.app"
    next="$PWD/.mac-update-$kind/stub.app"
    make_stub "$old" old
    make_stub "$next" "$kind"
    sleep 0.25 & parent=$!
    result=0
    ./Installer "$parent" "$old" "$next" || result=$?
    if [[ "$kind" == good ]]; then test "$result" = 0; else test "$result" = 1; fi
    expected=old
    if [[ "$kind" == good ]]; then expected=good; fi
    grep -q "$nonce.$expected" "$old/Contents/Info.plist"
    echo "Verified $kind -> $expected"
done
