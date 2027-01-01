const $ = (id) => document.getElementById(id);

let kayitModu = false;
let sayacZamanlayici = null;
let durumZamanlayici = null;

// API çağrısı; giriş yapıldıysa token'ı ekler
async function api(yol, yontem = "GET", govde) {
  const basliklar = {};
  const token = sessionStorage.getItem("token");
  if (token) basliklar.Authorization = "Bearer " + token;
  if (govde) basliklar["Content-Type"] = "application/json";

  const cevap = await fetch(yol, {
    method: yontem,
    headers: basliklar,
    body: govde ? JSON.stringify(govde) : undefined,
  });

  if (cevap.status === 401 && token) {
    // istek yoldayken token yenilendiyse (şifre değişti) oturum kapatılmaz
    if (token === sessionStorage.getItem("token")) cikisYap();
    throw new Error("Oturum süresi doldu, tekrar giriş yap.");
  }
  const veri = cevap.status === 204 ? null : await cevap.json().catch(() => null);
  if (!cevap.ok) throw new Error(veri?.hata ?? "İstek başarısız (" + cevap.status + ")");
  return veri;
}

// ---------- giriş / kayıt ----------

function modSec(kayit) {
  kayitModu = kayit;
  $("sekme-giris").classList.toggle("secili", !kayit);
  $("sekme-kayit").classList.toggle("secili", kayit);
  $("eposta-alani").hidden = !kayit;
  $("giris-formu").eposta.disabled = !kayit; // gizliyken doğrulanıp girişi engellemesin
  $("ad-etiketi").textContent = kayit ? "Kullanıcı adı" : "Kullanıcı adı veya e-posta";
  $("giris-dugmesi").textContent = kayit ? "Kayıt ol" : "Giriş yap";
  $("giris-hatasi").textContent = "";
}

$("sekme-giris").onclick = () => modSec(false);
$("sekme-kayit").onclick = () => modSec(true);

$("giris-formu").onsubmit = async (olay) => {
  olay.preventDefault();
  const form = new FormData(olay.target);
  $("giris-hatasi").textContent = "";
  try {
    const sonuc = await api(kayitModu ? "/api/auth/kayit" : "/api/auth/giris", "POST", {
      kullaniciAdi: form.get("kullaniciAdi"),
      sifre: form.get("sifre"),
      eposta: kayitModu ? form.get("eposta") : undefined,
    });
    sessionStorage.setItem("token", sonuc.token);
    sessionStorage.setItem("kullaniciAdi", sonuc.kullaniciAdi);
    sessionStorage.setItem("rol", sonuc.rol ?? "Kullanici");
    olay.target.reset();
    ekraniKur();
  } catch (e) {
    $("giris-hatasi").textContent = e.message;
  }
};

function cikisYap() {
  sessionStorage.clear();
  zamanlayicilariDurdur();
  ekraniTemizle();
  ekraniKur();
}

// Aynı sekmede sonra giren kişi öncekinin yazdıklarını ve listelerini görmesin.
function ekraniTemizle() {
  for (const form of document.querySelectorAll("form")) form.reset();
  for (const id of ["haber-hatasi", "profil-mesaji", "sifre-mesaji", "ilgi-mesaji", "profil-hatasi", "yonetim-hatasi",
    "demo-hatasi", "hata", "sayfa-bilgisi", "profil-bilgi"]) $(id).textContent = "";
  for (const id of ["haber-listesi", "kayitli-liste", "ilgi-listesi", "demo-listesi", "kaynak-tablosu", "kategori-tablosu",
    "istatistik-tablosu", "kullanici-tablosu", "tarama-tablosu"]) $(id).replaceChildren();
  haberDurumu.sayfa = 1;
  suzgecleriAyarla();
  kategoriFormunuSifirla();
  kelimeleriKapat();
  sohbetAc(null);
  $("sohbet-sec").replaceChildren(new Option("Yeni sohbet", ""));
}
$("cikis").onclick = cikisYap;

// ---------- Telegram bağlantısı ----------

function goster(bolum) {
  for (const id of ["kod-yok", "kod-var", "bagli"]) $(id).hidden = id !== bolum;
}

function zamanlayicilariDurdur() {
  clearInterval(sayacZamanlayici);
  clearInterval(durumZamanlayici);
}

function botAdiniYaz(ad) {
  if (!ad) {
    $("bot-adimi").textContent = "Telegram'da botu başlat.";
    return;
  }
  const link = document.createElement("a");
  link.href = "https://t.me/" + ad;
  link.target = "_blank";
  link.rel = "noopener";
  link.textContent = "@" + ad;
  $("bot-adimi").replaceChildren("Telegram'da ", link, " botunu başlat.");
}

function bagliGoster(durum) {
  zamanlayicilariDurdur();
  const ad = durum.telegramKullaniciAdi ? "@" + durum.telegramKullaniciAdi + " · " : "";
  const tarih = new Date(durum.baglanmaTarihi).toLocaleString("tr-TR");
  $("bagli-bilgi").textContent = ad + tarih + " tarihinde bağlandı";
  goster("bagli");
}

