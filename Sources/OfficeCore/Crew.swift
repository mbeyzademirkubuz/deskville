import Foundation

/// Ofis önde değilken ekranın altında takılan ekip: o an işi olan herkes gelir, gruplaşır, sohbet eder.
/// Yalnızca karar verir; çizmek ve pencereleri taşımak uygulamanın işidir. Zamanlar ms, uzaklıklar ekran noktası.
/// Ne konuşacakları `Chatter`'da. Windows'taki karşılığı `Crew.cs`.
public struct Crew {
    /// `Web/crew.js` her biri için resim üretir. `call` ve `wait` seni bekleyenindir, başında ünlem olur; `wave` selamlaşmaktır.
    public enum Pose: String { case walk, stand, listen, talk, laugh, cheer, dance, wave, call, wait, work, watch, coffee, play, sleep, stuck }
    /// Yer azsa önce gelenler alınır.
    public enum Mood: Int { case waiting, stuck, working, background, done }

    public struct Member: Equatable {
        public let id: String
        /// Yalnızca robotlarda dolu.
        public let owner: String?, robot: String?
        public fileprivate(set) var mood: Mood
        /// Bekliyor ama kullanıcı az önce sohbetini açtı; el sallamaz.
        public fileprivate(set) var seen: Bool
        public let name: String, doing: String, step: String?, openId: String?
        let activity: Activity, file: String?, minutes: Int, since: Double

        fileprivate var calls: Bool { mood == .waiting && !seen }
        /// Balonun rengi.
        public var tone: String { calls ? "waiting" : mood == .stuck ? "stuck" : "calm" }
    }

    public struct Speech: Equatable {
        public let title: String
        public let detail: String
    }

    /// Ekranda görünen biri.
    public struct Figure: Equatable {
        public let who: Member
        public var pose: Pose
        /// Ayağının yeri, ekranın solundan.
        public let x: Double
        public let facesRight: Bool
        /// Yürüme animasyonunun hızı; 1 normal.
        public var pace: Double
        public var says: Speech?
    }

    private struct Actor {
        var who: Member
        var x = 0.0, spot = 0.0, group = 0
        var pose = Pose.walk, facesRight = false, speed = 0.0
        /// Konuşmadığı zamanlarda ne yaptığı ve ne zaman değiştireceği.
        var habit = Pose.stand, until = 0.0
        /// Bacaklarını açmaya gittiği yer; sonra yerine döner.
        var tour: Double?
        var entering = true, greets = false, held = false
        /// İşi bitti, bu ana kadar oyalanır.
        var staysUntil: Double?
        /// Vedalaşacak; `leaving` ise yola çıktı.
        var gone = false, leaving = false, out = false
        var calls = 0, callAt = 0.0
        /// Yere düşünce bir an durur.
        var dazedUntil = 0.0

        var isFree: Bool { pose != .walk && tour == nil && !entering && !held && !gone && !leaving && !who.calls }
    }

    private enum Act { case none, leave, move }

    private struct Line {
        let who: String, text: String, to: String?
        var pose = Pose.talk, others = Pose.listen
        /// Küçük satırda adının yanına ne yaptığı da yazılsın.
        var tellsWork = false
        var act = Act.none
        var seconds: Double
    }

    /// Aynı anda tek kişi konuşur; balonlar üst üste binmez.
    private struct Talk {
        var lines: [Line], until: Double
        /// Havadan sudan; önemli bir şey olursa yarım kalır.
        let small: Bool
        let crowd: Set<String>
    }

    private enum News { case hello, seen, answered, stuck, freed, done, leave, landed }
    private struct Cue: Equatable { let news: News, id: String }

    /// Ekranın bu kadar dışında başlar ve biter.
    static let offstage = 40.0
    /// Sohbeti açılan bekleyen bu süre boyunca yeniden el sallamaz.
    static let patience = 5 * 60_000.0
    static let most = 14
    /// Yan yana duranların, gruplar arasının ve ekran kenarının boşluğu; kenarda balon da sığar.
    static let gap = 58.0, aisle = 125.0, edge = 120.0
    private static let calm = 50.0, bye = 85.0, brisk = 110.0

