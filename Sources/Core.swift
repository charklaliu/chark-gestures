import Foundation

let circle = "↑←↓→↑"
func isCircle(_ d: String) -> Bool {
  d.count == 5 && d.first == d.last
    && ("↑←↓→↑←↓→".contains(d.prefix(4)) || "↑→↓←↑→↓←".contains(d.prefix(4)))
}
func resolveGesture(_ d: String, in bindings: [String: String]) -> String? {
  if let exact = bindings[d] { return exact }
  guard isCircle(d) else { return nil }
  if let canonical = bindings[circle] { return canonical }
  let alternatives = Set(bindings.filter { isCircle($0.key) }.values)
  return alternatives.count == 1 ? alternatives.first : nil
}
let defaults = [
  circle: "划词翻译",
  "↑": "向上翻页", "↓": "向下翻页", "←": "后退", "→": "前进", "↑←": "上一标签", "↑→": "下一标签", "↓←": "关闭其他标签",
  "↓→": "关闭当前标签", "→↑": "新建标签", "→↓": "刷新", "←↑": "关闭窗口", "←↓": "停止加载",
]
let shortcuts: [String: (Int, Bool)] = [
  "后退": (33, false), "前进": (30, false), "上一标签": (33, true), "下一标签": (30, true),
  "关闭当前标签": (13, false), "新建标签": (17, false), "刷新": (15, false), "关闭窗口": (13, true),
  "恢复关闭的标签": (17, true), "查找": (3, false), "强制刷新": (15, true), "收藏页面": (2, false),
  "缩放复位": (29, false),
]
let actions =
  (Array(shortcuts.keys) + ["划词翻译", "关闭其他标签", "向上翻页", "向下翻页", "回到顶部", "滚到底部", "停止加载", "禁用"])
  .sorted()
struct Stroke {
  static let limit = 8
  var anchor: CGPoint
  private(set) var directions = ""
  private(set) var overflow = false
  func action(in bindings: [String: String]) -> String? {
    overflow ? nil : resolveGesture(directions, in: bindings)
  }
  mutating func add(_ point: CGPoint, threshold: Double) {
    guard !overflow else { return }
    let x = point.x - anchor.x
    let y = point.y - anchor.y
    let ax = abs(x)
    let ay = abs(y)
    let last = directions.last
    let horizontal = last == "←" || last == "→"
    // Follow the furthest point along each leg. Measuring from the corner
    // preserves short reversals even when the previous leg ends between samples.
    if let last {
      let along: CGFloat
      switch last {
      case "→": along = x
      case "←": along = -x
      case "↓": along = y
      default: along = -y
      }
      let across = horizontal ? ay : ax
      // A diagonal continuation should not alternate between two directions.
      if along > 0 && across < along * 1.35 {
        anchor = point
        return
      }
    }
    guard max(ax, ay) >= threshold else { return }
    let d: Character = ax > ay ? (x < 0 ? "←" : "→") : (y < 0 ? "↑" : "↓")
    if d != last {
      guard directions.count < Self.limit else {
        overflow = true
        return
      }
      directions.append(d)
    }
    anchor = point
  }
}

enum Destination: Equatable {
  case visit(String)
  case search(String)
  static func parse(_ text: String?) -> Destination? {
    guard let s = text?.trimmingCharacters(in: .whitespacesAndNewlines), !s.isEmpty else {
      return nil
    }
    if let u = URL(string: s), ["http", "https"].contains(u.scheme?.lowercased()),
      !(u.host ?? "").isEmpty, !s.contains(where: { $0.isWhitespace })
    {
      return .visit(s)
    }
    return .search(s.components(separatedBy: .controlCharacters).joined(separator: " "))
  }
}

struct PageDrag {
  let start: CGPoint
  let command: Bool
  func destination(at point: CGPoint, threshold: CGFloat, url: String?, text: String?)
    -> Destination?
  {
    let dx = point.x - start.x
    let dy = point.y - start.y
    guard hypot(dx, dy) >= threshold else { return nil }
    if let url {
      guard case .visit(let address) = Destination.parse(url) else { return nil }
      return .visit(address)
    }
    guard command, let raw = text else { return nil }
    let query = raw.components(separatedBy: .controlCharacters).joined(separator: " ").split(
      whereSeparator: { $0.isWhitespace }).joined(separator: " ")
    guard !query.isEmpty, query.count <= 2048 else { return nil }
    return .search(query)
  }
}

// No text or window contents are retained by the monitor.
struct InputHealth {
  var events = 0
  var replays = 0
  var probes = 0
  var recoveries = 0

  static func shouldRepair(valid: Bool, listening: Bool, buttonsDown: Bool) -> Bool {
    (!valid || !listening) && !buttonsDown
  }

  static func shouldProbe(clicks: Int64, modifiers: Bool, enabled: Bool) -> Bool {
    enabled && !modifiers && clicks <= 1
  }
}

// Remote clients can send plain motion between a down and up. Only associate
// those samples with an already accepted gesture from the same event source.
struct RemoteDrag {
  enum Button { case left, right }
  private(set) var button: Button?
  private var source: Int64 = 0
  private var last: Double = 0

  mutating func begin(_ button: Button, source: Int64, time: Double) {
    self.button = button
    self.source = source
    last = time
  }

  mutating func movement(source: Int64, time: Double) -> Button? {
    guard let button else { return nil }
    guard time >= last, time - last < 5 else {
      self.button = nil
      return nil
    }
    guard source == self.source else { return nil }
    last = time
    return button
  }
}

// Chromium exposes the formatted destination (sometimes without http://)
// as the bookmark's accessible description. Never use the visible title.
enum BookmarkTarget: Equatable {
  case other, folder, url

  static func classify(bar: Bool, menu: Bool, folder: Bool, description: String) -> Self {
    guard bar || menu else { return .other }
    if folder { return .folder }
    let value = description.trimmingCharacters(in: .whitespacesAndNewlines)
    let candidate = value.contains("://") ? value : "http://" + value
    guard let parts = URLComponents(string: candidate),
      ["https", "http"].contains(parts.scheme?.lowercased() ?? ""),
      let host = parts.host, !host.isEmpty, !host.contains(" "),
      host.contains(".") || host == "localhost" || host.contains(":") || value.contains("://")
    else { return .other }
    return .url
  }

  static func accessibleDescription(_ data: Data) -> String {
    guard data.count <= 65536,
      let archive = try? PropertyListSerialization.propertyList(from: data, format: nil)
        as? [String: Any],
      let objects = archive["$objects"] as? [Any]
    else { return "" }
    let strings = objects.compactMap { $0 as? String }
    guard let index = strings.firstIndex(of: "description"), index + 1 < strings.count else {
      return ""
    }
    return strings[index + 1]
  }

  static func stationary(_ start: CGPoint, _ point: CGPoint) -> Bool {
    abs(start.x - point.x) < 4 && abs(start.y - point.y) < 4
  }
}
