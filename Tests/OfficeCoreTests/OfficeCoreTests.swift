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

/// Sahneyi hızlı ileri sarar; `random` hep ortayı verir.
private struct Stage {
    var stroll = Stroll { ($0.lowerBound + $0.upperBound) / 2 }
    var now = 0.0, scene: Stroll.Scene?
    let width = 1500.0

    /// Geçen sahneleri, art arda aynı olanları tek sayarak döner.
    mutating func run(_ seconds: Double, _ agents: [OfficeAgent], hovered: Bool = false) -> [Stroll.Scene?] {
        var seen: [Stroll.Scene?] = []
        stroll.look(agents, now: now)
        for _ in 0..<Int(seconds * 20) {
            now += 50
            scene = stroll.step(now: now, width: width, hovered: hovered)
            if seen.isEmpty || seen.last! != scene { seen.append(scene) }
        }
        return seen
    }
}

@Test func waitingAgentWalksInFromTheRightAndAsksForHelp() throws {
    var stage = Stage()
    let agent = worker("a", .waiting, badge: "ABC-1", openId: "x")
    let first = try #require(stage.run(0.05, [agent]).first ?? nil)
    #expect(first.pose == .walk && !first.facesRight && first.x > stage.width)
    let arrival = stage.run(6, [agent]).compactMap { $0 }
    #expect(zip(arrival, arrival.dropFirst()).allSatisfy { $1.x <= $0.x }, "sola doğru gelir")
    #expect(stage.scene?.pose == .wave && stage.scene?.says?.title == "Yardımın lazım!" && stage.scene?.says?.detail.contains("ABC-1") == true)
    #expect(stage.scene.map { (900...1240).contains($0.x) } == true)
    // Sonra kendi kendine takılır, arada yeniden el sallar ve hiç ekrandan çıkmaz.
    let life = stage.run(600, [agent]).compactMap { $0 }
    let poses = Set(life.map(\.pose))
    #expect(poses.contains(.walk) && poses.contains(.wave) && !poses.isDisjoint(with: [.coffee, .play]))
    #expect(life.allSatisfy { (0...stage.width).contains($0.x) } && Set(life.map(\.facesRight)).count == 2)
    #expect(Set(life.compactMap { $0.says?.title }).count == 4)
}

@Test func answeredOrOpenedVisitorMakesRoomForTheNext() {
    var stage = Stage()
    let one = worker("a", .waiting, since: 1, openId: "x"), two = worker("b", .waiting, since: 2, openId: "x")
    _ = stage.run(8, [two, one])
    #expect(stage.scene?.visitor.id == "a", "en uzun bekleyen")
    stage.stroll.open(now: stage.now)
    let change = stage.run(12, [two, one])
    #expect(change.contains(nil) && stage.scene?.visitor.id == "b")
    stage.stroll.open(now: stage.now)
    _ = stage.run(12, [two, one])
    #expect(stage.scene == nil, "ikisine de bakıldı, başka kimse yok")
    _ = stage.run(330, [two, one])
    _ = stage.run(8, [two, one])
    #expect(stage.scene?.visitor.id == "a", "hâlâ cevapsızsa yeniden gelir")
}

@Test func visitorReactsWhereItStands() {
    var stage = Stage()
    _ = stage.run(20, [worker("a", since: 5), worker("b", since: 1)])
    #expect(stage.scene?.visitor.id == "a" && stage.scene?.pose == .work)
    _ = stage.run(5, [worker("a", since: 5), worker("c", since: 9)])
    #expect(stage.scene?.visitor.id == "a", "yenisi başladı diye yerini bırakmaz")
    let x = stage.scene?.x
    _ = stage.run(0.2, [worker("a", .waiting)])
    #expect(stage.scene?.pose == .wave && stage.scene?.x == x, "olduğu yerde el sallar")
    _ = stage.run(0.2, [worker("a", stuck: 1)])
    #expect(stage.scene?.pose == .stuck)
    #expect(stage.run(12, []).last! == nil, "oturum kapandı, çıkıp gitti")
}

@Test func hoveringStopsTheWalkAndCarryingMovesIt() {
    var stage = Stage()
    let agent = worker("a", .waiting, badge: "ABC-1")
    _ = stage.run(1, [agent])
    let x = stage.scene?.x
    _ = stage.run(3, [agent], hovered: true)
    #expect(stage.scene?.x == x && stage.scene?.pose == .wave && stage.scene?.says?.title == "ABC-1")
    stage.stroll.grab()
    _ = stage.run(5, [agent], hovered: true)
    #expect(stage.scene?.x == x && stage.scene?.pose == .walk, "elde çırpınır, kendi yürümez")
    stage.stroll.drop(at: 300, now: stage.now)
    _ = stage.run(0.5, [agent])
    #expect(stage.scene?.x == 300 && stage.scene?.pose == .stand)
    stage.stroll.vanish()
    _ = stage.run(0.1, [agent])
    #expect(stage.scene.map { $0.x > stage.width } == true, "yeniden sağdan girer")
}
