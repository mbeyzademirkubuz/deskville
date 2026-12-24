using System.Text;
using OfficeCore;

// Pencere olmadan deneme. Seçeneksiz: ofisin gördüğü durum (Mac'teki office-probe ile karşılaştırılabilir).
// --tani: tanı özeti. --betik <klasör>: motorun sayfaya göndereceği betikler; kayıt o klasöre yazılır.
Console.OutputEncoding = Encoding.UTF8;
if (args is ["--tani"]) Console.WriteLine(Diagnostics.Report(OfficeReader.DefaultHome, DateTimeOffset.Now));
else if (args is ["--betik", var folder])
{
    var engine = new OfficeEngine(new OfficeReader(OfficeReader.DefaultHome), new OfficeStore(folder), Console.Error.WriteLine);
    Console.WriteLine(engine.Restore());
    foreach (var script in engine.Tick(DateTimeOffset.Now).Scripts) Console.WriteLine(script);
}
else Console.WriteLine(Json.Write(new OfficeReader(OfficeReader.DefaultHome).Snapshot(DateTimeOffset.Now)));
