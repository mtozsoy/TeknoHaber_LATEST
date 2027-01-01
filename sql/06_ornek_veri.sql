-- Örnek veri (gösterim ve geliştirme için; CANLIDA ÇALIŞTIRMAYIN).
-- * Önce temel veriyi (kategoriler, anahtar kelimeler, gerçek RSS kaynakları) yükler.
-- * Haberler UYDURMADIR. Gerçek yayınlara atfedilmesin diye yalnız ".teknohaber.test" örnek kaynaklarına
--   bağlanır. ".test" uzantısı internette hiçbir zaman gerçek bir siteye çıkmaz (RFC 2606).
-- * Kullanıcıların şifre özeti rastgeledir, yani bu hesaplarla giriş yapılamaz.
-- sqlcmd ile ya da SSMS'te SQLCMD modu açıkken çalıştırılır (:r komutu için).
:r 06_temel_veri.sql
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

-- Örnek haberlerin kaynakları
INSERT dbo.Kaynak (Ad, AnaDomain, KaynakTuru, Dil) VALUES
(N'Örnek Teknoloji Gündemi', 'gundem.teknohaber.test', 'Manuel', 'tr'),
(N'Örnek Donanım Dergisi',   'dergi.teknohaber.test',  'Manuel', 'tr'),
(N'Örnek Bilim Bülteni',     'bulten.teknohaber.test', 'Manuel', 'tr'),
(N'Örnek Girişim Postası',   'posta.teknohaber.test',  'Manuel', 'tr');
GO

/* ---------- Haberler ----------
   Gerçek kayıt yolundan (sp_TaramaKaydet) geçer: kategorileri anahtar kelimeler belirler. */

CREATE TABLE #Haber (No INT IDENTITY PRIMARY KEY, Kaynak VARCHAR(10), Baslik NVARCHAR(300), Ozet NVARCHAR(600));

