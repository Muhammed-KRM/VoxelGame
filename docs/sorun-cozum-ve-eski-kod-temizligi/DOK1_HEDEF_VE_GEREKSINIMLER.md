# DOK1 — Hedef ve Gereksinimler: 25 Maddelik PlayTest Sorun Çözümü, Fiziksel Şantiye Gerçekçiliği ve Eski Çöp Kod Temizliği

**DOK1: Hedef ve Gereksinimler** | [DOK2: Mevcut Kod Debug ve Akış Raporu](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | [DOK3: Endüstri ve Literatür Araştırması](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | [DOK4: Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

> **Bağlı Denetim ve Mimari Karar Kaynakları:**
> - [Birleşik Sorunlar, Eski Çöp Kodlar ve Kök Neden Denetim Dokümanı (2026-12-29)](../SORUNLAR_VE_ESKI_KOD_DENETIMI_2026_12_29.md)
> - [Stratocraft Mimari Karar Günlüğü (`DEC-01..DEC-05`)](../../DECISIONS.md)

---

## 1. Amaç, Kapsam ve Temel Tasarım İlkeleri (`Biz Ne Yapmak İstiyoruz?`)

Canlı PlayTest oturumlarında ve `2026-12-29` tarihli kod/ekran görüntüsü denetiminde tespit edilen **25 sorunun (`#1..#25`)** ortak kök nedeni; yeni gerçekçi şantiye mekaniklerinin yazılmış olmasına rağmen **eski mesafe/koni tahmincilerinin (`FindNearest*`, `dot >= 0.82..0.88`)**, **eski envanter/hotbar baypaslarının (`!IsCreativeMode`)** ve **eski katı blok önizleme hayaletlerinin (`TimberBuildPreviewKind.FreshConcreteBucket`)** silinmeden kod tabanında bırakılmasıdır.

Bu geliştirme paketinin hedefi, yamalı geri düşüşler eklemek değil; **eski çakışan çöp kod yollarını tamamen temizleyerek** aşağıdaki **9 kullanıcı-yüzü tasarım hedefini** sıfır belirsizlikle hayata geçirmektir:

1. **Sıkı Merkezi Artı-İşareti (`+`) 3B Raycast Hakemi (`Sıfır Koni / Sıfır Yakınlık Tetiklemesi`):**
   - Ekrandaki merkezi `+` nişangâhı bir nesnenin 3B fiziksel hacmine (`Collider` veya sıkı `3D OBB`) **doğrudan değmiyorsa**, oyuncu nesnenin `0.5 m` yanında dursa bile ne HUD ipucu çıkacak ne de `[E]`, `[K]` veya `[RMB]` herhangi bir nesneyi tetikleyecektir.
   - Tüm dünya etkileşimleri tek bir deterministik `SingleCrosshairRaycaster` sonucunu paylaşacak; HUD'da adı yazan nesne ile tuşa basıldığında çalışan nesne **her karede `%100` aynı** olacaktır.
2. **Ağır ve Hacimli Şantiye Malzemelerinde Evrensel Fiziksel-Tek Taşıma (`[F4]` Yaratıcı Mod Dahil):**
   - Pişmiş tuğla (`FiredBrick`), kerpiç (`AdobeBrick`), yaş tuğla (`GreenBrick`), çatı kiremidi (`RoofTile`), kesme taş (`AshlarBlock`), kütük/kalas, kapı, çelik profil ve **tüm dolu harç/beton kovaları** (`FreshConcreteBucket`, `GrobetonLevelingBucket`, `RomanPozzolanaConcreteBucket`, `HydraulicResonanceConcreteBucket`, `MortarBucket`) **hiçbir oyun modunda** cebe, çantaya veya hotbar slotuna (`x4`, `x64` stack olarak) giremez.
   - `[F4]` Yaratıcı Mod kataloğundan bu malzemelerden biri seçildiğinde veya yerden `[E]` ile alındığında hotbar'a düşmez; **doğrudan oyuncunun ellerine (fiziksel taşıma olarak)** doğar.
3. **Görüşü Kapatmayan `1-El` Kova vs `2-El` İstif/Kütük Taşıma Kadrajı ve Gerçek 3B Dünya Görselleri:**
   - **Dolu kovalar tek elle (`1-El`, sağ alt kadraj)** sapından sarkarak dik taşınır; **tuğla/kerpiç/taş istifleri ve kütük/kalaslar iki elle (`2-El`, alt-orta bel/göğüs altı kadraj)** taşınır.
   - Hiçbir taşınan yük ekranın ortasındaki merkezi `+` nişangâhını veya ön görüş koridorunu kapatamaz; yere bırakılan kerpiç/tuğla/kova asla `0.46 m` gri/beyaz taş küp fallback'ine düşmez, kendi gerçek ölçü ve malzeme rengindeki 3B modeliyle görünür.
4. **Otantik U4 Tuğla ve Seramik Üretim Döngüsü (`Kil + Kum -> Kalıp -> Kurutma Rafı -> Çamur Sıvalı Sahra Fırını`):**
   - **Kalıp (`BrickMold`):** İçinde `Boş -> Kum Serpildi -> Kil Basıldı -> Fazlası Sıyrıldı` aşamaları 3B katman olarak görünür; kalıptan çıkan `4×` yaş tuğla (`%22` nem) doğrudan oyuncunun iki eline verilir. `[K]` tuşu kalıbı tahtaya kırmaz; **kalıbın kendisini** oyuncunun eline/envanterine geri verir.
   - **Kurutma Rafı (`BrickDryingRack`):** Raflara dizilen gerçek 3B tuğlalar nem `%22 -> %5` aralığında indikçe **koyu ıslak çamur kahvesinden açık kuru toprak/krem rengine** gözle görülür biçimde açılır; açık havada yağmur altında kalan yaş tuğlalar eriyip kile dönüşür.
   - **Sahra Fırını (`ClampKiln`):** Boş veya kısmen dolu fırına eldeki kuru tuğlalar (`<= %8` nem, hedef `%5`) `[E]` ile parti parti dizilir, odun/kömür yakıtı beslenir, fırın dış yüzeyi **çamurla sıvanır (`Mud Sealing`)** ve açık kemerli ateş ağzından ateşlenerek `950°C`'de pişirilir. Kurutulmamış ıslak tuğla (`> %8` nem) fırına konursa açık uyarı verilir; ateşlenirse **buhar basıncı patlaması (`Steam Spalling`)** ile tuğlalar çatlayıp fire verir.
5. **Eski Katı Küp Hayaletinin Silinmesi ve Gerçek Akışkan Sıvı Beton Dökümü:**
   - `Stage1TimberPlacementPreviewController` içindeki eski yeşil katı küp `"Taze Beton Dökümü"` önizlemesi ve `[RMB]` yakalayıcısı **tamamen silinir**.
   - Tek elde tutulan dolu beton kovasıyla `[RMB]` basılı tutulduğunda/tıklandığında: (a) Kalıp/donatı içine dökülüyorsa `ViscousConcreteSlurrySystem` üzerinden kalıp içi sıvı seviyesi kademeli yükselir, `IronTampingRod` ile şişlenerek boşlukları alınır ve kürlenme süresi sonunda renk/doku değiştirerek katı betonarmeye dönüşür; (b) Kalıpsız açık zemine dökülüyorsa yerde **yayvan sıvı beton birikintisi (`Ground Spill Puddle`)** oluşturur.
6. **Sıfır Hayalet Kılıç/Katana Savurma İzi (`Blade Swing Trail`):**
   - Katana veya yakın dövüş silahı savrulup durduğunda, kınına sokulduğunda veya bıçak uç noktaları geçersizleştiğinde (`!AreBladePointsValid`), havadaki yeşil/renkli iz mesh'i anında sıfırlanır (`0` kalıcı üçgen).
7. **`[K]` Sökmede `%100` Gerçek Malzeme Sadakati:**
   - Sökülen her yapı elemanı kendi gerçek malzemesini döndürür (pişmiş tuğla duvar -> pişmiş tuğla, kerpiç -> kerpiç, kesme taş -> taş blok, betonarme -> beton molozu, çelik -> çelik profil, ahşap -> kereste/kütük; asla kütüğe dönüşmez).
8. **`[F4]` Yaratıcı Mod vs Survival Kural Netliği:**
   - `[F4]` Yaratıcı Mod yalnızca katalogdan malzeme/ekipman çağırmayı ücretsiz kılar; fiziksel taşıma kurallarını, etkileşim raycast kurallarını, şantiye istasyonlarının çalışma adımlarını veya sıvı beton fiziğini **baypas etmez** ve aktifken HUD'da belirgin mod rozeti gösterir.
9. **Betonarme ve Tüm 5 Yapı Ekolünde Canlı İnşa (`0 -> 10`) ve Statik Denge Kararlılığı:**
   - `[F2]` Betonarme canlı inşa akışı alttan-üste yapısal sırada (`Temel -> Donatı/Kalıp -> Sıvı Beton Dolumu & Kürlenme -> Kolon/Kiriş/Döşeme -> Duvar -> Çatı`) patlamasız çalışır; inşa sonunda `ReevaluateStaticEquilibrium` altında 5 ekolün tamamında kopan veya havada asılı kalan parça sayısı `0` olur.

> [!IMPORTANT]
> **Eski Kod Temizliği Yasası (`Silmeden Üstüne Yazma Yasağı`):**
> Yeni bir etkileşim, taşıma veya sıvı döküm kuralı devreye alınırken eski çakışan kod dalı (`FindNearest*`, `!IsCreativeMode` hotbar kaçağı, `TimberBuildPreviewKind.FreshConcreteBucket` yeşil katı küp hayaleti) yorum satırına alınarak veya bayrak arkasına gizlenerek bırakılamaz; doğrudan silinir veya tekil kanonik yola yönlendirilir.

---

## 2. 25 Sorunun (`#1..#25`) Tam İzlenebilirlik ve Hedef Çözüm Matrisi

Aşağıdaki tablo, denetim raporundaki **25 sorunun tamamını** ilgili iş paketine (`IP-1..IP-5`), mimari karara (`DEC-01..DEC-05`) ve kabul kriterine (`AK-01..AK-25`) birebir bağlar:

| Sorun # | Denetimdeki Sorun Tanımı | Mevcut Durum | İş Paketi | Mimari Karar | Hedeflenen Kesin Kullanıcı-Yüzü Davranış | Kabul Kriteri |
| :---: | :--- | :---: | :---: | :---: | :--- | :---: |
| **#1** | U4 kalıp/raf/fırın bakmadan (koniyle) tetikleme | ⚠️ Yarım | `IP-1` | `DEC-01` | `+` tam U4 nesnesinin 3B Collider/OBB yüzeyine değmeden HUD ipucu ve `[E]`/`[K]` çalışmaz. | `AK-01` |
| **#2** | Kapı ve iç mekân istasyonlarında bakmadan etkileşim | ⚠️ Yarım | `IP-1` | `DEC-01` | Koni (`dot >= 0.88`) ve kalan tüm `FindNearestFixture` çağrıları kalkar; sadece `+` ışını kapı/istasyona çarpınca çalışır. | `AK-02` |
| **#3** | Yerden eşya alma (`[E]`) çevreden yakalama | ⚠️ Yarım | `IP-1` | `DEC-01` | Silindir/koni yarıçapı kalkar; `+` ışını yalnızca yerdeki eşyanın sıkı çarpışma kutusuna değdiğinde `[E]` alır. | `AK-03` |
| **#4** | Mimari istasyonlarda (`ConcreteMixingTrough` vb.) `FindNearestStationIndex` | ❌ Bozuk | `IP-1` | `DEC-01` | Mesafe tabanlı istasyon seçimi tamamen kalkar; arkanı dönünce veya yanına bakınca istasyon HUD/`[E]` sıfırlanır. | `AK-04` |
| **#5** | Şantiye vinçleri / iskeleler / merdivenlerde koni seçimi | ⚠️ Yarım | `IP-1` | `DEC-01` | `FindAimedRig` konisi yerine tekil merkezi `+` 3B OBB/Collider ışın vuruşu kullanılır. | `AK-05` |
| **#6** | Paletler ve malzeme yığınlarında (`TryFindNearestSitePile`) mesafe seçimi | ❌ Bozuk | `IP-1` | `DEC-01` | Palet/yığın etkileşimi (`[E]` alma / `[RMB]` istifleme / `[K]`) yalnızca `+` paletin 3B hacmine değdiğinde çalışır. | `AK-06` |
| **#7** | `[K]` sökme geri düşüşlerinin bakmadan nesne sökmesi | ⚠️ Yarım | `IP-1` | `DEC-01` | `playerCam == null` ve `NearestIdleCart` dahil tüm bakışsız `[K]` yolları kapatılır; `+` boştayken `[K]` hiçbir şey sökmez. | `AK-07` |
| **#8** | `[K]` ile sökülen tuğla/taş/beton/çeliğin oduna dönüşmesi | ✅ Çözüldü (Korunacak) | `IP-5` | `DEC-04` | Sökülen parça gerçek `PieceKind` ve `MaterialId` karşılığını fiziksel olarak iade eder; regresyon testiyle kilitlenir. | `AK-08` |
| **#9** | Yere konan gevşek/tekil tuğlanın `[E]` ile geri alınması | ⚠️ Yarım | `IP-2` | `DEC-01`, `DEC-02` | Gevşek tuğla ortak `SingleCrosshairRaycaster` ile hedeflenir; Survival ve `[F4]`'te `[E]` ile doğrudan iki ele fiziksel alınır. | `AK-09` |
| **#10** | Tuğla, kiremit, taş ve dolu kovaların hotbar itemi olması | ❌ Bozuk | `IP-2` | `DEC-02` | Bu ağır/hacimli malzemeler hiçbir yoldan (üretim, `[F2]` kiti, `[F4]`, yerden alma) hotbar/çanta slotuna giremez. | `AK-10` |
| **#11** | Kalıp, Kurutma Rafı ve Sahra Fırını üretim/kullanım belirsizliği | ❌ Bozuk | `IP-3` | — | `[B]` Tarif Kitabı'nda görsel şemalı adım adım üretim/kurulum kartları ve istasyon üstü durum/sıradaki adım HUD'u bulunur. | `AK-11` |
| **#12** | Yerdeki kalıbın / rafın / fırının taşınıp sökülememesi | ⚠️ Yarım | `IP-3` | `DEC-01` | `BrickMold` `[K]` ile tahtaya kırılmaz, **kalıp olarak** geri alınır ve yeniden kurulur; boş raf taşınır, soğuk fırın sökülür. | `AK-12` |
| **#13** | Kalıp -> Kurutma Rafı -> Fırın görsel ve fiziksel akış kopukluğu | ❌ Bozuk | `IP-3` | — | Kalıp içi kum/kil katmanı, rafta ıslak->kuru renk geçişli 3B tuğlalar ve fırına `[E]` ile kuru tuğla yükleme tam çalışır. | `AK-13` |
| **#14** | `[F2]` Betonarme canlı inşa (`0->10`) patlaması / uçan parçalar | ✅ Çözüldü (Geliştirilecek) | `IP-5` | `DEC-03` | Alttan-üste yapısal sıra ve `StaticAnchored` korunur; kalıp sonrası görünür sıvı dolum + kürlenme ile `0` uçan parça doğrulanır. | `AK-14` |
| **#15** | Betonun katı blok gibi konması & sıvı betonun çalışmaması | ❌ Bozuk | `IP-4` | `DEC-03` | Tek el dolu kovadan `[RMB]` ile kalıba yükselen sıvı beton dökülür, şişlenir ve kürlenir; açık zeminde birikinti yayılır. | `AK-15` |
| **#16** | Betonarme/Çelik temel->kolon->kiriş bağ zayıflığı | ⚠️ Yarım | `IP-5` | — | 5 yapı ekolünün tamamında inşa bitimi `ReevaluateStaticEquilibrium` sonrası tüm taşıyıcı düğümler sağlam ve ankrajlı kalır. | `AK-16` |
| **#17** | `[F4]` Yaratıcı Mod vs Survival kural karışıklığı | ❌ Bozuk | `IP-2` | `DEC-02` | `[F4]` aktifken net HUD rozeti görünür; fiziksel taşıma, istasyon girdi sırası ve sıvı döküm kuralları Survival ile birebir aynıdır. | `AK-17` |
| **#18** | Crosshair HUD ipucu ile çalışan `[E]`/`[K]` hedefinin çakışması | ❌ Bozuk | `IP-1` | `DEC-01` | HUD prompt metni yalnızca `SingleCrosshairRaycaster.CurrentHit` nesnesinden üretilir; çift ipucu veya yanlış hedef imkânsızdır. | `AK-18` |
| **#19** | Katana sallayınca havada kalıcı yeşil çizgiler kalması | ❌ Yeni | `IP-1` | — | Savurma bitince / silah geçersizleşince `_trailMesh.Clear()` garanti edilir; havada asılı kalan yeşil iz üçgeni `== 0`. | `AK-19` |
| **#20** | Yere bırakılan kerpiç/tuğlanın düz beyaz/gri taş küp olması | ❌ Yeni | `IP-2` | `DEC-02` | `AdobeBrick`, `FiredBrick`, `GreenBrick`, `RoofTile`, `AshlarBlock` ve dolu kovalar gerçek ölçü/renkte 3B mesh ile yere doğar. | `AK-20` |
| **#21** | İki elde tutulan tuğlanın ekran ortasını kapatan dev gri blok olması | ❌ Yeni | `IP-2` | `DEC-02` | `2-El` tuğla istifi alt-orta kadrajda ayrı ayrı gerçek boyutlu tuğlalar olarak, `1-El` kova sağ altta görüşü kapatmadan durur. | `AK-21` |
| **#22** | `[F4]`'te kalıbın malzemesiz tuğla vermesi + tuğla/kovanın hotbar'a girmesi | ❌ Yeni | `IP-2`, `IP-3` | `DEC-02` | `[F4]`'te katalog seçimi doğrudan ele doğar (hotbar `0`); `BrickMold` `[F4]`'te de kum+kil fiziksel adımlarını atlamaz. | `AK-22` |
| **#23** | `ClampKiln`'e kuru tuğla yükleme, çamur sıvama ve ıslak tuğla patlaması | ❌ Yeni | `IP-3` | — | Boş fırına `[E]` ile kuru tuğla + yakıt + çamur sıva yüklenir; ıslak tuğla (`>%8` nem) uyarır ve ateşlenirse buharla patlar. | `AK-23` |
| **#24** | Eski `"Taze Beton Dökümü"` yeşil katı küp hayaletinin `[RMB]`'yi ezmesi | ❌ Yeni | `IP-4` | `DEC-03` | `TimberBuildPreviewKind.FreshConcreteBucket` katı küp hayaleti koddan tamamen silinir; `[RMB]` yalnızca sıvı beton döker. | `AK-24` |
| **#25** | Tüm altsistemler için tekil merkezi `SingleCrosshairRaycaster` eksikliği | ❌ Yeni | `IP-1` | `DEC-01` | Tüm etkileşim kontrolcüleri kendi koni/mesafe taramalarını bırakıp tek merkezi 3B Raycast hakemini sorgular. | `AK-25` |

---

## 3. Mimari Akış ve Durum Diyagramları

### 3.1. Tekil Merkezi Artı-İşareti (`+`) Hakemi (`SingleCrosshairRaycaster`)

```mermaid
flowchart LR
    Cam["Merkezi Kamera '+' Işını (Viewport 0.5, 0.5)"] --> Ray["SingleCrosshairRaycaster (3B Physics Collider + Sıkı 3B OBB Kesişimi)"]
    Ray --> Filter["Menzil Süzgeci (<= MaxReachM) & En Küçük Pozitif Mesafe (tMin)"]
    Filter -->|Vuruş Yok| Empty["CurrentHit = None (HUD İpucu Yok, [E]/[K]/[RMB] Dünya Nesnesi Tetiklemez)"]
    Filter -->|Tek Kazanan Hedef| Hit["CurrentHit (TargetKind, EntityId, HitPoint, HitNormal, DistanceM)"]
    Hit --> Hud["Tekil HUD Crosshair Prompt ('[E] ... / [K] ...')"]
    Hit --> ActE["[E] Yalnızca CurrentHit Üzerinde Çalışır"]
    Hit --> ActK["[K] Yalnızca CurrentHit Üzerinde Çalışır"]
    Hit --> ActRmb["[RMB] Yalnızca CurrentHit / Açık Zemin Noktası Üzerinde Çalışır"]
```

### 3.2. U4 Gerçekçi Tuğla Üretim Hattı ve Akışkan Sıvı Beton Yaşam Döngüsü

```mermaid
flowchart TD
    subgraph U4["U4 Toprak & Seramik Üretim Hattı"]
        M0["Boş BrickMold (Ahşap 4'lü Kalıp)"] -->|"[E] Kum Serp (Yapışma Önleyici)"| M1["Kumlanmış Kalıp (3B İnce Kum Katmanı)"]
        M1 -->|"[E] Islak Kil Bas"| M2["Kil Dolu Kalıp (3B Taşkın Kil Görseli)"]
        M2 -->|"[E] Fazla Kili Sıyır & Kalıptan Çıkar"| M3["2-Elde 4x Yaş Tuğla (%22 Nem, Koyu Kahve)"]
        M3 -->|"[E] BrickDryingRack Rafına Diz"| R1["Kurutma Rafı (4 Katlı 3B Dizilim)"]
        R1 -->|"Çatı Altında Kuruma (%22 -> %5 Nem)"| R2["Kuru Ham Tuğla (Açık Toprak/Krem Rengi)"]
        R1 -->|"Açıkta Yağmur Teması"| RMelt["Erime Hasarı -> Ham Kil Geri Dönüşümü"]
        R2 -->|"[E] Al (2-El) ve Boş ClampKiln'e Diz"| K1["Tuğla Yüklü Sahra Fırını (0..16+ Kapasite)"]
        M3 -.->|"HATA: Yaş Tuğlayı (>%8 Nem) Direkt Fırına Yükleme"| KWarn["HUD Kırmızı Uyarı: Buhar Patlaması Riski!"]
        K1 -->|"[E] Yakıt Ekle (Odun/Kömür) + Dışı Çamurla Sıva"| K2["Sıvalı & Yakıtlı Fırın (Ateş Ağzı Açık)"]
        K2 -->|"[E] Ateşle (950°C Pişirim + Kor Alev)"| K3["Soğuma (<80°C) -> Pişmiş Kırmızı Tuğla + Kül"]
        KWarn -.->|"Israrla Ateşlenirse (>100°C)"| KSpall["Buhar Patlaması (Steam Spalling): Çatlak Fire / Moloz!"]
    end

    subgraph Concrete["Akışkan Sıvı Beton Yaşam Döngüsü (DEC-03)"]
        C0["ConcreteMixingTrough (Çimento + Kum + Çakıl + Su)"] -->|"[E] Boş Kovayla Doldur"| C1["1-Elde FreshConcreteBucket (Sağ Alt Kadraj, Katı Hayalet YOK)"]
        C1 -->|"[RMB] Kalıp + Donatı İçine Dök"| C2["ViscousConcreteSlurrySystem: Kalıp İçinde Yükselen Sıvı Seviyesi"]
        C1 -->|"[RMB] Kalıpsız Açık Zemine Dök"| CPuddle["Yayvan Zemin Beton Birikintisi (Ground Spill Puddle)"]
        C2 -->|"IronTampingRod ile Şişleme / Sıkıştırma"| C3["Hava Boşluğu Alınmış Taze Beton"]
        C3 -->|"Kürlenme Süresi Tamamlanınca"| C4["Katılaşmış Taşıyıcı Betonarme Eleman (StaticAnchored)"]
    end
```

---

## 4. İş Paketleri (`IP-1..IP-5`) ve Teknik/Fonksiyonel Gereksinimler

### 4.1. `IP-1` (`İP-1`): Tekil Merkezi Artı-İşareti (`+`) 3B Raycast Hakemi & Sıfır Hayalet Kılıç İzi
**Kapsanan Sorunlar:** `#1, #2, #3, #4, #5, #6, #7, #18, #19, #25` · **Bağlı Karar:** `DEC-01`

1. **Merkezi `SingleCrosshairRaycaster` Servisi:**
   - Her karede aktif oyuncu kamerasının tam merkezinden (`ViewportPointToRay(0.5f, 0.5f)`) tek bir 3B ışın çıkarılır.
   - Bu ışın; (a) Unity `Physics.Raycast` çarpıştırıcılarını ve (b) collider'sız veri-odaklı şantiye varlıklarının (`U4` kalıp/raf/fırın/kızak, iç mekân kapı/mobilya/istasyon, mimari istasyonlar, şantiye vinç/iskele/merdivenleri, paletler/malzeme yığınları, yerdeki fiziksel eşyalar, gevşek kâgir tuğlalar ve `RigidTimberBridge` yapı elemanları) **gerçek 3B yönlü sınırlayıcı kutularını (`3D OBB`)** aynı ortak mesafe yarışında (`tMin >= 0`, `tMin <= MaxInteractDistanceM`) değerlendirir.
   - Önünde katı arazi voksel yüzeyi veya duvar varsa, duvarın arkasında kalan hiçbir nesne (`losBlocked == true`) seçilemez.
2. **Sıfır Koni ve Sıfır Yakınlık Geri Düşüşü:**
   - `Stage1TimberSiteRigController`, `Stage1TimberInteriorController`, `Stage1MatterCrystalAndMiningController` ve `Stage1InteractivePlayController` içindeki tüm `dot >= 0.82..0.88` koni seçicileri ve etkileşim amaçlı `FindNearestStationIndex`, `FindNearestFixture`, `TryFindNearestSitePile`, `TryDismantleNearestIdleCart` çağrıları **kaldırılır**.
   - `+` nişangâhı nesnenin 3B sınır yüzeyinin `1 cm` dışına çıktığı anda `CurrentHit` düşer, HUD ipucu kapanır ve `[E]`/`[K]` basılsa dahi hiçbir eylem gerçekleşmez.
3. **Tek Kaynaktan Beslenen HUD Etkileşim İpucu (`#18`):**
   - Ekrandaki merkezi etkileşim etiketi yalnızca `SingleCrosshairRaycaster.CurrentHit` kaydından üretilir. Birden fazla kontrolcünün aynı anda farklı nesneler için üst üste ipucu çizmesi yapısal olarak engellenir.
4. **Kılıç / Katana Savurma İzi Temizliği (`#19`):**
   - `Stage1CombatFeedbackAndArenaBridge.UpdateBladeSwingTrailMesh` içinde `combatBridge == null || !combatBridge.AreBladePointsValid` dalına girildiğinde erken `return` yapmadan **önce** `_trailPointCount = 0` ve `_trailMesh.Clear()` zorunlu çalıştırılır.
   - Ayrıca her iz örneğine maksimum yaşam süresi (`<= 0.22 sn`) uygulanır; savurma durduktan sonra havada tek bir yeşil/renkli iz üçgeni dahi kalamaz.

---

### 4.2. `IP-2` (`İP-2`): Evrensel Fiziksel-Tek Taşıma, `1-El` vs `2-El` Kadrajı, `[F4]` Disiplini ve Gerçek 3B Görseller
**Kapsanan Sorunlar:** `#9, #10, #17, #20, #21, #22` · **Bağlı Karar:** `DEC-02`

1. **Hotbar / Çanta Yasağı (Survival + `[F4]` Yaratıcı + `[F2]` Kitleri):**
   - `FiredBrick`, `AdobeBrick`, `GreenBrick`, `RoofTile`, `AshlarBlock`, kütük/kalas, kapı, çelik kiriş ve dolu kovalar (`FreshConcreteBucket`, `GrobetonLevelingBucket`, `RomanPozzolanaConcreteBucket`, `HydraulicResonanceConcreteBucket`, `MortarBucket`) için `isPhysicalCarryOnly` kuralı **moddan bağımsız mutlak yasa** haline getirilir (`!holsterCtrl.IsCreativeMode` istisnası silinir).
   - `[F4]` Yaratıcı Mod kataloğundan bu kalemlerden birine tıklandığında:
     - Oyuncunun elleri uygunsa nesne **doğrudan oyuncunun ellerine (fiziksel taşıma durumuna)** doğar; hotbar slotuna hiçbir şey yazılmaz.
     - Oyuncunun elleri zaten doluysa, mevcut yük ezilmez; oyuncunun önündeki sağlam zemine gerçek 3B fiziksel yığın/kova olarak doğar veya açık HUD uyarısı (`"Eller dolu — önce [G] ile eldeki yükü bırakın"`) verilir.
   - `[F2]` test senaryoları şantiye malzemelerini oyuncunun hotbar'ına stack olarak basmak yerine şantiye pedi kenarına **fiziksel palet, harç teknesi ve fiziksel kova** olarak yerleştirir.
2. **Görüşü Kapatmayan `1-El` Kova vs `2-El` İstif Taşıma Kadrajı (`#21`):**
   - **Merkezi Görüş Koruma Kuralı:** Kamera ekranının merkezi `%40 × %40` nişan penceresi (`Viewport X: 0.30..0.70`, `Y: 0.35..0.75`) taşınan hiçbir yük tarafından örtülemez.
   - **`1-El` Dolu Kova Taşıması:** Dolu beton/harç kovaları yalnızca **tek elle (sağ el, ekranın sağ-alt köşesi)** sapından sarkarak dik taşınır; kova üst yüzeyinde içindeki malzemenin rengi (gri taze beton, bej kireç harcı vb.) görünür. Sol el boş kalır.
   - **`2-El` Tuğla/Kerpiç/Taş/Kütük Taşıması:** Yaş tuğla, pişmiş tuğla, kerpiç, kiremit, kesme taş ve kütük/kalaslar **iki elle (ekranın alt-orta kuşağı, `Y < 0.30`)** taşınır. Tuğlalar tek bir dev gri prizma olarak değil; gerçek standart tuğla oranlarında (`~0.24 m × 0.115 m × 0.07 m`), aralarında ince derz/gölge ayrımı seçilen **ayrı ayrı 3B tuğla istifi (`1..4` adet)** olarak görünür.
3. **Yerdeki Fiziksel Eşyalarda Gerçek 3B Mesh ve Malzeme Rengi (`#9, #20`):**
   - `SpawnPhysicalWorldItem` içindeki `0.46 m` gri/beyaz `MaterialIdCatalog.Stone` küp fallback'i kerpiç, pişmiş tuğla, yaş tuğla, kiremit, kesme taş ve dolu kovalar için tamamen devre dışı bırakılır:
     - `GreenBrick` (Yaş Tuğla): Koyu ıslak çamur kahvesi, gerçek tuğla prizması.
     - `AdobeBrick` (Kuru Kerpiç / Kuru Ham Tuğla): Açık saman-toprak sarısı/krem kahve, gerçek kerpiç/tuğla prizması.
     - `FiredBrick` (Pişmiş Tuğla): Sıcak pişmiş terakota kırmızısı, gerçek tuğla prizması.
     - `RoofTile` (Çatı Kiremidi): Kavisli/profilli terakota kiremit istifi.
     - `FreshConcreteBucket` / Harç Kovaları: Saplı silindirik/konik şantiye kovası + iç sıvı yüzey diski.
   - Yere duvar/zemin dışına tekil konmuş gevşek kâgir parçalar (`LooseMasonryPiece`) `SingleCrosshairRaycaster` ile hedeflenip `[E]` basıldığında doğrudan oyuncunun iki eline fiziksel olarak geri alınır.

---

### 4.3. `IP-3` (`İP-3`): Otantik U4 Toprak & Seramik Üretim Hattı ve `[B]` Tarif Kitabı Rehberi
**Kapsanan Sorunlar:** `#11, #12, #13, #22, #23`

1. **`BrickMold` (4'lü Ahşap Tuğla Kalıbı) Görsel Aşamaları ve `[K]` ile Kalıp Taşıma:**
   - Kalıp zemindeyken içi 4 ayrı gözlü ahşap çerçeve olarak görünür ve her adımda 3B iç mesh durumu güncellenir:
     1. **Boş Kalıp:** Ahşap taban ve 4 bölme çıtası boş. HUD: `"[E] Yapışma Önleyici Kum Serp (1x Kum)"`.
     2. **Kumlanmış Kalıp:** Gözlerin tabanında ince sarı-bej kum tabakası görünür. HUD: `"[E] Islak Kil Bas (4x Kil)"`.
     3. **Kil Basılmış Kalıp:** Gözler taşkın koyu ıslak kille dolar. HUD: `"[E] Fazla Kili Sıyır ve 4x Yaş Tuğlayı İki Ele Al"`.
     4. **Kalıptan Çıkarma (Demold):** Oyuncunun elleri boşsa `4× GreenBrick` (`%22` başlangıç nemi) doğrudan iki ele verilir ve kalıp sağlam şekilde `Boş Kalıp` durumuna döner (6 metre uzağa ışınlama kesinlikle yoktur).
   - **`[F4]` Kuralı:** `[F4]` Yaratıcı Mod açıkken bile `BrickMold` bu 3 adımı atlayıp tek tuşla havadan tuğla üretmez; istasyon gerçek üretim adımlarını simüle eder.
   - **`[K]` ile Kalıbı Geri Alma (`#12`):** Boş `BrickMold`'a `+` ile bakıp `[K]` basıldığında `1× TimberPlank` kırıntısı düşmez; **kalıbın bizzat kendisi (`BrickMold`)** taşınabilir olarak oyuncuya geri verilir ve istenen yeni noktaya tekrar yerleştirilebilir. Kalıp içinde yarım kil varsa önce iç malzeme iade edilir, ardından kalıp alınır.
2. **`BrickDryingRack` (4 Katlı Ahşap Kurutma Rafı) 3B Renk Geçişi ve Hava Koruması:**
   - Eldeki yaş tuğlalar (`GreenBrick`) rafa bakıp `[E]` basıldıkça 4 raf katına gerçek 3B ayrık tuğlalar halinde sırayla dizilir (kapasiteye kadar, ör. `16..32` tuğla).
   - Her tuğla yuvasının nem değeri (`%22.0 -> %5.0`) zamana, çatı örtüsüne ve ortam nemine göre güncellenir; tuğlanın 3B vertex/malzeme rengi **`%22` koyu ıslak çamur kahvesinden (`RGB ~88, 60, 42`) `%5` açık kuru toprak/krem rengine (`RGB ~176, 146, 112`)** sürekli interpolasyonla açılır.
   - Crosshair HUD üzerinde `Dolu Yuva`, `Kuru (%<=8) Adet`, `Islak Adet`, `Ortalama Nem %` ve `Tahmini Kalan Süre / Çatı Koruması` net biçimde yazar.
   - Üstü açık (`çatısız`) rafta yağmur yağarsa yaş tuğlalar eriyerek ham kile dönüşür; çatı altındaki raf yağmurdan etkilenmez.
   - Boş kurutma rafı `[K]` ile sağlam olarak sökülüp taşınabilir; içinde tuğla varken `[K]` basılırsa önce raftaki tuğlaların `[E]` ile alınmasını ister (veya tuğlaları kırmadan fiziksel istif olarak korur).
3. **`ClampKiln` (Açık Ateş Ağızlı Sahra Tuğla Fırını) Tam Fiziksel Yükleme, Çamur Sıvama ve Islak Tuğla Patlaması (`#23`):**
   - Sahaya yeni kurulan `ClampKiln` **boş (`0 / 16` tuğla)** başlar (yalnızca açık kemerli ateş ağzı, ızgara tabanı ve açık bacası hazırdır). *(Not: `[F2]` hızlı test menüsünde hem "Boş Kurulumdan Tam Döngü" hem de "Ateşlemeye Hazır Dolu Fırın" alt adımı ayrı ayrı test edilebilir.)*
   - **Adım 1 — Tuğla Yükleme (`[E]`):** Oyuncu elinde taşıdığı kuru ham tuğlaları (`<= %8` nem, ideal `%5`) fırına bakıp `[E]` ile parti parti (`4'er` adet, toplam `16` adede kadar) fırın haznesine dizer; fırın içinde dizilen tuğla sıraları 3B olarak görünür.
   - **Islak Tuğla Riski (`Steam Spalling`):** Oyuncu elinde kurutulmamış yaş tuğla (`Nem > %8`, ör. kalıptan yeni çıkmış `%22` yaş tuğla) varken fırına `[E]` basarsa:
     - İlk basışta **kırmızı HUD uyarısı** çıkar: `"⚠️ UYARI: Tuğlalar ıslak (Nem %22 > %8)! Önce Kurutma Rafında kurutun. Tekrar [E] basarsanız ıslak yüklenecek ve pişirimde buhar patlamasıyla çatlayacaktır!"`
     - Oyuncu uyarıya rağmen ikinci kez `[E]` basarak ıslak tuğla yükler ve fırını ateşlerse, sıcaklık `> 120°C` buharlaşma eşiğine ulaştığında fırından boğuk patlama/çatlama sesi ve buhar dumanı çıkar; ıslak yüklenen tuğlaların **`%75`'i (`4` tuğladan `3`'ü)** buhar basıncıyla parçalanıp moloz/kırık tuğla firesine dönüşür!
   - **Adım 2 — Yakıt Besleme (`[E]`):** Fırın ateş ağzına yakacak odun/kömür yüklenir; kemerli ateş ağzı içinde 3B odun/kor yığını görünür.
   - **Adım 3 — Çamurla Sıvama (`Mud Sealing`, `[E]`):** Isıyı içeride tutmak için fırının dış tuğla kabuğu kil/çamur harcıyla sıvanır; fırın dış yüzeyinde belirgin çamur sıva dokusu/rengi oluşur (tepe baca deliği ve alt kemerli ateş ağzı hava çekişi için açık kalır).
   - **Adım 4 — Ateşleme ve `950°C` Pişirim (`[E]`):** Fırın ateşlenir; kemerli ateş ağzında canlı kor/alev parıltısı ve bacadan duman yükselir, sıcaklık `950°C`'ye çıkar. Fırın gövdesi `> 80°C` sıcakken çıplak elle dokunmak/sökmek oyuncuya ısı hasarı (`8 HP`) ve yanık uyarısı verir.
   - **Adım 5 — Soğuma ve Boşaltma (`[E]`):** Pişirim bitip fırın `< 80°C`'ye soğuduğunda çamur kabuk çatlar; `[E]` ile pişmiş kırmızı tuğlalar (`FiredBrick`) parti parti oyuncunun iki eline alınır ve ateş haznesinden `WoodAsh` (odun külü — pozzolana/harç katkısı) elde edilir.
4. **`[B]` Tarif Kitabı Rehber Kartları (`#11`):**
   - `[B]` Tarif Kitabı içinde **"Toprak, Tuğla ve Seramik Hattı (U4)"** başlığı altında `BrickMold`, `BrickDryingRack` ve `ClampKiln` için gereken malzemeler, nasıl üretilip yere kurulduğu ve `Kil -> Kalıp -> Raf (%5 Nem) -> Çamur Sıvalı Fırın (950°C) -> Pişmiş Tuğla` akış şeması Türkçe ve okunaklı kartlar halinde yer alır.

---

### 4.4. `IP-4` (`İP-4`): Eski Katı Küp Hayaletinin Silinmesi ve Gerçek Akışkan Sıvı Beton Dökümü
**Kapsanan Sorunlar:** `#15, #24` · **Bağlı Karar:** `DEC-03`, `DEC-05`

1. **Eski Yeşil Katı Küp Hayaletinin Tamamen Silinmesi (`#24`):**
   - `Stage1TimberPlacementPreviewController` içindeki `TimberBuildPreviewKind.FreshConcreteBucket` (ve türevi beton kovası önizleme dalları) ile `"Taze Beton Dökümü"` yeşil katı küp hayaleti ve onun `[RMB]` tıklama yakalayıcısı **koddan tamamen silinir**.
   - Oyuncu eline dolu beton kovası aldığında dünyada **hiçbir zaman** katı küp/blok inşa hayaleti çıkmaz; yalnızca hedef kalıp vurgusu veya zeminde sıvı döküm nişan halkası görünür.
2. **Kalıp İçine Akışkan Sıvı Beton Dökümü, Şişleme ve Kürlenme (`#15`):**
   - Tek elde tutulan dolu beton kovasıyla (`FreshConcreteBucket`, `GrobetonLevelingBucket`, `RomanPozzolanaConcreteBucket`, `HydraulicResonanceConcreteBucket`) `+` nişangâhı kurulu bir ahşap/çelik kalıp + donatı (`Formwork + Rebar`) hücresine bakarken `[RMB]` basıldığında:
     1. Kovadan kalıp içine gerçek 3B akışkan beton huzmesi (`PourStream`) akar ve kova doluluk oranı azalır (boşalan kova **Boş Kova** olarak elde kalır, kaybolmaz).
     2. Kalıp içindeki sıvı beton yüksekliği (`ViscousConcreteSlurrySystem` / kalıp dolum seviyesi `%0 -> %100`) kademeli olarak aşağıdan yukarıya yükselir; üst yüzey ıslak parlak koyu gri taze beton görünümündedir.
     3. Dökülen taze beton `IronTampingRod` (Demir Şişleme Çubuğu) ile şişlendiğinde hava kabarcıkları çıkar ve dayanım çarpanı tam kapasiteye (`100%` sıkışma) ulaşır (şişlenmeden bırakılan betonda gözenekli düşük dayanım kusuru oluşur).
     4. Kürlenme süresi tamamlandığında ıslak koyu gri sıvı beton mat açık gri **katı taşıyıcı betonarme elemana** dönüşür; kalıp tahtaları sökülebilir hale gelir.
3. **Kalıpsız Açık Zemine Döküm (`Ground Spill Puddle`):**
   - `+` nişangâhı kalıp olmayan açık bir arazi/zemin yüzeyine bakarken `[RMB]` ile beton dökülürse, katı küp koymak yerine yerçekimiyle çevreye yayılan **alçak profilli yayvan beton birikintisi (`Ground Spill Puddle`)** oluşur ve zamanla yerde sertleşmiş atık beton plağına dönüşür (`[K]` veya kazmayla kırılıp moloz olarak temizlenebilir).

> [!WARNING]
> **Dondurulmuş 6 Sıvı Dosyası Kısıtı (`DEC-05`):**
> `IP-4` kapsamındaki tüm sıvı beton dökümü ve zemin birikintisi işlemleri mevcut `ViscousConcreteSlurrySystem` ve şantiye kalıp katmanı üzerinden yürütülecektir; dondurulmuş 6 çekirdek voksel sıvı dosyasına (`FluidCell16.cs`, `FluidSimulationSystem.cs`, `FluidCellularAutomataJob.cs`, `ChunkFluidActivityMask.cs`, `FluidSurfaceSkirtMesher.cs`, `StratocraftFluidSurface.shader`) **kesinlikle dokunulmayacaktır (`0 diff`)**.

---

### 4.5. `IP-5` (`İP-5`): `[K]` Gerçek Malzeme Sadakati ve 5 Yapı Ekolünde Canlı İnşa & Statik Denge
**Kapsanan Sorunlar:** `#8, #14, #16` · **Bağlı Karar:** `DEC-04`

1. **`[K]` Sökmede `%100` Malzeme Sadakati (`#8`):**
   - `Stage1RigidTimberBridge` üzerindeki bir yapı parçası `SingleCrosshairRaycaster` üzerinden `[K]` ile söküldüğünde `_pieceMaterialIds` ve `PieceKind` kaydı korunarak birebir gerçek malzeme döner:
     - Pişmiş tuğla duvar (`FiredClayBrick`) -> Fiziksel `FiredBrick` (iki ele veya yere gerçek kırmızı tuğla).
     - Kerpiç duvar (`Adobe`) -> Fiziksel `AdobeBrick`.
     - Kesme taş duvar/kemer (`Ashlar`) -> Fiziksel `AshlarBlock`.
     - Kürlenmiş betonarme eleman -> Beton molozu (`ConcreteRubble`, sağlam kova betonuna veya oduna dönüşmez!).
     - Çelik `H-Beam` / sac döşeme -> Fiziksel çelik profil / levha.
     - Ahşap direk / kiriş / kalas -> İlgili ağaç türü ve kesitinde fiziksel kütük / kalas.
2. **`[F2]` Betonarme Canlı İnşa (`0 -> 10`) Sıvı Dolum Gösterimi ve 5 Ekol Statik Denge (`#14, #16`):**
   - `[F2]` canlı kademeli inşa (`0 -> 10`) çalıştırıldığında Betonarme yapıda önce temel + filiz demirleri + kalıp dikilir, ardından kolon/döşeme kalıplarının içine **görünür sıvı beton akışı ve seviye yükselmesi + kürlenme renk geçişi** uygulanır ve tüm elemanlar `StaticAnchored` olarak sarsıntısız oturur (`nonAnchored == 0`, uçan/devrilen parça `== 0`).
   - İnşa tamamlandığında `ReevaluateStaticEquilibrium` tüm 5 yapı ekolünde (`Ahşap Kütük`, `Kâgir Tuğla`, `Kesme Taş`, `Betonarme`, `Çelik İskelet`) çalıştırılır; temel -> kolon -> kiriş -> döşeme -> çatı yük aktarım zincirinde sıfır kopma doğrulanır.

---

## 5. Oyuncu Deneyimi (UX) Durum ve Kontrol Tabloları

### 5.1. Tuş Atamaları ve Bağlamsal Davranış Tablosu (`[E]`, `[RMB]`, `[K]`, `[G]`, `[F4]`, `[B]`)

| Tuş | Oyuncunun El Durumu | Merkezi `+` Nişangâhının Değdiği Hedef (`CurrentHit`) | Kesin Beklenen Oyun Davranışı | `+` Boşluğa / Menzil Dışına Bakarken |
| :---: | :--- | :--- | :--- | :--- |
| **`[E]`** | Eller Boş | Yerdeki ağır eşya / gevşek tuğla / palet | Tek tuğla/istif ise `2-Ele`, dolu kova ise `1-Ele` fiziksel alır (hotbar'a girmez). | **Hiçbir şey olmaz (`0` yakalama).** |
| **`[E]`** | Eller Boş / Malzemeli | `BrickMold` (Kalıp) | Sırasıyla: `Kum Serp` -> `Kil Bas` -> `Sıyır & 4x Yaş Tuğlayı 2-Ele Al`. | **Hiçbir şey olmaz.** |
| **`[E]`** | `2-El` Yaş Tuğla | `BrickDryingRack` (Kurutma Rafı) | Eldeki yaş tuğlaları rafa 3B olarak dizer (`%22` koyu kahve başlar). | **Hiçbir şey olmaz.** |
| **`[E]`** | Eller Boş | `BrickDryingRack` (Üzerinde Tuğla Var) | Öncelikle kurumuş (`<= %8` nem, açık renk) tuğlaları `2-Ele` alır. | **Hiçbir şey olmaz.** |
| **`[E]`** | `2-El` Kuru Tuğla (`<=%8`) | `ClampKiln` (Yükleme Aşaması) | Eldeki kuru tuğlaları fırın içine 3B sıra olarak yükler (`0 -> 16`). | **Hiçbir şey olmaz.** |
| **`[E]`** | `2-El` Yaş Tuğla (`>%8`) | `ClampKiln` (Yükleme Aşaması) | 1. basış: **Kırmızı Buhar Patlaması Uyarısı**. 2. basış: Islak yükler (ateşlenince `%75` patlama firesi). | **Hiçbir şey olmaz.** |
| **`[E]`** | Yakıt / Çamur / Çakmak | `ClampKiln` | Sırasıyla: `Yakıt Ekle` -> `Dışı Çamurla Sıva` -> `Ateşle (950°C)` -> Soğuyunca `Pişmiş Tuğla + Kül Al`. | **Hiçbir şey olmaz.** |
| **`[RMB]`** | `1-El` Dolu Beton Kovası | Kurulu Kalıp / Donatı (`Formwork`) | Kalıp içine sıvı beton akıtır, sıvı seviyesi yükselir (katı küp hayaleti **YOKTUR**). | Menzil içindeki açık zemine bakıyorsa yayvan birikinti döker; gökyüzüne bakıyorsa dökmez. |
| **`[RMB]`** | `1-El` Dolu Beton Kovası | Kalıpsız Açık Arazi / Zemin | Yere yayvan sıvı beton birikintisi (`Ground Spill Puddle`) döker; kova boşalır. | Gökyüzüne / menzil dışına bakıyorsa dökmez. |
| **`[RMB]`** | `2-El` Pişmiş Tuğla / Taş | Kâgir Duvar Hattı / Palet | Palete bakıyorsa palete istifler; harçlı duvar hattına bakıyorsa tekil tuğla örer. | Menzil dışında işlem yapmaz. |
| **`[K]`** | Eller Uygun | Boş `BrickMold` / Boş `BrickDryingRack` | Kalıbı tahtaya kırmaz; **kalıbın/rafın kendisini** sağlam olarak oyuncuya geri verir. | **Hiçbir şey sökmez (`0` fallback).** |
| **`[K]`** | Eller Uygun | Yapı Elemanı (`RigidTimberBridge`) | Yalnızca `+`'nın değdiği parçayı söker ve **gerçek malzemesini** (`Tuğla/Taş/Moloz/Çelik/Ahşap`) döndürür. | **Hiçbir şey sökmez (`0` fallback).** |
| **`[K]`** | Herhangi | Sıcak `ClampKiln` (`> 80°C`) | Sökmeyi reddeder, `8 HP` yanık hasarı ve `"Fırın çok sıcak (>80°C)!"` uyarısı verir. | **Hiçbir şey sökmez.** |
| **`[G]`** | `1-El` veya `2-El` Dolu | Herhangi | Eldeki fiziksel yükü oyuncunun hemen önündeki sağlam zemine **gerçek 3B mesh'iyle** bırakır, eller serbest kalır. | Önündeki sağlam zemine bırakır. |
| **`[F4]`** | Herhangi | — | Yaratıcı Modu açar/kapatır; HUD üstünde belirgin `[F4 YARATICI MOD]` rozeti yanar/söner. | Aynı. |
| **`[B]`** | Herhangi | — | Tarif Kitabını açar; U4 `Kalıp -> Kurutma Rafı -> Sahra Fırını` görsel rehber kartlarını gösterir. | Aynı. |

---

### 5.2. Survival vs `[F4]` Yaratıcı Mod Kural Karşılaştırma Matrisi (`#10, #17, #22`)

| Kural / Sistem | Survival Modu (Standart Oyun) | `[F4]` Yaratıcı Mod (Creative / Sandbox) | Neden Böyle Tasarlandı? |
| :--- | :--- | :--- | :--- |
| **HUD Mod Göstergesi** | Standart Survival HUD | Ekran üstünde belirgin **`[YARATICI MOD — F4]`** rozeti | Oyuncunun hangi modda test yaptığını asla karıştırmaması için (`#17`). |
| **Katalogdan Ağır Malzeme Çağrısı (`Tuğla, Taş, Kiremit, Dolu Kova, Kalas`)** | Katalogdan bedava çağrılamaz; dünyada üretilir. | Katalogda tıklanınca **hotbar'a DEĞİL, doğrudan oyuncunun ellerine (`1-El` / `2-El` fiziksel taşıma)** doğar (`DEC-02`). | `[F4]`'te bile hotbar'da `x4 Tuğla` veya `[5] TzBeton` oluşmasını ve fiziksel sistemin ezilmesini önlemek için (`#10, #22`). |
| **Yerden `[E]` ile Tuğla / Kova Alma** | Doğrudan `2-El` / `1-El` fiziksel taşımaya gelir. | **Birebir aynı:** Doğrudan `2-El` / `1-El` fiziksel taşımaya gelir (hotbar'a girmez). | Mod değiştirince etkileşim ve taşıma kod yolunun çatallanmaması için. |
| **`SingleCrosshairRaycaster` (`+` Nişan Kuralı)** | Sıkı merkezi `+` 3B Collider/OBB Raycast. | **Birebir aynı:** Sıkı merkezi `+` 3B Collider/OBB Raycast. | Hedefleme hassasiyeti her modda aynı olmalıdır (`DEC-01`). |
| **`BrickMold` / `BrickDryingRack` / `ClampKiln` Süreci** | Kum + Kil -> Yaş Tuğla -> Kurutma (`%22->%5`) -> Yakıt + Çamur Sıva + Pişirme (`950°C`). | **Birebir aynı fiziksel adımlar** (Kalıp kum/kil olmadan havadan tuğla basmaz; hazır tuğla isteyen `[F4]` kataloğundan doğrudan eline alır). | Oyuncu `[F4]` açıkken şantiye istasyonunu test ettiğinde gerçek üretim zincirini bozulmadan görebilsin diye (`#22`). |
| **Dolu Beton Kovası `[RMB]` Dökümü** | Akışkan sıvı beton (`ViscousConcreteSlurrySystem`) + zemin birikintisi. | **Birebir aynı:** Akışkan sıvı beton + zemin birikintisi (katı küp hayaleti asla çıkmaz). | Sıvı beton fiziğinin her modda tek kanonik yoldan çalışması için (`DEC-03`). |

---

### 5.3. `1-El` vs `2-El` Fiziksel Taşıma Sınırları ve Kamera Kadraj Kuralları (`#20, #21`)

| Yük Sınıfı | Örnek Nesneler | Taşıma Modu | Maks. Parti / Kapasite | Silah / Alet Kullanımı | 1. Şahıs Kamera Kadraj Bölgesi | Merdiven (`Ladder`) Kuralı |
| :--- | :--- | :---: | :---: | :--- | :--- | :--- |
| **Dolu Sıvı / Harç Kovası** | `FreshConcreteBucket`, `GrobetonLevelingBucket`, `MortarBucket` vb. | **`1-El` (Sağ El)** | `1` kova (`~22–28 kg`) | İki elli silah/kazma kilitli; `[RMB]` sıvı döker, `[G]` yere dik bırakır. | Sağ-alt kadraj (`Viewport X: 0.72..0.94, Y: 0.04..0.34`), sapından düşey sarkar; **`+` merkezi `%100` açık**. | Tek el boş olduğu için dikkatli yavaş tırmanış desteklenir. |
| **Tuğla / Kerpiç / Kiremit İstifi** | `GreenBrick`, `AdobeBrick`, `FiredBrick`, `RoofTile` | **`2-El` (İki El)** | En fazla `4` adet istif (`~12–16 kg`) | Tüm hotbar silah/aletleri kilitli (`Two-Hand Carry Lock`); `[E]` dizer, `[RMB]` örer/istifler, `[G]` bırakır. | Alt-orta bel hizası (`Viewport X: 0.34..0.66, Y: 0.02..0.26`), `4` ayrı gerçek boyutlu tuğla görünür; **`+` merkezi `%100` açık**. | İki el dolu olduğu için merdiven kilitlidir (**İstisna:** sırtta `BrickHod` tuğla küfesi varsa tırmanabilir). |
| **Ağır Taş Blok / Kütük / Kalas / Çelik** | `AshlarBlock`, Kütük (`Log`), Kalas (`Plank`), `SteelHBeam`, Kapı | **`2-El` / Omuz** | `1` ağır parça (kalasta kesite göre paket) | Tüm silah/aletler kilitli; `[G]` acil bırakma her an aktif. | Alt-yan / omuz perspektifi; merkezi `+` nişan penceresine (`Y >= 0.35`) **giremez**. | Merdiven kilitlidir (`Vinç / Makara` kullanılır). |

---

## 6. Test Edilebilir Kabul Kriterleri (`AK-01..AK-25`) — Bağımsız Denetmen (`Adversarial QA`) Ölçütleri

> [!NOTE]
> Her kabul kriteri, kodu yazmayan **taze bağlamlı Bağımsız Denetmen Alt-Ajan** tarafından canlı Unity 6 PlayMode sahnesinde gerçek oyuncu tuşlarıyla (`[E]`, `[RMB]`, `[K]`, `[G]`, `[F4]`, `[B]`, `[F2]`) test edilip ikili **`PASS` / `FAIL`** olarak işaretlenecek şekilde yazılmıştır.

| Kriter Kodu | Bağlı Sorun | Doğrulama Senaryosu (Denetmen Adımı) | Kesin `PASS` Ölçütü (Başarı Şartı) | Kesin `FAIL` Durumu |
| :---: | :---: | :--- | :--- | :--- |
| **`AK-01`** | `#1` | `BrickMold`, `BrickDryingRack` ve `ClampKiln`'in `0.8 m` yanında dur; `+` nişangâhını nesnenin kenarından `5 cm` dışarı (zemine) kaydırıp `[E]` ve `[K]` bas; sonra `+`'yı tam nesnenin üstüne getirip `[E]` bas. | `+` dışarıdayken HUD ipucu `boş` ve `[E]`/`[K]` etkisi `0`; `+` tam nesne yüzeyindeyken HUD ipucu görünür ve `[E]` çalışır. | `+` nesneye değmezken HUD ipucu çıkması veya `[E]`/`[K]` tetiklenmesi. |
| **`AK-02`** | `#2` | Kapı ve iç mekân mobilya/istasyonunun `0.7 m` önünde yan tarafa (`20°` uzağa) ve arkaya bakarak `[E]`/`[K]` bas; ardından `+` tam kapı kanadına değerken `[E]` bas. | Yan/arka bakışta kapı oynamaz (`0°` değişim); yalnız `+` kapı OBB'sine değerken kapı açılır/kapanır. | Koni veya `FindNearestFixture` nedeniyle bakmadan kapının/mobilyanın tetiklenmesi. |
| **`AK-03`** | `#3` | Yere `3` farklı fiziksel eşyayı `0.35 m` aralıkla bırak; `+`'yı iki eşyanın tam arasındaki boş toprağa tutup `[E]` bas; ardından tek tek her eşyanın tam üstüne tutup `[E]` bas. | Ara boşluğa bakarken hiçbir eşya alınmaz; üstüne bakılan eşya `%100` seçilen tekil eşya olarak alınır. | Boş toprağa bakarken yandaki eşyanın çekilmesi veya yanlış eşyanın alınması. |
| **`AK-04`** | `#4` | `ConcreteMixingTrough` ve `SteelRebarBench` yanında durup sırtını istasyona dön veya yere bak; HUD ve `[E]` kontrol et; sonra `+`'yı istasyona doğrult. | İstasyona bakmazken istasyon HUD paneli/ipucu `kapalı` ve `[E]` etkisizdir; yalnız `+` istasyondayken açılır. | `FindNearestStationIndex` kalıntısıyla bakmadan istasyon HUD'unun veya `[E]`'nin çalışması. |
| **`AK-05`** | `#5` | Şantiye vinci (`Crane`), iskele ve merdivenin dibinde durup `+`'yı boşluğa çevirerek `[E]` bas; ardından `+`'yı doğrudan vinç/merdiven gövdesine getirip `[E]` bas. | Boşluğa bakarken `0` etkileşim; yalnız `+` gövdeye çarptığında etkileşim başlar. | Koni (`dot >= 0.84`) ile gövde dışına bakarken vinç/merdiven tetiklenmesi. |
| **`AK-06`** | `#6` | Tuğla/taş paleti (`SitePile`) ve kereste yığını (`TimberStack`) yanında `+`'yı yana çevirip `[E]` ve `[RMB]` bas; sonra `+`'yı paletin üstüne getir. | Palete değmezken ne tuğla alınır ne istiflenir; yalnız `+` palet hacmine değdiğinde alınır/istiflenir. | `TryFindNearestSitePile` mesafe kontrolüyle bakmadan paletten malzeme çekilmesi. |
| **`AK-07`** | `#7` | Arkanda yapı elemanı, el arabası (`Cart`), mobilya ve kalıp varken `+`'yı gökyüzüne/boş toprağa dikip `[K]` bas. | Hiçbir yapı, araba, mobilya veya kalıp sökülmez (`dismantledCount == 0`). | Bakılmayan herhangi bir nesnenin `[K]` ile sökülmesi. |
| **`AK-08`** | `#8` | Canlı sahnede sırasıyla `1` pişmiş tuğla duvar parçası, `1` kesme taş parça, `1` kürlenmiş betonarme parça, `1` çelik kiriş ve `1` ahşap kirişe `+` ile bakıp `[K]` bas. | Tuğladan `FiredBrick`, taştan `AshlarBlock`, betondan `ConcreteRubble`, çelikten çelik profil, ahşaptan ahşap döner (`0` sahte kütük dönüşümü). | Tuğla/taş/beton/çelik söküldüğünde ahşap kütük veya kalas üretilmesi. |
| **`AK-09`** | `#9` | Hem Survival hem `[F4]` modunda yere konmuş tekil/gevşek bir tuğlaya `+` ile bakıp `[E]` bas. | Her iki modda da gevşek tuğla sahneden kalkıp doğrudan oyuncunun **iki eline** fiziksel olarak geçer; hotbar slot sayısı `0` artar. | Gevşek tuğlanın alınamaması veya hotbar slotuna girmesi. |
| **`AK-10`** | `#10` | Survival modunda kalıptan/raftan/fırından tuğla al, tekneden beton kovası doldur ve `[F2]` şantiye kitini çağır; tüm hotbar ve çanta slotlarını tara. | Hotbar ve çanta içinde `FiredBrick`, `AdobeBrick`, `GreenBrick`, `RoofTile`, `AshlarBlock` veya dolu beton/harç kovası sayısı **`== 0`**. | Bu malzemelerden herhangi birinin hotbar veya envanter slotunda stack olarak görünmesi. |
| **`AK-11`** | `#11` | `[B]` tuşuyla Tarif Kitabını aç ve U4 Toprak/Tuğla bölümünü incele; ardından sahadaki kalıp, raf ve fırına `+` ile bak. | `[B]` içinde `BrickMold`, `BrickDryingRack`, `ClampKiln` üretim tarifleri ve `Kalıp -> Raf -> Fırın` akış kartları tamdır; istasyon HUD'ları sıradaki adımı açıkça yazar. | `[B]`'de U4 kartlarının eksik olması veya istasyonun ne istediğini yazmaması. |
| **`AK-12`** | `#12` | Yerdeki boş `BrickMold`'a `+` ile bakıp `[K]` bas ve başka bir noktaya yeniden kur; boş `BrickDryingRack`'ı `[K]` ile söküp yeniden kur. | `BrickMold` `TimberPlank`'a parçalanmaz, **kalıp olarak** geri alınır ve yeni yere kurulup tekrar tuğla basabilir; boş raf da sağlam taşınır. | `[K]` basınca kalıbın `1x TimberPlank` olup yok olması veya yeniden kurulamaması. |
| **`AK-13`** | `#13` | Survival modunda `BrickMold`'a kum serp (`[E]`), kil bas (`[E]`), sıyırıp `4x` yaş tuğlayı iki ele al (`[E]`) ve `BrickDryingRack`'a diz (`[E]`); kuruma sürecini gözlemle. | Kalıp içinde kum ve kil katmanları 3B görünür; rafta 3B tuğlalar `%22` koyu kahveden `%5` açık toprak/krem rengine gözle görülür biçimde açılır. | Kalıp içinin boş görünmesi, tuğlanın uzağa ışınlanması veya rafta ıslak/kuru renk farkı olmaması. |
| **`AK-14`** | `#14` | `[F2]` menüsünden Betonarme canlı inşa (`0 -> 10`) senaryosunu başlat ve tamamlanana kadar izle. | Parçalar kesin alttan-üste sırayla yerleşir, kolon/döşeme kalıbında sıvı dolum + kürlenme görünür, patlama/uçma olmaz (`nonAnchored == 0`). | Herhangi bir parçanın havada uçması, devrilmesi veya kalıpsız anında katı blok ışınlanması. |
| **`AK-15`** | `#15` | Tek elde `FreshConcreteBucket` taşırken kurulu bir kolon/döşeme kalıbına `+` ile bakıp `[RMB]` dök, `IronTampingRod` ile şişle, kürlenmesini bekle; ikinci kovayı açık toprağa `[RMB]` dök. | Kalıp içinde sıvı beton seviyesi yükselir, şişlenince sıkışır ve kürlenince katılaşır; açık toprakta yayvan zemin birikintisi oluşur; boşalan kova elde boş kova olarak kalır. | Kalıba sıvı dolmaması, açık zeminde katı küp oluşması veya kovanın yok olması. |
| **`AK-16`** | `#16` | 5 yapı ekolünün (`Ahşap`, `Tuğla`, `Kesme Taş`, `Betonarme`, `Çelik`) tamamlanmış yapılarında `ReevaluateStaticEquilibrium` tetikle. | Beş ekolde de temel -> kolon -> kiriş -> döşeme bağları sağlam kalır; kendiliğinden çöken veya bağlantısız düşen taşıyıcı eleman `== 0`. | Herhangi bir ekolde temel-kolon-kiriş düğümünün durduk yere kopup çökmesi. |
| **`AK-17`** | `#17` | `[F4]` tuşuna basarak Yaratıcı Modu aç ve kapat; ekran HUD'unu ve fiziksel kuralları kontrol et. | `[F4]` açıkken belirgin `[YARATICI MOD]` HUD rozeti görünür; kapandığında kalkar ve mod geçişi hiçbir fiziksel taşıma kuralını bozmaz. | `[F4]` durumunun HUD'da belirsiz olması veya Survival kurallarını sessizce ezmesi. |
| **`AK-18`** | `#18` | Kalıp, raf, fırın, palet ve yerdeki eşyaların birbirine yakın (`0.6 m`) durduğu kalabalık bir şantiye köşesinde kamerayı yavaşça gezdirip her karede HUD metni ile `[E]` hedefini karşılaştır. | Ekranda aynı anda en fazla **1** hedef ipucu görünür ve `[E]`/`[K]` basıldığında `%100` HUD'da adı yazan nesne tetiklenir. | Üst üste iki ipucu binmesi veya HUD'da A yazarken `[E]`'nin B nesnesini çalıştırması. |
| **`AK-19`** | `#19` | Katana kuşanıp art arda `10` kez farklı yönlere savur, dur ve silahı kınına sok; sahnedeki `BladeSwingTrail` mesh vertex/triangle sayısını ve ekran görüntüsünü incele. | Savurma bittikten `<= 0.25 sn` sonra `_trailMesh` vertex ve triangle sayısı **`== 0`** olur; ekran görüntüsünde havada asılı yeşil çizgi yoktur. | Havada donmuş tek bir yeşil/renkli iz çizgisinin kalması (`tris > 0`). |
| **`AK-20`** | `#20` | Sırasıyla `GreenBrick`, `AdobeBrick`, `FiredBrick`, `RoofTile`, `AshlarBlock` ve `FreshConcreteBucket`'ı eline alıp `[G]` ile yere bırak ve 512×512 yakın çekim ekran görüntüsü al. | Her biri kendi gerçek 3B geometrisi ve ayırt edici malzeme rengiyle görünür; hiçbirinde `0.46 m` gri/beyaz taş küp fallback'i oluşmaz. | Herhangi birinin düz beyaz/gri taş küp olarak yere düşmesi. |
| **`AK-21`** | `#21` | `2-El` `4x` tuğla istifi ve ardından `1-El` dolu beton kovası taşırken 1. şahıs ekran görüntüsü al ve merkezi `+` penceresini (`Viewport 0.30..0.70, 0.35..0.75`) ölç. | `2-El` tuğlalar alt-orta kadrajda `4` ayrı gerçek boyutlu tuğla olarak, `1-El` kova sağ-altta dik görünür; merkezi `+` nişan penceresi `%100` açıktır. | Eldeki tuğlanın ekran ortasını kapatan dev tek parça blok olması veya kovanın iki elle tutulması. |
| **`AK-22`** | `#22` | `[F4]` Yaratıcı Modu aç: (a) Katalogdan `FiredBrick` ve `FreshConcreteBucket` seç; (b) Boş bir `BrickMold`'a kum/kil koymadan `[E]` bas. | (a) Seçilen tuğla `2-Ele`, kova `1-Ele` fiziksel doğar, hotbar'da `0` slot tutar; (b) `BrickMold` bedava tuğla vermez, `"1x Kum gerekli"` adımını korur. | `[F4]`'te tuğla/kovanın hotbar'a girmesi veya kalıbın kumsuz/kilsiz bedava tuğla üretmesi. |
| **`AK-23`** | `#23` | Boş bir `ClampKiln` kur: (a) `%5` kuru tuğlaları `[E]` ile yükle, yakıt koy, çamurla sıva, ateşle (`950°C`), soğut ve boşalt; (b) İkinci bir fırına `%22` ıslak tuğla yüklemeyi dene ve ısrarla ateşle. | (a) Sıvalı fırından sağlam kırmızı `FiredBrick` + `WoodAsh` çıkar (`>80°C`'de dokunursa `8 HP` yanık verir); (b) Islak tuğlada önce kırmızı uyarı çıkar, ısrarla ateşlenirse `>120°C`'de buhar patlamasıyla tuğlaların `>= %75`'i kırık/fire olur. | Boş fırına `[E]` ile tuğla yüklenememesi, çamur sıva adımının olmaması veya ıslak tuğlanın uyarısız/firesiz sağlam pişmesi. |
| **`AK-24`** | `#24` | `Tools/DevGuards/scan-legacy-conflicts.ps1 -Query "FreshConcreteBucket"` çalıştır ve canlı oyunda dolu beton kovası eldeyken zemine/kalıba bak. | Kodda ve canlı sahnede `"Taze Beton Dökümü"` yeşil katı küp önizleme hayaleti **tamamen silinmiştir (`0` görünüm)**; `[RMB]` anında sıvı döküm sistemine gider. | Yeşil katı küp hayaletinin görünmesi veya `[RMB]`'yi yakalaması. |
| **`AK-25`** | `#25` | `Tools/DevGuards/scan-legacy-conflicts.ps1` ile tüm etkileşim kontrolcülerinde `FindNearestFixture`, `FindNearestStationIndex`, `TryFindNearestSitePile` ve koni `dot >= 0.8` etkileşim çağrılarını tara. | Oyuncu etkileşimi (`[E]/[K]/[RMB]` ve HUD prompt) yollarında sıfır koni/mesafe seçici kalmıştır; tamamı `SingleCrosshairRaycaster` üzerinden geçer. | Herhangi bir oyuncu etkileşim yolunda hâlâ eski koni veya `FindNearest*` çağrısının aktif olması. |

---

## 7. Kesin Mimari Kısıtlar, Performans Bütçeleri ve Teslim Kapısı (`Hard Constraints`)

1. **Mimari Karar Günlüğü (`DEC-01..DEC-05`) Bağlayıcılığı:**
   - Bu paketteki hiçbir değişiklik [`DECISIONS.md`](../../DECISIONS.md) içindeki `DEC-01` (Sıkı Tekil `+` Raycast), `DEC-02` (Fiziksel-Tek Taşıma, `[F4]` Dahil), `DEC-03` (Akışkan Sıvı Beton, Katı Küp Hayaleti Yok), `DEC-04` (Malzeme-Sadık `[K]` Sökme) ve `DEC-05` (6 Dondurulmuş Sıvı Dosyası) kararlarını gevşetemez veya bayrak arkası geri dönüş (`fallback`) bırakamaz.
2. **6 Dondurulmuş Çekirdek Sıvı Dosyası (`0 diff` Zorunluluğu — `DEC-05`):**
   - `FluidCell16.cs`, `FluidSimulationSystem.cs`, `FluidCellularAutomataJob.cs`, `ChunkFluidActivityMask.cs`, `FluidSurfaceSkirtMesher.cs` ve `StratocraftFluidSurface.shader` dosyalarında **`git diff` kesinlikle `0` satır** olacaktır.
3. **Performans, Bellek ve Derleme Bütçeleri:**
   - **Kaplama VRAM Bütçesi:** `< 16.0 MB` (Yeni kalıp içi kum/kil, ıslak->kuru tuğla, çamur sıvalı fırın ve sıvı beton/birikinti görsellerinin tamamı UV-Free `Color32` vertex color + mevcut `StratocraftUberShader` prosedürel yüzeyleriyle üretilecek; harici kaplama dosyası eklenmeyecektir).
   - **Oyun RAM Bütçesi:** `< 2.500 MB`.
   - **Steady-State GC Alloc:** `0 B / kare` (`SingleCrosshairRaycaster` sabit boyutlu/önceden ayrılmış `RaycastHit[]` tamponu ve `struct` sonuç kaydı kullanacak; her karede `List`, `LINQ`, `string` birleştirme veya kutulama tahsisi yapmayacaktır; HUD prompt metni yalnızca hedef veya durum değiştiğinde güncellenecektir).
   - **Derleme Kapısı:** Hem Unity 6 (`6000.6.7f1`) hem `.NET Release -p:TreatWarningsAsErrors=true` derlemesinde **`0 Error / 0 Warning`**.
4. **İki Bilgisayarlı Taşınabilirlik ve `[F2]` Genel Test Menüsü Zorunluluğu:**
   - Hiçbir kod, test veya `.ps1` betiğinde sabit sürücü/kullanıcı yolu kullanılmaz; tüm `.ps1` betikleri saf ASCII ile yazılır.
   - `[F2]` Genel Test Menüsü (`F2GeneralTestMenuCatalog.cs` + `Stage1InteractivePlayController.ExecuteGeneralTestScenario`) içine bu paketteki yeni/güncellenen akışları (`Tekil + Raycast Hassasiyet Testi`, `U4 Boş Kalıp -> Raf -> Sıvalı Fırın Tam Döngü & Islak Tuğla Patlama Testi`, `1-El Sıvı Beton Kalıp Dolumu & Açık Zemin Birikinti Testi`) anında sahnede doğrulayan hızlı test senaryoları eklenir.
5. **Bağımsız Denetmen (`Adversarial QA`) ve Teslim Kapısı:**
   - Her uygulama dalgası sonunda kodu yazan ajan kendi işini onaylayamaz; `stratocraft-adversarial-qa` uyarınca taze bağlamlı bağımsız denetmen alt-ajan `AK-01..AK-25` kriterlerini canlı sahnede ve ekran görüntüleriyle denetler, varsa **"Doğrulayamadığım Noktalar"** başlığını açıkça raporlar ve teslim öncesi `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/DevGuards/verify-delivery.ps1` (`EXIT=0`) çalıştırılır.
