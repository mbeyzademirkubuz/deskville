using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace OfficeCore;

/// <summary>Güncellemenin neden olmadığı; metni kullanıcıya gösterilir.</summary>
public sealed class UpdateTrouble(string message) : Exception(message);

/// <summary>Uygulamanın derlendiği git klasörü. GitHub'da yenisi var mı diye bakar, indirip derletir; derlenemezse eski haline döner. Kurallar Mac sürümüyle aynıdır (SourceFolder.swift).</summary>
public sealed class SourceFolder
{
    public const string
        NoGit = "git bulunamadı. Kurup Deskville'i yeniden aç.",
        Unreachable = "GitHub'a ulaşılamadı. Bağlantını kontrol edip yeniden dene.",
        Unlinked = "Bu klasör GitHub'daki bir dala bağlı değil, güncellenemiyor.",
        OwnCommits = "Bu klasörde GitHub'da olmayan commit'lerin var, o yüzden güncelleme yapılmadı.",
        OwnChanges = "Değiştirdiğin bir dosya yeni sürümde de değişmiş. Değişikliğini commit'le ya da geri al, sonra yeniden dene.",
        NotBuilt = "Yeni sürüm derlenemedi, eskisi çalışmaya devam ediyor.";

    private static readonly TimeSpan GitPatience = TimeSpan.FromSeconds(60);

    public string Root { get; }

    private SourceFolder(string root) => Root = root;

    /// <summary>Uygulama `dist` içinden çalışırken kaynağı üst klasörlerindedir.</summary>
    public static SourceFolder? Above(string app)
    {
        for (var folder = new DirectoryInfo(app).Parent; folder != null; folder = folder.Parent)
            if (Path.Exists(Path.Combine(folder.FullName, ".git")) && File.Exists(Path.Combine(folder.FullName, "windows", "Deskville", "Deskville.csproj"))) return new SourceFolder(folder.FullName);
        return null;
    }

    /// <summary>GitHub'daki yeniliklerin başlıkları, en yenisi önce. Boşsa klasör zaten günceldir.</summary>
    public IReadOnlyList<string> News()
    {
        if (Git("rev-parse", "@{upstream}") == null) throw new UpdateTrouble(Unlinked);
        if (Git("fetch", "--quiet") == null) throw new UpdateTrouble(Unreachable);
        return Git("log", "--no-show-signature", "--format=%s", "HEAD..@{upstream}")?.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
    }

    /// <summary>Yenisi yoksa false. Derleme başarısız olursa klasör eski haline döner, sonraki bakışta yenilikler yine görünür.</summary>
    public bool Update(Func<string, bool> build)
    {
        if (News().Count == 0) return false;
        if (Git("rev-parse", "HEAD") is not { } old || Git("rev-list", "--count", "@{upstream}..HEAD") != "0") throw new UpdateTrouble(OwnCommits);
        if (Git("merge", "--ff-only", "--quiet", "@{upstream}") == null) throw new UpdateTrouble(OwnChanges);
        if (build(Root)) return true;
        Git("reset", "--keep", "--quiet", old);
        throw new UpdateTrouble(NotBuilt);
    }

    /// <summary>Komutun çıktısı; başarısızsa null.</summary>
    private string? Git(params string[] arguments)
    {
        var (ok, output) = Run("git", ["-c", "http.lowSpeedLimit=1", "-c", "http.lowSpeedTime=20", .. arguments], Root, GitPatience);
        return ok ? output.Trim() : null;
    }

    /// <summary>Parola sormaz, pencere açmaz, süresi dolanı durdurur. Hata çıktısı yalnızca istenirse eklenir.</summary>
    public static (bool Ok, string Output) Run(string tool, IEnumerable<string> arguments, string folder, TimeSpan patience, bool withErrors = false)
    {
        var start = new ProcessStartInfo(tool, arguments)
        {
            WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var name in start.Environment.Keys.Where(k => k.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToList()) start.Environment.Remove(name);
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["GCM_INTERACTIVE"] = "never"; // Windows'taki kimlik yöneticisi de pencere açmasın
        start.Environment["GIT_SSH_COMMAND"] = "ssh -oBatchMode=yes -oConnectTimeout=15";
        try
        {
            using var process = Process.Start(start)!;
            process.StandardInput.Close();
            Task<string> output = process.StandardOutput.ReadToEndAsync(), errors = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(patience)) process.Kill(entireProcessTree: true);
            process.WaitForExit();
            return (process.ExitCode == 0, withErrors ? output.Result + errors.Result : output.Result);
        }
        catch (Win32Exception) when (tool == "git") { throw new UpdateTrouble(NoGit); }
        catch (Win32Exception e) { return (false, e.Message); }
    }

    /// <summary>`from` içindeki her şeyi `to` üstüne kopyalar. Eski sürüm yeni kapandıysa dosyaları kısa süre kilitli kalabilir; `patience` boyunca yeniden dener.</summary>
    public static void CopyOver(string from, string to, TimeSpan patience)
    {
        var limit = DateTime.UtcNow + patience;
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            while (true)
            {
                try { File.Copy(file, target, overwrite: true); break; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException && DateTime.UtcNow < limit) { Thread.Sleep(200); }
            }
        }
    }
}