function kodYokGoster(yazi = "Henüz kod oluşturulmadı.") {
  zamanlayicilariDurdur();
  $("kod-yok-yazisi").textContent = yazi;
  goster("kod-yok");
}

async function durumGetir() {
  $("hata").textContent = "";
  try {
    const durum = await api("/api/kullanici/telegram");
    botAdiniYaz(durum.botKullaniciAdi);
    durum.bagli ? bagliGoster(durum) : kodYokGoster();
  } catch (e) {
    $("hata").textContent = e.message;
  }
}

async function kodOlustur() {
  $("hata").textContent = "";
  try {
    const sonuc = await api("/api/kullanici/telegram/baglama-kodu", "POST");
    zamanlayicilariDurdur();

    $("kod").textContent = sonuc.kod;
    $("komut").textContent = "/bagla " + sonuc.kod;
    $("qr").hidden = !sonuc.qr;
    $("bot-linki").hidden = !sonuc.deepLink;
    if (sonuc.qr) $("qr").src = sonuc.qr;
    if (sonuc.deepLink) $("bot-linki").href = sonuc.deepLink;
    goster("kod-var");

    // geri sayım
    const bitis = Date.now() + sonuc.kalanSaniye * 1000;
    const say = () => {
      const kalan = Math.max(0, Math.round((bitis - Date.now()) / 1000));
      const dakika = String(Math.floor(kalan / 60)).padStart(2, "0");
      const saniye = String(kalan % 60).padStart(2, "0");
      $("sayac").textContent = dakika + ":" + saniye;
      if (kalan === 0) kodYokGoster("Kodun süresi doldu.");
    };
    say();
    sayacZamanlayici = setInterval(say, 1000);

    // bot bağlayınca sayfa kendiliğinden güncellensin
    durumZamanlayici = setInterval(async () => {
      try {
        const durum = await api("/api/kullanici/telegram");
        if (durum.bagli) bagliGoster(durum);
      } catch {
        // geçici hata: bir sonraki turda tekrar dener
      }
    }, 3000);
  } catch (e) {
    $("hata").textContent = e.message;
  }
}

for (const dugme of document.querySelectorAll("[data-kod-olustur]")) dugme.onclick = kodOlustur;

$("kaldir").onclick = async () => {
  if (!confirm("Telegram bağlantısı kaldırılsın mı? Verilerin web hesabında kalır.")) return;
  try {
    await api("/api/kullanici/telegram", "DELETE");
    await durumGetir();
  } catch (e) {
    $("hata").textContent = e.message;
  }
};

// ---------- agent sohbet ----------

let sohbetId = null;
let sohbetGorunumu = 0; // her sohbet değişiminde artar; geç gelen cevap başka sohbete yazılmasın

// [başlık](adres), **kalın** ve çıplak adresleri öğeye çevirir (innerHTML kullanılmaz)
function bicimle(kutu, metin) {
  const kalip = /\[([^\]\n]+)\]\((https?:\/\/[^\s)]+)\)|\*\*([^*\n]+)\*\*|(https?:\/\/[^\s)<]+)/g;
  let son = 0;
  for (const m of metin.matchAll(kalip)) {
    kutu.append(metin.slice(son, m.index));
    const adres = m[2] ?? m[4];
    const oge = document.createElement(adres ? "a" : "b");
    if (adres) {
      oge.href = adres;
      oge.target = "_blank";
      oge.rel = "noopener noreferrer";
    }
    oge.textContent = m[1] ?? m[3] ?? m[4];
    kutu.append(oge);
    son = m.index + m[0].length;
  }
  kutu.append(metin.slice(son));
}

function mesajEkle(rol, metin, araclar = []) {
  const kutu = document.createElement("div");
  kutu.className = "mesaj " + rol;
  bicimle(kutu, metin);

  // kullanılan araçlar açılır panelde
  if (araclar.length) {
    const panel = document.createElement("details");
    const ozet = document.createElement("summary");
    ozet.textContent = "Kullanılan araçlar (" + araclar.length + ")";
    const liste = document.createElement("ul");
    for (const a of araclar) {
      const satir = document.createElement("li");
      satir.textContent = (a.basarili ? "✓ " : "✗ ") + a.ad + " — " + a.sonuc;
      liste.append(satir);
    }
    panel.append(ozet, liste);
    kutu.append(panel);
  }

  $("mesajlar").append(kutu);
  $("mesajlar").scrollTop = $("mesajlar").scrollHeight;
  return kutu;
}

async function sohbetListesi() {
  const sohbetler = await api("/api/sohbetler");
  const secim = $("sohbet-sec");
  secim.replaceChildren(new Option("Yeni sohbet", ""));
  for (const s of sohbetler) secim.add(new Option("[" + s.kanal + "] " + s.ilkMesaj.slice(0, 60), s.sohbetID));
  secim.value = sohbetId ?? "";
}

