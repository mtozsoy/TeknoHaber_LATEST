-- Saklı yordam testleri. Her blok bir yordamın normal ve hatalı kullanımını dener, sonucu tek satırda yazar.
-- Bloklar kendi değişikliğini geri alır; script istenildiği kadar çalıştırılabilir. Örnek veri gerekir (06_ornek_veri.sql).
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
IF OBJECT_ID('dbo.sp_KategoriSil') IS NULL
BEGIN
    RAISERROR(N'Yanlış veritabanı: önce TeknoHaberDB seçilmeli.', 16, 1);
    SET NOEXEC ON;
END;
GO

PRINT N'--- 1) sp_HaberKilidiAl: transaction boyunca özel kilit alır';
DECLARE @Icinde NVARCHAR(32), @Sonra NVARCHAR(32);
BEGIN TRANSACTION;
EXEC dbo.sp_HaberKilidiAl;
SET @Icinde = APPLOCK_MODE('public', N'HaberYazma', 'Transaction');
ROLLBACK TRANSACTION;
BEGIN TRANSACTION;
SET @Sonra = APPLOCK_MODE('public', N'HaberYazma', 'Transaction');
ROLLBACK TRANSACTION;
SELECT @Icinde AS YordamdanSonraKilit, @Sonra AS TransactionBitinceKilit;
PRINT IIF(@Icinde = 'Exclusive' AND @Sonra = 'NoLock', 'YORDAM 1: BASARILI', 'YORDAM 1: BASARISIZ');
GO

PRINT N'--- 2) sp_HaberEkleIc: transaction dışında çağrılamaz';
DECLARE @ID BIGINT, @Sonuc VARCHAR(12), @Hata INT = 0, @Mesaj NVARCHAR(2048);
BEGIN TRY
    EXEC dbo.sp_HaberEkleIc @KaynakID = 1, @Baslik = N'Deneme', @Url = N'https://gundem.teknohaber.test/t2', @EklemeYolu = 'Manuel',
         @HaberID = @ID OUTPUT, @Sonuc = @Sonuc OUTPUT;
END TRY
BEGIN CATCH
    SELECT @Hata = ERROR_NUMBER(), @Mesaj = ERROR_MESSAGE();
END CATCH;
SELECT @Hata AS Hata, @Mesaj AS Mesaj;
PRINT IIF(@Hata = 50001, 'YORDAM 2: BASARILI', 'YORDAM 2: BASARISIZ');
GO

PRINT N'--- 3) sp_HaberEkle: yeni haber eklenir, aynı adres ve aynı başlık tekrar sayılır';
BEGIN TRANSACTION;
DECLARE @K INT = (SELECT KaynakID FROM dbo.Kaynak WHERE AnaDomain = 'gundem.teknohaber.test'), @ID BIGINT,
        @S1 VARCHAR(12), @S2 VARCHAR(12), @S3 VARCHAR(12), @Kategori INT;
EXEC dbo.sp_HaberEkle @KaynakID = @K, @Baslik = N'Yordam testi robot haberi', @Url = N'https://gundem.teknohaber.test/t3', @HaberID = @ID OUTPUT, @Sonuc = @S1 OUTPUT;
SELECT @Kategori = COUNT(*) FROM dbo.HaberKategori WHERE HaberID = @ID;
EXEC dbo.sp_HaberEkle @KaynakID = @K, @Baslik = N'Başka başlık', @Url = N'https://gundem.teknohaber.test/t3', @HaberID = @ID OUTPUT, @Sonuc = @S2 OUTPUT;
EXEC dbo.sp_HaberEkle @KaynakID = @K, @Baslik = N'YORDAM TESTİ ROBOT HABERİ!', @Url = N'https://gundem.teknohaber.test/t3b', @HaberID = @ID OUTPUT, @Sonuc = @S3 OUTPUT;
SELECT @S1 AS YeniHaber, @Kategori AS AtananKategori, @S2 AS AyniAdres, @S3 AS AyniBaslik;
PRINT IIF(@S1 = 'Eklendi' AND @Kategori >= 1 AND @S2 = 'UrlTekrar' AND @S3 = 'BaslikTekrar', 'YORDAM 3: BASARILI', 'YORDAM 3: BASARISIZ');
ROLLBACK TRANSACTION;
GO

