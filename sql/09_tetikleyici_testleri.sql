-- Tetikleyici gösterimleri. Her blok önceki ve sonraki durumu gösterir, sonunda ROLLBACK yapar.
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
IF OBJECT_ID('dbo.trg_OkumaGecmisi_Sayac') IS NULL
BEGIN
    RAISERROR(N'Yanlış veritabanı: önce TeknoHaberDB seçilmeli.', 16, 1);
    SET NOEXEC ON;
END;
GO

PRINT N'--- 1) trg_OkumaGecmisi_Sayac: haber okununca sayaç artar, okuma silinince azalır';
BEGIN TRANSACTION;
DECLARE @Haber BIGINT = (SELECT MAX(HaberID) FROM dbo.Haber), @Once INT, @Eklenince INT, @Silinince INT;
DELETE dbo.OkumaGecmisi WHERE HaberID = @Haber;
SELECT @Once = OkunmaSayisi FROM dbo.Haber WHERE HaberID = @Haber;
INSERT dbo.OkumaGecmisi (KullaniciID, HaberID, Kanal) SELECT TOP (2) KullaniciID, @Haber, 'Web' FROM dbo.Kullanici ORDER BY KullaniciID;
SELECT @Eklenince = OkunmaSayisi FROM dbo.Haber WHERE HaberID = @Haber;
DELETE TOP (1) FROM dbo.OkumaGecmisi WHERE HaberID = @Haber;
SELECT @Silinince = OkunmaSayisi FROM dbo.Haber WHERE HaberID = @Haber;
SELECT @Once AS Once, @Eklenince AS IkiKisiOkuyunca, @Silinince AS BirOkumaSilinince;
PRINT IIF(@Once = 0 AND @Eklenince = 2 AND @Silinince = 1, 'TETIKLEYICI 1: BASARILI', 'TETIKLEYICI 1: BASARISIZ');
ROLLBACK TRANSACTION;
GO

PRINT N'--- 2) trg_Mesaj_SonTarih: yeni mesaj sohbetin son mesaj tarihini ilerletir';
BEGIN TRANSACTION;
DECLARE @Sohbet BIGINT = (SELECT MIN(SohbetID) FROM dbo.Sohbet), @Yeni DATETIME2(0) = DATEADD(HOUR, 1, SYSUTCDATETIME()), @Sonuc DATETIME2(0);
SELECT N'önce' AS An, SonMesajTarihi FROM dbo.Sohbet WHERE SohbetID = @Sohbet;
INSERT dbo.Mesaj (SohbetID, Rol, Icerik, GonderimTarihi) VALUES (@Sohbet, 'user', N'Tetikleyici denemesi', @Yeni);
SELECT N'sonra' AS An, SonMesajTarihi FROM dbo.Sohbet WHERE SohbetID = @Sohbet;
SELECT @Sonuc = SonMesajTarihi FROM dbo.Sohbet WHERE SohbetID = @Sohbet;
PRINT IIF(@Sonuc = @Yeni, 'TETIKLEYICI 2: BASARILI', 'TETIKLEYICI 2: BASARISIZ');
ROLLBACK TRANSACTION;
GO

PRINT N'--- 3) trg_Kaynak_SilmeyiEngelle: haberi olan kaynak silinmez, pasife alınır; haberi olmayan silinir';
BEGIN TRANSACTION;
DECLARE @Dolu INT = (SELECT TOP (1) KaynakID FROM dbo.Haber ORDER BY HaberID), @Bos INT, @DoluAktif BIT, @BosVar INT;
INSERT dbo.Kaynak (Ad, AnaDomain, KaynakTuru, Dil) VALUES (N'Boş kaynak', 'bos.teknohaber.test', 'Manuel', 'tr');
SET @Bos = SCOPE_IDENTITY();
SELECT N'önce' AS An, KaynakID, Ad, AktifMi FROM dbo.Kaynak WHERE KaynakID IN (@Dolu, @Bos);
DELETE dbo.Kaynak WHERE KaynakID IN (@Dolu, @Bos);
SELECT N'sonra' AS An, KaynakID, Ad, AktifMi FROM dbo.Kaynak WHERE KaynakID IN (@Dolu, @Bos);
SELECT @DoluAktif = AktifMi FROM dbo.Kaynak WHERE KaynakID = @Dolu;
SELECT @BosVar = COUNT(*) FROM dbo.Kaynak WHERE KaynakID = @Bos;
PRINT IIF(@DoluAktif = 0 AND @BosVar = 0, 'TETIKLEYICI 3: BASARILI', 'TETIKLEYICI 3: BASARISIZ');
ROLLBACK TRANSACTION;
GO

