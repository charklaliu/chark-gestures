import Cocoa

func attribute(_ element: AXUIElement, _ name: String) -> CFTypeRef? {
  var value: CFTypeRef?
  AXUIElementCopyAttributeValue(element, name as CFString, &value)
  return value
}
func element(_ e: AXUIElement, _ name: String) -> AXUIElement? {
  guard let v = attribute(e, name), CFGetTypeID(v) == AXUIElementGetTypeID() else { return nil }
  return (v as! AXUIElement)
}
func axFrame(_ node: AXUIElement) -> CGRect? {
  var r = CGRect.zero
  guard let value = attribute(node, "AXFrame"), CFGetTypeID(value) == AXValueGetTypeID(),
    AXValueGetValue(value as! AXValue, .cgRect, &r)
  else { return nil }
  return r
}
func children(_ node: AXUIElement) -> [AXUIElement] {
  attribute(node, "AXChildren") as? [AXUIElement] ?? []
}
enum Hit {
  case tab(AXUIElement)
  case plus, other
}
func hit(_ pid: pid_t, _ p: CGPoint) -> Hit {
  let app = AXUIElementCreateApplication(pid)
  AXUIElementSetMessagingTimeout(app, 0.12)
  guard let window = element(app, "AXFocusedWindow"), let bounds = axFrame(window),
    bounds.contains(p)
  else { return .other }
  // Chromium hit testing often returns a transparent group above the real
  // tab strip. Search the window's native controls, never page descendants.
  var closest: AXUIElement?
  var distance = CGFloat.infinity
  var plus = false
  func visit(_ node: AXUIElement, _ depth: Int, _ inStrip: Bool) {
    guard depth < 16, !plus, let frame = axFrame(node), frame.contains(p),
      let role = attribute(node, "AXRole") as? String
    else { return }
    switch role {
    case "AXTab", "AXRadioButton":
      guard (attribute(node, "AXSubrole") as? String) == "AXTabButton" || inStrip else { return }
      let d = hypot(frame.midX - p.x, frame.midY - p.y)
      if d < distance {
        distance = d
        closest = node
      }
    case "AXButton", "AXMenuButton":
      guard inStrip || frame.midY - bounds.minY < 65 else { return }
      let names = [
        "new tab", "newtabbutton", "新建标签页", "新建标签", "新标签页", "新建选项卡", "新建索引標籤", "新分頁", "打开新的标签页",
        "新增分頁", "新しいタブ",
      ]
      plus = ["AXDescription", "AXTitle", "AXHelp", "AXIdentifier"].contains { key in
        guard let label = attribute(node, key) as? String else { return false }
        return names.contains { label.lowercased().hasPrefix($0) }
      }
    case "AXWindow", "AXGroup", "AXTabGroup", "AXSplitGroup", "AXScrollArea", "AXList":
      for child in children(node) { visit(child, depth + 1, inStrip || role == "AXTabGroup") }
    default: break
    }
  }
  visit(window, 0, false)
  if plus { return .plus }
  if let closest { return .tab(closest) }
  return .other
}
func closeTab(_ tab: AXUIElement, _ point: CGPoint, _ pid: pid_t) {
  guard NSWorkspace.shared.frontmostApplication?.processIdentifier == pid,
    axFrame(tab)?.contains(point) == true
  else { return }
  let button = children(tab).first { e in
    guard attribute(e, "AXRole") as? String == "AXButton" else { return false }
    let name = (attribute(e, "AXDescription") as? String ?? "").lowercased()
    return ["关闭", "關閉", "close", "タブを閉じる"].contains { name.hasPrefix($0) }
  }
  if let button {
    let result = AXUIElementPerformAction(button, "AXPress" as CFString)
    if result == .success || result == .cannotComplete { return }
  }
  // Pinned tabs and very narrow tabs can lack a visible close button.
  click(point, true, pid)
}