INSERT #Haber (Kaynak, Baslik, Ozet) VALUES
-- yapay zekâ
('gundem', N'Yapay zekâ destekli çeviri aracı 40 yeni dili destekliyor', N'Araç, az konuşulan dillerde de akıcı sonuçlar vermeyi hedefliyor.'),
('gundem', N'Küçük dil modeli tek bir dizüstü bilgisayarda çalışıyor', N'Model, internet bağlantısı olmadan metin özetleyebiliyor.'),
('bulten', N'Derin öğrenme ile röntgen görüntülerinde erken tanı', N'Araştırmacılar sistemin doktorun yerini almayacağını vurguluyor.'),
('bulten', N'Makine öğrenmesi trafik ışıklarını gerçek zamanlı ayarlıyor', N'Pilot uygulamada ortalama bekleme süresi kısaldı.'),
('gundem', N'Üretken yapay zekâ ile hazırlanan görseller etiketlenecek', N'Yeni kural, içeriğin nasıl üretildiğinin açıkça belirtilmesini istiyor.'),
('gundem', N'Kütüphaneler için geliştirilen sohbet botu kitap öneriyor', N'Chatbot, okurun önceki tercihlerine göre liste hazırlıyor.'),
('posta',  N'LLM tabanlı müşteri hizmetlerinde yanlış yanıt oranı tartışılıyor', N'Uzmanlar her yanıtın kaynağıyla gösterilmesini öneriyor.'),
('bulten', N'Sinir ağı modeli deprem artçılarını tahmin etmeyi deniyor', N'Sonuçlar umut verici olsa da yöntem henüz deneme aşamasında.'),
-- yazılım
('gundem', N'Açık kaynak metin düzenleyicinin yeni sürümü yayımlandı', N'Sürüm, büyük dosyalarda belirgin hız artışı getiriyor.'),
('gundem', N'Python topluluğu paket güvenliği için imza zorunluluğunu konuşuyor', N'Öneri, paket deposundaki sahte yüklemeleri azaltmayı amaçlıyor.'),
('dergi',  N'Linux çekirdeğinde eski sürücüler temizleniyor', N'Binlerce satır kullanılmayan kod kaldırılacak.'),
('gundem', N'Geliştirici anketi: en çok zaman hata ayıklamaya gidiyor', N'Katılımcıların yarısı test yazmaya yeterince vakit ayıramıyor.'),
('gundem', N'Veritabanı sorgularını görselleştiren ücretsiz araç', N'Araç, yavaş sorguların yürütme planını adım adım gösteriyor.'),
('posta',  N'Üniversite öğrencileri kampüs yazılımını açık kaynak yaptı', N'Proje, ders programı ve yemekhane menüsünü tek yerde topluyor.'),
('gundem', N'JavaScript çalışma ortamları arasında başlangıç hızı yarışı', N'Karşılaştırmada küçük projelerde fark az, büyük projelerde belirgin.'),
('dergi',  N'Yeni derleyici tekniği program boyutunu küçültüyor', N'Teknik, gömülü sistemlerde bellek tasarrufu sağlıyor.'),
-- siber güvenlik
('gundem', N'Hastaneleri hedef alan fidye yazılımına karşı uyarı', N'Yöneticilere çevrimdışı yedek almaları öneriliyor.'),
('gundem', N'Siber saldırı tatbikatına 30 üniversite katıldı', N'Takımlar gerçekçi bir ağ üzerinde savunma yaptı.'),
('posta',  N'Çevrim içi mağazada veri ihlali: şifrelerinizi değiştirin', N'Etkilenen kullanıcılara e-posta ile bilgi verildi.'),
('gundem', N'Kargo mesajı gibi görünen oltalama denemeleri artıyor', N'Bağlantıya tıklamadan önce gönderen adresi denetlenmeli.'),
('dergi',  N'Yaygın yönlendiricide güvenlik açığı kapatıldı', N'Kullanıcıların cihaz yazılımını güncellemesi gerekiyor.'),
('gundem', N'Parola yerine geçiş anahtarı kullananların sayısı ikiye katlandı', N'Yöntem, siber dolandırıcılığa ve güvenlik ihmallerine karşı daha dayanıklı.'),
('gundem', N'Eski kameralardan oluşan botnet çökertildi', N'Ağ, binlerce güncellenmemiş cihazdan oluşuyordu.'),
('bulten', N'Kuantum bilgisayarlara dayanıklı şifreleme standardı yaygınlaşıyor', N'Kurumlar geçiş takvimini hazırlamaya başladı.'),
-- donanım
('dergi',  N'Yeni nesil işlemci ailesi daha az güç tüketiyor', N'İlk testlerde aynı performans için yüzde 20 daha az enerji harcandı.'),
('dergi',  N'Ekran kartı fiyatlarında düşüş bekleniyor', N'Stokların artmasıyla orta seviye ürünler ucuzlayabilir.'),
('dergi',  N'SSD hızları yeni arayüzle ikiye katlandı', N'Isınma sorunu için daha büyük soğutucular gerekiyor.'),
('dergi',  N'Modüler dizüstü bilgisayarın her parçası değiştirilebiliyor', N'Üretici yedek parça kılavuzunu ücretsiz yayımladı.'),
('dergi',  N'Yarı iletken fabrikası su tüketimini yarıya indirdi', N'Arıtılan su üretimde yeniden kullanılıyor.'),
('dergi',  N'RAM seçerken hız mı gecikme mi önemli?', N'Testler, farkın kullanım alanına göre değiştiğini gösteriyor.'),
('dergi',  N'Katlanan OLED monitör prototipi tanıtıldı', N'Ekran, masada yer kaplamaması için ikiye katlanıyor.'),
('dergi',  N'Öğrencilerin tasarladığı çip ilk denemede çalıştı', N'Tasarım, açık araçlarla bir yılda tamamlandı.'),
-- mobil
('gundem', N'Katlanabilir telefonlarda menteşe ömrü uzuyor', N'Yeni menteşe 500 bin katlamaya dayanıyor.'),
('gundem', N'Android güncellemesi eski telefonlara da geliyor', N'Güncelleme, batarya kullanımını ayrıntılı gösteriyor.'),
('gundem', N'iPhone kullanıcıları için erişilebilirlik ipuçları', N'iOS içindeki az bilinen ayarlar günlük kullanımı kolaylaştırıyor.'),
('dergi',  N'Akıllı telefon kameralarında sensör boyutu yarışı', N'Büyük sensör, düşük ışıkta daha temiz kamera görüntüsü veriyor.'),
('gundem', N'Tablet satışları eğitim sayesinde yükseldi', N'Okulların toplu alımları pazarı büyüttü.'),
('dergi',  N'Telefonu 15 dakikada dolduran şarj teknolojisi', N'Üretici, hızlı şarjın batarya ömrünü etkilemediğini savunuyor.'),
('gundem', N'Mobil uygulama izinleri artık daha anlaşılır', N'Android ve iOS uygulamaları verinin nereye gittiğini açıklayacak.'),
('posta',  N'İkinci el telefon pazarında garanti dönemi', N'Yenilenmiş cihazlara en az bir yıl garanti veriliyor.'),
-- oyun
('gundem', N'Bağımsız oyun festivali bu yıl İstanbul''da', N'Festivalde 60 bağımsız yapım oynanabilecek.'),
('gundem', N'Yerli strateji oyunu ilk haftada 100 bin kopya sattı', N'Ekip, haritaları oyuncu önerileriyle genişletecek.'),
('dergi',  N'Taşınabilir oyun konsolu pil süresiyle öne çıkıyor', N'Konsol, hafif yapımlarda sekiz saat dayanıyor.'),
('gundem', N'Espor liginde üniversiteler yarışacak', N'Lig maçları haftada iki gün canlı yayımlanacak.'),
('gundem', N'Klasik macera oyunu gönüllülerce Türkçeye çevrildi', N'Çeviri iki yıl sürdü ve ücretsiz dağıtılıyor.'),
('dergi',  N'Oyunlarda kare hızı neden dalgalanır?', N'Ekran kartı kadar işlemci ve bellek de etkili.'),
('bulten', N'Oyun oynamak tepki süresini geliştiriyor mu?', N'Araştırmacılar 200 gönüllüyle altı ay çalıştı.'),
('posta',  N'Oyun girişimi ilk yatırım turunu tamamladı', N'Kaynak, yeni stüdyo kurulması için kullanılacak.'),
-- robotik
('bulten', N'Depo robotları kırılgan ürünleri taşımayı öğrendi', N'Parmaklardaki sensörler tutuş gücünü ayarlıyor.'),
('bulten', N'Yangın bölgesini haritalayan drone sürüsü', N'Hava araçları birbirleriyle haberleşerek alanı paylaşıyor.'),
('gundem', N'Otonom servis araçları kampüste denenecek', N'Araçlar ilk aşamada sürücü gözetiminde çalışacak.'),
('bulten', N'İnsansı robot merdiven çıkmayı başardı', N'Robot, dengesini yapay zekâ ile koruyor.'),
('posta',  N'Tarımda otomasyon: robot yabani otu ilaçsız temizliyor', N'Çiftçiler makineyi saatlik kiralayabiliyor.'),
('bulten', N'Ameliyat robotu için dokunma hissi geliştirildi', N'Cerrah, dokunun sertliğini elinde hissedebiliyor.'),
('gundem', N'Lise öğrencilerinin robot takımı dünya finalinde', N'Takım, parçaların çoğunu geri dönüştürülmüş malzemeden yaptı.'),
-- bilim
('bulten', N'Kuantum sensör yer altı boşluklarını görüntülüyor', N'Yöntem, kazı yapmadan inceleme olanağı sunuyor.'),
('bulten', N'Füzyon deneyinde plazma süresi rekoru', N'Ekip bir sonraki hedefin kararlılığı artırmak olduğunu söylüyor.'),
('bulten', N'Bilim insanları plastiği parçalayan enzimi hızlandırdı', N'Enzim oda sıcaklığında da etkili.'),
('bulten', N'İklim tahminleri yerel yağışı daha iyi gösteriyor', N'Yeni yöntem, dağlık bölgelerde hata payını azalttı.'),
('bulten', N'Genetik araştırması buğdayı kuraklığa dayanıklı kılıyor', N'Tarla denemeleri üç farklı bölgede sürüyor.'),
('bulten', N'Laboratuvarda üretilen deri yanık tedavisinde umut oldu', N'Klinik aşamaya gelecek yıl geçilmesi planlanıyor.'),
('bulten', N'Fizikçiler yeni bir süperiletken adayı buldu', N'Sonucun başka ekiplerce doğrulanması bekleniyor.'),
-- uzay
('bulten', N'Küp uydu projesi: öğrenci uydusu yörüngeye yerleşti', N'Uydu, tarım alanlarının görüntülerini gönderecek.'),
('bulten', N'Yeniden kullanılabilir roket ilk inişini yaptı', N'Roket, denizdeki platforma sorunsuz indi.'),
('bulten', N'Teleskop uzak bir gezegende su buharı izi gördü', N'Gezegen, yıldızına Dünya''dan daha yakın.'),
('bulten', N'Mars yüzeyinde eski göl yatağı haritalandı', N'Veriler gelecekteki iniş noktalarını belirlemede kullanılacak.'),
('bulten', N'Astronotlar için yeni nesil uzay giysisi denendi', N'Giysi, daha geniş hareket alanı sağlıyor.'),
('bulten', N'Uzay çöplerini toplayan ağ sistemi test edildi', N'Sistem, yörüngedeki eski parçaları yakalıyor.'),
('gundem', N'Amatör gökbilimcinin teleskop keşfi doğrulandı', N'Yeni kuyruklu yıldız, uluslararası gözlem ağınca izlenecek.'),
-- şirketler
('posta',  N'Sağlık teknolojisi girişimi 5 milyon dolar yatırım aldı', N'Şirket, ekibini iki katına çıkaracak.'),
('posta',  N'Bulut şirketi rakibini satın alıyor', N'Anlaşmanın yıl sonuna kadar tamamlanması bekleniyor.'),
('posta',  N'Elektrikli bisiklet girişimi halka arz hazırlığında', N'Şirket, geliri üretim hattına ayıracak.'),
('posta',  N'Teknoloji firmasında CEO değişikliği', N'Yeni yönetici göreve gelecek ay başlıyor.'),
('posta',  N'Startup hızlandırma programına başvurular başladı', N'Program, seçilen ekiplere ofis ve danışmanlık sağlıyor.'),
('posta',  N'Çip tasarım girişimi için devlet desteği', N'Destek, üç yıl boyunca araştırma giderlerini karşılayacak.'),
('posta',  N'Uzaktan çalışma kararı hisseleri etkiledi mi?', N'Analistler hisse değişimini başka nedenlere bağlıyor.'),
('posta',  N'Yapay zekâ girişimi tohum yatırım turunu kapattı', N'Yatırım, yeni bir veri merkezi için kullanılacak.'),
-- diğer
('gundem', N'Belediye parklara ücretsiz kablosuz internet kuruyor', N'İlk aşamada 25 park hizmete girecek.'),
('gundem', N'Elektrikli otobüs seferleri genişliyor', N'Yeni hatlar sabah saatlerinde daha sık çalışacak.'),
('posta',  N'Dijital göçebeler için en uygun şehirler listesi', N'Listede internet hızı ve yaşam maliyeti öne çıkıyor.'),
('gundem', N'Müzelerde artırılmış gerçeklik turu başladı', N'Ziyaretçiler eserlerin ilk hâlini görebiliyor.'),
('gundem', N'E-atık toplama noktalarının sayısı arttı', N'Eski cihazlar mahalledeki kutulara bırakılabiliyor.');

