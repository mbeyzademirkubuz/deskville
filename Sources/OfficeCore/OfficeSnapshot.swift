import Foundation

public enum AgentState: String, Codable {
    case working, waiting, background, idle
}

/// Ofiste görünen bir karakter. `office.js` bu alanları kullanır.
public struct OfficeAgent: Codable, Equatable {
    public let id: String
    public let parentId: String?
    public let role: String
    public let title: String
    public let badge: String
    public let folder: String
    public let state: AgentState
    public let activity: Activity
    public let bubble: String
    public let detail: String?
    public let step: String?
    /// Bu duruma geçtiği an (epoch, ms).
    public let since: Double
    /// Çalışır görünüyor ama uzun süredir ilerlemiyorsa en son ilerlediği an.
    public var stuckSince: Double?
    /// Tıklanınca açılacak uygulama oturumu; terminal oturumlarında boş.
    public let openId: String?
}

public final class OfficeReader {
    private let projects: URL
    private let registry: SessionRegistry
    private var tails: [URL: TranscriptTail] = [:]
    private var transcripts: [String: URL] = [:]
    private var stuck = StuckRules()

    public init(claudeHome: URL = OfficeReader.defaultHome, registry: SessionRegistry? = nil) {
        projects = claudeHome.appendingPathComponent("projects")
        self.registry = registry ?? SessionRegistry(claudeHome: claudeHome)
    }

    public static var defaultHome: URL {
        FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(".claude")
    }

    public func snapshot(now: Date = Date()) -> [OfficeAgent] {
        var used: Set<URL> = []
        stuck.begin(now: now.timeIntervalSince1970 * 1000)
        defer { stuck.end() }
        let agents = registry.liveSessions()
            .sorted { $0.sessionId < $1.sessionId }
            .flatMap { read($0, now: now, used: &used) }
        tails = tails.filter { used.contains($0.key) }
        return agents
    }

    private func read(_ session: LiveSession, now: Date, used: inout Set<URL>) -> [OfficeAgent] {
        let nowMs = now.timeIntervalSince1970 * 1000
        let id = session.hostSessionId ?? session.sessionId
        let openId = session.hostSessionId.flatMap { Self.isOpenable($0) ? $0 : nil }
        let folder = (session.cwd as NSString).lastPathComponent
        let transcript = transcriptURL(session.sessionId)
        let tail = transcript.map {
            // Bu süreçte hiç çalışmamış oturumun eski kayıtlarında işe yarar bir şey yok.
            let active = session.status != "idle" || session.statusSince - session.processStart > 5000
            return refreshedTail($0, deep: active, used: &used)
        }

        var helpers: [Subagent] = []
        if let transcript, let tail {
            helpers = SubagentScanner.running(
                sessionDirectory: transcript.deletingPathExtension(), owner: tail, processStart: session.processStart, now: now)
        }
        var lastProgress = max(session.statusSince, tail?.lastEventAt ?? 0)
        let children = helpers.map { helper -> OfficeAgent in
            let work = refreshedTail(helper.transcript, used: &used), info = work.activity(now: nowMs)
            let progress = max(helper.startedAt, work.lastEventAt)
            lastProgress = max(lastProgress, progress) // robotu ilerleyen oturum da ilerliyordur
            let role = helper.type.components(separatedBy: ":").last ?? helper.type
            return OfficeAgent(
                id: id + "/" + helper.id, parentId: id, role: role, title: helper.description, badge: role,
                folder: folder, state: .working, activity: info.activity, bubble: info.bubble, detail: info.detail,
                step: nil, since: helper.startedAt,
                stuckSince: stuck.stuckSince(id + "/" + helper.id, progressAt: progress, now: nowMs), openId: openId
            )
        }

        let (state, info, since) = Self.state(of: session, tail: tail, helperCount: children.count, now: nowMs)
        let owner = OfficeAgent(
            id: id, parentId: nil, role: "session", title: session.name, badge: Self.badge(session.name),
            folder: folder, state: state, activity: info.activity, bubble: info.bubble, detail: info.detail,
            step: state == .idle ? nil : tail?.currentStep, since: since,
            stuckSince: state == .working ? stuck.stuckSince(id, progressAt: lastProgress, now: nowMs) : nil, openId: openId
        )
        return [owner] + children
    }

    static func state(of session: LiveSession, tail: TranscriptTail?, helperCount: Int, now: Double) -> (AgentState, ActivityInfo, Double) {
        if session.status != "idle", let question = tail?.openQuestion {
            return (.waiting, ActivityInfo(.think, ActivityClassifier.question(question.tool) ?? "seni bekliyor"), question.at)
        }
        if session.status == "waiting" {
            return (.waiting, ActivityInfo(.think, "onay bekliyor", detail: tail?.lastCall?.info.detail), session.statusSince)
        }
        if session.status != "idle" {
            return (.working, tail?.activity(now: now) ?? ActivityClassifier.thinking, session.statusSince)
        }
        if let question = tail?.closingQuestion {
            return (.waiting, ActivityInfo(.think, "cevap bekliyor", detail: question), session.statusSince)
        }
        if helperCount > 0 { return (.background, ActivityInfo(.delegate, "ajan bekliyor"), session.statusSince) }
        if let tail, tail.hasBackgroundTask(startedAfter: session.processStart) {
            return (.background, ActivityInfo(.terminal, "arka planda"), session.statusSince)
        }
        return (.idle, ActivityInfo(.generic, "boşta"), session.statusSince)
    }

    private func refreshedTail(_ url: URL, deep: Bool = false, used: inout Set<URL>) -> TranscriptTail {
        used.insert(url)
        let tail = tails[url] ?? TranscriptTail(url: url)
        tails[url] = tail
        tail.refresh(deep: deep)
        return tail
    }

    /// Oturum klasör değiştirebildiği için kayıt `cwd`'den tahmin edilmez, kimliğiyle aranır.
    private func transcriptURL(_ sessionId: String) -> URL? {
        if let known = transcripts[sessionId], FileManager.default.fileExists(atPath: known.path) { return known }
        let folders = (try? FileManager.default.contentsOfDirectory(at: projects, includingPropertiesForKeys: nil)) ?? []
        let found = folders.map { $0.appendingPathComponent(sessionId + ".jsonl") }
            .first { FileManager.default.fileExists(atPath: $0.path) }
        transcripts[sessionId] = found
        return found
    }

    public static func isOpenable(_ hostSessionId: String) -> Bool {
        hostSessionId.range(of: #"^local_[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$"#, options: .regularExpression) != nil
    }

    static func badge(_ title: String) -> String {
        if let code = title.range(of: #"\b[A-Z][A-Z0-9]+-\d+\b"#, options: .regularExpression) { return String(title[code]) }
        var badge = ""
        for word in title.split(separator: " ") {
            if badge.isEmpty { badge = String(word.prefix(14)); continue }
            if badge.count + word.count + 1 > 14 { break }
            badge += " " + word
        }
        return badge
    }
}