let marker: Int64 = 0x434752
func post(_ e: CGEvent?, _ pid: pid_t) {
  e?.setIntegerValueField(.eventSourceUserData, value: marker)
  e?.postToPid(pid)
}
func key(_ code: Int, _ flags: CGEventFlags, _ pid: pid_t) {
  for down in [true, false] {
    let event = CGEvent(keyboardEventSource: nil, virtualKey: CGKeyCode(code), keyDown: down)
    event?.flags = flags
    post(event, pid)
  }
}
func click(_ p: CGPoint, _ middle: Bool, _ pid: pid_t) {
  guard NSWorkspace.shared.frontmostApplication?.processIdentifier == pid else { return }
  for t: CGEventType
    in (middle ? [.otherMouseDown, .otherMouseUp] : [.rightMouseDown, .rightMouseUp])
  {
    let e = CGEvent(
      mouseEventSource: nil, mouseType: t, mouseCursorPosition: p,
      mouseButton: middle ? .center : .right)
    e?.flags = []
    e?.setIntegerValueField(.mouseEventClickState, value: 1)
    e?.setIntegerValueField(.eventSourceUserData, value: marker)
    e?.post(tap: .cgSessionEventTap)
  }
}
func openInNewTab(_ destination: Destination, _ pid: pid_t, fromDrag: Bool = false) {
  guard NSWorkspace.shared.frontmostApplication?.processIdentifier == pid else { return }
  let revision = fromDrag ? nil : NSPasteboard.general.changeCount
  let app = AXUIElementCreateApplication(pid)
  AXUIElementSetMessagingTimeout(app, 0.1)
  // Option-Return submits the omnibox directly into a foreground tab.
  key(37, .maskCommand, pid)
  func ready() -> Bool {
    guard let field = element(app, "AXFocusedUIElement"),
      attribute(field, "AXRole") as? String == "AXTextField"
    else { return false }
    var node = element(field, "AXParent")
    for _ in 0..<12 {
      guard let e = node else { break }
      let role = attribute(e, "AXRole") as? String
      if role == "AXToolbar" { return true }
      if role == "AXWindow" || role == "AXWebArea" { return false }
      node = element(e, "AXParent")
    }
    return false
  }
  func submit(_ tries: Int) {
    DispatchQueue.main.asyncAfter(deadline: .now() + 0.015) {
      guard NSWorkspace.shared.frontmostApplication?.processIdentifier == pid,
        revision == nil || NSPasteboard.general.changeCount == revision
      else { return }
      guard ready() else {
        if tries > 0 { submit(tries - 1) }
        return
      }
      if case .search = destination {
        // Force default-engine search even for a bare domain.
        let question = [UInt16(63)]
        for down in [true, false] {
          let event = CGEvent(keyboardEventSource: nil, virtualKey: 44, keyDown: down)
          event?.flags = .maskShift
          event?.keyboardSetUnicodeString(stringLength: 1, unicodeString: question)
          post(event, pid)
        }
        key(49, [], pid)
      }
      if fromDrag {
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.015) {
          guard NSWorkspace.shared.frontmostApplication?.processIdentifier == pid, ready(),
            let field = element(app, "AXFocusedUIElement")
          else { return }
          let value: String
          switch destination {
          case .visit(let url): value = url
          case .search(let query): value = query
          }
          guard
            AXUIElementSetAttributeValue(field, "AXValue" as CFString, value as CFString)
              == .success
          else { return }
          DispatchQueue.main.asyncAfter(deadline: .now() + 0.025) {
            guard NSWorkspace.shared.frontmostApplication?.processIdentifier == pid, ready(),
              let active = element(app, "AXFocusedUIElement"), CFEqual(active, field),
              attribute(active, "AXValue") as? String == value
            else { return }
            key(36, .maskAlternate, pid)
          }
        }
        return
      }
      key(9, .maskCommand, pid)
      DispatchQueue.main.asyncAfter(deadline: .now() + 0.02) {
        guard NSWorkspace.shared.frontmostApplication?.processIdentifier == pid,
          revision == nil || NSPasteboard.general.changeCount == revision, ready()
        else { return }
        key(36, .maskAlternate, pid)
      }
    }
  }
  submit(10)
}
func perform(_ action: String, _ pid: pid_t) {
  if let (code, shift) = shortcuts[action] {
    key(code, shift ? [.maskCommand, .maskShift] : .maskCommand, pid)
  } else if let code = ["向上翻页": 116, "向下翻页": 121, "停止加载": 53, "回到顶部": 115, "滚到底部": 119][action] {
    key(code, [], pid)
  } else if action == "关闭其他标签" {
    let app = AXUIElementCreateApplication(pid)
    guard let bar = element(app, "AXMenuBar") else { return }
    func invoke(_ e: AXUIElement, _ depth: Int) -> Bool {
      if let name = attribute(e, "AXTitle") as? String,
        ["关闭其他标签页", "关闭其它标签页", "关闭其他标签", "Close Other Tabs", "關閉其他分頁"].contains(name)
      {
        return AXUIElementPerformAction(e, "AXPress" as CFString) == .success
      }
      guard depth < 3 else { return false }
      return (attribute(e, "AXChildren") as? [AXUIElement] ?? []).contains { invoke($0, depth + 1) }
    }
    if !invoke(bar, 0) { NSSound.beep() }
  }
}

