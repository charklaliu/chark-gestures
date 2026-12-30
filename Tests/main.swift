import Cocoa
import CryptoKit

var checks = 0
func check(_ result: Bool, _ name: String) {
  if !result { fatalError(name) }
  checks += 1
}
check(InputHealth.shouldProbe(clicks: 1, modifiers: false, enabled: true), "first click")
check(!InputHealth.shouldProbe(clicks: 2, modifiers: false, enabled: true), "skip double click")
check(!InputHealth.shouldProbe(clicks: 1, modifiers: true, enabled: true), "skip modified click")
check(!InputHealth.shouldProbe(clicks: 1, modifiers: false, enabled: false), "drag disabled")
check(!InputHealth.shouldRepair(valid: true, listening: true, buttonsDown: false), "healthy tap")
for valid in [true, false] {
  check(!InputHealth.shouldRepair(valid: valid, listening: false, buttonsDown: true), "no mid-drag repair")
  check(InputHealth.shouldRepair(valid: valid, listening: false, buttonsDown: false), "repair after release")
}
for address in ["https://example.com/a", "example.org/path", "localhost:8000/test"] {
  check(BookmarkTarget.classify(bar: true, menu: false, folder: false, description: address) == .url, "bookmark bar")
  check(BookmarkTarget.classify(bar: false, menu: true, folder: false, description: address) == .url, "bookmark folder item")
}
check(BookmarkTarget.classify(bar: true, menu: false, folder: true, description: "example.org") == .folder, "expand folder")
check(BookmarkTarget.classify(bar: false, menu: false, folder: false, description: "https://example.org") == .other, "ordinary page")
for text in ["", "open all", "javascript:alert(1)", "file:///tmp/example.txt"] {
  check(BookmarkTarget.classify(bar: true, menu: false, folder: false, description: text) == .other, "skip non-URL")
}
check(!BookmarkTarget.stationary(.zero,CGPoint(x:5,y:0)), "bookmark drag")
check(BookmarkTarget.stationary(.zero,CGPoint(x:1,y:1)), "bookmark click")
let archive = try! PropertyListSerialization.data(fromPropertyList:["$objects":["$null","description","127.0.0.1:47193/CG-Bar"]],format:.binary,options:0)
check(BookmarkTarget.accessibleDescription(archive)=="127.0.0.1:47193/CG-Bar","Chrome custom description")
check(BookmarkTarget.accessibleDescription(Data())=="","malformed description")
var remote = RemoteDrag()
check(remote.movement(source: 42, time: 0) == nil, "ignore remote hover")
for button in [RemoteDrag.Button.left, .right] {
  remote.begin(button, source: 42, time: 1)
  check(remote.movement(source: 44, time: 1.1) == nil, "ignore motion from another source")
  check(remote.movement(source: 42, time: 1.2) == button, "remote motion continues drag")
  check(remote.movement(source: 42, time: 6.3) == nil, "expire missing button-up")
  check(remote.button == nil, "clear remote drag")
}
remote.begin(.right, source: 0, time: 10)
var remoteStroke = Stroke(anchor: .zero)
for (i,p) in [CGPoint(x:-30,y:0),CGPoint(x:0,y:0),CGPoint(x:-30,y:0)].enumerated() {
  if remote.movement(source: 0, time: 10 + Double(i)*0.1) == .right {
    remoteStroke.add(p,threshold:20)
  }
}
check(remoteStroke.directions == "←→←", "remote multi-leg translation gesture")
for d in defaults.keys {
  var stroke = Stroke(anchor: .zero)
  for c in d {
    let step: [Character: CGPoint] = [
      "↑": .init(x: 2, y: -25), "↓": .init(x: 2, y: 25), "←": .init(x: -25, y: 2),
      "→": .init(x: 25, y: 2),
    ]
    for _ in 1...3 {
      let delta = step[c]!
      stroke.add(.init(x: stroke.anchor.x + delta.x, y: stroke.anchor.y + delta.y), threshold: 20)
    }
  }
  check(stroke.directions == d, d)
  check(actions.contains(defaults[d]!), d)
}
var jitter = Stroke(anchor: .zero)
for ring in ["↑←↓→↑", "←↓→↑←", "↓→↑←↓", "→↑←↓→", "↑→↓←↑", "→↓←↑→", "↓←↑→↓", "←↑→↓←"] {
  check(resolveGesture(ring, in: defaults) == "划词翻译", ring)
}
check(resolveGesture("↑→↓←↑", in: [circle: "划词翻译", "↑→↓←↑": "刷新"]) == "刷新", "explicit circle")
check(resolveGesture("↑→↓←", in: defaults) == nil, "open stroke")
let testProfile = TranslationProfile(endpoint: "https://example.org/test")
check(testProfile.language("中文") == "en" && testProfile.language("こんにちは") == "zh-Hans", "language")
let sample = "原文\n\"{{api_key}}\""
let testRequest = try testProfile.request(sample)
let payload = try JSONSerialization.jsonObject(with: testRequest.httpBody!) as! [String: String]
check(payload["text"] == sample, "literal text")
var rawProfile = testProfile
rawProfile.plain = true
rawProfile.body = "{{text}}"
check(try! rawProfile.request(sample).httpBody == Data(sample.utf8), "raw UTF8")
for profile in TranslationProfile.templates.dropFirst() {
  var config = profile
  config.key = "test"
  config.body = config.body.replacingOccurrences(of: "请填写模型 ID", with: "model")
  check((try? config.request("hello")) != nil, config.name)
}
let nested: [String: Any] = ["choices": [["message": ["content": "nested"]]]]
check(try! ResponsePath("$.choices[0].message.content").value(nested) == "nested", "array path")
check(try! ResponsePath("[0].value").value([["value": "ok"]]) == "ok", "root array")
for bad in ["", "a[]", "a..b", "a[0]b", "$.", "[-1]"] {
  check((try? ResponsePath(bad)) == nil, "malformed path")
}
for address in [
  "http://example.org", "file:///foo", "https://example.org/{{api_key}}",
  "https://example.org/?q={{text}}",
] {
  var config = testProfile
  config.endpoint = address
  check((try? config.request("hello")) == nil, "unsafe destination")
}
for header in [
  #"{"X":"{{text}}"}"#, #"{"Host":"evil"}"#, #"{"X":"a\r\nb"}"#, #"{"X":"{{unknown}}"}"#,
] {
  var config = testProfile
  config.headers = header
  check((try? config.request("hello")) == nil, "unsafe header")
}
check((try? testProfile.request(String(repeating: "a", count: 2049))) == nil, "over limit")
jitter.add(.init(x: 7, y: 6), threshold: 20)
check(jitter.directions.isEmpty, "jitter")
check(Destination.parse("  https://example.com ") == .visit("https://example.com"), "https")
check(Destination.parse("http://localhost:8080") == .visit("http://localhost:8080"), "http")
for s in ["example.com", "中文 搜索", "javascript:alert(1)", "file:///tmp", "https://", "http://a b"] {
  check(Destination.parse(s) == .search(s), s)
}
check(Destination.parse("  \n ") == nil && Destination.parse(nil) == nil, "empty")
var turn = Stroke(anchor: .zero)
for point in [CGPoint(x: 0, y: 21), CGPoint(x: 1, y: 39), CGPoint(x: 23, y: 39)] {
  turn.add(point, threshold: 20)
}
check(turn.directions == "↓→", "corner close to sample boundary")
var reverse = Stroke(anchor: .zero)
for x in [20, 37, 14] { reverse.add(CGPoint(x: x, y: 0), threshold: 20) }
check(reverse.directions == "→←", "short reversal")
var diagonal = Stroke(anchor: .zero)
for i in 1...60 { diagonal.add(CGPoint(x: i * 2, y: i * 2 - 1), threshold: 20) }
check(diagonal.directions == "→", "diagonal drift")
var longStroke = Stroke(anchor: .zero)
let eight = "↑←→↓←→←↑"
for c in eight {
  let p = longStroke.anchor
  longStroke.add(
    CGPoint(
      x: p.x + (c == "←" ? -30 : c == "→" ? 30 : 0), y: p.y + (c == "↑" ? -30 : c == "↓" ? 30 : 0)),
    threshold: 20)
}
check(longStroke.action(in: [eight: "刷新"]) == "刷新", "exactly eight")
for _ in 0..<50 { longStroke.add(CGPoint(x: longStroke.anchor.x + 30, y: 0), threshold: 20) }
check(longStroke.directions == eight && longStroke.overflow, "limit visible directions")
check(longStroke.action(in: [eight: "刷新"]) == nil, "never trigger truncated mapping")
let selection = PageDrag(start: .zero, command: true)
let linkOnly = PageDrag(start: .zero, command: false)
let right = CGPoint(x: 85, y: 15)
let url = "https://example.com/hello?x=20"
check(
  selection.destination(at: right, threshold: 20, url: nil, text: "中文\n test")
    == .search("中文 test"), "Cmd drag selected text")