PRINT N'--- 3 ek) sp_HaberEkle: geçersiz adreste yordam kendi transaction''ını geri alır';
DECLARE @K INT = (SELECT KaynakID FROM dbo.Kaynak WHERE AnaDomain = 'gundem.teknohaber.test'), @ID BIGINT, @S VARCHAR(12),
        @Once INT = (SELECT COUNT(*) FROM dbo.Haber), @Sonra INT, @Hata INT = 0;
BEGIN TRY
    EXEC dbo.sp_HaberEkle @KaynakID = @K, @Baslik = N'Geçersiz adresli haber', @Url = N'ftp://gundem.teknohaber.test/t3c', @HaberID = @ID OUTPUT, @Sonuc = @S OUTPUT;
END TRY
BEGIN CATCH
    SET @Hata = ERROR_NUMBER();
END CATCH;
SELECT @Sonra = COUNT(*) FROM dbo.Haber;
SELECT @Hata AS Hata, @Once AS OnceHaber, @Sonra AS SonraHaber, @@TRANCOUNT AS AcikTransaction;
PRINT IIF(@Hata = 547 AND @Once = @Sonra AND @@TRANCOUNT = 0, 'YORDAM 3 EK: BASARILI', 'YORDAM 3 EK: BASARISIZ');
GO

PRINT N'--- 4) sp_TaramaKaydet: bozuk haber atlanır, sağlamlar kaydedilir';
BEGIN TRANSACTION;
DECLARE @K INT = (SELECT KaynakID FROM dbo.Kaynak WHERE AnaDomain = 'gundem.teknohaber.test'), @T BIGINT, @L dbo.HaberListesiTipi;
INSERT @L (Sira, Baslik, Url) VALUES
(1, N'Yordam testi bir', N'https://gundem.teknohaber.test/t4a'), (2, N'Yordam testi bozuk', N'ftp://gundem.teknohaber.test/t4b'),
(3, N'Yordam testi iki', N'https://gundem.teknohaber.test/t4c');
EXEC dbo.sp_TaramaKaydet @KaynakID = @K, @Haberler = @L, @TaramaID = @T OUTPUT;
SELECT Durum, BulunanSayisi, EklenenSayisi, TekrarSayisi, HataliSayisi FROM dbo.TaramaKaydi WHERE TaramaID = @T;
DECLARE @Tamam BIT = IIF(EXISTS (SELECT 1 FROM dbo.TaramaKaydi WHERE TaramaID = @T AND Durum = 'Basarili' AND EklenenSayisi = 2 AND HataliSayisi = 1), 1, 0);
PRINT IIF(@Tamam = 1, 'YORDAM 4: BASARILI', 'YORDAM 4: BASARISIZ');
ROLLBACK TRANSACTION;
GO

PRINT N'--- 5) sp_TaramaHataKaydet: üçüncü hatada kaynak pasife alınır';
BEGIN TRANSACTION;
DECLARE @K INT = (SELECT KaynakID FROM dbo.Kaynak WHERE AnaDomain = 'gundem.teknohaber.test'), @P1 BIT, @P2 BIT, @P3 BIT, @Aktif BIT;
EXEC dbo.sp_TaramaHataKaydet @KaynakID = @K, @HataMesaji = N'Zaman aşımı', @PasifeAlindi = @P1 OUTPUT;
EXEC dbo.sp_TaramaHataKaydet @KaynakID = @K, @HataMesaji = N'Zaman aşımı', @PasifeAlindi = @P2 OUTPUT;
EXEC dbo.sp_TaramaHataKaydet @KaynakID = @K, @HataMesaji = N'Zaman aşımı', @PasifeAlindi = @P3 OUTPUT;
SELECT @Aktif = AktifMi FROM dbo.Kaynak WHERE KaynakID = @K;
SELECT @P1 AS BirinciHata, @P2 AS IkinciHata, @P3 AS UcuncuHata, @Aktif AS KaynakAktifMi;
PRINT IIF(@P1 = 0 AND @P2 = 0 AND @P3 = 1 AND @Aktif = 0, 'YORDAM 5: BASARILI', 'YORDAM 5: BASARISIZ');
ROLLBACK TRANSACTION;
GO

