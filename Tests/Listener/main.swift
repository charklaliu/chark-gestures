import Cocoa

let app = NSApplication.shared
let engine = Engine(previewOnly: true)
engine.enabled = false
engine.start()
guard let tap = engine.tap, engine.active else {
  print("需要辅助功能权限")
  exit(2)
}
guard NSEvent.pressedMouseButtons == 0 else {
  print("请松开鼠标按键后再测试")
  exit(3)
}
for _ in 0..<20 { engine.checkListener() }
precondition(engine.health.recoveries == 0)
CGEvent.tapEnable(tap: tap, enable: false)
engine.checkListener()
precondition(engine.health.recoveries == 1 && CGEvent.tapIsEnabled(tap: tap))
CFMachPortInvalidate(tap)
engine.checkListener()
precondition(
  engine.health.recoveries == 2 && engine.active && CGEvent.tapIsEnabled(tap: engine.tap!))
engine.enabled = true
let moved = CGEvent(
  mouseEventSource: nil, mouseType: .leftMouseDragged, mouseCursorPosition: .zero,
  mouseButton: .left)!
let t = Date()
for _ in 0..<10000 { precondition(!engine.handle(.leftMouseDragged, moved)) }
print("idle no-capture 10k ms", Date().timeIntervalSince(t) * 1000, engine.listenerSummary)
precondition(engine.health.probes == 0)
let original = engine.remoteInput
engine.remoteInput = !original
precondition(engine.active && CGEvent.tapIsEnabled(tap: engine.tap!))
precondition(!engine.handle(.mouseMoved, moved))
let secondPort = engine.tap!
engine.remoteInput = original
precondition(!CFMachPortIsValid(secondPort))
precondition(engine.active && CGEvent.tapIsEnabled(tap: engine.tap!))
print("Remote toggle replaced the tap and ignored idle motion")
CFMachPortInvalidate(engine.tap!)
