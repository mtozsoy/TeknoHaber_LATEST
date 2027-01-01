using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using TeknoHaber.Api.Agent;
using TeknoHaber.Api.Altyapi;
using TeknoHaber.Api.Guvenlik;
using TeknoHaber.Api.Telegram;
using TeknoHaber.Api.Toplayici;
using TeknoHaber.Api.Uclar;
using TeknoHaber.Api.Veri;

var builder = WebApplication.CreateBuilder(args);
var ayarlar = builder.Configuration;

// ---------- JSON: tarihler UTC ("...Z"), alan adları camelCase ----------
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new UtcTarihDonusturucu()));

// ---------- veri erişimi (Dapper + saklı yordamlar) ----------
builder.Services.AddSingleton<VeriTabani>();
builder.Services.AddSingleton<KullaniciVerisi>();
builder.Services.AddSingleton<HaberVerisi>();
builder.Services.AddSingleton<KategoriVerisi>();
builder.Services.AddSingleton<KaynakVerisi>();
builder.Services.AddSingleton<SohbetVerisi>();
builder.Services.AddSingleton<TransactionDemo>();

// ---------- giriş: JWT ----------
var anahtarMetni = ayarlar["Jwt:Anahtar"];
byte[] jwtAnahtari;
if (string.IsNullOrWhiteSpace(anahtarMetni))
{
    // Ayar yoksa her açılışta rastgele anahtar: uygulama yeniden başlayınca herkes tekrar giriş yapar.
    jwtAnahtari = RandomNumberGenerator.GetBytes(32);
    Console.WriteLine("UYARI: Jwt:Anahtar ayarı yok; geçici anahtar üretildi. Canlıda en az 32 karakterlik bir anahtar ayarlayın.");
}
else
{
    jwtAnahtari = Encoding.UTF8.GetBytes(anahtarMetni);
    if (jwtAnahtari.Length < 32)
        throw new InvalidOperationException("Jwt:Anahtar en az 32 karakter olmalı.");
}
var tokenUretici = new TokenUretici(jwtAnahtari, TimeSpan.FromHours(ayarlar.GetValue("Jwt:GecerlilikSaat", 12)));
builder.Services.AddSingleton(tokenUretici);

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;   // "sub", "name", "role" adları olduğu gibi kalsın
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = tokenUretici.Anahtar,
            NameClaimType = "name",
            RoleClaimType = "role",
            ClockSkew = TimeSpan.FromMinutes(1),
        };
        o.Events = new JwtBearerEvents
        {
            // Silinen, pasife alınan, rolü ya da şifresi değişen kullanıcının eski anahtarı geçmez.
            OnTokenValidated = async baglam =>
            {
                var id = baglam.Principal?.KullaniciIdVarsa();
                var tokenRolu = baglam.Principal?.FindFirst("role")?.Value;
                var sifreIzi = baglam.Principal?.FindFirst("sfr")?.Value;
                var bilgi = id is { } k ? await baglam.HttpContext.RequestServices.GetRequiredService<KullaniciVerisi>().OturumBilgisi(k) : null;
                if (bilgi is null || bilgi.Rol != tokenRolu || TokenUretici.SifreIzi(bilgi.SifreTuz) != sifreIzi)
                    baglam.Fail("Kullanıcı aktif değil, yetkisi veya şifresi değişti.");
            },
            OnForbidden = async baglam =>
            {
                baglam.Response.StatusCode = StatusCodes.Status403Forbidden;
                await baglam.Response.WriteAsJsonAsync(new { hata = "Bu işlem için yönetici yetkisi gerekir." });
            },
        };
    });
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("Yonetici", p => p.RequireRole(Roller.Admin));

// ---------- hız sınırı: şifre deneme ve agent (LLM kotası) ----------
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = async (baglam, iptal) =>
        await baglam.HttpContext.Response.WriteAsJsonAsync(new { hata = "Çok fazla istek. Biraz bekleyip tekrar deneyin." }, iptal);

    o.AddPolicy("giris", baglam => RateLimitPartition.GetFixedWindowLimiter(
        baglam.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = ayarlar.GetValue("HizSiniri:GirisDakikada", 20), Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("agent", baglam => RateLimitPartition.GetFixedWindowLimiter(
        baglam.User.KullaniciIdVarsa()?.ToString() ?? baglam.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = ayarlar.GetValue("HizSiniri:AgentDakikada", 20), Window = TimeSpan.FromMinutes(1) }));
});

// ---------- HTTP istemcileri ----------
// RSS ve Bing: bazı siteler kimliksiz isteği reddeder.
builder.Services.AddHttpClient(TaramaServisi.HttpIstemciAdi, c =>
{
    c.Timeout = TimeSpan.FromSeconds(20);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; rss-reader/1.0)");
}).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All });

// Agent'ın sayfa_oku aracı: yönlendirmeyi kendimiz izleriz, her bağlantıda IP denetlenir (SSRF koruması).
builder.Services.AddHttpClient(WebAraci.SayfaIstemciAdi, c =>
{
    c.Timeout = TimeSpan.FromSeconds(10);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; rss-reader/1.0)");
}).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
{
    AllowAutoRedirect = false,
    UseProxy = false,
    ConnectCallback = WebAraci.GuvenliBaglan,
    AutomaticDecompression = DecompressionMethods.All,
});

builder.Services.AddHttpClient(LlmIstemci.HttpIstemciAdi, c => c.Timeout = TimeSpan.FromSeconds(70));
builder.Services.AddHttpClient(TelegramBotu.HttpIstemciAdi, c => c.Timeout = TimeSpan.FromSeconds(80));

// ---------- toplayıcı, agent, Telegram ----------
builder.Services.AddSingleton<TaramaServisi>();
builder.Services.AddHostedService<ToplayiciArkaPlan>();

builder.Services.AddSingleton<LlmIstemci>();
builder.Services.AddSingleton<WebAraci>();
builder.Services.AddSingleton<AgentAraclari>();
builder.Services.AddSingleton<AgentServisi>();

builder.Services.AddSingleton<BotBilgisi>();
builder.Services.AddSingleton<TelegramBotu>();
builder.Services.AddSingleton<KomutIsleyici>();
builder.Services.AddHostedService<TelegramArkaPlan>();

var app = builder.Build();

SqlHatalari.HataYakalayiciyiKur(app);
if (!app.Environment.IsDevelopment())
    app.UseHsts();

app.UseDefaultFiles();
// no-cache: tarayıcı dosyayı saklar ama her seferinde değişip değişmediğini sorar (değişmediyse 304).
// Yoksa güncellemeden sonra eski app.js ile yeni index.html karışabilir.
app.UseStaticFiles(new StaticFileOptions { OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache" });
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapGroup("/api").ApiUclariniEkle();
// Bilinmeyen /api adresi HTML değil JSON 404 dönsün.
app.Map("/api/{**yol}", () => Cevap.Hata("Böyle bir API adresi yok.", StatusCodes.Status404NotFound));

app.Run();

/// <summary>Testler WebApplicationFactory ile uygulamayı ayağa kaldırır.</summary>
public partial class Program;
