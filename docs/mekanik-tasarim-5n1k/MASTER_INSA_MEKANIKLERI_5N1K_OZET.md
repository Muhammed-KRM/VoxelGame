# Stratocraft — Tüm İnşa Mekanikleri Çift-Ajanlı 5N1K Master Denetim & Uygulama Yol Haritası

> [!IMPORTANT]
> **Kapsam & Başarı Özeti (`2026-12-29` — Devir `#134`)**
> Oyundaki **tüm 7 inşa mekanik alanı**, Kural 11 ([GEMINI.md](file:///d:/oyun/.agents/rules/GEMINI.md)) ve [stratocraft-mechanic-5n1k-design](file:///d:/oyun/.agents/skills/stratocraft-mechanic-5n1k-design/SKILL.md) kapsamında **Ajan 1 (5N1K Tasarımcı) + Taze Bağlamlı Ajan 2 (Acımasız Denetçi)** ile satır satır incelendi.
> - **Toplam Onay:** **`7 / 7 VERDICT: COMPLETE_SPEC`**
> - **Kod Yazmadan Önce Yakalanıp Kapatılan Açık / Exploit / Çelişki:** **`186` madde**
> - **Kırmızı Çizgi (`DEC-05`):** 6 dondurulmuş akışkan dosyasına **`0 diff`** (`DEC-01..DEC-05` %100 uyumlu).
> - **Durum:** Tamamı **kodlamaya hazır doküman** aşamasındadır (C# kodu henüz değiştirilmemiştir).

---

## 1. Onaylanan 7 `COMPLETE_SPEC` Dokümanı (Alan İndeksi)

| Alan | Doküman | Kapsam | Kapatılan Bulgu | Final Karar |
| :-: | :--- | :--- | :-: | :-: |
| **1** | [TUGLA_YERLESTIRME_SOKME_VE_YIKIM_5N1K.md](TUGLA_YERLESTIRME_SOKME_VE_YIKIM_5N1K.md) | Tuğla yerleştirme, `0.02f` taze harç geri sökme, `Ctrl+Z` sıra geri alma, üst yük/sıva/boya kilidi, keski/çekiç/balyoz/TNT yıkım zinciri | `35` (7 çelişki + 22 senaryo + 6 cerrahi) | **`COMPLETE_SPEC`** |
| **2** | [AHSAP_KUTUK_KERESTE_VE_CATI_5N1K.md](AHSAP_KUTUK_KERESTE_VE_CATI_5N1K.md) | Ağaç/kütük çap-yaş-tür korunumu, direk çukuru, `Sawhorse`/`Sawmill`, çivileme/zıvana, yığma kütük, çatı, çürüme, yangın | `26` (22 ana + 4 cerrahi) | **`COMPLETE_SPEC`** |
| **3** | [BETONARME_KALIP_SIVI_BETON_VE_KUR_5N1K.md](BETONARME_KALIP_SIVI_BETON_VE_KUR_5N1K.md) | Kalıp, donatı, klinker/değirmen, mikser, `DualBuckets` `Pot-Life`, viskoz sıvı beton, şişleme/tokmak/rezonans asası, `Blowout`, `Nurse-Saul` | `32` (29 ana + 3 matematik) | **`COMPLETE_SPEC`** |
| **4** | [CELIK_ISKELET_VE_TAS_KEMER_5N1K.md](CELIK_ISKELET_VE_TAS_KEMER_5N1K.md) | Çelik H-kolon/kiriş, `Unbolted→Snug→FullTorque`, `SteelDeck`, pas/yangın, taş ocağı kaması, 4-yüz yontma, kemer kalıbı & Heyman | `24` (`ToolMasonChisel` Alan 1 birleşimi dahil) | **`COMPLETE_SPEC`** |
| **5** | [PLANLAMA_ISKELE_MERDIVEN_VE_KAPI_IC_MEKAN_5N1K.md](PLANLAMA_ISKELE_MERDIVEN_VE_KAPI_IC_MEKAN_5N1K.md) | `[N]` izometrik plan (`4` kat, `2.95m`), `WoodScaffolding`, dik merdiven `3-nokta`, bileşik kapı (`0°..90°` tek yön + iç sürgü), şömine/O₂ | `24` | **`COMPLETE_SPEC`** |
| **6** | [SANTIYE_LOJISTIGI_TASIMA_VE_URETIM_ISTASYONLARI_5N1K.md](SANTIYE_LOJISTIGI_TASIMA_VE_URETIM_ISTASYONLARI_5N1K.md) | `DEC-02` fiziksel taşıma, `35 kg` tavan, el arabası/`LogArchCart`/`BrickHod`/`PalletSled`, `ToolSiteLink`, kalıp→raf→`ClampKiln` | `27` (24 ana + 3 cerrahi) | **`COMPLETE_SPEC`** |
| **7** | [ZEMIN_KAZI_TOPRAK_DOLDURMA_VE_COKME_FIZIGI_5N1K.md](ZEMIN_KAZI_TOPRAK_DOLDURMA_VE_COKME_FIZIGI_5N1K.md) | Kürek kazısı, `[V]` 4 toprak modu, `[C]` Kristal `Q24.8`, 5 ekol çökme & `Warning1500ms`, köy proxy collider, atomik Save/Load `v5` | `31` (28 ana + 3 cerrahi) | **`COMPLETE_SPEC`** |

*(Toplam: **`199` madde** — `35 + 26 + 32 + 24 + 24 + 27 + 31 = 199` alt açık/çelişki tek tek sorgulanıp kapatıldı; `[F2]` Genel Test Menüsüne toplam **`33` yeni doğrulama senaryosu** planlandı!)*

---

## 2. Çapraz Alanlarda Yakalanan En Kritik `P0` Bug ve Exploit'ler (İlk Uygulama Öncelikleri)

### Dalga 1 — Kritik Dupe, Taşlaşma, Oksijen & Softlock Düzeltmeleri (`P0`)
1. **`[F4]` 1 sn aç-kapa tüm dünyayı taşlaştırıyor** (Alan 1 & 3): `Stage1RigidTimberBridge.cs:10828-10834` + `PlayController:15960`.
2. **Yeni konan tuğla ilk saniyede kilitli (`cure01 = 0.25f >= 0.15f`)** (Alan 1): `PlayController:16689, 18535, 21249` → `0.02f`.
3. **Sonsuz Oksijen Bug'ı (`Oxygen01 <= 0 -> 1.0f`)** (Alan 5): `TimberCabinInteriorSystem.cs:581`.
4. **3 Ayrı Madde Duplikasyon Exploit'i:**
   - **Alan 7:** Kristal `64u` (`0.25`) çekip `1.0` blok (`256u`) koyma (`4×`) + elle avuçlama `4×–7×` (`-38` density = `77u` biriktirici!).
   - **Alan 2:** `TrySplitTaperedLogAtOffset` `4.1 cm` dilimle **`~10×` `SplitFirewood`** + `ReusableFlitch` sonsuz döngü.
   - **Alan 1:** `PieceId % 4` `%100` iade exploit'i (`SplitMix32`) + `ToolSledgehammer` `Stage 3 -> 2` ıslak çamur exploit'i.
5. **Üç Ayrı `HasDependentLoadedPieces` / Çökme Körlüğü:**
   - `MasonryBlock`, `ArchVoussoir`, `ArchKeystone`, `ConcreteElement`, `SteelHBeam`, `SteelDeck` eksik (Alan 1 & 4).
   - `OnTerrainVoxelChanged` ve `Ground Watchdog` yalnız `Kind == Post` güncelliyor → beton/çelik/taş binalar altı kazılınca havada kalıyor (Alan 7).
   - `[K]` söküm `Cure`-kör & `7.0m` omuz taşıma sınırı deliği (Alan 1 & 2).
6. **`Wheelbarrow` içi beton `Pot-Life` donma + `SiteBrazier`/`PaddleMixer` oyuncu-merkezli bug'ı** (Alan 3 & 6).
7. **`DEC-02` & `DEC-04` Canlı Kod İhlalleri:**
   - `InventoryWeightAndEncumbranceSystem.cs:406,623` `[F4]` stack bypass + boş hotbar `35 kg` kontrolsüzlüğü (Alan 6).
   - `DEC-02` × El Arabası/Kütük Arabası deadlock (yalnız hotbar okuyor!) + `SteelDeck -> HBeam` ve beton/çelik enkazın `OakWood` dönmesi (Alan 6 & 7).
   - `ClampKiln` `MudSeal` açma kilitli + `IronTongs=143 / WoodAsh=144 / BrickRubble=145` enum yok (Alan 6).

### Dalga 2 — `DEC-01`, `ToolMasonChisel`, Modern Vibratör & Tekil Kaynak Temizliği (`P0/P1`)
1. **`ToolMasonChisel (83)` tek kanonik LMB/RMB** (Alan 1 + Alan 4 birleşimi): LMB = 4-yüz yontma / katman soy / keski `%75` sök; RMB = kova kurtar / `TryApplyMasonChiselTrim`.
2. **Modern elektrikli vibratörün 6 aktif dosyadan tamamen silinmesi** (Alan 3).
3. **`MasonsChiselTable:3321,9094` (`isCreativeMode: true`) & `SteelRebarBench:3366` bedava batch bug'ları** + `QuarryFeatherAndWedges` canlı bağlantısı (Alan 4).
4. **Kalan tüm `DEC-01` proximity shortcut temizlikleri:** `TryCutAimedPiece`, `TrySplitPieceAtWorldPoint`, `LogArchCartController.FindTargetCartIndex`, `TryFindNearbyScaffoldMiniPallet`, `TryDismantleNearest*`, `HasAimedWindmill`, kürek `r <= 0.65m` snap.
5. **Bileşik Kapı & Planlayıcı Tekilleştirme:** `SupportPieceIdx = 0` rastgele bağ silme, `[Shift+E]` iç sürgü kilidi, `architectCam.Exit()`, `2.60m -> 2.95m` / `MaxStories = 4`, `WoodScaffolding` `Clamp(±0.86f)` kaldırma (Alan 5).

### Dalga 3 — Fiziksel Derinlik, Hava/Yangın/Çürüme, Atomik Save/Load & `[F2]` Testleri (`P1/P2`)
1. `StepWoodSpeciesDecay` (`RoofSheathing` dahil, Sınıf 5 `~2.5 / ~1.2` oyun günü) + `BurnRate` (`BaseCharRatePerSec = 0.0085f`) + `DepositMilledBoardsToPileOrGround` (`13.+` tahta silme fix, `TimberStackBundle`).
2. `Nurse-Saul` tek datum (`Normal 0°C`, `C40 -10°C`, `SiteBrazier T_local = max(ambient, +15°C)`), `4 Rubble -> 3 CoarseAggregate`, sürekli `AirVoid` eğrisi.
3. Çelik `Unbolted → Snug → FullTorque`, pas temizleme (`corrosion01`), `>650°C` kalıcı `IsHeatBent`, `MergeIslands` + Heyman kemer yıkımı.
4. Atomik **`Save/Load v5/v6`** (`.tmp → CRC32 → .bak → File.Replace`), çift `RestoreFromSaveV5` kaldırma, `Frame 0` Watchdog kilidi, `CreativeCreatedVoxelMask`, `WetClayResidue`, `RecentXpCellRing`.
5. **`33` yeni `[F2]` Genel Test Menüsü senaryosu** + her dalga sonunda `stratocraft-adversarial-qa` canlı PlayMode görsel/telemetri doğrulaması.

---

## 3. Uygulama Sırası Önerisi
- **Sıra 1:** Dalga 1 (`P0` dupe/taşlaşma/O₂/çökme/ID düzeltmeleri — en yüksek oyun kırılma riski).
- **Sıra 2:** Dalga 2 (`ToolMasonChisel` + 6 vibratör dosyası + `DEC-01/02/04` tekilleştirme + Kapı/Plan).
- **Sıra 3:** Dalga 3 (Yeni aletler: `ToolSledgehammer`, `DemolitionChargeTNT`, `IronTongs`, çürüme/yangın/pas, Atomik Save/Load v6, `[F2]` 33 test).
