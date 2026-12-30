import Foundation

enum Package: String {
  case zip, dmg, pkg
  // URLSession resolves Content-Disposition and redirects. Its temporary
  // download path is random and does not carry the server's file extension.
  init(data: Data, response: URLResponse? = nil) throws {
    let name = response?.suggestedFilename ?? response?.url?.lastPathComponent ?? ""
    let ext = (name as NSString).pathExtension.lowercased()
    if ["exe", "msi", "apk"].contains(ext) { throw UpdateError("下载的文件不是 macOS 更新包。") }
    let advertised = Package(rawValue: ext)
    let detected: Package
    if data.count >= 512 && data.suffix(512).starts(with: "koly".utf8) {
      detected = .dmg
    } else if data.starts(with: [80, 75, 3, 4]) {
      detected = .zip
    } else if data.starts(with: "xar!".utf8) {
      detected = .pkg
    } else if data.starts(with: "MZ".utf8) {
      throw UpdateError("更新包是 Windows EXE，无法在 Mac 上安装。")
    } else {
      throw UpdateError("无法识别更新包，仅支持 ZIP、DMG 和 PKG。")
    }
    if let advertised, advertised != detected {
      throw UpdateError("更新包后缀与实际格式不一致，已停止安装。")
    }
    self = advertised ?? detected
  }
}

private func onlyApp(_ folder: URL) throws -> URL {
  let apps = try FileManager.default.contentsOfDirectory(
    at: folder, includingPropertiesForKeys: nil
  )
  .filter { $0.pathExtension.lowercased() == "app" }
  guard apps.count == 1, let app = apps.first,
    try app.resourceValues(forKeys: [.isSymbolicLinkKey]).isSymbolicLink == false,
    try app.resourceValues(forKeys: [.isDirectoryKey]).isDirectory == true
  else { throw UpdateError("更新包必须包含唯一的 Chark Gestures.app。") }
  return app
}

private func pkgApp(_ root: URL) throws -> URL {
  let fm = FileManager.default
  let children = try fm.contentsOfDirectory(at: root, includingPropertiesForKeys: nil)
  let subpackages = children.filter { $0.pathExtension == "pkg" }
  let component: URL
  if subpackages.count == 1 {
    component = subpackages[0]
  } else if subpackages.isEmpty {
    component = root
  } else {
    throw UpdateError("不支持多组件 PKG。")
  }
  guard !fm.fileExists(atPath: component.appendingPathComponent("Scripts").path) else {
    throw UpdateError("此 PKG 依赖安装脚本，不能作为应用内更新。")
  }
  let payload = component.appendingPathComponent("Payload")
  let applications = payload.appendingPathComponent("Applications")
  return try onlyApp(fm.fileExists(atPath: applications.path) ? applications : payload)
}

func unpack(_ data: Data, as format: Package, to stage: URL) throws -> URL {
  let fm = FileManager.default
  let work = stage.appendingPathComponent("work")
  try fm.createDirectory(at: work, withIntermediateDirectories: false)
  let file = work.appendingPathComponent("package." + format.rawValue)
  try data.write(to: file)
  let root = work.appendingPathComponent("root")
  let target = stage.appendingPathComponent("Chark Gestures.app")
  switch format {
  case .zip:
    try runTool("/usr/bin/ditto", ["-x", "-k", file.path, root.path])
    try fm.moveItem(at: onlyApp(root), to: target)
  case .pkg:
    try runTool("/usr/sbin/pkgutil", ["--expand-full", file.path, root.path])
    try fm.moveItem(at: pkgApp(root), to: target)
  case .dmg:
    try fm.createDirectory(at: root, withIntermediateDirectories: false)
    try runTool(
      "/usr/bin/hdiutil",
      [
        "attach", "-quiet", "-readonly", "-nobrowse", "-noautoopen", "-mountpoint", root.path,
        file.path,
      ])
    do {
      try fm.copyItem(at: onlyApp(root), to: target)
    } catch {
      try? runTool("/usr/bin/hdiutil", ["detach", "-quiet", root.path])
      throw error
    }
    try runTool("/usr/bin/hdiutil", ["detach", "-quiet", root.path])
  }
  try fm.removeItem(at: work)
  return target
}
