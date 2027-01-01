-- Temel veri: canlı kurulumda da gereken başlangıç verisi.
-- * Kategoriler ve anahtar kelimeler: otomatik kategorileme bunlarla yapılır. 'diger' kategorisi ZORUNLUDUR;
--   hiçbir anahtar kelimeye uymayan haber oraya gider (sp_TaramaKaydet, sp_ArastirmaSonucKaydet, sp_KategoriSil).
-- * RSS kaynakları GERÇEKTİR; adresler 2026-12-15'te denendi, hepsi geçerli ve güncel RSS/Atom döndürdü.
-- Uydurma haber ve örnek kullanıcı İÇERMEZ; onlar 06_ornek_veri.sql'dedir.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/* ---------- Kategoriler ---------- */

INSERT dbo.Kategori (Ad, Slug, Aciklama) VALUES
(N'Yapay Zekâ ve Makine Öğrenmesi', 'yapay-zeka',     N'Modeller, araştırmalar ve yapay zekâ ürünleri'),
(N'Yazılım ve Geliştirme',          'yazilim',        N'Programlama dilleri, araçlar, açık kaynak'),
(N'Siber Güvenlik',                 'siber-guvenlik', N'Saldırılar, açıklar ve korunma yolları'),
(N'Donanım',                        'donanim',        N'İşlemci, ekran kartı, bellek ve bilgisayar parçaları'),
(N'Mobil',                          'mobil',          N'Telefon, tablet ve mobil uygulamalar'),
(N'Oyun',                           'oyun',           N'Oyunlar, konsollar ve e-spor'),
(N'Robotik',                        'robotik',        N'Robotlar, insansız araçlar ve otomasyon'),
(N'Bilim',                          'bilim',          N'Fizik, biyoloji, enerji ve araştırma haberleri'),
(N'Uzay',                           'uzay',           N'Uzay görevleri, roketler ve astronomi'),
(N'Şirketler ve Girişimler',        'sirketler',      N'Yatırım, satın alma ve teknoloji şirketleri'),
(N'Diğer',                          'diger',          N'Hiçbir kategoriye uymayan haberler');

INSERT dbo.Kategori (Ad, Slug, Aciklama, UstKategoriID)
SELECT a.Ad, a.Slug, a.Aciklama, k.KategoriID
FROM (VALUES
    (N'Üretken Yapay Zekâ', 'uretken-yapay-zeka', N'Sohbet botları, metin ve görsel üreten modeller', 'yapay-zeka'),
    (N'Veri İhlalleri',     'veri-ihlalleri',     N'Sızan ve çalınan veriler',                        'siber-guvenlik'),
    (N'Android',            'android',            N'Android telefonlar ve sürümler',                  'mobil'),
    (N'iOS',                'ios',                N'iPhone, iPad ve iOS sürümleri',                   'mobil')
) a (Ad, Slug, Aciklama, Ust)
JOIN dbo.Kategori k ON k.Slug = a.Ust;
GO

/* ---------- Anahtar kelimeler ----------
   3 harfe kadar olan kelime tam, daha uzunu kelime başından eşleşir. Bu yüzden "uydu" yazılmaz
   ("uydurma" ile eşleşirdi). Ağırlığı 0.50 olan kelime tek başına başlıkta yetmez (0.50 x 0.40 < 0.30). */