    private let random: (ClosedRange<Double>) -> Double
    private var actors: [Actor] = []
    private var opened: [String: Double] = [:]
    private var cues: [Cue] = []
    private var talk: Talk?
    private var quietUntil = 0.0
    private var width = 0.0
    /// Ekibin toplandığı yer, ekran genişliğine oranla. Kullanıcı birini taşıyınca orası olur ve bir daha kendiliğinden değişmez.
    private var center: Double?, chosen = false, moveAt = 0.0
    private var unsettled = false
    private var last: Double?
    private var danceAt = 0.0
    /// Son sohbet iş üstüneydi; sıradaki şaka olsun.
    private var askedWork = false
    /// Hangi söz kaçıncı sırada söylendi; aynı laflar dönüp durmasın.
    private var said: [String: Int] = [:], turn = 0
    private var scream = ""

    public init(random: @escaping (ClosedRange<Double>) -> Double = { Double.random(in: $0) }) { self.random = random }

    // MARK: Kim ekranda

    /// Ajanların son durumu; saniyede bir çağrılır. `clock` ajanların zamanlarıyla aynı saat.
    public mutating func look(_ agents: [OfficeAgent], now: Double, clock: Double = 0) {
        opened = opened.filter { id, at in now - at < Self.patience && agents.contains { $0.id == id && $0.state == .waiting } }
        let cast = pick(agents, clock), first = actors.isEmpty
        for i in actors.indices {
            let id = actors[i].who.id
            if let next = cast.first(where: { $0.id == id }) { refresh(i, next, now) } else { retire(i, agents, now) }
        }
        for member in cast where index(member.id) == nil { join(member, greets: !first, now) }
    }

    /// İşi olan herkes; sığmazsa önce bekleyen, takılan, çalışan, en son robotlar.
    private func pick(_ agents: [OfficeAgent], _ clock: Double) -> [Member] {
        let room = width == 0 ? Self.most : min(Self.most, max(2, Int(width / 90)))
        return agents.filter { $0.state != .idle }.map { agent in
            let mood: Mood = agent.stuckSince != nil ? .stuck : agent.state == .waiting ? .waiting : agent.state == .background ? .background : .working
            let isFile = agent.activity == .code && agent.detail.map { $0.contains(".") && !$0.contains(" ") && $0.count <= 24 } == true
            return Member(id: agent.id, owner: agent.parentId, robot: agent.parentId == nil ? nil : agent.role, mood: mood, seen: mood == .waiting && opened[agent.id] != nil,
                          name: agent.badge, doing: agent.bubble, step: agent.step, openId: agent.openId,
                          activity: agent.activity, file: isFile ? agent.detail : nil, minutes: max(0, Int((clock - agent.since) / 60_000)), since: agent.since)
        }.map { ($0.owner == nil ? $0.mood.rawValue : 9, index($0.id) == nil ? 1 : 0, $0.since, $0.id, $0) }
            .sorted { ($0.0, $0.1, $0.2, $0.3) < ($1.0, $1.1, $1.2, $1.3) }
            .prefix(room).map(\.4)
    }

    private func index(_ id: String) -> Int? { actors.firstIndex { $0.who.id == id } }

    private mutating func join(_ member: Member, greets: Bool, _ now: Double) {
        var actor = Actor(who: member)
        (actor.greets, actor.callAt, actor.habit) = (greets, now, member.calls ? .wait : .stand)
        // Robot sahibinin yanında durur.
        let beside = member.owner.flatMap { owner in actors.lastIndex { $0.who.id == owner || $0.who.owner == owner } }
        actors.insert(actor, at: beside.map { $0 + 1 } ?? actors.count)
        unsettled = true
    }

    private mutating func refresh(_ i: Int, _ next: Member, _ now: Double) {
        let old = actors[i].who
        actors[i].who = next
        if actors[i].gone || actors[i].staysUntil != nil {
            (actors[i].gone, actors[i].leaving, actors[i].staysUntil) = (false, false, nil)
            unsettled = true
        }
        guard next.mood != old.mood || next.seen != old.seen else { return }
        (actors[i].until, actors[i].tour) = (now, nil)
        if next.calls {
            (actors[i].habit, actors[i].calls, actors[i].callAt) = (.wait, 0, now)
        } else if next.mood == .stuck {
            cue(.stuck, next.id)
        } else if next.mood != .waiting {
            if old.mood == .waiting { cue(.answered, next.id) } else if old.mood == .stuck { cue(.freed, next.id) }
        }
    }

