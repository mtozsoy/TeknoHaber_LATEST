using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Data.SqlClient;

namespace TeknoHaber.Api.Altyapi;

/// <summary>Kullanıcıya gösterilecek, beklenen bir iş kuralı hatası.</summary>
public sealed class IsKuraliHatasi(string mesaj, int durum = StatusCodes.Status400BadRequest) : Exception(mesaj)
{
    public int Durum { get; } = durum;
}

/// <summary>
/// Saklı yordamların THROW ile verdiği özel hata numaralarını (50001-50099) ve SQL Server'ın kısıt
/// hatalarını HTTP durum koduna ve Türkçe mesaja çevirir. Numaraların listesi sql/04 dosyasının başındadır.
/// </summary>
public static class SqlHatalari
{
    public static (int Durum, string Mesaj) Esle(SqlException e) => e.Number switch
    {
        50002 => (404, "Kaynak bulunamadı."),
        50003 => (409, "Araştırma bulunamadı veya daha önce sonuçlandı."),
        50004 => (500, "'Diğer' kategorisi tanımlı değil. Örnek veriyi kurun."),
        50005 => (404, "Kullanıcı bulunamadı."),
        50006 => (503, "Sistem şu an meşgul, biraz sonra yeniden deneyin."),
        50010 => (400, "Bağlama kodu geçersiz."),
        50011 => (410, "Bağlama kodunun süresi dolmuş. Sitede yeni kod oluşturun."),
        50012 => (409, "Bu bağlama kodu daha önce kullanılmış."),
        50013 => (409, "Web hesabına başka bir Telegram hesabı bağlı. Önce onu kaldırın."),
        50014 => (409, "Bu Telegram hesabı başka bir web hesabına bağlı."),
        50015 => (409, "Son aktif yönetici silinemez, pasife alınamaz veya yetkisi kaldırılamaz."),
        50016 => (400, "Kategori kendi alt kategorisinin altına taşınamaz."),
        50017 => (404, "Kategori bulunamadı."),
        50018 => (409, "'Diğer' kategorisi silinemez."),
        2627 or 2601 => (409, "Bu kayıt zaten var (aynı ad, adres, slug veya e-posta)."),
        547 => (400, "İşlem veri kurallarına uymuyor: ilişkili kayıt var ya da değer geçersiz."),
        1205 => (503, "Veritabanı meşgul, yeniden deneyin."),
        _ => (500, "Veritabanı hatası."),
    };

    public static void HataYakalayiciyiKur(WebApplication uygulama) =>
        uygulama.UseExceptionHandler(dal => dal.Run(async baglam =>
        {
            var hata = baglam.Features.Get<IExceptionHandlerFeature>()?.Error;
            var log = baglam.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("TeknoHaber.Hata");

            (int durum, string mesaj) = hata switch
            {
                IsKuraliHatasi k => (k.Durum, k.Message),
                SqlException s => Esle(s),
                BadHttpRequestException b => (b.StatusCode, "İstek okunamadı."),
                _ => (500, "Beklenmeyen bir hata oluştu."),
            };
            if (durum >= 500)
                log.LogError(hata, "İstek işlenemedi: {Yol}", baglam.Request.Path);

            baglam.Response.StatusCode = durum;
            await baglam.Response.WriteAsJsonAsync(new { hata = mesaj });
        }));
}

public static class Cevap
{
    public static IResult Hata(string mesaj, int durum = StatusCodes.Status400BadRequest) =>
        Results.Json(new { hata = mesaj }, statusCode: durum);
}
