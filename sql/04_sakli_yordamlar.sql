-- Saklı yordamlar.
-- Ortak transaction kalıbı: XACT_ABORT ON + TRY/CATCH; tek hata her şeyi geri alır.
-- İstisna sp_TaramaKaydet'tir: savepoint ile yalnız bozuk satırı geri alır.
--
-- Özel hata numaraları:
--   50001 iç yordam transaction dışında çağrıldı      50010 bağlama kodu geçersiz
--   50002 kaynak bulunamadı                           50011 kodun süresi dolmuş
--   50003 araştırma bulunamadı veya sonuçlanmış       50012 kod daha önce kullanılmış
--   50004 'diger' kategorisi tanımlı değil            50013 web hesabına başka Telegram bağlı
--   50005 kullanıcı bulunamadı                        50014 Telegram başka web hesabına bağlı
--                                                     50015 son yönetici silinemez / pasife alınamaz
--   50006 haber yazma kilidi alınamadı                50016 kategori döngüsü (tetikleyici, 05)
--                                                     50017 kategori bulunamadı
--                                                     50018 'diger' kategorisi silinemez
--   50099 yalnız test: bilerek üretilen hata
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/* ================= Haber ekleme ================= */

-- Haber yazan transaction'ları sıraya sokar; kilit COMMIT veya ROLLBACK ile kendiliğinden kalkar.
-- Gerekçe: aynı anda yazan iki oturum, birbirinin eklediği satır ve UrlHash aralığını karşılıklı bekleyip
-- deadlock'a (1205) düşüyordu ve birinin bütün taraması geri alınıyordu. Okuyanları etkilemez.
CREATE PROCEDURE dbo.sp_HaberKilidiAl
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Sonuc INT;
    EXEC @Sonuc = sp_getapplock @Resource = N'HaberYazma', @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 20000;
    IF @Sonuc < 0
        THROW 50006, N'Haber yazma kilidi alinamadi, daha sonra yeniden deneyin.', 1;
END;
GO

