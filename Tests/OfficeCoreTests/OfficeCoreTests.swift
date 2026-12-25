import Foundation
import Testing
@testable import OfficeCore

/// Uydurma içerikli geçici bir `~/.claude` klasörü.
final class FakeHome {
    let root = FileManager.default.temporaryDirectory.appendingPathComponent("office-" + UUID().uuidString)
    let sessionId = "11111111-1111-1111-1111-111111111111"
    let hostId = "local_22222222-2222-2222-2222-222222222222"
    var transcript: URL { root.appendingPathComponent("projects/-demo/\(sessionId).jsonl") }
    var helpers: URL { root.appendingPathComponent("projects/-demo/\(sessionId)/subagents") }

    init() throws {
        for folder in [root.appendingPathComponent("sessions"), helpers] {
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        }
        try Data().write(to: transcript)
    }

    deinit { try? FileManager.default.removeItem(at: root) }

    func session(status: String, name: String = "ABC-12 deneme işi", extra: [String: Any] = [:]) throws {
        var raw: [String: Any] = ["pid": 42, "sessionId": sessionId, "hostSessionId": hostId, "cwd": "/tmp/demo",
                                  "name": name, "status": status, "statusUpdatedAt": 1000, "startedAt": 500]
        raw.merge(extra) { $1 }
        try JSONSerialization.data(withJSONObject: raw).write(to: root.appendingPathComponent("sessions/42.json"))
    }

    func append(_ row: [String: Any], newline: Bool = true) throws {
        try appendRaw(JSONSerialization.data(withJSONObject: row) + Data((newline ? "\n" : "").utf8))
    }

    func appendRaw(_ data: Data) throws {
        let handle = try FileHandle(forWritingTo: transcript)
        try handle.seekToEnd()
        try handle.write(contentsOf: data)
        try handle.close()
    }

    func call(_ id: String, _ tool: String, _ input: [String: Any] = [:], type: String = "assistant") throws {
        try append(["type": type, "timestamp": "2026-01-01T10:00:00.000Z",
                    "message": ["content": [["type": "tool_use", "id": id, "name": tool, "input": input]]]])
    }

    func result(_ id: String, extra: [String: Any] = [:]) throws {
        var row: [String: Any] = ["type": "user", "timestamp": "2026-01-01T10:00:01.000Z",
                                  "message": ["content": [["type": "tool_result", "tool_use_id": id]]]]
        row.merge(extra) { $1 }
        try append(row)
    }

    var alive = true
    private lazy var reader = OfficeReader(
        claudeHome: root, registry: SessionRegistry(claudeHome: root, isAlive: { [unowned self] _, _ in alive }))

    func look(at now: Date = Date()) -> [OfficeAgent] { reader.snapshot(now: now) }
}

@Test(arguments: [
    ("npm run test -- --watch=false", Activity.test), ("cd api && dotnet test", .test), ("python3 -m pytest -q", .test),
    ("npm run build", .build), ("git push origin develop", .terminal), ("cat > a.txt <<'E'\nx\nE", .code),
    ("cat a.txt | head", .read), ("grep -rn foo src", .read), ("curl localhost:3000", .terminal),
])
func shellCommands(command: String, expected: Activity) {
    #expect(ActivityClassifier.classify(tool: "Bash", input: ["command": command]).activity == expected)
}

@Test(arguments: [
    ("Edit", Activity.code), ("Read", .read), ("Agent", .delegate), ("WebSearch", .web),
    ("mcp__Claude_Browser__computer", .browser), ("mcp__abc__call_jira_tool", .board),
    ("mcp__abc__marketSnapshot", .chart), ("mcp__abc__get_stock_price", .chart), ("mcp__abc__marketing_mail", .generic), ("mcp__abc__bilinmeyen", .generic), ("YeniArac", .generic),
])
func tools(tool: String, expected: Activity) {
    #expect(ActivityClassifier.classify(tool: tool, input: [:]).activity == expected)
}

@Test func runningToolIsShownOnTheDesk() throws {
    let home = try FakeHome()
    try home.session(status: "busy")
    try home.call("a", "Edit", ["file_path": "/tmp/demo/App.cs"])
    let agent = try #require(home.look().first)
    #expect(agent.state == .working && agent.activity == .code && agent.detail == "App.cs")
    #expect(agent.badge == "ABC-12" && agent.folder == "demo" && agent.openId == home.hostId)
}

@Test func openQuestionMeansWaitingUntilAnswered() throws {
    let home = try FakeHome()
    try home.session(status: "busy")
    try home.call("q", "AskUserQuestion")
    #expect(home.look().first?.state == .waiting)
    try home.result("q")
    #expect(home.look().first?.state == .working)
}

@Test func waitingStatusIsHonoured() throws {
    let home = try FakeHome()
    try home.session(status: "waiting", extra: ["waitingFor": "permission prompt"])
    #expect(home.look().first?.state == .waiting)
}

@Test func backgroundCommandEndsWithItsNotification() throws {
    let home = try FakeHome()
    try home.session(status: "idle")
    try home.call("b", "Bash", ["command": "sleep 60"])
    try home.result("b", extra: ["toolUseResult": ["backgroundTaskId": "t1"]])
    #expect(home.look().first?.state == .background)
    try home.append(["type": "queue-operation", "operation": "enqueue",
                     "content": "<task-notification><task-id>t1</task-id><tool-use-id>b</tool-use-id></task-notification>"])
    #expect(home.look().first?.state == .idle)
}

