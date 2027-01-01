using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using TeknoHaber.Api.Veri;

namespace TeknoHaber.Api.Toplayici;

/// <summary>RSS veya Atom beslemesini haber listesine çevirir.</summary>
public static partial class RssOkuyucu
{
    public const int OzetSiniri = 500;    // telif: yalnız kısa özet saklanır
    public const int HaberSiniri = 100;   // bir taramada en fazla
    public const int UrlSiniri = 1000;    // dbo.Haber.Url NVARCHAR(1000)

    [GeneratedRegex(@"<(script|style)[^>]*>.*?</\1>|<[^>]+>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex HtmlEtiketi();

    [GeneratedRegex("<img[^>]+src=[\"'](https?://[^\"']+)[\"']", RegexOptions.IgnoreCase)]
    private static partial Regex ResimEtiketi();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Bosluklar();

    /// <summary>
    /// Beslemeyi okur. Dışarıdan gelen XML olduğu için DTD ve dış varlıklar kapalıdır (XXE / "billion laughs" koruması).
    /// </summary>
    public static List<HaberGirdisi> Oku(byte[] veri)
    {
        var ayar = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null,
            MaxCharactersFromEntities = 1024,
            IgnoreComments = true,
        };
        XDocument belge;
        using (var akis = new MemoryStream(BasBosluklariAt(veri)))
        using (var okuyucu = XmlReader.Create(akis, ayar))
            belge = XDocument.Load(okuyucu);

        var haberler = new List<HaberGirdisi>();
        foreach (var oge in belge.Descendants().Where(e => e.Name.LocalName is "item" or "entry"))
        {
            var baslik = DuzMetin(Alan(oge, "title"), 500);
            var url = AdresTemizle(Baglanti(oge));
            if (baslik is null || url is null) continue;

            var icerik = Alan(oge, "description") ?? Alan(oge, "summary") ?? Alan(oge, "encoded") ?? Alan(oge, "content");
            var tarih = Alan(oge, "pubDate") ?? Alan(oge, "published") ?? Alan(oge, "updated") ?? Alan(oge, "date");
            haberler.Add(new HaberGirdisi(baslik, url, DuzMetin(icerik, OzetSiniri), Gorsel(oge, icerik), TarihOku(tarih)));
        }

        // bazı siteler bütün arşivini gönderir: yalnız en yeni haberler alınır
        return haberler.OrderByDescending(h => h.YayinTarihi ?? DateTime.MinValue).Take(HaberSiniri).ToList();
    }

    // XML bildiriminden önceki boşluklar okumayı bozar
    private static byte[] BasBosluklariAt(byte[] veri)
    {
        var i = 0;
        // UTF-8 BOM'u koru, ardından gelen boşlukları at
        var bom = veri.Length >= 3 && veri[0] == 0xEF && veri[1] == 0xBB && veri[2] == 0xBF ? 3 : 0;
        i = bom;
        while (i < veri.Length && veri[i] is (byte)' ' or (byte)'\n' or (byte)'\r' or (byte)'\t') i++;
        return i == bom ? veri : [.. veri[..bom], .. veri[i..]];
    }

    // adı verilen ilk dolu alt öğenin metni (namespace'ten bağımsız)
    private static string? Alan(XElement oge, string ad)
    {
        foreach (var e in oge.Elements().Where(e => e.Name.LocalName == ad))
        {
            var metin = e.Value.Trim();
            if (metin.Length > 0) return metin;
        }
        return null;
    }

    private static string? Baglanti(XElement oge)
    {
        // RSS: <link>adres</link>
        var metin = Alan(oge, "link");
        if (metin is not null) return metin;

        // Atom: <link rel="alternate" href="adres"/>
        foreach (var e in oge.Elements().Where(e => e.Name.LocalName == "link"))
        {
            var href = (string?)e.Attribute("href");
            var rel = (string?)e.Attribute("rel");
            if (href is not null && rel is null or "alternate") return href;
        }
        return Alan(oge, "guid");
    }

    /// <summary>
    /// İzleme parametreleri (utm_...) atılır, alan adı küçük harfe çevrilir, varsayılan port düşer:
    /// aynı haber iki ayrı adres gibi görünmesin. http/https dışı ve çok uzun adres null döner.
    /// </summary>
    public static string? AdresTemizle(string? adres)
    {
        if (string.IsNullOrWhiteSpace(adres)) return null;
        if (!Uri.TryCreate(adres.Trim(), UriKind.Absolute, out var u)) return null;
        if (u.Scheme is not ("http" or "https") || string.IsNullOrEmpty(u.Host)) return null;

        var host = u.IdnHost.ToLowerInvariant();
        if (!u.IsDefaultPort) host += ":" + u.Port;
        var yol = string.IsNullOrEmpty(u.AbsolutePath) ? "/" : u.AbsolutePath;
        var kalan = u.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => !p.StartsWith("utm_", StringComparison.OrdinalIgnoreCase));
        var sorgu = string.Join('&', kalan);

        var temiz = $"{u.Scheme}://{host}{yol}" + (sorgu.Length > 0 ? "?" + sorgu : "");
        return temiz.Length <= UrlSiniri ? temiz : null;
    }