-- İÇ YORDAM: haber ekleme kuralları burada, tek yerde durur.
-- Transaction açmaz ve hata yakalamaz; hata politikasını çağıran yordam belirler.
CREATE PROCEDURE dbo.sp_HaberEkleIc
    @KaynakID     INT,
    @Baslik       NVARCHAR(500),
    @Url          NVARCHAR(1000),
    @EklemeYolu   VARCHAR(10),
    @Ozet         NVARCHAR(2000) = NULL,
    @GorselUrl    NVARCHAR(1000) = NULL,
    @YayinTarihi  DATETIME2(0)   = NULL,
    @KategoriSlug VARCHAR(80)    = NULL,
    @HaberID      BIGINT      OUTPUT,
    @Sonuc        VARCHAR(12) OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    IF @@TRANCOUNT = 0
        THROW 50001, N'sp_HaberEkleIc yalniz acik bir transaction icinde cagrilabilir.', 1;

    SET @HaberID = NULL;

    -- 1) Aynı adres var mı? Kilit, aynı anda gelen ikinci oturumu bekletir.
    SELECT @HaberID = HaberID
    FROM dbo.Haber WITH (UPDLOCK, HOLDLOCK)
    WHERE UrlHash = CAST(HASHBYTES('SHA2_256', LOWER(@Url COLLATE Latin1_General_100_CI_AI)) AS BINARY(32));
    IF @HaberID IS NOT NULL
    BEGIN
        SET @Sonuc = 'UrlTekrar';
        RETURN;
    END;

    -- 2) Son 72 saatte aynı başlık başka adresle gelmiş mi?
    DECLARE @NBaslik NVARCHAR(2000) = dbo.fn_MetinNormalize(@Baslik);
    DECLARE @BaslikHash BINARY(32) = dbo.fn_BaslikHash(@Baslik);
    -- FORCESEEK: küçük tabloda sunucu tarama seçip her satırın özetini yeniden hesaplıyordu.
    IF @NBaslik <> N''
        SELECT TOP (1) @HaberID = HaberID
        FROM dbo.Haber WITH (FORCESEEK)
        WHERE BaslikHash = @BaslikHash
          AND EklenmeTarihi >= DATEADD(HOUR, -72, SYSUTCDATETIME())
        ORDER BY HaberID;
    IF @HaberID IS NOT NULL
    BEGIN
        SET @Sonuc = 'BaslikTekrar';
        RETURN;
    END;

    -- 3) Haberi ekle.
    INSERT dbo.Haber (KaynakID, Baslik, Ozet, Url, GorselUrl, YayinTarihi, EklemeYolu)
    VALUES (@KaynakID, @Baslik, @Ozet, @Url, @GorselUrl, @YayinTarihi, @EklemeYolu);
    SET @HaberID = SCOPE_IDENTITY();
    SET @Sonuc = 'Eklendi';

    -- 4a) Kategoriyi LLM belirlediyse onu kullan.
    INSERT dbo.HaberKategori (HaberID, KategoriID, GuvenSkoru, AtamaYontemi)
    SELECT @HaberID, KategoriID, 0.90, 'LLM' FROM dbo.Kategori WHERE Slug = @KategoriSlug;
    IF @@ROWCOUNT > 0 RETURN;

    -- 4b) Yoksa anahtar kelimelerle puanla: başlıkta 0.40, özette 0.20 x ağırlık; eşik 0.30.
    --     3 harfe kadar olan kelime tam eşleşir ("ai", "said" içinde sayılmaz);
    --     daha uzunu kelime başından eşleşir ("robot", "robotların" içinde sayılır).
    DECLARE @B NVARCHAR(2002) = N' ' + @NBaslik + N' ';
    DECLARE @O NVARCHAR(2002) = N' ' + ISNULL(dbo.fn_MetinNormalize(@Ozet), N'') + N' ';

    INSERT dbo.HaberKategori (HaberID, KategoriID, GuvenSkoru, AtamaYontemi)
    SELECT @HaberID, p.KategoriID, IIF(SUM(p.Puan) > 1, 1, SUM(p.Puan)), 'AnahtarKelime'
    FROM (
        SELECT a.KategoriID,
               a.Agirlik * (IIF(CHARINDEX(k.Aranan, @B COLLATE Latin1_General_100_CI_AI) > 0, 0.40, 0)
                          + IIF(CHARINDEX(k.Aranan, @O COLLATE Latin1_General_100_CI_AI) > 0, 0.20, 0)) AS Puan
        FROM dbo.AnahtarKelime a
        CROSS APPLY (SELECT (N' ' + a.KelimeNormal + IIF(LEN(a.KelimeNormal) <= 3, N' ', N''))
                            COLLATE Latin1_General_100_CI_AI AS Aranan) k
        WHERE a.KelimeNormal <> N''
    ) p
    GROUP BY p.KategoriID
    HAVING SUM(p.Puan) >= 0.30;
    IF @@ROWCOUNT > 0 RETURN;

    -- 4c) Hiçbiri eşiği geçmediyse "Diğer".
    INSERT dbo.HaberKategori (HaberID, KategoriID, GuvenSkoru, AtamaYontemi)
    SELECT @HaberID, KategoriID, 0, 'AnahtarKelime' FROM dbo.Kategori WHERE Slug = 'diger';
    IF @@ROWCOUNT = 0
        THROW 50004, N'diger slug degerli kategori tanimli degil.', 1;
END;
GO

-- Tek haber ekler. Haber ve kategorileri birlikte kaydedilir ya da hiçbiri kaydedilmez.
CREATE PROCEDURE dbo.sp_HaberEkle
    @KaynakID     INT,
    @Baslik       NVARCHAR(500),
    @Url          NVARCHAR(1000),
    @EklemeYolu   VARCHAR(10)    = 'Manuel',
    @Ozet         NVARCHAR(2000) = NULL,
    @GorselUrl    NVARCHAR(1000) = NULL,
    @YayinTarihi  DATETIME2(0)   = NULL,
    @KategoriSlug VARCHAR(80)    = NULL,
    @HaberID      BIGINT      OUTPUT,
    @Sonuc        VARCHAR(12) OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        -- Bkz. sp_HaberKilidiAl: transaction'ın ilk işi olmalı.
        EXEC dbo.sp_HaberKilidiAl;
        EXEC dbo.sp_HaberEkleIc @KaynakID = @KaynakID, @Baslik = @Baslik, @Url = @Url, @EklemeYolu = @EklemeYolu,
             @Ozet = @Ozet, @GorselUrl = @GorselUrl, @YayinTarihi = @YayinTarihi, @KategoriSlug = @KategoriSlug,
             @HaberID = @HaberID OUTPUT, @Sonuc = @Sonuc OUTPUT;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

/* ================= Tarama (toplayıcı) ================= */

