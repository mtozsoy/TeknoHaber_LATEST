using Dapper;

namespace TeknoHaber.Tests;

public class SemaTestleri : TestBase
{
    [Fact]
    public void OnYediTabloVar() =>
        Assert.Equal(17, Baglanti.ExecuteScalar<int>("SELECT COUNT(*) FROM sys.tables"));

    [Fact]
    public void IkiEpostasizKullaniciEklenebilir()
    {
        KullaniciEkle("tg_1", sifreli: false);
        KullaniciEkle("tg_2", sifreli: false);
        Assert.Equal(2, Say("Kullanici"));
    }

    [Fact]
    public void AyniEpostaReddedilir()
    {
        KullaniciEkle("ayse");
        Assert.Equal(2601, HataNo(() => Baglanti.Execute(
            "INSERT dbo.Kullanici (KullaniciAdi, Eposta) VALUES (N'baska', N'ayse@ornek.test')")));
    }

    [Fact]
    public void HttpOlmayanUrlReddedilir()
    {
        var kaynak = KaynakEkle("a.com");
        Assert.Equal(547, HataNo(() => HaberEkle(kaynak, "x", "ftp://a.com/x")));
    }

    [Fact]
    public void AyniUrlIkinciKezEklenemez()
    {
        var kaynak = KaynakEkle("a.com");
        HaberEkle(kaynak, "x", "https://a.com/x");
        Assert.Equal(2627, HataNo(() => HaberEkle(kaynak, "y", "https://a.com/x")));
    }

    [Fact]
    public void RssKaynagiRssUrlsizReddedilir() =>
        Assert.Equal(547, HataNo(() => Baglanti.Execute(
            "INSERT dbo.Kaynak (Ad, AnaDomain, KaynakTuru) VALUES (N'x', 'x.com', 'RSS')")));

    [Fact]
    public void BuyukHarfliSlugReddedilir() =>
        Assert.Equal(547, HataNo(() => KategoriEkle("Yapay-Zeka")));

    [Fact]
    public void BasladiDurumundaBitisZamaniOlamaz()
    {
        var sohbet = SohbetEkle(KullaniciEkle("ayse"));
        Assert.Equal(547, HataNo(() => Baglanti.Execute(
            "INSERT dbo.AgentArastirma (SohbetID, Sorgu, BitisZamani) VALUES (@sohbet, N'x', SYSUTCDATETIME())",
            new { sohbet })));
    }

    [Theory]
    [InlineData("Apple, yeni M6'yı tanıttı!", "apple  yeni m6 yı TANITTI", true)]
    [InlineData("İstanbul’da zirve", "ISTANBUL'DA ZİRVE", true)]
    [InlineData("C++ 26 yayınlandı", "C 26 yayınlandı", false)]
    public void BaslikHashNoktalamaVeHarfFarkiniYokSayar(string a, string b, bool esit) =>
        Assert.Equal(esit, Baglanti.ExecuteScalar<bool>(
            "SELECT CAST(IIF(dbo.fn_BaslikHash(@a) = dbo.fn_BaslikHash(@b), 1, 0) AS BIT)", new { a, b }));

    [Fact]
    public void TumKisitlarAdlandirilmis() =>
        Assert.Empty(Baglanti.Query<string>(
            """
            SELECT k.name FROM (
                SELECT name, parent_object_id, is_system_named FROM sys.key_constraints
                UNION ALL SELECT name, parent_object_id, is_system_named FROM sys.check_constraints
                UNION ALL SELECT name, parent_object_id, is_system_named FROM sys.default_constraints
                UNION ALL SELECT name, parent_object_id, is_system_named FROM sys.foreign_keys) k
            JOIN sys.tables t ON t.object_id = k.parent_object_id
            WHERE k.is_system_named = 1
            """));

    [Fact]
    public void BaskaVeritabaniAdiylaKurulumDurur()
    {
        var hata = Assert.Throws<InvalidOperationException>(() => VeritabaniFixture.Sqlcmd(
            "-v", "VeritabaniAdi=BaskaBirVeritabani", "-i", "01_veritabani_olustur.sql"));
        Assert.Contains("TeknoHaberDB", hata.Message);
    }
}
