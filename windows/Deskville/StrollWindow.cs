using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using OfficeCore;

namespace Deskville;

/// <summary>
/// Ofis önde değilken ekranın altında gezen karakterin saydam penceresi. Ne yapacağına `Stroll` karar verir, resimleri `Web/stroll.js` çizer.
/// Ölçüler Mac sürümüyle aynı "nokta"lardır; `scale` ile ekran pikseline çevrilir.
/// </summary>
internal sealed partial class StrollWindow : NativeWindow, IDisposable
{
    private sealed record Loop(Bitmap[] Left, Bitmap[] Right, double Ms);
    private sealed record Balloon(Bitmap Image, double Width, double Height);
    /// Penceredeki resmi belirleyen her şey; değişmedikçe yeniden çizilmez.
    private sealed record Look(Bitmap Figure, Balloon? Balloon, double Scale);

    private const int WindowWidth = 270, WindowHeight = 200;
    /// Karakterin ayağı pencerenin neresinde (sol üstten); resimler 60×80 pikseldir ve iki kat büyütülür.
    private const int FootX = 135, FootY = 192;
    /// Ayak, görev çubuğunun bu kadar üstüne basar.
    private const int Ground = 4;
    /// Windows zamanlayıcısı 15,6 ms'nin katlarına yuvarlar; 30 ms saniyede 32 kare, 33 ms ise 21 kare eder.
    private const int Smooth = 30;

    private readonly Func<string, Task<JsonElement?>> ask;
    private readonly Action<Stroll.Visitor> openChat;
    private readonly Action openOffice;
    private readonly Action<string> log;
    private readonly Stroll stroll = new();
    private readonly System.Windows.Forms.Timer timer = new();
    private readonly ContextMenuStrip menu = new();
    private readonly ToolStripItem chatItem;
    private readonly Dictionary<string, Dictionary<string, Loop>?> figures = [];

    private Screen? screen;
    private double scale = 1;
    private Stroll.Scene? scene;
    private Point place;
    private bool isOut, visible, clickable;
    private Canvas? canvas;
    private Look? painted;
    private Point paintedAt;
    private (string Id, Stroll.Pose Pose, double Pace) playing;
    private double playingSince;
    private Stroll.Speech? speech;
    private Balloon? balloon;
    private Point lastMouse;
    private bool hovered, carrying;
    private Point? pressedAt;
    /// Yerden yükseklik; bırakılınca düşer.
    private double lift, falling;
    private nint before;
    private string lastOuting = "henüz görünmedi";

    /// <param name="ask">Sayfada bir betik çalıştırır, sonucunu pencerenin iş parçacığında döner; olmazsa null.</param>
    public StrollWindow(Func<string, Task<JsonElement?>> ask, Action<Stroll.Visitor> openChat, Action openOffice, Action hide, Action<string> log)
    {
        (this.ask, this.openChat, this.openOffice, this.log) = (ask, openChat, openOffice, log);
        chatItem = menu.Items.Add("Sohbeti Aç", null, (_, _) => Choose());
        menu.Items.Add("Ofisi Aç", null, (_, _) => openOffice());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Ekranda Gezmesin", null, (_, _) => { GiveBack(); hide(); });
        // Sohbet ya da ofis açılıyorsa öne o gelecek; araya girilmez.
        menu.Closed += (_, e) => { if (e.CloseReason != ToolStripDropDownCloseReason.ItemClicked) GiveBack(); };
        timer.Tick += (_, _) => Tick();
        CreateHandle(new CreateParams { Caption = "Deskville", Width = 1, Height = 1, Style = Popup, ExStyle = Layered | ClickThrough | ToolWindow | Topmost | NoActivate });
    }

    private static double Now => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    /// <summary>Gezsin mi? Ofis öndeyken ve ayar kapalıyken hayır.</summary>
    public bool IsOut
    {
        get => isOut;
        set
        {
            if (value == isOut) return;
            isOut = value;
            stroll.Vanish();
            (carrying, pressedAt, lift, falling, hovered, screen, scene) = (false, null, 0, 0, false, null, null);
            if (isOut) Tick();
            else
            {
                timer.Stop();
                Hide();
            }
        }
    }

    /// <summary>Tanı bilgisine yazılan özet.</summary>
    public string Status => (isOut ? "dışarıda, " : "içeride, ") + lastOuting;

    public void See(IReadOnlyList<OfficeAgent> agents)
    {
        if (isOut) stroll.Look(agents, Now);
    }

    public void Dispose()
    {
        isOut = false;
        timer.Dispose();
        menu.Dispose();
        DestroyHandle();
        canvas?.Dispose();
    }

    // ---------------------------------------------------------------- döngü

