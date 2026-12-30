import Cocoa

// Accept only an actual web-page drag. Mouse clicks and normal selection
// continue to belong to the browser, including Command-click on links.
final class PageDropView: NSView {
  var accept: ((NSPasteboard) -> Bool)?
  var dropped: (() -> Void)?
  var ended: (() -> Void)?
  override func draggingEnded(_ sender: NSDraggingInfo) { ended?() }
  var point = CGPoint.zero
  var label = ""
  override var isFlipped: Bool { true }
  override func draggingEntered(_ sender: NSDraggingInfo) -> NSDragOperation {
    accept?(sender.draggingPasteboard) == true ? .copy : []
  }
  override func draggingUpdated(_ sender: NSDraggingInfo) -> NSDragOperation {
    draggingEntered(sender)
  }
  override func prepareForDragOperation(_ sender: NSDraggingInfo) -> Bool {
    accept?(sender.draggingPasteboard) == true
  }
  override func performDragOperation(_ sender: NSDraggingInfo) -> Bool {
    guard accept?(sender.draggingPasteboard) == true else { return false }
    dropped?()
    return true
  }
  override func draw(_ dirtyRect: NSRect) {
    let caption = NSAttributedString(
      string: label,
      attributes: [
        .font: NSFont.systemFont(ofSize: 16, weight: .semibold), .foregroundColor: NSColor.white,
      ])
    let size = caption.size()
    let width = size.width + 36
    let box = CGRect(
      x: max(4, min(bounds.width - width - 4, point.x + 16)),
      y: point.y > 70 ? point.y - 62 : point.y + 22, width: width, height: 42)
    NSColor(srgbRed: 0.035, green: 0.14, blue: 0.285, alpha: 0.93).setFill()
    NSBezierPath(roundedRect: box, xRadius: 13, yRadius: 13).fill()
    caption.draw(at: CGPoint(x: box.minX + 18, y: box.midY - size.height / 2))
  }
}

final class PageDrags {
  struct Capture {
    let pid: pid_t
    let gesture: PageDrag
    let revision: Int
    var bounds: CGRect?
    var lastDraw: CGEventTimestamp = 0
    var selection: String?
    var nativeRevision: Int?
    var url: String?
    var text: String?
  }
  var capture: Capture?
  var pending: Destination?
  let board = NSPasteboard(name: .drag)
  let view = PageDropView()
  lazy var panel: NSPanel = {
    let panel = NSPanel(
      contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered,
      defer: true)
    panel.isOpaque = false
    panel.backgroundColor = NSColor.white.withAlphaComponent(0.01)
    panel.ignoresMouseEvents = false
    panel.hasShadow = false
    panel.level = .popUpMenu
    panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]
    panel.animationBehavior = .none
    panel.hidesOnDeactivate = false
    panel.contentView = view
    view.registerForDraggedTypes([.URL, .string])
    view.ended = { [weak self] in
      if self?.capture?.selection == nil { self?.cancel() }
    }
    view.accept = { [weak self] pb in
      guard let self, let c = self.capture, self.pending != nil, pb.changeCount == c.nativeRevision,
        pb.name == self.board.name,
        NSWorkspace.shared.frontmostApplication?.processIdentifier == c.pid
      else { return false }
      return true
    }
    view.dropped = { [weak self] in
      guard let self, let c = self.capture, let action = self.pending else { return }
      self.cancel()
      DispatchQueue.main.asyncAfter(deadline: .now() + 0.065) {
        openInNewTab(action, c.pid, fromDrag: true)
      }
    }
    return panel
  }()
  func cancel() {
    if pending != nil { panel.orderOut(nil) }
    capture = nil
    pending = nil
  }
  func begin(_ event: CGEvent, pid: pid_t) {
    let point = event.location
    let selected = selectedWebText(pid, at: point, dragging: true)
    capture = Capture(
      pid: pid,
      gesture: PageDrag(start: point, command: selected != nil || event.flags.contains(.maskCommand)),
      revision: board.changeCount, selection: selected)
  }
  func handle(_ type: CGEventType, _ event: CGEvent) {
    let prefs = UserDefaults.standard
    let point = event.location
    guard var c = capture else { return }
    if type == .leftMouseUp {
      if c.selection != nil {
        defer { cancel() }
        guard pending != nil, let r = c.bounds, r.contains(point), point.y > r.minY + 64,
          let result = c.gesture.destination(
            at: point, threshold: prefs.double(forKey: "distance"), url: nil, text: c.selection)
        else { return }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.055) {
          openInNewTab(result, c.pid, fromDrag: true)
        }
        return
      }
      if pending == nil {
        cancel()
        return
      }
      DispatchQueue.main.asyncAfter(deadline: .now() + 0.18) { [weak self] in
        if self?.capture?.revision == c.revision { self?.cancel() }
      }
      return
    }
    guard NSWorkspace.shared.frontmostApplication?.processIdentifier == c.pid else {
      cancel()
      return
    }
    let threshold = prefs.double(forKey: "distance")
    if c.selection == nil {
      let change = board.changeCount
      guard change != c.revision else { return }
      if c.nativeRevision == nil {
        guard
          board.types?.contains(
            NSPasteboard.PasteboardType("org.chromium.chromium-renderer-initiated-drag")) == true,
          board.availableType(from: [.fileURL, .tiff, .png]) == nil
        else { return }
        c.url = board.string(forType: .URL)
        c.text = c.gesture.command ? board.string(forType: .string) : nil
        guard c.url != nil || c.text != nil else {
          cancel()
          return
        }
        c.nativeRevision = change
        capture = c
      }
      guard change == c.nativeRevision else {
        cancel()
        return
      }
    }
    if c.bounds == nil {
      let a = AXUIElementCreateApplication(c.pid)
      AXUIElementSetMessagingTimeout(a, 0.08)
      guard let w = element(a, "AXFocusedWindow"), let r = axFrame(w), r.contains(c.gesture.start),
        c.gesture.start.y > r.minY + 64
      else {
        cancel()
        return
      }
      c.bounds = r
      capture = c
    }
    guard let r = c.bounds, r.contains(point), point.y > r.minY + 64,
      let dest = c.gesture.destination(
        at: point, threshold: threshold, url: c.url, text: c.selection ?? c.text)
    else {
      if pending != nil {
        panel.orderOut(nil)
        pending = nil
      }
      return
    }
    // Coalesce visual refreshes only. Always evaluate release and retreat.
    if pending != nil, event.timestamp >= c.lastDraw, event.timestamp - c.lastDraw < 16_000_000 {
      return
    }
    capture?.lastDraw = event.timestamp
    view.point = CGPoint(x: point.x - r.minX, y: point.y - r.minY)
    switch dest {
    case .visit: view.label = "在新标签页打开链接"
    case .search: view.label = "在新标签页搜索"
    }
    view.needsDisplay = true
    if pending == nil {
      pending = dest
      panel.ignoresMouseEvents = c.selection != nil
      let top = NSScreen.screens.first?.frame.maxY ?? 0
      panel.setFrame(
        CGRect(x: r.minX, y: top - r.maxY, width: r.width, height: r.height), display: false)
      panel.orderFrontRegardless()
    }
  }
}
