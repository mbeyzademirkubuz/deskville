namespace OfficeCore.Tests;

/// <summary>Mac'teki `OfficeCoreTests.swift` içindeki gezme testlerinin aynısı.</summary>
public class StrollTests
{
    private const double Width = 1500;
    private readonly Stroll stroll = new((from, to) => (from + to) / 2);
    private double now;
    private Stroll.Scene? scene;

    private static OfficeAgent Worker(string id, AgentState state = AgentState.Working, string badge = "", double since = 0, double? stuck = null, string? openId = null) =>
        new() { Id = id, Badge = badge, State = state, Activity = Activity.Code, Since = since, StuckSince = stuck, OpenId = openId };

    /// <summary>Geçen sahneleri, art arda aynı olanları tek sayarak döner.</summary>
    private List<Stroll.Scene?> Run(double seconds, List<OfficeAgent> agents, bool hovered = false)
    {
        var seen = new List<Stroll.Scene?>();
        stroll.Look(agents, now);
        for (var i = 0; i < (int)(seconds * 20); i++)
        {
            now += 50;
            scene = stroll.Step(now, Width, hovered);
            if (seen.Count == 0 || seen[^1] != scene) seen.Add(scene);
        }
        return seen;
    }

    [Fact]
    public void WaitingAgentWalksInFromTheRightAndAsksForHelp()
    {
        var agent = Worker("a", AgentState.Waiting, "ABC-1", openId: "x");
        Assert.True(Run(0.05, [agent])[0] is { Pose: Stroll.Pose.Walk, FacesRight: false, X: > Width });
        var arrival = Run(6, [agent]).Select(s => s!.X).ToList();
        Assert.Equal(arrival.OrderDescending(), arrival); // sola doğru gelir
        Assert.True(scene is { Pose: Stroll.Pose.Wave, X: >= 900 and <= 1240, Says.Title: "Yardımın lazım!" });
        Assert.Contains("ABC-1", scene.Says!.Detail);
        // Sonra kendi kendine takılır, arada yeniden el sallar ve hiç ekrandan çıkmaz.
        var life = Run(600, [agent]).OfType<Stroll.Scene>().ToList();
        var poses = life.Select(s => s.Pose).ToHashSet();
        Assert.True(poses.Contains(Stroll.Pose.Walk) && poses.Contains(Stroll.Pose.Wave) && poses.Overlaps([Stroll.Pose.Coffee, Stroll.Pose.Play]));
        Assert.All(life, s => Assert.InRange(s.X, 0, Width));
        Assert.Equal(2, life.Select(s => s.FacesRight).Distinct().Count());
        Assert.Equal(4, life.Where(s => s.Says != null).Select(s => s.Says!.Title).Distinct().Count());
    }

    [Fact]
    public void AnsweredOrOpenedVisitorMakesRoomForTheNext()
    {
        OfficeAgent one = Worker("a", AgentState.Waiting, since: 1, openId: "x"), two = Worker("b", AgentState.Waiting, since: 2, openId: "x");
        Run(8, [two, one]);
        Assert.Equal("a", scene?.Visitor.Id); // en uzun bekleyen
        stroll.Open(now);
        Assert.Contains(null, Run(12, [two, one]));
        Assert.Equal("b", scene?.Visitor.Id);
        stroll.Open(now);
        Run(12, [two, one]);
        Assert.Null(scene); // ikisine de bakıldı, başka kimse yok
        Run(330, [two, one]);
        Run(8, [two, one]);
        Assert.Equal("a", scene?.Visitor.Id); // hâlâ cevapsızsa yeniden gelir
    }

    [Fact]
    public void VisitorReactsWhereItStands()
    {
        Run(20, [Worker("a", since: 5), Worker("b", since: 1)]);
        Assert.True(scene is { Visitor.Id: "a", Pose: Stroll.Pose.Work });
        Run(5, [Worker("a", since: 5), Worker("c", since: 9)]);
        Assert.Equal("a", scene.Visitor.Id); // yenisi başladı diye yerini bırakmaz
        var x = scene.X;
        Run(0.2, [Worker("a", AgentState.Waiting)]);
        Assert.Equal((Stroll.Pose.Wave, x), (scene.Pose, scene.X)); // olduğu yerde el sallar
        Run(0.2, [Worker("a", stuck: 1)]);
        Assert.Equal(Stroll.Pose.Stuck, scene.Pose);
        Assert.Null(Run(12, [])[^1]); // oturum kapandı, çıkıp gitti
    }

    [Fact]
    public void HoveringStopsTheWalkAndCarryingMovesIt()
    {
        var agent = Worker("a", AgentState.Waiting, "ABC-1");
        Run(1, [agent]);
        var x = scene!.X;
        Run(3, [agent], hovered: true);
        Assert.Equal((x, Stroll.Pose.Wave, "ABC-1"), (scene.X, scene.Pose, scene.Says?.Title));
        stroll.Grab();
        Run(5, [agent], hovered: true);
        Assert.Equal((x, Stroll.Pose.Walk), (scene.X, scene.Pose)); // elde çırpınır, kendi yürümez
        stroll.Drop(300, now);
        Run(0.5, [agent]);
        Assert.Equal((300, Stroll.Pose.Stand), (scene.X, scene.Pose));
        stroll.Vanish();
        Run(0.1, [agent]);
        Assert.True(scene.X > Width); // yeniden sağdan girer
    }
}
