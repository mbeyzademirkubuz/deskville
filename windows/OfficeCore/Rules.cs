namespace OfficeCore;

// Coin, takılma, bildirim ve "bekleyene atla" kuralları. Mac sürümündeki aynı adlı Swift dosyalarıyla birebir. Zamanlar ms.

/// <summary>İki bakış arasında geçen süre. Bilgisayar uykudayken geçen süre sayılmaz.</summary>
internal sealed class Lap
{
    private const double Longest = 5_000;
    private double? last;

    public double Tick(double now)
    {
        var elapsed = Math.Min(Math.Max(0, now - (last ?? now)), Longest);
        last = now;
        return elapsed;
    }
}

/// <summary>Çalışan her ajan dakikada bir coin kazandırır.</summary>
public sealed class Wallet(int earned = 0)
{
    private const double PerCoin = 60_000;
    private readonly Lap lap = new();
    private Dictionary<string, double> worked = [];

    public int Earned { get; private set; } = Math.Max(0, earned);

    /// <summary>Bu turda coin kazandıran ajanların kimliklerini döner.</summary>
    public List<string> Tick(IReadOnlyList<OfficeAgent> agents, double now)
    {
        var elapsed = lap.Tick(now);
        worked = worked.Where(w => agents.Any(a => a.Id == w.Key)).ToDictionary();
        var winners = new List<string>();
        foreach (var agent in agents.Where(a => a.State == AgentState.Working))
        {
            var total = worked.GetValueOrDefault(agent.Id) + elapsed;
            if (total >= PerCoin) winners.Add(agent.Id);
            worked[agent.Id] = total % PerCoin;
        }
        Earned += winners.Count;
        return winners;
    }
}

/// <summary>Çalışır görünen ama uzun süredir kaydına hiçbir şey yazmayan ajanları bulur.</summary>
internal sealed class StuckRules
{
    public const double Patience = 15 * 60_000;

    private readonly Lap lap = new();
    private readonly Dictionary<string, (double ProgressAt, double Time)> quiet = [];
    private readonly HashSet<string> seen = [];
    private double elapsed;

    public void Begin(double now)
    {
        elapsed = lap.Tick(now);
        seen.Clear();
    }

    /// <summary>Takıldıysa en son ilerlediği anı döner.</summary>
    public double? StuckSince(string id, double progressAt, double now)
    {
        seen.Add(id);
        var time = quiet.TryGetValue(id, out var known) && known.ProgressAt == progressAt ? known.Time + elapsed : Math.Max(0, now - progressAt);
        quiet[id] = (progressAt, time);
        return time >= Patience ? progressAt : null;
    }

    public void End()
    {
        foreach (var gone in quiet.Keys.Where(id => !seen.Contains(id)).ToList()) quiet.Remove(gone);
    }
}

public enum NoticeKind { Waiting, Done, Stuck }

public sealed record Notice(NoticeKind Kind, OfficeAgent Agent)
{
    public string Heading => Kind switch
    {
        NoticeKind.Waiting => $"{Agent.Badge} seni bekliyor",
        NoticeKind.Done => $"{Agent.Badge} işini bitirdi",
        _ => Agent.ParentId == null ? $"{Agent.Badge} takılmış olabilir" : $"{Agent.Role} robotu takılmış olabilir",
    };

    public string Body => Kind switch
    {
        NoticeKind.Waiting => Agent.Detail ?? Agent.Title,
        NoticeKind.Done => Agent.Title,
        _ => $"15 dakikadır ilerlemiyor ({Agent.Bubble}): {Agent.Title}",
    };
}

/// <summary>Hangi değişiklik bildirime değer? Anlık gidip gelmeler ve kısa turlar değmez.</summary>
public sealed class NoticeRules
{
    private const double WorthMentioning = 60_000;
    private static double Settle(NoticeKind kind) => kind == NoticeKind.Waiting ? 3_000 : 5_000;

