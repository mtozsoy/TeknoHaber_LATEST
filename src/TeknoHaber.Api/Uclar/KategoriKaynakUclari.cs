using TeknoHaber.Api.Altyapi;
using TeknoHaber.Api.Toplayici;
using TeknoHaber.Api.Veri;

namespace TeknoHaber.Api.Uclar;

public sealed record KategoriIstegi(string? Ad, string? Slug, string? Aciklama, int? UstKategoriId);
public sealed record KelimeIstegi(string? Kelime, decimal? Agirlik);
public sealed record KaynakIstegi(string? Ad, string? AnaDomain, string? RssUrl, string? KaynakTuru, string? Dil,
    short? TaramaAraligiDk, bool? AktifMi);

public static partial class ApiUclari
{
    private static void KategoriUclari(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/kategoriler");

        g.MapGet("/", async (KategoriVerisi kategoriler) => Results.Ok(await kategoriler.Liste()));

        // sp_KategoriIstatistikleri: son @gun günde kategori başına haber sayısı ve sırası.
        g.MapGet("/istatistik", async (int? gun, KategoriVerisi kategoriler) =>
            Results.Ok(await kategoriler.Istatistik(Math.Clamp(gun ?? 7, 1, 3650))));

        g.MapPost("/", async (KategoriIstegi istek, KategoriVerisi kategoriler) =>
        {
            if (KategoriDenetle(istek) is { } hata) return hata;
            var id = await kategoriler.Ekle(istek.Ad!.Trim(), istek.Slug!.Trim(), Bosalt(istek.Aciklama), istek.UstKategoriId);
            return Results.Ok(new { kategoriID = id });
        }).RequireAuthorization("Yonetici");

        g.MapPut("/{id:int}", async (int id, KategoriIstegi istek, KategoriVerisi kategoriler) =>
        {
            if (KategoriDenetle(istek) is { } hata) return hata;
            if (istek.UstKategoriId == id) return Cevap.Hata("Kategori kendisinin üst kategorisi olamaz.");
            // yordamlar "Diğer"i slug ile bulur; slug değişirse haber ekleme ve kategori silme çalışmaz
            if (istek.Slug!.Trim() != "diger" && await kategoriler.Slug(id) == "diger")
                return Cevap.Hata("'Diğer' kategorisinin slug'ı değiştirilemez.", 409);
            var n = await kategoriler.Guncelle(id, istek.Ad!.Trim(), istek.Slug!.Trim(), Bosalt(istek.Aciklama), istek.UstKategoriId);
            return n > 0 ? Results.NoContent() : Cevap.Hata("Kategori bulunamadı.", 404);
        }).RequireAuthorization("Yonetici");

        // sp_KategoriSil: haberler "Diğer"e, alt kategoriler bir üste taşınır.
        g.MapDelete("/{id:int}", async (int id, KategoriVerisi kategoriler) =>
        {
            await kategoriler.Sil(id);
            return Results.NoContent();
        }).RequireAuthorization("Yonetici");

        g.MapGet("/{id:int}/anahtar-kelimeler", async (int id, KategoriVerisi kategoriler) =>
            Results.Ok(await kategoriler.AnahtarKelimeler(id)));

        g.MapPost("/{id:int}/anahtar-kelimeler", async (int id, KelimeIstegi istek, KategoriVerisi kategoriler) =>
        {
            var kelime = Bosalt(istek.Kelime);
            if (kelime is null or { Length: > 60 }) return Cevap.Hata("Kelime 1-60 karakter olmalı.");
            var agirlik = istek.Agirlik ?? 1m;
            if (agirlik is < 0.10m or > 5.00m) return Cevap.Hata("Ağırlık 0.10 ile 5.00 arasında olmalı.");
            return Results.Ok(new { kelimeID = await kategoriler.KelimeEkle(id, kelime, Math.Round(agirlik, 2)) });
        }).RequireAuthorization("Yonetici");

        g.MapDelete("/{id:int}/anahtar-kelimeler/{kelimeId:int}", async (int id, int kelimeId, KategoriVerisi kategoriler) =>
            await kategoriler.KelimeSil(id, kelimeId) > 0 ? Results.NoContent() : Cevap.Hata("Kelime bulunamadı.", 404))
            .RequireAuthorization("Yonetici");
    }

