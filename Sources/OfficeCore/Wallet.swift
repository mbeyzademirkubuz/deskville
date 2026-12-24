import Foundation

/// Çalışan her ajan dakikada bir coin kazandırır.
public struct Wallet {
    public static let millisecondsPerCoin = 60_000.0

    public private(set) var earned: Int
    private var worked: [String: Double] = [:]
    private var lap = Lap()

    public init(earned: Int = 0) { self.earned = max(0, earned) }

    /// Bu turda coin kazandıran ajanların kimliklerini döner.
    public mutating func tick(_ agents: [OfficeAgent], now: Double) -> [String] {
        let elapsed = lap.tick(now)
        let present = Set(agents.map(\.id))
        worked = worked.filter { present.contains($0.key) }
        var winners: [String] = []
        for agent in agents where agent.state == .working {
            let total = worked[agent.id, default: 0] + elapsed
            if total >= Self.millisecondsPerCoin { winners.append(agent.id) }
            worked[agent.id] = total.truncatingRemainder(dividingBy: Self.millisecondsPerCoin)
        }
        earned += winners.count
        return winners
    }
}