check(
  selection.destination(at: right, threshold: 20, url: nil, text: "example.com")
    == .search("example.com"), "selected domain is a query")
check(
  linkOnly.destination(at: right, threshold: 20, url: nil, text: "word") == nil, "plain selection")
check(
  linkOnly.destination(at: right, threshold: 20, url: url, text: "name") == .visit(url),
  "plain link drag")
check(
  selection.destination(at: .zero, threshold: 20, url: url, text: nil) == nil,
  "Cmd click stays native")
for x in [-20, 0, 20] {
  for y in [-20, 0, 20] where x != 0 || y != 0 {
    let point = CGPoint(x: x, y: y)
    check(selection.destination(at: point, threshold: 20, url: nil, text: "word") == .search("word"),
      "search in any direction")
  }
}
check(selection.destination(at: CGPoint(x: -12, y: -16), threshold: 20, url: nil, text: "word") == .search("word"), "diagonal distance")
check(
  selection.destination(at: CGPoint(x: 6, y: 0), threshold: 20, url: nil, text: "word") == nil,
  "below threshold")
check(
  selection.destination(at: right, threshold: 20, url: "javascript:alert(123)", text: "name")
    == nil, "unsafe link")
check(selection.destination(at: right, threshold: 20, url: nil, text: "   ") == nil, "empty query")
let appVersion =
  Bundle(url: URL(fileURLWithPath: "build/Chark Gestures.app"))!.infoDictionary![
    "CFBundleShortVersionString"] as! String
