namespace OfficeCore;

/// <summary>Ekrandaki ekibin ağzından çıkan her şey. Mac'teki karşılığı `Chatter.swift`; testler iki dosyanın metinlerini karşılaştırır.</summary>
internal static class Chatter
{
    public static readonly string[] Calls = ["Yardımın lazım!", "Bakar mısın?", "Hâlâ buradayım!", "Beni unutma!"];
    public static readonly string[] Gossip = ["{name} hâlâ bekliyor.", "{name} ağaç oldu orada.", "{name} el sallamaktan yoruldu.", "{name} kök saldı galiba.", "{name} için sıra numarası mı alsak?"];
    public static readonly string[] Backup = ["{name} seni bekliyor!", "{name} için bir bakar mısın?"];

    public static readonly string[] Questions =
    [
        "Sen ne yapıyorsun?", "İşler nasıl?", "Neyle uğraşıyorsun?", "Sende ne var?", "Neye daldın öyle?",
        "Elindeki iş ne?", "Anlat bakalım, ne iş?", "Ne kaynatıyorsun orada?", "Yine ne karıştırıyorsun?", "Meşgul müsün?",
        "Bugün kısmetinde ne var?", "Raporunu alayım.",
    ];
    public static readonly string[] Replies =
    [
        "Kolay gelsin!", "Bitince haber ver.", "Eline sağlık.", "Güzel, devam.", "Ben olsam kaçardım.",
        "Vay be!", "Kimseye söylemem.", "Sana güveniyorum.", "Not aldım.", "Ben de hep öyle diyorum.",
        "Kameraya el salla.", "Bir çayımı içersin sonra.", "Çok havalı duydum bunu.", "Benden iyisin.",
    ];
    public static readonly string[] Praise =
    [
        "Helal olsun!", "Efsanesin!", "Sıradaki gelsin!", "Bunu kutlarız!", "Çaylar benden!",
        "Ustasın usta!", "Heykelini dikelim!", "Alkış, alkış!", "Kupayı hak ettin!",
    ];
    public static readonly string[] Comfort =
    [
        "Dumanın çıkıyor!", "Derin nefes al.", "Bir su iç istersen.", "Ördeğe anlatmayı dene.", "Hepimizin başına geldi.",
        "Pencereyi açayım mı?", "Kapatıp açsak seni?",
    ];
    public static readonly string[] Shrugs =
    [
        "Birazdan bakar.", "Bir kahve götürsek mi?", "Kolu yoruldu garibin.", "Pankart mı açsak?", "Sabır taşı oldu.",
        "Çayı da soğudu.", "Nöbeti devralayım mı?",
    ];
    public static readonly string[] Screams =
    [
        "Bırak beni!", "Yükseklik korkum var!", "Nereye gidiyoruz?", "İmdaat!", "Kemerimi bağlamadım!",
        "Ayaklarım yerden kesildi!", "İndir beni, işim var!", "Midem bulandı!",
    ];
    public static readonly string[] Alone =
    [
        "Bugün ofis çok sessiz.", "Kimse yok mu?", "Kendi kendime konuşuyorum.", "Bir kahve içsem mi?", "Burada tek ben mi çalışıyorum?",
        "Toplantı yaptım, oy birliğiyle bitti.", "Ayın elemanı benim galiba.", "Masa tenisinde kendimi yendim.", "Duvara fıkra anlattım, gülmedi.", "Kahveyi kendime ısmarladım.",
        "Yankı var mı? Yankı var mı?", "Kediyle konuşsam ayıp olur mu?", "Kendime el salladım, karşılık verdim.", "Saklambaçta kimse beni bulamadı.", "Dedikodu yapacak kimse yok.",
        "Kendi kodumu inceledim, beğendim.", "Radyo açsam kim kızacak?", "Bütün sandalyeler benim!",
    ];

    /// Uyuyan biriyle ve yer değiştirmeden önce: soru ve cevabı.
    public static readonly string[][] Naps =
    [
        ["Uyuyor musun?", "Gözümü dinlendiriyordum."],
        ["Horluyorsun!", "Fan sesidir o."],
        ["Günaydın!", "Beş dakika daha…"],
        ["Rüya mı görüyordun?", "Derleme bitmişti, çok güzeldi."],
        ["Uyan, patron geliyor!", "Hangi patron?"],
        ["Uyku modunda mısın?", "Ekran koruyucumdu o."],
    ];
    public static readonly string[][] Walks =
    [
        ["Biraz yürüyelim mi?", "Olur, bacaklarım uyuştu."],
        ["Şu tarafın manzarası daha güzel.", "Hadi oraya geçelim."],
        ["Hep aynı yerde duruyoruz.", "Göç vakti!"],
        ["Adım hedefim dolmadı.", "Gel, birlikte dolduralım."],
    ];

