import Foundation
import Security
import LocalAuthentication

struct TranslationError: LocalizedError {
  let message: String
  init(_ message: String) { self.message = message }
  var errorDescription: String? { message }
}

struct ResponsePath {
  enum Step {
    case key(String)
    case index(Int)
  }
  var steps: [Step] = []
  init(_ raw: String) throws {
    var s = raw.trimmingCharacters(in: .whitespacesAndNewlines)[...]
    if s == "$" { return }
    let invalid = TranslationError("请检查返回路径，例如 data.msg.str 或 choices[0].message.content。")
    guard !s.isEmpty, s.count <= 512 else { throw invalid }
    if s.hasPrefix("$.") { s.removeFirst(2) } else if s.hasPrefix("$[") { s.removeFirst() }
    while !s.isEmpty {
      guard steps.count < 32 else { throw invalid }
      if s.first == "[" {
        s.removeFirst()
        let n = s.prefix(while: { $0.isASCII && $0.isNumber })
        guard let i = Int(n) else { throw invalid }
        s.removeFirst(n.count)
        guard s.first == "]" else { throw invalid }
        s.removeFirst()
        steps.append(.index(i))
      } else {
        if !steps.isEmpty {
          guard s.first == "." else { throw invalid }
          s.removeFirst()
        }
        let key = s.prefix(while: { !$0.isWhitespace && !".[]".contains($0) })
        guard !key.isEmpty else { throw invalid }
        steps.append(.key(String(key)))
        s.removeFirst(key.count)
      }
    }
    if steps.isEmpty { throw invalid }
  }
  func value(_ object: Any) -> String? {
    var cursor: Any? = object
    for step in steps {
      switch step {
      case .key(let k): cursor = (cursor as? [String: Any])?[k]
      case .index(let i):
        guard let a = cursor as? [Any], a.indices.contains(i) else { return nil }
        cursor = a[i]
      }
    }
    return (cursor as? String)?.trimmingCharacters(in: .whitespacesAndNewlines)
  }
}

