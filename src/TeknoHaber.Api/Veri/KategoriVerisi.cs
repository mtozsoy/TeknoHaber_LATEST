namespace TeknoHaber.Api.Veri;

public sealed class KategoriVerisi(VeriTabani db)
{
    // Ana kategoriler önce, her birinin alt kategorileri hemen altında.
    public Task<List<KategoriKaydi>> Liste() =>
        db.Sorgu<KategoriKaydi>(
            """
            SELECT k.KategoriID, k.Ad, k.Slug, k.Aciklama, k.UstKategoriID, s.HaberSayisi, s.Son24Saat, s.ToplamOkunma
            FROM dbo.Kategori k
            JOIN dbo.vw_KategoriIstatistik s ON s.KategoriID = k.KategoriID
            ORDER BY IIF(k.Slug = 'diger', 1, 0), ISNULL(k.UstKategoriID, k.KategoriID), IIF(k.UstKategoriID IS NULL, 0, 1), k.Ad
            """);

    /// <summary>Ad, slug ya da adın başıyla bulur (aksan ve büyük/küçük harf yok sayılır): "yapay zeka" -> "Yapay Zekâ ve ...".</summary>
    public Task<KategoriKaydi?> Bul(string adVeyaSlug) =>
        db.Tek<KategoriKaydi>(
            """
            SELECT TOP (1) KategoriID, Ad, Slug, Aciklama, UstKategoriID
            FROM dbo.Kategori
            WHERE Slug = @ad
               OR Ad COLLATE Latin1_General_100_CI_AI = @ad
               OR Ad COLLATE Latin1_General_100_CI_AI LIKE REPLACE(REPLACE(@ad, '[', '[[]'), '%', '[%]') + N'%'
            ORDER BY IIF(Slug = @ad OR Ad COLLATE Latin1_General_100_CI_AI = @ad, 0, 1), LEN(Ad)
            """, new { ad = adVeyaSlug.Trim() });

    public Task<int> Ekle(string ad, string slug, string? aciklama, int? ustKategoriId) =>
        db.Deger<int>(
            """
            INSERT dbo.Kategori (Ad, Slug, Aciklama, UstKategoriID) OUTPUT inserted.KategoriID
            VALUES (@ad, @slug, @aciklama, @ustKategoriId)
            """, new { ad, slug, aciklama, ustKategoriId });

    public Task<string?> Slug(int kategoriId) =>
        db.Tek<string>("SELECT Slug FROM dbo.Kategori WHERE KategoriID = @kategoriId", new { kategoriId });

    /// <summary>Üst kategori değişikliğinde döngüyü tetikleyici engeller (50016).</summary>
    public Task<int> Guncelle(int kategoriId, string ad, string slug, string? aciklama, int? ustKategoriId) =>
        db.Calistir(
            """
            UPDATE dbo.Kategori SET Ad = @ad, Slug = @slug, Aciklama = @aciklama, UstKategoriID = @ustKategoriId
            WHERE KategoriID = @kategoriId
            """, new { kategoriId, ad, slug, aciklama, ustKategoriId });

    /// <summary>sp_KategoriSil: haberler "Diğer"e, alt kategoriler bir üste taşınır.</summary>
    public Task Sil(int kategoriId) => db.Yordam("dbo.sp_KategoriSil", new { KategoriID = kategoriId });

    public Task<List<AnahtarKelimeKaydi>> AnahtarKelimeler(int kategoriId) =>
        db.Sorgu<AnahtarKelimeKaydi>(
            "SELECT KelimeID, Kelime, Agirlik FROM dbo.AnahtarKelime WHERE KategoriID = @kategoriId ORDER BY Agirlik DESC, Kelime",
            new { kategoriId });

    public Task<int> KelimeEkle(int kategoriId, string kelime, decimal agirlik) =>
        db.Deger<int>(
            "INSERT dbo.AnahtarKelime (KategoriID, Kelime, Agirlik) OUTPUT inserted.KelimeID VALUES (@kategoriId, @kelime, @agirlik)",
            new { kategoriId, kelime, agirlik });

    public Task<int> KelimeSil(int kategoriId, int kelimeId) =>
        db.Calistir("DELETE dbo.AnahtarKelime WHERE KelimeID = @kelimeId AND KategoriID = @kategoriId", new { kategoriId, kelimeId });

    public Task<List<KategoriIstatistigi>> Istatistik(int gun) =>
        db.YordamListe<KategoriIstatistigi>("dbo.sp_KategoriIstatistikleri", new { Gun = gun });
}
