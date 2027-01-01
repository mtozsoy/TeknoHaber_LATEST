using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;

namespace TeknoHaber.Tests;

public class TaramaTestleri : TestBase
{
    private readonly int _kaynak;

    public TaramaTestleri()
    {
        _kaynak = KaynakEkle("a.com");
        KategoriEkle("diger");
    }

    private record Kayit(string Durum, DateTime? BitisZamani, int BulunanSayisi, int EklenenSayisi, int TekrarSayisi,
        int HataliSayisi, string? HataMesaji);

    private Kayit Tara(DataTable haberler, int? kaynak = null)
    {
        var p = new DynamicParameters(new
        {
            KaynakID = kaynak ?? _kaynak, Haberler = haberler.AsTableValuedParameter("dbo.HaberListesiTipi"),
        });
        p.Add("TaramaID", dbType: DbType.Int64, direction: ParameterDirection.Output);
        Calistir("dbo.sp_TaramaKaydet", p);
        return Baglanti.QuerySingle<Kayit>(
            """
            SELECT Durum, BitisZamani, BulunanSayisi, EklenenSayisi, TekrarSayisi, HataliSayisi, HataMesaji
            FROM dbo.TaramaKaydi WHERE TaramaID = @id
            """, new { id = p.Get<long>("TaramaID") });
    }

    private bool HataKaydet()
    {
        var p = new DynamicParameters(new { KaynakID = _kaynak, HataMesaji = "zaman aşımı" });
        p.Add("PasifeAlindi", dbType: DbType.Boolean, direction: ParameterDirection.Output);
        Calistir("dbo.sp_TaramaHataKaydet", p);
        return p.Get<bool>("PasifeAlindi");
    }

    private bool AktifMi() =>
        Baglanti.ExecuteScalar<bool>("SELECT AktifMi FROM dbo.Kaynak WHERE KaynakID = @_kaynak", new { _kaynak });

    private static DataTable Bes() => HaberListesi(
        Enumerable.Range(1, 5).Select(i => ($"Haber {i}", $"https://a.com/{i}")).ToArray());

    [Fact]
    public void BesHaberEklenir()
    {
        var k = Tara(Bes());
        Assert.Equal(("Basarili", 5, 5, 0, 0), (k.Durum, k.BulunanSayisi, k.EklenenSayisi, k.TekrarSayisi, k.HataliSayisi));
        Assert.NotNull(k.BitisZamani);
        Assert.Equal(5, Say("Haber"));
    }

    [Fact]
    public void TekrarlarSayilir()
    {
        Tara(Bes());
        var k = Tara(Bes());
        Assert.Equal((0, 5), (k.EklenenSayisi, k.TekrarSayisi));
        Assert.Equal(5, Say("Haber"));
    }

    [Fact]
    public void BozukSatirDigerleriniEtkilemez()
    {
        var k = Tara(HaberListesi(("Bir", "https://a.com/1"), ("İki", "ftp://a.com/2"), ("Üç", "https://a.com/3")));
        Assert.Equal(("Basarili", 3, 2, 1), (k.Durum, k.BulunanSayisi, k.EklenenSayisi, k.HataliSayisi));
        Assert.Contains("CK_Haber_Url", k.HataMesaji);
        Assert.Equal(["Bir", "Üç"], Baglanti.Query<string>("SELECT Baslik FROM dbo.Haber ORDER BY HaberID"));
    }

    [Fact]
    public void BosListeBasariliKapanir() => Assert.Equal(("Basarili", 0), (Tara(Bes().Clone()).Durum, Say("Haber")));

    // Kilit sırası olmadan paralel taramalar birbirini deadlock'a (1205) düşürüyordu.
    [Fact]
    public async Task ParalelTaramalarBirbiriniBozmaz()
    {
        const int oturum = 3, tur = 8, adet = 30;
        var kaynaklar = Enumerable.Range(1, oturum).Select(i => KaynakEkle($"p{i}.com")).ToArray();
        await Task.WhenAll(kaynaklar.Select((kaynak, o) => Task.Run(() =>
        {
            using var baglanti = new SqlConnection(VeritabaniFixture.BaglantiDizesi);
            for (var t = 0; t < tur; t++)
            {
                var p = new DynamicParameters(new
                {
                    KaynakID = kaynak,
                    Haberler = HaberListesi(Enumerable.Range(1, adet)
                        .Select(i => ($"Haber {o}-{t}-{i}", $"https://p{o}.com/{t}/{i}")).ToArray())
                        .AsTableValuedParameter("dbo.HaberListesiTipi"),
                });
                p.Add("TaramaID", dbType: DbType.Int64, direction: ParameterDirection.Output);
                baglanti.Execute("dbo.sp_TaramaKaydet", p, commandType: CommandType.StoredProcedure);
            }
        })));
        Assert.Equal(oturum * tur * adet, Say("Haber"));
    }

    [Fact]
    public void OlmayanKaynakReddedilir() => Assert.Equal(50002, HataNo(() => Tara(Bes(), kaynak: -1)));

    [Fact]
    public void UcuncuArdisikHatadaPasifeAlinir()
    {
        Assert.False(HataKaydet());
        Assert.False(HataKaydet());
        Assert.True(HataKaydet());
        Assert.False(AktifMi());
    }

    [Fact]
    public void AradaBasariVarsaPasifeAlinmaz()
    {
        HataKaydet();
        HataKaydet();
        Tara(Bes());
        Assert.False(HataKaydet());
        Assert.True(AktifMi());
    }
}
