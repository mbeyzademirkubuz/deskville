using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using OfficeCore;
using static Deskville.Native;

namespace Deskville;

/// <summary>
/// Ofis önde değilken ekranda takılan ekibi gösterir; her karakter kendi küçük penceresindedir (`Doll`).
/// Ne yapacaklarına `Crew` karar verir, resimleri `Web/crew.js` çizer.
/// </summary>
internal sealed class CrewStage : IDisposable
{
    /// Windows zamanlayıcısı 15,6 ms'nin katlarına yuvarlar; 30 ms saniyede 32 kare, 33 ms ise 21 kare eder.
    public const int Smooth = 30;
    public const int Calm = 100;
    private const int Empty = 500;

    private readonly Func<string, Task<JsonElement?>> ask;
    private readonly Action<string> openChat;
    private readonly Action openOffice;
    private readonly Action<string> log;
    private readonly Crew crew = new();
    private readonly System.Windows.Forms.Timer timer = new();
    private readonly ContextMenuStrip menu = new();
    private readonly ToolStripItem chatItem;
    private readonly Dictionary<string, Doll> dolls = [];
    /// Resimler; istenip henüz gelmeyenler boştur (null).
    private readonly Dictionary<string, Dictionary<string, Loop>?> art = [];

    private Screen? screen;
    private double scale = 1;
    private Point lastMouse;
    private string? hovered, pressed, menuFor;
    private Point pressedAt;
    private bool isOut, carrying, stale;
    private nint before;
    private string lastOuting = "henüz görünmedi";

