import AppKit
import OfficeCore

/// Ofis önde değilken ekranın altında gezen karakterin saydam penceresi. Ne yapacağına `Stroll` karar verir, resimleri `Web/stroll.js` çizer.
final class StrollWindow: NSObject {
    enum Request { case chat(Stroll.Visitor), office, hide }

    private struct Loop { let frames: [CGImage]; let seconds: Double }

    private static let size = NSSize(width: 270, height: 200)
    /// Karakterin ayağı pencerenin neresinde; resimler 60×80 pikseldir ve iki kat büyütülür.
    private static let foot = NSPoint(x: 135, y: 8)

    private let panel: NSPanel
    private let figure = CALayer(), bubble = CALayer()
    /// Sayfada bir betik çalıştırır ve sonucunu ana iş parçacığında döner.
    private let ask: (String, [String: Any], @escaping (Any?) -> Void) -> Void
    private let request: (Request) -> Void

    private var stroll = Stroll()
    private var screen: NSScreen?
    private var timer: Timer?
    private var scene: Stroll.Scene?
    private var figures: [String: [String: Loop]] = [:]
    private var shownFigure = "", shownSpeech: Stroll.Speech?
    private var lastMouse = NSPoint.zero
    private var hovered = false
    private var pressedAt: NSPoint?
    private var carrying = false
    /// Yerden yükseklik; bırakılınca düşer.
    private var lift = 0.0, falling = 0.0

    /// Farenin ekrandaki yeri; denemede elle verilir.
    var pointer: () -> NSPoint = { NSEvent.mouseLocation }

    /// Gezsin mi? Ofis öndeyken ve ayar kapalıyken hayır.
    var isOut = false {
        didSet {
            guard isOut != oldValue else { return }
            stroll.vanish()
            (carrying, pressedAt, lift, falling, hovered, screen) = (false, nil, 0, 0, false, nil)
            if isOut { tick() } else { timer?.invalidate(); timer = nil; panel.orderOut(nil) }
        }
    }