-- 4 ve 5: tetikleyici THROW ile hata verir ve transaction'ı geri alınmak zorunda bırakır. Bu yüzden ROLLBACK CATCH içindedir.
PRINT N'--- 4) trg_Kategori_DonguEngelle: kategori kendi alt kategorisinin altına taşınamaz';
DECLARE @A INT, @B INT, @AltinUstu INT, @Hata INT = 0, @Mesaj NVARCHAR(2048);
BEGIN TRY
    BEGIN TRANSACTION;
    INSERT dbo.Kategori (Ad, Slug) VALUES (N'Tetik A', 'tetik-a');
    SET @A = SCOPE_IDENTITY();
    INSERT dbo.Kategori (Ad, Slug) VALUES (N'Tetik B', 'tetik-b');
    SET @B = SCOPE_IDENTITY();
    UPDATE dbo.Kategori SET UstKategoriID = @A WHERE KategoriID = @B; -- geçerli: B, A'nın altında
    SELECT @AltinUstu = UstKategoriID FROM dbo.Kategori WHERE KategoriID = @B;
    UPDATE dbo.Kategori SET UstKategoriID = @B WHERE KategoriID = @A; -- döngü: A, B'nin altına giremez
    ROLLBACK TRANSACTION;
END TRY
BEGIN CATCH
    SELECT @Hata = ERROR_NUMBER(), @Mesaj = ERROR_MESSAGE();
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
END CATCH;
SELECT IIF(@AltinUstu = @A, N'kabul edildi', N'REDDEDİLDİ') AS GecerliTasima, @Hata AS DonguHatasi, @Mesaj AS Mesaj;
PRINT IIF(@AltinUstu = @A AND @Hata = 50016, 'TETIKLEYICI 4: BASARILI', 'TETIKLEYICI 4: BASARISIZ');
GO

PRINT N'--- 5) trg_Kullanici_SonYonetici: son aktif yönetici pasife alınamaz';
DECLARE @Yedek INT, @YedekAktif BIT, @Once INT, @Sonra INT, @Hata INT = 0, @Mesaj NVARCHAR(2048);
SELECT @Once = COUNT(*) FROM dbo.Kullanici WHERE Rol = 'Admin' AND AktifMi = 1;
BEGIN TRY
    BEGIN TRANSACTION;
    -- İki deneme yöneticisi eklenir; biri dışında bütün yöneticiler pasife alınınca geriye tek aktif yönetici kalır.
    INSERT dbo.Kullanici (KullaniciAdi, SifreHash, SifreTuz, Rol) VALUES
    (N'tetik_yonetici1', CRYPT_GEN_RANDOM(64), CRYPT_GEN_RANDOM(16), 'Admin'),
    (N'tetik_yonetici2', CRYPT_GEN_RANDOM(64), CRYPT_GEN_RANDOM(16), 'Admin');
    SELECT @Yedek = KullaniciID FROM dbo.Kullanici WHERE KullaniciAdi = N'tetik_yonetici1';
    UPDATE dbo.Kullanici SET AktifMi = 0 WHERE Rol = 'Admin' AND KullaniciID <> @Yedek; -- geçerli: bir yönetici kalıyor
    SELECT @YedekAktif = AktifMi FROM dbo.Kullanici WHERE KullaniciID = @Yedek;
    UPDATE dbo.Kullanici SET AktifMi = 0 WHERE KullaniciID = @Yedek; -- engellenir: son aktif yönetici
    ROLLBACK TRANSACTION;
END TRY
BEGIN CATCH
    SELECT @Hata = ERROR_NUMBER(), @Mesaj = ERROR_MESSAGE();
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
END CATCH;
SELECT @Sonra = COUNT(*) FROM dbo.Kullanici WHERE Rol = 'Admin' AND AktifMi = 1;
SELECT @Once AS OnceAktifYonetici, @Sonra AS SonraAktifYonetici, @Hata AS Hata, @Mesaj AS Mesaj;
PRINT IIF(@YedekAktif = 1 AND @Hata = 50015 AND @Sonra = @Once, 'TETIKLEYICI 5: BASARILI', 'TETIKLEYICI 5: BASARISIZ');
GO

PRINT N'--- 6) trg_Kaynak_Aktiflesme: yeniden açılan kaynağın hata sayımı baştan başlar';
BEGIN TRANSACTION;
DECLARE @Yeni INT, @Pasif BIT, @IlkTur BIT, @SonrakiHata BIT;
INSERT dbo.Kaynak (Ad, AnaDomain, RssUrl, KaynakTuru) VALUES (N'Aktifleşme testi', 'aktiflesme.test', N'https://aktiflesme.test/rss', 'RSS');
SET @Yeni = SCOPE_IDENTITY();
EXEC dbo.sp_TaramaHataKaydet @Yeni, N'hata 1', @Pasif OUTPUT;
EXEC dbo.sp_TaramaHataKaydet @Yeni, N'hata 2', @Pasif OUTPUT;
EXEC dbo.sp_TaramaHataKaydet @Yeni, N'hata 3', @IlkTur OUTPUT;
UPDATE dbo.Kaynak SET AktifMi = 1 WHERE KaynakID = @Yeni;
EXEC dbo.sp_TaramaHataKaydet @Yeni, N'hata 4', @SonrakiHata OUTPUT;
SELECT @IlkTur AS UcuncuHatadaPasif, @SonrakiHata AS AcildiktanSonraIlkHatadaPasif;
PRINT IIF(@IlkTur = 1 AND @SonrakiHata = 0, 'TETIKLEYICI 6: BASARILI', 'TETIKLEYICI 6: BASARISIZ');
ROLLBACK TRANSACTION;
GO
SET NOEXEC OFF;
GO
