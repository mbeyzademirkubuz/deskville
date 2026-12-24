namespace OfficeCore.Tests;

/// <summary>Uydurma bir GitHub deposu, onu geliştiren biri ve onu indirmiş biri.</summary>
public sealed class SourceFolderTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "depo-" + Guid.NewGuid());
    private string Author => Path.Combine(root, "yazar");
    private string Clone => Path.Combine(root, "indiren");

    public SourceFolderTests()
    {
        Directory.CreateDirectory(root);
        Git(root, "init", "--quiet", "--bare", "--initial-branch=main", "github");
        Git(root, "clone", "--quiet", "github", "yazar");
        Directory.CreateDirectory(Path.Combine(Author, "windows", "Deskville"));
        File.WriteAllText(Path.Combine(Author, "windows", "Deskville", "Deskville.csproj"), "");
        Publish("ilk hali", "betik.txt");
        Git(root, "clone", "--quiet", "github", "indiren");
    }

    public void Dispose()
    {
        // git kendi dosyalarını salt okunur bırakır; Windows öylelerini silmez.
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(root, recursive: true);
    }

    private static string Git(string folder, params string[] arguments)
    {
        var (ok, output) = SourceFolder.Run("git", arguments, folder, TimeSpan.FromSeconds(30), withErrors: true);
        Assert.True(ok, output);
        return output.Trim();
    }

    private static void Commit(string folder, string title)
    {
        Git(folder, "add", "-A");
        Git(folder, "-c", "user.name=Deneme", "-c", "user.email=deneme@example.com", "-c", "commit.gpgsign=false", "commit", "--quiet", "-m", title);
    }

    private void Publish(string title, string file)
    {
        File.WriteAllText(Path.Combine(Author, file), title);
        Commit(Author, title);
        Git(Author, "push", "--quiet", "origin", "HEAD:main");
    }

    private string? Read(string name) => File.Exists(Path.Combine(Clone, name)) ? File.ReadAllText(Path.Combine(Clone, name)) : null;
    private void Write(string name, string text) => File.WriteAllText(Path.Combine(Clone, name), text);

    [Fact]
    public void UpdateBringsTheNewestVersionAndKeepsTheOldOneWhenItDoesNotBuild()
    {
        var source = SourceFolder.Above(Path.Combine(Clone, "dist", "windows", "Deskville") + Path.DirectorySeparatorChar)!;
        Assert.Equal(Clone, source.Root);
        Assert.Null(SourceFolder.Above(Path.Combine(root, "baska", "Deskville")));
        Assert.Empty(source.News());
        Assert.False(source.Update(_ => throw new InvalidOperationException("yenisi yokken derlenmemeli")));

        Publish("kedi geldi", "kedi.txt");
        Publish("kedi uyudu", "kedi.txt");
        Assert.Equal(["kedi uyudu", "kedi geldi"], source.News());
        Assert.Null(Read("kedi.txt")); // bakmak dosyalara dokunmaz

        // Kullanıcının kendi dosyası ve ilgisiz değişikliği iki durumda da yerinde kalır.
        Write("notlarim.txt", "not");
        Write("betik.txt", "benim");
        var old = Git(Clone, "rev-parse", "HEAD");
        Assert.Equal(SourceFolder.NotBuilt, Assert.Throws<UpdateTrouble>(() => source.Update(_ => Read("kedi.txt") != "kedi uyudu")).Message);
        Assert.Equal(old, Git(Clone, "rev-parse", "HEAD"));
        Assert.Null(Read("kedi.txt"));
        Assert.Equal(2, source.News().Count);
        Assert.True(source.Update(_ => Read("kedi.txt") == "kedi uyudu"));
        Assert.Equal(("not", "benim"), (Read("notlarim.txt"), Read("betik.txt")));
        Assert.Empty(source.News());
    }

    [Fact]
    public void UpdateNeverOverwritesYourOwnWork()
    {
        var source = SourceFolder.Above(Path.Combine(Clone, "dist"))!;
        string Trouble() => Assert.Throws<UpdateTrouble>(() => source.Update(_ => throw new InvalidOperationException("derlenmemeli"))).Message;
        Publish("yeni betik", "betik.txt");
        Write("betik.txt", "benim");
        Assert.Equal(SourceFolder.OwnChanges, Trouble());
        Commit(Clone, "benim işim");
        Assert.Equal(SourceFolder.OwnCommits, Trouble());
        Assert.Equal("benim", Read("betik.txt"));

        Directory.Move(Path.Combine(root, "github"), Path.Combine(root, "tasindi"));
        Assert.Equal(SourceFolder.Unreachable, Trouble());
        Git(Clone, "switch", "--quiet", "--create", "deneme");
        Assert.Equal(SourceFolder.Unlinked, Trouble());
    }

    [Fact]
    public void NewVersionTakesThePlaceOfTheOldOne()
    {
        string from = Path.Combine(root, "yeni"), to = Path.Combine(root, "eski");
        Directory.CreateDirectory(Path.Combine(from, "Web"));
        Directory.CreateDirectory(to);
        File.WriteAllText(Path.Combine(from, "Deskville.exe"), "yeni");
        File.WriteAllText(Path.Combine(from, "Web", "staff.js"), "yeni");
        File.WriteAllText(Path.Combine(to, "Deskville.exe"), "eski");
        SourceFolder.CopyOver(from, to, TimeSpan.Zero);
        Assert.Equal("yeni", File.ReadAllText(Path.Combine(to, "Deskville.exe")));
        Assert.Equal("yeni", File.ReadAllText(Path.Combine(to, "Web", "staff.js")));
    }
}