-- Bir kaynağın taramasında bulunan haberleri kaydeder.
-- Her haber için savepoint alınır: bozuk satır tek başına geri alınır, diğerleri kaydedilir.
-- XACT_ABORT bilerek OFF: ON olsaydı her hata transaction'ı bozar, savepoint'e dönülemezdi.
CREATE PROCEDURE dbo.sp_TaramaKaydet
    @KaynakID INT,
    @Haberler dbo.HaberListesiTipi READONLY,
    @TaramaID BIGINT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT OFF;

    IF NOT EXISTS (SELECT 1 FROM dbo.Kaynak WHERE KaynakID = @KaynakID)
        THROW 50002, N'Kaynak bulunamadi.', 1;

    DECLARE @Baslangic DATETIME2(0) = SYSUTCDATETIME(),
            @Bulunan INT = (SELECT COUNT(*) FROM @Haberler),
            @Eklenen INT = 0, @Tekrar INT = 0, @Hatali INT = 0, @IlkHata NVARCHAR(1000) = NULL;
    DECLARE @Baslik NVARCHAR(500), @Ozet NVARCHAR(2000), @Url NVARCHAR(1000), @GorselUrl NVARCHAR(1000),
            @YayinTarihi DATETIME2(0), @KategoriSlug VARCHAR(80), @HaberID BIGINT, @Sonuc VARCHAR(12);

    BEGIN TRY
        BEGIN TRANSACTION;
        -- Bkz. sp_HaberKilidiAl: transaction'ın ilk işi olmalı.
        EXEC dbo.sp_HaberKilidiAl;

        INSERT dbo.TaramaKaydi (KaynakID, BaslangicZamani, Durum, BulunanSayisi)
        VALUES (@KaynakID, @Baslangic, 'Calisiyor', @Bulunan);
        SET @TaramaID = SCOPE_IDENTITY();

        DECLARE satirlar CURSOR LOCAL FAST_FORWARD FOR
            SELECT Baslik, Ozet, Url, GorselUrl, YayinTarihi, KategoriSlug FROM @Haberler ORDER BY Sira;
        OPEN satirlar;
        FETCH NEXT FROM satirlar INTO @Baslik, @Ozet, @Url, @GorselUrl, @YayinTarihi, @KategoriSlug;

        WHILE @@FETCH_STATUS = 0
        BEGIN
            SAVE TRANSACTION HaberNoktasi;
            BEGIN TRY
                EXEC dbo.sp_HaberEkleIc @KaynakID = @KaynakID, @Baslik = @Baslik, @Url = @Url,
                     @EklemeYolu = 'Toplayici', @Ozet = @Ozet, @GorselUrl = @GorselUrl,
                     @YayinTarihi = @YayinTarihi, @KategoriSlug = @KategoriSlug,
                     @HaberID = @HaberID OUTPUT, @Sonuc = @Sonuc OUTPUT;
                IF @Sonuc = 'Eklendi' SET @Eklenen += 1; ELSE SET @Tekrar += 1;
            END TRY
            BEGIN CATCH
                IF XACT_STATE() = -1 THROW;             -- transaction kurtarılamaz: dış CATCH her şeyi geri alır
                ROLLBACK TRANSACTION HaberNoktasi;      -- yalnız bu haber geri alınır
                SET @Hatali += 1;
                SET @IlkHata = ISNULL(@IlkHata, LEFT(ERROR_MESSAGE(), 1000));
            END CATCH;
            FETCH NEXT FROM satirlar INTO @Baslik, @Ozet, @Url, @GorselUrl, @YayinTarihi, @KategoriSlug;
        END;
        CLOSE satirlar;
        DEALLOCATE satirlar;

        UPDATE dbo.TaramaKaydi
        SET Durum = 'Basarili', BitisZamani = SYSUTCDATETIME(), EklenenSayisi = @Eklenen,
            TekrarSayisi = @Tekrar, HataliSayisi = @Hatali, HataMesaji = @IlkHata
        WHERE TaramaID = @TaramaID;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        -- Tarama kaydı da geri alındı; hatanın izi kalsın diye yeniden yazılır.
        INSERT dbo.TaramaKaydi (KaynakID, BaslangicZamani, BitisZamani, Durum, BulunanSayisi, HataMesaji)
        VALUES (@KaynakID, @Baslangic, SYSUTCDATETIME(), 'Hata', @Bulunan, LEFT(ERROR_MESSAGE(), 1000));
        SET @TaramaID = SCOPE_IDENTITY();
        THROW;
    END CATCH;
END;
GO

-- RSS adresine ulaşılamadığında çağrılır. Son 3 tarama üst üste 'Hata' ise kaynağı pasife alır.
-- Kaynak pasiften yeniden açıldıysa sayım baştan başlar (trg_Kaynak_Aktiflesme).
CREATE PROCEDURE dbo.sp_TaramaHataKaydet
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

