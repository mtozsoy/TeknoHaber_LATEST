using TeknoHaber.Api.Veri;

namespace TeknoHaber.Api.Toplayici;

public sealed record TaramaOzeti(int KaynakID, string KaynakAd, bool Basarili, int Bulunan, int Eklenen, int Tekrar, int Hatali,
    string? Hata, bool PasifeAlindi);

/// <summary>
/// RSS kaynaklarını tarar. Okuma ve adres temizliği burada; tekrar ayıklama ve kategorileme SQL'de (sp_TaramaKaydet).
/// Üç yerden çağrılır: iç zamanlayıcı (yerel), /api/cron/tara (canlı, cron-job.org) ve yöneticinin "şimdi tara" düğmesi.
/// </summary>
public sealed class TaramaServisi(KaynakVerisi kaynaklar, IHttpClientFactory httpFabrikasi, IConfiguration ayarlar,
    ILogger<TaramaServisi> log)
{
    public const string HttpIstemciAdi = "rss";
    private const int MaksBoyut = 10 * 1024 * 1024;

    // Aynı anda tek tarama turu (zamanlayıcı ile cron çakışmasın).
    private static readonly SemaphoreSlim TurKilidi = new(1, 1);

    /// <summary>Zamanı gelen kaynakları tarar (en fazla Tarama:TurBasinaKaynak). Başka tur sürüyorsa hemen döner.</summary>
    public async Task<IReadOnlyList<TaramaOzeti>> TurCalistir(CancellationToken iptal)
    {
        if (!await TurKilidi.WaitAsync(0, iptal))
            return [];
        try
        {
            var sonuclar = new List<TaramaOzeti>();
            var enFazla = Math.Clamp(ayarlar.GetValue("Tarama:TurBasinaKaynak", 10), 1, 50);
            foreach (var k in await kaynaklar.Taranacaklar(enFazla))
            {
                iptal.ThrowIfCancellationRequested();
                sonuclar.Add(await Tara(k, iptal));
            }
            return sonuclar;
        }
        finally
        {
            TurKilidi.Release();
        }
    }

    public async Task<TaramaOzeti> Tara(TaranacakKaynak kaynak, CancellationToken iptal)
    {
        List<HaberGirdisi> haberler;
        try
        {
            var istemci = httpFabrikasi.CreateClient(HttpIstemciAdi);
            using var cevap = await istemci.GetAsync(kaynak.RssUrl, HttpCompletionOption.ResponseHeadersRead, iptal);
            cevap.EnsureSuccessStatusCode();
            if (cevap.Content.Headers.ContentLength > MaksBoyut)
                throw new InvalidDataException("Besleme çok büyük.");
            var veri = await SinirliOku(cevap, iptal);
            haberler = RssOkuyucu.Oku(veri);
            if (haberler.Count == 0)
                throw new InvalidDataException("Beslemede haber bulunamadı.");
        }
        catch (Exception e) when (e is not OperationCanceledException || !iptal.IsCancellationRequested)
        {
            // Beslemeye ulaşılamadı: hata kaydı; üst üste 3 hatada yordam kaynağı pasife alır.
            log.LogWarning("{Kaynak} taranamadı: {Hata}", kaynak.Ad, e.Message);
            var pasif = await kaynaklar.TaramaHatasiKaydet(kaynak.KaynakID, e.Message);
            return new TaramaOzeti(kaynak.KaynakID, kaynak.Ad, false, 0, 0, 0, 0, e.Message, pasif);
        }

        try
        {
            var t = await kaynaklar.TaramaKaydet(kaynak.KaynakID, haberler);
            log.LogInformation("{Kaynak}: {Bulunan} haber okundu, {Eklenen} yeni", kaynak.Ad, t.BulunanSayisi, t.EklenenSayisi);
            return new TaramaOzeti(kaynak.KaynakID, kaynak.Ad, true, t.BulunanSayisi, t.EklenenSayisi, t.TekrarSayisi,
                t.HataliSayisi, t.HataMesaji, false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Yordam bütün taramayı geri aldı ve 'Hata' kaydını kendisi yazdı.
            log.LogError(e, "{Kaynak} taraması kaydedilemedi", kaynak.Ad);
            return new TaramaOzeti(kaynak.KaynakID, kaynak.Ad, false, haberler.Count, 0, 0, 0, e.Message, false);
        }
    }

    private static async Task<byte[]> SinirliOku(HttpResponseMessage cevap, CancellationToken iptal)
    {
        await using var akis = await cevap.Content.ReadAsStreamAsync(iptal);
        using var tampon = new MemoryStream();
        var parca = new byte[81920];
        int okunan;
        while ((okunan = await akis.ReadAsync(parca, iptal)) > 0)
        {
            tampon.Write(parca, 0, okunan);
            if (tampon.Length > MaksBoyut)
                throw new InvalidDataException("Besleme çok büyük.");
        }
        return tampon.ToArray();
    }
}

/// <summary>
/// Tarama:Mod = IcZamanlayici iken dakikada bir uyanıp zamanı gelen kaynakları tarar.
/// Canlıda (HariciTetik) ücretsiz hosting uygulamayı uyutabildiği için tetik dışarıdan gelir: POST /api/cron/tara.
/// </summary>
public sealed class ToplayiciArkaPlan(IServiceScopeFactory kapsamlar, IConfiguration ayarlar, ILogger<ToplayiciArkaPlan> log)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken iptal)
    {
        var mod = ayarlar["Tarama:Mod"] ?? "IcZamanlayici";
        if (!mod.Equals("IcZamanlayici", StringComparison.OrdinalIgnoreCase))
        {
            log.LogInformation("Toplayıcı iç zamanlayıcısı kapalı (Tarama:Mod = {Mod}).", mod);
            return;
        }

        await Task.Delay(TimeSpan.FromSeconds(5), iptal);   // uygulama açılışı bitsin
        while (!iptal.IsCancellationRequested)
        {
            try
            {
                await using var kapsam = kapsamlar.CreateAsyncScope();
                await kapsam.ServiceProvider.GetRequiredService<TaramaServisi>().TurCalistir(iptal);
            }
            catch (OperationCanceledException) when (iptal.IsCancellationRequested)
            {
                break;
            }
            catch (Exception e)
            {
                // ör. veritabanı kapalı: bir sonraki dakika tekrar denenir
                log.LogError("Tarama turu yapılamadı: {Hata}", e.Message);
            }
            await Task.Delay(TimeSpan.FromMinutes(1), iptal);
        }
    }
}
