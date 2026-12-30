import Cocoa
import CryptoKit
import Security

// Require the actual signing certificate, not just a matching bundle ID.
func signingFingerprint(_ url: URL) throws -> Data {
  var code: SecStaticCode?
  var info: CFDictionary?
  guard SecStaticCodeCreateWithPath(url as CFURL, [], &code) == errSecSuccess, let code,
    SecCodeCopySigningInformation(code, SecCSFlags(rawValue: kSecCSSigningInformation), &info)
      == errSecSuccess,
    let certificates = (info as? [String: Any])?[kSecCodeInfoCertificates as String]
      as? [SecCertificate],
    let leaf = certificates.first
  else { throw UpdateError("无法确认应用的代码签名证书。") }
  return Data(SHA256.hash(data: SecCertificateCopyData(leaf) as Data))
}

let version = Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "dev"
struct Release: Decodable {
  let version: String
  let url: URL
  let signature: String
  let note: String?
}
func validSignature(_ data: Data, _ signature: String, _ publicKey: String) -> Bool {
  guard let bytes = Data(base64Encoded: publicKey),
    let key = try? Curve25519.Signing.PublicKey(rawRepresentation: bytes),
    let sig = Data(base64Encoded: signature)
  else { return false }
  return key.isValidSignature(sig, for: data)
}
struct UpdateError: LocalizedError {
  var errorDescription: String?
  init(_ message: String) { errorDescription = message }
}
func runTool(_ path: String, _ args: [String]) throws {
  let task = Process()
  task.executableURL = URL(fileURLWithPath: path)
  task.arguments = args
  task.standardInput = FileHandle.nullDevice
  try task.run()
  task.waitUntilExit()
  guard task.terminationStatus == 0 else { throw UpdateError("更新包处理失败，请检查文件格式和签名。") }
}
func staged(_ installed: Bundle, expected: String, load: (URL) throws -> URL) throws -> URL {
  let fm = FileManager.default
  let stage = installed.bundleURL.deletingLastPathComponent().appendingPathComponent(
    ".mac-update-" + UUID().uuidString)
  try fm.createDirectory(
    at: stage, withIntermediateDirectories: false, attributes: [.posixPermissions: 0o700])
  do {
    let app = try load(stage)
    try runTool(
      "/usr/bin/codesign", ["--verify", "--deep", "--strict", "--all-architectures", app.path])
    guard try signingFingerprint(app) == signingFingerprint(installed.bundleURL) else {
      throw UpdateError("新版签名证书与当前应用不一致，已保留当前版本。")
    }
    guard let bundle = Bundle(url: app), bundle.bundleIdentifier == installed.bundleIdentifier,
      bundle.infoDictionary?["SUPublicEDKey"] as? String == installed.infoDictionary?[
        "SUPublicEDKey"] as? String,
      let v = bundle.infoDictionary?["CFBundleShortVersionString"] as? String,
      let current = installed.infoDictionary?["CFBundleShortVersionString"] as? String,
      v == expected, current.compare(v, options: .numeric) == .orderedAscending,
      let old = Int(installed.infoDictionary?["CFBundleVersion"] as? String ?? ""),
      let new = Int(bundle.infoDictionary?["CFBundleVersion"] as? String ?? ""), new > old
    else {
      throw UpdateError("应用标识、公钥或版本不匹配，或该版本未高于当前版本。")
    }
    return app
  } catch {
    try? fm.removeItem(at: stage)
    throw error
  }
}

func prepare(
  _ data: Data, _ release: Release, response: URLResponse? = nil, installed: Bundle = .main
) throws -> URL {
  let kind = try Package(data: data, response: response)
  guard let key = installed.infoDictionary?["SUPublicEDKey"] as? String,
    validSignature(data, release.signature, key)
  else { throw UpdateError("更新包签名无效，已保留当前版本。") }
  return try staged(installed, expected: release.version) {
    try unpack(data, as: kind, to: $0)
  }
}

func availableUpdate(endpoint: URL, current: String, session: URLSession = .shared) async throws
  -> Release?
{
  var request = URLRequest(
    url: endpoint, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 15)
  request.setValue("application/json", forHTTPHeaderField: "Accept")
  let (json, response) = try await session.data(for: request)
  guard (response as? HTTPURLResponse)?.statusCode == 200, response.url?.scheme == "https" else {
    throw UpdateError("更新服务暂不可用。")
  }
  let release = try JSONDecoder().decode(Release.self, from: json)
  guard current.compare(release.version, options: .numeric) == .orderedAscending else { return nil }
  guard release.url.scheme == "https" else { throw UpdateError("更新需要 HTTPS 地址。") }
  guard Data(base64Encoded: release.signature)?.count == 64 else {
    throw UpdateError("新版缺少有效的发布签名，已保留当前版本。")
  }
  return release
}

@MainActor class Updater: ObservableObject {
  @Published var busy = false
  func check() async {
    guard !busy else { return }
    busy = true
    defer { busy = false }
    do {
      guard let endpoint = Bundle.main.infoDictionary?["UpdateURL"] as? String,
        let url = URL(string: endpoint), url.scheme == "https", url.host == "charkla.cn"
      else {
        throw UpdateError("应用更新地址无效。")
      }
      guard let r = try await availableUpdate(endpoint: url, current: version) else {
        throw UpdateError("已是最新版本。")
      }
      let alert = NSAlert()
      alert.messageText = "Chark Gestures  " + version + " → " + r.version
      alert.informativeText = r.note ?? ""
      alert.addButton(withTitle: "更新并重启")
      alert.addButton(withTitle: "稍后")
      guard alert.runModal() == .alertFirstButtonReturn else { return }
      let (download, res) = try await URLSession.shared.download(from: r.url)
      defer { try? FileManager.default.removeItem(at: download) }
      guard (res as? HTTPURLResponse)?.statusCode == 200, res.url?.scheme == "https" else {
        throw UpdateError("下载失败。")
      }
      let candidate = try await Task.detached {
        let data = try Data(contentsOf: download, options: .mappedIfSafe)
        return try prepare(data, r, response: res)
      }.value
      let task = Process()
      task.executableURL = Bundle.main.executableURL!.deletingLastPathComponent()
        .appendingPathComponent("Installer")
      task.arguments = [String(getpid()), Bundle.main.bundlePath, candidate.path]
      do { try task.run() } catch {
        try? FileManager.default.removeItem(at: candidate.deletingLastPathComponent())
        throw error
      }
      NSApp.terminate(nil)
    } catch {
      let alert = NSAlert()
      alert.messageText = "检查更新"
      alert.informativeText = error.localizedDescription
      alert.runModal()
    }
  }
}
