-- Transaction (COMMIT / ROLLBACK) test senaryoları.
-- Her senaryo önce ve sonra satır sayılarını gösterir, beklenenle karşılaştırır ve tek satır sonuç yazar.
-- Script kendi deneme verisini kurar ve temizler; istenildiği kadar çalıştırılabilir.
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
IF OBJECT_ID('dbo.sp_TaramaKaydet') IS NULL
BEGIN
    RAISERROR(N'Yanlış veritabanı: önce TeknoHaberDB seçilmeli.', 16, 1);
    SET NOEXEC ON;
END;
DROP PROCEDURE IF EXISTS #Temizle;
DROP PROCEDURE IF EXISTS #Sayim;
GO

-- Deneme verisini siler: "txtest" kullanıcıları, 99900000x Telegram hesapları, *.txtest.test kaynakları.
CREATE PROCEDURE #Temizle
AS
BEGIN
    SET NOCOUNT ON;
    DELETE dbo.Kullanici
    WHERE KullaniciAdi LIKE N'txtest%'
       OR KullaniciID IN (SELECT KullaniciID FROM dbo.TelegramHesap WHERE TelegramChatID BETWEEN 999000001 AND 999000009);
    DELETE h FROM dbo.Haber h JOIN dbo.Kaynak k ON k.KaynakID = h.KaynakID WHERE k.AnaDomain LIKE '%.txtest.test';
    DELETE dbo.Kaynak WHERE AnaDomain LIKE '%.txtest.test';
END;
GO

CREATE PROCEDURE #Sayim @An NVARCHAR(10)
AS
SELECT @An AS An,
       (SELECT COUNT(*) FROM dbo.Haber)          AS Haber,
       (SELECT COUNT(*) FROM dbo.HaberKategori)  AS HaberKategori,
       (SELECT COUNT(*) FROM dbo.Kaynak)         AS Kaynak,
       (SELECT COUNT(*) FROM dbo.ArastirmaSonuc) AS ArastirmaSonuc,
       (SELECT COUNT(*) FROM dbo.Kullanici)      AS Kullanici,
       (SELECT COUNT(*) FROM dbo.TelegramHesap)  AS TelegramHesap;
GO

PRINT N'=== SENARYO 1: Başarılı tarama, COMMIT. 5 haber ve kategorileri birlikte kaydedilir.';
EXEC #Temizle;
DECLARE @Kaynak INT, @Tarama BIGINT, @H0 INT, @HK0 INT, @Liste dbo.HaberListesiTipi;
INSERT dbo.Kaynak (Ad, AnaDomain, KaynakTuru) VALUES (N'TX Test', 's1.txtest.test', 'Manuel');
SET @Kaynak = SCOPE_IDENTITY();
SELECT @H0 = COUNT(*) FROM dbo.Haber;
SELECT @HK0 = COUNT(*) FROM dbo.HaberKategori;
INSERT @Liste (Sira, Baslik, Url) VALUES
(1, N'TX deneme robot',  N'https://s1.txtest.test/1'), (2, N'TX deneme uzay',    N'https://s1.txtest.test/2'),
(3, N'TX deneme oyun',   N'https://s1.txtest.test/3'), (4, N'TX deneme yazılım', N'https://s1.txtest.test/4'),
(5, N'TX deneme tablet', N'https://s1.txtest.test/5');
EXEC #Sayim N'önce';
EXEC dbo.sp_TaramaKaydet @KaynakID = @Kaynak, @Haberler = @Liste, @TaramaID = @Tarama OUTPUT;
EXEC #Sayim N'sonra';
SELECT Durum, BulunanSayisi, EklenenSayisi, HataliSayisi FROM dbo.TaramaKaydi WHERE TaramaID = @Tarama;
DECLARE @Mesaj VARCHAR(40) = IIF((SELECT COUNT(*) FROM dbo.Haber) = @H0 + 5 AND (SELECT COUNT(*) FROM dbo.HaberKategori) >= @HK0 + 5
          AND EXISTS (SELECT 1 FROM dbo.TaramaKaydi WHERE TaramaID = @Tarama AND Durum = 'Basarili' AND EklenenSayisi = 5),
          'SENARYO 1: BASARILI', 'SENARYO 1: BASARISIZ');
PRINT @Mesaj;
EXEC #Temizle;
GO

