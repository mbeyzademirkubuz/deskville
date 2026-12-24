using System.Text.Json;

namespace OfficeCore.Tests;

public class RulesTests
{
    private static OfficeAgent Worker(string id, AgentState state = AgentState.Working, string? of = null, string badge = "", double since = 0, double? stuck = null, string? openId = null) =>
        new() { Id = id, ParentId = of, Badge = badge, State = state, Activity = Activity.Code, Since = since, StuckSince = stuck, OpenId = openId };

    private static DateTimeOffset Utc(int day, int hour, int minute = 0, int second = 0) => new(2026, 3, day, hour, minute, second, TimeSpan.Zero);

    [Fact]
    public void EveryWorkingAgentEarnsOneCoinPerMinuteAndSleepDoesNotCount()
    {
        var wallet = new Wallet(10);
        var winners = new List<string>();
        for (var s = 0; s <= 120; s++) winners.AddRange(wallet.Tick([Worker("a"), Worker("b"), Worker("c", AgentState.Idle), Worker("d", AgentState.Waiting)], s * 1000));
        Assert.Equal(14, wallet.Earned);
        Assert.Equal(["a", "a", "b", "b"], winners.Order());
        var asleep = new Wallet();
        asleep.Tick([Worker("a")], 0);
        asleep.Tick([Worker("a")], 8 * 3_600_000);
        Assert.Equal(0, asleep.Earned);
    }

    [Fact]
    public void NoticesSkipShortTurnsAndFlickers()
    {
        var rules = new NoticeRules();
        List<NoticeKind> Run(AgentState state, int from, int to) =>
            Enumerable.Range(from, to - from + 1).SelectMany(s => rules.Tick([Worker("a", state)], s * 1000.0)).Select(n => n.Kind).ToList();
        Assert.Empty(Run(AgentState.Idle, 0, 5));
        Assert.Empty(Run(AgentState.Working, 6, 20).Concat(Run(AgentState.Idle, 21, 40))); // kısa tur
        Assert.Empty(Run(AgentState.Working, 41, 120).Concat(Run(AgentState.Idle, 121, 123)).Concat(Run(AgentState.Working, 124, 130))); // hemen devam etti
        Assert.Empty(Run(AgentState.Waiting, 131, 132).Concat(Run(AgentState.Working, 133, 140))); // anlık bekleme
        Assert.Equal([NoticeKind.Waiting], Run(AgentState.Waiting, 141, 160));
        Assert.Empty(Run(AgentState.Working, 161, 200).Concat(Run(AgentState.Background, 201, 230))); // arka plan sürüyor
        Assert.Equal([NoticeKind.Done], Run(AgentState.Idle, 231, 260));
        var late = new NoticeRules();
        Assert.Empty(Enumerable.Range(0, 20).SelectMany(s => late.Tick([Worker("a", AgentState.Waiting)], s * 1000.0))); // açılışta zaten bekliyordu
    }

    [Fact]
    public void StuckIsAnnouncedOnceAndOnlyForTheOwner()
    {
        var rules = new NoticeRules();
        List<OfficeAgent> fine = [Worker("a"), Worker("a/r", of: "a")], bad = [Worker("a", stuck: 1), Worker("a/r", of: "a", stuck: 1)];
        Assert.Empty(rules.Tick(fine, 0));
        Assert.Equal(["a"], rules.Tick(bad, 1000).Select(n => n.Agent.Id));
        Assert.Empty(rules.Tick(bad, 2000));
        Assert.Empty(rules.Tick(fine, 3000));
        Assert.Equal(["a/r"], rules.Tick([Worker("a"), Worker("a/r", of: "a", stuck: 1)], 4000).Select(n => n.Agent.Id));
        Assert.Empty(new NoticeRules().Tick(bad, 0));
    }

    [Fact]
    public void SleepIsNotStuck()
    {
        var rules = new StuckRules();
        double? Look(double minute, double progress)
        {
            rules.Begin(minute * 60_000);
            var since = rules.StuckSince("a", progress * 60_000, minute * 60_000);
            rules.End();
            return since;
        }
        Assert.Null(Look(0, 0));
        Assert.Null(Look(600, 0)); // bilgisayar uyudu
        Assert.Equal(36_000_000, Look(616, 600));
        Assert.Null(Look(616.01, 616)); // yeniden ilerledi
    }

    [Fact]
    public void JumpingWalksThroughTheWaitingLine()
    {
        var line = new WaitingLine();
        List<OfficeAgent> agents = [Worker("yeni", AgentState.Waiting, since: 20, openId: "x"), Worker("eski", AgentState.Waiting, since: 10, openId: "x"),
            Worker("terminal", AgentState.Waiting, since: 1), Worker("calisan", openId: "x")];
        Assert.Equal("eski", line.Next(agents, 0)?.Id);
        Assert.Equal("yeni", line.Next(agents, 5_000)?.Id);
        Assert.Equal("eski", line.Next(agents, 10_000)?.Id); // başa döndü
        Assert.Equal("eski", line.Next(agents, 200_000)?.Id); // aradan zaman geçti
        Assert.Null(line.Next(agents[2..], 201_000));
    }

    [Fact]
    public void BoardAddsUpTodayAndStartsFreshTomorrow()
    {
        var records = new Records();
        // Aynı işin iki oturumu tek satır; robotu çalışan oturum da çalışıyor sayılır.
        for (var s = 0; s <= 120; s++)
            records.Tick([Worker("a", badge: "ABC-1"), Worker("b", AgentState.Background, badge: "ABC-1"), Worker("b/r", of: "b"), Worker("c", AgentState.Idle, badge: "ABC-2"),
                Worker("d", AgentState.Waiting, badge: "ABC-3")], [], Utc(1, 10).AddSeconds(s));
        var row = Assert.Single(records.ToBoard().Jobs);
        Assert.Equal(("ABC-1", 4, 4), (row.Badge, row.Minutes, records.ToBoard().Minutes));
        records.Tick([], ["a"], Utc(1, 11));
        Assert.Equal(1, records.ToBoard().Done);
        records.Tick([], [], Utc(2, 0, 1));
        Assert.Equal((0, 0, 1), (records.ToBoard().Done, records.ToBoard().Jobs.Count, records.Done));
    }

