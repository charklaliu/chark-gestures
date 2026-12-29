# CharkGestures

**Your browser, your gestures.** Lightweight, native mouse gestures without a browser extension.

[简体中文](README.md) · [Build guide](BUILD.md) · [Changelog](CHANGELOG.md)

CharkGestures is a standalone desktop utility for browser power users. It runs in the Windows system tray and provides customizable right-button gestures, link dragging, selected-text search, tab-bar shortcuts, and selection translation.

## Highlights

- Perform browser actions with configurable direction sequences and a visible gesture trail.
- Open dragged links in new tabs instead of replacing the current address.
- Search selected text directly, without Ctrl.
- Close tabs or open a URL/search from the tab bar in supported browsers.
- Translate selected text with a configurable circular gesture, clockwise or counterclockwise.
- Bring your own HTTP/HTTPS translation API: JSON or raw POST, optional headers, configurable response path.
- Scroll long translations independently, copy results, dismiss the popup, and zoom in 10% steps.
- Keep settings locally between upgrades; translation credentials are protected with Windows DPAPI.

## Getting started

Windows x64 and .NET Framework 4.8 are required. Download the executable from [GitHub Releases](https://github.com/charklaliu/chark-gestures/releases), exit the old tray process, and start the new executable. Enable your browser in Settings. If a remote desktop sends injected mouse events, opt in to remote mouse input compatibility. The tray menu offers listener counters and manual listener restart.

Chrome and Edge are the primary tested browsers. Fourteen browser presets and manual compatible executable paths are available; not every advanced feature has been tested for every browser. The macOS edition is maintained separately and is not included in this prepared Windows snapshot.

For translation, configure a trusted API endpoint. Your selected text is sent to that endpoint when translation is requested. Prefer HTTPS and avoid confidential text.

![Gesture trail example](docs/trail-preview.png)

## Build and releases

See [BUILD.md](BUILD.md). This candidate provides a single executable and a ZIP. The default update source is GitHub Releases; a configurable domestic HTTPS update source is also available. Automatic updates require a valid release signature. Unsigned GitHub releases must be reviewed and downloaded manually. Windows Authenticode signing is not yet provided.

## License

The Windows source is licensed under the [MIT License](LICENSE). Third-party Bouncy Castle license: [MIT](BouncyCastle-LICENSE.md).