PRINT N'=== SENARYO 2: Agent araştırması, 3. haberde hata, ROLLBACK. İlk iki haber de geri alınır.';
EXEC #Temizle;
DECLARE @Kisi INT, @Sohbet BIGINT, @Arastirma BIGINT, @H0 INT, @K0 INT, @R0 INT, @Hata INT = 0, @Liste dbo.HaberListesiTipi;
INSERT dbo.Kullanici (KullaniciAdi) VALUES (N'txtest2');
SET @Kisi = SCOPE_IDENTITY();
INSERT dbo.Sohbet (KullaniciID, Kanal) VALUES (@Kisi, 'Web');
SET @Sohbet = SCOPE_IDENTITY();
INSERT dbo.AgentArastirma (SohbetID, Sorgu) VALUES (@Sohbet, N'deneme');
SET @Arastirma = SCOPE_IDENTITY();
SELECT @H0 = COUNT(*) FROM dbo.Haber;
SELECT @K0 = COUNT(*) FROM dbo.Kaynak;
SELECT @R0 = COUNT(*) FROM dbo.ArastirmaSonuc;
INSERT @Liste (Sira, Baslik, Url, KaynakAd, KaynakDomain) VALUES
(1, N'TX birinci',  N'https://s2.txtest.test/1', N'TX Test', 's2.txtest.test'),
(2, N'TX ikinci',   N'https://s2.txtest.test/2', N'TX Test', 's2.txtest.test'),
(3, N'TX üçüncü',   N'ftp://s2.txtest.test/3',   N'TX Test', 's2.txtest.test'),   -- CK_Haber_Url ihlali
(4, N'TX dördüncü', N'https://s2.txtest.test/4', N'TX Test', 's2.txtest.test');
EXEC #Sayim N'önce';
BEGIN TRY
    EXEC dbo.sp_ArastirmaSonucKaydet @ArastirmaID = @Arastirma, @Haberler = @Liste, @Saglayici = 'Gemini';
END TRY
BEGIN CATCH
    SET @Hata = ERROR_NUMBER();
    PRINT CONCAT(N'Beklenen hata yakalandı: ', @Hata, N' - ', ERROR_MESSAGE());
END CATCH;
EXEC #Sayim N'sonra';
SELECT Durum, HataMesaji FROM dbo.AgentArastirma WHERE ArastirmaID = @Arastirma;
DECLARE @Mesaj VARCHAR(40) = IIF(@Hata = 547 AND (SELECT COUNT(*) FROM dbo.Haber) = @H0 AND (SELECT COUNT(*) FROM dbo.Kaynak) = @K0
          AND (SELECT COUNT(*) FROM dbo.ArastirmaSonuc) = @R0
          AND EXISTS (SELECT 1 FROM dbo.AgentArastirma WHERE ArastirmaID = @Arastirma AND Durum = 'Hata'),
          'SENARYO 2: BASARILI', 'SENARYO 2: BASARISIZ');
PRINT @Mesaj;
EXEC #Temizle;
GO

PRINT N'=== SENARYO 3: Kullanıcı eklendi ama Telegram hesabı eklenemedi, ROLLBACK. Kullanıcı da geri alınır.';
EXEC #Temizle;
DECLARE @Ilk INT, @Hata INT = 0, @KisiIcerde INT;
EXEC dbo.sp_TelegramKullaniciGetirVeyaOlustur @ChatID = 999000003, @KullaniciID = @Ilk OUTPUT;
EXEC #Sayim N'önce';
BEGIN TRY
    BEGIN TRANSACTION;
    INSERT dbo.Kullanici (KullaniciAdi) VALUES (N'txtest3');
    SELECT @KisiIcerde = COUNT(*) FROM dbo.Kullanici WHERE KullaniciAdi = N'txtest3';
    PRINT CONCAT(N'Transaction içinde txtest3 satırı: ', @KisiIcerde);
    INSERT dbo.TelegramHesap (TelegramChatID, KullaniciID) VALUES (999000003, SCOPE_IDENTITY());   -- PRIMARY KEY ihlali
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    SET @Hata = ERROR_NUMBER();
    PRINT CONCAT(N'Beklenen hata yakalandı: ', @Hata, N' - ', ERROR_MESSAGE());
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
END CATCH;
EXEC #Sayim N'sonra';
DECLARE @Mesaj VARCHAR(40) = IIF(@Hata = 2627 AND @KisiIcerde = 1 AND NOT EXISTS (SELECT 1 FROM dbo.Kullanici WHERE KullaniciAdi = N'txtest3'),
          'SENARYO 3: BASARILI', 'SENARYO 3: BASARISIZ');
PRINT @Mesaj;
EXEC #Temizle;
GO

