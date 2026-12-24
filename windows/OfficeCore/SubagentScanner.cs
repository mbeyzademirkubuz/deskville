namespace OfficeCore;

public sealed record Subagent(string Id, string Type, string Description, string Transcript, double StartedAt);

public static class SubagentScanner
{
    /// Çöken ajan "bitti" yazamaz; sahibinin kaydında da izi yoksa bu kadar sessizlikten sonra gitmiş say.
    private static readonly TimeSpan SilenceLimit = TimeSpan.FromMinutes(10);
    /// Sahibi hâlâ çalıştığını söylüyorsa uzun süren tek bir araç yüzünden ofisten atma.
    private static readonly TimeSpan KnownSilenceLimit = TimeSpan.FromHours(2);

    internal static List<Subagent> Running(string sessionFolder, TranscriptTail owner, double processStart, DateTimeOffset now)
    {
        var folder = Path.Combine(sessionFolder, "subagents");
        var found = new List<Subagent>();
        foreach (var meta in Files.List(folder, "*.meta.json"))
        {
            var id = Path.GetFileName(meta)[..^".meta.json".Length];
            var transcript = new FileInfo(Path.Combine(folder, id + ".jsonl"));
            // Önce dosya zamanına bak: eski ajanların meta dosyasını hiç açma.
            if (!transcript.Exists || !IsActive(id, transcript.LastWriteTimeUtc, owner, processStart, now)) continue;
            if (Json.ReadFile(meta) is not { } raw || raw.Flag("finished")) continue;
            found.Add(new Subagent(id, raw.Text("agentType") ?? "agent", raw.Text("description") ?? "", transcript.FullName,
                new DateTimeOffset(transcript.CreationTimeUtc).ToUnixTimeMilliseconds()));
        }
        return found;
    }

    private static bool IsActive(string id, DateTime modified, TranscriptTail owner, double processStart, DateTimeOffset now)
    {
        double modifiedMs = new DateTimeOffset(modified).ToUnixTimeMilliseconds();
        // Oturum yeniden başladıysa önceki sürecin ajanları da ölmüştür.
        if (modifiedMs < processStart) return false;
        var name = id.StartsWith("agent-", StringComparison.Ordinal) ? id["agent-".Length..] : id;
        // Bitişten sonra yeniden yazıyorsa ajan tekrar çalıştırılmıştır.
        if (owner.HelperEnded(name) is { } ended && modifiedMs < ended + 5000) return false;
        return now.UtcDateTime - modified < (owner.HelperStarted(name) ? KnownSilenceLimit : SilenceLimit);
    }
}