    private static IResult? KategoriDenetle(KategoriIstegi istek)
    {
        if (Bosalt(istek.Ad) is null or { Length: > 80 }) return Cevap.Hata("Ad 1-80 karakter olmalı.");
        if (istek.Slug is null || !Slug().IsMatch(istek.Slug.Trim()))
            return Cevap.Hata("Slug yalnız küçük harf, rakam ve tire içerebilir (ör. yapay-zeka).");
        if (istek.Aciklama is { Length: > 400 }) return Cevap.Hata("Açıklama en fazla 400 karakter olabilir.");
        return null;
    }

    private static void KaynakUclari(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/kaynaklar");

        // Kaynaklar ve sağlık durumu (vw_KaynakSaglik).
        g.MapGet("/", async (KaynakVerisi kaynaklar) => Results.Ok(await kaynaklar.Liste()));

        g.MapGet("/{id:int}", async (int id, KaynakVerisi kaynaklar) =>
            await kaynaklar.Getir(id) is { } k ? Results.Ok(k) : Cevap.Hata("Kaynak bulunamadı.", 404));

        g.MapPost("/", async (KaynakIstegi istek, KaynakVerisi kaynaklar) =>
        {
            if (KaynakDenetle(istek) is { } hata) return hata;
            var id = await kaynaklar.Ekle(istek.Ad!.Trim(), istek.AnaDomain!.Trim().ToLowerInvariant(), Bosalt(istek.RssUrl),
                istek.KaynakTuru!, istek.Dil ?? "tr", istek.TaramaAraligiDk ?? 60);
            return Results.Ok(new { kaynakID = id });
        }).RequireAuthorization("Yonetici");

        g.MapPut("/{id:int}", async (int id, KaynakIstegi istek, KaynakVerisi kaynaklar) =>
        {
            if (KaynakDenetle(istek) is { } hata) return hata;
            var n = await kaynaklar.Guncelle(id, istek.Ad!.Trim(), istek.AnaDomain!.Trim().ToLowerInvariant(), Bosalt(istek.RssUrl),
                istek.KaynakTuru!, istek.Dil ?? "tr", istek.TaramaAraligiDk ?? 60, istek.AktifMi ?? true);
            return n > 0 ? Results.NoContent() : Cevap.Hata("Kaynak bulunamadı.", 404);
        }).RequireAuthorization("Yonetici");

        // Haberi olan kaynak silinmez, pasife alınır (trg_Kaynak_SilmeyiEngelle).
        g.MapDelete("/{id:int}", async (int id, KaynakVerisi kaynaklar) =>
            await kaynaklar.Sil(id) is { } sonuc ? Results.Ok(new { sonuc }) : Cevap.Hata("Kaynak bulunamadı.", 404))
            .RequireAuthorization("Yonetici");

        // "Şimdi tara": tarama aralığını beklemeden.
        g.MapPost("/{id:int}/tara", async (int id, KaynakVerisi kaynaklar, TaramaServisi tarama, CancellationToken iptal) =>
            await kaynaklar.TaramaIcinGetir(id) is { } k
                ? Results.Ok(await tarama.Tara(k, iptal))
                : Cevap.Hata("RSS kaynağı bulunamadı.", 404))
            .RequireAuthorization("Yonetici");

        api.MapGet("/taramalar", async (int? kaynak, int? adet, KaynakVerisi kaynaklar) =>
            Results.Ok(await kaynaklar.Taramalar(kaynak, Math.Clamp(adet ?? 50, 1, 500))))
            .RequireAuthorization("Yonetici");
    }

    private static IResult? KaynakDenetle(KaynakIstegi istek)
    {
        if (Bosalt(istek.Ad) is null or { Length: > 100 }) return Cevap.Hata("Ad 1-100 karakter olmalı.");
        var domain = Bosalt(istek.AnaDomain);
        if (domain is null or { Length: > 253 } || domain.Contains('/') || domain.Contains(' '))
            return Cevap.Hata("Alan adı geçersiz (ör. webrazzi.com).");
        if (istek.KaynakTuru is not ("RSS" or "AgentBulgu" or "Manuel")) return Cevap.Hata("Kaynak türü RSS, AgentBulgu veya Manuel olmalı.");
        var rss = Bosalt(istek.RssUrl);
        if (istek.KaynakTuru == "RSS" && rss is null) return Cevap.Hata("RSS kaynağının RSS adresi olmalı.");
        if (rss is not null && (rss.Length > 500 || !HttpAdresi(rss))) return Cevap.Hata("RSS adresi geçersiz.");
        if (istek.Dil is not (null or "tr" or "en")) return Cevap.Hata("Dil tr veya en olmalı.");
        if (istek.TaramaAraligiDk is < 5 or > 1440) return Cevap.Hata("Tarama aralığı 5-1440 dakika olmalı.");
        return null;
    }
}
