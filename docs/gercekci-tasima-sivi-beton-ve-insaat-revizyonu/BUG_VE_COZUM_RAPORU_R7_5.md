# Faz R7.5 — Sistem Geneli Hata Denetimi, Kök Nedenler ve Çözüm Dokümanı

> **Tarih:** `2026-12-21`  
> **Kapsam:** Kullanıcı ilk canlı testi (tuğla örerken duvarın yıkılması, tamamlanan binada plan yazısının kaybolmaması) + `Faz R1–R7` çapraz sistem denetimi.  
> **Değişmez Kısıtlar:** `4` dondurulmuş akışkan dosyası = `0 diff`, `0 B/frame` kararlı-durum GC Alloc, `+0.0 MB` yeni Texture2D VRAM (`< 16.0 MB`), `0 Error / 0 Warning`, sıfır sabit mutlak yol, yalnızca Gemini 4 modelleri.

---

## 1. Tespit Edilen 7 Somut Hata (`BUG-1 .. BUG-7`)

| ID | Önem | Alan | Belirti (Kullanıcı / Denetim) | Kanıtlı Kök Neden (Dosya & Satır) |
| :--- | :---: | :--- | :--- | :--- |
| **`BUG-1A`** | **P0 (Kritik)** | Kâgir Fizik / Duvar Örme | 2B `Hold-Drag` ile 4–8 sıra tuğla duvar örülürken veya hemen sonrasında duvarın bir kısmı/sol ucu kırılıp yere dökülüyor. | `Assets/_Stratocraft/Physics/RigidTimber/TimberStaticEquilibriumSolver.cs:209-222`: `mortar != CobMud` iken `cureRatio01 < WetCureThreshold` durumunda **`stackedUncuredCourses >= 3`** kuralı pişmiş tuğla/kesme taş harcı (`Lime`, `Horasan`, `PortlandConcrete`) için de anında `WetMortarStackOverload` döndürüyor (`L1348-1359` → `Damage01 = 1.0f`, `BreakAllBondsForPieceFast`, `WakePieceDynamic`). |
| **`BUG-1B`** | **P0 (Kritik)** | Batch Tuğla Yerleştirme / Eğimli Arazi | Sürükle-bırak duvarında her tuğla tek tek eklenirken ara statik denge hesabı çalışıyor; eğimli çimende sol/sağ uç tuğlalar tam `isGrounded` ankrajı alamayabiliyor. | `Assets/_Stratocraft/Character/Stage1RigidTimberBridge.UniversalPhysics.cs:2810-2813` (`TryPlaceArchitecturalSchoolPiece`) her tekil tuğlada `ReevaluateStaticEquilibrium` + `FlushDirtyStaticTimberChunks` çağırıyor; `Stage1InteractivePlayController.cs:18865-18880` (`CommitActiveHoldDragAndApplyToWorld`) tüm duvar bitmeden dengeyi tetikliyor ve eğimli arazide `row == 0` için zemin kotu kontrolü yapmıyor. |
| **`BUG-2`** | **P0 (Kritik)** | Plan HUD / Tamamlanma Algısı | Bina tamamen tamamlansa bile sağ üstteki `PLAN` yazısı ve bazı hayaletler ekranda kalabiliyor. | `Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs:4557-4752` (`SyncBuiltNodesFromWorld`): (1) `matchTolM = 0.15f` gibi aşırı dar eşik ufak arazi eğimlerinde `325/326` takılmasına yol açıyor; (2) geçici hazırlık/destek düğümleri (`L0_DigPit`, `Formwork`, `ShoringProp`, `ArchCentering`) kalıp söküldüğünde veya direk dikildiğinde kalıcı elemanları bloke ediyor; (3) `DrawBlueprintStabilityHud` (`L3013-3018`) yalnızca `BuiltPieces >= TotalPieces` kontrolü yapıyor (tüm DAG düğümleri boş/tamamlanmış olsa bile kapanmayabiliyor). |
| **`BUG-3`** | **P1 (Yüksek)** | Mala HUD Çakışması | `[4] Mala` eldeyken ve tuğla örülürken üstte yanıltıcı biçimde `EVRENSEL SIVA & BADANA — [Sağ Tık] Sıva` banner'ı çıkıyor. | `Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs:4539-4553`: `ToolTrowel` dalı `_siteLinkDragSession.IsLinked` veya nişan alınan hedefin sıvanabilir duvar olup olmadığını kontrol etmeden sabit `EVRENSEL SIVA & BADANA` yazıyor. |
| **`BUG-4`** | **P1 (Yüksek)** | Faz R6 `.glb` Sahne Bağlantısı | `Faz R6`'da üretilen `23` `.glb` model registry'ye eklendi ama gerçek şantiye istasyonları (`SiteTarpaulinShed`, `SiteBrazier`, `HandQuernStone`, `ConcreteMixingTrough`, `MortarSlakingTrough`, `WaterwheelAssembly`, `ContinuousPaddleMixer`, `MechanicalAutoBellows`, `LogAndSteelCart`, `BrickHod`) hâlâ eski prosedürel `EmitBox` kutularla çiziliyor. | `Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs:2641-2650, 2709-2720`, `Stage1LogArchCartController.cs`, `Stage1HolsterAndBackpackController.cs` doğrudan `StructureRoleGlbRegistry.LoadConstructionRevisionGlbMeshCached(...)` çağırmıyor. |
| **`BUG-5`** | **P1 (Yüksek)** | Save/Load v4 Geri Yükleme | `Save/Load v4` (`BinaryFormatVersion = 4`) yükleme sırasında `SiteBom` geri geliyor ama viskoz beton birikintileri (`SlurryPuddles`), `SiteTarpaulinShed`, `SiteBrazier` ve `SiteMaterialPile` stokları sahne sistemlerine geri yazılmıyor. | `Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs:15722-15745` (`TryReadBinaryState`): `_revisionV4Payload` okunduktan sonra yalnızca `NearSiteBrazierHint`, `Weather*` ve `SiteBom` uygulanıyor; `ConcreteSlurrySystemRef` ve `SiteRigControllerRef` geri yükleme döngüleri eksik. |
| **`BUG-6`** | **P2 (Orta)** | `[F2]` Betonarme Stage 1 Şantiye Kiti | Oyuncu `[F2]` Betonarme Aşama 1 şantiyesini açtığında yağmur sundurması (`SiteTarpaulinShed`) ve don-kür mangalı (`SiteBrazier`) hazır olarak çıkmıyor. | `Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs:16341-16350` sadece palet/tekne/araba çıkarıyor; sundurma ve mangal spawn edilmiyor. |

