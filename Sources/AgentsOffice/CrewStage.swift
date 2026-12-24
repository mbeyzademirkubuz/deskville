import AppKit
import OfficeCore

private struct Loop { let frames: [CGImage]; let seconds: Double }

/// Ofis önde değilken ekranda takılan ekibi gösterir; her karakter kendi küçük penceresindedir (`Doll`).
/// Ne yapacaklarına `Crew` karar verir, resimleri `Web/crew.js` çizer.
final class CrewStage: NSObject, NSMenuDelegate {
    enum Request { case chat(String), office, hide }

    /// Sayfada bir betik çalıştırır ve sonucunu ana iş parçacığında döner.
    private let ask: (String, [String: Any], @escaping (Any?) -> Void) -> Void
    private let request: (Request) -> Void

    private var crew = Crew()
    private var screen: NSScreen?
    private var timer: Timer?
    private var dolls: [String: Doll] = [:]
    /// Resimler; istenip henüz gelmeyenler boştur.
    private var art: [String: [String: Loop]] = [:]
    private var lastMouse = NSPoint.zero
    private var hovered: String?
    private var pressed: (id: String, at: NSPoint)?
    private var carrying = false
    /// Sağ tık menüsü açık olan; menü kapanana kadar yerinde durur.
    private var menuFor: String?

    /// Farenin ekrandaki yeri; denemede elle verilir.
    var pointer: () -> NSPoint = { NSEvent.mouseLocation }

    /// Ekranda mılar? Ofis öndeyken ve ayar kapalıyken hayır.
    var isOut = false {
        didSet {
            guard isOut != oldValue else { return }
            crew.vanish()
            clear()
            if isOut { tick() } else { timer?.invalidate(); timer = nil }
        }
    }

    init(ask: @escaping (String, [String: Any], @escaping (Any?) -> Void) -> Void, request: @escaping (Request) -> Void) {
        self.ask = ask
        self.request = request
        super.init()
        NotificationCenter.default.addObserver(forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main) { [weak self] _ in self?.screensChanged() }
    }

    /// macOS bunu parlaklık ya da renk değişince de saniyede onlarca kez yollar. Bulundukları ekran duruyorsa kimse kaybolmaz; boyu değiştiyse yeni yerlerine yürürler.
    private func screensChanged() {
        guard let old = screen else { return }
        screen = NSScreen.screens.first { Self.number($0) == Self.number(old) }
        if screen == nil {
            crew.vanish()
            clear()
        }
    }

    private static func number(_ screen: NSScreen) -> NSNumber? { screen.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber }

    private var now: Double { ProcessInfo.processInfo.systemUptime * 1000 }

    func look(_ agents: [OfficeAgent]) {
        guard isOut else { return }
        crew.look(agents, now: now, clock: Date().timeIntervalSince1970 * 1000)
    }

    private func clear() {
        dolls.values.forEach { $0.leave() }
        (dolls, screen, hovered, pressed, carrying, menuFor) = ([:], nil, nil, nil, false, nil)
    }

    // MARK: Döngü

    private func tick() {
        guard isOut else { return }
        let next = Timer(timeInterval: advance(), repeats: false) { [weak self] _ in self?.tick() }
        RunLoop.main.add(next, forMode: .common) // sürüklerken ve menü açıkken de sürsün
        timer = next
    }

    /// Bir adım ilerletir; bir sonraki adıma kadar geçecek süreyi döner.
    private func advance() -> Double {
        if dolls.isEmpty || screen == nil { screen = NSScreen.main ?? NSScreen.screens.first }
        guard let screen else { return 0.5 }
        let area = screen.visibleFrame
        point()
        let figures = crew.step(now: now, width: area.width, hovered: hovered)
        for figure in figures {
            let id = figure.who.id
            let doll = dolls[id] ?? Doll(stage: self)
            dolls[id] = doll
            if !(carrying && pressed?.id == id) { doll.stand(at: figure.x, in: area, of: screen) }
            if let loops = art[id] { doll.draw(figure, loops) } else { load(figure.who) }
        }
        let here = Set(figures.map(\.who.id))
        for (id, doll) in dolls where !here.contains(id) {
            doll.leave()
            dolls[id] = nil
        }
        if art.count > here.count + 6 { art = art.filter { here.contains($0.key) } }
        return figures.isEmpty ? 0.5 : dolls.values.contains { $0.isMoving } ? 1.0 / 30 : 0.1
    }

    /// Fare kimin üstünde? Karakter duran farenin altından geçiyorsa sayılmaz; tıklama alttaki pencereye gider.
    private func point() {
        let mouse = pointer()
        if let kept = pressed?.id ?? menuFor {
            hovered = kept
        } else if hovered.flatMap({ dolls[$0] })?.touches(mouse, card: true) != true {
            let near = mouse == lastMouse ? [] : dolls.filter { $0.value.touches(mouse, card: false) }
            hovered = near.min { abs($0.value.foot - mouse.x) < abs($1.value.foot - mouse.x) }?.key
        }
        lastMouse = mouse
        dolls.forEach { $1.panel.ignoresMouseEvents = $0 != hovered }
    }