INSERT dbo.AnahtarKelime (KategoriID, Kelime, Agirlik)
SELECT k.KategoriID, LTRIM(RTRIM(s.value)), g.Agirlik
FROM (VALUES
    ('yapay-zeka', 1.00, N'yapay zekâ,AI,artificial intelligence,makine öğrenmesi,machine learning,derin öğrenme,deep learning,sinir ağı,neural network,dil modeli,OpenAI,Anthropic,DeepMind'),
    ('yapay-zeka', 0.50, N'algoritma,model'),
    ('uretken-yapay-zeka', 1.00, N'LLM,GPT,ChatGPT,Gemini,Claude,Copilot,üretken yapay zekâ,generative,chatbot,sohbet botu,görsel üret'),
    ('yazilim', 1.00, N'yazılım,software,programlama,programming,geliştirici,developer,açık kaynak,open source,Python,JavaScript,TypeScript,GitHub,Linux,framework,derleyici,veritabanı'),
    ('yazilim', 0.50, N'kod,API,sürüm'),
    ('siber-guvenlik', 1.00, N'siber,cyber,fidye,ransomware,malware,zararlı yazılım,phishing,oltalama,hacker,güvenlik açığı,vulnerability,zero day,şifreleme,encryption,botnet'),
    ('siber-guvenlik', 0.50, N'güvenlik,security,saldırı'),
    ('veri-ihlalleri', 1.00, N'veri ihlali,veri sızıntısı,data breach,data leak,sızdırılan veri'),
    ('donanim', 1.00, N'donanım,hardware,işlemci,processor,ekran kartı,GPU,CPU,SSD,RAM,anakart,yarı iletken,semiconductor,dizüstü,laptop,monitör,çip,çipi,Nvidia,Ryzen'),
    ('mobil', 1.00, N'akıllı telefon,smartphone,telefon,tablet,katlanabilir,foldable,mobil uygulama'),
    ('mobil', 0.50, N'kamera,batarya,şarj'),
    ('android', 1.00, N'Android,Pixel,Galaxy,HyperOS,One UI'),
    ('ios', 1.00, N'iOS,iPhone,iPad,App Store'),
    ('oyun', 1.00, N'oyun,gaming,game,konsol,PlayStation,Xbox,Nintendo,Steam,espor,e spor'),
    ('robotik', 1.00, N'robot,drone,insansız hava,insansı,humanoid,otonom,autonomous,otomasyon'),
    ('bilim', 1.00, N'bilim insan,araştırmacı,scientist,researcher,fizik,physics,kuantum,quantum,biyoloji,genetik,füzyon,fusion,iklim,laboratuvar,deney'),
    ('uzay', 1.00, N'uzay,space,NASA,SpaceX,roket,rocket,astronot,astronaut,uydusu,uyduları,satellite,gezegen,planet,teleskop,telescope,Mars,galaksi'),
    ('sirketler', 1.00, N'girişim,startup,yatırım turu,yatırım aldı,funding,satın al,acquisition,halka arz,IPO,CEO,hisse,bilanço,işten çıkar,layoff'),
    ('sirketler', 0.50, N'şirket,company,milyon dolar,milyar dolar,Google,Microsoft,Apple,Meta,Amazon')
) g (Slug, Agirlik, Kelimeler)
JOIN dbo.Kategori k ON k.Slug = g.Slug
CROSS APPLY STRING_SPLIT(g.Kelimeler, N',') s;
GO

/* ---------- Kaynaklar ---------- */