---

## 2. Gerçek Hayat Mühendislik Karşılıkları & Çözüm Tasarımı

### `BUG-1A` & `BUG-1B` — Tuğla Duvar Örgüsü Stabilitesi
- **Gerçek Hayat:** Yaş çamur/kerpiç (`CobMud`) 2. sırada kendi ağırlığıyla yayılır; yumuşak kil harç (`Clay`) yaklaşık 5–6 sıraya kadar dayanır. Ancak ince derzli kireç (`Lime`), horasan (`Horasan`) ve Portland harçlı pişmiş tuğla / kesme taş duvarlar tek vardiyada **8–12 sıra (1.2 m'ye kadar)** sorunsuz örülür; yalnızca ıslak halde 13+ sıra dev duvar çıkılırsa ezilme/kayma riski oluşur.
- **Çözüm:**
  1. `TimberStaticEquilibriumSolver.cs`: `CobMud >= 2`, `Clay >= 6`, `Lime / Horasan / PortlandConcrete >= 13` olarak güncelle.
  2. `Stage1RigidTimberBridge.UniversalPhysics.cs`: `TryPlaceArchitecturalSchoolPiece` imzasına geriye uyumlu `bool deferStaticReeval = false` parametresi ekle.
  3. `Stage1InteractivePlayController.cs`: `CommitActiveHoldDragAndApplyToWorld` içinde tüm 2B duvar tuğlalarını `deferStaticReeval: true` ile aynı adaya yerleştir, eğimli arazide `row == 0` için `TryRaycastRenderedTerrainY` (`<= 0.35 m`) ile `isGrounded` ankrajını güçlendir, döngü bitiminde **tek seferde** `ReevaluateStaticEquilibrium` + `FlushDirtyStaticTimberChunks` çalıştır.

### `BUG-2` — Bina Tamamlanınca Plan HUD'ının & Hayaletlerin Temizlenmesi
- **Çözüm:**
  1. `Stage1TimberBlueprintPlannerController.cs` (`SyncBuiltNodesFromWorld`): Geçici düğümleri (`L0_DigPit`, `Formwork`, `ShoringProp`, `ArchCentering`) kalıcı yapı düğümlerinden ayır (`permanentTotal` vs `permanentBuilt`).
  2. Toleransları parça türüne uygunlaştır (`Post/Column: 0.35 m`, `Wall/Beam/Floor: 0.42 m`, `Roof: 0.55 m`).
  3. `permanentTotal > 0 && permanentBuilt >= permanentTotal` olduğunda `ClearAllNodes(keepUndoHistory: false)` + `[R7.5-PLAN-COMPLETE]` logu + Türkçe tamamlanma bildirimi üret.
  4. `DrawBlueprintStabilityHud` içinde DAG'de `ReadyDigCount == 0 && ReadyBuildCount == 0 && LockedCount == 0` ise kutuyu gizle.

### `BUG-3` — `[4] Mala` HUD Çakışması
- **Çözüm:** `Stage1InteractivePlayController.cs:4539-4553` içinde `_siteLinkDragSession.IsLinked` ise `EVRENSEL SIVA & BADANA` banner'ını bastır; bağlı değilken nişan hedefinde sıvanabilir duvar yoksa birleşik yönlendirme göster (*"Palete & Harca [Sağ Tık]: 2B Duvar Ör | Duvara [Sağ Tık]: Sıva/Badana ([R] Boya)"*).

### `BUG-4` — R6 `.glb` Modellerinin Gerçek Sahne İstasyonlarına Bağlanması
- **Çözüm:** `Stage1TimberSiteRigController.cs`, `Stage1LogArchCartController.cs` ve `Stage1HolsterAndBackpackController.cs` içinde `StructureRoleGlbRegistry.LoadConstructionRevisionGlbMeshCached(...)` öncelikli yükleme (null dönerse mevcut prosedürel fallback); `+0.0 MB` doku VRAM, `[R7.5-GLB-BIND]` logu. Bug B ayrı 3B tuğla/kalas palet geometrilerine dokunulmaz.

### `BUG-5` — Save/Load v4 Tam Geri Yükleme
- **Çözüm:** `Stage1RigidTimberBridge.cs` `TryReadBinaryState` içinde `SlurryPuddles` (`RestoreSlurryPuddles`), `SiteTarpaulinShed`, `SiteBrazier` ve `SiteMaterialPile` kayıtlarını bağlı `ConcreteSlurrySystemRef` ve `SiteRigControllerRef` üzerine eksiksiz geri yükle ve `[R7.5-SAVE-RESTORE]` logla.

### `BUG-6` — `[F2]` Betonarme Stage 1 Şantiye Kiti
- **Çözüm:** `ReinforcedConcrete` Stage 1 şantiyesine `SiteTarpaulinShed` ve `SiteBrazier` (yakılmış) ekle.

---

## 3. Paralel Sub-Ajan İş Dağılımı & Doğrulama Matrisi

| Sub-Ajan | Model | Sahip Dosyalar | Çözdüğü Hatalar |
| :--- | :--- | :--- | :--- |
| `Masonry Stability & HUD Fixer` | `Gemini Neon (High)` | `TimberStaticEquilibriumSolver.cs`, `Stage1InteractivePlayController.cs`, `Stage1RigidTimberBridge.UniversalPhysics.cs` | `BUG-1A`, `BUG-1B`, `BUG-3`, `BUG-6` |
| `Blueprint Auto-Clear Fixer` | `Gemini Neon (High)` | `Stage1TimberBlueprintPlannerController.cs` | `BUG-2` |
| `R6 GLB Scene Wiring Engineer` | `Gemini Carbon (High)` | `Stage1TimberSiteRigController.cs`, `Stage1LogArchCartController.cs`, `Stage1HolsterAndBackpackController.cs` | `BUG-4` |
| `SaveLoad v4 Restore & Tests Engineer` | `Gemini Carbon (High)` | `Stage1RigidTimberBridge.cs`, `BugFixR75RegressionTests.cs` | `BUG-5` + Regresyon Testleri |

### Doğrulama Kriterleri
1. **`.NET 10 Release`:** `BugFixR75RegressionTests` + `R1–R7` sözleşme testleri **`%100 PASS`**, `0 Error / 0 Warning`.
2. **Canlı Unity 6 (`6000.6.7f1`) PlayMode (`Screenshots/RevVerification/R7_5/`):**
   - `FixR75_01_TallBrickWall_NoCollapse.png`: 7–8 sıra 2B tuğla duvar 2 sn sonra sapasağlam ayakta (`0` düşme) + `EVRENSEL SIVA` çakışması yok.
   - `FixR75_02_PlanCompleted_HudCleared.png`: Bina planı tamamlandığında sağ üst `PLAN` yazısı ve hayaletler `%100` temizlenmiş.
   - `FixR75_03_RealStations_R6_GLBs.png`: `F2` Betonarme Stage 1 şantiyesinde gerçek R6 `.glb` istasyonları (`SiteTarpaulinShed`, `SiteBrazier`, `ConcreteMixingTrough`, `MortarSlakingTrough`, `HandQuernStone`).
   - `FixR75_04_SaveLoadV4_LiveRestore.png`: Save/Load v4 kayıt → temizle → geri yükleme sonrası sahnede tüm elemanların dönüşü (`[R7.5-SAVE-RESTORE]`).
3. **Hijyen:** `4` dondurulmuş akışkan dosyası **`0 diff`**, VRAM `< 16.0 MB`, `GC=+0/+0/+0`, `0` konsol hata/uyarı.
