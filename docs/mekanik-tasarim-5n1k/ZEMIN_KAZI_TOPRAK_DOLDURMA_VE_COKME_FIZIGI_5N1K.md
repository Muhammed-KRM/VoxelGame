# Alan 7 — Zemin Kazı, `[V]` Toprak Doldurma, `[C]` Madde Kristali ve 5 Ekol Çökme Fiziği / Save-Load (`COMPLETE_SPEC`)

> [!IMPORTANT]
> **Çift-Ajanlı 5N1K Tasarım Kapısı (Kural 11) — Final Karar: `VERDICT: COMPLETE_SPEC`**
> - **Ajan 1:** `Ajan 1 - Alan 7 Zemin Kazi ve Cokme` (Tur 1–3)
> - **Ajan 2:** `Ajan 2 - Alan 7 Zemin ve Cokme Denetci` (Taze bağlamlı, 3 tur — `28` ana açık + `3` cerrahi açık kapatıldı!)
> - **Uyum:** `DEC-01..DEC-05` (`0 diff` dondurulmuş 6 sıvı dosyası; yalnızca public `WakeFluidNeighborhood` API).

---

## 0. Mevcut Kod Doğrulaması & Kritik Bug / Çelişkiler

| Öncelik | Dosya:Satır | Doğrulanan Bug / Çelişki |
|---|---|---|
| **P0** | `Stage1MatterCrystalAndMiningController.cs:898,2992` | **`4x` Madde Duplikasyonu:** Kristal `64u` (`0.25` blok) çekip tam `1.0` blok (`256u`) yerleştiriyor! |
| **P0** | `MatterCrystalFilterPolicy.cs:22` vs `MiningController:2252,2581` | `ClayLump (33)` vakum listesinde eksik. |
| **P0** | `Stage1RigidTimberBridge.cs:9489,9791,10069`; `EquilibriumSolver:788` | `OnTerrainVoxelChanged` ve `Ground Watchdog` **yalnızca `Kind == Post`** güncelliyor → beton/çelik/taş binaların altı kazılınca havada asılı kalıyor! |
| **P0** | `Stage1RigidTimberBridge.cs:8981-8989,9027-9033` | `DEC-04` ihlali: beton/taş/çelik enkaz `[E]` ile toplanınca **Meşe Odunu / Kalas** veriliyor! |
| **P1** | `Stage1InteractivePlayController.cs:1021,11931,19773,20051` | `[V]` toprak modlarından `FlushLevel` ve `SlopeBlend` ölü kod (yalnız 2 mod çalışıyor). |
| **P1** | `Stage1InteractivePlayController.cs:11653-11706` | Kürek kazısı hep sabit `+2`, `Sand/Gravel -> Dirt`, `0` dayanıklılık kaybı, `0` `WakeFluid`. |
| **P1** | `WorldSaveSlotManager.cs:22`; `RigidTimberBridge:341,17149`; `PlayController:8256` | Şema uyumsuzluğu (`v4` vs `v5`), sabit `timber_cabin_state_v1.bin`, **çift `RestoreFromSaveV5`**, `CrystalStorage` ve `_droppedWorldItems` kaydedilmiyor! |
| **P1** | `Stage1RigidTimberBridge.cs:9580,14821,15651` | Asenkron collider bitmeden `cheb <= 1` köy evleri geçici **hayalet** (içinden geçilebilir) kalıyor. |
| **P1** | `Stage1InteractivePlayController.cs:11605-11612` | `DEC-01` ihlali: kürek plan direğine `r <= 0.65m` (`1.65m`) görünmez snap atıyor. |

---

## 1. Final v3 Kesin Kurallar (`28` Ana + `3` Cerrahi Açık Kapatıldı)

