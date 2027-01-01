using Dapper;

namespace TeknoHaber.Tests;

public class KategoriTestleri : TestBase
{
    private int UstunuAyarla(int kategori, int? ust) =>
        Baglanti.Execute("UPDATE dbo.Kategori SET UstKategoriID = @ust WHERE KategoriID = @kategori", new { kategori, ust });

    [Fact]
    public void IkiKategoriBirbirininUstuOlamaz()
    {
        var mobil = KategoriEkle("mobil");
        var android = KategoriEkle("android");
        UstunuAyarla(android, mobil);
        Assert.Equal(50016, HataNo(() => UstunuAyarla(mobil, android)));
        Assert.Null(Baglanti.ExecuteScalar<int?>("SELECT UstKategoriID FROM dbo.Kategori WHERE KategoriID = @mobil", new { mobil }));
    }

    [Fact]
    public void UcAdimliDonguDeEngellenir()
    {
        var a = KategoriEkle("a");
        var b = KategoriEkle("b");
        var c = KategoriEkle("c");
        UstunuAyarla(b, a);
        UstunuAyarla(c, b);
        Assert.Equal(50016, HataNo(() => UstunuAyarla(a, c)));
    }

    [Fact]
    public void DonguOlmayanTasimaYapilir()
    {
        var a = KategoriEkle("a");
        var b = KategoriEkle("b");
        var c = KategoriEkle("c");
        UstunuAyarla(c, b);
        UstunuAyarla(c, a);
        Assert.Equal(a, Baglanti.ExecuteScalar<int>("SELECT UstKategoriID FROM dbo.Kategori WHERE KategoriID = @c", new { c }));
    }

    [Fact]
    public void SilinenKategorininTekKategorisiOlanHaberleriDigereGecer()
    {
        var diger = KategoriEkle("diger");
        var uzay = KategoriEkle("uzay");
        var bilim = KategoriEkle("bilim");
        var kaynak = KaynakEkle("a.com");
        var yalnizUzay = HaberEkle(kaynak, "Bir", "https://a.com/1");
        var ikisi = HaberEkle(kaynak, "Iki", "https://a.com/2");
        Baglanti.Execute(
            """
            INSERT dbo.HaberKategori (HaberID, KategoriID, GuvenSkoru, AtamaYontemi) VALUES
            (@yalnizUzay, @uzay, 1, 'Manuel'), (@ikisi, @uzay, 1, 'Manuel'), (@ikisi, @bilim, 1, 'Manuel')
            """, new { yalnizUzay, ikisi, uzay, bilim });

        Calistir("dbo.sp_KategoriSil", new { KategoriID = uzay });

        Assert.Equal(0, Baglanti.ExecuteScalar<int>("SELECT COUNT(*) FROM dbo.Kategori WHERE KategoriID = @uzay", new { uzay }));
        Assert.Equal(diger, Baglanti.ExecuteScalar<int>("SELECT KategoriID FROM dbo.HaberKategori WHERE HaberID = @yalnizUzay", new { yalnizUzay }));
        Assert.Equal(bilim, Baglanti.ExecuteScalar<int>("SELECT KategoriID FROM dbo.HaberKategori WHERE HaberID = @ikisi", new { ikisi }));
    }

    [Fact]
    public void SilinenKategorininAltKategorileriBirUsteBaglanir()
    {
        KategoriEkle("diger");
        var mobil = KategoriEkle("mobil");
        var telefon = KategoriEkle("telefon");
        var android = KategoriEkle("android");
        UstunuAyarla(telefon, mobil);
        UstunuAyarla(android, telefon);

        Calistir("dbo.sp_KategoriSil", new { KategoriID = telefon });

        Assert.Equal(mobil, Baglanti.ExecuteScalar<int>("SELECT UstKategoriID FROM dbo.Kategori WHERE KategoriID = @android", new { android }));
    }

    [Fact]
    public void DigerSilinemez()
    {
        var diger = KategoriEkle("diger");
        Assert.Equal(50018, HataNo(() => Calistir("dbo.sp_KategoriSil", new { KategoriID = diger })));
    }

    [Fact]
    public void OlmayanKategoriHataVerir()
    {
        KategoriEkle("diger");
        Assert.Equal(50017, HataNo(() => Calistir("dbo.sp_KategoriSil", new { KategoriID = -1 })));
    }

    [Fact]
    public void SonYoneticiPasifeAlinamaz()
    {
        var admin = KullaniciEkle("yonetici", rol: "Admin");
        Assert.Equal(50015, HataNo(() => Baglanti.Execute("UPDATE dbo.Kullanici SET AktifMi = 0 WHERE KullaniciID = @admin", new { admin })));
        Assert.Equal(50015, HataNo(() => Baglanti.Execute("UPDATE dbo.Kullanici SET Rol = 'Kullanici' WHERE KullaniciID = @admin", new { admin })));
    }

    [Fact]
    public void BaskaYoneticiVarkenPasifeAlinabilir()
    {
        var admin = KullaniciEkle("yonetici", rol: "Admin");
        KullaniciEkle("yonetici2", rol: "Admin");
        Baglanti.Execute("UPDATE dbo.Kullanici SET AktifMi = 0 WHERE KullaniciID = @admin", new { admin });
        Assert.False(Baglanti.ExecuteScalar<bool>("SELECT AktifMi FROM dbo.Kullanici WHERE KullaniciID = @admin", new { admin }));
    }
}