DECLARE @Alan VARCHAR(10), @KaynakID INT, @TaramaID BIGINT, @Liste dbo.HaberListesiTipi;
DECLARE alanlar CURSOR LOCAL FAST_FORWARD FOR SELECT DISTINCT Kaynak FROM #Haber ORDER BY Kaynak;
OPEN alanlar;
FETCH NEXT FROM alanlar INTO @Alan;
WHILE @@FETCH_STATUS = 0
BEGIN
    SELECT @KaynakID = KaynakID FROM dbo.Kaynak WHERE AnaDomain = @Alan + '.teknohaber.test';
    DELETE @Liste;
    -- Haberler son 30 güne yayılır; karıştırılmış sıra kategorileri günlere dağıtır, karesi son günü yoğunlaştırır.
    INSERT @Liste (Sira, Baslik, Ozet, Url, YayinTarihi)
    SELECT h.No, h.Baslik, h.Ozet, CONCAT(N'https://', @Alan, N'.teknohaber.test/haber/', h.No),
           DATEADD(MINUTE, -(k.Sira * k.Sira * 6 + 10), SYSUTCDATETIME())
    FROM #Haber h CROSS APPLY (SELECT (h.No - 1) % 8 * 11 + (h.No - 1) / 8 AS Sira) k
    WHERE h.Kaynak = @Alan;
    EXEC dbo.sp_TaramaKaydet @KaynakID = @KaynakID, @Haberler = @Liste, @TaramaID = @TaramaID OUTPUT;
    FETCH NEXT FROM alanlar INTO @Alan;