    /// <param name="ask">Sayfada bir betik çalıştırır, sonucunu pencerenin iş parçacığında döner; olmazsa null.</param>
    public CrewStage(Func<string, Task<JsonElement?>> ask, Action<string> openChat, Action openOffice, Action hide, Action<string> log)
    {
        (this.ask, this.openChat, this.openOffice, this.log) = (ask, openChat, openOffice, log);
        chatItem = menu.Items.Add("Sohbeti Aç", null, (_, _) => { if (menuFor is { } id) Choose(id); });
        menu.Items.Add("Ofisi Aç", null, (_, _) => { menuFor = null; openOffice(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Ekranda Gezmesinler", null, (_, _) => { GiveBack(); hide(); });
        // Sohbet ya da ofis açılıyorsa öne o gelecek; araya girilmez.
        menu.Closed += (_, e) =>
        {
            if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked) return;
            GiveBack();
            menuFor = null;
        };
        timer.Tick += (_, _) => Tick();
    }

    private static double Now => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    /// <summary>Ekranda mılar? Ofis öndeyken ve ayar kapalıyken hayır.</summary>
    public bool IsOut
    {
        get => isOut;
        set
        {
            if (value == isOut) return;
            isOut = value;
            Clear();
            if (isOut) Tick();
            else timer.Stop();
        }
    }

    /// <summary>Tanı bilgisine yazılan özet.</summary>
    public string Status => (isOut ? "dışarıda, " : "içeride, ") + lastOuting;

    public void See(IReadOnlyList<OfficeAgent> agents)
    {
        if (isOut) crew.Look(agents, Now, DateTimeOffset.Now.ToUnixTimeMilliseconds());
    }

    /// <summary>Bir karakterin penceresinden gelir; pencereler o sırada kapatılamaz, sonraki adımda bakılır.</summary>
    public void ScreensChanged() => stale = true;

    /// <summary>Bulundukları ekran duruyorsa kimse kaybolmaz; boyu değiştiyse yeni yerlerine yürürler.</summary>
    private void FindScreenAgain()
    {
        stale = false;
        if (screen == null) return;
        screen = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == screen.DeviceName);
        if (screen == null) Clear();
    }

    private void Clear()
    {
        crew.Vanish();
        foreach (var doll in dolls.Values) doll.Dispose();
        dolls.Clear();
        (screen, hovered, pressed, menuFor, carrying, stale) = (null, null, null, null, false, false);
    }

    public void Dispose()
    {
        isOut = false;
        timer.Dispose();
        menu.Dispose();
        Clear();
    }

    // ---------------------------------------------------------------- döngü

    private void Tick()
    {
        if (!isOut) return;
        var next = Empty;
        try { next = Advance(); }
        catch (Exception e) when (e is Win32Exception or ExternalException or ArgumentException) { log("Ekrandaki ekip çizilemedi: " + e.Message); }
        if (timer.Interval != next) timer.Interval = next;
        timer.Start();
    }

    /// <summary>Bir adım ilerletir; bir sonraki adıma kadar geçecek süreyi (ms) döner.</summary>
    private int Advance()
    {
        if (stale) FindScreenAgain();
        if (dolls.Count == 0 || screen == null) screen = GetForegroundWindow() is var front && front != 0 ? Screen.FromHandle(front) : Screen.PrimaryScreen;
        if (screen == null) return Empty;
        var area = screen.WorkingArea;
        if (!carrying) scale = ScaleOf(screen);

        PointAt(Cursor.Position);
        var now = Now;
        var figures = crew.Step(now, area.Width / scale, hovered);
        var next = figures.Count == 0 ? Empty : Calm;
        foreach (var figure in figures)
        {
            var id = figure.Who.Id;
            if (!dolls.TryGetValue(id, out var doll)) dolls[id] = doll = new Doll(this);
            if (!carrying || pressed != id) doll.Stand(figure.X, area, screen.Bounds, scale);
            if (!art.TryGetValue(id, out var loops)) Load(figure.Who);
            else if (loops != null) next = Math.Min(next, doll.Draw(figure, loops, now));
        }
        var here = figures.Select(f => f.Who.Id).ToHashSet();
        foreach (var id in dolls.Keys.Where(id => !here.Contains(id)).ToList())
        {
            dolls[id].Dispose();
            dolls.Remove(id);
        }
        if (art.Count > here.Count + 6) Forget(here);
        if (figures.Count > 0) lastOuting = $"son çıkış {DateTime.Now:HH:mm:ss}, {figures.Count} kişi, ölçek {scale}, yer {dolls[figures[0].Who.Id].Place.X},{dolls[figures[0].Who.Id].Place.Y}";
        return next;
    }

    /// <summary>Fare kimin üstünde? Karakter duran farenin altından geçiyorsa sayılmaz; tıklama alttaki pencereye gider.</summary>
    private void PointAt(Point mouse)
    {
        if ((pressed ?? menuFor) is { } kept) hovered = kept;
        else if (hovered == null || !dolls.TryGetValue(hovered, out var last) || !last.Touches(mouse, card: true))
            hovered = mouse == lastMouse ? null : dolls.Where(d => d.Value.Touches(mouse, card: false)).OrderBy(d => Math.Abs(d.Value.Foot - mouse.X)).Select(d => d.Key).FirstOrDefault();
        lastMouse = mouse;
        foreach (var (id, doll) in dolls) doll.LetClicksIn(id == hovered);
    }

    /// <summary>Piksel çizimler bozulmasın diye büyütme hep tam sayıdır: %100'de 2, %150'de 3, %200'de 4 kat.</summary>
    private static double ScaleOf(Screen screen)
    {
        var middle = new Spot(screen.Bounds.Left + screen.Bounds.Width / 2, screen.Bounds.Top + screen.Bounds.Height / 2);
        var dpi = GetDpiForMonitor(MonitorFromPoint(middle, NearestMonitor), 0, out var x, out _) == 0 ? x : 96;
        return Math.Max(2, Math.Round(dpi / 48.0, MidpointRounding.AwayFromZero)) / 2;
    }

    // ---------------------------------------------------------------- resimler

    private async void Load(Crew.Member who)
    {
        art[who.Id] = null; // aynı anda ikinci kez istenmesin
        try
        {
            if (await ask($"office.figure({Json.Write(who.Id)}, {Json.Write(who.Robot ?? "")})") is { } poses)
            {
                Dictionary<string, (Bitmap Left, Bitmap Right)> known = []; // duruşlarda aynı kare çok geçer
                (Bitmap Left, Bitmap Right) Frame(string url)
                {
                    if (known.TryGetValue(url, out var pair)) return pair;
                    var left = Picture(url);
                    return known[url] = (left, Mirrored(left));
                }
                art[who.Id] = poses.EnumerateObject().ToDictionary(p => p.Name, p =>
                {
                    var frames = p.Value.Items("frames").Select(f => Frame(f.GetString()!)).ToArray();
                    return new Loop([.. frames.Select(f => f.Left)], [.. frames.Select(f => f.Right)], p.Value.Number("ms") ?? 200);
                });
                return;
            }
        }
        catch (Exception e) when (e is FormatException or ArgumentException or InvalidOperationException) { log("Karakterin resmi açılamadı: " + e.Message); }
        await Task.Delay(3000); // sayfa o an hazır değilse biraz sonra yeniden istenir
        art.Remove(who.Id);
    }

    private void Forget(HashSet<string> here)
    {
        foreach (var id in art.Keys.Where(id => !here.Contains(id) && art[id] != null).ToList())
        {
            foreach (var picture in art[id]!.Values.SelectMany(l => l.Left.Concat(l.Right)).Distinct()) picture.Dispose();
            art.Remove(id);
        }
    }

    public async Task<Balloon?> Speak(Crew.Speech speech, string tone)
    {
        try
        {
            var made = await ask($"office.bubble({Json.Write(speech.Title)}, {Json.Write(speech.Detail)}, {Json.Write(tone)})");
            return made?.Text("image") is { } image ? new Balloon(Picture(image), made.Value.Number("width") ?? 0, made.Value.Number("height") ?? 0) : null;
        }
        catch (Exception e) when (e is FormatException or ArgumentException)
        {
            log("Balon açılamadı: " + e.Message);
            return null;
        }
    }

    /// <summary>`data:image/png;base64,…` adresindeki resim.</summary>
    private static Bitmap Picture(string url)
    {
        using var stream = new MemoryStream(Convert.FromBase64String(url[(url.IndexOf(',') + 1)..]));
        using var raw = new Bitmap(stream);
        return new Bitmap(raw); // akış kapanınca bozulmayan bir kopya
    }

    private static Bitmap Mirrored(Bitmap picture)
    {
        var copy = (Bitmap)picture.Clone();
        copy.RotateFlip(RotateFlipType.RotateNoneFlipX);
        return copy;
    }

    // ---------------------------------------------------------------- fare

    private string? IdOf(Doll doll) => dolls.FirstOrDefault(d => d.Value == doll).Key;

    public void Press(Doll doll) => (pressed, pressedAt) = (IdOf(doll), Cursor.Position);

    public void Drag()
    {
        if (pressed == null || screen == null || !dolls.TryGetValue(pressed, out var doll)) return;
        var mouse = Cursor.Position;
        if (!carrying)
        {
            if (Math.Abs(mouse.X - pressedAt.X) + Math.Abs(mouse.Y - pressedAt.Y) <= 5 * scale) return;
            carrying = true;
            crew.Grab(pressed);
        }
        doll.Hang(mouse);
        crew.Carry(pressed, (mouse.X - screen.WorkingArea.Left) / scale);
    }

    public void Release(bool chosen)
    {
        if (pressed is not { } id) return;
        var carried = carrying;
        (pressed, carrying) = (null, false);
        if (!dolls.TryGetValue(id, out var doll)) return;
        if (!carried)
        {
            if (chosen) Choose(id);
            return;
        }
        var mouse = Cursor.Position;
        var target = Screen.FromPoint(mouse);
        var elsewhere = screen?.DeviceName != target.DeviceName;
        (screen, scale) = (target, ScaleOf(target));
        var area = screen.WorkingArea;
        doll.Fall(area, scale);
        crew.Drop(id, Math.Clamp((mouse.X - area.Left) / scale, 30, area.Width / scale - 30), area.Width / scale, elsewhere, Now);
    }

    /// <summary>Tıklamak ofistekiyle aynıdır: sohbeti açar. Terminaldeki oturum açılamaz, onun yerine ofis gelir.</summary>
    private void Choose(string id)
    {
        menuFor = null;
        if (!dolls.TryGetValue(id, out var doll) || doll.Who?.OpenId is not { } openId)
        {
            openOffice();
            return;
        }
        openChat(openId);
        crew.Open(id, Now);
    }

    public void ShowMenu(Doll doll)
    {
        menuFor = IdOf(doll); // menü açıkken yerinde dursun
        chatItem.Visible = doll.Who?.OpenId != null;
        before = GetForegroundWindow();
        SetForegroundWindow(doll.Handle); // yoksa menü, dışına tıklanınca kapanmaz
        menu.Show(Cursor.Position);
    }

    /// <summary>Menü kapanınca klavye, kullanıcının az önce çalıştığı pencereye döner.</summary>
    private void GiveBack()
    {
        if (dolls.Values.Any(d => d.Handle == GetForegroundWindow())) SetForegroundWindow(before);
    }
}
