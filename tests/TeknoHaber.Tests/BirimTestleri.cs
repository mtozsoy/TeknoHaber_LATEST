using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Dapper;
using Microsoft.Extensions.Configuration;
using TeknoHaber.Api.Agent;
using TeknoHaber.Api.Telegram;
using TeknoHaber.Api.Toplayici;

namespace TeknoHaber.Tests;

/// <summary>Veritabanı gerektirmeyen testler: RSS okuma, SSRF denetimi, Telegram biçimi, LLM istemcisi.</summary>
public class BirimTestleri
{
    [Fact]
    public void RssVeAtomOkunur()
    {
        var rss = """
            <?xml version="1.0" encoding="utf-8"?>
            <rss version="2.0"><channel>
              <item><title>Birinci &amp; haber</title><link>https://Ornek.Test:443/a?utm_source=x&amp;id=5</link>
                <description>&lt;p&gt;Özet &lt;b&gt;metni&lt;/b&gt;&lt;/p&gt;</description>
                <pubDate>Tue, 15 Dec 2026 10:00:00 +0300</pubDate></item>
              <item><title>Adressiz</title></item>
            </channel></rss>
            """;
        var haberler = RssOkuyucu.Oku(Encoding.UTF8.GetBytes(rss));
        var h = Assert.Single(haberler);
        Assert.Equal("Birinci & haber", h.Baslik);
        Assert.Equal("https://ornek.test/a?id=5", h.Url);
        Assert.Equal("Özet metni", h.Ozet);
        Assert.Equal(new DateTime(2026, 12, 15, 7, 0, 0, DateTimeKind.Utc), h.YayinTarihi);

        var atom = """
            <feed xmlns="http://www.w3.org/2005/Atom">
              <entry><title>Atom haberi</title><link href="https://ornek.test/b"/><updated>2026-12-15T07:00:00Z</updated></entry>
            </feed>
            """;
        Assert.Equal("https://ornek.test/b", Assert.Single(RssOkuyucu.Oku(Encoding.UTF8.GetBytes(atom))).Url);
    }

    [Fact]
    public void DtdIleDisVarlikOkunmaz()
    {
        // XXE: dış varlık çözülmez, dosya içeriği haberlere sızmaz
        var xml = """
            <?xml version="1.0"?>
            <!DOCTYPE rss [<!ENTITY dis SYSTEM "file:///c:/windows/win.ini">]>
            <rss><channel><item><title>&dis;</title><link>https://ornek.test/x</link></item></channel></rss>
            """;
        // DTD yok sayıldığı için varlık tanımsız kalır: belge reddedilir (tarama 'Hata' olarak kaydedilir)
        Assert.Throws<System.Xml.XmlException>(() => RssOkuyucu.Oku(Encoding.UTF8.GetBytes(xml)));
    }

    [Fact]
    public void GelecekTarihSimdiyeCekilir()
    {
        var t = RssOkuyucu.TarihOku(DateTime.UtcNow.AddDays(5).ToString("R"));
        Assert.NotNull(t);
        Assert.True(t <= DateTime.UtcNow.AddSeconds(1));
    }