struct TranslationProfile: Codable, Equatable {
  var name = "自定义翻译", endpoint = "", key = "", headers = "",
    body = #"{"text":"{{text}}","target":"{{target}}"}"#
  var path = "translation", sourcePath = "", target = "auto"
  var enabled = true, allowHTTP = false, plain = false
  static let templates = [
    TranslationProfile(),
    TranslationProfile(
      name: "Azure Translator",
      endpoint:
        "https://api.cognitive.microsofttranslator.com/translate?api-version=3.0&to={{target}}",
      headers: #"{"Ocp-Apim-Subscription-Key":"{{api_key}}"}"#, body: #"[{"Text":"{{text}}"}]"#,
      path: "[0].translations[0].text", sourcePath: "[0].detectedLanguage.language"),
    TranslationProfile(
      name: "阿里云百炼 Qwen-MT",
      endpoint: "https://dashscope.aliyuncs.com/compatible-mode/v1/chat/completions",
      headers: #"{"Authorization":"Bearer {{api_key}}"}"#,
      body: """
        {
          "model": "qwen-mt-flash",
          "messages": [{"role":"user","content":"{{text}}"}],
          "translation_options": {"source_lang":"auto","target_lang":"{{target_lang}}"}
        }
        """, path: "choices[0].message.content"),
    TranslationProfile(
      name: "魔搭 / OpenAI 兼容", endpoint: "https://api-inference.modelscope.cn/v1/chat/completions",
      headers: #"{"Authorization":"Bearer {{api_key}}"}"#,
      body: """
        {
          "model": "请填写模型 ID",
          "messages": [
            {"role":"system","content":"Translate into {{target_lang}}. Output only the translation."},
            {"role":"user","content":"{{text}}"}
          ]
        }
        """, path: "choices[0].message.content"),
  ]
  func language(_ text: String) -> String {
    if target != "auto" { return target }
    var han = 0
    var latin = 0
    for u in text.unicodeScalars {
      switch u.value {
      case 0x3040...0x30ff, 0xac00...0xd7af: return "zh-Hans"
      case 0x3400...0x9fff: han += 1
      case 65...90, 97...122: latin += 1
      default: break
      }
    }
    return han > 0 && han * 3 >= latin ? "en" : "zh-Hans"
  }
  func request(_ text: String) throws -> URLRequest {
    guard !text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty, text.utf16.count <= 2048
    else { throw TranslationError("请选中 1 至 2048 个字符。") }
    guard !name.trimmingCharacters(in: .whitespaces).isEmpty, name.count <= 60,
      endpoint.count <= 2048, headers.utf8.count <= 16384, body.utf8.count <= 65536,
      key.count <= 4096
    else { throw TranslationError("请检查服务名称和配置长度。") }
    guard !body.contains("请填写模型 ID") else { throw TranslationError("请填写模型 ID。") }
    _ = try ResponsePath(path)
    if !sourcePath.isEmpty { _ = try ResponsePath(sourcePath) }
    let code = language(text)
    let vars = [
      "target": code,
      "target_lang": ["en": "English", "ja": "Japanese", "zh-Hans": "Chinese"][code] ?? code,
      "source_lang": "auto", "text": text, "api_key": key,
    ]
    var found = false
    enum Field { case url, header, json }
    func expand(_ input: String, _ field: Field) throws -> String {
      var result = ""
      var rest = input[...]
      while let start = rest.range(of: "{{") {
        result += rest[..<start.lowerBound]
        rest = rest[start.upperBound...]
        guard let end = rest.range(of: "}}") else { throw TranslationError("模板变量缺少结束括号。") }
        let k = rest[..<end.lowerBound].trimmingCharacters(in: .whitespaces)
        guard let value = vars[k] else { throw TranslationError("存在未知模板变量。") }
        if k == "text" {
          guard field == .json else { throw TranslationError("原文仅允许放在请求体内。") }
          found = true
        }
        if k == "api_key" && (field == .url || key.isEmpty) {
          throw TranslationError("请填写密钥，并仅在 Header 或请求体使用。")
        }
        result += value
        rest = rest[end.upperBound...]
      }
      return result + rest
    }
    let address = try expand(endpoint, .url)
    guard let url = URL(string: address), let host = url.host?.lowercased(), !host.isEmpty,
      let scheme = url.scheme?.lowercased(), ["http", "https"].contains(scheme), url.user == nil,
      url.password == nil, url.fragment == nil, !address.contains(where: { $0.isWhitespace })
    else { throw TranslationError("请填写完整的 HTTP 或 HTTPS 接口地址。") }
    guard
      scheme == "https" || allowHTTP || ["localhost", "127.0.0.1", "[::1]", "::1"].contains(host)
    else { throw TranslationError("非本机 HTTP 需要确认允许明文传输。") }
    var req = URLRequest(url: url, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 15)
    req.httpMethod = "POST"
    let contentType = plain ? "text/plain" : "application/json"
    req.setValue(contentType + "; charset=utf-8", forHTTPHeaderField: "Content-Type")
    if !headers.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
      guard
        let fields = (try? JSONSerialization.jsonObject(with: Data(headers.utf8)))
          as? [String: String]
      else { throw TranslationError("Header 需要 JSON 对象，值必须为字符串。") }
      var seen = Set<String>()
      for (k, v) in fields {
        let value = try expand(v, .header)
        let lower = k.lowercased()
        guard seen.insert(lower).inserted,
          k.range(of: "^[A-Za-z0-9!#$%&'*+.^_~|~-]+$", options: .regularExpression) != nil,
          ![
            "host", "content-length", "transfer-encoding", "connection", "proxy-authorization",
            "proxy-connection", "expect", "upgrade", "te", "trailer",
          ].contains(lower),
          value.rangeOfCharacter(from: .controlCharacters) == nil,
          lower != "content-type"
            || value.lowercased().split(separator: ";").first == Substring(contentType)
        else { throw TranslationError("Header 名称或内容无效。") }
        req.setValue(value, forHTTPHeaderField: k)
      }
    }
    func render(_ input: Any) throws -> Any {
      if let s = input as? String { return try expand(s, .json) }
      if let a = input as? [Any] { return try a.map(render) }
      if let d = input as? [String: Any] {
        guard !d.keys.contains(where: { $0.contains("{{") }) else {
          throw TranslationError("JSON 键名不允许使用变量。")
        }
        return try d.mapValues(render)
      }
      return input
    }
    if plain {
      req.httpBody = Data(try expand(body, .json).utf8)
    } else {
      guard let json = try? JSONSerialization.jsonObject(with: Data(body.utf8)) else {
        throw TranslationError("请求体需要合法 JSON 对象或数组。")
      }
      req.httpBody = try JSONSerialization.data(withJSONObject: render(json))
    }
    guard found else { throw TranslationError("请求体必须包含字符串变量 {{text}}。") }
    guard (req.httpBody?.count ?? 0) <= 131072 else { throw TranslationError("展开后的请求体过大。") }
    return req
  }

  func translate(_ text: String) async throws -> TranslationResult {
    let req = try request(text)
    #if !HTTP_TRANSLATION_HELPER
    if req.url?.scheme?.lowercased() == "http" {
      return try await HTTPTranslationJob(profile: self, text: text).run()
    }
    #endif
    let config = URLSessionConfiguration.ephemeral
    config.httpCookieStorage = nil
    config.urlCredentialStorage = nil
    config.urlCache = nil
    config.timeoutIntervalForResource = 15
    let session = URLSession(
      configuration: config, delegate: NoTranslationRedirect(), delegateQueue: nil)
    defer { session.invalidateAndCancel() }
    let begin = Date()
    let (bytes, response) = try await session.bytes(for: req)
    let code = (response as? HTTPURLResponse)?.statusCode ?? 0
    var data = Data()
    for try await byte in bytes {
      guard data.count < 1_048_576 else { throw TranslationError("响应超过 1 MB。") }
      data.append(byte)
    }
    var result = TranslationResult(
      status: "HTTP \(code) · \(Int(Date().timeIntervalSince(begin)*1000)) ms",
      raw: String(decoding: data, as: UTF8.self))
    guard (200...299).contains(code) else {
      switch code {
      case 300...399: result.error = "已拒绝重定向，请填写最终地址。"
      case 415: result.error = "接口不支持此请求类型，请检查 JSON 或纯文本模式。"
      case 502...504: result.error = "代理或上游服务暂时不可用。"
      default: result.error = "接口返回错误，请检查地址、鉴权和参数。"
      }
      return result
    }
    guard let json = try? JSONSerialization.jsonObject(with: data, options: .fragmentsAllowed)
    else {
      result.error = "响应不是有效的 JSON。"
      return result
    }
    guard let translated = try ResponsePath(path).value(json), !translated.isEmpty else {
      result.error = "未找到译文，请检查返回路径。"
      return result
    }
    result.text = translated
    if !sourcePath.isEmpty { result.source = try ResponsePath(sourcePath).value(json) }
    return result
  }
}

