# Gereksinimler

Sistem, teknoloji haberlerini sitelerin RSS yayınlarından toplar, kategorilere ayırır ve web ile Telegram'dan sunar. Kullanıcı isterse yapay zekâ ajanına yazar; ajan internette araştırma yapar ve bulduklarını veritabanına ekler.

## Kullanıcı rolleri

| Rol | Kim | Ne yapar |
|---|---|---|
| Web kullanıcısı | Kullanıcı adı ve şifresi olan kişi | Arar, okur, kaydeder, ajanla konuşur, Telegram'ını bağlar |
| Telegram kullanıcısı | Yalnız Telegram'dan yazan kişi | Haber ister, ajanla konuşur; sonradan web hesabına bağlanabilir |
| Yönetici (`Admin`) | Projeyi yöneten kişi | Kaynakları, kategorileri ve kullanıcıları yönetir |
| Toplayıcı | Arka plan servisi | Kaynakları tarar, haber ekler, hataları kaydeder |
| Agent | Yapay zekâ servisi | Araştırma yapar, bulduğu haberleri kaydeder |

## İşlevsel gereksinimler

`G` numaraları `sql/07_islem_sorgulari.sql` içindeki bloklarla aynıdır.

| No | Gereksinim | Tablolar | Yordam, görünüm veya tetikleyici |
|---|---|---|---|
| G01 | Kullanıcı eklenir, güncellenir, silinir. Silinen kullanıcının verisi de silinir; son aktif yönetici silinemez, pasife alınamaz. | Kullanici | `sp_KullaniciSil`, `trg_Kullanici_SonYonetici` |
| G02 | Kaynaklar eklenir, düzenlenir. Haberi olan kaynak silinmez, pasife alınır. | Kaynak | `trg_Kaynak_SilmeyiEngelle` |
| G03 | Kategoriler alt kategorilere ayrılabilir; her kategorinin ağırlıklı anahtar kelimeleri vardır. Silinen kategorinin haberleri "Diğer"e, alt kategorileri bir üste taşınır. | Kategori, AnahtarKelime, HaberKategori | `sp_KategoriSil`, `trg_Kategori_DonguEngelle` |
| G04 | Haberler otomatik toplanır. Aynı adres veya son 72 saatte aynı başlık ikinci kez eklenmez. | Haber, Kaynak, TaramaKaydi | `sp_HaberEkle`, `sp_TaramaKaydet` |
| G05 | Her haber en az bir kategoriye otomatik atanır; güven skoru ve atama yöntemi saklanır. | HaberKategori | `sp_HaberEkleIc` |
| G06 | Haberler metin, kategori, kaynak ve tarihe göre aranır; sonuçlar sayfalanır. | Haber, HaberKategori | `sp_HaberAra`, `vw_HaberDetay` |
| G07 | Okunan haber işaretlenir, haberin okunma sayısı güncellenir. | OkumaGecmisi, Haber | `sp_HaberOkundu`, `trg_OkumaGecmisi_Sayac` |
| G08 | Kullanıcı haberi not ekleyerek kaydeder. | KayitliHaber | |
| G09 | Kullanıcı ilgi alanlarını seçer; okumadığı haberler ilgi alanı önce gelecek şekilde listelenir. | KullaniciIlgiAlani, OkumaGecmisi | `sp_OkunmamisHaberler` |
| G10 | Kullanıcı ajanla web'den veya Telegram'dan konuşur; konuşma geçmişi saklanır. | Sohbet, Mesaj | `trg_Mesaj_SonTarih` |
| G11 | Ajanın araştırmaları, çağırdığı araçlar ve bulduğu haberler kaydedilir. Sonuçlar hep ya da hiç kuralıyla yazılır. | AgentArastirma, AracCagrisi, ArastirmaSonuc | `sp_ArastirmaSonucKaydet` |
| G12 | Telegram'dan ilk kez yazan kişi için kullanıcı otomatik oluşur. | Kullanici, TelegramHesap | `sp_TelegramKullaniciGetirVeyaOlustur` |
| G13 | Telegram hesabı tek kullanımlık, 10 dakikalık kodla web hesabına bağlanır; iki hesabın verisi birleşir. | HesapBaglamaKodu, TelegramHesap | `sp_BaglamaKoduOlustur`, `sp_TelegramHesabiBagla`, `sp_TelegramBaglantisiniKaldir` |
| G14 | Kategori istatistikleri görülür. | Kategori, HaberKategori, Haber | `sp_KategoriIstatistikleri`, `vw_KategoriIstatistik` |
| G15 | Kaynakların tarama durumu izlenir; art arda üç hatada kaynak pasife alınır. | TaramaKaydi, Kaynak | `sp_TaranacakKaynaklar`, `sp_TaramaHataKaydet`, `vw_KaynakSaglik` |
| G16 | Günün özeti sunulur: kategori başına en çok okunan üç haber. | Haber, HaberKategori | `sp_GunlukOzet` |

## Veri kuralları

| Kural | Nasıl sağlanır |
|---|---|
| Kullanıcı adı ve e-posta tekildir; Telegram kullanıcısının e-postası olmayabilir. | `UQ_Kullanici_KullaniciAdi`, filtreli tekil indeks `IX_Kullanici_Eposta` |
| Şifre düz metin saklanmaz; özet ve tuz birlikte vardır ya da ikisi de yoktur. | `CK_Kullanici_Sifre` |
| Bir kullanıcının en çok bir Telegram hesabı, bir Telegram hesabının tek kullanıcısı vardır. | `PK_TelegramHesap`, `UQ_TelegramHesap_Kullanici` |
| Aynı adres iki kez kaydedilemez. | `UQ_Haber_UrlHash` |
| Haber adresi `http://` veya `https://` ile başlar. | `CK_Haber_Url` |
| RSS kaynağının RSS adresi boş olamaz. | `CK_Kaynak_RssUrl` |
| Bir kategori kendi alt kategorisinin altına taşınamaz. | `CK_Kategori_UstKategori`, `trg_Kategori_DonguEngelle` |
| Sistemde her zaman en az bir aktif yönetici kalır. | `sp_KullaniciSil`, `trg_Kullanici_SonYonetici` |
| Güven skoru 0 ile 1 arasındadır. | `CK_HaberKategori_Skor` |
| Süren araştırmanın bitişi yoktur, bitenin vardır. | `CK_AgentArastirma_Bitis` |

## Ders gereksinimleri

| İstenen | Nerede |
|---|---|
| Gereksinimler ve E-R diyagramı | Bu belge, `er-diyagrami.puml` |
| E-R modelinden ilişkisel modele dönüşüm | `iliskisel-model.md` |
| BCNF veya 3NF | `normalizasyon.md` |
| Şema: PK, FK, kısıtlar, veri tipleri | `sql/01` - `sql/03` |
| Örnek veri | `sql/06_temel_veri.sql` (kategoriler, anahtar kelimeler, gerçek RSS kaynakları), `sql/06_ornek_veri.sql` (temel veri + örnek haber ve kullanıcılar) |
| İşlem scriptleri | `sql/07_islem_sorgulari.sql` |
| Saklı yordam ve tetikleyici | `sql/04`, `sql/05`, testler `sql/09` ve `sql/11` |
| Transaction yönetimi, COMMIT ve ROLLBACK testleri | `sql/04` içindeki yordamlar, testler `sql/08` |
| Web API ve arayüz | `src/TeknoHaber.Api` (API uçları `Uclar/`, arayüz `wwwroot/`); çalıştırma ve sayfalar `kurulum.md` |