    /// Artık işi yok: bittiyse kutlar, biraz oyalanır, vedalaşır. Oturumu kapandıysa ya da yer kalmadıysa hemen vedalaşır.
    private mutating func retire(_ i: Int, _ agents: [OfficeAgent], _ now: Double) {
        guard !actors[i].gone else { return }
        let who = actors[i].who, agent = agents.first { $0.id == who.id }
        let finished = agent.map { $0.state == .idle } ?? agents.contains { $0.id == who.owner }
        if finished, actors[i].staysUntil == nil {
            let proud = who.mood != .waiting
            actors[i].who.mood = .done
            actors[i].staysUntil = now + (!proud ? 4000 : who.owner == nil ? 25_000 : 8000)
            (actors[i].until, actors[i].tour) = (now, nil)
            if proud { cue(.done, who.id) }
        } else if !finished || now >= actors[i].staysUntil! {
            actors[i].gone = true
            cue(.leave, who.id)
        }
    }

    // MARK: Kullanıcı

    /// Kullanıcı sohbetini açtı.
    public mutating func open(_ id: String, now: Double) {
        guard let i = index(id), actors[i].who.calls else { return }
        opened[id] = now
        actors[i].who.seen = true
        actors[i].until = now
        cue(.seen, id)
    }

    /// Ofis öne geldi; bir dahaki sefere yeniden kenardan girerler.
    public mutating func vanish() {
        (actors, cues, talk, last) = ([], [], nil, nil)
        if !chosen { center = nil }
    }

    public mutating func grab(_ id: String) {
        guard let i = index(id) else { return }
        actors[i].held = true
        scream = one(of: Chatter.screams)
        turn += 1
        said[scream] = turn
    }

    /// Taşınırken; ötekiler gözleriyle izler.
    public mutating func carry(_ id: String, to x: Double) {
        if let i = index(id) { actors[i].x = x }
    }

    /// Uzağa bırakılırsa ekip oraya toplanır. `elsewhere`: başka bir ekran; ötekiler oraya kenardan girer.
    public mutating func drop(_ id: String, at x: Double, width: Double, elsewhere: Bool = false, now: Double) {
        guard let i = index(id) else { return }
        (actors[i].held, actors[i].x, actors[i].pose, actors[i].tour, actors[i].dazedUntil) = (false, x, .stand, nil, now + 900)
        self.width = width
        if elsewhere { for k in actors.indices where k != i { actors[k].entering = true } }
        guard !actors[i].leaving else { return }
        arrange(now)
        guard elsewhere || abs(x - actors[i].spot) > 120 else { return }
        center = min(max(center! + (x - actors[i].spot) / width, 0), 1)
        (chosen, unsettled) = (true, true)
        cue(.landed, id)
    }

    // MARK: Sahne

    /// Sahneyi ilerletir. `hovered`: fare üstünde; durup kendini tanıtır, ötekiler susup ona bakar.
    public mutating func step(now: Double, width: Double, hovered: String? = nil) -> [Figure] {
        let elapsed = min(max(0, now - (last ?? now)), 250)
        last = now
        if unsettled || width != self.width {
            self.width = width
            arrange(now)
        }
        enter()
        let focus = actors.firstIndex { $0.held } ?? hovered.flatMap(index)
        if focus == nil { direct(now) } else {
            talk?.until += elapsed
            quietUntil += elapsed
        }
        for i in actors.indices { move(i, now, elapsed, hovered: actors[i].who.id == hovered, hushed: focus != nil) }
        let looked = focus.map { actors[$0].who.id }
        actors.removeAll { $0.out }
        for i in actors.indices { turn(i, toward: looked) }
        return actors.map { show($0, hovered: $0.who.id == hovered, hushed: looked != nil) }
    }

