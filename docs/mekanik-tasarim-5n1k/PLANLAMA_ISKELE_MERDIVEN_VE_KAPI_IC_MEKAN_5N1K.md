# Alan 5 — İzometrik `[N]` Planlama, İskele, Dik Tırmanma Merdiveni, Bileşik Kapı ve İç Mekan (`COMPLETE_SPEC`)

> [!IMPORTANT]
> **Çift-Ajanlı 5N1K Tasarım Kapısı (Kural 11) — Final Karar: `VERDICT: COMPLETE_SPEC`**
> - **Ajan 1:** `Ajan 1 - Alan 5 Plan Iskele Kapi` (Tur 1–2)
> - **Ajan 2:** `Ajan 2 - Alan 5 Plan Iskele Kapi Denetci` (Taze bağlamlı, 2 tur — `24/24` açık kapatıldı!)
> - **Uyum:** `DEC-01..DEC-05` (`0 diff` dondurulmuş 6 sıvı dosyası).

---

## 0. Mevcut Kod Doğrulaması & Kritik Bug / Çelişkiler

| Öncelik | Dosya:Satır | Doğrulanan Bug / Çelişki |
|---|---|---|
| **P0** | `TimberCabinInteriorSystem.cs:581` | **Sonsuz Oksijen Bug'ı:** `next.Oxygen01 <= 0f && isLit ? 1.0f : next.Oxygen01` — ateş yanarken O₂ `%0`'a inince `%100`'e sıfırlanıyor! |
| **P0** | `Stage1TimberInteriorController.cs:2756-2771` | `[Shift+E]` iç sürgüsü kapının **dışından, açıkken ve yerde kopukken** de kilitlenebiliyor! |
| **P0** | `Stage1TimberInteriorController.cs:5588` | `supIdx >= 0 ? supIdx : 0` — geçerli söve yoksa kapıyı dünyadaki **0 numaralı rastgele direğe** bağlıyor! |
| **P0** | `Stage1TimberBlueprintPlannerController.cs:4911-4926` | Plan `%100` tamamlanınca **`architectCam.Exit()` çağrılmıyor** (kamera/imleç asılı kalabiliyor). |
| **P0** | `Stage1TimberSiteRigController.cs:8210-8355` | `WoodScaffolding` `Mathf.Clamp(±0.86f)` görünmez hapishane; aşırı yük kırılması/düşme hasarı yok. |
| **P1** | `Stage1TimberBlueprintPlannerController.cs:81,437`; `PlayController:19846` | `MaxStories=4` vs `Clamp(0,2)` (3 kat); `2.60m` vs `2.95m` kot kayması! |
| **P1** | `Stage1TimberBlueprintPlannerController.cs:555-586` | Legacy `_undoStack` + `_cachedGuidedHintIsLegacy` `ModularBuildingPlanGraph` ile split-brain! |
| **P1** | `HingedCompositeDoorSystem.cs:141,528,562`; `InteriorController:5575,5896` | Çift yön `±110°` vs `95°` vs `90°` çelişkisi; sürgü `0.08` vs `0.12 rad`; ölü ternary `hingeCount=2`; **`LeatherStrapHinge` yağmurda `125 sn`'de kopuyor!** |
| **P1** | `ModularBuildingPlanGraph.cs:1633-1657,1925-1960` | Merdivensiz 2-4 katlı plan onaylanabiliyor; `3→1` küçültmede direk üst kotu `BuiltLocked` kalıyor (`0.35f` vs `0.15f`). |
| **P1** | `Stage1InteractivePlayController.cs:5538,20379,20516` | Merdiven 3-nokta geç tetikleme (titreme) + ortada yük alınca havada asılı kalma; `TryFindNearbyScaffoldMiniPallet` `DEC-01` proximity fallback! |
| **P1** | `Stage1TimberSiteRigController.cs:7845`; `InteriorController:1097,3701,4800` | Herhangi bir rig sökülünce `_heldLadderRigId` sıfırlanıyor; `hasRoof=true` varsayılanı; odun rafı büyülü `*=0.50` duman emici; `OpenAtmosphereThresholdVoxels=64` büyük kapalı salon bug'ı. |

---

## 1. Final v2 Kesin Kurallar (`24/24` Madde Kapatıldı)