    init(ask: @escaping (String, [String: Any], @escaping (Any?) -> Void) -> Void, request: @escaping (Request) -> Void) {
        self.ask = ask
        self.request = request
        panel = NSPanel(contentRect: NSRect(origin: .zero, size: Self.size), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        super.init()
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        panel.ignoresMouseEvents = true
        panel.level = .floating
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        let view = StrollView(frame: NSRect(origin: .zero, size: Self.size))
        view.owner = self
        view.wantsLayer = true
        panel.contentView = view
        figure.frame = NSRect(x: Self.foot.x - 60, y: 0, width: 120, height: 160)
        figure.magnificationFilter = .nearest
        [figure, bubble].forEach { view.layer?.addSublayer($0) }
        NotificationCenter.default.addObserver(forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main) { [weak self] _ in
            self?.screen = nil
            self?.stroll.vanish()
        }
    }

    private var now: Double { ProcessInfo.processInfo.systemUptime * 1000 }

    func look(_ agents: [OfficeAgent]) {
        guard isOut else { return }
        stroll.look(agents, now: now)
    }

    // MARK: Döngü

    private func tick() {
        guard isOut else { return }
        if scene == nil || screen == nil { screen = NSScreen.main ?? NSScreen.screens.first }
        guard let area = screen?.visibleFrame else { return }
        let mouse = pointer()
        // Karakter duran farenin altından geçiyorsa durmaz ve tıklamayı kapmaz; fare ona gelirse durur.
        hovered = panel.isVisible && touches(mouse) && (hovered || mouse != lastMouse)
        lastMouse = mouse
        panel.ignoresMouseEvents = !hovered && pressedAt == nil

        scene = stroll.step(now: now, width: area.width, hovered: hovered)
        if var scene {
            if !carrying {
                if lift > 0 {
                    falling += 1.6
                    lift = max(0, lift - falling)
                    (scene.pose, scene.pace, scene.says) = (.walk, 2, nil)
                }
                panel.setFrameOrigin(NSPoint(x: (area.minX + scene.x - Self.foot.x).rounded(), y: (area.minY + lift - 4).rounded()))
            }
            draw(scene)
        } else {
            panel.orderOut(nil)
        }
        let moving = scene.map { $0.pose == .walk } == true || lift > 0
        let next = Timer(timeInterval: scene == nil ? 0.5 : moving ? 1.0 / 30 : 0.1, repeats: false) { [weak self] _ in self?.tick() }
        RunLoop.main.add(next, forMode: .common) // sürüklerken ve menü açıkken de sürsün
        timer = next
    }

    private func touches(_ point: NSPoint) -> Bool {
        let at = NSPoint(x: point.x - panel.frame.minX, y: point.y - panel.frame.minY)
        return NSRect(x: Self.foot.x - 26, y: Self.foot.y - 4, width: 52, height: 76).contains(at) || (!bubble.isHidden && bubble.frame.contains(at))
    }

    // MARK: Çizim

    private func draw(_ scene: Stroll.Scene) {
        let who = scene.visitor
        guard let loops = figures[who.id], !loops.isEmpty else {
            if figures[who.id] == nil { load(who) }
            return panel.orderOut(nil) // resimleri gelene kadar bir öncekinin kılığında görünmesin
        }
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        defer { CATransaction.commit() }
        figure.transform = CATransform3DMakeScale(scene.facesRight ? -1 : 1, 1, 1)
        let key = "\(who.id) \(scene.pose.rawValue) \(scene.pace)"
        if key != shownFigure, let loop = loops[scene.pose.rawValue] {
            shownFigure = key
            figure.removeAllAnimations()
            figure.contents = loop.frames.first
            if loop.frames.count > 1 {
                // Kareleri ekran sunucusu değiştirir; uygulama boşta kalır.
                let play = CAKeyframeAnimation(keyPath: "contents")
                play.values = loop.frames
                play.calculationMode = .discrete
                play.duration = loop.seconds * Double(loop.frames.count) / scene.pace
                play.repeatCount = .infinity
                play.isRemovedOnCompletion = false
                figure.add(play, forKey: "play")
            }
        }
        say(scene.says, who)
        if !panel.isVisible { panel.orderFrontRegardless() }
    }

    private func load(_ who: Stroll.Visitor) {
        if figures.count > 8 { figures = [:] }
        figures[who.id] = [:] // aynı anda ikinci kez istenmesin
        ask("return office.figure(id, robot)", ["id": who.id, "robot": who.robot ?? ""]) { [weak self] answer in
            guard let poses = answer as? [String: [String: Any]] else { self?.figures[who.id] = nil; return }
            self?.figures[who.id] = poses.mapValues { pose in
                Loop(frames: (pose["frames"] as? [String] ?? []).compactMap(Self.image), seconds: (pose["ms"] as? Double ?? 200) / 1000)
            }
            self?.shownFigure = ""
        }
    }

    private func say(_ speech: Stroll.Speech?, _ who: Stroll.Visitor) {
        guard speech != shownSpeech else { return }
        shownSpeech = speech
        guard let speech else { return bubble.isHidden = true }
        let tone = who.mood == .waiting || who.mood == .stuck ? who.mood.rawValue : "calm"
        ask("return office.bubble(title, detail, tone)", ["title": speech.title, "detail": speech.detail, "tone": tone]) { [weak self] answer in
            guard let self, self.shownSpeech == speech, let made = answer as? [String: Any], let image = (made["image"] as? String).flatMap(Self.image),
                  let width = made["width"] as? Double, let height = made["height"] as? Double else { return }
            CATransaction.begin()
            CATransaction.setDisableActions(true)
            self.bubble.contents = image
            self.bubble.frame = NSRect(x: Self.foot.x - width / 2, y: Self.foot.y + 74, width: width, height: height)
            self.bubble.isHidden = false
            CATransaction.commit()
        }
    }

    private static func image(_ url: String) -> CGImage? {
        guard let comma = url.firstIndex(of: ","), let data = Data(base64Encoded: String(url[url.index(after: comma)...])) else { return nil }
        return NSBitmapImageRep(data: data)?.cgImage
    }

    // MARK: Fare

    fileprivate func press() { pressedAt = pointer() }

    fileprivate func drag() {
        guard let start = pressedAt else { return }
        let mouse = pointer()
        if !carrying {
            guard hypot(mouse.x - start.x, mouse.y - start.y) > 4 else { return }
            carrying = true
            stroll.grab()
        }
        panel.setFrameOrigin(NSPoint(x: mouse.x - Self.foot.x, y: mouse.y - Self.foot.y - 40))
    }

    fileprivate func release() {
        defer { pressedAt = nil; carrying = false }
        guard carrying else {
            if pressedAt != nil { choose() }
            return
        }
        let mouse = pointer()
        screen = NSScreen.screens.first { $0.frame.contains(mouse) } ?? screen
        guard let area = screen?.visibleFrame else { return }
        (lift, falling) = (max(0, panel.frame.minY + 4 - area.minY), 0)
        stroll.drop(at: min(max(mouse.x - area.minX, Self.foot.x), area.width - Self.foot.x), now: now)
    }

    /// Tıklamak ofistekiyle aynıdır: sohbeti açar. Terminaldeki oturum açılamaz, onun yerine ofis gelir.
    @objc private func choose() {
        guard let who = scene?.visitor, who.openId != nil else { return request(.office) }
        request(.chat(who))
        stroll.open(now: now)
    }

    fileprivate func menu() -> NSMenu {
        let menu = NSMenu()
        if scene?.visitor.openId != nil { menu.addItem(withTitle: "Sohbeti Aç", action: #selector(choose), keyEquivalent: "") }
        menu.addItem(withTitle: "Ofisi Aç", action: #selector(openOffice), keyEquivalent: "")
        menu.addItem(.separator())
        menu.addItem(withTitle: "Ekranda Gezmesin", action: #selector(hide), keyEquivalent: "")
        menu.items.forEach { $0.target = self }
        return menu
    }

    @objc private func openOffice() { request(.office) }
    @objc private func hide() { request(.hide) }
}

private final class StrollView: NSView {
    weak var owner: StrollWindow?
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func mouseDown(with event: NSEvent) { owner?.press() }
    override func mouseDragged(with event: NSEvent) { owner?.drag() }
    override func mouseUp(with event: NSEvent) { owner?.release() }
    override func menu(for event: NSEvent) -> NSMenu? { owner?.menu() }
}
