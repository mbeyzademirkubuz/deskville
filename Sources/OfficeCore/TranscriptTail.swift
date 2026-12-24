import Foundation

/// Bir sohbet kaydının (`.jsonl`) yalnızca sonunu, sonra da eklenen kısmını okur.
/// Kayıtlar yüzlerce MB olabildiği için dosya hiçbir zaman baştan okunmaz.
public final class TranscriptTail {
    struct Call {
        let id: String
        let tool: String
        let info: ActivityInfo
        let at: Double
    }

    private static let firstRead: UInt64 = 512 * 1024
    /// Ekran görüntüleri kaydı şişirir; görev listesi epey geride kalabilir.
    private static let maxFirstRead: UInt64 = 16 * 1024 * 1024

    private let url: URL
    private var offset: UInt64 = 0
    private var remainder = Data()
    private var started = false

    private(set) var pending: [String: Call] = [:]
    private(set) var lastCall: Call?
    private(set) var lastEventAt: Double = 0
    /// Bitmemiş arka plan komutları: görev kimliği → başlangıç anı.
    private var backgroundTasks: [String: Double] = [:]
    /// Alt ajanların başlatılma ve bitiş bildirimi anları.
    private var helperStarts: [String: Double] = [:]
    private var helperEnds: [String: Double] = [:]
    /// Turu kapatan ve cevap gelmeden ilerlemeyen soru.
    private(set) var closingQuestion: String?
    private var steps: [(text: String, status: String)] = []

    public init(url: URL) { self.url = url }

    var currentStep: String? { steps.first { $0.status == "in_progress" }?.text }
    /// Süreç yeniden başladıysa eski arka plan komutları da onunla birlikte ölmüştür.
    func hasBackgroundTask(startedAfter processStart: Double) -> Bool { backgroundTasks.values.contains { $0 >= processStart } }
    func helperStarted(_ id: String) -> Bool { helperStarts[id] != nil }
    func helperEnded(_ id: String) -> Double? { helperEnds[id] }
    var openQuestion: Call? { pending.values.first { ActivityClassifier.question($0.tool) != nil } }

    /// O an süren iş; bekleyen araç yoksa son araç kısa bir süre daha gösterilir.
    func activity(now: Double) -> ActivityInfo {
        if let running = pending.values.max(by: { $0.at < $1.at }) { return running.info }
        if let lastCall, now - lastEventAt < 8000, lastCall.at > 0 { return lastCall.info }
        return ActivityClassifier.thinking
    }

    /// `deep`: ilk okumada geriye daha çok git; eski arka plan işleri ve görev listesi orada kalabilir.
    public func refresh(deep: Bool = false) {
        guard let handle = try? FileHandle(forReadingFrom: url), let size = try? handle.seekToEnd() else { return }
        defer { try? handle.close() }
        if size < offset { reset() }
        guard started else { return readFirst(handle, size: size, deep: deep) }
        guard size > offset, (try? handle.seek(toOffset: offset)) != nil, let data = try? handle.readToEnd() else { return }
        offset += UInt64(data.count)
        consume(data)
    }

    private func readFirst(_ handle: FileHandle, size: UInt64, deep: Bool) {
        var window = deep ? Self.maxFirstRead : Self.firstRead
        while true {
            reset()
            let start = size > window ? size - window : 0
            guard (try? handle.seek(toOffset: start)) != nil, var data = try? handle.readToEnd() else { return }
            offset = start + UInt64(data.count)
            started = true
            if start > 0 {
                // Pencere bir satırın ortasına denk gelir; yarım satırı at.
                guard let newline = data.firstIndex(of: 0x0A) else { data = Data(); window *= 4; if window > Self.maxFirstRead { return }; continue }
                data = Data(data[data.index(after: newline)...])
            }
            consume(data)
            if start == 0 || window >= Self.maxFirstRead || lastCall != nil { return }
            window = min(window * 4, Self.maxFirstRead)
        }
    }

    private func reset() {
        offset = 0
        remainder = Data()
        started = false
        pending = [:]
        lastCall = nil
        lastEventAt = 0
        backgroundTasks = [:]
        helperStarts = [:]
        helperEnds = [:]
        closingQuestion = nil
        steps = []
    }

    private func consume(_ data: Data) {
        remainder.append(data)
        guard let lastNewline = remainder.lastIndex(of: 0x0A) else { return }
        let complete = remainder[remainder.startIndex...lastNewline]
        remainder = Data(remainder[remainder.index(after: lastNewline)...])
        // Satırlar MB'larca olabilir; çözülen veri satır satır bırakılır.
        for line in complete.split(separator: 0x0A) { autoreleasepool { parse(Data(line)) } }
    }

