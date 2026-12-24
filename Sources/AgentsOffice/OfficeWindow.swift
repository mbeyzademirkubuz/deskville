import AppKit
import OfficeCore
import WebKit

enum Setting {
    static let sound = "sound"
    static let onTop = "onTop"
    static let notify = "notify"
    static let stroll = "stroll"
}

/// Pencere öndeyken olmasa da ilk tıklama karaktere gitsin.
private final class OfficeWebView: WKWebView {
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
}

final class OfficeWindow: NSObject, WKScriptMessageHandler, WKNavigationDelegate {
    private let window: NSWindow
    private let webView: WKWebView
    private let reader = OfficeReader()
    private let queue = DispatchQueue(label: "office.reader", qos: .utility)
    private var timer: DispatchSourceTimer?
    /// Pencere arkada kalınca macOS zamanlayıcıyı uyutmasın, sesler geç gelmesin.
    private let activity = ProcessInfo.processInfo.beginActivity(options: .userInitiatedAllowingIdleSystemSleep, reason: "Oturum durumunu izliyor")
    private lazy var notifier = Notifier { [weak self] in self?.openSession($0) }
    private lazy var crew = CrewStage(ask: { [weak self] in self?.ask($0, $1, $2) }, request: { [weak self] in self?.answer($0) })
    private lazy var updater = Updater(
        show: { [weak self] in self?.call("office.setUpdate(news, busy)", ["news": $0, "busy": $1]) },
        say: { [weak self] in self?.call("office.say(text)", ["text": $0]) })
    private var justUpdated = CommandLine.arguments.contains(Updater.restarted)
    private let store = OfficeStore()
    // Aşağıdakiler yalnızca `queue` üzerinde kullanılır.
    private var lastSent: [OfficeAgent]?
    private var wallet = Wallet()
    private var saved = SavedOffice()
    private var notices = NoticeRules()
    private var records = Records()
    private var lastBoard: Board?
    private var line = WaitingLine()
    /// Seni bekleyen ya da takılan oturumlar; düzelince bildirimi geri çekilir.
    private var troubled: Set<String> = []
    private var waitingCount = 0

    override init() {
        let configuration = WKWebViewConfiguration()
        configuration.mediaTypesRequiringUserActionForPlayback = []
        configuration.websiteDataStore = .nonPersistent()
        webView = OfficeWebView(frame: NSRect(x: 0, y: 0, width: 1100, height: 740), configuration: configuration)
        window = NSWindow(contentRect: webView.frame, styleMask: [.titled, .closable, .miniaturizable, .resizable], backing: .buffered, defer: false)
        super.init()
        queue.sync {
            saved = store.load()
            wallet = Wallet(earned: saved.earned)
            records = saved.records ?? Records()
        }
        configuration.userContentController.add(self, name: "office")
        webView.navigationDelegate = self
        window.title = "Deskville"
        window.contentView = webView
        window.minSize = NSSize(width: 480, height: 360)
        window.isReleasedWhenClosed = false
        window.center()
        window.setFrameAutosaveName("office")
        setOnTop(UserDefaults.standard.bool(forKey: Setting.onTop))
        for change in [NSApplication.didBecomeActiveNotification, NSApplication.didResignActiveNotification] {
            NotificationCenter.default.addObserver(forName: change, object: nil, queue: .main) { [weak self] _ in self?.updateStroll() }
        }
    }

    func show() {
        let web = Self.webFolder
        webView.loadFileURL(web.appendingPathComponent("index.html"), allowingReadAccessTo: web)
        window.makeKeyAndOrderFront(nil)
    }

    private static var webFolder: URL {
        if let bundled = Bundle.main.resourceURL?.appendingPathComponent("Web"),
           FileManager.default.fileExists(atPath: bundled.path) { return bundled }
        return URL(fileURLWithPath: FileManager.default.currentDirectoryPath).appendingPathComponent("Web")
    }

    func setOnTop(_ on: Bool) {
        UserDefaults.standard.set(on, forKey: Setting.onTop)
        window.level = on ? .floating : .normal
        window.collectionBehavior = on ? [.canJoinAllSpaces, .fullScreenPrimary] : [.fullScreenPrimary]
        updateStroll()
    }

    // MARK: Ekrandaki ekip