async function sohbetAc(id) {
  const gorunum = ++sohbetGorunumu;
  sohbetId = id;
  $("mesajlar").replaceChildren();
  if (!id) return;
  try {
    const mesajlar = await api("/api/sohbetler/" + id + "/mesajlar");
    if (gorunum !== sohbetGorunumu) return;
    for (const m of mesajlar) mesajEkle(m.rol, m.icerik);
  } catch (e) {
    if (gorunum === sohbetGorunumu) mesajEkle("assistant", e.message);
  }
}

$("sohbet-sec").onchange = (olay) => sohbetAc(Number(olay.target.value) || null);

$("yeni-sohbet").onclick = () => {
  $("sohbet-sec").value = "";
  sohbetAc(null);
};

$("soru-formu").onsubmit = async (olay) => {
  olay.preventDefault();
  const form = olay.target;
  const soru = form.soru.value.trim();
  if (!soru) return;

  const dugme = form.querySelector("button");
  dugme.disabled = true;
  form.reset();
  mesajEkle("user", soru);
  const bekleme = mesajEkle("assistant", "Düşünüyor…");
  const gorunum = sohbetGorunumu;
  const token = sessionStorage.getItem("token");
  try {
    const sonuc = await api("/api/agent/mesaj", "POST", { sohbetId, metin: soru });
    if (token !== sessionStorage.getItem("token")) return; // bu arada çıkış yapıldı
    if (gorunum === sohbetGorunumu) {
      bekleme.remove();
      mesajEkle("assistant", sonuc.cevap, sonuc.araclar);
      sohbetId = sonuc.sohbetId;
    } else if (sohbetId === sonuc.sohbetId) {
      await sohbetAc(sohbetId); // başka sohbete gidip geri dönüldü: cevap geçmişten gelir
    }
    await sohbetListesi();
  } catch (e) {
    bekleme.textContent = e.message;
  } finally {
    dugme.disabled = false;
  }
};

// ---------- ortak yardımcılar ----------

const yoneticiMi = () => sessionStorage.getItem("rol") === "Admin";

// Öğe üretir; veriler her zaman textContent ile yazılır (innerHTML kullanılmaz).
function el(etiket, ozellikler = {}, ...cocuklar) {
  const oge = document.createElement(etiket);
  for (const [ad, deger] of Object.entries(ozellikler)) {
    if (deger === undefined || deger === null || deger === false) continue;
    if (ad.startsWith("on")) oge[ad] = deger;
    else if (ad === "class") oge.className = deger;
    else oge.setAttribute(ad, deger === true ? "" : deger);
  }
  oge.append(...cocuklar.flat().filter((c) => c !== null && c !== undefined && c !== false));
  return oge;
}

const tarihYaz = (t) => (t ? new Date(t).toLocaleString("tr-TR", { dateStyle: "short", timeStyle: "short" }) : "—");

function tablo(hedef, basliklar, satirlar) {
  hedef.replaceChildren(
    el("thead", {}, el("tr", {}, basliklar.map((b) => el("th", {}, b)))),
    el("tbody", {}, satirlar.length ? satirlar : [el("tr", {}, el("td", { colspan: basliklar.length, class: "bos" }, "Kayıt yok."))]),
  );
}

// ---------- haber akışı ----------

let kategoriler = [];
const haberDurumu = { sayfa: 1, toplam: 0, boyut: 20 };

async function kategorileriGetir() {
  kategoriler = await api("/api/kategoriler");
  const secim = $("haber-filtresi").kategori;
  const secili = secim.value;
  secim.replaceChildren(new Option("Bütün kategoriler", ""), ...kategoriler.map((k) => new Option(k.ad, k.kategoriID)));
  secim.value = secili;
}

