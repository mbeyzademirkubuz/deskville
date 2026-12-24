import Foundation

public enum Activity: String, Codable {
    case code, test, build, terminal, read, browser, board, web, chart, design, delegate, think, generic
}

public struct ActivityInfo: Equatable {
    public let activity: Activity
    public let bubble: String
    public var detail: String?

    public init(_ activity: Activity, _ bubble: String, detail: String? = nil) {
        self.activity = activity
        self.bubble = bubble
        self.detail = detail
    }
}

public enum ActivityClassifier {
    /// Ofiste iş sayılmayan, uygulamanın kendi defter tutma araçları.
    static let ignoredPrefixes = ["mcp__ccd_turn__", "mcp__ccd_session__", "mcp__ccd_view__", "mcp__ccd_window__"]
    /// Cevap gelene kadar kullanıcıyı bekleten araçlar.
    static let questionTools = ["AskUserQuestion": "soru sordu", "ExitPlanMode": "plan onayı"]

    public static func isIgnored(_ tool: String) -> Bool {
        ignoredPrefixes.contains { tool.hasPrefix($0) }
    }

    public static func question(_ tool: String) -> String? { questionTools[tool] }

    public static let thinking = ActivityInfo(.think, "düşünüyor")

    public static func classify(tool: String, input: [String: Any]) -> ActivityInfo {
        let file = ((input["file_path"] ?? input["notebook_path"]) as? String).map { ($0 as NSString).lastPathComponent }
        switch tool {
        case "Edit", "Write", "NotebookEdit": return ActivityInfo(.code, "kod yazıyor", detail: file)
        case "Read": return ActivityInfo(.read, "dosya okuyor", detail: file)
        case "Grep", "Glob": return ActivityInfo(.read, "kodda arıyor", detail: input["pattern"] as? String)
        case "Bash": return shell(input)
        case "WebSearch", "WebFetch": return ActivityInfo(.web, "araştırıyor", detail: input["query"] as? String)
        case "Agent", "Task", "Workflow", "SendMessage":
            return ActivityInfo(.delegate, "iş dağıtıyor", detail: input["description"] as? String)
        case "Skill": return ActivityInfo(.generic, "yönerge okuyor", detail: input["skill"] as? String)
        default: return connector(tool)
        }
    }

    private static func shell(_ input: [String: Any]) -> ActivityInfo {
        let command = input["command"] as? String ?? ""
        let detail = input["description"] as? String
        for (pattern, activity, bubble) in shellRules
        where command.range(of: pattern, options: .regularExpression) != nil {
            return ActivityInfo(activity, bubble, detail: detail)
        }
        return ActivityInfo(.terminal, "terminalde", detail: detail)
    }

    /// Sıra önemli: ilk eşleşen kural kazanır.
    private static let shellRules: [(String, Activity, String)] = [
        (#"\b(pytest|vitest|jest|playwright|mocha|phpunit|rspec|ctest)\b"#, .test, "test ediyor"),
        (#"\b(dotnet|swift|go|cargo|make|yarn|pnpm|npm)( run)? test\b"#, .test, "test ediyor"),
        (#"\b(dotnet|swift|go|cargo|docker|yarn|pnpm|npm)( run| compose)? (build|publish)\b|\b(tsc|xcodebuild|msbuild)\b"#, .build, "derliyor"),
        (#"\bgit (-C \S+ )?(commit|push|merge|rebase|cherry-pick|tag)\b"#, .terminal, "git'te"),
        (#"\b(kubectl|helm|ssh|docker)\b"#, .terminal, "sunucuda"),
        (#"(^|\n|&& |; )\s*(cat|tee) [^\n|]*>|<<\s*['"]?\w+|\bsed -i\b"#, .code, "kod yazıyor"),
        (#"^\s*(cd [^;&]+(&&|;)\s*)?(ls|cat|head|tail|grep|rg|find|sed -n|wc|git (log|diff|show|status|blame))\b"#, .read, "inceliyor"),
    ]

    /// Borsa ve finans bağlantılarının araç adları.
    private static let marketTool = #"(?i)market(?!ing|place)|stock|crypto|financial|portfolio|historicalData|symbolSearch|(fund|fundamental|technical|sector|risk)Analysis"#

    /// `mcp__<sunucu>__<araç>` adlarını sunucuya göre ayırır.
    private static func connector(_ tool: String) -> ActivityInfo {
        let parts = tool.components(separatedBy: "__")
        guard parts.count >= 3, parts[0] == "mcp" else { return ActivityInfo(.generic, "çalışıyor") }
        let server = parts[1].lowercased()
        let name = parts[2...].joined(separator: "__")
        if server.contains("simulator") { return ActivityInfo(.browser, "simülatörde") }
        if server.contains("browser") || server.contains("chrome") { return ActivityInfo(.browser, "tarayıcıda") }
        if name.lowercased().contains("jira") || name == "ticket" { return ActivityInfo(.board, "Jira'ya bakıyor") }
        if server == "terminal" { return ActivityInfo(.terminal, "terminalde") }
        if server.contains("artifacts") || server == "visualize" { return ActivityInfo(.design, "sayfa hazırlıyor") }
        if name.range(of: marketTool, options: .regularExpression) != nil { return ActivityInfo(.chart, "piyasaya bakıyor") }
        return ActivityInfo(.generic, "bağlantıda")
    }
}
