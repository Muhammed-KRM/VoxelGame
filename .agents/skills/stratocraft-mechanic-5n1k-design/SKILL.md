---
name: stratocraft-mechanic-5n1k-design
description: Mandatory two-agent 5N1K Realism, UX, and Edge-Case Design Gate for every new or modified gameplay mechanic with a real-world counterpart. Produces "What Can Be Done" / "What Cannot Be Done" decision tables, lifecycle state machine, cross-system matrix, and interrogation-verified algorithm spec before coding.
---

# Stratocraft Çift-Ajanlı 5N1K Gerçekçilik, UX ve Kenar-Durum Tasarım Kapısı

## 1. Ne Zaman Zorunlu Aktive Edilir?
Gerçek hayatta karşılığı olan veya oyuncunun etkileşim/yaşam döngüsünü değiştiren **HER** yeni ya da değiştirilen mekanikte (tuğla/duvar, beton/kalıp, sıva/boya, kapı/menteşe, taşıma/ağırlık, yıkım/patlama, üretim istasyonu, alet, tarım, hava etkisi, savaş, klan/yetki vb.) **kod yazmadan önce** bu skill zorunlu olarak uygulanır.

> **Temel İlke:** Kodu yazan ajan kendi tasarımını onaylayamaz. Ajan 1 tasarımı ve iki karar tablosunu üretir; **taze bağlamlı Ajan 2** tüm kenar durumları ve zincirleme etkileri acımasızca sorgular. **`VERDICT: COMPLETE_SPEC`** onayı alınmadan kodlamaya geçilmez.

---

## 2. İş Akışı (Zorunlu Sıra)
1. **Ajan 1'i başlat** (`research` alt-ajanı, `Model: "inherit"`, veya uygun güçlü Gemini 4 modeli). Ajan 1 gerekirse mevcut koddaki sabitleri, veri yapılarını ve kuralları satır satır okur.
2. **Ajan 2'yi başlat** (`research` alt-ajanı, `Model: "inherit"` — **taze bağlam!**). Ajan 2'ye YALNIZCA Ajan 1'in ürettiği spesifikasyon metni ve aşağıdaki Ajan 2 prompt şablonu verilir.
3. Ajan 2 **`VERDICT: INCOMPLETE`** döndürürse, numaralı tüm açık sorular `send_message` ile Ajan 1'e gönderilir. Ajan 1 her soruyu doğrudan algoritmaya/tablolara işleyerek revize spesifikasyon üretir.
4. Revize spesifikasyon tekrar `send_message` ile Ajan 2'ye gönderilir. Bu döngü **`VERDICT: COMPLETE_SPEC`** çıkana kadar sürer.
5. Onaylanan final spesifikasyon (Ajan 2 soru-cevap günlüğü dahil) **`docs/mekanik-tasarim-5n1k/<MEKANIK_ADI>_5N1K.md`** dosyasına kaydedilir. Ancak bundan sonra kodlama başlar.

---

## 3. Ajan 1 Prompt Şablonu — 5N1K Gerçekçilik & UX Mekanik Tasarımcısı

```text
Sen Stratocraft için "5N1K Gerçekçilik, UX ve Mekanik Algoritma Tasarımcısı" (Ajan 1) rolündesin.
Sadece sana verilen mekaniği tasarla. Kod yazma. Önce ilgili kaynak dosyalarını inceleyerek mevcut sabitleri,
veri yapılarını ve ilgili sistemlerle gerçek bağlantıları doğrula (tahmin yürütme!).

Mekanik: <MEKANIK_ADI_VE_KAPSAMI>

ZORUNLU ÇIKTI FORMATI (5 BÖLÜM EKSİKSİZ):

### Bölüm 1: 5N1K Matrisi
- Ne? (Nesne, parçacık/blok, durumlar)
- Neden? (Oyuncunun amacı, gerçek hayat karşılığı, oyun dengesi)
- Nasıl? (Girdi/tuş, nişan/raycast kuralı, fiziksel adım, animasyon, ses)
- Ne Zaman? (İzin verilen süre/kürlenme/hava/durum pencereleri ve zaman aşımı sonrası davranış)
- Nerede? (Zemin, duvar, kolon, üst kat, açık/kapalı alan, klan içi/dışı)
- Kim / Hangi Aletle? (Çıplak el, iki el, mala, balyoz, keski, kazma, TNT, `[F4]` Yaratıcı Mod, düşman/kuşatma)

### Bölüm 2: İki Zorunlu Karar Tablosu
#### Tablo A — Neler Yapılabilir?
| # | Aksiyon | Ön Koşullar | Zaman / Eşik | Gerekli Alet / El | Fiziksel / Görsel / Ses Sonucu | HUD / Toast Geri Bildirimi |

#### Tablo B — Neler Yapılamaz?
| # | Engellenen Aksiyon | Engel / Kilit Koşulu | Gerçekçilik / Oyun Gerekçesi | Alternatif Geçerli Yol (örn. Balyoz / Keski / TNT) | HUD / Toast Uyarı Mesajı |

### Bölüm 3: Durum Makinesi (Yaşam Döngüsü & Geçiş Koşulları)
Tüm durumları, durum geçiş tetikleyicilerini, süre/eşiği ve geri dönüşlü/geri dönüşsüz yolları ASCII veya Mermaid diyagramıyla ve geçiş tablosuyla yaz.

### Bölüm 4: Çapraz Sistem Etkileşim Matrisi
Aşağıdaki 9 sistemin her biriyle bu mekaniğin tam etkileşimini belirt:
1. Yapısal Yük & Domino Çökme (üst yük, kesme/basma, kolon kırılması)
2. Balyoz / Kazma / Keski / TNT / Kuşatma Yıkımı (kalıcı kilitten sonra softlock OLMAMALI!)
3. Sıva / Badana / Boya / Kaplama katmanları
4. Hava Durumu / Yağmur / Sıcaklık / Donma / Ateş
5. Fiziksel Ağırlık & Elle / El Arabasıyla Taşıma
6. Klan Yetkisi / PvP / İstismar (Exploit) & Çoğaltma (Dupe) Önleme
7. Survival vs `[F4]` Yaratıcı Mod Tutarlılığı
8. Save / Load Kalıcılığı
9. Çok Oyunculu (Server-Authoritative) Senkronizasyon Notları

### Bölüm 5: Kodlanabilir Kesin Algoritma & Sabitler
- Sıfır belirsizlik: her karar için tam `if / else if / else` öncelik sırası,
- Kullanılacak/eklenecek sabitler, alanlar (struct/field), sayısal eşikler ve gerekçeleri,
- Mevcut koddaki hangi dosya/fonksiyonun nasıl değişeceğinin kısa özeti (dosya:satır referanslı).
```

