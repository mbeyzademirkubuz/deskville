namespace OfficeCore.Tests;

/// <summary>Mac'teki `OfficeCoreTests.swift` içindeki ekip testlerinin aynısı.</summary>
public class CrewTests
{
    private const double Width = 1500;
    private readonly Crew crew;
    private uint luck = 1;
    private double now;
    private List<Crew.Figure> figures = [];

    /// Şans, tohumu belli bir dizidir; her çalıştırmada aynı.
    public CrewTests() => crew = new((from, to) =>
    {
        unchecked { luck = luck * 1_664_525 + 1_013_904_223; }
        return from + luck / 4_294_967_296.0 * (to - from);
    });

    private static OfficeAgent Worker(string id, AgentState state = AgentState.Working, string? of = null, string badge = "", double since = 0, double? stuck = null, string? openId = null) =>
        new() { Id = id, ParentId = of, Badge = badge, State = state, Activity = Activity.Code, Since = since, StuckSince = stuck, OpenId = openId };

    /// <summary>Her adımdaki görüntü; saniyede 20 adım.</summary>
    private List<List<Crew.Figure>> Run(double seconds, List<OfficeAgent> agents, string? hovered = null)
    {
        crew.Look(agents, now);
        var film = new List<List<Crew.Figure>>();
        for (var i = 0; i < (int)(seconds * 20); i++)
        {
            now += 50;
            film.Add(figures = crew.Step(now, Width, hovered));
        }
        return film;
    }

    private Crew.Figure? this[string id] => figures.Find(f => f.Who.Id == id);

    private static List<string> Said(IEnumerable<List<Crew.Figure>> film)
    {
        var said = new List<string>();
        foreach (var text in film.SelectMany(f => f).Where(f => f.Says != null).Select(f => f.Says!.Title)) if (said.LastOrDefault() != text) said.Add(text);
        return said;
    }

    [Fact]
    public void EveryActiveAgentStaysOnScreenAndChats()
    {
        List<OfficeAgent> team = [Worker("a", badge: "ABC-1"), Worker("b", badge: "ABC-2"), Worker("c", AgentState.Background, badge: "ABC-3"), Worker("d", AgentState.Idle), Worker("e", AgentState.Idle)];
        Run(25, team);
        Assert.Equal(["a", "b", "c"], figures.Select(f => f.Who.Id)); // boştakiler gelmez
        var film = Run(1500, team);
        Assert.All(film, f => Assert.True(f.Count == 3 && f.All(p => p.X is >= 0 and <= Width))); // kimse çıkıp gitmez
        Assert.All(film, f => Assert.True(f.Count(p => p.Says != null) <= 1)); // balonlar üst üste binmesin diye tek kişi konuşur
        Assert.Equal(3, film.SelectMany(f => f).Where(p => p.Says != null).Select(p => p.Who.Id).Distinct().Count());
        Assert.True(Said(film).Distinct().Count() > 40);
        Assert.Superset(new HashSet<Crew.Pose> { Crew.Pose.Talk, Crew.Pose.Listen, Crew.Pose.Laugh, Crew.Pose.Work, Crew.Pose.Coffee, Crew.Pose.Walk }, film.SelectMany(f => f).Select(p => p.Pose).ToHashSet());
        // Konuşan ile dinleyen birbirine döner.
        var pairs = film.Where(f => f.Any(p => p.Pose == Crew.Pose.Talk) && f.Count(p => p.Pose == Crew.Pose.Listen) == 1)
            .Select(f => (Speaker: f.First(p => p.Pose == Crew.Pose.Talk), Listener: f.First(p => p.Pose == Crew.Pose.Listen))).ToList();
        Assert.NotEmpty(pairs);
        Assert.All(pairs, p => Assert.Equal(p.Speaker.X > p.Listener.X, p.Listener.FacesRight));
    }

