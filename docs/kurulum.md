# Kurulum ve gösterim

## Gerekenler

- SQL Server 2022 Express (örnek adı `SQLEXPRESS`), Windows kimlik doğrulaması
- `sqlcmd` veya SQL Server Management Studio (SSMS)
- Uygulama ve testler için .NET SDK 10

## Veritabanını kurma

> **Dikkat:** Kurulum, `TeknoHaberDB` adlı veritabanı varsa siler ve yeniden oluşturur.

### sqlcmd ile

`sql` klasöründe PowerShell açıp çalıştırın:

```powershell
sqlcmd -S .\SQLEXPRESS -E -C -I -b -f 65001 -v VeritabaniAdi=TeknoHaberDB OrnekVeri=06_ornek_veri.sql -i 00_hepsini_calistir.sql
```

`-f 65001` Türkçe karakterler için, `-I` hesaplanmış sütun indeksleri için zorunludur. `-C` sunucu sertifikasına güvenir; ODBC Driver 18 ile gelen `sqlcmd` bu olmadan yerel SQL Server Express'e bağlanmaz.

`OrnekVeri` iki değer alır:

| Dosya | İçerik | Ne zaman |
|---|---|---|
| `06_temel_veri.sql` | 15 kategori, anahtar kelimeler, 45 gerçek RSS kaynağı | **Canlı kurulum.** `diger` kategorisi bu dosyadadır ve zorunludur. |
| `06_ornek_veri.sql` | Temel veri + uydurma örnek haberler, kullanıcılar, sohbetler | Geliştirme ve sunum |

### Var olan veritabanını güncelleme (veri silinmez)

`TeknoHaberDB` web uygulamasından önce kurulduysa, uygulamanın kullandığı yeni nesneler (`sp_KategoriSil`, `sp_TaranacakKaynaklar`, kategori döngüsü ve son yönetici tetikleyicileri, 4 indeks) onda yoktur. Türkiye gününe göre `sp_GunlukOzet` ve yeniden açılan kaynağın hata sayımını sıfırlayan `trg_Kaynak_Aktiflesme` da bu betikle gelir. Baştan kurmak yerine `sql` klasöründe şunu çalıştırın; veriye dokunmaz, tekrar çalıştırılabilir:

```powershell
sqlcmd -S .\SQLEXPRESS -d TeknoHaberDB -E -C -I -b -f 65001 -i 10_mevcut_veritabanini_guncelle.sql
```

### SSMS ile

1. `sql/00_hepsini_calistir.sql` dosyasını açın.
2. **Query > SQLCMD Mode** seçeneğini işaretleyin.
3. Dosyanın en başına, kendi klasör yolunuzla şu satırları ekleyin (kaydetmeyin):

   ```
   :setvar VeritabaniAdi TeknoHaberDB
   :setvar OrnekVeri 06_ornek_veri.sql
   ```

4. SSMS `:r` satırlarında göreli yolu kendi klasöründe arar. Bu yüzden `:r 01_...` satırlarını tam yolla yazın (`:r C:\proje\sql\01_veritabani_olustur.sql`) ya da kurulumu `sqlcmd` ile yapın. Önerilen yol `sqlcmd`'dir.

## Gösterim sırası

> **Gösterimden önce veritabanını yeniden kurun.** Örnek haberlerin tarihleri kurulum anına göre verilir; eski kurulumda günlük özet boş, haftalık istatistik düşük çıkar. Gün UTC'ye göre hesaplandığı için Türkiye saatiyle 03:00'ten sonra kurun.

SSMS'te üstteki listeden `TeknoHaberDB` seçilir, dosya açılır, **Execute** (F5) ile çalıştırılır. Sorgu ve test scriptleri (`07`, `08`, `09`, `11`) kendi değişikliğini geri alır; istenildiği kadar çalıştırılabilir.

