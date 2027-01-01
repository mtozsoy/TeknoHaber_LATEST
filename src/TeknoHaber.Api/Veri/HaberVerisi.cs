using System.Data;
using Dapper;

namespace TeknoHaber.Api.Veri;

public sealed record HaberFiltresi(
    string? Metin = null,
    int? KategoriID = null,
    int? KaynakID = null,
    DateTime? Baslangic = null,
    DateTime? Bitis = null,
    int Sayfa = 1,
    int SayfaBoyutu = 20);

/// <summary>Haber arama, okuma, kaydetme ve raporlar.</summary>
public sealed class HaberVerisi(VeriTabani db)
{
    /// <summary>sp_HaberAra: verilmeyen süzgeç uygulanmaz, sonuç sayfalanır (en fazla 100).</summary>
    public async Task<HaberSayfasi> Ara(HaberFiltresi f, int? kullaniciId = null)
    {
        var satirlar = await db.YordamListe<HaberAramaSatiri>("dbo.sp_HaberAra", new
        {
            f.Metin, f.KategoriID, f.KaynakID, f.Baslangic, f.Bitis, f.Sayfa, f.SayfaBoyutu,
        });
        return await Sayfala(satirlar, f.Sayfa, f.SayfaBoyutu, kullaniciId);
    }

    /// <summary>sp_OkunmamisHaberler: ilgi alanındaki kategoriler önce gelir.</summary>
    public async Task<HaberSayfasi> Okunmamis(int kullaniciId, int? kategoriId, int sayfa = 1, int sayfaBoyutu = 20)
    {
        var satirlar = await db.YordamListe<HaberAramaSatiri>("dbo.sp_OkunmamisHaberler", new
        {
            KullaniciID = kullaniciId, KategoriID = kategoriId, Sayfa = sayfa, SayfaBoyutu = sayfaBoyutu,
        });
        return await Sayfala(satirlar, sayfa, sayfaBoyutu, kullaniciId);
    }

    private async Task<HaberSayfasi> Sayfala(List<HaberAramaSatiri> satirlar, int sayfa, int boyut, int? kullaniciId)
    {
        var haberler = satirlar.Cast<HaberKaydi>().ToList();
        if (kullaniciId is { } k)
            await BayraklariDoldur(k, haberler);
        return new HaberSayfasi(satirlar.FirstOrDefault()?.ToplamSayi ?? 0, Math.Max(sayfa, 1), Math.Clamp(boyut, 1, 100), haberler);
    }

    /// <summary>Listedeki haberlerin bu kullanıcı için okundu / kaydedildi işaretleri.</summary>
    private async Task BayraklariDoldur(int kullaniciId, List<HaberKaydi> haberler)
    {
        if (haberler.Count == 0) return;
        var idler = haberler.Select(h => h.HaberID).ToArray();
        await using var b = db.Baglanti();
        using var sonuc = await b.QueryMultipleAsync(
            """
            SELECT HaberID FROM dbo.OkumaGecmisi WHERE KullaniciID = @kullaniciId AND HaberID IN @idler;
            SELECT HaberID, Notu FROM dbo.KayitliHaber WHERE KullaniciID = @kullaniciId AND HaberID IN @idler;
            """, new { kullaniciId, idler });
        var okunan = (await sonuc.ReadAsync<long>()).ToHashSet();
        var kayitli = (await sonuc.ReadAsync<(long HaberID, string? Notu)>()).ToDictionary(x => x.HaberID, x => x.Notu);
        foreach (var h in haberler)
        {
            h.Okundu = okunan.Contains(h.HaberID);
            h.Kaydedildi = kayitli.TryGetValue(h.HaberID, out var not);
            h.Notu = not;
        }
    }

    public async Task<HaberKaydi?> Getir(long haberId, int? kullaniciId = null)
    {
        var haber = await db.Tek<HaberKaydi>("SELECT * FROM dbo.vw_HaberDetay WHERE HaberID = @haberId", new { haberId });
        if (haber is not null && kullaniciId is { } k)
            await BayraklariDoldur(k, [haber]);
        return haber;
    }