/* ================= Agent araştırması ================= */

-- Agent'ın bulduğu haberleri kaydeder ve araştırmaya bağlar. HEP YA HİÇ:
-- tek haber bile kaydedilemezse hiçbir haber, kaynak veya bağlantı kalmaz; araştırma 'Hata' olur.
CREATE PROCEDURE dbo.sp_ArastirmaSonucKaydet
    @ArastirmaID BIGINT,
    @Haberler    dbo.HaberListesiTipi READONLY,
    @Saglayici   VARCHAR(20) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    DECLARE @Sira INT, @Baslik NVARCHAR(500), @Ozet NVARCHAR(2000), @Url NVARCHAR(1000), @GorselUrl NVARCHAR(1000),
            @YayinTarihi DATETIME2(0), @KaynakAd NVARCHAR(100), @Domain VARCHAR(253), @KategoriSlug VARCHAR(80),
            @KaynakID INT, @HaberID BIGINT, @Sonuc VARCHAR(12);

    BEGIN TRY
        BEGIN TRANSACTION;
        -- Bkz. sp_HaberKilidiAl: transaction'ın ilk işi olmalı.
        EXEC dbo.sp_HaberKilidiAl;

        IF NOT EXISTS (SELECT 1 FROM dbo.AgentArastirma WITH (UPDLOCK)
                       WHERE ArastirmaID = @ArastirmaID AND Durum = 'Basladi')
            THROW 50003, N'Arastirma bulunamadi veya daha once sonuclandi.', 1;

        DECLARE satirlar CURSOR LOCAL FAST_FORWARD FOR
            SELECT Sira, Baslik, Ozet, Url, GorselUrl, YayinTarihi, KaynakAd,
                   LOWER(KaynakDomain COLLATE Latin1_General_100_CI_AI), KategoriSlug
            FROM @Haberler ORDER BY Sira;
        OPEN satirlar;
        FETCH NEXT FROM satirlar INTO @Sira, @Baslik, @Ozet, @Url, @GorselUrl, @YayinTarihi, @KaynakAd, @Domain, @KategoriSlug;

        WHILE @@FETCH_STATUS = 0
        BEGIN
            SET @KaynakID = NULL;
            SELECT @KaynakID = KaynakID FROM dbo.Kaynak WITH (UPDLOCK, HOLDLOCK) WHERE AnaDomain = @Domain;
            IF @KaynakID IS NULL
            BEGIN
                INSERT dbo.Kaynak (Ad, AnaDomain, KaynakTuru)
                VALUES (ISNULL(NULLIF(@KaynakAd, N''), @Domain), @Domain, 'AgentBulgu');
                SET @KaynakID = SCOPE_IDENTITY();
            END;

            EXEC dbo.sp_HaberEkleIc @KaynakID = @KaynakID, @Baslik = @Baslik, @Url = @Url,
                 @EklemeYolu = 'Agent', @Ozet = @Ozet, @GorselUrl = @GorselUrl,
                 @YayinTarihi = @YayinTarihi, @KategoriSlug = @KategoriSlug,
                 @HaberID = @HaberID OUTPUT, @Sonuc = @Sonuc OUTPUT;

            -- Agent aynı haberi iki kez döndürebilir; ikincisi atlanır.
            IF NOT EXISTS (SELECT 1 FROM dbo.ArastirmaSonuc WHERE ArastirmaID = @ArastirmaID AND HaberID = @HaberID)
                INSERT dbo.ArastirmaSonuc (ArastirmaID, HaberID, Sira) VALUES (@ArastirmaID, @HaberID, @Sira);

            FETCH NEXT FROM satirlar INTO @Sira, @Baslik, @Ozet, @Url, @GorselUrl, @YayinTarihi, @KaynakAd, @Domain, @KategoriSlug;
        END;
        CLOSE satirlar;
        DEALLOCATE satirlar;

        UPDATE dbo.AgentArastirma
        SET Durum = 'Tamamlandi', BitisZamani = SYSUTCDATETIME(), KullanilanSaglayici = @Saglayici
        WHERE ArastirmaID = @ArastirmaID;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        -- Geri alma bittikten sonra, ayrı bir işlem olarak hatanın izi yazılır.
        UPDATE dbo.AgentArastirma
        SET Durum = 'Hata', BitisZamani = SYSUTCDATETIME(), KullanilanSaglayici = @Saglayici,
            HataMesaji = LEFT(ERROR_MESSAGE(), 1000)
        WHERE ArastirmaID = @ArastirmaID AND Durum = 'Basladi';
        THROW;
    END CATCH;