| Sıra | Dosya | Ne gösterir |
|---|---|---|
| 1 | `docs/er-kavramsal.png`, `docs/er-mantiksal.png` | Varlıklar, ilişkiler, çokluklar |
| 2 | `docs/iliskisel-model.md`, `docs/normalizasyon.md` | Dönüşüm ve BCNF |
| 3 | `sql/02_tablolar.sql`, `sql/03_indeksler_gorunumler.sql` | Tablolar, kısıtlar, indeksler, görünümler |
| 4 | `sql/07_islem_sorgulari.sql` | Gereksinim başına işlemler |
| 5 | `sql/04_sakli_yordamlar.sql`, `sql/05_tetikleyiciler.sql` | Yordam ve tetikleyici kodları |
| 6 | `sql/09_tetikleyici_testleri.sql` | Tetikleyicilerin etkisi, önce ve sonra |
| 7 | `sql/11_yordam_testleri.sql` | On sekiz yordamın normal ve hatalı çağrısı; sonuçlar `YORDAM n: BASARILI` olarak görünür |
| 8 | `sql/08_transaction_testleri.sql` | COMMIT, ROLLBACK, savepoint. Sonuçlar **Messages** sekmesinde `SENARYO n: BASARILI` olarak görünür |
| 9 | `sql/08` sonundaki 7. senaryo | İki pencereyle eşzamanlılık; adımlar yorum satırlarında |

Aynı scriptler komut satırından da çalışır:

```powershell
sqlcmd -S .\SQLEXPRESS -d TeknoHaberDB -E -C -I -b -f 65001 -i 08_transaction_testleri.sql
```

## Uygulamayı çalıştırma (web sitesi, agent, Telegram botu)

Uygulama `src/TeknoHaber.Api` klasöründedir: ASP.NET Core 10 API, RSS toplayıcı, AI agent ve Telegram botu tek süreçte çalışır; web arayüzü `wwwroot` klasöründen aynı adreste sunulur. Veritabanına yalnız saklı yordamlar ve parametreli sorgularla erişir (Dapper).

Proje kök klasöründe:

```powershell
dotnet run --project src/TeknoHaber.Api
```

Agent ve Telegram dahil, anahtar dosyalarıyla çalıştırmak için:

```powershell
powershell -ExecutionPolicy Bypass -File .\baslat.ps1
```

Düz `dotnet run` bu dosyaları okumaz.

Tarayıcıda <http://localhost:5291> açılır. Varsayılan bağlantı `.\SQLEXPRESS` üzerindeki `TeknoHaberDB`'dir (`appsettings.json` > `ConnectionStrings:TeknoHaber`).

Anahtar verilmeden de uygulama çalışır: haberler, profil, yönetim ve Transaction Demo sayfaları açılır, RSS toplayıcı haber çeker. Yalnız agent "API anahtarı ayarlanmamış" cevabı verir ve Telegram botu başlamaz.

### Gizli ayarlar (API anahtarları, bot token'ı)

Anahtarlar koda ve `appsettings.json`'a yazılmaz. `baslat.ps1` onları depo kökündeki `appsettings.Sunum.json` (Groq, Gemini) ve `appsettings.Yerel.json` (Telegram) dosyalarından okur. Bu dosyalar depoda yoktur ve `.gitignore` ile dışarıda tutulur; kendi anahtarlarınızla siz oluşturursunuz. Depo herkese açık olduğu için anahtarları hiçbir zaman commit etmeyin. Sırasıyla içerikleri:

```json
{ "Groq": { "ApiKey": "<groq anahtarı>" }, "Gemini": { "ApiKey": "<gemini anahtarı>" } }
```

```json
{ "Telegram": { "Token": "<BotFather'dan alınan token>" } }
```

Dosya oluşturmak istemezseniz `user-secrets` kullanın (değerler kullanıcı profilinde, proje klasörünün dışında durur). `src/TeknoHaber.Api` klasöründe:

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

