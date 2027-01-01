using System.Data;
using System.Text.Json;
using Dapper;

namespace TeknoHaber.Api.Veri;

/// <summary>Kullanıcı, profil, ilgi alanı ve Telegram bağlantısı işlemleri.</summary>
public sealed class KullaniciVerisi(VeriTabani db)
{
    // ---------- kayıt ve giriş ----------

    // Kayıt için yordam yok: tek tabloya tek satır. Kullanıcı adı ve e-posta tekilliğini UNIQUE kısıt ve
    // filtreli tekil indeks sağlar (aynı anda iki kayıt gelirse ikincisi 2627/2601 alır, API 409 döner).
    // Veritabanının Türkçe sıralamasında I ile i farklı harftir; "ALI" ile "ali" ayrı hesap olmasın diye ayrıca bakılır.
    /// <summary>Yeni kullanıcının numarası; ad veya e-posta alınmışsa 0.</summary>
    public Task<int> Kaydet(string kullaniciAdi, string? eposta, byte[] ozet, byte[] tuz) =>
        db.Deger<int>(
            """
            INSERT dbo.Kullanici (KullaniciAdi, Eposta, SifreHash, SifreTuz) OUTPUT inserted.KullaniciID
            SELECT @kullaniciAdi, @eposta, @ozet, @tuz
            WHERE NOT EXISTS (SELECT 1 FROM dbo.Kullanici
                              WHERE KullaniciAdi COLLATE Latin1_General_100_CI_AS = @kullaniciAdi
                                 OR Eposta COLLATE Latin1_General_100_CI_AS = @eposta)
            """, new { kullaniciAdi, eposta, ozet, tuz });

    // Kullanıcı adı veya e-postayla giriş. Şifresi olmayan (yalnız Telegram) ve pasif kullanıcı giremez.
    // I/i farkı yok sayılır; eskiden yalnız bu harfle ayrılan iki hesap açıldıysa birebir aynı yazılan seçilir.
    public Task<GirisBilgisi?> GirisBilgisi(string adVeyaEposta) =>
        db.Tek<GirisBilgisi>(
            """
            SELECT TOP (1) KullaniciID, KullaniciAdi, Rol, SifreHash, SifreTuz
            FROM dbo.Kullanici
            WHERE SifreHash IS NOT NULL AND AktifMi = 1
              AND (KullaniciAdi = @adVeyaEposta OR Eposta = @adVeyaEposta
                   OR KullaniciAdi COLLATE Latin1_General_100_CI_AS = @adVeyaEposta
                   OR Eposta COLLATE Latin1_General_100_CI_AS = @adVeyaEposta)
            ORDER BY CASE WHEN @adVeyaEposta COLLATE Latin1_General_100_BIN2 IN (KullaniciAdi, Eposta) THEN 0
                          WHEN KullaniciAdi = @adVeyaEposta OR Eposta = @adVeyaEposta THEN 1
                          ELSE 2 END, KullaniciID
            """, new { adVeyaEposta });

    public Task<GirisBilgisi?> SifreBilgisi(int kullaniciId) =>
        db.Tek<GirisBilgisi>(
            "SELECT KullaniciID, KullaniciAdi, Rol, SifreHash, SifreTuz FROM dbo.Kullanici WHERE KullaniciID = @kullaniciId AND SifreHash IS NOT NULL",
            new { kullaniciId });

    /// <summary>Token doğrulanırken çağrılır: kullanıcı hâlâ var ve aktif mi, rolü ve şifresi değişti mi?</summary>
    public Task<GirisBilgisi?> OturumBilgisi(int kullaniciId) =>
        db.Tek<GirisBilgisi>(
            """
            SELECT KullaniciID, KullaniciAdi, Rol, SifreHash, SifreTuz
            FROM dbo.Kullanici WHERE KullaniciID = @kullaniciId AND AktifMi = 1 AND SifreHash IS NOT NULL
            """, new { kullaniciId });

