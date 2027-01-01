using System.Data;
using Dapper;

namespace TeknoHaber.Api.Veri;

public sealed class KaynakVerisi(VeriTabani db)
{
    private const string Secim =
        """
        SELECT k.KaynakID, k.Ad, k.AnaDomain, k.RssUrl, k.KaynakTuru, k.Dil, k.TaramaAraligiDk, k.AktifMi, k.EklenmeTarihi,
               s.SonTarama, s.SonDurum, s.TaramaSayisi, s.BasariOrani,
               (SELECT COUNT(*) FROM dbo.Haber h WHERE h.KaynakID = k.KaynakID) AS HaberSayisi
        FROM dbo.Kaynak k
        JOIN dbo.vw_KaynakSaglik s ON s.KaynakID = k.KaynakID
        """;

    public Task<List<KaynakKaydi>> Liste() => db.Sorgu<KaynakKaydi>(Secim + " ORDER BY k.AktifMi DESC, k.Ad");

    public Task<KaynakKaydi?> Getir(int kaynakId) => db.Tek<KaynakKaydi>(Secim + " WHERE k.KaynakID = @kaynakId", new { kaynakId });

    public Task<int> Ekle(string ad, string anaDomain, string? rssUrl, string kaynakTuru, string dil, short taramaAraligiDk) =>
        db.Deger<int>(
            """
            INSERT dbo.Kaynak (Ad, AnaDomain, RssUrl, KaynakTuru, Dil, TaramaAraligiDk) OUTPUT inserted.KaynakID
            VALUES (@ad, @anaDomain, @rssUrl, @kaynakTuru, @dil, @taramaAraligiDk)
            """, new { ad, anaDomain, rssUrl, kaynakTuru, dil, taramaAraligiDk });

    public Task<int> Guncelle(int kaynakId, string ad, string anaDomain, string? rssUrl, string kaynakTuru, string dil,
        short taramaAraligiDk, bool aktifMi) =>
        db.Calistir(
            """
            UPDATE dbo.Kaynak
            SET Ad = @ad, AnaDomain = @anaDomain, RssUrl = @rssUrl, KaynakTuru = @kaynakTuru, Dil = @dil,
                TaramaAraligiDk = @taramaAraligiDk, AktifMi = @aktifMi
            WHERE KaynakID = @kaynakId
            """, new { kaynakId, ad, anaDomain, rssUrl, kaynakTuru, dil, taramaAraligiDk, aktifMi });

    /// <summary>
    /// Silme isteği. trg_Kaynak_SilmeyiEngelle: haberi olan kaynak pasife alınır, olmayan silinir.
    /// Dönüş: "Silindi", "PasifeAlindi" ya da kaynak yoksa null.
    /// </summary>
    public async Task<string?> Sil(int kaynakId)
    {
        await using var b = db.Baglanti();
        return await b.ExecuteScalarAsync<string?>(
            """
            IF NOT EXISTS (SELECT 1 FROM dbo.Kaynak WHERE KaynakID = @kaynakId) BEGIN SELECT CAST(NULL AS VARCHAR(12)); RETURN; END;
            DELETE dbo.Kaynak WHERE KaynakID = @kaynakId;
            SELECT IIF(EXISTS (SELECT 1 FROM dbo.Kaynak WHERE KaynakID = @kaynakId), 'PasifeAlindi', 'Silindi');
            """, new { kaynakId });
    }

    public Task<List<TaranacakKaynak>> Taranacaklar(int enFazla) =>
        db.YordamListe<TaranacakKaynak>("dbo.sp_TaranacakKaynaklar", new { EnFazla = enFazla });

    public Task<TaranacakKaynak?> TaramaIcinGetir(int kaynakId) =>
        db.Tek<TaranacakKaynak>(
            "SELECT KaynakID, Ad, RssUrl, Dil FROM dbo.Kaynak WHERE KaynakID = @kaynakId AND KaynakTuru = 'RSS' AND RssUrl IS NOT NULL",
            new { kaynakId });

    /// <summary>sp_TaramaKaydet: tekrar ayıklama ve kategorileme SQL'de; bozuk haber savepoint ile tek başına geri alınır.</summary>
    public async Task<TaramaKaydi> TaramaKaydet(int kaynakId, IReadOnlyList<HaberGirdisi> haberler)
    {
        var p = new DynamicParameters(new { KaynakID = kaynakId, Haberler = HaberListesiTipi.Tvp(haberler) });
        p.Add("TaramaID", dbType: DbType.Int64, direction: ParameterDirection.Output);
        await db.Yordam("dbo.sp_TaramaKaydet", p, zamanAsimiSn: 120);
        var taramaId = p.Get<long>("TaramaID");
        return (await db.Tek<TaramaKaydi>("SELECT * FROM dbo.TaramaKaydi WHERE TaramaID = @taramaId", new { taramaId }))!;
    }

    /// <summary>Beslemeye ulaşılamadı. Üst üste 3 hatada yordam kaynağı pasife alır; dönüş: pasife alındı mı.</summary>
    public async Task<bool> TaramaHatasiKaydet(int kaynakId, string mesaj)
    {
        var p = new DynamicParameters(new { KaynakID = kaynakId, HataMesaji = mesaj.Length > 1000 ? mesaj[..1000] : mesaj });
        p.Add("PasifeAlindi", dbType: DbType.Boolean, direction: ParameterDirection.Output);
        await db.Yordam("dbo.sp_TaramaHataKaydet", p);
        return p.Get<bool>("PasifeAlindi");
    }

    public Task<List<TaramaKaydi>> Taramalar(int? kaynakId, int adet) =>
        db.Sorgu<TaramaKaydi>(
            """
            SELECT TOP (@adet) t.*, k.Ad AS KaynakAd
            FROM dbo.TaramaKaydi t JOIN dbo.Kaynak k ON k.KaynakID = t.KaynakID
            WHERE @kaynakId IS NULL OR t.KaynakID = @kaynakId
            ORDER BY t.TaramaID DESC
            """, new { kaynakId, adet });
}