END;
GO

/* ================= Okuma ================= */

-- Haberi okundu işaretler. İkinci çağrı bir şey değiştirmez. Sayacı tetikleyici artırır.
CREATE PROCEDURE dbo.sp_HaberOkundu
    @KullaniciID INT,
    @HaberID     BIGINT,
    @Kanal       VARCHAR(8) = 'Web'
AS
BEGIN
    SET NOCOUNT ON;
    INSERT dbo.OkumaGecmisi (KullaniciID, HaberID, Kanal)
    SELECT @KullaniciID, @HaberID, @Kanal
    WHERE NOT EXISTS (SELECT 1 FROM dbo.OkumaGecmisi WITH (UPDLOCK, HOLDLOCK)
                      WHERE KullaniciID = @KullaniciID AND HaberID = @HaberID);
END;
GO

/* ================= Arama ve raporlar ================= */

-- Haber arama. Verilmeyen süzgeç uygulanmaz. @Baslangic dahil, @Bitis hariç.
-- CHARINDEX kullanılır: kullanıcı % veya _ yazarsa joker değil düz metin sayılır.
CREATE PROCEDURE dbo.sp_HaberAra
    @Metin       NVARCHAR(200) = NULL,
    @KategoriID  INT           = NULL,
    @KaynakID    INT           = NULL,
    @Baslangic   DATETIME2(0)  = NULL,
    @Bitis       DATETIME2(0)  = NULL,
    @Sayfa       INT           = 1,
    @SayfaBoyutu INT           = 20
AS
BEGIN
    SET NOCOUNT ON;
    SET @Metin = NULLIF(LTRIM(RTRIM(@Metin)), N'');
    SET @Sayfa = IIF(@Sayfa >= 1, @Sayfa, 1);
    SET @SayfaBoyutu = CASE WHEN @SayfaBoyutu > 100 THEN 100 WHEN @SayfaBoyutu >= 1 THEN @SayfaBoyutu ELSE 1 END;

    -- Seçilen kategori ve tüm alt kategorileri
    WITH agac AS (
        SELECT KategoriID, 0 AS Derinlik FROM dbo.Kategori WHERE KategoriID = @KategoriID
        UNION ALL
        SELECT k.KategoriID, a.Derinlik + 1
        FROM dbo.Kategori k JOIN agac a ON k.UstKategoriID = a.KategoriID
        WHERE a.Derinlik < 10
    )
    SELECT v.*, COUNT(*) OVER () AS ToplamSayi
    FROM dbo.vw_HaberDetay v
    CROSS APPLY (SELECT COALESCE(v.YayinTarihi, v.EklenmeTarihi) AS Tarih) t
    WHERE (@Metin IS NULL
           OR CHARINDEX(@Metin, v.Baslik COLLATE Latin1_General_100_CI_AI) > 0
           OR CHARINDEX(@Metin, v.Ozet COLLATE Latin1_General_100_CI_AI) > 0)
      AND (@KategoriID IS NULL
           OR EXISTS (SELECT 1 FROM dbo.HaberKategori hk JOIN agac a ON a.KategoriID = hk.KategoriID
                      WHERE hk.HaberID = v.HaberID))
      AND (@KaynakID IS NULL OR v.KaynakID = @KaynakID)
      AND (@Baslangic IS NULL OR t.Tarih >= @Baslangic)
      AND (@Bitis IS NULL OR t.Tarih < @Bitis)
    ORDER BY t.Tarih DESC, v.HaberID DESC
    OFFSET CAST(@Sayfa - 1 AS BIGINT) * @SayfaBoyutu ROWS FETCH NEXT @SayfaBoyutu ROWS ONLY
    OPTION (RECOMPILE);
END;
GO

-- Kullanıcının okumadığı haberler; ilgi alanındaki kategoriler (ve alt kategorileri) önce gelir.
CREATE PROCEDURE dbo.sp_OkunmamisHaberler
    @KullaniciID INT,
    @KategoriID  INT = NULL,
    @Sayfa       INT = 1,
    @SayfaBoyutu INT = 20