function haberKarti(h) {
  const kart = el("article", { class: "kart haber" + (h.okundu ? " okundu" : "") });
  const baslik = el("a", { class: "haber-baslik", href: h.url, target: "_blank", rel: "noopener noreferrer" }, h.baslik);
  // açınca okundu işaretlenir; okunma sayacını veritabanındaki tetikleyici artırır
  baslik.onclick = () => {
    if (h.okundu) return;
    h.okundu = true;
    kart.classList.add("okundu");
    api("/api/haberler/" + h.haberID + "/okundu", "POST").catch(() => {});
  };

  const kaydet = el("button", { type: "button", class: "ikincil kucuk" });
  const hataYeri = () => $(kart.closest("#kayitli-liste") ? "profil-hatasi" : "haber-hatasi");
  const kaydetYaz = () => (kaydet.textContent = h.kaydedildi ? "★ Kaydedildi" : "☆ Kaydet");
  kaydetYaz();
  kaydet.onclick = async () => {
    kaydet.disabled = true;
    hataYeri().textContent = "";
    try {
      await api("/api/haberler/" + h.haberID + "/kaydet", h.kaydedildi ? "DELETE" : "POST", h.kaydedildi ? undefined : {});
      h.kaydedildi = !h.kaydedildi;
      h.notu = null;
      notFormu.hidden = true;
      kaydetYaz();
      notYaz();
      const kayitliListe = kart.closest("#kayitli-liste");
      if (kayitliListe && !h.kaydedildi) {
        kart.remove();
        if (!kayitliListe.children.length) kayitliListe.append(kayitliHaberYok());
      }
    } catch (e) {
      hataYeri().textContent = e.message;
    } finally {
      kaydet.disabled = false;
    }
  };

  // not yalnız kaydedilmiş habere yazılır; boş gönderilirse not silinir
  const notMetni = el("p", { class: "haber-not" });
  const notDugmesi = el("button", { type: "button", class: "ikincil kucuk" });
  const notGirdisi = el("input", { maxlength: 500, placeholder: "Not (boş bırakılırsa silinir)", "aria-label": "Not" });
  const notFormu = el("form", { class: "not-formu", hidden: true }, notGirdisi, el("button", { type: "submit", class: "ana kucuk" }, "Notu kaydet"));
  const notYaz = () => {
    notMetni.textContent = h.notu ? "Not: " + h.notu : "";
    notMetni.hidden = !h.notu;
    notDugmesi.hidden = !h.kaydedildi;
    notDugmesi.textContent = h.notu ? "Notu düzenle" : "Not ekle";
  };
  notYaz();
  notDugmesi.onclick = () => {
    notFormu.hidden = !notFormu.hidden;
    notGirdisi.value = h.notu ?? "";
    if (!notFormu.hidden) notGirdisi.focus();
  };
  notFormu.onsubmit = async (olay) => {
    olay.preventDefault();
    const not = notGirdisi.value.trim() || null;
    try {
      await api("/api/haberler/" + h.haberID + "/kaydet", "POST", { not });
      h.notu = not;
      notFormu.hidden = true;
      notYaz();
    } catch (e) {
      hataYeri().textContent = e.message;
    }
  };

  const etiketler = (h.kategoriler ?? "").split(",").map((k) => k.trim()).filter(Boolean);
  kart.append(
    h.gorselUrl ? el("img", { src: h.gorselUrl, alt: "", loading: "lazy", referrerpolicy: "no-referrer", onerror: (o) => o.target.remove() }) : "",
    el("div", { class: "haber-govde" },
      baslik,
      h.ozet ? el("p", { class: "haber-ozet" }, h.ozet) : "",
      el("div", { class: "haber-alt" },
        el("span", {}, h.kaynakAd),
        el("span", {}, tarihYaz(h.yayinTarihi ?? h.eklenmeTarihi)),
        el("span", {}, "👁 " + h.okunmaSayisi),
        etiketler.map((k) => el("span", { class: "etiket" }, k)),
        kaydet,
        notDugmesi,
      ),
      notMetni,
      notFormu,
    ),
  );
  return kart;
}

async function haberleriGetir() {
  const form = $("haber-filtresi");
  const liste = $("haber-listesi");
  $("haber-hatasi").textContent = "";
  try {
    if (form.gorunum.value === "ozet") {
      const ozet = await api("/api/haberler/gunluk-ozet");
      const gruplar = Map.groupBy(ozet.haberler, (h) => h.kategori);
      liste.replaceChildren(...(gruplar.size ? [] : [el("p", { class: "bos" }, "Bugün henüz haber yok.")]));
      for (const [kategori, haberler] of gruplar) {
        liste.append(el("h3", { class: "ozet-baslik" }, kategori));
        for (const h of haberler)
          liste.append(el("div", { class: "kart haber" }, el("div", { class: "haber-govde" },
            el("a", { class: "haber-baslik", href: h.url, target: "_blank", rel: "noopener noreferrer" }, h.sira + ". " + h.baslik),
            el("div", { class: "haber-alt" }, "👁 " + h.okunmaSayisi + " okunma"))));
      }
      $("sayfa-bilgisi").textContent = "";
      $("onceki-sayfa").hidden = $("sonraki-sayfa").hidden = true;
      return;
    }

    const p = new URLSearchParams({ sayfa: haberDurumu.sayfa, boyut: haberDurumu.boyut });
    if (form.kategori.value) p.set("kategori", form.kategori.value);
    const okunmamis = form.gorunum.value === "okunmamis";
    if (!okunmamis && form.q.value.trim()) p.set("q", form.q.value.trim());
    const sonuc = await api((okunmamis ? "/api/haberler/okunmamis?" : "/api/haberler?") + p);

    // sayfadaki haberler okununca liste kısalır ve bu sayfa kalmayabilir: bir öncekine dönülür
    if (!sonuc.haberler.length && haberDurumu.sayfa > 1) {
      haberDurumu.sayfa--;
      return haberleriGetir();
    }

    haberDurumu.toplam = sonuc.toplam;
    liste.replaceChildren(...(sonuc.haberler.length ? sonuc.haberler.map(haberKarti) : [el("p", { class: "bos" }, "Haber bulunamadı.")]));
    const sayfaSayisi = Math.max(1, Math.ceil(sonuc.toplam / haberDurumu.boyut));
    $("sayfa-bilgisi").textContent = `Sayfa ${haberDurumu.sayfa} / ${sayfaSayisi} · ${sonuc.toplam} haber`;
    $("onceki-sayfa").hidden = $("sonraki-sayfa").hidden = false;
    $("onceki-sayfa").disabled = haberDurumu.sayfa <= 1;
    $("sonraki-sayfa").disabled = haberDurumu.sayfa >= sayfaSayisi;
  } catch (e) {
    $("haber-hatasi").textContent = e.message;
  }
}

