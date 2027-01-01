-- Gereksinim başına örnek işlem ve sorgular (G numaraları: docs/gereksinimler.md).
-- Veriyi değiştiren bloklar sonunda ROLLBACK yapar; script istenildiği kadar çalıştırılabilir.
-- Kurulumdan sonra çalıştırılır (SSMS'te önce TeknoHaberDB seçilir).
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
IF OBJECT_ID('dbo.vw_HaberDetay') IS NULL
BEGIN
    RAISERROR(N'Yanlış veritabanı: önce TeknoHaberDB seçilmeli.', 16, 1);
    SET NOEXEC ON;
END;
GO

PRINT N'--- G01 Kullanıcı yönetimi: INSERT, UPDATE, SELECT, DELETE';
BEGIN TRANSACTION;
INSERT dbo.Kullanici (KullaniciAdi, Eposta, SifreHash, SifreTuz, AdSoyad)
VALUES (N'ornek_uye', N'uye@teknohaber.test', CRYPT_GEN_RANDOM(64), CRYPT_GEN_RANDOM(16), N'Örnek Üye');
UPDATE dbo.Kullanici SET AdSoyad = N'Yeni Ad' WHERE KullaniciAdi = N'ornek_uye';
SELECT KullaniciID, KullaniciAdi, Eposta, AdSoyad, Rol, KayitTarihi FROM dbo.Kullanici ORDER BY KullaniciID;
DECLARE @Uye INT = (SELECT KullaniciID FROM dbo.Kullanici WHERE KullaniciAdi = N'ornek_uye');
EXEC dbo.sp_KullaniciSil @KullaniciID = @Uye;
SELECT COUNT(*) AS SilinenKullaniciKaldiMi FROM dbo.Kullanici WHERE KullaniciID = @Uye;
ROLLBACK TRANSACTION;
GO

PRINT N'--- G02 Kaynak yönetimi: ekleme, güncelleme, silme, dile göre GROUP BY';
BEGIN TRANSACTION;
INSERT dbo.Kaynak (Ad, AnaDomain, RssUrl, KaynakTuru, Dil) VALUES (N'Yeni Site', 'yeni.teknohaber.test', N'https://yeni.teknohaber.test/rss', 'RSS', 'tr');
UPDATE dbo.Kaynak SET TaramaAraligiDk = 15 WHERE AnaDomain = 'yeni.teknohaber.test';
SELECT Dil, KaynakTuru, COUNT(*) AS KaynakSayisi, AVG(1.0 * TaramaAraligiDk) AS OrtalamaAralikDk
FROM dbo.Kaynak WHERE AktifMi = 1
GROUP BY Dil, KaynakTuru ORDER BY Dil, KaynakTuru;
-- Haberi olmayan kaynak silinir; haberi olan silinmez, pasife alınır (trg_Kaynak_SilmeyiEngelle).
DELETE dbo.Kaynak WHERE AnaDomain IN ('yeni.teknohaber.test', 'gundem.teknohaber.test');
SELECT AnaDomain, AktifMi FROM dbo.Kaynak WHERE AnaDomain IN ('yeni.teknohaber.test', 'gundem.teknohaber.test');
ROLLBACK TRANSACTION;
GO

PRINT N'--- G03 Kategori ağacı (özyinelemeli CTE) ve anahtar kelime sayısı (alt sorgu)';
WITH agac AS (
    SELECT KategoriID, Ad, CAST(Ad AS NVARCHAR(400)) AS Yol, 0 AS Seviye FROM dbo.Kategori WHERE UstKategoriID IS NULL
    UNION ALL
    SELECT k.KategoriID, k.Ad, CAST(a.Yol + N' > ' + k.Ad AS NVARCHAR(400)), a.Seviye + 1
    FROM dbo.Kategori k JOIN agac a ON a.KategoriID = k.UstKategoriID
)
SELECT Yol, Seviye, (SELECT COUNT(*) FROM dbo.AnahtarKelime ak WHERE ak.KategoriID = agac.KategoriID) AS KelimeSayisi
FROM agac ORDER BY Yol;
GO

PRINT N'--- G03 ek: kategori ve anahtar kelime ekleme, güncelleme, silme';
BEGIN TRANSACTION;
DECLARE @Ust INT, @Alt INT, @Haber BIGINT = (SELECT MIN(HaberID) FROM dbo.Haber);
INSERT dbo.Kategori (Ad, Slug, Aciklama) VALUES (N'Örnek Üst', 'ornek-ust', N'Deneme kategorisi');
SET @Ust = SCOPE_IDENTITY();
INSERT dbo.Kategori (Ad, Slug, UstKategoriID) VALUES (N'Örnek Alt', 'ornek-alt', @Ust);
SET @Alt = SCOPE_IDENTITY();
UPDATE dbo.Kategori SET Ad = N'Örnek Üst (yeni ad)' WHERE KategoriID = @Ust;

INSERT dbo.AnahtarKelime (KategoriID, Kelime, Agirlik) VALUES (@Ust, N'deneme', 1.00), (@Ust, N'örnek', 0.50);
UPDATE dbo.AnahtarKelime SET Agirlik = 2.00 WHERE KategoriID = @Ust AND Kelime = N'deneme';
DELETE dbo.AnahtarKelime WHERE KategoriID = @Ust AND Kelime = N'örnek';
SELECT k.Ad, ak.Kelime, ak.Agirlik FROM dbo.Kategori k JOIN dbo.AnahtarKelime ak ON ak.KategoriID = k.KategoriID WHERE k.KategoriID = @Ust;

-- Haberin tek kategorisi silinecek kategori olsun: sp_KategoriSil haberi "Diğer"e, alt kategoriyi bir üste taşır.
DELETE dbo.HaberKategori WHERE HaberID = @Haber;
INSERT dbo.HaberKategori (HaberID, KategoriID, GuvenSkoru, AtamaYontemi) VALUES (@Haber, @Ust, 1.00, 'Manuel');
SELECT N'önce' AS An, k.Slug AS HaberinKategorisi, (SELECT UstKategoriID FROM dbo.Kategori WHERE KategoriID = @Alt) AS AltKategorininUstu
FROM dbo.HaberKategori hk JOIN dbo.Kategori k ON k.KategoriID = hk.KategoriID WHERE hk.HaberID = @Haber;
EXEC dbo.sp_KategoriSil @KategoriID = @Ust;
SELECT N'sonra' AS An, k.Slug AS HaberinKategorisi, (SELECT UstKategoriID FROM dbo.Kategori WHERE KategoriID = @Alt) AS AltKategorininUstu
FROM dbo.HaberKategori hk JOIN dbo.Kategori k ON k.KategoriID = hk.KategoriID WHERE hk.HaberID = @Haber;
ROLLBACK TRANSACTION;
GO

PRINT N'--- G04 Haber toplama: aynı haber ikinci kez eklenmez';
BEGIN TRANSACTION;
DECLARE @Kaynak INT = (SELECT KaynakID FROM dbo.Kaynak WHERE AnaDomain = 'gundem.teknohaber.test'), @ID BIGINT, @Sonuc VARCHAR(12);
EXEC dbo.sp_HaberEkle @KaynakID = @Kaynak, @Baslik = N'Deneme haberi', @Url = N'https://gundem.teknohaber.test/deneme/1', @HaberID = @ID OUTPUT, @Sonuc = @Sonuc OUTPUT;
SELECT 1 AS Cagri, @ID AS HaberID, @Sonuc AS Sonuc;
EXEC dbo.sp_HaberEkle @KaynakID = @Kaynak, @Baslik = N'Başka başlık', @Url = N'https://gundem.teknohaber.test/deneme/1', @HaberID = @ID OUTPUT, @Sonuc = @Sonuc OUTPUT;
SELECT 2 AS Cagri, @ID AS HaberID, @Sonuc AS Sonuc;
EXEC dbo.sp_HaberEkle @KaynakID = @Kaynak, @Baslik = N'DENEME HABERİ!', @Url = N'https://gundem.teknohaber.test/deneme/2', @HaberID = @ID OUTPUT, @Sonuc = @Sonuc OUTPUT;
SELECT 3 AS Cagri, @ID AS HaberID, @Sonuc AS Sonuc;
ROLLBACK TRANSACTION;
GO

PRINT N'--- G05 Otomatik kategorileme: birden çok kategoriye giren haberler (JOIN, GROUP BY, HAVING)';
SELECT h.HaberID, h.Baslik, COUNT(*) AS KategoriSayisi, MAX(hk.GuvenSkoru) AS EnYuksekSkor
FROM dbo.Haber h
JOIN dbo.HaberKategori hk ON hk.HaberID = h.HaberID
GROUP BY h.HaberID, h.Baslik
HAVING COUNT(*) > 1
ORDER BY KategoriSayisi DESC, h.HaberID;
GO

PRINT N'--- G06 Haber arama: metin, üst kategori ve tarih süzgeci';
EXEC dbo.sp_HaberAra @Metin = N'YAPAY ZEKA', @SayfaBoyutu = 5;
DECLARE @Mobil INT = (SELECT KategoriID FROM dbo.Kategori WHERE Slug = 'mobil'), @Once DATETIME2(0) = DATEADD(DAY, -15, SYSUTCDATETIME());
EXEC dbo.sp_HaberAra @KategoriID = @Mobil, @Baslangic = @Once, @SayfaBoyutu = 5;
GO

PRINT N'--- G07 Okundu işaretleme: sayacı tetikleyici artırır';
BEGIN TRANSACTION;
DECLARE @Kisi INT = (SELECT KullaniciID FROM dbo.Kullanici WHERE KullaniciAdi = N'ayse');
DECLARE @Haber BIGINT = (SELECT TOP (1) HaberID FROM dbo.Haber h
                         WHERE NOT EXISTS (SELECT 1 FROM dbo.OkumaGecmisi o WHERE o.HaberID = h.HaberID AND o.KullaniciID = @Kisi)
                         ORDER BY HaberID);
SELECT N'önce' AS An, OkunmaSayisi FROM dbo.Haber WHERE HaberID = @Haber;
EXEC dbo.sp_HaberOkundu @KullaniciID = @Kisi, @HaberID = @Haber, @Kanal = 'Web';
SELECT N'sonra' AS An, OkunmaSayisi FROM dbo.Haber WHERE HaberID = @Haber;
ROLLBACK TRANSACTION;
GO

PRINT N'--- G08 Kaydedilen haberler (üç tablo JOIN)';
SELECT k.KullaniciAdi, h.Baslik, kh.Notu, kh.KayitTarihi
FROM dbo.KayitliHaber kh
JOIN dbo.Kullanici k ON k.KullaniciID = kh.KullaniciID
JOIN dbo.Haber h ON h.HaberID = kh.HaberID
ORDER BY k.KullaniciAdi, kh.KayitTarihi DESC;
GO

PRINT N'--- G08 ek: haberi notla kaydetme, notu değiştirme, kaydı kaldırma';
BEGIN TRANSACTION;
DECLARE @Kisi INT = (SELECT KullaniciID FROM dbo.Kullanici WHERE KullaniciAdi = N'ayse');
DECLARE @Haber BIGINT = (SELECT TOP (1) HaberID FROM dbo.Haber h
                         WHERE NOT EXISTS (SELECT 1 FROM dbo.KayitliHaber kh WHERE kh.HaberID = h.HaberID AND kh.KullaniciID = @Kisi)
                         ORDER BY HaberID);
INSERT dbo.KayitliHaber (KullaniciID, HaberID, Notu) VALUES (@Kisi, @Haber, N'Akşam okuyacağım');
SELECT N'kaydedildi' AS An, HaberID, Notu FROM dbo.KayitliHaber WHERE KullaniciID = @Kisi AND HaberID = @Haber;
UPDATE dbo.KayitliHaber SET Notu = N'Okudum, sunumda kullanacağım' WHERE KullaniciID = @Kisi AND HaberID = @Haber;
SELECT N'not değişti' AS An, HaberID, Notu FROM dbo.KayitliHaber WHERE KullaniciID = @Kisi AND HaberID = @Haber;
DELETE dbo.KayitliHaber WHERE KullaniciID = @Kisi AND HaberID = @Haber;
SELECT COUNT(*) AS KayitKaldiMi FROM dbo.KayitliHaber WHERE KullaniciID = @Kisi AND HaberID = @Haber;
ROLLBACK TRANSACTION;
GO

PRINT N'--- G09 Kişisel akış: okunmamış haberler, ilgi alanları önce';
DECLARE @Kisi INT = (SELECT KullaniciID FROM dbo.Kullanici WHERE KullaniciAdi = N'ayse');
SELECT k.Ad AS IlgiAlani FROM dbo.KullaniciIlgiAlani i JOIN dbo.Kategori k ON k.KategoriID = i.KategoriID WHERE i.KullaniciID = @Kisi;
EXEC dbo.sp_OkunmamisHaberler @KullaniciID = @Kisi, @SayfaBoyutu = 10;
GO

PRINT N'--- G09 ek: ilgi alanı seçme; seçim değişince akışın sırası da değişir';
BEGIN TRANSACTION;
DECLARE @Kisi INT = (SELECT KullaniciID FROM dbo.Kullanici WHERE KullaniciAdi = N'ayse');
DELETE dbo.KullaniciIlgiAlani WHERE KullaniciID = @Kisi;
INSERT dbo.KullaniciIlgiAlani (KullaniciID, KategoriID) SELECT @Kisi, KategoriID FROM dbo.Kategori WHERE Slug IN ('bilim', 'donanim');
SELECT k.Ad AS YeniIlgiAlani FROM dbo.KullaniciIlgiAlani i JOIN dbo.Kategori k ON k.KategoriID = i.KategoriID WHERE i.KullaniciID = @Kisi;
EXEC dbo.sp_OkunmamisHaberler @KullaniciID = @Kisi, @SayfaBoyutu = 10;
ROLLBACK TRANSACTION;
GO

PRINT N'--- G10 Sohbetler: web ve Telegram, her sohbetin son mesajı (OUTER APPLY)';
SELECT k.KullaniciAdi, s.Kanal, s.Baslik, s.SonMesajTarihi, son.Rol, son.Icerik
FROM dbo.Sohbet s
JOIN dbo.Kullanici k ON k.KullaniciID = s.KullaniciID
OUTER APPLY (SELECT TOP (1) Rol, Icerik FROM dbo.Mesaj m WHERE m.SohbetID = s.SohbetID ORDER BY m.GonderimTarihi DESC, m.MesajID DESC) son
ORDER BY s.SonMesajTarihi DESC;
GO

PRINT N'--- G10 ek: sohbet başlatma ve mesaj ekleme; son mesaj tarihini tetikleyici yazar';
BEGIN TRANSACTION;
DECLARE @Sohbet BIGINT;
INSERT dbo.Sohbet (KullaniciID, Kanal, Baslik) SELECT KullaniciID, 'Web', N'Örnek sohbet' FROM dbo.Kullanici WHERE KullaniciAdi = N'ayse';
SET @Sohbet = SCOPE_IDENTITY();
SELECT N'önce' AS An, Baslik, SonMesajTarihi FROM dbo.Sohbet WHERE SohbetID = @Sohbet;
INSERT dbo.Mesaj (SohbetID, Rol, Icerik) VALUES (@Sohbet, 'user', N'Bugün robotik alanında ne oldu?');
INSERT dbo.Mesaj (SohbetID, Rol, Icerik, KullanilanModel) VALUES (@Sohbet, 'assistant', N'Üç yeni haber buldum.', 'ornek-model');
SELECT N'sonra' AS An, Baslik, SonMesajTarihi FROM dbo.Sohbet WHERE SohbetID = @Sohbet;
SELECT Rol, Icerik, GonderimTarihi FROM dbo.Mesaj WHERE SohbetID = @Sohbet ORDER BY MesajID;
ROLLBACK TRANSACTION;
GO

PRINT N'--- G11 Agent araştırmaları: süre, araç çağrısı ve sonuç sayısı';
SELECT a.Sorgu, a.Durum, a.KullanilanSaglayici, DATEDIFF(SECOND, a.BaslangicZamani, a.BitisZamani) AS SureSn,
       (SELECT COUNT(*) FROM dbo.AracCagrisi c WHERE c.ArastirmaID = a.ArastirmaID) AS AracCagrisi,
       (SELECT COUNT(*) FROM dbo.ArastirmaSonuc r WHERE r.ArastirmaID = a.ArastirmaID) AS BulunanHaber,
       a.HataMesaji
FROM dbo.AgentArastirma a ORDER BY a.ArastirmaID;
GO

PRINT N'--- G11 ek: araştırma açma, araç çağrısını ve bulunan haberleri kaydetme';
BEGIN TRANSACTION;
DECLARE @Arastirma BIGINT, @Bulunan dbo.HaberListesiTipi;
INSERT dbo.AgentArastirma (SohbetID, Sorgu) SELECT MIN(SohbetID), N'robotik haberleri' FROM dbo.Sohbet;
SET @Arastirma = SCOPE_IDENTITY();
INSERT dbo.AracCagrisi (ArastirmaID, AracAdi, Parametreler, SonucOzeti, Basarili)
VALUES (@Arastirma, 'internette_ara', N'{"sorgu":"robotik"}', N'2 sonuç', 1);
INSERT @Bulunan (Sira, Baslik, Url, KaynakAd, KaynakDomain) VALUES
(1, N'Örnek robot haberi', N'https://bulgu.teknohaber.test/1', N'Örnek Bulgu Sitesi', 'bulgu.teknohaber.test'),
(2, N'Örnek uzay haberi',  N'https://bulgu.teknohaber.test/2', N'Örnek Bulgu Sitesi', 'bulgu.teknohaber.test');
EXEC dbo.sp_ArastirmaSonucKaydet @ArastirmaID = @Arastirma, @Haberler = @Bulunan, @Saglayici = 'Groq';
SELECT a.Sorgu, a.Durum, r.Sira, h.Baslik, k.Ad AS Kaynak, k.KaynakTuru
FROM dbo.AgentArastirma a
JOIN dbo.ArastirmaSonuc r ON r.ArastirmaID = a.ArastirmaID
JOIN dbo.Haber h ON h.HaberID = r.HaberID
JOIN dbo.Kaynak k ON k.KaynakID = h.KaynakID
WHERE a.ArastirmaID = @Arastirma ORDER BY r.Sira;
ROLLBACK TRANSACTION;
GO

PRINT N'--- G12 Telegram: ilk mesajda kullanıcı oluşur, ikincide aynı kullanıcı döner';
BEGIN TRANSACTION;
DECLARE @Bir INT, @Iki INT;
EXEC dbo.sp_TelegramKullaniciGetirVeyaOlustur @ChatID = 999000001, @TelegramKullaniciAdi = N'deneme', @KullaniciID = @Bir OUTPUT;
EXEC dbo.sp_TelegramKullaniciGetirVeyaOlustur @ChatID = 999000001, @TelegramKullaniciAdi = N'deneme', @KullaniciID = @Iki OUTPUT;
SELECT @Bir AS IlkCagri, @Iki AS IkinciCagri, IIF(@Bir = @Iki, N'aynı kullanıcı', N'FARKLI') AS Sonuc;
ROLLBACK TRANSACTION;
GO

PRINT N'--- G13 Telegram hesabını web hesabına bağlama, birleştirme ve bağlantıyı kaldırma';
BEGIN TRANSACTION;
DECLARE @Web INT = (SELECT KullaniciID FROM dbo.Kullanici WHERE KullaniciAdi = N'ayse'), @Kod CHAR(8), @Son DATETIME2(0), @Sonuc VARCHAR(15);
SELECT N'önce' AS An, (SELECT COUNT(*) FROM dbo.Kullanici) AS Kullanici, (SELECT COUNT(*) FROM dbo.Sohbet WHERE KullaniciID = @Web) AS WebKullanicisininSohbeti;
EXEC dbo.sp_BaglamaKoduOlustur @KullaniciID = @Web, @Kod = @Kod OUTPUT, @SonKullanma = @Son OUTPUT;
EXEC dbo.sp_TelegramHesabiBagla @ChatID = 100000001, @Kod = @Kod, @Sonuc = @Sonuc OUTPUT;
SELECT N'sonra' AS An, (SELECT COUNT(*) FROM dbo.Kullanici) AS Kullanici, (SELECT COUNT(*) FROM dbo.Sohbet WHERE KullaniciID = @Web) AS WebKullanicisininSohbeti, @Sonuc AS Sonuc;
-- Bağlantı kaldırılınca Telegram hesabı silinir; taşınan sohbetler web hesabında kalır.
EXEC dbo.sp_TelegramBaglantisiniKaldir @KullaniciID = @Web;
SELECT N'bağlantı kaldırıldı' AS An, (SELECT COUNT(*) FROM dbo.TelegramHesap WHERE KullaniciID = @Web) AS TelegramHesabi,
       (SELECT COUNT(*) FROM dbo.Sohbet WHERE KullaniciID = @Web) AS WebKullanicisininSohbeti;
ROLLBACK TRANSACTION;
GO

PRINT N'--- G14 Raporlar: kategori istatistikleri (RANK) ve görünüm';
EXEC dbo.sp_KategoriIstatistikleri @Gun = 7;
SELECT * FROM dbo.vw_KategoriIstatistik WHERE HaberSayisi > (SELECT AVG(1.0 * HaberSayisi) FROM dbo.vw_KategoriIstatistik) ORDER BY HaberSayisi DESC;
GO

PRINT N'--- G15 Kaynak sağlığı: taranacak kaynaklar, görünüm ve art arda hata veren kaynağın pasife alınması';
BEGIN TRANSACTION;
DECLARE @K INT = (SELECT KaynakID FROM dbo.Kaynak WHERE AnaDomain = 'gundem.teknohaber.test'), @Pasif BIT;
EXEC dbo.sp_TaranacakKaynaklar @EnFazla = 5;
EXEC dbo.sp_TaramaHataKaydet @KaynakID = @K, @HataMesaji = N'Zaman aşımı', @PasifeAlindi = @Pasif OUTPUT;
EXEC dbo.sp_TaramaHataKaydet @KaynakID = @K, @HataMesaji = N'Zaman aşımı', @PasifeAlindi = @Pasif OUTPUT;
EXEC dbo.sp_TaramaHataKaydet @KaynakID = @K, @HataMesaji = N'Zaman aşımı', @PasifeAlindi = @Pasif OUTPUT;
SELECT Ad, AktifMi, SonDurum, TaramaSayisi, BasariOrani FROM dbo.vw_KaynakSaglik WHERE TaramaSayisi > 0 ORDER BY BasariOrani;
ROLLBACK TRANSACTION;
GO

PRINT N'--- G16 Günlük özet: kategori başına en çok okunan 3 haber (ROW_NUMBER)';
EXEC dbo.sp_GunlukOzet;
GO
PRINT N'--- G16 ek: günlük haber sayısı ve birikimli toplam (pencere fonksiyonu)';
SELECT g.Gun, g.HaberSayisi, SUM(g.HaberSayisi) OVER (ORDER BY g.Gun ROWS UNBOUNDED PRECEDING) AS Birikimli
FROM (SELECT CAST(YayinTarihi AS DATE) AS Gun, COUNT(*) AS HaberSayisi FROM dbo.Haber WHERE YayinTarihi IS NOT NULL GROUP BY CAST(YayinTarihi AS DATE)) g
ORDER BY g.Gun;
GO
SET NOEXEC OFF;
GO
