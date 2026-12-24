using System.Text.Json;
using System.Text.Json.Serialization;

namespace OfficeCore;

/// <summary>Biçimi bize ait olmayan JSON'u, beklenmedik türde alan gelince düşmeden okumak için.</summary>
public static class Json
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static JsonElement? Get(this JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var value) ? value : null;

    public static string? Text(this JsonElement e, string name) =>
        e.Get(name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    public static bool Flag(this JsonElement e, string name) => e.Get(name) is { ValueKind: JsonValueKind.True };

    public static double? Number(this JsonElement e, string name) =>
        e.Get(name) is { ValueKind: JsonValueKind.Number } value ? value.GetDouble() : null;

    public static IEnumerable<JsonElement> Items(this JsonElement e, string name) =>
        e.Get(name) is { ValueKind: JsonValueKind.Array } value ? value.EnumerateArray() : [];

    /// <summary>Dosya o an yazılıyor olabilir: okuyamazsa ya da yarımsa null.</summary>
    public static JsonElement? ReadFile(string path)
    {
        try
        {
            using var file = Files.OpenShared(path);
            using var document = JsonDocument.Parse(file);
            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return null; }
    }
}

public static class Files
{
    /// <summary>Claude'un yazdığı dosyayı kilitlemeden açar; Windows'ta aksi halde onun yazması engellenirdi.</summary>
    public static FileStream OpenShared(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    public static string[] List(string folder, string pattern)
    {
        try { return Directory.GetFiles(folder, pattern); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>Hem `/` hem `\` ile yazılmış yolun son parçası.</summary>
    public static string LastPart(string path) => path.TrimEnd('/', '\\').Split('/', '\\')[^1];
}