    /// Dörder kişilik gruplar; herkesin yeri.
    private mutating func arrange(_ now: Double) {
        unsettled = false
        if center == nil { (center, moveAt) = (random(0.55...0.75), now + random(300...600) * 1000) }
        let staying = actors.indices.filter { !actors[$0].leaving }, n = staying.count
        guard n > 0 else { return }
        let groups = (n + 3) / 4
        let full = Double(n - groups) * Self.gap + Double(groups - 1) * Self.aisle
        let room = max(1, width - 2 * Self.edge), squeeze = min(1, room / max(1, full)), total = full * squeeze
        var at = min(max(center! * width - total / 2, Self.edge), max(Self.edge, width - Self.edge - total)), next = 0
        for group in 0..<groups {
            for k in 0..<(n / groups + (group < n % groups ? 1 : 0)) {
                if next > 0 { at += (k == 0 ? Self.aisle : Self.gap) * squeeze }
                (actors[staying[next]].spot, actors[staying[next]].group) = (at, group)
                next += 1
            }
        }
    }

    /// Yeni gelenler yakın kenardan tek sıra girer.
    private mutating func enter() {
        let arriving = actors.indices.filter { actors[$0].entering }, fromRight = (center ?? 1) >= 0.35
        for (k, i) in (fromRight ? arriving : arriving.reversed()).enumerated() {
            let away = Self.offstage + Double(k) * 50
            (actors[i].x, actors[i].pose, actors[i].speed, actors[i].entering) = (fromRight ? width + away : -away, .walk, Self.brisk, false)
        }
    }

    private mutating func move(_ i: Int, _ now: Double, _ elapsed: Double, hovered: Bool, hushed: Bool) {
        var a = actors[i]
        defer { actors[i] = a }
        if a.held { return a.pose = .walk }
        if hovered {
            a.until += elapsed
            return a.pose = a.who.calls ? .wave : a.pose == .walk ? .stand : a.pose
        }
        if now < a.dazedUntil { return a.pose = .stand }
        let target = a.leaving ? (a.x < width / 2 ? -Self.offstage : width + Self.offstage) : a.tour ?? a.spot
        let distance = target - a.x
        if a.leaving || abs(distance) > 0.5 {
            a.speed = a.leaving ? Self.bye : max(a.pose == .walk ? a.speed : 0, abs(distance) > 250 ? Self.brisk : Self.calm)
            let reach = a.speed * elapsed / 1000
            (a.pose, a.facesRight) = (.walk, distance > 0)
            if abs(distance) > reach { return a.x += distance > 0 ? reach : -reach }
            a.x = target
            if a.leaving { return a.out = true }
            a.until = a.tour == nil ? now : now + random(2...5) * 1000
            if a.tour != nil { a.habit = .stand }
            if a.greets {
                a.greets = false
                cue(.hello, a.who.id)
            }
        }
        if now >= a.until {
            if a.tour == nil { idle(&a, now) } else { a.tour = nil }
        }
        a.pose = stance(a, hushed)
    }

    /// Konuşmuyorken ne yapacağını seçer.
    private func idle(_ a: inout Actor, _ now: Double) {
        func spend(_ habit: Pose, _ seconds: ClosedRange<Double>) { (a.habit, a.until) = (habit, now + random(seconds) * 1000) }
        func stretch() {
            // Grubun yakın ucundan dışarı; kimsenin üstünde durmasın.
            let spots = actors.filter { $0.group == a.group && !$0.leaving }.map(\.spot), left = spots.min() ?? a.spot, right = spots.max() ?? a.spot
            let away = random(45...75)
            a.tour = min(max(a.spot < (left + right) / 2 ? left - away : right + away, Self.edge), max(Self.edge, width - Self.edge))
        }
        let roll = random(0...1)
        switch a.who.mood {
        case .waiting where a.who.calls: a.habit == .call ? spend(.wait, 8...15) : spend(.call, 6...9)
        case .waiting, .done: roll < 0.4 ? spend(.coffee, 8...14) : roll < 0.7 ? spend(.play, 8...14) : spend(.stand, 5...10)
        case .stuck: spend(.stuck, 10...20)
        case .working: roll < 0.6 ? spend(.work, 15...35) : roll < 0.75 ? spend(.coffee, 8...14) : roll < 0.9 ? spend(.stand, 5...10) : stretch()
        case .background:
            roll < 0.35 ? spend(.watch, 8...16) : roll < 0.55 ? spend(.coffee, 8...14) : roll < 0.75 ? spend(.play, 10...20) : roll < 0.9 ? spend(.sleep, 12...25) : stretch()
        }
    }

