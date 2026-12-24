# Deskville

Açık Claude Code oturumlarını izometrik piksel bir ofiste gösteren küçük Mac ve Windows uygulaması. Her oturum bir insan, her alt ajan bir robot. Karaktere tıklayınca o sohbet Claude uygulamasında açılır.

## Kurulum

```bash
./build.sh
```

```bash
open "dist/Deskville.app"
```

Xcode gerekmez, komut satırı araçları yeterli (`xcode-select --install`). Windows için: [Windows](#windows).

## Ne ne demek

| Ofiste | Oturum |
|---|---|
| Masasında yazıyor ya da düşünüyor | Çalışıyor; ekranı yaptığı işe göre değişir |
| Dönüp el sallıyor, turuncu balon | Senden cevap ya da onay bekliyor |
| Masasında saatine bakıyor | Arka plandaki işin bitmesini bekliyor |
| Kahve içiyor ya da oyun oynuyor | Son 15 dakikada boşa çıktı |
| Koltukta uyuyor | Daha uzun süredir boşta |
| Başından duman çıkıyor, kırmızı balon | 15 dakikadır kaydına hiçbir şey yazmadı, takılmış olabilir |
| Robot | Oturumun başlattığı alt ajan; bitince kapıdan çıkar |

Sürükle: gez. Tekerlek: yakınlaş. Boş yere çift tık: ekrana sığdır. "Hep Üstte", "Bildirimler" ve "Ses", Görünüm menüsünde. Ses açıkken masasında yazanların klavyesi ekrandaki yerinden duyulur; kayıtlar [kbsim](https://github.com/tplai/kbsim) projesinden (NovelKeys Creams, MIT; lisansı `Web/keysounds.js` içinde).

Yazılar birbirinin üstüne binmez: yer yoksa balon küçük bir ikona dönüşür, isim gizlenir. Üstüne gelince kartta hepsi yazar.

## Bekleyene atla

`⌃⌥B` seni en uzun süredir bekleyen sohbeti açar; bir dakika içinde yeniden basınca sıradakini. Ofis açık olduğu sürece başka uygulamadayken de çalışır. Menüde ve açık oturumlar listesinde de var. Terminalde bekleyen oturum açılamaz.

## Ekranda gezen karakter

Başka bir uygulamaya geçince ofisten biri ekranın altında gezer. Sağdan girer, sola doğru dolaşır, kendi kendine takılır.

- Önce seni en uzun süredir bekleyen gelir, el sallayıp "Yardımın lazım!" der. Cevap gelmezse arada yeniden el sallar, araları giderek açılır. Bekleyen yoksa takılan, o da yoksa çalışan biri gezer.
- Tıkla: sohbetini açar, bekleyen başka biri varsa sıradaki gelir. Üstüne gel: durur, kim olduğunu söyler. Sürükle: başka yere, başka ekrana bırak.
- Sağ tıkla "Ekranda Gezmesin" ya da menüdeki "Ekranda Gezen Karakter" (Mac'te Görünüm, Windows'ta Ofis menüsü) kapatır.
- Ofis öndeyken ve "Hep Üstte" açıkken çıkmaz.
- Kurallar: `Sources/OfficeCore/Stroll.swift` ve `windows/OfficeCore/Stroll.cs`, resimler: `Web/stroll.js`.

## Pano ve rozetler

Duvardaki ekran bugün biten iş sayısını gösterir; altındaki üç şerit en çok süren üç işin süresidir. İsimlerini görmek için ekrana, kupa rafına ya da üstteki kupa düğmesine bas.

- Bir iş, en az 1 dakika sürüp oturum boşa çıkınca "bitti" sayılır. Süreye yalnızca çalışılan zaman girer, seni beklediği zaman girmez.
- Aynı iş kodunu taşıyan oturumlar panoda tek satırdır.
- Yalnızca ofis açıkken sayılır. Pano gece yarısı sıfırlanır, rozetler kalır.
- Yeni rozet eklemek için: `Sources/OfficeCore/Records.swift` içindeki `Badge`, sonra `Web/records.js` içindeki `BADGE_ART`.

## Oturum kapatmak

Karaktere sağ tıkla ya da sol üstteki sayılara basıp listeden seç. 1 saatten uzun boşta olanlar listeden topluca kapanır.

- Kapatmak sohbeti silmez; Claude uygulamasında yazınca kaldığı yerden devam eder. Oturumun arka plan komutları, robotları ve kurulu zamanlayıcıları durur.
- Boşta olmayan oturum için önce ne yarım kalacağı söylenir ve onay istenir.
- Robot tek başına durdurulamaz: ayrı bir süreç değil, sahibinin içinde çalışır.
- Nasıl: sürece `SIGINT`, 4 saniyede kapanmazsa `SIGTERM` gönderilir. Pid ve başlangıç zamanı tutmuyorsa dokunulmaz, zorla öldürme (`SIGKILL`) yok. Kod: `Sources/OfficeCore/SessionCloser.swift`.

## Bildirimler

Bir oturum seni beklemeye başlayınca, en az 1 dakika çalışan bir oturum işini bitirince ve bir ajan 15 dakika ilerlemeyince Mac bildirimi gelir; tıklayınca sohbet açılır. Dock simgesinde bekleyen oturum sayısı yazar. Pencere küçültülmüş olabilir ama ofis açık kalmalı. Kurallar: `Sources/OfficeCore/NoticeRules.swift`.

## Ofisi düzenlemek

"Düzenle"ye bas. Eşyalar sürüklenerek taşınır; seçince yanında çevirme, renk ve depo düğmeleri çıkar. `R` çevirir, `Delete` depoya kaldırır, `Esc` çıkar. Duvar, zemin, halı ve bölme aynı panelden değişir. Çalışma masaları oturum sayısına göre kendiliğinden dizilir, taşınamaz.

- Çalışan her ajan (robotlar dahil) dakikada 1 coin kazandırır. Ofis kapalıyken coin birikmez. Başlangıç hediyesi 100 coin.
- Oda küçülünce sığmayan eşya depoda bekler, yer açılınca kendi yerine döner.
- Yeni alınan eşya, düzenleme bitmeden tam fiyatına geri verilebilir.
- Kayıt: `~/Library/Application Support/Deskville/ofis.json`. Silersen ofis baştan başlar.
- Yeni eşya eklemek için: `Web/items.js` içindeki `CATALOG`, sonra `Web/shop.js` içindeki `GROUPS`.

## Windows

> Henüz gerçek bir Windows bilgisayarda çalıştırılmadı.

```bash
windows/build.sh
```

`dist/Deskville Windows.zip` çıkar (.NET 11 SDK gerekir, Mac'te de derlenir). Windows'ta zip'i bir klasöre çıkar, içindeki `Deskville.exe`'yi aç; `Web` klasörü ve `WebView2Loader.dll` yanında kalmalı. Ayrıca bir şey kurmak gerekmez. Uygulama imzasız olduğu için Windows "bilinmeyen yayımcı" uyarısı gösterir.

Mac sürümünden farkları:

- Oturum kapatma yok: Windows'ta Claude Code'u güvenle kapatacak bir yol denenmedi.
- Kısayol `Ctrl+Alt+B`. "Hep Üstte", "Ekranda Gezen Karakter", "Bildirimler", "Ses" ve "Tanı Bilgisi" pencerenin "Ofis" menüsünde. Bekleyen sayısı pencere başlığında yazar.
- Aynı anda birden çok haber tek bildirimde toplanır.
- WSL içinde çalışan oturumlar görünmez.
- Kayıt: `%APPDATA%\Deskville`. Hatalar: `%LOCALAPPDATA%\Deskville\hata.log`.

Ofis boş görünürse "Ofis → Tanı Bilgisi": oturum dosyalarının bulunup bulunmadığını ve hangisinin neden görünmediğini yazar. Sohbet içeriği, başlık ve klasör adı içermez.

Kod: `windows/OfficeCore` okuma ve kurallar (Swift'teki `OfficeCore`'un karşılığı), `windows/Deskville` pencere. Görünüm iki sürümde de `Web`'den gelir. **Bir kural ya da rozet değişince iki dilde de değiştir**; `windows/OfficeCore.Tests` terminal kurallarını ve metinleri Swift kaynağıyla karşılaştırır.

## Nasıl çalışır

`Sources/OfficeCore` saniyede bir `~/.claude/sessions` ve `~/.claude/projects` altını okur; oraya hiçbir şey yazmaz, ağa çıkmaz. Yazılan tek dosya ofisin kendi kaydıdır. `Web` sahneyi çizer.

- Durumu terminalde görmek için: `swift run office-probe` (`--watch` ile sürekli)
- Testler: `./test.sh` (Mac), `dotnet test windows/OfficeCore.Tests` (Windows çekirdeği)
- İki sürümün aynı şeyi görüp görmediği: `swift run office-probe` ile `dotnet run --project windows/Probe` çıktısı aynı olmalı
- Sahte veriyle tasarım: `python3 -m http.server 4179 --bind 127.0.0.1 --directory Web`, sonra `http://localhost:4179/?mock=12&hour=22&live=1&coin=5000` (Windows hali için `&windows`)

## Sınırlar

- Okunan dosyalar Claude Code'un belgelenmemiş iç biçimi. Bir güncellemeden sonra ofis boş ya da yanlış görünürse bakılacak yer `Sources/OfficeCore` ve `windows/OfficeCore`.
- Bulutta çalışan oturumlar görünmez. Terminalde açılmış oturum görünür ama tıklayınca açılamaz.
- Claude'un sorusu ve plan onayı sohbet kaydından anlaşılır. Araç izni bekleyen oturum yalnızca Claude Code durum dosyasına `waiting` yazarsa el kaldırır; yazmazsa "çalışıyor", 15 dakika sonra da "takıldı" görünür.
- "Takıldı" bir tahmindir: 15 dakikadan uzun süren tek bir komut da öyle görünür.
