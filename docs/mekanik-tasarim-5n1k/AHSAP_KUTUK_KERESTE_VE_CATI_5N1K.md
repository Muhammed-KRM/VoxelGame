# Alan 2 — Ahşap, Kütük, Kereste Biçme, Çivileme/Zıvana, Yığma Kütük ve Çatı (`COMPLETE_SPEC`)

> [!IMPORTANT]
> **Çift-Ajanlı 5N1K Tasarım Kapısı (Kural 11) — Final Karar: `VERDICT: COMPLETE_SPEC`**
> - **Ajan 1:** `Ajan 1 - Alan 2 Ahsap ve Cati` (Tur 1–3)
> - **Ajan 2:** `Ajan 2 - Alan 2 Ahsap Denetci` (Taze bağlamlı, 3 tur — `22` ana açık + `4` cerrahi açık kapatıldı!)
> - **Uyum:** `DEC-01..DEC-05` (`0 diff` dondurulmuş 6 sıvı dosyası; yalnızca salt-okunur public API).
> - **Not:** C# kodu henüz değiştirilmemiştir; bu doküman kodlama öncesi onaylı algoritma spesifikasyonudur.

---

## 0. Mevcut Kod Doğrulaması & Kritik Bug / Çelişkiler

| Öncelik | Dosya:Satır | Doğrulanan Bug / Çelişki |
|---|---|---|
| **P0** | `Stage1TimberInteriorController.cs:5502-5552` | `DepositMilledBoardsToPileOrGround` `Mathf.Min(remaining, 12)` nedeniyle **13.+ tahtaları sessizce siliyor**; `ReusableFlitchCount` hiç üretilmiyor. |
| **P0** | `Stage1TimberInteriorController.cs:1170` | `SawhorseBench` `[K]` sökülürken `HasMountedPhysicalLog` kontrolü yok → sehpada duran kütük buharlaşıyor. |
| **P0** | `Stage1TimberInteriorController.cs:3570-3634` | `MechanicalSawmill` `omega >= 0.45 rad/s` şartını kontrol etmiyor, Survival'da 1 tıkta bitiyor. |
| **P0** | `Stage1RigidTimberBridge.cs:3193-3219` | `StepWoodSpeciesDecay` **ölü kod** (hiçbir yerden çağrılmıyor) ve `RoofSheathing`/`Lintel`/`Stud`/`FloorJoist`/`Stair`/`Door` eksik. |
| **P0** | `RigidTimberTypes.cs:304,346-372` | `WoodSpeciesSpec.BurnRate` hiçbir yerde okunmuyor (yangın/yanma bağlı değil). |
| **P0** | `Stage1InteractivePlayController.cs:6259-6265` | `[K]` sökümünde `7.0m` omuz taşıma izni katalogdaki `2.50m` (`4.50m` hafif) / `125 kg` sınırını deliyor. |
| **P0** | `TimberLogHarvestCatalog.cs:563,618` | `TrySplitTaperedLogAtOffset` `4.1 cm` dilim + `Math.Max(1,...)` ile **`~10×` `SplitFirewood` dupe**, `0` kerf ve `1-bit isDry` nem yıkımı. |
| **P0** | `Stage1RigidTimberBridge.cs:8980,9019,9163-9188` | `DEC-04` ihlali: tür (`Species`) yerine sabit `OakWood`, `RoofSheathing` kırılınca "Yarma Odun", `0.45/1.25m` çelişkisi. |
| **P0** | `Stage1RigidTimberBridge.cs:8460` & `UniversalPhysics.cs:1765` | `CompleteActivePendingFasteningImmediate` 2 çağrı noktasında aktif çakımı spam/save-load ile anında atlatmaya izin veriyor. |
| **P0** | `Stage1RigidTimberBridge.cs:8900,9112` & `PlayController:6297,6305` | `DEC-01` ihlali: `TryCutAimedPiece`, `TrySplitPieceAtWorldPoint`, `TryDismantleNearestIdleCart/RigKeyK` koni/yakınlık fallback'i kullanıyor. |
| **P1** | `UniversalPhysics.cs:1699,1769,2236,2270` | `TimberWoodSpecies.Pine` sabitlenmiş; `[Enter]` 0 temaslı hayaleti havada `RestingUnfastened` doğurabiliyor. |
| **P1** | `Stage1RigidTimberBridge.cs:5055-5057` | Üst yük hesabında `TimberWoodSpecies.Oak` sabitlenmiş; gerçek alt sıra okunmuyor. |
| **P1** | `Stage1TimberInteriorController.cs:609,1148-1158` | `[Shift+R]` işleyicisi yok; `HingedDoor` `[K]` sökümünde kapı buharlaşıyor; `SawCutProgress01` Save/Load dışı. |
| **P1** | `Stage1HolsterAndBackpackController.cs:175,4413,4421` | `TopDiameterM`/`AgeTier`/`W`/`T`/`Moisture01` kayboluyor; kalas kütlesi `count*len*14` tahmini. |
| **P2** | `Stage1RigidTimberBridge.cs:5441` vs `14006` | `VerticalWallGroove` uyarı 2 darbe derken 1 tıkta açılıyor. |

