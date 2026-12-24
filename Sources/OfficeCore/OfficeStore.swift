import Foundation

/// Kullanıcının ofisi: kazanılan coin, sayfanın kendi düzen kaydı, pano ve rozetler.
public struct SavedOffice: Codable, Equatable {
    public var earned: Int
    /// Düzenin içeriğini yalnızca sayfa bilir; burada olduğu gibi saklanır.
    public var design: String?
    public var records: Records?

    public init(earned: Int = 0, design: String? = nil, records: Records? = nil) {
        self.earned = earned
        self.design = design
        self.records = records
    }
}

public struct OfficeStore {
    private let file: URL

    public init(folder: URL = OfficeStore.defaultFolder) { file = folder.appendingPathComponent("ofis.json") }

    public static var defaultFolder: URL {
        FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent("Deskville")
    }

    public func load() -> SavedOffice {
        guard let data = try? Data(contentsOf: file) else { return SavedOffice() }
        if let saved = try? JSONDecoder().decode(SavedOffice.self, from: data) { return saved }
        // Okunamayan kaydın üzerine yazma; kenara al ki kurtarılabilsin.
        let aside = file.deletingLastPathComponent().appendingPathComponent("ofis-okunamadi-\(Int(Date().timeIntervalSince1970)).json")
        try? FileManager.default.moveItem(at: file, to: aside)
        return SavedOffice()
    }

    public func save(_ office: SavedOffice) throws {
        try FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.sortedKeys]
        try encoder.encode(office).write(to: file, options: .atomic)
    }
}
