using Dapper;

namespace TeknoHaber.Tests;

public class TetikleyiciTestleri : TestBase
{
    private readonly int _kaynak;
    private readonly long _haber;

    public TetikleyiciTestleri()
    {
        _kaynak = KaynakEkle("a.com");
        _haber = HaberEkle(_kaynak, "Bir", "https://a.com/1");
    }

    private void Oku(int kullanici) =>
        Calistir("dbo.sp_HaberOkundu", new { KullaniciID = kullanici, HaberID = _haber, Kanal = "Web" });

    private int Sayac(long? haber = null) =>
        Baglanti.ExecuteScalar<int>("SELECT OkunmaSayisi FROM dbo.Haber WHERE HaberID = @id", new { id = haber ?? _haber });

    [Fact]
    public void OkununcaSayacArtar()
    {
        Oku(KullaniciEkle("ayse"));
        Assert.Equal(1, Sayac());
    }

    [Fact]
    public void IkinciOkumaSayaciDegistirmez()
    {
        var k = KullaniciEkle("ayse");
        Oku(k);
        Oku(k);
        Assert.Equal((1, 1), (Sayac(), Say("OkumaGecmisi")));
    }

    [Fact]
    public void TopluEklemedeSayacDogru()
    {
        foreach (var ad in new[] { "a", "b", "c" }) KullaniciEkle(ad);
        var ikinci = HaberEkle(_kaynak, "İki", "https://a.com/2");
        Baglanti.Execute("INSERT dbo.OkumaGecmisi (KullaniciID, HaberID, Kanal) SELECT KullaniciID, HaberID, 'Web' FROM dbo.Kullanici CROSS JOIN dbo.Haber");
        Assert.Equal((3, 3), (Sayac(), Sayac(ikinci)));
    }

    [Fact]
    public void OkumaBaskaHabereTasinirsaIkiSayacDaDuzelir()
    {
        Oku(KullaniciEkle("ayse"));
        var ikinci = HaberEkle(_kaynak, "İki", "https://a.com/2");
        Baglanti.Execute("UPDATE dbo.OkumaGecmisi SET HaberID = @ikinci", new { ikinci });
        Assert.Equal((0, 1), (Sayac(), Sayac(ikinci)));
    }

    [Fact]
    public void OkumaSilinirseSayacAzalir()
    {
        Oku(KullaniciEkle("a"));
        Oku(KullaniciEkle("b"));
        Baglanti.Execute("DELETE TOP (1) FROM dbo.OkumaGecmisi");
        Assert.Equal(1, Sayac());
    }

    [Fact]
    public void KullaniciSilinirseSayacAzalir()
    {
        var k = KullaniciEkle("ayse");
        Oku(k);
        Baglanti.Execute("DELETE dbo.Kullanici WHERE KullaniciID = @k", new { k });
        Assert.Equal(0, Sayac());
    }

    [Fact]
    public void MesajSonTarihiGunceller()
    {
        var s = SohbetEkle(KullaniciEkle("ayse"));
        MesajEkle(s, "2026-12-01T10:00:00");
        Assert.Equal(new DateTime(2026, 12, 1, 10, 0, 0), SonMesaj(s));
    }

    [Fact]
    public void EskiTarihliMesajSonTarihiGeriAlmaz()
    {
        var s = SohbetEkle(KullaniciEkle("ayse"));
        MesajEkle(s, "2026-12-01T10:00:00");
        MesajEkle(s, "2026-11-01T10:00:00");
        Assert.Equal(new DateTime(2026, 12, 1, 10, 0, 0), SonMesaj(s));
    }

    private void MesajEkle(long sohbet, string tarih) => Baglanti.Execute(
        "INSERT dbo.Mesaj (SohbetID, Rol, Icerik, GonderimTarihi) VALUES (@sohbet, 'user', N'x', @tarih)", new { sohbet, tarih });

    private DateTime SonMesaj(long sohbet) =>
        Baglanti.ExecuteScalar<DateTime>("SELECT SonMesajTarihi FROM dbo.Sohbet WHERE SohbetID = @sohbet", new { sohbet });

    [Fact]
    public void KarisikSilmedeHaberiOlanPasifOlurDigeriTaramalariylaSilinir()
    {
        var bos = KaynakEkle("b.com");
        Baglanti.Execute(
            "INSERT dbo.TaramaKaydi (KaynakID, BaslangicZamani, Durum) SELECT KaynakID, SYSUTCDATETIME(), 'Calisiyor' FROM dbo.Kaynak");
        Baglanti.Execute("DELETE FROM dbo.Kaynak WHERE KaynakID IN (@_kaynak, @bos)", new { _kaynak, bos });
        Assert.Equal((_kaynak, false), Baglanti.QuerySingle<(int, bool)>("SELECT KaynakID, AktifMi FROM dbo.Kaynak"));
        Assert.Equal(_kaynak, Baglanti.QuerySingle<int>("SELECT KaynakID FROM dbo.TaramaKaydi"));
    }
}
