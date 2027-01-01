using System.Security.Claims;
using QRCoder;
using TeknoHaber.Api.Altyapi;
using TeknoHaber.Api.Guvenlik;
using TeknoHaber.Api.Telegram;
using TeknoHaber.Api.Veri;

namespace TeknoHaber.Api.Uclar;

public sealed record ProfilIstegi(string? AdSoyad, string? Eposta);
public sealed record SifreIstegi(string? EskiSifre, string? YeniSifre);
public sealed record HesapSilIstegi(string? Sifre);
public sealed record IlgiAlaniIstegi(List<int>? KategoriIdleri);

public static partial class ApiUclari
{
    private static void KullaniciUclari(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/kullanici").RequireAuthorization();

        g.MapGet("/ben", async (ClaimsPrincipal kisi, KullaniciVerisi kullanicilar) =>
            await kullanicilar.Profil(kisi.KullaniciId()) is { } p ? Results.Ok(p) : Results.NotFound());

        g.MapPut("/ben", async (ProfilIstegi istek, ClaimsPrincipal kisi, KullaniciVerisi kullanicilar) =>
        {
            var eposta = Bosalt(istek.Eposta);
            var adSoyad = Bosalt(istek.AdSoyad);
            if (eposta is not null && (eposta.Length > 256 || !Eposta().IsMatch(eposta)))
                return Cevap.Hata("E-posta adresi geçersiz.");
            if (adSoyad is { Length: > 100 })
                return Cevap.Hata("Ad soyad en fazla 100 karakter olabilir.");
            if (await kullanicilar.ProfilGuncelle(kisi.KullaniciId(), adSoyad, eposta) == 0)
                return Cevap.Hata("Bu e-posta başka bir hesapta kullanılıyor.", StatusCodes.Status409Conflict);
            return Results.Ok(await kullanicilar.Profil(kisi.KullaniciId()));
        });

        // Şifre değişince bütün eski anahtarlar geçersiz olur; bu oturum sürsün diye yenisi döner.
        g.MapPut("/sifre", async (SifreIstegi istek, ClaimsPrincipal kisi, KullaniciVerisi kullanicilar, TokenUretici token) =>
        {
            var k = await kullanicilar.SifreBilgisi(kisi.KullaniciId());
            if (k is null || !Sifre.Dogru(istek.EskiSifre ?? "", k.SifreHash, k.SifreTuz))
                return Cevap.Hata("Mevcut şifre yanlış.");
            if ((istek.YeniSifre ?? "").Length is < 8 or > 200)
                return Cevap.Hata("Yeni şifre 8-200 karakter olmalı.");
            var (ozet, tuz) = Sifre.Olustur(istek.YeniSifre!);
            await kullanicilar.SifreGuncelle(k.KullaniciID, ozet, tuz);
            return Results.Ok(new { token = token.Uret(k.KullaniciID, k.KullaniciAdi, k.Rol, tuz) });
        }).RequireRateLimiting("giris");

        // Hesabı bütün verisiyle siler (sp_KullaniciSil). Yanlışlıkla silinmesin diye şifre istenir.
        g.MapDelete("/ben", async ([Microsoft.AspNetCore.Mvc.FromBody] HesapSilIstegi istek, ClaimsPrincipal kisi, KullaniciVerisi kullanicilar) =>
        {
            var k = await kullanicilar.SifreBilgisi(kisi.KullaniciId());
            if (k is null || !Sifre.Dogru(istek.Sifre ?? "", k.SifreHash, k.SifreTuz))
                return Cevap.Hata("Şifre yanlış.");
            await kullanicilar.Sil(k.KullaniciID);
            return Results.NoContent();
        }).RequireRateLimiting("giris");

        g.MapGet("/ilgi-alanlari", async (ClaimsPrincipal kisi, KullaniciVerisi kullanicilar) =>
            Results.Ok(new { kategoriIdleri = await kullanicilar.IlgiAlanlari(kisi.KullaniciId()) }));

        g.MapPut("/ilgi-alanlari", async (IlgiAlaniIstegi istek, ClaimsPrincipal kisi, KullaniciVerisi kullanicilar) =>
        {
            var liste = (istek.KategoriIdleri ?? []).Distinct().ToList();
            if (liste.Count > 200) return Cevap.Hata("Çok fazla kategori.");
            await kullanicilar.IlgiAlanlariniAyarla(kisi.KullaniciId(), liste);
            return Results.Ok(new { kategoriIdleri = await kullanicilar.IlgiAlanlari(kisi.KullaniciId()) });
        });

        g.MapGet("/kayitli-haberler", async (ClaimsPrincipal kisi, HaberVerisi haberler) =>
            Results.Ok(await haberler.KayitliHaberler(kisi.KullaniciId())));

        // ---------- Telegram bağlantısı ----------

        g.MapGet("/telegram", async (ClaimsPrincipal kisi, KullaniciVerisi kullanicilar, BotBilgisi bot) =>
        {
            var b = await kullanicilar.TelegramBaglantisi(kisi.KullaniciId());
            return Results.Ok(new
            {
                bagli = b is not null,
                telegramKullaniciAdi = b?.TelegramKullaniciAdi,
                baglanmaTarihi = b?.BaglanmaTarihi,
                botKullaniciAdi = bot.KullaniciAdi,
            });
        });

        // Yeni bağlama kodu (10 dakika geçerli). Kodu yordam üretir; eski kullanılmamış kodlar silinir.
        g.MapPost("/telegram/baglama-kodu", async (ClaimsPrincipal kisi, KullaniciVerisi kullanicilar, BotBilgisi bot) =>
        {
            var (kod, sonKullanma) = await kullanicilar.BaglamaKoduOlustur(kisi.KullaniciId());
            // bot çalışmıyorsa (token yok) link ve QR olmaz, kod yine kullanılabilir
            var link = bot.KullaniciAdi is { } ad ? $"https://t.me/{ad}?start={kod}" : null;
            var kalan = (int)Math.Max(0, (DateTime.SpecifyKind(sonKullanma, DateTimeKind.Utc) - DateTime.UtcNow).TotalSeconds);
            return Results.Ok(new { kod, deepLink = link, qr = link is null ? null : QrResmi(link), sonKullanma, kalanSaniye = kalan });
        });

        g.MapDelete("/telegram", async (ClaimsPrincipal kisi, KullaniciVerisi kullanicilar) =>
        {
            await kullanicilar.TelegramBaglantisiniKaldir(kisi.KullaniciId());
            return Results.NoContent();
        });
    }

    private static string QrResmi(string metin)
    {
        using var uretici = new QRCodeGenerator();
        using var veri = uretici.CreateQrCode(metin, QRCodeGenerator.ECCLevel.M);
        return "data:image/png;base64," + Convert.ToBase64String(new PngByteQRCode(veri).GetGraphic(6));
    }
}