let certificate = try String(contentsOfFile: "signing-cert.pem", encoding: .utf8).split(
  separator: "\n"
).filter { !$0.hasPrefix("-----") }.joined()
let signer = Insecure.SHA1.hash(data: Data(base64Encoded: certificate)!).map {
  String(format: "%02x", $0)
}.joined()
let zip: Data
let signature: String
let pub: String
let fm = FileManager.default
let scratch = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString)
try fm.createDirectory(at: scratch, withIntermediateDirectories: false)
defer { try? fm.removeItem(at: scratch) }
let old = scratch.appendingPathComponent("Old.app")
let app = scratch.appendingPathComponent("Chark Gestures.app")
try fm.copyItem(at: URL(fileURLWithPath: "build/Chark Gestures.app"), to: app)
if CommandLine.arguments.count == 3 {
  zip = try Data(contentsOf: URL(fileURLWithPath: CommandLine.arguments[1]))
  signature = CommandLine.arguments[2]
  pub = try String(contentsOfFile: "public.key", encoding: .utf8).trimmingCharacters(
    in: .whitespacesAndNewlines)
} else {
  let key = Curve25519.Signing.PrivateKey()
  pub = key.publicKey.rawRepresentation.base64EncodedString()
  try runTool(
    "/usr/bin/plutil",
    ["-replace", "SUPublicEDKey", "-string", pub, app.path + "/Contents/Info.plist"])
  try runTool("/usr/bin/codesign", ["-f", "--timestamp=none", "-s", signer, app.path])
  let archive = scratch.appendingPathComponent("test.zip")
  try runTool("/usr/bin/ditto", ["-c", "-k", "--norsrc", "--keepParent", app.path, archive.path])
  zip = try Data(contentsOf: archive)
  signature = try key.signature(for: zip).base64EncodedString()
}
try fm.copyItem(at: app, to: old)
try runTool(
  "/usr/bin/plutil",
  ["-replace", "CFBundleVersion", "-string", "46", old.path + "/Contents/Info.plist"])
