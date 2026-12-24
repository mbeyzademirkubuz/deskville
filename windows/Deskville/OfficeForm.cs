using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using OfficeCore;

namespace Deskville;

/// <summary>Ofis penceresi. Kararları OfficeEngine verir; burada yalnızca Windows'a özgü işler var.</summary>
internal sealed partial class OfficeForm : Form
{
    /// Yalnızca bu uygulamanın içinde geçerli uydurma adres; `Web` klasörünü gösterir, ağa çıkmaz.
    private const string Host = "deskville.example";
    private const string Page = $"https://{Host}/index.html";

    private const int JumpKey = 1, HotKeyMessage = 0x0312, Restore = 9;

    private readonly OfficeEngine engine = new(new OfficeReader(OfficeReader.DefaultHome), new OfficeStore(AppFiles.Data), AppFiles.Log);
    private readonly CancellationTokenSource closing = new();
    private readonly NotifyIcon tray = new();
    private readonly ToolStripMenuItem onTopItem, strollItem, notifyItem, soundItem;
    private readonly CrewStage crew;
    private readonly Updater updater;
    private Settings settings = Settings.Load();
    private WebView2? web;
    private bool reading, inFront, justUpdated;
    /// Son bildirime tıklanınca açılacak sohbet.
    private string? noticeTarget;
    private string lastError = "", browserVersion = "açılmadı";

    public OfficeForm(bool justUpdated)
    {
        this.justUpdated = justUpdated;
        Text = "Deskville";
        BackColor = Color.FromArgb(0x1d, 0x1f, 0x38);
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        MinimumSize = new Size(500, 420);
        PlaceWindow();

        ToolStripMenuItem Item(string text, Action run, string keys = "")
        {
            var item = new ToolStripMenuItem(text) { ShortcutKeyDisplayString = keys };
            item.Click += (_, _) => run();
            return item;
        }
        onTopItem = Item("Hep Üstte", () => SetOnTop(!settings.OnTop));
        strollItem = Item("Ekranda Gezen Ekip", () => SetStroll(!settings.Stroll));
        notifyItem = Item("Bildirimler", () => SetNotify(!settings.Notify));
        soundItem = Item("Ses", () => { SetSound(!settings.Sound); Run($"office.setSound({Json.Write(settings.Sound)})"); });
        var office = new ToolStripMenuItem("Ofis");
        office.DropDownItems.AddRange(Item("Bekleyene Atla", Jump, "Ctrl+Alt+B"), Item("Güncellemelere Bak", () => updater!.Look(byHand: true)), new ToolStripSeparator(), onTopItem, strollItem, notifyItem, soundItem,
            new ToolStripSeparator(), Item("Tanı Bilgisi", ShowDiagnostics), Item("Çık", Close));
        var bar = new MenuStrip();
        bar.Items.Add(office);
        Controls.Add(bar);
        MainMenuStrip = bar;

        tray.Icon = Icon;
        tray.Text = "Deskville";
        tray.Visible = true;
        tray.MouseClick += (_, _) => ComeForward();
        tray.BalloonTipClicked += (_, _) => { if (noticeTarget is { } id) OpenSession(id); else ComeForward(); };

        updater = new Updater(OnWindow, (news, busy) => Run($"office.setUpdate({Json.Write(news)}, {Json.Write(busy)})"), Say, Close, closing.Token);
        crew = new CrewStage(Ask, OpenSession, ComeForward, () => SetStroll(false), LogOnce);
        SetOnTop(settings.OnTop);
        SetStroll(settings.Stroll);
        SetSound(settings.Sound);
        SetNotify(settings.Notify);
    }

    // ---------------------------------------------------------------- pencere

