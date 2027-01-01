-- Tetikleyiciler. Hepsi tek ifadede çok satır değişmesini de doğru işler.
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

-- KRİTİK İŞ KURALI: haber okundukça okunma sayacı güncellenir (satıştan sonra stok güncellemenin karşılığı).
-- UPDATE'te eski satır -1, yeni satır +1 sayılır: okumanın kullanıcısı değişirse fark 0, haberi değişirse ikisi de düzelir.
-- Sayaç elle değiştirilmez; kullanıcı silindiğinde cascade ile giden okumalar da düşülür.
CREATE TRIGGER dbo.trg_OkumaGecmisi_Sayac ON dbo.OkumaGecmisi
AFTER INSERT, UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE h
    SET OkunmaSayisi = h.OkunmaSayisi + d.Fark
    FROM dbo.Haber h
    JOIN (SELECT HaberID, SUM(Fark) AS Fark
          FROM (SELECT HaberID, 1 AS Fark FROM inserted
                UNION ALL
                SELECT HaberID, -1 FROM deleted) x
          GROUP BY HaberID
          HAVING SUM(Fark) <> 0) d ON d.HaberID = h.HaberID;
END;
GO

-- Yeni mesaj gelince sohbetin son mesaj tarihini ilerletir (geriye almaz).
CREATE TRIGGER dbo.trg_Mesaj_SonTarih ON dbo.Mesaj
AFTER INSERT
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE s
    SET SonMesajTarihi = i.Son
    FROM dbo.Sohbet s
    JOIN (SELECT SohbetID, MAX(GonderimTarihi) AS Son FROM inserted GROUP BY SohbetID) i ON i.SohbetID = s.SohbetID
    WHERE s.SonMesajTarihi IS NULL OR s.SonMesajTarihi < i.Son;
END;
GO

-- Haberi olan kaynak silinmez, pasife alınır. Haberi olmayan kaynak tarama kayıtlarıyla birlikte silinir.
CREATE TRIGGER dbo.trg_Kaynak_SilmeyiEngelle ON dbo.Kaynak
INSTEAD OF DELETE
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE k SET AktifMi = 0
    FROM dbo.Kaynak k JOIN deleted d ON d.KaynakID = k.KaynakID
    WHERE EXISTS (SELECT 1 FROM dbo.Haber h WHERE h.KaynakID = k.KaynakID);

    DELETE t
    FROM dbo.TaramaKaydi t JOIN deleted d ON d.KaynakID = t.KaynakID
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Haber h WHERE h.KaynakID = t.KaynakID);

    DELETE k
    FROM dbo.Kaynak k JOIN deleted d ON d.KaynakID = k.KaynakID
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Haber h WHERE h.KaynakID = k.KaynakID);
END;
GO

-- Pasif kaynak yeniden açılınca üst üste hata sayımı sıfırlanır; yoksa eski hatalar yüzünden ilk hatada yine kapanırdı.
CREATE TRIGGER dbo.trg_Kaynak_Aktiflesme ON dbo.Kaynak
AFTER UPDATE
AS
BEGIN
    SET NOCOUNT ON;
    IF NOT UPDATE(AktifMi) RETURN;
    UPDATE k
    SET AktiflesmeTaramaID = ISNULL((SELECT MAX(t.TaramaID) FROM dbo.TaramaKaydi t WHERE t.KaynakID = k.KaynakID), 0)
    FROM dbo.Kaynak k
    JOIN inserted i ON i.KaynakID = k.KaynakID
    JOIN deleted d ON d.KaynakID = k.KaynakID
    WHERE d.AktifMi = 0 AND i.AktifMi = 1;
END;
GO

-- Üst kategori zinciri kendine dönemez (A'nın üstü B, B'nin üstü A). CHECK yalnız A'nın üstü A durumunu yakalar.
-- Değişen her kategoriden yukarı çıkılır; başladığı kategoriye geri varırsa değişiklik geri alınır.
-- Yalnız UPDATE: yeni eklenen kategoriye henüz kimse bağlı olmadığı için INSERT döngü kuramaz. Ayrıca
-- INSERT tetikleyicisi olsaydı "INSERT ... OUTPUT inserted.KategoriID" kullanılamazdı (SQL Server kuralı).
CREATE TRIGGER dbo.trg_Kategori_DonguEngelle ON dbo.Kategori
AFTER UPDATE
AS
BEGIN
    SET NOCOUNT ON;
    IF NOT UPDATE(UstKategoriID) RETURN;
    DECLARE @Dongu INT;

    WITH zincir AS (
        SELECT i.KategoriID AS Baslangic, i.UstKategoriID AS Simdiki, 1 AS Derinlik
        FROM inserted i
        WHERE i.UstKategoriID IS NOT NULL
        UNION ALL
        SELECT z.Baslangic, k.UstKategoriID, z.Derinlik + 1
        FROM zincir z JOIN dbo.Kategori k ON k.KategoriID = z.Simdiki
        WHERE k.UstKategoriID IS NOT NULL AND z.Simdiki <> z.Baslangic AND z.Derinlik < 90
    )
    SELECT @Dongu = COUNT(*) FROM zincir WHERE Simdiki = Baslangic;
    IF @Dongu > 0
        THROW 50016, N'Kategori kendi alt kategorisinin altina tasinamaz (dongu olusur).', 1;
END;
GO

-- sp_KullaniciSil son aktif yöneticinin silinmesini engeller; bu tetikleyici de pasife alınmasını
-- veya rolünün değiştirilmesini engeller. Aksi halde sistem yöneticisiz kalabilirdi.
CREATE TRIGGER dbo.trg_Kullanici_SonYonetici ON dbo.Kullanici
AFTER UPDATE
AS
BEGIN
    SET NOCOUNT ON;
    IF NOT (UPDATE(Rol) OR UPDATE(AktifMi)) RETURN;

    IF EXISTS (SELECT 1 FROM deleted WHERE Rol = 'Admin' AND AktifMi = 1)
       AND NOT EXISTS (SELECT 1 FROM dbo.Kullanici WHERE Rol = 'Admin' AND AktifMi = 1)
        THROW 50015, N'Son aktif yonetici pasife alinamaz veya rolu degistirilemez.', 1;
END;
GO
