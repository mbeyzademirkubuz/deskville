using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OfficeCore.Tests;

/// <summary>Uydurma içerikli geçici bir `~/.claude` klasörü.</summary>
internal sealed class FakeHome : IDisposable
{
    public const string SessionId = "11111111-1111-1111-1111-111111111111";
    public const string HostId = "local_22222222-2222-2222-2222-222222222222";
    /// Örnek kayıtlardaki araç çağrısının anı.
    public static readonly DateTimeOffset CallAt = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

    public readonly string Root = Path.Combine(Path.GetTempPath(), "office-" + Guid.NewGuid());
    public bool Alive = true;
    private readonly OfficeReader reader;

    public string SessionFile => Path.Combine(Root, "sessions", "42.json");
    public string Transcript => Path.Combine(Root, "projects", "-demo", SessionId + ".jsonl");
    public string Helpers => Path.Combine(Root, "projects", "-demo", SessionId, "subagents");

    public FakeHome()
    {
        Directory.CreateDirectory(Path.Combine(Root, "sessions"));
        Directory.CreateDirectory(Helpers);
        File.WriteAllText(Transcript, "");
        reader = new OfficeReader(Root, new SessionRegistry(Root, (_, _) => Alive));
    }

    public void Dispose() => Directory.Delete(Root, true);

    public void Session(string status, object? extra = null, string cwd = "/tmp/demo")
    {
        var raw = new JsonObject
        {
            ["pid"] = 42, ["sessionId"] = SessionId, ["hostSessionId"] = HostId, ["cwd"] = cwd,
            ["name"] = "ABC-12 deneme işi", ["status"] = status, ["statusUpdatedAt"] = 1000, ["startedAt"] = 500,
        };
        foreach (var (key, value) in Node(extra ?? new { })) raw[key] = value?.DeepClone();
        File.WriteAllText(SessionFile, raw.ToJsonString());
    }

    public void Append(object row) => AppendRaw(JsonSerializer.Serialize(row) + "\n");
    public void AppendRaw(string text) => File.AppendAllText(Transcript, text, new UTF8Encoding(false));

    public void Call(string id, string tool, object? input = null) => Append(new
    {
        type = "assistant", timestamp = "2026-01-01T10:00:00.000Z",
        message = new { content = new[] { new { type = "tool_use", id, name = tool, input = input ?? new { } } } },
    });

    public void Result(string id, object? toolUseResult = null) => Append(new
    {
        type = "user", timestamp = "2026-01-01T10:00:01.000Z", toolUseResult,
        message = new { content = new[] { new { type = "tool_result", tool_use_id = id } } },
    });

    public void Notification(string task, DateTimeOffset? at = null) => Append(new
    {
        type = "queue-operation", timestamp = (at ?? CallAt).ToString("o", CultureInfo.InvariantCulture),
        content = $"<task-notification><task-id>{task}</task-id><status>completed</status></task-notification>",
    });

    public void Filler(int rows)
    {
        for (var i = 0; i < rows; i++) AppendRaw("{\"type\":\"system\",\"x\":\"" + new string('a', 200_000) + "\"}\n");
    }

    public List<OfficeAgent> Look(DateTimeOffset? now = null) => reader.Snapshot(now ?? DateTimeOffset.Now);
    public OfficeAgent First(DateTimeOffset? now = null) => Look(now)[0];

    private static JsonObject Node(object value) => JsonSerializer.SerializeToNode(value)!.AsObject();
}
