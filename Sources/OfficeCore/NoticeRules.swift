import Foundation

public struct Notice: Equatable {
    public enum Kind { case waiting, done, stuck }
    public let kind: Kind
    public let agent: OfficeAgent
}

/// Hangi değişiklik bildirime değer? Anlık gidip gelmeler ve kısa turlar değmez.
public struct NoticeRules {
    static let settle: [Notice.Kind: Double] = [.waiting: 3_000, .done: 5_000]
    static let worthMentioning = 60_000.0

    private var last: [String: AgentState] = [:]
    private var busySince: [String: Double] = [:]
    private var pending: [String: (kind: Notice.Kind, at: Double)] = [:]
    private var stuck: Set<String>?

    public init() {}

    /// `now` epoch, ms. Alt ajan yalnızca takılınca, o da sahibi takılı değilse bildirilir.
    public mutating func tick(_ agents: [OfficeAgent], now: Double) -> [Notice] {
        ownerChanges(agents, now: now) + newlyStuck(agents)
    }

    private mutating func newlyStuck(_ agents: [OfficeAgent]) -> [Notice] {
        let found = agents.filter { $0.stuckSince != nil }, ids = Set(found.map(\.id))
        // Ofis açıldığında zaten takılı olan ofiste dumanıyla görünür.
        let old = stuck ?? ids
        stuck = ids
        return found.filter { !old.contains($0.id) && !ids.contains($0.parentId ?? "") }.map { Notice(kind: .stuck, agent: $0) }
    }

    private mutating func ownerChanges(_ agents: [OfficeAgent], now: Double) -> [Notice] {
        let owners = agents.filter { $0.parentId == nil }
        let present = Set(owners.map(\.id))
        last = last.filter { present.contains($0.key) }
        busySince = busySince.filter { present.contains($0.key) }
        pending = pending.filter { present.contains($0.key) }

        return owners.compactMap { agent in
            let id = agent.id, old = last.updateValue(agent.state, forKey: agent.id)
            if old != agent.state { change(agent, from: old, now: now) }
            guard let due = pending[id], now - due.at >= Self.settle[due.kind]! else { return nil }
            pending[id] = nil
            return Notice(kind: due.kind, agent: agent)
        }
    }

    private mutating func change(_ agent: OfficeAgent, from old: AgentState?, now: Double) {
        let id = agent.id
        pending[id] = nil
        switch agent.state {
        case .working, .background:
            if busySince[id] == nil { busySince[id] = old == nil ? agent.since : now }
        case .waiting:
            // Ofis açıldığında zaten bekleyen oturum ofiste görünür, ayrıca bildirilmez.
            if old != nil { pending[id] = (.waiting, now) }
        case .idle:
            if old == .working || old == .background, let since = busySince[id], now - since >= Self.worthMentioning {
                pending[id] = (.done, now)
            }
            busySince[id] = nil
        }
    }
}
