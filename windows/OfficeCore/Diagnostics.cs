using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace OfficeCore;

/// <summary>Ofis bir bilgisayarda boş ya da yanlış görünürse nedenini anlamak için özet. Sohbet içeriği, başlık ve klasör adı içermez.</summary>
public static class Diagnostics
{
    public static string Report(string claudeHome, DateTimeOffset now)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Deskville {typeof(Diagnostics).Assembly.GetName().Version} · {RuntimeInformation.OSDescription} · {RuntimeInformation.ProcessArchitecture}");
        text.AppendLine(CultureInfo.InvariantCulture, $".claude klasörü: {(Directory.Exists(claudeHome) ? "var" : "YOK")}, projects: {(Directory.Exists(Path.Combine(claudeHome, "projects")) ? "var" : "YOK")}");
        var files = Files.List(Path.Combine(claudeHome, "sessions"), "*.json");
        text.AppendLine(CultureInfo.InvariantCulture, $"Oturum dosyası: {files.Length}");
        foreach (var file in files)
        {
            if (Json.ReadFile(file) is not { } raw) { text.AppendLine("- okunamadı"); continue; }
            var pid = (int)(raw.Number("pid") ?? 0);
            var expected = SessionRegistry.StartTimes(raw);
            text.AppendLine(CultureInfo.InvariantCulture, $"- pid {pid}, durum {raw.Text("status")}, uygulama kimliği {(raw.Text("hostSessionId") is { } id ? OfficeReader.IsOpenable(id) ? "uygun" : "BEKLENMEDİK" : "yok")}, ofiste {(SessionRegistry.ProcessMatches(pid, expected) ? "görünür" : "GÖRÜNMEZ")}");
            text.AppendLine(CultureInfo.InvariantCulture, $"  kayıttaki başlangıç: {raw.Get("procStart")}{raw.Get("procStartFt")} → {string.Join(" / ", expected.Select(e => e.ToString("s", CultureInfo.InvariantCulture)))}; süreç: {StartOf(pid)}");
            text.AppendLine(CultureInfo.InvariantCulture, $"  alanlar: {string.Join(' ', raw.EnumerateObject().Select(p => p.Name))}");
        }
        var agents = new OfficeReader(claudeHome).Snapshot(now);
        text.AppendLine(CultureInfo.InvariantCulture, $"Ofiste: {string.Join(", ", agents.GroupBy(a => (a.State, Robot: a.ParentId != null)).Select(g => $"{g.Count()} {(g.Key.Robot ? "robot" : "oturum")} {g.Key.State}"))}");
        return text.ToString();
    }

    private static string StartOf(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.StartTime.ToUniversalTime().ToString("s", CultureInfo.InvariantCulture);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return e.GetType().Name; }
    }
}