END;
CLOSE alanlar;
DEALLOCATE alanlar;
DROP TABLE #Haber;
GO

/* ---------- Kullanıcılar ---------- */

INSERT dbo.Kullanici (KullaniciAdi, Eposta, SifreHash, SifreTuz, AdSoyad, Rol) VALUES
(N'yonetici', N'yonetici@teknohaber.test', CRYPT_GEN_RANDOM(64), CRYPT_GEN_RANDOM(16), N'Örnek Yönetici', 'Admin'),
(N'ayse',     N'ayse@teknohaber.test',     CRYPT_GEN_RANDOM(64), CRYPT_GEN_RANDOM(16), N'Ayşe Örnek',     'Kullanici');

DECLARE @TelegramID INT, @Kod CHAR(8), @Son DATETIME2(0),
        @Ayse INT = (SELECT KullaniciID FROM dbo.Kullanici WHERE KullaniciAdi = N'ayse');
EXEC dbo.sp_TelegramKullaniciGetirVeyaOlustur @ChatID = 100000001, @TelegramKullaniciAdi = N'ornek_telegram', @KullaniciID = @TelegramID OUTPUT;
EXEC dbo.sp_BaglamaKoduOlustur @KullaniciID = @Ayse, @Kod = @Kod OUTPUT, @SonKullanma = @Son OUTPUT;

