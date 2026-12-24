# DOK1 — Hedef ve Gereksinimler: Gerçekçi Malzeme Üretimi, Fiziksel Taşıma, Kereste/Ağaç Ekosistemi ve Bileşik Kapı Sistemi

> **Doküman Seti Navigasyonu:**
> - **[DOK1 — Hedef ve Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md)** *(Şu an okuduğunuz)*
> - [DOK2 — Mevcut Kod Debug ve Akış Raporu](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)
> - [DOK3 — Endüstri, Tarihsel Zanaat ve Benzer Projeler Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)
> - [DOK4 — Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 0. Değişmez Mimari İlkeler ve Anayasa Sınırları

1. **Tek Felsefe — "Gerçekte Mümkünse Yap, Sonucuna Katlan":** Oyuncuya yapay *"bu olmaz"* kilitleri yerine **gerçek fiziksel limitler** uygulanır. İnce Söğüt üstüne ağır Meşe koymak, ince tahta çıtaya 140 kg demir kapı takmak veya ıslak tuğlayı fırına atmak yasak değildir; ancak sarı uyarı verilir ve oyuncu devam ederse gerçek fiziksel sonuç (ezilme, çıta kırılması, buharla çatlama) gerçekleşir.
2. **Gerçekçilik + Bezdirmeyen Kolaylık Dengesi:** Her gerçekçi adım elle tek tek ameleliğe dönüşmemelidir. Palet/istif/tekneden **Site-Link basılı-tut-çek-bırak oto-dizme**, tezgâhlarda **hafif hayalet rehber + basılı-tut-çak/kaynat**, çoklu kalıplar (`4'lü/6'lı` tuğla kalıbı), el arabası `Quick-Dump`, `BrickHod`, vinç ve su/yel tork ağı oyuncunun emeğini ödüllendirir.
3. **Sıfır Büyü / Sihirli Kit:** Envantere/hotbara sığmayacak kadar büyük veya ağır hiçbir eşya (tuğla, kerpiç, kiremit, kalas, kesme taş, kütük, kiriş, demir, dolu kova, çimento çuvalı, cam levha, kapı, pencere, merdiven, mobilya, istasyon) çantadan çıkıp dünyaya ışınlanamaz.
4. **Dondurulmuş Akışkan Dosyaları = `0 diff`:** `FluidCell16.cs`, `FluidSimulationSystem.cs`, `FluidCellularAutomataJob.cs`, `ChunkFluidActivityMask.cs`, `FluidSurfaceSkirtMesher.cs` ve `StratocraftFluidSurface.shader` dosyalarına **hiçbir koşulda dokunulmaz**. Yağmur/ıslaklık/su etkileşimi yalnızca mevcut okuma arayüzleri üzerinden bağlanır.
5. **Performans ve Bütçe Sınırları:** Kaplama VRAM `< 16.0 MB` (**`+0.0 MB`** ek doku — tüm 13+ ağaç ve malzeme tonları `T_Stratocraft_MaterialLUT_256x16.png` ve UV-free `COLOR_0` ile üretilir), oyun RAM `< 2.500 MB`, kararlı-durum **`0 B/kare` GC Alloc**, `.NET 10 Release` ve Unity 6 `0 Error / 0 Warning`, taşınabilir göreceli yollar.
6. **Sıfır Elle 3B Modelleme:** Yeni tüm 3B araç, kalıp ve tezgâh modelleri `Tools/AutonomousAssetFactory/` (Headless Blender 4.2 + `asset_validator.py` + 4 açılı `512×512` PNG) ile üretilir.

---

## 1. İP-1 — 13+ Ağaç Türü, Yaş/Boy/Çap Varyasyonu, 1:1 Çap Sürekliliği ve Tür Mukavemeti

### 1.1 Kanonik Ağaç Türü Kataloğu (13 Yapı Türü + Kıyı Palmiyesi)

Tüm görsel taç, dünya voksel üretimi, düşen tomruk ve rijit yapı fiziği tek bir kanonik **`WoodSpeciesCatalog`** tablosunu paylaşır:

| ID | Tür (`WoodSpeciesId`) | Türkçe Ad | Doğal Biyomlar | Min–Maks Gövde Çapı (`D`) | Doğal Boy (`L`) | Yaş Davranışı | Öne Çıkan Yapısal Rol |
| :---: | :--- | :--- | :--- | :---: | :---: | :--- | :--- |
| 0 | `Willow` | **Söğüt** | Nehir, Bataklık | `14–32 cm` | `4.0–9.0 m` | Hızlı büyür, kalınlaşmaz, hafif eğri | Sepet/wattle örgü duvar, geçici çit (taşıyıcı sütunda kırılır) |
| 1 | `Birch` | **Huş** | Ilıman, Kuzey | `12–28 cm` | `5.0–14.0 m` | Hep ince-narin kalır | İç kaplama, mobilya, çıra/kabuk su yalıtımı |
| 2 | `Poplar` | **Kavak** | Ova, Dere Kenarı | `18–38 cm` | `8.0–16.0 m` | Uzun ama yumuşak | Hafif bölme tahtası, kalıp tahtası, boş palet |
| 3 | `Spruce` | **Ladin / Köknar** | Tayga, Dağ | `18–42 cm` | `8.0–20.0 m` | Çok düz ve uzun | Uzun çatı merteği, kütük duvar, iskele sırığı, merdiven |
| 4 | `Pine` | **Sarıçam** | Orman, Tayga | `20–48 cm` | `7.0–18.0 m` | Reçineli, dengeli | Genel yapı kirişi, kalas, döşeme, duvar tomruğu |
| 5 | `Cedar` | **Sedir** | Yayla, Kıyı | `24–62 cm` | `8.0–18.0 m` | Yaşlandıkça genişler | Çürümeye bağışık çatı zona (*shingle*), dış cephe, su teknesi |
| 6 | `Larch` | **Karaçam** | Yüksek Dağ | `22–54 cm` | `9.0–20.0 m` | Yavaş büyür, çok sıkı | Toprağa gömülü temel kazığı, köprü ayağı, su çarkı |
| 7 | `Ash` | **Dişbudak** | Ilıman Orman | `20–46 cm` | `7.0–15.0 m` | Şok emici lif | Alet sapı, ahşap kavela/çivi, araba tekerleği ve dingili |
| 8 | `Beech` | **Kayın** | Ilıman Orman | `24–58 cm` | `8.0–16.0 m` | Tok ama nemde çürür | Marangoz tezgâhı tablası, iç mobilya, ağır zemin, yüksek kalorili kömür |
| 9 | `Oak` | **Meşe** | Ilıman Orman | `22–76 cm` | `6.0–18.0 m` | Yaşlı/kadimi çok kalın | Ana karkas sütunu, alt eşik kirişi, kale kapısı, fıçı |
| 10 | `Chestnut` | **Kestane** | Tepelik Orman | `24–64 cm` | `7.0–15.0 m` | Çürümeye çok dirençli | Uzun çatı makası, dış kapı, çit direği, kiriş |
| 11 | `Walnut` | **Ceviz** | Vadi, Ilıman | `22–52 cm` | `6.0–13.0 m` | Koyu yoğun damar | İnce marangozluk, oyma kapı/mobilya, silah kabzası |
| 12 | `Ironwood` | **Demir Ağacı** | Volkanik, Kadim | `34–85 cm` | `10.0–22.0 m` | Çok nadir dev gövde | Zırhlı kale kapısı, dev çok katlı ana kolon, kuşatma gövdesi |
| 13 | `Palm` | **Kıyı Palmiyesi** | Sahil / Kumul | `16–30 cm` | `6.0–13.0 m` | Lifli gövde, genişlemez | Hafif sahil kulübesi direği, çatı lifi/hasır |

> **Yaş Sınıfları (5 Deterministik Kademe):** Her ağaç `(worldX, worldZ, worldSeed)` tohumuyla şu 5 yaştan birine atanır: **Fidan (`%10`, $t=0.05..0.20$)**, **Genç (`%20`, $t=0.22..0.40$)**, **Olgun (`%35`, $t=0.42..0.68$)**, **Yaşlı (`%25`, $t=0.70..0.88$)**, **Kadim (`%10`, $t=0.90..1.00$)**. Boy ve çap $D = D_{\min} + (D_{\max} - D_{\min}) \cdot t^{1.15}$ ve $L = L_{\min} + (L_{\max} - L_{\min}) \cdot t^{0.90}$ ile hesaplanır. Yani `Huş` kadim olsa bile `28 cm` üstüne çıkamaz; `Meşe` kadim olduğunda `76 cm` dev sütun olur.

### 1.2 1:1 Çap ve Tür Sürekliliği Sözleşmesi
- **Dünyadaki dikili ağaç → Devrilen kütük → Bölünen parça → Omuz/Araba → Yapıdaki direk/duvar kütüğü** zincirinin tamamında `WoodSpeciesId` ve `DiameterMeters` (`0.12 m .. 0.85 m`, **`0.36..0.62` sıkıştırması TAMAMEN KALKAR**) tek bayt kayıp olmadan taşınır.
- Ağaç kesilip yere devrildiğinde dip ucu ile tepe ucu arasında hafif doğal incelme (*taper*) olabilir (`D_tepe = max(0.10, 0.82 * D_dip)`); baltayla ortadan ikiye bölününce alt parça daha kalın, üst parça bir miktar daha ince kalır ve her parça gerçek ortalama çapını korur.
- Oyuncu **ince `18 cm` Huş** kestiğinde elinde, yerde, arabada ve duvarda **tam `18 cm` Huş** görür. **Kalın `62 cm` Meşe** kestiğinde her yerde **tam `62 cm` Meşe** görür.

### 1.3 Adım Adım Oyuncu Akışı (Kesimden Kalın–İnce–Kalın Duvara)
1. **Ağacı İnceleme:** Ağacın gövdesine baktığında HUD ipucunda tür, yaş, yaklaşık çap ve boy görünür: `Meşe (Yaşlı) — Ø54 cm × 11.4 m | Kes: [LMB] Balta`.
2. **Kesme & Devrilme:** Gövde tabanına balta darbeleri vuruldukça ağacın gerçek çapına orantılı kesim çentiği derinleşir (`18 cm` ağaç 2–3 vuruşta, `70 cm` Meşe 10–14 vuruşta devrilir). Devrilen ağaç gerçek `Ø54 cm` sekizgen gövdeyle düşer.
3. **Dal Budama & Boyuna Bölme:** Baltayla dallara vurulunca ince dallar (`Stick`) ve yaprak/kabuk yığını çıkar. Gövdeye vurulduğun yerden itibaren (`cutOffsetFromCenterM`) kütük kalıcı olarak **2 gerçek parçaya** bölünür (asla geri birleşmez).
4. **Taşıma:** Tek kişi omuzda maks **`125 kg` ve `2.50 m`** (veya `<= 4.50 m` hafif Ladin/Kavak ise özel omuz denge cezasıyla yavaş) kütük taşıyabilir. Daha ağır/uzun kütükler (`Ø55 cm × 4 m` Meşe ≈ `950 kg` yaş!) **Tomruk Arabası (`LogAndSteelCart`)** veya **2 kişi / `HaulerCarryHook`** ile taşınır ya da önce daha kısa parçalara bölünür.
5. **Duvara / Direğe Yerleştirme (Kalın – İnce – Kalın Dahil):**
   - Alt sıraya `55 cm` Meşe, üstüne `18 cm` Huş veya Söğüt, onun üstüne tekrar `55 cm` Meşe yerleştirildiğinde oturma yüksekliği $Y_{\text{üst}} = Y_{\text{alt}} + 0.48 \cdot (D_{\text{alt}} + D_{\text{üst}})$ formülüyle **tam teğet** oturur.
   - **Sütunlu (Oluklu) Duvarda:** Direk olukları yanal kaymayı önler; arada `18 cm` sert Meşe/Karaçam varsa 1–2 kat rahatlıkla taşır ve görselde bariz **kalın–ince–kalın** girinti görünür.
   - **Direksiz Yığma (Çantı / Eyer Kertikli) Duvarda:** İnce kütük ucuna kendisinden **`> 1.8×`** kalın kütük oturtulacaksa hayalet **sarı uyarı** gösterir (*"Uyarı: İnce kütükte büyük kertik dayanımı düşürür!"*). İzin verilir; aşırı oranda (`> 2.5×` veya yumuşak Söğüt üstü ağır yük) kütük ya devrilir ya da yük altında kırılır.
   - **Yalıtım Etkisi:** Ardışık iki kütük arasında $|D_{\text{alt}} - D_{\text{üst}}| > 8\text{ cm}$ ise o derzdeki hava sızıntı katsayısı `+0.25` artar; yosun/kil (`chinking`) ile ekstra doldurulmazsa oda daha çabuk soğur.

### 1.4 Ne Yapılabilir / Ne Yapılamaz (İP-1)
- **Yapılabilir:** 13 tür + Palmiye kesmek; farklı çap/yaşta kütükleri aynı duvarda kalın–ince–kalın dizmek; ince ağacı ince direk, dev ağacı dev sütun yapmak; suya yakın yerde Karaçam/Sedir/Meşe seçip çürümeyi önlemek.
- **Yapılamaz:** İnce Huş veya Söğüt'ten `60 cm` kütük elde etmek; kütüğü kesip yere düştüğünde çapının `100 cm` görünüp duvarda `42 cm`'ye inmesi; çam/huş kesip `OakWood` kütüğü almak; ıslak ve `950 kg` dev Meşe gövdesini tek başına koşarak omuzda taşımak.

### 1.5 Uç Senaryolar ve Kesin Cevaplar (İP-1)
| # | Soru / Uç Senaryo | Kesin Sistem Davranışı |
| :---: | :--- | :--- |
| U1-1 | Altına `55 cm` Meşe, ortasına `18 cm` Söğüt, üstüne `55 cm` Meşe + 2. kat + karlı çatı koyarsam ne olur? | Koyarken sarı uyarı verir (`Ezilme/Eğilme riski: %118`). Koymaya izin verir; statik çözücü en zayıf halka olan `18 cm` Söğüt'ü ezilme sınırının üstünde tespit edip önce çatırdatır, sonra kırarak üstteki kalın kütük ve çatıyı fiziksel olarak çöker. |
| U1-2 | Aynı `18 cm` kütüğü pencere/kapı üstüne lentolar gibi koyup üstüne kalın kütük atarsam? | İki ucu boşta kaldığı için eğilme momenti $I = \frac{\pi d^4}{64}$ devreye girer; `18 cm` Söğüt/Kavak anında bel verir ve kırılır. `18 cm` Meşe hafif tek sıra kütüğü taşır ama ağır yükte kırılır. |
| U1-3 | İnce `16 cm` direğe `40 cm` kalın duvar kütüğü bağlamaya çalışırsam? | Oluk derinliği direğin yarıçapını (`8 cm`) zorladığı için sarı uyarı (*"Direk zayıflıyor: kütük direğin 2.5× kalınlığında!"*) çıkar; yanal darbe/rüzgârda ince direk kırılır. |
| U1-4 | Kütüğü ortadan değil ucundan `25 cm` içeriden kesersem? | `MinSplitSegmentLengthM = 0.60 m` altındaki parça yapı kütüğü olamaz; `25 cm` parça doğrudan yakacak odun (`SplitFirewood`) olarak ayrılır, ana parça kısalır. |
| U1-5 | Nemli/bataklık toprakta Söğüt veya Kayın direk dikersem ne olur? | EN 350 Sınıf 5 (çürümeye çok dayanıksız) oldukları için yağmur/su temasında zamanla çürüme (`Decay01`) artar ve taşıma kapasitesi `%40`'a kadar düşer. Karaçam/Sedir/Meşe/Kestane/Demir Ağacı doğal dayanıklıdır. |
| U1-6 | `[F4]` Yaratıcı Mod'da hangi çap/tür kütük nasıl alınır? | Katalog/komutla tür (`0..13`) ve çap (`12..85 cm`) doğrudan seçilebilir; ağacın yaş sınırını aşan fiziksel test kütüğü yalnızca `[F4]` modda üretilebilir. |
| U1-7 | Yaş (yeni kesilmiş) kütük ile kuru kütük ağırlığı farklı mı? | Evet. Yaş kütük `%30–55` daha ağırdır (ör. Meşe yaş `1.000 kg/m³`, kuru `720 kg/m³`). Üstü örtülü raf/istifte bekledikçe kurur, hafifler ve eğilme dayanımı `%15–20` artar. |
| U1-8 | Uzak orman (`LOD1`) ağaçları yaklaştığımda kalınlık değiştirir mi? | Hayır. `DistantHorizonTreeNode` da aynı deterministik `ResolveTreeTrunkProfile` çıktısını okur; gövde yarıçapı `LOD0` ile eşleşir. |
| U1-9 | Aynı tür ve yaşta iki ağaç tamamen kopya gibi mi durur? | Hayır. `±%6` tohum bazlı çap/boy jitter'ı, farklı yaw açısı ve dal dağılımı vardır. |
| U1-10 | Orman yangınında veya ateşte Söğüt ile Demir Ağacı aynı hızda mı yanar? | Hayır. Yoğunluğu düşük ve ince türler (Söğüt, Kavak, Çam reçineli) çok daha hızlı tutuşup kömürleşir; kalın Meşe ve Demir Ağacı yavaş yanar ve çok daha yüksek kalorili köz/kömür bırakır. |

---

## 2. İP-2 — Kesit ve Boy Seçimli İlkel → Mekanik Tahta / Kalas / Kiriş Üretimi (Envantarsiz)

### 2.1 Temel Kural: Kütükten Kırarak Tahta Çıkmaz & Envantere Girmez
- Ağaç kesmek, kütüğü baltayla bölmek veya kırmak **asla tahta/kalas (`TimberPlank`) vermez**; sadece tomruk, dal ve yonga verir.
- Yakacak odunu (`SplitFirewood`) bıçkı sehpasına koyup tam boy kalas üretmek **tamamen yasaktır**.
- Mevcut `FallenLongPlank` (dünya) ile `TimberPlank` (envanter) ikiliği kaldırılıp tek bir **`StructuralTimberBoard`** (`WoodSpeciesId`, `WidthM`, `ThicknessM`, `LengthM`, `Moisture01`, `MillingQuality`) sınıfında birleştirilir.

### 2.2 4 Tarihsel Üretim Kademesi (Sadece Çarpan Değil, Gerçek İşlev Farkı)

| Kademe (`PlankMillingTier`) | İstasyon / Alet | Kerf (Kesim Payı) | Yapabildiği Ürünler | Stamina / Süre | Kalite / Yüzey |
| :--- | :--- | :---: | :--- | :--- | :--- |
| **`0` — Yarma (*Riving*)** | Kütük + `Froe` / Ahşap Kama + Tokmak | `12 mm` | Çatı pedavrası (*shingle*), çit çıtası, kaba kalın yarma tahta (`3–6 cm`) | Yüksek stamina, düşük hassasiyet | Lif boyunca yarıldığı için çürümeye **`+%15` dirençli**, pürüzlü |
| **`1` — Kare Yontma (*Hewing*)** | Kütük + Tebeşir İpi + Geniş Balta/Keser | N/A (merkezden `1` kiriş) | Kütüğün merkezinden `1` adet tam boy **kare sütun / kiriş** (`10×10`, `15×15`, `20×20`, `25×25 cm`) | Orta-yüksek stamina (`6–14` vuruş) | Dış yanlar yonga/odun olur, tam tek parça masif kiriş |
| **`2` — Sehpa / Çerçeve Testere (*Pit/Frame Saw*)** | Bıçkı Sehpası + Tebeşir İpi + Çerçeve Testere | `5 mm` | İstediğin `w × t × L` kesit ve boyda tam seri dilimleme | $t \propto A_{\text{kesim}} \cdot \text{Sertlik}$ (basılı tut `[E]` ile sürekli kesim) | Düz yüzey, hassas ölçü |
| **`3` — Mekanik Hızar (*Sawmill*)** | Su Çarkı / Yel Değirmeni Tork Ağı ($\omega \ge 0.45\text{ rad/s}$) | `3 mm` | İstediğin `w × t × L` kesit ve boyda **otomatik, 0 stamina**, seri dilimleme | Otomatik (hıza orantılı) | Mükemmel yüzey, minimum fire |

### 2.3 Adım Adım Oyuncu Akışı (Bıçkı Sehpası / Hızar)
1. **Kütüğü Yatır (`[E]`):** Fiziksel kütüğü omzundan veya tomruk arabasından sehpanın üstüne koy. (`Ø36 cm × 4.00 m Çam` — kütük **birebir kendi çap, boy ve türüyle** sehpada durur.)
2. **Boy Bölme (Opsiyonel — Kesmeden Önce):** İstersen `4.00 m` kütüğü boydan **2× `2.00 m`** veya **4× `1.00 m`** yapabilirsin (sabit hızar/sehpada `[Shift+Q/E]` ile uzunluk kesim hattı kayar). **Kural: $L_{\text{kesim}} \le L_{\text{kütük}}$** — `2.00 m` kütükten asla `3.00 m` tahta çıkmaz!
3. **Kesit Seçimi (Canlı 2B Dairesel Kesim Şeması):**
   - Sehpanın uç kesitine bakınca kütük dairesi içinde sığan tüm tahtaların canlı yeşil/kırmızı 2B çizimi görünür.
   - **6 Hazır Mimari Şablon (`[1]..[6]`):**
     - `[1]` `3×10 cm` (İnce duvar/çatı tahtası, çit çıtası)
     - `[2]` `3×15 cm` (Geniş cephe/çatı kaplama tahtası)
     - `[3]` `5×20 cm` (Döşeme kalası, basamak)
     - `[4]` `10×10 cm` (Orta dikme / mertek)
     - `[5]` `15×15 cm` (Kat kirişi)
     - `[6]` `20×20 cm` (Ağır ana sütun)
   - **Serbest Ayar (`[W/S]` veya kaydırıcı):** Genişlik `w` (`2..60 cm`), kalınlık `t` (`1.5..60 cm`), boy `L` (`0.50..L_kütük`).
4. **Geometrik Uygunluk & Kerf Paketleme Hesabı:**
   - **İç çap:** $D_{\text{iç}} = 0.90 \cdot D_{\text{ort}}$ (kabuk payı düşülür; `k = 1` adet tek kare için $\sqrt{w^2 + t^2} \le D_{\text{iç}}$ şarttır).
   - **Çoklu tahta satır paketleme:** $R = D_{\text{iç}} / 2$. Dikeyde merkezden simetrik satır adımı $s_y = t + \text{kerf}$ olmak üzere her $y_r$ satırının kullanılabilir kiriş genişliği:
     $$W(y_r) = 2 \cdot \sqrt{R^2 - (|y_r| + t/2)^2}$$
     O satırdan çıkan tahta sayısı $n_r = \left\lfloor \frac{W(y_r) + \text{kerf}}{w + \text{kerf}} \right\rfloor$. Toplam tek boy adedi $N = \sum_r n_r$, boydan bölme çarpanı $M = \lfloor L_{\text{kütük}} / L_{\text{kesim}} \rfloor$ (kalan $< 0.50\text{ m}$ yakacak odun) → **Toplam ürün = $N \times M$ adet!**
5. **Kesin Sayısal Örnekler (2B satır-paketleme formülüyle doğrulanmış, `L_kesim = L_kütük`):**
   - **`Ø20 cm × 3.0 m` Huş** ($D_{\text{iç}} = 18.0\text{ cm}$):
     - `3×12 cm` tahta → Yarma `12 mm`: **`3 adet`**, Testere `5 mm`: **`3 adet`**, Hızar `3 mm`: **`4 adet`** (`3.0 m`).
     - `20×20 cm` sütun → **`0 adet` (KIRMIZI ENGELLİ: köşegen `28.3 cm > 18.0 cm`!)**.
   - **`Ø36 cm × 4.0 m` Sarıçam** ($D_{\text{iç}} = 32.4\text{ cm}$):
     - `3×15 cm` tahta → Yarma: **`8 adet`**, Testere: **`10 adet`**, Hızar: **`10 adet`** (`4.0 m`; boydan `2.0 m` bölersen Testere **`20 adet`**!).
     - `10×10 cm` dikme → Yarma: **`4 adet`**, Testere: **`4 adet`**, Hızar: **`5 adet`** (`4.0 m`).
     - `20×20 cm` sütun → **`1 adet`** (`4.0 m`, köşegen `28.3 cm ≤ 32.4 cm`).
   - **`Ø64 cm × 6.0 m` Kadim Meşe** ($D_{\text{iç}} = 57.6\text{ cm}$):
     - `3×15 cm` tahta → Yarma: **`31 adet`**, Testere: **`40 adet`**, Hızar: **`40 adet`** (`6.0 m`; boydan `3.0 m` bölersen Testere **`80 adet`**!).
     - `5×20 cm` kalas → Yarma: **`14 adet`**, Testere: **`16 adet`**, Hızar: **`16 adet`** (`6.0 m`).
     - `20×20 cm` ağır sütun → Yarma: **`2 adet`**, Testere: **`4 adet`**, Hızar: **`4 adet`** (`6.0 m`).
6. **Kesimi Başlat (`[E]` Basılı Tut):** İlerleme çubuğu gerçek kesim yüzey alanına ve ağaç sertliğine göre akar (Söğüt/Kavak hızlı, Meşe/Demir Ağacı 2.5× daha yavaş ve daha yüksek kalori/stamina harcar). Mekanik hızarda `[E]` bir kez başlatır, tork oldukça kendi biçer.
7. **Çıktının Gittiği Yer:** Üretilen tahtalar **envantere asla girmez**; sehpanın çıkış kollarına / `4.0 m` içindeki uyumlu **`TimberStack` kereste paletine** (yoksa düzgün yere yığın olarak) kendi gerçek ölçüleriyle (`3×15 cm × 4.0 m Meşe`) dizilir. Yan kapaklar `SplitFirewood`, talaş ise yakıt/ahşap gübresi/harç katkısı (`Sawdust`) olarak yan sepete düşer.
8. **Kesit Mukavemeti (Gerçek Mühendislik):**
   - Eğilme atalet momenti $I = \frac{b \cdot h^3}{12}$ (yatık koyulan `5×20 cm` kalas ile **dik koyulan** `20×5 cm` kiriş arasında **16 kat** fark vardır!).
   - Sütun burkulması: Narinlik oranı $\lambda = L_{\text{eff}} / r_{\min}$. Çok uzun ve ince `3×10 cm × 4 m` bir çıta sütun olarak kullanılırsa neredeyse hiç yük taşımaz ve sarı uyarıdan sonra bel verip kırılır.

### 2.4 Ne Yapılabilir / Ne Yapılamaz (İP-2)
- **Yapılabilir:** Aynı kütükten farklı şablon veya serbest ölçüde tahta/kiriş biçmek; `5×20` kalası dik çevirip (`[R]`) kiriş gibi yüksek mukavemetle kullanmak; `4.0 m` tahtayı `2.3 m` açıklığa çakıp kalan `1.7 m` parçayı gerçek fiziksel tahta olarak geri almak.
- **Yapılamaz:** Kütük kırarak tahta almak; yakacak odundan (`SplitFirewood`) tam boy kalas biçmek; `2.0 m` kütükten `3.0 m` tahta veya `22 cm` Huş'tan `20×20 cm` sütun çıkarmak; tahtayı envanter/çanta slotuna sokmak.

### 2.5 Uç Senaryolar ve Kesin Cevaplar (İP-2)
| # | Soru / Uç Senaryo | Kesin Sistem Davranışı |
| :---: | :--- | :--- |
| U2-1 | `8.0 m` dev bir kütüğü `2.1 m` bıçkı sehpasına koymaya çalışırsam? | Sehpa destek boyu maks `6.0 m` (+`1.0 m` konsol taşma); `> 6.5 m` kütük sehpada denge dışı kalır ve uyarı verir: *"Kütük çok uzun (8.0 m > 6.5 m)! Önce baltayla bölün veya Mekanik Hızar uzatma kızağı kullanın."* |
| U2-2 | Kesimin ortasındayken (`%45`) `[E]`'yi bırakırsam veya kaçarsam? | Kesim ilerlemesi **kütük üzerinde kalıcı** saklanır (`SawCutProgress01 = 0.45`). Geri dönüp devam edilebilir; kesit ölçüsü o noktadan sonra kilitlidir (`[Shift+R]` ile kütüğü iptal edip indirirsen yarık/çentikli kütük yere düşer). |
| U2-3 | Kütüğün ortasını biçtim ama `15×15` yerine tek tahta kaldıktan sonra artan kalın yan parçayı tekrar biçebilir miyim? | Kalınlığı `>= 10 cm` ve genişliği `>= 10 cm` olan büyük yan kapaklar *"yarım kütük/kapak (`Flitch`)"* olarak bırakılabilir ve tekrar sehpaya konulabilir; daha ince kabuklu yanlar `SplitFirewood` olarak çıkar. |
| U2-4 | Çerçeve testereyi kesimin ortasında dayanıklılığı sıfırlanırsa? | Testere kırılır/körelir, kesim `%45`'te durur ve kütük zarar görmeden sehpadan kurtarılabilir. |
| U2-5 | Çakarken `4.0 m` tahtayı `2.3 m` boşluğa koydum, kalan `1.7 m` ne olur? | Asla cebe girmez! `>= 0.50 m` olan `1.70 m` **aynı kesit ve ağaç türünde** gerçek fiziksel parça olarak yere/çıkış eline düşer. `< 0.50 m` fire parçası `SplitFirewood` olur. |
| U2-6 | Çıkış `TimberStack` paleti doluyken hızar çalışmaya devam ederse? | Hızar **otomatik duraklar (`OutputBlocked`)** ve kırmızı uyarı bayrağı kaldırır; asla tahta silmez ve sonsuz yığın patlaması yapmaz. |
| U2-7 | `3×10 cm` ince çıtadan `20×20 cm` sütun elde etmek için üst üste 4 tahtayı çivilersem (lamine kiriş)? | Evet! Gerçekteki gibi çivilenmiş kompozit kiriş çalışır; ancak çivi/kavela sayısı yeterli değilse kayma yüzünden masif `20×20 cm` kirişin yalnızca `%55–75` dayanımını verir. |
| U2-8 | Aynı bıçkı sehpasında `Ø20 cm` Huş'tan sonra `Ø60 cm` Meşe koyarsam ayar sıfırlanır mı? | Hayır, seçili şablon korunur; yeni kütüğe sığmıyorsa kırmızıyla uyarır, sığıyorsa otomatik yeniden paketleme önizlemesi güncellenir. |
| U2-9 | Mekanik hızarın su çarkı durursa (`ω < 0.45 rad/s`)? | Kesim olduğu yüzdede duraklar; rüzgâr/akış dönünce kaldığı yerden devam eder. |
| U2-10 | Düz olmayan konik/eğri (Söğüt veya uç) kütüğü biçerken ne hesaplanır? | Kesim çapı **en dar uç çapından (`D_min`)** hesaplanır ki her çıkan tahta tam boy kusursuz olsun; kalın uçtan artan kama bölümü otomatik `SplitFirewood` olarak düşer. |

---

## 3. İP-3 — Tuğla, Kerpiç, Kiremit ve Diğer Eksik Malzeme Üretim Zincirleri

### 3.1 Geleneksel Pişmiş Tuğla (5 Zorunlu Fiziksel Aşama)
1. **Aşama 1 — Kil Yoğurma (Tempering Pit / Harç Teknesi):**
   - `2× Kil Topağı + 1× Kum Öbeği + Su` tekneye konur; ayakla/kürekle/tokmakla (`[E]` basılı tut, `3–4 sn`) yoğrularak hava kabarcığı alınmış **`TemperedBrickClay`** hamuruna dönüşür (kıvam `%0 -> %100`). *(Hava kabarcığı/yetersiz yoğurma fırında +%15 çatlama riski bırakır.)*
2. **Aşama 2 — Ahşap Tuğla Kalıbına Basma, Sıyırma ve Kalıptan Çıkarma:**
   - **Kalıp Türleri:**
     - `BrickMold1` (İlkel 1'li ahşap kalıp — 4 dal/kalas + 2 kavela, 0 metal!).
     - `BrickMold4` / `BrickMold6` (Marangozlukta yapılan **4'lü / 6'lı çoklu kalıp** — tek hamlede 4 veya 6 tuğla basar!).
   - **Oyuncu Adımları:**
     1. Kalıbı düz zemine veya çalışma masasına koy (`[RMB]`).
     2. Kalıbın içine **ince kum serp** (`[E]` kum öbeğiyle — *kalıp yağlama/kumlama*; yapılmazsa kil yapışır ve çıkarırken tuğla dağılır!).
     3. Yoğrulmuş kil hamurunu kalıba **bas** (`[E]` — kalıp boşlukları gözle dolar).
     4. Düz ahşap sıyırma çıtasıyla veya malayla üstü **sıyır** (`[E]` veya `[LMB]`).
     5. Kalıbı **ters çevirip yukarı çek** (`[E]` veya `[RMB]`). **Kalıp ASLA fırına girmez** — temizlenip elde/masada kalır; geride yerde **`%22` nemli ıslak Yeşil Tuğla (`GreenBrick`)** dizisi kalır! *(4'lü kalıp 1 hamlede 4 tuğla çıkarır.)*
3. **Aşama 3 — Kurutma Rafı / Gölgelik *Hack* Dizimi (`%22 -> %5` Nem):**
   - Islak yeşil tuğlalar (`Moisture01 = 0.22`) kucakta taşınıp (maks 4) ya açık havada aralıklı sıralara (*hack*), ya da **Ahşap Kurutma Rafı (`BrickDryingRack` — yağmur korumalı sundurmalı!)** üstüne dizilir.
   - Kuruma hızı: Güneşli/rüzgârlı havada `~90 sn` (veya yanan mangal/fırın yakınında `2.5×` hızlı); kapalı/soğuk havada yavaşlar.
   - **Yağmur Kuralı:** Üstünde çatı/branda/`BrickDryingRack` örtüsü yokken yağmur yağarsa nem artar (`Moisture01 -> 0.40+`); **%35 üstünde ıslak tuğla yumuşayıp eriyerek `ClayLump` (kil topağına) geri döner!**
   - **Donma Kuralı (`T < 0°C`):** Nemli (`> %10`) yeşil tuğla donarsa buz genleşmesi yüzünden **ufalanır/çatlar** (ateş/mangal/kapalı oda korur).
4. **Aşama 4 — Tuğla Fırını / *Clamp Kiln* Dizimi & Pişirme (`950°C`):**
   - İki fırın seçeneği:
     - **İlkel *Clamp Kiln* (Sıfır Kalıcı Fırın!):** Kurumuş yeşil tuğlalar yerde kendi aralarında **hava kanallı küp** şeklinde dizilir, altına yakacak odun/kömür kanalları açılır, dışı çamurla sıvanır ve tutuşturulur (`~120 sn` oyun içi pişirme + soğutma).
     - **Kalıcı Tuğla Fırını (`MasonryKiln`):** Daha az yakıtla (`%40` tasarruf) ve daha homojen sıcaklıkta seri pişirme (tek seferde `32–64` tuğla!).
   - **Buhar Patlaması Kuralı:** Nem oranı **`> %10`** olan yeşil tuğla fırına atılırsa sarı uyarı çıkar; yine de yakılırsa içindeki su buharlaşarak tuğlaların **`%40–80`'ini çatlatıp kırık tuğla (`BrickRubble`)** yapar!
5. **Aşama 5 — Soğutma, Sıcaklık Yanığı ve Çıkarma:**
   - Fırın `950°C`'den soğudukça (`< 65°C` güvenli) tuğlalar **terakota kırmızı pişmiş tuğla (`FiredBrick`)** olarak çıkar (kırılan/fazla yanan kenar tuğlalar koyu kahve yüksek sertlikte klinker tuğlaya, az yananlar soluk turuncuya döner — yeniden fırınlanabilir!).
   - Fırın `> 80°C` sıcakken çıplak elle almaya kalkarsan el yanığı/HP hasarı ve kırmızı uyarı olur; soğumasını bekle veya **Demir Maşa** kullan.

### 3.2 Kerpiç Tuğla (`AdobeBrick`) ve Kiremit (`RoofTile`)
- **Kerpiç Tuğla:** Yoğurma (`2× Kil + 1× Saman/Lif + 0.5× Kum + Su`) → `BrickMold1/4` kalıplama → Kurutma Rafında **`%22 -> %6` güneşte kurutma** → **BİTTİ (fırına girmez!)**. Yağmura açık bırakılırsa/sıvasız dış duvarda sürekli yağmur yerse zamanla aşınır.
- **Kiremit (`RoofTile`):** Yoğrulmuş kil → **`CurvedTileMold`** (kavisli ahşap şablon + kesme teli) → Kurutma Rafında kurutma (`%22 -> %5`) → `950°C` Tuğla Fırınında pişirme → **Pişmiş Kiremit**. *(Tuğlayla aynı tariften kiremit çıkma hatası kalkar!)*

### 3.3 Diğer Yüzeysel Malzeme Üretimlerinin Derinleştirilmesi
- **Kesme Taş (`CutAshlarStone`):**
  1. Taş ocağında/ana kayada **`QuarryFeatherAndWedges`** (sıralı delik + kama çakma) ile **kaba ocak bloğu** koparılır.
  2. Blok araba/omuzla taşçı sehpasına getirilir (çantaya sığmaz!).
  3. **`ToolMasonChisel` + Çekiç** ile **4 yüz yontulur** (her yüz için görsel olarak yamuk kenarlar düzleşir + taş yongası düşer) → tam ölçülü `AshlarBlock`!
- **Kurşunlu Pencere Camı (`GlassPane`):**
  1. **Odun Külü (`WoodAsh` — ocak/fırından)** + su ile **Potas (ergitici tuz)** elde edilir (yoksa sadece `2× Kum` `1700°C` isteyip erimez!).
  2. `2× İnce Kum + 1× Potas + 0.5× Kireç` → Kil potada **`1150–1350°C` Cam Fırınında** ergitme (körük gerekir!).
  3. Kızgın camı **Döküm Tablasına** dök → soğutma fırınında/yavaş soğumayla **cam levha** (aniden suya atılırsa çatlar!).
  4. **Kurşun/Demir Çıta (`IronHardware`)** ile pencere çerçevesine oturt → `GlassPane` (kırılgan; samanlı kasada taşınır).
- **Çelik Donatı / H-Kiriş (`SteelRebar` / `SteelHBeam`):**
  1. Külçe/dövme demir fırında kızgın sarı sıcaklığa (`> 900°C`) ısıtılır.
  2. Demirci tezgâhında **ısıtılmış çubuk çekme/burma** (donatı paketi) veya **levha kaynaklama/perçinleme** (H-kiriş) ile gerçek sayıda darbe/süreyle üretilir; 2 soğuk külçe → 140 kg H-kiriş kestirmesi kalkar!
- **Beton / Harç:** Mevcut 4 beton karışımı (`Grobeton`, `C25 Yapısal`, `Roma Puzolan`, `C40 Hidrolik`) ve `900°C/1450°C` kireç-klinker kimyası korunur; yalnızca üretim çıktısı kovalar **envantersiz fiziksel kova** (iki elde maks 2 kova) olur.

### 3.4 Uç Senaryolar ve Kesin Cevaplar (İP-3)
| # | Soru / Uç Senaryo | Kesin Sistem Davranışı |
| :---: | :--- | :--- |
| U3-1 | Kalıbı kumlamadan doğrudan kil basarsam ne olur? | Çıkarırken sarı uyarı verir; tuğlaların `%50`'si kalıba yapışıp bozulur (hamur geri alınabilir, tekrar yoğrulur). |
| U3-2 | Islak yeşil tuğlayı kurutmadan doğrudan fırına atarsam? | `Moisture01 > 0.10` olduğu için sarı/kırmızı uyarı verir; yanmaya başlayınca buhar basıncıyla çatlar ve `BrickRubble` (moloz) olur. |
| U3-3 | Kuruyan tuğlaların yarısında (`%14` nem) yağmur başlarsa? | Üstü örtüsüzse nem geri yükselir (`+%1/10 sn`); `%35` eşiğinde eriyip kil topağına döner. Branda sundurma / `BrickDryingRack` altındaysa %100 korunur. |
| U3-4 | `BrickMold4` kalıbı fırına atılırsa veya ateşe düşerse? | Ahşap olduğu için yanar/tüketilir; normal akışta kalıp ters çevrildikten sonra elde/masada kalır. |
| U3-5 | Kurutma rafında `%12` nemdeki tuğlayı taşırken düşürürsem? | Yaş tuğla şekli bozulup **`ClayLump`** hamuruna geri döner (kayıp olmaz, yeniden kalıplanır). |
| U3-6 | Fırında `950°C` pişmiş tuğlayı soğumadan (`220°C`) çıplak elle almaya çalışırsam? | Yanık uyarısı + HP hasarı (`8 HP`), tuğla yere düşer. Maşa veya `< 65°C` soğuma beklenir. |
| U3-7 | Çok sıcak (`1400°C`) fırında tuğla pişirirsem? | Aşırı pişmiş koyu morumsu klinker tuğlaya (bazıları eriyip yamulur — `%25` fire) dönüşür; sağlam çıkanlar ekstra basınca dayanıklı olur. |
| U3-8 | *Clamp Kiln* yaparken etrafını çamurla sıvamayı unutursam? | Isı kaçar, tepe sıcaklığı `720°C`'de kalır ve tuğlalar yarı pişmiş (sarımsı-yumuşak, yağmurda dağılan) çıkar. |
| U3-9 | Sadece `ClayLump` (yoğrulmamış ham kil) ile kalıba basarsam? | Hava kabarcığı oranı yüksek olur (`+%20` çatlama riski), ama engellenmez. |
| U3-10 | Kışın `-8°C` havada dışarıda tuğla kurutmak istersem? | Buharlaşma neredeyse durur (`0.1×`) ve `> %10` nemli tuğla **donup çatlar**; kapalı odada şömine veya `SiteBrazier` yanında kurutulmalıdır. |
| U3-11 | Kalıptan çıkan ıslak `GreenBrick` yerde kaldı; elime nasıl alırım ve nasıl kurutma rafına taşırım? | `GreenBrick` (`%22` nem) yerden `[E]` ile kucağa en fazla `4` adet alınır (veya `BrickMold4` ters çevrilince doğrudan **düz taşıma tablası / `HackBoard`** üstüne bırakılır ve `4` ıslak tuğla birlikte taşınır!). Sert sallama/düşürmede şekli bozulup `ClayLump`'a döner. |
| U3-12 | Pişmiş `64` tuğlayı fırından tek tek mi alacağım? | Hayır! Soğuduktan (`< 65°C`) sonra fırının önüne `BrickHod` (tek seferde `12`) veya el arabası (`40`) getirip `[E]` basılı tutarak seri boşaltabilir, ardından paletin yanında `[Shift+E] Quick-Dump` ile 64'lük küp istife tek seferde dizebilirsin. |
| U3-13 | *Clamp Kiln* kapasitesi nedir ve pişirme bitince kül çıkar mı? | Tek bir *Clamp Kiln* `16..64` arası kuru yeşil tuğla alır (yakıt oranı: `1` odun/kömür ≈ `4` tuğla). Pişirme bitip çamur sıva kırıldığında tuğlalarla birlikte **`WoodAsh` (Odun Külü)** çıkar — bu kül cam yapımında **Potas** hammaddesidir! |
| U3-14 | Buhar patlamasında veya düşmede kırılan **`BrickRubble`** çöp mü? | Hayır! Moloz (`BrickRubble`) el arabasıyla taşınabilir; **Grobeton / yol dolgusu / drenaj çakılı** yerine agrega olarak kullanılır (yapısal tuğla duvar örmede kullanılamaz). |

---

## 4. İP-4 — Palet Lojistiği, Renk/Etkileşim Ayrımı ve Oto-Dizme

### 4.1 `[F2]` Palet Renkleri & Mala / Harç Etkileşim Karmaşasının Çözümü
- **Görsel Kilit:** `StoneBrickPallet` artık iki farklı görünüşü karıştırmaz; isim ve etiketler ayrılır:
  - **Tuğla Paleti (`BrickPallet`):** Altında `🧱 Tuğla` simgesi, daima **terakota kırmızı (`RGB 188,92,62`)**.
  - **Kesme Taş Paleti (`AshlarPallet`):** Altında `⬜ Kesme Taş` simgesi, daima **açık gri/krem (`RGB 207,198,178`)**.
  - **Kiremit Paleti (`RoofTilePallet`):** Kavisli kırmızı kiremit istifi.
- **Mala (`ToolTrowel`) ve Tuğla Etkileşim Ayrımı (Tek Tuş Karmaşası Biter):**
  - `ToolTrowel` ile **Palet/Tekneye `[RMB]`**: Bağlantı kurar (`Site-Link`), asla sıva atmaz.
  - `ToolTrowel` ile **Duvar Yüzeyine Tek `[RMB]`**: Yalnızca **Sıva / Badana / Mineral Boya** (mevcut boya rengi HUD'da net renk kutusuyla yazar: `[R] Renk: Kireç Beyazı / Terracotta...`).
  - `ToolTrowel` ile **Basılı Tut `[RMB]` + Sürükle**: Yalnızca **2B Tuğla / Taş Duvar Örme**. Tuğla paleti ve harç teknesi bağlıysa paletin gerçek rengi/malzemesi (kırmızı tuğla veya gri taş) örmeye birebir geçer — sessizce başka malzemeye düşüş (**gri↔kırmızı sürprizi**) **tamamen kalkar**.
  - Kucakta tuğla taşırken **`[RMB]` Tek Tık**: Yalnızca kucaktaki tek tuğlayı istediğin noktaya elle bırakmak/koymak isteyenler için çalışır (harçsız kuru istif veya tekil tamir!).

### 4.2 Palet Yapımı, Doldurma, Boşaltma ve Taşıma Kuralları
- **Boş Palet (`EmptyPallet`, ~18 kg):** Marangozluk masasında `4× Kalas + 8× Çivi/Kavela` ile (veya acil durumda yerde şablonla) yapılır; tek başına **boşken iki elle kucaklanıp taşınabilir** (eller kilitli).
- **Palete Doğrudan `[E]` ile Dizme (Yeni!):**
  - Kucağında tuğla/kerpiç/kiremit/kesme taş/kalas varken **boş veya aynı malzemeden yarı-dolu palete** bakıp **`[E]`** bastığında elindeki yük otomatik olarak o mükemmel 90° çapraz küp istife (`BuildDynamicFillMesh`) **tek tek sırayla** dizilir (`BrickHod` dahil!).
  - **`[E]` Basılı Tut:** Yakındaki `BrickHod` veya arabadan hızlı ardışık yükleme.
  - **Malzeme Karışma Kuralı:** Tuğla paletine kesme taş koyulamaz; sarı/kırmızı uyarı verir (*"Bu palet Pişmiş Tuğla için; Kesme Taş için boş palet kullanın"*).
  - **`[F4]` Yaratıcı Mod:** Boş palete `[Shift+E]` (veya hızlı menü) ile tek tıkla **`64/64`** tam istif doldurulabilir.
- **Dolu Palet Taşıma (`[P]` Işınlaması Kalkar!):**
  - `[P]` ile **dolu palet ışınlama tamamen kaldırılır** (yalnızca `[F4]` Yaratıcı modda hızlı test taşıması kalabilir).
  - **Survival'da dolu palet (`64 tuğla ≈ 223 kg`!) 3 gerçek yolla taşınır:**
    1. **Tek tek / `BrickHod` / El Arabası:** Paletten al, hedef palete `[E]` ile diz.
    2. **Palet Kızağı (`PalletSled`) / Ağır Tekerlekli Araba:** Paletin altına sürerek vinç/kaldıraçla yükle ve çek.
    3. **Makaralı Vinç (`GinPoleHoist`):** Paleti dikey olarak 2./3. kat iskele platformuna kaldır.

### 4.3 Uç Senaryolar ve Kesin Cevaplar (İP-4)
| # | Soru / Uç Senaryo | Kesin Sistem Davranışı |
| :---: | :--- | :--- |
| U4-1 | Dolu paletin altını kazarsam veya paleti baltayla kırarsam? | Palet kırılınca içindeki **64 tuğlanın hiçbiri silinmez**; kütle korunarak fiziksel yığın halinde yere saçılır (kiremit/cam gibi kırılganlar darbe hasarı alabilir!). |
| U4-2 | Boş paleti eğimli yamaca koyarsam? | `> 18°` eğimde kırmızı uyarı (*"Zemin çok eğimli — tuğla istifi devrilir"*); `10–18°` arası sarı uyarı, üstüne dizilen istif kayma riski taşır. |
| U4-3 | `MortarTrough` (harç teknesi) ve `BrickPallet` bağlıyken harç biterse? | Otomatik olarak gri taşa veya harçsız dizime **geçmez**; sürükleme hayaleti kırmızı olur ve *"Harç bitti!"* der. |
| U4-4 | Paletin içinde 64 tuğla varken sadece 10 tanesini başka yere taşımak istersem? | `[Shift+E]` ile kucağına/Hod'a al (`1..4` veya Hod'da `12`), hedef boş/uyumlu palete `[E]` ile diz. |
| U4-5 | Paleti boşalttım (`0/64`), tekrar başka malzeme (ör. Kesme Taş) için kullanabilir miyim? | **Evet.** `CurrentCount == 0` olduğunda paletin kilitli `MaterialId`'si sıfırlanır ve herhangi bir uyumlu malzeme için yeniden kullanılabilir. |
| U4-6 | İskele üstündeki mini-palete tuğlayı nasıl çıkaracağım? | Merdivenden `BrickHod` (tek elle tutulan omuz teknesi) ile çıkarıp `[E]` boşaltarak veya yerdeki **Makara/Vinç (`GinPoleHoist`)** ile komple kaldırarak. |
| U4-7 | Dolu paletin üstüne oyuncu zıplayabilir mi? | Evet, gerçek üst yüzey yüksekliğine (`PalletDeckTopY + layer * brickH`) göre basılır; tuğla azaldıkça collider yüksekliği de alçalır. |
| U4-8 | `[F2]` şantiyesinde gelen tuğla paleti `64/64` iken Survival'da `[P]`'ye basarsam? | *"Dolu palet (223 kg) elle taşınamaz! El arabası, BrickHod veya Palet Kızağı kullanın."* uyarısı verir; palet yerinden kımıldamaz. |

---

## 5. İP-5 — Evrensel Envantersiz Fiziksel Taşıma ve Merkezi İki-El Kilidi

### 5.1 1..142+ Tüm Eşyaların Kesin 3-Sınıf Ayrımı

| Sınıf | Kural | Eşyalar |
| :--- | :--- | :--- |
| **Sınıf A — Çanta / Kemer (`Pocket`)** | Küçük/hafif eşyalar; çanta **`35 kg` tavanına** dahil. Tek elle kullanılır, hotbar'a girer. | Tüm el aletleri ve silahlar (çekiç, mala, testere, balta, geniş balta, froe, keser, şakul, ip, maşa, kazma, kürek, şişleme çubuğu, anahtar, fener), çiviler, ahşap kavelalar, **demir menteşe/sürgü/hırdavat**, ankraj civata seti, bitki lifi, ip/halat, kömür, cevher parçaları, küçük kil/kum/kül/toz porsiyonları, yiyecek/matara/iksir, bandaj, çakmaktaşı, küçük alet başları, ham deri, kumaş, zırhlar. |
| **Sınıf B — Kucak/Omuz + Paletten Oto-Dizilen (`PhysicalBulk`)** | **ENVANTERE/HOTBARA ASLA GİRMEZ.** Çıplak elle kucakta/omuzda sınırlı sayıda taşınır (**iki eli kilitler**). Toplu taşımada Hod/El Arabası/Tomruk Arabası/Palet kullanılır. Palet/tekneden **Site-Link basılı-tut-çek-bırak oto-dizme** destekler. | • **Tuğla / Yeşil Tuğla / Kerpiç** (elde 2–4, Hod 12, araba 40, palet 64)<br>• **Kiremit** (elde 4, kasa 24, araba 36, palet 64 — *kırılgan*)<br>• **Kesme Taş `Ashlar`** (iki elde 1, Hod 3, araba 12, palet 32)<br>• **Kaba Taş Blok / Kireçtaşı Blok** (iki elde 1, araba 12, palet 32)<br>• **Kesitli Kalas / Tahta / Kalıp Tahtası** (omuzda 1–3 kütleye göre, araba 12–16, istif 48)<br>• **Yuvarlak Kütük / Kiriş / Oluklu Direk** (omuzda 1 ≤125 kg, tomruk arabası 3, istif 16)<br>• **İnşaat Demiri / Çelik H-Kiriş / Trapez Sac** (omuz 1 veya araba 3–6, raf 24)<br>• **Dolu Harç / Beton / Su Kovası** (her elde 1 = maks 2 kova, araba 6)<br>• **Çimento / Kireç Çuvalı (25 kg)** (omuzda 1, araba 6, palet 24 — *yağmura duyarlı*)<br>• **Cam Levha** (iki elde 1, samanlı kasada 8 — *kırılgan*)<br>• **Saz / Zona Demeti / Çit Paneli** (kucakta 1–2, araba 12–16, palet 32) |
| **Sınıf C — Tekil Büyük Fiziksel Obje (`HeavySingleObject`)** | **ENVANTERE/HOTBARA ASLA GİRMEZ, oto-dizme yoktur.** Tek parça olarak iki elle/omuzda taşınır (**iki eli kilitler**). `[G]` ile yere bırakılır veya sokete oturtulur. | • **Bileşik kapı kanadı** (ahşap/demir/karışık!)<br>• **Pencere kasası / kepenk**<br>• **Ahşap el merdiveni / dik merdiven**<br>• **Mobilyalar** (sandık, masa, yatak, raf, fıçı, şantiye mangalı)<br>• **Boş ahşap palet, ahşap/demir tuğla kalıbı (4'lü/6'lı), kiremit kalıbı, kemer kalıbı, büyük tekerlek, branda paketi, çelik/kamalı dikme, el değirmeni taşı, su çarkı gövdesi** |

*(Özel İstisna — Tek Elli Taşıyıcı: **`BrickHod`** omuzda taşındığında **1 eli serbest** bırakabilir; böylece merdivenden tırmanılabilir ama ağır alet/silah/çift el kullanılamaz.)*

### 5.2 Merkezi İki-El Kilidi (`PhysicalCarryState`) Kuralları
Oyuncu herhangi bir B (kucak/omuz/2 kova) veya C (tekil büyük obje) yükünü aldığında tek bir merkezi durum kilidi aktif olur:
- **KİLİTLENENLER:** Hotbar tuşları (`1..9` ve tekerlek), silah çekme/saldırma/bloklama, tüm el aletleri (balta, çekiç, mala, testere, kazma), dik merdiven tırmanma (BrickHod hariç), kapı kolu/sürgü açma *(vücutla iterek hafif aralama hariç)*, ikinci bir yük alma.
- **SERBEST KALANLAR:** Yürüme (kütle bandına göre `1.0× / 0.85× / 0.62× / 0.35× / 0.15×`), yön değiştirme, bakılan hedefe bırakma/oturtma (`[RMB]`), acil bırakma (`[G]`), el arabasına/palete/tezgâha koyma (`[E]`).
- **Kütük Özel Kontrolü:** Eski `IsCarryingShoulderLog` açığı kapanır; kütük taşırken `[B]`, `[N]` veya başka bir alet kullanmak **kilitlidir** — önce `[G]` ile yere bırakılır.
- **Aşırı Ağır (`> 60 kg`) Yükler:** Koşma/zıplama kapanır; `> 85 kg` yalnızca sürükleme (`0.15×` hız) veya **`HaulerCarryHook` (2 kişi)** / araba / kızak gerekir.

### 5.3 Oyuncuyu Bezdirmeyen Toplu Kolaylıklar (Her B Sınıfı İçin)
1. **Evrensel Site-Link Basılı-Tut-Çek-Bırak:** Tuğla, kerpiç, kesme taş, kiremit, duvar/döşeme/çatı tahtası, kalıp tahtası, donatı demiri, çit çıtası.
2. **El Arabası (`Wheelbarrow`) `Quick-Dump`:** Arabayı palet/tekne yakınına (3.5 m) getir, `[Shift+E]` → içindekiler uyumlu tüm palet/teknelere otomatik çapraz istiflenir.
3. **Sürükle-Yükle / `BrickHod`:** Palete bakarak `[E]` basılı tut → kucak/Hod hızlı dolar.
4. **2-Kişilik `HaulerCarryHook`:** Ağır çelik H-kiriş, `160 kg` kale kapısı veya `7 m` Meşe kütüğü 2 oyuncu (veya eşlikçi NPC) tarafından paylaşılıp taşınır.

### 5.4 Uç Senaryolar ve Kesin Cevaplar (İP-5)
| # | Soru / Uç Senaryo | Kesin Sistem Davranışı |
| :---: | :--- | :--- |
| U5-1 | İki elimde 2 dolu harç kovası varken kapıyı nasıl açacağım? | Kova taşırken el kilidi açık olduğu için kolu çeviremezsin; kapı sürgülü değilse gövdenle yavaşça itip aralayabilirsin ya da 1 kovayı `[G]` ile yere koyup `[E]` ile açarsın. |
| U5-2 | Kucakta 4 tuğla taşırken düşman saldırırsa? | Otomatik savaşamazsın; `[G]` anında 4 tuğlayı önüne bırakıp **`0.1 s`** içinde elleri açar ve silah çekebilirsin (tuğlalar yere dağılır, silinmez!). |
| U5-3 | Dolu kucağımda 4 tuğlayla merdiven tırmanmaya çalışırsam? | Engellenir (*"İki elin dolu — BrickHod veya Vinç kullanın"*). |
| U5-4 | `[F4]` Yaratıcı Modda B ve C sınıfı eşyalar hotbara alınabilir mi? | **Evet**, test hızını korumak için yalnızca `[F4]` Yaratıcı bypass açıktır; Survival'a (`[F4]` kapatma) geçince eldeki geçersiz B/C yığını sessizce silinmeden önüne yere/palete bırakılır. |
| U5-5 | `LogAndSteelCart` doluyken (`3` kütük) üzerine başka bir şey yüklemeye çalışırsam? | `3/3` dolu uyarısı verir; önce bir kütük indirilir veya bırakılır. |
| U5-6 | Dolu `BrickHod` ile su derinliğine/nehre girersem? | Harç/kireç/çimento ıslanıp bozulur/ağırlaşır; pişmiş tuğla ve kesme taş etkilenmez. |
| U5-7 | Oyundan çıkıp tekrar girince elimde/omzumda tuttuğum kütük veya kapı kaybolur mu? | Hayır! `Save/Load v5` oyuncunun aktif `PhysicalCarryState` yükünü (tür, çap, boy, kesit veya bileşik kapı referansı) tam olarak kaydedip geri yükler. |
| U5-8 | Boş kova (`ToolFluidBucket`, `2.0 kg`) çantaya girer mi? | İçi boşken kemere/çantaya maks `2` adet girebilir; **su/harç/beton dolduğu an** (`14–22 kg`) `PhysicalBulk` olur, elde maks `2` taşınır (çantada boş kova doldurulursa taşan kova hemen elde/yere çıkar). |
| U5-9 | Aynı anda farklı ağaç türünden kalas/tahta (ör. `1 Meşe + 1 Çam`) kucaklayabilir miyim? | **Evet**, fiziksel boyutları benzer ve toplam kütle tavanı içindeyse taşınabilir; `PhysicalCarryState` yığını en fazla `3` alt-girdili küçük sabit dizi tutar (her parçanın kendi `WoodSpeciesId` ve `WxTxL` ölçüsü korunur!). |
| U5-10 | `950 kg` dev yaş Meşe gövdesini bölmeden yerde biraz yuvarlayıp çekebilir miyim? | Tek başına omuza alınamaz, ancak **`[E]` basılı tut + `[WASD]`** ile düz zeminde çok yavaş (`0.20×` hız, yüksek stamina) kısa mesafe **yuvarlanabilir**; yokuş yukarı taşımak için bölme veya `LogAndSteelCart` gerekir. |

---

## 6. İP-6 — Fiziksel Montaj Tezgâhları (Sihirli "Üret" Butonunun Kalkması)

### 6.1 Eski Menüden Tek-Tıkla Kit Üretimi Kaldırılır
- `SawhorseBench` menüsünden `DoorKit`, `WindowKit`, `StairKit`, `InteriorFurnitureKit` üretmek **kaldırılır**.
- `[B]` 5. sekmesindeki tek-tıkla `WaterwheelAssembly`, `ConcreteMixingTrough`, `LogAndSteelCart`, `SiteTarpaulinShed` gibi dev istasyon/araç üretimleri **kaldırılır**.
- `[B]` kitabı artık **yalnızca şablon/plan rehberi ve bilgi ansiklopedisidir** (üretim düğmesi değildir!).

### 6.2 3 Fiziksel Üretim Yolu
1. **Marangozluk Montaj Tezgâhı (`CarpentryAssemblyBench`):**
   - Kalın Kayın/Meşe tabla (`2.20 m × 1.10 m`, büyük kapılar için `3.20 m` genişletme kızağı takılabilir).
   - **Adım Adım Akış (ör. Ahşap Sandık, Masa, Pencere Kasası, Boş Palet, Kapı Kanadı):**
     1. `[Shift+E]` ile tezgâh üzerinde **hafif hayalet şablon** seç (veya **Serbest Mod** — şablonsuz kendi boyutunu diz!).
     2. Kucakta/paletten getirdiğin gerçek kesitli tahtaları (`3×15`, `5×20` vb.) `[E]`/`[RMB]` ile tabla üstüne diz.
     3. Eline **`ToolStoneHammer`** alıp çivi/kavela noktalarına vur — **basılı tut-çak kolaylığı:** tek tek tıklamak yerine `[LMB]` basılı tutunca sıradaki bağlantı noktasına otomatik kilitlenip ritmik (`~0.35 sn/çivi`) çakar!
     4. Gerekliyse **menteşe / sürgü (`IronHardware`)** tak.
     5. Montaj tamamlanınca ürün tezgâhta tek bir **gerçek fiziksel nesne** olarak kilitlenir → iki elle kaldır (`PhysicalCarryState`) ve götürüp yerine koy!
2. **Demirci / Kaynak Tezgâhı (`BlacksmithWeldingBench`):**
   - Isıtılmış demir/çelik levha, profil ve çubukları **maşayla** tabla/örs üstüne diz → **perçin / sıcak kaynak / çekiçleme** (basılı tut-döv hızlandırması) → metal kapı kanadı, demir parmaklık, çelik menteşe, araba tekerlek çemberi, çelik kafes, vinç kasnağı.
   - Ağır metal mamul (`80–220 kg`) tezgâhtan vinç, araba veya 2-kişilik `HaulerCarryHook` ile indirilir.
3. **Yerinde Fiziksel Şablon Montajı (`On-Site Blueprint Assembly`):**
   - Tezgâha sığmayan her şey (su çarkı, beton teknesi, branda sundurma, el arabası, tomruk arabası, hızar, kale kapısı, şömine) **kurulacağı gerçek noktada** şeffaf hayalet şablonla başlar; oyuncu malzemeleri fiziksel ekleyip çakarak/bağlayarak tamamlar.

### 6.3 Uç Senaryolar ve Kesin Cevaplar (İP-6)
| # | Soru / Uç Senaryo | Kesin Sistem Davranışı |
| :---: | :--- | :--- |
| U6-1 | Tezgâhta yarım montaj varken (`%60`) başka bir iş yapmaya gidersem veya oyunu kapatırsam? | Parçalar ve çakılmış çiviler tabla üstünde **kalıcı** olarak durur (`Save/Load v5` ile kaydedilir). |
| U6-2 | Yarım montajı olan tezgâhı kırmaya/sökmeye çalışırsam? | Önce üstündeki parçalar düşer/kurtarılır; asla eşya silinmez. |
| U6-3 | Şablonda `4×` Meşe tahta yazıyorken ben `2×` Meşe + `2×` Çam koyarsam? | **İzin verilir!** Serbest montaj ruhuna göre çıkan ürün gerçek karışık malzemeden olur (hem görsel rengi hem kütlesi/dayanımı parçaların toplamıdır!). |
| U6-4 | `1.1 m` tezgâhta `3.0 m` dev kale kapısı yapmaya çalışırsam? | Tezgâh kenar taşma uyarısı verir (*"Tabla çok küçük — Yerinde Şablon Montajı veya Uzatma Kızağı kullanın"*); büyük kapılar yerde şablonla kurulur. |
| U6-5 | Çok oyunculuda iki oyuncu aynı tezgâhta aynı anda çalışabilir mi? | **Evet!** Ortak montaj desteklenir; sunucu otoriter kilit sayesinde aynı çivi slotuna çifte tüketim olmaz (`CAS` mantığı). |
| U6-6 | Çivim yokken ahşap kavela (`WoodenDowelPeg`, Dişbudak/Meşe) ile kapı/palet yapabilir miyim? | **Evet.** İlkel/sıfır-demir çağda ahşap kavela geçerlidir (`%75` demir çivi kesme dayanımı); sadece ağır demir kapıda demir perçin/kaynak zorunludur. |
| U6-7 | Yanlışlıkla bir tahtayı ters/yamuk çaktım, hepsi çöpe mi gider? | Hayır; `[K]` (sökme / levyeli çekiç) ile yalnızca o tahtayı söküp alabilirsin (bükülen demir çivi `BentIronNail` olarak çıkar, örste düzeltilebilir). |
| U6-8 | Bitmiş `160 kg` demir kapı tezgâhın üstünde kaldı, tek başıma kaldıramıyorum? | Önüne `LogAndSteelCart` veya `GinPoleHoist` getirip doğrudan tezgâhtan arabaya/vince aktarabilirsin, ya da `0.15×` hızda sürükleyebilirsin. |

---

## 7. İP-7 — Özgür Boyut/Şekil/Malzeme Bileşik Kapı ve Menteşe Yük Fiziği

### 7.1 Çatı Mantığında Bileşik Kapı Kanadı (`CompositeDoorLeaf`)
- Eski sabit 3-kutu (`WoodPlank + 2 kuşak`) ve anlık `-90°` ışınlanan `HingedDoor` tamamen kaldırılır.
- **Herhangi bir birleştirilmiş parça grubu (`CompositeAssembly`)** — dikey kalaslar + Z-kuşak, yatay kütük dilimleri, kaynaklı çelik levhalar, ortası cam/parmaklıklı karma kapı, kemer üstlü kapı, küçük kiler kapağı veya `4 m` kale kapısı — tek bir **rijit bileşik gövde** olur (ortak mesh, toplam kütle $M = \sum m_i$, kütle merkezi $\vec{r}_{\text{cm}}$, atalet momenti $I_y = \sum (I_{i} + m_i d_i^2)$).
- **Görünüm = Gerçek Yapım:** Hangi tahtayı hangi ağaç türünden, hangi kesit ve renkte dizip çaktıysan (veya hangi metali kaynattıysan) kapı **tam olarak öyle görünür**.

### 7.2 Evrensel Menteşe Kuralı: "Menteşe Takılan Her Şey Kapı Olur"
1. Oyuncu eline **Menteşe (`IronHinge` / `HeavyForgedHinge`)** alır (`[A]` sınıfı küçük hırdavat).
2. Bir kenara **`[RMB]`** ile menteşe pimin ilk yaprağını sabitler (taşıyıcı: direk, söve, duvar, çelik kolon veya ince çıta!).
3. Bileşik kanadı (`CompositeAssembly` veya tekil kapak) getirip menteşe eksenine **`[RMB]`** ile oturtur — menteşe **dönme eksenini (`HingeAxis`)** ve açılma yönünü (`[R]` içe / dışa) kilitler.
4. **Menteşe Türü & Sayısı Kuralı (`0-Metal` Başlangıç Dahil!):**
   - **`LeatherStrapHinge` (Ham Deri / İp Menteşe — 0 Demir!):** Erken oyunda ilk gece kapı yapabilmek için ham deri şerit + kavela ile hafif ahşap kapı/kepenk (`M ≤ 30 kg`) asılabilir; nemde/saldırıda çabuk yıpranır.
   - **`IronHinge` / `HeavyForgedHinge`:** `M ≤ 35 kg` için `1–2` demir menteşe yeter; `35–100 kg` için `2` demir menteşe önerilir; `> 100 kg` için `2–3` ağır dövme menteşe (`HeavyForgedHinge`) gerekir (eksik menteşe takılırsa uyarı verir, zamanla/darbeyle menteşe yamulup kopabilir).

### 7.3 Menteşe Torku ve Taşıyıcı Kırılma Fiziği (Sarı Uyarı → Kırılma!)
Taşıyıcı elemanın menteşe eksenindeki **eğilme + vida/zıvana çekme momenti** her montaj ve açılışta gerçek fizikle hesaplanır:
$$\tau_{\text{kapı}} = M_{\text{kapı}} \cdot g \cdot L_{\text{cm}} \cdot k_{\text{dinamik}}$$
*(Statik asılıyken $k_{\text{dinamik}} = 1.0$; hızlı çarpma/rüzgâr çarpmasında $k_{\text{dinamik}} = 1.35..2.20$.)*

| Taşıyıcı Eleman Örneği | Yaklaşık $\tau_{\max}$ (Güvenli Moment) | Örnek Davranış (`L_cm = 0.55 m`) |
| :--- | :---: | :--- |
| İnce `3×10` Söğüt/Kavak çıta | `~95 N·m` | `15 kg` hafif kapak taşır; `25 kg+` kapıda sarı uyarı → kırılır! |
| `10×10` Çam dikme | `~420 N·m` | `45 kg` ahşap kapı taşır; `120 kg` demir kapıda **sarı uyarı → kırılır!** |
| `20×20` Meşe ana sütun | `~2.400 N·m` | Ağır meşe kapıyı (`110 kg`) rahat taşır; dev zırhlı kale kapısında sınırda |
| Tuğla / Kesme Taş söve | `~3.200 N·m` | Demir ve kalın meşe kapılar için ideal |
| Betonarme Kolon (`C25`) | `~8.500 N·m` | Dev kale ve hangar kapıları |
| Çelik H-Kiriş (`I/H`) | `~14.000 N·m` | Maksimum zırhlı kuşatma kapıları |

**Renk Geri Bildirimi (Özgürlük Korunur!):**
- **Yeşil ($\tau < 0.70 \cdot \tau_{\max}$):** Güvenle taşır.
- **Sarı Uyarı ($\tau \ge 0.70 \cdot \tau_{\max}$):** *"Uyarı: Kapı çok ağır (140 kg / 755 N·m). Bu ince ahşap çıta (95 N·m) yükü taşıyamaz — kırılabilir!"* — **OYUNCUYU ENGELLEMEZ**, takmasına izin verir.
- **Kırılma ($\tau > \tau_{\max}$):** Kapı takıldığı anda (veya `%70–100` bandındaysa ilk sert açıp kapamada) ince taşıyıcı çıta çatırdar, **kırılır (`PieceBreak`)** ve ağır kapı ekseninden kurtulup **gerçek fizikle devrilerek yere düşer!** (Kırılgan cam varsa kırılır.)

### 7.4 Gerçekçi Yumuşak Açılma / Kapanma Fiziği
- **`0° ↔ -90°` anlık ışınlanma tamamen kalkar.**
- Tek eksenli açısal dinamik integratörü (`Fixed` alt adım, 0-GC):
  $$I_y \cdot \ddot{\theta} = \tau_{\text{itme}} - c_{\text{sürtünme}} \cdot \dot{\theta} - \tau_{\text{statik}} \cdot \operatorname{sgn}(\dot{\theta}) + \tau_{\text{rüzgâr}}(\theta)$$
- **Hissiyat:** `18 kg` çam oda kapısı hızlı ve çevik açılır (~`0.6 sn`); `180 kg` demir kale kapısı ağır ağır, tok bir gıcırtı ve yüksek enerji/itme gerektiren ~`2.2–3.0 sn` salınımla açılır.
- **OBB Süpürme Çarpışma Kontrolü:** Açılırken arkasında sandık, kütük, el arabası veya oyuncu varsa kapı içinden **geçmez**, çarpıp durur (hızlı itilirse hafif nesneyi iter, oyuncuya hafif çarpma itkisi verir).
- **Rüzgâr & Sürgü:** Sürgü (`Shift+E`) çekili değilse fırtınalı rüzgâr hafif ahşap kapıyı aralar veya çarpar; ağır demir kapıyı etkileyemez.

### 7.5 Uç Senaryolar ve Kesin Cevaplar (İP-7)
| # | Soru / Uç Senaryo | Kesin Sistem Davranışı |
| :---: | :--- | :--- |
| U7-1 | Kapının menteşeli olduğu direği baltayla kesersem kapıya ne olur? | Menteşe bağı anında kopar (`BondBreak`); kapı **tek parça bileşik gövde** olarak yere devrilir (cam penceresi varsa parçalanabilir!). |
| U7-2 | İnce `3×10` Söğüt çıtaya `140 kg` demir kapı takarsam? | Takmadan önce hayalet **sarı** yanar ve net tork uyarısı verir. Takınca `0.15–0.40 sn` çıtırtı sonrası çıta kırılır ve `140 kg` kapı devrilir. |
| U7-3 | Tek bir kapıya `1` yerine `3` menteşe takarsam ne değişir? | Kesme yükü 3 menteşeye dağılır (`τ_menteşe` düşer); ancak taşıyıcı direğin kendi eğilme kapasitesi ($\tau_{\max}$) değişmez — yani **ince çıtaya 10 menteşe de taksan çıta yine kırılır!** |
| U7-4 | Üstte tek menteşe, altta başka duvar (çift kanat / çift kapı)? | Her kanat kendi menteşe eksenine bağlanır; ortada buluştuklarında sürgüyle kilitlenebilirler ve birbirine çarpmadan zıt yöne açılırlar. |
| U7-5 | Üstte `Z` kuşaksız sadece yan yana çivilenmiş dikey tahtalardan kapı yaparsam? | Zamanla ve ağır salınımda kendi ağırlığından **sarkma (sag)** oluşur; alt köşe yere sürtüp kapının kapanmasını zorlaştırır! Çapraz Z-kuşak koymak sarktırmaz. |
| U7-6 | İki farklı malzemeden karışık kapı (altı çelik, üstü cam, çerçevesi meşe) yaparsam? | Toplam kütle, kütle merkezi (`L_cm`) ve atalet momenti parça parça toplanır; cam kısım kırılırsa kapının sadece o kısmı boşluk olur, kapı çalışmaya devam eder! |
| U7-7 | Kapıyı açarken arkasında el arabası varsa? | OBB süpürme çarpışması kapıyı arabaya değdiği açıda (ör. `34°`) durdurur; içinden geçmez. |
| U7-8 | Kapıyı söküp başka eve takabilir miyim? | **Evet!** `[K]` ile menteşe pimlerini sökünce kanat bütünlüğünü korur; ağırlığına göre iki elle / arabayla / 2 kişiyle taşıyıp başka söveye takabilirsin. |
| U7-9 | Çok ağır bir kale kapısı için tek oyuncu itme yetmezse? | Çok düşük açısal hızla açılır (daha çok stamina/süre), ya da **dişli/çıkrık kolu** bağlanarak mekanik avantajla kolay açılır. |
| U7-10 | Çarpma/kuşatmada düşman baltayla vurursa? | Hasar **doğrudan vurulan alt parçaya ve menteşe bağına** işler; tahta kapı parçalanırken kalın demir kapı baltaya direnir. |
| U7-11 | Kapıyı taktım ama duvarda kapı boşluğu bırakmadım; kapı açılırken duvara çarparsa? | OBB süpürme çarpışması kapıyı duvara değdiği açıda (`0°–5°`) durdurur; yerleştirme sırasında *"Açılma yayında engel var!"* sarı uyarısı çıkar. |
| U7-12 | `0.40 m` küçük bir kiler/köpek kapağı yapıp menteşe takarsam çalışır mı? | **Evet!** `HingeMount` boyuttan bağımsızdır: `0.40 m` hafif kapak da, `4.5 m` ağır kale kapısı da aynı bileşik kütle/tork/salınım kuralıyla çalışır. |

---

## 8. Ölçülebilir Kabul Kriterleri (`AK-U01 .. AK-U42`)

| Grup | ID | Kabul Kriteri |
| :--- | :--- | :--- |
| **Ağaç & Çap (İP-1)** | `AK-U01..U06` | `13+1` tür tek katalogda; yaş/çap dağılımı Huş `12–28 cm`, Meşe `22–76 cm`, Demir Ağacı `34–85 cm`; ağaç → düşen kütük → omuz/araba → duvar **≤ 1 mm** çap sapması; `0.36..0.62` clamp yok; kalın–ince–kalın oturma teğet; ince Söğüt ağır yükte ezilip kırılırken kalın Meşe taşır. |
| **Kereste & Kesit (İP-2)** | `AK-U07..U12` | Kütük kırarak `0` tahta düşer; `SplitFirewood -> Plank` yasak; boy kuralı $L_{\text{kesim}} \le L_{\text{kütük}}$ ve köşegen $\sqrt{w^2+t^2} \le 0.90 D$ ihlal edilemez; kerf `12/5/3 mm` paketleme hesabı 3 sayısal örnekle birebir; fire `>=0.50 m` fiziksel tahta; `I = bh³/12` yön duyarlılığı çalışır. |
| **Tuğla / Malzeme (İP-3)** | `AK-U13..U18` | `BrickMold1/4` kumlama-basma-sıyırma-çıkarma çalışır ve kalıp fırına girmez; `%22 -> %5` kurutma, yağmurda `%35` üstünde erime, `%10+` fırında buhar patlaması; sıcak fırın `> 80°C` el yanığı; kavisli kiremit kalıbı & kerpiç fırınlanmadan biter; kesme taş ocak kaması + 4 yüz yontma; camda potas şart. |
| **Palet & Mala (İP-4)** | `AK-U19..U24` | `[F2]` kırmızı tuğla & gri taş paletleri etiketle ayrık; Mala tek-tık=sıva/boya, sürükle=2B örme (malzeme geri düşüşü yok); boş palet elde taşınır, dolu palet `[P]` ile ışınlanmaz; el/Hod/arabadan `[E]` ile 64'lük çapraz istif dolar; `[F4]` tek tıkla 64/64; kırılan paletten 0 eşya silinir. |
| **Taşıma & El Kilidi (İP-5)** | `AK-U25..U30` | `FiredBrick`, `AdobeBrick`, `RoofTile`, `RoughStoneChunk`, `LimestoneChunk`, `TimberPlank` Survival'da çantaya/hotbara giremez (`0` sızıntı); merkezi `PhysicalCarryState` hotbar/alet/silah/tırmanma kilitler; `[G]` anında bırakır; boş kova çantada, dolu kova elde maks 2; tüm B sınıfında Site-Link çalışır; `Save/Load v5` elde taşınan yükü korur. |
| **Fiziksel Tezgâh (İP-6)** | `AK-U31..U35` | `SawhorseBench` ve `[B]` 5. sekmede sihirli cep kiti/istasyon butonu yok; Marangozluk + Demirci/Kaynak + Yerinde Şablon montajları çalışır; basılı tut-çak aktif; yarım montaj `Save/Load v5` kalıcı; çok oyunculuda aynı çivi slotuna çifte tüketim `0`. |
| **Bileşik Kapı (İP-7)** | `AK-U36..U42` | Sabit 3-kutu ve `-90°` ışınlanma kaldırıldı; `CompositeDoorLeaf` gerçek parça mesh/kütle/atalet taşır; menteşe torku $\tau = MgL_{\text{cm}}$ sarı uyarı verir ama engellemez, $\tau > \tau_{\max}$ ince çıtayı kırıp kapıyı devirir; yumuşak açısal fizik + OBB çarpışma + rüzgâr/sürgü + kesilen direk devrilmesi çalışır. |