    // ---------- profil ----------

    public Task<Profil?> Profil(int kullaniciId) =>
        db.Tek<Profil>(
            """
            SELECT k.KullaniciID, k.KullaniciAdi, k.Eposta, k.AdSoyad, k.Rol, k.KayitTarihi,
                   CAST(IIF(t.TelegramChatID IS NULL, 0, 1) AS BIT) AS TelegramBagli
            FROM dbo.Kullanici k
            LEFT JOIN dbo.TelegramHesap t ON t.KullaniciID = k.KullaniciID
            WHERE k.KullaniciID = @kullaniciId
            """, new { kullaniciId });

    /// <summary>Dönüş 0 ise e-posta başka bir hesapta (I/i farkı yok sayılır).</summary>
    public Task<int> ProfilGuncelle(int kullaniciId, string? adSoyad, string? eposta) =>
        db.Calistir(
            """
            UPDATE dbo.Kullanici SET AdSoyad = @adSoyad, Eposta = @eposta
            WHERE KullaniciID = @kullaniciId
              AND NOT EXISTS (SELECT 1 FROM dbo.Kullanici d
                              WHERE d.KullaniciID <> @kullaniciId AND d.Eposta COLLATE Latin1_General_100_CI_AS = @eposta)
            """, new { kullaniciId, adSoyad, eposta });

    public Task SifreGuncelle(int kullaniciId, byte[] ozet, byte[] tuz) =>
        db.Calistir("UPDATE dbo.Kullanici SET SifreHash = @ozet, SifreTuz = @tuz WHERE KullaniciID = @kullaniciId",
            new { kullaniciId, ozet, tuz });

    /// <summary>Kullanıcıyı bütün verisiyle siler; son aktif yöneticiyi yordam korur (50015).</summary>
    public Task Sil(int kullaniciId) => db.Yordam("dbo.sp_KullaniciSil", new { KullaniciID = kullaniciId });

    // ---------- ilgi alanları ----------

    public Task<List<int>> IlgiAlanlari(int kullaniciId) =>
        db.Sorgu<int>("SELECT KategoriID FROM dbo.KullaniciIlgiAlani WHERE KullaniciID = @kullaniciId ORDER BY KategoriID",
            new { kullaniciId });

    /// <summary>İlgi alanlarını verilen listeyle değiştirir; tek transaction, olmayan kategori sessizce atlanır.</summary>
    public Task IlgiAlanlariniAyarla(int kullaniciId, IReadOnlyCollection<int> kategoriIdleri) =>
        db.Calistir(
            """
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            DELETE dbo.KullaniciIlgiAlani
            WHERE KullaniciID = @kullaniciId AND KategoriID NOT IN (SELECT CAST(value AS INT) FROM OPENJSON(@liste));
            INSERT dbo.KullaniciIlgiAlani (KullaniciID, KategoriID)
            SELECT @kullaniciId, k.KategoriID
            FROM dbo.Kategori k
            WHERE k.KategoriID IN (SELECT CAST(value AS INT) FROM OPENJSON(@liste))
              AND NOT EXISTS (SELECT 1 FROM dbo.KullaniciIlgiAlani i WHERE i.KullaniciID = @kullaniciId AND i.KategoriID = k.KategoriID);
            COMMIT TRANSACTION;
            """, new { kullaniciId, liste = JsonSerializer.Serialize(kategoriIdleri) });

    // ---------- Telegram ----------

    public Task<TelegramBaglantisi?> TelegramBaglantisi(int kullaniciId) =>
        db.Tek<TelegramBaglantisi>(
            "SELECT TelegramKullaniciAdi, BaglanmaTarihi FROM dbo.TelegramHesap WHERE KullaniciID = @kullaniciId",
            new { kullaniciId });

