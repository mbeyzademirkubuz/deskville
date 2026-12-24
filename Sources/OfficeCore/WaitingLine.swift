import Foundation

/// "Bekleyene atla": en uzun süredir bekleyen oturum; art arda basınca sıradaki.
public struct WaitingLine {
    /// Bu süre içinde yeniden basmak "bunu gördüm, sıradakine geç" demektir.
    static let memory = 60_000.0

    private var last: (id: String, at: Double)?

    public init() {}

    /// Uygulamada açılabilen bekleyen yoksa nil döner. `now` ms.
    public mutating func next(_ agents: [OfficeAgent], now: Double) -> OfficeAgent? {
        let line = agents.filter { $0.parentId == nil && $0.state == .waiting && $0.openId != nil }
            .sorted { ($0.since, $0.id) < ($1.since, $1.id) }
        guard !line.isEmpty else { last = nil; return nil }
        var turn = 0
        if let last, now - last.at < Self.memory, let index = line.firstIndex(where: { $0.id == last.id }) {
            turn = (index + 1) % line.count
        }
        last = (line[turn].id, now)
        return line[turn]
    }
}
