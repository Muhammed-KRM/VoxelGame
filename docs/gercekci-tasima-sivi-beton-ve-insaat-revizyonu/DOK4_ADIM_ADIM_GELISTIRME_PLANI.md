# DOK4 — Adım Adım Geliştirme Planı (Nasıl Geliştireceğiz?)

> **DURUM: TASARIM & UYGULAMA ÖNERİSİ (Kullanıcı Onayı Bekliyor)**
> Bu doküman kapsamlı bir teknik mimari ve uygulama yol haritasıdır. **Kullanıcı onayı alınmadan hiçbir `.cs`, `.hlsl`, `.py`, `.asset` veya sahne dosyasında değişiklik yapılmayacaktır; uygulama başlatma yetkisi tamamen kullanıcıya aittir.**

> **Dokümantasyon Ağı (Üst Navigasyon):**
> - [DOK1 — Hedef ve Gereksinimler (Biz Ne Yapmak İstiyoruz?)](DOK1_HEDEF_VE_GEREKSINIMLER.md)
> - [DOK2 — Mevcut Kod Debug ve Akış Raporu (Şu Anki Sistem Nasıl Çalışıyor?)](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)
> - [DOK3 — Endüstri, Benzer Projeler ve Literatür Araştırması (Başkaları Nasıl Yapmış?)](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)
> - **DOK4 — Adım Adım Geliştirme Planı (Nasıl Geliştireceğiz?)** *(Bu doküman)*

---

## 1. Dokümanlar Arası Referans Özeti

- **[DOK1](DOK1_HEDEF_VE_GEREKSINIMLER.md):** 3-katmanlı taşıma, `<25 / 25–45 / 45–60 / >60 kg` yük bantları + `[F4]` bypass, `[C]` kristal sınırı, **`1..118` eksiksiz tekil eşya + 28 yeni öğe ana tablosu**, 4 beton karışımı, 5 ekol × 10 hayatta kalma & `[F2]` Stage+Kit sözleşmesi, `Hold-Drag-Release` + 12 tüm-oyun QoL sistemi, 12 zincirleme gerçekçilik kuralı ve `AK-01..AK-40` kabul kriterlerini belirler.
- **[DOK2](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md):** Mevcut kodda `InventoryUi` envanterinin `0 kg` sayılmasını, `1..118` tekil kalem istif hatalarını, 4 anakronizmi, 4 yeni ekran görüntüsü hatasının ve `[F2]` Aşama 3 havadaki donatı/kolon hatalarının satır-satır kök nedenlerini, 9 sistemler arası açığı ve `FluidCell16` (2-bit) sınırını kanıtlar.
- **[DOK3](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md):** `900 °C / 1450 °C` kimya zincirini, 3'lü tarihsel+arkanik sıkıştırmayı, Su/Lav'ı `%100` koruyan `0.20 m` izole Bingham bulamaç matematiğini, 12 çapraz-oyun QoL & yarı-otomasyon tasarımını, 12 zincirleme gerçekçilik kuralını, Unity 6 `Graphics.RenderMeshInstanced` sınırlarını ve Blender 4.2 vs prosedürel C# karar matrisini ortaya koyar.

---

## 2. Teknoloji Yığını Karar Tablosu (Mevcut Motor vs. Yeni Kod vs. Unity 6 vs. Açık Kaynak vs. Blender 4.2)

