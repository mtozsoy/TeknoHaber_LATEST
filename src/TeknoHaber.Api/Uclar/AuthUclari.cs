using Microsoft.Data.SqlClient;
using TeknoHaber.Api.Altyapi;
using TeknoHaber.Api.Guvenlik;
using TeknoHaber.Api.Veri;

namespace TeknoHaber.Api.Uclar;

public sealed record KayitIstegi(string? KullaniciAdi, string? Sifre, string? Eposta);
public sealed record GirisIstegi(string? KullaniciAdi, string? Sifre);

public static partial class ApiUclari
{
    private static void AuthUclari(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/auth").RequireRateLimiting("giris");

        g.MapPost("/kayit", async (KayitIstegi istek, KullaniciVerisi kullanicilar, TokenUretici token) =>
        {
            var ad = (istek.KullaniciAdi ?? "").Trim();
            var eposta = Bosalt(istek.Eposta);

            if (ad.Length is < 3 or > 50)
                return Cevap.Hata("Kullanıcı adı 3-50 karakter olmalı.");
            // '@' yasak: biri başkasının e-postasını kullanıcı adı yapamasın
            if (ad.Contains('@'))
                return Cevap.Hata("Kullanıcı adında @ olamaz.");
            // tg_ ile başlayan adlar Telegram'dan gelen kullanıcılara ayrılmıştır
            if (ad.StartsWith("tg_", StringComparison.OrdinalIgnoreCase))
                return Cevap.Hata("Kullanıcı adı tg_ ile başlayamaz.");
            if ((istek.Sifre ?? "").Length is < 8 or > 200)
                return Cevap.Hata("Şifre 8-200 karakter olmalı.");
            if (eposta is not null && (eposta.Length > 256 || !Eposta().IsMatch(eposta)))
                return Cevap.Hata("E-posta adresi geçersiz.");

            var (ozet, tuz) = Sifre.Olustur(istek.Sifre!);
            int id;
            try
            {
                id = await kullanicilar.Kaydet(ad, eposta, ozet, tuz);
            }
            catch (SqlException e) when (e.Number is 2627 or 2601)
            {
                return Cevap.Hata("Bu kullanıcı adı veya e-posta alınmış.", StatusCodes.Status409Conflict);
            }
            if (id == 0)
                return Cevap.Hata("Bu kullanıcı adı veya e-posta alınmış.", StatusCodes.Status409Conflict);
            return Results.Ok(new { token = token.Uret(id, ad, Roller.Kullanici, tuz), kullaniciAdi = ad, rol = Roller.Kullanici });
        });

        g.MapPost("/giris", async (GirisIstegi istek, KullaniciVerisi kullanicilar, TokenUretici token) =>
        {
            var k = await kullanicilar.GirisBilgisi((istek.KullaniciAdi ?? "").Trim());
            if (k is null || !Sifre.Dogru(istek.Sifre ?? "", k.SifreHash, k.SifreTuz))
                return Cevap.Hata("Kullanıcı adı veya şifre yanlış.", StatusCodes.Status401Unauthorized);
            return Results.Ok(new { token = token.Uret(k.KullaniciID, k.KullaniciAdi, k.Rol, k.SifreTuz), kullaniciAdi = k.KullaniciAdi, rol = k.Rol });
        });
    }
}