    private func stance(_ a: Actor, _ hushed: Bool) -> Pose {
        guard !hushed, let talk, let line = talk.lines.first else { return a.habit }
        if line.who == a.who.id { return line.pose }
        return talk.crowd.contains(a.who.id) && !a.who.calls && a.who.mood != .stuck ? line.others : a.habit
    }

    /// Konuşana, konuşan da konuştuğuna bakar; kimse konuşmuyorsa gruba dönerler.
    private mutating func turn(_ i: Int, toward looked: String?) {
        let a = actors[i]
        guard a.pose != .walk, a.who.id != looked else { return }
        let line = talk?.lines.first
        let id = looked ?? (line?.who == a.who.id ? line?.to : talk?.crowd.contains(a.who.id) == true ? line?.who : nil)
        let group = actors.filter { $0.group == a.group && !$0.leaving }
        let at = id.flatMap(index).map { actors[$0].x } ?? group.reduce(0) { $0 + $1.spot } / Double(max(1, group.count))
        if abs(at - a.x) > 1 { actors[i].facesRight = at > a.x }
    }

    private func show(_ a: Actor, hovered: Bool, hushed: Bool) -> Figure {
        var says: Speech?
        if a.held {
            says = Speech(title: scream, detail: a.who.name)
        } else if hovered {
            says = Speech(title: a.who.name, detail: [a.who.doing, a.who.step].compactMap { $0 }.joined(separator: " · "))
        } else if !hushed, let line = talk?.lines.first, line.who == a.who.id {
            says = Speech(title: line.text, detail: line.tellsWork ? a.who.name + " · " + a.who.doing : a.who.name)
        }
        return Figure(who: a.who, pose: a.pose, x: a.x, facesRight: a.facesRight, pace: a.held ? 2 : a.pose == .walk ? a.speed / 55 : 1, says: says)
    }

    // MARK: Sohbet

    private mutating func cue(_ news: News, _ id: String) {
        let cue = Cue(news: news, id: id)
        if !cues.contains(cue) { cues.append(cue) }
    }

    private func pick(_ count: Int) -> Int { min(count - 1, Int(random(0...Double(count)))) }

    /// Hiç söylenmemişlerden biri; hepsi söylendiyse en eskilerden biri.
    private func fresh(_ texts: [String]) -> Int {
        let new = texts.indices.filter { said[texts[$0]] == nil }
        let old = texts.indices.sorted { (said[texts[$0]] ?? 0, $0) < (said[texts[$1]] ?? 0, $1) }.prefix((texts.count + 2) / 3)
        let choices = new.isEmpty ? Array(old) : new
        return choices[pick(choices.count)]
    }

    private func one(of texts: [String]) -> String { texts[fresh(texts)] }
    private func about(_ waiting: Int) -> String { one(of: Chatter.gossip.map { Chatter.fill($0, actors[waiting].who.name) }) }
    private func topic(_ topics: [[String]]) -> [String] { topics[fresh(topics.map { $0[0] })] }
    private func any(of texts: [String]) -> String { texts[pick(texts.count)] }

    /// Sırayı yönetir: önce olan biten, sonra seni bekleyenler, en son havadan sudan.
    private mutating func direct(_ now: Double) {
        if let current = talk {
            guard now >= current.until else { return }
            talk!.lines.removeFirst()
            let urgent = current.small && (!cues.isEmpty || caller(now) != nil)
            if !urgent, let next = talk!.lines.first, index(next.who) != nil { return begin(next, now) }
            talk = nil
            quietUntil = now + (actors.count > 1 ? random(25...35) : random(40...80)) * 1000
        }
        while !cues.isEmpty {
            if let lines = report(cues.removeFirst()) { return start(lines, small: false, now) }
        }
        if let i = caller(now) { return start(call(i, now), small: false, now) }
        guard now >= quietUntil else { return }
        if let lines = smallTalk(now) { start(lines, small: true, now) } else { quietUntil = now + 3000 }
    }

