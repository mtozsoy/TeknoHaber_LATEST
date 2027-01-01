using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;

namespace TeknoHaber.Tests;

/// <summary>Her testten önce tabloları boşaltır ve kısa veri ekleme metotları sunar.</summary>
[Collection("Veritabani")]
public abstract class TestBase : IDisposable
{
    // FK sırası: önce çocuk tablolar.
    private static readonly string[] SilmeSirasi =
    [
        "AracCagrisi", "ArastirmaSonuc", "AgentArastirma", "Mesaj", "Sohbet", "OkumaGecmisi", "KayitliHaber",
        "KullaniciIlgiAlani", "HesapBaglamaKodu", "TelegramHesap", "Kullanici", "HaberKategori", "Haber",
        "TaramaKaydi", "Kaynak", "AnahtarKelime",
    ];

    protected SqlConnection Baglanti { get; } = new(VeritabaniFixture.BaglantiDizesi);

    protected TestBase()
    {
        Baglanti.Open();
        foreach (var tablo in SilmeSirasi)
            Baglanti.Execute($"DELETE FROM dbo.{tablo}");
        Baglanti.Execute("UPDATE dbo.Kategori SET UstKategoriID = NULL; DELETE FROM dbo.Kategori;");
    }

    public void Dispose() => Baglanti.Dispose();

    protected int Say(string tablo) => Baglanti.ExecuteScalar<int>($"SELECT COUNT(*) FROM dbo.{tablo}");

    protected int KullaniciEkle(string ad, bool sifreli = true, string rol = "Kullanici") =>
        Baglanti.ExecuteScalar<int>(
            """
            INSERT dbo.Kullanici (KullaniciAdi, Eposta, SifreHash, SifreTuz, Rol) OUTPUT inserted.KullaniciID
            VALUES (@ad, IIF(@sifreli = 1, @ad + N'@ornek.test', NULL),
                    IIF(@sifreli = 1, 0x01, NULL), IIF(@sifreli = 1, 0x02, NULL), @rol)
            """, new { ad, sifreli, rol });

    protected int KaynakEkle(string domain) =>
        Baglanti.ExecuteScalar<int>(
            """
            INSERT dbo.Kaynak (Ad, AnaDomain, RssUrl, KaynakTuru) OUTPUT inserted.KaynakID
            VALUES (@domain, @domain, 'https://' + @domain + '/rss', 'RSS')
            """, new { domain });

    protected int KategoriEkle(string slug, params (string kelime, decimal agirlik)[] kelimeler)
    {
        var id = Baglanti.ExecuteScalar<int>(
            "INSERT dbo.Kategori (Ad, Slug) OUTPUT inserted.KategoriID VALUES (@slug, @slug)", new { slug });
        foreach (var (kelime, agirlik) in kelimeler)
            Baglanti.Execute("INSERT dbo.AnahtarKelime (KategoriID, Kelime, Agirlik) VALUES (@id, @kelime, @agirlik)",
                new { id, kelime, agirlik });
        return id;
    }

    protected long HaberEkle(int kaynakId, string baslik, string url) =>
        Baglanti.ExecuteScalar<long>(
            """
            INSERT dbo.Haber (KaynakID, Baslik, Url, EklemeYolu) OUTPUT inserted.HaberID
            VALUES (@kaynakId, @baslik, @url, 'Manuel')
            """, new { kaynakId, baslik, url });

    protected long SohbetEkle(int kullaniciId, string kanal = "Web") =>
        Baglanti.ExecuteScalar<long>(
            "INSERT dbo.Sohbet (KullaniciID, Kanal) OUTPUT inserted.SohbetID VALUES (@kullaniciId, @kanal)",
            new { kullaniciId, kanal });

    /// <summary>dbo.HaberListesiTipi ile aynı sütunlara sahip tablo; Sira 1'den başlar.</summary>
    protected static DataTable HaberListesi(params (string baslik, string url)[] satirlar)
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
        for (var i = 0; i < satirlar.Length; i++)
            t.Rows.Add(i + 1, satirlar[i].baslik, null, satirlar[i].url, null, null, "Ornek", "Ornek.test", null);
        return t;
    }

    protected static int HataNo(Action islem) => Assert.Throws<SqlException>(islem).Number;

    protected void Calistir(string yordam, object parametreler) =>
        Baglanti.Execute(yordam, parametreler, commandType: CommandType.StoredProcedure);
}