PRINT N'--- 5 ek) sp_TaramaHataKaydet: olmayan kaynakta hata verir, tarama kaydı kalmaz';
DECLARE @P BIT, @Once INT = (SELECT COUNT(*) FROM dbo.TaramaKaydi), @Sonra INT, @Hata INT = 0;
BEGIN TRY
    EXEC dbo.sp_TaramaHataKaydet @KaynakID = -1, @HataMesaji = N'Zaman aşımı', @PasifeAlindi = @P OUTPUT;
END TRY
BEGIN CATCH
    SET @Hata = ERROR_NUMBER();
END CATCH;
SELECT @Sonra = COUNT(*) FROM dbo.TaramaKaydi;
SELECT @Hata AS Hata, @Once AS OnceTarama, @Sonra AS SonraTarama, @@TRANCOUNT AS AcikTransaction;
PRINT IIF(@Hata = 50002 AND @Once = @Sonra AND @@TRANCOUNT = 0, 'YORDAM 5 EK: BASARILI', 'YORDAM 5 EK: BASARISIZ');
GO

PRINT N'--- 6) sp_ArastirmaSonucKaydet: sonuçlar kaydedilir; sonuçlanmış araştırmaya ikinci kez yazılamaz';
DECLARE @A BIGINT, @Durum VARCHAR(12), @Sonuc INT, @Hata INT = 0, @Mesaj NVARCHAR(2048), @L dbo.HaberListesiTipi;
BEGIN TRY
    BEGIN TRANSACTION;
    INSERT dbo.AgentArastirma (SohbetID, Sorgu) SELECT MIN(SohbetID), N'yordam testi' FROM dbo.Sohbet;
    SET @A = SCOPE_IDENTITY();
    INSERT @L (Sira, Baslik, Url, KaynakAd, KaynakDomain) VALUES
    (1, N'Yordam testi A', N'https://t6.teknohaber.test/a', N'Test Sitesi', 't6.teknohaber.test'),
    (2, N'Yordam testi B', N'https://t6.teknohaber.test/b', N'Test Sitesi', 't6.teknohaber.test');
    EXEC dbo.sp_ArastirmaSonucKaydet @ArastirmaID = @A, @Haberler = @L, @Saglayici = 'Groq';
    SELECT @Durum = Durum FROM dbo.AgentArastirma WHERE ArastirmaID = @A;
    SELECT @Sonuc = COUNT(*) FROM dbo.ArastirmaSonuc WHERE ArastirmaID = @A;
    EXEC dbo.sp_ArastirmaSonucKaydet @ArastirmaID = @A, @Haberler = @L, @Saglayici = 'Groq';
END TRY
BEGIN CATCH
    SELECT @Hata = ERROR_NUMBER(), @Mesaj = ERROR_MESSAGE();
END CATCH;
IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
SELECT @Durum AS IlkCagri, @Sonuc AS BagliHaber, @Hata AS IkinciCagriHatasi, @Mesaj AS Mesaj;
PRINT IIF(@Durum = 'Tamamlandi' AND @Sonuc = 2 AND @Hata = 50003, 'YORDAM 6: BASARILI', 'YORDAM 6: BASARISIZ');
GO

PRINT N'--- 7) sp_HaberOkundu: ikinci çağrı sayacı değiştirmez';
BEGIN TRANSACTION;
DECLARE @Kisi INT = (SELECT KullaniciID FROM dbo.Kullanici WHERE KullaniciAdi = N'ayse'), @Once INT, @Bir INT, @Iki INT;
DECLARE @H BIGINT = (SELECT MIN(HaberID) FROM dbo.Haber h WHERE NOT EXISTS (SELECT 1 FROM dbo.OkumaGecmisi o WHERE o.HaberID = h.HaberID AND o.KullaniciID = @Kisi));
SELECT @Once = OkunmaSayisi FROM dbo.Haber WHERE HaberID = @H;
EXEC dbo.sp_HaberOkundu @KullaniciID = @Kisi, @HaberID = @H;
SELECT @Bir = OkunmaSayisi FROM dbo.Haber WHERE HaberID = @H;
EXEC dbo.sp_HaberOkundu @KullaniciID = @Kisi, @HaberID = @H;
SELECT @Iki = OkunmaSayisi FROM dbo.Haber WHERE HaberID = @H;
SELECT @Once AS Once, @Bir AS BirinciCagri, @Iki AS IkinciCagri;
PRINT IIF(@Bir = @Once + 1 AND @Iki = @Bir, 'YORDAM 7: BASARILI', 'YORDAM 7: BASARISIZ');
ROLLBACK TRANSACTION;
GO

