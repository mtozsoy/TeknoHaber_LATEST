-- İndeksler ve görünümler.
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/* ---------- Benzersizlik sağlayan filtreli indeksler ---------- */

-- Düz UNIQUE kısıtı tek bir NULL'a izin verir; e-postasız birden çok Telegram kullanıcısı olabilir.
CREATE UNIQUE INDEX IX_Kullanici_Eposta ON dbo.Kullanici (Eposta) WHERE Eposta IS NOT NULL;
CREATE UNIQUE INDEX IX_Kaynak_RssUrl ON dbo.Kaynak (RssUrl) WHERE RssUrl IS NOT NULL;

/* ---------- Sorgu indeksleri ---------- */

CREATE INDEX IX_Haber_YayinTarihi       ON dbo.Haber (YayinTarihi DESC);
CREATE INDEX IX_Haber_Kaynak            ON dbo.Haber (KaynakID);
CREATE INDEX IX_Haber_BaslikHash        ON dbo.Haber (BaslikHash, EklenmeTarihi);
CREATE INDEX IX_HaberKategori_Kategori  ON dbo.HaberKategori (KategoriID, HaberID);
CREATE INDEX IX_OkumaGecmisi_Haber      ON dbo.OkumaGecmisi (HaberID);
CREATE INDEX IX_TaramaKaydi_Kaynak      ON dbo.TaramaKaydi (KaynakID, TaramaID DESC);
CREATE INDEX IX_Sohbet_Kullanici        ON dbo.Sohbet (KullaniciID, SonMesajTarihi DESC);
CREATE INDEX IX_Mesaj_Sohbet            ON dbo.Mesaj (SohbetID, GonderimTarihi);
CREATE INDEX IX_AgentArastirma_Sohbet   ON dbo.AgentArastirma (SohbetID);
CREATE INDEX IX_AracCagrisi_Arastirma   ON dbo.AracCagrisi (ArastirmaID);
GO

CREATE INDEX IX_AnahtarKelime_Normal ON dbo.AnahtarKelime (KategoriID, KelimeNormal) INCLUDE (Agirlik);
CREATE INDEX IX_ArastirmaSonuc_Haber ON dbo.ArastirmaSonuc (HaberID);
GO

-- Yabancı anahtar indeksleri: haber, kategori veya kullanıcı silinirken cascade ve FK denetimi
-- tabloyu baştan sona taramasın.
CREATE INDEX IX_KayitliHaber_Haber          ON dbo.KayitliHaber (HaberID);
CREATE INDEX IX_KullaniciIlgiAlani_Kategori ON dbo.KullaniciIlgiAlani (KategoriID);
CREATE INDEX IX_Kategori_UstKategori        ON dbo.Kategori (UstKategoriID);
CREATE INDEX IX_HesapBaglamaKodu_Kullanici  ON dbo.HesapBaglamaKodu (KullaniciID);
GO

/* ---------- Görünümler ---------- */

-- Haber, kaynağı ve tüm kategorileri tek satırda (en güvenilir kategori önce).
CREATE VIEW dbo.vw_HaberDetay
AS
SELECT h.HaberID, h.Baslik, h.Ozet, h.Url, h.GorselUrl, h.YayinTarihi, h.EklenmeTarihi, h.OkunmaSayisi,
       k.KaynakID, k.Ad AS KaynakAd, k.AnaDomain AS KaynakDomain,
       (SELECT STRING_AGG(kt.Ad, N', ') WITHIN GROUP (ORDER BY hk.GuvenSkoru DESC, kt.Ad)
        FROM dbo.HaberKategori hk JOIN dbo.Kategori kt ON kt.KategoriID = hk.KategoriID
        WHERE hk.HaberID = h.HaberID) AS Kategoriler
FROM dbo.Haber h
JOIN dbo.Kaynak k ON k.KaynakID = h.KaynakID;
GO

-- Kategori başına haber sayısı; haberi olmayan kategori 0 ile görünür.
CREATE VIEW dbo.vw_KategoriIstatistik
AS
SELECT kt.KategoriID, kt.Ad,
       COUNT(h.HaberID) AS HaberSayisi,
       COUNT(CASE WHEN COALESCE(h.YayinTarihi, h.EklenmeTarihi) >= DATEADD(HOUR, -24, SYSUTCDATETIME()) THEN 1 END) AS Son24Saat,
       ISNULL(SUM(h.OkunmaSayisi), 0) AS ToplamOkunma
FROM dbo.Kategori kt
LEFT JOIN dbo.HaberKategori hk ON hk.KategoriID = kt.KategoriID
LEFT JOIN dbo.Haber h ON h.HaberID = hk.HaberID
GROUP BY kt.KategoriID, kt.Ad;
GO

-- Kaynağın son tarama durumu ve başarı oranı (hiç taranmadıysa NULL).
CREATE VIEW dbo.vw_KaynakSaglik
AS
SELECT k.KaynakID, k.Ad, k.AktifMi, son.BaslangicZamani AS SonTarama, son.Durum AS SonDurum,
       ozet.TaramaSayisi,
       CAST(100.0 * ozet.Basarili / NULLIF(ozet.TaramaSayisi, 0) AS DECIMAL(5, 2)) AS BasariOrani
FROM dbo.Kaynak k
OUTER APPLY (SELECT TOP (1) t.BaslangicZamani, t.Durum FROM dbo.TaramaKaydi t
             WHERE t.KaynakID = k.KaynakID ORDER BY t.TaramaID DESC) son
CROSS APPLY (SELECT COUNT(*) AS TaramaSayisi, COUNT(CASE WHEN t.Durum = 'Basarili' THEN 1 END) AS Basarili
             FROM dbo.TaramaKaydi t WHERE t.KaynakID = k.KaynakID) ozet;
GO
