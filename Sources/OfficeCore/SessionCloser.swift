import Darwin
import Foundation

public enum CloseResult: String {
    case closed, busy, gone, failed
}

/// Bir oturumun sürecini kapatır. Sohbet kaydı diskte kalır; oturum sonra kaldığı yerden sürdürülebilir.
public final class SessionCloser {
    private let registry: SessionRegistry
    private let patience: TimeInterval
    private let send: (Int32, Int32) -> Void

    public init(registry: SessionRegistry = SessionRegistry(claudeHome: OfficeReader.defaultHome),
                patience: TimeInterval = 4,
                send: @escaping (Int32, Int32) -> Void = { _ = kill($0, $1) }) {
        self.registry = registry
        self.patience = patience
        self.send = send
    }

    /// Kapanana kadar bekler; ana iş parçacığında çağrılmaz.
    /// SIGINT Claude Code'u hatasız (0 ile) kapatır; cevap vermezse SIGTERM denenir. Zorla öldürme (SIGKILL) yok.
    public func close(_ id: String, evenIfBusy: Bool) -> CloseResult {
        let targets = open(id)
        guard !targets.isEmpty else { return .gone }
        // Başlangıç zamanı bilinmeyen süreçte pid başka bir programa geçmiş olabilir.
        guard targets.allSatisfy(\.isVerified) else { return .failed }
        guard evenIfBusy || targets.allSatisfy({ $0.status == "idle" }) else { return .busy }
        let pids = Set(targets.map(\.pid))
        for signal in [SIGINT, SIGTERM] {
            for session in open(id) where pids.contains(session.pid) { send(session.pid, signal) }
            let deadline = Date().addingTimeInterval(patience)
            repeat {
                if !open(id).contains(where: { pids.contains($0.pid) }) { return .closed }
                usleep(100_000)
            } while Date() < deadline
        }
        return .failed
    }

    private func open(_ id: String) -> [LiveSession] {
        registry.liveSessions().filter { ($0.hostSessionId ?? $0.sessionId) == id }
    }
}