    private readonly Dictionary<string, AgentState> last = [];
    private readonly Dictionary<string, double> busySince = [];
    private readonly Dictionary<string, (NoticeKind Kind, double At)> pending = [];
    private HashSet<string>? stuck;

    /// <summary>Alt ajan yalnızca takılınca, o da sahibi takılı değilse bildirilir.</summary>
    public List<Notice> Tick(IReadOnlyList<OfficeAgent> agents, double now) => [.. OwnerChanges(agents, now), .. NewlyStuck(agents)];

    private List<Notice> NewlyStuck(IReadOnlyList<OfficeAgent> agents)
    {
        var found = agents.Where(a => a.StuckSince != null).ToList();
        var ids = found.Select(a => a.Id).ToHashSet();
        // Ofis açıldığında zaten takılı olan ofiste dumanıyla görünür.
        var old = stuck ?? ids;
        stuck = ids;
        return found.Where(a => !old.Contains(a.Id) && !ids.Contains(a.ParentId ?? "")).Select(a => new Notice(NoticeKind.Stuck, a)).ToList();
    }

    private List<Notice> OwnerChanges(IReadOnlyList<OfficeAgent> agents, double now)
    {
        var owners = agents.Where(a => a.ParentId == null).ToList();
        foreach (var gone in last.Keys.Where(id => owners.All(a => a.Id != id)).ToList())
        {
            last.Remove(gone);
            busySince.Remove(gone);
            pending.Remove(gone);
        }
        var notices = new List<Notice>();
        foreach (var agent in owners)
        {
            AgentState? old = last.TryGetValue(agent.Id, out var known) ? known : null;
            last[agent.Id] = agent.State;
            if (old != agent.State) Change(agent, old, now);
            if (!pending.TryGetValue(agent.Id, out var due) || now - due.At < Settle(due.Kind)) continue;
            pending.Remove(agent.Id);
            notices.Add(new Notice(due.Kind, agent));
        }
        return notices;
    }

    private void Change(OfficeAgent agent, AgentState? old, double now)
    {
        pending.Remove(agent.Id);
        switch (agent.State)
        {
            case AgentState.Working or AgentState.Background:
                busySince.TryAdd(agent.Id, old == null ? agent.Since : now);
                break;
            case AgentState.Waiting:
                // Ofis açıldığında zaten bekleyen oturum ofiste görünür, ayrıca bildirilmez.
                if (old != null) pending[agent.Id] = (NoticeKind.Waiting, now);
                break;
            case AgentState.Idle:
                if (old is AgentState.Working or AgentState.Background && busySince.TryGetValue(agent.Id, out var since) && now - since >= WorthMentioning)
                    pending[agent.Id] = (NoticeKind.Done, now);
                busySince.Remove(agent.Id);
                break;
        }
    }
}

/// <summary>"Bekleyene atla": en uzun süredir bekleyen oturum; art arda basınca sıradaki.</summary>
public sealed class WaitingLine
{
    /// Bu süre içinde yeniden basmak "bunu gördüm, sıradakine geç" demektir.
    private const double Memory = 60_000;
    private (string Id, double At)? last;

    /// <summary>Uygulamada açılabilen bekleyen yoksa null döner.</summary>
    public OfficeAgent? Next(IReadOnlyList<OfficeAgent> agents, double now)
    {
        var line = agents.Where(a => a is { ParentId: null, State: AgentState.Waiting, OpenId: not null })
            .OrderBy(a => a.Since).ThenBy(a => a.Id, StringComparer.Ordinal).ToList();
        if (line.Count == 0) { last = null; return null; }
        // Bulunamazsa -1 + 1 = 0: baştan başlar.
        var turn = last is { } seen && now - seen.At < Memory ? (line.FindIndex(a => a.Id == seen.Id) + 1) % line.Count : 0;
        last = (line[turn].Id, now);
        return line[turn];
    }
}