    // MARK: Resimler

    private func load(_ who: Crew.Member) {
        art[who.id] = [:] // aynı anda ikinci kez istenmesin
        ask("return office.figure(id, robot)", ["id": who.id, "robot": who.robot ?? ""]) { [weak self] answer in
            guard let poses = answer as? [String: [String: Any]] else { self?.art[who.id] = nil; return }
            var known: [String: CGImage] = [:] // duruşlarda aynı kare çok geçer
            self?.art[who.id] = poses.mapValues { pose in
                Loop(frames: (pose["frames"] as? [String] ?? []).compactMap { url in
                    if known[url] == nil { known[url] = Self.image(url) }
                    return known[url]
                }, seconds: (pose["ms"] as? Double ?? 200) / 1000)
            }
        }
    }

    fileprivate func balloon(_ speech: Crew.Speech, _ tone: String, _ done: @escaping (CGImage, NSSize) -> Void) {
        ask("return office.bubble(title, detail, tone)", ["title": speech.title, "detail": speech.detail, "tone": tone]) { answer in
            guard let made = answer as? [String: Any], let image = (made["image"] as? String).flatMap(Self.image),
                  let width = made["width"] as? Double, let height = made["height"] as? Double else { return }
            done(image, NSSize(width: width, height: height))
        }
    }

    private static func image(_ url: String) -> CGImage? {
        guard let comma = url.firstIndex(of: ","), let data = Data(base64Encoded: String(url[url.index(after: comma)...])) else { return nil }
        return NSBitmapImageRep(data: data)?.cgImage
    }

    // MARK: Fare

    private func id(of doll: Doll) -> String? { dolls.first { $0.value === doll }?.key }

    fileprivate func press(_ doll: Doll) { pressed = id(of: doll).map { ($0, pointer()) } }

    fileprivate func drag() {
        guard let pressed, let doll = dolls[pressed.id], let screen else { return }
        let mouse = pointer()
        if !carrying {
            guard hypot(mouse.x - pressed.at.x, mouse.y - pressed.at.y) > 4 else { return }
            carrying = true
            crew.grab(pressed.id)
        }
        doll.hang(from: mouse)
        crew.carry(pressed.id, to: mouse.x - screen.visibleFrame.minX)
    }

    fileprivate func release() {
        defer { (pressed, carrying) = (nil, false) }
        guard let pressed, let doll = dolls[pressed.id] else { return }
        guard carrying else { return choose(pressed.id) }
        let mouse = pointer(), before = screen
        screen = NSScreen.screens.first { $0.frame.contains(mouse) } ?? screen
        guard let area = screen?.visibleFrame else { return }
        doll.fall(to: area)
        crew.drop(pressed.id, at: min(max(mouse.x - area.minX, 30), area.width - 30), width: area.width, elsewhere: screen.map(Self.number) != before.map(Self.number), now: now)
    }

    /// Tıklamak ofistekiyle aynıdır: sohbeti açar. Terminaldeki oturum açılamaz, onun yerine ofis gelir.
    private func choose(_ id: String) {
        guard let openId = dolls[id]?.who?.openId else { return request(.office) }
        request(.chat(openId))
        crew.open(id, now: now)
    }