    func setStroll(_ on: Bool) {
        UserDefaults.standard.set(on, forKey: Setting.stroll)
        updateStroll()
    }

    /// Ofis zaten görünürken ekranda gezmezler: ya uygulama öndedir ya da pencere hep üsttedir.
    private func updateStroll() {
        let inView = NSApp.isActive || (window.level == .floating && window.isVisible && !window.isMiniaturized)
        crew.isOut = timer != nil && UserDefaults.standard.bool(forKey: Setting.stroll) && !inView
    }

    private func answer(_ request: CrewStage.Request) {
        switch request {
        case .chat(let id): openSession(id)
        case .hide: setStroll(false)
        case .office:
            window.deminiaturize(nil)
            window.makeKeyAndOrderFront(nil)
            NSApp.activate(ignoringOtherApps: true)
        }
    }

    func setSound(_ on: Bool) {
        UserDefaults.standard.set(on, forKey: Setting.sound)
        call("office.setSound(value)", ["value": on])
    }

    func setNotify(_ on: Bool) {
        UserDefaults.standard.set(on, forKey: Setting.notify)
        notifier.prepare(on) { [weak self] permission in
            self?.call("office.setNotify(value)", ["value": permission.rawValue])
        }
    }

    /// En uzun süredir bekleyen sohbeti açar; art arda basınca sıradakini.
    func jumpToWaiting() {
        queue.async {
            let agents = self.lastSent ?? []
            let next = self.line.next(agents, now: Date().timeIntervalSince1970 * 1000)
            let inTerminal = agents.contains { $0.parentId == nil && $0.state == .waiting }
            DispatchQueue.main.async {
                if let id = next?.openId { return self.openSession(id) }
                self.call("office.say(text)", ["text": inTerminal ? "Bekleyen oturum terminalde açık, buradan açılamıyor." : "Şu an seni bekleyen yok."])
                if !self.window.occlusionState.contains(.visible) { NSSound.beep() }
            }
        }
    }

    func lookForUpdate() { updater.look(byHand: true) }

    /// Uygulama kapanırken son dakikalar kaybolmasın.
    func saveNow() { queue.sync { persist() } }

    // MARK: Sayfayla konuşma

    func userContentController(_ controller: WKUserContentController, didReceive message: WKScriptMessage) {
        guard let body = message.body as? [String: Any] else { return }
        switch body["type"] as? String {
        case "ready":
            call("office.setSound(value)", ["value": UserDefaults.standard.bool(forKey: Setting.sound)])
            let office = queue.sync { saved }
            call("office.restore(design, earned)", ["design": office.design ?? "", "earned": office.earned])
            setNotify(UserDefaults.standard.bool(forKey: Setting.notify))
            startReading()
            updater.pageIsReady()
            if justUpdated {
                justUpdated = false
                call("office.say(text)", ["text": "Deskville güncellendi."])
            }
        case "update":
            updater.update()
        case "notify":
            if body["settings"] as? Bool == true { Notifier.openSystemSettings() }
            setNotify(body["on"] as? Bool ?? false)
        case "close":
            closeSessions(body["ids"] as? [String] ?? [], evenIfBusy: body["evenIfBusy"] as? Bool ?? false)
        case "jump":
            jumpToWaiting()
        case "sound":
            UserDefaults.standard.set(body["on"] as? Bool ?? false, forKey: Setting.sound)
        case "save":
            if let design = body["design"] as? String { queue.async { self.saved.design = design; self.persist() } }
        case "open":
            if let id = body["id"] as? String { openSession(id) }
        default: break
        }
    }

    private func openSession(_ id: String) {
        guard OfficeReader.isOpenable(id), let url = URL(string: "claude://claude.ai/epitaxy/\(id)") else { return }
        NSWorkspace.shared.open(url)
    }

    private func closeSessions(_ ids: [String], evenIfBusy: Bool) {
        let group = DispatchGroup()
        var report: [String: String] = [:] // yalnızca ana iş parçacığında
        for id in Set(ids) {
            group.enter()
            DispatchQueue.global(qos: .userInitiated).async {
                let result = SessionCloser().close(id, evenIfBusy: evenIfBusy)
                DispatchQueue.main.async { report[id] = result.rawValue; group.leave() }
            }
        }
        group.notify(queue: .main) { self.call("office.closed(report)", ["report": report]) }
    }