INSERT dbo.KullaniciIlgiAlani (KullaniciID, KategoriID)
SELECT @Ayse, KategoriID FROM dbo.Kategori WHERE Slug IN ('yapay-zeka', 'uzay', 'yazilim')
UNION ALL
SELECT @TelegramID, KategoriID FROM dbo.Kategori WHERE Slug IN ('oyun', 'mobil');

-- Okuma sayacını (Haber.OkunmaSayisi) tetikleyici doldurur.
INSERT dbo.OkumaGecmisi (KullaniciID, HaberID, Kanal)
SELECT k.KullaniciID, h.HaberID, k.Kanal
FROM dbo.Haber h
JOIN (SELECT KullaniciID, IIF(SifreHash IS NULL, 'Telegram', 'Web') AS Kanal,
             ROW_NUMBER() OVER (ORDER BY KullaniciID) + 1 AS Adim
      FROM dbo.Kullanici) k ON h.HaberID % (k.Adim * 2) = 0;

INSERT dbo.KayitliHaber (KullaniciID, HaberID, Notu)
SELECT TOP (4) @Ayse, HaberID, IIF(HaberID % 2 = 0, N'Ödev için kaynak', NULL) FROM dbo.Haber ORDER BY HaberID DESC;
INSERT dbo.KayitliHaber (KullaniciID, HaberID) SELECT TOP (2) @TelegramID, HaberID FROM dbo.Haber ORDER BY HaberID;
GO

