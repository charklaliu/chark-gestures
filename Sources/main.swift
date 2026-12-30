import Cocoa
import SwiftUI

struct SettingsView: View {
  @ObservedObject var engine: Engine
  @StateObject var updater = Updater()
  @AppStorage("background") var background = false
  @AppStorage("bookmarkTabs") var bookmarkTabs = true
  @AppStorage("tabs") var tabs = true
  @AppStorage("pageDrags") var pageDrags = true
  @AppStorage("plus") var plus = true
  @AppStorage("visual") var visual = true
  @AppStorage("distance") var distance = 20.0
  @State var editing: String?
  @State var draft = ""
  @State var selection = "刷新"
  @State var adding = false
  @State var reset = false

  enum Page: String, CaseIterable {
    case general = "常规"
    case gestures = "手势动作"
    case browsers = "浏览器"
    case translation = "划词翻译"
    case about = "关于"
    var symbol: String {
      switch self {
      case .general: return "slider.horizontal.3"
      case .gestures: return "arrow.turn.down.right"
      case .browsers: return "globe"
      case .translation: return "character.book.closed"
      case .about: return "info.circle"
      }
    }
  }
  @State var page = Page.general
  @State private var loadedTranslation = false
  var body: some View {
    HStack(spacing: 0) {
      VStack(alignment: .leading, spacing: 4) {
        HStack(spacing: 8) {
          Image(nsImage: NSApp.applicationIconImage).resizable().frame(width: 36, height: 36)
          Text("Chark Gestures").font(.headline)
        }.padding(.bottom, 18)
        ForEach(Page.allCases, id: \.self) { item in
          Button {
            page = item
          } label: {
            HStack(spacing: 10) {
              Image(systemName: item.symbol).frame(width: 20).foregroundStyle(Color.accentColor)
              Text(item.rawValue)
              Spacer()
            }.padding(.horizontal, 10).frame(height: 36)
              .background(
                page == item ? Color.accentColor.opacity(0.14) : Color.clear,
                in: RoundedRectangle(cornerRadius: 7)
              )
              .contentShape(Rectangle())
          }.buttonStyle(.plain).accessibilityAddTraits(page == item ? .isSelected : [])
        }
        Spacer()
        Toggle("启用手势", isOn: $engine.enabled).toggleStyle(.switch).frame(height: 38)
        Divider()
        HStack {
          Button("后台运行") { NSApp.mainWindow?.performClose(nil) }.help("关闭设置并隐藏 Dock 图标 (⌘W)")
          Spacer()
          Button("退出") { NSApp.terminate(nil) }.help("退出 Chark Gestures (⌘Q)")
        }.padding(.top, 10)
      }.padding(14).padding(.vertical, 8).frame(width: 194)
        .background(Color(nsColor: .controlBackgroundColor).opacity(0.5))
      Divider()
      ZStack {
        switch page {
        case .general: general
        case .gestures:
          if adding { editor } else { gestures }
        case .browsers: BrowserSettings()
        case .translation: Color.clear
        case .about:
          VStack(spacing: 14) {
            Image(nsImage: NSApp.applicationIconImage).resizable().frame(width: 108, height: 108)
            Text("Chark Gestures").font(.largeTitle.bold())
            Text("v" + version + "   ·   作者 chark").foregroundStyle(.secondary)
            Button {
              Task { await updater.check() }
            } label: {
              Text(updater.busy ? "正在检查…" : "检查更新").frame(width: 100)
            }.disabled(updater.busy)
          }
        }
        if loadedTranslation || page == .translation {
          TranslationSettings(engine: engine)
            .onAppear { loadedTranslation = true }
            .opacity(page == .translation ? 1 : 0).allowsHitTesting(page == .translation)
            .accessibilityHidden(page != .translation).disabled(page != .translation)
        }
      }.frame(maxWidth: .infinity, maxHeight: .infinity)
    }.frame(width: 1015, height: 660).buttonStyle(SettingsButton())
      .background(Color(nsColor: .windowBackgroundColor))
      .onChange(of: engine.translationSettings) { open in
        if open {
          page = .translation
          engine.translationSettings = false
        }
      }
  }
  func option(_ name: String, _ value: Binding<Bool>, _ note: String = "") -> some View {
    HStack {
      VStack(alignment: .leading, spacing: 4) {
        Text(name)
        if !note.isEmpty { Text(note).font(.callout).foregroundStyle(.secondary) }
      }
      Spacer()
      Toggle(name, isOn: value).labelsHidden().toggleStyle(.switch)
    }.frame(minHeight: 42)
  }
  var general: some View {
    ScrollView {
      VStack(alignment: .leading, spacing: 16) {
        Text("常规").font(.title.bold())
        if !engine.active {
          HStack {
            Label("需要辅助功能权限才能识别鼠标手势", systemImage: "lock.shield")
            Spacer()
            Button("打开系统设置") {
              NSWorkspace.shared.open(
                URL(
                  string:
                    "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility")!
              )
            }.buttonStyle(SettingsButton(primary: true))
          }.padding(12).background(
            Color.orange.opacity(0.12), in: RoundedRectangle(cornerRadius: 12))
        }

        Text("运行方式").font(.headline)
        VStack(spacing: 8) {
          option("启动时隐藏设置窗口", $background)
          Divider()
          option("兼容远程鼠标输入", $engine.remoteInput, "通过 RustDesk 等工具控制这台 Mac 时，识别远程拖动。")
        }.padding(.horizontal, 16).padding(.vertical, 10).background(
          .background, in: RoundedRectangle(cornerRadius: 12))
        Text("鼠标操作").font(.headline)
        VStack(spacing: 8) {
          option("点击 Chrome 书签时切换到新标签页", $bookmarkTabs, "适用于书签栏和文件夹中的网址，保留当前页面。")
          Divider()
          option("右击标签关闭该页", $tabs)
          Divider()
          option("右击新建标签按钮", $plus, "打开剪贴板中的网址，或搜索其中的文字。")
          Divider()
          option("拖动链接与划词搜索", $pageDrags, "拖动链接直接打开，向任意方向拖动选中文字进行搜索。")
          Divider()
          option("显示轨迹和居中提示", $visual)
          Divider()
          HStack {
            Text("触发距离")
            Spacer()
            Slider(value: $distance, in: 10...50, step: 2).frame(width: 220)
            Text("\(Int(distance)) pt").monospacedDigit().frame(width: 58, alignment: .trailing)
          }.frame(height: 38)
        }.padding(.horizontal, 16).padding(.vertical, 10).background(
          .background, in: RoundedRectangle(cornerRadius: 12))
        Text("按住右键滚动可切换标签页，按住 Shift 右击可打开原生菜单。").font(.callout).foregroundStyle(.secondary)
      }.padding(24)
    }
  }
  var gestures: some View {
    VStack(spacing: 10) {
      HStack {
        Text("手势动作").font(.title.bold())
        Spacer()
        Button("恢复默认") { reset = true }.confirmationDialog(
          "恢复内置手势？其他自定义手势会保留。", isPresented: $reset
        ) {
          Button("恢复默认", role: .destructive) {
            engine.bindings.merge(defaults) { _, new in new }
          }
        }
        Button("添加手势") {
          editing = nil
          draft = ""
          selection = "刷新"
          adding = true
        }.buttonStyle(SettingsButton(primary: true))
      }
      ScrollView {
        VStack(spacing: 0) {
          ForEach(engine.bindings.keys.sorted { ($0.count, $0) < ($1.count, $1) }, id: \.self) {
            d in
            HStack {
              Button {
                editing = d
                draft = d
                selection = engine.bindings[d] ?? "刷新"
                adding = true
              } label: {
                Text(d).font(.system(size: 19, weight: .bold)).foregroundStyle(.blue).lineLimit(1)
                  .minimumScaleFactor(0.6).frame(minWidth: 72, alignment: .leading).contentShape(
                    Rectangle())
              }.buttonStyle(.plain).help("点击重画")
              Spacer()
              Picker(
                "",
                selection: Binding(
                  get: { engine.bindings[d] ?? "禁用" }, set: { engine.bindings[d] = $0 })
              ) {
                ForEach(actions, id: \.self) { Text($0) }
              }.labelsHidden().frame(width: 158)
              Button {
                engine.bindings.removeValue(forKey: d)
              } label: {
                Image(systemName: "minus.circle")
              }.buttonStyle(.plain).foregroundStyle(.secondary)
            }.padding(.vertical, 6)
            Divider()
          }
        }.padding(.trailing, 8)
      }
    }.padding(18).background(.background, in: RoundedRectangle(cornerRadius: 16))
      .padding(22)
  }
  var editor: some View {
    VStack(spacing: 18) {
      Text(editing == nil ? "添加手势" : "修改手势").font(.title2.bold())
      GesturePad(draft: $draft, threshold: distance)
      Text(draft.isEmpty ? "按顺序选择方向" : draft).font(.title2).foregroundStyle(.blue)
      HStack {
        ForEach(["←", "↑", "↓", "→"], id: \.self) { d in
          Button(d) { draft += d }.disabled(draft.hasSuffix(d) || draft.count >= Stroke.limit)
        }
        Button("撤销") { draft.removeLast() }.disabled(draft.isEmpty)
      }
      Picker("执行动作", selection: $selection) { ForEach(actions, id: \.self) { Text($0) } }
      Text(draft != editing && engine.bindings[draft] != nil ? "此手势已存在，可在列表中修改。" : "最多 8 个方向")
        .foregroundStyle(.secondary)
      HStack {
        Button("取消") { adding = false }
        Button("保存") {
          if let editing, editing != draft { engine.bindings.removeValue(forKey: editing) }
          engine.bindings[draft] = selection
          adding = false
        }.disabled(draft.isEmpty || (draft != editing && engine.bindings[draft] != nil))
          .buttonStyle(
            SettingsButton(primary: true))
      }
    }.padding(26).frame(maxWidth: 500)
  }
}

