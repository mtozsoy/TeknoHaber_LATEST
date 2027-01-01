-- Fonksiyonlar, 17 tablo, kısıtlar ve tablo değerli parametre tipi.
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/* ---------- Fonksiyonlar ---------- */

-- Metni karşılaştırmaya hazırlar: küçük harf, noktalama yerine boşluk, tek boşluk.
-- '#' ve '+' korunur ki "C#" ve "C++" kaybolmasın. 'İ' ve 'ı' harfleri 'i' olur.
CREATE FUNCTION dbo.fn_MetinNormalize (@Metin NVARCHAR(2000))
RETURNS NVARCHAR(2000)
WITH SCHEMABINDING
AS
BEGIN
    DECLARE @Noktalama NVARCHAR(60) = N'.,:;!?''"()[]{}<>/\|-_*&%$@=~^`‘’“”–—…•«»'
        + NCHAR(9) + NCHAR(10) + NCHAR(13) + NCHAR(160);
    DECLARE @s NVARCHAR(2000) = LOWER(@Metin COLLATE Latin1_General_100_CI_AI) COLLATE Latin1_General_100_BIN2;

    SET @s = REPLACE(REPLACE(REPLACE(@s, NCHAR(304), N'i'), NCHAR(305), N'i'), NCHAR(775), N'');
    SET @s = TRANSLATE(@s, @Noktalama, REPLICATE(N' ', LEN(@Noktalama + N'x') - 1));

    -- Ardışık boşlukları teke indir ('<' ve '>' yukarıda temizlendiği için işaret olarak güvenli).
    SET @s = REPLACE(REPLACE(REPLACE(CAST(@s AS NVARCHAR(MAX)), N' ', N'<>'), N'><', N''), N'<>', N' ');
    RETURN LTRIM(RTRIM(@s));
END;
GO

-- Yakın tekrarı bulmak için normalize edilmiş başlığın özeti.
CREATE FUNCTION dbo.fn_BaslikHash (@Baslik NVARCHAR(500))
RETURNS BINARY(32)
WITH SCHEMABINDING
AS
BEGIN
    RETURN CAST(HASHBYTES('SHA2_256', dbo.fn_MetinNormalize(@Baslik)) AS BINARY(32));
END;
GO

/* ---------- Kullanıcılar ---------- */

CREATE TABLE dbo.Kullanici (
    KullaniciID  INT IDENTITY    NOT NULL CONSTRAINT PK_Kullanici PRIMARY KEY,
    KullaniciAdi NVARCHAR(50)    NOT NULL CONSTRAINT UQ_Kullanici_KullaniciAdi UNIQUE,
    Eposta       NVARCHAR(256)   NULL,      -- benzersizliği filtreli indeks sağlar (03)
    SifreHash    VARBINARY(64)   NULL,      -- yalnız Telegram kullanan kişinin şifresi yoktur
    SifreTuz     VARBINARY(16)   NULL,
    AdSoyad      NVARCHAR(100)   NULL,
    KayitTarihi  DATETIME2(0)    NOT NULL CONSTRAINT DF_Kullanici_KayitTarihi DEFAULT SYSUTCDATETIME(),
    Rol          VARCHAR(10)     NOT NULL CONSTRAINT DF_Kullanici_Rol DEFAULT 'Kullanici',
    AktifMi      BIT             NOT NULL CONSTRAINT DF_Kullanici_AktifMi DEFAULT 1,
    CONSTRAINT CK_Kullanici_Rol    CHECK (Rol IN ('Kullanici', 'Admin')),
    CONSTRAINT CK_Kullanici_Eposta CHECK (Eposta LIKE N'%_@_%._%'),
    CONSTRAINT CK_Kullanici_Sifre  CHECK ((SifreHash IS NULL AND SifreTuz IS NULL)
                                       OR (SifreHash IS NOT NULL AND SifreTuz IS NOT NULL))
);

CREATE TABLE dbo.HesapBaglamaKodu (
    Kod               CHAR(8)      NOT NULL CONSTRAINT PK_HesapBaglamaKodu PRIMARY KEY,
    KullaniciID       INT          NOT NULL CONSTRAINT FK_HesapBaglamaKodu_Kullanici
                                   REFERENCES dbo.Kullanici (KullaniciID) ON DELETE CASCADE,
    OlusturmaZamani   DATETIME2(0) NOT NULL CONSTRAINT DF_HesapBaglamaKodu_Olusturma DEFAULT SYSUTCDATETIME(),
    SonKullanmaZamani DATETIME2(0) NOT NULL,
    KullanilmaZamani  DATETIME2(0) NULL,
    CONSTRAINT CK_HesapBaglamaKodu_Sure CHECK (SonKullanmaZamani > OlusturmaZamani),
    CONSTRAINT CK_HesapBaglamaKodu_Kod  CHECK (Kod COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^A-Z0-9]%')
);

