# DOK2 — Mevcut Kod Debug ve Akış Raporu: Dağınık Hardcoded Enum/Switch Zincirleri, Fizik Bypass'ları ve Topoloji Açıkları

> **Üst Navigasyon (4'lü Geliştirme Dokümanı Seti):**
> - **DOK1:** [`DOK1_HEDEF_VE_GEREKSINIMLER.md`](./DOK1_HEDEF_VE_GEREKSINIMLER.md) — Vizyon, Değişmez Çekirdek Kuralları (`INV-01..06`), `11` Evrensel Ürün Kartı Şeması ve `[F8]` Stüdyo
> - **DOK2 (Aktif):** [`DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md`](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) — Mevcut Dağınık Enum/Switch Envanteri, Bloomery Topoloji Açığı, `[B]`/`[N]` Plan Kısıtları ve Fizik/Kayıt Bypass Analizi
> - **DOK3:** [`DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md`](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) — Endüstri Araştırması (Vintage Story, Minecraft DataPack, Factorio, Luanti/Minetest, Garry's Mod)
> - **DOK4:** [`DOK4_ADIM_ADIM_GELISTIRME_PLANI.md`](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md) — Faz M1..M7 Uygulama Planı, Veri Yapıları ve Doğrulama Matrisi
> - **Kardeş Çekirdek Dokümanı:** [`Evrensel Fizik DOK1`](../evrensel-fizik-ve-sabitleme/DOK1_HEDEF_VE_GEREKSINIMLER.md) — Evrensel Rijit Fizik, `3D SAT` Çakışma Engeli ve Çoklu Sabitleme Sözleşmesi

---

## 1. Yönetici Özeti: Mevcut Mimaride "1 Yeni Eşya = ~8 Dosyada Kod Değişikliği" Sorunu

Mevcut Stratocraft kod tabanı yüksek performanslı (`0 B/frame` GC) alt sistemlere sahip olsa da içerik tanımları tamamen **derleme zamanı sabit `enum` ve dev `switch` bloklarına** gömülmüştür. Doğrudan kod incelemesinde tekil eşya, blok, yapı ve canlı tanımlarının **8+ çekirdek C# dosyasına** parçalandığı doğrulanmıştır:

| Dosya | Toplam Satır | `switch` Bloğu Sayısı | Tuttuğu Hardcoded Tanım / Sorumluluk |
| :--- | :---: | :---: | :--- |
| [`Stage1VisualHotbarAndInventoryUi.cs`](../../Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs) | `7,141` | `52` | `InventoryItemKind` (`byte` `0..115`, `#L17-L139`), `MapToPhysicalArchetype` (`#L166-L235`), `TryMapSwordKindToArchetype` (`#L937-L957`), `GetSlotDisplayName` (`#L4041-L4085`), `GetSlotUsageHint` (`#L4281+`), 2B/3B slot kuralları |
| [`Stage1HolsterAndBackpackController.cs`](../../Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs) | `4,558` | `12` | Kılıf/el kuşanma dalları (`#L449-L495`), 3B kumaş çanta yığınları (`#L1534-L1664`), yere bırakma/geri alma |
| [`MindStructureClusterValidator.cs`](../../Assets/_Stratocraft/Inventory/Systems/MindStructureClusterValidator.cs) | `3,254` | `23` | `MindStructureBlueprintId` (`0..8`, `#L17-L28`), `LooseBuildPartKind` (`0..18`, `#L43-L64`), prosedürel nokta bulutu doğrulayıcıları |
| [`Stage1TimberInteriorController.cs`](../../Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs) | `3,121` | `8` | `InteriorFixtureKind` (`0..18`, `#L16-L37`), mobilya yerleşim istisnaları (`#L636-L693`), ikili sidecar kaydı (`#L2968-L3025`) |
| [`PhysicalItemMeshFactory.cs`](../../Assets/_Stratocraft/Inventory/Rendering/PhysicalItemMeshFactory.cs) | `1,922` | `7` | `GetOrCreateMesh` (`#L239-L310`), `.glb` katalog eşleme ve üçgen üretimi |
| [`ClothMatCraftingSystem.cs`](../../Assets/_Stratocraft/Inventory/Systems/ClothMatCraftingSystem.cs) | `727` | `2` | `ClothCenterCraftOutput` (`0..26`, `#L7-L36`), sabit girdi sayaç alanları (`#L56-L71`), `EvaluateCenterPile` (`#L81-L250`) |
| [`MaterialIdCatalog.cs`](../../Assets/_Stratocraft/Core/Constants/MaterialIdCatalog.cs) | `632` | `3` | `0..255` `const byte` blok/cevher/mimari malzeme sabitleri (`#L7-L100`), isim ve `GetBaseColorRgb24` (`#L564-L630`) |
| [`PhysicalItemShapeDna.cs`](../../Assets/_Stratocraft/Inventory/Data/PhysicalItemShapeDna.cs) | `190` | — | `PhysicalItemArchetype` (`0..62` + `255`, `#L10-L76`) ve 16 byte `PhysicalItemShapeDna` (`#L82-L100`) |

Ek olarak marangozluk tarifleri [`TimberCabinInteriorSystem.cs`](../../Assets/_Stratocraft/Physics/RigidTimber/TimberCabinInteriorSystem.cs#L8-L118) içinde `TimberInteriorCraftKind` (`0..19`) ve `SawhorseRecipes` sabit dizisine; yapı parçası türleri [`RigidTimberTypes.cs`](../../Assets/_Stratocraft/Physics/RigidTimber/RigidTimberTypes.cs#L17) içinde `RigidTimberPieceKind` enum'una; canlılar ise [`CreatureCombatAiProfile.cs`](../../Assets/_Stratocraft/CreaturesAI/Data/CreatureCombatAiProfile.cs#L147-L204) ve [`Creature21BehaviorSystem.cs`](../../Assets/_Stratocraft/CreaturesAI/CreaturesAndBosses/Creature21BehaviorSystem.cs#L154-L185) içinde sabit ID tablolarına bağlıdır.

---

## 2. Veri Akışı Karşılaştırması: Dağınık Mevcut Yapı vs. Hedef Ürün Kartı Hattı

```mermaid
flowchart LR
    subgraph CURRENT["MEVCUT DAGINIK MIMARI (Hardcoded Enum + Switch Zinciri)"]
        E1["InventoryItemKind (byte)<br/>7141 satirlik UI dosyasi"] -->|"12+52 switch"| E2["MapToPhysicalArchetype()<br/>PhysicalItemArchetype (byte)"]
        E2 -->|"7 switch"| E3["PhysicalItemMeshFactory"]
        E2 -->|"2 switch + 15 sayac"| E4["ClothMatCraftingSystem"]
        E1 -->|"El/Kilif switch"| E5["Stage1HolsterAndBackpackController"]
        E6["LooseBuildPartKind (byte)"] -->|"23 switch"| E7["MindStructureClusterValidator<br/>(2D XZ projeksiyon acigi)"]
        E8["RigidTimberPieceKind (byte)"] -->|"Bypass / Sinirli OBB"| E9["Stage1RigidTimberBridge<br/>(Direkt StaticAnchored)"]
        E10["byte Enum / MaterialId"] -->|"Manifest yok!"| E11["RegionFileStore / sidecar .bin"]
    end

    subgraph TARGET["HEDEF MODLANABILIR CEKIRDEK (Vanilla == Ilk Mod)"]
        C1["PhysicalProductCard<br/>(Kart 01..11 JSON/Binary + .glb)"] --> R1["ContentRegistry<br/>(namespace:id -> uint32 Handle)"]
        R1 --> M1["Unified Mesh & UberShader LUT<br/>(COLOR_0, <16MB VRAM)"]
        R1 --> P1["Evrensel Fizik & 3D SAT<br/>(INV-01..06, XPBD)"]
        R1 --> T1["3D Topolojik Cavity Dogrulayici<br/>(Kart 03)"]
        R1 --> S1["SaveManifest Tablosu<br/>([F6]/[F9] Tombstone Guvenli)"]
    end
```

---

## 3. Adım Adım Kod İncelemesi 1: `1` Yeni Eşya Neden `~8` Dosyaya Dokunmayı Zorunlu Kılıyor?

Örneğin oyuna tek bir yeni yapı/alet eşyası (ör. *"Bakır Çivi"* veya *"Özel Büyülü Küre"*) eklenmek istendiğinde takip edilmesi gereken mevcut zincir:

1. **Envanter Kimliği:** [`Stage1VisualHotbarAndInventoryUi.cs`](../../Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs#L17-L139) içindeki `InventoryItemKind : byte` enum'una yeni sabit eklenir (üst sınır `255` byte tavanına dayalı).
2. **Arketip Eşleme:** Aynı dosyada [`MapToPhysicalArchetype`](../../Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs#L166-L235) `switch` ifadesine yeni `case` eklenir; aksi halde eşya yerde/çantada varsayılan `None` döner.
3. **İsim, İpucu ve Kılıç/Zırh Ayrımı:** [`GetSlotDisplayName`](../../Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs#L4041-L4085), [`GetSlotUsageHint`](../../Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs#L4281), [`TryMapSwordKindToArchetype`](../../Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs#L937-L957) ve [`GetArmorSlotIndexForItemKind`](../../Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs#L977-L984) gibi `52` ayrı `switch` noktasından ilgili dallar güncellenir.
4. **3B Arketip Enum'u:** [`PhysicalItemShapeDna.cs`](../../Assets/_Stratocraft/Inventory/Data/PhysicalItemShapeDna.cs#L10-L76) içindeki `PhysicalItemArchetype : byte` enum'una (`0..62`) yeni giriş eklenir.
5. **3B Geometri Üretimi:** [`PhysicalItemMeshFactory.cs`](../../Assets/_Stratocraft/Inventory/Rendering/PhysicalItemMeshFactory.cs#L239-L310) içinde `GetOrCreateMesh` ve `TryResolveCatalogItemGlbInfo` / `EmitArchetypeTriangles` `switch` dalları güncellenir.
6. **El/Kılıf/Çanta Davranışı:** [`Stage1HolsterAndBackpackController.cs`](../../Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs#L449-L495) içindeki `switch (slot.Kind)` kuşanma mantığına yeni dal eklenir.
7. **Zanaat ve Çok Bloklu Kullanım:**
   - Çanta içi birleştirmede kullanılacaksa [`ClothMatCraftingSystem.cs`](../../Assets/_Stratocraft/Inventory/Systems/ClothMatCraftingSystem.cs#L7-L149) içindeki `ClothCenterCraftOutput`, `ClothCenterCraftEvaluation` (`Consume*` bireysel int alanları `#L56-L71`) ve `EvaluateCenterPile` (`#L81-L150`) elle genişletilmelidir.
   - Marangozluk tezgâhında üretilecekse [`TimberCabinInteriorSystem.cs`](../../Assets/_Stratocraft/Physics/RigidTimber/TimberCabinInteriorSystem.cs#L8-L118) içindeki `TimberInteriorCraftKind` ve `SawhorseRecipes` güncellenir.
   - Dünyaya serbest bırakılıp istasyon yapımında kullanılacaksa [`MindStructureClusterValidator.cs`](../../Assets/_Stratocraft/Inventory/Systems/MindStructureClusterValidator.cs#L43-L64) içindeki `LooseBuildPartKind` eklenir.
8. **Malzeme & Renk:** Eğer voksel/blok materyali gerektiriyorsa [`MaterialIdCatalog.cs`](../../Assets/_Stratocraft/Core/Constants/MaterialIdCatalog.cs#L7-L100) ve [`GetBaseColorRgb24`](../../Assets/_Stratocraft/Core/Constants/MaterialIdCatalog.cs#L564-L630) güncellenir.

**Sonuç:** Hiçbir mod paketi C# kaynak kodunu derlemeden bu 8 dosyaya giremez. Veri ile davranış arasında `ProductCard` sözleşmesi yoktur.

---

## 4. Adım Adım Debug Trace 2: `ValidateBloomeryFurnace` Matematiksel Topoloji Açığı

[`MindStructureClusterValidator.cs`](../../Assets/_Stratocraft/Inventory/Systems/MindStructureClusterValidator.cs#L550-L673) içindeki `ValidateBloomeryFurnace` metodunu satır satır incelediğimizde, sistemin 3B bir fırın kabuğu ve iç yanma odası (`Cavity`) aramak yerine yalnızca **2 boyutlu yatay (XZ) projeksiyon ve toplam sayı** kontrolü yaptığı görülmektedir:

1. **Parça Toplama (`#L566-L600`):**
   - `aimOrigin` merkezli `scanRadius` küresi içindeki tüm `LoosePartPoint` kayıtları taranır (`#L569`).
   - `RoughStoneChunk` gördüğünde `stoneCount++` ve `stoneCenterSum += p.Position` (`#L572-L577`).
   - `ClayLump` gördüğünde `clayCount++` ve `clayCenterSum += p.Position` (`#L578-L583`).
   - `minY` yalnızca en düşük parçanın `Y` değerini kaydetmek için güncellenir (`#L596`); parçalar arasındaki **`maxY - minY` yükseklik farkı hiç kontrol edilmez!**
2. **Sayı Eşikleri (`#L602-L619`):**
   - `stoneCount < 8` ise reddeder (`#L602`).
   - `clayCount < 6` ise reddeder (`#L611`).
3. **2D Merkez Ofseti (`#L621-L625`):**
   - `stoneCenter = stoneCenterSum / stoneCount` ve `clayCenter = clayCenterSum / clayCount` hesaplanır (`#L621-L622`).
   - `dxClay = clayCenter.X - stoneCenter.X`, `dzClay = clayCenter.Z - stoneCenter.Z` ile yalnızca XZ düzleminde `clayStoneOffset = Sqrt(dxClay^2 + dzClay^2)` hesaplanır (`#L623-L625`). **`Y` ekseni farkı denklemde yoktur!**
4. **2D Çeyrek Halka (`Quadrant`) ve Yarıçap (`#L627-L647`):**
   - Her taşın yalnızca `(dx, dz)` koordinatlarına bakılır (`#L636-L638`): `r = Sqrt(dx^2 + dz^2)`.
   - `sec = (dx >= 0f ? 1 : 0) | (dz >= 0f ? 2 : 0)` ile 4 XZ kadranından kaç tanesinde taş olduğuna bakılır (`stoneQuadrants`, `#L641-L645`).
   - Kabul koşulu (`#L647`):
     ```csharp
     if (stoneQuadrants < 3 || meanStoneRadius < 0.15f || maxStoneRadius > 1.65f || clayStoneOffset > 0.45f)
     ```

### Matematiksel İspat: Çimen Üstüne Düz Saçılmış Taş + Kil Neden Doğrulanıyor?

Düz bir çimen zeminde (`Y = 10.0m` sabit, yükseklik farkı `ΔY = 0`) aşağıdaki gibi **8 taş ve 6 kil topağı** tamamen tek katman halinde yere atılsın:
- `8` taş, merkezi `(0, 10, 0)` olan `r = 0.50m` yarıçaplı çemberin 4 kadranına `(±0.35, 10, ±0.35)` ve `(±0.50, 10, 0)`, `(0, 10, ±0.50)` konumlarına düz koyulur (`ΔY = 0`).
- `6` kil topağı merkez civarına `(±0.10, 10, ±0.10)` rastgele serpilir (`ΔY = 0`).

Denklem sonuçları:
- `stoneCount = 8 >= 8` -> **GEÇTİ** (`#L602`)
- `clayCount = 6 >= 6` -> **GEÇTİ** (`#L611`)
- `stoneQuadrants = 4 >= 3` -> **GEÇTİ** (`#L647`)
- `meanStoneRadius ≈ 0.49m` (`0.15 <= 0.49` ve `maxStoneRadius = 0.50 <= 1.65`) -> **GEÇTİ** (`#L647`)
- `clayStoneOffset = 0.00m <= 0.45m` -> **GEÇTİ** (`#L647`)

**Sonuç:** Hiçbir dikey duvar örmeden, kapalı bir iç hazne (`Cavity`) oluşturmadan ve baca açıklığı bırakmadan yerdeki düz taş+kil yığını `IsValid = true` (`BloomeryFurnace`) olarak mühürlenir (`#L664-L672`). Bu açık, `DOK1` **Kart 03 (`TopologicalStructureCard`)** içindeki `3D Flood-Fill Cavity + MinHeightSpanM + Port` doğrulayıcısının zorunluluğunu doğrudan kanıtlamaktadır.

---

## 5. Mevcut Çekirdek Fizik Bypass'ları (`INV-01` İhlal Noktaları)

Kod tabanında `XpbdRigidTimberSolver` ([`XpbdRigidTimberSolver.cs#L15-L100`](../../Assets/_Stratocraft/Physics/RigidTimber/XpbdRigidTimberSolver.cs#L15-L100)) mevcut olmasına rağmen, yerleşim ve iç mekân katmanlarının önemli bir bölümü tam `3D SAT` ve `XPBD` boru hattını atlayarak (`bypass`) doğrudan yerleştirme yapmaktadır:

### 5.1. `Stage1RigidTimberBridge.cs#L2035-L2909` (Kalas Yerleşimi & Otomatik Bedava Bağlama)
- [`TryEvaluateAndPlacePlankCarpentry`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L2035-L2200) 5 katmanlı kalas yerleşiminde Katman 1..5 içinde yalnızca hedef mertek/kiriş/duvar/zemin düzlemini ışınla seçer.
- [`TrySnapOntoInclinedRafterRoofPlane`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L2422-L2550) ve [`TrySolveFreeOrGroundSinglePlank`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L2729-L2835) diğer yapı elemanlarıyla, mobilyalarla veya arazi vokselleriyle tam `3D SAT` OBB çakışma testi çalıştırmaz.
- [`HasSinglePlankOverlapNear`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L2837-L2860) yalnızca aynı kategorideki (`Plank` / `RoofSheathing`) ve rotasyon farkı `<= 18°` (`#L2848`) olan parçaları eksenel küçültme paylarıyla (`-0.045f`, `-0.015f`) kontrol eder. Dik açılı kesişen direkler, yatay kirişler, vokseller veya iç mekân mobilyaları bu kontrolden tamamen muaftır.
- `executePlace == true` olduğunda [`AddBoxPieceInternal`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L5253-L5287) çağrılır (`#L2173`). Bu metod `RigidStructurePiece.Create` ile parçayı doğrudan `StaticAnchored` olarak dünyaya yazar ve [`BondSinglePlankToNearbySupports`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L2862-L2909) (`#L2897`) oyuncunun elinde çivi/kavela/çekiç olup olmadığına bakmaksızın ücretsiz `TimberJoineryKind.Pegged` bağı ekler.

### 5.2. `Stage1TimberInteriorController.cs#L636-L693` (Mobilya Yerleşim Muafiyetleri & 2D OBB)
- [`TryValidateFixtureClearance`](../../Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs#L636-L693) metodunun ilk satırlarında (`#L644-L649`) `HingedDoor`, `WindowShutter` ve `WallTorchSconce` türleri hiçbir çakışma kontrolüne girmeden doğrudan `return true` alır.
- Diğer mobilyalar için yalnızca yatay `Do2DObbsOverlap` (`#L663`) uygulanır; mobilyanın eğimli çatıya/merteğe veya yerdeki serbest kalaslara çarpıp çarpmadığı, kütle merkezinin (`CoM`) zemin dışında taşıp taşmadığı ve `XPBD` düşme davranışı kontrol edilmez.

### 5.3. `WorldLooseBuildSystem.cs#L61-L190` (Geometrik Yakınsama & 2D İtme)
- [`ComputePlacementPose`](../../Assets/_Stratocraft/Inventory/Systems/WorldLooseBuildSystem.cs#L61-L190) serbest yapı parçalarını yerleştirirken `3D SAT` yerine yaklaşık yarıçap ve yükseklik sabitleri (`partHalfH * 0.55f`, `#L157`) kullanır.
- Üst üste dizmede yalnızca 2D `horizDist < (otherR * 0.82f)` ve `candidateTopY = p.Position.Y + otherH * 0.76f` (`#L169-L178`) yakınsaması uygulanır; yan yana çakışmalarda ise sadece XZ düzleminde itme (`resolvedXZ`, `#L181-L190`) yapılır. Kütle merkezi taşan parça havada kalabilir, gerçek `CoM` devrilmesi simüle edilmez.

### 5.4. `[B]` Yapı/Tarif Merkezi ve `[N]` Sanal Plan Eşleştirme (`Blueprint`) Kısıtları
- **Sabit Plan Araçları ve Şablonları:** [`BlueprintDrawTool`](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L15-L25) `byte` enum'u `WallLine = 0 .. AutoHouseShell = 7` şeklinde sabitlenmiştir; [`BlueprintPieceKind`](../../Assets/_Stratocraft/Physics/RigidTimber/TimberBlueprintStructuralAnalyzer.cs#L7-L15) ise yalnızca `6` sabit rol (`Post..RidgeOrTieBeam`) tanır. Yeni bir mod yapı taşı veya yeni hazır plan şablonu (`Gözetleme Kulesi`, `Taş Köprü` vb.) veriyle eklenemez.
- **Katı Eşya-Plan Eşleştirme Kilidi:** [`Stage1TimberBlueprintPlannerController.cs#L2410-L2421`](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L2410-L2421) dünya parçalarının planı tamamlayıp tamamlamadığını kontrol ederken [`HasStaticPieceMatchingBlueprint`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L8368) metodunu çağırır; bu metod yalnızca sabit `if (bpKind == BlueprintPieceKind.WallLog && p.Kind != RigidTimberPieceKind.Log) continue;` kontrolü yapar. Dolayısıyla yeni mod malzemeleri (ör. tuğla duvar veya özel kalas) duvar planını "yapılmış" olarak tamamlayamaz.
- **Statik `[B]` Tarif Kitabı Dizileri:** [`Stage1SurvivalRecipeBookUi.cs#L46-L57`](../../Assets/_Stratocraft/Character/Stage1SurvivalRecipeBookUi.cs#L46-L57) tarifleri yalnızca [`SurvivalRecipeBookCatalog`](../../Assets/_Stratocraft/Inventory/Systems/SurvivalRecipeBookCatalog.cs#L88) (`CachedAllEntries`, `#L811-L820`) statik derleme dizisinden okur; yeni mod eşyası veya crafting yolu çalışma zamanında kitaba otomatik giremez.

---

## 6. Canlı AI ve İkili Kalıcılık (`Persistence`) Kısıtları

### 6.1. Canlı AI Hardcoded ID Eşlemeleri
- [`CreatureCombatAiCatalog.ResolveProfile`](../../Assets/_Stratocraft/CreaturesAI/Data/CreatureCombatAiProfile.cs#L147-L204) içinde tüm canlı davranışları `archetypeId switch` (`5 => Pasif`, `2 => Nötr`, `3 => Kurt`, `1 or 4 or 6 or 7 or 9 => Agresif Pack`, `14 or 16 => Uçan`, `_ => Solo`, `#L166-L203`) şeklinde `byte` ID sabitine gömülüdür.
- [`Creature21BehaviorSystem`](../../Assets/_Stratocraft/CreaturesAI/CreaturesAndBosses/Creature21BehaviorSystem.cs#L148-L185) içinde `IsConstructOrGolemArchetype` (`creatureId == 11 || 17 || 20`, `#L148-L152`) ve `Catalog21` statik dizisi (`#L154+`) sabitlenmiştir. Veri dosyasıyla yeni bir binek veya dört ayaklı/altı ayaklı yaratık ekleme yolu yoktur.

### 6.2. İkili Kalıcılıkta (`RegionFileStore` + `timber_cabin_state_v1.bin`) Manifest Eksikliği
- [`RegionFileStore.cs`](../../Assets/_Stratocraft/Core/Persistence/RegionFileStore.cs#L515-L575) `.sregion` V3 formatında `VoxelCells` (`uint[]`) içindeki 8-bit `MaterialId` değerlerini doğrudan ham sayı olarak RLE + Zstd ile yazar; dosyada `namespace:id <-> runtime_id` eşleme tablosu (**SaveManifest**) yoktur.
- [`Stage1InteractivePlayController.cs`](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L5219-L5379) `[F6]`/`[F9]` sırasında `timber_cabin_state_v1.bin` sidecar dosyasını yazar/okur (`#L5297-L5379`).
  - [`Stage1RigidTimberBridge.WriteBinaryState`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L8421-L8480) parça kimliğini ham `bw.Write((byte)p.Kind)` ve `bw.Write((byte)p.Species)` (`#L8444-L8445`) olarak yazar.
  - [`Stage1TimberInteriorController.WriteBinaryState`](../../Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs#L2968-L3017) mobilya ve sandık slotlarını ham `bw.Write((byte)fx.Kind)` (`#L2977`) ve `bw.Write((byte)slot.Kind)` (`#L3005`) olarak yazar.
- **Tehlike:** Modlu içerik eklendiğinde veya mevcut bir enum sırası değiştiğinde eski kayıt dosyaları sessizce yanlış eşya/blok/mobilya olarak yüklenir veya geçersiz indeks yüzünden bozulur (`INV-04` ihlali).

---

## 7. DOK3 ve DOK4 İçin Çıkarılan Temel Gereksinim Özeti

1. **Tek Kayıt Boru Hattı:** `InventoryItemKind`, `PhysicalItemArchetype`, `LooseBuildPartKind`, `InteriorFixtureKind`, `ClothCenterCraftOutput`, `MaterialIdCatalog` ve `CreatureId` dağınıklığı tek bir `ContentRegistry` (`namespace:id -> uint32`) arkasında birleştirilmelidir.
2. **Zorunlu Fizik Kapısı:** `Stage1RigidTimberBridge`, `Stage1TimberInteriorController` ve `WorldLooseBuildSystem` içindeki tüm yerleşim bypass'ları kaldırılıp tek bir `INV-01` `3D SAT` + `XPBD` kapısından geçirilmelidir.
3. **Topolojik Yapı Çözücüsü:** `MindStructureClusterValidator` içindeki 2D XZ `Bloomery` kontrolü gibi tüm çok bloklu doğrulayıcılar, 3D kapalı hacim (`Cavity`), yükseklik (`MinHeightSpanM`) ve port kurallı `TopologicalStructureCard` motoruna taşınmalıdır.
4. **Manifestli Kayıt:** `RegionFileStore` ve sidecar ikili akışlarına `SaveManifest` (`namespace:id -> uint32`) ve `Tombstone` yedekleme katmanı eklenmelidir.