/* ---------- Sohbetler ve agent araştırmaları ---------- */

DECLARE @Ayse INT = (SELECT KullaniciID FROM dbo.Kullanici WHERE KullaniciAdi = N'ayse'),
        @Telegram INT = (SELECT KullaniciID FROM dbo.TelegramHesap WHERE TelegramChatID = 100000001),
        @Simdi DATETIME2(3) = SYSUTCDATETIME();
DECLARE @S1 BIGINT, @S2 BIGINT, @S3 BIGINT, @S4 BIGINT, @A1 BIGINT, @A2 BIGINT, @A3 BIGINT;

INSERT dbo.Sohbet (KullaniciID, Kanal, Baslik, BaslangicTarihi) VALUES (@Ayse, 'Web', N'Füzyon enerjisi haberleri', DATEADD(DAY, -3, @Simdi));
SET @S1 = SCOPE_IDENTITY();
INSERT dbo.Sohbet (KullaniciID, Kanal, Baslik, BaslangicTarihi) VALUES (@Ayse, 'Web', N'Bugünün özeti', DATEADD(HOUR, -5, @Simdi));
SET @S2 = SCOPE_IDENTITY();
INSERT dbo.Sohbet (KullaniciID, Kanal, Baslik, BaslangicTarihi) VALUES (@Telegram, 'Telegram', N'Yeni oyunlar', DATEADD(DAY, -2, @Simdi));
SET @S3 = SCOPE_IDENTITY();
INSERT dbo.Sohbet (KullaniciID, Kanal, Baslik, BaslangicTarihi) VALUES (@Telegram, 'Telegram', N'Telefon önerisi', DATEADD(DAY, -1, @Simdi));
SET @S4 = SCOPE_IDENTITY();

-- Sohbet.SonMesajTarihi'ni tetikleyici doldurur.
INSERT dbo.Mesaj (SohbetID, Rol, Icerik, GonderimTarihi, KullanilanModel) VALUES
(@S1, 'user',      N'Füzyon enerjisiyle ilgili son haberleri bulur musun?',            DATEADD(DAY, -3, @Simdi), NULL),
(@S1, 'assistant', N'İki yeni haber buldum ve listenize ekledim.',                     DATEADD(SECOND, 25, DATEADD(DAY, -3, @Simdi)), 'gemini (ornek)'),
(@S2, 'user',      N'Bugün neler oldu?',                                               DATEADD(HOUR, -5, @Simdi), NULL),
(@S2, 'assistant', N'Bugün ilgi alanlarınızda öne çıkan haberleri sıraladım.',         DATEADD(SECOND, 8, DATEADD(HOUR, -5, @Simdi)), 'gemini (ornek)'),
(@S3, 'user',      N'Yeni çıkan bağımsız oyunları araştır',                            DATEADD(DAY, -2, @Simdi), NULL),
(@S3, 'assistant', N'Bir haber buldum.',                                               DATEADD(SECOND, 30, DATEADD(DAY, -2, @Simdi)), 'groq (ornek)'),
(@S4, 'user',      N'Katlanabilir telefon haberleri var mı?',                          DATEADD(DAY, -1, @Simdi), NULL),
(@S4, 'assistant', N'Arama servisine ulaşamadım, lütfen biraz sonra yeniden deneyin.', DATEADD(SECOND, 40, DATEADD(DAY, -1, @Simdi)), 'groq (ornek)');

