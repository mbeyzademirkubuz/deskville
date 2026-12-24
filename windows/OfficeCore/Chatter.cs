namespace OfficeCore;

/// <summary>Ekrandaki ekibin ağzından çıkan her şey. Mac'teki karşılığı `Chatter.swift`; testler iki dosyanın metinlerini karşılaştırır.</summary>
internal static class Chatter
{
    public static readonly string[] Calls = ["Yardımın lazım!", "Bakar mısın?", "Hâlâ buradayım!", "Beni unutma!"];
    public static readonly string[] Backup = ["{name} seni bekliyor!", "{name} için bir bakar mısın?"];

    public static readonly string[] Questions = ["Sen ne yapıyorsun?", "İşler nasıl?", "Neyle uğraşıyorsun?", "Sende ne var?"];
    public static readonly string[] Replies = ["Kolay gelsin!", "Bitince haber ver.", "Eline sağlık.", "Güzel, devam."];
    public static readonly string[] Praise = ["Helal olsun!", "Efsanesin!", "Sıradaki gelsin!", "Bunu kutlarız!"];
    public static readonly string[] Comfort = ["Dumanın çıkıyor!", "Derin nefes al.", "Bir su iç istersen."];
    public static readonly string[] Shrugs = ["Birazdan bakar.", "Bir kahve götürsek mi?", "Kolu yoruldu garibin."];
    public static readonly string[] Screams = ["Bırak beni!", "Yükseklik korkum var!", "Nereye gidiyoruz?", "İmdaat!"];
    public static readonly string[] Alone = ["Bugün ofis çok sessiz.", "Kimse yok mu?", "Kendi kendime konuşuyorum.", "Bir kahve içsem mi?", "Burada tek ben mi çalışıyorum?"];

    /// Satırlar sırayla iki kişinindir; sonuncusuna herkes güler.
    public static readonly string[][] Jokes =
    [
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
    ];

    private static readonly Dictionary<Activity, string> Mine = new()
    {
        [Activity.Code] = "Kod yazıyorum.", [Activity.Test] = "Test ediyorum.", [Activity.Build] = "Derliyorum, bitmek bilmedi.",
        [Activity.Terminal] = "Terminaldeyim.", [Activity.Read] = "Kod okuyorum.", [Activity.Browser] = "Tarayıcıda deniyorum.",
        [Activity.Board] = "Jira'ya bakıyorum.", [Activity.Web] = "Araştırıyorum.", [Activity.Chart] = "Piyasaya bakıyorum.",
        [Activity.Design] = "Sayfa hazırlıyorum.", [Activity.Delegate] = "İş dağıtıyorum.", [Activity.Think] = "Düşünüyorum.",
        [Activity.Generic] = "Çalışıyorum işte.",
    };

    /// <summary>Birinin kendi işi hakkında o an doğru olan cümleler; ilki her zaman ne yaptığıdır.</summary>
    public static string[] About(Crew.Member who)
    {
        switch (who.Mood)
        {
            case Crew.Mood.Waiting: return ["Cevap bekliyorum."];
            case Crew.Mood.Stuck: return ["Epeydir aynı yerdeyim."];
            case Crew.Mood.Done: return ["İşim bitti, keyfim yerinde."];
            case Crew.Mood.Background: return [who.Activity == Activity.Delegate ? "Robotlarımı bekliyorum." : "Arka plandaki işi bekliyorum."];
        }
        List<string> lines = [Mine[who.Activity]];
        if (who.File != null) lines.Add(Fill("{name} bende, dokunma!", who.File));
        if (who.Minutes >= 60) lines.Add(Fill("{name} saattir bununla uğraşıyorum.", (who.Minutes / 60).ToString()));
        else if (who.Minutes >= 5) lines.Add(Fill("{name} dakikadır bununla uğraşıyorum.", who.Minutes.ToString()));
        return [.. lines];
    }

    public static string Fill(string text, string name) => text.Replace("{name}", name);
}
