using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;
using TeknoHaber.Api.Toplayici;
using TeknoHaber.Api.Veri;

namespace TeknoHaber.Api.Agent;

/// <summary>Agent'ın internete çıkan iki aracı: haber arama ve sayfa okuma.</summary>
public sealed partial class WebAraci(IHttpClientFactory httpFabrikasi)
{
    public const string SayfaIstemciAdi = "sayfa";
    private const int SayfaSiniri = 2 * 1024 * 1024;
    private const int MetinSiniri = 3000;
    private const int EnFazlaYonlendirme = 5;

    [GeneratedRegex(@"<(script|style|noscript|nav|header|footer|aside|form|svg)\b[^>]*>.*?</\1>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex GereksizBolum();

    [GeneratedRegex(@"<article\b[^>]*>(.*?)</article>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Makale();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex Etiket();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Bosluklar();

    /// <summary>Bing News RSS araması: ücretsiz, anahtarsız ve gerçek haber adresini verir.</summary>
    public async Task<List<HaberGirdisi>> HaberAra(string sorgu, string dil, CancellationToken iptal)
    {
        var pazar = dil == "en" ? "&setlang=en&cc=US" : "&setlang=tr&cc=TR";
        var adres = "https://www.bing.com/news/search?format=rss&q=" + Uri.EscapeDataString(sorgu) + pazar;
        var istemci = httpFabrikasi.CreateClient(TaramaServisi.HttpIstemciAdi);
        var veri = await istemci.GetByteArrayAsync(adres, iptal);

        var sonuc = new List<HaberGirdisi>();
        foreach (var h in RssOkuyucu.Oku(veri))
        {
            var gercek = GercekAdres(h.Url);
            if (gercek is null) continue;
            var alan = new Uri(gercek).Host;
            if (alan.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) alan = alan[4..];
            sonuc.Add(h with { Url = gercek, KaynakDomain = alan.ToLowerInvariant(), KaynakAd = alan.ToLowerInvariant() });
        }
        return sonuc;
    }

    // bing.com/news/apiclick.aspx?...&url=<asıl adres>
    internal static string? GercekAdres(string adres)
    {
        if (!Uri.TryCreate(adres, UriKind.Absolute, out var u)) return null;
        if (!u.Host.EndsWith("bing.com", StringComparison.OrdinalIgnoreCase)) return adres;
        return RssOkuyucu.AdresTemizle(HttpUtility.ParseQueryString(u.Query)["url"]);
    }

    /// <summary>Sayfanın ana metninin ilk 3000 karakteri. Yalnız http/https; yerel ağ adresleri engelli.</summary>
    public async Task<string> SayfaOku(string adres, CancellationToken iptal)
    {
        if (!Uri.TryCreate(adres, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https"))
            throw new ArgumentException("Yalnız http ve https adresleri okunur.");

        using var sure = CancellationTokenSource.CreateLinkedTokenSource(iptal);
        sure.CancelAfter(TimeSpan.FromSeconds(10));
        byte[] ham;
        try
        {
            ham = await Indir(u, sure.Token);
        }
        catch (OperationCanceledException) when (!iptal.IsCancellationRequested)
        {
            throw new TimeoutException("Sayfa 10 saniyede açılmadı.");
        }

        var icerik = Encoding.UTF8.GetString(ham);
        icerik = GereksizBolum().Replace(icerik, " ");
        if (Makale().Match(icerik) is { Success: true } m) icerik = m.Groups[1].Value;
        var metin = Bosluklar().Replace(WebUtility.HtmlDecode(Etiket().Replace(icerik, " ")), " ").Trim();
        return metin.Length <= MetinSiniri ? metin : metin[..MetinSiniri];
    }

    private async Task<byte[]> Indir(Uri adres, CancellationToken iptal)
    {
        // "sayfa" istemcisi yönlendirmeyi kendisi izlemez ve her bağlantıda IP'yi denetler (GuvenliBaglan).
        var istemci = httpFabrikasi.CreateClient(SayfaIstemciAdi);
        for (var i = 0; i <= EnFazlaYonlendirme; i++)
        {
            if (adres.Scheme is not ("http" or "https"))
                throw new ArgumentException("Yalnız http ve https adresleri okunur.");
            using var cevap = await istemci.GetAsync(adres, HttpCompletionOption.ResponseHeadersRead, iptal);
            if ((int)cevap.StatusCode is >= 300 and < 400 && cevap.Headers.Location is { } yeni)
            {
                adres = new Uri(adres, yeni);
                continue;
            }
            cevap.EnsureSuccessStatusCode();
            var tur = cevap.Content.Headers.ContentType?.MediaType ?? "";
            if (!tur.StartsWith("text/", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Bu adres bir metin sayfası değil.");

            await using var akis = await cevap.Content.ReadAsStreamAsync(iptal);
            var tampon = new byte[SayfaSiniri];
            var toplam = 0;
            int okunan;
            while (toplam < SayfaSiniri && (okunan = await akis.ReadAsync(tampon.AsMemory(toplam), iptal)) > 0)
                toplam += okunan;
            return tampon[..toplam];
        }
        throw new InvalidDataException("Çok fazla yönlendirme.");
    }

    /// <summary>
    /// SSRF koruması: model bize sunucunun kendisini veya yerel ağı okutamasın. Bağlantı kurulurken adres çözülür,
    /// biri bile genel değilse bağlanılmaz. Denetim bağlanma anında yapıldığı için DNS yeniden bağlama işe yaramaz.
    /// </summary>
    public static async ValueTask<Stream> GuvenliBaglan(SocketsHttpConnectionContext baglam, CancellationToken iptal)
    {
        var adresler = await Dns.GetHostAddressesAsync(baglam.DnsEndPoint.Host, iptal);
        if (adresler.Length == 0 || !adresler.All(HerkeseAcik))
            throw new HttpRequestException("Yerel ağ adresleri okunamaz.");

        var soket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await soket.ConnectAsync(adresler, baglam.DnsEndPoint.Port, iptal);
            return new NetworkStream(soket, ownsSocket: true);
        }
        catch
        {
            soket.Dispose();
            throw;
        }
    }

    /// <summary>İnternetten erişilebilen (genel) bir adres mi? Özel ağ, loopback, link-local, CGNAT vb. değil.</summary>
    public static bool HerkeseAcik(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            // yalnız genel tekil adres aralığı 2000::/3; belgeleme aralığı 2001:db8::/32 hariç
            var b = ip.GetAddressBytes();
            if ((b[0] & 0xE0) != 0x20) return false;
            return !(b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0D && b[3] == 0xB8);
        }
        if (ip.AddressFamily != AddressFamily.InterNetwork) return false;

        var a = ip.GetAddressBytes();
        return !(a[0] == 0                                     // 0.0.0.0/8
              || a[0] == 10                                    // özel
              || a[0] == 127                                   // loopback
              || (a[0] == 100 && a[1] >= 64 && a[1] <= 127)    // CGNAT 100.64/10
              || (a[0] == 169 && a[1] == 254)                  // link-local
              || (a[0] == 172 && a[1] >= 16 && a[1] <= 31)     // özel
              || (a[0] == 192 && a[1] == 0 && a[2] == 0)       // IETF
              || (a[0] == 192 && a[1] == 0 && a[2] == 2)       // belgeleme
              || (a[0] == 192 && a[1] == 168)                  // özel
              || (a[0] == 198 && (a[1] == 18 || a[1] == 19))   // test ağı
              || (a[0] == 198 && a[1] == 51 && a[2] == 100)    // belgeleme
              || (a[0] == 203 && a[1] == 0 && a[2] == 113)     // belgeleme
              || a[0] >= 224);                                 // multicast, ayrılmış, yayın
    }
}
