using System.Diagnostics;

namespace TeknoHaber.Tests;

/// <summary>Test veritabanını, gerçek kurulumla aynı scriptleri kullanarak bir kez kurar.</summary>
public sealed class VeritabaniFixture
{
    public const string Sunucu = @".\SQLEXPRESS";
    public const string Veritabani = "TeknoHaberDB_Test";
    public const string BaglantiDizesi =
        $"Server={Sunucu};Database={Veritabani};Integrated Security=true;TrustServerCertificate=true";

    public static string SqlKlasoru { get; } = SqlKlasorunuBul();

    public VeritabaniFixture() =>
        Sqlcmd("-v", $"VeritabaniAdi={Veritabani}", "OrnekVeri=bos.sql", "-i", "00_hepsini_calistir.sql");

    /// <summary>sqlcmd'yi sql/ klasöründe çalıştırır; hata kodunda çıktıyı istisnaya koyar.</summary>
    public static string Sqlcmd(params string[] ekArgumanlar)
    {
        var bilgi = new ProcessStartInfo("sqlcmd")
        {
            WorkingDirectory = SqlKlasoru,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in new[] { "-S", Sunucu, "-E", "-C", "-I", "-b", "-f", "65001" }.Concat(ekArgumanlar))
            bilgi.ArgumentList.Add(a);

        using var surec = Process.Start(bilgi)!;
        var hata = surec.StandardError.ReadToEndAsync();
        var cikti = surec.StandardOutput.ReadToEnd();
        surec.WaitForExit();
        if (surec.ExitCode != 0)
            throw new InvalidOperationException($"sqlcmd çıkış kodu {surec.ExitCode}:\n{cikti}\n{hata.Result}");
        return cikti;
    }

    private static string SqlKlasorunuBul()
    {
        var klasor = new DirectoryInfo(AppContext.BaseDirectory);
        while (klasor is not null && !File.Exists(Path.Combine(klasor.FullName, "TeknoHaber.slnx")))
            klasor = klasor.Parent;
        return Path.Combine(klasor?.FullName ?? throw new DirectoryNotFoundException("TeknoHaber.slnx bulunamadı"), "sql");
    }
}

[CollectionDefinition("Veritabani")]
public class VeritabaniKoleksiyonu : ICollectionFixture<VeritabaniFixture>;