$("haber-filtresi").onsubmit = (olay) => {
  olay.preventDefault();
  haberDurumu.sayfa = 1;
  haberleriGetir();
};
// arama yalnız tüm haberlerde, kategori süzgeci özet dışında çalışır
function suzgecleriAyarla() {
  const form = $("haber-filtresi");
  form.q.disabled = form.gorunum.value !== "hepsi";
  form.kategori.disabled = form.gorunum.value === "ozet";
}
$("haber-filtresi").gorunum.onchange = $("haber-filtresi").kategori.onchange = () => {
  suzgecleriAyarla();
  haberDurumu.sayfa = 1;
  haberleriGetir();
};
$("onceki-sayfa").onclick = () => { haberDurumu.sayfa--; haberleriGetir(); };
$("sonraki-sayfa").onclick = () => { haberDurumu.sayfa++; haberleriGetir(); };

// ---------- profil ----------

const kayitliHaberYok = () => el("p", { class: "bos" }, "Henüz kayıtlı haber yok. Haber Akışı'nda ☆ ile kaydedebilirsin.");

async function profilGetir() {
  $("profil-hatasi").textContent = "";
  try {
    const [profil, ilgi, kayitli] = await Promise.all([
      api("/api/kullanici/ben"),
      api("/api/kullanici/ilgi-alanlari"),
      api("/api/kullanici/kayitli-haberler"),
      kategoriler.length ? null : kategorileriGetir(),
    ]);
    const form = $("profil-formu");
    form.adSoyad.value = profil.adSoyad ?? "";
    form.eposta.value = profil.eposta ?? "";
    $("profil-bilgi").textContent = `${profil.kullaniciAdi} · ${profil.rol === "Admin" ? "Yönetici" : "Kullanıcı"} · ${tarihYaz(profil.kayitTarihi)} tarihinde katıldı`;

    const secili = new Set(ilgi.kategoriIdleri);
    $("ilgi-listesi").replaceChildren(...kategoriler.map((k) =>
      el("label", {}, el("input", { type: "checkbox", value: k.kategoriID, checked: secili.has(k.kategoriID) }), k.ad)));

    $("kayitli-liste").replaceChildren(...(kayitli.length
      ? kayitli.map(haberKarti)
      : [kayitliHaberYok()]));
  } catch (e) {
    $("profil-hatasi").textContent = e.message;
  }
}

$("profil-formu").onsubmit = async (olay) => {
  olay.preventDefault();
  const form = olay.target;
  try {
    await api("/api/kullanici/ben", "PUT", { adSoyad: form.adSoyad.value, eposta: form.eposta.value });
    $("profil-mesaji").textContent = "Kaydedildi.";
  } catch (e) {
    $("profil-mesaji").textContent = e.message;
  }
};

$("sifre-formu").onsubmit = async (olay) => {
  olay.preventDefault();
  const form = olay.target;
  try {
    const sonuc = await api("/api/kullanici/sifre", "PUT", { eskiSifre: form.eskiSifre.value, yeniSifre: form.yeniSifre.value });
    sessionStorage.setItem("token", sonuc.token); // eski oturumlar kapandı, bu oturum yeni anahtarla sürer
    form.reset();
    $("sifre-mesaji").textContent = "Şifre değişti.";
  } catch (e) {
    $("sifre-mesaji").textContent = e.message;
  }
};

$("ilgi-formu").onsubmit = async (olay) => {
  olay.preventDefault();
  const idler = [...$("ilgi-listesi").querySelectorAll("input:checked")].map((i) => Number(i.value));
  try {
    await api("/api/kullanici/ilgi-alanlari", "PUT", { kategoriIdleri: idler });
    $("ilgi-mesaji").textContent = "İlgi alanların kaydedildi.";
  } catch (e) {
    $("ilgi-mesaji").textContent = e.message;
  }
};

$("hesap-sil-formu").onsubmit = async (olay) => {
  olay.preventDefault();
  if (!confirm("Hesabın ve bütün verilerin kalıcı olarak silinecek. Emin misin?")) return;
  try {
    await api("/api/kullanici/ben", "DELETE", { sifre: olay.target.sifre.value });
    cikisYap();
  } catch (e) {
    $("profil-hatasi").textContent = e.message;
  }
};

// ---------- yönetim ----------

// geriAl: işlem başarısızsa ekrandaki kutuyu veya düğmeyi eski hâline getirir
async function yonetimIslemi(is, geriAl) {
  $("yonetim-hatasi").textContent = "";
  try {
    await is();
    await yonetimGetir();
  } catch (e) {
    geriAl?.();
    $("yonetim-hatasi").textContent = e.message;
  }
}

