using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using OfficeCore;
using static Deskville.Native;

namespace Deskville;

internal sealed record Loop(Bitmap[] Left, Bitmap[] Right, double Ms);
internal sealed record Balloon(Bitmap Image, double Width, double Height);

/// <summary>Ekrandaki ekipten tek bir karakterin saydam penceresi. Ölçüler Mac sürümüyle aynı "nokta"lardır; `scale` ile ekran pikseline çevrilir.</summary>
internal sealed class Doll : NativeWindow, IDisposable
{
    /// Penceredeki resmi belirleyen her şey; değişmedikçe yeniden çizilmez.
    private sealed record Look(Bitmap Figure, Balloon? Balloon, double Scale, Rectangle Part);

    private const int WindowWidth = 270, WindowHeight = 200;
    /// Karakterin ayağı pencerenin neresinde (sol üstten); resimler 60×80 pikseldir ve iki kat büyütülür.
    private const int FootX = 135, FootY = 192;
    /// Ayak, görev çubuğunun bu kadar üstüne basar.
    private const int Ground = 4;
    private const int BalloonBottom = FootY - 74;

    private readonly CrewStage stage;
    private double scale = 1;
    private Point place;
    /// Pencerenin görünen kısmı; yanda başka bir ekran varsa kenardan taşan orada görünmez.
    private Rectangle part;
    private bool visible, clickable;
    private Canvas? canvas;
    private Look? painted;
    private Point paintedAt;
    private (Crew.Pose Pose, double Pace) playing;
    private double playingSince;
    private Crew.Speech? speech;
    private Balloon? balloon;
    /// Yerden yükseklik; bırakılınca düşer.
    private double lift, falling;

    public Doll(CrewStage stage)
    {
        this.stage = stage;
        CreateHandle(new CreateParams { Caption = "Deskville", Width = 1, Height = 1, Style = Popup, ExStyle = Layered | ClickThrough | ToolWindow | Topmost | NoActivate });
    }

    public Crew.Member? Who { get; private set; }
    public Point Place => place;
    public int Foot => place.X + Pixels(FootX);

    public void Dispose()
    {
        DestroyHandle();
        canvas?.Dispose();
        balloon?.Image.Dispose();
    }

    private int Pixels(double points) => (int)Math.Round(points * scale);

    // ---------------------------------------------------------------- yer

    public void Stand(double x, Rectangle area, Rectangle screen, double scale)
    {
        this.scale = scale;
        if (lift > 0)
        {
            falling += 1.6;
            lift = Math.Max(0, lift - falling);
        }
        place = new Point(area.Left + Pixels(x - FootX), area.Bottom - Pixels(FootY + Ground + lift));
        part = Rectangle.Intersect(new Rectangle(screen.X - place.X, screen.Y - place.Y, screen.Width, screen.Height), Whole);
    }

    private Rectangle Whole => new(0, 0, Pixels(WindowWidth), Pixels(WindowHeight));

    public void Hang(Point mouse)
    {
        place = new Point(mouse.X - Pixels(FootX), mouse.Y - Pixels(FootY - 40));
        part = Whole;
        if (visible && canvas != null) canvas.Show(Handle, paintedAt = place);
    }

    public void Fall(Rectangle area, double scale)
    {
        var foot = place.Y + Pixels(FootY);
        this.scale = scale;
        (lift, falling) = (Math.Max(0, (area.Bottom - foot) / scale - Ground), 0);
    }

    /// <summary>`card`: balonu da say. Kendi halinde konuşanın balonu altındaki pencereyi kapatmasın; yalnızca seni bekleyenin balonu tıklanır.</summary>
    public bool Touches(Point at, bool card)
    {
        if (!visible) return false;
        double x = (at.X - place.X) / scale, y = (at.Y - place.Y) / scale;
        if (Math.Abs(x - FootX) < 24 && y > FootY - 68 && y < FootY + 4) return true;
        return (card || Who?.Tone == "waiting") && balloon is { } b && Math.Abs(x - FootX) < b.Width / 2 && y > BalloonBottom - b.Height && y < BalloonBottom;
    }