struct HTTPTranslationReply: Codable {
  var result: TranslationResult?
  var error: String?
}

struct HTTPTranslationJob: Codable {
  let profile: TranslationProfile
  let text: String

  #if !HTTP_TRANSLATION_HELPER
  func run() async throws -> TranslationResult {
    guard let binary = Bundle.main.executableURL?.deletingLastPathComponent()
      .appendingPathComponent("HTTPTranslation") else {
      throw TranslationError("找不到 HTTP 翻译组件。")
    }
    let input = try JSONEncoder().encode(self)
    let process = Process()
    process.executableURL = binary
    // No selected text, URL or credentials in command arguments or files.
    let stdin = Pipe(), stdout = Pipe()
    process.standardInput = stdin
    process.standardOutput = stdout
    try Task.checkCancellation()
    try process.run()
    return try await withTaskCancellationHandler {
      try await withCheckedThrowingContinuation { continuation in
        DispatchQueue.global(qos: .userInitiated).async {
          do {
            let writer = stdin.fileHandleForWriting
            defer { try? writer.close() }
            _ = fcntl(writer.fileDescriptor, F_SETNOSIGPIPE, 1)
            try writer.write(contentsOf: input)
            try writer.close()
            let output = try stdout.fileHandleForReading.readToEnd() ?? Data()
            process.waitUntilExit()
            guard process.terminationStatus == 0,
              let reply = try? JSONDecoder().decode(HTTPTranslationReply.self, from: output)
            else { throw TranslationError("HTTP 翻译组件未正常返回结果。") }
            guard let result = reply.result else {
              throw TranslationError(reply.error ?? "HTTP 翻译请求失败。")
            }
            continuation.resume(returning: result)
          } catch { continuation.resume(throwing: error) }
        }
      }
    } onCancel: {
      if process.isRunning { process.terminate() }
    }
  }
  #endif
}

struct TranslationResult: Codable {
  var status: String, raw: String
  var text = "", source: String?, error: String?
}
private final class NoTranslationRedirect: NSObject, URLSessionTaskDelegate {
  func urlSession(
    _ session: URLSession, task: URLSessionTask,
    willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest,
    completionHandler: @escaping (URLRequest?) -> Void
  ) { completionHandler(nil) }
}

enum TranslationStore {
  static let query: [String: Any] = [
    kSecClass as String: kSecClassGenericPassword,
    kSecAttrService as String: "cn.charkla.CharkGestures.translation",
    kSecAttrAccount as String: "profile",
  ]
  static func load(backup: Bool = false, interactive: Bool = true) throws -> TranslationProfile {
    var q = query
    if !interactive {
      let context = LAContext()
      context.interactionNotAllowed = true
      q[kSecUseAuthenticationContext as String] = context
    }
    if backup { q[kSecAttrAccount as String] = "previous" }
    q[kSecReturnData as String] = true
    var value: CFTypeRef?
    let status = SecItemCopyMatching(q as CFDictionary, &value)
    if status == errSecItemNotFound {
      if backup { throw TranslationError("尚无上一份配置。") }
      return TranslationProfile()
    }
    guard status == errSecSuccess, let data = value as? Data else {
      throw TranslationError("无法读取钥匙串，请解锁后再试。")
    }
    return try JSONDecoder().decode(TranslationProfile.self, from: data)
  }
  static func save(_ profile: TranslationProfile, previous old: TranslationProfile) throws {
    if !old.endpoint.isEmpty && old != profile {
      var backup = query
      backup[kSecAttrAccount as String] = "previous"
      try write(old, to: backup)
    }
    try write(profile, to: query)
  }
  private static func write(_ profile: TranslationProfile, to query: [String: Any]) throws {
    let data = [kSecValueData as String: try JSONEncoder().encode(profile)]
    var status = SecItemUpdate(query as CFDictionary, data as CFDictionary)
    if status == errSecItemNotFound {
      status = SecItemAdd(query.merging(data) { _, new in new } as CFDictionary, nil)
    }
    guard status == errSecSuccess else { throw TranslationError("无法写入钥匙串。") }
  }
}
