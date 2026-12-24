using System.Globalization;
using OfficeCore;

namespace Deskville;

/// <summary>Uygulamanın bilgisayarda yazdığı her şey bu iki klasördedir. Claude'un dosyaları yalnızca okunur.</summary>
internal static class AppFiles
{
    private const long LongestLog = 256 * 1024;

    /// <summary>Coin, düzen, rozetler ve ayarlar.</summary>
    public static readonly string Data = Folder(Environment.SpecialFolder.ApplicationData);
    /// <summary>Tarayıcı motorunun geçici dosyaları ve hata kaydı.</summary>
    public static readonly string Local = Folder(Environment.SpecialFolder.LocalApplicationData);

    private static readonly string LogFile = Path.Combine(Local, "hata.log");
    private static readonly Lock Gate = new();

    private static string Folder(Environment.SpecialFolder root) => Path.Combine(Environment.GetFolderPath(root), "Deskville");

    public static void Log(string text)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(Local);
                if (new FileInfo(LogFile) is { Exists: true, Length: > LongestLog }) File.Delete(LogFile);
                File.AppendAllText(LogFile, string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:s} {text}\n"));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Tanı özetine eklenen son hatalar; kullanıcı klasörünün adı gizlenir.</summary>
    public static string RecentErrors()
    {
        try
        {
            var text = string.Join('\n', File.ReadLines(LogFile).TakeLast(15));
            return text.Replace(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "~", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "yok"; }
    }
}

internal sealed record Settings(bool Sound = false, bool OnTop = false, bool Notify = true, bool Stroll = true, int X = 0, int Y = 0, int Width = 0, int Height = 0, bool Maximized = false)
{
    private static readonly string File = Path.Combine(AppFiles.Data, "ayarlar.json");

    public static Settings Load()
    {
        if (Json.ReadFile(File) is not { } raw) return new Settings();
        int Whole(string name) => (int)(raw.Number(name) ?? 0);
        return new Settings(raw.Flag("sound"), raw.Flag("onTop"), raw.Get("notify") == null || raw.Flag("notify"), raw.Get("stroll") == null || raw.Flag("stroll"),
            Whole("x"), Whole("y"), Whole("width"), Whole("height"), raw.Flag("maximized"));
    }

    public void Save()
    {
        try { OfficeStore.WriteWhole(File, Json.Write(this)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { AppFiles.Log("Ayarlar kaydedilemedi: " + e.Message); }
    }
}