private let reopenName = Notification.Name("cn.charkla.CharkGestures.showSettings")

class Delegate: NSObject, NSApplicationDelegate, NSMenuDelegate, NSWindowDelegate {
  private func installMenus() {
    let bar = NSMenu()
    func submenu(_ title: String) -> NSMenu {
      let item = NSMenuItem()
      let menu = NSMenu(title: title)
      bar.addItem(item)
      item.submenu = menu
      return menu
    }
    let application = submenu("Chark Gestures")
    application.addItem(withTitle: "手势设置…", action: #selector(show), keyEquivalent: ",").target =
      self
    application.addItem(.separator())
    application.addItem(
      withTitle: "隐藏 Chark Gestures", action: #selector(NSApplication.hide(_:)), keyEquivalent: "h"
    ).target = NSApp
    application.addItem(
      withTitle: "退出 Chark Gestures", action: #selector(NSApplication.terminate(_:)),
      keyEquivalent: "q"
    ).target = NSApp
    let file = submenu("文件")
    file.addItem(
      withTitle: "关闭设置并在后台运行", action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w"
    ).target = window
    let edit = submenu("编辑")
    for (name, action, key) in [
      ("剪切", "cut:", "x"), ("复制", "copy:", "c"), ("粘贴", "paste:", "v"), ("全选", "selectAll:", "a"),
    ] {
      edit.addItem(withTitle: name, action: Selector(action), keyEquivalent: key)
    }
    NSApp.mainMenu = bar
  }
  func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { false }
  func windowWillClose(_ notification: Notification) {
    DispatchQueue.main.async { [weak self] in
      guard let self, !self.window.isVisible else { return }
      NSApp.setActivationPolicy(.accessory)
    }
  }
  @objc func receiveReopen(_ notification: Notification) {
    DispatchQueue.main.async { self.show() }
  }
  func menuWillOpen(_ menu: NSMenu) {
    menu.item(at: 1)?.title = engine.enabled ? "暂停手势" : "启用手势"
    menu.item(at: 2)?.title = engine.listenerSummary
  }
  let engine = Engine()
  var window: NSWindow!
  var status: NSStatusItem!
  func applicationDidFinishLaunching(_ notification: Notification) {
    let prefs = UserDefaults.standard
    prefs.register(defaults: [
      "bookmarkTabs": true, "pageDrags": true, "tabs": true, "plus": true, "visual": true,
      "distance": 20.0,
      "com.google.Chrome": true,
      "com.microsoft.edgemac": true,
    ])
    status = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
    status.button?.image = NSImage(
      systemSymbolName: "arrow.turn.down.right", accessibilityDescription: "Chark Gestures")
    let menu = NSMenu()
    menu.delegate = self
    menu.addItem(withTitle: "手势设置…", action: #selector(show), keyEquivalent: ",").target = self
    menu.addItem(withTitle: "暂停手势", action: #selector(pause(_:)), keyEquivalent: "").target = self
    menu.addItem(withTitle: engine.listenerSummary, action: nil, keyEquivalent: "")
    menu.addItem(.separator())
    menu.addItem(
      withTitle: "退出 Chark Gestures", action: #selector(NSApplication.terminate(_:)),
      keyEquivalent: "q")
    status.menu = menu
    window = NSWindow(
      contentViewController: NSHostingController(rootView: SettingsView(engine: engine)))
    window.styleMask = [.titled, .closable, .miniaturizable]
    window.title = "Chark Gestures"
    window.isReleasedWhenClosed = false
    window.delegate = self
    window.center()
    installMenus()
    DistributedNotificationCenter.default().addObserver(
      self, selector: #selector(receiveReopen(_:)), name: reopenName, object: nil,
      suspensionBehavior: .deliverImmediately)
    engine.popup.configure = { [weak self] in
      self?.show()
      self?.engine.translationSettings = true
    }
    engine.start()
    if !prefs.bool(forKey: "background") || !engine.active { show() }
    let monitor = Timer.scheduledTimer(withTimeInterval: 2, repeats: true) { [weak self] _ in
      self?.engine.checkListener()
    }
    monitor.tolerance = 0.5
  }
  func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool
  {
    show()
    return true
  }
  @objc func show() {
    if NSApp.activationPolicy() != .regular { NSApp.setActivationPolicy(.regular) }
    if window.isMiniaturized { window.deminiaturize(nil) }
    window.makeKeyAndOrderFront(nil)
    NSApp.activate(ignoringOtherApps: true)
  }
  @objc func pause(_ sender: NSMenuItem) {
    engine.enabled.toggle()
    sender.title = engine.enabled ? "暂停手势" : "启用手势"
  }
}
// One event tap per user, including copies opened from other directories.
// The kernel releases the lock on exit, including a crash.
let lockPath = FileManager.default.temporaryDirectory.appendingPathComponent(
  "cn.charkla.CharkGestures.lock")
let lockFD = open(lockPath.path, O_CREAT | O_RDWR | O_CLOEXEC | O_NOFOLLOW, 0o600)
if lockFD >= 0 && flock(lockFD, LOCK_EX | LOCK_NB) == -1 && errno == EWOULDBLOCK {
  DistributedNotificationCenter.default().postNotificationName(
    reopenName, object: nil, userInfo: nil, deliverImmediately: true)
  exit(0)
}
let app = NSApplication.shared
let delegate = Delegate()
app.delegate = delegate
app.setActivationPolicy(.accessory)
app.run()
