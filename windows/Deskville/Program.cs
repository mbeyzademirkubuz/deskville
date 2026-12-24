using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;

namespace Deskville;

internal static partial class Program
{
    private const int AnyProcess = -1;

    [STAThread]
    private static void Main(string[] args)
    {
        if (args is [Updater.TakePlaceOf, var folder, var old])
        {
            try { Updater.Settle(folder, int.Parse(old)); }
            catch (Exception e) { Crash(e); }
            return;
        }

        // İki ofis aynı coin dosyasına yazmasın: ikinci açılış, açık olan pencereyi öne getirir.
        using var single = new Mutex(true, @"Local\Deskville", out var first);
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Deskville.Goster");
        if (!first)
        {
            AllowSetForegroundWindow(AnyProcess);
            show.Set();
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) => Crash(e.ExceptionObject);
        Application.ThreadException += (_, e) => AppFiles.Log("Pencere hatası: " + e.Exception);
        ApplicationConfiguration.Initialize();
        try
        {
            CoreWebView2Environment.SetLoaderDllFolderPath(AppContext.BaseDirectory);
            using var office = new OfficeForm(justUpdated: args.Contains(Updater.Restarted));
            var waiter = ThreadPool.RegisterWaitForSingleObject(show, (_, _) => office.ComeForward(), null, Timeout.Infinite, executeOnlyOnce: false);
            Application.Run(office);
            waiter.Unregister(null);
        }
        catch (Exception e) { Crash(e); }
    }

    /// <summary>Sessizce kapanmak yerine nedenini göster.</summary>
    private static void Crash(object error)
    {
        AppFiles.Log("Beklenmeyen hata: " + error);
        MessageBox.Show($"Deskville beklenmedik bir hatayla durdu.\n\n{(error as Exception)?.Message ?? error}\n\nAyrıntı: {AppFiles.Local}\\hata.log",
            "Deskville", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(int process);
}