INSERT dbo.AgentArastirma (SohbetID, Sorgu, BaslangicZamani) VALUES (@S1, N'füzyon enerjisi son gelişmeler', DATEADD(DAY, -3, @Simdi));
SET @A1 = SCOPE_IDENTITY();
INSERT dbo.AgentArastirma (SohbetID, Sorgu, BaslangicZamani) VALUES (@S3, N'yeni bağımsız oyunlar', DATEADD(DAY, -2, @Simdi));
SET @A2 = SCOPE_IDENTITY();
INSERT dbo.AgentArastirma (SohbetID, Sorgu, BaslangicZamani) VALUES (@S4, N'katlanabilir telefon', DATEADD(DAY, -1, @Simdi));
SET @A3 = SCOPE_IDENTITY();

DECLARE @Bulgu dbo.HaberListesiTipi;
INSERT @Bulgu (Sira, Baslik, Ozet, Url, YayinTarihi, KaynakAd, KaynakDomain, KategoriSlug) VALUES
(1, N'Füzyon reaktörü için yeni mıknatıs üretildi', N'Mıknatıs daha küçük reaktörlere olanak tanıyor.', N'https://enerji.teknohaber.test/haber/1', DATEADD(DAY, -4, @Simdi), N'Örnek Enerji Sitesi', 'enerji.teknohaber.test', 'bilim'),
(2, N'Füzyon santrali için yer seçimi başladı',     N'Üç aday bölge inceleniyor.',                      N'https://enerji.teknohaber.test/haber/2', DATEADD(DAY, -5, @Simdi), N'Örnek Enerji Sitesi', 'enerji.teknohaber.test', 'bilim');
EXEC dbo.sp_ArastirmaSonucKaydet @ArastirmaID = @A1, @Haberler = @Bulgu, @Saglayici = 'Gemini';

DELETE @Bulgu;
INSERT @Bulgu (Sira, Baslik, Ozet, Url, YayinTarihi, KaynakAd, KaynakDomain, KategoriSlug) VALUES
(1, N'Tek kişilik ekipten bulmaca oyunu', N'Oyun dört yılda tamamlandı.', N'https://oyun.teknohaber.test/haber/1', DATEADD(DAY, -3, @Simdi), N'Örnek Oyun Sitesi', 'oyun.teknohaber.test', 'oyun');
EXEC dbo.sp_ArastirmaSonucKaydet @ArastirmaID = @A2, @Haberler = @Bulgu, @Saglayici = 'Groq';

UPDATE dbo.AgentArastirma
SET Durum = 'Hata', BitisZamani = SYSUTCDATETIME(), KullanilanSaglayici = 'Groq', HataMesaji = N'Arama servisi zaman aşımına uğradı.'
WHERE ArastirmaID = @A3;

INSERT dbo.AracCagrisi (ArastirmaID, AracAdi, Parametreler, SonucOzeti, Basarili, Zaman) VALUES
(@A1, 'veritabaninda_ara', N'{"metin":"füzyon"}',                N'1 haber bulundu', 1, DATEADD(SECOND, 3,  DATEADD(DAY, -3, @Simdi))),
(@A1, 'webde_ara',         N'{"sorgu":"füzyon enerjisi"}',       N'2 sonuç döndü',   1, DATEADD(SECOND, 9,  DATEADD(DAY, -3, @Simdi))),
(@A2, 'webde_ara',         N'{"sorgu":"yeni bağımsız oyunlar"}', N'1 sonuç döndü',   1, DATEADD(SECOND, 12, DATEADD(DAY, -2, @Simdi))),
(@A3, 'webde_ara',         N'{"sorgu":"katlanabilir telefon"}',  N'Zaman aşımı',     0, DATEADD(SECOND, 30, DATEADD(DAY, -1, @Simdi)));

-- Araştırmaların bitişi başlangıçtan birkaç saniye sonra görünsün (yordam şimdiki zamanı yazar).
UPDATE dbo.AgentArastirma SET BitisZamani = DATEADD(SECOND, 28, BaslangicZamani) WHERE ArastirmaID IN (@A1, @A2, @A3);
GO
