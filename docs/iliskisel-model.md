# E-R modelinden ilişkisel modele

Diyagramlar: `er-diyagrami.puml` (kavramsal ve mantıksal).

## Uygulanan kurallar

1. **Varlık → tablo.** Her varlık bir tablo, her basit nitelik bir sütun olur. Doğal anahtarı olan varlıkta o anahtar kullanılır (`TelegramHesap.TelegramChatID`, `HesapBaglamaKodu.Kod`); diğerlerine `IDENTITY` anahtar verilir, doğal adaylar `UNIQUE` ile korunur.
2. **1:N → yabancı anahtar N tarafında.** N tarafının katılımı zorunluysa sütun `NOT NULL` olur.
3. **1:0..1 → yabancı anahtar isteğe bağlı tarafta, `UNIQUE` ile.** Böylece zorunlu tarafta boş sütun oluşmaz.
4. **M:N → ilişki tablosu.** Birincil anahtar iki yabancı anahtarın birleşimidir; ilişkinin nitelikleri bu tabloya yazılır.
5. **Kendine ilişki → aynı tabloya yabancı anahtar.** Kök kayıtta `NULL` olur.
6. **Türetilen nitelik → hesaplanmış sütun** ya da gerekçesi yazılarak tetikleyiciyle güncellenen sütun (bkz. `normalizasyon.md`).

## İlişkilerin dönüşümü

| E-R ilişkisi | Çokluk | Kural | Sonuç | Silme davranışı |
|---|---|---|---|---|
| Kullanici – TelegramHesap | 1 : 0..1 | 3 | `TelegramHesap.KullaniciID` FK, UNIQUE, NOT NULL | CASCADE |
| Kullanici – HesapBaglamaKodu | 1 : N | 2 | `HesapBaglamaKodu.KullaniciID` FK | CASCADE |
| Kategori – Kategori (üst) | 0..1 : N | 5 | `Kategori.UstKategoriID` FK, NULL olabilir | NO ACTION |
| Kategori – AnahtarKelime | 1 : N | 2 | `AnahtarKelime.KategoriID` FK | CASCADE |
| Kaynak – Haber | 1 : N | 2 | `Haber.KaynakID` FK | NO ACTION; tetikleyici kaynağı pasife alır |
| Kaynak – TaramaKaydi | 1 : N | 2 | `TaramaKaydi.KaynakID` FK | NO ACTION; haberi olmayan kaynakta tetikleyici siler |
| Haber – Kategori | M : N, nitelikli | 4 | `HaberKategori(HaberID, KategoriID, GuvenSkoru, AtamaYontemi)` | Haber: CASCADE, Kategori: NO ACTION |
| Kullanici – Haber (okur) | M : N, nitelikli | 4 | `OkumaGecmisi(KullaniciID, HaberID, OkunmaTarihi, Kanal)` | CASCADE |
| Kullanici – Haber (kaydeder) | M : N, nitelikli | 4 | `KayitliHaber(KullaniciID, HaberID, KayitTarihi, Notu)` | CASCADE |
| Kullanici – Kategori (ilgilenir) | M : N, nitelikli | 4 | `KullaniciIlgiAlani(KullaniciID, KategoriID, EklenmeTarihi)` | CASCADE |
| Kullanici – Sohbet | 1 : N | 2 | `Sohbet.KullaniciID` FK | CASCADE |
| Sohbet – Mesaj | 1 : N | 2 | `Mesaj.SohbetID` FK | CASCADE |
| Sohbet – AgentArastirma | 1 : N | 2 | `AgentArastirma.SohbetID` FK | CASCADE |
| AgentArastirma – AracCagrisi | 1 : N | 2 | `AracCagrisi.ArastirmaID` FK | CASCADE |
| AgentArastirma – Haber | M : N, nitelikli | 4 | `ArastirmaSonuc(ArastirmaID, HaberID, Sira)` | Araştırma: CASCADE, Haber: NO ACTION |

"Her haberin en az bir kategorisi olur" kuralı (`1..*`) tablo kısıtıyla ifade edilemez; haber ile kategorisini aynı transaction'da yazan `sp_HaberEkleIc` sağlar.

## Sonuç şema

Birincil anahtar **kalın**, yabancı anahtar *eğik* yazılmıştır.

- Kullanici(**KullaniciID**, KullaniciAdi, Eposta, SifreHash, SifreTuz, AdSoyad, KayitTarihi, Rol, AktifMi)
- TelegramHesap(**TelegramChatID**, *KullaniciID*, TelegramKullaniciAdi, BaglanmaTarihi)
- HesapBaglamaKodu(**Kod**, *KullaniciID*, OlusturmaZamani, SonKullanmaZamani, KullanilmaZamani)
- Kategori(**KategoriID**, Ad, Slug, Aciklama, *UstKategoriID*)
- AnahtarKelime(**KelimeID**, *KategoriID*, Kelime, Agirlik, KelimeNormal)
- Kaynak(**KaynakID**, Ad, AnaDomain, RssUrl, KaynakTuru, Dil, TaramaAraligiDk, AktifMi, EklenmeTarihi, AktiflesmeTaramaID)
- Haber(**HaberID**, *KaynakID*, Baslik, Ozet, Url, UrlHash, BaslikHash, GorselUrl, YayinTarihi, EklenmeTarihi, EklemeYolu, OkunmaSayisi)
- HaberKategori(***HaberID***, ***KategoriID***, GuvenSkoru, AtamaYontemi)
- TaramaKaydi(**TaramaID**, *KaynakID*, BaslangicZamani, BitisZamani, Durum, BulunanSayisi, EklenenSayisi, TekrarSayisi, HataliSayisi, HataMesaji)
- OkumaGecmisi(***KullaniciID***, ***HaberID***, OkunmaTarihi, Kanal)
- KayitliHaber(***KullaniciID***, ***HaberID***, KayitTarihi, Notu)
- KullaniciIlgiAlani(***KullaniciID***, ***KategoriID***, EklenmeTarihi)
- Sohbet(**SohbetID**, *KullaniciID*, Kanal, Baslik, BaslangicTarihi, SonMesajTarihi)
- Mesaj(**MesajID**, *SohbetID*, Rol, Icerik, GonderimTarihi, KullanilanModel)
- AgentArastirma(**ArastirmaID**, *SohbetID*, Sorgu, Durum, BaslangicZamani, BitisZamani, KullanilanSaglayici, HataMesaji)
- ArastirmaSonuc(***ArastirmaID***, ***HaberID***, Sira)
- AracCagrisi(**CagriID**, *ArastirmaID*, AracAdi, Parametreler, SonucOzeti, Basarili, Zaman)

`UrlHash`, `BaslikHash` ve `KelimeNormal` hesaplanmış sütunlardır.
