using System.Text.Json;
using System.Text.RegularExpressions;

namespace OfficeCore.Tests;

public class ReadingTests
{
    private static JsonElement Input(object value) => JsonSerializer.SerializeToElement(value);

    [Theory]
    [InlineData("npm run test -- --watch=false", Activity.Test)]
    [InlineData("cd api && dotnet test", Activity.Test)]
    [InlineData("python3 -m pytest -q", Activity.Test)]
    [InlineData("npm run build", Activity.Build)]
    [InlineData("git push origin develop", Activity.Terminal)]
    [InlineData("cat > a.txt <<'E'\nx\nE", Activity.Code)]
    [InlineData("cat a.txt | head", Activity.Read)]
    [InlineData("grep -rn foo src", Activity.Read)]
    [InlineData("curl localhost:3000", Activity.Terminal)]
    [InlineData("Get-Content a.txt | Select-Object -First 5", Activity.Read)]
    [InlineData("\"x\" | Set-Content a.txt", Activity.Code)]
    public void ShellCommands(string command, Activity expected)
    {
        Assert.Equal(expected, ActivityClassifier.Classify("Bash", Input(new { command })).Activity);
        Assert.Equal(expected, ActivityClassifier.Classify("PowerShell", Input(new { command })).Activity);
    }

    [Theory]
    [InlineData("Edit", Activity.Code)]
    [InlineData("Read", Activity.Read)]
    [InlineData("Agent", Activity.Delegate)]
    [InlineData("WebSearch", Activity.Web)]
    [InlineData("mcp__Claude_Browser__computer", Activity.Browser)]
    [InlineData("mcp__abc__call_jira_tool", Activity.Board)]
    [InlineData("mcp__abc__marketSnapshot", Activity.Chart)]
    [InlineData("mcp__abc__get_stock_price", Activity.Chart)]
    [InlineData("mcp__abc__marketing_mail", Activity.Generic)]
    [InlineData("mcp__abc__bilinmeyen", Activity.Generic)]
    [InlineData("YeniArac", Activity.Generic)]
    public void Tools(string tool, Activity expected) => Assert.Equal(expected, ActivityClassifier.Classify(tool, default).Activity);

    [Fact]
    public void RunningToolIsShownOnTheDesk_WindowsPathsIncluded()
    {
        using var home = new FakeHome();
        home.Session("busy", cwd: @"C:\Users\biri\demo");
        home.Call("a", "Edit", new { file_path = @"C:\Users\biri\demo\App.cs" });
        var agent = home.First();
        Assert.Equal((AgentState.Working, Activity.Code, "App.cs"), (agent.State, agent.Activity, agent.Detail));
        Assert.Equal(("ABC-12", "demo", FakeHome.HostId), (agent.Badge, agent.Folder, agent.OpenId));
    }

    [Fact]
    public void OpenQuestionMeansWaitingUntilAnswered()
    {
        using var home = new FakeHome();
        home.Session("busy");
        home.Call("q", "AskUserQuestion");
        Assert.Equal(AgentState.Waiting, home.First().State);
        home.Result("q");
        Assert.Equal(AgentState.Working, home.First().State);
        home.Session("waiting");
        Assert.Equal(AgentState.Waiting, home.First().State);
    }

    [Fact]
    public void BackgroundCommandEndsWithNotificationStopOrRestart()
    {
        using var home = new FakeHome();
        home.Session("idle");
        home.Call("b", "Bash", new { command = "sleep 60" });
        home.Result("b", new { backgroundTaskId = "t1" });
        Assert.Equal(AgentState.Background, home.First().State);
        home.Session("idle", new { startedAt = 4_000_000_000_000 });
        Assert.Equal(AgentState.Idle, home.First().State);
        home.Session("idle");
        home.Notification("t1");
        Assert.Equal(AgentState.Idle, home.First().State);
        home.Result("b", new { backgroundTaskId = "t2" });
        Assert.Equal(AgentState.Background, home.First().State);
        home.Call("s", "TaskStop", new { task_id = "t2" });
        Assert.Equal(AgentState.Idle, home.First().State);
    }

