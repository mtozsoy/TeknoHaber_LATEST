using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TeknoHaber.Api.Altyapi;

/// <summary>Veritabanı bütün zamanları UTC tutar (SYSUTCDATETIME). Ekranda Türkiye saati gösterilir.</summary>
public static class Saat
{
    private static readonly TimeZoneInfo Turkiye = TurkiyeBul();

    private static TimeZoneInfo TurkiyeBul()
    {
        foreach (var ad in new[] { "Europe/Istanbul", "Turkey Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(ad); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.CreateCustomTimeZone("TR", TimeSpan.FromHours(3), "Türkiye", "Türkiye");
    }

    public static DateTime SimdiUtc => DateTime.UtcNow;

    /// <summary>Veritabanından gelen (Kind = Unspecified) UTC zamanı Türkiye saatine çevirir.</summary>
    public static DateTime TurkiyeSaati(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Turkiye);

    public static DateTime BugunTurkiye => TurkiyeSaati(DateTime.UtcNow).Date;

    /// <summary>Saniyenin altını atar; veritabanı sütunları DATETIME2(0).</summary>
    public static DateTime SaniyeyeYuvarla(DateTime t) => new(t.Ticks - t.Ticks % TimeSpan.TicksPerSecond, t.Kind);
}

/// <summary>
/// JSON'da her zaman "…Z" ile UTC yazar. Veritabanından gelen tarihlerin Kind'i Unspecified olur;
/// Z eklenmezse tarayıcı onu yerel saat sanıp 3 saat kaydırır.
/// </summary>
public sealed class UtcTarihDonusturucu : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader okuyucu, Type tur, JsonSerializerOptions secenekler)
    {
        var metin = okuyucu.GetString();
        if (DateTimeOffset.TryParse(metin, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t))
            return t.UtcDateTime;
        throw new JsonException("Tarih okunamadı.");
    }

    public override void Write(Utf8JsonWriter yazici, DateTime deger, JsonSerializerOptions secenekler)
    {
        var utc = deger.Kind == DateTimeKind.Local ? deger.ToUniversalTime() : DateTime.SpecifyKind(deger, DateTimeKind.Utc);
        yazici.WriteStringValue(utc.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture));
    }
}