| Ayar | Ne işe yarar | Girilmezse |
|---|---|---|
| `Groq:ApiKey`, `Gemini:ApiKey` | Agent'ın modelleri. Sıra `Agent:Saglayicilar` listesindedir; biri hata verirse (kota, zaman aşımı) sıradakine geçilir. Tek anahtar yeterlidir. | Agent cevap vermez |
| `Telegram:Token` | Telegram botu | Bot başlamaz, Telegram Bağla sayfası kodu yine üretir ama QR ve bağlantı çıkmaz |
| `Jwt:Anahtar` | Giriş anahtarlarının imzası | Her açılışta rastgele üretilir; uygulama yeniden başlayınca herkes yeniden giriş yapar |

Groq anahtarı <https://console.groq.com/keys>, Gemini anahtarı <https://aistudio.google.com/apikey> adresinden ücretsiz alınır. Bot token'ı Telegram'da `@BotFather` > `/newbot` ile alınır. Bot gruplarda da çalışacaksa BotFather'da `/setprivacy` > **Disable** yapılmalıdır.

### Yönetici hesabı

Sitede herkes `Kullanici` rolüyle kayıt olur. Yönetim ve Transaction Demo sayfaları yalnız yöneticiye görünür. Siteden kayıt olduktan sonra kendi hesabınızı bir kez SQL ile yönetici yapın (`-I` burada da gerekli), sonra çıkış yapıp tekrar girin:

```powershell
sqlcmd -S .\SQLEXPRESS -d TeknoHaberDB -E -C -I -b -Q "UPDATE dbo.Kullanici SET Rol = 'Admin' WHERE KullaniciAdi = N'kullanici_adiniz'"
```

Sonraki yöneticiler Yönetim > Kullanıcılar tablosundan atanır. Son aktif yönetici pasife alınamaz, yetkisi kaldırılamaz ve silinemez (veritabanı engeller).

### Sayfalar

| Sayfa | Kim | Veritabanı karşılığı |
|---|---|---|
| Haber Akışı | Herkes | `sp_HaberAra`, `sp_OkunmamisHaberler`, `sp_GunlukOzet`, `sp_HaberOkundu`, `KayitliHaber` |
| Agent Sohbet | Herkes | `Sohbet`, `Mesaj`, `AgentArastirma`, `AracCagrisi`, `sp_ArastirmaSonucKaydet` |
| Profil | Herkes | `Kullanici`, `KullaniciIlgiAlani`, `KayitliHaber`, `sp_KullaniciSil` |
| Telegram Bağla | Herkes | `sp_BaglamaKoduOlustur`, `sp_TelegramHesabiBagla` |
| Yönetim | Yönetici | `Kaynak`, `vw_KaynakSaglik`, `Kategori`, `AnahtarKelime`, `sp_KategoriSil`, `sp_KategoriIstatistikleri`, `TaramaKaydi` |
| Transaction Demo | Yönetici | `sql/08_transaction_testleri.sql` dosyasının kendisi (dosya GO satırlarından bölünüp aynı bağlantıda çalıştırılır) |

Transaction Demo'nun 5. senaryosu veritabanında en az 3 haber olmasını bekler: boş bir canlı kurulumda ilk RSS taramasından sonra çalıştırın.

## Canlıya alma

### 1. Veritabanı

Barındırma panelinde boş bir SQL Server veritabanı oluşturun. `00` ve `01` numaralı scriptleri **çalıştırmayın** (veritabanını silip yeniden kurarlar). SSMS ile panelin verdiği sunucuya bağlanıp şu dosyaları sırayla çalıştırın:

`02_tablolar.sql` → `03_indeksler_gorunumler.sql` → `04_sakli_yordamlar.sql` → `05_tetikleyiciler.sql` → `06_temel_veri.sql`

