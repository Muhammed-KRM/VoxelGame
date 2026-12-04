# DOK2 — Mevcut Kod Debug ve Akış Raporu: Yerleştirme, Çarpışma, Fizik ve İK Kök Nedenleri

> **📚 Belge Seti Navigasyonu (`docs/evrensel-fizik-ve-sabitleme/`):**
> - **DOK1:** [DOK1_HEDEF_VE_GEREKSINIMLER.md](DOK1_HEDEF_VE_GEREKSINIMLER.md) — *Hedef, Kilitlenen Kararlar (`Karar A1..A4`), Fiziksel Bağlayıcı Matrisi & Kabul Kriterleri (`AK-F01..AK-F22`)*
> - **DOK2 (Aktif):** [DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) — *Mevcut Kod Debug ve Akış Raporu (Satır Numaralı Denetim & Kök Nedenler)*
> - **DOK3:** [DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) — *Endüstri, Benzer Projeler ve Literatür Araştırması*
> - **DOK4:** [DOK4_ADIM_ADIM_GELISTIRME_PLANI.md](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md) — *Adım Adım Teknik Geliştirme ve Doğrulama Planı*
> - **Kardeş Mimari Seti:** [../modlanabilir-cekirdek-mimari/DOK1_HEDEF_VE_GEREKSINIMLER.md](../modlanabilir-cekirdek-mimari/DOK1_HEDEF_VE_GEREKSINIMLER.md) — *Modlanabilir Çekirdek Mimari & Katman Sözleşmeleri*

---

## 1. Yönetici Özeti: Mevcut Sistem Neden Kırılıyor?

Mevcut kod tabanı incelendiğinde, **iç içe geçme**, **özgür açının yok sayılması**, **çivisiz/aletsiz havada yapışma**, **kayan/devrilmeyen parçalar** ve **dünya hedefine vurmayan animasyon** sorunlarının birbirinden bağımsız hatalar değil, **8 temel mimari atlamadan (`bypass`)** kaynaklandığı tespit edilmiştir:

| Kök Neden Kodu | Özet Hata | Birincil Dosya & Satır Aralığı |
| :--- | :--- | :--- |
| **`KN-F1`** | `Quaternion.Angle > 18°` atlaması ve dar kapsamlı kalas çakışma testi (`Log/Post/Beam/Rafter/Voxel/Fixture` yok) | [Stage1RigidTimberBridge.cs](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L2837-L2860) |
| **`KN-F2`** | Zorla `seedIdx` ızgara ve `90°` açı kilidi; `[Ctrl]` kapısı yok | [Stage1RigidTimberBridge.cs](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L2076-L2155), [#L2321-L2727](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L2321-L2727) |
| **`KN-F3`** | Görünmez bedava `Pegged` bağları (`Plank`, `InclinedRafter`, `WattleWall`) — çivi/kavela/halat/alet kontrolü sıfır | [Stage1RigidTimberBridge.cs](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L1792-L1800), [#L2182-L2193](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L2182-L2193), [#L2862-L2909](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L2862-L2909), [#L3083-L3095](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L3083-L3095) |
| **`KN-F4`** | Eğim kayması (`tan(theta) > mu`) ve `< 4.5m` / tek parça `CoM` devrilmesinin statik çözücüde hiç çalışmaması | [TimberStaticEquilibriumSolver.cs](../../Assets/_Stratocraft/Physics/RigidTimber/TimberStaticEquilibriumSolver.cs#L258-L320), [#L452-L465](../../Assets/_Stratocraft/Physics/RigidTimber/TimberStaticEquilibriumSolver.cs#L452-L465) |
| **`KN-F5`** | `HingedDoor / WindowShutter / WallTorchSconce` erken `return true;` muafiyeti, `ignoreFlatDecksAndRoof: true`, yüzen kepenk & döşeme kırılınca düşmeyen mobilyalar | [Stage1TimberInteriorController.cs](../../Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs#L636-L693), [#L828-L837](../../Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs#L828-L837) |
| **`KN-F6`** | Gevşek parçalarda yalnızca yatay daire itmesi ve iskele/vinçlerde sıfır çarpışma testi | [WorldLooseBuildSystem.cs](../../Assets/_Stratocraft/Inventory/Systems/WorldLooseBuildSystem.cs#L155-L195), [BuildingSiteLogisticsController.cs](../../Assets/_Stratocraft/Character/BuildingSiteLogisticsController.cs#L701-L739), [#L789-L821](../../Assets/_Stratocraft/Character/BuildingSiteLogisticsController.cs#L789-L821) |
| **`KN-F7`** | XPBD parça-parça çarpışmasının yalnızca tek merkez küre (`<= 0.35m` yarıçap) kullanması | [XpbdRigidTimberSolver.cs](../../Assets/_Stratocraft/Physics/RigidTimber/XpbdRigidTimberSolver.cs#L268-L312) |
| **`KN-F8`** | İK el hedeflerinin yalnızca kamera uzayı ofseti kullanması, `Hold LMB + [F]` çakma sekansının olmaması & `[F]` tuşunun `KeyKickOrBash` ile çakışması | [Stage1ArticulatedRigAnimator.cs](../../Assets/_Stratocraft/Character/Stage1ArticulatedRigAnimator.cs#L951-L1188), [Stage1DirectionalCombatBridge.cs](../../Assets/_Stratocraft/Character/Stage1DirectionalCombatBridge.cs#L2445) |

---

## 2. Mevcut Akış ve Atlama (Bypass) Diyagramı

```mermaid
flowchart TD
    A["Oyuncu Sol Tık (PlankCarpentry)"] --> B["Stage1TimberPlacementPreviewController.cs#L1622\nTryEvaluateAndPlacePlankCarpentry(executePlace=false/true)"]
    B --> C{"Katman 1..4\nDirectPlank / RafterPlane / BeamDeck / WallFace"}
    C -->|"Ctrl kontrolu YOK!"| D["ZORLA 90° & seedIdx Izgarasina Kilitle\n(Oyuncu acisi & serbest pozisyon ezilir)"]
    C -->|"Eslesmezse Katman 5"| E["TrySolveFreeOrGroundSinglePlank (#L2729)\nKomsu kalasa oto-snap (#L2793-2824)"]
    D --> F["HasSinglePlankOverlapNear (#L2837)"]
    E --> F
    F -->|"Angle > 18° ise ATLA (#L2848)\nLog/Post/Beam/Voxel/Fixture YOK"| G["Capraz kalas / direk / tas icine GECER"]
    F -->|"Gecti"| H["AddBoxPieceInternal (#L2173)\nState = StaticAnchored"]
    H --> I["BondSinglePlankToNearbySupports (#L2862)\nveya primarySupportIdx fallback (#L2190)"]
    I --> J["BEDAVA TimberJoineryKind.Pegged BAGI!\n(Civi/Kavela=0, Alet=0, Animasyon=0)"]
    J --> K["ReevaluateStaticEquilibrium (#L5192)\nvisitedCount < 10 -> CoM devrilme ATLANIR (#L258)\nEgim tan(theta)>mu testi YOK!"]
    K --> L["Egilmis mertekte civi olmadan ASILI KALIR"]

    M["Mobilya / Kapi / Kepenk / Mesale"] --> N["TryValidateFixtureClearance (#L636)"]
    N -->|"HingedDoor / WindowShutter / WallTorchSconce"| O["ERKEN return true! (#L644-649)\nCarpmasiz / Havada Kepenk"]
    N -->|"Diger Mobilyalar"| P["DoesObbIntersectStructuralTimber\nignoreFlatDecksAndRoof: true (#L686)"]
```

---

## 3. Dosya ve Fonksiyon Bazlı Satır Numaralı Denetim

### 3.1. `Stage1RigidTimberBridge.cs` — Kalas, Mertek, Kütük ve Dal Örgü Yerleştirme & Bağlama

#### A. `HasSinglePlankOverlapNear` ([Stage1RigidTimberBridge.cs#L2837-L2860](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L2837-L2860))
- **Satır `#L2846-L2847`:** Döngü yalnızca `StaticAnchored` durumundaki `kind`, `Plank` ve `RoofSheathing` parçalarını kontrol eder. `DynamicActive` / `StaticLooseEntity` parçalar, `Log`, `Post`, `Beam`, `Rafter`, `TieBeam`, `RidgeBeam`, `Brace`, `worldChunks` vokselleri, `InteriorFixture` mobilyalar ve `LoosePartPoint` taş/odun yığınları **hiç sorgulanmaz**.
- **Satır `#L2848`:** `if (Quaternion.Angle(ToUnityQuat(_pieces[m].Rotation), rot) > 18f) continue;` satırı nedeniyle iki kalas arasındaki açı `18°`'den büyükse (ör. `30°`, `45°` veya `90°` çapraz) çarpışma testi tamamen atlanır. Sonuç: iki kalas aynı düzlemde birbirinin içinden geçer.
- **Satır `#L2850-L2855`:** Test yalnızca `invRot` eksenlerinde basit bir lokal AABB kesişimidir (`-0.045f` X/Z, `-0.015f` Y tolerans = `1.5..4.5 cm` iç içe geçmeye izin verir; hedeflenen `<= 2 mm` sınırının `7.5×..22.5×` üzerindedir). Gerçek `15`-eksenli 3B SAT yoktur.

#### B. `TryEvaluateAndPlacePlankCarpentry` ([Stage1RigidTimberBridge.cs#L2035-L2200](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L2035-L2200))
- **Satır `#L2076-L2140`:** Katman 1 (`TrySnapOntoDirectPlank`), Katman 2 (`TrySnapOntoInclinedRafterRoofPlane`), Katman 3 (`TrySnapOntoHorizontalBeamDeck`) ve Katman 4 (`TrySnapOntoWallFace`), `[Ctrl]` tuşu basılı olup olmadığına bakılmaksızın her karede zorla devreye girer.
- **Satır `#L2082`, `#L2099`, `#L2112`:** Sadece `mode == 3 && Mathf.Abs(manualTiltDeg) >= 5f` durumunda atlanır; yani normalde oyuncu `0°` eğimli kalas koyarken bile açısı ve konumu sürekli zorla kilitlenir.
- **Satır `#L2173` & `#L2182-L2193`:** `AddBoxPieceInternal` parçayı doğrudan `RigidTimberState.StaticAnchored` başlatır; hemen ardından `BondSinglePlankToNearbySupports` çağrılır. Hiçbir destek bulunamazsa bile `!placedOnGround && primarySupportIdx >= 0` dalında `#L2190` `AddBondInternal(primarySupportIdx, pIdx, TimberJoineryKind.Pegged, 0.20f, ToSysVec3(previewPos))` ile bedava `Pegged` bağ atar!

#### C. `TrySnapOntoDirectPlank` ([Stage1RigidTimberBridge.cs#L2321-L2420](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L2321-L2420))
- **Satır `#L2359-L2372`:** `crossDir` kontrolü yalnızca `90°` dik açıya zorlar (`Quaternion.LookRotation(hRight, hUp)`) ve `#L2365-L2366`'da `snU`/`snV` ızgarasına yuvarlar. Oyuncu mevcut kalasın üstüne `30°` veya `45°` çapraz tahta koyamaz; koymak isterse pozisyonu ve açısı zorla `0°` veya `90°` ızgarasına atlar.
- **Satır `#L2374-L2407`:** `sideDominant` ile oyuncunun baktığı yer yerine kalası otomatik olarak sağ/sol kenara veya uca iter (`[Ctrl]` olmadan bile).

#### D. `TrySnapOntoInclinedRafterRoofPlane` ([Stage1RigidTimberBridge.cs#L2422-L2550](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L2422-L2550))
- **Satır `#L2493-L2496`:** `rotQuarter` hesaplaması yalnızca `0°` (`bestRidgeAxis`) veya `90°` (`bestAxis`) döndürür; oyuncunun `manualYawDeg` ile verdiği `15°`/`45°` ara açılar `(rotQuarter & 1)` tarafından silinir.
- **Satır `#L2499-L2538`:** `seedIdx` araması `3.2 m` içindeki ilk aynı açılı `RoofSheathing` parçasını bulup `u` ve `v` koordinatlarını `stepU = boardSize.x + 0.002f` ve `stepV = boardSize.z + 0.002f` ızgarasına yuvarlar (`#L2525-L2528`). İlk parça (`seedIdx < 0`) konurken bile `#L2534-L2537` ızgaraya yuvarlar. `[Ctrl]` basılı değilken bile serbest kaydırma mümkün değildir.

#### E. `TrySnapOntoHorizontalBeamDeck` ([Stage1RigidTimberBridge.cs#L2577-L2688](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L2577-L2688)) & `TrySnapOntoWallFace` ([Stage1RigidTimberBridge.cs#L2690-L2727](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L2690-L2727))
- **Satır `#L2637-L2682`:** Kiriş üstünde de aynı şekilde `rotQuarter` `90°` kuantalaması ve `seedIdx` zorunlu ızgara adımı uygulanır.
- **Satır `#L2712-L2719`:** Duvar yüzüne kalas koyarken `snapY` yüksekliği `boardSize.x + 0.002f` katlarına yuvarlanır ve açı yalnızca tam yatay veya tam dik (`verticalPlank`) olabilir.

#### F. `TrySolveFreeOrGroundSinglePlank` ([Stage1RigidTimberBridge.cs#L2729-L2834](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L2729-L2834))
- **Satır `#L2747`:** `outRot = Quaternion.Euler(manualTiltDeg, manualYawDeg + extraYaw, 0f);` — Zemin/yüzey normali yerine dünyaya göre `Euler` döndürür; eğimli toprak veya taş yüzeyde kalasın ucu toprağa gömülür ya da havada kalır (yüzey normaline düz oturmaz).
- **Satır `#L2793-L2824`:** `Mathf.Abs(manualTiltDeg) < 5f` iken `0.42 m` mesafede komşu kalas varsa `[Ctrl]` basılı olmasa bile zorla yanına hizalar (`outRot = gRot; outPos = gp + ...`).

#### G. `BondSinglePlankToNearbySupports` ([Stage1RigidTimberBridge.cs#L2862-L2909](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L2862-L2909))
- **Satır `#L2866-L2868`:** Arama kutusu gerçek temas yerine `+0.16 m` (`X/Z`) ve `+0.24 m` (`Y`) şişirilmiştir (`16..24 cm` havadaki boşluğu bile temas sayar!).
- **Satır `#L2897` & `#L2905`:** Şişirilmiş kutuya giren en fazla `4` destek parçasıyla (veya `primarySupportIdx` ile) **hiçbir çivi, kavela, alet veya animasyon olmadan** `TimberJoineryKind.Pegged` (`650 kPa` çekme, `950 kPa` kesme — [ReducedAemBondEvaluator.cs#L40](../../Assets/_Stratocraft/Physics/RigidTimber/ReducedAemBondEvaluator.cs#L40)) bağı kurar.

#### H. Diğer Bedava `Pegged` Kaynakları (`InclinedRafter` & `WattleWall`)
- **[Stage1RigidTimberBridge.cs#L1792-L1800](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L1792-L1800):** `HorizontalSnapMode.InclinedRafter` ile mertek koyulduğunda her iki ucuna bedava `TimberJoineryKind.Pegged` bağı ve `AttachRafterJoineryHardwareVisual` ile bedava 3B bağlantı donanımı eklenir.
- **[Stage1RigidTimberBridge.cs#L3083-L3095](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L3083-L3095):** `TryPlacePrimitiveWattleWall` içinde dal örgü duvar `AddBoxPieceInternal` ile kurulup `#L3089-L3090`'da iki direğe bedava `TimberJoineryKind.Pegged` bağıyla bağlanır; bitki lifi/halat tüketimi ve bağlama animasyonu yoktur.

---

### 3.2. `Stage1TimberPlacementPreviewController.cs` — `[R]`, `[Ctrl]` ve `Sol Tık` Akışı

- **[Stage1TimberPlacementPreviewController.cs#L1491-L1513](../../Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs#L1491-L1513):**
  - `effectiveKind == TimberBuildPreviewKind.PlankCarpentry` iken `[R]` tuşu `plankYawStep` olarak `90f` (veya mode 3'te `45f`) döner; standart `15°` ve `[Shift+R]` `5°` ince açı desteği kalaslara kapatılmıştır.
  - `[Ctrl]` (`KeyCode.LeftControl` / `RightControl`) tuşu **hiç okunmaz** ve `TryEvaluateAndPlacePlankCarpentry` imzasında `snapHeld` parametresi dahi yoktur.
- **[Stage1TimberPlacementPreviewController.cs#L1658-L1745](../../Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs#L1658-L1745):**
  - `Input.GetMouseButtonDown(0)` (tek tık) doğrudan `executePlace: true` çağırarak parçayı hem yerleştirir hem de sabitlenmiş (`Pegged`) hale getirir. `Sol Tık Basılı Tut` (`GetMouseButton(0)`) tutma fazı ve `+ [F]` sabitleme tetikleyicisi mevcut değildir.

---

### 3.3. `TimberStaticEquilibriumSolver.cs`, `ReducedAemBondEvaluator.cs` & `RigidTimberTypes.cs` — Statik Çözücü ve Bağlayıcı Eksikleri

- **[TimberStaticEquilibriumSolver.cs#L258](../../Assets/_Stratocraft/Physics/RigidTimber/TimberStaticEquilibriumSolver.cs#L258):**
  ```csharp
  if (visitedCount >= 10 && (maxY - minY) >= 4.5f && anchoredPostCount >= 1 && anchoredPostCount <= 3 && totalMass > 1.0)
  ```
  Kütle merkezi (`CoM`) destek poligonu/çizgisi dışına taşma devrilme testi **yalnızca** `visitedCount >= 10` ve toplam yükseklik `>= 4.5 m` olan çok katlı yapılarda çalışır! Tekil bir kalasın, bir masanın veya alçak bir iskelenin ucundan ağırlık merkezi dışarı taşsa bile `CoM` devrilmesi **asla tetiklenmez**.
- **[TimberStaticEquilibriumSolver.cs#L452-L465](../../Assets/_Stratocraft/Physics/RigidTimber/TimberStaticEquilibriumSolver.cs#L452-L465):**
  `FrictionOnly` bağlarında kayma kontrolü yalnızca `accumLatN` (rüzgar + kırma çatı itmesi) ile yapılır. Bir parçanın oturduğu temas yüzeyinin eğim açısı $\theta$ üzerinden yerçekimi paralel bileşeni $F_{\parallel} = m g \sin\theta$ ile statik sürtünme sınırı $\mu_s m g \cos\theta$ karşılaştırılmaz ($\tan\theta > \mu_s$ kontrolü yoktur). Üstelik `EvaluateDirtyIslandWithSnow` içinde yalnızca `StaticAnchored` ve `visited[i] == 1` parçalar taranır.
- **[ReducedAemBondEvaluator.cs#L34-L47](../../Assets/_Stratocraft/Physics/RigidTimber/ReducedAemBondEvaluator.cs#L34-L47) & [RigidTimberTypes.cs#L9-L50](../../Assets/_Stratocraft/Physics/RigidTimber/RigidTimberTypes.cs#L9-L50):**
  - `RigidTimberState` yalnızca `StaticAnchored`, `DynamicActive`, `StaticLooseEntity` içerir; `RestingUnfastened` (sabitsiz, ağırlığıyla duran ve temas bozulunca uyanmaya hazır parça) durumu tanımlı değildir.
  - `TimberJoineryKind` içinde `WoodenPeg` (Tahta Çivi/Kavela), `WroughtIronNail` (Dövme Demir Çivi), `PlantFiberRope` (Bitki Lifi/Halat), `StoneDowel` (Taş Delik+Kama) ve `MortarJoint` (Samanlı Kil / Kireç Harcı — kuruma eğrili) ayrımı yoktur; hepsi tek `PeggedSpec` (`6.5e5f / 9.5e5f`) değerine sıkıştırılmıştır.

---

### 3.4. `Stage1TimberInteriorController.cs` — Mobilya Çarpışma Muafiyetleri ve Yüzen Eşyalar

- **[Stage1TimberInteriorController.cs#L644-L649](../../Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs#L644-L649):**
  `TryValidateFixtureClearance` fonksiyonunun ilk satırları `HingedDoor`, `WindowShutter` ve `WallTorchSconce` için koşulsuz `return true;` döndürür. Kapı/kepenk/meşale başka bir mobilya, baca kolonu veya ahşap kütük/duvar ile çakışsa dahi kontrol yapılmaz.
- **[Stage1TimberInteriorController.cs#L685-L690](../../Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs#L685-L690) & [Stage1RigidTimberBridge.cs#L4937-L4939](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L4937-L4939):**
  `DoesObbIntersectStructuralTimber` çağrısı `ignoreFlatDecksAndRoof: true` parametresiyle yapılır; bu bayrak `Plank`, `Rafter` ve `RoofSheathing` düzlemlerini çarpışma dışı bırakır. Üstelik `DoesObbIntersectStructuralTimber` yalnızca parça eksenlerine projeksiyon yapar (`obj` eksenleri ve `9` çapraz çarpım ekseni yoktur).
- **[Stage1TimberInteriorController.cs#L828-L837](../../Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs#L828-L837):**
  `HingedDoor` pencere/kapı boşluğu bulamazsa `return false;` ile reddedilir (`#L822-L826`), ancak `WindowShutter` için `TryMeasureWindowClearSpanAndHeight` `false` döndüğünde `else` dalı yoktur; kepenk boşluğa bakmadan havada yerleştirilir!
- **[Stage1TimberInteriorController.cs#L48-L88](../../Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs#L48-L88):**
  `InteriorFixture` sınıfında hız, kütle, yerçekimi veya alt destek takip alanı yoktur. `Stage1RigidTimberBridge` üzerinde bir döşeme kalası veya duvar `[K]` ile söküldüğünde ya da yıkıldığında üstündeki masa, sandık, yatak veya tezgâh havada asılı kalır.

---

### 3.5. `WorldLooseBuildSystem.cs` & `BuildingSiteLogisticsController.cs` — Gevşek Parça ve Şantiye İstasyon Açıkları

- **[WorldLooseBuildSystem.cs#L155-L195](../../Assets/_Stratocraft/Inventory/Systems/WorldLooseBuildSystem.cs#L155-L195):**
  `ComputePlacementPose`, mevcut gevşek parçaları yalnızca silindirik XZ mesafesi (`horizDist < (footprintR + otherR) * 0.62f`) ile iter. Yönlendirilmiş kutu (`OBB`) geometrisi, `Stage1RigidTimberBridge` yapısal elemanları (`Log/Post/Plank`) ve voksellere karşı 3B SAT yoktur; ayrıca eğik bir zemin normalinde bırakılan taş/odunun kayma kontrolü yoktur.
- **[BuildingSiteLogisticsController.cs#L701-L739](../../Assets/_Stratocraft/Character/BuildingSiteLogisticsController.cs#L701-L739) & [#L789-L821](../../Assets/_Stratocraft/Character/BuildingSiteLogisticsController.cs#L789-L821):**
  `TryPlaceScaffoldingModule` ve `TryPlacePulleyCrane`, yalnızca aktif slot kapasitesi ve maksimum kat sayısını (`6`/`10`) kontrol eder. İskelenin (`2×2×2 m`) veya döner kollu vincin bir duvarın, kütüğün, voksellerin veya başka bir istasyonun içinden geçip geçmediğini denetleyen hiçbir SAT / OBB testi yoktur.

---

### 3.6. `XpbdRigidTimberSolver.cs` — Küre-Küre İndirgemesi

- **[XpbdRigidTimberSolver.cs#L268-L312](../../Assets/_Stratocraft/Physics/RigidTimber/XpbdRigidTimberSolver.cs#L268-L312):**
  `SolvePieceToPieceContacts` dinamik cisimler arası çarpışmada her parçayı tek bir merkez küreye (`ri = MathF.Max(0.14f, MathF.Min(pieces[i].DiameterM * 0.5f, 0.35f))`) indirger! `2.20 m` uzunluğunda bir kalas veya `4.00 m` bir kütük düşerken, merkezleri `> 0.70 m` uzakta olduğu sürece uçları ve gövdesi diğer düşen/duran kalasların içinden geçer. Zemin çarpışması (`SolveGroundContactsForCylinder`, `#L322-L420`) 8 OBB köşesi ve 3 silindir noktası kullanmasına rağmen parça-parça çarpışması bu detaya sahip değildir.

---

### 3.7. `Stage1ArticulatedRigAnimator.cs` & `Stage1InteractivePlayController.cs` — Kamera Uzayı İK ve Giriş Çakışması

- **[Stage1ArticulatedRigAnimator.cs#L951-L980](../../Assets/_Stratocraft/Character/Stage1ArticulatedRigAnimator.cs#L951-L980) & [#L1042-L1188](../../Assets/_Stratocraft/Character/Stage1ArticulatedRigAnimator.cs#L1042-L1188):**
  `ComputeHeldItemFpsFramingAndGrip` hem sağ el (`desiredPalmR`) hem sol el (`desiredPalmL`) hedeflerini yalnızca `camTr.TransformPoint(baseRightLocal + actRightDelta * act)` ile kamera kadrajı içinde sabit bir yay olarak hesaplar. `#L1190-L1260`'daki `ApplyTwoBoneArmChain` doğrudan dünya koordinatı (`targetPalmGripWorld`) kabul ettiği halde, gerçek dünya üzerindeki çivi başına (`nailHeadWorldPos`) veya yerleştirilen kalas tutuş noktasına hedefleyen bir sabitleme İK durum makinesi mevcut değildir.
- **[Stage1DirectionalCombatBridge.cs#L2445](../../Assets/_Stratocraft/Character/Stage1DirectionalCombatBridge.cs#L2445) & [Stage1EscapeMenuAndSettingsController.cs#L86](../../Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs#L86):**
  `KeyCode.F` varsayılan olarak `Stage1GameSettings.KeyKickOrBash` tuşuna atanmıştır. Yeni tasarımda `Sol Tık Basılı Tut + [F]` kullanıldığında, yerleştirme tutma fazı aktifken `[F]` girdisi öncelikli olarak sabitleme sekansı tarafından tüketilmeli, tekme/kalkan darbesi tetiklenmemelidir.
- **[Stage1InteractivePlayController.cs#L4752-L4755](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L4752-L4755):**
  `[F4]` Yaratıcı Modu açıp kapatır (`_holsterCtrl.ToggleCreativeMode`), ancak fizik simülasyonunu dondurma (`FreezePhysics`) şalteri yoktur; Yaratıcı Mod ve fizik testi birbirinden ayrılmamıştır.

---

## 4. Özet: DOK3 ve DOK4'e Devredilen Mimari Gereksinimler

1. **`Stage1RigidTimberBridge`, `Stage1TimberInteriorController`, `WorldLooseBuildSystem` ve `BuildingSiteLogisticsController`** tek bir paylaşımlı `Universal3DSatGate` (OBB-OBB 15-eksen SAT + OBB-Cylinder + OBB-Voxel, `<= 2 mm` penetrasyon sınırı) kullanmalıdır (`KN-F1`, `KN-F5`, `KN-F6`).
2. **`TryEvaluateAndPlacePlankCarpentry`** ve **`ComputePlacementPose`** varsayılan olarak serbest açı (`[R]` `15°`/`5°`) ve sürekli yüzey-normal temas noktası üretmeli; `seedIdx`/kenar/paralel snap mantığı yalnızca `[Ctrl]` basılıyken çalışmalıdır (`KN-F2`).
3. **Tüm bedava `Pegged` bağları (`#L1796`, `#L2190`, `#L2897`, `#L3089`) kaldırılmalı**; tek `Sol Tık` parçayı `RestingUnfastened` / `DynamicActive` bırakmalı, `TimberStaticEquilibriumSolver` tüm destek poligonu/`CoM` taşması ve $\tan\theta > \mu_s$ eğim kaymasını her ölçekte (`1+` parça) çözmelidir (`KN-F3`, `KN-F4`).
4. **`XpbdRigidTimberSolver.SolvePieceToPieceContacts`** küre yaklaşımından `OBB-OBB` / `Capsule-OBB` temas çözümüne yükseltilmelidir (`KN-F7`).
5. **`Hold LMB + [F]`** için 3-şartlı bağlayıcı/alet doğrulayıcısı, temas noktası başına 3B çivi/ip/harç üretimi, tek-nokta burulma (`torsion`) ve `ApplyTwoBoneArmChain` üzerinden gerçek `nailHeadWorldPos` hedefli `3`-vuruşlu iki elli İK sekansı kurulmalıdır (`KN-F8`).