AS
BEGIN
    SET NOCOUNT ON;
    SET @Sayfa = IIF(@Sayfa >= 1, @Sayfa, 1);
    SET @SayfaBoyutu = CASE WHEN @SayfaBoyutu > 100 THEN 100 WHEN @SayfaBoyutu >= 1 THEN @SayfaBoyutu ELSE 1 END;

    WITH agac AS (
        SELECT KategoriID, 0 AS Derinlik FROM dbo.Kategori WHERE KategoriID = @KategoriID
        UNION ALL
        SELECT k.KategoriID, a.Derinlik + 1
        FROM dbo.Kategori k JOIN agac a ON k.UstKategoriID = a.KategoriID
        WHERE a.Derinlik < 10
    )
    SELECT v.*, COUNT(*) OVER () AS ToplamSayi
    FROM dbo.vw_HaberDetay v
    CROSS APPLY (SELECT IIF(EXISTS (
        SELECT 1 FROM dbo.HaberKategori hk
        JOIN dbo.Kategori k ON k.KategoriID = hk.KategoriID
        JOIN dbo.KullaniciIlgiAlani i ON i.KategoriID IN (k.KategoriID, k.UstKategoriID)
        WHERE hk.HaberID = v.HaberID AND i.KullaniciID = @KullaniciID), 0, 1) AS Oncelik) o
    WHERE NOT EXISTS (SELECT 1 FROM dbo.OkumaGecmisi og
                      WHERE og.KullaniciID = @KullaniciID AND og.HaberID = v.HaberID)
      AND (@KategoriID IS NULL
           OR EXISTS (SELECT 1 FROM dbo.HaberKategori hk JOIN agac a ON a.KategoriID = hk.KategoriID
                      WHERE hk.HaberID = v.HaberID))
    ORDER BY o.Oncelik, COALESCE(v.YayinTarihi, v.EklenmeTarihi) DESC, v.HaberID DESC
    OFFSET CAST(@Sayfa - 1 AS BIGINT) * @SayfaBoyutu ROWS FETCH NEXT @SayfaBoyutu ROWS ONLY
    OPTION (RECOMPILE);
END;
GO

-- Son @Gun günde kategorilerin haber sayısı ve sırası.
CREATE PROCEDURE dbo.sp_KategoriIstatistikleri
    @Gun INT = 7
AS
BEGIN
    SET NOCOUNT ON;
    SELECT kt.Ad AS Kategori, COUNT(h.HaberID) AS HaberSayisi,
           RANK() OVER (ORDER BY COUNT(h.HaberID) DESC) AS Sira
    FROM dbo.Kategori kt
    LEFT JOIN dbo.HaberKategori hk ON hk.KategoriID = kt.KategoriID
    LEFT JOIN dbo.Haber h ON h.HaberID = hk.HaberID
         AND COALESCE(h.YayinTarihi, h.EklenmeTarihi) >= DATEADD(DAY, -@Gun, SYSUTCDATETIME())
    GROUP BY kt.KategoriID, kt.Ad
    ORDER BY Sira, kt.Ad;
END;
GO

-- Seçilen günün (varsayılan bugün) kategori başına en çok okunan 3 haberi.
-- Gün Türkiye saatine göredir; zamanlar UTC saklandığı için 3 saat eklenir (Türkiye yaz saati uygulamaz).
CREATE PROCEDURE dbo.sp_GunlukOzet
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

/* ================= Kullanıcı ve Telegram ================= */

-- Telegram sohbet kimliğine ait kullanıcıyı döndürür; yoksa kullanıcıyı ve Telegram hesabını birlikte oluşturur.
CREATE PROCEDURE dbo.sp_TelegramKullaniciGetirVeyaOlustur
    @ChatID               BIGINT,
    @TelegramKullaniciAdi NVARCHAR(64) = NULL,
    @KullaniciID          INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        SET @KullaniciID = NULL;
        SELECT @KullaniciID = KullaniciID
        FROM dbo.TelegramHesap WITH (UPDLOCK, HOLDLOCK)
        WHERE TelegramChatID = @ChatID;

        IF @KullaniciID IS NULL
        BEGIN
            DECLARE @Ad NVARCHAR(50) = CONCAT(N'tg_', @ChatID);
            -- Web'den biri bu adı almış olabilir; o durumda sonuna rastgele ek gelir.
            IF EXISTS (SELECT 1 FROM dbo.Kullanici WHERE KullaniciAdi = @Ad)
                SET @Ad = CONCAT(@Ad, N'_', LEFT(CONVERT(NVARCHAR(36), NEWID()), 8));

            INSERT dbo.Kullanici (KullaniciAdi) VALUES (@Ad);
            SET @KullaniciID = SCOPE_IDENTITY();
            INSERT dbo.TelegramHesap (TelegramChatID, KullaniciID, TelegramKullaniciAdi)
            VALUES (@ChatID, @KullaniciID, @TelegramKullaniciAdi);
        END;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

