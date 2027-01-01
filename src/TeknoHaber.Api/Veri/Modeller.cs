using System.Data;
using Dapper;

namespace TeknoHaber.Api.Veri;

// Sınıflar veritabanı sütun adlarını taşır; Dapper sütunları ada göre eşler.
// JSON'a camelCase yazılır: HaberID -> "haberID", KaynakAd -> "kaynakAd".

/// <summary>vw_HaberDetay satırı (sp_HaberAra ve sp_OkunmamisHaberler de bunu döndürür).</summary>
public class HaberKaydi
{
    public long HaberID { get; set; }
    public string Baslik { get; set; } = "";
    public string? Ozet { get; set; }
    public string Url { get; set; } = "";
    public string? GorselUrl { get; set; }
    public DateTime? YayinTarihi { get; set; }
    public DateTime EklenmeTarihi { get; set; }
    public int OkunmaSayisi { get; set; }
    public int KaynakID { get; set; }
    public string KaynakAd { get; set; } = "";
    public string KaynakDomain { get; set; } = "";
    public string? Kategoriler { get; set; }

    // Yalnız giriş yapmış kullanıcıya doldurulur.
    public bool Okundu { get; set; }
    public bool Kaydedildi { get; set; }
    public string? Notu { get; set; }
    public DateTime? KayitTarihi { get; set; }
}

internal sealed class HaberAramaSatiri : HaberKaydi
{
    public int ToplamSayi { get; set; }
}

public sealed record HaberSayfasi(int Toplam, int Sayfa, int SayfaBoyutu, IReadOnlyList<HaberKaydi> Haberler);

/// <summary>dbo.HaberListesiTipi tablo değerli parametresinin bir satırı.</summary>
public sealed record HaberGirdisi(
    string Baslik,
    string Url,
    string? Ozet = null,
    string? GorselUrl = null,
    DateTime? YayinTarihi = null,
    string? KaynakAd = null,
    string? KaynakDomain = null,
    string? KategoriSlug = null);

public static class HaberListesiTipi
{
    /// <summary>Listeyi dbo.HaberListesiTipi parametresine çevirir; Sira 1'den başlar.</summary>
    public static SqlMapper.ICustomQueryParameter Tvp(IEnumerable<HaberGirdisi> haberler)
    {
        var t = new DataTable();
        t.Columns.Add("Sira", typeof(int));
        t.Columns.Add("Baslik", typeof(string));
        t.Columns.Add("Ozet", typeof(string));
        t.Columns.Add("Url", typeof(string));
        t.Columns.Add("GorselUrl", typeof(string));
        t.Columns.Add("YayinTarihi", typeof(DateTime));
        t.Columns.Add("KaynakAd", typeof(string));
        t.Columns.Add("KaynakDomain", typeof(string));
        t.Columns.Add("KategoriSlug", typeof(string));
        var sira = 0;
        foreach (var h in haberler)
            t.Rows.Add(++sira, h.Baslik, (object?)h.Ozet ?? DBNull.Value, h.Url, (object?)h.GorselUrl ?? DBNull.Value,
                h.YayinTarihi is { } y ? y : DBNull.Value, (object?)h.KaynakAd ?? DBNull.Value,
                (object?)h.KaynakDomain ?? DBNull.Value, (object?)h.KategoriSlug ?? DBNull.Value);
        return t.AsTableValuedParameter("dbo.HaberListesiTipi");
    }
}

public sealed class KategoriKaydi
{
    public int KategoriID { get; set; }
    public string Ad { get; set; } = "";
    public string Slug { get; set; } = "";
    public string? Aciklama { get; set; }
    public int? UstKategoriID { get; set; }
    public int HaberSayisi { get; set; }
    public int Son24Saat { get; set; }
    public long ToplamOkunma { get; set; }
}

public sealed class AnahtarKelimeKaydi
{
    public int KelimeID { get; set; }
    public string Kelime { get; set; } = "";
    public decimal Agirlik { get; set; }
}

