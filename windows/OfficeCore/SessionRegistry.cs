using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace OfficeCore;

/// <summary>`~/.claude/sessions/&lt;pid&gt;.json` içindeki bir açık oturum.</summary>
public sealed record LiveSession(int Pid, string SessionId, string? HostSessionId, string Name, string Cwd, string Status, double StatusSince, double ProcessStart);

public sealed class SessionRegistry(string claudeHome, Func<int, IReadOnlyList<DateTime>, bool>? isAlive = null)
{
    /// Dosya yerinde yazıldığı için yarım okunabilir; bu kadar tur boyunca son bilinen hali kullanılır.
    private const int ToleratedMisses = 3;

    private readonly string folder = Path.Combine(claudeHome, "sessions");
    private readonly Func<int, IReadOnlyList<DateTime>, bool> isAlive = isAlive ?? ProcessMatches;
    private readonly Dictionary<string, (JsonElement Raw, int Misses)> known = [];

    /// <summary>Yalnızca `.json` dosyalarını okur; aynı klasördeki `.key` dosyalarına dokunmaz.</summary>
    public List<LiveSession> LiveSessions()
    {
        var files = Files.List(folder, "*.json");
        foreach (var gone in known.Keys.Except(files).ToList()) known.Remove(gone);
        return files.Select(Contents).OfType<JsonElement>().Select(Session).OfType<LiveSession>().ToList();
    }

    private JsonElement? Contents(string file)
    {
        if (Json.ReadFile(file) is { } raw)
        {
            known[file] = (raw, 0);
            return raw;
        }
        if (!known.TryGetValue(file, out var last) || last.Misses >= ToleratedMisses) return null;
        known[file] = (last.Raw, last.Misses + 1);
        return last.Raw;
    }

    private LiveSession? Session(JsonElement raw)
    {
        if (raw.Number("pid") is not { } pid || raw.Text("sessionId") is not { } id) return null;
        if (raw.Get("spare") is { ValueKind: not JsonValueKind.Null } || !isAlive((int)pid, StartTimes(raw))) return null;
        var cwd = raw.Text("cwd") ?? "";
        return new LiveSession((int)pid, id, raw.Text("hostSessionId"), raw.Text("name") ?? Files.LastPart(cwd), cwd, raw.Text("status") ?? "idle",
            raw.Number("statusUpdatedAt") ?? raw.Number("updatedAt") ?? raw.Number("startedAt") ?? 0, raw.Number("startedAt") ?? 0);
    }

    /// <summary>
    /// Sürecin kayıttaki başlangıcı (UTC); okunamıyorsa boş. Mac'te `procStart` metindir, Windows'ta `procStartFt` sayıdır.
    /// Claude Code o sayıyı iki ölçekte yazabiliyor: dosya zamanı (1601'den) ya da .NET zamanı (0001'den, saat dilimi belirsiz).
    /// </summary>
    internal static IReadOnlyList<DateTime> StartTimes(JsonElement raw)
    {
        if (raw.Text("procStart") is { } text && DateTime.TryParseExact(
                string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries)), "ddd MMM d HH:mm:ss yyyy", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date)) return [date];
        var number = raw.Text("procStartFt") ?? raw.Get("procStartFt")?.ToString();
        if (!long.TryParse(number, CultureInfo.InvariantCulture, out var ticks) || ticks <= 0 || ticks > DateTime.MaxValue.Ticks) return [];
        if (ticks < 300_000_000_000_000_000) return [DateTime.FromFileTimeUtc(ticks)];
        return [new DateTime(ticks, DateTimeKind.Utc), new DateTime(ticks, DateTimeKind.Local).ToUniversalTime()];
    }

    /// <summary>Süreç yaşıyor mu ve numarası başka bir programa geçmemiş mi?</summary>
    public static bool ProcessMatches(int pid, IReadOnlyList<DateTime> expected)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            if (process.HasExited) return false;
            var started = process.StartTime.ToUniversalTime();
            return expected.Count == 0 || expected.Any(e => Math.Abs((e - started).TotalSeconds) < 3);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
        catch (Win32Exception) { return true; } // var ama başlangıcını okumaya iznimiz yok
    }
}
