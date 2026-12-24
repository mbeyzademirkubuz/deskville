import Foundation

/// Panonun ve kupa rafının arkasındaki sayılar: bugünün işleri ve rozetler. Yalnızca ofis açıkken birikir.
public struct Records: Codable, Equatable {
    struct Job: Codable, Equatable {
        var badge: String
        var title: String
        var worked: Double
    }

    private(set) var day = ""
    private(set) var jobs: [String: Job] = [:]
    private(set) var doneToday = 0

    // Rozetlerin saydıkları; hiçbiri geri gitmez, bu yüzden kazanılan rozet kaybolmaz.
    private(set) var done = 0
    private(set) var nightDone = 0
    private(set) var earlyDone = 0
    private(set) var days = 0
    private(set) var bestDay = 0
    private(set) var mostSessions = 0
    private(set) var mostRobots = 0
    /// Molasız tek seferde en uzun süren iş, dakika.
    private(set) var longest = 0

    // Kaydedilmez: süren işlerin o anki uzunluğu.
    private var lap = Lap()
    private var stretch: [String: Double] = [:]
    private var rested: Set<String> = []

    private enum CodingKeys: String, CodingKey {
        case day, jobs, doneToday, done, nightDone, earlyDone, days, bestDay, mostSessions, mostRobots, longest
    }

    public init() {}

    /// Eksik ya da bozuk bir alan coin'lerin ve düzenin de okunamamasına yol açmasın.
    public init(from decoder: Decoder) throws {
        let saved = try decoder.container(keyedBy: CodingKeys.self)
        func read<T: Decodable>(_ key: CodingKeys, _ fallback: T) -> T { (try? saved.decode(T.self, forKey: key)) ?? fallback }
        day = read(.day, "")
        jobs = read(.jobs, [:])
        doneToday = read(.doneToday, 0)
        done = read(.done, 0)
        nightDone = read(.nightDone, 0)
        earlyDone = read(.earlyDone, 0)
        days = read(.days, 0)
        bestDay = read(.bestDay, 0)
        mostSessions = read(.mostSessions, 0)
        mostRobots = read(.mostRobots, 0)
        longest = read(.longest, 0)
    }

    public static func == (a: Records, b: Records) -> Bool {
        a.day == b.day && a.jobs == b.jobs && a.doneToday == b.doneToday && Badge.allCases.allSatisfy { a[keyPath: $0.count] == b[keyPath: $0.count] }
    }

    /// `finished`: bu turda işini bitiren ajanlar. Yeni kazanılan rozetleri döner.
    public mutating func tick(_ agents: [OfficeAgent], finished: [String], now: Date, calendar: Calendar = .current) -> [Badge] {
        let before = Set(Badge.allCases.filter { $0.isEarned(self) })
        let parts = calendar.dateComponents([.year, .month, .day, .hour], from: now)
        let today = String(format: "%04d-%02d-%02d", parts.year!, parts.month!, parts.day!)
        if today != day { day = today; jobs = [:]; doneToday = 0 }

        let elapsed = lap.tick(now.timeIntervalSince1970 * 1000)
        let owners = agents.filter { $0.parentId == nil }
        // Robotu çalışan oturumun işi de sürüyordur.
        let busy = Set(agents.filter { $0.state == .working }.map { $0.parentId ?? $0.id })
        for agent in owners {
            if busy.contains(agent.id) {
                if rested.remove(agent.id) != nil { stretch[agent.id] = 0 }
                stretch[agent.id, default: 0] += elapsed
                jobs[agent.id] = Job(badge: agent.badge, title: agent.title, worked: (jobs[agent.id]?.worked ?? 0) + elapsed)
            } else if agent.state == .idle {
                rested.insert(agent.id)
            }
        }

        for id in finished {
            if doneToday == 0 { days += 1 }
            doneToday += 1
            done += 1
            if parts.hour! < 5 { nightDone += 1 } else if parts.hour! < 8 { earlyDone += 1 }
            longest = max(longest, Int((stretch[id] ?? 0) / 60_000))
        }
        bestDay = max(bestDay, doneToday)
        mostSessions = max(mostSessions, owners.filter { $0.state == .working }.count)
        mostRobots = max(mostRobots, agents.count - owners.count)

        let present = Set(owners.map(\.id))
        stretch = stretch.filter { present.contains($0.key) }
        rested.formIntersection(present)
        return Badge.allCases.filter { $0.isEarned(self) && !before.contains($0) }
    }

    /// Sayfanın çizdiği hali; dakikadan küçük değişiklikler görünmez.
    public var board: Board {
        let rows = Dictionary(grouping: jobs.values, by: \.badge).map { badge, same -> Board.Row in
            let main = same.max { $0.worked < $1.worked }!
            return Board.Row(badge: badge, title: main.title, minutes: Int(same.reduce(0) { $0 + $1.worked } / 60_000))
        }
        return Board(
            done: doneToday,
            minutes: Int(jobs.values.reduce(0) { $0 + $1.worked } / 60_000),
            jobs: rows.filter { $0.minutes > 0 }.sorted { ($1.minutes, $0.badge) < ($0.minutes, $1.badge) },
            badges: Badge.allCases.map {
                Board.Goal(id: $0.rawValue, name: $0.name, text: $0.text, value: min(self[keyPath: $0.count], $0.goal), goal: $0.goal)
            }
        )
    }
}

/// `records.js` bu alanları kullanır.
public struct Board: Encodable, Equatable {
    struct Row: Encodable, Equatable { let badge, title: String; let minutes: Int }
    struct Goal: Encodable, Equatable { let id, name, text: String; let value, goal: Int }
    let done, minutes: Int
    let jobs: [Row]
    let badges: [Goal]
}

/// Raftaki sırasıyla rozetler.
public enum Badge: String, CaseIterable {
    case first, ten, hundred, night, early, crowd, robots, marathon, busyDay, regular

    var count: KeyPath<Records, Int> {
        switch self {
        case .first, .ten, .hundred: \.done
        case .night: \.nightDone
        case .early: \.earlyDone
        case .crowd: \.mostSessions
        case .robots: \.mostRobots
        case .marathon: \.longest
        case .busyDay: \.bestDay
        case .regular: \.days
        }
    }

    var goal: Int {
        switch self {
        case .first, .night, .early: 1
        case .ten, .busyDay: 10
        case .hundred: 100
        case .crowd, .robots: 5
        case .marathon: 60
        case .regular: 20
        }
    }

    var name: String {
        switch self {
        case .first: "İlk iş"
        case .ten: "Onluk"
        case .hundred: "Yüzlük"
        case .night: "Gece kuşu"
        case .early: "Erkenci"
        case .crowd: "Orkestra şefi"
        case .robots: "Robot ordusu"
        case .marathon: "Maraton"
        case .busyDay: "Bereketli gün"
        case .regular: "Müdavim"
        }
    }

    var text: String {
        switch self {
        case .first: "Bir iş bitti"
        case .ten: "10 iş bitti"
        case .hundred: "100 iş bitti"
        case .night: "Gece 12 ile 5 arasında iş bitti"
        case .early: "Sabah 5 ile 8 arasında iş bitti"
        case .crowd: "5 oturum aynı anda çalıştı"
        case .robots: "5 robot aynı anda çalıştı"
        case .marathon: "Tek iş 60 dakika çalışarak bitti"
        case .busyDay: "Bir günde 10 iş bitti"
        case .regular: "20 ayrı günde iş bitti"
        }
    }

    func isEarned(_ records: Records) -> Bool { records[keyPath: count] >= goal }
}
