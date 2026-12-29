# Alan 3 — Betonarme, Kalıp, Demir Donatı, Çimento Öğütme, Sıvı Beton ve Kürlenme (`COMPLETE_SPEC`)

> [!IMPORTANT]
> **Çift-Ajanlı 5N1K Tasarım Kapısı (Kural 11) — Final Karar: `VERDICT: COMPLETE_SPEC`**
> - **Ajan 1:** `Ajan 1 - Alan 3 Betonarme ve Sivi Beton` (Tur 1–3)
> - **Ajan 2:** `Ajan 2 - Alan 3 Betonarme Denetci` (Taze bağlamlı, 3 tur — `29` ana açık + `3` matematik açığı kapatıldı!)
> - **Uyum:** `DEC-01..DEC-05` (`0 diff` dondurulmuş 6 sıvı dosyası; `ViscousConcreteSlurrySystem` su/lavdan `%100` izole).

---

## 0. Mevcut Kod Doğrulaması & Kritik Bug / Çelişkiler

| Öncelik | Dosya:Satır | Doğrulanan Bug / Çelişki |
|---|---|---|
| **P0** | `PhysicalItemMeshFactory.cs:1097,1129,2482-2492`; `Stage1VisualHotbarAndInventoryUi.cs:2262,5568,5571,7013`; `ClothMatCraftingSystem.cs:69,671,873`; `Stage1TimberInteriorController.cs:3288`; `UnifiedStructureTypes.cs:171`; `Stage1RigidTimberBridge.cs:10911,11295` | **Modern elektrikli vibratör 6 aktif dosyada hâlâ yaşıyor** (`EmitConcreteVibratorModel`, ikon, zanaat, `IsVibratedConcrete`). |
| **P0** | `Stage1TimberInteriorController.cs:3287`; `Stage1InteractivePlayController.cs:15960-16077` | `DEC-02` ihlali: dolu beton kovası envantere veriliyor; **`Pot-Life` yalnızca Hotbar/Backpack'te işliyor** (`DualBuckets` / `Wheelbarrow` sonsuz taze beton exploit'i!). |
| **P0** | `Stage1InteractivePlayController.cs:15740,16230`; `Stage1WindmillController.cs:204-243` | `DEC-01` ihlali: havaya sağ tıkla donmuş kova uzaktan kurtarılıyor; `HasAimedWindmill` koni tahmini kullanıyor. |
| **P0** | `Stage1RigidTimberBridge.cs:10828-10858` | Don hasarı ve su altı yıkanma hardcoded `false`; `[F4]` açılınca tüm mevcut Survival betonları `Cure=1.0` taşlaşıyor; yanlış datum `T0=-10°C` (`+10.0f`). |
| **P0** | `Stage1TimberSiteRigController.cs:1359`; `Stage1InteractivePlayController.cs:15990` | **Milsiz yel değirmeni `14m`'den** ve oyuncu konumu `PaddleMixer` yanında bedava `Pot-Life` donduruyor! |
| **P0** | `Stage1InteractivePlayController.cs:15940` | `SiteBrazier` kontrolü betonun değil **oyuncunun konumunu** okuyor! |
| **P0** | `Stage1RigidTimberBridge.cs:11150,11216-11222,11251-11256` | `48L` sahte `formHeightM` zıplaması; `Blowout` sonrası `%20` bedava beton artığı; `AirVoid` `Lerp` ile önceki sıkıştırmayı silme ve `>=0.99f` sıfırlama bug'ı! |
| **P1** | `Stage1InteractivePlayController.cs:6168,16993`; `TimberStaticEquilibriumSolver.cs:409`; `Stage1TimberSiteRigController.cs:1049` | `ConcreteFoundationSlab/SlabDeck/Column` yanlış rol (`TimberRingBeam`); `0.22f` vs `0.225f`; erken sökümde kalıp buharlaşıyor; donmuş tekne 0 maliyetle temizleniyor. |

---

## 1. Final v3 Kesin Kurallar (29 Ana + 3 Matematik Açığı Kapatıldı)

1. **Modern Vibratör Tamamen Silinir (6 Dosya):** Yerine `IronTampingRod (-3.5%, min 2.5%)`, `WoodenFormworkMallet (-2.5%, min 2.0%)`, `ResonanceCompactionStaff (-8.0%, min 1.0%)`. `IsVibratedConcrete` ikili uçurumu kaldırılır → **sürekli lineer eğri:** `t = clamp((0.14 - AirVoid01) / 0.12, 0, 1); cap = 0.55 + 0.45 * t;` (`0.14 → 0.55x`, `0.02 → 1.00x`).
2. **4 Karışım & Tek Kaynak `Nurse-Saul` Datum:**
   - `Grobeton (1080s, sadece tesviye!)`, `RomanPozzolana (960s, su altı priz alır!)`, `StructuralC25 (900s)`, `HydraulicResonanceC40 (720s, antifriz)`.
   - **Normal karışımlar `T0 = 0.0°C`** (`T <= 0°C -> 0.00x` kesin don kilidi); **`C40` `T0 = -10.0°C`** (`T <= -10°C -> 0.00x`). Eski `0.40x` donma satırı kaldırıldı.
   - **`SiteBrazier (<= 4.50m)` parça-merkezli efektif sıcaklık:** **`T_local = MathF.Max(ambientTempC, +15.0f)`** (`degSecDelta = MathF.Max(0f, T_local - datumT0) * dt * 1.15f`) — `T = -15°C`'de bile `0.00x * 1.15x = 0.00x` tuzağı **bitti**! Sönünce **`30.0s` termal atalet** (`Cure >= 0.75f` donmaya bağışık).
   - `T <= -10°C` korumasız `!C40 && Cure < 0.75f` → **kalıcı `HasFrostDamage = 1` (`0.60x`, tamir edilemez; tek yol kırıp yeniden dök!)**.
