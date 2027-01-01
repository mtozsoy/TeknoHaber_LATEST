using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;

namespace TeknoHaber.Api.Veri;

/// <summary>
/// Bağlantı üretir. Her çağrı kendi bağlantısını açıp kapatır (havuzdan gelir).
/// Autocommit açıktır: transaction'ları saklı yordamlar kendisi yönetir; C# tarafı dışarıda transaction açmaz,
/// yoksa yordamın içindeki ROLLBACK dıştakini de geri alırdı.
/// </summary>
public sealed class VeriTabani(IConfiguration ayarlar)
{
    private readonly string _dize = ayarlar.GetConnectionString("TeknoHaber")
        ?? throw new InvalidOperationException("ConnectionStrings:TeknoHaber ayarı yok.");

    // Dapper tarihleri DATETIME olarak gönderir, o da 1753'ten öncesini kabul etmez. Sütunlar zaten DATETIME2.
    static VeriTabani() => SqlMapper.AddTypeMap(typeof(DateTime), DbType.DateTime2);

    public SqlConnection Baglanti() => new(_dize);

    /// <summary>Saklı yordam çalıştırır (dönen satır yok).</summary>
    public async Task Yordam(string ad, object? parametreler = null, int zamanAsimiSn = 30)
    {
        await using var b = Baglanti();
        await b.ExecuteAsync(ad, parametreler, commandType: CommandType.StoredProcedure, commandTimeout: zamanAsimiSn);
    }

    public async Task<List<T>> YordamListe<T>(string ad, object? parametreler = null)
    {
        await using var b = Baglanti();
        return (await b.QueryAsync<T>(ad, parametreler, commandType: CommandType.StoredProcedure)).AsList();
    }

    public async Task<List<T>> Sorgu<T>(string sql, object? parametreler = null)
    {
        await using var b = Baglanti();
        return (await b.QueryAsync<T>(sql, parametreler)).AsList();
    }

    public async Task<T?> Tek<T>(string sql, object? parametreler = null)
    {
        await using var b = Baglanti();
        return await b.QuerySingleOrDefaultAsync<T>(sql, parametreler);
    }

    public async Task<int> Calistir(string sql, object? parametreler = null)
    {
        await using var b = Baglanti();
        return await b.ExecuteAsync(sql, parametreler);
    }

    public async Task<T?> Deger<T>(string sql, object? parametreler = null)
    {
        await using var b = Baglanti();
        return await b.ExecuteScalarAsync<T>(sql, parametreler);
    }
}