CREATE TABLE dbo.TelegramHesap (
    TelegramChatID       BIGINT       NOT NULL CONSTRAINT PK_TelegramHesap PRIMARY KEY,
    KullaniciID          INT          NOT NULL CONSTRAINT UQ_TelegramHesap_Kullanici UNIQUE
                                      CONSTRAINT FK_TelegramHesap_Kullanici
                                      REFERENCES dbo.Kullanici (KullaniciID) ON DELETE CASCADE,
    TelegramKullaniciAdi NVARCHAR(64) NULL,
    BaglanmaTarihi       DATETIME2(0) NOT NULL CONSTRAINT DF_TelegramHesap_Baglanma DEFAULT SYSUTCDATETIME()
);

/* ---------- Kategoriler ---------- */

CREATE TABLE dbo.Kategori (
    KategoriID    INT IDENTITY  NOT NULL CONSTRAINT PK_Kategori PRIMARY KEY,
    Ad            NVARCHAR(80)  NOT NULL CONSTRAINT UQ_Kategori_Ad UNIQUE,
    Slug          VARCHAR(80)   NOT NULL CONSTRAINT UQ_Kategori_Slug UNIQUE,
    Aciklama      NVARCHAR(400) NULL,
    UstKategoriID INT           NULL CONSTRAINT FK_Kategori_UstKategori REFERENCES dbo.Kategori (KategoriID),
    CONSTRAINT CK_Kategori_UstKategori CHECK (UstKategoriID <> KategoriID),
    CONSTRAINT CK_Kategori_Slug CHECK (Slug COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^a-z0-9-]%')
);

CREATE TABLE dbo.AnahtarKelime (
    KelimeID   INT IDENTITY  NOT NULL CONSTRAINT PK_AnahtarKelime PRIMARY KEY,
    KategoriID INT           NOT NULL CONSTRAINT FK_AnahtarKelime_Kategori
                             REFERENCES dbo.Kategori (KategoriID) ON DELETE CASCADE,
    Kelime     NVARCHAR(60)  NOT NULL,
    Agirlik    DECIMAL(3, 2) NOT NULL CONSTRAINT DF_AnahtarKelime_Agirlik DEFAULT 1.00,
    -- Hesaplanmış; yalnız IX_AnahtarKelime_Normal indeksinde bulunur. Kategorileme her haberde yeniden hesaplamaz.
    KelimeNormal AS CAST(dbo.fn_MetinNormalize(Kelime) AS NVARCHAR(60)),
    CONSTRAINT UQ_AnahtarKelime_KategoriKelime UNIQUE (KategoriID, Kelime),
    CONSTRAINT CK_AnahtarKelime_Agirlik CHECK (Agirlik BETWEEN 0.10 AND 5.00)
);

/* ---------- Kaynaklar ve haberler ---------- */

CREATE TABLE dbo.Kaynak (
    KaynakID        INT IDENTITY  NOT NULL CONSTRAINT PK_Kaynak PRIMARY KEY,
    Ad              NVARCHAR(100) NOT NULL,
    AnaDomain       VARCHAR(253)  NOT NULL CONSTRAINT UQ_Kaynak_AnaDomain UNIQUE,
    RssUrl          NVARCHAR(500) NULL,
    KaynakTuru      VARCHAR(12)   NOT NULL,
    Dil             CHAR(2)       NOT NULL CONSTRAINT DF_Kaynak_Dil DEFAULT 'en',
    TaramaAraligiDk SMALLINT      NOT NULL CONSTRAINT DF_Kaynak_TaramaAraligi DEFAULT 60,
    AktifMi         BIT           NOT NULL CONSTRAINT DF_Kaynak_AktifMi DEFAULT 1,
    EklenmeTarihi   DATETIME2(0)  NOT NULL CONSTRAINT DF_Kaynak_EklenmeTarihi DEFAULT SYSUTCDATETIME(),
    -- Kaynak yeniden açıldığındaki son tarama; üst üste hata sayımı bundan sonra başlar (tetikleyici yazar).
    AktiflesmeTaramaID BIGINT     NOT NULL CONSTRAINT DF_Kaynak_AktiflesmeTarama DEFAULT 0,
    CONSTRAINT CK_Kaynak_Turu          CHECK (KaynakTuru IN ('RSS', 'AgentBulgu', 'Manuel')),
    CONSTRAINT CK_Kaynak_RssUrl        CHECK (KaynakTuru <> 'RSS' OR RssUrl IS NOT NULL),
    CONSTRAINT CK_Kaynak_TaramaAraligi CHECK (TaramaAraligiDk BETWEEN 5 AND 1440),
    CONSTRAINT CK_Kaynak_Dil           CHECK (Dil IN ('tr', 'en'))
);

