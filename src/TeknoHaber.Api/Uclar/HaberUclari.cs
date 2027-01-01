using System.Security.Claims;
using TeknoHaber.Api.Altyapi;
using TeknoHaber.Api.Guvenlik;
using TeknoHaber.Api.Veri;

namespace TeknoHaber.Api.Uclar;

public sealed record KaydetIstegi(string? Not);
public sealed record HaberEkleIstegi(int KaynakId, string? Baslik, string? Url, string? Ozet, string? GorselUrl,
    DateTime? YayinTarihi, string? KategoriSlug);

public static partial class ApiUclari
{
    private static void HaberUclari(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/haberler");

        // sp_HaberAra. Giriş yapılmışsa her haberde okundu / kaydedildi işaretleri de gelir.
        g.MapGet("/", async (string? q, int? kategori, int? kaynak, DateTimeOffset? baslangic, DateTimeOffset? bitis,
            int? sayfa, int? boyut, ClaimsPrincipal kisi, HaberVerisi haberler) =>
        {
            var f = new HaberFiltresi(Bosalt(q) is { } m ? (m.Length > 200 ? m[..200] : m) : null, kategori, kaynak,
                baslangic?.UtcDateTime, bitis?.UtcDateTime, sayfa ?? 1, boyut ?? 20);
            return Results.Ok(await haberler.Ara(f, kisi.KullaniciIdVarsa()));
        });

        // sp_OkunmamisHaberler: ilgi alanları önce.
        g.MapGet("/okunmamis", async (int? kategori, int? sayfa, int? boyut, ClaimsPrincipal kisi, HaberVerisi haberler) =>
            Results.Ok(await haberler.Okunmamis(kisi.KullaniciId(), kategori, sayfa ?? 1, boyut ?? 20)))
            .RequireAuthorization();

        // sp_GunlukOzet: kategori başına en çok okunan 3 haber. Tarih verilmezse bugün (Türkiye saati).
        g.MapGet("/gunluk-ozet", async (DateOnly? tarih, HaberVerisi haberler) =>
        {
            var gun = tarih?.ToDateTime(TimeOnly.MinValue) ?? Saat.BugunTurkiye;
            return Results.Ok(new { tarih = DateOnly.FromDateTime(gun), haberler = await haberler.GunlukOzet(gun) });
        });

        g.MapGet("/{id:long}", async (long id, ClaimsPrincipal kisi, HaberVerisi haberler) =>
            await haberler.Getir(id, kisi.KullaniciIdVarsa()) is { } h ? Results.Ok(h) : Cevap.Hata("Haber bulunamadı.", 404));

        // Okundu işareti; okunma sayacını tetikleyici artırır.
        g.MapPost("/{id:long}/okundu", async (long id, ClaimsPrincipal kisi, HaberVerisi haberler) =>
        {
            if (!await haberler.VarMi(id)) return Cevap.Hata("Haber bulunamadı.", 404);
            await haberler.Okundu(kisi.KullaniciId(), id, "Web");
            return Results.NoContent();
        }).RequireAuthorization();

        g.MapPost("/{id:long}/kaydet", async (long id, KaydetIstegi? istek, ClaimsPrincipal kisi, HaberVerisi haberler) =>
        {
            if (!await haberler.VarMi(id)) return Cevap.Hata("Haber bulunamadı.", 404);
            var not = Bosalt(istek?.Not);
            if (not is { Length: > 500 }) return Cevap.Hata("Not en fazla 500 karakter olabilir.");
            await haberler.Kaydet(kisi.KullaniciId(), id, not);
            return Results.NoContent();
        }).RequireAuthorization();

        g.MapDelete("/{id:long}/kaydet", async (long id, ClaimsPrincipal kisi, HaberVerisi haberler) =>
        {
            await haberler.KaydiSil(kisi.KullaniciId(), id);
            return Results.NoContent();
        }).RequireAuthorization();

        // ---------- yönetici ----------

        // Elle haber ekleme (sp_HaberEkle): tekrar kontrolü ve kategorileme yordamda.
        g.MapPost("/", async (HaberEkleIstegi istek, HaberVerisi haberler, KaynakVerisi kaynaklar) =>
        {
            var baslik = Bosalt(istek.Baslik);
            var url = Bosalt(istek.Url);
            if (baslik is null or { Length: > 500 }) return Cevap.Hata("Başlık 1-500 karakter olmalı.");
            if (url is null or { Length: > 1000 } || !HttpAdresi(url)) return Cevap.Hata("Adres http:// veya https:// ile başlamalı.");
            var ozet = Bosalt(istek.Ozet);
            if (ozet is { Length: > 2000 }) return Cevap.Hata("Özet en fazla 2000 karakter olabilir.");
            var gorsel = Bosalt(istek.GorselUrl);
            if (gorsel is not null && (gorsel.Length > 1000 || !HttpAdresi(gorsel)))
                return Cevap.Hata("Görsel adresi geçersiz (http:// veya https:// ile başlamalı, en fazla 1000 karakter).");
            if (istek.YayinTarihi > DateTime.UtcNow.AddDays(1)) return Cevap.Hata("Yayın tarihi gelecekte olamaz.");
            var slug = Bosalt(istek.KategoriSlug);
            if (slug is not null && !Slug().IsMatch(slug)) return Cevap.Hata("Kategori slug'ı geçersiz.");

            if (await kaynaklar.Getir(istek.KaynakId) is null) return Cevap.Hata("Kaynak bulunamadı.", 404);

            var (haberId, sonuc) = await haberler.Ekle(istek.KaynakId, baslik, url, ozet, gorsel,
                istek.YayinTarihi is { } t ? Saat.SaniyeyeYuvarla(t) : null, slug);
            return Results.Ok(new { haberId, sonuc });
        }).RequireAuthorization("Yonetici");

        g.MapDelete("/{id:long}", async (long id, HaberVerisi haberler) =>
            await haberler.Sil(id) > 0 ? Results.NoContent() : Cevap.Hata("Haber bulunamadı.", 404))
            .RequireAuthorization("Yonetici");
    }
}