    private mutating func start(_ lines: [Line], small: Bool, _ now: Double) {
        let group = index(lines[0].who).map { actors[$0].group }
        talk = Talk(lines: lines, until: 0, small: small, crowd: Set(actors.filter { $0.group == group && !$0.leaving }.map(\.who.id)))
        begin(lines[0], now)
    }

    private mutating func begin(_ line: Line, _ now: Double) {
        talk!.until = now + line.seconds * 1000
        turn += 1
        if said.count > 1500 { said = said.filter { turn - $1 < 750 } } // isimli sözler birikmesin
        said[line.text] = turn
        switch line.act {
        case .none: break
        case .leave: if let i = index(line.who), actors[i].gone { actors[i].leaving = true; unsettled = true }
        case .move: (center, moveAt, unsettled) = (random(0.2...0.8), now + random(300...600) * 1000, true)
        }
    }

    private func say(_ i: Int, _ text: String, to: Int? = nil, _ pose: Pose = .talk, others: Pose = .listen, tellsWork: Bool = false, act: Act = .none, seconds: Double? = nil) -> Line {
        Line(who: actors[i].who.id, text: text, to: to.map { actors[$0].who.id }, pose: pose, others: others, tellsWork: tellsWork, act: act,
             seconds: seconds ?? max(2.2, 1.4 + 0.065 * Double(text.count)))
    }

    /// Grubundan sohbet edebilecek biri.
    private func mate(of i: Int) -> Int? {
        let free = actors.indices.filter { $0 != i && actors[$0].group == actors[i].group && actors[$0].isFree }
        return free.isEmpty ? nil : free[pick(free.count)]
    }

    /// Ekranda olup sesini duyurma sırası gelen, en uzun süredir bekleyen.
    private func caller(_ now: Double) -> Int? {
        actors.indices.filter { actors[$0].who.calls && now >= actors[$0].callAt && !actors[$0].gone && (0...width).contains(actors[$0].x) }
            .min { (actors[$0].who.since, actors[$0].who.id) < (actors[$1].who.since, actors[$1].who.id) }
    }

    /// Cevap gelmedikçe araları açılır; her ikincisinde bir arkadaşı da seslenir.
    private mutating func call(_ i: Int, _ now: Double) -> [Line] {
        let turn = actors[i].calls
        actors[i].calls += 1
        actors[i].callAt = now + min(25 + 20 * Double(turn), 120) * 1000
        var lines = [say(i, Chatter.calls[turn % Chatter.calls.count], .wave, tellsWork: true, seconds: 5)]
        if turn % 2 == 1, let friend = mate(of: i) {
            lines.append(say(friend, one(of: Chatter.backup.map { Chatter.fill($0, actors[i].who.name) }), to: i, .wave, seconds: 4))
        }
        return lines
    }

