using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TeknoHaber.Api.Telegram;

/// <summary>Botun kullanıcı adı; web tarafı bot linkini ve QR kodunu bununla kurar.</summary>
public sealed class BotBilgisi
{
    public string? KullaniciAdi { get; set; }
    public long Id { get; set; }
}

public sealed class TelegramHatasi(string mesaj) : Exception(mesaj);

/// <summary>
/// Telegram Bot API istemcisi ve mesaj işleme.
/// İki mod: LongPolling (yerel; dışarıya açık adres gerekmez) ve Webhook (canlı; Telegram POST /api/telegram/webhook çağırır).
/// </summary>
public sealed partial class TelegramBotu(IHttpClientFactory httpFabrikasi, IConfiguration ayarlar, BotBilgisi bilgi,
    IServiceScopeFactory kapsamlar, ILogger<TelegramBotu> log)
{
    public const string HttpIstemciAdi = "telegram";
    public const int MesajSiniri = 4096;

    private readonly ConcurrentDictionary<long, SemaphoreSlim> _kilitler = new();

    public string Token => ayarlar["Telegram:Token"]?.Trim() ?? "";
    public bool Etkin => Token.Length > 0;
    public string Mod => ayarlar["Telegram:Mod"] ?? "LongPolling";
    public string WebhookGizli => ayarlar["Telegram:WebhookGizli"] ?? "";

    private string Taban => (ayarlar["Telegram:ApiAdresi"] ?? "https://api.telegram.org").TrimEnd('/') + $"/bot{Token}/";

    // Hata mesajlarında token görünmesin (adresin içinde geçer).
    public string Gizle(string metin) => Etkin ? metin.Replace(Token, "***") : metin;

    public async Task<JsonNode?> Cagir(string yontem, object parametreler, CancellationToken iptal, TimeSpan? zamanAsimi = null)
    {
        using var sure = CancellationTokenSource.CreateLinkedTokenSource(iptal);
        sure.CancelAfter(zamanAsimi ?? TimeSpan.FromSeconds(30));
        using var cevap = await httpFabrikasi.CreateClient(HttpIstemciAdi)
            .PostAsJsonAsync(Taban + yontem, parametreler, JsonAyar, sure.Token);
        JsonNode? veri;
        try { veri = JsonNode.Parse(await cevap.Content.ReadAsStringAsync(sure.Token)); }
        catch (JsonException) { throw new TelegramHatasi($"{yontem}: HTTP {(int)cevap.StatusCode}"); }
        if (veri?["ok"]?.GetValue<bool>() != true)
            throw new TelegramHatasi($"{yontem}: {veri?["error_code"]} {veri?["description"]}");
        return veri["result"];
    }

    private static readonly JsonSerializerOptions JsonAyar = new()
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    public async Task BilgiyiAl(CancellationToken iptal)
    {
        var ben = await Cagir("getMe", new { }, iptal);
        bilgi.KullaniciAdi = ben?["username"]?.GetValue<string>();
        bilgi.Id = ben?["id"]?.GetValue<long>() ?? 0;
        log.LogInformation("Telegram botu hazır: @{Ad}", bilgi.KullaniciAdi);
    }

    /// <summary>Komutları Telegram'ın menüsüne yazar. Yazılamazsa bot menüsüz çalışmaya devam eder.</summary>
    public async Task KomutMenusunuKur(CancellationToken iptal)
    {
        try
        {
            var komutlar = KomutIsleyici.MenuKomutlari.Select(k => new { command = k.Komut, description = k.Aciklama });
            await Cagir("setMyCommands", new { commands = komutlar }, iptal);
            log.LogInformation("Telegram komut menüsü güncellendi.");
        }
        catch (Exception e) when (e is not OperationCanceledException || !iptal.IsCancellationRequested)
        {
            log.LogWarning("Telegram komut menüsü yazılamadı: {Hata}", Gizle(e.Message));
        }
    }

    /// <summary>Gelen güncellemeyi işler. Aynı sohbetin mesajları sırayla işlenir.</summary>
    public async Task GuncellemeIsle(JsonNode guncelleme, CancellationToken iptal)
    {
        if (guncelleme["message"] is not JsonObject mesaj) return;
        var chatId = mesaj["chat"]?["id"]?.GetValue<long>() ?? 0;
        if (chatId == 0) return;

        var kilit = _kilitler.GetOrAdd(chatId, _ => new SemaphoreSlim(1, 1));
        await kilit.WaitAsync(iptal);
        try
        {
            await Isle(mesaj, chatId, iptal);
        }
        catch (Exception e) when (e is not OperationCanceledException || !iptal.IsCancellationRequested)
        {
            log.LogError("Mesaj işlenemedi: {Hata}", Gizle(e.Message));
        }
        finally
        {
            kilit.Release();
        }
    }

    private async Task Isle(JsonObject mesaj, long chatId, CancellationToken iptal)
    {
        var tur = mesaj["chat"]?["type"]?.GetValue<string>();
        var grup = tur is "group" or "supergroup";
        if (tur != "private" && !grup) return;

        var metin = mesaj["text"]?.GetValue<string>() ?? "";
        // grupta komutlara ve yazılı mesajlara cevap verilir (botun gizlilik modu kapalı olmalı)
        if (grup)
        {
            var temiz = GrupMesaji(mesaj, metin);
            if (temiz is null) return;
            metin = temiz;
        }

        string cevap;
        try
        {
            // agent birkaç saniye sürebilir: "yazıyor..." görünsün
            await Cagir("sendChatAction", new { chat_id = chatId, action = "typing" }, iptal);
            // grup tek kullanıcı gibi kaydedilir (grubun sohbeti ortaktır)
            var ad = grup ? mesaj["chat"]?["title"]?.GetValue<string>() : mesaj["from"]?["username"]?.GetValue<string>();
            if (ad is { Length: > 64 }) ad = ad[..64];

            if (grup && HesapBaglamaMi(metin))
                cevap = "Hesap bağlama yalnız özel sohbette yapılır. Bana özelden yaz.";
            else
            {
                await using var kapsam = kapsamlar.CreateAsyncScope();
                cevap = await kapsam.ServiceProvider.GetRequiredService<KomutIsleyici>().Cevapla(chatId, ad, metin, iptal);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException || !iptal.IsCancellationRequested)
        {
            log.LogError("Mesaj işlenemedi: {Hata}", Gizle(e.Message));
            cevap = "Bir hata oluştu, biraz sonra tekrar dene.";
        }

        var mesajId = mesaj["message_id"]?.GetValue<long>();
        foreach (var parca in Bol(cevap))
        {
            try
            {
                await Gonder(chatId, parca, "HTML", grup ? mesajId : null, iptal);
            }
            catch (TelegramHatasi e) when (e.Message.Contains("can't parse", StringComparison.OrdinalIgnoreCase))
            {
                // biçim bozuksa cevap kaybolmasın: etiketsiz düz metin gönderilir
                log.LogWarning("Mesaj biçimi kabul edilmedi, düz metin gönderiliyor: {Hata}", Gizle(e.Message));
                await Gonder(chatId, DuzMetin(parca), null, grup ? mesajId : null, iptal);
            }
        }
    }

    private Task Gonder(long chatId, string metin, string? bicim, long? yanitlanan, CancellationToken iptal) =>
        Cagir("sendMessage", new
        {
            chat_id = chatId,
            text = metin,
            parse_mode = bicim,
            link_preview_options = new { is_disabled = true },
            reply_parameters = yanitlanan is { } id ? new { message_id = id } : null,
        }, iptal);

    [GeneratedRegex(@"</?(?:a|b)(?:\s[^>]*)?>")]
    private static partial Regex Etiket();

    internal static string DuzMetin(string html) => WebUtility.HtmlDecode(Etiket().Replace(html, ""));

    /// <summary>Gruptaki mesaja cevap verilecek mi; metinden bot adı çıkarılır (null: cevap verme).</summary>
    internal string? GrupMesaji(JsonObject mesaj, string metin)
    {
        var botAdi = bilgi.KullaniciAdi;
        if (string.IsNullOrEmpty(botAdi) || string.IsNullOrWhiteSpace(metin)) return null;

        // komut: "/son" veya "/son@BotAdi"; başka botun komutu ("/son@DigerBot") yok sayılır
        if (metin.StartsWith('/'))
        {
            var ilk = metin.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries)[0];
            var at = ilk.IndexOf('@');
            if (at >= 0 && !ilk[(at + 1)..].Equals(botAdi, StringComparison.OrdinalIgnoreCase)) return null;
            return metin;
        }

        // diğer botların mesajlarına cevap verilmez (iki bot birbirine sonsuza kadar yazmasın)
        if (mesaj["from"]?["is_bot"]?.GetValue<bool>() == true) return null;

        var temiz = metin.Replace("@" + botAdi, "", StringComparison.OrdinalIgnoreCase).Trim();
        return temiz.Length > 0 ? temiz : null;
    }

    internal static bool HesapBaglamaMi(string metin)
    {
        var parcalar = metin.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
        var komut = parcalar.Length > 0 ? parcalar[0].Split('@')[0].ToLowerInvariant() : "";
        return komut == "/bagla" || (komut == "/start" && parcalar.Length > 1);
    }

    /// <summary>
    /// Telegram tek mesajda en fazla 4096 karakter kabul eder; boş satırlardan, yoksa satır sonundan bölünür.
    /// Satır sonu da yoksa &lt;b&gt;…&lt;/b&gt;, bağlantı ve &amp;amp; gibi kaçışların ortasından bölünmez.
    /// </summary>
    public static IEnumerable<string> Bol(string metin)
    {
        while (metin.Length > MesajSiniri)
        {
            var kesim = metin.LastIndexOf("\n\n", MesajSiniri, StringComparison.Ordinal);
            if (kesim <= 0) kesim = metin.LastIndexOf('\n', MesajSiniri);
            if (kesim <= 0) kesim = GuvenliKesim(metin);
            yield return metin[..kesim];
            metin = metin[kesim..].TrimStart('\n');
        }
        yield return metin;
    }

    private static int GuvenliKesim(string metin)
    {
        var bas = metin[..MesajSiniri];
        var kesim = MesajSiniri;

        // yarım kalan etiket: "<a href=..."
        var ac = bas.LastIndexOf('<');
        if (ac > bas.LastIndexOf('>')) kesim = ac;

        // kapanmamış etiket: en dıştaki açılışın önünden bölünür
        var derinlik = 0;
        var disAcilis = 0;
        foreach (Match e in Etiket().Matches(metin[..kesim]))
        {
            if (e.Value[1] == '/') derinlik--;
            else if (derinlik++ == 0) disAcilis = e.Index;
        }
        if (derinlik > 0) kesim = disAcilis;

        // yarım kalan kaçış ("&am") ve iki parçalı karakter (emoji)
        var ve = metin.LastIndexOf('&', Math.Max(kesim - 1, 0));
        if (ve > 0 && kesim - ve < 8 && metin.IndexOf(';', ve) >= kesim) kesim = ve;
        if (kesim > 1 && char.IsHighSurrogate(metin[kesim - 1])) kesim--;

        return kesim > 0 ? kesim : MesajSiniri;   // tek etiket sınırdan uzunsa bölünür; gönderirken düz metne döner
    }
}

