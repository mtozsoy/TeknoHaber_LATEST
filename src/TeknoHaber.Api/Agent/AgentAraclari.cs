using System.Text.Json;
using System.Text.Json.Nodes;
using TeknoHaber.Api.Veri;

namespace TeknoHaber.Api.Agent;

public sealed record AracKaydi(string Ad, string Parametreler, string SonucOzeti, bool Basarili, DateTime ZamanUtc);

/// <summary>Tek bir sorunun cevaplanması sırasında biriken bilgiler.</summary>
public sealed class AgentOturumu(int kullaniciId)
{
    public const int EnFazlaBulgu = 20;   // sp_ArastirmaSonucKaydet en fazla 50 sıra kabul eder
    public int KullaniciId { get; } = kullaniciId;
    public bool InternetArandi { get; set; }
    public List<HaberGirdisi> Bulunanlar { get; } = [];
    public List<AracKaydi> Cagrilar { get; } = [];
}

/// <summary>Modelin çağırabildiği araçlar. Veritabanı işleri saklı yordamlardan geçer.</summary>
public sealed class AgentAraclari(HaberVerisi haberler, KategoriVerisi kategoriler, WebAraci web)
{
    /// <summary>Modele gönderilen araç listesi (OpenAI "tools" biçimi).</summary>
    public static JsonArray Tanimlar() => JsonNode.Parse(
        """
        [
          {"type": "function", "function": {
            "name": "veritabaninda_haber_ara",
            "description": "Sistemde kayıtlı teknoloji haberlerinde arar. Her zaman önce bunu dene.",
            "parameters": {"type": "object", "properties": {
              "sorgu": {"type": "string", "description": "Başlıkta veya özette geçecek tek kelime ya da kısa ifade. Boş bırakılırsa en yeni haberler gelir."},
              "kategori": {"type": "string", "description": "Kategori adı, ör. Yapay Zekâ"},
              "gun": {"type": "integer", "description": "Yalnız son kaç günün haberleri"}},
              "required": ["sorgu"]}}},
          {"type": "function", "function": {
            "name": "okunmamis_haberleri_getir",
            "description": "Kullanıcının henüz okumadığı haberleri getirir.",
            "parameters": {"type": "object", "properties": {
              "kategori": {"type": "string"},
              "adet": {"type": "integer", "description": "En fazla 10"}}}}},
          {"type": "function", "function": {
            "name": "kategorileri_listele",
            "description": "Haber kategorilerinin adlarını verir.",
            "parameters": {"type": "object", "properties": {}}}},
          {"type": "function", "function": {
            "name": "internette_haber_ara",
            "description": "İnternette güncel haber arar. Veritabanında yeterli sonuç yoksa kullan.",
            "parameters": {"type": "object", "properties": {
              "sorgu": {"type": "string"},
              "dil": {"type": "string", "enum": ["tr", "en"], "description": "Sonuç dili, varsayılan tr"}},
              "required": ["sorgu"]}}},
          {"type": "function", "function": {
            "name": "sayfa_oku",
            "description": "Bir haber sayfasının metnini okur.",
            "parameters": {"type": "object", "properties": {
              "url": {"type": "string"}},
              "required": ["url"]}}},
          {"type": "function", "function": {
            "name": "haberi_kaydet",
            "description": "Haberi kullanıcının kayıtlı haberlerine ekler. Yalnız kullanıcı isterse kullan.",
            "parameters": {"type": "object", "properties": {
              "haber_id": {"type": "integer", "description": "Veritabanı aramasından gelen haber_id"},
              "not": {"type": "string"}},
              "required": ["haber_id"]}}}
        ]
        """)!.AsArray();

    private static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Aracı çalıştırır, modele verilecek JSON metnini döner. Hata modele bildirilir, başka yol deneyebilir.</summary>
    public async Task<string> Calistir(string ad, string parametreler, AgentOturumu oturum, CancellationToken iptal)
    {
        var zaman = DateTime.UtcNow;
        bool basarili = true;
        string ozet, sonuc;
        try
        {
            var p = string.IsNullOrWhiteSpace(parametreler) ? new JsonObject() : JsonNode.Parse(parametreler) as JsonObject
                ?? throw new ArgumentException("Parametreler JSON nesnesi olmalı.");
            (object veri, ozet) = ad switch
            {
                "veritabaninda_haber_ara" => await VeritabanindaAra(p),
                "okunmamis_haberleri_getir" => await Okunmamislar(p, oturum),
                "kategorileri_listele" => await KategoriListesi(),
                "internette_haber_ara" => await InternetteAra(p, oturum, iptal),
                "sayfa_oku" => await SayfaOku(p, iptal),
                "haberi_kaydet" => await HaberiKaydet(p, oturum),
                _ => throw new ArgumentException("Böyle bir araç yok."),
            };
            sonuc = JsonSerializer.Serialize(veri, Json);
        }
        catch (OperationCanceledException) when (iptal.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            basarili = false;
            ozet = e is JsonException ? "Parametreler okunamadı." : e.Message;
            sonuc = JsonSerializer.Serialize(new { hata = ozet }, Json);
        }

        oturum.Cagrilar.Add(new AracKaydi(ad, parametreler, Kisalt(ozet, 2000), basarili, zaman));
        return sonuc;
    }

