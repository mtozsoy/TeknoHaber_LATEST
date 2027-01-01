using System.Data;
using Dapper;

namespace TeknoHaber.Tests;

public class HaberEkleTestleri : TestBase
{
    private readonly int _kaynak;

    public HaberEkleTestleri()
    {
        _kaynak = KaynakEkle("a.com");
        KategoriEkle("yapay-zeka", ("yapay zekâ", 1m), ("ai", 1m), ("OpenAI", 1m));
        KategoriEkle("siber-guvenlik", ("siber saldırı", 1m));
        KategoriEkle("robotik", ("robot", 1m));
        KategoriEkle("diger");
    }

    private (long id, string sonuc) Ekle(string baslik, string url = "https://a.com/1", string? ozet = null, string? slug = null)
    {
        var p = new DynamicParameters(new
        {
            KaynakID = _kaynak, Baslik = baslik, Ozet = ozet, Url = url, EklemeYolu = "Toplayici", KategoriSlug = slug,
        });
        p.Add("HaberID", dbType: DbType.Int64, direction: ParameterDirection.Output);
        p.Add("Sonuc", dbType: DbType.AnsiString, size: 12, direction: ParameterDirection.Output);
        Calistir("dbo.sp_HaberEkle", p);
        return (p.Get<long>("HaberID"), p.Get<string>("Sonuc"));
    }

    private List<(string Slug, decimal Skor, string Yontem)> Kategoriler(long haberId) =>
        Baglanti.Query<(string, decimal, string)>(
            """
            SELECT k.Slug, hk.GuvenSkoru, hk.AtamaYontemi FROM dbo.HaberKategori hk
            JOIN dbo.Kategori k ON k.KategoriID = hk.KategoriID WHERE hk.HaberID = @haberId ORDER BY k.Slug
            """, new { haberId }).ToList();

    [Fact]
    public void YeniHaberEklenirVeKategorilenir()
    {
        var (id, sonuc) = Ekle("Google yeni yapay zeka modelini duyurdu");
        Assert.Equal("Eklendi", sonuc);
        Assert.Equal([("yapay-zeka", 0.40m, "AnahtarKelime")], Kategoriler(id));
    }

    [Fact]
    public void IkiKategoriyeBirdenAtanabilir() =>
        Assert.Equal(["siber-guvenlik", "yapay-zeka"],
            Kategoriler(Ekle("Yapay zeka destekli siber saldırı").id).Select(k => k.Slug));

    [Fact]
    public void EslesmeYoksaDigerAtanir() =>
        Assert.Equal([("diger", 0m, "AnahtarKelime")], Kategoriler(Ekle("Hava bugün güzel").id));

    [Fact]
    public void YalnizOzettekiTekKelimeYetmez() =>
        Assert.Equal("diger", Kategoriler(Ekle("Hava bugün güzel", ozet: "yapay zeka").id).Single().Slug);

    [Fact]
    public void SkorBiriGecmez() =>
        Assert.Equal(1.00m, Kategoriler(Ekle("OpenAI AI yapay zeka", ozet: "OpenAI AI yapay zeka").id).Single().Skor);

    [Fact]
    public void KisaKelimeBaskaKelimeninIcindeEslesmez() =>
        Assert.Equal("diger", Kategoriler(Ekle("Officials said no to aid").id).Single().Slug);

    [Theory]
    [InlineData("New AI chip")]
    [InlineData("YAPAY ZEKANIN geleceği")]
    public void BuyukHarfliKelimeEslesir(string baslik) =>
        Assert.Equal("yapay-zeka", Kategoriler(Ekle(baslik).id).Single().Slug);

    [Fact]
    public void UzunKelimeTurkceEkleriyleEslesir() =>
        Assert.Equal("robotik", Kategoriler(Ekle("Robotların yarışı").id).Single().Slug);

    [Fact]
    public void AyniUrlMevcutKimligiDondurur()
    {
        var ilk = Ekle("Birinci başlık");
        Assert.Equal((ilk.id, "UrlTekrar"), Ekle("Bambaşka başlık"));
        Assert.Equal(1, Say("Haber"));
    }

    [Fact]
    public void AyniBaslikBaskaUrlTekrarSayilir()
    {
        var ilk = Ekle("Apple yeni telefonu tanıttı");
        Assert.Equal((ilk.id, "BaslikTekrar"), Ekle("APPLE, yeni telefonu tanıttı!", "https://a.com/2"));
    }

    [Fact]
    public void YetmisIkiSaattenEskiBaslikTekrarDegil()
    {
        var (id, _) = Ekle("Haftalık bülten");
        Baglanti.Execute("UPDATE dbo.Haber SET EklenmeTarihi = DATEADD(HOUR, -73, SYSUTCDATETIME()) WHERE HaberID = @id", new { id });
        Assert.Equal("Eklendi", Ekle("Haftalık bülten", "https://a.com/2").sonuc);
    }

    [Fact]
    public void NoktalamaBasliklariTekrarSayilmaz()
    {
        Assert.Equal("Eklendi", Ekle("!!!").sonuc);
        Assert.Equal("Eklendi", Ekle("???", "https://a.com/2").sonuc);
    }

    [Fact]
    public void SlugVerilirseLlmAtamasiYapilir() =>
        Assert.Equal([("robotik", 0.90m, "LLM")], Kategoriler(Ekle("Yapay zeka", slug: "robotik").id));

    [Fact]
    public void GecersizSlugAnahtarKelimeyeDuser() =>
        Assert.Equal([("yapay-zeka", 0.40m, "AnahtarKelime")], Kategoriler(Ekle("Yapay zeka", slug: "uydurma").id));

    [Fact]
    public void HataliHaberKategoriyleBirlikteGeriAlinir()
    {
        Assert.Equal(547, HataNo(() => Ekle("Yapay zeka", "ftp://a.com/1")));
        Assert.Equal(0, Say("Haber"));
    }

    [Theory]
    [InlineData("httpjavascript://y")]
    [InlineData("javascript:alert(1)")]
    public void HttpOlmayanAdresReddedilir(string url) => Assert.Equal(547, HataNo(() => Ekle("Yapay zeka", url)));

    [Fact]
    public void IcYordamTransactionsizCagrilamaz() =>
        Assert.Equal(50001, HataNo(() => Baglanti.Execute(
            """
            DECLARE @id BIGINT, @s VARCHAR(12);
            EXEC dbo.sp_HaberEkleIc @KaynakID = @k, @Baslik = N'x', @Url = N'https://a.com/1', @EklemeYolu = 'Manuel',
                 @HaberID = @id OUTPUT, @Sonuc = @s OUTPUT
            """, new { k = _kaynak })));
}