`06_ornek_veri.sql` canlıda çalıştırılmaz (uydurma haberler içerir). Sunucunun varsayılan dil sıralaması (collation) `Turkish_CI_AS` değilse paneldeki veritabanı ayarlarından seçin; kullanıcı adı ve kategori karşılaştırmaları buna göre çalışır.

### 2. Uygulamayı yayımlama

```powershell
dotnet publish src/TeknoHaber.Api -c Release -o yayin
```

`yayin` klasörünün içeriği barındırma sunucusunun site klasörüne yüklenir (MonsterASP.NET'te panelin dosya yöneticisi veya Web Deploy ile). `sql/08_transaction_testleri.sql` yayına otomatik eklenir; demo sayfası onu kullanır.

### 3. Ortam değişkenleri

Canlıda user-secrets yoktur; ayarlar panelin ortam değişkeni bölümünden girilir. `:` yerine çift alt çizgi kullanılır:

| Değişken | Değer |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `ConnectionStrings__TeknoHaber` | Panelin verdiği bağlantı dizesi (kullanıcı adı ve şifreli) |
| `Jwt__Anahtar` | En az 32 karakterlik rastgele metin |
| `Groq__ApiKey`, `Gemini__ApiKey` | Agent anahtarları |
| `Telegram__Token` | Bot token'ı |
| `Telegram__Mod` | `Webhook` |
| `Telegram__WebhookAdresi` | Sitenin https adresi, ör. `https://teknohaber.runasp.net` |
| `Telegram__WebhookGizli` | Rastgele bir metin (yalnız harf, rakam, `_` ve `-`) |
| `Tarama__Mod` | `HariciTetik` |
| `Tarama__CronAnahtari` | Rastgele bir metin |

Neden: paylaşımlı barındırmada uygulama boşta kalınca durdurulur, bu yüzden içerideki zamanlayıcıya ve Telegram'ı sürekli dinlemeye (long polling) güvenilmez. `Webhook` modunda Telegram mesajları siteye kendisi gönderir; uygulama açılışta adresi Telegram'a kaydeder.

### 4. RSS taraması için dış tetik

<https://cron-job.org> gibi ücretsiz bir servisle her 15 dakikada bir şu istek gönderilir:

- Adres: `https://<site>/api/cron/tara`, yöntem `POST`
- Başlık: `X-Cron-Anahtari: <Tarama__CronAnahtari değeri>`

Her çağrıda sırası gelen en fazla 10 kaynak taranır (`Tarama:TurBasinaKaynak`). Anahtar yanlışsa 401 döner.

### 5. Kontrol

`https://<site>/api/durum` adresi veritabanı bağlantısını, agent anahtarının olup olmadığını, botun modunu ve tarama modunu gösterir (anahtarların değerini göstermez).

## Testler

Proje kök klasöründe:

```powershell
dotnet test tests/TeknoHaber.Tests
```

Testler ayrı bir veritabanı (`TeknoHaberDB_Test`) kurar; `TeknoHaberDB` etkilenmez. Veritabanı testlerine ek olarak API uçları uygulama bellekte çalıştırılarak denenir (`ApiTestleri.cs`); RSS okuma, SSRF koruması, Telegram biçimi ve yapay zekâ sağlayıcı geçişi de birim testleriyle sınanır (`BirimTestleri.cs`). Testler internete ve API anahtarlarına ihtiyaç duymaz.

## Diyagramları yeniden üretme

`plantuml.jar` dosyası `araclar` klasöründeyken, proje kök klasöründe:

```powershell
java -jar araclar/plantuml.jar -charset UTF-8 -tpng docs/er-diyagrami.puml
```

```powershell
java -jar araclar/plantuml.jar -charset UTF-8 -tsvg docs/er-diyagrami.puml
```

Çıktılar: `docs/er-kavramsal` ve `docs/er-mantiksal` (`.png`, `.svg`). PlantUML 1.2026.10 resmî GitHub sayfasından indirilir: <https://github.com/plantuml/plantuml/releases>