CREATE TABLE dbo.Haber (
    HaberID       BIGINT IDENTITY NOT NULL CONSTRAINT PK_Haber PRIMARY KEY,
    KaynakID      INT             NOT NULL CONSTRAINT FK_Haber_Kaynak REFERENCES dbo.Kaynak (KaynakID),
    Baslik        NVARCHAR(500)   NOT NULL,
    Ozet          NVARCHAR(2000)  NULL,
    Url           NVARCHAR(1000)  NOT NULL,
    -- Hesaplanmış sütunlar tabloda saklanmaz, yalnız indekste bulunur (bkz. docs/normalizasyon.md).
    UrlHash       AS CAST(HASHBYTES('SHA2_256', LOWER(Url COLLATE Latin1_General_100_CI_AI)) AS BINARY(32)),
    BaslikHash    AS dbo.fn_BaslikHash(Baslik),
    GorselUrl     NVARCHAR(1000)  NULL,
    YayinTarihi   DATETIME2(0)    NULL,
    EklenmeTarihi DATETIME2(0)    NOT NULL CONSTRAINT DF_Haber_EklenmeTarihi DEFAULT SYSUTCDATETIME(),
    EklemeYolu    VARCHAR(10)     NOT NULL,
    OkunmaSayisi  INT             NOT NULL CONSTRAINT DF_Haber_OkunmaSayisi DEFAULT 0, -- tetikleyici günceller
    CONSTRAINT UQ_Haber_UrlHash     UNIQUE (UrlHash),
    CONSTRAINT CK_Haber_EklemeYolu  CHECK (EklemeYolu IN ('Toplayici', 'Agent', 'Manuel')),
    CONSTRAINT CK_Haber_Okunma      CHECK (OkunmaSayisi >= 0),
    CONSTRAINT CK_Haber_Url         CHECK (Url LIKE N'http://%' OR Url LIKE N'https://%'),
    CONSTRAINT CK_Haber_YayinTarihi CHECK (YayinTarihi <= DATEADD(DAY, 1, EklenmeTarihi))
);

CREATE TABLE dbo.HaberKategori (
    HaberID      BIGINT        NOT NULL CONSTRAINT FK_HaberKategori_Haber
                               REFERENCES dbo.Haber (HaberID) ON DELETE CASCADE,
    KategoriID   INT           NOT NULL CONSTRAINT FK_HaberKategori_Kategori REFERENCES dbo.Kategori (KategoriID),
    GuvenSkoru   DECIMAL(3, 2) NOT NULL,
    AtamaYontemi VARCHAR(15)   NOT NULL,
    CONSTRAINT PK_HaberKategori PRIMARY KEY (HaberID, KategoriID),
    CONSTRAINT CK_HaberKategori_Skor   CHECK (GuvenSkoru BETWEEN 0 AND 1),
    CONSTRAINT CK_HaberKategori_Yontem CHECK (AtamaYontemi IN ('AnahtarKelime', 'LLM', 'Manuel'))
);

CREATE TABLE dbo.TaramaKaydi (
    TaramaID        BIGINT IDENTITY NOT NULL CONSTRAINT PK_TaramaKaydi PRIMARY KEY,
    KaynakID        INT             NOT NULL CONSTRAINT FK_TaramaKaydi_Kaynak REFERENCES dbo.Kaynak (KaynakID),
    BaslangicZamani DATETIME2(0)    NOT NULL,
    BitisZamani     DATETIME2(0)    NULL,
    Durum           VARCHAR(10)     NOT NULL,
    BulunanSayisi   INT             NOT NULL CONSTRAINT DF_TaramaKaydi_Bulunan DEFAULT 0,
    EklenenSayisi   INT             NOT NULL CONSTRAINT DF_TaramaKaydi_Eklenen DEFAULT 0,
    TekrarSayisi    INT             NOT NULL CONSTRAINT DF_TaramaKaydi_Tekrar DEFAULT 0,
    HataliSayisi    INT             NOT NULL CONSTRAINT DF_TaramaKaydi_Hatali DEFAULT 0,
    HataMesaji      NVARCHAR(1000)  NULL,
    CONSTRAINT CK_TaramaKaydi_Durum  CHECK (Durum IN ('Calisiyor', 'Basarili', 'Hata')),
    CONSTRAINT CK_TaramaKaydi_Zaman  CHECK (BitisZamani >= BaslangicZamani),
    CONSTRAINT CK_TaramaKaydi_Sayilar CHECK (EklenenSayisi + TekrarSayisi + HataliSayisi <= BulunanSayisi)
);