-- 8 ve 9: yordamın döndürdüğü liste sayılabilsin diye geçici tabloya alınır.
CREATE TABLE #Liste (HaberID BIGINT, Baslik NVARCHAR(500), Ozet NVARCHAR(2000), Url NVARCHAR(1000), GorselUrl NVARCHAR(1000), YayinTarihi DATETIME2(0),
    EklenmeTarihi DATETIME2(0), OkunmaSayisi INT, KaynakID INT, KaynakAd NVARCHAR(100), KaynakDomain VARCHAR(253), Kategoriler NVARCHAR(MAX), ToplamSayi INT);
GO
PRINT N'--- 8) sp_HaberAra: büyük/küçük harf ve aksan fark etmez; % joker sayılmaz';
DECLARE @Buyuk INT, @Aksanli INT, @Yuzde INT;
INSERT #Liste EXEC dbo.sp_HaberAra @Metin = N'YAPAY ZEKA', @SayfaBoyutu = 100;
SELECT @Buyuk = COUNT(*) FROM #Liste;
TRUNCATE TABLE #Liste;
INSERT #Liste EXEC dbo.sp_HaberAra @Metin = N'yapay zekâ', @SayfaBoyutu = 100;
SELECT @Aksanli = COUNT(*) FROM #Liste;
TRUNCATE TABLE #Liste;
INSERT #Liste EXEC dbo.sp_HaberAra @Metin = N'yapay%', @SayfaBoyutu = 100;
SELECT @Yuzde = COUNT(*) FROM #Liste;
TRUNCATE TABLE #Liste;
SELECT @Buyuk AS BuyukHarfAksansiz, @Aksanli AS KucukHarfAksanli, @Yuzde AS YuzdeIsaretli;
PRINT IIF(@Buyuk > 0 AND @Buyuk = @Aksanli AND @Yuzde = 0, 'YORDAM 8: BASARILI', 'YORDAM 8: BASARISIZ');
GO

PRINT N'--- 9) sp_OkunmamisHaberler: okunan haber listeden düşer';
BEGIN TRANSACTION;
DECLARE @Kisi INT = (SELECT KullaniciID FROM dbo.Kullanici WHERE KullaniciAdi = N'ayse'), @Once INT, @Sonra INT, @H BIGINT;
INSERT #Liste EXEC dbo.sp_OkunmamisHaberler @KullaniciID = @Kisi, @SayfaBoyutu = 100;
SELECT @Once = COUNT(*), @H = MIN(HaberID) FROM #Liste;
DELETE #Liste;
EXEC dbo.sp_HaberOkundu @KullaniciID = @Kisi, @HaberID = @H;
INSERT #Liste EXEC dbo.sp_OkunmamisHaberler @KullaniciID = @Kisi, @SayfaBoyutu = 100;
SELECT @Sonra = COUNT(*) FROM #Liste;
SELECT @Once AS OnceOkunmamis, @Sonra AS BirHaberOkununca;
PRINT IIF(@Sonra = @Once - 1, 'YORDAM 9: BASARILI', 'YORDAM 9: BASARISIZ');
ROLLBACK TRANSACTION;
DROP TABLE #Liste;
GO

