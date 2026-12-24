using System.Diagnostics;
using OfficeCore;

namespace Deskville;

/// <summary>"Güncelle" düğmesinin arkası: arada bir GitHub'a bakar, istenince son hali derleyip uygulamayı yeniden açar.</summary>
/// <param name="onWindow">Verilen işi pencerenin iş parçacığında çalıştırır; `show`, `say` ve `close` da orada çağrılır.</param>
internal sealed class Updater(Action<Action> onWindow, Action<IReadOnlyList<string>, bool> show, Action<string> say, Action close, CancellationToken closing)
{
    public const string TakePlaceOf = "--yerine-gec", Restarted = "--guncellendi";

    private static readonly TimeSpan Often = TimeSpan.FromHours(6), BuildPatience = TimeSpan.FromMinutes(20), CopyPatience = TimeSpan.FromSeconds(30);
    /// Çalışan program kendi dosyasının üstüne yazamaz; yeni sürüm önce burada derlenir.
    private static readonly string Fresh = Path.Combine(AppFiles.Local, "Yeni");

    private readonly SourceFolder? source = SourceFolder.Above(AppContext.BaseDirectory);
    private IReadOnlyList<string> news = [];
    private bool busy, watching;

    /// <summary>Sayfa her hazır olduğunda çağrılır.</summary>
    public void PageIsReady()
    {
        show(news, busy);
        if (watching || source == null) return;
        watching = true;
        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(Often);
            try
            {
                do onWindow(() => Look(byHand: false));
                while (await timer.WaitForNextTickAsync(closing));
            }
            catch (OperationCanceledException) { }
        });
    }

    /// <summary>Elle bakılınca sonucu söyler; kendiliğinden bakınca yalnızca yenisi varsa düğmeyi gösterir.</summary>
    public async void Look(bool byHand)
    {
        if (source == null)
        {
            if (byHand) say("Bu kopya git ile indirilmemiş, kendini güncelleyemiyor. GitHub sayfasındaki kurulum adımlarıyla yenileyebilirsin.");
            return;
        }
        if (busy) return;
        if (byHand) say("GitHub'a bakılıyor…");
        var (found, trouble) = await Try(source.News);
        if (busy || closing.IsCancellationRequested) return;
        if (found == null)
        {
            if (byHand) say(trouble);
            return;
        }
        show(news = found, false);
        if (byHand) say(news.Count == 0 ? "Deskville zaten güncel." : "Yeni sürüm var. Sağ üstteki Güncelle düğmesine bas.");
    }

    public async void Update()
    {
        if (source == null || busy) return;
        busy = true;
        show(news, true);
        var (done, trouble) = await Try<bool?>(() => source.Update(Build));
        if (closing.IsCancellationRequested) return;
        if (done == true && Restart()) return;
        busy = false;
        if (done != null) news = [];
        show(news, false);
        say(done switch { null => trouble, true => "Yeni sürüm derlendi ama açılamadı. README'deki adımlarla yeniden derleyebilirsin.", false => "Deskville zaten güncel." });
    }

    private static Task<(T? Result, string Trouble)> Try<T>(Func<T> run) => Task.Run<(T?, string)>(() =>
    {
        try { return (run(), ""); }
        catch (UpdateTrouble e) { return (default, e.Message == SourceFolder.NotBuilt ? $"{e.Message} Ayrıntı: %LOCALAPPDATA%\\Deskville\\hata.log" : e.Message); }
        catch (Exception e)
        {
            AppFiles.Log("Güncelleme hatası: " + e);
            return (default, "Güncelleme yapılamadı: " + e.Message);
        }
    });

    private static bool Build(string root)
    {
        if (Directory.Exists(Fresh)) Directory.Delete(Fresh, recursive: true);
        var (ok, output) = SourceFolder.Run("dotnet", ["publish", Path.Combine("windows", "Deskville"), "-c", "Release", "-o", Fresh], root, BuildPatience, withErrors: true);
        if (!ok) AppFiles.Log("Yeni sürüm derlenemedi:\n" + output);
        return ok;
    }

    private bool Restart()
    {
        try { Process.Start(Path.Combine(Fresh, "Deskville.exe"), [TakePlaceOf, AppContext.BaseDirectory, Environment.ProcessId.ToString()]); }
        catch (Exception e)
        {
            AppFiles.Log("Yeni sürüm başlatılamadı: " + e);
            return false;
        }
        close();
        return true;
    }

    /// <summary>Yeni sürümün ilk işi: eskisi kapanınca onun klasörüne yerleşir ve oradan açılır.</summary>
    public static void Settle(string folder, int old)
    {
        try { using var process = Process.GetProcessById(old); process.WaitForExit(CopyPatience); }
        catch (ArgumentException) { } // çoktan kapanmış
        SourceFolder.CopyOver(AppContext.BaseDirectory, folder, CopyPatience);
        Process.Start(Path.Combine(folder, "Deskville.exe"), [Restarted]);
    }
}