    private async Task<(object, string)> VeritabanindaAra(JsonObject p)
    {
        var kategori = await KategoriNumarasi(Metin(p, "kategori"));
        var gun = Sayi(p, "gun");
        DateTime? baslangic = gun is > 0 and <= 3650 ? DateTime.UtcNow.AddDays(-gun.Value) : null;
        var sayfa = await haberler.Ara(new HaberFiltresi(Kisalt(Metin(p, "sorgu") ?? "", 200), kategori, Baslangic: baslangic, SayfaBoyutu: 8));
        return Liste(sayfa.Haberler);
    }

    private async Task<(object, string)> Okunmamislar(JsonObject p, AgentOturumu oturum)
    {
        var kategori = await KategoriNumarasi(Metin(p, "kategori"));
        var adet = Math.Clamp(Sayi(p, "adet") ?? 8, 1, 10);
        var sayfa = await haberler.Okunmamis(oturum.KullaniciId, kategori, 1, adet);
        return Liste(sayfa.Haberler);
    }

    private async Task<(object, string)> KategoriListesi()
    {
        var adlar = (await kategoriler.Liste()).Select(k => k.Ad).ToList();
        return (adlar, $"{adlar.Count} kategori");
    }

    private async Task<(object, string)> InternetteAra(JsonObject p, AgentOturumu oturum, CancellationToken iptal)
    {
        var sorgu = Metin(p, "sorgu") ?? throw new ArgumentException("sorgu boş olamaz.");
        var dil = Metin(p, "dil") == "en" ? "en" : "tr";
        oturum.InternetArandi = true;
        var bulunan = (await web.HaberAra(Kisalt(sorgu, 200), dil, iptal)).Take(8).ToList();

        // araştırma başına en fazla 20 haber, aynı adres bir kez
        foreach (var h in bulunan)
            if (oturum.Bulunanlar.Count < AgentOturumu.EnFazlaBulgu && oturum.Bulunanlar.All(x => x.Url != h.Url))
                oturum.Bulunanlar.Add(h);

        var liste = bulunan.Select(h => new
        {
            baslik = h.Baslik, kaynak = h.KaynakDomain, tarih = Tarih(h.YayinTarihi), ozet = Kisalt(h.Ozet ?? "", 200), url = h.Url,
        }).ToList();
        return (liste, $"{liste.Count} haber bulundu");
    }

    private async Task<(object, string)> SayfaOku(JsonObject p, CancellationToken iptal)
    {
        var metin = await web.SayfaOku(Metin(p, "url") ?? "", iptal);
        return (new { metin }, $"{metin.Length} karakter okundu");
    }

    private async Task<(object, string)> HaberiKaydet(JsonObject p, AgentOturumu oturum)
    {
        var haberId = Sayi(p, "haber_id") ?? throw new ArgumentException("haber_id gerekli.");
        if (!await haberler.VarMi(haberId))
            throw new ArgumentException($"{haberId} numaralı haber yok.");
        var not = Metin(p, "not");
        await haberler.Kaydet(oturum.KullaniciId, haberId, not is null ? null : Kisalt(not, 500), notuKoru: true);
        return (new { durum = "kaydedildi" }, $"{haberId} numaralı haber kaydedildi");
    }

    // tanınmayan kategori adı filtre sayılmaz
    private async Task<int?> KategoriNumarasi(string? ad) => ad is null ? null : (await kategoriler.Bul(ad))?.KategoriID;

    private static (object, string) Liste(IEnumerable<HaberKaydi> liste)
    {
        var sonuc = liste.Select(h => new
        {
            haber_id = h.HaberID, baslik = h.Baslik, kaynak = h.KaynakAd, tarih = Tarih(h.YayinTarihi ?? h.EklenmeTarihi), url = h.Url,
        }).ToList();
        return (sonuc, $"{sonuc.Count} haber bulundu");
    }

    private static string? Metin(JsonObject p, string ad)
    {
        var d = p[ad];
        var s = d is JsonValue v && v.TryGetValue<string>(out var str) ? str : d?.ToString();
        return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }

    // bazı modeller sayıyı metin olarak gönderir: "7"
    private static int? Sayi(JsonObject p, string ad) => int.TryParse(Metin(p, ad), out var n) ? n : null;

    private static string? Tarih(DateTime? t) => t is { } d ? Altyapi.Saat.TurkiyeSaati(d).ToString("dd.MM.yyyy") : null;

    private static string Kisalt(string metin, int sinir) => metin.Length <= sinir ? metin : metin[..sinir];
}
