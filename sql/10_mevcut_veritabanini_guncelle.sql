-- Var olan TeknoHaberDB'yi VERİSİNE DOKUNMADAN günceller (web uygulamasıyla birlikte eklenenler).
-- Baştan kurulumda gerekmez: bu nesneler 03, 04 ve 05 numaralı scriptlerde de vardır.
-- Birden çok kez çalıştırılabilir (IF NOT EXISTS, CREATE OR ALTER).
--   sqlcmd -S .\SQLEXPRESS -d TeknoHaberDB -E -C -I -b -f 65001 -i 10_mevcut_veritabanini_guncelle.sql
-- Eklenenler:
--   * 4 yabancı anahtar indeksi
--   * trg_Kategori_DonguEngelle (üst kategori döngüsü, hata 50016)
--   * trg_Kullanici_SonYonetici (son aktif yönetici pasife alınamaz, hata 50015)
--   * sp_KategoriSil (hata 50017, 50018), sp_TaranacakKaynaklar (RSS toplayıcının sırası)
--   * Kaynak.AktiflesmeTaramaID, trg_Kaynak_Aktiflesme, sp_TaramaHataKaydet (yeniden açılan kaynakta hata sayımı sıfırlanır)
--   * sp_GunlukOzet (gün Türkiye saatine göre)
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_KayitliHaber_Haber')
    CREATE INDEX IX_KayitliHaber_Haber          ON dbo.KayitliHaber (HaberID);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_KullaniciIlgiAlani_Kategori')
    CREATE INDEX IX_KullaniciIlgiAlani_Kategori ON dbo.KullaniciIlgiAlani (KategoriID);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Kategori_UstKategori')
    CREATE INDEX IX_Kategori_UstKategori        ON dbo.Kategori (UstKategoriID);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_HesapBaglamaKodu_Kullanici')
    CREATE INDEX IX_HesapBaglamaKodu_Kullanici  ON dbo.HesapBaglamaKodu (KullaniciID);
GO

-- Üst kategori zinciri kendine dönemez (A'nın üstü B, B'nin üstü A). CHECK yalnız A'nın üstü A durumunu yakalar.
-- Değişen her kategoriden yukarı çıkılır; başladığı kategoriye geri varırsa değişiklik geri alınır.
-- Yalnız UPDATE: yeni eklenen kategoriye henüz kimse bağlı olmadığı için INSERT döngü kuramaz. Ayrıca
-- INSERT tetikleyicisi olsaydı "INSERT ... OUTPUT inserted.KategoriID" kullanılamazdı (SQL Server kuralı).
CREATE OR ALTER TRIGGER dbo.trg_Kategori_DonguEngelle ON dbo.Kategori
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
CREATE OR ALTER TRIGGER dbo.trg_Kullanici_SonYonetici ON dbo.Kullanici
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

/* ================= Kategori ================= */

-- Kategoriyi siler. Haberler ve alt kategoriler sahipsiz kalmaz:
--   * alt kategoriler silinen kategorinin üstüne bağlanır,
--   * başka kategorisi kalmayan haberler "Diğer"e taşınır (her haberin en az bir kategorisi olur kuralı),
--   * anahtar kelimeler ve ilgi alanları cascade ile gider.
CREATE OR ALTER PROCEDURE dbo.sp_KategoriSil
    @KategoriID INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Slug VARCHAR(80), @Ust INT, @Diger INT;

        SELECT @Slug = Slug, @Ust = UstKategoriID
        FROM dbo.Kategori WITH (UPDLOCK, HOLDLOCK) WHERE KategoriID = @KategoriID;
        IF @Slug IS NULL     THROW 50017, N'Kategori bulunamadi.', 1;
        IF @Slug = 'diger'   THROW 50018, N'diger kategorisi silinemez; kategorisiz haberler ona baglidir.', 1;

        SELECT @Diger = KategoriID FROM dbo.Kategori WHERE Slug = 'diger';
        IF @Diger IS NULL    THROW 50004, N'diger slug degerli kategori tanimli degil.', 1;

        UPDATE dbo.Kategori SET UstKategoriID = @Ust WHERE UstKategoriID = @KategoriID;

        INSERT dbo.HaberKategori (HaberID, KategoriID, GuvenSkoru, AtamaYontemi)
        SELECT hk.HaberID, @Diger, 0, 'Manuel'
        FROM dbo.HaberKategori hk
        WHERE hk.KategoriID = @KategoriID
          AND NOT EXISTS (SELECT 1 FROM dbo.HaberKategori d WHERE d.HaberID = hk.HaberID AND d.KategoriID <> @KategoriID);

        DELETE dbo.HaberKategori WHERE KategoriID = @KategoriID;
        DELETE dbo.Kategori WHERE KategoriID = @KategoriID;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

/* ================= Toplayıcı zamanlaması ================= */