-- Web kullanıcısına 10 dakika geçerli, tek kullanımlık bağlama kodu üretir. Kullanılmamış eski kodları siler.
CREATE PROCEDURE dbo.sp_BaglamaKoduOlustur
    @KullaniciID INT,
    @Kod         CHAR(8)      OUTPUT,
    @SonKullanma DATETIME2(0) OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    -- Karışan karakterler (0/O, 1/I) alfabede yok.
    DECLARE @Alfabe CHAR(32) = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789', @Yeni VARCHAR(8), @Simdi DATETIME2(0) = SYSUTCDATETIME();
    BEGIN TRY
        BEGIN TRANSACTION;
        IF NOT EXISTS (SELECT 1 FROM dbo.Kullanici WITH (UPDLOCK) WHERE KullaniciID = @KullaniciID AND SifreHash IS NOT NULL)
            THROW 50005, N'Web kullanicisi bulunamadi.', 1;

        DELETE dbo.HesapBaglamaKodu WHERE KullaniciID = @KullaniciID AND KullanilmaZamani IS NULL;

        WHILE @Yeni IS NULL OR EXISTS (SELECT 1 FROM dbo.HesapBaglamaKodu WHERE Kod = @Yeni)
        BEGIN
            SET @Yeni = '';
            WHILE LEN(@Yeni) < 8
                SET @Yeni += SUBSTRING(@Alfabe, CAST(CRYPT_GEN_RANDOM(1) AS TINYINT) % 32 + 1, 1);
        END;

        SELECT @Kod = @Yeni, @SonKullanma = DATEADD(MINUTE, 10, @Simdi);
        INSERT dbo.HesapBaglamaKodu (Kod, KullaniciID, OlusturmaZamani, SonKullanmaZamani)
        VALUES (@Kod, @KullaniciID, @Simdi, @SonKullanma);
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

