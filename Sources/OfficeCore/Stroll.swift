import Foundation

/// Ofis önde değilken ekranın altında gezen karakter: kim gelecek, nerede duracak, ne yapıp ne diyecek?
/// Yalnızca karar verir; çizmek ve pencereyi taşımak uygulamanın işidir. Zamanlar ms, uzaklıklar ekran noktası.
public struct Stroll {
    /// `Web/stroll.js` her biri için resim üretir.
    public enum Pose: String { case walk, stand, wave, work, watch, coffee, play, sleep, stuck }
    public enum Mood: String { case waiting, stuck, working, background, idle }

    public struct Visitor: Equatable {
        public let id: String
        /// Yalnızca robotlarda dolu.
        public let robot: String?
        public let mood: Mood
        public let name: String
        public let doing: String
        public let openId: String?
    }

    public struct Speech: Equatable {
        public let title: String
        public let detail: String
    }

    /// O an ekranda görünen.
    public struct Scene: Equatable {
        public let visitor: Visitor
        public var pose: Pose
        /// Ayağının yeri, ekranın solundan.
        public var x: Double
        public var facesRight: Bool
        /// Yürüme animasyonunun hızı; 1 normal.
        public var pace = 1.0
        public var says: Speech?
    }

    private enum Act {
        case walk(to: Double, speed: Double)
        case rest(Pose, until: Double, says: Speech?, quietAt: Double)
        case held
    }

    /// Ekranın bu kadar dışında başlar ve biter.
    static let offstage = 40.0
    /// Sohbeti açılan bekleyen bu süre boyunca yeniden el sallamaz.
    static let patience = 5 * 60_000.0
    private static let calm = 42.0, brisk = 95.0, hurried = 190.0

    private let random: (ClosedRange<Double>) -> Double
    private var agents: [OfficeAgent] = []
    private var opened: [String: Double] = [:]
    private var wanted: Visitor?
    private var scene: Scene?
    private var act = Act.held
    private var last: Double?
    private var waves = 0
    private var hangOutNext = false
    private var introduced = false

    public init(random: @escaping (ClosedRange<Double>) -> Double = { Double.random(in: $0) }) { self.random = random }

    // MARK: Kim gelecek

    /// Ajanların son durumu; saniyede bir çağrılır.
    public mutating func look(_ agents: [OfficeAgent], now: Double) {
        self.agents = agents
        opened = opened.filter { id, at in now - at < Self.patience && agents.contains { $0.id == id && $0.state == .waiting } }
        wanted = choose()
    }

    /// Kullanıcı ekrandakinin sohbetini açtı: bekleyense sıradaki gelsin.
    public mutating func open(now: Double) {
        guard let visitor = scene?.visitor, visitor.mood == .waiting else { return }
        opened[visitor.id] = now
        wanted = choose()
    }

    /// Önce en uzun süredir bekleyen, sonra takılan, sonra çalışan. Ekrandaki, durumu değişmedikçe yerini korur.
    private func choose() -> Visitor? {
        func mood(_ agent: OfficeAgent) -> Mood {
            if agent.stuckSince != nil { return .stuck }
            return switch agent.state { case .working: .working; case .waiting: .waiting; case .background: .background; case .idle: .idle }
        }
        let owners = agents.filter { $0.parentId == nil }
        let waiting = owners.filter { $0.state == .waiting && opened[$0.id] == nil }.min { ($0.since, $0.id) < ($1.since, $1.id) }
        // Sahibi de takılıysa robotu değil, sahibi gelir.
        let stuck = (owners + agents.filter { $0.parentId != nil }).first { $0.stuckSince != nil }
        func latest(_ state: AgentState) -> OfficeAgent? {
            let same = owners.filter { $0.state == state && $0.stuckSince == nil }
            return same.first { $0.id == scene?.visitor.id } ?? same.max { ($0.since, $0.id) < ($1.since, $1.id) }
        }
        guard let agent = waiting ?? stuck ?? latest(.working) ?? latest(.background) ?? latest(.idle) else { return nil }
        return Visitor(id: agent.id, robot: agent.parentId == nil ? nil : agent.role, mood: mood(agent), name: agent.badge, doing: agent.bubble, openId: agent.openId)
    }

    // MARK: Ne yapacak

    /// Ofis öne geldi; bir dahaki sefere yeniden sağdan girer.
    public mutating func vanish() { scene = nil; last = nil }

    public mutating func grab() { act = .held }

    public mutating func drop(at x: Double, now: Double) {
        scene?.x = x
        act = .rest(.stand, until: now + 900, says: nil, quietAt: now)
        hangOutNext = false
    }