PRINT N'=== SENARYO 4: SAVEPOINT. 3 haberden yalnız bozuk olan geri alınır, diğer ikisi COMMIT edilir.';
EXEC #Temizle;
DECLARE @Kaynak INT, @Tarama BIGINT, @H0 INT, @Liste dbo.HaberListesiTipi;
INSERT dbo.Kaynak (Ad, AnaDomain, KaynakTuru) VALUES (N'TX Test', 's4.txtest.test', 'Manuel');
SET @Kaynak = SCOPE_IDENTITY();
SELECT @H0 = COUNT(*) FROM dbo.Haber;
INSERT @Liste (Sira, Baslik, Url) VALUES
(1, N'TX sağlam bir', N'https://s4.txtest.test/1'),
(2, N'TX bozuk',      N'ftp://s4.txtest.test/2'),     -- CK_Haber_Url ihlali
(3, N'TX sağlam iki', N'https://s4.txtest.test/3');
EXEC #Sayim N'önce';
EXEC dbo.sp_TaramaKaydet @KaynakID = @Kaynak, @Haberler = @Liste, @TaramaID = @Tarama OUTPUT;
EXEC #Sayim N'sonra';
SELECT Durum, BulunanSayisi, EklenenSayisi, HataliSayisi, HataMesaji FROM dbo.TaramaKaydi WHERE TaramaID = @Tarama;
DECLARE @Mesaj VARCHAR(40) = IIF((SELECT COUNT(*) FROM dbo.Haber) = @H0 + 2 AND NOT EXISTS (SELECT 1 FROM dbo.Haber WHERE Baslik = N'TX bozuk')
          AND EXISTS (SELECT 1 FROM dbo.TaramaKaydi WHERE TaramaID = @Tarama AND EklenenSayisi = 2 AND HataliSayisi = 1),
          'SENARYO 4: BASARILI', 'SENARYO 4: BASARISIZ');
PRINT @Mesaj;
EXEC #Temizle;
GO

PRINT N'=== SENARYO 5: Hesap birleştirme ortasında hata, ROLLBACK. Taşınan sohbet eski sahibine döner.';
EXEC #Temizle;
DECLARE @Web INT, @Tg INT, @Kod CHAR(8), @Son DATETIME2(0), @Sonuc VARCHAR(15), @Hata INT = 0;
INSERT dbo.Kullanici (KullaniciAdi, SifreHash, SifreTuz) VALUES (N'txtest5', CRYPT_GEN_RANDOM(64), CRYPT_GEN_RANDOM(16));
SET @Web = SCOPE_IDENTITY();
EXEC dbo.sp_TelegramKullaniciGetirVeyaOlustur @ChatID = 999000005, @KullaniciID = @Tg OUTPUT;
INSERT dbo.Sohbet (KullaniciID, Kanal) VALUES (@Tg, 'Telegram');
INSERT dbo.OkumaGecmisi (KullaniciID, HaberID, Kanal) SELECT TOP (3) @Tg, HaberID, 'Telegram' FROM dbo.Haber ORDER BY HaberID;
EXEC dbo.sp_BaglamaKoduOlustur @KullaniciID = @Web, @Kod = @Kod OUTPUT, @SonKullanma = @Son OUTPUT;

SELECT N'önce' AS An, k.KullaniciAdi, (SELECT COUNT(*) FROM dbo.Sohbet WHERE KullaniciID = k.KullaniciID) AS Sohbet,
       (SELECT COUNT(*) FROM dbo.OkumaGecmisi WHERE KullaniciID = k.KullaniciID) AS Okuma,
       (SELECT COUNT(*) FROM dbo.TelegramHesap WHERE KullaniciID = k.KullaniciID) AS Telegram
FROM dbo.Kullanici k WHERE k.KullaniciID IN (@Web, @Tg);
BEGIN TRY
    -- @TestHataAdimi = 1: sohbetler taşındıktan sonra yordam bilerek hata üretir.
    EXEC dbo.sp_TelegramHesabiBagla @ChatID = 999000005, @Kod = @Kod, @TestHataAdimi = 1, @Sonuc = @Sonuc OUTPUT;
END TRY
BEGIN CATCH
    SET @Hata = ERROR_NUMBER();
    PRINT CONCAT(N'Beklenen hata yakalandı: ', @Hata, N' - ', ERROR_MESSAGE());
END CATCH;
SELECT N'sonra' AS An, k.KullaniciAdi, (SELECT COUNT(*) FROM dbo.Sohbet WHERE KullaniciID = k.KullaniciID) AS Sohbet,
       (SELECT COUNT(*) FROM dbo.OkumaGecmisi WHERE KullaniciID = k.KullaniciID) AS Okuma,
       (SELECT COUNT(*) FROM dbo.TelegramHesap WHERE KullaniciID = k.KullaniciID) AS Telegram
FROM dbo.Kullanici k WHERE k.KullaniciID IN (@Web, @Tg);

DECLARE @GeriAlindi BIT = IIF(@Hata = 50099
    AND (SELECT COUNT(*) FROM dbo.Sohbet WHERE KullaniciID = @Tg) = 1
    AND (SELECT COUNT(*) FROM dbo.OkumaGecmisi WHERE KullaniciID = @Tg) = 3
    AND EXISTS (SELECT 1 FROM dbo.TelegramHesap WHERE KullaniciID = @Tg)
    AND EXISTS (SELECT 1 FROM dbo.HesapBaglamaKodu WHERE Kod = @Kod AND KullanilmaZamani IS NULL), 1, 0);