1. **Tek Planlayıcı Kaynak (`B5-12` temizliği):** Legacy serbest köşe/`_undoStack`/`2.60f` kaldırılır → tek kaynak **`ModularBuildingPlanGraph` (`MaxStories = 4`, `idx 0..3`, `StoryHeightM = 2.95f`)**.
2. **`3→1` Küçültme & Onaylı Plana Oda Ekleme:** `BaseY + 0.15f` taban kot kilidi. Üst katta `BuiltLocked` yok ama kazılmış çukur/iskele/malzeme varsa **modal onay** (hayalet silinir, gerçek çukur/iskele korunur). Onaylı plana `[N]` ile 1 oda ekleme ortak `WallBay` paylaşır (`0` çift çukur). `30m` plan klan dışına taşamaz (`IssueClanBorder = 7`).
3. **Merdivensiz Çok Kat Engeli + `[Otomatik Merdiven Ekle]`:** `StoryCount >= 2` ve merdivensiz ise `IssueMissingStairwell = 6` onay engeli + tek tık **`[Otomatik Merdiven Ekle]`** butonu + yeşil `1×2` / `1×1` vurgu. `%100` tamamlanınca `ClearAllNodes` + `IsDrawingModeActive=false` + **`architectCam?.Exit()`**.
4. **İskele, Merdiven & `_heldLadderRigId`:**
   - `WoodScaffolding` `Mathf.Clamp(±0.86f)` kalkar; korkuluk yoksa serbest düşüş (`>3.50m`, **`8.5 HP/m`**, Creative `0 HP`).
   - Alt iskele yıkılırsa üst kule zincirleme çöker, `<=24` tuğla + `<=2` harç kayıpsız düşer (`DEC-03` harç birikintisi).
   - Mini-palet CAS/lock + **`DEC-01` strict crosshair (`<=2.60m`)** (`TryFindNearbyScaffoldMiniPallet` silinir).
   - `SimpleWoodenLadder` fiziksel `DEC-02`.
   - `ClearHeldLadderState()` **5 olayın tamamında** (düşüş, ölüm, `[F4]` ışınlanma, `removedRig.RigId == _heldLadderRigId` yıkımı, zincirleme çökme) çalışır.
5. **Bileşik Kapı (`0°..90°` tek yön):**
   - `SupportPieceIdx = -1` → montaj **red** (`0` fallback silindi); `OppositeJambPieceIdx` + `LintelPieceIdx` bağlanır; `hingeCount = massKg > 100 ? 3 : 2`.
   - **`BoltMaxClosedAngleRad = 0.12f`** (`0.08f` silindi). `[Shift+E]`: klan yetkili && `!IsBrokenFree` && `OppositeJamb != -1` && `|angle| <= 0.12f` && **`dot > 0.15f && signedPlaneDist >= 0.25m && roomInteriorCheck`**.
   - **Dışarıda ölme softlock yok:** Kendi/klan evinde dışarıdan balta/balyoz ile sürgü kırılabilir (`HP=60`, balta `20`, balyoz `30`; kanat sağlam kalır).
   - **`OppositeJamb` kırılması:** `IsBolted = false`, `-90°..+90°` boşluğa esner + uyarı. **`Lintel` kırılması:** üst duvar `Reevaluate` + kapı `BrokenFreeFalling`.
   - **Kırık cam tamiri:** `[E]` + `1 GlassPane`. `[K]` sökümde `DEC-01` crosshair ve `IsGlassShattered` korunur.
   - **`LeatherStrapHinge` dengesi:** yağmur **`0.0005/sn` (~33 dk)**, kuru `0.0001/sn`, çatı altında `0`, Creative `0`, deri yağıyla tamir.
6. **Birleşik `RoomAtmosphereSnapshot` & `Oxygen01`:**
   - `hasRoof = false` varsayılan; kuru odun rafı duman hilesi silindi.
   - `OpenAtmosphere` yalnızca **`skyVisibleCount > 0 || !hasRoof`** (**`64` voksel eşiği büyük kapalı salonu açık saymaz**; `MaxFloodFillNodes` tavanına çarpsa bile sahte açık atmosfer ilan etmez!).
   - **`1.0f` reset silindi!** `Oxygen01 <= 0.12f` → ateş söner (`ExtinguishedByChoke`) + **`2 HP/sn` hipoksi** (`0.0f` → `10 HP/sn`). Ölümde yatak `O₂ < 0.12f`/dumanlıysa **güvenli dış spawn fallback**.
   - Açık kapı/pencere: `O₂ += 0.15 * openAreaM2 * dt`, ısı çekimi `0.08 * openAreaM2 * dt`.

## 2. `[F2]` Genel Test Menüsü Senaryoları (Kural 7 — 4 Yeni)
1. `Plan_MultiStoryShrinkAndCompleteDag`
2. `Scaffold_ThreePointCascadeAndFall`
3. `Door_BoltInsideBreakJambLintelGlass`
4. `Interior_LargeRoomChimneyAndOxygen`

## 3. Ajan 2 Sorgulama Günlüğü (2 Tur)
- **Tur 1:** `INCOMPLETE` — 24 bulgu (**`Oxygen01 <= 0 -> 1.0f` bug'ı**, `Clamp(0,2)` vs `MaxStories=4`, `2.60m` vs `2.95m`, `LeatherStrapHinge` `125 sn`, `OpenAtmosphereThreshold=64`, dışarıdan sürgü kilidi).
- **Tur 2:** **`VERDICT: COMPLETE_SPEC`** (`MaxFloodFillNodes` tavan notu ile `3→1` modal + `B5-12` temizliğinin tek commit'te yapılması notu eklendi).