-- Kodu doğrular ve Telegram hesabını web kullanıcısına bağlar.
-- Telegram daha önce tek başına kullanıldıysa iki hesabı BİRLEŞTİRİR. Yarım birleşme olmaz: hata her şeyi geri alır.
CREATE PROCEDURE dbo.sp_TelegramHesabiBagla
    @ChatID               BIGINT,
    @Kod                  CHAR(8),
    @TelegramKullaniciAdi NVARCHAR(64) = NULL,
    @TestHataAdimi        TINYINT      = 0,  -- yalnız rollback gösterimi için: 1 = sohbetler taşındıktan sonra hata üret
    @Sonuc                VARCHAR(15) OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET @Kod = UPPER(@Kod COLLATE Latin1_General_100_CI_AI);
    DECLARE @WebID INT, @EskiID INT, @SonKullanma DATETIME2(0), @Kullanilma DATETIME2(0), @Simdi DATETIME2(0) = SYSUTCDATETIME();

    BEGIN TRY
        BEGIN TRANSACTION;

        SELECT @WebID = KullaniciID, @SonKullanma = SonKullanmaZamani, @Kullanilma = KullanilmaZamani
        FROM dbo.HesapBaglamaKodu WITH (UPDLOCK) WHERE Kod = @Kod;
        IF @WebID IS NULL          THROW 50010, N'Baglama kodu gecersiz.', 1;
        IF @Kullanilma IS NOT NULL THROW 50012, N'Baglama kodu daha once kullanilmis.', 1;
        IF @SonKullanma < @Simdi   THROW 50011, N'Baglama kodunun suresi dolmus.', 1;

        SELECT @EskiID = KullaniciID FROM dbo.TelegramHesap WITH (UPDLOCK, HOLDLOCK) WHERE TelegramChatID = @ChatID;

        IF @EskiID = @WebID
            SET @Sonuc = 'ZatenBagli';
        ELSE IF EXISTS (SELECT 1 FROM dbo.TelegramHesap WHERE KullaniciID = @WebID)
            THROW 50013, N'Web hesabina baska bir Telegram hesabi bagli. Once onu kaldirin.', 1;
        ELSE IF @EskiID IS NULL
        BEGIN
            INSERT dbo.TelegramHesap (TelegramChatID, KullaniciID, TelegramKullaniciAdi)
            VALUES (@ChatID, @WebID, @TelegramKullaniciAdi);
            SET @Sonuc = 'Baglandi';
        END
        ELSE IF EXISTS (SELECT 1 FROM dbo.Kullanici WHERE KullaniciID = @EskiID AND SifreHash IS NOT NULL)
            THROW 50014, N'Bu Telegram hesabi baska bir web hesabina bagli.', 1;
        ELSE
        BEGIN
            -- Araştırmalar sohbete bağlı olduğu için sohbetle birlikte gelir.
            UPDATE dbo.Sohbet SET KullaniciID = @WebID WHERE KullaniciID = @EskiID;

            IF @TestHataAdimi = 1
                THROW 50099, N'Test: birlestirme ortasinda bilerek uretilen hata.', 1;

            -- UPDATE ile taşınır: aynı haberin okuması el değiştirdiği için sayaç tetikleyicisinde fark 0 olur.
            -- Web kullanıcısında zaten olan satırlar taşınmaz; eski kullanıcıyla birlikte silinir.
            UPDATE e SET KullaniciID = @WebID FROM dbo.OkumaGecmisi e
            WHERE e.KullaniciID = @EskiID
              AND NOT EXISTS (SELECT 1 FROM dbo.OkumaGecmisi y WHERE y.KullaniciID = @WebID AND y.HaberID = e.HaberID);
            UPDATE e SET KullaniciID = @WebID FROM dbo.KayitliHaber e
            WHERE e.KullaniciID = @EskiID
              AND NOT EXISTS (SELECT 1 FROM dbo.KayitliHaber y WHERE y.KullaniciID = @WebID AND y.HaberID = e.HaberID);
            UPDATE e SET KullaniciID = @WebID FROM dbo.KullaniciIlgiAlani e
            WHERE e.KullaniciID = @EskiID
              AND NOT EXISTS (SELECT 1 FROM dbo.KullaniciIlgiAlani y WHERE y.KullaniciID = @WebID AND y.KategoriID = e.KategoriID);

            -- Eski kullanıcı silinmeden ÖNCE taşınmalı; yoksa cascade Telegram hesabını da siler.
            UPDATE dbo.TelegramHesap
            SET KullaniciID = @WebID, BaglanmaTarihi = @Simdi,
                TelegramKullaniciAdi = ISNULL(@TelegramKullaniciAdi, TelegramKullaniciAdi)
            WHERE TelegramChatID = @ChatID;
            DELETE dbo.Kullanici WHERE KullaniciID = @EskiID;
            SET @Sonuc = 'Birlestirildi';
        END;

        UPDATE dbo.HesapBaglamaKodu SET KullanilmaZamani = @Simdi WHERE Kod = @Kod;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

-- Telegram bağlantısını kaldırır; sohbetler ve okuma geçmişi web hesabında kalır.
CREATE PROCEDURE dbo.sp_TelegramBaglantisiniKaldir
    @KullaniciID INT
AS
BEGIN
    SET NOCOUNT ON;
    DELETE dbo.TelegramHesap WHERE KullaniciID = @KullaniciID;
END;
GO

-- Kullanıcıyı siler; bağlı verisi cascade ile gider. Son aktif yöneticinin silinmesini engeller.
CREATE PROCEDURE dbo.sp_KullaniciSil
    @KullaniciID INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Rol VARCHAR(10), @AktifMi BIT;
        SELECT @Rol = Rol, @AktifMi = AktifMi
        FROM dbo.Kullanici WITH (UPDLOCK, HOLDLOCK) WHERE KullaniciID = @KullaniciID;
        IF @Rol IS NULL
            THROW 50005, N'Kullanici bulunamadi.', 1;
        IF @Rol = 'Admin' AND @AktifMi = 1
           AND NOT EXISTS (SELECT 1 FROM dbo.Kullanici WITH (UPDLOCK, HOLDLOCK)
                           WHERE Rol = 'Admin' AND AktifMi = 1 AND KullaniciID <> @KullaniciID)
            THROW 50015, N'Son yonetici silinemez.', 1;

        DELETE dbo.Kullanici WHERE KullaniciID = @KullaniciID;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

/* ================= Kategori ================= */

-- Kategoriyi siler. Haberler ve alt kategoriler sahipsiz kalmaz:
--   * alt kategoriler silinen kategorinin üstüne bağlanır,
--   * başka kategorisi kalmayan haberler "Diğer"e taşınır (her haberin en az bir kategorisi olur kuralı),
--   * anahtar kelimeler ve ilgi alanları cascade ile gider.
CREATE PROCEDURE dbo.sp_KategoriSil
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
CREATE PROCEDURE dbo.sp_TaranacakKaynaklar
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