async function yonetimGetir() {
  $("yonetim-hatasi").textContent = "";
  try {
    const [kaynaklar, , istatistik, kullanicilar, taramalar] = await Promise.all([
      api("/api/kaynaklar"),
      kategorileriGetir(),
      api("/api/kategoriler/istatistik?gun=7"),
      api("/api/yonetim/kullanicilar"),
      api("/api/taramalar?adet=20"),
    ]);

    tablo($("kaynak-tablosu"), ["Ad", "Tür", "Son tarama", "Durum", "Başarı", "Haber", "Aktif", ""], kaynaklar.map((k) => {
      const aktif = el("input", { type: "checkbox", checked: k.aktifMi, "aria-label": "Aktif" });
      aktif.onchange = () => yonetimIslemi(() => api("/api/kaynaklar/" + k.kaynakID, "PUT", { ...k, aktifMi: aktif.checked }),
        () => (aktif.checked = k.aktifMi));
      const tara = el("button", { type: "button", class: "ikincil kucuk", disabled: k.kaynakTuru !== "RSS" }, "Şimdi tara");
      tara.onclick = () => yonetimIslemi(async () => {
        tara.disabled = true;
        tara.textContent = "Taranıyor…";
        const s = await api("/api/kaynaklar/" + k.kaynakID + "/tara", "POST");
        alert(s.basarili
          ? `${s.kaynakAd}: ${s.bulunan} bulundu, ${s.eklenen} eklendi, ${s.tekrar} tekrar, ${s.hatali} hatalı.`
          : `${s.kaynakAd} okunamadı: ${s.hata}${s.pasifeAlindi ? " (art arda hata: kaynak pasife alındı)" : ""}`);
      }, () => {
        tara.disabled = false;
        tara.textContent = "Şimdi tara";
      });
      const sil = el("button", { type: "button", class: "tehlike kucuk" }, "Sil");
      sil.onclick = () => confirm(k.ad + " silinsin mi? Haberi olan kaynak pasife alınır.") &&
        yonetimIslemi(() => api("/api/kaynaklar/" + k.kaynakID, "DELETE"));
      const oran = k.basariOrani === null ? "—" : "%" + Math.round(k.basariOrani);
      return el("tr", {},
        el("td", {}, el("b", {}, k.ad), el("br"), el("small", { class: "soluk" }, k.anaDomain)),
        el("td", {}, k.kaynakTuru), el("td", {}, tarihYaz(k.sonTarama)),
        el("td", { class: k.sonDurum === "Basarili" ? "durum-iyi" : k.sonDurum ? "durum-kotu" : "" }, k.sonDurum ?? "—"),
        el("td", {}, oran), el("td", {}, k.haberSayisi), el("td", {}, aktif), el("td", {}, tara, " ", sil));
    }));

    const kategoriAdi = new Map(kategoriler.map((k) => [k.kategoriID, k.ad]));
    tablo($("kategori-tablosu"), ["Ad", "Slug", "Üst", "Haber", "Son 24 saat", "Okunma", ""], kategoriler.map((k) => {
      const sil = el("button", { type: "button", class: "tehlike kucuk", disabled: k.slug === "diger" }, "Sil");
      sil.onclick = () => confirm(k.ad + " silinsin mi? Haberleri 'Diğer' kategorisine, alt kategorileri bir üste taşınır.") &&
        yonetimIslemi(() => api("/api/kategoriler/" + k.kategoriID, "DELETE"));
      const duzenle = el("button", { type: "button", class: "ikincil kucuk" }, "Düzenle");
      duzenle.onclick = () => kategoriyiDuzenle(k);
      const kelimeler = el("button", { type: "button", class: "ikincil kucuk" }, "Kelimeler");
      kelimeler.onclick = () => yonetimKelimeleri(k);
      return el("tr", {}, el("td", {}, k.ad), el("td", {}, k.slug), el("td", {}, kategoriAdi.get(k.ustKategoriID) ?? "—"),
        el("td", {}, k.haberSayisi), el("td", {}, k.son24Saat), el("td", {}, k.toplamOkunma), el("td", {}, kelimeler, " ", duzenle, " ", sil));
    }));
    ustKategorileriYaz();
    // silinen kategorinin açık kalan formu ve kelime listesi kapanır
    if (duzenlenen && !kategoriAdi.has(duzenlenen)) kategoriFormunuSifirla();
    if (kelimeKategorisi && !kategoriAdi.has(kelimeKategorisi.kategoriID)) kelimeleriKapat();

    tablo($("istatistik-tablosu"), ["Sıra", "Kategori", "Haber"], istatistik.map((s) =>
      el("tr", {}, el("td", {}, s.sira), el("td", {}, s.kategori), el("td", {}, s.haberSayisi))));

    const ben = sessionStorage.getItem("kullaniciAdi");
    tablo($("kullanici-tablosu"), ["Kullanıcı", "E-posta", "Kanal", "Kayıt", "Rol", "Aktif"], kullanicilar.map((k) => {
      const rol = el("select", { "aria-label": "Rol" }, new Option("Kullanıcı", "Kullanici"), new Option("Yönetici", "Admin"));
      rol.value = k.rol;
      const aktif = el("input", { type: "checkbox", checked: k.aktifMi, "aria-label": "Aktif" });
      const guncelle = () => yonetimIslemi(() => api("/api/yonetim/kullanicilar/" + k.kullaniciID, "PUT", { rol: rol.value, aktifMi: aktif.checked }), () => {
        rol.value = k.rol;
        aktif.checked = k.aktifMi;
      });
      rol.onchange = aktif.onchange = guncelle;
      const kanal = [k.webHesabi && "Web", k.telegramBagli && "Telegram"].filter(Boolean).join(" + ");
      return el("tr", {}, el("td", {}, k.kullaniciAdi + (k.kullaniciAdi === ben ? " (sen)" : "")), el("td", {}, k.eposta ?? "—"),
        el("td", {}, kanal || "—"), el("td", {}, tarihYaz(k.kayitTarihi)), el("td", {}, rol), el("td", {}, aktif));
    }));

    tablo($("tarama-tablosu"), ["Kaynak", "Başlangıç", "Durum", "Bulunan", "Eklenen", "Tekrar", "Hatalı", "Hata"], taramalar.map((t) =>
      el("tr", {}, el("td", {}, t.kaynakAd ?? t.kaynakID), el("td", {}, tarihYaz(t.baslangicZamani)),
        el("td", { class: t.durum === "Basarili" ? "durum-iyi" : "durum-kotu" }, t.durum),
        el("td", {}, t.bulunanSayisi), el("td", {}, t.eklenenSayisi), el("td", {}, t.tekrarSayisi), el("td", {}, t.hataliSayisi),
        el("td", { class: "sar" }, t.hataMesaji ?? ""))));
  } catch (e) {
    $("yonetim-hatasi").textContent = e.message;
  }
}