    private void Tick()
    {
        if (!isOut) return;
        var next = 500;
        try { next = Advance(); }
        catch (Exception e) when (e is Win32Exception or ExternalException or ArgumentException) { log("Gezen karakter çizilemedi: " + e.Message); }
        if (timer.Interval != next) timer.Interval = next;
        timer.Start();
    }

    /// <summary>Bir adım ilerletir; bir sonraki adıma kadar geçecek süreyi (ms) döner.</summary>
    private int Advance()
    {
        if (scene == null || screen == null) screen = GetForegroundWindow() is var front && front != 0 ? Screen.FromHandle(front) : Screen.PrimaryScreen;
        if (screen == null) return 500;
        var area = screen.WorkingArea;
        if (!carrying) scale = ScaleOf(screen);

        var mouse = Cursor.Position;
        // Karakter duran farenin altından geçiyorsa durmaz ve tıklamayı kapmaz; fare ona gelirse durur.
        hovered = visible && Touches(mouse) && (hovered || mouse != lastMouse);
        lastMouse = mouse;
        LetClicksIn(hovered || pressedAt != null);

        scene = stroll.Step(Now, area.Width / scale, hovered);
        if (scene == null)
        {
            Hide();
            return 500;
        }
        var shown = scene;
        if (!carrying)
        {
            if (lift > 0)
            {
                falling += 1.6;
                lift = Math.Max(0, lift - falling);
                shown = shown with { Pose = Stroll.Pose.Walk, Pace = 2, Says = null };
            }
            place = new Point(area.Left + Pixels(shown.X - FootX), area.Bottom - Pixels(FootY + Ground + lift));
        }
        var loop = Draw(shown);
        return shown.Pose == Stroll.Pose.Walk || lift > 0 ? Smooth : Math.Clamp((int)(loop?.Ms ?? 200) / 2, Smooth, 100);
    }

    private int Pixels(double points) => (int)Math.Round(points * scale);

    /// <summary>Piksel çizimler bozulmasın diye büyütme hep tam sayıdır: %100'de 2, %150'de 3, %200'de 4 kat.</summary>
    private static double ScaleOf(Screen screen)
    {
        var middle = new Spot(screen.Bounds.Left + screen.Bounds.Width / 2, screen.Bounds.Top + screen.Bounds.Height / 2);
        var dpi = GetDpiForMonitor(MonitorFromPoint(middle, NearestMonitor), 0, out var x, out _) == 0 ? x : 96;
        return Math.Max(2, Math.Round(dpi / 48.0, MidpointRounding.AwayFromZero)) / 2;
    }

    private bool Touches(Point at)
    {
        double x = (at.X - place.X) / scale, y = (at.Y - place.Y) / scale;
        if (Math.Abs(x - FootX) < 26 && y > FootY - 72 && y < FootY + 4) return true;
        return balloon is { } b && Math.Abs(x - FootX) < b.Width / 2 && y > BalloonBottom - b.Height && y < BalloonBottom;
    }

    // ---------------------------------------------------------------- çizim

    private const int BalloonBottom = FootY - 74;

    private Loop? Draw(Stroll.Scene shown)
    {
        var who = shown.Visitor;
        if (!figures.TryGetValue(who.Id, out var loops)) Load(who);
        if (loops == null || !loops.TryGetValue(shown.Pose.ToString().ToLowerInvariant(), out var loop) || loop.Left.Length == 0)
        {
            Hide(); // resimleri gelene kadar bir öncekinin kılığında görünmesin
            return null;
        }
        Say(shown.Says, who);
        if (playing != (who.Id, shown.Pose, shown.Pace)) (playing, playingSince) = ((who.Id, shown.Pose, shown.Pace), Now);
        var frames = shown.FacesRight ? loop.Right : loop.Left;
        var look = new Look(frames[(int)((Now - playingSince) * shown.Pace / loop.Ms) % frames.Length], balloon, scale);
        if (look != painted || place != paintedAt)
        {
            if (look != painted) Paint(look);
            canvas!.Show(Handle, place);
            (painted, paintedAt) = (look, place);
        }
        if (!visible)
        {
            visible = true;
            lastOuting = $"son çıkışı {DateTime.Now:HH:mm:ss}, ölçek {scale}, yer {place.X},{place.Y}";
            SetWindowPos(Handle, AboveAll, 0, 0, 0, 0, KeepSize | KeepPlace | KeepFocus | ShowNow);
        }
        return loop;
    }

