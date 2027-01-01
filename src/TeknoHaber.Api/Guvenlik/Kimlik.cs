using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace TeknoHaber.Api.Guvenlik;

/// <summary>Şifre özeti: PBKDF2-SHA256, 100.000 tur, 16 bayt tuz, 32 bayt özet.</summary>
public static class Sifre
{
    private const int Tur = 100_000;

    public static (byte[] Ozet, byte[] Tuz) Olustur(string sifre)
    {
        var tuz = RandomNumberGenerator.GetBytes(16);
        return (Ozetle(sifre, tuz), tuz);
    }

    public static bool Dogru(string sifre, byte[] ozet, byte[] tuz) =>
        CryptographicOperations.FixedTimeEquals(Ozetle(sifre, tuz), ozet);

    private static byte[] Ozetle(string sifre, byte[] tuz) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(sifre), tuz, Tur, HashAlgorithmName.SHA256, 32);
}

public static class Roller
{
    public const string Admin = "Admin";
    public const string Kullanici = "Kullanici";
}

/// <summary>Giriş anahtarı (JWT, HS256). Talep adları kısa tutulur: sub, name, role, sfr (şifre izi).</summary>
public sealed class TokenUretici(byte[] anahtar, TimeSpan gecerlilik)
{
    public SymmetricSecurityKey Anahtar { get; } = new(anahtar);

    /// <summary>Şifrenin tuzundan kısa iz. Her şifre değişikliğinde tuz yenilenir, böylece eski anahtarlar geçmez olur.</summary>
    public static string SifreIzi(byte[] tuz) => Convert.ToHexString(SHA256.HashData(tuz), 0, 8);

    public string Uret(int kullaniciId, string kullaniciAdi, string rol, byte[] sifreTuzu) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Claims = new Dictionary<string, object>
            {
                ["sub"] = kullaniciId.ToString(),
                ["name"] = kullaniciAdi,
                ["role"] = rol,
                ["sfr"] = SifreIzi(sifreTuzu),
            },
            Expires = DateTime.UtcNow.Add(gecerlilik),
            SigningCredentials = new SigningCredentials(Anahtar, SecurityAlgorithms.HmacSha256),
        });
}

public static class KimlikUzantilari
{
    public static int KullaniciId(this ClaimsPrincipal kisi) =>
        int.Parse(kisi.FindFirstValue("sub") ?? throw new InvalidOperationException("Giriş yapılmamış."));

    public static int? KullaniciIdVarsa(this ClaimsPrincipal kisi) =>
        int.TryParse(kisi.FindFirstValue("sub"), out var id) ? id : null;
}