// A toolbar may own focus while the document still has a selection. An
// editor, on the other hand, owns its own selection and may be empty.
private struct WebContext {
  let page: AXUIElement
  let editor: AXUIElement?

  init?(_ start: AXUIElement?) {
    var node = start
    var field: AXUIElement?
    for _ in 0..<64 {
      guard let current = node, let role = attribute(current, "AXRole") as? String,
        role != "AXWindow", role != "AXSecureTextField",
        attribute(current, "AXSubrole") as? String != "AXSecureTextField",
        attribute(current, "AXProtectedContent") as? Bool != true
      else { return nil }
      if role == "AXWebArea" {
        page = current
        editor = field
        return
      }
      if ["AXTextField", "AXTextArea", "AXSearchField", "AXComboBox"].contains(role) {
        field = current
      } else if field == nil && attribute(current, "AXEditable") as? Bool == true {
        field = current
      }
      node = element(current, "AXParent")
    }
    return nil
  }
}

// Capture the highlighted range before the browser processes mouseDown.
// Comparing the selection to one AXStaticText fails across formatting boundaries.
private func selectionContains(_ point: CGPoint, in owner: AXUIElement) -> Bool {
  for (key, operation) in [
    ("AXSelectedTextMarkerRange", "AXBoundsForTextMarkerRange"),
    ("AXSelectedTextRange", "AXBoundsForRange"),
  ] {
    var value: CFTypeRef?
    var rect = CGRect.zero
    guard let range = attribute(owner, key),
      AXUIElementCopyParameterizedAttributeValue(owner, operation as CFString, range, &value)
        == .success,
      let value, CFGetTypeID(value) == AXValueGetTypeID(),
      AXValueGetValue(value as! AXValue, .cgRect, &rect), !rect.isEmpty
    else { continue }
    return rect.contains(point)
  }
  return false
}

func selectedWebText(_ pid: pid_t, at origin: CGPoint, dragging: Bool = false) -> String? {
  let app = AXUIElementCreateApplication(pid)
  AXUIElementSetMessagingTimeout(app, dragging ? 0.04 : 0.16)
  guard let focus = element(app, "AXFocusedUIElement") else { return nil }
  // For ordinary clicks, a collapsed range rules out a drag before walking
  // the accessibility tree. A toolbar may have focus over a live page range.
  if dragging, let role = attribute(focus, "AXRole") as? String,
    ["AXWebArea", "AXTextField", "AXTextArea", "AXSearchField"].contains(role),
    let range = attribute(focus, "AXSelectedTextRange"),
    CFGetTypeID(range) == AXValueGetTypeID()
  {
    var span = CFRange()
    if AXValueGetValue(range as! AXValue, .cfRange, &span), span.length == 0 { return nil }
  }
  guard let active = WebContext(focus) else { return nil }
  let owner = active.editor ?? active.page
  if dragging && !selectionContains(origin, in: owner) { return nil }
  var hit: AXUIElement?
  AXUIElementCopyElementAtPosition(app, Float(origin.x), Float(origin.y), &hit)
  guard let start = WebContext(hit), CFEqual(active.page, start.page) else { return nil }
  if let field = start.editor {
    guard let current = active.editor, CFEqual(field, current) else { return nil }
  } else if dragging && active.editor != nil {
    return nil
  }
  // Never fall back to AXValue, the clipboard, or a stale page selection.
  let text =
    (attribute(owner, "AXSelectedText") as? String)?
    .trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
  if dragging && (text.isEmpty || text.count > 2048) { return nil }
  guard let current = element(app, "AXFocusedUIElement"), CFEqual(current, focus) else {
    return nil
  }
  return text
}