    private void Paint(Look look)
    {
        var size = new Size(Pixels(WindowWidth), Pixels(WindowHeight));
        if (canvas?.Size != size)
        {
            canvas?.Dispose();
            canvas = null;
            canvas = new Canvas(size);
        }
        var g = canvas.Graphics;
        g.Clear(Color.Transparent);
        // Windows tamamen saydam yerdeki tıklamayı alttaki pencereye verir; gözle görülmeyen bu dolgu karakterin aralarını da tıklanır yapar.
        using (var faint = new SolidBrush(Color.FromArgb(1, Color.Black))) g.FillRectangle(faint, Pixels(FootX - 26), Pixels(FootY - 72), Pixels(52), Pixels(76));
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        Put(look.Figure, new Rectangle(Pixels(FootX - 60), Pixels(FootY - 152), Pixels(120), Pixels(160)));
        if (look.Balloon is { } b)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            Put(b.Image, new Rectangle(Pixels(FootX - b.Width / 2), Pixels(BalloonBottom - b.Height), Pixels(b.Width), Pixels(b.Height)));
        }
        g.Flush(FlushIntention.Sync);

        void Put(Bitmap picture, Rectangle to) => g.DrawImage(picture, to, 0, 0, picture.Width, picture.Height, GraphicsUnit.Pixel);
    }

    private void Hide()
    {
        if (!visible) return;
        visible = false;
        ShowWindow(Handle, 0);
    }

    private async void Load(Stroll.Visitor who)
    {
        if (figures.Count > 8) figures.Clear();
        figures[who.Id] = null; // aynı anda ikinci kez istenmesin
        try
        {
            if (await ask($"office.figure({Json.Write(who.Id)}, {Json.Write(who.Robot ?? "")})") is { } poses)
            {
                figures[who.Id] = poses.EnumerateObject().ToDictionary(p => p.Name, p =>
                {
                    var left = p.Value.Items("frames").Select(f => Picture(f.GetString()!)).ToArray();
                    return new Loop(left, left.Select(Mirrored).ToArray(), p.Value.Number("ms") ?? 200);
                });
                return;
            }
        }
        catch (Exception e) when (e is FormatException or ArgumentException or InvalidOperationException) { log("Gezen karakterin resmi açılamadı: " + e.Message); }
        await Task.Delay(3000); // sayfa o an hazır değilse biraz sonra yeniden istenir
        figures.Remove(who.Id);
    }

    private async void Say(Stroll.Speech? next, Stroll.Visitor who)
    {
        if (next == speech) return;
        speech = next;
        if (next == null)
        {
            balloon = null;
            return;
        }
        var tone = who.Mood switch { Stroll.Mood.Waiting => "waiting", Stroll.Mood.Stuck => "stuck", _ => "calm" };
        try
        {
            var made = await ask($"office.bubble({Json.Write(next.Title)}, {Json.Write(next.Detail)}, {Json.Write(tone)})");
            if (speech == next && made?.Text("image") is { } image) balloon = new Balloon(Picture(image), made.Value.Number("width") ?? 0, made.Value.Number("height") ?? 0);
        }
        catch (Exception e) when (e is FormatException or ArgumentException) { log("Balon açılamadı: " + e.Message); }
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

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case 0x0021: m.Result = 3; return; // WM_MOUSEACTIVATE: tıklamak kullanıcının penceresinden odağı almaz
            case 0x0020: Cursor.Current = Cursors.Hand; m.Result = 1; return; // WM_SETCURSOR
            case 0x0201: pressedAt = Cursor.Position; SetCapture(Handle); return; // sol tuş indi
            case 0x0200: Drag(); return; // fare oynadı
            case 0x0202: Release(chosen: true); ReleaseCapture(); return; // sol tuş kalktı
            case 0x0215: Release(chosen: false); return; // WM_CAPTURECHANGED: sürüklerken başka bir şey araya girdi
            case 0x0205: ShowMenu(); return; // sağ tuş
            case 0x007E: (screen, lift) = (null, 0); stroll.Vanish(); break; // WM_DISPLAYCHANGE: ekran takıldı ya da çıkarıldı
        }
        base.WndProc(ref m);
    }

    private void Drag()
    {
        if (pressedAt is not { } start) return;
        var mouse = Cursor.Position;
        if (!carrying)
        {
            if (Math.Abs(mouse.X - start.X) + Math.Abs(mouse.Y - start.Y) <= 5 * scale) return;
            carrying = true;
            stroll.Grab();
        }
        place = new Point(mouse.X - Pixels(FootX), mouse.Y - Pixels(FootY - 40));
        if (visible && canvas != null) canvas.Show(Handle, paintedAt = place);
    }

    private void Release(bool chosen)
    {
        if (pressedAt == null) return;
        var carried = carrying;
        (pressedAt, carrying) = (null, false);
        if (!carried)
        {
            if (chosen) Choose();
            return;
        }
        var mouse = Cursor.Position;
        var foot = place.Y + Pixels(FootY);
        screen = Screen.FromPoint(mouse);
        scale = ScaleOf(screen);
        var area = screen.WorkingArea;
        (lift, falling) = (Math.Max(0, (area.Bottom - foot) / scale - Ground), 0);
        stroll.Drop(Math.Clamp((mouse.X - area.Left) / scale, FootX, area.Width / scale - FootX), Now);
    }

    /// <summary>Tıklamak ofistekiyle aynıdır: sohbeti açar. Terminaldeki oturum açılamaz, onun yerine ofis gelir.</summary>
    private void Choose()
    {
        if (scene?.Visitor is not { OpenId: not null } who)
        {
            openOffice();
            return;
        }
        openChat(who);
        stroll.Open(Now);
    }

    private void ShowMenu()
    {
        chatItem.Visible = scene?.Visitor.OpenId != null;
        before = GetForegroundWindow();
        SetForegroundWindow(Handle); // yoksa menü, dışına tıklanınca kapanmaz
        menu.Show(Cursor.Position);
    }

    /// <summary>Menü kapanınca klavye, kullanıcının az önce çalıştığı pencereye döner.</summary>
    private void GiveBack()
    {
        if (GetForegroundWindow() == Handle) SetForegroundWindow(before);
    }

    private void LetClicksIn(bool on)
    {
        if (on == clickable) return;
        clickable = on;
        var style = GetWindowLongPtr(Handle, ExtendedStyle);
        SetWindowLongPtr(Handle, ExtendedStyle, on ? style & ~(nint)ClickThrough : style | ClickThrough);
    }

    // ---------------------------------------------------------------- Windows

    /// <summary>Saydamlığıyla birlikte ekrana verilen resim. GDI+ doğrudan Windows'un okuyacağı belleğe çizer.</summary>
    private sealed class Canvas : IDisposable
    {
        private readonly nint device, section, former;
        private readonly Bitmap picture;

        public Canvas(Size size)
        {
            Size = size;
            // Yükseklik eksi: ilk satır üstte. Renkler, UpdateLayeredWindow'un istediği gibi saydamlıkla çarpılmış.
            var header = new BitmapHeader { Size = Marshal.SizeOf<BitmapHeader>(), Width = size.Width, Height = -size.Height, Planes = 1, BitCount = 32 };
            device = CreateCompatibleDC(0);
            section = CreateDIBSection(device, header, 0, out var bits, 0, 0);
            if (section == 0)
            {
                DeleteDC(device);
                throw new Win32Exception("Resim belleği alınamadı");
            }
            former = SelectObject(device, section);
            picture = new Bitmap(size.Width, size.Height, size.Width * 4, PixelFormat.Format32bppPArgb, bits);
            Graphics = Graphics.FromImage(picture);
        }

        public Size Size { get; }
        public Graphics Graphics { get; }

        public void Show(nint window, Point at)
        {
            Spot to = new(at.X, at.Y), size = new(Size.Width, Size.Height), from = default;
            if (!UpdateLayeredWindow(window, 0, to, size, device, from, 0, new Blend { Alpha = 255, PerPixel = 1 }, 2)) throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        public void Dispose()
        {
            Graphics.Dispose();
            picture.Dispose();
            SelectObject(device, former);
            DeleteObject(section);
            DeleteDC(device);
        }
    }

    private const int Popup = unchecked((int)0x80000000), Layered = 0x80000, ClickThrough = 0x20, ToolWindow = 0x80, Topmost = 0x8, NoActivate = 0x08000000;
    private const int ExtendedStyle = -20, NearestMonitor = 2;
    private const nint AboveAll = -1;
    private const uint KeepSize = 0x1, KeepPlace = 0x2, KeepFocus = 0x10, ShowNow = 0x40;

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Spot(int X, int Y);

    [StructLayout(LayoutKind.Sequential)]
    private struct Blend { public byte Operation, Flags, Alpha, PerPixel; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, ImageSize, PerMeterX, PerMeterY, ColorsUsed, ColorsImportant;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UpdateLayeredWindow(nint window, nint screen, in Spot to, in Spot size, nint source, in Spot from, int key, in Blend blend, int flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint window, int command);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLongPtr(nint window, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static partial nint SetWindowLongPtr(nint window, int index, nint value);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint window);

    [LibraryImport("user32.dll")]
    private static partial nint SetCapture(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ReleaseCapture();

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromPoint(Spot at, int otherwise);

    [LibraryImport("shcore.dll")]
    private static partial int GetDpiForMonitor(nint monitor, int kind, out uint x, out uint y);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleDC(nint device);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateDIBSection(nint device, in BitmapHeader header, uint usage, out nint bits, nint file, uint offset);

    [LibraryImport("gdi32.dll")]
    private static partial nint SelectObject(nint device, nint item);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint item);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(nint device);
}
