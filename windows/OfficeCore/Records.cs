using System.Text.Json;

namespace OfficeCore;

/// <summary>Panonun ve kupa rafının arkasındaki sayılar: bugünün işleri ve rozetler. Yalnızca ofis açıkken birikir. Kaydı Mac sürümüyle aynı biçimdedir.</summary>
public sealed class Records
{
    public sealed record Job(string Badge, string Title, double Worked);

    public string Day { get; private set; } = "";
    public Dictionary<string, Job> Jobs { get; private set; } = [];
    public int DoneToday { get; private set; }

    // Rozetlerin saydıkları; hiçbiri geri gitmez, bu yüzden kazanılan rozet kaybolmaz.
    public int Done { get; private set; }
    public int NightDone { get; private set; }
    public int EarlyDone { get; private set; }
    public int Days { get; private set; }
    public int BestDay { get; private set; }
    public int MostSessions { get; private set; }
    public int MostRobots { get; private set; }
    /// <summary>Molasız tek seferde en uzun süren iş, dakika.</summary>
    public int Longest { get; private set; }

    // Kaydedilmez: süren işlerin o anki uzunluğu.
    private readonly Lap lap = new();
    private readonly Dictionary<string, double> stretch = [];
    private readonly HashSet<string> rested = [];

    /// <summary>Eksik ya da bozuk bir alan diğerlerinin de okunamamasına yol açmaz.</summary>
    public static Records From(JsonElement saved)
    {
        int Count(string name) => (int)(saved.Number(name) ?? 0);
        var records = new Records
        {
            Day = saved.Text("day") ?? "", DoneToday = Count("doneToday"), Done = Count("done"), NightDone = Count("nightDone"), EarlyDone = Count("earlyDone"),
            Days = Count("days"), BestDay = Count("bestDay"), MostSessions = Count("mostSessions"), MostRobots = Count("mostRobots"), Longest = Count("longest"),
        };
        if (saved.Get("jobs") is { ValueKind: JsonValueKind.Object } jobs)
            foreach (var job in jobs.EnumerateObject())
                records.Jobs[job.Name] = new Job(job.Value.Text("badge") ?? "", job.Value.Text("title") ?? "", job.Value.Number("worked") ?? 0);
        return records;
    }

    /// <param name="finished">Bu turda işini bitiren ajanlar.</param>
    /// <param name="now">Yerel saatle; gün ve gece buna göre belirlenir.</param>
    /// <returns>Yeni kazanılan rozetler.</returns>
    public List<Badge> Tick(IReadOnlyList<OfficeAgent> agents, IReadOnlyList<string> finished, DateTimeOffset now)
    {
        var before = Badge.All.Where(b => b.IsEarned(this)).ToHashSet();
        var today = $"{now.Year:0000}-{now.Month:00}-{now.Day:00}";
        if (today != Day) { Day = today; Jobs = []; DoneToday = 0; }

        var elapsed = lap.Tick(now.ToUnixTimeMilliseconds());
        var owners = agents.Where(a => a.ParentId == null).ToList();
        // Robotu çalışan oturumun işi de sürüyordur.
        var busy = agents.Where(a => a.State == AgentState.Working).Select(a => a.ParentId ?? a.Id).ToHashSet();
        foreach (var agent in owners)
        {
            if (busy.Contains(agent.Id))
            {
                if (rested.Remove(agent.Id)) stretch[agent.Id] = 0;
                stretch[agent.Id] = stretch.GetValueOrDefault(agent.Id) + elapsed;
                Jobs[agent.Id] = new Job(agent.Badge, agent.Title, (Jobs.GetValueOrDefault(agent.Id)?.Worked ?? 0) + elapsed);
            }
            else if (agent.State == AgentState.Idle) rested.Add(agent.Id);
        }

        foreach (var id in finished)
        {
            if (DoneToday == 0) Days++;
            DoneToday++;
            Done++;
            if (now.Hour < 5) NightDone++; else if (now.Hour < 8) EarlyDone++;
            Longest = Math.Max(Longest, (int)(stretch.GetValueOrDefault(id) / 60_000));
        }
        BestDay = Math.Max(BestDay, DoneToday);
        MostSessions = Math.Max(MostSessions, owners.Count(a => a.State == AgentState.Working));
        MostRobots = Math.Max(MostRobots, agents.Count - owners.Count);

        var present = owners.Select(a => a.Id).ToHashSet();
        foreach (var gone in stretch.Keys.Where(id => !present.Contains(id)).ToList()) stretch.Remove(gone);
        rested.IntersectWith(present);
        return Badge.All.Where(b => b.IsEarned(this) && !before.Contains(b)).ToList();
    }

    /// <summary>Sayfanın çizdiği hali; dakikadan küçük değişiklikler görünmez.</summary>
    public Board ToBoard() => new(
        DoneToday,
        (int)(Jobs.Values.Sum(j => j.Worked) / 60_000),
        Jobs.Values.GroupBy(j => j.Badge)
            .Select(same => new Board.Row(same.Key, same.MaxBy(j => j.Worked)!.Title, (int)(same.Sum(j => j.Worked) / 60_000)))
            .Where(r => r.Minutes > 0).OrderByDescending(r => r.Minutes).ThenBy(r => r.Badge, StringComparer.Ordinal).ToList(),
        Badge.All.Select(b => new Board.Goal(b.Id, b.Name, b.Text, Math.Min(b.Count(this), b.Goal), b.Goal)).ToList());
}

/// <summary>`records.js` bu alanları kullanır.</summary>
public sealed record Board(int Done, int Minutes, List<Board.Row> Jobs, List<Board.Goal> Badges)
{
    public sealed record Row(string Badge, string Title, int Minutes);
    public sealed record Goal(string Id, string Name, string Text, int Value, [property: System.Text.Json.Serialization.JsonPropertyName("goal")] int Target);
}

/// <summary>Raftaki sırasıyla rozetler. Mac sürümündeki Records.swift ile aynı olmalı; test ikisini karşılaştırır.</summary>
public sealed record Badge(string Id, string Name, string Text, int Goal, Func<Records, int> Count)
{
    public static readonly IReadOnlyList<Badge> All =
    [
        new("first", "İlk iş", "Bir iş bitti", 1, r => r.Done),
        new("ten", "Onluk", "10 iş bitti", 10, r => r.Done),
        new("hundred", "Yüzlük", "100 iş bitti", 100, r => r.Done),
        new("night", "Gece kuşu", "Gece 12 ile 5 arasında iş bitti", 1, r => r.NightDone),
        new("early", "Erkenci", "Sabah 5 ile 8 arasında iş bitti", 1, r => r.EarlyDone),
        new("crowd", "Orkestra şefi", "5 oturum aynı anda çalıştı", 5, r => r.MostSessions),
        new("robots", "Robot ordusu", "5 robot aynı anda çalıştı", 5, r => r.MostRobots),
        new("marathon", "Maraton", "Tek iş 60 dakika çalışarak bitti", 60, r => r.Longest),
        new("busyDay", "Bereketli gün", "Bir günde 10 iş bitti", 10, r => r.BestDay),
        new("regular", "Müdavim", "20 ayrı günde iş bitti", 20, r => r.Days),
    ];

    public bool IsEarned(Records records) => Count(records) >= Goal;
}
