using System.Data;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Dapper;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TeknoHaber.Api.Agent;
using TeknoHaber.Api.Telegram;

namespace TeknoHaber.Tests;

/// <summary>Elle denemede bulunan hataların geri gelmemesi için.</summary>
public class DuzeltmeTestleri : TestBase
{
    private static readonly ApiFabrikasi Fabrika = new();
    private const string Sifre = "test-sifresi-123";

    private static HttpClient Istemci(string? token = null, WebApplicationFactory<Program>? fabrika = null)
    {
        var c = (fabrika ?? Fabrika).CreateClient();
        if (token is not null) c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    private static async Task<JsonElement> Json(HttpResponseMessage cevap) =>
        JsonDocument.Parse(await cevap.Content.ReadAsStringAsync()).RootElement;

    private static Task<HttpResponseMessage> Kayit(string ad, string? eposta = null) =>
        Istemci().PostAsJsonAsync("/api/auth/kayit", new { kullaniciAdi = ad, sifre = Sifre, eposta });

    private static async Task<string> Giris(string ad) =>
        (await Json(await Istemci().PostAsJsonAsync("/api/auth/giris", new { kullaniciAdi = ad, sifre = Sifre }))).GetProperty("token").GetString()!;

    private static async Task<string> KayitOl(string ad) => (await Json(await Kayit(ad))).GetProperty("token").GetString()!;

    private async Task<string> YoneticiOl()
    {
        await Kayit("yonetici");
        Baglanti.Execute("UPDATE dbo.Kullanici SET Rol = 'Admin' WHERE KullaniciAdi = N'yonetici'");
        return await Giris("yonetici");
    }

    private int KullaniciNo(string ad) =>
        Baglanti.ExecuteScalar<int>("SELECT KullaniciID FROM dbo.Kullanici WHERE KullaniciAdi = @ad", new { ad });

    private static async Task<string> TelegramaYaz(long chat, string metin)
    {
        await using var kapsam = Fabrika.Services.CreateAsyncScope();
        return await kapsam.ServiceProvider.GetRequiredService<KomutIsleyici>().Cevapla(chat, "deneme", metin, CancellationToken.None);
    }

    // ---------- hesap ----------

    [Fact]
    public async Task SifreDegisinceEskiTokenGecmezYenisiGecer()
    {
        var eski = await KayitOl("ayse");
        var cevap = await Istemci(eski).PutAsJsonAsync("/api/kullanici/sifre", new { eskiSifre = Sifre, yeniSifre = "yeni-sifre-456" });
        var yeni = (await Json(cevap)).GetProperty("token").GetString();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Istemci(eski).GetAsync("/api/kullanici/ben")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Istemci(yeni).GetAsync("/api/kullanici/ben")).StatusCode);
    }

    [Fact]
    public async Task BuyukKucukIFarkiAyriHesapSayilmaz()
    {
        Assert.Equal(HttpStatusCode.OK, (await Kayit("ilgi", "ILGI@Ornek.test")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Kayit("ILGI")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Kayit("baska", "ilgi@ornek.test")).StatusCode);
        foreach (var ad in new[] { "ilgi", "ILGI", "ilgi@ornek.test", "ILGI@ORNEK.TEST" })
            Assert.NotEmpty(await Giris(ad));

        var c = Istemci(await KayitOl("mehmet"));
        Assert.Equal(HttpStatusCode.Conflict,
            (await c.PutAsJsonAsync("/api/kullanici/ben", new { adSoyad = "M", eposta = "ilgi@ornek.test" })).StatusCode);
    }

    [Fact]
    public async Task EskidenAcilmisBenzerAdliHesaplarKendiHesabinaGirer()
    {
        await Kayit("ilgi");
        Baglanti.Execute("""
            INSERT dbo.Kullanici (KullaniciAdi, SifreHash, SifreTuz)
            SELECT N'ILGI', SifreHash, SifreTuz FROM dbo.Kullanici WHERE KullaniciAdi = N'ilgi'
            """);
        foreach (var ad in new[] { "ilgi", "ILGI" })
            Assert.Equal(ad, (await Json(await Istemci(await Giris(ad)).GetAsync("/api/kullanici/ben"))).GetProperty("kullaniciAdi").GetString());
    }

    // ---------- haber, kategori, kaynak ----------

    [Fact]
    public async Task AgentKaydedinceEskiNotKalirYeniNotYazilir()
    {
        var kisi = KullaniciEkle("ayse");
        var haber = HaberEkle(KaynakEkle("a.com"), "Bir", "https://a.com/1");
        Baglanti.Execute("INSERT dbo.KayitliHaber (KullaniciID, HaberID, Notu) VALUES (@kisi, @haber, N'eski')", new { kisi, haber });
        var araclar = Fabrika.Services.GetRequiredService<AgentAraclari>();
        string? Not() => Baglanti.ExecuteScalar<string?>("SELECT Notu FROM dbo.KayitliHaber");

        await araclar.Calistir("haberi_kaydet", $$"""{"haber_id":{{haber}}}""", new AgentOturumu(kisi), CancellationToken.None);
        Assert.Equal("eski", Not());
        await araclar.Calistir("haberi_kaydet", $$"""{"haber_id":{{haber}},"not":"yeni"}""", new AgentOturumu(kisi), CancellationToken.None);
        Assert.Equal("yeni", Not());
    }

    [Fact]
    public async Task GununOzetiTurkiyeGununeGore()
    {
        var mobil = KategoriEkle("mobil");
        var haber = HaberEkle(KaynakEkle("a.com"), "Gece haberi", "https://a.com/1");
        // 31 Aralık 22.30 UTC = 1 Ocak 01.30 Türkiye
        Baglanti.Execute("""
            UPDATE dbo.Haber SET YayinTarihi = '2024-12-31T22:30:00' WHERE HaberID = @haber;
            INSERT dbo.HaberKategori (HaberID, KategoriID, GuvenSkoru, AtamaYontemi) VALUES (@haber, @mobil, 1, 'Manuel');
            """, new { haber, mobil });
        async Task<int> Adet(string gun) =>
            (await Json(await Istemci().GetAsync("/api/haberler/gunluk-ozet?tarih=" + gun))).GetProperty("haberler").GetArrayLength();
        Assert.Equal(1, await Adet("2025-01-01"));
        Assert.Equal(0, await Adet("2024-12-31"));
    }

    [Theory]
    [InlineData("/api/haberler/gunluk-ozet?tarih=0001-01-01")]
    [InlineData("/api/haberler/gunluk-ozet?tarih=9999-12-31")]
    [InlineData("/api/haberler?baslangic=0001-01-01T00:00:00Z&bitis=9999-12-31T00:00:00Z")]
    public async Task UcTarihlerHataVermez(string adres) =>
        Assert.Equal(HttpStatusCode.OK, (await Istemci().GetAsync(adres)).StatusCode);

    [Fact]
    public async Task DigerKategorisininSlugiDegismezAdiDegisir()
    {
        var diger = KategoriEkle("diger");
        var c = Istemci(await YoneticiOl());
        Assert.Equal(HttpStatusCode.Conflict, (await c.PutAsJsonAsync($"/api/kategoriler/{diger}", new { ad = "Diğer", slug = "baska" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PutAsJsonAsync($"/api/kategoriler/{diger}", new { ad = "Öbürleri", slug = "diger" })).StatusCode);
    }

    [Fact]
    public async Task ElleHaberEklemeDenetlenir()
    {
        KategoriEkle("diger");
        var kaynakId = KaynakEkle("a.com");
        var c = Istemci(await YoneticiOl());
        async Task<HttpStatusCode> Ekle(int kaynak, string? ozet = null, string? gorselUrl = null, DateTime? yayinTarihi = null) =>
            (await c.PostAsJsonAsync("/api/haberler", new { kaynakId = kaynak, baslik = "Bir", url = "https://a.com/1", ozet, gorselUrl, yayinTarihi })).StatusCode;

        Assert.Equal(HttpStatusCode.BadRequest, await Ekle(kaynakId, ozet: new string('x', 2001)));
        Assert.Equal(HttpStatusCode.BadRequest, await Ekle(kaynakId, gorselUrl: "https://a.com/" + new string('x', 1000)));
        Assert.Equal(HttpStatusCode.BadRequest, await Ekle(kaynakId, yayinTarihi: DateTime.UtcNow.AddDays(30)));
        Assert.Equal(HttpStatusCode.NotFound, await Ekle(-1));
        Assert.Equal(0, Say("Haber"));
        Assert.Equal(HttpStatusCode.OK, await Ekle(kaynakId, ozet: new string('x', 2000), gorselUrl: ""));
    }

    [Fact]
    public void YenidenAcilanKaynakTekHatadaKapanmaz()
    {
        var id = KaynakEkle("a.com");
        bool Hata()
        {
            var p = new DynamicParameters(new { KaynakID = id, HataMesaji = "x" });
            p.Add("PasifeAlindi", dbType: DbType.Boolean, direction: ParameterDirection.Output);
            Calistir("dbo.sp_TaramaHataKaydet", p);
            return p.Get<bool>("PasifeAlindi");
        }
        Assert.Equal([false, false, true], new[] { Hata(), Hata(), Hata() });
        Baglanti.Execute("UPDATE dbo.Kaynak SET AktifMi = 1 WHERE KaynakID = @id", new { id });
        Assert.Equal([false, false, true], new[] { Hata(), Hata(), Hata() });
    }

    [Fact]
    public async Task ServislerHataVerinceMesajGecmiseYazilir()
    {
        var bozuk = Fabrika.WithWebHostBuilder(b =>
        {
            b.UseSetting("Groq:ApiKey", "sahte");
            b.ConfigureTestServices(s => s.AddHttpClient(LlmIstemci.HttpIstemciAdi)
                .ConfigurePrimaryHttpMessageHandler(() => new Sahte(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("{}") })));
        });
        var c = Istemci(await KayitOl("ayse"), bozuk);
        var cevap = await Json(await c.PostAsJsonAsync("/api/agent/mesaj", new { metin = "merhaba" }));
        var mesajlar = await Json(await c.GetAsync($"/api/sohbetler/{cevap.GetProperty("sohbetId").GetInt64()}/mesajlar"));
        Assert.Equal(["merhaba", AgentServisi.HataMetni], mesajlar.EnumerateArray().Select(m => m.GetProperty("icerik").GetString()));
    }

    // ---------- Telegram ----------

    [Fact]
    public async Task PasifKullaniciTelegramdanKullanamaz()
    {
        await TelegramaYaz(900, "/start");
        Baglanti.Execute("UPDATE dbo.Kullanici SET AktifMi = 0");
        foreach (var metin in new[] { "merhaba", "/son", "/yeni", "/okunmamis" })
            Assert.Contains("pasif", await TelegramaYaz(900, metin));
        Assert.Equal(0, Say("Sohbet"));
    }

    [Fact]
    public async Task OkunmamisListesiSonrakiCagridaIlerler()
    {
        var kaynak = KaynakEkle("a.com");
        for (var i = 1; i <= KomutIsleyici.HaberAdedi + 2; i++) HaberEkle(kaynak, $"Haber {i}.", $"https://a.com/{i}");
        var ilk = await TelegramaYaz(900, "/okunmamis");
        var ikinci = await TelegramaYaz(900, "/okunmamis");
        Assert.NotEqual(ilk, ikinci);
        Assert.Equal(2, ikinci.Split("<a ").Length - 1);
        Assert.Contains("Gösterilecek haber yok", await TelegramaYaz(900, "/okunmamis"));
        Assert.Equal(KomutIsleyici.HaberAdedi + 2, Baglanti.ExecuteScalar<int>("SELECT COUNT(*) FROM dbo.OkumaGecmisi WHERE Kanal = 'Telegram'"));
    }

    [Theory]
    [InlineData("<b>kalın yazı</b>")]
    [InlineData("<a href=\"https://a.com/x?a=1&amp;b=2\">başlık</a>")]
    [InlineData("&amp;&lt;&quot;")]
    [InlineData("😀😀😀")]
    public void UzunMesajEtiketinOrtasindanBolunmez(string parca)
    {
        for (var bosluk = TelegramBotu.MesajSiniri - parca.Length - 2; bosluk <= TelegramBotu.MesajSiniri + 1; bosluk++)
        {
            var metin = new string('a', bosluk) + parca + new string('z', 50);
            var parcalar = TelegramBotu.Bol(metin).ToList();
            Assert.Equal(metin, string.Concat(parcalar));
            Assert.All(parcalar, p =>
            {
                Assert.InRange(p.Length, 1, TelegramBotu.MesajSiniri);
                Assert.Equal(p.Split("<b>").Length, p.Split("</b>").Length);
                Assert.Equal(p.Split("<a ").Length, p.Split("</a>").Length);
                Assert.Equal(p.Count(k => k == '&'), p.Count(k => k == ';'));
                Assert.False(char.IsHighSurrogate(p[^1]));
            });
        }
    }

    [Fact]
    public void DuzMetinEtiketleriAtar() =>
        Assert.Equal("önemli <script> Haber & x", TelegramBotu.DuzMetin("<b>önemli</b> &lt;script&gt; <a href=\"https://a.com\">Haber</a> &amp; x"));

    private static (TelegramBotu Bot, TelegramArkaPlan ArkaPlan) Bot(string mod, Func<HttpRequestMessage, HttpResponseMessage> cevapla)
    {
        var ayarlar = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Telegram:Token"] = "sahte", ["Telegram:Mod"] = mod, ["Telegram:ApiAdresi"] = "http://telegram.test",
            ["Telegram:WebhookAdresi"] = "https://site.test", ["Telegram:WebhookGizli"] = "gizli",
        }).Build();
        var bot = new TelegramBotu(new Fabrikasi(cevapla), ayarlar, new BotBilgisi(),
            Fabrika.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<TelegramBotu>.Instance);
        return (bot, new TelegramArkaPlan(bot, ayarlar, NullLogger<TelegramArkaPlan>.Instance));
    }

    private static HttpResponseMessage Tamam(string sonuc) =>
        new(HttpStatusCode.OK) { Content = new StringContent($$"""{"ok":true,"result":{{sonuc}}}""", Encoding.UTF8, "application/json") };

    [Fact]
    public async Task WebhookZamanAsimiUygulamayiDurdurmaz()
    {
        var denendi = new TaskCompletionSource();
        var (_, arkaPlan) = Bot("Webhook", _ => { denendi.TrySetResult(); throw new TaskCanceledException("zaman aşımı"); });
        await arkaPlan.StartAsync(CancellationToken.None);
        await denendi.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await Task.Delay(300);
        Assert.False(arkaPlan.ExecuteTask!.IsCompleted);   // hata dışarı çıksaydı görev biterdi
        await arkaPlan.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task BaglantiKopuncaKaldigiYerdenSurer()
    {
        var istekler = new List<string>();
        var bitti = new TaskCompletionSource();
        var (_, arkaPlan) = Bot("LongPolling", istek =>
        {
            if (!istek.RequestUri!.AbsolutePath.EndsWith("getUpdates")) return Tamam("""{"id":1,"username":"DenemeBot"}""");
            istekler.Add(istek.Content!.ReadAsStringAsync().Result);
            if (istekler.Count == 1) return Tamam("""[{"update_id":5}]""");
            if (istekler.Count == 2) throw new HttpRequestException("koptu");
            bitti.TrySetResult();
            throw new HttpRequestException("son");
        });
        await arkaPlan.StartAsync(CancellationToken.None);
        await bitti.Task.WaitAsync(TimeSpan.FromSeconds(15));
        await arkaPlan.StopAsync(CancellationToken.None);
        Assert.Contains("\"offset\":6", istekler[2]);
    }

    [Fact]
    public async Task BicimiBozukCevapDuzMetinGider()
    {
        var giden = new List<string>();
        var (bot, _) = Bot("LongPolling", istek =>
        {
            if (!istek.RequestUri!.AbsolutePath.EndsWith("sendMessage")) return Tamam("true");
            giden.Add(istek.Content!.ReadAsStringAsync().Result);
            return giden.Count > 1 ? Tamam("true") : new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent("""{"ok":false,"error_code":400,"description":"Bad Request: can't parse entities"}"""),
            };
        });
        await bot.GuncellemeIsle(System.Text.Json.Nodes.JsonNode.Parse(
            """{"message":{"message_id":1,"chat":{"id":900,"type":"private"},"from":{"username":"a"},"text":"/start"}}""")!, CancellationToken.None);
        Assert.Equal(2, giden.Count);
        Assert.DoesNotContain("parse_mode", giden[1]);
    }

    private sealed class Sahte(Func<HttpRequestMessage, HttpResponseMessage> cevapla) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.Run(() => cevapla(request), cancellationToken);
    }

    private sealed class Fabrikasi(Func<HttpRequestMessage, HttpResponseMessage> cevapla) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new Sahte(cevapla));
    }
}
