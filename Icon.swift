import Cocoa

let dir = "build/AppIcon.iconset/"
for n in [16, 32, 128, 256, 512] {
  for scale in 1...2 {
    let size = n * scale
    let rep = NSBitmapImageRep(
      bitmapDataPlanes: nil, pixelsWide: size, pixelsHigh: size, bitsPerSample: 8,
      samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB,
      bytesPerRow: 0, bitsPerPixel: 0)!
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
    let transform = NSAffineTransform()
    transform.scale(by: CGFloat(size) / 1024)
    transform.concat()
    let box = NSBezierPath(
      roundedRect: NSRect(x: 90, y: 90, width: 844, height: 844), xRadius: 195, yRadius: 195)
    NSGradient(
      starting: NSColor(red: 0.13, green: 0.73, blue: 1, alpha: 1),
      ending: NSColor(red: 0.17, green: 0.19, blue: 0.86, alpha: 1))!.draw(in: box, angle: -65)
    NSColor.white.setStroke()
    let path = NSBezierPath()
    path.move(to: .init(x: 325, y: 581))
    path.curve(
      to: .init(x: 465, y: 392), controlPoint1: .init(x: 325, y: 440),
      controlPoint2: .init(x: 363, y: 392))
    path.line(to: .init(x: 715, y: 392))
    path.move(to: .init(x: 590, y: 530))
    path.line(to: .init(x: 730, y: 392))
    path.line(to: .init(x: 590, y: 254))
    path.lineWidth = 80
    path.lineCapStyle = .round
    path.lineJoinStyle = .round
    path.stroke()
    NSColor.white.setFill()
    NSBezierPath(ovalIn: .init(x: 258, y: 667, width: 134, height: 134)).fill()
    NSGraphicsContext.current = nil
    try rep.representation(using: .png, properties: [:])!.write(
      to: URL(fileURLWithPath: dir + "icon_\(n)x\(n)" + (scale == 2 ? "@2x" : "") + ".png"))
  }
}
