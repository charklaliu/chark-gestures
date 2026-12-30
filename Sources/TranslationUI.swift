import Cocoa
import SwiftUI

struct TranslationSettings: View {
  @ObservedObject var engine: Engine
  @State private var saved = false
  @State private var draft = TranslationProfile()
  @State private var sample = "Hello, how are you?"
  @State private var result: TranslationResult?
  @State private var message = ""
  @State private var raw = false
  @State private var busy = false
  @State private var task: Task<Void, Never>?
  @State private var failedLoad = false
  @State private var loading = true

  func editor(_ title: String, _ binding: Binding<String>, height: CGFloat) -> some View {
    VStack(alignment: .leading, spacing: 5) {
      Text(title).font(.callout.weight(.medium))
      TextEditor(text: binding).font(.system(.callout, design: .monospaced)).disableAutocorrection(
        true
      )
      .frame(height: height).padding(5).overlay(
        RoundedRectangle(cornerRadius: 6).stroke(.secondary.opacity(0.28)))
    }
  }
  var body: some View {
    VStack(spacing: 14) {
      HStack {
        Label("划词翻译", systemImage: "character.book.closed").font(.title2.bold())
        Spacer()
        Toggle("启用划词翻译", isOn: $draft.enabled).toggleStyle(.switch)
      }
      HStack(alignment: .top, spacing: 14) {
        VStack(alignment: .leading, spacing: 10) {
          Text("翻译服务").font(.headline)
          Menu("载入模板…") {
            ForEach(TranslationProfile.templates, id: \.name) { profile in
              Button(profile.name) {
                draft = profile
                result = nil
                message = ""
              }
            }
          }.help("载入后替换当前草稿，保存后生效")
          Text("服务名称")
          TextField("自定义翻译", text: $draft.name)
          Text("API 密钥（可选）")
          SecureField("保存在本机钥匙串", text: $draft.key)
          Text("默认目标语言")
          Picker("", selection: $draft.target) {
            Text("智能判断 · 中英互译").tag("auto")
            Text("简体中文").tag("zh-Hans")
            Text("English").tag("en")
            Text("日本語").tag("ja")
          }.labelsHidden()
          Divider()
          Text("模板变量").font(.headline)
          Text(
            "{{text}}  原文\n{{target}}  zh-Hans / en / ja\n{{target_lang}}  目标语言英文名\n{{source_lang}}  auto\n{{api_key}}  API 密钥"
          ).font(.callout).lineSpacing(5).textSelection(.enabled)
          Spacer()
          Text("选中网页或输入框中的文字后，执行翻译手势。默认按住右键画圈。只有执行翻译或测试时才会发送文字。").foregroundStyle(.secondary).font(
            .callout
          )
          .fixedSize(horizontal: false, vertical: true)
        }.frame(width: 213).padding(16).background(
          .background, in: RoundedRectangle(cornerRadius: 14))
        VStack(alignment: .leading, spacing: 8) {
          HStack {
            Text("POST 请求").font(.headline)
            Spacer()
            Picker(
              "",
              selection: Binding(
                get: { draft.plain },
                set: { value in
                  if value && draft.body == TranslationProfile().body { draft.body = "{{text}}" }
                  if !value && draft.body == "{{text}}" { draft.body = TranslationProfile().body }
                  draft.plain = value
                })
            ) {
              Text("JSON").tag(false)
              Text("纯文本").tag(true)
            }.labelsHidden().pickerStyle(.segmented).frame(width: 170)
          }
          TextField(
            "https://example.com/translate",
            text: Binding(
              get: { draft.endpoint },
              set: {
                draft.endpoint = $0
                draft.allowHTTP = false
              }))
          Toggle("允许非本机 HTTP 明文发送原文及鉴权信息", isOn: $draft.allowHTTP).font(.callout)
          editor("Header · JSON 对象，可留空", $draft.headers, height: 46)
          editor(
            draft.plain ? "请求体 · text/plain，使用 {{text}}" : "请求体 · JSON 对象或数组", $draft.body,
            height: 98)
          HStack {
            VStack(alignment: .leading) {
              Text("译文路径")
              TextField("data.msg.str", text: $draft.path)
            }
            VStack(alignment: .leading) {
              Text("来源语言路径（可选）")
              TextField("data.source", text: $draft.sourcePath)
            }
          }
          Divider()
          HStack {
            TextField("测试原文", text: $sample)
            Button {
              test()
            } label: {
              Text(busy ? "请求中…" : "测试接口").frame(width: 68)
            }.disabled(busy)
          }
          HStack {
            Text(result?.status ?? "尚未测试").lineLimit(1).foregroundStyle(.secondary)
            Spacer()
            Toggle("原始响应", isOn: $raw).disabled(result == nil)
          }
          ScrollView {
            Text(raw ? (result?.raw ?? "") : (result?.error ?? result?.text ?? "测试结果会显示在这里"))
              .textSelection(.enabled).frame(maxWidth: .infinity, alignment: .leading)
          }.frame(maxHeight: .infinity).padding(9).background(
            Color.blue.opacity(0.06), in: RoundedRectangle(cornerRadius: 8))
        }.padding(16).background(.background, in: RoundedRectangle(cornerRadius: 14))
      }
      .disabled(failedLoad)
      HStack {
        if failedLoad {
          Button("授权读取配置") { Task { await loadProfile(interactive: true) } }
        } else {
          Button("载入上次备份") {
            saved = false
            do {
              draft = try TranslationStore.load(backup: true)
              message = "已载入备份，保存后生效。"
              result = nil
            } catch { message = error.localizedDescription }
          }.disabled(busy || engine.previewOnly)
        }
        ScrollView {
          Text(message).foregroundStyle(saved ? Color.secondary : Color.red).textSelection(.enabled)
            .frame(maxWidth: .infinity, alignment: .leading)
        }.frame(height: 36)
        Spacer()
        Button("撤销更改") {
          if let current = engine.translationProfile {
            draft = current
            result = nil
            message = ""
            saved = false
          }
        }.disabled(busy)
        Button("保存") { save() }.buttonStyle(SettingsButton(primary: true)).disabled(
          failedLoad || busy || engine.previewOnly)
      }
    }.textFieldStyle(.roundedBorder).padding(20).frame(width: 820, height: 660)
      .background(Color(nsColor: .windowBackgroundColor))
      .disabled(loading)
      .onChange(of: draft) { _ in
        if saved {
          message = ""
          saved = false
        }
      }
      .overlay { if loading { ProgressView("正在读取翻译配置…") } }
      .task { await loadProfile(interactive: false) }
      .onDisappear { task?.cancel() }
  }
  @MainActor private func loadProfile(interactive: Bool) async {
    loading = true
    defer { loading = false }
    do {
      if let current = engine.translationProfile {
        draft = current
      } else {
        let current = try await Task.detached {
          try TranslationStore.load(interactive: interactive)
        }.value
        engine.translationProfile = current
        draft = current
      }
      failedLoad = false
      message = ""
    } catch {
      message = "未读取到原有配置。请授权读取钥匙串后再编辑。"
      failedLoad = true
    }
  }
  func test() {
    saved = false
    busy = true
    message = ""
    result = nil
    raw = false
    task = Task { [draft, sample] in
      defer { busy = false }
      do { result = try await draft.translate(sample) } catch {
        message = error.localizedDescription
      }
    }
  }
  func save() {
    saved = false
    do {
      if draft.enabled || !draft.endpoint.isEmpty { _ = try draft.request("Hello") }
      guard let old = engine.translationProfile else { return }
      if old == draft {
        saved = true
        message = "已保存"
        return
      }
      busy = true
      task = Task { [draft] in
        defer { busy = false }
        do {
          try await Task.detached { try TranslationStore.save(draft, previous: old) }.value
          engine.translationProfile = draft
          saved = true
          message = "已保存"
        } catch { message = error.localizedDescription }
      }
    } catch { message = error.localizedDescription }
  }
}