    /// Sahneyi ilerletir. `hovered`: fare üstünde; tıklanabilsin diye durup kim olduğunu söyler.
    public mutating func step(now: Double, width: Double, hovered: Bool = false) -> Scene? {
        let elapsed = min(max(0, now - (last ?? now)), 250)
        last = now
        guard var current = scene ?? enter(width) else { return nil }

        if current.visitor.id != wanted?.id {
            if case .held = act {} else {
                // En yakın kenardan çabucak çıkar, sıradaki sağdan girer.
                act = .walk(to: current.x < width / 2 ? -Self.offstage : width + Self.offstage, speed: Self.hurried)
            }
        } else if let wanted, wanted != current.visitor {
            let changed = wanted.mood != current.visitor.mood
            current = Scene(visitor: wanted, pose: current.pose, x: current.x, facesRight: current.facesRight, pace: current.pace, says: changed ? nil : current.says)
            if changed { begin(); if case .held = act {} else { rest(wanted, now) } }
        }

        let listening = hovered && current.visitor.id == wanted?.id
        switch act {
        case .held:
            (current.pose, current.pace, current.says) = (.walk, 2, nil)
        case .walk where listening, .rest where listening:
            current.pose = current.visitor.mood == .waiting ? .wave : current.pose == .walk ? .stand : current.pose
            current.says = Speech(title: current.visitor.name, detail: current.visitor.doing)
            if case .rest(let pose, let until, let says, let quietAt) = act { act = .rest(pose, until: until + elapsed, says: says, quietAt: quietAt + elapsed) }
        case .walk(let target, let speed):
            let distance = target - current.x, reach = speed * elapsed / 1000
            (current.pose, current.pace, current.says) = (.walk, speed / 55, nil)
            if distance != 0 { current.facesRight = distance > 0 }
            if abs(distance) > reach { current.x += distance > 0 ? reach : -reach; break }
            current.x = target
            guard let wanted, wanted.id == current.visitor.id else {
                scene = nil
                return nil
            }
            rest(wanted, now)
        case .rest(let pose, let until, let says, let quietAt):
            (current.pose, current.pace, current.says) = (pose, 1, now < quietAt ? says : nil)
            if now >= until { wander(from: current.x, facesRight: current.facesRight, width) }
        }
        scene = current
        return current
    }

    private mutating func enter(_ width: Double) -> Scene? {
        guard let wanted else { return nil }
        begin()
        let urgent = wanted.mood == .waiting || wanted.mood == .stuck
        act = .walk(to: width * random(0.62...0.82), speed: urgent ? Self.brisk : Self.calm * 1.4)
        return Scene(visitor: wanted, pose: .walk, x: width + Self.offstage, facesRight: false)
    }

    private mutating func begin() { (waves, hangOutNext, introduced) = (0, false, false) }

    /// Sola doğru gezinir, kenara gelince döner.
    private mutating func wander(from x: Double, facesRight: Bool, _ width: Double) {
        let near = width * 0.1, far = width * 0.88
        let right = x <= near ? true : x >= far ? false : facesRight
        act = .walk(to: min(max(x + (right ? 1 : -1) * random(110...340), near), far), speed: Self.calm)
    }

    private static let calls = ["Yardımın lazım!", "Bakar mısın?", "Hâlâ buradayım!", "Beni unutma!"]

    private mutating func rest(_ visitor: Visitor, _ now: Double) {
        func act(_ pose: Pose, _ seconds: Double, _ title: String? = nil, for spoken: Double = 0) -> Act {
            .rest(pose, until: now + seconds * 1000, says: title.map { Speech(title: $0, detail: visitor.name + (title == visitor.doing ? "" : " · " + visitor.doing)) }, quietAt: now + spoken * 1000)
        }
        switch visitor.mood {
        case .waiting where hangOutNext:
            // El sallamalar arasında kendi kendine takılır; cevap gelmedikçe araları açılır.
            hangOutNext = false
            self.act = act(random(0...1) < 0.5 ? .coffee : .play, min(10 + 8 * Double(waves), 70))
        case .waiting:
            self.act = act(.wave, 7, Self.calls[waves % Self.calls.count], for: 7)
            waves += 1
            hangOutNext = true
        case .stuck:
            self.act = act(.stuck, 30, "Takıldım galiba…", for: 6)
        case .working:
            self.act = act(.work, random(25...50), introduced ? nil : visitor.doing, for: 4)
        case .background:
            self.act = act(.watch, random(25...50), introduced ? nil : visitor.doing, for: 4)
        case .idle:
            self.act = act(.sleep, random(60...120))
        }
        introduced = true
    }
}
