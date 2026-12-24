using System.Globalization;
using System.Text.Json;

namespace OfficeCore;

/// <summary>
/// Bir sohbet kaydının (`.jsonl`) yalnızca sonunu, sonra da eklenen kısmını okur.
/// Kayıtlar yüzlerce MB olabildiği için dosya hiçbir zaman baştan okunmaz.
/// </summary>
public sealed class TranscriptTail(string path)
{
    internal sealed record Call(string Id, string Tool, ActivityInfo Info, double At);

    private const long FirstRead = 512 * 1024;
    /// Ekran görüntüleri kaydı şişirir; görev listesi epey geride kalabilir.
    private const long MaxFirstRead = 16 * 1024 * 1024;

    private long offset;
    private byte[] remainder = [];
    private bool started;
    private readonly Dictionary<string, Call> pending = [];
    private Call? lastCall;
    /// Bitmemiş arka plan komutları: görev kimliği → başlangıç anı.
    private readonly Dictionary<string, double> backgroundTasks = [];
    /// Alt ajanların başlatılma ve bitiş bildirimi anları.
    private readonly Dictionary<string, double> helperStarts = [];
    private readonly Dictionary<string, double> helperEnds = [];
    private List<(string Text, string Status)> steps = [];

    internal double LastEventAt { get; private set; }
    /// Turu kapatan ve cevap gelmeden ilerlemeyen soru.
    internal string? ClosingQuestion { get; private set; }
    internal string? LastDetail => lastCall?.Info.Detail;
    internal string? CurrentStep => steps.FirstOrDefault(s => s.Status == "in_progress").Text;
    internal Call? OpenQuestion => pending.Values.FirstOrDefault(c => ActivityClassifier.Question(c.Tool) != null);

    /// Süreç yeniden başladıysa eski arka plan komutları da onunla birlikte ölmüştür.
    internal bool HasBackgroundTask(double startedAfter) => backgroundTasks.Values.Any(at => at >= startedAfter);
    internal bool HelperStarted(string id) => helperStarts.ContainsKey(id);
    internal double? HelperEnded(string id) => helperEnds.TryGetValue(id, out var at) ? at : null;

    /// O an süren iş; bekleyen araç yoksa son araç kısa bir süre daha gösterilir.
    internal ActivityInfo ActivityAt(double now)
    {
        if (pending.Values.MaxBy(c => c.At) is { } running) return running.Info;
        return lastCall is { At: > 0 } && now - LastEventAt < 8000 ? lastCall.Info : ActivityClassifier.Thinking;
    }

