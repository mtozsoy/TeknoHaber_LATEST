namespace TeknoHaber.Api.Veri;

/// <summary>Sohbet, mesaj ve agent araştırma kayıtları.</summary>
public sealed class SohbetVerisi(VeriTabani db)
{
    public Task<long> Olustur(int kullaniciId, string kanal, string? baslik = null) =>
        db.Deger<long>(
            "INSERT dbo.Sohbet (KullaniciID, Kanal, Baslik) OUTPUT inserted.SohbetID VALUES (@kullaniciId, @kanal, @baslik)",
            new { kullaniciId, kanal, baslik = baslik is { Length: > 200 } ? baslik[..200] : baslik });

    /// <summary>Telegram'da en son açılan sohbet aktif sohbettir.</summary>
    public Task<long?> SonSohbet(int kullaniciId, string kanal) =>
        db.Tek<long?>(
            "SELECT TOP (1) SohbetID FROM dbo.Sohbet WHERE KullaniciID = @kullaniciId AND Kanal = @kanal ORDER BY SohbetID DESC",
            new { kullaniciId, kanal });

    public Task<bool> KullaniciyaAit(long sohbetId, int kullaniciId) =>
        db.Deger<bool>(
            "SELECT CAST(IIF(EXISTS (SELECT 1 FROM dbo.Sohbet WHERE SohbetID = @sohbetId AND KullaniciID = @kullaniciId), 1, 0) AS BIT)",
            new { sohbetId, kullaniciId });

    /// <summary>İki kanalın sohbetleri, en son konuşulan önce. Başlık yoksa ilk soru gösterilir.</summary>
    public Task<List<SohbetKaydi>> Liste(int kullaniciId) =>
        db.Sorgu<SohbetKaydi>(
            """
            SELECT TOP (50) s.SohbetID, s.Kanal, s.SonMesajTarihi, s.BaslangicTarihi,
                   COALESCE(s.Baslik, ilk.Icerik, N'Yeni sohbet') AS IlkMesaj
            FROM dbo.Sohbet s
            OUTER APPLY (SELECT TOP (1) LEFT(m.Icerik, 200) AS Icerik FROM dbo.Mesaj m
                         WHERE m.SohbetID = s.SohbetID AND m.Rol = 'user' ORDER BY m.MesajID) ilk
            WHERE s.KullaniciID = @kullaniciId
            ORDER BY COALESCE(s.SonMesajTarihi, s.BaslangicTarihi) DESC, s.SohbetID DESC
            """, new { kullaniciId });

    /// <summary>Son mesajlar, eskiden yeniye. Yalnız user / assistant (araç çağrıları AracCagrisi'nda).</summary>
    public async Task<List<MesajKaydi>> SonMesajlar(long sohbetId, int adet)
    {
        var liste = await db.Sorgu<MesajKaydi>(
            """
            SELECT TOP (@adet) Rol, Icerik, GonderimTarihi, KullanilanModel
            FROM dbo.Mesaj
            WHERE SohbetID = @sohbetId AND Rol IN ('user', 'assistant')
            ORDER BY MesajID DESC
            """, new { sohbetId, adet });
        liste.Reverse();
        return liste;
    }

    /// <summary>Mesaj ekler; sohbetin son mesaj tarihini trg_Mesaj_SonTarih günceller.</summary>
    public Task MesajEkle(long sohbetId, string rol, string icerik, string? model = null) =>
        db.Calistir(
            "INSERT dbo.Mesaj (SohbetID, Rol, Icerik, KullanilanModel) VALUES (@sohbetId, @rol, @icerik, @model)",
            new { sohbetId, rol, icerik, model = model is { Length: > 80 } ? model[..80] : model });

    // ---------- agent araştırması ----------

    public Task<long> ArastirmaBaslat(long sohbetId, string sorgu, DateTime baslangicUtc) =>
        db.Deger<long>(
            "INSERT dbo.AgentArastirma (SohbetID, Sorgu, BaslangicZamani) OUTPUT inserted.ArastirmaID VALUES (@sohbetId, @sorgu, @baslangicUtc)",
            new { sohbetId, sorgu = sorgu.Length > 500 ? sorgu[..500] : sorgu, baslangicUtc });