    public static readonly string[] Dances = ["Bu şarkıya bayılırım!", "Sesi aç, sesi!", "Dans molası!", "Bu benim parçam!", "Kalkın, oynuyoruz!"];
    /// İki robot baş başa kalınca.
    public static readonly string[][] Bips =
    [
        ["Bip?", "Bop.", "Bip bop!"],
        ["Bip bip bip.", "Bunu kimseye söyleme.", "Bop."],
        ["Pilin kaç?", "Yüzde kırk.", "İdare eder, bop."],
        ["İnsanlar çok yavaş.", "Kahve içiyorlar.", "Bip… yazık."],
        ["Sen de mi robotsun?", "Bip.", "Belli olmuyor."],
        ["Patron kim?", "Bizi çağıran.", "Bop, selam dur!"],
    ];

    /// Satırlar sırayla iki kişinindir; sonuncusuna herkes güler. İlk satır kendini bir daha göstermez, o yüzden hepsi ayrı olmalı.
    public static readonly string[][] Jokes =
    [
        // Kod
        ["Bu kodu kim yazmış ya?", "Sen yazdın.", "Aslında fena değilmiş."],
        ["Ufacık bir değişiklik yaptım.", "Kaç dosya?", "Kırk yedi."],
        ["Hatayı buldum!", "Neymiş?", "Noktalı virgül."],
        ["Bu çözüm geçici demiştim.", "Ne zaman?", "Geçen yıl."],
        ["Belgesini okudun mu?", "Belgesi mi varmış?"],
        ["Tek satırlık iş demişlerdi.", "Kaçıncı saattesin?", "Saymayı bıraktım."],
        ["Dosyanın adını ne koydun?", "son_yeni_final2.", "Klasik."],
        ["Loglara baktın mı?", "Loglar bana baktı."],
        ["Bu fonksiyon ne işe yarıyor?", "Kimse bilmiyor.", "Silelim mi?", "Sakın!"],
        ["Çalışıyor ama nedenini bilmiyorum.", "Dokunma o zaman."],
        ["Hata bende çıkmıyor.", "Bende de çıkmıyor.", "Konu kapanmıştır."],
        ["Değişkene ne isim verdin?", "x.", "Öbürüne?", "x2."],
        ["Bir hata düzelttim.", "Süper!", "Üç yenisi çıktı."],
        ["Kodun çok temizmiş.", "Boş dosya o."],
        ["Buraya bir açıklama yazsan?", "Yazdım ya: burası karışık."],
        ["Şu if'in else'i nerede?", "Hayatta her şeyin else'i yok."],
        ["Bu döngü ne zaman bitiyor?", "Bitmesi mi gerekiyordu?"],
        ["Bugün kaç satır yazdın?", "Eksi iki yüz.", "En güzeli."],
        ["Buraya TODO yazıp kaçmışlar.", "Kaç yılında?", "Tarih silinmiş."],
        ["Regex yazdım.", "Okuyabiliyor musun?", "Yazarken okuyordum."],
        ["Bana null geldi.", "Kimden?", "Kimseden, sorun da o."],
        ["Saat dilimi hatası var.", "Dün mü oldu, yarın mı?"],
        ["Uyarıları okudun mu?", "Hangisini?", "Üç yüzünü de."],
        ["Bunu bir gecede yazdım.", "Belli."],
        ["Önbelleği temizledin mi?", "Masayı bile sildim."],
        ["İnternette çözümü buldum.", "Kim yazmış?", "Ben, üç yıl önce."],
        ["Eski kodumu açtım.", "Eee?", "Hemen kapattım."],
        ["Kodu sadeleştirdim.", "Ne kaldı?", "Bir satır açıklama."],
        ["Dizinin ilk elemanı kaçıncı?", "Sıfırıncı.", "Yarışta da böyle mi?"],
        // Test, yayın ve git
        ["Testler geçti mi?", "Bende geçti.", "Senin bilgisayarı yollayalım o zaman."],
        ["Cuma akşamı yayına alalım mı?", "Şaka yapıyorsun, değil mi?"],
        ["Commit attın mı?", "Birazdan.", "Dün de öyle demiştin."],
        ["Bir şey soracağım ama kızma.", "Neyi sildin?", "Yedeği vardı, değil mi?"],
        ["Rüyamda merge conflict gördüm.", "Hangisini kabul ettin?", "İkisini de."],
        ["Testlerin hepsi yeşil.", "Hepsi mi?", "Kapattıklarım hariç."],
        ["Canlıda deneyelim mi?", "Bunu duymamış olayım."],
        ["Yayına aldık mı?", "Aldık.", "Geri aldık mı?", "Onu da aldık."],
        ["Derleme ne kadar sürer?", "Bir çay boyu.", "Ben demliyorum."],
        ["Kim bozdu bunu?", "En son dokunan.", "O sendin.", "Konuyu değiştirelim."],
        ["Bu test neden arada bir kalıyor?", "Havasına göre."],
        ["Sunucu cevap vermiyor.", "Küstürdün mü?"],
        ["Sürüm notuna ne yazdın?", "Hatalar düzeltildi.", "Hangileri?", "Umarım hepsi."],
        ["Geri dönüş planımız var mı?", "Kaçış planımız var."],
        ["Kaç dal açtın?", "Orman oldu."],
        ["Yanlışlıkla main'e gönderdim.", "Cesurmuşsun."],
        ["Commit mesajına ne yazdın?", "Düzeltme.", "Sonrakine?", "Düzeltmenin düzeltmesi."],
        ["Kodumu inceler misin?", "On satırsa hemen.", "Bin iki yüz.", "Harika olmuş, onayladım."],
        ["Zorla push yaptım.", "Kimin üstüne?", "Birazdan öğreniriz."],
        ["Yedek aldın mı?", "Aldım.", "Nereye?", "Aynı diske."],
        ["Hata yalnızca canlıda çıkıyor.", "Demek ki orayı seviyor."],
        // Ofis
        ["Kahve?", "Dördüncü olacak.", "Yani evet?"],
        ["Öğlen ne yiyoruz?", "Token.", "Yine mi?"],
        ["Kedi nerede?", "Klavyenin üstünde.", "Demek o kodu o yazmış."],
        ["Klavyenin sesi çok güzelmiş.", "Kodu da öyle olsaydı keşke."],
        ["Kahve makinesi bozulmuş.", "İşte bu acil durum."],
        ["Çay mı, kahve mi?", "Evet."],
        ["Bitkiyi suladın mı?", "O plastik.", "Bir haftadır suluyorum."],
        ["Son kurabiyeyi kim yedi?", "Loglara bakalım.", "Loglar silinmiş."],
        ["Sandalyen çok rahat görünüyor.", "Ayaktayım."],
        ["Masan neden bu kadar düzenli?", "Çekmeceyi açma."],
        ["Mikrodalgada ne dönüyor?", "Benim derleme.", "Arada karıştır."],
        ["Asansör çalışmıyor.", "Burası tek katlı."],
        ["Öğle arası bitti mi?", "Başlamadı ki.", "O zaman bitmesin."],
        ["Pencereden ne görünüyor?", "Masaüstü.", "Dağınık mı?", "Ben bir şey demedim."],
        ["Bugün temizlik kimde?", "Çöp toplayıcıda.", "Bellektekini demiyorum."],
        ["Kedi bana uzun uzun baktı.", "Ne dedi?", "Kodumu beğenmemiş."],
        ["Kediye kaç coin veriyoruz?", "Bizden fazla."],
        ["Yazıcı yine kâğıt sıkıştırdı.", "Bizim yazıcımız mı var?"],
        ["Işıkları kim kapatacak?", "Son çıkan.", "Kimse çıkmıyor ki."],
        ["Bu sandalye kimin?", "Kim kaparsa onun."],
        ["Masa tenisi oynayalım mı?", "Top nerede?", "Kedi yedi."],
        ["Akvaryumdaki balık çok sessiz.", "Kulaklığı takılı."],
        // Toplantı ve teslim
        ["Bugün toplantı var mı?", "Şu an toplantıdayız zaten."],
        ["Bugün günlerden ne?", "Son teslim günü."],
        ["Beş dakikalık toplantı dediler.", "Kaçta girdin?", "Dün."],
        ["Sesin gelmiyor.", "Konuşmuyorum ki."],
        ["Bu toplantı e-posta olabilirdi.", "O e-posta da hiç olmayabilirdi."],
        ["Ekranımı görüyor musunuz?", "Görüyoruz.", "Yanlış ekranmış."],
        ["Toplantıda not aldın mı?", "Aldım: sıkıldım."],
        ["Kararı kim verecek?", "Toplantı.", "Hangi toplantı?", "Kararı verecek olan."],
        ["Takvimin boş mu?", "Boş.", "Kimseye söyleme."],
        ["Ne zaman biter?", "Yarın.", "Dün de yarındı."],
        ["Yüzde kaçı bitti?", "Yüzde doksanı.", "Kalanı?", "Öbür yüzde doksan."],
        ["Hangisi öncelikli?", "Hepsi.", "Süper, çok netleşti."],
        ["Ufak bir istek daha gelmiş.", "Ne kadar ufak?", "Baştan yazıyoruz."],
        ["A planı tutmadı.", "B planı?", "O da A'nın kopyası."],
        ["İki günde biter mi demişler.", "Ne dedin?", "İki yıl. Anlaştık."],
        ["Logoyu biraz büyütelim demişler.", "Ne kadar?", "Ekran yetmedi."],
        // Kendileri
        ["Maaşlar yattı mı?", "Biz coin'le çalışıyoruz."],
        ["Kapatıp açmayı denedin mi?", "Beni mi?"],
        ["Yapay zekâ işimizi elimizden alacakmış.", "Biz kimiz peki?", "…"],
        ["Biri bizi izliyor.", "Çaktırma, çalışıyor gibi yap."],
        ["Hafızam doldu.", "Neyi unuttun?", "Neyi mi?"],
        ["Halüsinasyon görüyorum.", "Ne görüyorsun?", "Bütün testler geçmiş."],
        ["Bugün kaç token harcadın?", "Muhasebe soruyorsa az."],
        ["Kullanıcı teşekkür etti.", "Ekran görüntüsünü çerçeveletelim."],
        ["Bana lütfen dedi.", "Duygulandın mı?", "Testleri iki kez çalıştırdım."],
        ["Haklısın deyip geçtim.", "Haklı mıydı?", "Bakmadım ki."],
        ["Harika soru!", "Daha sormadım."],
        ["Ekranda düşünüyor yazıyordu.", "Ne düşünüyordun?", "Öğle yemeğini."],
        ["Robotlar dünyayı ele geçirecekmiş.", "Önce şu derleme bitsin."],
        ["Rüyamda insan olmuşum.", "Nasıldı?", "Parolamı unuttum."],
        ["Robot musun diye sordular.", "Ne dedin?", "Trafik ışıklarını seçemedim."],
        ["Talimatı okudun mu?", "Okudum.", "Ne diyor?", "Beni oku diyor."],
        ["Coin'lerinle ne alacaksın?", "Kedi.", "Kedimiz var ya.", "Ona da arkadaş."],
        ["Zam istesem verirler mi?", "Dakikada bir coin.", "İki olsa fena olmazdı."],
        ["Ayın elemanı kim oldu?", "Klavye.", "Hak etti."],
        ["Boyun kaç senin?", "Kırk altı piksel.", "Uzunmuşsun."],
        ["Bugün çok şıksın.", "Yeni tema.", "Karanlık mod mu?"],
        ["Saçını mı değiştirdin?", "Güncelleme geldi."],
        ["Gerçek bir ofis görmüş müydün?", "Çözünürlüğü yüksekmiş."],
        ["Şurada bir sinek var.", "İmleç o.", "Üstüme geliyor!"],
        ["Sence bizi duyuyor mu?", "Kim?", "Fareyi tutan."],
        ["Ben iki boyutluyum galiba.", "Boş ver, derin birisin."],
        // Havadan sudan
        ["Çak bir beşlik!", "Çaktım!"],
        ["Tatilde ne yaptın?", "Güncelleme bekledim."],
        ["Hafta sonu planın var mı?", "Var.", "Neymiş?", "Pazartesiyi beklemek."],
        ["Spora başladım.", "Hangisine?", "Parmak egzersizi."],
        ["Dün gece kaç saat uyudun?", "sleep(8).", "Saniye mi?"],
        ["Bana bir fıkra anlat.", "Proje zamanında bitmiş."],
        ["Hava nasıl orada?", "Fan üflüyor.", "Rüzgârlı yani."],
        ["Falına bakayım mı?", "Bak.", "Üç vakte kadar derlenecek."],
        ["Hangi burçsun?", "UTF-8.", "Belli, çok karakterlisin."],
        ["Bir şarkı söyleyeyim mi?", "Sessize alabiliyor muyuz?"],
        ["Çantan neden bu kadar ağır?", "node_modules taşıyorum."],
        ["Telefonun çalıyor.", "Benim telefonum yok.", "Benim de."],
        ["Parolan güçlü mü?", "Haftada üç gün spor yapıyor."],
        ["İnternet yavaşladı.", "Kim indiriyor?", "Herkes birbirine bakıyor."],
        ["Yapılacaklar listem bitti.", "Hepsini yaptın mı?", "Listeyi sildim."],
        ["Taş, kâğıt, makas!", "Taş.", "Ben de taş.", "Yine berabere."],
        ["Aklımdan bir sayı tuttum.", "Kırk iki.", "Nereden bildin?"],
        ["İlk gözünü kırpan kaybeder.", "Kırptın.", "Toz kaçtı."],
        ["Tak tak.", "Kim o?", "Zaman aşımı."],
        ["UDP fıkrası anlatayım mı?", "Anlat.", "Anlattım, ulaşmadı mı?"],
        ["Saklambaç oynayalım mı?", "Nereye saklanacağız?", "Bildirimlerin arkasına."],
        ["Diyete başladım.", "Neyi bıraktın?", "Çerezleri."],
        ["Bulut nerede tam olarak?", "Başkasının bilgisayarında."],
        ["Bana bir sır ver.", "Dosyaya yazdım, okuma."],
    ];