    /// <summary>10 dakika geçerli, 8 karakterlik bağlama kodu (sp_BaglamaKoduOlustur üretir).</summary>
    public async Task<(string Kod, DateTime SonKullanma)> BaglamaKoduOlustur(int kullaniciId)
    {
        var p = new DynamicParameters(new { KullaniciID = kullaniciId });
        p.Add("Kod", dbType: DbType.AnsiStringFixedLength, size: 8, direction: ParameterDirection.Output);
        p.Add("SonKullanma", dbType: DbType.DateTime2, direction: ParameterDirection.Output);
        await db.Yordam("dbo.sp_BaglamaKoduOlustur", p);
        return (p.Get<string>("Kod"), p.Get<DateTime>("SonKullanma"));
    }

    /// <summary>Kodu doğrular ve hesapları bağlar ya da birleştirir. Sonuç: Baglandi, Birlestirildi, ZatenBagli.</summary>
    public async Task<string> TelegramHesabiBagla(long chatId, string kod, string? telegramKullaniciAdi)
    {
        var p = new DynamicParameters(new { ChatID = chatId, Kod = kod, TelegramKullaniciAdi = telegramKullaniciAdi });
        p.Add("Sonuc", dbType: DbType.AnsiString, size: 15, direction: ParameterDirection.Output);
        await db.Yordam("dbo.sp_TelegramHesabiBagla", p);
        return p.Get<string>("Sonuc");
    }

    public Task TelegramBaglantisiniKaldir(int kullaniciId) =>
        db.Yordam("dbo.sp_TelegramBaglantisiniKaldir", new { KullaniciID = kullaniciId });

    /// <summary>Bu Telegram hesabının kullanıcısı yönetici tarafından pasife alındı mı?</summary>
    public Task<bool> TelegramPasifMi(long chatId) =>
        db.Deger<bool>(
            """
            SELECT CAST(IIF(EXISTS (SELECT 1 FROM dbo.TelegramHesap t JOIN dbo.Kullanici k ON k.KullaniciID = t.KullaniciID
                                    WHERE t.TelegramChatID = @chatId AND k.AktifMi = 0), 1, 0) AS BIT)
            """, new { chatId });

    /// <summary>Telegram sohbet kimliğinin kullanıcısı; yoksa kullanıcı ve Telegram hesabı birlikte oluşur.</summary>
    public async Task<int> TelegramKullanicisi(long chatId, string? telegramKullaniciAdi)
    {
        var p = new DynamicParameters(new { ChatID = chatId, TelegramKullaniciAdi = telegramKullaniciAdi });
        p.Add("KullaniciID", dbType: DbType.Int32, direction: ParameterDirection.Output);
        await db.Yordam("dbo.sp_TelegramKullaniciGetirVeyaOlustur", p);
        return p.Get<int>("KullaniciID");
    }

    // ---------- yönetim ----------

    public Task<List<YonetimKullanicisi>> Liste() =>
        db.Sorgu<YonetimKullanicisi>(
            """
            SELECT k.KullaniciID, k.KullaniciAdi, k.Eposta, k.Rol, k.AktifMi, k.KayitTarihi,
                   CAST(IIF(k.SifreHash IS NULL, 0, 1) AS BIT) AS WebHesabi,
                   CAST(IIF(t.TelegramChatID IS NULL, 0, 1) AS BIT) AS TelegramBagli
            FROM dbo.Kullanici k
            LEFT JOIN dbo.TelegramHesap t ON t.KullaniciID = k.KullaniciID
            ORDER BY k.KullaniciID
            """);

    /// <summary>Rol ve aktiflik değişikliği; son aktif yöneticiyi tetikleyici korur (50015).</summary>
    public Task<int> YetkiGuncelle(int kullaniciId, string rol, bool aktifMi) =>
        db.Calistir("UPDATE dbo.Kullanici SET Rol = @rol, AktifMi = @aktifMi WHERE KullaniciID = @kullaniciId",
            new { kullaniciId, rol, aktifMi });
}
