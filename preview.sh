#!/bin/bash
set -eu
cd "$(dirname "$0")"
mkdir -p build/preview
sed '/^let lockPath =/,$d' Sources/main.swift >build/preview/main.swift
cat >> build/preview/main.swift <<'SWIFT'
let app=NSApplication.shared
app.applicationIconImage=NSImage(contentsOfFile:"build/Chark Gestures.app/Contents/Resources/AppIcon.icns")!
let engine=Engine(previewOnly: true)
engine.active=true

let tab = Int(CommandLine.arguments[1])!
let root = SettingsView(engine: engine, adding: tab==5, page: SettingsView.Page.allCases[tab==5 ? 1:tab])
let win=NSWindow(contentViewController:NSHostingController(rootView:root))
win.setFrameOrigin(NSPoint(x:-4000,y:-4000))
win.orderFrontRegardless()
DispatchQueue.main.asyncAfter(deadline:.now()+0.35){
 let view=win.contentView!
 let img=view.bitmapImageRepForCachingDisplay(in:view.bounds)!
 view.cacheDisplay(in:view.bounds,to:img)
 try! img.representation(using:.png,properties:[:])!.write(to:URL(fileURLWithPath:"build/preview/mac-\(tab).png"))
 exit(0)
}
app.run()
SWIFT
swiftc -target "$(uname -m)-apple-macos13.0" Sources/{Core,Translation,TranslationUI,Extras,Engine,Input,PageDrag,Update,Package}.swift build/preview/main.swift -o build/preview/render
for i in 0 1 2 3 4 5; do build/preview/render "$i"; done
cp build/preview/mac-0.png build/preview.png
sips -Z 730 build/preview.png --out build/preview-small.png >/dev/null
