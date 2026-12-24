using System.Text.Json;
using System.Text.RegularExpressions;

namespace OfficeCore;

public enum Activity { Code, Test, Build, Terminal, Read, Browser, Board, Web, Chart, Design, Delegate, Think, Generic }

public sealed record ActivityInfo(Activity Activity, string Bubble, string? Detail = null);

/// <summary>Araç → ofisteki iş. Mac sürümündeki ActivityClassifier.swift ile aynı kurallar.</summary>
public static class ActivityClassifier
{
    /// Ofiste iş sayılmayan, uygulamanın kendi defter tutma araçları.
    private static readonly string[] IgnoredPrefixes = ["mcp__ccd_turn__", "mcp__ccd_session__", "mcp__ccd_view__", "mcp__ccd_window__"];

    public static readonly ActivityInfo Thinking = new(Activity.Think, "düşünüyor");

    public static bool IsIgnored(string tool) => IgnoredPrefixes.Any(p => tool.StartsWith(p, StringComparison.Ordinal));

    /// <summary>Cevap gelene kadar kullanıcıyı bekleten araçlar.</summary>
    public static string? Question(string tool) => tool switch
    {
        "AskUserQuestion" => "soru sordu",
        "ExitPlanMode" => "plan onayı",
        _ => null,
    };

    public static ActivityInfo Classify(string tool, JsonElement input)
    {
        string? File() => (input.Text("file_path") ?? input.Text("notebook_path")) is { } path ? Files.LastPart(path) : null;
        return tool switch
        {
            "Edit" or "Write" or "NotebookEdit" => new(Activity.Code, "kod yazıyor", File()),
            "Read" => new(Activity.Read, "dosya okuyor", File()),
            "Grep" or "Glob" => new(Activity.Read, "kodda arıyor", input.Text("pattern")),
            "Bash" or "PowerShell" => Shell(input),
            "WebSearch" or "WebFetch" => new(Activity.Web, "araştırıyor", input.Text("query")),
            "Agent" or "Task" or "Workflow" or "SendMessage" => new(Activity.Delegate, "iş dağıtıyor", input.Text("description")),
            "Skill" => new(Activity.Generic, "yönerge okuyor", input.Text("skill")),
            _ => Connector(tool),
        };
    }

    private static ActivityInfo Shell(JsonElement input)
    {
        var command = input.Text("command") ?? "";
        var detail = input.Text("description");
        foreach (var (pattern, activity, bubble) in ShellRules)
            if (pattern.IsMatch(command)) return new(activity, bubble, detail);
        return new(Activity.Terminal, "terminalde", detail);
    }

    /// Sıra önemli: ilk eşleşen kural kazanır. Son iki kural yalnızca Windows'ta, PowerShell için var.
    private static readonly (Regex, Activity, string)[] ShellRules =
    [
        (Rule(@"\b(pytest|vitest|jest|playwright|mocha|phpunit|rspec|ctest)\b"), Activity.Test, "test ediyor"),
        (Rule(@"\b(dotnet|swift|go|cargo|make|yarn|pnpm|npm)( run)? test\b"), Activity.Test, "test ediyor"),
        (Rule(@"\b(dotnet|swift|go|cargo|docker|yarn|pnpm|npm)( run| compose)? (build|publish)\b|\b(tsc|xcodebuild|msbuild)\b"), Activity.Build, "derliyor"),
        (Rule(@"\bgit (-C \S+ )?(commit|push|merge|rebase|cherry-pick|tag)\b"), Activity.Terminal, "git'te"),
        (Rule(@"\b(kubectl|helm|ssh|docker)\b"), Activity.Terminal, "sunucuda"),
        (Rule(@"(^|\n|&& |; )\s*(cat|tee) [^\n|]*>|<<\s*['""]?\w+|\bsed -i\b"), Activity.Code, "kod yazıyor"),
        (Rule(@"^\s*(cd [^;&]+(&&|;)\s*)?(ls|cat|head|tail|grep|rg|find|sed -n|wc|git (log|diff|show|status|blame))\b"), Activity.Read, "inceliyor"),
        (Rule(@"\b(Set-Content|Add-Content|Out-File)\b"), Activity.Code, "kod yazıyor"),
        (Rule(@"^\s*(Get-Content|Get-ChildItem|Select-String|Get-Item|Test-Path|dir|type|gc|gci|sls)\b"), Activity.Read, "inceliyor"),
    ];

    private static Regex Rule(string pattern) => new(pattern, RegexOptions.CultureInvariant);

    /// Borsa ve finans bağlantılarının araç adları.
    private static readonly Regex MarketTool = Rule(@"(?i)market(?!ing|place)|stock|crypto|financial|portfolio|historicalData|symbolSearch|(fund|fundamental|technical|sector|risk)Analysis");

    /// `mcp__<sunucu>__<araç>` adlarını sunucuya göre ayırır.
    private static ActivityInfo Connector(string tool)
    {
        var parts = tool.Split("__");
        if (parts.Length < 3 || parts[0] != "mcp") return new(Activity.Generic, "çalışıyor");
        var server = parts[1].ToLowerInvariant();
        var name = string.Join("__", parts[2..]);
        if (server.Contains("simulator")) return new(Activity.Browser, "simülatörde");
        if (server.Contains("browser") || server.Contains("chrome")) return new(Activity.Browser, "tarayıcıda");
        if (name.Contains("jira", StringComparison.OrdinalIgnoreCase) || name == "ticket") return new(Activity.Board, "Jira'ya bakıyor");
        if (server == "terminal") return new(Activity.Terminal, "terminalde");
        if (server.Contains("artifacts") || server == "visualize") return new(Activity.Design, "sayfa hazırlıyor");
        if (MarketTool.IsMatch(name)) return new(Activity.Chart, "piyasaya bakıyor");
        return new(Activity.Generic, "bağlantıda");
    }
}