/* ---------- Kullanıcı-haber ve kullanıcı-kategori ilişkileri ---------- */

CREATE TABLE dbo.OkumaGecmisi (
    KullaniciID  INT          NOT NULL CONSTRAINT FK_OkumaGecmisi_Kullanici
                              REFERENCES dbo.Kullanici (KullaniciID) ON DELETE CASCADE,
    HaberID      BIGINT       NOT NULL CONSTRAINT FK_OkumaGecmisi_Haber
                              REFERENCES dbo.Haber (HaberID) ON DELETE CASCADE,
    OkunmaTarihi DATETIME2(0) NOT NULL CONSTRAINT DF_OkumaGecmisi_Tarih DEFAULT SYSUTCDATETIME(),
    Kanal        VARCHAR(8)   NOT NULL,
    CONSTRAINT PK_OkumaGecmisi PRIMARY KEY (KullaniciID, HaberID),
    CONSTRAINT CK_OkumaGecmisi_Kanal CHECK (Kanal IN ('Web', 'Telegram'))
);

CREATE TABLE dbo.KayitliHaber (
    KullaniciID INT           NOT NULL CONSTRAINT FK_KayitliHaber_Kullanici
                              REFERENCES dbo.Kullanici (KullaniciID) ON DELETE CASCADE,
    HaberID     BIGINT        NOT NULL CONSTRAINT FK_KayitliHaber_Haber
                              REFERENCES dbo.Haber (HaberID) ON DELETE CASCADE,
    KayitTarihi DATETIME2(0)  NOT NULL CONSTRAINT DF_KayitliHaber_Tarih DEFAULT SYSUTCDATETIME(),
    Notu        NVARCHAR(500) NULL,
    CONSTRAINT PK_KayitliHaber PRIMARY KEY (KullaniciID, HaberID)
);

CREATE TABLE dbo.KullaniciIlgiAlani (
    KullaniciID   INT          NOT NULL CONSTRAINT FK_KullaniciIlgiAlani_Kullanici
                               REFERENCES dbo.Kullanici (KullaniciID) ON DELETE CASCADE,
    KategoriID    INT          NOT NULL CONSTRAINT FK_KullaniciIlgiAlani_Kategori
                               REFERENCES dbo.Kategori (KategoriID) ON DELETE CASCADE,
    EklenmeTarihi DATETIME2(0) NOT NULL CONSTRAINT DF_KullaniciIlgiAlani_Tarih DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_KullaniciIlgiAlani PRIMARY KEY (KullaniciID, KategoriID)
);

/* ---------- Sohbet ve agent ---------- */

CREATE TABLE dbo.Sohbet (
    SohbetID        BIGINT IDENTITY NOT NULL CONSTRAINT PK_Sohbet PRIMARY KEY,
    KullaniciID     INT             NOT NULL CONSTRAINT FK_Sohbet_Kullanici
                                    REFERENCES dbo.Kullanici (KullaniciID) ON DELETE CASCADE,
    Kanal           VARCHAR(8)      NOT NULL,
    Baslik          NVARCHAR(200)   NULL,
    BaslangicTarihi DATETIME2(0)    NOT NULL CONSTRAINT DF_Sohbet_Baslangic DEFAULT SYSUTCDATETIME(),
    SonMesajTarihi  DATETIME2(0)    NULL, -- tetikleyici günceller
    CONSTRAINT CK_Sohbet_Kanal CHECK (Kanal IN ('Web', 'Telegram'))
);

CREATE TABLE dbo.Mesaj (
    MesajID         BIGINT IDENTITY NOT NULL CONSTRAINT PK_Mesaj PRIMARY KEY,
    SohbetID        BIGINT          NOT NULL CONSTRAINT FK_Mesaj_Sohbet
                                    REFERENCES dbo.Sohbet (SohbetID) ON DELETE CASCADE,
    Rol             VARCHAR(10)     NOT NULL,
    Icerik          NVARCHAR(MAX)   NOT NULL,
    GonderimTarihi  DATETIME2(3)    NOT NULL CONSTRAINT DF_Mesaj_Gonderim DEFAULT SYSUTCDATETIME(),
    KullanilanModel VARCHAR(80)     NULL,
    CONSTRAINT CK_Mesaj_Rol    CHECK (Rol IN ('user', 'assistant', 'tool', 'system')),
    CONSTRAINT CK_Mesaj_Icerik CHECK (LEN(Icerik) > 0)
);

