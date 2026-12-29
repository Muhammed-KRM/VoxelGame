# Stratocraft — Birleşik Sorunlar, Eski Çöp Kodlar ve Kök Neden Denetim Dokümanı (2026-12-29)

> **Amaç:** Kod yazmaya başlamadan önce önceki 18 maddelik listenin **gerçek durumunu**, 2026-12-29 ekran görüntülerinden çıkan **yeni sorunları (`#19..#25`)** ve yeni sistemleri ezen **eski çöp kodları** sıfır tahminle, dosya ve satır numaralarıyla tek kaynakta toplamak.
> **Bağlı Karar Günlüğü:** [`DECISIONS.md`](../DECISIONS.md) (`DEC-01..DEC-05`)
> **Denetim Kuralı:** Her dalga bittiğinde `.agents/skills/stratocraft-adversarial-qa/SKILL.md` uyarınca taze bağlamlı **Bağımsız Denetmen Alt-Ajan** + `Tools/DevGuards/verify-delivery.ps1` zorunludur.

---

## Bölüm 1 — Önceki 18 Maddelik Listenin Gerçek Durum Tablosu (`#1..#18`)

| # | Eski Madde | Gerçek Durum | Kod / Ekran Görüntüsü Kanıtı |
| :--- | :--- | :--- | :--- |
| 1 | U4 kalıp/raf/fırın bakmadan tetikleme | ⚠️ **YARIM** | `dist > 1.8f` baypası kaldırıldı ancak `TryFindBestAimedU4Entity` (`Stage1TimberSiteRigController.cs:4967`) hâlâ **koni (`dot >= 0.82/0.86`)** kullanıyor; artı işaretinin (`+`) tam değmediği çevreye bakınca tetiklenebiliyor. |
| 2 | Kapılar ve iç mekân istasyonlarında bakmadan etkileşim | ⚠️ **YARIM** | `FindTargetedOrNearestFixture` sonundaki fallback kaldırıldı ama hâlâ **koni (`dot >= 0.88`)** var (`Stage1TimberInteriorController.cs:440`) VE `FindNearestFixture` çağrıları `1056`, `2617`, `2624`, `4941` satırlarında hâlâ canlı! |
| 3 | Yerden eşya alma (`[E]`) bakmadan alma | ⚠️ **YARIM** | `along >= 0.10`, `dot >= 0.88`, `radius 0.36/0.30` daraltıldı (`Stage1MatterCrystalAndMiningController.cs:1663`), ancak tam **Collider/OBB Raycast** olmadığı için eşyanın çevresinden hâlâ yakalayabilir. |
| 4 | Mimari istasyonlar (`ConcreteMixingTrough`, `SteelRebarBench` vb.) bakmadan etkileşim | ❌ **HÂLÂ BOZUK** | `Stage1TimberSiteRigController.cs:5430`, `5529`, `6551`, `6560` satırları hâlâ doğrudan `FindNearestStationIndex(playerPos, ...)` çağırıyor (HUD ipuçları ve profil/etkileşim yolları!). |
| 5 | Şantiye vinçleri / iskeleler / merdivenler bakmadan etkileşim | ⚠️ **YARIM** | `playerCam != null` verilince `FindAimedRig` (`dot >= 0.84`) çalışıyor; ancak koni tabanlıdır, tam artı-işareti Raycast değildir. |
| 6 | Paletler ve malzeme yığınları bakmadan etkileşim | ❌ **HÂLÂ BOZUK** | `TryFindNearestSitePile` (`Stage1TimberSiteRigController.cs:448`, `5842`, `5908`, `5256` ve `Stage1InteractivePlayController.cs:15246`) hâlâ sadece mesafe ölçüyor. |
| 7 | `[K]` sökme geri düşüşleri bakmadan sökme | ⚠️ **YARIM** | `TryDismantleNearestRigKeyK` ve `TryDismantleNearestFixtureKeyK` kamera parametresi aldı; ancak `playerCam == null` fallback ve koni (`dot >= 0.84/0.88`) hâlâ duruyor; `TryDismantleNearestIdleCart` hâlâ bakışsız `Nearest` kullanıyor. |
| 8 | `[K]` ile sökülen tuğla/taş/beton/çeliğin oduna dönüşmesi | ✅ **GERÇEKTEN ÇÖZÜLDÜ** | `LastRetrievedPieceKind` ve `LastRetrievedMaterialId` (`Stage1RigidTimberBridge.cs:4527-4560`) eklendi; canlı testte `MasonryBlock` + `mat=128` (`FiredClayBrick`) döndü. *(Yine de bağımsız denetmen canlı `[K]` tuşuyla teyit edecek.)* |
| 9 | Yere konan tekil tuğlanın `[E]` ile geri alınamaması | ⚠️ **YARIM** | `TryPickupLooseAimedMasonryPiece` (`Stage1RigidTimberBridge.cs:4580`) eklendi; ancak **tüm etkileşimlerle ortak tekil crosshair hedefçisine** bağlı değil ve `[F4]` Yaratıcı Modda davranış tutarlılığı test edilmedi. |
| 10 | Tuğla, kiremit, taş ve kovaların hâlâ hotbar/envanter itemi gibi davranması | ❌ **HÂLÂ BOZUK (ESKİ KOD)** | `Stage1MatterCrystalAndMiningController.cs:2430` satırında `if (isPhysicalCarryOnly && !holsterCtrl.IsCreativeMode)` baypası var; **Yaratıcı Modda `[F4]` tuğla (`x4`) ve `TzBeton` kovası hâlâ hotbar'a giriyor!** Ayrıca `Stage1VisualHotbarAndInventoryUi.cs:1804-1825` (`BuildSlotForCraftOutput`) ve `[F2]` kitleri bunları item slotu olarak üretiyor. |
| 11 | Kalıp, Kurutma Rafı ve Sahra Fırını nasıl üretilir belli değil | ❌ **HÂLÂ BOZUK** | `[B]` Tarif Kitabı'nda adım adım üretim/yerleşim rehber kartları ve "Kalıp → Kurutma Rafı → Fırın" oyuncu içi görsel yönlendirmesi yok. |
| 12 | Yerdeki kalıbın / rafın / fırının taşınıp sökülememesi | ⚠️ **YARIM** | `TryDismantleAimedU4SiteRigKeyK` eklendi (`Stage1TimberSiteRigController.cs:4722`); ancak söküm sonrası **kalıp objesinin kendisi** yerine `1× TimberPlank` düşüyor ve gerçek taşıma/yeniden kurulum döngüsü tamamlanmadı. |
| 13 | Kalıba malzeme koyma → çıkarma → rafa dizme → fırına yükleme kopuk & görselsiz | ❌ **HÂLÂ BOZUK** | (a) `BrickMold` içinde kum/kil doluluk görseli yok; (b) `BrickDryingRack` raflarında ıslak→kuru renk geçişli 3B tuğlalar yok; (c) **`ClampKiln`'e eldeki kuru tuğlaları `[E]` ile yükleme kodu HİÇ YOK!** |
| 14 | `[F2]` Betonarme canlı inşa patlaması / havada uçan parçalar | ✅ **GERÇEKTEN ÇÖZÜLDÜ** | `08ef049` ile alttan-üste yapısal sıralama ve `StaticAnchored` yerleştirme eklendi; canlı test `betonActive=513, nonAnchored=0` ve `2026-12-29` ekran görüntüsünde (`media_1798525741403_dff3ae89.jpg`) iç yapı sağlam duruyor. |
| 15 | Betonun katı blok gibi konması & sıvı beton dökmenin çalışmaması | ❌ **HÂLÂ BOZUK (ESKİ KOD)** | **Eski çöp kod:** `Stage1TimberPlacementPreviewController.cs:3598` (`"Taze Beton Dökümü"` yeşil katı küp hayaleti) `[RMB]` tıklamasını yakalayıp sıvı beton dökümünü eziyor! Ekran görüntüsü 6'da (`media_1798526428422_d983d466.jpg`) `[5] TzBeton` eldeyken yeşil katı küp hayaleti görünüyor. `[F2]` canlı inşa da kalıba sıvı doldurup kurutmak yerine katı kolon koyuyor. |
| 16 | Betonarme/Çelik temel→kolon→kiriş bağ zayıflığı | ⚠️ **YARIM** | `touchPadM = 0.30f` (24 bağ) artırıldı; ancak inşa bitiminde `ReevaluateStaticEquilibrium` tüm 5 ekolde bağımsız denetmenle test edilmedi. |
| 17 | `[F4]` Yaratıcı Mod vs Survival kural karışıklığı | ❌ **HÂLÂ BOZUK** | `[F4]` açıkken ağırlık/malzeme tüketimi/iki-el taşıma baypas ediliyor (`kalıp` malzeme istemiyor, `tuğla`/`kova` hotbar'a giriyor); kullanıcı Survival kurallarını test ederken yanıltılıyor. |
| 18 | Etkileşim ipucu (Crosshair Prompt) çakışması | ❌ **HÂLÂ BOZUK** | Tekil merkezi 3B Raycast hedefçisi olmadığı için HUD'da yazan hedefle `[E]`/`[K]`'nın vurduğu hedef farklı olabiliyor. |

> **Özet (18 Eski Madde):** **2 ✅ Gerçekten Çözüldü** (`#8`, `#14`) · **6 ⚠️ Yarım / Kısmi** (`#1`, `#2`, `#3`, `#5`, `#7`, `#9`, `#12`, `#16` — toplam 8 yarım) · **8 ❌ Hâlâ Bozuk / Eski Kod Ezdi** (`#4`, `#6`, `#10`, `#11`, `#13`, `#15`, `#17`, `#18`).

---

## Bölüm 2 — Yeni Tespit Edilen Sorunlar (`#19..#25`) — 2026-12-29 Ekran Görüntüsü & Kod Kanıtları

| # | Yeni Sorun | Ekran Görüntüsü / Kod Kanıtı | Kesin Kök Neden |
| :--- | :--- | :--- | :--- |
| 19 | **Katana sallayınca havada kalıcı yeşil çizgiler kalıyor** | `media_1798526243104_260bf12d.jpg` · `Stage1CombatFeedbackAndArenaBridge.cs:978-981` | `UpdateBladeSwingTrailMesh` içinde `if (_trailMesh == null \|\| !combatBridge.AreBladePointsValid) return;` satırı var: vuruş bitip silah/noktalar geçersizleştiğinde erken `return` yaptığı için `_trailMesh.Clear()` **asla çağrılmıyor** ve yeşil (`Fencing_Punta` / `Color32(110,255,195,255)`) izler havada donup kalıyor! |
| 20 | **Yere bırakılan kerpiç/tuğla düz beyaz/gri küp oluyor** | `media_1798525916694_0c976250.jpg` · `Stage1MatterCrystalAndMiningController.cs:1577-1595` | `SpawnPhysicalWorldItem` içinde `tempSlot.MapToPhysicalArchetype()` `None` döndüğünde (ör. `AdobeBrick` veya `subId == 0` olduğunda) kod `byte displayMat = subId != 0 ? subId : MaterialIdCatalog.Stone;` diyerek `0.46m` boyutunda düz **gri/beyaz taş küpü** üretiyor! |
| 21 | **İki elde tutulan tuğla ekranın ortasını kapatan dev gri blok gibi görünüyor** | `media_1798525854198_32ce28a6.jpg` · `Stage1HolsterAndBackpackController.cs:4736` | `Main Camera` fallback'ine bağlanan proxy (`localPosition (0, -0.26, 0.56)`) kameraya çok yakın ve `AdobeBrick` / `BrickStack` boyutu aşırı büyük/düz tek renkli kutu; oyuncunun görüşünü kapatıyor ve gerçekten "kucakta tutulan tuğlalar" gibi görünmüyor. |
| 22 | **`[F4]` Yaratıcı Modda kalıp hiç malzeme olmadan bedava tuğla veriyor + tuğla/kova hotbar'a giriyor** | `media_1798525854198_32ce28a6.jpg` · `Stage1MatterCrystalAndMiningController.cs:2430` | (a) `TryHandleInteractU4SiteRig` içinde `!holsterCtrl.IsCreativeMode` yüzünden `[F4]` açıkken kum/kil istemeden her `[E]` basışta bedava tuğla üretiyor. (b) Yine aynı `!IsCreativeMode` koşulu yüzünden `[F4]`'te yerden alınan veya katalogdan seçilen tuğla (`x4`) ve `TzBeton` kovası **ele fiziksel taşıma yerine hotbar slotuna** gidiyor. |
| 23 | **`ClampKiln` fırınına eldeki kuru tuğlaları `[E]` ile yükleme yok & süreç anlaşılmıyor** | `media_1798526143435_11fe42e7.jpg` · `Stage1TimberSiteRigController.cs` | Fırın `[F2]` ile zaten 16 tuğla dolu doğduğu için yalnızca `[E] Ateşle` çıkıyor. Boş veya kısmen dolu fırına oyuncunun elindeki **kuru tuğlaları (`%5` nem)** `[E]` ile dizme, yakıt ekleme ve üstünü çamurla sıvama akışı eksik. Ayrıca kurutma rafındaki tuğlaların **ıslak→kuru renk farkı** ve `BrickMold` içi kum/kil katmanı görselsiz. |
| 24 | **Eski `"Taze Beton Dökümü"` katı küp hayaleti sıvı beton dökümünü eziyor** | `media_1798526428422_d983d466.jpg` · `Stage1TimberPlacementPreviewController.cs:3598` | `[5] TzBeton` seçildiğinde eski `TimberBuildPreviewKind.FreshConcreteBucket` yeşil katı küp hayaleti açılıyor ve `[RMB]` tıklamasını sıvı beton dökme kodundan önce yakalıyor. Ayrıca kovadan döküm gerçek `ViscousConcreteSlurrySystem` yükseklik-alanıyla kalıbı doldurmak yerine çoğu durumda katı blok/kısa partikül veriyor; `[F2]` Betonarme canlı inşa da kalıba sıvı döküp kurutma aşamasını göstermiyor. |
| 25 | **Dökülen / yerdeki tüm ağır fiziksel eşyalarda tekil `SingleCrosshairRaycaster` eksikliği** | Tüm `FindNearest*` ve koni `dot >= 0.82/0.88` taramaları | Oyunda "artı işaretinin (`+`) tam üstünde durduğu **TEK** obje" kavramını çözen merkezi bir 3B Raycaster servisi yok. Her kontrolcü kendi koni/mesafe tahminiyle farklı bir hedef seçiyor. |

---

## Bölüm 3 — Kaldırılması veya Yeniden Yönlendirilmesi Gereken Eski Çöp Kodlar (`DECISIONS.md`)

| Öncelik | Dosya & Satır | Eski Çöp Kod | Yapılacak İşlem |
| :--- | :--- | :--- | :--- |
| **P0** | `Stage1TimberPlacementPreviewController.cs:3598` (ve ilgili `TimberBuildPreviewKind.*ConcreteBucket` dalları) | Eski yeşil katı küp `"Taze Beton Dökümü"` önizlemesi & `[RMB]` yakalayıcısı | **SİL / DEVRE DIŞI BIRAK** (`DEC-03`). Beton kovası yalnızca sıvı dökme (`ViscousConcreteSlurrySystem`) çalıştırır. |
| **P0** | `Stage1MatterCrystalAndMiningController.cs:2430` | `if (isPhysicalCarryOnly && !holsterCtrl.IsCreativeMode)` baypası | **DÜZELT** (`DEC-02`). Tuğla, kiremit, kesme taş, dolu beton/harç kovası `[F4]`'te de hotbar stack olmaz; doğrudan oyuncunun **eline (fiziksel taşıma)** gelir! |
| **P0** | `Stage1TimberSiteRigController.cs:4967` + `5430`, `5529`, `6551`, `6560`, `5842` | `dot >= 0.82/0.86` koni kontrolü ve `FindNearestStationIndex` / `TryFindNearestSitePile` | **SİL & DEĞİŞTİR** (`DEC-01`). Tekil merkezi `SingleCrosshairRaycaster` 3B Collider/OBB ışını kullanılacak. |
| **P0** | `Stage1TimberInteriorController.cs:440`, `1056`, `2617`, `4941` | `dot >= 0.88` koni ve `FindNearestFixture` mesafe geri düşüşleri | **SİL & DEĞİŞTİR** (`DEC-01`). Tam artı-işareti (`+`) OBB/Collider vuruşu yoksa `return -1`. |
| **P0** | `Stage1MatterCrystalAndMiningController.cs:1663-1672` | `allowedRadius = 0.36/0.30` koni silindiri | **DEĞİŞTİR** (`DEC-01`). `Physics.Raycast` / sıkı ışın-kutu kesişimi ile sadece tam bakılan eşya alınacak. |
| **P1** | `Stage1CombatFeedbackAndArenaBridge.cs:978-981` | `!combatBridge.AreBladePointsValid` erken `return`'ü | **DÜZELT.** Erken `return`'den önce `_trailMesh.Clear(); _trailPointCount = 0;` çalıştır ve zaman aşımı temizliği ekle. |
| **P1** | `Stage1MatterCrystalAndMiningController.cs:1577-1595` | `MaterialIdCatalog.Stone` `0.46m` beyaz/gri küp fallback'i | **DÜZELT.** `AdobeBrick`, `FiredBrick`, `RoofTile`, `FreshConcreteBucket` için gerçek tuğla/kiremit/kova mesh ve renkleri bağla. |
| **P1** | `Stage1HolsterAndBackpackController.cs:4736` | `Main Camera` önünde dev tek renkli gri tuğla bloğu | **DÜZELT.** Kameranın alt-orta kısmında, gerçek boyutlu, görüşü kapatmayan ayrı ayrı tuğla / tek elle kova modeli göster. |
| **P2** | `Stage1VisualHotbarAndInventoryUi.cs:1804-1825` | `FreshConcreteBucket` ve `FiredBrick` hotbar slot üretimi | **YENİDEN YÖNLENDİR** (`DEC-02`). Katalogdan/üretimden seçildiğinde hotbar'a değil doğrudan fiziksel taşıma eline/yığına aktar. |
| **P2** | `Stage1InteractivePlayController.cs:17878`, `17928` | `[F2]` kit/envanter içine `FreshConcreteBucket` stack basımı | **DÜZELT** (`DEC-02`). Şantiye teknesi / palet / fiziksel kova olarak ped etrafında doğur. |

---

## Bölüm 4 — Önerilen Çözüm Dalgaları & Bağımsız Denetmen Doğrulama Planı

> Her dalga sonunda: `Unity 6 script_recompile` (`0 Error / 0 Warning`) + **Taze bağlamlı Bağımsız Denetmen Alt-Ajan** (`stratocraft-adversarial-qa`) + `Tools/DevGuards/verify-delivery.ps1` (`EXIT=0`).

### Dalga 1 — Tekil Artı-İşareti (`+`) Raycast & Katana Yeşil İzleri (`DEC-01`, `#1..#7`, `#18`, `#19`, `#25`)
- Tüm dünya etkileşimleri (`U4 kalıp/raf/fırın/kızak`, `kapı/mobilya/istasyon`, `yerden eşya`, `gevşek tuğla`, `vinç/iskele`, `palet`, `[K]` sökme) için **tek bir merkezi `SingleCrosshairRaycaster`** kur (gerçek `Physics.Raycast` + 3B OBB en yakın mesafe yarışı).
- Hiçbir yerde koni/mesafe tahmini kalmayacak; artı işareti (`+`) objeye değmiyorsa `[E]`/`[K]` çalışmayacak.
- `Stage1CombatFeedbackAndArenaBridge.cs:978` yeşil katana izi temizleme bug'ını kapat.

### Dalga 2 — Fiziksel-Tek Taşıma (`[F4]` Dahil) & Gerçek 3B Tuğla/Kova Görselleri (`DEC-02`, `#10`, `#17`, `#20`, `#21`, `#22`)
- `FiredBrick`, `AdobeBrick`, `RoofTile`, `AshlarBlock` ve **tüm dolu kovaları** (`FreshConcreteBucket` vb.) hem Survival hem `[F4]` Yaratıcı'da hotbar stack'ten çıkar; tıklanınca/alınınca **doğrudan ele (tuğla iki elle, kova tek elle!)** ver.
- Yere düşen `AdobeBrick`/`FiredBrick` beyaz küp fallback'ini kaldır; gerçek boyutlu ve doğru renkli 3B tuğla/kiremit mesh'i bağla.
- Elde tutulan tuğla/kova pozisyonunu ve ölçeğini kameranın alt-orta bölgesine çek (görüş alanını kapatmayacak!).

### Dalga 3 — U4 Tuğla Hattı Tam Döngü & Görsel Netlik (`#11`, `#12`, `#13`, `#23`)
- `BrickMold`: Kalıp içi **kum → kil → sıyrılmış yaş tuğla** görsel durumları + `[K]` ile kalıbın kendisini geri alma.
- `BrickDryingRack`: 4 rafta **ıslak (koyu kahve) → kuru (açık toprak/krem)** renk geçişli 3B tuğlalar + net kuruma %/kalan süre göstergesi.
- `ClampKiln`: Eldeki **kuru tuğlaları (`%5` nem)** `[E]` ile fırına yükleme, yakıt ekleme, çamurla sıvama, ateşleme, pişirme ve çıkarma tam döngüsü! *(Önemli: Islak tuğlayı direkt fırına koyarsan uyarı/patlama!)*
- `[B]` Tarif Kitabı'na `Kalıp → Kurutma Rafı → Sahra Fırını` kurulum kartları.

### Dalga 4 — Eski Katı Beton Hayaletini Silme & Gerçek Sıvı Beton Dökümü (`DEC-03`, `#15`, `#24`)
- `Stage1TimberPlacementPreviewController.cs` içindeki eski `"Taze Beton Dökümü"` yeşil katı küp hayaletini **tamamen kaldır**.
- Tek elle taşınan `FreshConcreteBucket` ile `[RMB]` doğrudan `ViscousConcreteSlurrySystem` yükseklik-alanına **akışkan sıvı beton** döksün: kalıp içine dolsun (seviye yükselsin, `IronTampingRod` ile şişlensin, kürlenince katılaşsın), kalıpsız zemine yayvan birikinti olarak yayılsın.
- `[F2]` Betonarme canlı inşa akışında kolon/döşeme kalıbı kurulduktan sonra **gerçek sıvı dolum + kürlenme** görsel aşaması eklensin.

---

## Notlar
- **6 Dondurulmuş Sıvı Dosyası (`DEC-05`):** Hiçbir dalgada dokunulmayacaktır (`0 diff`).
- **Eski Kod Değiştirilmeden Önce:** Her dalgada ilgili semboller için `Tools/DevGuards/scan-legacy-conflicts.ps1 -Query "<sembol>"` zorunlu çalıştırılacaktır.

### `#26` — Ayarlarda Zorluk / Barışçıl (`Peaceful`) Modu Eksik ve `[F4]` Modunda Yaratıklar Barışçıl'ı Eziyor (`2026-12-29`)
- **Sorun:** Yeni UI Toolkit Ayarlar menüsünde (`SettingsPauseAndOverlaysView.cs` → Oynanış & HUD) ve `UserSettingsConfig.GameplayAndHudSettings` içinde `DifficultyPreset` / Barışçıl seçimi bulunmuyor. Ayrıca `Stage1CreatureSimulationBridge.cs:276` (`EvaluateShouldEngageHostilePure`), `[F4]` Yaratıcı mod aktifken `aggressionMultiplier <= 0.02f` değerini `1.0f` yaparak Barışçıl modu eziyor.
- **Hedef Çözüm:** `GameplayAndHudSettings.DifficultyPreset` (`0=Barışçıl..4=Kâbus`) eklenip UI Toolkit "Oynanış & HUD" sekmesinde canlı uygulanması, `[F4]` modunda `DifficultyPreset == 0` iken agresifliğin `0.0f` kalması ve canlı kovalamadaki yaratıkların anında `Patrol` durumuna düşürülmesi.