    private static let wanted = ["\"type\":\"assistant\"", "\"type\":\"user\"", "\"type\":\"queue-operation\""].map { Data($0.utf8) }
    private static let requestBlob = Data("\"type\":\"api-request".utf8)

    private func parse(_ line: Data) {
        // İstek kopyaları eski araç çağrılarını tekrar içerir; çözmeden atla.
        if line.prefix(80).range(of: Self.requestBlob) != nil { return }
        guard Self.wanted.contains(where: { line.range(of: $0) != nil }),
              let row = (try? JSONSerialization.jsonObject(with: line)) as? [String: Any]
        else { return }
        let at = Self.milliseconds(row["timestamp"] as? String)
        switch row["type"] as? String {
        case "assistant":
            for block in blocks(row) where block["type"] as? String == "tool_use" { begin(block, at: at) }
            lastEventAt = max(lastEventAt, at)
        case "user":
            let results = blocks(row).filter { $0["type"] as? String == "tool_result" }
            results.compactMap { $0["tool_use_id"] as? String }.forEach { pending[$0] = nil }
            if results.isEmpty {
                // Yeni bir mesaj ya da kesinti: önceki turun yarım kalan araçları geçersiz.
                pending = [:]
                lastCall = nil
                closingQuestion = nil
            }
            if let result = row["toolUseResult"] as? [String: Any] {
                if let task = result["backgroundTaskId"] as? String { backgroundTasks[task] = at }
                if let helper = result["agentId"] as? String, result["isAsync"] as? Bool == true { helperStarts[helper] = at }
            }
            lastEventAt = max(lastEventAt, at)
        case "queue-operation":
            noteEnd(row["content"] as? String ?? "", at: at)
        default: break
        }
    }

    private func blocks(_ row: [String: Any]) -> [[String: Any]] {
        (row["message"] as? [String: Any])?["content"] as? [[String: Any]] ?? []
    }

    private func begin(_ block: [String: Any], at: Double) {
        guard let id = block["id"] as? String, let tool = block["name"] as? String else { return }
        let input = block["input"] as? [String: Any] ?? [:]
        if tool == "mcp__ccd_turn__update_plan" { updateSteps(input) }
        if tool == "mcp__ccd_turn__wrap_up" {
            steps = []
            closingQuestion = input["blocked"] as? Bool == true ? input["ask"] as? String : nil
        }
        // Elle durdurulan iş için bitiş bildirimi yazılmaz.
        if tool == "TaskStop", let task = input["task_id"] as? String { end(task, at: at) }
        if ActivityClassifier.isIgnored(tool) { return }
        let call = Call(id: id, tool: tool, info: ActivityClassifier.classify(tool: tool, input: input), at: at)
        pending[id] = call
        lastCall = call
    }

    private func noteEnd(_ content: String, at: Double) {
        guard content.contains("<task-notification>") else { return }
        for part in content.components(separatedBy: "<task-id>").dropFirst() { end(String(part.prefix { $0 != "<" }), at: at) }
    }

    private func end(_ task: String, at: Double) {
        backgroundTasks[task] = nil
        helperEnds[task] = at
    }

    private func updateSteps(_ input: [String: Any]) {
        if let items = input["items"] as? [[String: Any]] {
            steps = items.compactMap { item in
                (item["content"] as? String).map { ($0, item["status"] as? String ?? "pending") }
            }
        }
        for number in input["done"] as? [Int] ?? [] where steps.indices.contains(number - 1) {
            steps[number - 1].status = "completed"
        }
        if input["advance"] as? Bool == true {
            if let current = steps.firstIndex(where: { $0.status == "in_progress" }) { steps[current].status = "completed" }
            if let next = steps.firstIndex(where: { $0.status == "pending" }) { steps[next].status = "in_progress" }
        }
        if let number = input["start"] as? Int, steps.indices.contains(number - 1) { steps[number - 1].status = "in_progress" }
    }

    private static let isoFormat: ISO8601DateFormatter = {
        let format = ISO8601DateFormatter()
        format.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        return format
    }()

    static func milliseconds(_ text: String?) -> Double {
        guard let text, let date = isoFormat.date(from: text) else { return 0 }
        return (date.timeIntervalSince1970 * 1000).rounded()
    }
}