1. **Kesin `Q24.8` Kütle Muhasebesi (`0` Dupe, `0` Kayıp):**
   - `q24_8(density) = round(256.0f * clamp(density, 0, 127) / 127.0f)` (`FullDensity = 127 -> 256u`).
   - **Elle avuçlama `4x–7x` dupe fix:** Her `-38` density avuç = **`77u`** biriktirici (`_playerHandScoopAccQ24_8[matId]`); `>= 256u` olunca `1` tam topak verir (`min(computed, remainingCellQ24_8)` son kazıda `1/256` yuvarlama farkını sıfırlar!). Koşul: **`isCrouching && cam.forward.y <= -0.68 && !hitInteractable && !hitLooseItem && EP >= 2.0f`** (`||` değil **`&&`**!).
   - **`IsFlattenModeActive` (`rInt <= 6`, `Y ± 3`):** Ön geçişte `shavedQ24_8` / `neededFillQ24_8` hesaplanır; yetersizse **atomik iptal** (yarım uçurum yok!).
   - **`CreativeCreatedVoxelMask`:** 32-bit `BlokKokenDurumu` (`Bits 26..27`) dolu olduğu için **`Dictionary<ChunkKey, ulong[1024]>`** (chunk başına seyrek bitmask, `SalinityBitset` deseni; saf Survival'da `0 B`, Save v5 kalıcı). Survival'da vakum/kazıda bit=1 ise bit temizlenir ve **`0` Q24.8 / `0` drop** verilir! Creative'de `CrystalStorage` hiç değişmez.
2. **Kristal Güvenliği & `[V]` 4 Mod:**
   - Ekol 1..4 taşıyıcı temel hacmi (`r = 1.5m, 0 <= ΔY <= 2.0m`) altındaki `DogalKutle` `[C]` vakumuna kilitli. Klan/köy (`r = 2.5m`) izinsiz `[C]`/kürek kapalı.
   - `ClayLump` vakumu yalnız sahipsiz/kendi klan `_droppedWorldItems`'dan (raf/tezgâh/`BrickHod` dokunulmaz).
   - Başarısız uyanışta `AwakeningQuartz` `%100` iade; `CrystalStorage` eşya meta'sında saklanır.
   - `[V]` 4 mod: `0=FlushLevel` (`4` ana XZ komşu `>= 2` katı `density >= 64`, suyu `DEC-05` dışı API ile kaydırır), `1=NaturalMound`, `2=SlopeBlend` (`player.forward` ekseninde `Shape=3`, 3B ok, gerçek `q24_8`), `3=LooseClod`.
   - **`15.0s Ctrl+Z` (`LastSoilBatchId` / `LastFlattenUndoBatch`):** `expectedChunkVersion` doğrulamalı; `15s` içinde alan kazıldı/yapı eklendi ise atomik red + toast.
3. **Kürek Kazısı (`DEC-01`):** `r <= 0.65m` snap **silindi**; yalnızca crosshair ray OBB isabeti. `SubId==1`: `1.0m`, `SubId>=2`: toplam `4.0m` (`1.0m`/tık). `2×2` gerçek `density/127` Q24.8 (`Sand->SandPile`, `Clay->ClayLump`, `Gravel->Gravel`, `Dirt/Grass->LooseDirtClod`); `-0.5` dayanıklılık/dolu hücre, `1.5 EP`/vuruş.
4. **5 Ekol Çökme, `Warning1500ms` Histerezis & `DEC-04` Salvage:**
   - `OnTerrainVoxelChanged` ve `Ground Watchdog` **tüm 5 ekolü** (`Post/MasonryBlock/ConcreteElement/SteelHBeam/SteelDeck`) kapsar.
   - `ConcreteElement`: **`>= 2` karşıt kenar/köşe destekliyse anchored** (`density >= 64`; `LooseClod/Kar/Buz` sayılmaz). Eski `Flags & 2` kayıtlar `LegacyVerifiedStatic` ile 1 kez güvenli taranır.
   - Köy `bit1=1` yalnızca gerçek temel desteği kaybında yazılır; su+kayıp → köy NPC `Evacuate/RepairAlert`.
   - **`Warning1500ms` histerezis:** `>= 1.0 -> -dt` | `[0.92, 1.0) -> dondur` | `< 0.92 -> +0.50*dt` (`1.50s` tavan) + çatırdama SFX, toz, titreşim, ezilme uyarısı.
   - Ağır enkaz softlock yok: alet yoksa çıplak el **`[E]` `2.50s` itme (`<=400 kg`)** veya yongalama.
   - **`DEC-04` Salvage:** `2×2m` hücrede maks `12` birleştirilmiş yığın (`0 B GC`); **`SteelDeck -> CorrugatedSteelDeck (149)`**, `MasonryBlock -> gerçek matId (126/128/130)`, donatılı beton **`%50 SteelRebarMesh (145)`** + moloz.
5. **Hayalet Ev Önleme & Atomik Save/Load v5:**
   - `cheb <= 1` & dolu chunk: havuzlanmış parça-bazlı OBB/AABB proxy (kapı/kemer açık!), `5.0s` timeout → senkron `BakeMesh`.
   - **`_isWorldReady = false`:** Load sonrası **`3` kare** Watchdog/OnTerrainVoxelChanged kilitli (Frame 0 toplu çökme yok!).
   - **`timber_state_v5.bin` atomik yazım:** `.tmp → flush → CRC32+magic(SCTB)+v5 → .bak → File.Replace`. Tek `RestoreFromSaveV5` (RigidTimberBridge). `CrystalStorage`, `CreativeCreatedVoxelMask`, `TotalExcavated/Spoil` ve `ulong ItemGuid`'li `_droppedWorldItems` (`<=512`) dahil. `CurrentSaveSchemaVersion = 5`.

## 2. `[F2]` Genel Test Menüsü Senaryoları (Kural 7 — 5 Yeni)
1. `Excavation_RealYieldAndNoSnap`
2. `Soil_FourModesUndoAndWater`
3. `Crystal_ExactQ24_8AndCreativeMask`
4. `Collapse_FiveSchoolsHysteresisAndDec04`
5. `Village_ProxyAndAtomicSaveV5`

## 3. Ajan 2 Sorgulama Günlüğü (3 Tur)
- **Tur 1:** `INCOMPLETE` — 28 bulgu (`4x–7x` elle avuçlama dupe, `SteelDeck -> HBeam`, `DogalKutle` tünel exploit'i, `Concrete` 4 köşe desteği, atomik Save/Load, Frame 0 Watchdog).
- **Tur 2:** `INCOMPLETE` — 3 cerrahi nokta (`38u -> 77u`, `CreativeCreatedVoxelMask` chunk-bazlı scope, `Ctrl+Z` `expectedChunkVersion` iptali).
- **Tur 3:** **`VERDICT: COMPLETE_SPEC`** (son kazıda `min(computed, remainingCellQ24_8)` clamp notuyla).
