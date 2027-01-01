using Dapper;

namespace TeknoHaber.Tests;

/// <summary>Örnek veri scriptini boşaltılmış test veritabanına bir kez yükler.</summary>
public class OrnekVeriTestleri : TestBase
{
    private static readonly string[] Tablolar =
    [
        "Kullanici", "HesapBaglamaKodu", "TelegramHesap", "Kategori", "AnahtarKelime", "Kaynak", "Haber", "HaberKategori",
        "TaramaKaydi", "OkumaGecmisi", "KayitliHaber", "KullaniciIlgiAlani", "Sohbet", "Mesaj", "AgentArastirma",
        "ArastirmaSonuc", "AracCagrisi",
    ];

    public OrnekVeriTestleri() =>
        VeritabaniFixture.Sqlcmd("-d", VeritabaniFixture.Veritabani, "-i", "06_ornek_veri.sql");

    [Fact]
    public void OrnekVeriMiktarlari()
    {
        Assert.Equal((3, 4, 3), (Say("Kullanici"), Say("Sohbet"), Say("AgentArastirma")));
        Assert.InRange(Say("Kategori"), 14, 30);
        Assert.InRange(Say("AnahtarKelime"), 140, 300);
        Assert.InRange(Say("Kaynak"), 20, 100);
        Assert.InRange(Say("Haber"), 80, 120);
    }

    [Fact]
    public void HicbirTabloBosDegil() => Assert.DoesNotContain(Tablolar, t => Say(t) == 0);

    [Fact]
    public void HerAnaKategorideHaberVar() =>
        Assert.Empty(Baglanti.Query<string>(
            """
            SELECT Slug FROM dbo.Kategori k WHERE UstKategoriID IS NULL
              AND NOT EXISTS (SELECT 1 FROM dbo.HaberKategori hk WHERE hk.KategoriID = k.KategoriID)
            """));

    [Fact]
    public void SayaclarTutarli()
    {
        Assert.Equal(0, Baglanti.ExecuteScalar<int>(
            """
            SELECT COUNT(*) FROM dbo.Haber h
            WHERE h.OkunmaSayisi <> (SELECT COUNT(*) FROM dbo.OkumaGecmisi o WHERE o.HaberID = h.HaberID)
            """));
        Assert.True(Baglanti.ExecuteScalar<int>("SELECT SUM(OkunmaSayisi) FROM dbo.Haber") > 0);
    }

    [Fact]
    public void TurkceKarakterlerBozulmamis() =>
        Assert.Equal("Yapay Zekâ ve Makine Öğrenmesi",
            Baglanti.ExecuteScalar<string>("SELECT Ad FROM dbo.Kategori WHERE Slug = 'yapay-zeka'"));

    // Uydurma haberler gerçek yayınlara atfedilmemeli.
    [Fact]
    public void OrnekHaberlerYalnizOrnekKaynaklarda() =>
        Assert.Equal(0, Baglanti.ExecuteScalar<int>(
            """
            SELECT COUNT(*) FROM dbo.Haber h JOIN dbo.Kaynak k ON k.KaynakID = h.KaynakID
            WHERE k.AnaDomain NOT LIKE '%.teknohaber.test' OR h.Url NOT LIKE N'https://' + k.AnaDomain + N'/%'
            """));
}
