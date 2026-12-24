import Foundation

/// Ekrandaki ekibin ağzından çıkan her şey. Windows'taki karşılığı `Chatter.cs`; testler iki dosyanın metinlerini karşılaştırır.
enum Chatter {
    static let calls = ["Yardımın lazım!", "Bakar mısın?", "Hâlâ buradayım!", "Beni unutma!"]
    static let backup = ["{name} seni bekliyor!", "{name} için bir bakar mısın?"]

    static let questions = ["Sen ne yapıyorsun?", "İşler nasıl?", "Neyle uğraşıyorsun?", "Sende ne var?"]
    static let replies = ["Kolay gelsin!", "Bitince haber ver.", "Eline sağlık.", "Güzel, devam."]
    static let praise = ["Helal olsun!", "Efsanesin!", "Sıradaki gelsin!", "Bunu kutlarız!"]
    static let comfort = ["Dumanın çıkıyor!", "Derin nefes al.", "Bir su iç istersen."]
    static let shrugs = ["Birazdan bakar.", "Bir kahve götürsek mi?", "Kolu yoruldu garibin."]
    static let screams = ["Bırak beni!", "Yükseklik korkum var!", "Nereye gidiyoruz?", "İmdaat!"]
    static let alone = ["Bugün ofis çok sessiz.", "Kimse yok mu?", "Kendi kendime konuşuyorum.", "Bir kahve içsem mi?", "Burada tek ben mi çalışıyorum?"]

    /// Satırlar sırayla iki kişinindir; sonuncusuna herkes güler.
    static let jokes = [
        ["Testler geçti mi?", "Bende geçti.", "Senin bilgisayarı yollayalım o zaman."],
        ["Bu kodu kim yazmış ya?", "Sen yazdın.", "Aslında fena değilmiş."],
        ["Kahve?", "Dördüncü olacak.", "Yani evet?"],
        ["Öğlen ne yiyoruz?", "Token.", "Yine mi?"],
        ["Cuma akşamı yayına alalım mı?", "Şaka yapıyorsun, değil mi?"],
        ["Ufacık bir değişiklik yaptım.", "Kaç dosya?", "Kırk yedi."],
        ["Bugün toplantı var mı?", "Şu an toplantıdayız zaten."],
        ["Commit attın mı?", "Birazdan.", "Dün de öyle demiştin."],
        ["Hatayı buldum!", "Neymiş?", "Noktalı virgül."],
        ["Bir şey soracağım ama kızma.", "Neyi sildin?", "Yedeği vardı, değil mi?"],
        ["Bu çözüm geçici demiştim.", "Ne zaman?", "Geçen yıl."],
        ["Rüyamda merge conflict gördüm.", "Hangisini kabul ettin?", "İkisini de."],
        ["Belgesini okudun mu?", "Belgesi mi varmış?"],
        ["Tek satırlık iş demişlerdi.", "Kaçıncı saattesin?", "Saymayı bıraktım."],
        ["Kedi nerede?", "Klavyenin üstünde.", "Demek o kodu o yazmış."],
        ["Dosyanın adını ne koydun?", "son_yeni_final2.", "Klasik."],
        ["Loglara baktın mı?", "Loglar bana baktı."],
        ["Maaşlar yattı mı?", "Biz coin'le çalışıyoruz."],
        ["Kapatıp açmayı denedin mi?", "Beni mi?"],
        ["Klavyenin sesi çok güzelmiş.", "Kodu da öyle olsaydı keşke."],
        ["Yapay zekâ işimizi elimizden alacakmış.", "Biz kimiz peki?", "…"],
        ["Biri bizi izliyor.", "Çaktırma, çalışıyor gibi yap."],
        ["Çak bir beşlik!", "Çaktım!"],
        ["Bugün günlerden ne?", "Son teslim günü."],
    ]

    private static let mine: [Activity: String] = [
        .code: "Kod yazıyorum.", .test: "Test ediyorum.", .build: "Derliyorum, bitmek bilmedi.", .terminal: "Terminaldeyim.",
        .read: "Kod okuyorum.", .browser: "Tarayıcıda deniyorum.", .board: "Jira'ya bakıyorum.", .web: "Araştırıyorum.",
        .chart: "Piyasaya bakıyorum.", .design: "Sayfa hazırlıyorum.", .delegate: "İş dağıtıyorum.", .think: "Düşünüyorum.",
        .generic: "Çalışıyorum işte.",
    ]

    /// Birinin kendi işi hakkında o an doğru olan cümleler; ilki her zaman ne yaptığıdır.
    static func about(_ who: Crew.Member) -> [String] {
        switch who.mood {
        case .waiting: return ["Cevap bekliyorum."]
        case .stuck: return ["Epeydir aynı yerdeyim."]
        case .done: return ["İşim bitti, keyfim yerinde."]
        case .background: return [who.activity == .delegate ? "Robotlarımı bekliyorum." : "Arka plandaki işi bekliyorum."]
        case .working:
            var lines = [mine[who.activity] ?? ""]
            if let file = who.file { lines.append(fill("{name} bende, dokunma!", file)) }
            if who.minutes >= 60 { lines.append(fill("{name} saattir bununla uğraşıyorum.", String(who.minutes / 60))) }
            else if who.minutes >= 5 { lines.append(fill("{name} dakikadır bununla uğraşıyorum.", String(who.minutes))) }
            return lines
        }
    }

    static func fill(_ text: String, _ name: String) -> String { text.replacingOccurrences(of: "{name}", with: name) }
}
