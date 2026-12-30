import Cocoa
import SwiftUI

class Trail: NSView {
  var path = NSBezierPath()
  var directions = ""
  var caption = ""
  override var isFlipped: Bool { true }
  override func draw(_ dirtyRect: NSRect) {
    NSColor(srgbRed: 0, green: 0.49, blue: 1, alpha: 1).setStroke()
    path.lineWidth = 4
    path.lineJoinStyle = .round
    path.lineCapStyle = .round
    path.stroke()
    let text = NSAttributedString(
      string: caption,
      attributes: [
        .font: NSFont.systemFont(ofSize: 23, weight: .bold), .foregroundColor: NSColor.white,
      ])
    let size = text.size()
    let arrowWidth = CGFloat(directions.count) * 20
    let width = arrowWidth + size.width + 66
    let box = CGRect(
      x: round(bounds.midX - width / 2), y: round(bounds.midY - 31), width: width, height: 62)
    NSGraphicsContext.saveGraphicsState()
    let shadow = NSShadow()
    shadow.shadowColor = NSColor.black.withAlphaComponent(0.24)
    shadow.shadowBlurRadius = 13
    shadow.shadowOffset = NSSize(width: 0, height: -3)
    shadow.set()
    NSColor(srgbRed: 0.035, green: 0.14, blue: 0.285, alpha: 0.89).setFill()
    NSBezierPath(roundedRect: box, xRadius: 17, yRadius: 17).fill()
    NSGraphicsContext.restoreGraphicsState()
    let arrows = NSBezierPath()
    arrows.lineWidth = 2.7
    arrows.lineJoinStyle = .round
    arrows.lineCapStyle = .round
    for (i, d) in directions.enumerated() {
      let center = CGPoint(x: box.minX + 25 + 10 + CGFloat(i) * 20, y: box.midY)
      let dx: CGFloat = d == "→" ? 1 : d == "←" ? -1 : 0
      let dy: CGFloat = d == "↓" ? 1 : d == "↑" ? -1 : 0
      func point(_ u: CGFloat, _ v: CGFloat) -> CGPoint {
        CGPoint(x: center.x + u * dx - v * dy, y: center.y + u * dy + v * dx)
      }
      arrows.move(to: point(-7.2, 0))
      arrows.line(to: point(7.2, 0))
      arrows.move(to: point(1.1, -6.1))
      arrows.line(to: point(7.2, 0))
      arrows.line(to: point(1.1, 6.1))
    }
    NSColor.white.setStroke()
    arrows.stroke()
    text.draw(at: CGPoint(x: box.maxX - 25 - size.width, y: box.midY - size.height / 2))
  }
}
class Engine: ObservableObject {
  @Published var bindings =
    UserDefaults.standard.dictionary(forKey: "bindings") as? [String: String] ?? defaults
  {
    didSet { UserDefaults.standard.set(bindings, forKey: "bindings") }
  }
  @Published var active = false
  @Published var remoteInput = UserDefaults.standard.bool(forKey: "remoteInput") {
    didSet {
      guard oldValue != remoteInput else { return }
      prefs.set(remoteInput, forKey: "remoteInput")
      cancel()
      // Replace the tap only when the mask changes. Never run two handlers.
      if let source { CFRunLoopRemoveSource(CFRunLoopGetMain(), source, .commonModes) }
      if let tap { CFMachPortInvalidate(tap) }
      source = nil
      tap = nil
      active = false
      start()
    }
  }
  private var remoteDrag = RemoteDrag()
  private var recoveredMoves = 0
  @Published var enabled = UserDefaults.standard.object(forKey: "enabled") as? Bool ?? true {
    didSet {
      prefs.set(enabled, forKey: "enabled")
      if !enabled {
        cancel()
        popup.close()
      } else {
        prepareBrowser()
      }
    }
  }
  @Published var translationSettings = false
  @Published var translationStatus = "未配置"
  // Keep the current session's authorized profile out of the event tap's I/O path.
  var translationProfile: TranslationProfile? {
    didSet {
      guard let profile = translationProfile else { return }
      translationStatus = profile.enabled ? (profile.endpoint.isEmpty ? "未配置" : profile.name) : "已关闭"
    }
  }
  let popup = TranslationPopup()
  var wheeling = false
  var wheelTime = 0.0
  let previewOnly: Bool
  init(previewOnly: Bool = false) {
    self.previewOnly = previewOnly
    if previewOnly {
      translationProfile = TranslationProfile()
      return
    }
    if !prefs.bool(forKey: "circleMigrated") {
      if !bindings.keys.contains(where: isCircle), !bindings.values.contains("划词翻译") {
        bindings[circle] = "划词翻译"
      }
      prefs.set(bindings, forKey: "bindings")
      prefs.set(true, forKey: "circleMigrated")
    }
    DispatchQueue.global(qos: .userInitiated).async {
      let profile = try? TranslationStore.load(interactive: false)
      DispatchQueue.main.async {
        guard self.translationProfile == nil else { return }
        if let profile { self.translationProfile = profile }
        else { self.translationStatus = "待授权" }
      }
    }
  }
  private var foreground: NSRunningApplication?
  private var allowed = false
  var health = InputHealth()
  private var installedObservers = false