private struct TranslationCard: View {
  let title: String, source: String, profile: TranslationProfile?, configure: () -> Void,
    close: () -> Void
  @State private var result: TranslationResult?
  @State private var issue = ""
  @AppStorage("translationZoom") private var zoom = 100
  @State private var copyTitle = "复制译文"
  func language(_ code: String?) -> String {
    guard let code, !code.isEmpty else { return "自动识别" }
    return ["zh-Hans": "简体中文", "zh": "中文", "en": "English", "ja": "日本語"][code] ?? code
  }
  var body: some View {
    VStack(alignment: .leading, spacing: 12) {
      HStack {
        Label(title, systemImage: "character.book.closed.fill").font(.title3.bold())
        Spacer()
        if profile != nil {
          Button("−") { zoom = max(70, zoom - 10) }.disabled(zoom <= 70)
          Button("\(zoom)%") { zoom = 100 }.buttonStyle(.plain).frame(width: 44)
          Button("+") { zoom = min(160, zoom + 10) }.disabled(zoom >= 160)
        }
        Button(action: close) { Image(systemName: "xmark.circle.fill").font(.title2) }.buttonStyle(
          .plain
        ).foregroundStyle(.secondary)
      }
      if let profile {
        Text(language(result?.source) + "  →  " + language(profile.language(source)))
          .foregroundStyle(.secondary)
        box(source, 100, false)
        box(issue.isEmpty ? (result?.error ?? result?.text ?? "正在翻译…") : issue, 165, true)
        HStack {
          Text(profile.name + " · " + (result?.status ?? "在线翻译")).lineLimit(1).font(.callout)
            .foregroundStyle(.secondary)
          Spacer()
          Button("设置", action: configure)
          Button(copyTitle) {
            if let text = result?.text, !text.isEmpty {
              let revision = NSPasteboard.general.changeCount
              copyTitle = "复制中…"
              DispatchQueue.global(qos: .userInitiated).async {
                let board = NSPasteboard.general
                var ok = false
                if revision == board.changeCount {
                  board.clearContents()
                  ok = board.setString(text, forType: .string)
                }
                let label = ok ? "已复制" : "重试复制"
                DispatchQueue.main.async { copyTitle = label }
              }
            }
          }.buttonStyle(.borderedProminent).disabled(result?.text.isEmpty != false)
        }
      } else {
        Text(source).fixedSize(horizontal: false, vertical: true)
        HStack {
          Spacer()
          if title == "翻译配置待授权" || title == "请先配置翻译接口" || title == "划词翻译已关闭" {
            Button("去配置", action: configure).buttonStyle(.borderedProminent)
          } else {
            Button("关闭", action: close)
          }
        }
      }
    }.padding(19).frame(width: 440).background(
      .regularMaterial, in: RoundedRectangle(cornerRadius: 16)
    )
    .task {
      guard let profile else { return }
      do { result = try await profile.translate(source) } catch {
        issue = error.localizedDescription
      }
    }
  }
  func box(_ text: String, _ height: CGFloat, _ highlight: Bool) -> some View {
    ScrollView {
      Text(text).font(
        .system(
          size: (highlight ? 17 : 14) * CGFloat(zoom) / 100, weight: highlight ? .medium : .regular)
      ).textSelection(.enabled)
        .frame(maxWidth: .infinity, alignment: .leading)
    }.frame(height: height).padding(10).background(
      (highlight ? Color.blue : Color.secondary).opacity(0.09),
      in: RoundedRectangle(cornerRadius: 9))
  }
}

