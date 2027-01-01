# Normalizasyon

Bir tablo, her önemsiz olmayan `X → Y` fonksiyonel bağımlılığında `X` süper anahtar ise **BCNF**'dedir. Aşağıda önce ilk taslaktan BCNF'ye giden adımlar, sonra 17 tablonun tek tek kontrolü vardır.

## 1. İlk taslaktan BCNF'ye

Tek tabloya yazılmış bir haber listesi düşünelim:

```
HaberListesi(Url, Baslik, SiteAdi, SiteDomain, SiteDili, Kategoriler, KategoriAciklamasi, OkuyanEposta, OkuyanAdi, OkunmaTarihi)
```

`Kategoriler` sütununda `"Bilim, Uzay"` gibi listeler bulunur.

**Sorunlar:** Sitenin dili değişirse yüzlerce satır güncellenir (güncelleme anomalisi). Haberi olmayan site kaydedilemez (ekleme anomalisi). Bir sitenin son haberi silinince site bilgisi de kaybolur (silme anomalisi).

**1NF – her hücrede tek değer.** Liste ayrılır; her (haber, kategori, okuyan) için bir satır oluşur. Anahtar: `(Url, Kategori, OkuyanEposta)`.

**2NF – anahtarın bir parçasına bağımlılık yok.** Kısmi bağımlılıklar ayrılır:

| Bağımlılık | Yeni tablo |
|---|---|
| `Url → Baslik, SiteAdi, SiteDomain, SiteDili` | Haber |
| `Kategori → KategoriAciklamasi` | Kategori |
| `OkuyanEposta → OkuyanAdi` | Kullanici |
| `(Url, OkuyanEposta) → OkunmaTarihi` | OkumaGecmisi |
| `(Url, Kategori)` | HaberKategori |

**3NF – anahtar olmayan sütuna bağımlılık yok.** Haber içinde `Url → SiteDomain` ve `SiteDomain → SiteAdi, SiteDili` geçişli bağımlılığı kalır. Site bilgisi `Kaynak` tablosuna ayrılır, Haber'de yalnız `KaynakID` kalır.

**BCNF.** Bu noktada her bağımlılığın sol tarafı anahtardır.

## 2. Tasarım sırasında bulunan gerçek bir ihlal

İlk tasarımda `AgentArastirma(ArastirmaID, KullaniciID, SohbetID, Sorgu, ...)` vardı. Her sohbetin tek sahibi olduğu için:

```
SohbetID → KullaniciID
```

`SohbetID` bu tabloda anahtar değildir, çünkü bir sohbette birden çok araştırma yapılabilir. Bu geçişli bağımlılık hem 3NF'yi hem BCNF'yi bozar. Pratikteki sonucu da gerçektir: Telegram hesabı web hesabına bağlanırken sohbetin sahibi değişir; araştırmadaki kopya güncellenmezse iki tablo farklı kullanıcı gösterir.

**Çözüm:** `KullaniciID` kaldırıldı, `SohbetID` zorunlu yapıldı. Kullanıcı `AgentArastirma ⋈ Sohbet` ile bulunur; ayrıştırma kayıpsızdır, çünkü ortak sütun `SohbetID`, `Sohbet` tablosunun anahtarıdır.

## 3. Tablo tablo kontrol

Her satırda tablonun bütün önemsiz olmayan bağımlılıkları aday anahtarlardan çıkar. "diğer" tablonun kalan bütün sütunlarıdır.

