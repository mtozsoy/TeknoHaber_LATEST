# NewsAgent (TeknoHaber)

Teknoloji haberlerini RSS kaynaklarından toplayan, yapay zekâ agent'ıyla sorgulatan ve Telegram botundan da kullandıran bir Veritabanı Yönetim Sistemleri projesi.

- **Veritabanı:** SQL Server, `TeknoHaberDB`. 17 tablo (BCNF), indeksler, görünümler, saklı yordamlar, tetikleyiciler, transaction ve savepoint. İş kuralları veritabanındadır.
- **Uygulama:** C# / ASP.NET Core 10 (Dapper). Web API, web arayüzü, RSS toplayıcı, AI agent ve Telegram botu tek uygulamada çalışır.
- **Agent:** OpenAI uyumlu API ile araç çağırma. Önce Groq denenir, hata verirse Gemini'ye geçilir. Ücretsiz katman yeterlidir.

---

## Hızlı başlangıç

1. Veritabanını kurun: [Veritabanını kurma](#2-veritabanını-kurma).
2. Depo kökünde `.\baslat.ps1` çalıştırın, <http://localhost:5291> adresini açın.
3. Siteden kayıt olup hesabınızı yönetici yapın: [Yönetici hesabı](#5-yönetici-hesabı).

Gösterimden önce veritabanını örnek veriyle yeniden kurun (örnek haberlerin tarihleri kurulum anına göre verilir) ve Transaction Demo sayfasında 6 senaryonun BAŞARILI çıktığını kontrol edin.

---

## Depo yapısı

| Yol | İçerik |
|---|---|
| `sql/` | Veritabanı scriptleri (`00`–`11`). Kurulum, örnek veri, işlem sorguları; transaction, tetikleyici ve yordam testleri |
| `src/TeknoHaber.Api/` | Uygulama: web API, arayüz (`wwwroot/`), agent, Telegram botu, RSS toplayıcı |
| `tests/TeknoHaber.Tests/` | Veritabanı, API ve birim testleri (xUnit) |
| `docs/` | Gereksinimler, tasarım, E-R diyagramları, ilişkisel model, normalizasyon, kurulum |

Uygulamanın içi:

| Klasör | Görev |
|---|---|
| `Veri/` | Saklı yordam çağrıları ve sorgular (Dapper). Uygulama dış transaction açmaz; transaction'ları yordamlar yönetir |
| `Uclar/` | API uç noktaları (`/api/...`) |
| `Agent/` | LLM istemcisi (sağlayıcı yedeği), araçlar, internette arama, sayfa okuma (yerel ağ adreslerine erişim engelli) |
| `Telegram/` | Bot (long polling veya webhook) ve komutlar |
| `Toplayici/` | RSS/Atom okuma ve zamanlanmış tarama |
| `Guvenlik/` | Şifre özeti (PBKDF2-SHA256), giriş anahtarı (JWT) |
| `wwwroot/` | Web arayüzü (HTML + JS, derleme adımı yok) |

---

## 1. Gerekenler

- Windows, SQL Server 2022 Express (örnek adı `SQLEXPRESS`), Windows kimlik doğrulaması
- `sqlcmd` veya SQL Server Management Studio (SSMS)
- .NET SDK 10: <https://dotnet.microsoft.com/download>

## 2. Veritabanını kurma

> **Dikkat:** Bu komut, `TeknoHaberDB` adlı veritabanı varsa **siler** ve yeniden kurar.

`sql` klasöründe PowerShell açın:

```powershell
sqlcmd -S .\SQLEXPRESS -E -C -I -b -f 65001 -v VeritabaniAdi=TeknoHaberDB OrnekVeri=06_ornek_veri.sql -i 00_hepsini_calistir.sql
```

- `-f 65001` Türkçe karakterler, `-I` hesaplanmış sütun indeksleri, `-C` yerel sunucunun sertifikası için gereklidir.
- `OrnekVeri=06_ornek_veri.sql`: örnek haber ve kullanıcılarla kurar. Geliştirme ve sunum için kullanılır.
- `OrnekVeri=06_temel_veri.sql`: yalnız kategoriler, anahtar kelimeler ve gerçek RSS kaynakları. Canlı kurulum için kullanılır.

**Veritabanınız eskiden kurulduysa** ve silmek istemiyorsanız, yeni nesneleri veriye dokunmadan ekleyin:

```powershell
sqlcmd -S .\SQLEXPRESS -d TeknoHaberDB -E -C -I -b -f 65001 -i 10_mevcut_veritabanini_guncelle.sql
```

## 3. Uygulamayı çalıştırma

Depo kök dizininde:

```powershell
dotnet run --project src/TeknoHaber.Api
```

Agent ve Telegram dahil, anahtar dosyalarıyla çalıştırmak için:

```powershell
powershell -ExecutionPolicy Bypass -File .\baslat.ps1
```

Düz `dotnet run` bu dosyaları okumaz.

Tarayıcıda <http://localhost:5291> açılır. Uygulama varsayılan olarak `.\SQLEXPRESS` üzerindeki `TeknoHaberDB`'ye bağlanır (`src/TeknoHaber.Api/appsettings.json`).

Anahtar verilmeden de çalışır: haberler, profil, yönetim ve Transaction Demo sayfaları açılır, RSS toplayıcı dakikada bir haber çeker. Yalnız agent "API anahtarı ayarlanmamış" cevabını verir ve Telegram botu başlamaz.

## 4. Gizli ayarlar (API anahtarları, bot token'ı)

`baslat.ps1`, depo kökündeki `appsettings.Sunum.json` (Groq, Gemini) ve `appsettings.Yerel.json` (Telegram) dosyaları varsa anahtarları oradan okur. Bu dosyalar depoda yoktur ve `.gitignore` ile dışarıda tutulur; kendi anahtarlarınızla siz oluşturursunuz. Depo herkese açık olduğu için anahtarları hiçbir zaman commit etmeyin. Sırasıyla içerikleri:

```json
{ "Groq": { "ApiKey": "<groq anahtarı>" }, "Gemini": { "ApiKey": "<gemini anahtarı>" } }
```

```json
{ "Telegram": { "Token": "<BotFather'dan alınan token>" } }
```

Dosya oluşturmak istemezseniz `user-secrets` kullanın. Bu yolla girilen değerler Windows kullanıcı profilinde durur, depoya girmez. `src/TeknoHaber.Api` klasöründe:

```powershell
dotnet user-secrets set "Groq:ApiKey" "<groq anahtarı>"
```

```powershell
dotnet user-secrets set "Gemini:ApiKey" "<gemini anahtarı>"
```

```powershell
dotnet user-secrets set "Telegram:Token" "<BotFather'dan alınan token>"
```

```powershell
dotnet user-secrets set "Jwt:Anahtar" "<en az 32 karakterlik rastgele bir metin>"
```

| Ayar | Girilmezse |
|---|---|
| `Groq:ApiKey` / `Gemini:ApiKey` | Agent cevap vermez. Biri yeterlidir; ikisi de varsa biri hata verince diğerine geçilir |
| `Telegram:Token` | Bot başlamaz. Telegram Bağla sayfası kod üretir ama QR kodu ve bağlantı çıkmaz |
| `Jwt:Anahtar` | Her açılışta rastgele üretilir; uygulama yeniden başlayınca herkes yeniden giriş yapar |

Kontrol için <http://localhost:5291/api/durum> adresine bakın. Bu adres anahtarların girilip girilmediğini gösterir, değerlerini göstermez.

> Aynı bot token'ıyla iki bilgisayarda aynı anda uygulama çalıştırmayın: Telegram mesajları iki kopya arasında bölünür. Ekipte herkes kendi test botunu açabilir.

## 5. Yönetici hesabı

Siteden herkes normal kullanıcı olarak kayıt olur. Yönetim ve Transaction Demo sayfaları yalnız yöneticiye görünür. Kayıt olduktan sonra kendi hesabınızı bir kez SQL ile yönetici yapın, sonra çıkış yapıp tekrar girin:

```powershell
sqlcmd -S .\SQLEXPRESS -d TeknoHaberDB -E -C -I -b -Q "UPDATE dbo.Kullanici SET Rol = 'Admin' WHERE KullaniciAdi = N'kullanici_adiniz'"
```

Sonraki yöneticiler Yönetim > Kullanıcılar tablosundan atanır. Son aktif yönetici pasife alınamaz, yetkisi kaldırılamaz ve silinemez; bunu veritabanı engeller.

Örnek verideki kullanıcıların şifreleri rastgeledir, o hesaplarla giriş yapılamaz.

## 6. Sayfalar

| Sayfa | Kim | Ne yapar | Veritabanı karşılığı |
|---|---|---|---|
| Haber Akışı | Herkes | Arama, kategori filtresi, okunmamışlar, günün özeti, kaydetme | `sp_HaberAra`, `sp_OkunmamisHaberler`, `sp_GunlukOzet`, `sp_HaberOkundu` |
| Agent Sohbet | Herkes | Haberleri sorar, gerekirse internette arar | `Sohbet`, `Mesaj`, `AgentArastirma`, `AracCagrisi`, `sp_ArastirmaSonucKaydet` |
| Profil | Herkes | Bilgiler, şifre, ilgi alanları, kayıtlı haberler ve notları, hesabı silme | `Kullanici`, `KullaniciIlgiAlani`, `KayitliHaber`, `sp_KullaniciSil` |
| Telegram Bağla | Herkes | Kod ve QR ile web ve Telegram hesabını birleştirir | `sp_BaglamaKoduOlustur`, `sp_TelegramHesabiBagla` |
| Yönetim | Yönetici | Kaynaklar ("Şimdi tara"), kategoriler ve anahtar kelimeleri, istatistik, kullanıcılar, tarama geçmişi | `vw_KaynakSaglik`, `AnahtarKelime`, `sp_KategoriSil`, `sp_KategoriIstatistikleri`, `TaramaKaydi` |
| Transaction Demo | Yönetici | `sql/08_transaction_testleri.sql` senaryolarını canlı çalıştırır: COMMIT, ROLLBACK, SAVEPOINT | Dosyanın kendisi, aynı bağlantıda |

Telegram komutları: `/start`, `/bagla KOD`, `/son`, `/okunmamis`, `/kategori <ad>`, `/yeni`. Komut dışındaki her mesajı agent cevaplar.

## 7. Testler

Depo kök dizininde:

```powershell
dotnet test tests/TeknoHaber.Tests
```

Testler ayrı bir veritabanı (`TeknoHaberDB_Test`) kurar, `TeknoHaberDB`'ye dokunmaz. İnternete ve API anahtarına ihtiyaç duymaz. Kapsadıkları:

- yordamlar, tetikleyiciler ve transaction'lar,
- API uç noktaları (uygulama bellekte çalıştırılır),
- RSS okuma, yerel ağ adresi engeli, Telegram biçimi ve sağlayıcı yedeği.

## 8. Canlıya alma

Ayrıntılı anlatım: [docs/kurulum.md](docs/kurulum.md) > "Canlıya alma". Özet:

1. **Veritabanı:** Panelde boş bir SQL Server veritabanı oluşturun.
   - `00` ve `01` numaralı scriptleri **çalıştırmayın**, veritabanını silip baştan kurarlar.
   - SSMS'te sırayla şunları çalıştırın: `02_tablolar.sql` → `03_indeksler_gorunumler.sql` → `04_sakli_yordamlar.sql` → `05_tetikleyiciler.sql` → `06_temel_veri.sql`.
   - `06_ornek_veri.sql` canlıda çalıştırılmaz.
2. **Yayımlama:** `dotnet publish src/TeknoHaber.Api -c Release -o yayin` komutunu çalıştırın, `yayin` klasörünün içeriğini sitenin klasörüne yükleyin.
3. **Ortam değişkenleri** (panelde girilir):

   | Değişken | Değer |
   |---|---|
   | `ASPNETCORE_ENVIRONMENT` | `Production` |
   | `ConnectionStrings__TeknoHaber` | Panelin verdiği bağlantı dizesi |
   | `Jwt__Anahtar` | En az 32 karakter rastgele metin |
   | `Groq__ApiKey`, `Gemini__ApiKey` | Agent anahtarları |
   | `Telegram__Token` | Bot token'ı |
   | `Telegram__Mod` | `Webhook` |
   | `Telegram__WebhookAdresi` | Sitenin https adresi |
   | `Telegram__WebhookGizli` | Rastgele metin (harf, rakam, `_`, `-`) |
   | `Tarama__Mod` | `HariciTetik` |
   | `Tarama__CronAnahtari` | Rastgele metin |

4. **RSS tetiği:** <https://cron-job.org> üzerinde her 15 dakikada bir istek kurun:
   - Adres ve yöntem: `POST https://<site>/api/cron/tara`
   - Başlık: `X-Cron-Anahtari: <Tarama__CronAnahtari değeri>`
5. **Kontrol:** `https://<site>/api/durum`.

Paylaşımlı barındırmada uygulama boşta kalınca durdurulur. Bu yüzden canlıda zamanlayıcı yerine dış tetik (cron), Telegram'ı sürekli dinlemek (long polling) yerine webhook kullanılır.

---

## Belgeler

| Belge | İçerik |
|---|---|
| [docs/gereksinimler.md](docs/gereksinimler.md) | Gereksinimler ve ders gereksinimlerinin karşılığı |
| [docs/tasarim.md](docs/tasarim.md) | Mimari, API, agent, Telegram, sayfalar |
| [docs/iliskisel-model.md](docs/iliskisel-model.md), [docs/normalizasyon.md](docs/normalizasyon.md) | E-R'den ilişkisel modele dönüşüm, BCNF |
| [docs/er-kavramsal.png](docs/er-kavramsal.png), [docs/er-mantiksal.png](docs/er-mantiksal.png) | E-R diyagramları |
| [docs/kurulum.md](docs/kurulum.md) | Kurulum, gösterim sırası, canlıya alma, testler |