INSERT dbo.Kaynak (Ad, AnaDomain, RssUrl, KaynakTuru, Dil, TaramaAraligiDk) VALUES
(N'Webrazzi',                       'webrazzi.com',         N'https://webrazzi.com/feed/',                               'RSS', 'tr', 60),
(N'ShiftDelete.Net',                'shiftdelete.net',      N'https://shiftdelete.net/feed',                             'RSS', 'tr', 30),
(N'DonanımHaber',                   'donanimhaber.com',     N'https://www.donanimhaber.com/rss/tum/',                    'RSS', 'tr', 30),
(N'Webtekno',                       'webtekno.com',         N'https://www.webtekno.com/rss.xml',                         'RSS', 'tr', 30),
(N'Log',                            'log.com.tr',           N'https://www.log.com.tr/feed/',                             'RSS', 'tr', 60),
(N'Technopat',                      'technopat.net',        N'https://www.technopat.net/feed/',                          'RSS', 'tr', 120),
(N'Chip Online',                    'chip.com.tr',          N'https://www.chip.com.tr/rss',                              'RSS', 'tr', 120),
(N'Teknoblog',                      'teknoblog.com',        N'https://www.teknoblog.com/feed/',                          'RSS', 'tr', 60),
(N'Hardware Plus',                  'hwp.com.tr',           N'https://hwp.com.tr/feed',                                  'RSS', 'tr', 60),
(N'Evrim Ağacı',                    'evrimagaci.org',       N'https://evrimagaci.org/rss.xml',                           'RSS', 'tr', 120),
(N'TRT Haber Bilim Teknoloji',      'trthaber.com',         N'https://www.trthaber.com/bilim_teknoloji_articles.rss',    'RSS', 'tr', 60),
(N'Anadolu Ajansı Bilim Teknoloji', 'aa.com.tr',            N'https://www.aa.com.tr/tr/rss/default?cat=bilim-teknoloji', 'RSS', 'tr', 60),
(N'NTV Teknoloji',                  'ntv.com.tr',           N'https://www.ntv.com.tr/teknoloji.rss',                     'RSS', 'tr', 60),
(N'Technotoday',                    'technotoday.com.tr',   N'https://www.technotoday.com.tr/feed/',                     'RSS', 'tr', 120),
(N'egirişim',                       'egirisim.com',         N'https://egirisim.com/feed/',                               'RSS', 'tr', 120),
(N'Swipeline',                      'swipeline.co',         N'https://swipeline.co/feed/',                               'RSS', 'tr', 120),
(N'BThaber',                        'bthaber.com',          N'https://www.bthaber.com/feed/',                            'RSS', 'tr', 120),
(N'TechCrunch',                     'techcrunch.com',       N'https://techcrunch.com/feed/',                             'RSS', 'en', 30),
(N'The Verge',                      'theverge.com',         N'https://www.theverge.com/rss/index.xml',                   'RSS', 'en', 30),
(N'Ars Technica',                   'arstechnica.com',      N'https://feeds.arstechnica.com/arstechnica/index',          'RSS', 'en', 60),
(N'Wired',                          'wired.com',            N'https://www.wired.com/feed/rss',                           'RSS', 'en', 60),
(N'Engadget',                       'engadget.com',         N'https://www.engadget.com/rss.xml',                         'RSS', 'en', 60),
(N'BleepingComputer',               'bleepingcomputer.com', N'https://www.bleepingcomputer.com/feed/',                   'RSS', 'en', 60),
(N'The Hacker News',                'thehackernews.com',    N'https://feeds.feedburner.com/TheHackersNews',              'RSS', 'en', 60),
(N'Krebs on Security',              'krebsonsecurity.com',  N'https://krebsonsecurity.com/feed/',                        'RSS', 'en', 240),
(N'MIT Technology Review',          'technologyreview.com', N'https://www.technologyreview.com/feed/',                   'RSS', 'en', 120),
(N'ZDNET',                          'zdnet.com',            N'https://www.zdnet.com/news/rss.xml',                       'RSS', 'en', 60),
(N'Tom''s Hardware',                'tomshardware.com',     N'https://www.tomshardware.com/feeds.xml',                   'RSS', 'en', 60),
(N'9to5Google',                     '9to5google.com',       N'https://9to5google.com/feed/',                             'RSS', 'en', 60),
(N'9to5Mac',                        '9to5mac.com',          N'https://9to5mac.com/feed/',                                'RSS', 'en', 60),
(N'Android Authority',              'androidauthority.com', N'https://www.androidauthority.com/feed/',                   'RSS', 'en', 60),
(N'GSMArena',                       'gsmarena.com',         N'https://www.gsmarena.com/rss-news-reviews.php3',           'RSS', 'en', 60),
(N'The Register',                   'theregister.com',      N'https://www.theregister.com/headlines.atom',               'RSS', 'en', 60),
(N'IEEE Spectrum',                  'spectrum.ieee.org',    N'https://spectrum.ieee.org/feeds/feed.rss',                 'RSS', 'en', 120),
(N'Space.com',                      'space.com',            N'https://www.space.com/feeds.xml',                          'RSS', 'en', 60),
(N'SpaceNews',                      'spacenews.com',        N'https://spacenews.com/feed/',                              'RSS', 'en', 120),
(N'NASA',                           'nasa.gov',             N'https://www.nasa.gov/feed/',                               'RSS', 'en', 120),
(N'ScienceDaily Technology',        'sciencedaily.com',     N'https://www.sciencedaily.com/rss/top/technology.xml',      'RSS', 'en', 120),
(N'PC Gamer',                       'pcgamer.com',          N'https://www.pcgamer.com/rss/',                             'RSS', 'en', 60),
(N'Eurogamer',                      'eurogamer.net',        N'https://www.eurogamer.net/feed',                           'RSS', 'en', 60),
(N'InfoQ',                          'infoq.com',            N'https://feed.infoq.com/',                                  'RSS', 'en', 120),
(N'GitHub Blog',                    'github.blog',          N'https://github.blog/feed/',                                'RSS', 'en', 240),
(N'Hugging Face Blog',              'huggingface.co',       N'https://huggingface.co/blog/feed.xml',                     'RSS', 'en', 240),
(N'OpenAI News',                    'openai.com',           N'https://openai.com/news/rss.xml',                          'RSS', 'en', 240),
(N'Google AI Blog',                 'blog.google',          N'https://blog.google/technology/ai/rss/',                   'RSS', 'en', 240);
GO