    [Fact]
    public void BlockingQuestionAtTheEndOfATurnKeepsWaiting()
    {
        using var home = new FakeHome();
        home.Session("idle");
        home.Call("w", "mcp__ccd_turn__wrap_up", new { recap = "x", ask = "Hangisi?" });
        Assert.Equal(AgentState.Idle, home.First().State);
        home.Call("w2", "mcp__ccd_turn__wrap_up", new { recap = "x", ask = "Hangisi?", blocked = true });
        home.Result("w2");
        Assert.Equal((AgentState.Waiting, "Hangisi?"), (home.First().State, home.First().Detail));
        home.Append(new { type = "user", message = new { content = "ilki" } });
        Assert.Equal(AgentState.Idle, home.First().State);
    }

    [Fact]
    public void HalfWrittenSessionFileDoesNotEmptyTheDesk()
    {
        using var home = new FakeHome();
        home.Session("busy");
        Assert.Single(home.Look());
        File.WriteAllText(home.SessionFile, "{\"pid\": 42, \"sess");
        for (var i = 0; i < 3; i++) Assert.Single(home.Look());
        Assert.Empty(home.Look());
        home.Session("busy");
        Assert.Single(home.Look());
        File.Delete(home.SessionFile);
        Assert.Empty(home.Look());
    }

    [Fact]
    public void ReadingDoesNotLockClaudeOut()
    {
        using var home = new FakeHome();
        using var reading = Files.OpenShared(home.Transcript);
        using var writing = new FileStream(home.Transcript, FileMode.Append, FileAccess.Write, FileShare.Read | FileShare.Write);
        writing.WriteByte(10);
        File.Delete(home.Transcript);
    }

    [Fact]
    public void OnlyTheEndOfAHugeTranscriptMatters_OldBackgroundWorkIsStillFound()
    {
        using var home = new FakeHome();
        home.Session("busy");
        home.Filler(30);
        home.Call("t", "Bash", new { command = "swift test" });
        Assert.Equal(Activity.Test, home.First().Activity);

        using var other = new FakeHome();
        other.Session("idle", new { statusUpdatedAt = 900_000 });
        other.Call("b", "Bash", new { command = "sleep 600" });
        other.Result("b", new { backgroundTaskId = "t1" });
        other.Filler(10);
        other.Call("r", "Read");
        other.Result("r");
        Assert.Equal(AgentState.Background, other.First().State);
    }

    [Fact]
    public void RequestCopiesAndHalfLinesAreIgnored()
    {
        using var home = new FakeHome();
        home.Session("busy");
        const string message = "\"message\":{\"content\":[{\"type\":\"tool_use\",\"id\":\"q\",\"name\":\"AskUserQuestion\",\"input\":{}}]}}";
        home.AppendRaw("{\"type\":\"api-request-blob\"," + message + "\n");
        Assert.Equal(AgentState.Working, home.First().State);
        var row = "{\"type\":\"assistant\"," + message;
        home.AppendRaw(row[..40]);
        Assert.Equal(AgentState.Working, home.First().State);
        home.AppendRaw(row[40..] + "\n");
        Assert.Equal(AgentState.Waiting, home.First().State);
    }

    [Fact]
    public void PlanStepsAdvance()
    {
        using var home = new FakeHome();
        home.Session("busy");
        home.Call("p", "mcp__ccd_turn__update_plan", new { items = new[] { new { content = "bir", status = "in_progress" }, new { content = "iki", status = "pending" }, new { content = "üç", status = "pending" } } });
        Assert.Equal("bir", home.First().Step);
        home.Call("p2", "mcp__ccd_turn__update_plan", new { advance = true });
        Assert.Equal("iki", home.First().Step);
        home.Call("p3", "mcp__ccd_turn__update_plan", new { done = new[] { 2 }, start = 3 });
        Assert.Equal("üç", home.First().Step);
    }

