import Cocoa
import SwiftUI
import UniformTypeIdentifiers

private let presets = [
  ("Google Chrome", "com.google.Chrome"), ("Microsoft Edge", "com.microsoft.edgemac"),
  ("Safari", "com.apple.Safari"), ("Firefox", "org.mozilla.firefox"),
  ("Brave", "com.brave.Browser"),
  ("Vivaldi", "com.vivaldi.Vivaldi"), ("Opera", "com.operasoftware.Opera"),
  ("Opera GX", "com.operasoftware.OperaGX"),
  ("Arc", "company.thebrowser.Browser"), ("Chromium", "org.chromium.Chromium"),
  ("Waterfox", "net.waterfox.waterfox"), ("LibreWolf", "io.gitlab.librewolf-community"),
  ("Zen", "app.zen-browser.zen"), ("Chrome Beta", "com.google.Chrome.beta"),
]
func browserEnabled(_ app: NSRunningApplication) -> Bool {
  let prefs = UserDefaults.standard
  if let id = app.bundleIdentifier, presets.contains(where: { $0.1 == id }) {
    return prefs.bool(forKey: id)
  }
  return (prefs.stringArray(forKey: "browserPaths") ?? []).contains(app.bundleURL?.path ?? "")
}
struct BrowserSettings: View {
  @State var paths = UserDefaults.standard.stringArray(forKey: "browserPaths") ?? []
  var body: some View {
    VStack(alignment: .leading, spacing: 16) {
      Text("浏览器").font(.title.bold())
      Text("Chrome 和 Edge 为主要适配对象。其他浏览器的标签栏、拖动和选区识别可能受限。").foregroundStyle(.secondary).fixedSize(
        horizontal: false, vertical: true)
      LazyVGrid(
        columns: [
          GridItem(.flexible(), alignment: .leading), GridItem(.flexible(), alignment: .leading),
        ], spacing: 16
      ) {
        ForEach(presets, id: \.1) { name, id in
          BrowserToggle(name: name, enabled: AppStorage(wrappedValue: false, id))
        }
      }
      .padding(18).background(.background, in: RoundedRectangle(cornerRadius: 12))
      Text("其他应用").font(.headline)
      ScrollView {
        if paths.isEmpty { Text("没有添加其他浏览器").foregroundStyle(.secondary) }
        ForEach(paths, id: \.self) { path in
          HStack {
            Text(path).lineLimit(1).truncationMode(.middle)
            Spacer()
            Button("移除") { paths.removeAll { $0 == path } }
          }
        }
      }.frame(height: 82)
      HStack {
        Button("添加浏览器…") {
          let panel = NSOpenPanel()
          panel.allowedContentTypes = [.applicationBundle]
          panel.directoryURL = URL(fileURLWithPath: "/Applications")
          guard panel.runModal() == .OK, let url = panel.url,
            let id = Bundle(url: url)?.bundleIdentifier, id != Bundle.main.bundleIdentifier
          else { return }
          if presets.contains(where: { $0.1 == id }) {
            UserDefaults.standard.set(true, forKey: id)
          } else if !paths.contains(url.path) {
            paths.append(url.path)
          }
        }
        Spacer()

      }
    }.onChange(of: paths) { UserDefaults.standard.set($0, forKey: "browserPaths") }.padding(24)
      .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
  }
}
private struct BrowserToggle: View {
  let name: String
  @AppStorage var enabled: Bool
  init(name: String, enabled: AppStorage<Bool>) {
    self.name = name
    self._enabled = enabled
  }
  var body: some View { Toggle(name, isOn: $enabled) }
}
struct GesturePad: View {
  @Binding var draft: String
  let threshold: Double
  @State private var stroke: Stroke?
  @State private var path = Path()
  @State private var overflow = false
  var body: some View {
    ZStack {
      RoundedRectangle(cornerRadius: 12).fill(Color.blue.opacity(0.07))
      if stroke == nil { Text(overflow ? "超过 8 段，请重画" : "按住左键在这里绘制").foregroundStyle(.secondary) }
      path.stroke(Color.blue, style: StrokeStyle(lineWidth: 3, lineCap: .round, lineJoin: .round))
    }.frame(height: 185).clipped().contentShape(Rectangle())
      .gesture(
        DragGesture(minimumDistance: 2).onChanged { event in
          if stroke == nil {
            stroke = Stroke(anchor: event.startLocation)
            path = Path()
            path.move(to: event.startLocation)
          }
          path.addLine(to: event.location)
          stroke?.add(event.location, threshold: threshold)
          overflow = stroke?.overflow ?? false
          draft = overflow ? "" : stroke?.directions ?? ""
        }.onEnded { _ in
          stroke = nil
          path = Path()
        })
  }
}

// Keep the hit target and text baseline identical for every button state.
struct SettingsButton: ButtonStyle {
  var primary = false
  @Environment(\.isEnabled) var enabled
  func makeBody(configuration: Configuration) -> some View {
    configuration.label.lineLimit(1).padding(.horizontal, 10).frame(height: 27)
      .foregroundStyle(primary ? Color.white : Color.primary)
      .background(
        primary ? Color.accentColor : Color(nsColor: .controlBackgroundColor),
        in: RoundedRectangle(cornerRadius: 6)
      )
      .overlay(RoundedRectangle(cornerRadius: 6).strokeBorder(Color.primary.opacity(0.13)))
      .contentShape(Rectangle())
      .opacity(!enabled ? 0.42 : configuration.isPressed ? 0.69 : 1)
  }
}