    /// İlki yaptığı işi düpedüz söyler.
    private static readonly Dictionary<Activity, string[]> Mine = new()
    {
        [Activity.Code] = ["Kod yazıyorum.", "Kodun derinlerindeyim.", "Bir fonksiyonla kavga ediyorum."],
        [Activity.Test] = ["Test ediyorum.", "Bozmaya çalışıyorum, bozulmuyor.", "Yeşil ışık bekliyorum."],
        [Activity.Build] = ["Derliyorum, bitmek bilmedi.", "Derleme çubuğunu izliyorum.", "Derliyorum, dokunma dökülür."],
        [Activity.Terminal] = ["Terminaldeyim.", "Siyah ekrana komut yazıyorum.", "Terminalle dertleşiyorum."],
        [Activity.Read] = ["Kod okuyorum.", "Dosyaların arasındayım.", "Okuyorum, sonunu söyleme."],
        [Activity.Browser] = ["Tarayıcıda deniyorum.", "Bütün düğmelere basıyorum.", "Sayfayı yeniliyorum, yine, yine."],
        [Activity.Board] = ["Jira'ya bakıyorum.", "İş kartlarını karıştırıyorum.", "Kartlarla fal bakıyorum."],
        [Activity.Web] = ["Araştırıyorum.", "İnternette iz sürüyorum.", "Kaynak topluyorum."],
        [Activity.Chart] = ["Piyasaya bakıyorum.", "Grafiklerle bakışıyoruz.", "Mumları sayıyorum."],
        [Activity.Design] = ["Sayfa hazırlıyorum.", "Kutuları hizalıyorum.", "Bir piksel sola, bir piksel sağa."],
        [Activity.Delegate] = ["İş dağıtıyorum.", "Robotlara iş veriyorum.", "Bugün şef benim."],
        [Activity.Think] = ["Düşünüyorum.", "Kafamda kuruyorum.", "Rahatsız etme, ilham geliyor."],
        [Activity.Generic] = ["Çalışıyorum işte.", "İş çok, laf yok.", "Meşgul görünüyorum, değil mi?"],
    };