| Tablo | Aday anahtarlar | Fonksiyonel bağımlılıklar | Sonuç |
|---|---|---|---|
| Kullanici | KullaniciID; KullaniciAdi | KullaniciID → diğer; KullaniciAdi → diğer; Eposta (boş değilse) → diğer | BCNF |
| TelegramHesap | TelegramChatID; KullaniciID | TelegramChatID → diğer; KullaniciID → diğer | BCNF |
| HesapBaglamaKodu | Kod | Kod → diğer | BCNF |
| Kategori | KategoriID; Ad; Slug | KategoriID → diğer; Ad → diğer; Slug → diğer | BCNF |
| AnahtarKelime | KelimeID; (KategoriID, Kelime) | KelimeID → diğer; (KategoriID, Kelime) → diğer | BCNF |
| Kaynak | KaynakID; AnaDomain | KaynakID → diğer; AnaDomain → diğer; RssUrl (boş değilse) → diğer | BCNF |
| Haber | HaberID; Url | HaberID → diğer; Url → diğer | BCNF |
| HaberKategori | (HaberID, KategoriID) | (HaberID, KategoriID) → GuvenSkoru, AtamaYontemi | BCNF |
| TaramaKaydi | TaramaID | TaramaID → diğer | BCNF |
| OkumaGecmisi | (KullaniciID, HaberID) | (KullaniciID, HaberID) → OkunmaTarihi, Kanal | BCNF |
| KayitliHaber | (KullaniciID, HaberID) | (KullaniciID, HaberID) → KayitTarihi, Notu | BCNF |
| KullaniciIlgiAlani | (KullaniciID, KategoriID) | (KullaniciID, KategoriID) → EklenmeTarihi | BCNF |
| Sohbet | SohbetID | SohbetID → diğer | BCNF |
| Mesaj | MesajID | MesajID → diğer | BCNF |
| AgentArastirma | ArastirmaID | ArastirmaID → diğer | BCNF |
| ArastirmaSonuc | (ArastirmaID, HaberID); (ArastirmaID, Sira) | (ArastirmaID, HaberID) → Sira; (ArastirmaID, Sira) → HaberID | BCNF |
| AracCagrisi | CagriID | CagriID → diğer | BCNF |

`Eposta` ve `RssUrl` boş olabildiği için aday anahtar sayılmaz; dolu olduklarında filtreli tekil indeks onları tekil tutar, yani sol taraf yine satırı tek başına belirler.

### Ek bağımlılık kontrolleri

- **HesapBaglamaKodu: `OlusturmaZamani → SonKullanmaZamani` var mı?** Bugün süre hep 10 dakikadır, ama bu yordamdaki bir ayardır, veri kuralı değildir. Süre değişirse eski kodlar eski süreyi korumalıdır; bu yüzden iki zaman da saklanır ve bağımlılık yoktur.
- **HaberKategori: `AtamaYontemi → GuvenSkoru` var mı?** Hayır. Anahtar kelimeyle atanan haberlerin skorları birbirinden farklıdır.
- **Mesaj: `SohbetID → Kanal`?** Kanal yalnız `Sohbet` tablosundadır, mesajda tekrarlanmaz.

## 4. Türetilen sütunlar

### Hesaplanmış sütunlar

`Haber.UrlHash`, `Haber.BaslikHash` ve `AnahtarKelime.KelimeNormal` başka sütundan hesaplanır. Örneğin `Baslik → BaslikHash` vardır ve `Baslik` anahtar değildir. Bu sütunlar elle yazılan veri olsaydı BCNF bozulurdu. SQL Server'da hesaplanmış sütun olarak tanımlandılar ve `PERSISTED` değiller: tablo satırında saklanmaz, yalnız indekste bulunurlar. Değeri her zaman sunucu ürettiği için kaynak sütunla çelişemez, güncelleme anomalisi oluşmaz. Temel ilişki bunlar olmadan tanımlanır ve BCNF'dedir.

Neden gerekli: `Url` 2000 bayta kadar çıkabilir, tekil indeks anahtarı ise en çok 1700 bayttır; 32 baytlık özet bu sınırı aşmaz.

### Bilerek saklanan iki sütun

| Sütun | Neyden türer | Neden saklanıyor | Nasıl tutarlı kalıyor |
|---|---|---|---|
| `Haber.OkunmaSayisi` | `COUNT(OkumaGecmisi)` | Her listelemede sayım yapmamak için | `trg_OkumaGecmisi_Sayac` |
| `Sohbet.SonMesajTarihi` | `MAX(Mesaj.GonderimTarihi)` | Sohbet listesini son mesaja göre sıralamak için | `trg_Mesaj_SonTarih` |

Bunlar tablo içi bir bağımlılık değildir: değer başka tablodan gelir, kendi tablosunda yalnız anahtara bağlıdır. Yani BCNF bozulmaz; tablolar arası bir tekrar vardır ve tetikleyiciyle yönetilir. Okuma eklenince, silinince veya başka habere taşınınca sayaç düzelir. `SonMesajTarihi` yalnız yeni mesajla ilerler: sistemde tek mesaj silme işlemi yoktur, mesajlar ancak sohbetle birlikte silinir.

Derste örnek verilen "satıştan sonra stok güncelleme" ile aynı kalıptır.