    [Theory]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("ftp://ornek.test/a", null)]
    [InlineData("HTTP://ORNEK.test:80/Yol?utm_medium=x", "http://ornek.test/Yol")]
    public void AdresTemizlenir(string adres, string? beklenen) => Assert.Equal(beklenen, RssOkuyucu.AdresTemizle(adres));

    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("2606:4700::1111", true)]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.20.0.1", false)]
    [InlineData("192.168.1.1", false)]
    [InlineData("169.254.169.254", false)]   // bulut meta veri servisi
    [InlineData("100.64.0.1", false)]        // CGNAT
    [InlineData("0.0.0.0", false)]
    [InlineData("::1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("::ffff:127.0.0.1", false)]  // IPv4'e eşlenmiş loopback
    public void YalnizGenelAdreslereIzinVerilir(string ip, bool beklenen) =>
        Assert.Equal(beklenen, WebAraci.HerkeseAcik(IPAddress.Parse(ip)));

    [Fact]
    public void BingAdresindenAsilAdresAlinir()
    {
        var bing = "https://www.bing.com/news/apiclick.aspx?ref=FexRss&url=https%3a%2f%2fornek.test%2fhaber%3futm_source%3dbing&c=1";
        Assert.Equal("https://ornek.test/haber", WebAraci.GercekAdres(bing));
    }

    [Fact]
    public async Task YerelAgSayfasiOkunmaz()
    {
        var web = new WebAraci(new TekIstemciFabrikasi(new HttpClient()));
        await Assert.ThrowsAsync<ArgumentException>(() => web.SayfaOku("file:///c:/gizli.txt", CancellationToken.None));
    }

    [Fact]
    public void TelegramBicimiKacisYapar()
    {
        var metin = KomutIsleyici.TelegramBicimi("<script> **önemli** [Haber](https://ornek.test/a?x=1&y=2)");
        Assert.Equal("&lt;script&gt; <b>önemli</b> <a href=\"https://ornek.test/a?x=1&amp;y=2\">Haber</a>", metin);
    }

    [Fact]
    public void UzunMesajBolunur()
    {
        var metin = string.Join("\n\n", Enumerable.Repeat(new string('a', 1000), 10));
        var parcalar = TelegramBotu.Bol(metin).ToList();
        Assert.True(parcalar.Count > 1);
        Assert.All(parcalar, p => Assert.InRange(p.Length, 1, TelegramBotu.MesajSiniri));
        Assert.Equal(metin.Replace("\n", ""), string.Concat(parcalar).Replace("\n", ""));
    }

    [Theory]
    [InlineData("/bagla ABCD1234", true)]
    [InlineData("/start ABCD1234", true)]
    [InlineData("/start", false)]
    [InlineData("/son", false)]
    public void HesapBaglamaKomutuTaninir(string metin, bool beklenen) => Assert.Equal(beklenen, TelegramBotu.HesapBaglamaMi(metin));

    [Fact]
    public void AnahtariOlmayanSaglayiciAtlanir()
    {
        var ayarlar = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Agent:Saglayicilar:0:Ad"] = "Groq", ["Agent:Saglayicilar:0:Adres"] = "https://groq.test", ["Agent:Saglayicilar:0:Model"] = "a",
            ["Agent:Saglayicilar:1:Ad"] = "Gemini", ["Agent:Saglayicilar:1:Adres"] = "https://gemini.test", ["Agent:Saglayicilar:1:Model"] = "b",
            ["Gemini:ApiKey"] = "anahtar",
        }).Build();
        var s = Assert.Single(new LlmIstemci(new TekIstemciFabrikasi(new HttpClient()), ayarlar).Saglayicilar());
        Assert.Equal("Gemini", s.Ad);
    }

    [Fact]
    public async Task SaglayiciHatasiLlmHatasiOlur()
    {
        var istemci = new LlmIstemci(new TekIstemciFabrikasi(new HttpClient(new SahteCevap(HttpStatusCode.TooManyRequests, "{\"error\":\"kota\"}"))),
            new ConfigurationBuilder().Build());
        var s = new LlmSaglayici("Groq", "https://groq.test", "m", "k");
        var hata = await Assert.ThrowsAsync<LlmHatasi>(() => istemci.Gonder(s, [], AgentAraclari.Tanimlar(), true, CancellationToken.None));
        Assert.Contains("429", hata.Message);
    }

    [Fact]
    public async Task ModelCevabiOkunur()
    {
        var govde = """{"choices":[{"message":{"role":"assistant","content":"Merhaba","reasoning":"..."}}]}""";
        var istemci = new LlmIstemci(new TekIstemciFabrikasi(new HttpClient(new SahteCevap(HttpStatusCode.OK, govde))),
            new ConfigurationBuilder().Build());
        var mesaj = await istemci.Gonder(new LlmSaglayici("Groq", "https://groq.test", "m", "k"), [], [], false, CancellationToken.None);
        Assert.Equal("Merhaba", AgentServisi.Yazi(mesaj["content"]));
        Assert.Equal("ab", AgentServisi.Yazi(JsonNode.Parse("""[{"type":"text","text":"a"},{"type":"text","text":"b"}]""")));
    }

    [Fact]
    public void AracTanimlariGecerli()
    {
        var adlar = AgentAraclari.Tanimlar().Select(a => a!["function"]!["name"]!.GetValue<string>()).ToList();
        Assert.Equal(["veritabaninda_haber_ara", "okunmamis_haberleri_getir", "kategorileri_listele",
            "internette_haber_ara", "sayfa_oku", "haberi_kaydet"], adlar);
    }

    private sealed class TekIstemciFabrikasi(HttpClient istemci) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => istemci;
    }

    private sealed class SahteCevap(HttpStatusCode durum, string govde) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(durum) { Content = new StringContent(govde, Encoding.UTF8, "application/json") });
    }
}

/// <summary>sp_TaranacakKaynaklar: hangi RSS kaynağının sırası geldi.</summary>
public class TaranacakKaynakTestleri : TestBase
{
    private List<int> Taranacaklar() =>
        Baglanti.Query<int>("CREATE TABLE #t (KaynakID INT, Ad NVARCHAR(100), RssUrl NVARCHAR(500), Dil CHAR(2)); " +
                            "INSERT #t EXEC dbo.sp_TaranacakKaynaklar @EnFazla = 10; SELECT KaynakID FROM #t; DROP TABLE #t;").ToList();

    private void TaramaEkle(int kaynak, int dakikaOnce) =>
        Baglanti.Execute(
            """
            INSERT dbo.TaramaKaydi (KaynakID, BaslangicZamani, BitisZamani, Durum)
            VALUES (@kaynak, DATEADD(MINUTE, -@dakikaOnce, SYSUTCDATETIME()), SYSUTCDATETIME(), 'Basarili')
            """, new { kaynak, dakikaOnce });

    [Fact]
    public void HicTaranmamisOnceGelirYeniTarananBekler()
    {
        var eski = KaynakEkle("eski.test");
        var yeni = KaynakEkle("yeni.test");
        var hic = KaynakEkle("hic.test");
        var pasif = KaynakEkle("pasif.test");
        Baglanti.Execute("UPDATE dbo.Kaynak SET AktifMi = 0 WHERE KaynakID = @pasif", new { pasif });
        TaramaEkle(eski, 120);   // aralık 60 dk: sırası geldi
        TaramaEkle(yeni, 5);     // daha erken

        Assert.Equal([hic, eski], Taranacaklar());
    }
}