| Teknoloji / Katman | Bu Revizyonda Hangi Sistemlerde Kullanılacak? | Gerekçe ve Kısıtlar ([DOK2](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) & [DOK3](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) Dayanağı) |
| :--- | :--- | :--- |
| **1. Mevcut Stratocraft Motoru (Korunan & Genişletilen)** | • `XpbdRigidTimberSolver` (`Assets/_Stratocraft/Physics/RigidTimber/XpbdRigidTimberSolver.cs`)<br/>• `UniversalCollisionAndSupportSolver` (`Assets/_Stratocraft/Physics/RigidTimber/UniversalCollisionAndSupportSolver.cs`)<br/>• `Stage1RigidTimberBridge` SoA yapısı (`Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs`)<br/>• `Stage1TimberSiteRigController` (`SiteMaterialPile`, `PulleyCraneKit`, `ArchitecturalStationType`)<br/>• `Stage1WheelbarrowController` & `LogArchCartPhysics`<br/>• `CourseAssistPreviewSession` (`Assets/_Stratocraft/Character/CourseAssistPreviewSession.cs`)<br/>• `StratocraftUberShader.hlsl` (`TEXCOORD6.x mortarWetness01`) | Tüm çok ekollü konstrüksiyon, SoA bellek modeli, 0-GC fizik, şantiye vinç/palet çapaları ve doku-suz (`+0.0 MB` VRAM) ıslaklık shader kanalı halihazırda mevcuttur.<br/>**DONDURULMUŞ ÇEKİRDEK (`0 diff`):** `FluidCell16.cs`, `FluidSimulationSystem.cs`, `FluidCellularAutomataJob.cs` ve `ChunkFluidActivityMask.cs` **KESİNLİKLE DEĞİŞTİRİLMEZ** (`0%` Su/Lav regresyon riski; Su Çarkı yalnızca salt-okunur debi okur). |
| **2. Yeni Özel Saf C# Çözücüleri (Sıfırdan Yazılacak Çekirdek)** | • **`ViscousConcreteSlurrySystem`**: `0.20 m` seyrek alt-voksel Bingham-Plastik yükseklik alanı + kalıpsız/patlamalı dökümde *slump cone* birikintisi (*puddle*) çözücüsü<br/>• **`InventoryWeightAndEncumbranceSystem`**: 3-katmanlı taşıma kuralı + `<25 / 25–45 / 45–60 / >60 kg` bant hesaplayıcısı + `[F4]` bypass<br/>• **`ToolSiteLinkDragSession`**: `<= 5.5 m` aynı kat bağı + iskele mini-paleti + sürükle-bırak yuva planlayıcısı<br/>• **`ConcreteMixChemistryEvaluator`**: 4 karışım (`Grobeton`, `Roma/Horasan`, `C25/30`, `Hidrolik/Rezonans`) priz, su-altı kür, `-10 °C` donma, `SiteBrazier` ısı ve `12–18 dk` `pot-life` fiziği<br/>• **`MechanicalTorqueNetworkSystem`**: Rüzgâr/Su Çarkı şaftı (`<= 8.0 m`) ile otomatik körük, kırıcı ve sürekli mikser aktarımı | Unity bağımsız (`System.Numerics`), ön-ayrılmış sabit dizili (`0 B/kare` GC Alloc) ve `Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj` (`.NET 10`) altında deterministik test edilebilir mimari sağlar. |
| **3. Unity 6 Yerleşik Özellikleri** | • **`Graphics.RenderMeshInstanced`**: `ToolSiteLinkDragSession` ve serbest hayaletler için `Green / Yellow / Red` renkli GPU-instanced öngörünüm (`<= 511` / `<= 1023` örnek, önbellekli `Matrix4x4[128]` + `MaterialPropertyBlock`)<br/>• **`ParticleSystem`**: `PouringConcreteBucket` döküm şeridi ve sıcak kireç söndürme buharı<br/>• **URP `MaterialPropertyBlock` / `Mesh.SetVertexBufferData`**: Dinamik bulamaç yüzeyi, `SiteSpoilPile` ve 3B palet doluluk mesh güncellemesi (`+0.0 MB` doku)<br/>• **`LineRenderer`**: `ToolChalkLine` (Çırpı İpi) kazıklar arası hizalama hattı | Harici paket yükü veya ek VRAM doku maliyeti olmadan `FPS >= 100` ve `0 B/kare` steady-state GC hedefini korur (`Texture2D VRAM < 16.0 MB`). |
| **4. Açık Kaynak / Ücretli Asset Durumu** | • **Ücretli Asset Store Paketi: KULLANILMAYACAK (`0 USD`)**<br/>• **Matematik / Algoritma Referansları (Kod İçi Uygulama):** *Habrador / Ten-Minute-Physics-Unity* yükseklik alanı akış sütunu, Bingham akma gerilmesi eşiği ($\tau_0$), *ASTM C138* şişleme mantığı, *ACI 347* hidrostatik kalıp basıncı ($P_{\text{lat}} = \rho g h$) | Ticari *Obi Fluid* ve Compute Shader *FluvioFX* / GPU SPH çözücüleri `.NET 10` deterministik testlerde çalışmadığı, GPU readback stall'ı yarattığı ve kalıp sökümünde katılaşan SoA parça üretmediği için **reddedildi** ([DOK3 §3.2](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md#32-alternatif-çözüm-mimarilerinin-karşılaştırması)). |
| **5. Headless Blender 4.2 Otonom 3B Fabrika (`Tools/AutonomousAssetFactory/`)** | • **23 Yeni / Revize Statik & Soketli 3B Model (`.glb`):** Aletler, taşıyıcılar, dikmeler, fenerler, mangal, branda, saman kasası, el arabası/tomruk-çelik arabası ve su/yel mekanik istasyonları (bkz. `Faz R6`) | Tüm modeller UV'siz `COLOR_0` (`Color32`) vertex attribute ile üretilir; `asset_validator.py` (6 kural: `BottomCenter_Zero`, `±%2` AABB, poly bütçesi, `Socket_*`, `MaterialID != 0`) ve `contact_sheet_renderer.py` (4 açılı `512×512` PNG) doğrulamasından geçer; **`+0.0 MB` doku VRAM**. |

---

## 3. Faz Bağımlılık Diyagramı (`Faz R1 .. Faz R7`)

```mermaid
flowchart LR
    R1["Faz R1 - Tasima, kg Bantlari, 118+ Esya, C Kristal"] --> R2["Faz R2 - Hayalet Onizleme, Yercekimi, F2 Stage 1-10, HUD"]
    R1 --> R3["Faz R3 - 4 Beton Karisimi, Bingham 0.20m, Blowout, Pot-Life"]
    R2 --> R4["Faz R4 - Site-Link Drag-Build, BrickHod, G Drop, Merdiven"]
    R3 --> R4
    R1 --> R5["Faz R5 - 12 QoL ve Yari-Otomasyon + Yagmur, Kasa, Kalori"]
    R3 --> R5
    R4 --> R5
    R1 --> R6["Faz R6 - Headless Blender 4.2 GLB Uretimi ve PNG Denetim"]
    R3 --> R6
    R4 --> R6
    R5 --> R6
    R5 --> R7["Faz R7 - Save/Load v4, NET 10 Testler, PlayMode PT-R1..R12"]
    R6 --> R7
```

---

## 4. Somut 7 Fazlı Uygulama Planı (`Faz R1 .. Faz R7`)