    // ---------------------------------------------------------------- çizim

    /// <summary>Çizer; bir sonraki kareye kadar geçecek süreyi (ms) döner.</summary>
    public int Draw(Crew.Figure shown, Dictionary<string, Loop> art, double now)
    {
        Who = shown.Who;
        if (lift > 0) shown = shown with { Pose = Crew.Pose.Walk, Pace = 2, Says = null };
        if (!art.TryGetValue(shown.Pose.ToString().ToLowerInvariant(), out var loop) || loop.Left.Length == 0) return CrewStage.Calm;
        Say(shown.Says, shown.Who.Tone);
        if (playing != (shown.Pose, shown.Pace)) (playing, playingSince) = ((shown.Pose, shown.Pace), now);
        var frames = shown.FacesRight ? loop.Right : loop.Left;
        var look = new Look(frames[(int)((now - playingSince) * shown.Pace / loop.Ms) % frames.Length], balloon, scale, part);
        if (look != painted || place != paintedAt)
        {
            if (look != painted) Paint(look);
            canvas!.Show(Handle, place);
            (painted, paintedAt) = (look, place);
        }
        if (!visible)
        {
            visible = true;
            ComeFront();
        }
        return shown.Pose == Crew.Pose.Walk || lift > 0 ? CrewStage.Smooth : Math.Clamp((int)loop.Ms / 2, CrewStage.Smooth, CrewStage.Calm);
    }

    private void ComeFront() => SetWindowPos(Handle, AboveAll, 0, 0, 0, 0, KeepSize | KeepPlace | KeepFocus | ShowNow);

    private void Paint(Look look)
    {
        var size = Whole.Size;
        if (canvas?.Size != size)
        {
            canvas?.Dispose();
            canvas = null;
            canvas = new Canvas(size);
        }
        var g = canvas.Graphics;
        g.ResetClip();
        g.Clear(Color.Transparent);
        g.SetClip(look.Part);
        // Windows tamamen saydam yerdeki tıklamayı alttaki pencereye verir; gözle görülmeyen bu dolgu karakterin aralarını da tıklanır yapar.
        using (var faint = new SolidBrush(Color.FromArgb(1, Color.Black))) g.FillRectangle(faint, Pixels(FootX - 24), Pixels(FootY - 68), Pixels(48), Pixels(72));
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

    private async void Say(Crew.Speech? next, string tone)
    {
        if (next == speech) return;
        speech = next;
        var made = next == null ? null : await stage.Speak(next, tone);
        if (speech != next || Handle == 0)
        {
            made?.Image.Dispose(); // resim gelene kadar susmuş ya da gitmiş
            return;
        }
        balloon?.Image.Dispose();
        balloon = made;
        if (balloon != null && visible) ComeFront(); // yanındakilerin arkasında kalmasın
    }

    // ---------------------------------------------------------------- fare

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case 0x0021: m.Result = 3; return; // WM_MOUSEACTIVATE: tıklamak kullanıcının penceresinden odağı almaz
            case 0x0020: Cursor.Current = Cursors.Hand; m.Result = 1; return; // WM_SETCURSOR
            case 0x0201: stage.Press(this); SetCapture(Handle); return; // sol tuş indi
            case 0x0200: stage.Drag(); return; // fare oynadı
            case 0x0202: stage.Release(chosen: true); ReleaseCapture(); return; // sol tuş kalktı
            case 0x0215: stage.Release(chosen: false); return; // WM_CAPTURECHANGED: sürüklerken başka bir şey araya girdi
            case 0x0205: stage.ShowMenu(this); return; // sağ tuş
            case 0x007E: stage.ScreensChanged(); break; // WM_DISPLAYCHANGE: ekran takıldı ya da çıkarıldı
        }
        base.WndProc(ref m);
    }

    public void LetClicksIn(bool on)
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
            if (!UpdateLayeredWindow(window, 0, to, size, device, from, 0, new Native.Blend { Alpha = 255, PerPixel = 1 }, 2)) throw new Win32Exception(Marshal.GetLastPInvokeError());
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
}