final class TranslationPopup {
  private var panel: NSPanel?
  private var monitor: Any?
  var configure: () -> Void = {}
  func close() {
    if let monitor {
      NSEvent.removeMonitor(monitor)
      self.monitor = nil
    }
    panel?.orderOut(nil)
    panel?.contentView = nil
    panel = nil
  }
  func show(_ title: String, _ text: String, _ profile: TranslationProfile? = nil) {
    close()
    let view = NSHostingView(
      rootView: TranslationCard(
        title: title, source: text, profile: profile,
        configure: { [weak self] in
          self?.close()
          self?.configure()
        }, close: { [weak self] in self?.close() }))
    let point = NSEvent.mouseLocation
    let frame =
      NSScreen.screens.first { $0.frame.contains(point) }?.visibleFrame
      ?? NSScreen.main!.visibleFrame
    let size = view.fittingSize
    let rect = CGRect(
      x: max(frame.minX, min(point.x + 12, frame.maxX - size.width)),
      y: max(frame.minY, min(point.y - size.height - 12, frame.maxY - size.height)),
      width: size.width, height: size.height)
    let w = NSPanel(
      contentRect: rect, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered,
      defer: false)
    w.backgroundColor = .clear
    w.isOpaque = false
    w.level = .floating
    w.isMovableByWindowBackground = true
    w.hidesOnDeactivate = false
    w.collectionBehavior = [.fullScreenAuxiliary, .canJoinAllSpaces]
    w.contentView = view
    w.orderFrontRegardless()
    panel = w
    monitor = NSEvent.addGlobalMonitorForEvents(matching: [
      .leftMouseDown, .rightMouseDown, .keyDown,
    ]) { [weak self] e in
      if e.type != .keyDown || e.keyCode == 53 { self?.close() }
    }
  }
  func translate(_ pid: pid_t, _ origin: CGPoint, _ current: TranslationProfile?) {
    guard let profile = current else {
      show("翻译配置待授权", "请打开划词翻译，点击「授权读取配置」。")
      return
    }
    do {
      guard profile.enabled else {
        show("划词翻译已关闭", "请在翻译设置中启用该功能。")
        return
      }
      _ = try profile.request("Hello")
    } catch {
      show("请先配置翻译接口", error.localizedDescription)
      return
    }
    guard let text = selectedWebText(pid, at: origin) else {
      show("无法读取网页选区", "请在选中文字的网页或输入框内执行翻译手势。密码框和浏览器工具栏不支持翻译。")
      return
    }
    guard !text.isEmpty else {
      show("尚未选中文字", "请先选中网页或输入框中的文字，再执行翻译手势。")
      return
    }
    guard text.utf16.count <= 2048 else {
      show("选区过长", "单次最多翻译 2048 个字符。")
      return
    }
    guard NSWorkspace.shared.frontmostApplication?.processIdentifier == pid else { return }
    show("划词翻译", text, profile)
  }
}