    fileprivate func menu(_ doll: Doll) -> NSMenu {
        let menu = NSMenu()
        if let who = doll.who, who.openId != nil {
            menu.addItem(withTitle: "Sohbeti Aç", action: #selector(openChat), keyEquivalent: "").representedObject = who.id
        }
        menu.addItem(withTitle: "Ofisi Aç", action: #selector(openOffice), keyEquivalent: "")
        menu.addItem(.separator())
        menu.addItem(withTitle: "Ekranda Gezmesinler", action: #selector(hide), keyEquivalent: "")
        menu.items.forEach { $0.target = self }
        menu.delegate = self
        menuFor = id(of: doll)
        return menu
    }

    func menuDidClose(_ menu: NSMenu) { menuFor = nil }

    @objc private func openChat(_ item: NSMenuItem) { if let id = item.representedObject as? String { choose(id) } }
    @objc private func openOffice() { request(.office) }
    @objc private func hide() { request(.hide) }
}

/// Tek bir karakterin saydam penceresi.
private final class Doll {
    private static let size = NSSize(width: 270, height: 200)
    /// Karakterin ayağı pencerenin neresinde; resimler 60×80 pikseldir ve iki kat büyütülür.
    private static let foot = NSPoint(x: 135, y: 8)

    let panel: NSPanel
    private(set) var who: Crew.Member?
    private unowned let stage: CrewStage
    private let figure = CALayer(), bubble = CALayer(), window = CALayer()
    private var playing = "", speech: Crew.Speech?
    private var walks = false
    /// Yerden yükseklik; bırakılınca düşer.
    private var lift = 0.0, falling = 0.0

    init(stage: CrewStage) {
        self.stage = stage
        panel = NSPanel(contentRect: NSRect(origin: .zero, size: Self.size), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        panel.ignoresMouseEvents = true
        panel.level = .floating
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        let view = DollView(frame: NSRect(origin: .zero, size: Self.size))
        (view.stage, view.doll) = (stage, self)
        view.wantsLayer = true
        panel.contentView = view
        figure.frame = NSRect(x: Self.foot.x - 60, y: 0, width: 120, height: 160)
        figure.magnificationFilter = .nearest
        bubble.isHidden = true
        window.backgroundColor = .black
        window.frame = view.bounds
        view.layer?.mask = window
        [figure, bubble].forEach { view.layer?.addSublayer($0) }
    }

    var foot: Double { panel.frame.minX + Self.foot.x }
    var isMoving: Bool { walks || lift > 0 }

    func leave() { panel.orderOut(nil) }

    // MARK: Yer

    /// Yanda başka bir ekran varsa kenardan taşan kısmı orada görünmez.
    func stand(at x: Double, in area: NSRect, of screen: NSScreen) {
        if lift > 0 {
            falling += 1.6
            lift = max(0, lift - falling)
        }
        let origin = NSPoint(x: (area.minX + x - Self.foot.x).rounded(), y: (area.minY + lift - 4).rounded())
        if origin != panel.frame.origin { panel.setFrameOrigin(origin) }
        cut(to: screen.frame.offsetBy(dx: -origin.x, dy: -origin.y).intersection(NSRect(origin: .zero, size: Self.size)))
    }

    func hang(from mouse: NSPoint) {
        panel.setFrameOrigin(NSPoint(x: mouse.x - Self.foot.x, y: mouse.y - Self.foot.y - 40))
        cut(to: NSRect(origin: .zero, size: Self.size))
    }

    func fall(to area: NSRect) { (lift, falling) = (max(0, panel.frame.minY + 4 - area.minY), 0) }

    private func cut(to frame: NSRect) {
        guard frame != window.frame else { return }
        still { window.frame = frame.isNull ? .zero : frame }
    }

    /// `card`: balonu da say. Kendi halinde konuşanın balonu altındaki pencereyi kapatmasın; yalnızca seni bekleyenin balonu tıklanır.
    func touches(_ point: NSPoint, card: Bool) -> Bool {
        guard panel.isVisible else { return false }
        let at = NSPoint(x: point.x - panel.frame.minX, y: point.y - panel.frame.minY)
        return NSRect(x: Self.foot.x - 24, y: Self.foot.y - 4, width: 48, height: 72).contains(at)
            || ((card || who?.tone == "waiting") && !bubble.isHidden && bubble.frame.contains(at))
    }

    // MARK: Çizim

    func draw(_ shown: Crew.Figure, _ art: [String: Loop]) {
        who = shown.who
        var shown = shown
        if lift > 0 { (shown.pose, shown.pace, shown.says) = (.walk, 2, nil) }
        walks = shown.pose == .walk
        guard let loop = art[shown.pose.rawValue], !loop.frames.isEmpty else { return }
        let key = "\(shown.pose.rawValue) \(shown.pace)"
        still {
            figure.transform = CATransform3DMakeScale(shown.facesRight ? -1 : 1, 1, 1)
            if key != playing {
                playing = key
                play(loop, shown.pace)
            }
        }
        say(shown.says, shown.who.tone)
        if !panel.isVisible { panel.orderFrontRegardless() }
    }

    /// Kareleri ekran sunucusu değiştirir; uygulama boşta kalır.
    private func play(_ loop: Loop, _ pace: Double) {
        figure.removeAllAnimations()
        figure.contents = loop.frames.first
        guard loop.frames.count > 1 else { return }
        let play = CAKeyframeAnimation(keyPath: "contents")
        play.values = loop.frames
        play.calculationMode = .discrete
        play.duration = loop.seconds * Double(loop.frames.count) / pace
        play.repeatCount = .infinity
        play.isRemovedOnCompletion = false
        figure.add(play, forKey: "play")
    }

    private func say(_ next: Crew.Speech?, _ tone: String) {
        guard next != speech else { return }
        speech = next
        guard let next else { return still { bubble.isHidden = true } }
        stage.balloon(next, tone) { [weak self] image, size in
            guard let self, self.speech == next else { return }
            self.still {
                self.bubble.contents = image
                self.bubble.frame = NSRect(x: Self.foot.x - size.width / 2, y: Self.foot.y + 74, width: size.width, height: size.height)
                self.bubble.isHidden = false
            }
            self.panel.orderFrontRegardless() // balonu yanındakilerin arkasında kalmasın
        }
    }

    /// Katman değişiklikleri kendiliğinden canlandırılmasın.
    private func still(_ change: () -> Void) {
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        change()
        CATransaction.commit()
    }
}

private final class DollView: NSView {
    weak var stage: CrewStage?
    weak var doll: Doll?
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func mouseDown(with event: NSEvent) { doll.map { stage?.press($0) } }
    override func mouseDragged(with event: NSEvent) { stage?.drag() }
    override func mouseUp(with event: NSEvent) { stage?.release() }
    override func menu(for event: NSEvent) -> NSMenu? { doll.flatMap { stage?.menu($0) } }
}
