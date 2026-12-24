using System.Text.RegularExpressions;

namespace OfficeCore;

public enum AgentState { Working, Waiting, Background, Idle }

/// <summary>Ofiste görünen bir karakter. `office.js` bu alanları kullanır. Zamanlar epoch, ms.</summary>
public sealed record OfficeAgent
{
    public required string Id { get; init; }
    public string? ParentId { get; init; }
    public string Role { get; init; } = "session";
    public string Title { get; init; } = "";
    public string Badge { get; init; } = "";
    public string Folder { get; init; } = "";
    public AgentState State { get; init; }
    public Activity Activity { get; init; }
    public string Bubble { get; init; } = "";
    public string? Detail { get; init; }
    public string? Step { get; init; }
    public double Since { get; init; }
    /// Çalışır görünüyor ama uzun süredir ilerlemiyorsa en son ilerlediği an.
    public double? StuckSince { get; init; }
    /// Tıklanınca açılacak uygulama oturumu; terminal oturumlarında boş.
    public string? OpenId { get; init; }
}

public sealed partial class OfficeReader(string claudeHome, SessionRegistry? registry = null)
{
    private readonly string projects = Path.Combine(claudeHome, "projects");
    private readonly SessionRegistry registry = registry ?? new SessionRegistry(claudeHome);
    private readonly Dictionary<string, TranscriptTail> tails = [];
    private readonly Dictionary<string, string> transcripts = [];
    private readonly StuckRules stuck = new();

    public static string DefaultHome => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");

    public List<OfficeAgent> Snapshot(DateTimeOffset now)
    {
        var used = new HashSet<string>();
        stuck.Begin(now.ToUnixTimeMilliseconds());
        var agents = registry.LiveSessions().OrderBy(s => s.SessionId, StringComparer.Ordinal).SelectMany(s => Read(s, now, used)).ToList();
        stuck.End();
        foreach (var gone in tails.Keys.Except(used).ToList()) tails.Remove(gone);
        return agents;
    }

    private List<OfficeAgent> Read(LiveSession session, DateTimeOffset now, HashSet<string> used)
    {
        double nowMs = now.ToUnixTimeMilliseconds();
        var id = session.HostSessionId ?? session.SessionId;
        var openId = session.HostSessionId is { } host && IsOpenable(host) ? host : null;
        var folder = Files.LastPart(session.Cwd);
        var transcript = TranscriptOf(session.SessionId);
        // Bu süreçte hiç çalışmamış oturumun eski kayıtlarında işe yarar bir şey yok.
        var active = session.Status != "idle" || session.StatusSince - session.ProcessStart > 5000;
        var tail = transcript == null ? null : Tail(transcript, active, used);

        var progress = Math.Max(session.StatusSince, tail?.LastEventAt ?? 0);
        var children = new List<OfficeAgent>();
        if (transcript != null && tail != null)
        {
            var sessionFolder = transcript[..^".jsonl".Length];
            foreach (var helper in SubagentScanner.Running(sessionFolder, tail, session.ProcessStart, now))
            {
                var work = Tail(helper.Transcript, false, used);
                var info = work.ActivityAt(nowMs);
                var moved = Math.Max(helper.StartedAt, work.LastEventAt);
                progress = Math.Max(progress, moved); // robotu ilerleyen oturum da ilerliyordur
                var role = helper.Type.Split(':')[^1];
                children.Add(new OfficeAgent
                {
                    Id = id + "/" + helper.Id, ParentId = id, Role = role, Title = helper.Description, Badge = role, Folder = folder,
                    State = AgentState.Working, Activity = info.Activity, Bubble = info.Bubble, Detail = info.Detail, Since = helper.StartedAt,
                    StuckSince = stuck.StuckSince(id + "/" + helper.Id, moved, nowMs), OpenId = openId,
                });
            }
        }

        var (state, doing, since) = StateOf(session, tail, children.Count, nowMs);
        var owner = new OfficeAgent
        {
            Id = id, Title = session.Name, Badge = BadgeOf(session.Name), Folder = folder, State = state,
            Activity = doing.Activity, Bubble = doing.Bubble, Detail = doing.Detail, Step = state == AgentState.Idle ? null : tail?.CurrentStep, Since = since,
            StuckSince = state == AgentState.Working ? stuck.StuckSince(id, progress, nowMs) : null, OpenId = openId,
        };
        return [owner, .. children];
    }

    private static (AgentState, ActivityInfo, double) StateOf(LiveSession session, TranscriptTail? tail, int helpers, double now)
    {
        if (session.Status != "idle" && tail?.OpenQuestion is { } question)
            return (AgentState.Waiting, new(Activity.Think, ActivityClassifier.Question(question.Tool)!), question.At);
        if (session.Status == "waiting")
            return (AgentState.Waiting, new(Activity.Think, "onay bekliyor", tail?.LastDetail), session.StatusSince);
        if (session.Status != "idle")
            return (AgentState.Working, tail?.ActivityAt(now) ?? ActivityClassifier.Thinking, session.StatusSince);
        if (tail?.ClosingQuestion is { } ask)
            return (AgentState.Waiting, new(Activity.Think, "cevap bekliyor", ask), session.StatusSince);
        if (helpers > 0) return (AgentState.Background, new(Activity.Delegate, "ajan bekliyor"), session.StatusSince);
        if (tail != null && tail.HasBackgroundTask(session.ProcessStart))
            return (AgentState.Background, new(Activity.Terminal, "arka planda"), session.StatusSince);
        return (AgentState.Idle, new(Activity.Generic, "boşta"), session.StatusSince);
    }

    private TranscriptTail Tail(string path, bool deep, HashSet<string> used)
    {
        used.Add(path);
        if (!tails.TryGetValue(path, out var tail)) tails[path] = tail = new TranscriptTail(path);
        tail.Refresh(deep);
        return tail;
    }

    /// Oturum klasör değiştirebildiği için kayıt `cwd`'den tahmin edilmez, kimliğiyle aranır.
    private string? TranscriptOf(string sessionId)
    {
        if (transcripts.TryGetValue(sessionId, out var known) && File.Exists(known)) return known;
        try
        {
            var found = Directory.EnumerateDirectories(projects).Select(f => Path.Combine(f, sessionId + ".jsonl")).FirstOrDefault(File.Exists);
            if (found != null) transcripts[sessionId] = found;
            return found;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    [GeneratedRegex(@"\Alocal_[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}\z")]
    private static partial Regex OpenableId { get; }

    [GeneratedRegex(@"\b[A-Z][A-Z0-9]+-[0-9]+\b")]
    private static partial Regex JobCode { get; }

    public static bool IsOpenable(string hostSessionId) => OpenableId.IsMatch(hostSessionId);

    internal static string BadgeOf(string title)
    {
        if (JobCode.Match(title) is { Success: true } code) return code.Value;
        var badge = "";
        foreach (var word in title.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (badge == "") { badge = word[..Math.Min(14, word.Length)]; continue; }
            if (badge.Length + word.Length + 1 > 14) break;
            badge += " " + word;
        }
        return badge;
    }
}
