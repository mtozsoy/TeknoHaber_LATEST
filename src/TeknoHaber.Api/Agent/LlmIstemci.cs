using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TeknoHaber.Api.Agent;

public sealed record LlmSaglayici(string Ad, string Adres, string Model, string Anahtar);

public sealed class LlmHatasi(string mesaj, Exception? ic = null) : Exception(mesaj, ic);

/// <summary>
/// OpenAI uyumlu /chat/completions istemcisi; Gemini ve Groq aynı biçimi kabul eder.
/// Sağlayıcılar Agent:Saglayicilar sırasıyla denenir; anahtarı olmayan atlanır.
/// Anahtarlar: Groq:ApiKey, Gemini:ApiKey (user-secrets veya ortam değişkeni Groq__ApiKey).
/// </summary>
public sealed class LlmIstemci(IHttpClientFactory httpFabrikasi, IConfiguration ayarlar)
{
    public const string HttpIstemciAdi = "llm";
    private static readonly TimeSpan ToplamSure = TimeSpan.FromSeconds(60);

    public IReadOnlyList<LlmSaglayici> Saglayicilar()
    {
        var liste = new List<LlmSaglayici>();
        foreach (var b in ayarlar.GetSection("Agent:Saglayicilar").GetChildren())
        {
            var ad = b["Ad"];
            var adres = b["Adres"];
            var model = b["Model"];
            if (string.IsNullOrWhiteSpace(ad) || string.IsNullOrWhiteSpace(adres) || string.IsNullOrWhiteSpace(model)) continue;
            var anahtar = ayarlar[$"{ad}:ApiKey"];
            if (!string.IsNullOrWhiteSpace(anahtar))
                liste.Add(new LlmSaglayici(ad, adres, model, anahtar.Trim()));
        }
        return liste;
    }

    /// <summary>Modelin cevap mesajını döner. Her türlü hata LlmHatasi olur; çağıran yedeğe geçer.</summary>
    public async Task<JsonObject> Gonder(LlmSaglayici s, JsonArray mesajlar, JsonArray araclar, bool aracKullanabilir,
        CancellationToken iptal)
    {
        var govde = new JsonObject
        {
            ["model"] = s.Model,
            ["messages"] = mesajlar.DeepClone(),
            ["tools"] = araclar.DeepClone(),
            ["tool_choice"] = aracKullanabilir ? "auto" : "none",
        };
        using var istek = new HttpRequestMessage(HttpMethod.Post, s.Adres.TrimEnd('/') + "/chat/completions")
        {
            Content = new StringContent(govde.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        istek.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s.Anahtar);

        using var sure = CancellationTokenSource.CreateLinkedTokenSource(iptal);
        sure.CancelAfter(ToplamSure);
        try
        {
            using var cevap = await httpFabrikasi.CreateClient(HttpIstemciAdi).SendAsync(istek, sure.Token);
            var metin = await cevap.Content.ReadAsStringAsync(sure.Token);
            if (!cevap.IsSuccessStatusCode)
                throw new LlmHatasi($"{s.Ad} {(int)cevap.StatusCode}: {Kisalt(metin, 300)}");

            var secenekler = JsonNode.Parse(metin)?["choices"] as JsonArray;
            if (secenekler is not { Count: > 0 } || secenekler[0]?["message"] is not JsonObject mesaj)
                throw new LlmHatasi($"{s.Ad}: beklenmeyen cevap");
            return (JsonObject)mesaj.DeepClone();
        }
        catch (LlmHatasi) { throw; }
        catch (OperationCanceledException e) when (!iptal.IsCancellationRequested)
        {
            throw new LlmHatasi($"{s.Ad}: {ToplamSure.TotalSeconds:0} saniyede cevap gelmedi", e);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException)
        {
            throw new LlmHatasi($"{s.Ad}: {e.Message}", e);
        }
    }

    private static string Kisalt(string metin, int sinir) => metin.Length <= sinir ? metin : metin[..sinir];
}