    /// <param name="deep">İlk okumada geriye daha çok git; eski arka plan işleri ve görev listesi orada kalabilir.</param>
    public void Refresh(bool deep = false)
    {
        try
        {
            using var file = Files.OpenShared(path);
            var size = file.Length;
            if (size < offset) Reset();
            if (!started) { ReadStart(file, size, deep); return; }
            if (size <= offset) return;
            var data = ReadFrom(file, offset);
            offset += data.Length;
            Consume(data);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static byte[] ReadFrom(FileStream file, long start)
    {
        file.Seek(start, SeekOrigin.Begin);
        var data = new byte[file.Length - start];
        return data[..file.ReadAtLeast(data, data.Length, throwOnEndOfStream: false)];
    }

    private void ReadStart(FileStream file, long size, bool deep)
    {
        for (var window = deep ? MaxFirstRead : FirstRead; ; window = Math.Min(window * 4, MaxFirstRead))
        {
            Reset();
            var start = Math.Max(0, size - window);
            var data = ReadFrom(file, start);
            offset = start + data.Length;
            started = true;
            // Pencere bir satırın ortasına denk gelir; yarım satırı at.
            var newline = start > 0 ? Array.IndexOf(data, (byte)'\n') : -1;
            if (start == 0 || newline >= 0) Consume(data[(newline + 1)..]);
            if (start == 0 || window >= MaxFirstRead || lastCall != null) return;
        }
    }

    private void Reset()
    {
        offset = 0;
        remainder = [];
        started = false;
        pending.Clear();
        lastCall = null;
        LastEventAt = 0;
        backgroundTasks.Clear();
        helperStarts.Clear();
        helperEnds.Clear();
        ClosingQuestion = null;
        steps = [];
    }

    private void Consume(byte[] data)
    {
        byte[] all = remainder.Length == 0 ? data : [.. remainder, .. data];
        var from = 0;
        for (int end; (end = Array.IndexOf(all, (byte)'\n', from)) >= 0; from = end + 1) Parse(all.AsMemory(from, end - from));
        remainder = all[from..];
    }

    private void Parse(ReadOnlyMemory<byte> line)
    {
        var bytes = line.Span;
        // İstek kopyaları eski araç çağrılarını tekrar içerir; çözmeden atla.
        if (bytes[..Math.Min(80, bytes.Length)].IndexOf("\"type\":\"api-request"u8) >= 0) return;
        if (bytes.IndexOf("\"type\":\"assistant\""u8) < 0 && bytes.IndexOf("\"type\":\"user\""u8) < 0 && bytes.IndexOf("\"type\":\"queue-operation\""u8) < 0) return;
        try
        {
            using var document = JsonDocument.Parse(line);
            Read(document.RootElement);
        }
        catch (JsonException) { }
    }

    private void Read(JsonElement row)
    {
        var at = Milliseconds(row.Text("timestamp"));
        var blocks = row.Get("message")?.Items("content") ?? [];
        switch (row.Text("type"))
        {
            case "assistant":
                foreach (var block in blocks) if (block.Text("type") == "tool_use") Begin(block, at);
                LastEventAt = Math.Max(LastEventAt, at);
                break;
            case "user":
                var results = blocks.Where(b => b.Text("type") == "tool_result").ToList();
                foreach (var result in results) if (result.Text("tool_use_id") is { } id) pending.Remove(id);
                if (results.Count == 0)
                {
                    // Yeni bir mesaj ya da kesinti: önceki turun yarım kalan araçları geçersiz.
                    pending.Clear();
                    lastCall = null;
                    ClosingQuestion = null;
                }
                if (row.Get("toolUseResult") is { } answer)
                {
                    if (answer.Text("backgroundTaskId") is { } task) backgroundTasks[task] = at;
                    if (answer.Text("agentId") is { } helper && answer.Flag("isAsync")) helperStarts[helper] = at;
                }
                LastEventAt = Math.Max(LastEventAt, at);
                break;
            case "queue-operation":
                NoteEnd(row.Text("content") ?? "", at);
                break;
        }
    }

    private void Begin(JsonElement block, double at)
    {
        if (block.Text("id") is not { } id || block.Text("name") is not { } tool) return;
        var input = block.Get("input") ?? default;
        if (tool == "mcp__ccd_turn__update_plan") UpdateSteps(input);
        if (tool == "mcp__ccd_turn__wrap_up")
        {
            steps = [];
            ClosingQuestion = input.Flag("blocked") ? input.Text("ask") : null;
        }
        // Elle durdurulan iş için bitiş bildirimi yazılmaz.
        if (tool == "TaskStop" && input.Text("task_id") is { } task) End(task, at);
        if (ActivityClassifier.IsIgnored(tool)) return;
        lastCall = pending[id] = new Call(id, tool, ActivityClassifier.Classify(tool, input), at);
    }

    private void NoteEnd(string content, double at)
    {
        if (!content.Contains("<task-notification>")) return;
        foreach (var part in content.Split("<task-id>").Skip(1)) End(part.Split('<')[0], at);
    }

    private void End(string task, double at)
    {
        backgroundTasks.Remove(task);
        helperEnds[task] = at;
    }

    private void UpdateSteps(JsonElement input)
    {
        void Set(int index, string status) { if (index >= 0 && index < steps.Count) steps[index] = (steps[index].Text, status); }
        if (input.Get("items") is { ValueKind: JsonValueKind.Array })
            steps = input.Items("items").Where(i => i.Text("content") != null).Select(i => (i.Text("content")!, i.Text("status") ?? "pending")).ToList();
        foreach (var number in input.Items("done")) if (number.ValueKind == JsonValueKind.Number) Set((int)number.GetDouble() - 1, "completed");
        if (input.Flag("advance"))
        {
            Set(steps.FindIndex(s => s.Status == "in_progress"), "completed");
            Set(steps.FindIndex(s => s.Status == "pending"), "in_progress");
        }
        if (input.Number("start") is { } next) Set((int)next - 1, "in_progress");
    }

    internal static double Milliseconds(string? text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) ? date.ToUnixTimeMilliseconds() : 0;
}
