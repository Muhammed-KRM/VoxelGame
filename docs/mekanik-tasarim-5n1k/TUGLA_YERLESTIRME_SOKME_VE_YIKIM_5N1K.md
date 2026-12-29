# Tuğla Yerleştirme, Taze Harçtan Geri Sökme, Üst Yük / Sıva Kilidi ve Balyoz / TNT Yıkım Zinciri — 5N1K Spesifikasyonu (`COMPLETE_SPEC`)

> [!IMPORTANT]
> **Çift-Ajanlı 5N1K Gerçekçilik, UX ve Kenar-Durum Tasarım Kapısı Onayı (Kural 11)**
> - **Ajan 1:** `5N1K Brick Mechanic Designer` (Tur 1 → v1, Tur 2 → v2, Tur 3 → v3)
> - **Ajan 2:** `Adversarial 5N1K Spec Interrogator` (Taze bağlamlı denetçi — 3 tur)
> - **Final Karar:** **`VERDICT: COMPLETE_SPEC`** (`2026-12-29`)
> - **Durum:** Kodlamaya hazır final algoritma dokümanı (henüz C# kodu değiştirilmemiştir).
> - **Uyum:** `DEC-01..DEC-05` uyumlu; 6 dondurulmuş akışkan dosyası **`0 diff`**, kararlı-durum GC **`0 B/kare`**, `[F2]` Genel Test Menüsü senaryoları dahil.

---

## 0. Mevcut Kod Doğrulaması & Tespit Edilen Kök Sorunlar

| Konu | Dosya & Satır | Mevcut Davranış / Düzeltilecek Kök Sorun |
|---|---|---|
| `[E]` serbest tuğla alma | `Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs:4603-4658` | `maxSpanM > 0.65f`, `HasDependentLoadedPieces`, `cure01 >= 0.15f` kontrol eder; `WallPlasterStage`, `PaintColorId`, `PlacedAtGameSec`, klan yetkisi ve `interiorCtrl` eksiktir. |
| **Başlangıç `cure01 = 0.25f` bug'ı** | `Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs:16689, 18535, 21249` | Her 3 Survival yerleştirme yolu `0.25f` ile başlatır; `0.25f >= 0.15f` olduğundan yeni konan tuğla **ilk saniyede bile `[E]` ile geri alınamaz!** **`0.02f` olarak düzeltilir.** |
| **`HasDependentLoadedPieces` eksik türler** | `Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs:4413-4518` | `MasonryBlock`, `ArchVoussoir`, `ArchKeystone`, `ConcreteElement`, `SteelHBeam` dalları yok; ayrıca `[E]` ve `[K]` `interiorCtrl` geçirmeli. |
| **`[K]` `Cure`-kör eski kâgir yolu** | `Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs:4527-4585` | `_pieceMortarType`, `_pieceCureRatio01`, `_wallPlasterStage`, `_piecePaintColorId` okumaz. Eski yol silinip A1/A2/B2/B3/B4/B5 ortak kapısına yönlendirilir (`DEC-04`). |
| **`IsCreativeCuringMode` bağlanmamış + tüm dünyayı taşlaştırma bug'ı** | `Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs:10828-10834` & `Stage1InteractivePlayController.cs:6226-6234` | `[F4]` 1 sn açılıp kapanırsa `StepStructuralMortarAndConcreteCuring` taze Survival parçalarını `1.0f` yapıp taşlaştırır; `[K]` Creative'de yere gerçek `WorldItem` spawn eder. İkisi de v3'te düzeltilir. |
| **`AdobeBrick` kütle uyuşmazlığı** | `PhysicalCarryState.cs:1125` vs `Stage1InteractivePlayController.cs:6220, 6567` | `3.80f` vs `5.0f` — **`AdobeBrickCanonicalMassKg = 3.80f`** olarak tekilleştirilir. |
| **`ToolMasonChisel` Sol vs Sağ Tık çakışması** | `Stage1InteractivePlayController.cs:15707-15724`, `Stage1RigidTimberBridge.cs:11704-11748` | Mevcut kod `isRightClick` bakmadan `TryApplyMasonChiselTrim` çağırır. v3: **Sol Tık = soy/kır/sök**, **Sağ Tık = taş yontma / pah / `ArchKeystone` kilidi**. |
| **El doluyken `[E]` yere düşürme fallback'i** | `Stage1InteractivePlayController.cs:6568-6571` | `DEC-02` gereği eski yere-düşürme fallback'i silinir; el/kılıf doluysa **B6** ile net uyarıyla reddedilir. |
| **Planlanan Yeni Eşyalar** | `Stage1VisualHotbarAndInventoryUi.cs:20-165` | `ToolSledgehammer` ve `DemolitionChargeTNT` enum'da henüz yok; eklenecektir. Mevcut: `ToolPickaxe (2)`, `ToolStoneHammer (36)`, `ToolTrowel (80)`, `ToolMasonChisel (83)`, `QuarryFeatherAndWedges (121)`. |
| **Harç, Sıva, Yağmur, Don & Ağ** | `UnifiedStructureTypes.cs:240-310`, `TimberStaticEquilibriumSolver.cs:439-540`, `StructureCollapseNetEvent.cs:16-30` | `Clay (120/300s)`, `Lime (240/600s)`, `Horasan (180/450s)`, `CobMud (90/180s)`, `RammedEarth (0/240s)`, `PortlandConcrete (90/300/600s)`, `WetCureThreshold=0.45f`. Sıva: ateşli `18s` / ateşsiz `54s`. `64 B` çökme paketi. |

---

## Bölüm 1: 5N1K Matrisi

- **Ne?**
  - **Tekil kâgir parçalar:** `MasonryBlock` (`FiredClayBrick`, `AdobeBrickBlock`, `CutAshlarStone`, `DressedMarbleBlock`, `StoneBrick`), `ArchVoussoir`, `ArchKeystone`.
  - **Şerit/prefab bloklar (`maxSpanM > 0.65m`):** `Drag2DMasonryWall` ve `CourseAssist` zaten tekil `0.38m / 0.44m` blok üretir. `> 0.65m` yalnızca birleştirilmiş prefab/eski yekpare blokları yakalar. Yeni bir sıra için `Ctrl+Z` (`LastPlacementBatchId`, `15.0s`) toplu geri alma desteklenir.
  - **Katmanlar:** `MortarType`, `CureRatio01 [0..1]`, `WallPlasterStage {0=Çıplak, 1=Yosun Takozu, 2=Islak Sıva, 3=Kuru Sıva, 4=Kireç Badana}`, `PaintColorId [0..8]`, `PieceEnvDamageFlags` (`FrostCracked`, `FireScorched`, `PlacementXpGranted`, `IsReclaimed`, `IsCreativePlaced`, `WasRainWashedBelow015`, `LegacySaveMigrated`).
- **Neden?**
  - Yanlış konan taze tuğlanın ilk saniyelerde cezasız düzeltilebilmesi; priz/sıva/üst yük aldığında elle çekmenin engellenip doğru alete yönlendirilmesi; **sıfır softlock, sıfır dupe, sıfır yüzen blok** ve gerçekçi balyoz/TNT yıkımı.
- **Nasıl?**
  - **Tek Raycast (`DEC-01`):** Tüm işlemler yalnızca `GetCentralCrosshairRay()`.
  - **Tek Menzil Standardı:** **`[E] = 4.2m`**, **`[K] = 4.8m`**, **`Alet (Sol/Sağ Tık) = 4.8m`**.
  - **Kesin `[E]` Öncelik Sırası:** `1) TNT Fitil Söndür (ilk 2.5s) → 2) Kapı/Sandık/Ocak (interiorCtrl) → 3) Palet/BrickHod/Harç Teknesi/İstasyon → 4) A1 Taze Harçtan/Serbest Tekil Tuğla Geri Al → 5) Yerdeki LooseItem Al`.
  - **Tuş Ayrımı:**
    - `ToolMasonChisel (83)`: **Sol Tık** = soy/sök/kır · **Sağ Tık** = `TryApplyMasonChiselTrim` (taş yontma / pah / kilit taşı).
    - `ToolTrowel (80)`: **Sol Tık** = yosun (`1`) / ıslak sıva (`2`) kazıma, taze boya (`<= 10.0s`) silme · **Sağ Tık** = sıva/boya/ör + çatlak/yanık tamiri (`A12`, `1` harç şarjı).
    - `ToolStoneHammer (36)` / `ToolPickaxe (2)` / `ToolSledgehammer`: **Sol Tık** = katman soyma veya blok/kolon kırma.
- **Ne Zaman?**
  - **Saat Kaynağı:** `GameSimSec` (pause'da donar!). Güvenlik clamp'i: `if (placedAt > now) placedAt = now; elapsed = Mathf.Max(0f, now - placedAt);`.
  - **Survival Başlangıç Kürü:** `MasonryInitialPlacementCureSurvival = 0.02f`.
  - **İki Koşul Birlikte:** `CureRatio01 < 0.15f` **fiziksel priz durumunu** (sıcaklık/fırın/yağmur); `elapsed <= FreshUndoSec` **gerçek zamanlı UX penceresini** (soğukta sonsuza dek elle çekmeyi önler) yakalar.
  - **`FreshUndoSec[mortar]`:** `None = ∞`, `CobMud = 15.0s`, `Clay = 18.0s`, `Horasan = 20.0s`, `Lime = 30.0s`, `RammedEarthCompact = 20.0s` (sadece `!IsCompactedOrCured`), `PortlandConcrete = 15.0s`.
  - **İstisna:** Açık yağmur yıkamasıyla `Cure < 0.15f` seviyesine inen blok (`WasRainWashedBelow015`, `!LegacySaveMigrated`) yüksüz/sıvasızsa `[E]` ile kurtarılabilir.
  - **Yarı-Taze Pencere (`Cure < 0.45f` ve `Cure >= 0.15f || elapsed > FreshUndoSec`):** `[K]` + elde `ToolTrowel` veya `ToolMasonChisel` ile %100 blok iadesi (`0` harç).
  - **Kalıcı Priz Kilidi (`Cure >= 0.45f`):** `[E]` ve `[K]` kilitli; yalnızca keski/çekiç/kazma/balyoz/TNT.
  - **Taze Boya Silme:** `10.0s` in-memory `PaintedAtGameSec` (Save/Load sonrası `0f` = kuru/kilitli).
- **Nerede?**
  - Zemin, duvar, kolon, kemer, üst kat, açık/kapalı (branda/çatı altı), klan sınırı içi/dışı.
- **Kim / Hangi Aletle?**
  - Çıplak el / iki el (`[E]/[K]`), `ToolTrowel (80)`, `ToolMasonChisel (83)`, `ToolStoneHammer (36)`, `ToolPickaxe (2)`, `ToolSledgehammer` (YENİ), `DemolitionChargeTNT` (YENİ), kuşatma silahları, `[F4]` Yaratıcı Mod.

---

## Bölüm 2: İki Zorunlu Karar Tablosu

### Tablo A — Neler Yapılabilir?

| # | Aksiyon | Ön Koşullar | Zaman / Eşik | Gerekli Alet / El | Fiziksel / Görsel / Ses Sonucu | HUD / Toast Geri Bildirimi |
|---|---|---|---|---|---|---|
| A1 | **Taze Harçlı / Serbest / Yağmurda Gevşemiş Bloğu Geri Al** | `Kind ∈ {MasonryBlock, ArchVoussoir, ArchKeystone}`, `maxSpan <= 0.65m`, yüksüz (`!HasDependent`, `interiorCtrl` dahil), `Stage == 0`, `Paint == 0`, `!LegacySaveMigrated`, klan yetkili, elde yer var (`DEC-02`) | `Mortar == None` (∞) **VEYA** (`!IsCompactedOrCured` VE `Cure < 0.15f` VE (`elapsed <= FreshUndoSec` **VEYA** `WasRainWashedBelow015`)) | `[E]` veya `[K]` | Blok atomik silinir, `BreakAllBondsForPiece`, `ReevaluateStaticEquilibrium`; **%100 blok iki ele alınır** (`0` harç iadesi, `0` XP) | `"🧱 [E] Blok geri alındı (%100 blok, harç kayıp)."` |
| A1b | **Yeni Sırayı Toplu Geri Al (Batch-Undo)** | `!_blueprintPlannerCtrl.IsDrawingModeActive`; `LastPlacementBatchId` içindeki **HER** blok tek tek `A1` şartlarını sağlar; iade hedefi `SitePile`/`BrickHod` ise menzil **`<= 8.0m`** (`Save/Load` sonrası `LastPlacementBatchId = 0`) | `elapsed <= 15.0s` | `Ctrl+Z` | Atomik toplu silme; kapasite yetmiyorsa veya 1 blok bile ihlal ederse **hiçbiri** alınmaz. `0` harç iadesi | `"↩️ Son tuğla sırası ({n} blok) geri alındı."` |
| A2 | **Yarı-Taze Harçtan Dikkatli Söküm** | Tekil blok, yüksüz, `Stage == 0`, `Paint == 0`, `!IsCompactedOrCured`, `!LegacySaveMigrated`, klan yetkili, `DEC-02` el/kılıf kuralı | `Cure < 0.45f` VE (`Cure >= 0.15f` **VEYA** `elapsed > FreshUndoSec`) | `[K]` + `ToolTrowel` veya `ToolMasonChisel` | Derz kazıma sesi + toz; **%100 blok iadesi, `0` harç**. `AshlarBlock`/iki el gerekirse alet otomatik kılıfa alınır; iki el başka eşyayla doluysa **B6** | `"🧰 Derz kazınarak blok sağlam söküldü (harç iade edilmedi)."` |
| A3 | **Yosun / Islak Sıva Kazıma (`Stage 1 / 2`)** | `WallPlasterStage ∈ {1, 2}`, klan yetkili | `Stage=1` her zaman; `Stage=2` kurumadan | `ToolTrowel` Sol Tık | `Stage -> 0`, `Cure01 = 0`, (`Stage=2` → `_wetPlasterCount--`). **İade:** `Stage=1` `%50` `SplitMix32` yosun; `Stage=2` oyuncu-başı `_playerPartialClayScrapAcc` (`2`'de `1 CobMudBall`; Creative'de artmaz!) | `"🪣 Islak sıva/yosun kazındı!"` |
| A4 | **Kuru Sıva / Badana / Boya Kazıma** | `WallPlasterStage ∈ {3, 4}` veya `PaintColorId > 0`, klan yetkili | Taze boya (`<= 10.0s`, in-memory `PaintedAtGameSec`): Mala ile silinir. Kuru: her zaman | `Alet × Stage × Paint` matrisi | Önce `Paint -> 0`, sonra `4 -> 3 -> 0` (Balyozda `3 -> 0`). **`0` malzeme iadesi** | `"⚒️ Katman soyuldu ({kalanKatman})."` |
| A5 | **Priz Almış Bloğu Keskiyle Sökme** | `Cure >= 0.45f`, `Stage == 0`, `Paint == 0`, klan yetkili | Tuğla `2`, Kerpiç `2`, Taş `3`, Horasan Taş `4` vuruş (`FireScorched ×0.85`) | `ToolMasonChisel` + Sol Tık | `SplitMix32(WorldSeed ^ pid ^ (matId << 16))`: Tuğla/Taş **`%75` sağlam / `%25` moloz**, Kerpiç **`%50 / %50`** (`FrostCracked`/`FireScorched` → tek taban **`×0.50`**!) | `"⚒️ Keskiyle blok söküldü ({sonuc})."` |
| A6 | **Blok / Şerit Kırma (Çekiç / Kazma)** | Herhangi durum, klan yetkili (taşıyıcıda uyarı verir, durmazsa kırar — softlock yok!) | Bölüm 5.2 tablosuna göre | `ToolStoneHammer (36)` / `ToolPickaxe (2)` | Katman varsa önce katman soyulur; sonra `Damage01 += dmgStep`. İade: **`%25` sağlam (Kerpiç `%0`), `%50` moloz, `%25` toz** | `"⛏️ Blok kırılıyor (%{pct})!"` |
| A7 | **Balyozla Ağır Duvar / Kolon Kırma (YENİ)** | Klan yetkili, `ToolSledgehammer` | Yüksüz: `1` tık (`Stage 0`). **Taşıyıcı/kolon/kemer:** `Stage/Paint/Damage01` değişmeden **1. tık = `0` mutasyon + `3.0s` onay penceresi**, 2. tık kırar (`Shift+Sol Tık` anında!) | `ToolSledgehammer` + Sol Tık | `35ms` hit-stop, `28m` AI duyma; **`%0` sağlam, `%60` moloz**; `BreakAllBondsForPiece` + `ReevaluateStaticEquilibrium` | 1. tık: `"⚠️ TAŞIYICI KOLON! 3.0 sn içinde tekrar vurursan çöker!"` |
| A8 | **TNT / Kuşatma Yıkımı** | Klan dışı veya `IsSiegeBreachWindowActive == true` | Fitil **`3.0s`** (ilk `2.5s` `[E]` söndürme: **sahip/klandaş = `1` TNT iade**, **düşman = imha / `0` iade**) | `DemolitionChargeTNT` / Mancınık / Top | `CoreBlastRadius = 4.5m`, `ShockwaveRadius = 6.5m`, LOS duvar arkası **`0.35×`**, zincir TNT **`0.25s`**, fitile darbe **`-0.20s`** (min `0.05s`). Maks **`12`** birleştirilmiş moloz yığını (`2×2m`; taşan **en yakın yığına eklenir**!). **`%0` sağlam, `%35` moloz** | `"💣 Fitil yanıyor ({kalan:0.1}s) — [E] Söndür"` |
| A9 | **Üst Yük Kalkınca Kilidin Açılması** | Üstteki tüm bağımlı blok/kiriş/mobilya kalktı (`HasDependent == false`), `Stage == 0`, `Paint == 0` | `A1` veya `A2` penceresi hâlâ geçerliyse | `[E]` veya `[K]` | `A`'nın kendi `Cure`, `PlacedAt`, `Stage` ve alt bağları korunarak tekrar alınabilir olur | `"✅ Üst yük kaldırıldı — blok tekrar sökülebilir."` |
| A10 | **Çökme Uyarısından Kurtarma (`Warning1500ms`)** | `CollapseState == Warning1500ms` (`eta >= 1.0`) | **`1.5s`** (`CollapseRuleMode.Esnek`: `3.0s`) | `ShoringProp` (dikme) | `ReevaluateStaticEquilibrium` → `eta < 1.0` ise uyarı iptal (`RescuedFromWarning`) | `"🛡️ Yapı desteklendi — çökme engellendi!"` |
| A11 | **`[F4]` Yaratıcı Mod Hızlı İşlem** | `_holsterCtrl.IsCreativeMode == true` | Anında (`IsCreativePlaced` bit4!) | Herhangi el/alet | Yüksüzde tek tık, taşıyıcıda `3.0s` 2 tık / `Shift+Sol Tık`; **çökme simülasyonu açık!** Her durumda **`0` drop, `0` XP**. Survival taze blokları taşlaştırılmaz! | `"✨ [F4] Yaratıcı: Blok kaldırıldı (drop=0)."` |
| A12 | **Don Çatlağı / Yanık Tamiri** | `FrostCracked` veya `FireScorched` (`Stage == 0`), klan yetkili | Her zaman | `ToolTrowel` + `MortarBucket`/`CobMudBall` + Sağ Tık | Blok başına **`1` harç şarjı** tüketir (`1` kova = `4` tamir); `FrostCracked` ve `FireScorched` temizlenir | `"🧰 Derz tamir edildi — hasar bayrakları giderildi."` |

### Tablo B — Neler Yapılamaz?

| # | Engellenen Aksiyon | Engel / Kilit Koşulu | Gerekçe | Alternatif Geçerli Yol | HUD / Toast Uyarı Mesajı |
|---|---|---|---|---|---|
| B1 | `[E]` ile Örülmüş Şerit Çekme | `maxSpanM > 0.65m` | Geniş şerit tek elle çekilemez | Yeni sıradaysa `15s` `Ctrl+Z` (A1b); değilse Keski/Çekiç/Balyoz/TNT | `"🔒 Örülmüş duvar şeridi [E] ile çekilemez!"` |
| B2 | `[E]` / `[K]` ile Yüklü / Kemer İtmeli Blok Sökme | `HasDependentLoadedPieces(idx, interiorCtrl) == true` | Yüzen blok/kaza yıkımı önleme | Önce üst/yan yükü sökün veya Keski/Çekiç/Balyoz/TNT | `"🔒 Üzerinde {depCount} yük ({depKind}) varken sökülemez!"` |
| B3 | `[E]` / Çıplak `[K]` ile Süre Aşımı / Priz Almış Blok Sökme | `Mortar != None && !WasRainWashedBelow015 && (Cure >= 0.15f \|\| elapsed > FreshUndoSec)` veya `LegacySaveMigrated` | Harç sertleşti / süre doldu / eski kayıt | `<0.45`: Mala/Keski + `[K]`. `>=0.45`: Keski/Çekiç/Balyoz/TNT | `"🔒 Taze harç süresi doldu (%{pct}) — {oneri} kullanın."` |
| B4 | `[E]` / `[K]` ile Yosunlu / Sıvalı / Badanalı / Boyalı Blok Sökme | `WallPlasterStage >= 1 \|\| PaintColorId > 0` (`Mortar == None` dahil!) | Katman derzi örter | `Stage 1/2`: Mala Sol Tık; `Stage 3/4` & kuru boya: Keski/Çekiç Sol Tık | `"🔒 {katmanAdi} varken sökülemez! Önce {aletAdi} ile soyun."` |
| B5 | `[E]` / `[K]` ile Sıkıştırılmış Toprağı Çekme | `Mortar == RammedEarthCompact && IsCompactedOrCured` | Taşlaşmış toprak | Kazma / Çekiç / Balyoz / TNT | `"🔒 Sıkıştırılmış toprak elle çekilemez!"` |
| B6 | El / Kılıf Kapasitesi Doluyken `[E]` / `[K]` (`DEC-02`) | `CarryCore.CanAcceptUnit == false` | Yere-düşürme fallback'i **YASAK** | `[G]` bırak veya `BrickHod`/palete boşalt | `"⚠️ İki elin dolu ({count}/{max})!"` |
| B7 | Başkasının Klanında Müdahale | `OwnerClanId != 0 && !yetkili && !IsSiegeBreachWindowActive` | Klan mülkiyeti & grief önleme | Klan izni veya `SiegeBreachWindow` | `"🛡️ Bu yapı Klan #{owner} koruması altında!"` |
| B8 | Düşman TNT'sini Defuse Edip Çalma | Başka oyuncuya / düşman klana ait aktif TNT | TNT dupe/çalma önleme | `[E]` söndür → **imha (`0` iade)** | `"🧯 Düşman TNT fitili söndürüldü ve imha edildi!"` |
| B9 | `RecentXpCellRing` Cooldown / `IsCreativePlaced` XP/Drop | Aynı `1m` hücre+malzeme `120.0s` içi XP / `IsCreativePlaced` (bit4) | Sonsuz XP / Creative dupe önleme | Yok (tasarım kuralı) | (Sessiz; ödül verilmez) |
| B10 | Harçsız Üst Üste Yığma (Survival) | `!creative && !hasMortar && stackingOnMasonryPiece` | Harçsız duvar düşer | `MortarBucket` / Harç Teknesi kullan | `"⚠️ Harçsız tuğla/taş üst üste tutunamaz!"` |
| B11 | Eşzamanlı Çift Sökme / Çift Vuruş | `pieceRemoved[idx] == 1` veya `PendingActionLockTick == currentTick` | Çok oyunculu dupe önleme | İstemci güncel delta alır | `"⚠️ Bu blok az önce başka biri tarafından değiştirildi."` |
| B12 | `ToolSledgehammer` ile Onaysız Taşıyıcı Mutasyonu | `HasDependentLoadedPieces == true` ve onay penceresi kapalı | Kaza sonucu ev çökertme önleme | `3.0s` içinde 2. tık veya `Shift+Sol Tık` | `"⚠️ TAŞIYICI KOLON! 3.0 sn içinde tekrar vurursan çöker!"` |

### Zorunlu `Alet × Stage {0..4} × Paint {0, >0}` Tam Aksiyon Matrisi (Sol Tık)

| Alet (Sol Tık) | `Stage 0` (Çıplak) | `Stage 1` (Yosun) | `Stage 2` (Islak Sıva) | `Stage 3` (Kuru Sıva) | `Stage 4` (Badana) | `Paint > 0` (Öncelikli!) |
|---|---|---|---|---|---|---|
| `ToolTrowel (80)` | Uyarı (`Sağ Tık` = `A12` tamir) | `1 -> 0` (%50 yosun) | `2 -> 0` (oyuncu-başı `2`'de `1 CobMudBall`) | Uyarı (`Keski/Çekiç`) | Uyarı (`Keski/Çekiç`) | `<= 10s`: `Paint -> 0` (`0` iade); `> 10s`/SaveLoad: `0` etki + uyarı |
| `ToolMasonChisel (83)` | `Damage01 += step` (`A5`) | `1 -> 0` (`0` iade) | `2 -> 0` (`0` iade) | `3 -> 0` (`0` iade) | `4 -> 3` (`0` iade) | `Paint -> 0` (`Stage` korunur, `0` iade) |
| `ToolStoneHammer (36)` | `Damage01 += step` (`A6`) | `1 -> 0` (`0` iade) | `2 -> 0` (`0` iade) | `3 -> 0` (`0` iade) | `4 -> 3` (`0` iade) | `Paint -> 0` (`0` iade) |
| `ToolPickaxe (2)` | `Damage01 += step` (`A6`) | `1 -> 0` (`0` iade) | `2 -> 0` (`0` iade) | `3 -> 0` (`0` iade) | `4 -> 3` (`0` iade) | `Paint -> 0` (`0` iade) |
| `ToolSledgehammer` (YENİ) | `Damage01 += step` (`A7`, 2 tık onay!) | `1 -> 0` + `Damage01 += 0.50f`* | `2 -> 0` + `Damage01 += 0.50f`* | `3 -> 0` + `Damage01 += 0.50f`* | `4 -> 0` (`0` iade) | `Paint -> 0` + **`4->3`, `3->0` (ASLA `3->2`!), `2->0`, `1->0`*** |

*\*Taşıyıcı blokta **ilk tıkta hiçbir mutasyon (`Paint`/`Stage`/`Damage01`) olmaz**; yalnızca `3.0s` onay penceresi (`B12`) açılır!*

---

## Bölüm 3: Durum Makinesi

```mermaid
stateDiagram-v2
    [*] --> LooseItem: Uretim / Drop
    LooseItem --> DryFalling: Survival harcsiz ust uste / desteksiz
    DryFalling --> LooseItem: h <= 2.55m ve phi < 0.45
    DryFalling --> BrokenRubble: phi >= 0.45

    LooseItem --> FreshMortar: Harcli yerlesim (Cure=0.02, PlacedAt=GameSimSec)
    FreshMortar --> LooseItem: [E]/[K] A1 veya Ctrl+Z A1b (15s)
    FreshMortar --> SemiCured: t > FreshUndo VEYA 0.15 <= Cure < 0.45
    FreshMortar --> LoadedLocked: Ust/kemer/mobilya yuku bindi
    FreshMortar --> CoatedLocked: Stage >= 1 veya Paint > 0

    LoadedLocked --> FreshMortar: Yuk kalkti (A1 uygun)
    LoadedLocked --> SemiCured: Yuk kalkti (A2 uygun)
    LoadedLocked --> CuredLocked: Yuk kalkti (Cure >= 0.45)

    SemiCured --> LooseItem: [K] + Mala/Keski (A2, %100 blok, 0 harc)
    SemiCured --> FreshMortar: Yagmur yikamasi (Cure < 0.15, bit5=1)
    SemiCured --> CuredLocked: Cure >= 0.45 (bit5=0)
    SemiCured --> CoatedLocked: Stage >= 1 veya Paint > 0

    CoatedLocked --> FreshMortar: Katman soyuldu (Stage=0, Paint=0) + A1 uygun
    CoatedLocked --> SemiCured: Katman soyuldu + A2 uygun
    CoatedLocked --> CuredLocked: Katman soyuldu + Cure >= 0.45

    CuredLocked --> ChiselDismantle: ToolMasonChisel Sol Tik
    CuredLocked --> HeavyDamage: Cekic/Kazma/Balyoz Sol Tik
    ChiselDismantle --> LooseItem: Damage>=1 (%50-%75 saglam + moloz)
    HeavyDamage --> BrokenRubble: Damage>=1 (%0-%25 saglam + moloz)

    FreshMortar --> Warning1500ms: Alt destek gitti (eta>=1.0)
    SemiCured --> Warning1500ms: Alt destek gitti (eta>=1.0)
    CuredLocked --> Warning1500ms: Kolon/TNT (eta>=1.0)
    Warning1500ms --> CuredLocked: 1.5s icinde ShoringProp (RescuedFromWarning)
    Warning1500ms --> DynamicCollapse: 1.5s doldu (d_geo==65535 -> 0.0s!)
    DynamicCollapse --> BrokenRubble: Carpma (phi >= 0.45)
    DynamicCollapse --> LooseItem: Dusuk dusus (phi < 0.45)
    BrokenRubble --> [*]
```

---

## Bölüm 4: Çapraz Sistem Etkileşim Matrisi (9 Sistem)

1. **Yapısal Yük, Kemer, Lento & Çökme:** `HasDependentLoadedPieces(idx, out depCount, out sampleKind, interiorCtrl)` tüm yapı türlerini (`MasonryBlock`, `ArchVoussoir`, `ArchKeystone`, `ConcreteElement`, `SteelHBeam`), mobilya üst yükünü, kemer yan basınç bağını (`|dx/dz| <= he + 0.08m`) ve desteksiz konsol çıkıntıyı denetler. `B` sökülünce `A`'nın alanları korunur. Lento/kasa kırılınca `NotifySupportPieceBroken` + `OnSupportingMasonryRemoved` kapıyı düşürür. `Warning1500ms` içinde `ShoringProp` konunca çökme iptal edilir.
2. **Balyoz / Keski / TNT / Kuşatma:** Hiçbir kilit kırma aletlerini durduramaz. TNT: `CoreBlastRadius = 4.5m`, `ShockwaveRadius = 6.5m`, LOS occlusion **`0.35×`**, zincirleme **`0.25s`**, fitile darbe **`-0.20s`** (min `0.05s`), zemin krateri (toprak `<= 1.0m`, sert kaya/beton `<= 0.35m`), maks **`12`** birleştirilmiş `2×2m` moloz yığını (taşan **en yakın yığına `Quantity` olarak eklenir**!).
3. **Sıva / Badana / Boya / Yosun:** `_wetPlasterCount` sayacı **hem kazımada, hem `MarkPieceRemovedAndCleanupVisual`'da, hem de yağmur `Stage 2 -> 0` yıkamasında** azaltılır. `Stage == 4 && Paint > 0` → `Paint -> 0`, `4 -> 3`, `3 -> 0`, blok hasarı.
4. **Hava Durumu / Yağmur / Don / Ateş:** `Clay` (`rain>=0.35 && cure<0.85`), `CobMud` (`rain>=0.30 && cure<0.90`), `Lime` (`cure<0.45 && rain>=0.45`, **`>=0.45` asla yıkanmaz!**), `RammedEarthCompact` (`cure<0.50 && rain>=0.65`), `Horasan/Portland` bağışık. `Stage=2` ıslak sıva yağmurda `0.10×` kurur ve `rain>=0.45`'te yıkanır (`Stage->0`), arkasındaki harç `%50` yavaş yıkanır (`Stage>=3` tam korur). `FrostCracked` + `FireScorched` ikisi birden varsa sağlam iade **`×0.50` tek taban** (stack `0.25` olmaz!), ancak `FireScorched` vuruş direnci **`×0.85`** uygulanır.
5. **Fiziksel Ağırlık & Taşıma (`DEC-02`):** `FiredBrick = 3.20 kg`, `AdobeBrick = 3.80 kg`, `AshlarBlock = 36.0 kg`. Çıplak el Tuğla/Kerpiç maks `4`, Kesme Taş `1`, `BrickHod` maks `12` / `3`. El/kılıf doluysa **B6** (yere düşürme fallback'i silinir).
6. **Klan Yetkisi / PvP / Anti-Exploit:**
   - Barışçıl Mod (`DifficultyPreset == 0`) yaratık baskınını kapatır; PvP/kuşatma `PvpRuleMode` + `IsSiegeBreachWindowActive` ile yönetilir.
   - `SplitMix32(WorldSeed ^ pid ^ ((uint)matId << 16))` tahmin edilemez deterministik iade.
   - Oyuncu başına `Save/Load`'a dahil `_playerPartialClayScrapAcc` (`isCreative` iken artmaz).
   - Oyuncu başına sabit **`64` girişlik `RecentXpCellRing`** (`1m` hücre + `matId`, **`120.0s`** cooldown; `SplitMix32` ile karıştırılmış 32/64-bit anahtar — büyük dünya koordinatlarında XOR çakışması önlenir!).
   - TNT Defuse: sahip/klandaş = `1` TNT iade; düşman = imha (`0` TNT iade).
7. **Survival vs `[F4]` Yaratıcı Mod:** `IsCreativeCuringMode` senkronize edilir; taze Survival blokları taşlaştırılmaz (`IsCreativePlaced` bit4 sadece Creative bloklara basılır). Creative'de tüm sökme/kırma/kazıma `0` drop, `0` XP; taşıyıcıda 2 tık / `Shift+Sol Tık` onayı; gerçek çökme açık!
8. **Save / Load (`BinaryFormatVersion = 6`, v1..v5 geriye uyumlu):** `PlacedAtGameSec` (`4 B`), `OwnerClanOrPlayerId` (`4 B`, v5 göçünde en yakın klan sınırından miras), `EnvDamageFlags` (`1 B`, v5 göçünde `LegacySaveMigrated`), oyuncu `PartialClayScrapAcc` + `RecentXpCellRing`. `PaintedAtGameSec` in-memory (load sonrası `0f` = kuru). `LastPlacementBatchId` load sonrası `0`. Aktif TNT load'da pasif `LooseItem`.
9. **Çok Oyunculu (Server-Authoritative):** İstemci `MasonryActionRequest` gönderir; sunucu tüm kapıları ve `PendingActionLockTick`'i tek başına doğrular. Çoklu yıkımda mevcut `64 B` `StructureCollapseNetEvent` yayınlanır.

---

## Bölüm 5: Kodlanabilir Sabitler & Yapı Elemanı Hasar Tablosu

```csharp
public const float MasonryInitialPlacementCureSurvival = 0.02f;
public const float MasonryBareHandUndoMaxCure          = 0.15f;
public const float MasonrySemiCuredMaxCure             = MortarConstants.WetCureThreshold; // 0.45f
public const float MasonryMaxSinglePickupSpanM         = 0.65f;
public const float MasonryInteractRangeEM              = 4.2f;
public const float MasonryInteractRangeKAndToolM       = 4.8f;
public const float MasonryBatchUndoWindowSec           = 15.0f;
public const float MasonryBatchUndoPileMaxRangeM       = 8.0f;
public const float MasonryFreshPaintWipeWindowSec      = 10.0f;
public const float MasonryPlacementXpCellCooldownSec   = 120.0f;
public const int   MasonryRecentXpCellRingCapacity     = 64;
public const float SledgehammerBearerConfirmWindowSec  = 3.0f;
public const float AdobeBrickCanonicalMassKg           = 3.80f;
public const float TntCoreBlastRadiusM                 = 4.5f;
public const float TntShockwaveRadiusM                 = 6.5f;
public const float TntFuseSeconds                      = 3.0f;
public const float TntDefuseCutoffSeconds              = 2.5f;
public const float TntChainDelaySeconds                = 0.25f;
public const float TntFuseHitShortenSeconds            = 0.20f;
public const float TntOcclusionDamageMultiplier        = 0.35f;
public const int   TntMaxMergedRubblePilesPerBlast     = 12;
public const float TntRubbleMergeCellMeters            = 2.0f;

[Flags]
public enum PieceEnvDamageFlags : byte
{
    None                  = 0,
    FrostCracked          = 1 << 0,
    FireScorched          = 1 << 1,
    PlacementXpGranted    = 1 << 2,
    IsReclaimed           = 1 << 3,
    IsCreativePlaced      = 1 << 4,
    WasRainWashedBelow015 = 1 << 5,
    LegacySaveMigrated    = 1 << 6
}
```

### Tüm Yapı Elemanları `Alet × Vuruş × İade` Tablosu

| Yapı Elemanı | `ToolMasonChisel` | `ToolStoneHammer` | `ToolPickaxe` | `ToolSledgehammer` | `ToolAxe` | `TNT (Core 4.5m)` | Not / Özel İade |
|---|---|---|---|---|---|---|---|
| Pişmiş Tuğla | `2` (`%75 / %25`) | `3` (`%25 / %50`) | `3` (`%25 / %50`) | `1` (`%0 / %60`) | `4` (`%0 / %50`) | `1` (`%0 / %35`) | Keski yüksek sağlam |
| Kerpiç | `2` (`%50 / %50`) | `2` (`%0 / %50`) | `2` (`%0 / %50`) | `1` (`%0 / %60`) | `3` (`%0 / %50`) | `1` (`%0 / %35`) | Kırılgan |
| Kesme Taş / Kemer | `3` (`%75 / %25`) | `5` (`%25 / %50`) | `4` (`%25 / %50`) | `2` (`%0 / %60`) | `8` (`%0 / %40`) | `1` (`%0 / %35`) | `Horasan`: Keski `4`, Çekiç `7`, Balyoz `3` |
| Betonarme Kolon | `10` (çentik) | `9` (`%0 / %60`) | `7` (`%0 / %60`) | `5` (`%0 / %65`) | `14` (`%0 / %35`) | `2` (`%0 / %40`) | Moloz + `0-1` hurda çelik |
| Betonarme Kiriş | `9` | `8` | `6` | `4` | `12` | `1` | Moloz + `0-1` hurda çelik |
| Betonarme Tabliye | `12` | `10` | `8` | `5` | `16` | `2` | Moloz |
| Çelik H-Kolon | Etkisiz | `12` (`%25` hurda) | `10` (`%25`) | `6` (`%50` çelik) | Etkisiz | `2` (`%50` eğik) | `BlacksmithBoxSpanner` `%100` sağlam! |
| Çelik Kiriş | Etkisiz | `10` | `8` | `5` | Etkisiz | `2` | Cıvata sökme `%100` sağlam |
| Çelik Trapez Sac | Etkisiz | `5` | `4` | `2` | Etkisiz | `1` | Cıvata sökme `%100` sağlam |
| Ahşap Direk / Kiriş | `8` (`%25` odun) | `6` (`%50`) | `5` (`%50`) | `3` (`%0 / %50`) | **`3`** (`%100` odun) | `1` (`%0 / %35`) | `ToolAxe` kanonik |

### `[F2]` Genel Test Menüsü Senaryoları (Kural 7)
1. `Masonry_FreshUndoVsExpired`
2. `Masonry_LoadLockAndPlasterStack`
3. `Masonry_SledgeAndTntCollapse`
4. `Masonry_CreativeVsSurvivalIntegrity`

---

## Bölüm 6: Ajan 2 Acımasız Sorgulama & Çözüm Günlüğü (3 Tur)

| Tur | Karar | Yakalanan Başlıca Bulgular | Çözüm |
|---|---|---|---|
| **Tur 1** | `INCOMPLETE` | **7 iç çelişki** (`Ç-01..Ç-07`) + **22 senaryo/istismar açığı** (`S1.1..S7.5`): `[F4]` 1 sn aç-kapa tüm dünyayı taşlaştırma bug'ı, `[K]` Creative `WorldItem` spawn'ı, `ToolMasonChisel` Sol Tık çakışması, `PieceId % 4` `%100` iade exploit'i, balyoz tek tıkta uyarısız çökme, `Stage == 2` ıslak sıfaya diğer aletlerin belirsizliği, kemer yatay itme bağı, `v5 -> v6` klan sahipliği göçü. | v2'de tamamı sayısal eşiklerle kapatıldı. |
| **Tur 2** | `INCOMPLETE` | **6 cerrahi açık** (`V2-1..V2-6`): balyozla boyalı kuru sıvada `Stage 3 -> 2` ıslak çamura dönme exploit'i, `IsReclaimed` item katmanında sıfırlanıp XP farmı açılması, `PaintedAtGameSec` Save/Load eksikliği, dost vs düşman TNT defuse iadesi, `Ctrl+Z` `8.0m` menzil kilidi & Blueprint çakışması, `v5 -> v6` `GameSimSec == 0` kenar durumu & `_wetPlasterCount` yağmur senkronu. | v3'te `Stage 3 -> 0`, `64` girişlik `RecentXpCellRing` (`120s`, `SplitMix32` anahtarlı!), `!LegacySaveMigrated`, sahip/düşman defuse ayrımı, `A12` ID düzeltmesi ve `_wetPlasterCount--` ile kapatıldı. |
| **Tur 3** | **`COMPLETE_SPEC`** | 7 saldırı kategorisi, 0 iç çelişki, 0 `0-GC` / `DEC-01..DEC-05` ihlali. | Kodlamaya hazır! *(Uygulama notu: `RecentXpCellRing` anahtarı için düz XOR yerine `SplitMix32` ile karıştırılmış `(cx, cy, cz, matId)` anahtarı kullanılacak.)* |
