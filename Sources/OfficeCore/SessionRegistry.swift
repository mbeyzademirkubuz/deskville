import Darwin
import Foundation

/// `~/.claude/sessions/<pid>.json` içindeki bir açık oturum.
public struct LiveSession {
    public let pid: Int32
    public let sessionId: String
    public let hostSessionId: String?
    public let name: String
    public let cwd: String
    public let status: String
    public let waitingFor: String?
    public let statusSince: Double
    public let processStart: Double
    /// Sürecin başlangıç zamanı da kayıtla karşılaştırıldı mı?
    public let isVerified: Bool
}

public final class SessionRegistry {
    /// Dosya yerinde yazıldığı için yarım okunabilir; bu kadar tur boyunca son bilinen hali kullanılır.
    private static let toleratedMisses = 3

    private let directory: URL
    private let isAlive: (Int32, String?) -> Bool
    private var known: [URL: (raw: [String: Any], misses: Int)] = [:]

    public init(claudeHome: URL, isAlive: @escaping (Int32, String?) -> Bool = SessionRegistry.processMatches) {
        directory = claudeHome.appendingPathComponent("sessions")
        self.isAlive = isAlive
    }

    /// Yalnızca `.json` dosyalarını okur; aynı klasördeki `.key` dosyalarına dokunmaz.
    public func liveSessions() -> [LiveSession] {
        let files = (try? FileManager.default.contentsOfDirectory(at: directory, includingPropertiesForKeys: nil)) ?? []
        let sessions = files.filter { $0.pathExtension == "json" }
        known = known.filter { sessions.contains($0.key) }
        return sessions.compactMap { url in contents(url).flatMap(session) }
    }

    private func contents(_ url: URL) -> [String: Any]? {
        if let data = try? Data(contentsOf: url), let raw = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any] {
            known[url] = (raw, 0)
            return raw
        }
        guard let last = known[url], last.misses < Self.toleratedMisses else { return nil }
        known[url] = (last.raw, last.misses + 1)
        return last.raw
    }

    private func session(_ raw: [String: Any]) -> LiveSession? {
        guard let pid = (raw["pid"] as? NSNumber)?.int32Value,
              let sessionId = raw["sessionId"] as? String,
              raw["spare"] == nil || raw["spare"] is NSNull,
              isAlive(pid, raw["procStart"] as? String)
        else { return nil }
        let cwd = raw["cwd"] as? String ?? ""
        let since = (raw["statusUpdatedAt"] ?? raw["updatedAt"] ?? raw["startedAt"]) as? NSNumber
        return LiveSession(
            pid: pid,
            sessionId: sessionId,
            hostSessionId: raw["hostSessionId"] as? String,
            name: raw["name"] as? String ?? (cwd as NSString).lastPathComponent,
            cwd: cwd,
            status: raw["status"] as? String ?? "idle",
            waitingFor: raw["waitingFor"] as? String,
            statusSince: since?.doubleValue ?? 0,
            processStart: (raw["startedAt"] as? NSNumber)?.doubleValue ?? 0,
            isVerified: Self.startDate(raw["procStart"] as? String) != nil
        )
    }

    /// Süreç yaşıyor mu ve pid başka bir programa geçmemiş mi?
    public static func processMatches(pid: Int32, procStart: String?) -> Bool {
        var info = kinfo_proc()
        var size = MemoryLayout<kinfo_proc>.stride
        var mib: [Int32] = [CTL_KERN, KERN_PROC, KERN_PROC_PID, pid]
        guard sysctl(&mib, 4, &info, &size, nil, 0) == 0, size > 0 else { return false }
        guard let expected = startDate(procStart) else { return true }
        return abs(expected.timeIntervalSince1970 - Double(info.kp_proc.p_starttime.tv_sec)) < 3
    }

    private static func startDate(_ text: String?) -> Date? {
        text.flatMap { procStartFormat.date(from: $0.split(separator: " ").joined(separator: " ")) }
    }

    private static let procStartFormat: DateFormatter = {
        let format = DateFormatter()
        format.locale = Locale(identifier: "en_US_POSIX")
        format.timeZone = TimeZone(identifier: "UTC")
        format.dateFormat = "EEE MMM d HH:mm:ss yyyy"
        return format
    }()
}