    public static string? DuzMetin(string? metin, int sinir)
    {
        if (metin is null) return null;
        var duz = WebUtility.HtmlDecode(HtmlEtiketi().Replace(metin, " "));
        duz = Bosluklar().Replace(duz, " ").Trim();
        if (duz.Length == 0) return null;
        return duz.Length <= sinir ? duz : duz[..(sinir - 1)].TrimEnd() + "…";
    }

    private static string? Gorsel(XElement oge, string? icerik)
    {
        // <media:content url>, <media:thumbnail url> veya <enclosure url type="image/...">
        string? adres = null;
        foreach (var e in oge.Descendants().Where(e => e.Name.LocalName is "content" or "thumbnail" or "enclosure"))
        {
            var tur = (string?)e.Attribute("type");
            if (tur is not null && !tur.StartsWith("image", StringComparison.OrdinalIgnoreCase)) continue;
            if ((string?)e.Attribute("url") is { } url) { adres = url; break; }
        }

        // yoksa özetin içindeki ilk resim
        if (adres is null && icerik is not null && ResimEtiketi().Match(icerik) is { Success: true } m)
            adres = WebUtility.HtmlDecode(m.Groups[1].Value);

        return adres is not null && adres.Length <= 1000 && adres.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? adres : null;
    }

    /// <summary>
    /// RFC 822 (RSS) veya ISO 8601 (Atom) tarihini UTC'ye çevirir. Saat dilimi yoksa UTC sayılır.
    /// İleri tarih şimdiye çekilir: CK_Haber_YayinTarihi kısıtına takılıp haber düşmesin.
    /// </summary>
    public static DateTime? TarihOku(string? metin)
    {
        if (string.IsNullOrWhiteSpace(metin)) return null;
        var t = Rfc822(metin.Trim()) ?? Iso(metin.Trim());
        if (t is null) return null;
        var utc = t.Value.UtcDateTime;
        var simdi = DateTime.UtcNow;
        return new DateTime((utc > simdi ? simdi : utc).Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, DateTimeKind.Utc);
    }

    private static readonly Dictionary<string, string> Kisaltmalar = new(StringComparer.OrdinalIgnoreCase)
    {
        ["UT"] = "+0000", ["GMT"] = "+0000", ["Z"] = "+0000", ["EST"] = "-0500", ["EDT"] = "-0400",
        ["CST"] = "-0600", ["CDT"] = "-0500", ["MST"] = "-0700", ["MDT"] = "-0600", ["PST"] = "-0800", ["PDT"] = "-0700",
    };

    private static DateTimeOffset? Rfc822(string metin)
    {
        // "Tue, 16 Dec 2026 10:00:00 +0300" -> gün adı atılır (yanlış yazılmış olabilir)
        var s = metin.Contains(',') ? metin[(metin.IndexOf(',') + 1)..].Trim() : metin;
        var parca = s.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (parca.Count < 4) return null;
        if (parca.Count == 4) parca.Add("+0000");
        var dilim = parca[4];
        if (Kisaltmalar.TryGetValue(dilim, out var karsilik)) dilim = karsilik;
        var saat = parca[3].Count(c => c == ':') == 1 ? parca[3] + ":00" : parca[3];
        var duz = $"{parca[0]} {parca[1]} {parca[2]} {saat} {dilim}";
        string[] bicimler = ["d MMM yyyy HH:mm:ss zzz", "d MMM yy HH:mm:ss zzz", "d MMM yyyy HH:mm:ss zzzz", "d MMM yy HH:mm:ss zzzz"];
        foreach (var b in bicimler)
            if (DateTimeOffset.TryParseExact(duz, b, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var t))
                return t;
        // "+0300" biçimini zzz okumaz: "+03:00"e çevirip tekrar dene
        if (dilim.Length == 5 && dilim[0] is '+' or '-')
        {
            duz = $"{parca[0]} {parca[1]} {parca[2]} {saat} {dilim[..3]}:{dilim[3..]}";
            foreach (var b in bicimler)
                if (DateTimeOffset.TryParseExact(duz, b, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var t))
                    return t;
        }
        return null;
    }

    private static DateTimeOffset? Iso(string metin) =>
        DateTimeOffset.TryParse(metin, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t) ? t : null;
}