try runTool(
  "/usr/bin/plutil",
  ["-replace", "CFBundleShortVersionString", "-string", "0.4.6", old.path + "/Contents/Info.plist"])
try runTool("/usr/bin/codesign", ["-f", "--timestamp=none", "-s", signer, old.path])
check(validSignature(zip, signature, pub), "release")
check(!validSignature(zip + Data([1]), signature, pub), "tamper")
check(
  !validSignature(
    zip, signature,
    Curve25519.Signing.PrivateKey().publicKey.rawRepresentation.base64EncodedString()), "wrong key")
let installed = Bundle(url: old)!
let release = Release(
  version: appVersion, url: URL(string: "https://localhost")!, signature: signature, note: nil)
let candidate = try prepare(zip, release, installed: installed)
check(FileManager.default.fileExists(atPath: candidate.path), "staged")
let same = Bundle(url: candidate)!
check((try? prepare(zip, release, installed: same)) == nil, "reject same build")
try FileManager.default.removeItem(at: candidate.deletingLastPathComponent())
check((try? Package(data: Data("MZ".utf8))) == nil, "exe")
check((try? Package(data: Data("<html>".utf8))) == nil, "html")
check((try? prepare(zip + Data([1]), release, installed: installed)) == nil, "tampered zip")
let wrong = Release(version: "99.99", url: release.url, signature: signature, note: nil)
check((try? prepare(zip, wrong, installed: installed)) == nil, "wrong version")
let opaque = URL(string: "https://charkla.cn/downloads/r/test")!
func downloadResponse(_ url: URL, _ file: String? = nil) -> HTTPURLResponse {
  HTTPURLResponse(
    url: url, statusCode: 200, httpVersion: nil,
    headerFields: file.map { ["Content-Disposition": "attachment; filename=\"" + $0 + "\""] })!
}
let zipURL = URL(string: "https://example.org/release.ZIP?url=other.pkg#download")!
let wrongURL = opaque.appendingPathExtension("dmg")
check(try Package(data: zip, response: downloadResponse(zipURL)) == .zip, "query and case")
check(
  try Package(data: zip, response: downloadResponse(opaque, "release.ZIP")) == .zip, "opaque URL")
check(
  try Package(data: zip, response: downloadResponse(wrongURL, "release.zip")) == .zip,
  "filename overrides URL")
check(
  (try? Package(data: zip, response: downloadResponse(zipURL, "wrong.dmg"))) == nil,
  "reject wrong filename despite matching URL")
check(
  (try? Package(data: zip, response: downloadResponse(opaque, "other.apk"))) == nil,
  "foreign platform")
check(
  (try? Package(data: zip, response: downloadResponse(wrongURL))) == nil, "reject suffix mismatch")
check(
  (try? Package(data: Data("xar!".utf8), response: downloadResponse(opaque, "release.ZIP"))) == nil,
  "reject header mismatch")
if CommandLine.arguments.count == 3 {
  let base = URL(fileURLWithPath: CommandLine.arguments[1]).deletingPathExtension()
  for ext in ["zip", "pkg", "dmg"] {
    let file = base.appendingPathExtension(ext)
    let bytes = try Data(contentsOf: file)
    let sig = try String(contentsOf: file.appendingPathExtension("sig"), encoding: .utf8)
      .trimmingCharacters(in: .whitespacesAndNewlines)
    for link in [opaque.appendingPathExtension(ext), opaque] {
      let info = Release(version: appVersion, url: link, signature: sig, note: nil)
      let response = HTTPURLResponse(
        url: link, statusCode: 200, httpVersion: nil,
        headerFields: ["Content-Disposition": "attachment; filename=" + file.lastPathComponent])
      let stagedApp = try prepare(bytes, info, response: response, installed: installed)
      check(Bundle(url: stagedApp)?.bundleIdentifier == installed.bundleIdentifier, ext)
      try fm.removeItem(at: stagedApp.deletingLastPathComponent())
    }
    print("Verified", ext)
  }
}
print("\(checks) checks passed")