-- Tarama zamanı gelmiş aktif RSS kaynakları. Hiç taranmamış olan önce, sonra en uzun süredir bekleyen gelir.
-- Zaman: son taramanın başlangıcı + TaramaAraligiDk geçmiş olmalı.
CREATE OR ALTER PROCEDURE dbo.sp_TaranacakKaynaklar
    @EnFazla INT = 10
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP (@EnFazla) k.KaynakID, k.Ad, k.RssUrl, k.Dil
    FROM dbo.Kaynak k
    OUTER APPLY (SELECT TOP (1) t.BaslangicZamani FROM dbo.TaramaKaydi t
                 WHERE t.KaynakID = k.KaynakID ORDER BY t.TaramaID DESC) son
    WHERE k.AktifMi = 1 AND k.KaynakTuru = 'RSS'
      AND (son.BaslangicZamani IS NULL
           OR son.BaslangicZamani <= DATEADD(MINUTE, -k.TaramaAraligiDk, SYSUTCDATETIME()))
    ORDER BY IIF(son.BaslangicZamani IS NULL, 0, 1), son.BaslangicZamani, k.KaynakID;
END;
GO

/* ================= Kaynak yeniden açılınca hata sayımı ================= */

IF COL_LENGTH('dbo.Kaynak', 'AktiflesmeTaramaID') IS NULL
    ALTER TABLE dbo.Kaynak ADD AktiflesmeTaramaID BIGINT NOT NULL CONSTRAINT DF_Kaynak_AktiflesmeTarama DEFAULT 0;
GO

-- Pasif kaynak yeniden açılınca üst üste hata sayımı sıfırlanır; yoksa eski hatalar yüzünden ilk hatada yine kapanırdı.
CREATE OR ALTER TRIGGER dbo.trg_Kaynak_Aktiflesme ON dbo.Kaynak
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

-- RSS adresine ulaşılamadığında çağrılır. Son 3 tarama üst üste 'Hata' ise kaynağı pasife alır.
-- Kaynak pasiften yeniden açıldıysa sayım baştan başlar (trg_Kaynak_Aktiflesme).
CREATE OR ALTER PROCEDURE dbo.sp_TaramaHataKaydet
    @KaynakID     INT,
    @HataMesaji   NVARCHAR(1000),
    @PasifeAlindi BIT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET @PasifeAlindi = 0;
    BEGIN TRY
        BEGIN TRANSACTION;
        IF NOT EXISTS (SELECT 1 FROM dbo.Kaynak WITH (UPDLOCK) WHERE KaynakID = @KaynakID)
            THROW 50002, N'Kaynak bulunamadi.', 1;

        DECLARE @Simdi DATETIME2(0) = SYSUTCDATETIME();
        INSERT dbo.TaramaKaydi (KaynakID, BaslangicZamani, BitisZamani, Durum, HataMesaji)
        VALUES (@KaynakID, @Simdi, @Simdi, 'Hata', @HataMesaji);

        IF 3 = (SELECT COUNT(*)
                FROM (SELECT TOP (3) t.Durum
                      FROM dbo.TaramaKaydi t JOIN dbo.Kaynak k ON k.KaynakID = t.KaynakID
                      WHERE t.KaynakID = @KaynakID AND t.TaramaID > k.AktiflesmeTaramaID
                      ORDER BY t.TaramaID DESC) s
                WHERE s.Durum = 'Hata')
        BEGIN
            UPDATE dbo.Kaynak SET AktifMi = 0 WHERE KaynakID = @KaynakID;
            SET @PasifeAlindi = 1;
        END;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

/* ================= Günün özeti ================= */

-- Seçilen günün (varsayılan bugün) kategori başına en çok okunan 3 haberi.
-- Gün Türkiye saatine göredir; zamanlar UTC saklandığı için 3 saat eklenir (Türkiye yaz saati uygulamaz).
CREATE OR ALTER PROCEDURE dbo.sp_GunlukOzet
    @Tarih DATE = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET @Tarih = ISNULL(@Tarih, CAST(DATEADD(HOUR, 3, SYSUTCDATETIME()) AS DATE));
    WITH sirali AS (
        SELECT kt.Ad AS Kategori,
               ROW_NUMBER() OVER (PARTITION BY kt.KategoriID ORDER BY h.OkunmaSayisi DESC, h.HaberID DESC) AS Sira,
               h.Baslik, h.Url, h.OkunmaSayisi
        FROM dbo.Haber h
        JOIN dbo.HaberKategori hk ON hk.HaberID = h.HaberID
        JOIN dbo.Kategori kt ON kt.KategoriID = hk.KategoriID
        WHERE CAST(DATEADD(HOUR, 3, COALESCE(h.YayinTarihi, h.EklenmeTarihi)) AS DATE) = @Tarih
    )
    SELECT Kategori, Sira, Baslik, Url, OkunmaSayisi FROM sirali WHERE Sira <= 3 ORDER BY Kategori, Sira;
END;
GO

PRINT N'Güncelleme tamam.';
GO
