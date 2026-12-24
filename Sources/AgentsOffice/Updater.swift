import AppKit
import OfficeCore

/// "Güncelle" düğmesinin arkası: arada bir GitHub'a bakar, istenince son hali derleyip uygulamayı yeniden açar.
final class Updater {
    static let restarted = "--guncellendi"
    private static let often: TimeInterval = 6 * 3600
    private static let sourceKey = "source"

    private let source: SourceFolder?
    private let queue = DispatchQueue(label: "office.update", qos: .utility)
    private let show: (_ news: [String], _ busy: Bool) -> Void
    private let say: (String) -> Void
    private var timer: Timer?
    private var news: [String] = []
    private var busy = false

    /// `show` ve `say` ana iş parçacığında çağrılır.
    init(show: @escaping ([String], Bool) -> Void, say: @escaping (String) -> Void) {
        self.show = show
        self.say = say
        let settings = UserDefaults.standard
        // Uygulamalar klasörüne taşınsa da nereden derlendiğini hatırlar.
        source = SourceFolder.above(Bundle.main.bundleURL) ?? settings.string(forKey: Self.sourceKey).flatMap { SourceFolder(URL(fileURLWithPath: $0)) }
        if let source { settings.set(source.url.path, forKey: Self.sourceKey) }
    }

    /// Sayfa her hazır olduğunda çağrılır.
    func pageIsReady() {
        show(news, busy)
        guard timer == nil, source != nil, Bundle.main.bundleURL.pathExtension == "app" else { return }
        timer = Timer.scheduledTimer(withTimeInterval: Self.often, repeats: true) { [weak self] _ in self?.look(byHand: false) }
        look(byHand: false)
    }

    /// Elle bakılınca sonucu söyler; kendiliğinden bakınca yalnızca yenisi varsa düğmeyi gösterir.
    func look(byHand: Bool) {
        guard let source else {
            if byHand { say("Bu kopya git ile indirilmemiş, kendini güncelleyemiyor. GitHub sayfasındaki kurulum adımlarıyla yenileyebilirsin.") }
            return
        }
        guard !busy else { return }
        if byHand { say("GitHub'a bakılıyor…") }
        queue.async {
            let found = Result { try source.news() }
            DispatchQueue.main.async {
                guard !self.busy else { return }
                switch found {
                case .success(let news):
                    self.news = news
                    self.show(news, false)
                    if byHand { self.say(news.isEmpty ? "Deskville zaten güncel." : "Yeni sürüm var. Sağ üstteki Güncelle düğmesine bas.") }
                case .failure(let error):
                    if byHand { self.say(Self.text(error)) }
                }
            }
        }
    }

    func update() {
        guard let source, !busy else { return }
        busy = true
        show(news, true)
        queue.async {
            let done = Result { try source.update(build: Self.build) }
            DispatchQueue.main.async {
                if case .success(true) = done { return self.restart(source.url.appendingPathComponent("dist/Deskville.app")) }
                self.busy = false
                if case .success = done { self.news = [] }
                self.show(self.news, false)
                switch done {
                case .success: self.say("Deskville zaten güncel.")
                case .failure(let error): self.say(Self.text(error))
                }
            }
        }
    }

    private static var log: URL { OfficeStore.defaultFolder.appendingPathComponent("guncelleme.log") }

    private static func text(_ error: Error) -> String {
        guard let trouble = error as? SourceFolder.Trouble else { return String(describing: error) }
        return trouble == .notBuilt ? trouble.rawValue + " Ayrıntı: ~/Library/Application Support/Deskville/guncelleme.log" : trouble.rawValue
    }

    private static func build(_ folder: URL) -> Bool {
        let done = SourceFolder.run("/bin/bash", ["build.sh"], in: folder, patience: 20 * 60, withErrors: true)
        do { try Data(done.output.utf8).write(to: log) } catch { NSLog("Güncelleme kaydı yazılamadı: %@", String(describing: error)) }
        return done.ok
    }

    /// Bu süreç kapanınca yeni uygulamayı açar; başka yere taşınmışsa önce oradakinin yerine koyar.
    private func restart(_ built: URL) {
        let script = """
        while kill -0 "$1" 2>/dev/null; do sleep 0.2; done
        if [ "$2" != "$3" ]; then ditto "$2" "$3.yeni" && rm -rf "$3" && mv "$3.yeni" "$3"; fi
        open "$3" --args \(Self.restarted)
        """
        let helper = Process()
        helper.executableURL = URL(fileURLWithPath: "/bin/sh")
        helper.arguments = ["-c", script, "sh", String(ProcessInfo.processInfo.processIdentifier), built.resolvingSymlinksInPath().path, Bundle.main.bundleURL.resolvingSymlinksInPath().path]
        do { try helper.run() } catch {
            busy = false
            show([], false)
            return say("Yeni sürüm hazır. Deskville'i kapatıp yeniden aç.")
        }
        NSApp.terminate(nil)
    }
}
