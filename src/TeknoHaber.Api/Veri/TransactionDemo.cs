using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace TeknoHaber.Api.Veri;

public sealed record DemoTablosu(IReadOnlyList<string> Sutunlar, IReadOnlyList<object?[]> Satirlar);

public sealed record DemoSonucu(
    int Senaryo,
    string Baslik,
    bool Basarili,
    IReadOnlyList<string> Mesajlar,
    IReadOnlyList<DemoTablosu> Tablolar,
    string Sql);

/// <summary>
/// sql/08_transaction_testleri.sql dosyasındaki senaryoları web'den çalıştırır. SQL C#'a kopyalanmaz:
/// dosya GO satırlarından bölünür, ortak hazırlık blokları (#Temizle, #Sayim) ve seçilen senaryo aynı
/// bağlantıda çalışır. SSMS'te çalışan kodla web'deki aynıdır. Her senaryo kendi verisini temizler.
/// </summary>
public sealed partial class TransactionDemo(VeriTabani db, IWebHostEnvironment ortam)
{
    private static readonly SemaphoreSlim Sira = new(1, 1);

    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex GoSatiri();

    [GeneratedRegex(@"PRINT N'=== SENARYO (\d+): ([^']*)'")]
    private static partial Regex SenaryoBasligi();

    private string DosyaYolu => Path.Combine(AppContext.BaseDirectory, "sql", "08_transaction_testleri.sql") is var yol && File.Exists(yol)
        ? yol
        : Path.GetFullPath(Path.Combine(ortam.ContentRootPath, "..", "..", "sql", "08_transaction_testleri.sql"));

    private (List<string> Hazirlik, Dictionary<int, (string Baslik, string Sql)> Senaryolar) Oku()
    {
        var bloklar = GoSatiri().Split(File.ReadAllText(DosyaYolu));
        var hazirlik = new List<string>();
        var senaryolar = new Dictionary<int, (string, string)>();
        foreach (var blok in bloklar.Where(b => !string.IsNullOrWhiteSpace(b)))
        {
            var baslik = SenaryoBasligi().Match(blok);
            if (baslik.Success)
                senaryolar[int.Parse(baslik.Groups[1].Value)] = (baslik.Groups[2].Value.Trim(), blok.Trim());
            else if (senaryolar.Count == 0)
                hazirlik.Add(blok);   // dosya başı: veritabanı denetimi, #Temizle, #Sayim
        }
        return (hazirlik, senaryolar);
    }

    public IReadOnlyList<object> Liste() =>
        Oku().Senaryolar.OrderBy(s => s.Key)
            .Select(s => (object)new { senaryo = s.Key, baslik = s.Value.Baslik, otomatik = !s.Value.Sql.Contains("iki pencereyle") })
            .ToList();

    public async Task<DemoSonucu?> Calistir(int senaryo)
    {
        var (hazirlik, senaryolar) = Oku();
        if (!senaryolar.TryGetValue(senaryo, out var s))
            return null;

        var mesajlar = new List<string>();
        var tablolar = new List<DemoTablosu>();

        // Senaryolar aynı deneme verisini (txtest) kullanır; aynı anda iki demo çalışmasın.
        await Sira.WaitAsync();
        try
        {
            await using var b = db.Baglanti();
            b.InfoMessage += (_, e) => mesajlar.AddRange(e.Errors.Cast<SqlError>().Select(h => h.Message));
            b.FireInfoMessageEventOnUserErrors = false;
            await b.OpenAsync();

            foreach (var blok in hazirlik)
                await Yurut(b, blok, null);
            await Yurut(b, s.Sql, tablolar);
        }
        finally
        {
            Sira.Release();
        }

        var basarili = mesajlar.Any(m => m.Contains($"SENARYO {senaryo}: BASARILI", StringComparison.Ordinal));
        return new DemoSonucu(senaryo, s.Baslik, basarili, mesajlar, tablolar, s.Sql);
    }

    private static async Task Yurut(SqlConnection b, string sql, List<DemoTablosu>? tablolar)
    {
        await using var komut = new SqlCommand(sql, b) { CommandTimeout = 120 };
        await using var okuyucu = await komut.ExecuteReaderAsync();
        do
        {
            if (okuyucu.FieldCount == 0) continue;
            var sutunlar = Enumerable.Range(0, okuyucu.FieldCount).Select(okuyucu.GetName).ToList();
            var satirlar = new List<object?[]>();
            while (await okuyucu.ReadAsync())
            {
                var satir = new object?[okuyucu.FieldCount];
                for (var i = 0; i < satir.Length; i++)
                    satir[i] = okuyucu.IsDBNull(i) ? null : okuyucu.GetValue(i);
                satirlar.Add(satir);
            }
            tablolar?.Add(new DemoTablosu(sutunlar, satirlar));
        } while (await okuyucu.NextResultAsync());
    }
}