public sealed class KaynakKaydi
{
    public int KaynakID { get; set; }
    public string Ad { get; set; } = "";
    public string AnaDomain { get; set; } = "";
    public string? RssUrl { get; set; }
    public string KaynakTuru { get; set; } = "";
    public string Dil { get; set; } = "";
    public short TaramaAraligiDk { get; set; }
    public bool AktifMi { get; set; }
    public DateTime EklenmeTarihi { get; set; }
    public DateTime? SonTarama { get; set; }
    public string? SonDurum { get; set; }
    public int TaramaSayisi { get; set; }
    public decimal? BasariOrani { get; set; }
    public int HaberSayisi { get; set; }
}

public sealed class TaranacakKaynak
{
    public int KaynakID { get; set; }
    public string Ad { get; set; } = "";
    public string RssUrl { get; set; } = "";
    public string Dil { get; set; } = "";
}

public sealed class TaramaKaydi
{
    public long TaramaID { get; set; }
    public int KaynakID { get; set; }
    public string? KaynakAd { get; set; }
    public DateTime BaslangicZamani { get; set; }
    public DateTime? BitisZamani { get; set; }
    public string Durum { get; set; } = "";
    public int BulunanSayisi { get; set; }
    public int EklenenSayisi { get; set; }
    public int TekrarSayisi { get; set; }
    public int HataliSayisi { get; set; }
    public string? HataMesaji { get; set; }
}

public sealed class GirisBilgisi
{
    public int KullaniciID { get; set; }
    public string KullaniciAdi { get; set; } = "";
    public string Rol { get; set; } = "";
    public byte[] SifreHash { get; set; } = [];
    public byte[] SifreTuz { get; set; } = [];
}

public sealed class Profil
{
    public int KullaniciID { get; set; }
    public string KullaniciAdi { get; set; } = "";
    public string? Eposta { get; set; }
    public string? AdSoyad { get; set; }
    public string Rol { get; set; } = "";
    public DateTime KayitTarihi { get; set; }
    public bool TelegramBagli { get; set; }
}

public sealed class YonetimKullanicisi
{
    public int KullaniciID { get; set; }
    public string KullaniciAdi { get; set; } = "";
    public string? Eposta { get; set; }
    public string Rol { get; set; } = "";
    public bool AktifMi { get; set; }
    public DateTime KayitTarihi { get; set; }
    public bool WebHesabi { get; set; }
    public bool TelegramBagli { get; set; }
}

public sealed class TelegramBaglantisi
{
    public string? TelegramKullaniciAdi { get; set; }
    public DateTime BaglanmaTarihi { get; set; }
}

public sealed class SohbetKaydi
{
    public long SohbetID { get; set; }
    public string Kanal { get; set; } = "";
    public DateTime? SonMesajTarihi { get; set; }
    public DateTime BaslangicTarihi { get; set; }
    public string IlkMesaj { get; set; } = "";
}

public sealed class MesajKaydi
{
    public string Rol { get; set; } = "";
    public string Icerik { get; set; } = "";
    public DateTime GonderimTarihi { get; set; }
    public string? KullanilanModel { get; set; }
}

public sealed class ArastirmaKaydi
{
    public long ArastirmaID { get; set; }
    public long SohbetID { get; set; }
    public string Sorgu { get; set; } = "";
    public string Durum { get; set; } = "";
    public DateTime BaslangicZamani { get; set; }
    public DateTime? BitisZamani { get; set; }
    public string? KullanilanSaglayici { get; set; }
    public string? HataMesaji { get; set; }
}

public sealed class AracCagrisiKaydi
{
    public string AracAdi { get; set; } = "";
    public string? Parametreler { get; set; }
    public string? SonucOzeti { get; set; }
    public bool Basarili { get; set; }
    public DateTime Zaman { get; set; }
}

public sealed class ArastirmaSonucu
{
    public byte Sira { get; set; }
    public long HaberID { get; set; }
    public string Baslik { get; set; } = "";
    public string Url { get; set; } = "";
    public string KaynakAd { get; set; } = "";
}

public sealed class GunlukOzetSatiri
{
    public string Kategori { get; set; } = "";
    public long Sira { get; set; }
    public string Baslik { get; set; } = "";
    public string Url { get; set; } = "";
    public int OkunmaSayisi { get; set; }
}

public sealed class KategoriIstatistigi
{
    public string Kategori { get; set; } = "";
    public int HaberSayisi { get; set; }
    public long Sira { get; set; }
}
