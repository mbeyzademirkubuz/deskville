import Foundation

/// Uygulamanın derlendiği git klasörü. GitHub'da yenisi var mı diye bakar, indirip derletir; derlenemezse eski haline döner.
public struct SourceFolder {
    public enum Trouble: String, Error {
        case unreachable = "GitHub'a ulaşılamadı. Bağlantını kontrol edip yeniden dene."
        case unlinked = "Bu klasör GitHub'daki bir dala bağlı değil, güncellenemiyor."
        case ownCommits = "Bu klasörde GitHub'da olmayan commit'lerin var, o yüzden güncelleme yapılmadı."
        case ownChanges = "Değiştirdiğin bir dosya yeni sürümde de değişmiş. Değişikliğini commit'le ya da geri al, sonra yeniden dene."
        case notBuilt = "Yeni sürüm derlenemedi, eskisi çalışmaya devam ediyor."
    }

    public let url: URL

    public init?(_ url: URL) {
        let isThere = { FileManager.default.fileExists(atPath: url.appendingPathComponent($0).path) }
        guard isThere(".git"), isThere("build.sh"), isThere("Sources/OfficeCore") else { return nil }
        self.url = url
    }

    /// Uygulama `dist` içinden çalışırken kaynağı üst klasörlerindedir.
    public static func above(_ app: URL) -> SourceFolder? {
        var folder = app.resolvingSymlinksInPath()
        while folder.path != "/" {
            folder.deleteLastPathComponent()
            if let found = SourceFolder(folder) { return found }
        }
        return nil
    }

    /// GitHub'daki yeniliklerin başlıkları, en yenisi önce. Boşsa klasör zaten günceldir.
    public func news() throws -> [String] {
        guard git("rev-parse", "@{upstream}") != nil else { throw Trouble.unlinked }
        guard git("fetch", "--quiet") != nil else { throw Trouble.unreachable }
        return git("log", "--no-show-signature", "--format=%s", "HEAD..@{upstream}")?.split(separator: "\n").map(String.init) ?? []
    }

    /// Yenisi yoksa `false`. `build` başarısız olursa klasör eski haline döner, sonraki bakışta yenilikler yine görünür.
    public func update(build: (URL) -> Bool) throws -> Bool {
        guard try !news().isEmpty else { return false }
        guard let old = git("rev-parse", "HEAD"), git("rev-list", "--count", "@{upstream}..HEAD") == "0" else { throw Trouble.ownCommits }
        guard git("merge", "--ff-only", "--quiet", "@{upstream}") != nil else { throw Trouble.ownChanges }
        guard build(url) else {
            _ = git("reset", "--keep", "--quiet", old)
            throw Trouble.notBuilt
        }
        return true
    }

    /// Komutun çıktısı; başarısızsa `nil`.
    private func git(_ arguments: String...) -> String? {
        let done = Self.run("/usr/bin/git", ["-c", "http.lowSpeedLimit=1", "-c", "http.lowSpeedTime=20"] + arguments, in: url, patience: 60)
        return done.ok ? done.output.trimmingCharacters(in: .whitespacesAndNewlines) : nil
    }

    /// Parola sormaz, `patience` saniyede bitmeyeni durdurur. Hata çıktısı yalnızca `withErrors` ise eklenir.
    public static func run(_ tool: String, _ arguments: [String], in folder: URL, patience: TimeInterval, withErrors: Bool = false) -> (ok: Bool, output: String) {
        let process = Process(), pipe = Pipe()
        process.executableURL = URL(fileURLWithPath: tool)
        process.arguments = arguments
        process.currentDirectoryURL = folder
        process.environment = ProcessInfo.processInfo.environment.filter { !$0.key.hasPrefix("GIT_") }
            .merging(["GIT_TERMINAL_PROMPT": "0", "GIT_SSH_COMMAND": "ssh -oBatchMode=yes -oConnectTimeout=15"]) { $1 }
        process.standardInput = FileHandle.nullDevice
        process.standardOutput = pipe
        process.standardError = withErrors ? pipe : FileHandle.nullDevice
        do { try process.run() } catch { return (false, String(describing: error)) }
        let limit = DispatchWorkItem { process.terminate() }
        DispatchQueue.global().asyncAfter(deadline: .now() + patience, execute: limit)
        let output = pipe.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        limit.cancel()
        return (process.terminationStatus == 0, String(decoding: output, as: UTF8.self))
    }
}