  // Activation invalidates the cache. Check isActive as well to cover the
  // first click before the workspace notification reaches the main queue.
  func currentBrowser() -> NSRunningApplication? {
    if let app = foreground, app.isActive { return allowed ? app : nil }
    foreground = NSWorkspace.shared.frontmostApplication
    allowed = foreground.map(browserEnabled) ?? false
    return allowed ? foreground : nil
  }
  @objc private func clearBrowserCache() {
    bookmarks.cancel()
    foreground = nil
  }
  var listenerSummary: String {
    let state = !enabled ? "已暂停" : active ? "正常" : "等待恢复"
    let remote = remoteInput ? " · 补全移动 \(recoveredMoves)" : ""
    return "监听" + state + remote + " · 事件 \(health.events) · 选区检查 \(health.probes) · 忽略回放 \(health.replays) · 恢复 \(health.recoveries)"
  }
  func checkListener() {
    guard let port = tap else {
      if NSEvent.pressedMouseButtons == 0 { start() }
      return
    }
    let valid = CFMachPortIsValid(port)
    let listening = valid && CGEvent.tapIsEnabled(tap: port)
    if listening {
      if !active { active = true }
      return
    }
    if active { active = false }
    let down = NSEvent.pressedMouseButtons != 0
    guard InputHealth.shouldRepair(valid: valid, listening: listening, buttonsDown: down),
      AXIsProcessTrusted() else { return }
    cancel()
    if valid {
      CGEvent.tapEnable(tap: port, enable: true)
      active = CGEvent.tapIsEnabled(tap: port)
    } else {
      if let source { CFRunLoopRemoveSource(CFRunLoopGetMain(), source, .commonModes) }
      source = nil
      tap = nil
      start()
    }
    if active { health.recoveries += 1 }
  }