PRINT N'--- 10) sp_KategoriIstatistikleri: bütün kategoriler listelenir, sıra 1''den başlar';
CREATE TABLE #Ist (Kategori NVARCHAR(80), HaberSayisi INT, Sira BIGINT);
INSERT #Ist EXEC dbo.sp_KategoriIstatistikleri @Gun = 7;
SELECT TOP (5) Sira, Kategori, HaberSayisi FROM #Ist ORDER BY Sira, Kategori;
DECLARE @Tamam BIT = IIF((SELECT COUNT(*) FROM #Ist) = (SELECT COUNT(*) FROM dbo.Kategori) AND (SELECT MIN(Sira) FROM #Ist) = 1, 1, 0);
PRINT IIF(@Tamam = 1, 'YORDAM 10: BASARILI', 'YORDAM 10: BASARISIZ');
DROP TABLE #Ist;
GO

PRINT N'--- 11) sp_GunlukOzet: kategori başına en çok 3 haber';
CREATE TABLE #Ozet (Kategori NVARCHAR(80), Sira BIGINT, Baslik NVARCHAR(500), Url NVARCHAR(1000), OkunmaSayisi INT);
DECLARE @Gun DATE = (SELECT CAST(DATEADD(HOUR, 3, MAX(YayinTarihi)) AS DATE) FROM dbo.Haber);
INSERT #Ozet EXEC dbo.sp_GunlukOzet @Tarih = @Gun;
SELECT TOP (5) Kategori, Sira, LEFT(Baslik, 60) AS Baslik, OkunmaSayisi FROM #Ozet ORDER BY Kategori, Sira;
DECLARE @Satir INT, @EnCok INT;
SELECT @Satir = COUNT(*), @EnCok = MAX(Sira) FROM #Ozet;
PRINT IIF(@Satir > 0 AND @EnCok <= 3, 'YORDAM 11: BASARILI', 'YORDAM 11: BASARISIZ');
DROP TABLE #Ozet;
GO

PRINT N'--- 12) sp_TelegramKullaniciGetirVeyaOlustur: ilk çağrı oluşturur, ikinci aynı kullanıcıyı döndürür';
BEGIN TRANSACTION;
DECLARE @Bir INT, @Iki INT, @Hesap INT;
EXEC dbo.sp_TelegramKullaniciGetirVeyaOlustur @ChatID = 999000012, @KullaniciID = @Bir OUTPUT;
EXEC dbo.sp_TelegramKullaniciGetirVeyaOlustur @ChatID = 999000012, @KullaniciID = @Iki OUTPUT;
SELECT @Hesap = COUNT(*) FROM dbo.TelegramHesap WHERE TelegramChatID = 999000012;
SELECT IIF(@Bir = @Iki, N'aynı', N'FARKLI') AS Kullanici, @Hesap AS TelegramHesabi;
PRINT IIF(@Bir = @Iki AND @Hesap = 1, 'YORDAM 12: BASARILI', 'YORDAM 12: BASARISIZ');
ROLLBACK TRANSACTION;
GO

PRINT N'--- 13) sp_BaglamaKoduOlustur: yeni kod eskisini geçersiz kılar; yalnız Telegram kullanıcısına kod verilmez';
DECLARE @Web INT = (SELECT KullaniciID FROM dbo.Kullanici WHERE KullaniciAdi = N'ayse'), @Tg INT, @K1 CHAR(8), @K2 CHAR(8), @Son DATETIME2(0), @Dk INT, @Gecerli INT, @Hata INT = 0, @Mesaj NVARCHAR(2048);
BEGIN TRY
    BEGIN TRANSACTION;
    EXEC dbo.sp_BaglamaKoduOlustur @KullaniciID = @Web, @Kod = @K1 OUTPUT, @SonKullanma = @Son OUTPUT;
    EXEC dbo.sp_BaglamaKoduOlustur @KullaniciID = @Web, @Kod = @K2 OUTPUT, @SonKullanma = @Son OUTPUT;
    SELECT @Dk = DATEDIFF(MINUTE, OlusturmaZamani, SonKullanmaZamani) FROM dbo.HesapBaglamaKodu WHERE Kod = @K2;
    SELECT @Gecerli = COUNT(*) FROM dbo.HesapBaglamaKodu WHERE KullaniciID = @Web AND KullanilmaZamani IS NULL;
    EXEC dbo.sp_TelegramKullaniciGetirVeyaOlustur @ChatID = 999000013, @KullaniciID = @Tg OUTPUT;
    EXEC dbo.sp_BaglamaKoduOlustur @KullaniciID = @Tg, @Kod = @K1 OUTPUT, @SonKullanma = @Son OUTPUT;
END TRY
BEGIN CATCH
    SELECT @Hata = ERROR_NUMBER(), @Mesaj = ERROR_MESSAGE();
END CATCH;
IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
SELECT LEN(@K2) AS KodUzunlugu, @Dk AS GecerlilikDk, @Gecerli AS GecerliKod, @Hata AS TelegramKullanicisiHatasi, @Mesaj AS Mesaj;
PRINT IIF(LEN(@K2) = 8 AND @Dk = 10 AND @Gecerli = 1 AND @Hata = 50005, 'YORDAM 13: BASARILI', 'YORDAM 13: BASARISIZ');
GO

PRINT N'--- 14) sp_TelegramHesabiBagla: iki hesap birleşir; kullanılmış kod reddedilir';
DECLARE @Web INT, @Tg INT, @Kod CHAR(8), @Son DATETIME2(0), @Sonuc VARCHAR(15), @Ikinci VARCHAR(15), @Sohbet INT, @Eski INT, @Hata INT = 0, @Mesaj NVARCHAR(2048);
BEGIN TRY
    BEGIN TRANSACTION;
    INSERT dbo.Kullanici (KullaniciAdi, SifreHash, SifreTuz) VALUES (N'yordam_web', CRYPT_GEN_RANDOM(64), CRYPT_GEN_RANDOM(16));
    SET @Web = SCOPE_IDENTITY();
    EXEC dbo.sp_TelegramKullaniciGetirVeyaOlustur @ChatID = 999000014, @KullaniciID = @Tg OUTPUT;
    INSERT dbo.Sohbet (KullaniciID, Kanal) VALUES (@Tg, 'Telegram');
    EXEC dbo.sp_BaglamaKoduOlustur @KullaniciID = @Web, @Kod = @Kod OUTPUT, @SonKullanma = @Son OUTPUT;
    EXEC dbo.sp_TelegramHesabiBagla @ChatID = 999000014, @Kod = @Kod, @Sonuc = @Sonuc OUTPUT;
    SELECT @Sohbet = COUNT(*) FROM dbo.Sohbet WHERE KullaniciID = @Web;
    SELECT @Eski = COUNT(*) FROM dbo.Kullanici WHERE KullaniciID = @Tg;
    EXEC dbo.sp_TelegramHesabiBagla @ChatID = 999000014, @Kod = @Kod, @Sonuc = @Ikinci OUTPUT;
END TRY
BEGIN CATCH
    SELECT @Hata = ERROR_NUMBER(), @Mesaj = ERROR_MESSAGE();
END CATCH;
IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
SELECT @Sonuc AS IlkCagri, @Sohbet AS TasinanSohbet, @Eski AS EskiKullaniciKaldiMi, @Hata AS AyniKodHatasi, @Mesaj AS Mesaj;
PRINT IIF(@Sonuc = 'Birlestirildi' AND @Sohbet = 1 AND @Eski = 0 AND @Hata = 50012, 'YORDAM 14: BASARILI', 'YORDAM 14: BASARISIZ');
GO

PRINT N'--- 15) sp_TelegramBaglantisiniKaldir: bağlantı silinir, kullanıcı kalır';
BEGIN TRANSACTION;
DECLARE @Kisi INT = (SELECT KullaniciID FROM dbo.Kullanici WHERE KullaniciAdi = N'ayse'), @Once INT, @Sonra INT, @KisiVar INT;
IF NOT EXISTS (SELECT 1 FROM dbo.TelegramHesap WHERE KullaniciID = @Kisi)
    INSERT dbo.TelegramHesap (TelegramChatID, KullaniciID) VALUES (999000015, @Kisi);
SELECT @Once = COUNT(*) FROM dbo.TelegramHesap WHERE KullaniciID = @Kisi;
EXEC dbo.sp_TelegramBaglantisiniKaldir @KullaniciID = @Kisi;
SELECT @Sonra = COUNT(*) FROM dbo.TelegramHesap WHERE KullaniciID = @Kisi;
SELECT @KisiVar = COUNT(*) FROM dbo.Kullanici WHERE KullaniciID = @Kisi;
SELECT @Once AS OnceBaglanti, @Sonra AS SonraBaglanti, @KisiVar AS KullaniciDuruyor;
PRINT IIF(@Once = 1 AND @Sonra = 0 AND @KisiVar = 1, 'YORDAM 15: BASARILI', 'YORDAM 15: BASARISIZ');
ROLLBACK TRANSACTION;
GO

PRINT N'--- 16) sp_KullaniciSil: kullanıcı bağlı verisiyle silinir; son aktif yönetici silinemez';
DECLARE @Kisi INT, @Yonetici INT, @Kalan INT, @Sohbet INT, @Hata INT = 0, @Mesaj NVARCHAR(2048);
BEGIN TRY
    BEGIN TRANSACTION;
    INSERT dbo.Kullanici (KullaniciAdi) VALUES (N'yordam_silinecek');
    SET @Kisi = SCOPE_IDENTITY();
    INSERT dbo.Sohbet (KullaniciID, Kanal) VALUES (@Kisi, 'Web');
    EXEC dbo.sp_KullaniciSil @KullaniciID = @Kisi;
    SELECT @Kalan = COUNT(*) FROM dbo.Kullanici WHERE KullaniciID = @Kisi;
    SELECT @Sohbet = COUNT(*) FROM dbo.Sohbet WHERE KullaniciID = @Kisi;
    INSERT dbo.Kullanici (KullaniciAdi, SifreHash, SifreTuz, Rol) VALUES (N'yordam_yonetici', CRYPT_GEN_RANDOM(64), CRYPT_GEN_RANDOM(16), 'Admin');
    SET @Yonetici = SCOPE_IDENTITY();
    UPDATE dbo.Kullanici SET AktifMi = 0 WHERE Rol = 'Admin' AND KullaniciID <> @Yonetici;
    EXEC dbo.sp_KullaniciSil @KullaniciID = @Yonetici;
END TRY
BEGIN CATCH
    SELECT @Hata = ERROR_NUMBER(), @Mesaj = ERROR_MESSAGE();
END CATCH;
IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
SELECT @Kalan AS KullaniciKaldiMi, @Sohbet AS SohbetKaldiMi, @Hata AS SonYoneticiHatasi, @Mesaj AS Mesaj;
PRINT IIF(@Kalan = 0 AND @Sohbet = 0 AND @Hata = 50015, 'YORDAM 16: BASARILI', 'YORDAM 16: BASARISIZ');
GO

PRINT N'--- 17) sp_KategoriSil: haber "Diğer"e taşınır; "Diğer" silinemez';
DECLARE @Kat INT, @Diger INT = (SELECT KategoriID FROM dbo.Kategori WHERE Slug = 'diger'), @H BIGINT = (SELECT MIN(HaberID) FROM dbo.Haber),
        @Yeni VARCHAR(80), @Hata INT = 0, @Mesaj NVARCHAR(2048);
BEGIN TRY
    BEGIN TRANSACTION;
    INSERT dbo.Kategori (Ad, Slug) VALUES (N'Yordam Testi', 'yordam-testi');
    SET @Kat = SCOPE_IDENTITY();
    DELETE dbo.HaberKategori WHERE HaberID = @H;
    INSERT dbo.HaberKategori (HaberID, KategoriID, GuvenSkoru, AtamaYontemi) VALUES (@H, @Kat, 1, 'Manuel');
    EXEC dbo.sp_KategoriSil @KategoriID = @Kat;
    SELECT @Yeni = k.Slug FROM dbo.HaberKategori hk JOIN dbo.Kategori k ON k.KategoriID = hk.KategoriID WHERE hk.HaberID = @H;
    EXEC dbo.sp_KategoriSil @KategoriID = @Diger;
END TRY
BEGIN CATCH
    SELECT @Hata = ERROR_NUMBER(), @Mesaj = ERROR_MESSAGE();
END CATCH;
IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
SELECT @Yeni AS HaberinYeniKategorisi, @Hata AS DigerSilmeHatasi, @Mesaj AS Mesaj;
PRINT IIF(@Yeni = 'diger' AND @Hata = 50018, 'YORDAM 17: BASARILI', 'YORDAM 17: BASARISIZ');
GO

PRINT N'--- 18) sp_TaranacakKaynaklar: taranan kaynak, aralığı dolana kadar listeden çıkar';
CREATE TABLE #Sira (KaynakID INT, Ad NVARCHAR(100), RssUrl NVARCHAR(1000), Dil CHAR(2));
BEGIN TRANSACTION;
DECLARE @K INT, @T BIGINT, @L dbo.HaberListesiTipi, @Once INT, @Sonra INT;
INSERT dbo.Kaynak (Ad, AnaDomain, RssUrl, KaynakTuru, Dil) VALUES (N'Yordam Testi', 't18.teknohaber.test', N'https://t18.teknohaber.test/rss', 'RSS', 'tr');
SET @K = SCOPE_IDENTITY();
INSERT #Sira EXEC dbo.sp_TaranacakKaynaklar @EnFazla = 1000;
SELECT @Once = COUNT(*) FROM #Sira WHERE KaynakID = @K;
DELETE #Sira;
EXEC dbo.sp_TaramaKaydet @KaynakID = @K, @Haberler = @L, @TaramaID = @T OUTPUT;
INSERT #Sira EXEC dbo.sp_TaranacakKaynaklar @EnFazla = 1000;
SELECT @Sonra = COUNT(*) FROM #Sira WHERE KaynakID = @K;
SELECT @Once AS TaranmadanOnce, @Sonra AS TarandiktanSonra;
PRINT IIF(@Once = 1 AND @Sonra = 0, 'YORDAM 18: BASARILI', 'YORDAM 18: BASARISIZ');
ROLLBACK TRANSACTION;
DROP TABLE #Sira;
GO

PRINT N'--- 19) İlgi alanı güncelleme (yordam değil, uygulamanın KullaniciVerisi.cs içindeki transaction''ı): yarıda hata olursa eski seçim kalır';
DECLARE @Kisi INT = (SELECT KullaniciID FROM dbo.Kullanici WHERE KullaniciAdi = N'ayse'), @Once INT, @Icerde INT, @Sonra INT, @Yeni INT, @Hata INT = 0;
SELECT @Once = COUNT(*) FROM dbo.KullaniciIlgiAlani WHERE KullaniciID = @Kisi;
SET XACT_ABORT ON;
BEGIN TRY
    BEGIN TRANSACTION;
    DELETE dbo.KullaniciIlgiAlani WHERE KullaniciID = @Kisi;
    SELECT @Icerde = COUNT(*) FROM dbo.KullaniciIlgiAlani WHERE KullaniciID = @Kisi;
    INSERT dbo.KullaniciIlgiAlani (KullaniciID, KategoriID) VALUES (@Kisi, -1);   -- FOREIGN KEY ihlali
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    SET @Hata = ERROR_NUMBER();
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
END CATCH;
SET XACT_ABORT OFF;
SELECT @Sonra = COUNT(*) FROM dbo.KullaniciIlgiAlani WHERE KullaniciID = @Kisi;
-- Hatasız deneme: seçim tek kategoriyle değişir (deneme verisi dıştaki ROLLBACK ile geri alınır).
BEGIN TRANSACTION;
DELETE dbo.KullaniciIlgiAlani WHERE KullaniciID = @Kisi;
INSERT dbo.KullaniciIlgiAlani (KullaniciID, KategoriID) SELECT @Kisi, KategoriID FROM dbo.Kategori WHERE Slug = 'bilim';
SELECT @Yeni = COUNT(*) FROM dbo.KullaniciIlgiAlani WHERE KullaniciID = @Kisi;
ROLLBACK TRANSACTION;
SELECT @Once AS Once, @Icerde AS SildiktenSonra, @Hata AS Hata, @Sonra AS RollbackSonrasi, @Yeni AS HatasizDeneme;
PRINT IIF(@Once > 0 AND @Icerde = 0 AND @Hata = 547 AND @Sonra = @Once AND @Yeni = 1, 'ILGI ALANI 19: BASARILI', 'ILGI ALANI 19: BASARISIZ');
GO
SET NOEXEC OFF;
GO
