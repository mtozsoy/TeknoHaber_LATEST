using System.Text.RegularExpressions;

namespace TeknoHaber.Api.Uclar;

public static partial class ApiUclari
{
    /// <summary>Bütün /api uç noktaları. Adresler ve JSON alanları wwwroot/app.js ile uyumludur.</summary>
    public static RouteGroupBuilder ApiUclariniEkle(this RouteGroupBuilder api)
    {
        api.AuthUclari();
        api.KullaniciUclari();
        api.HaberUclari();
        api.KategoriUclari();
        api.KaynakUclari();
        api.SohbetUclari();
        api.SistemUclari();
        return api;
    }

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    internal static partial Regex Eposta();

    [GeneratedRegex("^[a-z0-9-]{1,80}$")]
    internal static partial Regex Slug();

    internal static string? Bosalt(string? metin) => string.IsNullOrWhiteSpace(metin) ? null : metin.Trim();

    internal static bool HttpAdresi(string? adres) =>
        Uri.TryCreate(adres, UriKind.Absolute, out var u) && u.Scheme is "http" or "https";
}