    public Task<bool> VarMi(long haberId) =>
        db.Deger<bool>("SELECT CAST(IIF(EXISTS (SELECT 1 FROM dbo.Haber WHERE HaberID = @haberId), 1, 0) AS BIT)", new { haberId });

    /// <summary>Okundu işareti; ikinci çağrı bir şey değiştirmez. Sayaç tetikleyiciyle artar.</summary>
    public Task Okundu(int kullaniciId, long haberId, string kanal) =>
        db.Yordam("dbo.sp_HaberOkundu", new { KullaniciID = kullaniciId, HaberID = haberId, Kanal = kanal });

    /// <summary>Haberi kaydeder; zaten kayıtlıysa yalnız notunu günceller. notuKoru: not verilmediyse eskisi kalır.</summary>
    public Task Kaydet(int kullaniciId, long haberId, string? notu, bool notuKoru = false) =>
        db.Calistir(
            """
            UPDATE dbo.KayitliHaber SET Notu = IIF(@notuKoru = 1, COALESCE(@notu, Notu), @notu) WHERE KullaniciID = @kullaniciId AND HaberID = @haberId;
            IF @@ROWCOUNT = 0
                INSERT dbo.KayitliHaber (KullaniciID, HaberID, Notu) VALUES (@kullaniciId, @haberId, @notu);
            """, new { kullaniciId, haberId, notu, notuKoru });

    public Task KaydiSil(int kullaniciId, long haberId) =>
        db.Calistir("DELETE dbo.KayitliHaber WHERE KullaniciID = @kullaniciId AND HaberID = @haberId", new { kullaniciId, haberId });

    public async Task<List<HaberKaydi>> KayitliHaberler(int kullaniciId)
    {
        var liste = await db.Sorgu<HaberKaydi>(
            """
            SELECT v.*, kh.KayitTarihi, kh.Notu, CAST(1 AS BIT) AS Kaydedildi,
                   CAST(IIF(og.HaberID IS NULL, 0, 1) AS BIT) AS Okundu
            FROM dbo.KayitliHaber kh
            JOIN dbo.vw_HaberDetay v ON v.HaberID = kh.HaberID
            LEFT JOIN dbo.OkumaGecmisi og ON og.KullaniciID = kh.KullaniciID AND og.HaberID = kh.HaberID
            WHERE kh.KullaniciID = @kullaniciId
            ORDER BY kh.KayitTarihi DESC, kh.HaberID DESC
            """, new { kullaniciId });
        return liste;
    }

    /// <summary>Elle haber ekleme (sp_HaberEkle). Sonuç: Eklendi, UrlTekrar veya BaslikTekrar.</summary>
    public async Task<(long HaberID, string Sonuc)> Ekle(int kaynakId, string baslik, string url, string? ozet,
        string? gorselUrl, DateTime? yayinTarihi, string? kategoriSlug)
    {
        var p = new DynamicParameters(new
        {
            KaynakID = kaynakId, Baslik = baslik, Url = url, EklemeYolu = "Manuel", Ozet = ozet,
            GorselUrl = gorselUrl, YayinTarihi = yayinTarihi, KategoriSlug = kategoriSlug,
        });
        p.Add("HaberID", dbType: DbType.Int64, direction: ParameterDirection.Output);
        p.Add("Sonuc", dbType: DbType.AnsiString, size: 12, direction: ParameterDirection.Output);
        await db.Yordam("dbo.sp_HaberEkle", p);
        return (p.Get<long>("HaberID"), p.Get<string>("Sonuc"));
    }

    /// <summary>Haberi siler; bir araştırmada kullanılmış haberi FK korur (547).</summary>
    public Task<int> Sil(long haberId) => db.Calistir("DELETE dbo.Haber WHERE HaberID = @haberId", new { haberId });

    public Task<List<GunlukOzetSatiri>> GunlukOzet(DateTime? tarih) =>
        db.YordamListe<GunlukOzetSatiri>("dbo.sp_GunlukOzet", new { Tarih = tarih?.Date });
}
