namespace OfficeCore;

/// <summary>Pencerenin yapması gerekenler: sayfada çalışacak betikler ve gösterilecek bildirimler.</summary>
public sealed record Step(IReadOnlyList<string> Scripts, IReadOnlyList<Notice> Notices, IReadOnlyList<OfficeAgent> Agents, int Waiting);

/// <summary>Okuma, coin, pano ve bildirim kararları tek yerde; pencere yalnızca uygular. Birden çok iş parçacığından çağrılabilir.</summary>
public sealed class OfficeEngine
{
    private readonly Lock gate = new();
    private readonly OfficeReader reader;
    private readonly OfficeStore store;
    private readonly Action<string> log;
    private readonly Wallet wallet;
    private readonly Records records;
    private readonly NoticeRules notices = new();
    private readonly WaitingLine line = new();
    private string? design;
    private List<OfficeAgent> agents = [];
    private string lastUpdate = "", lastBoard = "";

    public OfficeEngine(OfficeReader reader, OfficeStore store, Action<string>? log = null)
    {
        this.reader = reader;
        this.store = store;
        this.log = log ?? (_ => { });
        var saved = store.Load();
        wallet = new Wallet(saved.Earned);
        records = saved.Records ?? new Records();
        design = saved.Design;
    }

    /// <summary>Sayfa açıldığında ya da yeniden yüklendiğinde: kayıtlı ofis, ardından her şey baştan gönderilir.</summary>
    public string Restore()
    {
        lock (gate)
        {
            lastUpdate = lastBoard = "";
            return $"office.restore({Json.Write(design ?? "")}, {wallet.Earned})";
        }
    }

    /// <summary>Saniyede bir çağrılır. `now` yerel saatle.</summary>
    public Step Tick(DateTimeOffset now)
    {
        lock (gate)
        {
            double ms = now.ToUnixTimeMilliseconds();
            var scripts = new List<string>();
            agents = reader.Snapshot(now);
            var winners = wallet.Tick(agents, ms);
            var fresh = notices.Tick(agents, ms);
            var finished = fresh.Where(n => n.Kind == NoticeKind.Done).Select(n => n.Agent.Id).ToList();
            var badges = records.Tick(agents, finished, now);
            if (winners.Count + finished.Count + badges.Count > 0) Persist();

            if (winners.Count > 0) scripts.Add($"office.earn({Json.Write(winners)}, {wallet.Earned})");
            var update = Json.Write(agents);
            if (update != lastUpdate) scripts.Add($"office.update({lastUpdate = update})");
            var board = Json.Write(records.ToBoard());
            if (board != lastBoard || badges.Count > 0) scripts.Add($"office.records({lastBoard = board}, {Json.Write(badges.Select(b => b.Id))})");
            return new Step(scripts, fresh, agents, agents.Count(a => a is { ParentId: null, State: AgentState.Waiting }));
        }
    }

    /// <summary>En uzun süredir bekleyen sohbetin kimliği; yoksa sayfada gösterilecek mesaj.</summary>
    public (string? OpenId, string? Message) Jump(DateTimeOffset now)
    {
        lock (gate)
        {
            if (line.Next(agents, now.ToUnixTimeMilliseconds()) is { OpenId: { } id }) return (id, null);
            var inTerminal = agents.Any(a => a is { ParentId: null, State: AgentState.Waiting });
            return (null, inTerminal ? "Bekleyen oturum terminalde açık, buradan açılamıyor." : "Şu an seni bekleyen yok.");
        }
    }

    public void SaveDesign(string text)
    {
        lock (gate) { design = text; Persist(); }
    }

    /// <summary>Uygulama kapanırken son dakikalar kaybolmasın.</summary>
    public void Save()
    {
        lock (gate) Persist();
    }

    private void Persist()
    {
        try { store.Save(new SavedOffice(wallet.Earned, design, records)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log("Ofis kaydedilemedi: " + e.Message); }
    }
}
