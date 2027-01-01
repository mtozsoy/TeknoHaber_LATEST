using System.Security.Claims;
using TeknoHaber.Api.Agent;
using TeknoHaber.Api.Altyapi;
using TeknoHaber.Api.Guvenlik;
using TeknoHaber.Api.Veri;

namespace TeknoHaber.Api.Uclar;

public sealed record AgentIstegi(long? SohbetId, string? Metin);

public static partial class ApiUclari
{
    private static void SohbetUclari(this RouteGroupBuilder api)
    {
        // Soruyu agent'a sorar; sohbetId boşsa yeni web sohbeti açar.
        api.MapPost("/agent/mesaj", async (AgentIstegi istek, ClaimsPrincipal kisi, SohbetVerisi sohbetler, AgentServisi agent,
            CancellationToken iptal) =>
        {
            var kim = kisi.KullaniciId();
            var soru = (istek.Metin ?? "").Trim();
            if (soru.Length is < 1 or > 2000)
                return Cevap.Hata("Mesaj 1-2000 karakter olmalı.");

            // başkasının sohbetine yazılamaz
            if (istek.SohbetId is { } verilen && !await sohbetler.KullaniciyaAit(verilen, kim))
                return Cevap.Hata("Sohbet bulunamadı.", 404);
            var sohbet = istek.SohbetId ?? await sohbetler.Olustur(kim, "Web", soru);

            var cevap = await agent.Cevapla(kim, sohbet, soru, iptal);
            return Results.Ok(new
            {
                sohbetId = sohbet,
                cevap = cevap.Metin,
                model = cevap.Model,
                arastirmaId = cevap.ArastirmaID,
                araclar = cevap.Araclar.Select(a => new { ad = a.Ad, sonuc = a.SonucOzeti, basarili = a.Basarili }),
            });
        }).RequireAuthorization().RequireRateLimiting("agent");

        var g = api.MapGroup("/sohbetler").RequireAuthorization();

        // İki kanalın sohbetleri (app.js "sohbetID" adını bekler).
        g.MapGet("/", async (ClaimsPrincipal kisi, SohbetVerisi sohbetler) =>
            Results.Ok((await sohbetler.Liste(kisi.KullaniciId())).Select(s => new
            {
                sohbetID = s.SohbetID, kanal = s.Kanal, sonMesajTarihi = s.SonMesajTarihi ?? s.BaslangicTarihi, ilkMesaj = s.IlkMesaj,
            })));

        g.MapGet("/{id:long}/mesajlar", async (long id, ClaimsPrincipal kisi, SohbetVerisi sohbetler) =>
            !await sohbetler.KullaniciyaAit(id, kisi.KullaniciId())
                ? Cevap.Hata("Sohbet bulunamadı.", 404)
                : Results.Ok(await sohbetler.SonMesajlar(id, 100)));

        g.MapGet("/{id:long}/arastirmalar", async (long id, ClaimsPrincipal kisi, SohbetVerisi sohbetler) =>
            !await sohbetler.KullaniciyaAit(id, kisi.KullaniciId())
                ? Cevap.Hata("Sohbet bulunamadı.", 404)
                : Results.Ok(await sohbetler.SohbetArastirmalari(id)));

        // Araştırmanın çağırdığı araçlar ve bulduğu haberler.
        api.MapGet("/arastirmalar/{id:long}", async (long id, ClaimsPrincipal kisi, SohbetVerisi sohbetler) =>
            await sohbetler.ArastirmaGetir(id, kisi.KullaniciId()) is { } a
                ? Results.Ok(new { arastirma = a.Arastirma, araclar = a.Araclar, sonuclar = a.Sonuclar })
                : Cevap.Hata("Araştırma bulunamadı.", 404))
            .RequireAuthorization();
    }
}
