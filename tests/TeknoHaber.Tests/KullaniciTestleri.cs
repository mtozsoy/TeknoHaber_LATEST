using System.Data;
using Dapper;

namespace TeknoHaber.Tests;

public class KullaniciTestleri : TestBase
{
    private const long Chat = 555;
    private readonly int _web;

    public KullaniciTestleri() => _web = KullaniciEkle("ayse");

    private int TelegramKullanicisi(long chat = Chat)
    {
        var p = new DynamicParameters(new { ChatID = chat, TelegramKullaniciAdi = "ayse_tg" });
        p.Add("KullaniciID", dbType: DbType.Int32, direction: ParameterDirection.Output);
        Calistir("dbo.sp_TelegramKullaniciGetirVeyaOlustur", p);
        return p.Get<int>("KullaniciID");
    }

    private (string Kod, DateTime SonKullanma) KodOlustur(int? kullanici = null)
    {
        var p = new DynamicParameters(new { KullaniciID = kullanici ?? _web });
        p.Add("Kod", dbType: DbType.AnsiStringFixedLength, size: 8, direction: ParameterDirection.Output);
        p.Add("SonKullanma", dbType: DbType.DateTime2, direction: ParameterDirection.Output);
        Calistir("dbo.sp_BaglamaKoduOlustur", p);
        return (p.Get<string>("Kod"), p.Get<DateTime>("SonKullanma"));
    }

    private string Bagla(string kod, long chat = Chat, int hataAdimi = 0)
    {
        var p = new DynamicParameters(new { ChatID = chat, Kod = kod, TestHataAdimi = hataAdimi });
        p.Add("Sonuc", dbType: DbType.AnsiString, size: 15, direction: ParameterDirection.Output);
        Calistir("dbo.sp_TelegramHesabiBagla", p);
        return p.Get<string>("Sonuc");
    }

    private long HaberHazirla() => HaberEkle(KaynakEkle("a.com"), "Bir", "https://a.com/1");

    private void Oku(int kullanici, long haber) =>
        Calistir("dbo.sp_HaberOkundu", new { KullaniciID = kullanici, HaberID = haber, Kanal = "Web" });

    private int Sayac() => Baglanti.ExecuteScalar<int>("SELECT OkunmaSayisi FROM dbo.Haber");

    private int SahipSayisi(string tablo, int kullanici) =>
        Baglanti.ExecuteScalar<int>($"SELECT COUNT(*) FROM dbo.{tablo} WHERE KullaniciID = @kullanici", new { kullanici });

    [Fact]
    public void YeniChatKullaniciOlusturur()
    {
        var id = TelegramKullanicisi();
        Assert.Equal("tg_555", Baglanti.ExecuteScalar<string>("SELECT KullaniciAdi FROM dbo.Kullanici WHERE KullaniciID = @id", new { id }));
        Assert.Equal(1, SahipSayisi("TelegramHesap", id));
    }

    [Fact]
    public void AyniChatAyniKullaniciyiDondurur()
    {
        Assert.Equal(TelegramKullanicisi(), TelegramKullanicisi());
        Assert.Equal(2, Say("Kullanici"));
    }

    [Fact]
    public void KullaniciAdiAlinmissaYineDeOlusturulur()
    {
        var sahte = KullaniciEkle("tg_555");
        Assert.NotEqual(sahte, TelegramKullanicisi());
    }

    [Fact]
    public void KodSekizKarakterVeOnDakika()
    {
        var (kod, son) = KodOlustur();
        Assert.Matches("^[A-HJ-NP-Z2-9]{8}$", kod);
        Assert.InRange(son - DateTime.UtcNow, TimeSpan.FromMinutes(9.9), TimeSpan.FromMinutes(10.1));
    }

    [Fact]
    public void OlmayanKullaniciyaKodVerilmez() => Assert.Equal(50005, HataNo(() => KodOlustur(-1)));

    [Fact]
    public void YeniKodEskisiniGecersizKilar()
    {
        var eski = KodOlustur().Kod;
        KodOlustur();
        Assert.Equal(50010, HataNo(() => Bagla(eski)));
    }

    [Fact]
    public void SahipsizChatKucukHarfliKodlaDaBaglanir()
    {
        Assert.Equal("Baglandi", Bagla(KodOlustur().Kod.ToLowerInvariant()));
        Assert.Equal(1, SahipSayisi("TelegramHesap", _web));
    }

    [Fact]
    public void TelegramKullanicisiBirlestirilir()
    {
        var tg = TelegramKullanicisi();
        var haber = HaberHazirla();
        var kategori = KategoriEkle("uzay");
        SohbetEkle(tg, "Telegram");
        Oku(tg, haber);
        Baglanti.Execute("INSERT dbo.KayitliHaber (KullaniciID, HaberID) VALUES (@tg, @haber)", new { tg, haber });
        Baglanti.Execute("INSERT dbo.KullaniciIlgiAlani (KullaniciID, KategoriID) VALUES (@tg, @kategori)", new { tg, kategori });

        Assert.Equal("Birlestirildi", Bagla(KodOlustur().Kod));

        Assert.All(new[] { "Sohbet", "OkumaGecmisi", "KayitliHaber", "KullaniciIlgiAlani", "TelegramHesap", "Kullanici" },
            tablo => Assert.Equal((1, 0), (SahipSayisi(tablo, _web), SahipSayisi(tablo, tg))));
        Assert.Equal(1, Sayac()); // yalnız Telegram okumuştu: sayaç değişmez
    }