$("kaynak-formu").onsubmit = (olay) => {
  olay.preventDefault();
  const f = olay.target;
  yonetimIslemi(async () => {
    await api("/api/kaynaklar", "POST", {
      ad: f.ad.value, anaDomain: f.anaDomain.value, rssUrl: f.rssUrl.value, kaynakTuru: "RSS",
      dil: f.dil.value, taramaAraligiDk: Number(f.taramaAraligiDk.value),
    });
    f.reset();
  });
};

$("kategori-formu").onsubmit = (olay) => {
  olay.preventDefault();
  const f = olay.target;
  yonetimIslemi(async () => {
    await api("/api/kategoriler" + (duzenlenen ? "/" + duzenlenen : ""), duzenlenen ? "PUT" : "POST", {
      ad: f.ad.value, slug: f.slug.value, aciklama: f.aciklama.value, ustKategoriId: Number(f.ustKategoriId.value) || null,
    });
    kategoriFormunuSifirla();
  });
};

// Aynı form hem ekler hem düzenler; duzenlenen doluysa o kategori güncellenir.
let duzenlenen = null;

function ustKategorileriYaz() {
  const ust = $("kategori-formu").ustKategoriId;
  const secili = ust.value;
  ust.replaceChildren(new Option("Üst kategori yok", ""),
    ...kategoriler.filter((k) => k.kategoriID !== duzenlenen).map((k) => new Option(k.ad, k.kategoriID)));
  ust.value = secili;
  if (ust.selectedIndex < 0) ust.value = "";
}

function kategoriFormunuSifirla() {
  const f = $("kategori-formu");
  duzenlenen = null;
  f.reset();
  f.slug.readOnly = false;
  $("kategori-kaydet").textContent = "Kategori ekle";
  $("kategori-vazgec").hidden = true;
  ustKategorileriYaz();
}

function kategoriyiDuzenle(k) {
  const f = $("kategori-formu");
  duzenlenen = k.kategoriID;
  ustKategorileriYaz();
  f.ad.value = k.ad;
  f.slug.value = k.slug;
  f.slug.readOnly = k.slug === "diger"; // yordamlar bu kategoriyi slug ile bulur
  f.aciklama.value = k.aciklama ?? "";
  f.ustKategoriId.value = k.ustKategoriID ?? "";
  $("kategori-kaydet").textContent = "Değişikliği kaydet";
  $("kategori-vazgec").hidden = false;
  f.ad.focus();
}

$("kategori-vazgec").onclick = kategoriFormunuSifirla;

// ---------- anahtar kelimeler ----------

let kelimeKategorisi = null;

function kelimeleriKapat() {
  kelimeKategorisi = null;
  $("kelime-karti").hidden = true;
}
$("kelime-kapat").onclick = kelimeleriKapat;