### Faz R1 — 3-Katmanlı Taşıma, Kilogram Yük Bantları, 118+ Eşya Revizyonu, `[C]` Kristal & Anakronizm Temizliği
- **Hedef ([DOK1 §2](DOK1_HEDEF_VE_GEREKSINIMLER.md#2-üç-katmanlı-fiziksel-taşıma-kilogram-kg-yük-bantları-c-kristal-anayasası-ve-118-eşya-ana-tablosu), [DOK2 §1](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md#1-tam-118-eşya-envanter-istif-ve-gerçekçilik-denetimi-inventoryitemkind-1118)):** Tonluk cep yığınlarını (`25+ t`), `0.0 kg` envanter açığını ve 4 modern anakronizmi kaldırmak.
- **Dokunulacak Mevcut Dosyalar:**
  - `Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs` (`InventoryItemKind` enum güncellemesi, `GetMaxStackCount` tüm `1..118` + yeni eşyalar için revizyonu, `s_KindToArchetypeLut` düzeltmesi — `LogDebarked`/`TimberBeam`/`GroovedTimberPost` `SplitFirewood`'dan, `ModularScaffoldingKit`/`PulleyCraneKit` `ArchitecturalBlock`'tan ayrılır)
  - `Assets/_Stratocraft/Inventory/Data/PhysicalItemShapeDna.cs` (`66..88+` arası tüm yeni arketiplerin `PhysicalItemArchetype` enum kaydı ve kaldırılan anakronik arketiplerin temizliği)
  - `Assets/_Stratocraft/Core/Modding/ModRegistry.cs` (`s_RemainingArchetypeSpecs` içine `1..118` eksik kartların ve tüm yeni eşyaların `MassKg`, `CarryTier`, `MaxStackSize` kartlarının kaydedilmesi)
  - `Assets/_Stratocraft/Inventory/Rendering/PhysicalItemMeshFactory.cs` (`66..88+` görsel eşlemelerinin `ModRegistry` ile tam senkronizasyonu)
  - `Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs` (Tier 1 `35.0 kg` çanta tavanı, Tier 2 iki-el yükü, `BrickHod` omuz yuvası ve `IsCreativeMode` `[F4]` bypass bayrağı)
  - `Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs` (`L4489-4496` `TotalCarriedMassKg` tam hesabı; `[C]` Madde Kristali ham-madde filtresi; `PlaceableStoneKiln`, `StairKit`, `FireplaceChimneyKit` sihirli kitlerin yerinde çok adımlı kuruluma dönüşümü; `L6221` `[F4]` Creative bypass)
  - `Assets/_Stratocraft/Character/Systems/PhysicalCharacterControllerSystem.cs` & `Assets/_Stratocraft/Character/Stage1PlayerMovementBridge.cs` (`<25 / 25–45 / 45–60 / >60 kg` hız/zıplama/sprint/merdiven/stamina bantları + HUD ağırlık barı)
  - `Assets/_Stratocraft/Inventory/Systems/PrimitiveSurvivalCraftingCatalog.cs` (`ToolConcreteVibrator`, `PlywoodSheathingPanel`, `TelescopicShoringProp`, `ToolTorqueWrench`, `PlaceableStoneKiln`, `StairKit`, `FireplaceChimneyKit` tariflerinin kaldırılması/dönüştürülmesi; `SlidingEarthFormwork` OSB girdisinin `TimberFormworkBoard` yapılması)
- **Eklenecek Yeni C# Veri Yapıları & Sınıflar (Saf C#, `0 B GC`):**
  - `CarryTier` (`PocketClothMat = 0`, `HandsAndArms = 1`, `ExternalWorldOnly = 2`)
  - `EncumbranceBand` (`FreeUnder25 = 0`, `Slow25To45 = 1`, `Heavy45To60 = 2`, `ExhaustingOver60 = 3`)
  - `InventoryWeightAndEncumbranceSystem` (`ComputeTotalCarriedMassKg(...)`, `EvaluateBand(...)`, `CanInsertIntoSlot(...)`)
  - `MatterCrystalFilterPolicy` (`IsRawTerrainMatterOnly(InventoryItemKind kind)`)
- **Doğrulama:** `AK-01 .. AK-11` (`InventoryWeightAndEncumbranceTests.cs` — `118/118` eşya kütle & katman sözleşme testi dahil).

---

### Faz R2 — Serbest Hayalet Önizleme, Yerçekimi Koruması, `[F2]` Stage `1..10` + Kit Sözleşmeleri & Ekol-Duyarlı HUD
- **Hedef ([DOK1 §4](DOK1_HEDEF_VE_GEREKSINIMLER.md#4-tüm-5-bina-ekolü--10-detaylı-hayatta-kalma-aşaması-ve-f2-stage-110--kit-sözleşmeleri), [DOK2 §2 & §4](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md#4-f2-ev-aşamalari-110-5-ekol-bazlı-mevcut-kod-denetimi)):** Serbest hayalet eksikliğini, yerçekimsiz tuğla/kolonları, `[F2]` Aşama 3 havadaki donatıları, Aşama 1 çanta taşmasını ve yanlış ahşap HUD talimatlarını çözmek.
- **Dokunulacak Mevcut Dosyalar:**
  - `Assets/_Stratocraft/Core/Construction/SchoolStagingStageFilter.cs` (`ReinforcedConcrete` ve `SteelFrame` Aşama 3/4 kollarına `StoryIndex == 0 && Stage == Stage1_Posts` filtresi; `StoneMasonry` Aşama 3 `MasonryPier` `StoryIndex == 0` filtresi; 5 ekol × 10 aşama doğrulaması)
  - `Assets/_Stratocraft/Core/Construction/ReinforcedConcretePlanEmitter.cs` (kat `StoryIndex` ve `Stage` etiket tutarlılığı garantisi)
  - `Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs`:
    - `PrepareConstructionSitePadAndKit` (`L14640-15151`): Çanta ton-basımı kaldırılır; 5 ekolün tamamı için hafif el aletleri hotbar'ı + pad etrafında `SiteMaterialPile`, `Stage1WheelbarrowController`, `LogAndSteelCart`, `MortarSlakingTrough`, `ConcreteMixingTrough`, `BrickHod`, `SiteTarpaulinShed`, `StrawShippingCrate` ve `PulleyCraneKit` kitleri doğurulur.
    - `L14033-14149`: `+ tangent * (he.x * 0.5f)` çapraz tuğla merdiveni hatası kaldırılır; serbest yerleşimde alt destek/çukur/ankraj/kalıp zorunluluğu getirilir.
  - `Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs` (`TryGetNextGuidedBuildStep` `L2414-2499`: `ModularPlanGraph.School` + `IsSteelFrameVariant` bazlı 5 ekole özgü Türkçe rehber metinleri)
  - `Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs` (`L1904-1938`: `FiredBrick`, `AshlarBlock`, `AdobeBrick`, `MortarBucket`, 4 beton kovası, `TimberFormworkBoard`, `SteelRebarBundle`, `TimberWedgeShoringProp`, `IronScrewJackProp`, `SteelHBeamColumn`, `SteelXBraceAndDeck`, `SiteTarpaulinShed`, `StrawShippingCrate` için `Green / Yellow / Red` canlı hayalet önizleme)
  - `Assets/_Stratocraft/Character/Stage1RigidTimberBridge.UniversalPhysics.cs` & `Assets/_Stratocraft/Physics/RigidTimber/UniversalCollisionAndSupportSolver.cs` (`SupportContactRatio >= 0.55` kapısı; desteksiz/havadaki blok ve dikmelerin `XpbdRigidTimberSolver` altında anında `Dynamic` devrilmesi)
- **Doğrulama:** `AK-19 .. AK-25` (`F2MultiSchoolStagingContractTests.cs` + 5 ekol Aşama 1 Kit ve Aşama 3 `StoryIndex == 0` sözleşme testleri).

---

### Faz R3 — Beton Kimya Zinciri (4 Karışım), 3 Sıkıştırma Aracı, İzole `0.20 m` Bingham Sıvı Çözücüsü, Kalıp Patlaması & `Pot-Life`
- **Hedef ([DOK1 §3 & §6 Kural 3,4,10,11](DOK1_HEDEF_VE_GEREKSINIMLER.md#3-beton-üretim-zinciri-4-karışım-ve-izole-viskoz-sıvı-fiziği), [DOK3 §1–§3](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md#3-viskoz-sıvı-beton-fiziği-su-ve-lavı-koruyarak-çözücü-karşılaştırması)):** Gerçekçi bağlayıcı üretimini kurmak, modern vibratörü 3 dönem-uyumlu araçla değiştirmek, Su/Lav'a `%0` dokunuşla viskoz sıvı beton + hidrostatik kalıp patlaması + `pot-life` + kalıcı kova döngüsü eklemek.
- **Dondurulmuş Dosya Garantisi:** `FluidCell16.cs`, `FluidSimulationSystem.cs`, `FluidCellularAutomataJob.cs`, `ChunkFluidActivityMask.cs` → **`0 diff`**.
- **Dokunulacak Mevcut Dosyalar:**
  - `Assets/_Stratocraft/Core/Structures/UnifiedStructureTypes.cs` (`ConcreteMixKind` enum + `ConcreteMixConstants`: 4 karışımın `B:K:A`, `w/c`, Bingham $\tau_0$, $\mu_p$, su-altı kür, `-10 °C` don ve `12–18 dk` `pot-life` sabitleri)
  - `Assets/_Stratocraft/Inventory/Systems/PrimitiveSurvivalCraftingCatalog.cs` (`900 °C` kireç -> `MortarSlakingTrough`, `1450 °C` `CementClinkerNodule` -> `HandQuernStone` / `Windmill` -> `PortlandCementBag`; `CrushedGravelAggregate` & `PozzolanaVolcanicAsh`; `ConcreteMixingTrough` 4 karışım tarifleri; `IronTampingRod`, `WoodenFormworkMallet`, `ResonanceCompactionStaff` tarifleri)
  - `Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs` (`HandQuernStone`, `MortarSlakingTrough`, `ConcreteMixingTrough` istasyon etkileşimi + `pot-life` takibi)
  - `Assets/_Stratocraft/Character/Stage1WindmillController.cs` (`CementClinkerNodule` -> `PortlandCementBag` ve kırık tuğla puzolanı öğütme)
  - `Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs` (`TryPourConcreteOnPiece`, `TryApplyCompactionToolWithFeedback`, hidrostatik yanal basınç $P_{\text{lat}} = \rho g h$ `h > 1.20 m` dikmesiz kalıp patlaması `Blowout`, `Cure01 < 0.85` erken yükleme sehimi ve erken kalıp sökümünde sıvının `ViscousConcreteSlurrySystem`'e devredilmesi)
  - `Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs` (`L14068-14094` çimen üzeri katı beton kutusu kodunun kaldırılıp `ViscousConcreteSlurrySystem.InjectPour(...)` dökümüne bağlanması; kova boşalınca `ToolFluidBucket` iadesi, `ToolFluidBucket (Su)` ile durulama ve sertleşmiş kovanın `ToolMasonChisel` ile kurtarılması)
- **Eklenecek Yeni C# Sınıfları & Struct'ları (Saf C#, `0 B GC`):**
  - `ConcreteMixKind` (`Grobeton = 1`, `RomanPozzolana = 2`, `StructuralC25 = 3`, `HydraulicResonanceC40 = 4`)
  - `ConcreteMixChemistryEvaluator` (su-altı kür, `-10 °C` don, `SiteBrazier` ısı çarpanı, `pot-life` geri sayımı)
  - `ViscousConcreteSlurrySystem` (seyrek `0.20 m` sütun havuzu, $\Delta H_{\text{yield}}$ akma eşiği, kalıp duvarı $k_{\text{form}}=0$ sınırı, zemin `Slump Puddle` yayılımı)
  - `SlurryColumnCell` (0-GC struct: `BaseElevationM`, `FluidDepthM`, `MixKind`, `AirVoid01`, `Cure01`, `IsSettled`)
  - `SlurryPuddleMeshBuilder` (ön-ayrılmış `Mesh` tamponlarıyla `0 B GC`; `StratocraftUberShader.hlsl` `TEXCOORD6.x mortarWetness01` kullanarak `+0.0 MB` doku)
  - `ConcretePourStreamController` (Unity 6 `ParticleSystem` döküm şeridi + söndürme buharı)
- **Doğrulama:** `AK-12 .. AK-18`, `AK-33`, `AK-35 (kısmi)` (`ViscousConcreteSlurryTests.cs` + Su/Lav `0 diff` kontrolü).

---

### Faz R4 — Şantiye Lojistiği (`BrickHod`, `LogAndSteelCart`), `Hold-Drag-Release` UX, İskele Mini-Paleti & `[G]` Acil Yük Bırakma
- **Hedef ([DOK1 §5.1 & §6 Kural 1,7,12](DOK1_HEDEF_VE_GEREKSINIMLER.md#5-dokunsal-aletşantiye-kaynağı-bağlama-hold-drag-release--12-tüm-oyun-qol--orta-çağ-yarı-otomasyonu), [DOK3 §4.2](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md#42-unity-6-graphicsrendermeshinstanced-ile-0-gc-hayalet-sürükle-bırak-drag-build-tekniği)):** Alet–şantiye kaynağı bağlama (`<= 5.5 m`), `Graphics.RenderMeshInstanced` ile sürükle-bırak örme/çakma/dökme/sıvalama, iskele mini-paleti, dik merdiven 3-nokta kısıtı ve `[G]` acil yük bırakmayı kurmak.
- **Dokunulacak Mevcut Dosyalar:**
  - `Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs` (`SiteMaterialPileKind` genişletmesi: `BrickAndAshlarPallet`, `TimberAndFormworkStack`, `MortarTrough`, `ConcreteMixingTrough`, `SteelAndRebarRack`, `CementAndLimeStack`, `SpoilPile`; doluluk oranına göre 3B yığın/tekne mesh küçültme; `ModularScaffoldingKit` platformu entegre mini-palet yuvası `16–24` tuğla + `2` kova harç)
  - `Assets/_Stratocraft/Character/CourseAssistPreviewSession.cs` (`ToolSiteLinkDragSession` ile bütünleşme: `Brick`/`Ashlar`/`Plank`/`RoofTile`/`TimberFormworkBoard`/`Plaster` desteği)
  - `Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs` & `Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs` (`RMB` kaynağa bağlama, `Hold-Drag-Release` sıralı örme + tüketim, `ToolChalkLine` kazıklar arası hizalama, `Modular Formwork Clamp`, `BrickHod` yükleme/boşaltma, `Contextual Tool Wheel`, `L6339` `[G]` yük taşırken acil yük bırak + silah çek, dik merdiven çift-el/omuz kilidi)
  - `Assets/_Stratocraft/Character/Stage1LogArchCartController.cs` & `Assets/_Stratocraft/Physics/RigidTimber/LogArchCartPhysics.cs` (`LogAndSteelCart` ile `SteelHBeamColumn` / `TimberBeam` / `SteelXBraceAndDeck` taşıma desteği)
- **Eklenecek Yeni C# Sınıfları & Struct'ları:**
  - `ToolSiteLinkState` (`PrimaryPileId`, `SecondaryTroughId`, `MaxTetherRadiusM = 5.5f`, `MaxFloorDeltaM = 1.6f`, iskele mini-paleti / aktif vinç istisnası)
  - `ToolSiteLinkDragSession` (başlangıç noktası, sürükleme vektörü, çırpı ipi mıknatıslanması, slot başına destek+stok `Green/Yellow/Red`)
  - `InstancedGhostCourseRenderer` (Unity 6 `Graphics.RenderMeshInstanced`, kurucuda tahsis edilmiş `Matrix4x4[128]` ve `Vector4[128]` renk dizisiyle **`0 B/kare` GC Alloc**)
  - `ChalkLineSnapState` (`ToolChalkLine` kazıklar arası `LineRenderer` görseli)
- **Doğrulama:** `AK-26 .. AK-29`, `AK-32`, `AK-34 (kısmi)`, `AK-35 (merdiven)` (`ToolSiteLinkDragTests.cs`).

---

### Faz R5 — 12 Tüm-Oyun QoL / Orta Çağ Yarı-Otomasyonu & Kalan Zincirleme Gerçekçilik Kuralları
- **Hedef ([DOK1 §5.2 & §6](DOK1_HEDEF_VE_GEREKSINIMLER.md#52-tüm-oyunu-kapsayan-12-qol--orta-çağ-yarı-otomasyon-sistemi-dok3-43), [DOK3 §4.3 & §6](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md#43-çapraz-oyun-qol-ve-orta-çağ-yarı-otomasyon-sistemleri-12-sistem-hold-drag-release-ötesi)):** Tıklama yorgunluğunu sihirli envanter olmadan çözen 12 mekanik QoL sistemini ve yağmur/saman kasası/hafriyat/kalori zincirleme kurallarını bağlamak.
- **Dokunulacak Mevcut Dosyalar:**
  - `Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs` (`WaterwheelAssembly` <= `8.0 m` şaft ağı, `MechanicalAutoBellows`, `ContinuousPaddleMixer`, `Dual-Bucket PulleyCraneKit`, `MasonsChiselTable` toplu yontma, `ArchitecturalStationRecord.FuelCount` toplu yakıt besleme + damper)
  - `Assets/_Stratocraft/Character/Stage1WheelbarrowController.cs` (`TotalCargoMassKg` kütle hesabı, `[E]`/`[Shift+E]` `Quick-Dump Auto-Sort` palet ayıklama, fırın toplu yükleme/boşaltma)
  - `Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs` (`Site BOM` `<= 12 m` eksik malzeme 0-GC HUD + `< %20` palet pingingi; Parşömen `Blueprint Copy/Stamp`)
  - `Assets/_Stratocraft/Character/TimberCabinInteriorSystem.cs` (`SawhorseRecipes` toplu kalas/kalıp/kazık biçme)
  - `Assets/_Stratocraft/Character/Stage1AtmosphereCloudAndRainRenderer.cs` & `Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs` (`IsWorldPointUnderActiveRain` altında açık `PortlandCementBag`/`QuicklimePowder` bozulması + `SiteTarpaulinShed` koruması; `SiteBrazier` `4.5 m` don-kür ısı alanı; `BeltedWorkLantern` / `TripodSiteFloodlight`; `SiteSpoilPile` kazı hafriyat döngüsü; `StrawShippingCrate` kırılma koruması; `QuarryFeatherAndWedges` ocak yarma; `Hold-Drag` kalıp sökümü `%100` tahta + `%75–85` çivi geri kazanımı)
  - `Assets/_Stratocraft/Character/Systems/ThermalAndBiologySystem.cs` (`StepSurvivalMetabolismAndBleedOut`: ağır yük, kazı, şişleme, el değirmeni ve bıçkı için `1.8×–3.0×` `HungerKcal`/`ThirstHydration` maliyeti; `< %20` susuzlukta stamina yenilenme cezası)
  - `Assets/_Stratocraft/Character/Stage1CreatureSimulationBridge.cs` (`HaulerCarryHook` 2 kişilik / NPC klan işçisi ortak taşıma kancası)
- **Eklenecek Yeni C# Sınıfları & Struct'ları (Saf C#, `0 B GC`):**
  - `MechanicalTorqueNetworkSystem` (Yel/Su Çarkı salt-okunur debi/rüzgâr torku + `<= 8.0 m` şaft bağlantısı)
  - `SiteBomTrackerBuffer` (olay bazlı güncellenen `int[]` tamponlu `0-GC` BOM + `< %20` pinging)
  - `FragileCargoDamageEvaluator` (`StrawShippingCrate` vs korumasız düşme/darbe kırılma hesabı)
- **Doğrulama:** `AK-30 .. AK-35` (`MedievalQolAndCascadingRealismTests.cs`).

---

### Faz R6 — Headless Blender 4.2 Otonom 3B Fabrika Üretimi & 4 Açılı Görsel Denetim
- **Hedef ([DOK1 AK-36, AK-38](DOK1_HEDEF_VE_GEREKSINIMLER.md#7-doğrulanabilir-kabul-kriterleri-ak-01--ak-40), [DOK3 §5](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md#5-headless-blender-42-otonom-3b-fabrika-vs-prosedürel-c-mesh-karar-matrisi)):** Tüm yeni katı alet, taşıyıcı, dikme, branda, saman kasası, fener, mangal ve mekanik istasyon modellerini sıfır elle modelleme kuralıyla üretmek ve doğrulamak.
- **Blender `.glb` Tam Üretim Manifesti (`Tools/AutonomousAssetFactory/Stratocraft_Asset_Manifest.json`, 23 Varlık):**

| # | Varlık Adı (`.glb`) | Üretici Python Betiği | Zorunlu Soketler (`Socket_*`) | Kategori & Bütçe Notu |
|---:|---|---|---|---|
| 1 | `IronTampingRod` | `item_catalog_glb_builder.py` | `Socket_Grip_Main`, `Socket_Tip_Strike` | `~180–260 tri`, `COLOR_0` (`+0.0 MB` doku) |
| 2 | `WoodenFormworkMallet` | `item_catalog_glb_builder.py` | `Socket_Grip_Main`, `Socket_Impact` | `~180–240 tri`, `COLOR_0` |
| 3 | `ResonanceCompactionStaff` | `item_catalog_glb_builder.py` | `Socket_Grip_Main`, `Socket_Grip_Offhand`, `Socket_ResonanceTip` | `~300 tri`, `ResonanceCrystal` kafesi |
| 4 | `BlacksmithBoxSpannerAndDriftPin` | `item_catalog_glb_builder.py` | `Socket_Grip_Main`, `Socket_WrenchJaw` | `~200 tri`, `COLOR_0` |
| 5 | `QuarryFeatherAndWedges` | `item_catalog_glb_builder.py` | `Socket_Root`, `Socket_StrikeHead` | `~160 tri`, tığ + çift kama |
| 6 | `BrickHod` | `item_catalog_glb_builder.py` | `Socket_Shoulder_Mount`, `Socket_Cargo_Fill` | `~260 tri`, V-kesit omuz teknesi |
| 7 | `PouringConcreteBucket` | `item_catalog_glb_builder.py` | `Socket_Grip_Main`, `Socket_PourSpout` | `~280 tri`, gaga oluklu demir kova |
| 8 | `StrawShippingCrate` | `item_catalog_glb_builder.py` | `Socket_Carry_TwoHand`, `Socket_Cargo_Fill` | `~260 tri`, saman dolgulu kasa |
| 9 | `BeltedWorkLantern` | `item_catalog_glb_builder.py` | `Socket_Belt_Mount`, `Socket_Light_Emitter` | `~220 tri`, eller serbest kemer feneri |
| 10 | `TripodSiteFloodlight` | `item_catalog_glb_builder.py` | `Socket_Base`, `Socket_Light_Emitter` | `~340 tri`, üçayaklı yansıtıcı reflektör |
| 11 | `HaulerCarryHook` | `item_catalog_glb_builder.py` | `Socket_Grip_Left`, `Socket_Grip_Right`, `Socket_Cargo_Clamp` | `~200 tri`, 2 kişilik tomruk/çelik maşası |
| 12 | `TimberFormworkBoard` | `expanded_9schools_kit_builder.py` | `Socket_Clamp_Left`, `Socket_Clamp_Right` | `~180 tri`, zıvanalı meşe kalıp panosu |
| 13 | `TimberWedgeShoringProp` | `expanded_9schools_kit_builder.py` | `Socket_Base`, `Socket_TopCap` | `~240 tri`, çift kamalı ahşap dikme |
| 14 | `IronScrewJackProp` | `expanded_9schools_kit_builder.py` | `Socket_Base`, `Socket_TopCap` | `~320 tri`, dövme demir vidalı kriko dikme |
| 15 | `SiteTarpaulinShed` | `expanded_9schools_kit_builder.py` | `Socket_Anchor_FL`, `Socket_Anchor_FR`, `Socket_Anchor_BL`, `Socket_Anchor_BR` | `~380 tri`, 4 kazıklı yağlı bez sundurma |
| 16 | `HandQuernStone` | `workshop_and_clan_generator.py` | `Socket_Interact`, `Socket_Hopper` | `~420 tri`, taş el değirmeni |
| 17 | `ConcreteMixingTrough` | `workshop_and_clan_generator.py` | `Socket_Interact`, `Socket_FluidSurface` | `~360 tri`, ağır beton karıştırma teknesi |
| 18 | `MortarSlakingTrough` | `workshop_and_clan_generator.py` | `Socket_Interact`, `Socket_FluidSurface` | `~340 tri`, kireç söndürme teknesi |
| 19 | `SiteBrazier` | `workshop_and_clan_generator.py` | `Socket_Base`, `Socket_Heat_Emitter` | `~280 tri`, delikli demir don-kür mangalı |
| 20 | `ContinuousPaddleMixer` | `workshop_and_clan_generator.py` | `Socket_Shaft_Drive`, `Socket_FluidSurface` | `~480 tri`, mekanik paletli beton mikseri |
| 21 | `WaterwheelAssembly` | `workshop_and_clan_generator.py` | `Socket_Water_Pivot`, `Socket_Shaft_Out` | `~680 tri`, akarsu çarkı & dişli şaft |
| 22 | `MechanicalAutoBellows` | `workshop_and_clan_generator.py` | `Socket_Shaft_Drive`, `Socket_Nozzle_Kiln` | `~360 tri`, kam tahrikli çift deri körük |
| 23 | `LogAndSteelCart` | `workshop_and_clan_generator.py` | `Socket_Handle_Pull`, `Socket_Cargo_Bed` | `~520 tri`, ağır tomruk & çelik taşıma arabası |

- **Doğrulama Kapısı:** `asset_validator.py` (%100 PASS — `BottomCenter_Zero`, `±%2` AABB, `COLOR_0` `MaterialID != 0`), `contact_sheet_renderer.py` ile **4 açılı `512×512` PNG** görsel denetimi, küresel Texture2D VRAM **`< 16.0 MB`** (`+0.0 MB` doku artışı).

---

### Faz R7 — Save/Load v4 Kalıcılığı, `.NET 10` Sözleşme Testleri ve Canlı PlayMode Kalite Kapısı (`PT-R1..PT-R12`)
- **Hedef ([DOK1 AK-37 .. AK-40](DOK1_HEDEF_VE_GEREKSINIMLER.md#7-doğrulanabilir-kabul-kriterleri-ak-01--ak-40)):** Tüm yeni verilerin kayıt/yükleme sürekliliğini ve tam performans/regresyon güvenliğini kanıtlamak.
- **Kapsam:**
  - `Stage1RigidTimberBridge` ikili kayıt formatının `BinaryFormatVersion = 3 -> 4` (v3 geriye uyumlu okuma korunarak) yükseltilmesi: `ConcreteMixKind`, `AirVoid01`, `ViscousConcreteSlurrySystem` donmuş/ıslak birikinti adaları, genişletilmiş `SiteMaterialPile` / `SiteSpoilPile` envanteri, `Pot-Life` sayaçları, `SiteTarpaulinShed` ve `Wheelbarrow` / `LogAndSteelCart` kütle verisi.
  - **`.NET 10 Release` (`TreatWarningsAsErrors=true`) Test Matrisi (`Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj`):**
    - `InventoryWeightAndEncumbranceTests`: `1..118` tekil eşya kütle/katman sözleşmesi, `35 kg` çanta tavanı, `<25 / 25–45 / 45–60 / >60 kg` yük bantları, `[F4]` bypass, `[C]` kristal filtresi.
    - `F2MultiSchoolStagingContractTests`: `[F2]` Aşama 1 şantiye kiti (cep basımı `0`), Aşama 3 `StoryIndex == 0` koruması (`ReinforcedConcrete`, `SteelFrame`, `StoneMasonry`), serbest tuğla/kolon yerçekimi düşüşü, ekol-bazlı HUD string doğrulaması.
    - `ViscousConcreteSlurryTests`: 4 karışım kimyası, su-altı `Roma/Horasan`, `-10 °C` `Hidrolik/Rezonans` donma & `SiteBrazier` koruması, kalıp içi yükselme vs kalıpsız slump puddle, `h > 1.20 m` dikmesiz hidrostatik blowout, `pot-life` ve kova iadesi.
    - `ToolSiteLinkDragTests`: `5.5 m` & `|ΔY| <= 1.6 m` bağ kopması, iskele mini-paleti, sürükle-bırak stok tüketimi, `0 B GC`.
    - `MedievalQolAndCascadingRealismTests`: 12 QoL sistemi + 12 zincirleme gerçekçilik kuralı (`[G]` drop-load, yağmur bozulması, saman kasası, `SiteSpoilPile`, metabolizma, merdiven 3-nokta teması, mekanik şaft `<= 8 m`).
    - Mevcut **554** testin tamamının (`%100`) yeşilde kalması ve 4 dondurulmuş akışkan dosyasında **`0 diff`**.
  - **Canlı Unity 6 PlayMode Doğrulama Kontrol Listesi (`PT-R1 .. PT-R12`):**
    - `PT-R1`: `<25 / 25-45 / 45-60 / >60 kg` bantları, Katman 3 cebine alınamayan `AshlarBlock`/`SteelHBeamColumn`, `[C]` kristal reddi ve `[F4]` Creative bypass.
    - `PT-R2`: `MasonryKiln` (`900/1450 °C`) -> `HandQuernStone`/`Windmill`/`Waterwheel` -> `ConcreteMixingTrough` -> 4 karışım üretimi.
    - `PT-R3`: Kalıpsız çimene dökümde katı kutu yerine `Slump Puddle` yayılımı + Su/Lav `0 diff` regresyon turu.
    - `PT-R4`: 4 yüzlü `TimberFormworkBoard` + `SteelRebarBundle` + dikme + `ParticleSystem` döküm + `IronTampingRod`/`WoodenFormworkMallet`/`ResonanceCompactionStaff` sıkıştırma + `h > 1.20 m` dikmesiz `Blowout` + erken/kürlü `Hold-Drag` kalıp sökümü.
    - `PT-R5`: Serbest dünyada `Green/Yellow/Red` hayaletler + desteksiz çapraz tuğla merdiveni/kolonun engellenmesi veya düşmesi.
    - `PT-R6`: `[F2]` 5 Ekol × Aşama `1..10` (Aşama 1 şantiye palet/araba kiti, Aşama 3 sıfır havada donatı/kolon) + Ekol-duyarlı HUD.
    - `PT-R7`: `ToolTrowel` + `MortarSlakingTrough` + `StoneBrickPallet` `5.5 m` bağlama + `Hold-Drag-Release` şaşırtmalı örme + 3B palet/tekne küçülmesi.
    - `PT-R8`: `BrickHod` + `LogAndSteelCart` + çift kovalı `PulleyCraneKit` + `ModularScaffoldingKit` mini-palet ile 2.–3. kat duvar örme & `ToolChalkLine`.
    - `PT-R9`: 12 QoL sistemi (`QuarryFeatherAndWedges`, `SawhorseRecipes`, `WaterwheelAssembly`+`MechanicalAutoBellows`+`ContinuousPaddleMixer`, el arabası `Quick-Dump`, `Site BOM`, parşömen stamp, `SiteBrazier`, `BeltedWorkLantern`/`TripodSiteFloodlight`, `HaulerCarryHook`, fırın toplu yakıt).
    - `PT-R10`: Zincirleme kurallar (`[G]` yük bırakıp kılıç çekme, yağmurda `SiteTarpaulinShed`, `pot-life` + su durulama, `StrawShippingCrate` kırılma, `SiteSpoilPile`, ağır iş kalori/su, dik merdiven çift-el engeli).
    - `PT-R11`: Tüm 23 yeni Blender `.glb` varlığının sahnede görsel ve soket doğrulaması.
    - `PT-R12`: Save/Load v4 + `Logs/perf_profile.log` (`FPS >= 100`, `GC Alloc = +0/+0/+0`, Texture VRAM `< 16.0 MB` (`+0.0 MB`), RAM `< 2.500 MB`, `0` konsol hata/uyarı) + `powershell -ExecutionPolicy Bypass -File scripts/quality-gate.ps1`.

---

## 5. İzlenebilirlik Matrisi (12 Zincirleme Kural, 12 QoL Sistemi ve `AK-01..AK-40` -> Faz Eşlemesi)

| Sistem / Kural / Kriter Grubu | İlgili Faz(lar) | Hedef Kabul Kriterleri |
|---|---|---|
| **3-Katmanlı Taşıma, `1..118` + `28` Eşya, `kg` Bantları, `[C]` Kristal, Anakronizm Temizliği** | `Faz R1`, `Faz R6`, `Faz R7` | `AK-01 .. AK-11`, `AK-36`, `AK-39` |
| **Serbest Hayalet, Yerçekimi, `[F2]` `5 × 10` Stage+Kit Sözleşmesi & Ekol HUD** | `Faz R2`, `Faz R7` | `AK-19 .. AK-25`, `AK-39` |
| **4 Beton Karışımı, 3 Sıkıştırma Aracı, `0.20 m` Bingham Sıvı, Su/Lav `0 diff`** | `Faz R3`, `Faz R6`, `Faz R7` | `AK-12 .. AK-18`, `AK-36`, `AK-38` |
| **Site-Link `Hold-Drag-Release`, `BrickHod`, `LogAndSteelCart`, İskele Paleti, `ToolChalkLine`** | `Faz R4`, `Faz R6`, `Faz R7` | `AK-26 .. AK-29`, `AK-36`, `AK-38` |
| **12 Tüm-Oyun QoL & Orta Çağ Yarı-Otomasyonu** | `Faz R4`, `Faz R5`, `Faz R6`, `Faz R7` | `AK-30`, `AK-31`, `AK-36`, `AK-40` |
| **12 Zincirleme Gerçekçilik Kuralı** (`[G]`, Yağmur/Branda, `Pot-Life`/İade, `Blowout`, `SpoilPile`, Saman Kasası, İskele Paleti, `[F4]`, Kalori/Su, Kova İadesi, Erken Yük/Don, Merdiven 3-Nokta) | `Faz R1`, `Faz R3`, `Faz R4`, `Faz R5`, `Faz R7` | `AK-04`, `AK-07`, `AK-32 .. AK-35`, `AK-37`, `AK-40` |

---

## 6. Onay ve Sonraki Adım

- Bu plan (**Faz R1 .. Faz R7**) doğrudan [DOK1](DOK1_HEDEF_VE_GEREKSINIMLER.md), [DOK2](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) ve [DOK3](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) bulgularına dayanmaktadır.
- **UYGULAMA BEKLEME DURUMU:** Kullanıcı onayı verilmeden hiçbir kod, shader, sahne veya varlık dosyasında değişiklik yapılmayacaktır. Kullanıcı onayı geldikten sonra `Faz R1`'den başlanarak her faz sonunda `.NET 10 Release` ve Unity 6 kalite kapılarından geçirilerek ilerlenecektir.