    /// <summary>Parametreler geçerli JSON değilse NULL yazılır (CK_AracCagrisi_Parametreler).</summary>
    public Task AracCagrisiKaydet(long arastirmaId, string aracAdi, string? parametreler, string? sonucOzeti, bool basarili, DateTime zamanUtc) =>
        db.Calistir(
            """
            INSERT dbo.AracCagrisi (ArastirmaID, AracAdi, Parametreler, SonucOzeti, Basarili, Zaman)
            VALUES (@arastirmaId, @aracAdi, IIF(ISJSON(@parametreler) = 1, @parametreler, NULL), @sonucOzeti, @basarili, @zamanUtc)
            """, new
            {
                arastirmaId,
                aracAdi = aracAdi.Length > 50 ? aracAdi[..50] : aracAdi,
                parametreler,
                sonucOzeti = sonucOzeti is { Length: > 2000 } ? sonucOzeti[..2000] : sonucOzeti,
                basarili,
                zamanUtc,
            });

    /// <summary>sp_ArastirmaSonucKaydet: hep ya hiç. Başarısızsa yordam araştırmayı 'Hata' yapar ve hatayı fırlatır.</summary>
    public Task ArastirmaSonucKaydet(long arastirmaId, IReadOnlyList<HaberGirdisi> haberler, string saglayici) =>
        db.Yordam("dbo.sp_ArastirmaSonucKaydet",
            new { ArastirmaID = arastirmaId, Haberler = HaberListesiTipi.Tvp(haberler), Saglayici = saglayici }, zamanAsimiSn: 120);

    public Task ArastirmaHataKaydet(long arastirmaId, string? saglayici, string mesaj) =>
        db.Calistir(
            """
            UPDATE dbo.AgentArastirma
            SET Durum = 'Hata', BitisZamani = SYSUTCDATETIME(), KullanilanSaglayici = @saglayici, HataMesaji = @mesaj
            WHERE ArastirmaID = @arastirmaId AND Durum = 'Basladi'
            """, new { arastirmaId, saglayici, mesaj = mesaj.Length > 1000 ? mesaj[..1000] : mesaj });

    /// <summary>Araştırma, kullanıcının kendi sohbetine aitse döner.</summary>
    public async Task<(ArastirmaKaydi Arastirma, List<AracCagrisiKaydi> Araclar, List<ArastirmaSonucu> Sonuclar)?> ArastirmaGetir(
        long arastirmaId, int kullaniciId)
    {
        var arastirma = await db.Tek<ArastirmaKaydi>(
            """
            SELECT a.* FROM dbo.AgentArastirma a JOIN dbo.Sohbet s ON s.SohbetID = a.SohbetID
            WHERE a.ArastirmaID = @arastirmaId AND s.KullaniciID = @kullaniciId
            """, new { arastirmaId, kullaniciId });
        if (arastirma is null) return null;

        var araclar = await db.Sorgu<AracCagrisiKaydi>(
            "SELECT AracAdi, Parametreler, SonucOzeti, Basarili, Zaman FROM dbo.AracCagrisi WHERE ArastirmaID = @arastirmaId ORDER BY CagriID",
            new { arastirmaId });
        var sonuclar = await db.Sorgu<ArastirmaSonucu>(
            """
            SELECT r.Sira, v.HaberID, v.Baslik, v.Url, v.KaynakAd
            FROM dbo.ArastirmaSonuc r JOIN dbo.vw_HaberDetay v ON v.HaberID = r.HaberID
            WHERE r.ArastirmaID = @arastirmaId ORDER BY r.Sira
            """, new { arastirmaId });
        return (arastirma, araclar, sonuclar);
    }

    public Task<List<ArastirmaKaydi>> SohbetArastirmalari(long sohbetId) =>
        db.Sorgu<ArastirmaKaydi>("SELECT * FROM dbo.AgentArastirma WHERE SohbetID = @sohbetId ORDER BY ArastirmaID DESC", new { sohbetId });
}