async function kelimeleriGetir() {
  const k = kelimeKategorisi;
  const liste = await api("/api/kategoriler/" + k.kategoriID + "/anahtar-kelimeler");
  if (kelimeKategorisi !== k) return; // bu arada başka kategori açıldı
  $("kelime-basligi").textContent = `Anahtar kelimeler: ${k.ad} (${liste.length})`;
  tablo($("kelime-tablosu"), ["Kelime", "Ağırlık", ""], liste.map((w) => {
    const sil = el("button", { type: "button", class: "tehlike kucuk" }, "Sil");
    sil.onclick = () => kelimeIslemi(() => api("/api/kategoriler/" + k.kategoriID + "/anahtar-kelimeler/" + w.kelimeID, "DELETE"));
    return el("tr", {}, el("td", {}, w.kelime), el("td", {}, w.agirlik.toFixed(2)), el("td", {}, sil));
  }));
}

async function kelimeIslemi(is) {
  $("kelime-hatasi").textContent = "";
  try {
    await is();
    await kelimeleriGetir();
  } catch (e) {
    $("kelime-hatasi").textContent = e.message;
  }
}

function yonetimKelimeleri(k) {
  kelimeKategorisi = k;
  $("kelime-karti").hidden = false;
  $("kelime-basligi").textContent = "Anahtar kelimeler: " + k.ad;
  $("kelime-tablosu").replaceChildren();
  $("kelime-karti").scrollIntoView({ block: "nearest" });
  kelimeIslemi(async () => {});
}

$("kelime-formu").onsubmit = (olay) => {
  olay.preventDefault();
  const f = olay.target;
  const k = kelimeKategorisi;
  kelimeIslemi(async () => {
    await api("/api/kategoriler/" + k.kategoriID + "/anahtar-kelimeler", "POST", { kelime: f.kelime.value, agirlik: Number(f.agirlik.value) });
    f.reset();
  });
};

// ---------- transaction demo ----------

async function demoGetir() {
  $("demo-hatasi").textContent = "";
  try {
    const senaryolar = await api("/api/yonetim/transaction-demo");
    $("demo-listesi").replaceChildren(...senaryolar.map((s) => {
      const sonuc = el("div", { class: "demo-sonuc" });
      const dugme = el("button", { type: "button", class: "ana", disabled: !s.otomatik }, s.otomatik ? "Çalıştır" : "SSMS'te iki pencereyle");
      dugme.onclick = async () => {
        dugme.disabled = true;
        sonuc.replaceChildren(el("p", { class: "soluk" }, "Çalışıyor…"));
        try {
          const r = await api("/api/yonetim/transaction-demo/" + s.senaryo, "POST");
          sonuc.replaceChildren(
            el("p", {}, el("span", { class: "rozet " + (r.basarili ? "iyi" : "kotu") }, r.basarili ? "BAŞARILI" : "BAŞARISIZ")),
            el("pre", {}, r.mesajlar.join("\n")),
            ...r.tablolar.map((t) => {
              const kutu = el("div", { class: "tablo-kutu" }, el("table"));
              tablo(kutu.firstChild, t.sutunlar, t.satirlar.map((satir) => el("tr", {}, satir.map((d) => el("td", {}, d === null ? "NULL" : String(d))))));
              return kutu;
            }),
            el("details", {}, el("summary", {}, "Çalışan SQL"), el("pre", {}, r.sql)),
          );
        } catch (e) {
          sonuc.replaceChildren(el("p", { class: "hata" }, e.message));
        } finally {
          dugme.disabled = !s.otomatik;
        }
      };
      return el("div", { class: "kart" },
        el("div", { class: "demo-ust" }, el("h3", {}, "Senaryo " + s.senaryo + ": " + s.baslik), dugme), sonuc);
    }));
  } catch (e) {
    $("demo-hatasi").textContent = e.message;
  }
}

// ---------- sayfa seçimi ----------

const sayfalar = {
  haberler: () => (kategoriler.length ? Promise.resolve() : kategorileriGetir()).then(haberleriGetir).catch((e) => ($("haber-hatasi").textContent = e.message)),
  sohbet: () => {},
  profil: profilGetir,
  telegram: () => {},
  yonetim: yonetimGetir,
  demo: demoGetir,
};

function sayfaSec() {
  let sayfa = location.hash.slice(1);
  if (!(sayfa in sayfalar) || ((sayfa === "yonetim" || sayfa === "demo") && !yoneticiMi())) sayfa = "haberler";
  for (const ad of Object.keys(sayfalar)) {
    $("sayfa-" + ad).hidden = ad !== sayfa;
    $("menu-" + ad).classList.toggle("secili", ad === sayfa);
  }
  sayfalar[sayfa]();
}
window.onhashchange = sayfaSec;

// ---------- açılış ----------

function ekraniKur() {
  const girisli = sessionStorage.getItem("token") !== null;
  $("giris-ekrani").hidden = girisli;
  $("uygulama").hidden = !girisli;
  if (girisli) {
    $("kullanici-adi").textContent = sessionStorage.getItem("kullaniciAdi");
    for (const oge of document.querySelectorAll(".yonetici-ogesi")) oge.hidden = !yoneticiMi();
    goster(null);
    sayfaSec();
    durumGetir();
    sohbetListesi().catch(() => {});
  }
}

modSec(false);
ekraniKur();