3. **Evrensel `Pot-Life` (`WorldSimTimeSec` Monotonik!):**
   - `DateTime.UtcNow` **yasak** (save/quit ve OS saati exploit'i kapalı!). Yalnızca monotonik `WorldSimTimeSec` farkı kullanılır.
   - `DualBuckets`, `Wheelbarrow`, yer, sandık, unloaded chunk ve `ConcreteMixingTrough` **tamamında** işler (`Hotbar/Backpack` taraması silinir).
   - Yalnızca **fiziksel mil (`<= 8.0m`) ile bağlı ve `deliveredNm >= 20 Nm` torklu `ContinuousPaddleMixer`** bağlı tekneyi durdurur (milsiz yel değirmeni ve oyuncu mesafesi silindi).
4. **Hacim-Ağırlıklı `AirVoid` & Kalıp/Blowout Kuralları:**
   - `newAirVoid = (prevVol * prevVoid + pourVol * 0.14f) / (prevVol + pourVol)`.
   - `Blowout` öncesi kırmızı HUD uyarısı (`"Dolu: 1.05/1.20m | PAYANDASIZ — DÖKERSEN PATLAR!"`); `48L` sahte zıplama silindi.
   - `Blowout` sonrası **`IsBlowoutDamaged = 1`, `fillRatio = 0.0f`** (`%20` bedava beton artığı silindi!).
   - Yan kalıp söküm: `Cure >= 0.225f` (`0.22f` silindi). Ana dikme: `Cure >= 0.75f`. Sıva/boya: `Cure >= 0.75f`. Erken yük: `< 0.85f` dikmesizse `EarlyLoadCreep` + `Warning1500ms`. Çift `[K]` `4.50s` parça+oyuncu-başı.
   - `0.225..0.849` açık yağmur yüzey aşınması: `+0.01/sn AirVoid` (tavan `0.20`).
   - Donatısız döküm sonrası: `< 0.225f` `Rebar` sokulabilir (`1.5s`, `+0.02 AirVoid`); `>= 0.225f` red.
   - Su altı muafiyeti yalnızca `IsWatertightSealed == 1`; su altı normal `Slump Puddle` `15.0s`'de `GravelSediment`.
5. **Kova/Tekne Kurtarma & `StoneCrusher`:**
   - Taşlaşmış `DualBuckets` `[G]/[E]` yere konur + `DEC-01` `+` keski/çekiç `3` vuruş → **`+1 ConcreteRubble`** (tavan `1`) + temiz boş kova.
   - Taşlaşmış `ConcreteMixingTrough` `3` vuruş → `ceil(fill01 * 2) Rubble`; bağlı `PaddleMixer` `0 RPM` kilit!
   - **`StoneCrusher` kesin oranı:** **`4 ConcreteRubble -> 3 CoarseAggregate` (`%75`)** (`_crusherRubbleResidue` akümülatörü; `Rebar`/ıslak beton/alet red!).
   - Yıkama: `1` su şarjı veya read-only su raycast (`DEC-05` `0 diff`).
   - `Rebar`'lı beton kırma (`DEC-04`): `ConcreteRubble` + `%50 ScrapSteel/Rebar`; vuruş `Cure`'a göre `1 / 3 / 5–7` balyoz.
6. **Creative `[F4]` İzolasyonu:**
   - `if (IsCreativeMode) return;` (`:15960`) silinir! `CreatedInCreative` **üretim anında** damgalanır (`10s` Survival kovası `[F4]` ile mucizeye dönmez!).
   - Creative `DualBuckets` doğrudan ele doğar (`DEC-02`); `Slump Puddle` `CreatedInCreative = 1`.
7. **Farklı Karışım / `Grobeton` Reddi / Klan:**
   - Yarı dolu tekneye/kalıba farklı karışım red; `Grobeton` taşıyıcıda kova tüketmeden red; yetkisiz klan üyesi dikme sökemez, mangal söndüremez, farklı karışım dökemez.

## 2. `[F2]` Genel Test Menüsü Senaryoları (Kural 7 — 6 Yeni)
1. `R3_BlowoutPreWarning`
2. `R3_SolidifiedBucketChisel`
3. `R3_BrazierExtinguishFrost`
4. `R3_VolumeWeightedAirVoid`
5. `R3_WheelbarrowBucketPotLife`
6. `R3_CreativeVsSurvivalBucketIsolation`

## 3. Ajan 2 Sorgulama Günlüğü (3 Tur)
- **Tur 1:** `INCOMPLETE` — 29 somut açık (6 dosyada modern vibratör, `SiteBrazier`/`PaddleMixer` oyuncu-merkezli bug, `Nurse-Saul T0` vs `0.40x`, `Blowout` `%20` artık, `AirVoid` Lerp silme, `CreatedInCreative` damga anı).
- **Tur 2:** `INCOMPLETE` — 3 matematik açığı (`0.00x * 1.15x = 0.00x` mangal tuzağı, `UTC` vs `WorldSimTimeSec`, `StoneCrusher` `1:1` vs `%75`).
- **Tur 3:** **`VERDICT: COMPLETE_SPEC`** (`T_local = max(ambient, +15°C)`, monotonik `WorldSimTimeSec`, `4 Rubble -> 3 CoarseAggregate`).
