using System.Data;
using Dapper;

namespace TeknoHaber.Tests;

public class ArastirmaTestleri : TestBase
{
    private readonly long _arastirma;

    public ArastirmaTestleri()
    {
        KategoriEkle("diger");
        _arastirma = Baglanti.ExecuteScalar<long>(
            "INSERT dbo.AgentArastirma (SohbetID, Sorgu) OUTPUT inserted.ArastirmaID VALUES (@s, N'nvidia')",
            new { s = SohbetEkle(KullaniciEkle("ayse")) });
    }

    private void Kaydet(DataTable haberler) => Calistir("dbo.sp_ArastirmaSonucKaydet", new
    {
        ArastirmaID = _arastirma, Haberler = haberler.AsTableValuedParameter("dbo.HaberListesiTipi"), Saglayici = "Gemini",
    });

    private (string Durum, string? Saglayici, string? Hata, DateTime? Bitis) Durum() =>
        Baglanti.QuerySingle<(string, string?, string?, DateTime?)>(
            "SELECT Durum, KullanilanSaglayici, HataMesaji, BitisZamani FROM dbo.AgentArastirma WHERE ArastirmaID = @_arastirma",
            new { _arastirma });

    [Fact]
    public void SonuclarSirasiylaBaglanir()
    {
        Kaydet(HaberListesi(("Bir", "https://x.com/1"), ("İki", "https://x.com/2"), ("Üç", "https://x.com/3")));
        Assert.Equal([(1, "Bir"), (2, "İki"), (3, "Üç")], Baglanti.Query<(int, string)>(
            "SELECT CAST(s.Sira AS INT), h.Baslik FROM dbo.ArastirmaSonuc s JOIN dbo.Haber h ON h.HaberID = s.HaberID ORDER BY s.Sira"));
        Assert.Equal(("Tamamlandi", "Gemini"), (Durum().Durum, Durum().Saglayici));
        Assert.NotNull(Durum().Bitis);
    }

    [Fact]
    public void BilinmeyenKaynakBirKezOlusturulur()
    {
        Kaydet(HaberListesi(("Bir", "https://x.com/1"), ("İki", "https://x.com/2")));
        Assert.Equal(("ornek.test", "AgentBulgu"),
            Baglanti.QuerySingle<(string, string)>("SELECT AnaDomain COLLATE Latin1_General_BIN, KaynakTuru FROM dbo.Kaynak"));
    }

    [Fact]
    public void BirHataHepsiniGeriAlir()
    {
        Assert.Equal(547, HataNo(() => Kaydet(HaberListesi(
            ("Bir", "https://x.com/1"), ("İki", "https://x.com/2"), ("Üç", "ftp://x.com/3"), ("Dört", "https://x.com/4")))));
        Assert.Equal((0, 0, 0), (Say("Haber"), Say("Kaynak"), Say("ArastirmaSonuc")));
        Assert.Equal("Hata", Durum().Durum);
        Assert.Contains("CK_Haber_Url", Durum().Hata);
    }

    [Fact]
    public void AyniHaberIkiKezGelirseBirKezBaglanir()
    {
        Kaydet(HaberListesi(("Bir", "https://x.com/1"), ("İki", "https://x.com/2"), ("Bir", "https://x.com/1")));
        Assert.Equal(2, Say("ArastirmaSonuc"));
        Assert.Equal("Tamamlandi", Durum().Durum);
    }

    [Fact]
    public void SistemdekiHaberYenidenEklenmez()
    {
        var id = HaberEkle(KaynakEkle("a.com"), "Eski", "https://x.com/1");
        Kaydet(HaberListesi(("Bir", "https://x.com/1")));
        Assert.Equal(1, Say("Haber"));
        Assert.Equal(id, Baglanti.QuerySingle<long>("SELECT HaberID FROM dbo.ArastirmaSonuc"));
    }

    [Fact]
    public void TamamlanmisArastirmaReddedilir()
    {
        Kaydet(HaberListesi(("Bir", "https://x.com/1")));
        Assert.Equal(50003, HataNo(() => Kaydet(HaberListesi(("İki", "https://x.com/2")))));
        Assert.Equal(("Tamamlandi", 1), (Durum().Durum, Say("Haber")));
    }
}
