# TeknoHaber — Tasarım Belgesi

## 1. Amaç

Veri Tabanı Sistemleri dersi projesi. Merkezde veritabanı tasarımı vardır; uygulama (Web API, arayüz, yapay zekâ ajanı ve Telegram botu) veritabanının gerçek bir uygulama tarafından kullanıldığını gösterir.

Ürün, teknoloji haberlerini RSS kaynaklarından toplar, tekrarları ayıklar, kategorilere ayırır ve istenirse internette araştırma yapar. Kullanıcı ajana web sitesinden ve Telegram'dan ulaşır.

## 2. Hedefler

Ders gereksinimleri (her biri bölüm 8'deki tabloda bir dosyaya bağlanır):

1. Gereksinimler + E-R diyagramı
2. E-R → ilişkisel model dönüşümü
3. Tüm tablolar BCNF (olmuyorsa gerekçeli 3NF)
4. SQL Server'da şema: PK, FK, UNIQUE, CHECK, DEFAULT, uygun veri tipleri
5. Örnek veri
6. Gereksinimlerdeki işlemler için SQL script dosyaları
7. En az 1 saklı yordam + 1 tetikleyici (kritik iş operasyonu)
8. Transaction yönetimi; COMMIT/ROLLBACK test senaryoları, hata anında geri alındığının gösterimi
9. Web API + bu API'yi kullanan frontend

Ürün hedefleri:

- RSS kaynaklarından periyodik haber toplama, tekrar ayıklama, kategorileme
- Gerçek çalışan AI Agent: veritabanında arama + internette araştırma, kaynak linkleriyle cevap
- Web arayüzü ve Telegram botu aynı agent'ı kullanır
- Tamamen ücretsiz bileşenler
- **Tek kullanıcı, iki kanal**: web hesabı ile Telegram hesabı bağlanır; sohbetler, okuma geçmişi, kayıtlı haberler ve ilgi alanları iki kanalda ortaktır (bölüm 5.8)
- **Canlıya alınabilirlik**: uygulama ve veritabanı bir bulut sağlayıcısında da çalışacak biçimde yapılandırılabilir (bölüm 6.7)

## 3. Kapsam dışı

- WhatsApp entegrasyonu (işletme doğrulaması gerektirir; Telegram seçildi)
- Mobil uygulama, anlık bildirim, e-posta bülteni
- Haber tam metnini saklamak (telif); yalnız başlık, kısa özet ve bağlantı tutulur
- Ücretli servisler

## 4. Ortam

- Yerel: SQL Server Express (`.\SQLEXPRESS`), `sqlcmd`, .NET SDK 10
- Yapay zekâ: Groq (birincil) ve Google Gemini (yedek) ücretsiz katmanları
- İnternet araması: Bing News RSS (anahtarsız)
- API anahtarları ve bot token'ı koda yazılmaz; user-secrets, ortam değişkeni ya da `baslat.ps1`'in okuduğu anahtar dosyalarıyla verilir

## 5. Veritabanı tasarımı

Veritabanı adı: `TeknoHaberDB`. İsimlendirme Türkçe, PascalCase, tablo adları tekil.

### 5.1 Varlıklar ve ilişkiler (E-R özeti)

| Varlık | Açıklama |
|---|---|
| Kullanici | Web veya Telegram kullanıcısı |
| TelegramHesap | Kullanıcının Telegram sohbet kimliği (0..1 — 1) |
| Kategori | Haber kategorisi ("Diğer" dahil 15 kategori); kendine referanslı üst kategori (genişletilebilirlik) |
| AnahtarKelime | Kategoriye ait sınıflandırma kelimeleri (zayıf varlık değil; kendi PK'sı var) |
| Kaynak | Haber sitesi / RSS beslemesi / agent'ın bulduğu site |
| Haber | Toplanan veya agent'ın bulduğu haber |
| TaramaKaydi | Toplayıcının bir kaynağı her taraması |
| Sohbet | Kullanıcının agent ile bir konuşması (Web veya Telegram) |
| Mesaj | Sohbetteki tek mesaj |
| AgentArastirma | Agent'ın internette yaptığı bir araştırma |
| AracCagrisi | Agent'ın bir araştırmada çağırdığı araç (log) |
| HesapBaglamaKodu | Web hesabını Telegram'a bağlamak için tek kullanımlık, süreli kod |

İlişkiler:

| İlişki | Kardinalite | Tablo |
|---|---|---|
| Kullanici — TelegramHesap | 1 : 0..1 | FK + UNIQUE |
| Kategori — Kategori (üst) | 1 : N | self FK |
| Kategori — AnahtarKelime | 1 : N | FK |
| Kaynak — Haber | 1 : N | FK |
| Kaynak — TaramaKaydi | 1 : N | FK |
| Haber — Kategori (**HaberKategori**) | M : N, nitelikli (GuvenSkoru, AtamaYontemi) | ilişki tablosu |
| Kullanici — Haber okuma (**OkumaGecmisi**) | M : N, nitelikli (OkunmaTarihi, Kanal) | ilişki tablosu |
| Kullanici — Haber kaydetme (**KayitliHaber**) | M : N, nitelikli (Not) | ilişki tablosu |
| Kullanici — Kategori ilgi (**KullaniciIlgiAlani**) | M : N | ilişki tablosu |
| Kullanici — Sohbet | 1 : N | FK |
| Sohbet — Mesaj | 1 : N | FK, cascade |
| Sohbet — AgentArastirma | 1 : N | FK, cascade |
| AgentArastirma — Haber (**ArastirmaSonuc**) | M : N, nitelikli (Sira) | ilişki tablosu |
| AgentArastirma — AracCagrisi | 1 : N | FK, cascade |
| Kullanici — HesapBaglamaKodu | 1 : N | FK, cascade |

E-R diyagramı **UML sınıf diyagramı** notasyonunda çizilir: her varlık bir sınıf (nitelikler ve tipleri, `<<PK>>` / `<<FK>>` stereotipleri), ilişkiler çokluklarla (`1`, `0..1`, `0..*`, `1..*`), nitelikli M:N ilişkiler **ilişki sınıfı** (association class) olarak, Kategori'nin üst kategori ilişkisi kendine dönen ilişki olarak gösterilir. Kaynak dosya PlantUML (`docs/er-diyagrami.puml`), çıktı PNG ve SVG. İki diyagram: (1) kavramsal — yalnız varlıklar, ilişkiler ve çokluklar; (2) mantıksal — tüm nitelikler, PK/FK'lar.

### 5.2 İlişkisel şema

`PK` altı çizili anlam taşır; `FK →` hedefi gösterir.

```
Kullanici(KullaniciID PK INT IDENTITY, KullaniciAdi NVARCHAR(50) UNIQUE NOT NULL,
          Eposta NVARCHAR(256) NULL, SifreHash VARBINARY(64) NULL, SifreTuz VARBINARY(16) NULL,
          AdSoyad NVARCHAR(100) NULL, KayitTarihi DATETIME2(0) DEFAULT SYSUTCDATETIME(),
          Rol VARCHAR(10) NOT NULL DEFAULT 'Kullanici', AktifMi BIT DEFAULT 1)
          CHECK: Rol IN ('Kullanici','Admin')
          CHECK: Eposta LIKE '%_@_%._%'
          CHECK: (SifreHash IS NULL AND SifreTuz IS NULL) OR (ikisi de NOT NULL)
          Filtreli UNIQUE INDEX: Eposta WHERE Eposta IS NOT NULL
          -- (düz UNIQUE kısıtı SQL Server'da tek bir NULL'a izin verir; e-postası olmayan
          --  Telegram kullanıcıları birden fazla olacağı için filtreli indeks gerekir)
          -- Telegram'dan gelen kullanıcının şifresi ve e-postası yoktur

HesapBaglamaKodu(Kod CHAR(8) PK, KullaniciID FK→Kullanici NOT NULL ON DELETE CASCADE,
                 OlusturmaZamani DATETIME2(0) DEFAULT, SonKullanmaZamani DATETIME2(0) NOT NULL,
                 KullanilmaZamani DATETIME2(0) NULL)
                 CHECK: SonKullanmaZamani > OlusturmaZamani ; CHECK: Kod NOT LIKE '%[^A-Z0-9]%'

TelegramHesap(TelegramChatID PK BIGINT, KullaniciID FK→Kullanici UNIQUE NOT NULL ON DELETE CASCADE,
              TelegramKullaniciAdi NVARCHAR(64) NULL, BaglanmaTarihi DATETIME2(0) DEFAULT)

Kategori(KategoriID PK INT IDENTITY, Ad NVARCHAR(80) UNIQUE NOT NULL, Slug VARCHAR(80) UNIQUE NOT NULL,
         Aciklama NVARCHAR(400) NULL, UstKategoriID FK→Kategori NULL)
         CHECK: UstKategoriID <> KategoriID ; CHECK: Slug NOT LIKE '%[^a-z0-9-]%'

AnahtarKelime(KelimeID PK INT IDENTITY, KategoriID FK→Kategori NOT NULL ON DELETE CASCADE,
              Kelime NVARCHAR(60) NOT NULL, Agirlik DECIMAL(3,2) DEFAULT 1.00,
              UNIQUE(KategoriID, Kelime)) CHECK: Agirlik BETWEEN 0.10 AND 5.00

Kaynak(KaynakID PK INT IDENTITY, Ad NVARCHAR(100) NOT NULL, AnaDomain VARCHAR(253) UNIQUE NOT NULL,
       RssUrl NVARCHAR(500) NULL, KaynakTuru VARCHAR(12) NOT NULL, Dil CHAR(2) DEFAULT 'en',
       TaramaAraligiDk SMALLINT DEFAULT 60, AktifMi BIT DEFAULT 1, EklenmeTarihi DATETIME2(0) DEFAULT,
       AktiflesmeTaramaID BIGINT DEFAULT 0)
       CHECK: KaynakTuru IN ('RSS','AgentBulgu','Manuel')
       CHECK: KaynakTuru <> 'RSS' OR RssUrl IS NOT NULL
       CHECK: TaramaAraligiDk BETWEEN 5 AND 1440 ; CHECK: Dil IN ('tr','en')
       Filtreli UNIQUE INDEX: RssUrl WHERE RssUrl IS NOT NULL

Haber(HaberID PK BIGINT IDENTITY, KaynakID FK→Kaynak NOT NULL, Baslik NVARCHAR(500) NOT NULL,
      Ozet NVARCHAR(2000) NULL, Url NVARCHAR(1000) NOT NULL,
      UrlHash AS CAST(HASHBYTES('SHA2_256', LOWER(Url)) AS BINARY(32)) UNIQUE,
      BaslikHash AS dbo.fn_BaslikHash(Baslik), -- normalize edilmiş başlığın hash'i (yakın-tekrar)
      GorselUrl NVARCHAR(1000) NULL, YayinTarihi DATETIME2(0) NULL,
      EklenmeTarihi DATETIME2(0) DEFAULT, EklemeYolu VARCHAR(10) NOT NULL,
      OkunmaSayisi INT NOT NULL DEFAULT 0)
      CHECK: EklemeYolu IN ('Toplayici','Agent','Manuel') ; CHECK: OkunmaSayisi >= 0
      CHECK: Url LIKE 'http://%' OR Url LIKE 'https://%' ; CHECK: YayinTarihi <= DATEADD(day,1,EklenmeTarihi)

HaberKategori(HaberID FK→Haber ON DELETE CASCADE, KategoriID FK→Kategori, PK(HaberID,KategoriID),
              GuvenSkoru DECIMAL(3,2) NOT NULL, AtamaYontemi VARCHAR(15) NOT NULL)
              CHECK: GuvenSkoru BETWEEN 0 AND 1 ; CHECK: AtamaYontemi IN ('AnahtarKelime','LLM','Manuel')

TaramaKaydi(TaramaID PK BIGINT IDENTITY, KaynakID FK→Kaynak NOT NULL, BaslangicZamani DATETIME2(0) NOT NULL,
            BitisZamani DATETIME2(0) NULL, Durum VARCHAR(10) NOT NULL,
            BulunanSayisi INT DEFAULT 0, EklenenSayisi INT DEFAULT 0, TekrarSayisi INT DEFAULT 0,
            HataliSayisi INT DEFAULT 0,
            HataMesaji NVARCHAR(1000) NULL)
            CHECK: Durum IN ('Calisiyor','Basarili','Hata') ; CHECK: BitisZamani >= BaslangicZamani
            CHECK: EklenenSayisi + TekrarSayisi + HataliSayisi <= BulunanSayisi

OkumaGecmisi(KullaniciID FK ON DELETE CASCADE, HaberID FK ON DELETE CASCADE, PK(KullaniciID,HaberID),
             OkunmaTarihi DATETIME2(0) DEFAULT, Kanal VARCHAR(8) NOT NULL)
             CHECK: Kanal IN ('Web','Telegram')

KayitliHaber(KullaniciID FK, HaberID FK, PK(KullaniciID,HaberID), KayitTarihi DATETIME2(0) DEFAULT,
             Notu NVARCHAR(500) NULL)

KullaniciIlgiAlani(KullaniciID FK, KategoriID FK, PK(KullaniciID,KategoriID), EklenmeTarihi DEFAULT)

Sohbet(SohbetID PK BIGINT IDENTITY, KullaniciID FK NOT NULL ON DELETE CASCADE, Kanal VARCHAR(8) NOT NULL,
       Baslik NVARCHAR(200) NULL, BaslangicTarihi DATETIME2(0) DEFAULT, SonMesajTarihi DATETIME2(0) NULL)
       CHECK: Kanal IN ('Web','Telegram')

Mesaj(MesajID PK BIGINT IDENTITY, SohbetID FK ON DELETE CASCADE NOT NULL, Rol VARCHAR(10) NOT NULL,
      Icerik NVARCHAR(MAX) NOT NULL, GonderimTarihi DATETIME2(3) DEFAULT, KullanilanModel VARCHAR(80) NULL)
      CHECK: Rol IN ('user','assistant','tool','system') ; CHECK: LEN(Icerik) > 0

AgentArastirma(ArastirmaID PK BIGINT IDENTITY, SohbetID FK→Sohbet NOT NULL ON DELETE CASCADE,
               -- KullaniciID bilerek yok: SohbetID → KullaniciID bağımlılığı BCNF'yi bozardı
               Sorgu NVARCHAR(500) NOT NULL, Durum VARCHAR(12) NOT NULL DEFAULT 'Basladi',
               BaslangicZamani DATETIME2(0) DEFAULT, BitisZamani DATETIME2(0) NULL,
               KullanilanSaglayici VARCHAR(20) NULL, HataMesaji NVARCHAR(1000) NULL)
               CHECK: Durum IN ('Basladi','Tamamlandi','Hata')
               CHECK: (Durum='Basladi' AND BitisZamani IS NULL) OR (Durum<>'Basladi' AND BitisZamani IS NOT NULL)

ArastirmaSonuc(ArastirmaID FK ON DELETE CASCADE, HaberID FK, PK(ArastirmaID,HaberID),
               Sira TINYINT NOT NULL, UNIQUE(ArastirmaID,Sira)) CHECK: Sira BETWEEN 1 AND 50

AracCagrisi(CagriID PK BIGINT IDENTITY, ArastirmaID FK ON DELETE CASCADE NOT NULL,
            AracAdi VARCHAR(50) NOT NULL, Parametreler NVARCHAR(MAX) NULL, SonucOzeti NVARCHAR(2000) NULL,
            Basarili BIT NOT NULL, Zaman DATETIME2(3) DEFAULT)
            CHECK: ISJSON(Parametreler) = 1 OR Parametreler IS NULL
```

Not: `Kullanici`→`Sohbet`→`AgentArastirma`→`ArastirmaSonuc`/`AracCagrisi` tek bir cascade yoludur, çakışma yoktur. `ArastirmaSonuc.HaberID` NO ACTION: bir araştırmada kullanılmış haber silinemez.

İndeksler (`03_indeksler_gorunumler.sql`): `Haber(YayinTarihi DESC)`, `Haber(KaynakID)`, `Haber(BaslikHash, EklenmeTarihi)`, `HaberKategori(KategoriID, HaberID)`, `Mesaj(SohbetID, GonderimTarihi)`, `OkumaGecmisi(HaberID)`. Full-Text Search yerel sunucuda kurulu değil; arama `CHARINDEX` ve `Latin1_General_100_CI_AI` sıralamasıyla yapılır.

Görünümler: `vw_HaberDetay` (haber + kaynak + kategoriler STRING_AGG), `vw_KategoriIstatistik` (kategori başına haber sayısı, son 24 saat, okunma), `vw_KaynakSaglik` (son tarama durumu, başarı oranı).

### 5.3 Normalizasyon

Her tablo için `docs/normalizasyon.md` dosyasında: fonksiyonel bağımlılıklar listesi, aday anahtarlar, BCNF kontrolü (her FD'nin sol tarafı süper anahtar mı). Özet:

- Tüm ilişki tabloları (HaberKategori, OkumaGecmisi, …): tek FD `PK → nitelikler` ⇒ BCNF.
- Kaynak: aday anahtarlar `KaynakID`, `AnaDomain`, (`RssUrl` NULL değilse) ⇒ tüm FD'lerin sol tarafı aday anahtar ⇒ BCNF.
- Haber: aday anahtarlar `HaberID`, `Url`. `UrlHash` ve `BaslikHash` hesaplanmış sütunlardır (FD `Baslik → BaslikHash` var, `Baslik` anahtar değil). Bağımsız saklanan nitelik olsaydı BCNF ihlali olurdu; bu yüzden SQL'de `dbo.fn_BaslikHash` (`WITH SCHEMABINDING`, deterministik: küçük harf, noktalama ve fazla boşluk temizleme, SHA2_256) ile hesaplanan, PERSISTED olmayan computed column yapıldı; değer tabloda saklanmaz (yalnız indekste bulunur), DBMS üretir, güncelleme anomalisi oluşamaz. 
- Kaynak tablosu başlangıçta düşünülen "Kategori sütunu" ve Haber'de "KaynakAdi" gibi tekrar eden alanlar bilerek konmadı; `normalizasyon.md` ilk taslaktan BCNF'ye giden adımları gösterir.

### 5.4 Bilinçli türetilmiş sütunlar

- `Haber.OkunmaSayisi` — `OkumaGecmisi`'nden COUNT ile türetilebilir. Okuma sırasında her listelemede COUNT maliyetini önlemek için saklanır ve **tetikleyiciyle** tutarlı tutulur. Bu, "satıştan sonra stok güncelleme" örneğiyle aynı kalıptır. Normalizasyon belgesinde gerekçesiyle not edilir.
- `Sohbet.SonMesajTarihi` — `MAX(Mesaj.GonderimTarihi)`; sohbet listesini sıralamak için, tetikleyiciyle güncellenir.

### 5.5 Saklı yordamlar (`04_sakli_yordamlar.sql`)

| Yordam | Ne yapar | Transaction |
|---|---|---|
| `sp_HaberEkle` | Tek haber ekler: URL tekrarı → mevcut ID döner; son 72 saatte aynı `BaslikHash` → tekrar sayılır; değilse ekler ve `AnahtarKelime` eşleşmelerinin ağırlık toplamına göre skoru eşiği (0.30) geçen **tüm** kategorilere `HaberKategori` atar; hiçbiri geçmezse 11. kategori **"Diğer"** atanır. Çıktı: HaberID, Durum ('Eklendi','UrlTekrar','BaslikTekrar') | Evet |
| `sp_TaramaKaydet` | Toplayıcı bir kaynaktan gelen haber listesini **tablo değerli parametre** (`dbo.HaberListesiTipi`) ile alır, `TaramaKaydi` açar, her haber için `sp_HaberEkle` mantığını uygular, sayaçları yazar, kaydı kapatır. Herhangi bir sistem hatasında tamamı ROLLBACK, `TaramaKaydi` ayrı transaction'da 'Hata' olarak yazılır | Evet (ana senaryo 1) |
| `sp_TaramaHataKaydet` | RSS adresine hiç ulaşılamadığında 'Hata' kaydı açar; son 3 tarama üst üste 'Hata' ise kaynağı pasife alır | Evet |
| `sp_ArastirmaSonucKaydet` | Agent'ın bir araştırmada bulduğu haberleri (TVP) tek seferde kaydeder: gerekirse `Kaynak` ('AgentBulgu') oluşturur, haberleri ekler, `ArastirmaSonuc` sırasıyla bağlar, `AgentArastirma.Durum='Tamamlandi'`. Biri bile başarısızsa hiçbiri kalmaz | Evet (ana senaryo 2) |
| `sp_HaberOkundu` | `OkumaGecmisi`'ne ekler (zaten okunduysa sessizce geçer) — sayaç tetikleyiciyle artar | Tek ifade |
| `sp_OkunmamisHaberler` | Kullanıcının okumadığı haberler; opsiyonel kategori, ilgi alanlarına göre öncelik, sayfalama | — |
| `sp_HaberAra` | Metin + kategori + tarih aralığı + kaynak filtresi, sayfalama | — |
| `sp_KullaniciSil` | Kullanıcıyı siler (verisi cascade ile gider); son aktif Admin'in silinmesini engeller | Evet |
| `sp_TelegramKullaniciGetirVeyaOlustur` | ChatID'ye göre kullanıcıyı bulur, yoksa `Kullanici` + `TelegramHesap` birlikte oluşturur | Evet (iki tabloya atomik ekleme) |
| `sp_BaglamaKoduOlustur` | Web kullanıcısı için 10 dk geçerli 8 karakterlik kod üretir; aynı kullanıcının kullanılmamış eski kodlarını geçersiz kılar | Evet |
| `sp_TelegramHesabiBagla` | Kodu doğrular ve ChatID'yi web kullanıcısına bağlar; ChatID zaten yalnız-Telegram bir kullanıcıya aitse **hesapları birleştirir** (bölüm 5.8) | Evet (transaction senaryosu 5) |
| `sp_TelegramBaglantisiniKaldir` | Web kullanıcısının Telegram bağlantısını siler (veriler web hesabında kalır) | Tek ifade |
| `sp_KategoriSil` | Kategoriyi siler: yalnız ona bağlı haberler "Diğer"e, alt kategorileri bir üste taşınır; "Diğer" silinemez | Evet |
| `sp_TaranacakKaynaklar` | Tarama zamanı gelmiş aktif RSS kaynaklarını en eskiden başlayarak verir | — |
| `sp_KategoriIstatistikleri`, `sp_GunlukOzet` | Raporlama | — |
| `sp_HaberEkleIc`, `sp_HaberKilidiAl` | Yalnız öbür yordamların çağırdığı iç yordamlar: haber ekleme mantığı ve haber yazanları sıraya sokan uygulama kilidi | Çağıranın transaction'ı |

Transaction'lı yordamların kalıbı: `SET XACT_ABORT ON; BEGIN TRY BEGIN TRAN … COMMIT END TRY BEGIN CATCH IF @@TRANCOUNT>0 ROLLBACK; THROW; END CATCH` — tek hata her şeyi geri alır.

İstisna `sp_TaramaKaydet`: `XACT_ABORT ON` her hatada transaction'ı kurtarılamaz (doomed) yaptığı için savepoint ile birlikte çalışmaz. Bu yordam `XACT_ABORT OFF` ile çalışır; her haber için `SAVE TRANSACTION HaberN` + iç TRY/CATCH. CATCH'te `XACT_STATE() = 1` ise yalnızca `ROLLBACK TRAN HaberN` (o haber atlanır, `HataliSayisi` artar), `XACT_STATE() = -1` ise tüm transaction geri alınır ve tarama 'Hata' olarak kaydedilir. Böylece projede iki farklı hata politikası (hep-ya-hiç ve kısmi) gösterilir.

### 5.6 Tetikleyiciler (`05_tetikleyiciler.sql`)

| Tetikleyici | Olay | Ne yapar |
|---|---|---|
| `trg_OkumaGecmisi_Sayac` | AFTER INSERT, UPDATE, DELETE on OkumaGecmisi | `Haber.OkunmaSayisi`'ni artırır/azaltır (çok satırlı ifadeleri doğru işler: inserted/deleted GROUP BY) |
| `trg_Mesaj_SonTarih` | AFTER INSERT on Mesaj | `Sohbet.SonMesajTarihi` günceller |
| `trg_Kaynak_SilmeyiEngelle` | INSTEAD OF DELETE on Kaynak | Haberi olan kaynak silinmez, `AktifMi=0` yapılır (soft delete); haberi olmayan gerçekten silinir |
| `trg_Kaynak_Aktiflesme` | AFTER UPDATE on Kaynak | Pasif kaynak yeniden açılınca üst üste hata sayımını sıfırlar (`AktiflesmeTaramaID`) |
| `trg_Kategori_DonguEngelle` | AFTER UPDATE on Kategori | Kategorinin kendi alt kategorisinin altına taşınmasını engeller (hata 50016) |
| `trg_Kullanici_SonYonetici` | AFTER UPDATE on Kullanici | Son aktif yöneticinin pasife alınmasını veya rolünün değiştirilmesini engeller (hata 50015) |

### 5.7 Script dosyaları (`sql/`)

```
00_hepsini_calistir.sql          -- sqlcmd :r ile hepsini sırayla çalıştırır
01_veritabani_olustur.sql        -- DROP/CREATE DATABASE
02_tablolar.sql                  -- tablolar, kısıtlar, TVP tipleri, fonksiyonlar
03_indeksler_gorunumler.sql
04_sakli_yordamlar.sql
05_tetikleyiciler.sql
06_temel_veri.sql                -- canlıda da gereken veri: 15 kategori (diger dahil), 179 anahtar kelime, 45 RSS kaynağı
06_ornek_veri.sql                -- 06_temel_veri + örnek veri: kullanıcılar, ~85 uydurma haber,
                                 -- okuma/kayıt/ilgi, 4 sohbet, 3 araştırma (canlıda çalıştırılmaz)
07_islem_sorgulari.sql           -- gereksinim başına örnek sorgu/işlem (CRUD, JOIN, GROUP BY, alt sorgu,
                                 -- pencere fonksiyonu, görünüm kullanımı), her biri yorumla açıklanmış
08_transaction_testleri.sql      -- bölüm 5.9
09_tetikleyici_testleri.sql      -- altı tetikleyicinin gösterimi
11_yordam_testleri.sql           -- on sekiz yordamın testleri
```

`06_temel_veri.sql` gerçek kaynak adları ve gerçek RSS adresleri kullanır (ör. teknoloji sitelerinin herkese açık RSS'leri). `06_ornek_veri.sql` içindeki haber satırları gerçekçi ama örnek amaçlıdır, bu dosyanın başında belirtilir.

### 5.8 Hesap bağlama ve birleştirme

Akış 1 — web'den başlayan:
1. Kullanıcı web'de Profil → "Telegram'ı bağla". API `sp_BaglamaKoduOlustur` çağırır.
2. Sayfa `https://t.me/<bot>?start=<KOD>` linki ve QR kodu gösterir (deep link: tek tıkla bot açılır, `/start KOD` gönderilir). Elle `/bagla KOD` da çalışır.
3. Bot `sp_TelegramHesabiBagla(@ChatID, @Kod)` çağırır.

`sp_TelegramHesabiBagla` tek transaction'da:
- Kod var mı, süresi dolmamış mı, kullanılmamış mı → değilse hata.
- Web kullanıcısının zaten başka bir Telegram'ı varsa → hata (önce kaldırmalı).
- ChatID kimseye ait değilse → `TelegramHesap` ekle.
- ChatID yalnız-Telegram bir kullanıcıya (şifresi yok) aitse → **birleştir**: `Sohbet` sahipliğini web kullanıcısına aktar (araştırmalar sohbete bağlı olduğu için birlikte gelir); `OkumaGecmisi`, `KayitliHaber`, `KullaniciIlgiAlani` satırlarını aktar (web kullanıcısında zaten olanları atla — PK çakışması); `TelegramHesap.KullaniciID`'yi güncelle; eski kullanıcıyı sil.
- ChatID başka bir **web** kullanıcısına bağlıysa → hata.
- Kodu kullanıldı işaretle.

Akış 2 — Telegram'dan başlayan: kullanıcı botu önce kullanmış (yalnız-Telegram kullanıcı oluşmuş), sonra web'e kaydolup akış 1'i izler → birleştirme devreye girer, geçmişi kaybolmaz.

Bağlandıktan sonra: web'deki sohbet listesi iki kanalın sohbetlerini `Kanal` rozetiyle gösterir; Telegram'da okunan haber web'de "okundu" görünür (bot, `/okunmamis` ile gösterdiği haberleri okunmuş sayar; Telegram bağlantıya basıldığını bildirmez). Okuma sayacı tetikleyicisi birleştirmede taşınan (silinip eklenen) okumalarda sayacı değiştirmemeli: taşıma `UPDATE` ile yapılır, `INSERT/DELETE` ile değil.

### 5.9 Transaction test senaryoları (`08_transaction_testleri.sql`)

Her senaryo: önce tablo sayımlarını `SELECT` ile gösterir → işlemi çalıştırır → sonra sayımları tekrar gösterir → `PRINT` ile beklenen/gerçekleşen karşılaştırması.

1. **Başarılı tarama — COMMIT**: 5 haberlik TVP ile `sp_TaramaKaydet`; Haber +5, HaberKategori +≥5, TaramaKaydi 'Basarili'.
2. **Agent araştırması ortada hata — ROLLBACK**: 4 haberlik TVP, 3. haberin Url'i `ftp://…` (CHECK ihlali). Sonuç: Haber, Kaynak, ArastirmaSonuc sayıları değişmez; `AgentArastirma.Durum='Hata'` (ayrı transaction).
3. **Telegram kullanıcısı oluşturma — ROLLBACK**: elle yazılmış transaction'da önce `Kullanici` eklenir, sonra `TelegramHesap` var olan bir ChatID ile eklenir → PRIMARY KEY ihlali; `Kullanici` satırı da geri alınmış olmalı.
4. **Savepoint (kısmi geri alma)**: aynı tarama 3 haber içerir, 2.'sinin Url'i CHECK ihlali; yalnızca o haber geri alınır, 1 ve 3 commit edilir; `TaramaKaydi.EklenenSayisi=2, HataliSayisi=1`.
5. **Hesap birleştirme ortada hata — ROLLBACK**: yalnız-Telegram kullanıcının verileri web hesabına taşınırken (sohbetler taşındıktan sonra) bilerek hata üretilir (test için `@TestHataAdimi` parametresi). Sohbetler, okuma geçmişi, kod ve TelegramHesap ilk hallerinde kalmalı; kod kullanılmamış görünmeli.
6. **Manuel BEGIN TRAN / ROLLBACK**: kullanıcı silme sırasında bilerek `THROW`; `@@TRANCOUNT`, `XACT_STATE()` çıktıları gösterilir, kullanıcı hâlâ duruyor.
7. **Eşzamanlılık notu (bonus)**: iki oturumda aynı URL'yi ekleme; UNIQUE + `UPDLOCK, HOLDLOCK` ile tekrar oluşmadığı. Tek pencerede gösterilemezse açıklama olarak kalır.

## 6. Uygulama tasarımı

### 6.1 Yapı

```
TeknoHaber.slnx
  src/TeknoHaber.Api/          ASP.NET Core 10 Web API + wwwroot (frontend) + BackgroundService'ler
  tests/TeknoHaber.Tests/      xUnit: DB entegrasyon testleri (ayrı `TeknoHaberDB_Test` veritabanı, sql/ scriptleriyle kurulur),
                               agent araçları ve sağlayıcı yedeğe geçiş birim testleri (sahte HttpMessageHandler)
sql/                           bölüm 6.7
docs/                          tasarim.md, er-diyagrami.puml (+png, svg), iliskisel-model.md, normalizasyon.md,
                               gereksinimler.md, kurulum.md
```

Tek proje (API + arka plan servisleri + statik frontend) — bu ölçekte ayrı servislere bölmek gereksiz karmaşıklık olur.

**Veri erişimi: Dapper** (`Microsoft.Data.SqlClient`). Birden çok tabloyu birlikte değiştiren veya iş kuralı taşıyan yazmalar (haber ekleme, tarama, araştırma kaydı, hesap bağlama, kullanıcı ve kategori silme) ile karmaşık okumalar saklı yordam çağrısıdır; böylece iş kuralları SQL'de kalır ve sunumda gösterilebilir. Tek tabloluk basit yazmalar (profil, kaynak, kategori, anahtar kelime, kayıtlı haber, mesaj) parametreli SQL ifadesidir; kurallarını kısıtlar ve tetikleyiciler korur. EF Core kullanılmaz.

### 6.2 Web API uç noktaları

```
POST /api/auth/kayit, /api/auth/giris          -> JWT
POST /api/kullanici/telegram/baglama-kodu      -> { kod, deepLink, sonKullanma }
DELETE /api/kullanici/telegram                 -> bağlantıyı kaldır
GET  /api/kullanici/telegram                   -> bağlı mı, kullanıcı adı
GET  /api/haberler?kategori=&q=&kaynak=&baslangic=&bitis=&sayfa=      (sp_HaberAra)
GET  /api/haberler/okunmamis?kategori=                         (sp_OkunmamisHaberler)
GET  /api/haberler/{id}            POST /api/haberler/{id}/okundu    POST/DELETE /api/haberler/{id}/kaydet
GET  /api/kategoriler              POST/PUT/DELETE (admin)      GET /api/kategoriler/istatistik
GET  /api/kaynaklar                POST/PUT/DELETE              POST /api/kaynaklar/{id}/tara   (elle tarama)
GET  /api/taramalar?kaynak=
GET/PUT /api/kullanici/ilgi-alanlari
GET  /api/sohbetler                GET /api/sohbetler/{id}/mesajlar
POST /api/agent/mesaj   { sohbetId?, metin }  -> agent cevabı + kaynak linkleri
GET  /api/arastirmalar/{id}        (araçlar + sonuçlar)
POST /api/yonetim/transaction-demo/{senaryo}   -> 08'deki senaryoyu çalıştırır, önce/sonra sayımlarla
```

Yetki: `Kullanici.Rol` ('Kullanici' / 'Admin'); kaynak/kategori yazma işlemleri Admin. Şifre: PBKDF2 (`Rfc2898DeriveBytes`, 100k iterasyon) → `SifreHash`/`SifreTuz`.

### 6.3 Haber toplayıcı (BackgroundService)

- Tarama tetikleyicisi iki modlu (`Tarama:Mod` ayarı):
  - `IcZamanlayici` (yerel): BackgroundService her dakika uyanır.
  - `HariciTetik` (canlı): ücretsiz cron-job.org her 15 dk `POST /api/cron/tara` çağırır (`X-Cron-Anahtari` başlığı ile). Ücretsiz hostingde uygulama boşta uyuyabildiği için arka plan servisine güvenilmez.
- Her tetiklemede `TaramaAraligiDk` süresi dolmuş aktif RSS kaynaklarını tarar (bir tetiklemede en fazla 10 kaynak, istek zaman aşımına düşmemek için).
- Kaynak listesi: ulaşılabildiği kadar 45 TR ve EN teknoloji sitesi. 3 tarama üst üste hata veren kaynak otomatik pasife alınır (`vw_KaynakSaglik` ile izlenir).
- RSS/Atom okuma: `System.Xml.Linq`; DTD ve dış varlıklar kapalıdır.
- Başlık normalize, URL'den izleme parametrelerini (`utm_*`) temizleme C#'ta; tekrar kontrolü ve kategorileme SQL'de (`sp_TaramaKaydet`).
- Kategorileme varsayılan olarak **anahtar kelime tabanlı** (LLM kotası harcamaz). Agent'ın bulduğu haberler de aynı kuralla kategorilenir.

### 6.4 AI Agent

- LLM istemcisi: OpenAI uyumlu `/chat/completions` + `tools` (function calling) — `HttpClient` ile elle yazılmış ince istemci (bağımlılık yok, sağlayıcıdan bağımsız).
- Sağlayıcılar (`appsettings.json`):
  - Birincil: Groq, `https://api.groq.com/openai/v1/` (iki model sırayla denenir)
  - Yedek: Gemini, OpenAI uyumlu uç nokta `https://generativelanguage.googleapis.com/v1beta/openai/`
  - Model adları yapılandırmadadır.
- **Otomatik yedeğe geçiş**: hata veya zaman aşımında aynı soru sıradaki sağlayıcıya gönderilir. Kullanılan sağlayıcı `AgentArastirma.KullanilanSaglayici` ve `Mesaj.KullanilanModel`'e yazılır.
- Döngü: en fazla 6 araç turu; sonra cevap vermeye zorlanır.
- Araçlar:

| Araç | Ne yapar |
|---|---|
| `veritabaninda_haber_ara(sorgu, kategori?, gun?)` | `sp_HaberAra` |
| `okunmamis_haberleri_getir(kategori?, adet?)` | `sp_OkunmamisHaberler` (çağıran kullanıcı) |
| `kategorileri_listele()` | Kategori adları/slug'ları |
| `internette_haber_ara(sorgu, dil?)` | Bing News RSS araması → başlık, gerçek haber adresi, kaynak alan adı, tarih. Bulunanlar araştırma sonunda `sp_ArastirmaSonucKaydet` ile veritabanına yazılır |
| `sayfa_oku(url)` | Sayfayı indirir, HTML'den ana metni çıkarır (ilk ~3000 karakter). Sadece http/https, özel IP'ler engelli (SSRF koruması), 10 sn zaman aşımı, 2 MB sınır |
| `haberi_kaydet(haber_id, not?)` | Kullanıcının kayıtlı haberlerine ekler |

- Sistem istemi Türkçe; her haber için kaynak link vermek zorunlu; bilmediğini uydurmama.
- Konuşma geçmişi `Mesaj` tablosundan son 20 mesaj olarak yüklenir. Araç çağrıları `Mesaj`'a yazılmaz, yalnızca `AracCagrisi`'na loglanır; `Mesaj`'da user/assistant tutulur.
- İnternet araması tetiklenen her istek bir `AgentArastirma` satırı açar; her araç çağrısı `AracCagrisi`'na loglanır.

### 6.5 Telegram botu (BackgroundService)

- İki mod (`Telegram:Mod` ayarı): `LongPolling` (yerel; `getUpdates`, public URL gerekmez) ve `Webhook` (canlı; Telegram `POST /api/telegram/webhook` çağırır, `X-Telegram-Bot-Api-Secret-Token` doğrulanır, uyuyan uygulamayı uyandırır). Webhook adresi uygulama açılışında `setWebhook` ile kaydedilir.
- Telegram Bot API `HttpClient` ile çağrılır.
- `/start KOD` veya `/bagla KOD` → `sp_TelegramHesabiBagla` (bölüm 5.8). Kodsuz `/start` → `sp_TelegramKullaniciGetirVeyaOlustur` (KullaniciAdi: `tg_<chatId>`) ve web hesabını bağlamayı öneren mesaj. En son Telegram sohbeti aktif sohbettir; `/yeni` yeni `Sohbet` açar. `/son` (son haberler), `/okunmamis`, `/kategori <ad>`, `/yeni` (yeni sohbet); diğer her mesaj agent'a gider.
- Cevaplar Telegram HTML biçiminde; 4096 karakter sınırı için bölünür.

### 6.6 Frontend

- `wwwroot` içinde tek sayfa uygulama: **HTML + Vanilla JS + tek CSS dosyası**, build adımı yok.
- "Telegram Bağla" sayfası (kod, deep link, QR, geri sayım; bağlıysa kaldır butonu).
- Sayfalar: Giriş/Kayıt · Haber Akışı · Agent Sohbet · Profil · Telegram Bağla · Yönetim (kaynaklar, kategoriler, kullanıcılar, tarama geçmişi) · **Transaction Demo**.
- Mobil uyumlu tasarım.

### 6.7 Canlıya alma

- Hedef platform: MonsterASP.NET (API, arayüz ve SQL Server aynı sağlayıcıda). Adımlar `kurulum.md` içindedir.
- Gizli ayarlar yerelde user-secrets ya da anahtar dosyalarıyla (`baslat.ps1`), canlıda ortam değişkeniyle verilir.

| Ayar | Yerel | Canlı |
|---|---|---|
| Veritabanı | `.\SQLEXPRESS` | Sağlayıcının SQL Server'ı |
| `Tarama:Mod` | IcZamanlayici | HariciTetik (cron-job.org) |
| `Telegram:Mod` | LongPolling | Webhook |

## 7. Teknoloji seçimleri

| Konu | Seçenekler | Seçilen ve neden |
|---|---|---|
| Backend | ASP.NET Core / Node.js / Python FastAPI | **ASP.NET Core** — SQL Server ile aynı ekosistem |
| Veri erişimi | EF Core / Dapper + saklı yordamlar | **Dapper** — SQL açıkça görülür |
| Yapay zekâ | Ücretli API'ler / Gemini / Groq / yerel model | **Groq + Gemini yedeği** — ücretsiz, OpenAI uyumlu, otomatik geçiş |
| Web araması | Ücretli arama API'leri / Google News RSS / Bing News RSS | **Bing News RSS** — ücretsiz, anahtarsız, gerçek haber adresini verir |
| Mesajlaşma | WhatsApp / Telegram | **Telegram** — ücretsiz, doğrulama gerektirmez |
| Frontend | React / Vanilla JS | **Vanilla JS** — derleme adımı yok |

## 8. Gereksinim izlenebilirliği

| Ders gereksinimi | Teslim |
|---|---|
| Gereksinimler + E-R | `docs/gereksinimler.md`, `docs/er-diyagrami.puml` (UML sınıf diyagramı) + PNG/SVG |
| E-R → ilişkisel | `docs/iliskisel-model.md` (dönüşüm kuralları her ilişki için) |
| BCNF/3NF | `docs/normalizasyon.md` |
| Şema, kısıtlar, tipler | `sql/01`–`03` |
| Örnek veri | `sql/06_temel_veri.sql` (kategoriler, anahtar kelimeler, gerçek RSS kaynakları), `sql/06_ornek_veri.sql` (temel veri + örnek haber ve kullanıcılar) |
| İşlem scriptleri | `sql/07_islem_sorgulari.sql` |
| Saklı yordam + tetikleyici | `sql/04`, `sql/05`, test: `sql/09`, `sql/11` |
| Transaction + COMMIT/ROLLBACK testleri | `sql/08`, API: `/api/yonetim/transaction-demo/*`, frontend Transaction Demo sayfası |
| Web API + frontend | `src/TeknoHaber.Api` |

## 9. Geliştirme sırasında yapılan düzeltmeler

1. **BCNF ihlali giderildi.** `AgentArastirma` hem `SohbetID` hem `KullaniciID` tutuyordu. Bir sohbet tek kullanıcıya ait olduğu için `SohbetID → KullaniciID` vardır ve `SohbetID` anahtar değildir. `KullaniciID` kaldırıldı, `SohbetID` zorunlu yapıldı; kullanıcı `Sohbet` üzerinden bulunur. Cascade yolu çakışması da böylece ortadan kalktı.
2. **Hash sütunları artık saklanmıyor** (PERSISTED değil). `Baslik → BaslikHash` bağımlılığı saklanan şemanın parçası olmaktan çıktı.
3. **Arama ve eşleştirme sıralaması sabitlendi.** Yerel sunucu `Turkish_CI_AS`; bu sıralamada `AI` ile `ai` eşit değildir (ölçüldü). Metin karşılaştırmaları `Latin1_General_100_CI_AI` ile yapılır.
4. **`sp_TaramaHataKaydet` eklendi.** 6.3'teki "3 hatada pasife al" kuralının karşılığı olan yordam eksikti.
5. **`AtamaYontemi` `VARCHAR(15)` oldu.** `AnahtarKelime` değeri 13 karakter; `VARCHAR(12)` sütununa sığmıyordu (testte yakalandı).
6. **`AnahtarKelime.KelimeNormal` eklendi.** Hesaplanmış sütun, yalnız indekste durur; kategorilemeyi hızlandırır.
7. **Örnek haberler gerçek yayınlara bağlanmaz.** Uydurma haberler yalnız `*.teknohaber.test` örnek kaynaklarında durur; gerçek RSS kaynakları, toplayıcı yazılınca dolar.
8. **Haber yazanlar sıraya girer (`sp_HaberKilidiAl`).** Paralel taramalar deadlock'a düşüyor, birinin bütün taraması geri alınıyordu (testte yakalandı). Haber yazan üç yordam transaction başında aynı uygulama kilidini alır; okuyanlar beklemez.
9. **Okuma sayacı tetikleyicisi `UPDATE`'i de işler.** Okuma başka habere taşınırsa iki haberin sayacı da düzelir; hesap birleştirmede haber değişmediği için fark 0'dır.
10. **Adres kontrolü daraltıldı.** Yalnız `http://` ve `https://` kabul edilir.