---

## 1. Final v3 Kesin Kurallar (22 Ana + 4 Cerrahi Açık Kapatıldı)

1. **`[Shift+R]` `%60` Kalıcı Kerf:** `KerfProgress01`, `KerfPresetId`, `KerfMillingTier`, `KerfSawmillMode` kütük üzerinde (`ShoulderLog`, `FallenLog`, `WorldItem`, Save v6) kalıcı taşınır. Bedava iptal yoktur; farklı kesit kilitlidir.
2. **`MechanicalSawmill` (`omega < 0.45 rad/s`):** Testere sıkışıp dondurur (`IsBladeJammed = true`, progress korunur, kırılmaz). `omega >= 0.45` olunca **oyuncu `[E]` onayıyla** devam eder.
3. **`PendingFastening` (`2/4` çivi iptali & tekil `locked`):** `[ESC]/[Q]/>8.8m` iptalinde `unseated = total - locked` envantere iade. Parça düşerse: **`intact = locked / 2` (floor)**, **`bent = locked - intact` (ceil)** (`locked=1 -> 0 sağlam / 1 eğik`).
4. **İki `CompleteActivePendingFasteningImmediate` Noktası Kapatıldı:** `:8460` ve `UniversalPhysics.cs:1765` kaldırılır! Aktif çakım sürerken yeni yerleşim reddedilir (`:1769` `Pine` sabiti gerçek `Species` olur).
5. **`Kalın → İnce → Kalın` Ezilme Domino:** Ortadaki ince ezilince/çürüyünce `WoodSplinters` + `BreakAllBonds` + `ReevaluateStaticEquilibrium` → üstteki kalın 1 sıra aşağı düşer/devrilir (`Oak` sabiti silinir).
6. **Açık `0.55m` `Post` Çukuru + Su (`DEC-05` `0 diff`):** Çukur suyu yalnızca read-only public API'den okunur; `pitWaterDepthM > 0.02f` → `groundContact = true` (`1.85x` Sınıf ≥4 / `1.25x` Sınıf ≤3) + `μ × 0.70`.
7. **`OuterPlasterStage >= 3` + Balta/`[Alt+L]`:** İlk vuruş yalnızca sıva kırar (`0` ahşap hasarı, `0` iade). Yağmur koruması **`OuterPlasterStage >= 3`** (dış yüz) kontrolüne bağlıdır.
8. **`Decay01` Eşik & Bakım:** `>= 0.75` sarı uyarı + küf + çatlak sesi; `>= 0.90` canlı yükte kırılır; `>= 0.90` söküm `%0` sağlam (`%25` yakacak odun). **Zift/Katran (`PinePitchTar`)** yalnız `< 0.75` iken (`-0.35`, `1` oyun günü kalkan).
9. **`BurnRate` Yangın & `BaseCharRatePerSec`:** **`BaseCharRatePerSec = 0.0085f`** (`CharDepth01 += 0.0085f * species.BurnRate * shieldMult * dt`). Yüzey çarpanı: çıplak `1.00x`, `Chinked (Stage 1-2)` `0.65x`, `Plastered (Stage 3-4)` `0.25x`. Hedef tam yanma süreleri (çıplak): **`Willow (1.45) ≈ 81 sn`**, **`Chestnut (0.85) ≈ 138 sn`**, **`Oak (0.72) ≈ 163 sn`**, **`Ironwood (0.38) ≈ 309 sn`**. Kalıcı dayanım: `1.0f - 0.50f * CharDepth01`; `>= 1.0f` kül+kömür+çökme. Yağmur/su/`O₂<0.12` söndürür.
10. **`TimberStackBundle` & Taşma Reddi:** `1` paket = maks **`20` tahta** (`DEC-02` fiziksel!). Hücre başına maks **`4` paket** (`MaxBundlesPerSpawnCell = 4`); doluysa **`r = 1..2`** (`<= 24` komşu) spiral arama yapılır; hepsi doluysa **kesim başlatılmadan reddedilir** (`0` silinme, `0 B GC`).
11. **`HingedDoor` `[K]` (`DEC-02`):** Envantere girmez! Eller boş ve `MassKg <= 125` → iki ele `CompositeDoor`; doluysa `1.4m` öne fiziksel kapı düşer (`IsGlassShattered` korunur).
12. **`StepWoodSpeciesDecay` Denge:** Sabit `0.85` kaldırılır. Sınıf 5 yağmurda **`~2.5` oyun günü** (havada) / **`~1.2` oyun günü** (zemin/su); kuruma **`0.002/sn`**; `Lintel/Stud/FloorJoist/Stair/Door/RoofSheathing` dahil; çatı altı muaf.
13. **Yağmur Altında `Sawhorse` & Islak Sıva:** Açık yağmurda biçilen kereste `Moisture01 = max(cur, 0.55f)`; `Stage 2` ıslak sıva yıkanır (`-> 0`).
14. **Don (`< 0°C`):** `Decay = 0.0x`; `Moisture01 > 0.50` ıslak ahşap `0.90x` kırılganlık; ateş yakını (`<=4.5m`) çözülür.
15. **`TrySplitTaperedLogAtOffset` **`~10×` Dupe Fix & Tek Kerf:** Min dilim `0.25m`, **tek kerf sabiti `SplitKerfM = 0.005f` (`5 mm`, `kerfHalf = 0.0025f`)** (`TrySplitPieceAtWorldPoint:9189`'daki eski `0.05f` silinir!). `outFirewoodUnits = floor((trimmedVol + residualVol) / 0.006f)`, `residualVol` korunur, `float Moisture01` tam kopyalanır.
16. **`ReusableFlitch` Sonsuz Döngü Fix:** `SawmillSourceKind { RoundLog=0, Flitch=1, SawnPlank=2 }`. `Flitch` dairesel paketlemeye girmez; çıktı `<= 0.92 * flitchVol` ve yeni `Flitch` üretmez!
17. **Çivi `[K]` Söküm Oranı & `0.60m`:** **`%60` sağlam / `%30` eğik (`BentIronNail`) / `%10` kırık**, **`XP = 0`**. `MinSplitSegmentLengthM = 0.60f` + gerçek `Species`.
18. **`DEC-01` + Klan + CAS:** `:9112`, `:8900`, `:6297`, `:6305` strict OBB crosshair + `CanPlayerModifyInClaim` + `PieceLockVersion` CAS kilidi.
19. **Creative `[F4]`:** `DEC-02` fiziksel proxy; balta `StaticAnchored` **`3.0s` 2-tık güvenlik** (Alan 1 Balyoz `B12` ile tek standart); boş sehpada otomatik `Pine` yaratma kaldırılır.
20. **`[V]` Tek Öncelik Ağacı:** `(1) Balta 4 kip → (2) Omuz Kütük/Kalas → (3) 4 Toprak Modu → (4) SteelXBraceAndDeck`. Hotbar üstü sabit etiket `[V] Aktif: <Mod>`.
21. **`|D_alt - D_üst| > 8cm` Hava Sızıntısı UX:** Sarı önizleme + duvarda rüzgâr partikülü + yalıtım HUD `-%X (Yosun/kil ile chink yap)`.
22. **Save/Load v6:** `TopDiameterM`, `AgeTier`, `Moisture01`, `OuterPlasterStage`, `CharDepth01`, `KerfProgress01`, `KerfPresetId`, `KerfMillingTier`, `ResidualFirewoodVolM3`, `SawmillSourceKind`, `IsBladeJammed`, `PieceLockVersion`.

## 2. `[F2]` Genel Test Menüsü Senaryoları (Kural 7 — `WoodAndMillingU1U3`)
1. `U3_SawhorsePartialKerfUnload`
2. `U3_SawmillOmegaJamAndBundleOverflow`
3. `U3_PendingFastening2of4Cancel`
4. `U1_DecayWillowVsIronwoodRainPit`
5. `U1_FireBurnRateAndPlasterShield`
6. `U3_HingedDoorAndShoringDoubleConfirm`

## 3. Ajan 2 Sorgulama Günlüğü (3 Tur)
- **Tur 1:** `INCOMPLETE` — 22 somut açık (`~10×` `SplitFirewood` dupe, `Flitch` döngüsü, `Sawhorse` `%60` iptal, `PendingFastening` kısmi çivi, `14 dk` Willow çürüme, `[V]` çakışması).
- **Tur 2:** `INCOMPLETE` — 4 cerrahi açık (`UniversalPhysics.cs:1765` 2. `CompleteActivePendingFasteningImmediate`, 5. kesim spiral doluluk, `BaseCharRatePerSec`, `locked` floor/ceil + `5mm` tek kerf).
- **Tur 3:** **`VERDICT: COMPLETE_SPEC`** (`Oak.BurnRate=0.72 -> ~163 sn` düzeltme notu dahil).