    [Fact]
    public void OrtakKayitlarBirlestirmedeTekeIner()
    {
        var tg = TelegramKullanicisi();
        var haber = HaberHazirla();
        Oku(tg, haber);
        Oku(_web, haber);
        Baglanti.Execute("INSERT dbo.KayitliHaber (KullaniciID, HaberID) VALUES (@tg, @haber), (@_web, @haber)", new { tg, _web, haber });
        Assert.Equal(2, Sayac());

        Bagla(KodOlustur().Kod);
        Assert.Equal((1, 1, 1), (Say("OkumaGecmisi"), Say("KayitliHaber"), Sayac()));
    }

    [Fact]
    public void BirlestirmeHatasiHerSeyiGeriAlir()
    {
        var tg = TelegramKullanicisi();
        SohbetEkle(tg, "Telegram");
        var kod = KodOlustur().Kod;
        Assert.Equal(50099, HataNo(() => Bagla(kod, hataAdimi: 1)));
        Assert.Equal((1, 0), (SahipSayisi("Sohbet", tg), SahipSayisi("Sohbet", _web)));
        Assert.Equal(1, SahipSayisi("TelegramHesap", tg));
        Assert.Null(Baglanti.ExecuteScalar<DateTime?>("SELECT KullanilmaZamani FROM dbo.HesapBaglamaKodu"));
        Assert.Equal("Birlestirildi", Bagla(kod)); // aynı kod hâlâ kullanılabilir
    }

    [Fact]
    public void KullanilmisKodReddedilir()
    {
        var kod = KodOlustur().Kod;
        Bagla(kod);
        Assert.Equal(50012, HataNo(() => Bagla(kod)));
        Assert.Equal(1, SahipSayisi("TelegramHesap", _web));
    }

    [Fact]
    public void SuresiDolmusKodReddedilir()
    {
        var kod = KodOlustur().Kod;
        Baglanti.Execute("UPDATE dbo.HesapBaglamaKodu SET OlusturmaZamani = DATEADD(MINUTE, -20, OlusturmaZamani), SonKullanmaZamani = DATEADD(MINUTE, -11, SonKullanmaZamani)");
        Assert.Equal(50011, HataNo(() => Bagla(kod)));
    }

    [Fact]
    public void BagliHesapYenidenBaglanincaZatenBagliDoner()
    {
        Bagla(KodOlustur().Kod);
        Assert.Equal("ZatenBagli", Bagla(KodOlustur().Kod));
    }

    [Fact]
    public void IkinciTelegramReddedilir()
    {
        Bagla(KodOlustur().Kod);
        Assert.Equal(50013, HataNo(() => Bagla(KodOlustur().Kod, chat: 777)));
    }

    [Fact]
    public void BaskaWebHesabinaBagliChatReddedilir()
    {
        Bagla(KodOlustur().Kod);
        var mehmet = KullaniciEkle("mehmet");
        Assert.Equal(50014, HataNo(() => Bagla(KodOlustur(mehmet).Kod)));
        Assert.Equal(1, SahipSayisi("TelegramHesap", _web));
    }

    [Fact]
    public void BaglantiKaldirilincaVeriKalir()
    {
        Bagla(KodOlustur().Kod);
        SohbetEkle(_web, "Telegram");
        Calistir("dbo.sp_TelegramBaglantisiniKaldir", new { KullaniciID = _web });
        Assert.Equal((0, 1), (Say("TelegramHesap"), SahipSayisi("Sohbet", _web)));
    }

    [Fact]
    public void KullaniciSilinceVerisiSilinir()
    {
        Oku(_web, HaberHazirla());
        var sohbet = SohbetEkle(_web);
        Baglanti.Execute("INSERT dbo.Mesaj (SohbetID, Rol, Icerik) VALUES (@sohbet, 'user', N'x')", new { sohbet });
        Baglanti.Execute("INSERT dbo.AgentArastirma (SohbetID, Sorgu) VALUES (@sohbet, N'x')", new { sohbet });
        Calistir("dbo.sp_KullaniciSil", new { KullaniciID = _web });
        Assert.All(new[] { "Kullanici", "Sohbet", "Mesaj", "AgentArastirma", "OkumaGecmisi" }, t => Assert.Equal(0, Say(t)));
        Assert.Equal((1, 0), (Say("Haber"), Sayac()));
    }

    [Fact]
    public void OlmayanKullaniciSilinemez() =>
        Assert.Equal(50005, HataNo(() => Calistir("dbo.sp_KullaniciSil", new { KullaniciID = -1 })));

    [Fact]
    public void SonAdminSilinemez()
    {
        var admin = KullaniciEkle("admin", rol: "Admin");
        Assert.Equal(50015, HataNo(() => Calistir("dbo.sp_KullaniciSil", new { KullaniciID = admin })));
        KullaniciEkle("admin2", rol: "Admin");
        Calistir("dbo.sp_KullaniciSil", new { KullaniciID = admin });
        Assert.Equal(2, Say("Kullanici"));
    }
}
