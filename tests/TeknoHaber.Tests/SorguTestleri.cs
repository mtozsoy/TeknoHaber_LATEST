using System.Data;
using Dapper;

namespace TeknoHaber.Tests;

public class SorguTestleri : TestBase
{
    private readonly int _kaynak;

    public SorguTestleri() => _kaynak = KaynakEkle("a.com");

    private sealed class Satir
    {
        public long HaberID { get; set; }
        public string Baslik { get; set; } = "";
        public string? Kategoriler { get; set; }
        public int ToplamSayi { get; set; }
    }

    private long Haber(string baslik, int gunOnce = 0, params int[] kategoriler)
    {
        var id = HaberEkle(_kaynak, baslik, $"https://a.com/{Guid.NewGuid()}");
        Baglanti.Execute("UPDATE dbo.Haber SET YayinTarihi = DATEADD(DAY, -@gunOnce, SYSUTCDATETIME()) WHERE HaberID = @id", new { id, gunOnce });
        var skor = 0.9m;
        foreach (var k in kategoriler)
            Baglanti.Execute("INSERT dbo.HaberKategori VALUES (@id, @k, @skor, 'Manuel')", new { id, k, skor = skor -= 0.1m });
        return id;
    }

    private List<Satir> Sorgula(string yordam, object p) =>
        Baglanti.Query<Satir>(yordam, p, commandType: CommandType.StoredProcedure).ToList();

    private List<Satir> Ara(object p) => Sorgula("dbo.sp_HaberAra", p);

    [Fact]
    public void IkiKategoriliHaberTekSatirDoner()
    {
        Haber("Bir", 0, KategoriEkle("mobil"), KategoriEkle("bilim"));
        Assert.Equal("mobil, bilim", Assert.Single(Ara(new { })).Kategoriler);
    }

    [Theory]
    [InlineData("istanbul")]
    [InlineData("YAPAY ZEKA")]
    public void AramaHarfVeNoktaFarkiniYokSayar(string metin)
    {
        Haber("İSTANBUL'da yapay zekâ zirvesi");
        Haber("Başka haber");
        Assert.Single(Ara(new { Metin = metin }));
    }

    [Theory]
    [InlineData("%")]
    [InlineData("_")]
    [InlineData("[a")]
    public void JokerKarakterDuzMetinSayilir(string metin)
    {
        Haber("Sıradan haber");
        var id = Haber($"İçinde {metin} geçen");
        Assert.Equal(id, Assert.Single(Ara(new { Metin = metin })).HaberID);
    }

    [Fact]
    public void BosMetinHepsiniGetirir()
    {
        Haber("Bir");
        Assert.Single(Ara(new { Metin = "  " }));
    }

    [Fact]
    public void UstKategoriAltlariniKapsar()
    {
        int ust = KategoriEkle("ust"), alt = KategoriEkle("alt");
        Baglanti.Execute("UPDATE dbo.Kategori SET UstKategoriID = @ust WHERE KategoriID = @alt", new { ust, alt });
        Haber("Altta", 0, alt);
        Haber("Her ikisinde", 0, ust, alt);
        Assert.Equal(2, Ara(new { KategoriID = ust }).Count);
    }

    [Fact]
    public void TarihAraligiVeKaynakSuzer()
    {
        Haber("Yeni");
        Haber("Eski", 10);
        Assert.Equal("Yeni", Assert.Single(Ara(new { Baslangic = DateTime.UtcNow.AddDays(-2), KaynakID = _kaynak })).Baslik);
        Assert.Equal("Eski", Assert.Single(Ara(new { Bitis = DateTime.UtcNow.AddDays(-2) })).Baslik);
        Assert.Empty(Ara(new { KaynakID = -1 }));
    }

    [Fact]
    public void SayfalamaCakismaz()
    {
        for (var i = 0; i < 5; i++) Haber($"Haber {i}", i);
        var sayfalar = new[] { 1, 2, 3 }.Select(s => Ara(new { Sayfa = s, SayfaBoyutu = 2 })).ToList();
        Assert.Equal([2, 2, 1], sayfalar.Select(s => s.Count));
        Assert.Equal(5, sayfalar.SelectMany(s => s).Select(h => h.HaberID).Distinct().Count());
        Assert.All(sayfalar.SelectMany(s => s), h => Assert.Equal(5, h.ToplamSayi));
        Assert.Equal("Haber 0", sayfalar[0][0].Baslik);
    }