    [Fact]
    public void BadgesAreEarnedOnce()
    {
        var records = new Records();
        string Earn(int count, DateTimeOffset at, int sessions = 0) =>
            string.Join(' ', records.Tick(Enumerable.Range(0, sessions).Select(i => Worker("s" + i)).ToList(), Enumerable.Repeat("a", count).ToList(), at).Select(b => b.Id));
        Assert.Equal("first", Earn(1, Utc(1, 14)));
        Assert.Equal("night", Earn(1, Utc(1, 3)));
        Assert.Equal("early", Earn(1, Utc(1, 5)));
        Assert.Equal("ten busyDay", Earn(7, Utc(1, 14)));
        Assert.Equal("crowd", Earn(0, Utc(1, 15), sessions: 5));
        for (var day = 2; day <= 19; day++) Assert.Equal("", Earn(1, Utc(day, 14)));
        Assert.Equal("regular", Earn(1, Utc(20, 14)));
    }

    [Theory]
    [InlineData(null, 60)]
    [InlineData(1800, 29)]
    public void MarathonCountsOnlyUninterruptedWork(int? breakAt, int expected)
    {
        var records = new Records();
        for (var s = 0; s <= 3600; s++)
            records.Tick([Worker("a", breakAt is { } b && s >= b && s < b + 30 ? AgentState.Idle : AgentState.Working)], [], Utc(1, 9).AddSeconds(s));
        records.Tick([Worker("a", AgentState.Idle)], ["a"], Utc(1, 10, 0, 5));
        Assert.Equal(expected, records.Longest);
    }

    [Fact]
    public void OfficeSurvivesRestartAndBrokenFileIsKept()
    {
        var folder = Path.Combine(Path.GetTempPath(), "office-" + Guid.NewGuid());
        try
        {
            var store = new OfficeStore(folder);
            Assert.Equal(new SavedOffice(), store.Load());
            var records = new Records();
            for (var s = 0; s <= 90; s++) records.Tick([Worker("a", badge: "ABC-1")], s == 90 ? ["a"] : [], Utc(1, 10).AddSeconds(s));
            store.Save(new SavedOffice(7, "{\"a\":\"ş\"}", records));
            var back = store.Load();
            Assert.Equal((7, "{\"a\":\"ş\"}"), (back.Earned, back.Design));
            Assert.Equal(Json.Write(records), Json.Write(back.Records));
            File.WriteAllText(Path.Combine(folder, "ofis.json"), """{"earned":5,"records":{"done":4,"jobs":"bozuk"}}""");
            Assert.Equal((5, 4), (store.Load().Earned, store.Load().Records!.Done));
            File.WriteAllText(Path.Combine(folder, "ofis.json"), "bozuk");
            Assert.Equal(new SavedOffice(), store.Load());
            Assert.StartsWith("ofis-okunamadi-", Path.GetFileName(Assert.Single(Directory.GetFiles(folder))));
        }
        finally { Directory.Delete(folder, true); }
    }

    /// <summary>Sayfaya giden betikler: ilk turda her şey, değişiklik yoksa hiçbir şey, sayfa yenilenince yeniden.</summary>
    [Fact]
    public void EngineSendsOnlyChangesAndKeepsTheOffice()
    {
        using var home = new FakeHome();
        var folder = Path.Combine(home.Root, "ofis");
        OfficeEngine Engine() => new(new OfficeReader(home.Root, new SessionRegistry(home.Root, (_, _) => true)), new OfficeStore(folder));
        home.Session("busy", new { name = "Kaçış ' </script> denemesi" });
        home.Call("q", "AskUserQuestion");
        var engine = Engine();
        Assert.Equal("office.restore(\"\", 0)", engine.Restore());
        var now = DateTimeOffset.Now;
        var first = engine.Tick(now);
        Assert.Equal(["office.update", "office.records"], first.Scripts.Select(s => s.Split('(')[0]));
        Assert.Equal(1, first.Waiting);
        Assert.DoesNotContain("</script>", first.Scripts[0]);
        var agent = JsonDocument.Parse(first.Scripts[0]["office.update(".Length..^1]).RootElement[0];
        Assert.Equal(("waiting", "think", "Kaçış ' </script> denemesi"), (agent.Text("state"), agent.Text("activity"), agent.Text("title")));
        Assert.Empty(engine.Tick(now.AddSeconds(1)).Scripts);
        Assert.Equal((FakeHome.HostId, null), engine.Jump(now.AddSeconds(1)));

        home.Result("q");
        engine.SaveDesign("{\"v\":2}");
        var coins = 0;
        for (var s = 2; s <= 70; s++) coins += engine.Tick(now.AddSeconds(s)).Scripts.Count(x => x.StartsWith("office.earn([", StringComparison.Ordinal));
        Assert.Equal(1, coins);
        Assert.Equal((null, "Şu an seni bekleyen yok."), engine.Jump(now.AddSeconds(71)));
        Assert.Equal("office.restore(\"{\\u0022v\\u0022:2}\", 1)", Engine().Restore());
        engine.Restore();
        Assert.Equal(2, engine.Tick(now.AddSeconds(71)).Scripts.Count);
    }
}
