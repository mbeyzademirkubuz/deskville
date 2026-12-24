import Foundation

public struct Subagent {
    public let id: String
    public let type: String
    public let description: String
    public let transcript: URL
    public let startedAt: Double
}

public struct SubagentScanner {
    /// Çöken ajan "bitti" yazamaz; sahibinin kaydında da izi yoksa bu kadar sessizlikten sonra gitmiş say.
    static let silenceLimit: TimeInterval = 10 * 60
    /// Sahibi hâlâ çalıştığını söylüyorsa uzun süren tek bir araç yüzünden ofisten atma.
    static let knownSilenceLimit: TimeInterval = 2 * 60 * 60

    static func running(sessionDirectory: URL, owner: TranscriptTail, processStart: Double, now: Date = Date()) -> [Subagent] {
        let folder = sessionDirectory.appendingPathComponent("subagents")
        let files = (try? FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: nil)) ?? []
        return files.filter { $0.lastPathComponent.hasSuffix(".meta.json") }.compactMap { meta in
            let id = String(meta.lastPathComponent.dropLast(".meta.json".count))
            let transcript = folder.appendingPathComponent(id + ".jsonl")
            // Önce dosya zamanına bak: eski ajanların meta dosyasını hiç açma.
            guard let attributes = try? FileManager.default.attributesOfItem(atPath: transcript.path),
                  let modified = attributes[.modificationDate] as? Date,
                  isActive(id, modified: modified, owner: owner, processStart: processStart, now: now),
                  let data = try? Data(contentsOf: meta),
                  let raw = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
                  raw["finished"] as? Bool != true
            else { return nil }
            let created = attributes[.creationDate] as? Date ?? modified
            return Subagent(
                id: id,
                type: raw["agentType"] as? String ?? "agent",
                description: raw["description"] as? String ?? "",
                transcript: transcript,
                startedAt: (created.timeIntervalSince1970 * 1000).rounded()
            )
        }
    }

    private static func isActive(_ id: String, modified: Date, owner: TranscriptTail, processStart: Double, now: Date) -> Bool {
        let modifiedMs = modified.timeIntervalSince1970 * 1000
        // Oturum yeniden başladıysa önceki sürecin ajanları da ölmüştür.
        if modifiedMs < processStart { return false }
        let name = id.hasPrefix("agent-") ? String(id.dropFirst("agent-".count)) : id
        // Bitişten sonra yeniden yazıyorsa ajan tekrar çalıştırılmıştır.
        if let ended = owner.helperEnded(name), modifiedMs < ended + 5000 { return false }
        return now.timeIntervalSince(modified) < (owner.helperStarted(name) ? knownSilenceLimit : silenceLimit)
    }
}