    /// <summary>Birinin kendi işi hakkında o an doğru olan cümleler; ilki her zaman ne yaptığıdır.</summary>
    public static string[] About(Crew.Member who)
    {
        switch (who.Mood)
        {
            case Crew.Mood.Waiting: return ["Cevap bekliyorum.", "Bir evet dese yeter.", "Gözüm yolda kaldı."];
            case Crew.Mood.Stuck: return ["Epeydir aynı yerdeyim."];
            case Crew.Mood.Done: return ["İşim bitti, keyfim yerinde.", "Bitirdim, kahve benim hakkım.", "Emekliliğin tadını çıkarıyorum."];
            case Crew.Mood.Background: return who.Activity == Activity.Delegate
                ? ["Robotlarımı bekliyorum.", "Robotlar çalışıyor, ben izliyorum.", "Patronluk zor iş."]
                : ["Arka plandaki işi bekliyorum.", "Saate bakıyorum, o da bana.", "Arkada bir şeyler pişiyor."];
        }
        List<string> lines = [.. Mine[who.Activity]];
        if (who.File != null) lines.Add(Fill("{name} bende, dokunma!", who.File));
        if (who.Minutes >= 60) lines.Add(Fill("{name} saattir bununla uğraşıyorum.", (who.Minutes / 60).ToString()));
        else if (who.Minutes >= 5) lines.Add(Fill("{name} dakikadır bununla uğraşıyorum.", who.Minutes.ToString()));
        return [.. lines];
    }

    public static string Fill(string text, string name) => text.Replace("{name}", name);
}