    /// <summary>Kimse beklemiyorken iki sohbet arası yarım dakikadır; bütün konular bitmeden hiçbiri yinelenmez.</summary>
    [Fact]
    public void ChatsAreHalfAMinuteApartAndDoNotRepeat()
    {
        List<OfficeAgent> team = [Worker("a", badge: "ABC-1"), Worker("b", badge: "ABC-2")];
        Run(60, team);
        var film = Run(7200, team);
        var quiet = new List<double> { 0 };
        foreach (var figures in film)
        {
            if (figures.All(f => f.Says == null)) quiet[^1] += 0.05;
            else if (quiet[^1] > 0) quiet.Add(0);
        }
        Assert.True(quiet.Count > 150);
        Assert.All(quiet[1..^1], q => Assert.InRange(q, 24, 40));
        var openers = Chatter.Jokes.Select(j => j[0]).ToHashSet();
        var told = Said(film).Where(openers.Contains).ToList();
        Assert.True(told.Count > 80);
        Assert.Equal(told.Count, told.Distinct().Count());
        Assert.Equal(Chatter.Jokes.Length, openers.Count); // ilk satırlar ayrı olmalı
    }

    /// <summary>Asıl söz: kimse ekranın ortasında yok olmaz, bir yerden bir yere sıçramaz.</summary>
    [Fact]
    public void NobodyVanishesOrJumpsWhileTheOfficeChanges()
    {
        var before = new Dictionary<string, double>();
        AgentState[] states = [AgentState.Working, AgentState.Working, AgentState.Waiting, AgentState.Background, AgentState.Idle, AgentState.Idle];
        var most = 0;
        static bool Outside(double x) => x is < 0 or > Width;
        for (var round = 0; round < 1500; round++)
        {
            var team = Enumerable.Range(0, 6).Where(_ => Random.Shared.Next(5) > 0).Select(i => Worker($"s{i}", states[Random.Shared.Next(6)], stuck: Random.Shared.Next(9) == 0 ? 1 : null, openId: "x")).ToList();
            if (team.Count > 0) team.AddRange(Enumerable.Range(0, Random.Shared.Next(4)).Select(i => Worker($"r{i}", of: team[0].Id)).ToList());
            foreach (var step in Run(0.05 + Random.Shared.NextDouble() * 6, team))
            {
                var after = step.ToDictionary(f => f.Who.Id, f => f.X);
                foreach (var (id, x) in before) Assert.True(after.TryGetValue(id, out var next) ? Math.Abs(next - x) <= 6 : Outside(x), $"{id} ekranın ortasında kayboldu ya da sıçradı: {x}");
                foreach (var (id, x) in after) Assert.True(before.ContainsKey(id) || Outside(x), $"{id} ekranın ortasında belirdi: {x}");
                Assert.True(step.Count(f => f.Says != null) <= 1);
                (before, most) = (after, Math.Max(most, step.Count));
            }
            if (before.Count > 0 && Random.Shared.Next(2) == 0) crew.Open(before.Keys.ElementAt(Random.Shared.Next(before.Count)), now);
        }
        Assert.True(most >= 6);
        Run(60, []);
        Assert.Empty(figures); // herkes çıktı, ekran dışında unutulan yok
    }

    [Fact]
    public void WaitingAgentCallsUntilItsChatIsOpened()
    {
        List<OfficeAgent> team = [Worker("a", AgentState.Waiting, badge: "ABC-1", openId: "x"), Worker("b", badge: "ABC-2")];
        var arrival = Run(12, team);
        Assert.Equal(("Yardımın lazım!", "waiting"), (Said(arrival)[0], this["a"]!.Who.Tone));
        var life = Run(300, team);
        Assert.Superset(Chatter.Calls.ToHashSet(), Said(life).ToHashSet());
        Assert.Contains(Said(life), t => t.Contains("ABC-1")); // arkadaşı da seslenir
        crew.Open("a", now);
        var calm = Said(Run(200, team));
        Assert.Contains("Geldi sonunda!", calm);
        Assert.Empty(calm.Intersect(Chatter.Calls));
        Assert.Equal("calm", this["a"]!.Who.Tone);
        Assert.NotEmpty(Said([.. Run(110, team), .. Run(30, team)]).Intersect(Chatter.Calls)); // hâlâ cevapsızsa yeniden seslenir
        Assert.Contains("Cevap geldi, devam!", Said(Run(10, [Worker("a", badge: "ABC-1"), team[1]])));
    }