@Test func stoppedOrOrphanedBackgroundCommandsDoNotCount() throws {
    let home = try FakeHome()
    try home.session(status: "idle")
    try home.call("b", "Bash", ["command": "sleep 60"])
    try home.result("b", extra: ["toolUseResult": ["backgroundTaskId": "t1"]])
    #expect(home.look().first?.state == .background)
    try home.session(status: "idle", extra: ["startedAt": 4_000_000_000_000])
    #expect(home.look().first?.state == .idle)
    try home.session(status: "idle")
    try home.call("s", "TaskStop", ["task_id": "t1"])
    #expect(home.look().first?.state == .idle)
}

@Test func blockingQuestionAtTheEndOfATurnKeepsWaiting() throws {
    let home = try FakeHome()
    try home.session(status: "idle")
    let wrapUp = "mcp__ccd_turn__wrap_up"
    try home.call("w", wrapUp, ["recap": "x", "ask": "Hangisi?"])
    #expect(home.look().first?.state == .idle)
    try home.call("w2", wrapUp, ["recap": "x", "ask": "Hangisi?", "blocked": true])
    try home.result("w2")
    #expect(home.look().first?.state == .waiting && home.look().first?.detail == "Hangisi?")
    try home.append(["type": "user", "message": ["content": "ilki"]])
    #expect(home.look().first?.state == .idle)
}