-- KullaniciID bilerek yok: SohbetID -> KullaniciID bağımlılığı BCNF'yi bozardı.
CREATE TABLE dbo.AgentArastirma (
    ArastirmaID         BIGINT IDENTITY NOT NULL CONSTRAINT PK_AgentArastirma PRIMARY KEY,
    SohbetID            BIGINT          NOT NULL CONSTRAINT FK_AgentArastirma_Sohbet
                                        REFERENCES dbo.Sohbet (SohbetID) ON DELETE CASCADE,
    Sorgu               NVARCHAR(500)   NOT NULL,
    Durum               VARCHAR(12)     NOT NULL CONSTRAINT DF_AgentArastirma_Durum DEFAULT 'Basladi',
    BaslangicZamani     DATETIME2(0)    NOT NULL CONSTRAINT DF_AgentArastirma_Baslangic DEFAULT SYSUTCDATETIME(),
    BitisZamani         DATETIME2(0)    NULL,
    KullanilanSaglayici VARCHAR(20)     NULL,
    HataMesaji          NVARCHAR(1000)  NULL,
    CONSTRAINT CK_AgentArastirma_Durum CHECK (Durum IN ('Basladi', 'Tamamlandi', 'Hata')),
    CONSTRAINT CK_AgentArastirma_Bitis CHECK ((Durum = 'Basladi' AND BitisZamani IS NULL)
                                           OR (Durum <> 'Basladi' AND BitisZamani IS NOT NULL))
);

CREATE TABLE dbo.ArastirmaSonuc (
    ArastirmaID BIGINT  NOT NULL CONSTRAINT FK_ArastirmaSonuc_Arastirma
                        REFERENCES dbo.AgentArastirma (ArastirmaID) ON DELETE CASCADE,
    HaberID     BIGINT  NOT NULL CONSTRAINT FK_ArastirmaSonuc_Haber REFERENCES dbo.Haber (HaberID),
    Sira        TINYINT NOT NULL,
    CONSTRAINT PK_ArastirmaSonuc PRIMARY KEY (ArastirmaID, HaberID),
    CONSTRAINT UQ_ArastirmaSonuc_Sira UNIQUE (ArastirmaID, Sira),
    CONSTRAINT CK_ArastirmaSonuc_Sira CHECK (Sira BETWEEN 1 AND 50)
);

CREATE TABLE dbo.AracCagrisi (
    CagriID      BIGINT IDENTITY NOT NULL CONSTRAINT PK_AracCagrisi PRIMARY KEY,
    ArastirmaID  BIGINT          NOT NULL CONSTRAINT FK_AracCagrisi_Arastirma
                                 REFERENCES dbo.AgentArastirma (ArastirmaID) ON DELETE CASCADE,
    AracAdi      VARCHAR(50)     NOT NULL,
    Parametreler NVARCHAR(MAX)   NULL,
    SonucOzeti   NVARCHAR(2000)  NULL,
    Basarili     BIT             NOT NULL,
    Zaman        DATETIME2(3)    NOT NULL CONSTRAINT DF_AracCagrisi_Zaman DEFAULT SYSUTCDATETIME(),
    CONSTRAINT CK_AracCagrisi_Parametreler CHECK (Parametreler IS NULL OR ISJSON(Parametreler) = 1)
);
GO

/* ---------- Tablo değerli parametre ---------- */

-- Toplayıcı ve agent, buldukları haberleri tek parametre olarak bu tiple gönderir.
CREATE TYPE dbo.HaberListesiTipi AS TABLE (
    Sira         INT            NOT NULL PRIMARY KEY,
    Baslik       NVARCHAR(500)  NOT NULL,
    Ozet         NVARCHAR(2000) NULL,
    Url          NVARCHAR(1000) NOT NULL,
    GorselUrl    NVARCHAR(1000) NULL,
    YayinTarihi  DATETIME2(0)   NULL,
    KaynakAd     NVARCHAR(100)  NULL,
    KaynakDomain VARCHAR(253)   NULL,
    KategoriSlug VARCHAR(80)    NULL
);
GO