// Query native controls away from the tap. If Chrome is slow, pass the click through.
final class BookmarkClicks {
  private final class Probe {
    let pid: pid_t
    let start: CGPoint
    var target = BookmarkTarget.other
    init(_ pid: pid_t, _ point: CGPoint) {
      self.pid = pid
      start = point
    }
  }
  private var pending: Probe?
  private var folder: (pid_t, TimeInterval)?
  private let queue = DispatchQueue(label: "cn.charkla.bookmark-hit", qos: .userInitiated)
  func cancel() {
    pending = nil
    folder = nil
  }

  func begin(_ event: CGEvent, browser: NSRunningApplication?) {
    let menu = folder
    cancel()
    guard let browser,
      ["com.google.Chrome", "com.google.Chrome.beta"].contains(browser.bundleIdentifier ?? ""),
      event.flags.intersection([.maskCommand, .maskControl, .maskAlternate, .maskShift]).isEmpty,
      event.getIntegerValueField(.mouseEventClickState) <= 1
    else { return }
    let pid = browser.processIdentifier
    let probe = Probe(pid, event.location)
    let fromFolder = menu?.0 == pid && (menu?.1 ?? 0) > ProcessInfo.processInfo.systemUptime
    pending = probe
    let point = probe.start
    queue.async { [weak probe] in
      guard probe != nil else { return }
      let target = Self.hit(pid, point, fromFolder)
      DispatchQueue.main.async { probe?.target = target }
    }
  }

  func handle(_ type: CGEventType, _ event: CGEvent) -> Bool {
    guard let probe = pending else { return false }
    guard BookmarkTarget.stationary(probe.start, event.location),
      event.flags.intersection([.maskCommand, .maskControl, .maskAlternate, .maskShift]).isEmpty
    else {
      cancel()
      return false
    }
    guard type == .leftMouseUp else { return false }
    pending = nil
    guard NSWorkspace.shared.frontmostApplication?.processIdentifier == probe.pid else {
      return false
    }
    if probe.target == .folder {
      folder = (probe.pid, ProcessInfo.processInfo.systemUptime + 60)
    }
    guard probe.target == .url else { return false }
    event.flags.formUnion([.maskCommand, .maskShift])
    return true
  }

  private static func hit(_ pid: pid_t, _ point: CGPoint, _ fromFolder: Bool) -> BookmarkTarget {
    let app = AXUIElementCreateApplication(pid)
    AXUIElementSetMessagingTimeout(app, 0.07)
    var node: AXUIElement?
    guard AXUIElementCopyElementAtPosition(app, Float(point.x), Float(point.y), &node) == .success
    else { return .other }
    var button = false
    var menuItem = false
    var folder = false
    var bar = false
    var menu = false
    var help = ""
    for _ in 0..<14 {
      guard let n = node, let role = attribute(n, "AXRole") as? String else { break }
      if ["AXWebArea", "AXTextField", "AXTextArea", "AXTabGroup", "AXMenuBar"].contains(role) {
        return .other
      }
      if !button && !menuItem
        && ["AXButton", "AXMenuButton", "AXPopUpButton", "AXMenuItem"].contains(role)
      {
        menuItem = role == "AXMenuItem"
        button = !menuItem
        help = attribute(n, "AXHelp") as? String ?? ""
        // Recent Chrome versions put the formatted destination in an archived
        // AXCustomContent description. Read strings only, never unarchive objects.
        if help.isEmpty, let data = attribute(n, "AXCustomContent") as? Data {
          help = BookmarkTarget.accessibleDescription(data)
        }
        let desc = (attribute(n, "AXRoleDescription") as? String ?? "").lowercased()
        folder =
          role == "AXMenuButton" || role == "AXPopUpButton" || desc.contains("folder")
          || desc.contains("文件夹") || desc.contains("資料夾")
          || (attribute(n, "AXHasPopup") as? Bool == true)
        if menuItem && help.isEmpty { folder = true }
      }
      if role == "AXToolbar" && button {
        bar = ["AXTitle", "AXDescription", "AXIdentifier"].contains { key in
          let name = (attribute(n, key) as? String ?? "").lowercased()
          return ["bookmark", "书签", "書籤", "ブックマーク"].contains { name.contains($0) }
        }
      }
      if role == "AXMenu" && menuItem && fromFolder { menu = true }
      if role == "AXWindow" || role == "AXApplication" { break }
      node = element(n, "AXParent")
    }
    return .classify(bar: bar, menu: menu, folder: folder, description: help)
  }
}