    /// Olan bitenin sohbeti; artık geçerli değilse yok.
    private mutating func report(_ cue: Cue) -> [Line]? {
        guard let i = index(cue.id) else { return nil }
        let who = actors[i].who, friend = mate(of: i), isRobot = who.robot != nil
        func answer(_ text: String, _ pose: Pose = .talk, others: Pose = .listen) -> [Line] { friend.map { [say($0, text, to: i, pose, others: others)] } ?? [] }
        switch cue.news {
        case .hello where !actors[i].gone:
            if cues.count > 2 { return nil } // kalabalık gelirken tek tek selamlaşılmaz; haberler sırada beklemesin
            if isRobot { return [say(i, "Bip! Göreve hazırım.", to: friend, .wave, others: .wave)] + answer("Hoş geldin!", .wave) }
            return [say(i, "Selam!", to: friend, .wave, others: .wave)] + answer("Hoş geldin! Ne iş?") + [say(i, Chatter.about(who)[0], to: friend, tellsWork: true)]
        case .seen where who.seen:
            return [say(i, "Geldi sonunda!", to: friend, .cheer)]
        case .answered where who.mood == .working || who.mood == .background:
            return [say(i, "Cevap geldi, devam!", to: friend, .cheer)]
        case .stuck where who.mood == .stuck:
            return [say(i, "Takıldım galiba…", to: friend, .stuck, tellsWork: true)] + answer(one(of: Chatter.comfort))
        case .freed where who.mood == .working || who.mood == .background:
            return [say(i, "Açıldım, devam!", to: friend, .cheer, others: .cheer)]
        case .done where who.mood == .done:
            return [say(i, isRobot ? "Bip! Görev tamam." : "Bitti!", to: friend, .cheer, others: .cheer, seconds: 3)] + answer(one(of: Chatter.praise), .cheer, others: .cheer)
        case .leave where actors[i].gone:
            // Kalabalık dağılıyorsa tek tek vedalaşılmaz.
            if cues.count > 2 { (actors[i].leaving, unsettled) = (true, true); return nil }
            return [say(i, isRobot ? "Bip bip!" : "Ben kaçtım!", to: friend, .wave, others: .wave, act: .leave)] + answer("Görüşürüz!", .wave, others: .wave)
        case .landed:
            return [say(i, actors.count > 1 ? "Burası güzelmiş, toplanın!" : "Burası güzelmiş.", .wave)]
        default: return nil
        }
    }

    private mutating func smallTalk(_ now: Double) -> [Line]? {
        let free = actors.indices.filter { actors[$0].isFree }
        guard !free.isEmpty else { return nil }
        var a = free[pick(free.count)]
        let roll = random(0...1), waiting = actors.indices.first { actors[$0].who.calls }
        guard var b = mate(of: a) else {
            if let waiting { return [say(a, about(waiting), to: waiting)] }
            return [roll < 0.5 ? say(a, any(of: Chatter.about(actors[a].who)), tellsWork: true) : say(a, one(of: Chatter.alone))]
        }
        if !chosen, waiting == nil, now >= moveAt {
            let words = topic(Chatter.walks)
            return [say(a, words[0], to: b), say(b, words[1], to: a, act: .move)]
        }
        if actors[b].habit == .sleep {
            let words = topic(Chatter.naps)
            return [say(a, words[0], to: b), say(b, words[1], to: a, others: .laugh)]
        }
        if actors[b].who.mood == .stuck {
            return [say(a, "İyi misin?", to: b), say(b, Chatter.about(actors[b].who)[0], to: a, .stuck), say(a, one(of: Chatter.comfort), to: b)]
        }
        if let waiting, roll < 0.25 {
            return [say(a, about(waiting), to: b), say(b, one(of: Chatter.shrugs), to: a)]
        }
        if roll < 0.35, now >= danceAt {
            danceAt = now + 600_000
            return [say(a, one(of: Chatter.dances), to: b, .dance, others: .dance), say(a, "♪ ♫ ♪", to: b, .dance, others: .dance, seconds: 6)]
        }
        if actors[a].who.robot != nil {
            if actors[b].who.robot != nil { return chat(topic(Chatter.bips), a, b) }
            swap(&a, &b) // soruyu insan sorar
        }
        askedWork = !askedWork && roll < 0.5
        if askedWork {
            let asks = actors[b].who.robot != nil ? "Rapor ver." : one(of: Chatter.questions)
            return [say(a, asks, to: b), say(b, any(of: Chatter.about(actors[b].who)), to: a, tellsWork: true), say(a, one(of: Chatter.replies), to: b)]
        }
        return chat(topic(Chatter.jokes), a, b)
    }

    /// Satırları sırayla söylerler, sonuncusuna gülünür.
    private func chat(_ texts: [String], _ a: Int, _ b: Int) -> [Line] {
        texts.enumerated().map { n, text in
            say(n % 2 == 0 ? a : b, text, to: n % 2 == 0 ? b : a, others: n == texts.count - 1 ? .laugh : .listen, seconds: n == texts.count - 1 ? 3.5 : nil)
        }
    }
}