    [Fact]
    public void HelperLifetimeFollowsItsOwner()
    {
        using var home = new FakeHome();
        home.Session("idle");
        var log = Path.Combine(home.Helpers, "agent-x.jsonl");
        var meta = Path.Combine(home.Helpers, "agent-x.meta.json");
        File.WriteAllText(log, "");
        File.WriteAllText(meta, """{"agentType":"demo:reviewer","description":"inceleme"}""");
        var agents = home.Look();
        Assert.Equal(2, agents.Count);
        Assert.Equal(AgentState.Background, agents[0].State);
        Assert.Equal(("reviewer", agents[0].Id, FakeHome.HostId), (agents[1].Role, agents[1].ParentId, agents[1].OpenId));

        File.SetLastWriteTimeUtc(log, DateTime.UtcNow.AddMinutes(-20));
        Assert.Single(home.Look()); // sahibi tanımıyor, uzun süredir sessiz
        home.Call("a", "Agent");
        home.Result("a", new { agentId = "x", isAsync = true });
        Assert.Equal(2, home.Look().Count); // sahibi çalıştığını biliyor
        home.Session("idle", new { startedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
        Assert.Single(home.Look()); // süreç yeniden başladı
        home.Session("idle");
        home.Notification("x", DateTimeOffset.UtcNow);
        Assert.Single(home.Look()); // bitti bildirimi geldi

        File.SetLastWriteTimeUtc(log, DateTime.UtcNow.AddMinutes(1));
        Assert.Equal(2, home.Look().Count); // yeniden çalıştırıldı
        File.WriteAllText(meta, """{"agentType":"demo:reviewer","finished":true}""");
        Assert.Single(home.Look());
    }

    [Fact]
    public void SilentWorkIsStuckAfterFifteenMinutes()
    {
        using var home = new FakeHome();
        home.Session("busy");
        home.Call("a", "Bash", new { command = "npm test" });
        double? Stuck(double minutes) => home.First(FakeHome.CallAt.AddMinutes(minutes)).StuckSince;
        Assert.Null(Stuck(14.9));
        for (var minute = 14.9; minute < 15.1; minute += 1.0 / 60) Stuck(minute);
        Assert.Equal(FakeHome.CallAt.ToUnixTimeMilliseconds(), Stuck(15.2));
        home.Call("q", "AskUserQuestion");
        var waiting = home.First(FakeHome.CallAt.AddHours(2));
        Assert.Equal((AgentState.Waiting, null), (waiting.State, waiting.StuckSince));
    }

    [Fact]
    public void ProcessIsMatchedByItsStart()
    {
        using var me = System.Diagnostics.Process.GetCurrentProcess();
        var start = me.StartTime.ToUniversalTime();
        IReadOnlyList<DateTime> Times(object raw) => SessionRegistry.StartTimes(Input(raw));
        // Claude Code'un Windows'ta yazabildiği iki ölçek ve Mac'teki metin.
        var fileTime = Times(new { procStartFt = start.ToFileTimeUtc().ToString() });
        var ticks = Times(new { procStartFt = start.Ticks.ToString() });
        var localTicks = Times(new { procStartFt = me.StartTime.Ticks.ToString() });
        var text = Times(new { procStart = start.ToString("ddd MMM d HH:mm:ss yyyy", System.Globalization.CultureInfo.InvariantCulture) });
        foreach (var times in new[] { fileTime, ticks, localTicks, text, [] }) Assert.True(SessionRegistry.ProcessMatches(me.Id, times));
        Assert.Single(fileTime);
        Assert.False(SessionRegistry.ProcessMatches(me.Id, [start.AddDays(-1)]));
        Assert.False(SessionRegistry.ProcessMatches(int.MaxValue, []));
        foreach (var odd in new object[] { new { }, new { procStartFt = "x" }, new { procStartFt = "-5" }, new { procStartFt = "9223372036854775807" }, new { procStart = "dün" } })
            Assert.Empty(Times(odd));
    }

    [Fact]
    public void DeadProcessesLeaveAndOnlyWellFormedIdsOpen()
    {
        using var home = new FakeHome { Alive = false };
        home.Session("busy");
        Assert.Empty(home.Look());
        Assert.True(OfficeReader.IsOpenable(FakeHome.HostId));
        Assert.False(OfficeReader.IsOpenable("local_x&open=1"));
        Assert.False(OfficeReader.IsOpenable(FakeHome.HostId + "\n"));
        Assert.Equal("ABC-581", OfficeReader.BadgeOf("ABC-581 uzun bir başlık"));
        Assert.Equal("Docker build", OfficeReader.BadgeOf("Docker build output analysis"));
    }

    [Fact]
    public void ReportTellsWhatIsWrongWithoutContent()
    {
        using var home = new FakeHome();
        home.Session("busy", new { procStartFt = "134000000000000000", pid = int.MaxValue });
        var report = Diagnostics.Report(home.Root, DateTimeOffset.Now);
        Assert.Contains("procStartFt", report);
        Assert.Contains("GÖRÜNMEZ", report);
        Assert.DoesNotContain("deneme", report);
        Assert.DoesNotContain("demo", report);
        Assert.Contains("YOK", Diagnostics.Report(Path.Combine(home.Root, "olmayan"), DateTimeOffset.Now));
    }

    /// <summary>Kurallar iki dilde yazılı; biri değişip öbürü unutulursa burada görünür.</summary>
    [Fact]
    public void RulesMatchTheMacVersion()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "Package.swift"))) root = root.Parent;
        Assert.NotNull(root);
        string Read(params string[] path) => File.ReadAllText(Path.Combine([root.FullName, .. path]));
        string[] Texts(string code) => Regex.Matches(code, "\"([^\"\\\\\n]+)\"").Select(m => m.Groups[1].Value).ToArray();

        // Söylenen sözler; anahtar ve tür adları sayılmaz.
        string[] Spoken(string code) => [.. Texts(code).Where(t => t.Any(char.IsLetter) && (t.Contains(' ') || t.EndsWith('.') || t.EndsWith('!') || t.EndsWith('?')))];

        var swift = Read("Sources", "OfficeCore", "ActivityClassifier.swift");
        var sharp = Read("windows", "OfficeCore", "ActivityClassifier.cs");
        var swiftRules = Regex.Matches(swift, "\\(#\"(.+)\"#, \\.(\\w+), \"(.+)\"\\)").Select(m => (m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value)).ToList();
        var sharpRules = Regex.Matches(sharp, "Rule\\(@\"(.+)\"\\), Activity\\.(\\w+), \"(.+)\"\\)")
            .Select(m => (m.Groups[1].Value.Replace("\"\"", "\""), m.Groups[2].Value.ToLowerInvariant(), m.Groups[3].Value)).ToList();
        Assert.Equal(7, swiftRules.Count);
        Assert.Equal(swiftRules, sharpRules.Take(7));

        var missing = Texts(swift).Where(t => !t.StartsWith('#') && !t.Contains('\\')).Except(Texts(sharp)).ToList();
        Assert.Empty(missing);
        // Ekrandaki ekibin sözleri ve sıraları.
        foreach (var name in new[] { "Chatter", "Crew" })
        {
            string[] mac = Spoken(Read("Sources", "OfficeCore", name + ".swift")), windows = Spoken(Read("windows", "OfficeCore", name + ".cs"));
            Assert.NotEmpty(mac);
            Assert.Equal(mac.Order(), windows.Order());
        }
        Assert.Empty(Spoken(Read("Sources", "OfficeCore", "SourceFolder.swift")).Except(Texts(Read("windows", "OfficeCore", "SourceFolder.cs"))));
        var badges = Texts(Read("Sources", "OfficeCore", "Records.swift"));
        foreach (var badge in Badge.All) Assert.Subset(badges.ToHashSet(), new HashSet<string> { badge.Name, badge.Text });
    }
}
