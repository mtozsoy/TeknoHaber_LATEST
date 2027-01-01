using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Microsoft.AspNetCore.Mvc.Testing;

namespace TeknoHaber.Tests;

/// <summary>Uygulamayı test veritabanına bağlı olarak bellekte çalıştırır. Arka plan işleri kapalıdır.</summary>
public sealed class ApiFabrikasi : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:TeknoHaber", VeritabaniFixture.BaglantiDizesi);
        builder.UseSetting("Jwt:Anahtar", "test-anahtari-en-az-otuz-iki-karakter-uzunlugunda");
        builder.UseSetting("Tarama:Mod", "Kapali");
        builder.UseSetting("Tarama:CronAnahtari", "cron-test-anahtari");
        builder.UseSetting("Telegram:Token", "");
        builder.UseSetting("Groq:ApiKey", "");
        builder.UseSetting("Gemini:ApiKey", "");
        builder.UseSetting("HizSiniri:GirisDakikada", "10000");
        builder.UseSetting("HizSiniri:AgentDakikada", "10000");
    }
}

public class ApiTestleri : TestBase
{
    private static readonly ApiFabrikasi Fabrika = new();
    private const string Sifre = "test-sifresi-123";

    private static HttpClient Istemci(string? token = null)
    {
        var c = Fabrika.CreateClient();
        if (token is not null) c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    private static async Task<JsonElement> Json(HttpResponseMessage cevap) =>
        JsonDocument.Parse(await cevap.Content.ReadAsStringAsync()).RootElement;

    private static async Task<string> KayitOl(string ad)
    {
        var cevap = await Istemci().PostAsJsonAsync("/api/auth/kayit", new { kullaniciAdi = ad, sifre = Sifre, eposta = ad + "@ornek.test" });
        Assert.Equal(HttpStatusCode.OK, cevap.StatusCode);
        return (await Json(cevap)).GetProperty("token").GetString()!;
    }

    private async Task<string> YoneticiOl(string ad)
    {
        await KayitOl(ad);
        Baglanti.Execute("UPDATE dbo.Kullanici SET Rol = 'Admin' WHERE KullaniciAdi = @ad", new { ad });
        var cevap = await Istemci().PostAsJsonAsync("/api/auth/giris", new { kullaniciAdi = ad, sifre = Sifre });
        return (await Json(cevap)).GetProperty("token").GetString()!;
    }

    [Fact]
    public async Task KayitGirisVeProfilCalisir()
    {
        var token = await KayitOl("ayse");
        var giris = await Istemci().PostAsJsonAsync("/api/auth/giris", new { kullaniciAdi = "ayse@ornek.test", sifre = Sifre });
        Assert.Equal(HttpStatusCode.OK, giris.StatusCode);
        Assert.Equal("ayse", (await Json(giris)).GetProperty("kullaniciAdi").GetString());

        var profil = await Json(await Istemci(token).GetAsync("/api/kullanici/ben"));
        Assert.Equal("ayse", profil.GetProperty("kullaniciAdi").GetString());
        Assert.Equal("Kullanici", profil.GetProperty("rol").GetString());
    }

    [Fact]
    public async Task AyniAdlaIkinciKayit409Verir()
    {
        await KayitOl("ayse");
        var cevap = await Istemci().PostAsJsonAsync("/api/auth/kayit", new { kullaniciAdi = "AYSE", sifre = Sifre });
        Assert.Equal(HttpStatusCode.Conflict, cevap.StatusCode);
        Assert.False(string.IsNullOrEmpty((await Json(cevap)).GetProperty("hata").GetString()));
    }

    [Theory]
    [InlineData("ab", "test-sifresi-123")]       // kısa ad
    [InlineData("a@b", "test-sifresi-123")]      // @ yasak
    [InlineData("tg_123", "test-sifresi-123")]   // Telegram'a ayrılmış önek
    [InlineData("mehmet", "kisa")]               // kısa şifre
    public async Task GecersizKayitReddedilir(string ad, string sifre)
    {
        var cevap = await Istemci().PostAsJsonAsync("/api/auth/kayit", new { kullaniciAdi = ad, sifre });
        Assert.Equal(HttpStatusCode.BadRequest, cevap.StatusCode);
        Assert.Equal(0, Say("Kullanici"));
    }

    [Fact]
    public async Task YanlisSifre401Verir()
    {
        await KayitOl("ayse");
        var cevap = await Istemci().PostAsJsonAsync("/api/auth/giris", new { kullaniciAdi = "ayse", sifre = "yanlis-sifre-1" });
        Assert.Equal(HttpStatusCode.Unauthorized, cevap.StatusCode);
    }

    [Fact]
    public async Task PasifeAlinanKullanicininTokeniGecmez()
    {
        var token = await KayitOl("ayse");
        Assert.Equal(HttpStatusCode.OK, (await Istemci(token).GetAsync("/api/kullanici/ben")).StatusCode);
        Baglanti.Execute("UPDATE dbo.Kullanici SET AktifMi = 0 WHERE KullaniciAdi = N'ayse'");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Istemci(token).GetAsync("/api/kullanici/ben")).StatusCode);
    }

    [Fact]
    public async Task YetkisizVeYoneticiOlmayanEngellenir()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Istemci().GetAsync("/api/kullanici/ben")).StatusCode);
        var token = await KayitOl("ayse");
        Assert.Equal(HttpStatusCode.Forbidden, (await Istemci(token).GetAsync("/api/yonetim/kullanicilar")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Istemci(token).PostAsync("/api/yonetim/transaction-demo/1", null)).StatusCode);
    }

    [Fact]
    public async Task HaberAramaOkunduVeKaydetCalisir()
    {
        var kaynak = KaynakEkle("ornek.test");
        var haber = HaberEkle(kaynak, "Yeni yapay zekâ modeli", "https://ornek.test/1");
        HaberEkle(kaynak, "Telefon incelemesi", "https://ornek.test/2");
        var token = await KayitOl("ayse");
        var c = Istemci(token);

        var arama = await Json(await c.GetAsync("/api/haberler?q=yapay"));
        Assert.Equal(1, arama.GetProperty("toplam").GetInt32());
        Assert.Equal(haber, arama.GetProperty("haberler")[0].GetProperty("haberID").GetInt64());

        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync($"/api/haberler/{haber}/okundu", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync($"/api/haberler/{haber}/kaydet", new { not = "sonra oku" })).StatusCode);

        var detay = await Json(await c.GetAsync($"/api/haberler/{haber}"));
        Assert.True(detay.GetProperty("okundu").GetBoolean());
        Assert.True(detay.GetProperty("kaydedildi").GetBoolean());
        Assert.Equal(1, detay.GetProperty("okunmaSayisi").GetInt32());

        var okunmamis = await Json(await c.GetAsync("/api/haberler/okunmamis"));
        Assert.Equal(1, okunmamis.GetProperty("toplam").GetInt32());

        var kayitli = await Json(await c.GetAsync("/api/kullanici/kayitli-haberler"));
        Assert.Equal("sonra oku", kayitli[0].GetProperty("notu").GetString());

        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsync("/api/haberler/999999/okundu", null)).StatusCode);
    }

    [Fact]
    public async Task AnahtarYokkenAgentAciklamaDoner()
    {
        var token = await KayitOl("ayse");
        var cevap = await Istemci(token).PostAsJsonAsync("/api/agent/mesaj", new { sohbetId = (long?)null, metin = "merhaba" });
        Assert.Equal(HttpStatusCode.OK, cevap.StatusCode);
        var veri = await Json(cevap);
        Assert.Contains("API anahtarı", veri.GetProperty("cevap").GetString());
        Assert.True(veri.GetProperty("sohbetId").GetInt64() > 0);
    }

    [Fact]
    public async Task BaskasininSohbetineYazilamaz()
    {
        var tokenAyse = await KayitOl("ayse");
        await KayitOl("ali");
        var aliId = Baglanti.ExecuteScalar<int>("SELECT KullaniciID FROM dbo.Kullanici WHERE KullaniciAdi = N'ali'");
        var sohbet = SohbetEkle(aliId);

        var c = Istemci(tokenAyse);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsJsonAsync("/api/agent/mesaj", new { sohbetId = sohbet, metin = "selam" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/sohbetler/{sohbet}/mesajlar")).StatusCode);
    }

    [Fact]
    public async Task TelegramBaglamaKoduUretilir()
    {
        var token = await KayitOl("ayse");
        var kod = await Json(await Istemci(token).PostAsync("/api/kullanici/telegram/baglama-kodu", null));
        Assert.Matches("^[A-Z0-9]{8}$", kod.GetProperty("kod").GetString());
        Assert.InRange(kod.GetProperty("kalanSaniye").GetInt32(), 590, 600);
        // bot çalışmıyorken link ve QR yok
        Assert.Equal(JsonValueKind.Null, kod.GetProperty("deepLink").ValueKind);

        var durum = await Json(await Istemci(token).GetAsync("/api/kullanici/telegram"));
        Assert.False(durum.GetProperty("bagli").GetBoolean());
    }

    [Fact]
    public async Task DisTetiklerAnahtarsizCalismaz()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Istemci().PostAsync("/api/cron/tara", null)).StatusCode);
        var yanlis = new HttpRequestMessage(HttpMethod.Post, "/api/cron/tara");
        yanlis.Headers.Add("X-Cron-Anahtari", "yanlis");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Istemci().SendAsync(yanlis)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await Istemci().PostAsJsonAsync("/api/telegram/webhook", new { update_id = 1 })).StatusCode);
    }

    [Fact]
    public async Task DogruCronAnahtariylaTaramaTuruCalisir()
    {
        // taranacak kaynak yok: tur boş döner ama yetki geçer
        var istek = new HttpRequestMessage(HttpMethod.Post, "/api/cron/tara");
        istek.Headers.Add("X-Cron-Anahtari", "cron-test-anahtari");
        var cevap = await Istemci().SendAsync(istek);
        Assert.Equal(HttpStatusCode.OK, cevap.StatusCode);
        Assert.Equal(0, (await Json(cevap)).GetProperty("taranan").GetInt32());
    }

    [Fact]
    public async Task YoneticiKategoriSilinceHaberDigereGecer()
    {
        var diger = KategoriEkle("diger");
        var mobil = KategoriEkle("mobil");
        var haber = HaberEkle(KaynakEkle("ornek.test"), "Telefon", "https://ornek.test/1");
        Baglanti.Execute("INSERT dbo.HaberKategori (HaberID, KategoriID, GuvenSkoru, AtamaYontemi) VALUES (@haber, @mobil, 1, 'Manuel')",
            new { haber, mobil });

        var token = await YoneticiOl("yonetici");
        Assert.Equal(HttpStatusCode.NoContent, (await Istemci(token).DeleteAsync($"/api/kategoriler/{mobil}")).StatusCode);
        Assert.Equal(diger, Baglanti.ExecuteScalar<int>("SELECT KategoriID FROM dbo.HaberKategori WHERE HaberID = @haber", new { haber }));

        var silinemez = await Istemci(token).DeleteAsync($"/api/kategoriler/{diger}");
        Assert.Equal(HttpStatusCode.Conflict, silinemez.StatusCode);
    }

    [Fact]
    public async Task SonYoneticiKendiniPasifeAlamaz()
    {
        var token = await YoneticiOl("yonetici");
        var id = Baglanti.ExecuteScalar<int>("SELECT KullaniciID FROM dbo.Kullanici WHERE KullaniciAdi = N'yonetici'");
        var cevap = await Istemci(token).PutAsJsonAsync($"/api/yonetim/kullanicilar/{id}", new { rol = "Admin", aktifMi = false });
        Assert.Equal(HttpStatusCode.Conflict, cevap.StatusCode);
    }

    [Fact]
    public async Task TransactionDemoSenaryosuBasarili()
    {
        KategoriEkle("diger");   // gerçek kurulumda 04 numaralı script ekler; test tabanı her testte boşaltılıyor
        var token = await YoneticiOl("yonetici");
        var liste = await Json(await Istemci(token).GetAsync("/api/yonetim/transaction-demo"));
        Assert.Equal(7, liste.GetArrayLength());

        var sonuc = await Json(await Istemci(token).PostAsync("/api/yonetim/transaction-demo/2", null));
        Assert.True(sonuc.GetProperty("basarili").GetBoolean(), string.Join("\n", sonuc.GetProperty("mesajlar").EnumerateArray()));
    }

    [Fact]
    public async Task HesapYalnizDogruSifreyleSilinir()
    {
        var token = await KayitOl("ayse");
        var c = Istemci(token);
        var yanlis = new HttpRequestMessage(HttpMethod.Delete, "/api/kullanici/ben") { Content = JsonContent.Create(new { sifre = "yanlis-sifre-1" }) };
        Assert.Equal(HttpStatusCode.BadRequest, (await c.SendAsync(yanlis)).StatusCode);

        var dogru = new HttpRequestMessage(HttpMethod.Delete, "/api/kullanici/ben") { Content = JsonContent.Create(new { sifre = Sifre }) };
        Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(dogru)).StatusCode);
        Assert.Equal(0, Say("Kullanici"));
    }

    [Fact]
    public async Task BilinmeyenApiAdresiJson404Doner()
    {
        var cevap = await Istemci().GetAsync("/api/boyle-bir-sey-yok");
        Assert.Equal(HttpStatusCode.NotFound, cevap.StatusCode);
        Assert.Equal("application/json", cevap.Content.Headers.ContentType?.MediaType);
    }
}
