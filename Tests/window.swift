import Cocoa

// Restrict synthetic shortcuts to a process started from our test bundle.
let bundle = URL(fileURLWithPath: CommandLine.arguments[1])
let executable = bundle.appendingPathComponent("Contents/MacOS/CharkGestures")
func launch() throws -> Process {
  let process = Process()
  process.executableURL = executable
  try process.run()
  return process
}
let process = try launch()
let pid = process.processIdentifier
let ax = AXUIElementCreateApplication(pid)
func windows() -> Int {
  var value: CFTypeRef?
  AXUIElementCopyAttributeValue(ax, "AXWindows" as CFString, &value)
  return (value as? NSArray)?.count ?? -1
}
func waitFor(_ title: String, _ condition: () -> Bool) {
  let limit = Date().addingTimeInterval(5)
  while !condition() && Date() < limit {
    RunLoop.current.run(until: Date().addingTimeInterval(0.1))
  }
  guard condition() else {
    print(
      "Failed", title,
      NSRunningApplication(processIdentifier: pid)?.activationPolicy.rawValue as Any, windows(),
      process.isRunning)
    if process.isRunning { process.terminate() }
    exit(1)
  }
  print("Passed", title)
}
func key(_ code: CGKeyCode) {
  for down in [true, false] {
    let e = CGEvent(keyboardEventSource: nil, virtualKey: code, keyDown: down)!
    e.flags = .maskCommand
    e.postToPid(pid)
  }
}
func foreground() -> Bool {
  NSRunningApplication(processIdentifier: pid)?.activationPolicy == .regular && windows() > 0
}
waitFor("settings and Dock", foreground)
Thread.sleep(forTimeInterval: 0.45)
key(13)
waitFor("Cmd-W hides Dock and keeps process alive") {
  process.isRunning && NSRunningApplication(processIdentifier: pid)?.activationPolicy == .accessory
    && windows() == 0
}
let other = try launch()
waitFor("duplicate exits and reopens settings") { !other.isRunning && foreground() }
Thread.sleep(forTimeInterval: 0.45)
key(12)
waitFor("Cmd-Q exits") { !process.isRunning }