  var tap: CFMachPort?
  var source: CFRunLoopSource?
  var pid: pid_t = 0
  var origin = CGPoint.zero
  var rect = CGRect.zero
  var stroke: Stroke?
  var trail = Trail()
  let panel = NSPanel(
    contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered,
    defer: true)
  let pageDrags = PageDrags()
  private let bookmarks = BookmarkClicks()
  let prefs = UserDefaults.standard
  func start() {
    guard tap == nil, AXIsProcessTrusted() else { return }
    var types: [CGEventType] = [
      CGEventType.rightMouseDown, .rightMouseDragged, .rightMouseUp, .leftMouseDown,
      .leftMouseDragged, .leftMouseUp, .scrollWheel,
    ]
    if remoteInput { types.append(.mouseMoved) }
    let mask = types.reduce(UInt64(0)) {
      $0 | (1 << $1.rawValue)
    }
    // Swallow the entire right-button sequence before Chromium receives
    // mouseDown. Only a stationary click is replayed, marked to avoid recursion.
    tap = CGEvent.tapCreate(
      tap: .cgSessionEventTap, place: .headInsertEventTap, options: .defaultTap,
      eventsOfInterest: mask,
      callback: { _, type, event, data in
        let engine = Unmanaged<Engine>.fromOpaque(data!).takeUnretainedValue()
        if type == .tapDisabledByTimeout || type == .tapDisabledByUserInput {
          engine.cancel()
          DispatchQueue.main.async { engine.checkListener() }
        } else if type == .mouseMoved && engine.remoteDrag.button == nil {
          return Unmanaged.passUnretained(event)
        } else if event.getIntegerValueField(.eventSourceUserData) == marker {
          engine.health.replays += 1
        } else {
          engine.health.events += 1
          if engine.handle(type, event) { return nil }
        }
        return Unmanaged.passUnretained(event)
      }, userInfo: Unmanaged.passUnretained(self).toOpaque())
    guard let tap else { return }
    source = CFMachPortCreateRunLoopSource(nil, tap, 0)
    CFRunLoopAddSource(CFRunLoopGetMain(), source, .commonModes)
    active = true
    if !installedObservers {
      installedObservers = true
      NSWorkspace.shared.notificationCenter.addObserver(
        self, selector: #selector(prepareBrowser),
        name: NSWorkspace.didActivateApplicationNotification, object: nil)
      NotificationCenter.default.addObserver(
        self, selector: #selector(clearBrowserCache),
        name: UserDefaults.didChangeNotification, object: prefs)
    }
    prepareBrowser()
    panel.backgroundColor = .clear
    panel.isOpaque = false
    panel.ignoresMouseEvents = true
    panel.hidesOnDeactivate = false
    panel.level = .popUpMenu
    panel.hasShadow = false
    panel.animationBehavior = .none
    panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]
    panel.contentView = trail
  }
  // Chromium exposes the document selection only after accessibility is requested.
  // Do this outside the event tap, before the user starts a drag.
  @objc func prepareBrowser() {
    clearBrowserCache()
    guard enabled, let app = currentBrowser(),
      [
        "com.google.Chrome", "com.microsoft.edgemac", "com.brave.Browser", "com.vivaldi.Vivaldi",
        "org.chromium.Chromium", "com.google.Chrome.beta",
      ].contains(app.bundleIdentifier ?? "")
    else { return }
    let id = app.processIdentifier
    DispatchQueue.global(qos: .userInitiated).async {
      let browser = AXUIElementCreateApplication(id)
      AXUIElementSetMessagingTimeout(browser, 0.25)
      AXUIElementSetAttributeValue(browser, "AXEnhancedUserInterface" as CFString, kCFBooleanTrue)
    }
  }
  func cancel() {
    bookmarks.cancel()
    remoteDrag = RemoteDrag()
    pageDrags.cancel()
    wheeling = false
    stroke = nil
    panel.orderOut(nil)
  }
  func handle(_ type: CGEventType, _ event: CGEvent) -> Bool {
    guard enabled else { return false }
    if type == .mouseMoved {
      guard remoteInput, remoteDrag.button != nil else { return false }
      guard let button = remoteDrag.movement(
        source: event.getIntegerValueField(.eventSourceUnixProcessID),
        time: ProcessInfo.processInfo.systemUptime) else {
        if remoteDrag.button == nil { cancel() }
        return false
      }
      recoveredMoves += 1
      if button == .right && stroke != nil { return handle(.rightMouseDragged, event) }
      if button == .left && pageDrags.capture?.selection != nil {
        return handle(.leftMouseDragged, event)
      }
      return false
    }
    if (type == .leftMouseUp && remoteDrag.button == .left)
      || (type == .rightMouseUp && remoteDrag.button == .right) {
      remoteDrag = RemoteDrag()
    }
    if type == .scrollWheel && stroke == nil { return false }
    if type == .leftMouseDown {
      if remoteDrag.button == .right { cancel() }
      remoteDrag = RemoteDrag()
      pageDrags.cancel()
      if prefs.bool(forKey: "bookmarkTabs") {
        bookmarks.begin(event, browser: currentBrowser())
      } else { bookmarks.cancel() }
      guard InputHealth.shouldProbe(clicks: event.getIntegerValueField(.mouseEventClickState),
        modifiers: !event.flags.intersection([.maskControl, .maskAlternate, .maskShift]).isEmpty,
        enabled: prefs.bool(forKey: "pageDrags")), let app = currentBrowser() else { return false }
      health.probes += 1
      pageDrags.begin(event, pid: app.processIdentifier)
      if remoteInput, pageDrags.capture?.selection != nil {
        remoteDrag.begin(.left, source: event.getIntegerValueField(.eventSourceUnixProcessID),
          time: ProcessInfo.processInfo.systemUptime)
      }
      return false
    }
    if type == .leftMouseDragged || type == .leftMouseUp {
      if bookmarks.handle(type,event) {
        pageDrags.cancel()
        return false
      }
      guard pageDrags.capture != nil else { return false }
      pageDrags.handle(type, event)
      return type == .leftMouseDragged && pageDrags.capture?.selection != nil
    }
    let p = event.location
    if type == .rightMouseDown {
      cancel()
      guard enabled,
        event.flags.intersection([.maskShift, .maskCommand, .maskAlternate, .maskControl]).isEmpty,
        let app = currentBrowser(),
        let windows = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], 0)
          as? [[String: Any]]
      else { return false }
      for w in windows where w["kCGWindowLayer"] as? Int == 0 {
        guard let bounds = w["kCGWindowBounds"],
          let r = CGRect(dictionaryRepresentation: bounds as! CFDictionary), r.contains(p)
        else { continue }
        guard w["kCGWindowOwnerPID"] as? Int32 == app.processIdentifier, r.width > 240,
          r.height > 150
        else { return false }
        rect = r
        pid = app.processIdentifier
        origin = p
        stroke = Stroke(anchor: p)
        if remoteInput {
          remoteDrag.begin(.right, source: event.getIntegerValueField(.eventSourceUnixProcessID),
            time: ProcessInfo.processInfo.systemUptime)
        }
        return true
      }
      return false
    }
    guard var s = stroke else { return false }
    guard currentBrowser()?.processIdentifier == pid else {
      cancel()
      return true
    }
    if type == .scrollWheel {
      let delta = event.getIntegerValueField(.scrollWheelEventDeltaAxis1)
      guard delta != 0 else { return wheeling }
      let time = ProcessInfo.processInfo.systemUptime
      if !wheeling || time - wheelTime > 0.12 {
        wheelTime = time
        DispatchQueue.main.async { [pid] in
          if self.enabled, NSWorkspace.shared.frontmostApplication?.processIdentifier == pid {
            perform(delta > 0 ? "上一标签" : "下一标签", pid)
          }
        }
      }
      wheeling = true
      panel.orderOut(nil)
      return true
    }
    if wheeling {
      if type == .rightMouseUp { cancel() }
      return true
    }
    let first = s.directions.isEmpty
    s.add(p, threshold: prefs.double(forKey: "distance"))
    stroke = s
    let action = s.action(in: bindings)
    if type == .rightMouseDragged {
      if !s.directions.isEmpty && prefs.bool(forKey: "visual") {
        if first {
          let top = NSScreen.screens.first?.frame.maxY ?? 0
          panel.setFrame(
            CGRect(x: rect.minX, y: top - rect.maxY, width: rect.width, height: rect.height),
            display: false)
          trail.path = NSBezierPath()
          trail.path.move(to: CGPoint(x: origin.x - rect.minX, y: origin.y - rect.minY))
          panel.orderFrontRegardless()
        }
        trail.path.line(to: CGPoint(x: p.x - rect.minX, y: p.y - rect.minY))
        trail.directions = s.directions
        trail.caption = action ?? "未设置"
        trail.needsDisplay = true
      }
    } else if type == .rightMouseUp {
      cancel()
      DispatchQueue.main.async { [pid, origin, rect, prefs] in
        guard self.enabled, NSWorkspace.shared.frontmostApplication?.processIdentifier == pid else {
          return
        }
        if !s.directions.isEmpty {
          if action == "划词翻译", rect.contains(p) {
            self.popup.translate(pid, origin, self.translationProfile)
          } else if let action {
            perform(action, pid)
          }
          return
        }
        if origin.y - rect.minY < 96 || origin.x - rect.minX < 280 {
          switch hit(pid, origin) {
          case .tab(let tab) where prefs.bool(forKey: "tabs"):
            closeTab(tab, origin, pid)
            return
          case .plus where prefs.bool(forKey: "plus"):
            let board = NSPasteboard.general
            if board.availableType(from: [.fileURL, .png, .tiff]) == nil,
              let dest = Destination.parse(board.string(forType: .string))
            {
              openInNewTab(dest, pid)
              return
            }
          default: break
          }
        }
        click(origin, false, pid)
      }
    }
    return true
  }
}