    private func call(_ script: String, _ arguments: [String: Any]) { ask(script, arguments) { _ in } }

    private func ask(_ script: String, _ arguments: [String: Any], _ answer: @escaping (Any?) -> Void) {
        webView.callAsyncJavaScript(script, arguments: arguments, in: nil, in: .page) { result in
            if case .failure(let error) = result { NSLog("Ofis sayfası hatası: %@", String(describing: error)) }
            answer(try? result.get())
        }
    }

    private func startReading() {
        timer?.cancel()
        queue.async { self.lastSent = nil; self.lastBoard = nil }
        let timer = DispatchSource.makeTimerSource(queue: queue)
        timer.schedule(deadline: .now(), repeating: 1, leeway: .milliseconds(200))
        timer.setEventHandler { [weak self] in autoreleasepool { self?.readOnce() } }
        timer.resume()
        self.timer = timer
        updateStroll()
    }

    private func readOnce() {
        let agents = reader.snapshot()
        let winners = wallet.tick(agents, now: ProcessInfo.processInfo.systemUptime * 1000)
        let fresh = notices.tick(agents, now: Date().timeIntervalSince1970 * 1000)
        let finished = fresh.filter { $0.kind == .done }.map(\.agent.id)
        let badges = records.tick(agents, finished: finished, now: Date())
        if !winners.isEmpty || !finished.isEmpty || !badges.isEmpty { persist() }
        if !winners.isEmpty {
            let earned = wallet.earned
            DispatchQueue.main.async { self.call("office.earn(winners, earned)", ["winners": winners, "earned": earned]) }
        }
        notify(agents, fresh)
        if agents != lastSent {
            lastSent = agents
            send("office.update(JSON.parse(json))", agents)
        }
        // Sayfa yeni geleni önce kadroya alsın, ekip resmini sonra istesin.
        DispatchQueue.main.async { self.crew.look(agents) }
        let board = records.board
        if board != lastBoard || !badges.isEmpty {
            lastBoard = board
            send("office.records(JSON.parse(json), fresh)", board, ["fresh": badges.map(\.rawValue)])
        }
    }

    private func send(_ script: String, _ value: some Encodable, _ more: [String: Any] = [:]) {
        guard let data = try? JSONEncoder().encode(value) else { return }
        let arguments = more.merging(["json": String(decoding: data, as: UTF8.self)]) { $1 }
        DispatchQueue.main.async { self.call(script, arguments) }
    }

    private func notify(_ agents: [OfficeAgent], _ fresh: [Notice]) {
        let count = agents.filter { $0.parentId == nil && $0.state == .waiting }.count
        let now = Set(agents.filter { ($0.parentId == nil && $0.state == .waiting) || $0.stuckSince != nil }.map { $0.parentId ?? $0.id })
        let settled = troubled.subtracting(now)
        guard now != troubled || count != waitingCount || !fresh.isEmpty else { return }
        troubled = now
        waitingCount = count
        DispatchQueue.main.async {
            NSApp.dockTile.badgeLabel = count > 0 ? String(count) : nil
            if !settled.isEmpty { self.notifier.withdraw(Array(settled)) }
            guard UserDefaults.standard.bool(forKey: Setting.notify) else { return }
            fresh.forEach { self.notifier.post($0, withSound: !UserDefaults.standard.bool(forKey: Setting.sound)) }
        }
    }

    private func persist() {
        saved.earned = wallet.earned
        saved.records = records
        do { try store.save(saved) } catch { NSLog("Ofis kaydedilemedi: %@", String(describing: error)) }
    }

    /// Ofis yalnızca kendi sayfasını gösterir; pencereye bırakılan dosya onun yerine geçemez.
    func webView(_ webView: WKWebView, decidePolicyFor action: WKNavigationAction, decisionHandler: @escaping (WKNavigationActionPolicy) -> Void) {
        let page = Self.webFolder.appendingPathComponent("index.html").standardizedFileURL.path
        decisionHandler(action.request.url?.isFileURL == true && action.request.url?.standardizedFileURL.path == page ? .allow : .cancel)
    }

    func webViewWebContentProcessDidTerminate(_ webView: WKWebView) { show() }
}
