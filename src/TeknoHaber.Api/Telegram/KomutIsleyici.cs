using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using TeknoHaber.Api.Agent;
using TeknoHaber.Api.Altyapi;
using TeknoHaber.Api.Veri;

namespace TeknoHaber.Api.Telegram;

/// <summary>Telegram komutları ve agent'a sorulan her yazı.</summary>
public sealed partial class KomutIsleyici(KullaniciVerisi kullanicilar, HaberVerisi haberler, KategoriVerisi kategoriler,
    SohbetVerisi sohbetler, AgentServisi agent)
{
    public const int HaberAdedi = 10;

    /// <summary>Telegram'ın "/" menüsünde görünen komutlar.</summary>
    public static readonly (string Komut, string Aciklama)[] MenuKomutlari =
    [
        ("son", "Son haberler"),
        ("okunmamis", "Okumadığın haberler"),
        ("kategori", "Bir kategorinin haberleri"),
        ("yeni", "Yeni sohbet"),
        ("bagla", "Web hesabını kodla bağla"),
    ];

    public const string Komutlar =
        "/son - son haberler\n" +
        "/okunmamis - okumadığın haberler\n" +
        "/kategori &lt;ad&gt; - bir kategorinin haberleri\n" +
        "/yeni - yeni sohbet\n" +
        "/bagla KOD - web hesabını bağla\n\n" +
        "Bunların dışında ne yazarsan agent cevaplar.";

    [GeneratedRegex("^[A-Z0-9]{8}$")]
    private static partial Regex KodBicimi();

    [GeneratedRegex(@"\[([^\]\n]+)\]\((https?://[^\s)]+)\)")]
    private static partial Regex Baglanti();

    [GeneratedRegex(@"\*\*([^*\n]+)\*\*")]
    private static partial Regex Kalin();

    // Telegram HTML biçiminde bu karakterler kaçırılmazsa mesaj reddedilir
    public static string Kacis(string metin) =>
        metin.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

    /// <summary>Modelin yazdığı [başlık](adres) ve **kalın** Telegram HTML'ine çevrilir.</summary>
    public static string TelegramBicimi(string metin) =>
        Kalin().Replace(Baglanti().Replace(Kacis(metin), "<a href=\"$2\">$1</a>"), "<b>$1</b>");

    public static string HaberListesi(string baslik, IReadOnlyList<HaberKaydi> liste)
    {
        if (liste.Count == 0)
            return $"<b>{Kacis(baslik)}</b>\n\nGösterilecek haber yok.";

        var sb = new StringBuilder($"<b>{Kacis(baslik)}</b>");
        var sira = 0;
        foreach (var h in liste.Take(HaberAdedi))
        {
            sb.Append($"\n\n{++sira}. <a href=\"{Kacis(h.Url)}\">{Kacis(h.Baslik)}</a>\n{Kacis(h.KaynakAd)}");
            if (h.YayinTarihi is { } t)
                sb.Append($" · {Saat.TurkiyeSaati(t):dd.MM.yyyy HH:mm}");
        }
        return sb.ToString();
    }

    public async Task<string> Cevapla(long chatId, string? telegramAdi, string metin, CancellationToken iptal)
    {
        // yönetici pasife aldıysa web'deki gibi Telegram'da da kullanamaz
        if (await kullanicilar.TelegramPasifMi(chatId))
            return "Hesabın pasif. Yöneticiyle görüş.";

        var parcalar = metin.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
        // "/son@BotAdi" -> "/son"
        var komut = parcalar.Length > 0 ? parcalar[0].Split('@')[0].ToLowerInvariant() : "";
        var ek = parcalar.Length > 1 ? parcalar[1].Trim() : "";

        switch (komut)
        {
            case "/start" when ek.Length == 0:
                await kullanicilar.TelegramKullanicisi(chatId, telegramAdi);
                return "Merhaba! NewsAgent botuna hoş geldin.\n\n" + Komutlar +
                       "\n\nWeb hesabın varsa sitedeki \"Telegram Bağla\" sayfasından kod alıp bağlayabilirsin; geçmişin iki tarafta ortak olur.";
            case "/start" or "/bagla":
                return await Bagla(chatId, telegramAdi, ek);
            case "/son":
                return HaberListesi("Son haberler", (await haberler.Ara(new HaberFiltresi(SayfaBoyutu: HaberAdedi))).Haberler);
            case "/okunmamis":
            {
                var kullanici = await kullanicilar.TelegramKullanicisi(chatId, telegramAdi);
                var liste = (await haberler.Okunmamis(kullanici, null, 1, HaberAdedi)).Haberler;
                // Telegram bağlantıya basıldığını bildirmez: bu listede gösterilen haber okunmuş sayılır, sonraki çağrı yenilerini verir
                foreach (var h in liste)
                    await haberler.Okundu(kullanici, h.HaberID, "Telegram");
                return HaberListesi("Okumadığın haberler", liste);
            }
            case "/kategori":
                return await KategoriHaberleri(ek);
            case "/yeni":
            {
                var kullanici = await kullanicilar.TelegramKullanicisi(chatId, telegramAdi);
                await sohbetler.Olustur(kullanici, "Telegram");
                return "Yeni sohbet açıldı.";
            }
            case "":
                return "Yalnız yazılı mesajları okuyabiliyorum.";
            default:
                if (komut.StartsWith('/'))
                    return "Bu komutu bilmiyorum.\n\n" + Komutlar;
                return await AgentaSor(chatId, telegramAdi, metin.Trim(), iptal);
        }
    }

    // Komut olmayan her mesaj agent'a gider; aktif sohbet en son Telegram sohbetidir.
    private async Task<string> AgentaSor(long chatId, string? telegramAdi, string soru, CancellationToken iptal)
    {
        var kullanici = await kullanicilar.TelegramKullanicisi(chatId, telegramAdi);
        var sohbet = await sohbetler.SonSohbet(kullanici, "Telegram") ?? await sohbetler.Olustur(kullanici, "Telegram");
        var cevap = await agent.Cevapla(kullanici, sohbet, soru.Length > 2000 ? soru[..2000] : soru, iptal);
        return TelegramBicimi(cevap.Metin);
    }

    // Kod kontrolü ve hesap birleştirme sp_TelegramHesabiBagla içinde, tek transaction.
    private async Task<string> Bagla(long chatId, string? telegramAdi, string kod)
    {
        kod = kod.ToUpperInvariant();   // dilden bağımsız: i -> I (Türkçe İ sorunu olmaz)
        if (!KodBicimi().IsMatch(kod))
            return "Kullanım: /bagla KOD\nKod 8 karakterdir; sitedeki \"Telegram Bağla\" sayfasından alınır.";
        try
        {
            var sonuc = await kullanicilar.TelegramHesabiBagla(chatId, kod, telegramAdi);
            return sonuc switch
            {
                "ZatenBagli" => "✅ Bu Telegram hesabı zaten web hesabına bağlı.",
                "Birlestirildi" => "✅ Telegram hesabın web hesabına bağlandı; buradaki geçmişin de taşındı.",
                _ => "✅ Telegram hesabın web hesabına bağlandı.",
            };
        }
        catch (SqlException e) when (e.Number is >= 50010 and <= 50014)
        {
            return "❌ Bağlanamadı: " + Kacis(SqlHatalari.Esle(e).Mesaj);
        }
    }

    private async Task<string> KategoriHaberleri(string ad)
    {
        var kategori = ad.Length > 0 ? await kategoriler.Bul(ad) : null;
        if (kategori is not null)
        {
            var sayfa = await haberler.Ara(new HaberFiltresi(KategoriID: kategori.KategoriID, SayfaBoyutu: HaberAdedi));
            return HaberListesi(kategori.Ad, sayfa.Haberler);
        }

        var liste = string.Join("\n", (await kategoriler.Liste()).Select(k => "• " + Kacis(k.Ad)));
        var giris = ad.Length == 0 ? "Kullanım: /kategori &lt;ad&gt;" : $"\"{Kacis(ad)}\" diye bir kategori yok.";
        return $"{giris}\n\nKategoriler:\n{liste}";
    }
}