    private void PlaceWindow()
    {
        Size = settings.Width > 0 ? new Size(settings.Width, settings.Height) : LogicalToDeviceUnits(new Size(1120, 800));
        var saved = new Rectangle(settings.X, settings.Y, Width, Height);
        // Çıkarılmış bir ekranda kalmasın.
        if (settings.Width > 0 && Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(Rectangle.Inflate(saved, -40, -40))))
        {
            StartPosition = FormStartPosition.Manual;
            Location = saved.Location;
        }
        else StartPosition = FormStartPosition.CenterScreen;
        if (settings.Maximized) WindowState = FormWindowState.Maximized;
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        await OpenPage();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        // Simge durumundayken çizmesin; okuma ve bildirimler sürer.
        if (web != null) web.Visible = WindowState != FormWindowState.Minimized;
        UpdateStroll();
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        inFront = true;
        UpdateStroll();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        inFront = false;
        UpdateStroll();
    }

    /// <summary>Ekip yalnızca ofis görünmüyorken ekrana çıkar.</summary>
    private void UpdateStroll()
    {
        if (crew == null) return; // pencere daha kurulurken de çağrılır
        var inView = WindowState != FormWindowState.Minimized && (inFront || TopMost);
        crew.IsOut = reading && settings.Stroll && !inView && !closing.IsCancellationRequested;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel) return;
        closing.Cancel();
        UpdateStroll();
        tray.Visible = false;
        var place = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        settings = settings with { X = place.X, Y = place.Y, Width = place.Width, Height = place.Height, Maximized = WindowState == FormWindowState.Maximized };
        settings.Save();
        engine.Save();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { crew.Dispose(); tray.Dispose(); }
        base.Dispose(disposing);
    }

    /// <summary>Başka iş parçacığından da çağrılabilir.</summary>
    public void ComeForward() => OnWindow(() =>
    {
        if (WindowState == FormWindowState.Minimized) ShowWindow(Handle, Restore); // büyütülmüşse büyütülmüş döner
        Activate();
    });

    private void OnWindow(Action run)
    {
        try { if (IsHandleCreated && !IsDisposed) BeginInvoke(run); }
        catch (InvalidOperationException) { } // pencere o sırada kapandı
    }

    // ---------------------------------------------------------------- ayarlar

    private void Change(Settings next)
    {
        if (next == settings) return;
        settings = next;
        settings.Save();
    }

    private void SetOnTop(bool on)
    {
        TopMost = onTopItem.Checked = on;
        Change(settings with { OnTop = on });
        UpdateStroll();
    }

    private void SetStroll(bool on)
    {
        strollItem.Checked = on;
        Change(settings with { Stroll = on });
        UpdateStroll();
    }

    private void SetSound(bool on)
    {
        soundItem.Checked = on;
        Change(settings with { Sound = on });
    }

    private void SetNotify(bool on)
    {
        notifyItem.Checked = on;
        Change(settings with { Notify = on });
        Run($"office.setNotify('{(on ? "on" : "off")}')");
    }

    // ---------------------------------------------------------------- sayfa

    private async Task OpenPage()
    {
        try
        {
            var options = new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required");
            var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(AppFiles.Local, "WebView2"), options);
            var view = new WebView2 { Dock = DockStyle.Fill, AllowExternalDrop = false, DefaultBackgroundColor = BackColor };
            web = view;
            Controls.Add(view);
            view.BringToFront(); // menü çubuğunun altında kalan yeri doldurur
            await view.EnsureCoreWebView2Async(environment);
            browserVersion = environment.BrowserVersionString;
            Prepare(view.CoreWebView2);
            // Uygulama yenilenince sayfanın önbellekte kalan eski hali açılmasın.
            await view.CoreWebView2.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.DiskCache);
            view.CoreWebView2.Navigate(Page);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            Fail("Ofisi çizmek için gereken Microsoft Edge WebView2 bu bilgisayarda yok.\n\nMicrosoft'un sitesinden \"WebView2 Runtime\" kurup yeniden dene.");
        }
        catch (Exception e) when (!closing.IsCancellationRequested)
        {
            AppFiles.Log("Sayfa açılamadı: " + e);
            Fail("Ofis açılamadı: " + e.Message);
        }
        catch (Exception) { } // açılırken kapatıldı
    }

    private void Fail(string text)
    {
        MessageBox.Show(this, text, "Deskville", MessageBoxButtons.OK, MessageBoxIcon.Error);
        Close();
    }

    private void Prepare(CoreWebView2 core)
    {
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.SetVirtualHostNameToFolderMapping(Host, Path.Combine(AppContext.BaseDirectory, "Web"), CoreWebView2HostResourceAccessKind.DenyCors);
        // Ofis yalnızca kendi sayfasını gösterir.
        core.NavigationStarting += (_, e) => e.Cancel = e.Uri != Page;
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        core.WebMessageReceived += (_, e) => { if (e.Source == Page) Receive(e.WebMessageAsJson); };
        core.ProcessFailed += (_, e) => OnWindow(() => Recover(e.ProcessFailedKind));
    }

    /// <summary>Çizim süreci çökerse sayfa, tarayıcı motoru çökerse tamamı yeniden kurulur. Coin ve düzen bizde olduğu için kaybolmaz.</summary>
    private async void Recover(CoreWebView2ProcessFailedKind kind)
    {
        AppFiles.Log("WebView2 süreci durdu: " + kind);
        if (kind == CoreWebView2ProcessFailedKind.RenderProcessExited) web?.CoreWebView2?.Navigate(Page);
        if (kind != CoreWebView2ProcessFailedKind.BrowserProcessExited) return;
        web?.Dispose();
        web = null;
        await OpenPage();
    }

    private void Receive(string json)
    {
        using var document = JsonDocument.Parse(json);
        var message = document.RootElement;
        switch (message.Text("type"))
        {
            case "ready":
                Run($"office.setSound({Json.Write(settings.Sound)})");
                Run(engine.Restore());
                SetNotify(settings.Notify);
                StartReading();
                updater.PageIsReady();
                if (justUpdated) Say("Deskville güncellendi.");
                justUpdated = false;
                break;
            case "update": updater.Update(); break;
            case "notify": SetNotify(message.Flag("on")); break;
            case "sound": SetSound(message.Flag("on")); break;
            case "jump": Jump(); break;
            case "save": if (message.Text("design") is { } design) engine.SaveDesign(design); break;
            case "open": if (message.Text("id") is { } id) OpenSession(id); break;
        }
    }

    private async void Run(string script) => await Ask(script);

    /// <summary>Sayfada bir betik çalıştırır; sonucu yoksa ya da sayfaya ulaşılamadıysa null.</summary>
    private async Task<JsonElement?> Ask(string script)
    {
        try
        {
            if (web?.CoreWebView2 is not { } core) return null;
            var result = await core.ExecuteScriptWithResultAsync(script);
            if (!result.Succeeded)
            {
                LogOnce("Ofis sayfası hatası: " + result.Exception?.Message);
                return null;
            }
            using var answer = JsonDocument.Parse(result.ResultAsJson);
            return answer.RootElement.ValueKind == JsonValueKind.Object ? answer.RootElement.Clone() : null;
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or JsonException)
        {
            LogOnce("Sayfaya ulaşılamadı: " + e.Message);
            return null;
        }
    }

    private void LogOnce(string text)
    {
        if (text == lastError) return;
        AppFiles.Log(lastError = text);
    }

    // ---------------------------------------------------------------- okuma

    private void StartReading()
    {
        if (reading) return;
        reading = true;
        UpdateStroll();
        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
            try
            {
                do
                {
                    try
                    {
                        var step = engine.Tick(DateTimeOffset.Now);
                        OnWindow(() => Apply(step));
                    }
                    // Tek bir okuma hatası ofisi dondurmasın; sonraki saniye yeniden denenir.
                    catch (Exception e) { OnWindow(() => LogOnce("Okuma hatası: " + e)); }
                }
                while (await timer.WaitForNextTickAsync(closing.Token));
            }
            catch (OperationCanceledException) { }
        });
    }

    private void Apply(Step step)
    {
        foreach (var script in step.Scripts) Run(script);
        crew.See(step.Agents);
        var title = step.Waiting > 0 ? $"Deskville ({step.Waiting} bekliyor)" : "Deskville";
        if (Text != title) Text = tray.Text = title;
        if (settings.Notify && step.Notices.Count > 0) Announce(step.Notices);
    }

    /// <summary>Windows aynı anda tek bildirim gösterir; birden çok haber tek bildirimde toplanır.</summary>
    private void Announce(IReadOnlyList<Notice> notices)
    {
        var (title, body) = notices is [var only] ? (only.Heading, only.Body) : ($"{notices.Count} haber var", string.Join('\n', notices.Select(n => n.Heading)));
        noticeTarget = notices is [var one] ? one.Agent.OpenId : null;
        tray.ShowBalloonTip(10_000, Short(title, 60), Short(body.Length > 0 ? body : title, 240), ToolTipIcon.None);
    }

    private static string Short(string text, int longest) => text.Length <= longest ? text : text[..(longest - 1)] + "…";

    // ---------------------------------------------------------------- sohbete gitme

    private void Jump()
    {
        var (id, message) = engine.Jump(DateTimeOffset.Now);
        if (id != null) { OpenSession(id); return; }
        Say(message!);
        if (WindowState == FormWindowState.Minimized) System.Media.SystemSounds.Beep.Play();
    }

    private void OpenSession(string id)
    {
        if (!OfficeReader.IsOpenable(id)) return;
        try { Process.Start(new ProcessStartInfo("claude://claude.ai/epitaxy/" + id) { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            LogOnce("Sohbet açılamadı: " + e.Message);
            Say("Sohbet açılamadı. Claude masaüstü uygulaması kurulu mu?");
        }
    }

    private void Say(string text) => Run($"office.say({Json.Write(text)})");

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        const uint control = 2, alt = 1, noRepeat = 0x4000;
        if (!RegisterHotKey(Handle, JumpKey, control | alt | noRepeat, (uint)Keys.B)) AppFiles.Log("Ctrl+Alt+B kısayolu alınamadı, başka bir uygulama kullanıyor");
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        UnregisterHotKey(Handle, JumpKey);
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == HotKeyMessage && m.WParam == JumpKey) Jump();
        base.WndProc(ref m);
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint window, int id);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint window, int command);

    // ---------------------------------------------------------------- tanı

    private async void ShowDiagnostics()
    {
        var report = await Task.Run(() => Diagnostics.Report(OfficeReader.DefaultHome, DateTimeOffset.Now));
        report += $"WebView2: {browserVersion}\nEkrandaki ekip: {(settings.Stroll ? crew.Status : "kapalı")}\nSon hatalar:\n{AppFiles.RecentErrors()}";
        var copy = MessageBox.Show(this, report + "\n\nPanoya kopyalansın mı?", "Tanı bilgisi", MessageBoxButtons.YesNo);
        if (copy != DialogResult.Yes) return;
        try { Clipboard.SetText(report); }
        catch (ExternalException e) { AppFiles.Log("Pano kullanılamadı: " + e.Message); }
    }
}