    [Fact]
    public void FinishedAgentCelebratesSaysGoodbyeAndWalksOut()
    {
        List<OfficeAgent> team = [Worker("a"), Worker("b"), Worker("c")], done = [Worker("a", AgentState.Idle), team[1], team[2]];
        Run(20, team);
        var party = Run(9, done);
        Assert.Contains("Bitti!", Said(party));
        Assert.Contains(party, f => f.Count(p => p.Pose == Crew.Pose.Cheer) == 3); // hep birlikte kutlarlar
        Run(5, team);
        var back = Run(60, team);
        Assert.DoesNotContain("Ben kaçtım!", Said(back)); // yeniden işe başlayan gitmez
        Assert.Equal(3, figures.Count);
        for (var i = 0; i < 60; i++) Run(1, done);
        Assert.Equal(["b", "c"], figures.Select(f => f.Who.Id));
        var leaving = Said(Run(20, [team[1]])); // oturumu kapanan kutlama yapmadan vedalaşır
        Assert.Contains("Ben kaçtım!", leaving);
        Assert.DoesNotContain("Bitti!", leaving);
        Assert.Equal(["b"], figures.Select(f => f.Who.Id));
    }

    [Fact]
    public void HoveringIntroducesAndCarryingMovesTheWholeCrew()
    {
        List<OfficeAgent> team = [Worker("a", badge: "ABC-1"), Worker("b", badge: "ABC-2"), Worker("c", badge: "ABC-3")];
        Run(20, team);
        var x = this["a"]!.X;
        Run(5, team, hovered: "a");
        Assert.Equal((x, "ABC-1"), (this["a"]!.X, this["a"]!.Says?.Title));
        Assert.True(this["b"] is { Says: null, FacesRight: false }); // susup ona bakarlar
        crew.Grab("a");
        crew.Carry("a", 400);
        Run(3, team, hovered: "a");
        Assert.Equal(400, this["a"]!.X);
        Assert.Contains(this["a"]!.Says!.Title, Chatter.Screams);
        crew.Drop("a", 300, Width, elsewhere: false, now);
        Run(0.5, team);
        Assert.Equal((300, Crew.Pose.Stand), (this["a"]!.X, this["a"]!.Pose));
        Assert.Contains("Burası güzelmiş, toplanın!", Said(Run(20, team)));
        Assert.All(Run(1200, team), f => Assert.All(f, p => Assert.True(p.X < 600))); // kullanıcının seçtiği yerde kalırlar
        crew.Vanish();
        Run(0.05, team);
        Assert.All(figures, f => Assert.True(f.X < 0)); // yeniden yakın kenardan girerler
    }

    [Fact]
    public void CrowdFitsAndRobotsStandNextToTheirOwner()
    {
        List<OfficeAgent> team = [Worker("a"), Worker("b"), Worker("c")];
        Run(20, team);
        Run(20, [.. team, Worker("r1", of: "a"), Worker("r2", of: "a")]);
        Assert.Equal(["a", "r1", "r2", "b", "c"], figures.Select(f => f.Who.Id));
        List<OfficeAgent> crowd = [.. Enumerable.Range(0, 20).Select(i => Worker($"s{i}", i == 19 ? AgentState.Waiting : AgentState.Working, since: i)), Worker("r", of: "s3")];
        Run(0.05, crowd);
        Run(60, crowd);
        Assert.Equal(Crew.Most, figures.Count);
        Assert.NotNull(this["s19"]); // sığmazsa bekleyen öne geçer, robot dışarıda kalır
        Assert.Null(this["r"]);
        Assert.All(figures, f => Assert.InRange(f.X, 0, Width));
    }
}