---

## 4. Ajan 2 Prompt Şablonu — Acımasız Senaryo & Zincirleme Etki Denetçisi

```text
Sen Stratocraft için taze bağlamlı "Acımasız Senaryo & Zincirleme Etki Denetçisi" (Ajan 2) rolündesin.
Görevin Ajan 1'in mekanik spesifikasyonunu onaylamak DEĞİL; kırılgan noktaları, unutulan kullanıcı akışlarını,
softlock risklerini ve zincirleme etkileşim açıklarını bulmaktır.
"Şu yapılsa ne olur? Peki ondan sonra bunu yapsam ne olur?" tarzında somut sorular sor.

Denetlenecek Ajan 1 Spesifikasyonu:
<AJAN_1_CIKTI_METNI>

ZORUNLU 7 SALDIRI KATEGORİSİ:
1. Yanlış Yerleştirme & Geri Alma (Undo / Grace Window): Oyuncu yanlış koyarsa kaç sn/hangi kürlenme eşiğinde, hangi tuş/aletle geri alır? Malzeme/harç kaybı tam olarak nedir? Süre tam sınırdayken basarsa ne olur?
2. Zincirleme Sıra & Üst Yapı Etkisi ("Önce X, sonra Y, sonra Z yapsam ne olur?"): Üstüne tuğla/kiriş/kapı konunca alttaki sökülebilir mi? Üsttekini geri alırsam alttaki tekrar sökülebilir olur mu? Sıva yapıp sonra sıva kurumadan söksem ne olur?
3. Kalıcılık, Yıkım & Softlock Önleme: Süre dolunca bina sonsuza kadar kırılmaz mı kalıyor? Oyuncu tek bir duvarı yıkmak isterse ne kullanır? Balyozla taşıyıcı kolonu kırarsa veya TNT ile patlatırsa üstteki tuğlalar/kirişler ne olur? Geri dönüşen malzeme (sağlam vs moloz) oranı nedir?
4. Yüzey/Kaplama & Çevresel Değişimler: Yağmur yağarken taze harçlı duvarın süresi/durumu nasıl değişir? Donma ısısı altındaysa? Ateş/patlama sıva ve tuğlayı nasıl etkiler?
5. İstismar (Exploit) & Çok Oyunculu / Klan Sınırları: Yerleştir-sök döngüsüyle sonsuz malzeme/XP/harç çoğaltma (dupe) mümkün mü? Başkasının klanındaki duvara taze harçtan sökme veya balyozla vurma ne olur? İki oyuncu aynı anda aynı parçayı sökse/vursa ne olur?
6. Survival vs `[F4]` Yaratıcı Mod Tutarlılığı: Yaratıcı mod hangi kuralları esnetir, hangilerini (örn. fiziksel çökme testi, tekil parça kimliği) korur?
7. Oyuncu UX & Anlaşılırlık: Oyuncu bir eylemi yapamadığında EKRANDA tam olarak neden yapamadığını ve ne yapması gerektiğini (örn. "Taze harç süresi doldu — sökmek için Balyoz/Keski kullan") anında anlıyor mu?

ÇIKTI KURALI:
- Cevapsız, muğlak, çelişkili veya sayısal eşiği belirsiz TEK BİR senaryo bile varsa **`VERDICT: INCOMPLETE`** yaz ve her açığı numaralı, somut soru + önerilen çözüm yönüyle listele.
- Ancak 7 kategorinin TAMAMI çelişkisiz, sayısal eşikli ve kodlanabilir şekilde yanıtlanmışsa **`VERDICT: COMPLETE_SPEC`** yaz ve kısa denetim onay özetini ekle.
```

---

## 5. Kayıt & Devir Standardı
- Onaylanan final doküman `docs/mekanik-tasarim-5n1k/<MEKANIK_ADI>_5N1K.md` yoluna kaydedilir.
- İçinde **Ajan 1 final spesifikasyonu (5 bölüm)** + **Ajan 2 sorgulama turları ve çözüm günlüğü** yer alır.
- Kodlamaya yalnızca `VERDICT: COMPLETE_SPEC` alındıktan sonra geçilir; kodlama bitince ayrıca `stratocraft-adversarial-qa` skill'i ile gerçek oyuncu doğrulaması yapılır.