    [Fact]
    public void GecersizSayfaDegerleriDuzeltilir()
    {
        Haber("Bir");
        Assert.Single(Ara(new { Sayfa = 0, SayfaBoyutu = -5 }));
    }

    [Fact]
    public void OkunanHaberOkunmamisaGelmez()
    {
        var k = KullaniciEkle("ayse");
        long okunan = Haber("Okunan"), yeni = Haber("Yeni");
        Calistir("dbo.sp_HaberOkundu", new { KullaniciID = k, HaberID = okunan, Kanal = "Web" });
        Assert.Equal(yeni, Assert.Single(Sorgula("dbo.sp_OkunmamisHaberler", new { KullaniciID = k })).HaberID);
    }

    [Fact]
    public void IlgiAlaniOnceGelir()
    {
        var k = KullaniciEkle("ayse");
        int uzay = KategoriEkle("uzay"), oyun = KategoriEkle("oyun");
        Baglanti.Execute("INSERT dbo.KullaniciIlgiAlani (KullaniciID, KategoriID) VALUES (@k, @uzay)", new { k, uzay });
        Haber("Yeni oyun", 0, oyun);
        Haber("Eski uzay", 5, uzay);
        Assert.Equal(["Eski uzay", "Yeni oyun"],
            Sorgula("dbo.sp_OkunmamisHaberler", new { KullaniciID = k }).Select(h => h.Baslik));
        Assert.Equal("Yeni oyun",
            Assert.Single(Sorgula("dbo.sp_OkunmamisHaberler", new { KullaniciID = k, KategoriID = oyun })).Baslik);
    }

    [Fact]
    public void BosKategoriIstatistikteSifirGorunur()
    {
        int dolu = KategoriEkle("dolu");
        KategoriEkle("bos");
        Haber("Bir", 0, dolu);
        Assert.Equal([("bos", 0), ("dolu", 1)],
            Baglanti.Query<(string, int)>("SELECT Ad, HaberSayisi FROM dbo.vw_KategoriIstatistik ORDER BY Ad"));
        Assert.Equal([("dolu", 1, 1L), ("bos", 0, 2L)], Baglanti.Query<(string, int, long)>(
            "dbo.sp_KategoriIstatistikleri", new { Gun = 7 }, commandType: CommandType.StoredProcedure));
    }

    [Fact]
    public void KaynakSagligiOraniHesaplanir()
    {
        KaynakEkle("b.com");
        Baglanti.Execute(
            """
            INSERT dbo.TaramaKaydi (KaynakID, BaslangicZamani, BitisZamani, Durum) VALUES
            (@_kaynak, '2026-12-01', '2026-12-01', 'Hata'), (@_kaynak, '2026-12-02', '2026-12-02', 'Basarili'),
            (@_kaynak, '2026-12-03', '2026-12-03', 'Basarili')
            """, new { _kaynak });
        Assert.Equal([("a.com", 3, 66.67m, "Basarili"), ("b.com", 0, null, null)],
            Baglanti.Query<(string, int, decimal?, string?)>(
                "SELECT Ad, TaramaSayisi, BasariOrani, SonDurum FROM dbo.vw_KaynakSaglik ORDER BY Ad"));
    }

    [Fact]
    public void GunlukOzetKategoriBasinaEnCokOkunanUcHaber()
    {
        var k = KategoriEkle("mobil");
        for (var i = 1; i <= 4; i++)
            Baglanti.Execute("UPDATE dbo.Haber SET OkunmaSayisi = @i WHERE HaberID = @id", new { i, id = Haber($"H{i}", 0, k) });
        Haber("Dünkü", 1, k);
        Assert.Equal(["H4", "H3", "H2"], Baglanti.Query<(string Kategori, long Sira, string Baslik)>(
            "SET NOCOUNT ON; EXEC dbo.sp_GunlukOzet").Select(s => s.Baslik));
    }
}