@Test func halfWrittenSessionFileDoesNotEmptyTheDesk() throws {
    let home = try FakeHome()
    try home.session(status: "busy")
    #expect(home.look().count == 1)
    let file = home.root.appendingPathComponent("sessions/42.json")
    try Data(#"{"pid": 42, "sess"#.utf8).write(to: file)
    #expect(home.look().count == 1)
    for _ in 0..<4 { _ = home.look() }
    #expect(home.look().isEmpty)
    try home.session(status: "busy")
    #expect(home.look().count == 1)
    try FileManager.default.removeItem(at: file)
    #expect(home.look().isEmpty)
}

@Test func oldBackgroundCommandIsFoundOnFirstRead() throws {
    let home = try FakeHome()
    try home.session(status: "idle", extra: ["statusUpdatedAt": 900_000])
    try home.call("b", "Bash", ["command": "sleep 600"])
    try home.result("b", extra: ["toolUseResult": ["backgroundTaskId": "t1"]])
    let filler = Data(("{\"type\":\"system\",\"x\":\"" + String(repeating: "a", count: 200_000) + "\"}\n").utf8)
    for _ in 0..<10 { try home.appendRaw(filler) }
    try home.call("r", "Read")
    try home.result("r")
    #expect(home.look().first?.state == .background)
}

@Test func helperLifetimeFollowsItsOwner() throws {
    let home = try FakeHome()
    try home.session(status: "idle")
    let log = home.helpers.appendingPathComponent("agent-x.jsonl")
    try Data().write(to: log)
    try Data(#"{"agentType":"demo:tester"}"#.utf8).write(to: home.helpers.appendingPathComponent("agent-x.meta.json"))
    func silent(minutes: Double) throws {
        try FileManager.default.setAttributes([.modificationDate: Date().addingTimeInterval(-minutes * 60)], ofItemAtPath: log.path)
    }
    try silent(minutes: 20)
    #expect(home.look().count == 1) // sahibi tanımıyor, uzun süredir sessiz
    try home.call("a", "Agent")
    try home.result("a", extra: ["toolUseResult": ["agentId": "x", "isAsync": true]])
    #expect(home.look().count == 2) // sahibi çalıştığını biliyor
    try home.session(status: "idle", extra: ["startedAt": Date().timeIntervalSince1970 * 1000])
    #expect(home.look().count == 1) // süreç yeniden başladı
    try home.session(status: "idle")
    let now = ISO8601DateFormatter()
    now.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
    try home.append(["type": "queue-operation", "timestamp": now.string(from: Date()),
                     "content": "<task-notification><task-id>x</task-id><status>failed</status></task-notification>"])
    #expect(home.look().count == 1) // bitti bildirimi geldi
}

@Test func planStepsAdvance() throws {
    let home = try FakeHome()
    try home.session(status: "busy")
    let plan = "mcp__ccd_turn__update_plan"
    try home.call("p", plan, ["items": [["content": "bir", "status": "in_progress"], ["content": "iki", "status": "pending"]]])
    #expect(home.look().first?.step == "bir")
    try home.call("p2", plan, ["advance": true])
    #expect(home.look().first?.step == "iki")
}

@Test func requestCopiesAndHalfLinesAreIgnored() throws {
    let home = try FakeHome()
    try home.session(status: "busy")
    try home.appendRaw(Data(#"{"type":"api-request-blob","message":{"content":[{"type":"tool_use","id":"q","name":"AskUserQuestion","input":{}}]}}"#.utf8) + Data("\n".utf8))
    #expect(home.look().first?.state == .working)
    let row = Data(#"{"type":"assistant","message":{"content":[{"type":"tool_use","id":"q","name":"AskUserQuestion","input":{}}]}}"#.utf8)
    try home.appendRaw(row.prefix(40))
    #expect(home.look().first?.state == .working)
    try home.appendRaw(row.dropFirst(40) + Data("\n".utf8))
    #expect(home.look().first?.state == .waiting)
}

@Test func onlyTheEndOfAHugeTranscriptMatters() throws {
    let home = try FakeHome()
    try home.session(status: "busy")
    let filler = Data(("{\"type\":\"system\",\"x\":\"" + String(repeating: "a", count: 200_000) + "\"}\n").utf8)
    for _ in 0..<30 { try home.appendRaw(filler) }
    try home.call("t", "Bash", ["command": "swift test"])
    #expect(home.look().first?.activity == .test)
}

@Test func helpersSitNextToTheirOwnerUntilFinished() throws {
    let home = try FakeHome()
    try home.session(status: "idle")
    let meta = home.helpers.appendingPathComponent("agent-x.meta.json")
    try Data().write(to: home.helpers.appendingPathComponent("agent-x.jsonl"))
    try Data(#"{"agentType":"demo:reviewer","description":"inceleme"}"#.utf8).write(to: meta)
    let agents = home.look()
    #expect(agents.count == 2 && agents[0].state == .background)
    #expect(agents[1].role == "reviewer" && agents[1].parentId == agents[0].id && agents[1].openId == home.hostId)
    try Data(#"{"agentType":"demo:reviewer","description":"inceleme","finished":true}"#.utf8).write(to: meta)
    #expect(home.look().count == 1)
}

@Test func deadProcessesLeaveTheOffice() throws {
    let home = try FakeHome()
    try home.session(status: "busy")
    home.alive = false
    #expect(home.look().isEmpty)
}

@Test func onlyWellFormedIdsAreOpenable() {
    #expect(OfficeReader.isOpenable("local_22222222-2222-2222-2222-222222222222"))
    #expect(!OfficeReader.isOpenable("local_x&open=1"))
    #expect(!OfficeReader.isOpenable("local_22222222-2222-2222-2222-222222222222\nx"))
}

@Test func badges() {
    #expect(OfficeReader.badge("ABC-581 uzun bir başlık") == "ABC-581")
    #expect(OfficeReader.badge("Docker build output analysis") == "Docker build")
}

private func worker(_ id: String, _ state: AgentState = .working, of owner: String? = nil, badge: String = "", since: Double = 0,
                    stuck: Double? = nil, openId: String? = nil) -> OfficeAgent {
    OfficeAgent(id: id, parentId: owner, role: "session", title: "", badge: badge, folder: "", state: state,
                activity: .code, bubble: "", detail: nil, step: nil, since: since, stuckSince: stuck, openId: openId)
}

@Test func everyWorkingAgentEarnsOneCoinPerMinute() {
    var wallet = Wallet(earned: 10)
    var winners: [String] = []
    for second in 0...120 { winners += wallet.tick([worker("a"), worker("b"), worker("c", .idle), worker("d", .waiting)], now: Double(second) * 1000) }
    #expect(wallet.earned == 14 && winners.sorted() == ["a", "a", "b", "b"])
}

@Test func sleepingMacDoesNotEarn() {
    var wallet = Wallet()
    _ = wallet.tick([worker("a")], now: 0)
    _ = wallet.tick([worker("a")], now: 8 * 3_600_000)
    #expect(wallet.earned == 0)
}

@Test func officeSurvivesRestartAndBrokenFileIsKept() throws {
    let folder = FileManager.default.temporaryDirectory.appendingPathComponent("office-" + UUID().uuidString)
    defer { try? FileManager.default.removeItem(at: folder) }
    let store = OfficeStore(folder: folder)
    #expect(store.load() == SavedOffice())
    try store.save(SavedOffice(earned: 7, design: "{\"a\":1}"))
    #expect(store.load() == SavedOffice(earned: 7, design: "{\"a\":1}"))
    try Data("bozuk".utf8).write(to: folder.appendingPathComponent("ofis.json"))
    #expect(store.load() == SavedOffice())
    #expect(try FileManager.default.contentsOfDirectory(atPath: folder.path).count == 1)
}

/// Sahte süreçler: hangi pid yaşıyor, hangi sinyali aldı.
private final class FakeProcesses {
    var alive: Set<Int32>
    var sent: [(Int32, Int32)] = []
    let diesOn: Int32?
    let folder = FileManager.default.temporaryDirectory.appendingPathComponent("close-" + UUID().uuidString)

    init(diesOn: Int32?, status: String, procStart: String? = "Wed Dec 23 10:00:00 2026") throws {
        alive = [501, 502]
        self.diesOn = diesOn
        try FileManager.default.createDirectory(at: folder.appendingPathComponent("sessions"), withIntermediateDirectories: true)
        for (pid, id) in [(501, "local_a"), (502, "local_b")] {
            var raw: [String: Any] = ["pid": pid, "sessionId": "s\(pid)", "hostSessionId": id, "status": status]
            raw["procStart"] = procStart
            try JSONSerialization.data(withJSONObject: raw).write(to: folder.appendingPathComponent("sessions/\(pid).json"))
        }
    }
    deinit { try? FileManager.default.removeItem(at: folder) }

    func close(_ id: String, evenIfBusy: Bool = false) -> CloseResult {
        SessionCloser(registry: SessionRegistry(claudeHome: folder, isAlive: { pid, _ in self.alive.contains(pid) }), patience: 0.2) { pid, signal in
            self.sent.append((pid, signal))
            if signal == self.diesOn { self.alive.remove(pid) }
        }.close(id, evenIfBusy: evenIfBusy)
    }
}

@Test func closingStopsOnlyTheChosenSession() throws {
    let fake = try FakeProcesses(diesOn: SIGINT, status: "idle")
    #expect(fake.close("local_a") == .closed)
    #expect(fake.alive == [502] && fake.sent.count == 1)
    #expect(fake.close("local_a") == .gone)
}

@Test func busySessionIsLeftAloneUnlessConfirmed() throws {
    let fake = try FakeProcesses(diesOn: SIGTERM, status: "busy")
    #expect(fake.close("local_a") == .busy && fake.sent.isEmpty)
    #expect(fake.close("local_a", evenIfBusy: true) == .closed)
    #expect(fake.sent.map(\.1) == [SIGINT, SIGTERM])
}

@Test func stubbornOrUnverifiedProcessIsNeverForceKilled() throws {
    let stubborn = try FakeProcesses(diesOn: nil, status: "idle")
    #expect(stubborn.close("local_a") == .failed && !stubborn.sent.contains { $0.1 == SIGKILL })
    let unknown = try FakeProcesses(diesOn: SIGINT, status: "idle", procStart: nil)
    #expect(unknown.close("local_a") == .failed && unknown.sent.isEmpty)
}

@Test func noticesSkipShortTurnsAndFlickers() {
    var rules = NoticeRules()
    func run(_ state: AgentState, _ seconds: ClosedRange<Int>) -> [Notice.Kind] {
        seconds.flatMap { rules.tick([worker("a", state)], now: Double($0) * 1000).map(\.kind) }
    }
    #expect(run(.idle, 0...5) == [])
    #expect(run(.working, 6...20) + run(.idle, 21...40) == [], "kısa tur")
    #expect(run(.working, 41...120) + run(.idle, 121...123) + run(.working, 124...130) == [], "hemen devam etti")
    #expect(run(.waiting, 131...132) + run(.working, 133...140) == [], "anlık bekleme")
    #expect(run(.waiting, 141...160) == [.waiting])
    #expect(run(.working, 161...200) + run(.background, 201...230) == [], "arka plan sürüyor")
    #expect(run(.idle, 231...260) == [.done])
}

@Test func sessionAlreadyWaitingAtLaunchIsNotAnnounced() {
    var rules = NoticeRules()
    #expect((0...20).flatMap { rules.tick([worker("a", .waiting)], now: Double($0) * 1000) }.isEmpty)
}

// Örnek kayıtlardaki araç çağrısının anı.
private let callAt = ISO8601DateFormatter().date(from: "2026-01-01T10:00:00Z")!

@Test func silentWorkIsStuckAfterFifteenMinutes() throws {
    let home = try FakeHome()
    try home.session(status: "busy")
    try home.call("a", "Bash", ["command": "npm test"])
    func stuck(_ minutes: Double) -> Double? { home.look(at: callAt + minutes * 60).first?.stuckSince }
    #expect(stuck(14.9) == nil)
    var minute = 14.9
    while minute < 15.1 { _ = stuck(minute); minute += 1.0 / 60 }
    #expect(stuck(15.2) == callAt.timeIntervalSince1970 * 1000)
    try home.result("a")
    #expect(stuck(10) == nil, "sonuç gelince süre baştan başlar")
}

@Test func progressResetsTheClockAndWaitingIsNotStuck() throws {
    var rules = StuckRules()
    func look(_ minute: Double, progress: Double) -> Double? {
        rules.begin(now: minute * 60_000)
        defer { rules.end() }
        return rules.stuckSince("a", progressAt: progress * 60_000, now: minute * 60_000)
    }
    #expect(look(0, progress: 0) == nil)
    #expect(look(600, progress: 0) == nil, "Mac uyudu")
    #expect(look(616, progress: 600) == 36_000_000.0)
    #expect(look(616.01, progress: 616) == nil, "yeniden ilerledi")

    let home = try FakeHome()
    try home.session(status: "busy")
    try home.call("q", "AskUserQuestion")
    let waiting = try #require(home.look(at: callAt + 7200).first)
    #expect(waiting.state == .waiting && waiting.stuckSince == nil)
}

@Test func workingHelperKeepsItsOwnerUnstuck() throws {
    let home = try FakeHome()
    try home.session(status: "busy")
    try home.call("a", "Agent")
    let helper = home.helpers.appendingPathComponent("agent-x")
    try Data(#"{"agentType":"tester","description":"dene"}"#.utf8).write(to: helper.appendingPathExtension("meta.json"))
    try Data().write(to: helper.appendingPathExtension("jsonl"))
    let agents = home.look(at: Date())
    #expect(agents.count == 2 && agents.allSatisfy { $0.stuckSince == nil })
}

@Test func stuckIsAnnouncedOnceAndOnlyForTheOwner() {
    var rules = NoticeRules()
    let fine = [worker("a"), worker("a/r", of: "a")], bad = [worker("a", stuck: 1), worker("a/r", of: "a", stuck: 1)]
    #expect(rules.tick(fine, now: 0).isEmpty)
    #expect(rules.tick(bad, now: 1000).map(\.agent.id) == ["a"])
    #expect(rules.tick(bad, now: 2000).isEmpty)
    #expect(rules.tick([worker("a"), worker("a/r", of: "a")], now: 3000).isEmpty)
    #expect(rules.tick([worker("a"), worker("a/r", of: "a", stuck: 1)], now: 4000).map(\.agent.id) == ["a/r"])
    var late = NoticeRules()
    #expect(late.tick(bad, now: 0).isEmpty, "açılışta zaten takılıydı")
}

@Test func jumpingWalksThroughTheWaitingLine() {
    var line = WaitingLine()
    let agents = [worker("yeni", .waiting, since: 20, openId: "x"), worker("eski", .waiting, since: 10, openId: "x"),
                  worker("terminal", .waiting, since: 1), worker("calisan", since: 0, openId: "x")]
    #expect(line.next(agents, now: 0)?.id == "eski")
    #expect(line.next(agents, now: 5_000)?.id == "yeni")
    #expect(line.next(agents, now: 10_000)?.id == "eski", "başa döndü")
    #expect(line.next(agents, now: 200_000)?.id == "eski", "aradan zaman geçti")
    #expect(line.next(Array(agents.suffix(2)), now: 201_000) == nil)
}

private func utc(_ day: Int, _ hour: Int, _ minute: Int = 0, _ second: Int = 0) -> Date {
    ISO8601DateFormatter().date(from: String(format: "2026-03-%02dT%02d:%02d:%02dZ", day, hour, minute, second))!
}
private var calendar: Calendar { var c = Calendar(identifier: .gregorian); c.timeZone = TimeZone(identifier: "UTC")!; return c }

@Test func boardAddsUpTodayAndStartsFreshTomorrow() {
    var records = Records()
    func run(_ agents: [OfficeAgent], from start: Date, seconds: Int) {
        for s in 0...seconds { _ = records.tick(agents, finished: [], now: start + Double(s), calendar: calendar) }
    }
    // Aynı işin iki oturumu tek satır; robotu çalışan oturum da çalışıyor sayılır.
    run([worker("a", badge: "ABC-1"), worker("b", .background, badge: "ABC-1"), worker("b/r", of: "b"), worker("c", .idle, badge: "ABC-2"),
         worker("d", .waiting, badge: "ABC-3")], from: utc(1, 10), seconds: 120)
    #expect(records.board.jobs.map(\.badge) == ["ABC-1"] && records.board.jobs[0].minutes == 4 && records.board.minutes == 4)
    _ = records.tick([], finished: ["a"], now: utc(1, 11), calendar: calendar)
    #expect(records.board.done == 1)
    _ = records.tick([], finished: [], now: utc(2, 0, 1), calendar: calendar)
    #expect(records.board.done == 0 && records.board.jobs.isEmpty && records.done == 1)
}

@Test func badgesAreEarnedOnce() {
    var records = Records()
    #expect(records.tick([], finished: ["a"], now: utc(1, 14), calendar: calendar) == [.first])
    #expect(records.tick([], finished: ["a"], now: utc(1, 3), calendar: calendar) == [.night])
    #expect(records.tick([], finished: ["a"], now: utc(1, 5), calendar: calendar) == [.early])
    #expect(records.tick([], finished: Array(repeating: "a", count: 7), now: utc(1, 14), calendar: calendar) == [.ten, .busyDay])
    #expect(records.tick((1...5).map { worker("s\($0)") }, finished: [], now: utc(1, 15), calendar: calendar) == [.crowd])
    for day in 2...19 { #expect(records.tick([], finished: ["a"], now: utc(day, 14), calendar: calendar) == []) }
    #expect(records.tick([], finished: ["a"], now: utc(20, 14), calendar: calendar) == [.regular])
}

@Test func marathonCountsOnlyUninterruptedWork() {
    func longest(breakAt: Int?) -> Int {
        var records = Records()
        for second in 0...3600 {
            let state: AgentState = breakAt.map { ($0..<$0 + 30).contains(second) } == true ? .idle : .working
            _ = records.tick([worker("a", state)], finished: [], now: utc(1, 9) + Double(second), calendar: calendar)
        }
        _ = records.tick([worker("a", .idle)], finished: ["a"], now: utc(1, 10, 0, 5), calendar: calendar)
        return records.longest
    }
    #expect(longest(breakAt: nil) == 60 && longest(breakAt: 1800) == 29)
}

@Test func recordsSurviveRestartAndMissingFields() throws {
    var records = Records()
    for s in 0...90 { _ = records.tick([worker("a", badge: "ABC-1")], finished: s == 90 ? ["a"] : [], now: utc(1, 10) + Double(s), calendar: calendar) }
    let office = SavedOffice(earned: 3, records: records)
    let back = try JSONDecoder().decode(SavedOffice.self, from: JSONEncoder().encode(office))
    #expect(back == office && back.records?.board == records.board)
    let old = try JSONDecoder().decode(SavedOffice.self, from: Data(#"{"earned":16}"#.utf8))
    #expect(old.earned == 16 && old.records == nil)
    let partial = try JSONDecoder().decode(SavedOffice.self, from: Data(#"{"earned":5,"records":{"done":4,"jobs":"bozuk"}}"#.utf8))
    #expect(partial.earned == 5 && partial.records?.done == 4)
}

/// Ekibi hızlı ileri sarar. Şans, tohumu belli bir dizidir; her çalıştırmada aynı.
private struct Stage {
    var crew: Crew
    var now = 0.0, figures: [Crew.Figure] = []
    let width = 1500.0

    init(seed: UInt32 = 1) {
        var state = seed
        crew = Crew { range in
            state = state &* 1_664_525 &+ 1_013_904_223
            return range.lowerBound + Double(state) / 4_294_967_296 * (range.upperBound - range.lowerBound)
        }
    }

    /// Her adımdaki görüntü; saniyede 20 adım.
    @discardableResult
    mutating func run(_ seconds: Double, _ agents: [OfficeAgent], hovered: String? = nil) -> [[Crew.Figure]] {
        crew.look(agents, now: now)
        return (0..<Int(seconds * 20)).map { _ in
            now += 50
            figures = crew.step(now: now, width: width, hovered: hovered)
            return figures
        }
    }

    subscript(id: String) -> Crew.Figure? { figures.first { $0.who.id == id } }
}

private func said(_ film: [[Crew.Figure]]) -> [String] {
    film.flatMap { $0.compactMap { $0.says?.title } }.reduce(into: []) { if $0.last != $1 { $0.append($1) } }
}

@Test func everyActiveAgentStaysOnScreenAndChats() {
    var stage = Stage()
    let team = [worker("a", badge: "ABC-1"), worker("b", badge: "ABC-2"), worker("c", .background, badge: "ABC-3"), worker("d", .idle), worker("e", .idle)]
    stage.run(25, team)
    #expect(stage.figures.map(\.who.id) == ["a", "b", "c"], "boştakiler gelmez")
    let film = stage.run(1500, team)
    #expect(film.allSatisfy { $0.count == 3 && $0.allSatisfy { (0...stage.width).contains($0.x) } }, "kimse çıkıp gitmez")
    #expect(film.allSatisfy { $0.filter { $0.says != nil }.count <= 1 }, "balonlar üst üste binmesin diye tek kişi konuşur")
    #expect(Set(film.flatMap { $0.filter { $0.says != nil }.map(\.who.id) }).count == 3 && Set(said(film)).count > 40)
    let poses = Set(film.flatMap { $0.map(\.pose) })
    #expect(poses.isSuperset(of: [.talk, .listen, .laugh, .work, .coffee, .walk]), "\(poses)")
    // Konuşan ile dinleyen birbirine döner.
    let pairs = film.compactMap { figures -> (Crew.Figure, Crew.Figure)? in
        guard let speaker = figures.first(where: { $0.pose == .talk }), let listener = figures.first(where: { $0.pose == .listen }), figures.count(where: { $0.pose == .listen }) == 1 else { return nil }
        return (speaker, listener)
    }
    #expect(!pairs.isEmpty && pairs.allSatisfy { $1.facesRight == ($0.x > $1.x) })
}

/// Kimse beklemiyorken iki sohbet arası yarım dakikadır; bütün konular bitmeden hiçbiri yinelenmez.
@Test func chatsAreHalfAMinuteApartAndDoNotRepeat() {
    var stage = Stage(seed: 3)
    let team = [worker("a", badge: "ABC-1"), worker("b", badge: "ABC-2")]
    stage.run(60, team)
    let film = stage.run(7200, team)
    let quiet = film.map { $0.allSatisfy { $0.says == nil } }.split(separator: false).dropFirst().dropLast().map { Double($0.count) / 20 }
    #expect(quiet.count > 150 && quiet.allSatisfy { (24...40).contains($0) }, "\(quiet.min() ?? 0)...\(quiet.max() ?? 0)")
    let openers = Set(Chatter.jokes.map { $0[0] }), told = said(film).filter(openers.contains)
    #expect(told.count > 80 && Set(told).count == told.count)
    #expect(openers.count == Chatter.jokes.count, "ilk satırlar ayrı olmalı")
    // Balon iki satırdır, satıra 24 harf sığar.
    let texts = (Chatter.jokes + Chatter.naps + Chatter.walks + Chatter.bips).flatMap { $0 } + Chatter.questions + Chatter.replies + Chatter.praise
        + Chatter.comfort + Chatter.shrugs + Chatter.screams + Chatter.alone + Chatter.dances + Chatter.calls
    for text in texts {
        let lines = text.split(separator: " ").reduce(into: [""]) { lines, word in
            let longer = lines.last! + (lines.last!.isEmpty ? "" : " ") + word
            if longer.count <= 24 { lines[lines.count - 1] = longer } else { lines.append(String(word)) }
        }
        #expect(lines.count <= 2 && lines.allSatisfy { $0.count <= 24 }, "\(text)")
    }
}

/// Asıl söz: kimse ekranın ortasında yok olmaz, bir yerden bir yere sıçramaz.
@Test func nobodyVanishesOrJumpsWhileTheOfficeChanges() {
    var stage = Stage(seed: 7), dice = SystemRandomNumberGenerator(), before: [String: Double] = [:], seen = 0
    for _ in 0..<1500 {
        let states: [AgentState] = [.working, .working, .waiting, .background, .idle, .idle]
        var team = (0..<6).filter { _ in Int.random(in: 0..<5, using: &dice) > 0 }.map { worker("s\($0)", states.randomElement(using: &dice)!, stuck: Int.random(in: 0..<9, using: &dice) == 0 ? 1 : nil, openId: "x") }
        if let owner = team.first { team += (0..<Int.random(in: 0..<4, using: &dice)).map { worker("r\($0)", of: owner.id) } }
        for figures in stage.run(Double.random(in: 0.05...6, using: &dice), team) {
            let after = Dictionary(uniqueKeysWithValues: figures.map { ($0.who.id, $0.x) })
            for (id, x) in before {
                if let next = after[id] { #expect(abs(next - x) <= 6) } else { #expect(x < 0 || x > stage.width, "\(id) ekranın ortasında kayboldu: \(x)") }
            }
            for (id, x) in after where before[id] == nil { #expect(x < 0 || x > stage.width, "\(id) ekranın ortasında belirdi: \(x)") }
            #expect(figures.count { $0.says != nil } <= 1)
            before = after
            seen = max(seen, figures.count)
        }
        if let id = before.keys.randomElement(), Bool.random() { stage.crew.open(id, now: stage.now) }
    }
    #expect(seen >= 6)
    stage.run(60, [])
    #expect(stage.figures.isEmpty, "herkes çıktı, ekran dışında unutulan yok")
}

@Test func waitingAgentCallsUntilItsChatIsOpened() {
    var stage = Stage()
    let team = [worker("a", .waiting, badge: "ABC-1", openId: "x"), worker("b", badge: "ABC-2")]
    let arrival = stage.run(12, team)
    #expect(said(arrival).first == "Yardımın lazım!" && stage["a"]?.who.tone == "waiting")
    #expect(arrival.contains { $0.contains { $0.says?.detail.hasPrefix("ABC-1") == true } })
    let life = stage.run(300, team)
    #expect(Set(said(life)).isSuperset(of: Chatter.calls) && said(life).contains { $0.contains("ABC-1") }, "arkadaşı da seslenir")
    let poses: Set<Crew.Pose> = Set(life.flatMap { $0.filter { $0.who.id == "a" }.map(\.pose) })
    #expect(poses.isSuperset(of: [.wave, .call, .wait]))
    stage.crew.open("a", now: stage.now)
    let calm = said(stage.run(200, team))
    #expect(calm.contains("Geldi sonunda!") && Set(calm).isDisjoint(with: Chatter.calls) && stage["a"]?.who.tone == "calm")
    #expect(!Set(said(stage.run(110, team)) + said(stage.run(30, team))).isDisjoint(with: Chatter.calls), "hâlâ cevapsızsa yeniden seslenir")
    #expect(said(stage.run(10, [worker("a", badge: "ABC-1"), team[1]])).contains("Cevap geldi, devam!"))
}

@Test func finishedAgentCelebratesSaysGoodbyeAndWalksOut() {
    var stage = Stage()
    let team = [worker("a"), worker("b"), worker("c")]
    stage.run(20, team)
    let party = stage.run(9, [worker("a", .idle), team[1], team[2]])
    #expect(said(party).contains("Bitti!") && party.contains { $0.count { $0.pose == .cheer } == 3 }, "hep birlikte kutlarlar")
    stage.run(5, team)
    let back = stage.run(60, team)
    #expect(!said(back).contains("Ben kaçtım!") && back.last!.count == 3, "yeniden işe başlayan gitmez")
    for _ in 0..<60 { stage.run(1, [worker("a", .idle), team[1], team[2]]) }
    #expect(stage.figures.map(\.who.id) == ["b", "c"])
    // Oturumu kapanan kutlama yapmadan vedalaşır.
    let leaving = stage.run(20, [team[1]])
    #expect(said(leaving).contains("Ben kaçtım!") && !said(leaving).contains("Bitti!") && stage.figures.map(\.who.id) == ["b"])
}

@Test func newcomerIsWelcomed() {
    var stage = Stage()
    #expect(!said(stage.run(20, [worker("a"), worker("b")])).contains("Selam!"), "hep birlikte gelirken selamlaşmazlar")
    let film = said(stage.run(25, [worker("a"), worker("b"), worker("c", badge: "ABC-9")]))
    let hello = film.firstIndex(of: "Selam!")
    #expect(hello != nil && film[hello! + 1] == "Hoş geldin! Ne iş?" && film[hello! + 2] == "Kod yazıyorum.")
}

@Test func hoveringIntroducesAndCarryingMovesTheWholeCrew() throws {
    var stage = Stage()
    let team = [worker("a", badge: "ABC-1"), worker("b", badge: "ABC-2"), worker("c", badge: "ABC-3")]
    stage.run(20, team)
    let x = try #require(stage["a"]?.x)
    stage.run(5, team, hovered: "a")
    #expect(stage["a"]?.x == x && stage["a"]?.says?.title == "ABC-1" && stage["b"]?.says == nil && stage["b"]?.facesRight == false, "susup ona bakarlar")
    stage.crew.grab("a")
    stage.crew.carry("a", to: 400)
    stage.run(3, team, hovered: "a")
    #expect(stage["a"]?.x == 400 && Chatter.screams.contains(stage["a"]?.says?.title ?? ""))
    stage.crew.drop("a", at: 300, width: stage.width, now: stage.now)
    stage.run(0.5, team)
    #expect(stage["a"]?.x == 300 && stage["a"]?.pose == .stand)
    #expect(said(stage.run(20, team)).contains("Burası güzelmiş, toplanın!"))
    let life = stage.run(1200, team)
    #expect(life.allSatisfy { $0.allSatisfy { $0.x < 600 } }, "kullanıcının seçtiği yerde kalırlar")
    stage.crew.vanish()
    stage.run(0.05, team)
    #expect(stage.figures.allSatisfy { $0.x < 0 }, "yeniden yakın kenardan girerler")
}

@Test func crowdFitsAndRobotsStandNextToTheirOwner() {
    var stage = Stage()
    let crowd = (0..<20).map { worker("s\($0)", $0 == 19 ? .waiting : .working, since: Double($0)) } + [worker("r", of: "s3")]
    stage.run(0.05, crowd)
    stage.run(30, crowd)
    #expect(stage.figures.count == Crew.most && stage["s19"] != nil && stage["r"] == nil, "sığmazsa bekleyen öne geçer, robot dışarıda kalır")
    let xs = stage.figures.map(\.x).sorted()
    #expect(xs.first! >= 0 && xs.last! <= stage.width)
    var small = Stage()
    small.run(20, [worker("a"), worker("b"), worker("c")])
    small.run(20, [worker("a"), worker("b"), worker("c"), worker("r1", of: "a"), worker("r2", of: "a")])
    #expect(small.figures.map(\.who.id) == ["a", "r1", "r2", "b", "c"])
}

/// Uydurma bir GitHub deposu, onu geliştiren biri ve onu indirmiş biri.
private final class FakeRemote {
    let root = FileManager.default.temporaryDirectory.appendingPathComponent("depo-" + UUID().uuidString)
    var author: URL { root.appendingPathComponent("yazar") }
    var clone: URL { root.appendingPathComponent("indiren") }

    init() throws {
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        git(root, "init", "--quiet", "--bare", "--initial-branch=main", "github")
        git(root, "clone", "--quiet", "github", "yazar")
        try FileManager.default.createDirectory(at: author.appendingPathComponent("Sources/OfficeCore"), withIntermediateDirectories: true)
        try write("a", "Sources/OfficeCore/a.swift", in: author)
        try publish("ilk hali", "build.sh")
        git(root, "clone", "--quiet", "github", "indiren")
    }

    deinit { try? FileManager.default.removeItem(at: root) }

    func write(_ text: String, _ name: String, in folder: URL) throws { try Data(text.utf8).write(to: folder.appendingPathComponent(name)) }

    func read(_ name: String) -> String? { try? String(contentsOf: clone.appendingPathComponent(name), encoding: .utf8) }

    func publish(_ title: String, _ file: String) throws {
        try write(title, file, in: author)
        commit(author, title)
        git(author, "push", "--quiet", "origin", "HEAD:main")
    }

    func commit(_ folder: URL, _ title: String) {
        git(folder, "add", "-A")
        git(folder, "-c", "user.name=Deneme", "-c", "user.email=deneme@example.com", "-c", "commit.gpgsign=false", "commit", "--quiet", "-m", title)
    }

    @discardableResult func git(_ folder: URL, _ arguments: String...) -> String {
        let done = SourceFolder.run("/usr/bin/git", arguments, in: folder, patience: 30, withErrors: true)
        #expect(done.ok, "git \(arguments): \(done.output)")
        return done.output.trimmingCharacters(in: .whitespacesAndNewlines)
    }
}

@Test func updateBringsTheNewestVersionAndKeepsTheOldOneWhenItDoesNotBuild() throws {
    let remote = try FakeRemote()
    let source = try #require(SourceFolder.above(remote.clone.appendingPathComponent("dist/Deskville.app")))
    #expect(source.url.lastPathComponent == "indiren")
    #expect(SourceFolder.above(remote.root.appendingPathComponent("baska/Deskville.app")) == nil)
    #expect(try source.news() == [])
    #expect(try source.update { _ in Issue.record("yenisi yokken derlenmemeli"); return true } == false)

    try remote.publish("kedi geldi", "kedi.txt")
    try remote.publish("kedi uyudu", "kedi.txt")
    #expect(try source.news() == ["kedi uyudu", "kedi geldi"])
    #expect(remote.read("kedi.txt") == nil) // bakmak dosyalara dokunmaz

    // Kullanıcının kendi dosyası ve ilgisiz değişikliği iki durumda da yerinde kalır.
    try remote.write("not", "notlarim.txt", in: remote.clone)
    try remote.write("benim", "build.sh", in: remote.clone)
    let old = remote.git(remote.clone, "rev-parse", "HEAD")
    #expect(throws: SourceFolder.Trouble.notBuilt) { try source.update { _ in remote.read("kedi.txt") != "kedi uyudu" } }
    #expect(remote.git(remote.clone, "rev-parse", "HEAD") == old)
    #expect(remote.read("kedi.txt") == nil)
    #expect(try source.news().count == 2)
    #expect(try source.update { _ in remote.read("kedi.txt") == "kedi uyudu" })
    #expect(remote.read("notlarim.txt") == "not" && remote.read("build.sh") == "benim")
    #expect(try source.news() == [])
}

@Test func updateNeverOverwritesYourOwnWork() throws {
    let remote = try FakeRemote()
    let source = try #require(SourceFolder(remote.clone))
    let build: (URL) -> Bool = { _ in Issue.record("derlenmemeli"); return true }
    try remote.publish("yeni betik", "build.sh")
    try remote.write("benim", "build.sh", in: remote.clone)
    #expect(throws: SourceFolder.Trouble.ownChanges) { try source.update(build: build) }
    #expect(remote.read("build.sh") == "benim")

    remote.commit(remote.clone, "benim işim")
    #expect(throws: SourceFolder.Trouble.ownCommits) { try source.update(build: build) }
    #expect(remote.read("build.sh") == "benim")

    try FileManager.default.removeItem(at: remote.root.appendingPathComponent("github"))
    #expect(throws: SourceFolder.Trouble.unreachable) { try source.news() }
    remote.git(remote.clone, "switch", "--quiet", "--create", "deneme")
    #expect(throws: SourceFolder.Trouble.unlinked) { try source.news() }
}
