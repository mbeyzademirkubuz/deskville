using System.Text.Json;

namespace OfficeCore;

/// <summary>Kullanıcının ofisi: coin, sayfanın kendi düzen kaydı, pano ve rozetler.</summary>
/// <param name="Design">Düzenin içeriğini yalnızca sayfa bilir; burada olduğu gibi saklanır.</param>
public sealed record SavedOffice(int Earned = 0, string? Design = null, Records? Records = null);

public sealed class OfficeStore(string folder)
{
    private readonly string file = Path.Combine(folder, "ofis.json");

    public SavedOffice Load()
    {
        if (!File.Exists(file)) return new SavedOffice();
        if (Json.ReadFile(file) is { } saved && saved.Number("earned") is { } earned)
            return new SavedOffice((int)earned, saved.Text("design"), saved.Get("records") is { } records ? Records.From(records) : null);
        // Okunamayan kaydın üzerine yazma; kenara al ki kurtarılabilsin.
        File.Move(file, Path.Combine(folder, $"ofis-okunamadi-{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}.json"), overwrite: true);
        return new SavedOffice();
    }

    public void Save(SavedOffice office) => WriteWhole(file, Json.Write(office));

    /// <summary>Yarım kalırsa eski dosya bozulmasın diye önce yanına yazar.</summary>
    public static void WriteWhole(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file + ".yeni", text);
        File.Move(file + ".yeni", file, overwrite: true);
    }
}
