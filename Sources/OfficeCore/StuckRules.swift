import Foundation

/// Çalışır görünen ama uzun süredir kaydına hiçbir şey yazmayan ajanları bulur.
struct StuckRules {
    static let patience = 15 * 60_000.0

    private var lap = Lap()
    private var elapsed = 0.0
    private var quiet: [String: (progressAt: Double, time: Double)] = [:]
    private var seen: Set<String> = []

    mutating func begin(now: Double) {
        elapsed = lap.tick(now)
        seen = []
    }

    /// Takıldıysa en son ilerlediği anı döner. `progressAt` ve `now` epoch, ms.
    mutating func stuckSince(_ id: String, progressAt: Double, now: Double) -> Double? {
        seen.insert(id)
        if let known = quiet[id], known.progressAt == progressAt { quiet[id]!.time += elapsed }
        else { quiet[id] = (progressAt, max(0, now - progressAt)) }
        return quiet[id]!.time >= Self.patience ? progressAt : nil
    }

    mutating func end() { quiet = quiet.filter { seen.contains($0.key) } }
}