-- Kod yanmadığı için aynı kodla ikinci deneme başarılı olur (COMMIT).
EXEC dbo.sp_TelegramHesabiBagla @ChatID = 999000005, @Kod = @Kod, @Sonuc = @Sonuc OUTPUT;
SELECT N'hatasız deneme' AS An, @Sonuc AS Sonuc, (SELECT COUNT(*) FROM dbo.Sohbet WHERE KullaniciID = @Web) AS WebSohbet,
       (SELECT COUNT(*) FROM dbo.OkumaGecmisi WHERE KullaniciID = @Web) AS WebOkuma;
DECLARE @Mesaj VARCHAR(40) = IIF(@GeriAlindi = 1 AND @Sonuc = 'Birlestirildi', 'SENARYO 5: BASARILI', 'SENARYO 5: BASARISIZ');
PRINT @Mesaj;
EXEC #Temizle;
GO

PRINT N'=== SENARYO 6: Elle BEGIN TRAN / ROLLBACK. Silinen kullanıcı geri gelir.';
EXEC #Temizle;
SET XACT_ABORT ON;
DECLARE @Kisi INT, @Icerde INT, @Durum INT, @Acik INT;
INSERT dbo.Kullanici (KullaniciAdi) VALUES (N'txtest6');
SET @Kisi = SCOPE_IDENTITY();
EXEC #Sayim N'önce';
BEGIN TRY
    BEGIN TRANSACTION;
    DELETE dbo.Kullanici WHERE KullaniciID = @Kisi;
    SELECT @Icerde = COUNT(*) FROM dbo.Kullanici WHERE KullaniciID = @Kisi;
    PRINT CONCAT(N'Transaction içinde kullanıcı satırı: ', @Icerde, N' (silindi), @@TRANCOUNT = ', @@TRANCOUNT);
    THROW 50099, N'Silme sırasında bilerek üretilen hata.', 1;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    SELECT @Durum = XACT_STATE(), @Acik = @@TRANCOUNT;
    PRINT CONCAT(N'Yakalandı: ', ERROR_MESSAGE(), N' XACT_STATE() = ', @Durum, N' (-1: yalnız geri alınabilir), @@TRANCOUNT = ', @Acik);
    ROLLBACK TRANSACTION;
    PRINT CONCAT(N'ROLLBACK sonrası @@TRANCOUNT = ', @@TRANCOUNT);
END CATCH;
SET XACT_ABORT OFF;
EXEC #Sayim N'sonra';
DECLARE @Mesaj VARCHAR(40) = IIF(@Icerde = 0 AND @Durum = -1 AND @Acik = 1 AND @@TRANCOUNT = 0 AND EXISTS (SELECT 1 FROM dbo.Kullanici WHERE KullaniciID = @Kisi),
          'SENARYO 6: BASARILI', 'SENARYO 6: BASARISIZ');
PRINT @Mesaj;
EXEC #Temizle;
GO

/* === SENARYO 7: Eşzamanlılık. İki SSMS penceresi gerekir; burada otomatik çalışmaz.

   1. pencere:
       BEGIN TRANSACTION;
       DECLARE @id BIGINT, @s VARCHAR(12), @k INT = (SELECT KaynakID FROM dbo.Kaynak WHERE AnaDomain = 'gundem.teknohaber.test');
       EXEC dbo.sp_HaberEkle @KaynakID = @k, @Baslik = N'Eşzamanlı haber', @Url = N'https://gundem.teknohaber.test/eszamanli',
            @HaberID = @id OUTPUT, @Sonuc = @s OUTPUT;
       SELECT @id AS HaberID, @s AS Sonuc;                -- Eklendi. Transaction açık bırakılır.

   2. pencere: aynı DECLARE / EXEC / SELECT satırları (BEGIN TRANSACTION olmadan) çalıştırılır.
       Sorgu BEKLER: 1. penceredeki satırın kilidi açılmamıştır (UPDLOCK, HOLDLOCK).

   1. pencere: COMMIT TRANSACTION;
       2. pencere hemen devam eder ve aynı HaberID ile 'UrlTekrar' döndürür. Tabloda tek satır vardır.

   Temizlik: DELETE dbo.Haber WHERE Url = N'https://gundem.teknohaber.test/eszamanli';                          */
PRINT N'=== SENARYO 7: iki pencereyle elle gösterilir; adımlar script içindeki yorumdadır.';
DROP PROCEDURE #Temizle;
DROP PROCEDURE #Sayim;
GO
SET NOEXEC OFF;
GO