/// <summary>Bot token'ı varsa botu başlatır: LongPolling'de mesajları çeker, Webhook'ta adresi Telegram'a kaydeder.</summary>
public sealed class TelegramArkaPlan(TelegramBotu bot, IConfiguration ayarlar, ILogger<TelegramArkaPlan> log) : BackgroundService
{
    // ilk denemede kısa beklenir, hata sürerse 30 saniyeye kadar uzar
    private static readonly TimeSpan IlkBekleme = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken iptal)
    {
        if (!bot.Etkin)
        {
            log.LogWarning("Telegram:Token ayarı yok, bot başlatılmadı. Web tarafı çalışmaya devam ediyor.");
            return;
        }

        if (bot.Mod.Equals("Webhook", StringComparison.OrdinalIgnoreCase))
        {
            await WebhookKur(iptal);
            return;
        }

        // Bağlantı koparsa kaldığı yerden sürer; sıfırlansaydı Telegram son mesajları yeniden verir, iki kez cevaplanırdı.
        long? offset = null;
        var bekleme = IlkBekleme;
        while (!iptal.IsCancellationRequested)
        {
            try
            {
                await bot.BilgiyiAl(iptal);
                await bot.KomutMenusunuKur(iptal);
                // Önceden kurulmuş webhook varsa getUpdates çalışmaz; kaldırılır.
                await bot.Cagir("deleteWebhook", new { drop_pending_updates = false }, iptal);

                while (!iptal.IsCancellationRequested)
                {
                    var guncellemeler = await bot.Cagir("getUpdates",
                        new { timeout = 30, offset, allowed_updates = new[] { "message" } }, iptal, TimeSpan.FromSeconds(70)) as JsonArray;
                    bekleme = IlkBekleme;
                    foreach (var g in guncellemeler ?? [])
                    {
                        if (g is null) continue;
                        offset = g["update_id"]!.GetValue<long>() + 1;
                        _ = Task.Run(() => bot.GuncellemeIsle(g, iptal), iptal);
                    }
                }
            }
            catch (OperationCanceledException) when (iptal.IsCancellationRequested)
            {
                break;
            }
            catch (Exception e)
            {
                log.LogError("Telegram'a bağlanılamadı ({Hata}). {Saniye} sn sonra tekrar denenecek.", bot.Gizle(e.Message), bekleme.TotalSeconds);
                await Task.Delay(bekleme, iptal);
                bekleme = TimeSpan.FromSeconds(Math.Min(bekleme.TotalSeconds * 2, 30));
            }
        }
    }

    private async Task WebhookKur(CancellationToken iptal)
    {
        var adres = ayarlar["Telegram:WebhookAdresi"];
        if (string.IsNullOrWhiteSpace(adres) || string.IsNullOrWhiteSpace(bot.WebhookGizli))
        {
            log.LogError("Telegram:Mod = Webhook için Telegram:WebhookAdresi ve Telegram:WebhookGizli ayarları gerekli.");
            return;
        }
        for (var deneme = 0; deneme < 5 && !iptal.IsCancellationRequested; deneme++)
        {
            try
            {
                await bot.BilgiyiAl(iptal);
                await bot.KomutMenusunuKur(iptal);
                await bot.Cagir("setWebhook", new
                {
                    url = adres.TrimEnd('/') + "/api/telegram/webhook",
                    secret_token = bot.WebhookGizli,
                    allowed_updates = new[] { "message" },
                }, iptal);
                log.LogInformation("Telegram webhook kuruldu.");
                return;
            }
            // Zaman aşımı da OperationCanceledException'dır; yakalanmazsa bütün uygulamayı durdurur.
            catch (Exception e) when (e is not OperationCanceledException || !iptal.IsCancellationRequested)
            {
                log.LogError("Webhook kurulamadı: {Hata}", bot.Gizle(e.Message));
                await Task.Delay(TimeSpan.FromSeconds(30), iptal);
            }
        }
    }
}
