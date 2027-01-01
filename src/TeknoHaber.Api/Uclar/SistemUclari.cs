using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using TeknoHaber.Api.Agent;
using TeknoHaber.Api.Altyapi;
using TeknoHaber.Api.Guvenlik;
using TeknoHaber.Api.Telegram;
using TeknoHaber.Api.Toplayici;
using TeknoHaber.Api.Veri;

namespace TeknoHaber.Api.Uclar;

public sealed record YetkiIstegi(string? Rol, bool? AktifMi);

public static partial class ApiUclari
{
    private static void SistemUclari(this RouteGroupBuilder api)
    {
        // Sağlık: veritabanı, agent, bot, toplayıcı. Anahtar veya token değeri asla dönmez.
        api.MapGet("/durum", async (VeriTabani db, AgentServisi agent, TelegramBotu bot, BotBilgisi botBilgisi, IConfiguration ayarlar) =>
        {
            bool veritabani;
            try { veritabani = await db.Deger<int>("SELECT 1") == 1; }
            catch { veritabani = false; }
            return Results.Ok(new
            {
                veritabani,
                agentHazir = agent.Hazir,
                telegram = new { etkin = bot.Etkin, mod = bot.Mod, botKullaniciAdi = botBilgisi.KullaniciAdi },
                taramaModu = ayarlar["Tarama:Mod"] ?? "IcZamanlayici",
            });
        });

        // ---------- kullanıcı yönetimi (yönetici) ----------

        var y = api.MapGroup("/yonetim").RequireAuthorization("Yonetici");

        y.MapGet("/kullanicilar", async (KullaniciVerisi kullanicilar) => Results.Ok(await kullanicilar.Liste()));

        // Son aktif yöneticinin pasife alınmasını / yetkisinin kaldırılmasını tetikleyici engeller (50015).
        y.MapPut("/kullanicilar/{id:int}", async (int id, YetkiIstegi istek, KullaniciVerisi kullanicilar) =>
        {
            if (istek.Rol is not (Roller.Admin or Roller.Kullanici)) return Cevap.Hata("Rol Admin veya Kullanici olmalı.");
            return await kullanicilar.YetkiGuncelle(id, istek.Rol, istek.AktifMi ?? true) > 0
                ? Results.NoContent()
                : Cevap.Hata("Kullanıcı bulunamadı.", 404);
        });

        // sp_KullaniciSil: bütün verisiyle siler; son aktif yönetici silinemez.
        y.MapDelete("/kullanicilar/{id:int}", async (int id, KullaniciVerisi kullanicilar) =>
        {
            await kullanicilar.Sil(id);
            return Results.NoContent();
        });

        // ---------- Transaction Demo (sql/08 senaryoları) ----------

        y.MapGet("/transaction-demo", (TransactionDemo demo) => Results.Ok(demo.Liste()));

        y.MapPost("/transaction-demo/{senaryo:int}", async (int senaryo, TransactionDemo demo) =>
            await demo.Calistir(senaryo) is { } sonuc ? Results.Ok(sonuc) : Cevap.Hata("Böyle bir senaryo yok.", 404));

        // ---------- dış tetikler ----------

        // Canlıda (Tarama:Mod = HariciTetik) cron-job.org her 15 dakikada bunu çağırır. Anahtar X-Cron-Anahtari başlığında.
        // Tur, çağıran beklemeyi bıraksa da sürer (dış cron 30 sn'de bağlantıyı kesebilir); yalnız uygulama kapanırken durur.
        api.MapPost("/cron/tara", async (HttpRequest istek, IConfiguration ayarlar, TaramaServisi tarama, IHostApplicationLifetime omur) =>
        {
            if (!GizliEsit(ayarlar["Tarama:CronAnahtari"], istek.Headers["X-Cron-Anahtari"]))
                return Results.Unauthorized();
            var sonuclar = await tarama.TurCalistir(omur.ApplicationStopping);
            return Results.Ok(new { taranan = sonuclar.Count, sonuclar });
        });

        // Telegram:Mod = Webhook iken Telegram güncellemeleri buraya gönderir. Gizli değer başlıkta gelir.
        // Hemen 200 dönülür; agent cevabı uzun sürebileceği için işleme arka planda devam eder.
        api.MapPost("/telegram/webhook", (HttpRequest istek, JsonNode guncelleme, TelegramBotu bot, IHostApplicationLifetime omur) =>
        {
            if (!bot.Etkin || !GizliEsit(bot.WebhookGizli, istek.Headers["X-Telegram-Bot-Api-Secret-Token"]))
                return Results.Unauthorized();
            _ = Task.Run(() => bot.GuncellemeIsle(guncelleme, omur.ApplicationStopping));
            return Results.Ok();
        });
    }

    /// <summary>Boş ayar hiçbir değeri kabul etmez; karşılaştırma sabit sürededir.</summary>
    private static bool GizliEsit(string? beklenen, string? gelen) =>
        !string.IsNullOrEmpty(beklenen) && gelen is not null &&
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(beklenen), Encoding.UTF8.GetBytes(gelen));
}
