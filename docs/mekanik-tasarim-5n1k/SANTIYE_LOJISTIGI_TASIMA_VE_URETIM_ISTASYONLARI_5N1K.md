# Alan 6 — Şantiye Lojistiği, Fiziksel Taşıma / Ağırlık ve Tuğla / Harç Üretim İstasyonları (`COMPLETE_SPEC`)

> [!IMPORTANT]
> **Çift-Ajanlı 5N1K Tasarım Kapısı (Kural 11) — Final Karar: `VERDICT: COMPLETE_SPEC`**
> - **Ajan 1:** `Ajan 1 - Alan 6 Lojistik ve Istasyonlar` (Tur 1–3)
> - **Ajan 2:** `Ajan 2 - Alan 6 Lojistik Denetci` (Taze bağlamlı, 3 tur — `24` ana açık + `3` cerrahi açık kapatıldı!)
> - **Uyum:** `DEC-01..DEC-05` (`0 diff` dondurulmuş 6 sıvı dosyası).

---

## 0. Mevcut Kod Doğrulaması & Kritik Bug / Çelişkiler

| Öncelik | Dosya:Satır | Doğrulanan Bug / Çelişki |
|---|---|---|
| **P0** | `InventoryWeightAndEncumbranceSystem.cs:406-425,438,623`; `Stage1VisualHotbarAndInventoryUi.cs:374-399,900,2884` | `IsStrictlyPhysicalCarryOnly` `0` caller; **`[F4]` Creative bypass** `64`'lük hotbar stack'e izin veriyor (`DEC-02` ihlali!); **boş hotbar yuvalarında `35.0 kg` kontrolü eksik**. |
| **P0** | `Stage1WheelbarrowController.cs:462,666-698`; `PlayController:21712` | **`DEC-02` × El Arabası deadlock** (yalnız hotbar okuyor!); `Quick-Dump` **`MaterialId` değil `SiteMaterialPileKind`** ile karıştırıyor! |
| **P0** | `BloomeryThermodynamicsSystem.cs:113`; `PlayController:15936` | **`Wheelbarrow` içindeki dolu beton kovalarının `Pot-Life` sayacı HİÇ İŞLEMİYOR** (sonsuz taze beton exploit'i!). |
| **P0** | `Stage1LogArchCartController.cs:185`; `PlayController:15342,21713,21795`; `SiteRigController:6417` | **`DEC-01` ihlali:** `FindTargetCartIndex` saf XZ yakınlık; `TryFindNearestSitePile/ScaffoldMiniPallet` proximity shortcut. |
| **P1** | `Stage1TimberSiteRigController.cs:3062,3141,6053,6084,6391` | `MudSeal` açma kilitli (softlock); `ClayTemperBatch` bypass; ıslak tuğla 2× onay bypass; `WoodAsh -> CharcoalChunk` hatası; `BrickRubble` düşmüyor; `IronTongs`/`WoodAsh`/`BrickRubble` enum yok! |
| **P1** | `PhysicalCarryState.cs:179,858`; `HolsterController:39,353,4322` | `BrickHod` çift-gerçek (dual-truth) çelişkisi; `[Q]`/`[G]` tutarsızlığı ve `[G]` sonrası otomatik kılıç çekme; `HackBoard`/`BrickHod` ıslak tuğla bozulma bypass'ı. |
| **P2** | `ToolSiteLinkDragSession.cs:590`; `PlayController:20675` | Tether kopunca bayat ID'ler kalıyor; `CementAndLimeStack` hayalet temizlemeden mod eziyor. |

---

## 1. Final v3 Kesin Kurallar (`24` Ana + `3` Cerrahi Açık Kapatıldı)

1. **`DEC-02` Tek Kaynak (`[F4]` dahil!) & `35.0 kg` Tavan:**
   - `GetPocketMaxStack (:406)` ve `CanInsertIntoBagOrHotbar (:623)` içindeki `isCreativeMode` stack bypass'ı **kaldırılır**; `IsStrictlyPhysicalCarryOnly` **her zaman önce** çalışır. Boş hotbar yuvaları dahil **`35.0 kg`** tavanı aktiftir.
   - **Creative Aklama Exploit'i Kapandı:** Tek boolean `IsCreativeFilled` yerine her konteyner yuvasında/paletinde **`int CreativeCount`** (veya `CreativeOrigin`) tutulur. **Survival + Creative malzeme aynı palet/el arabasına karıştırılamaz**. `[F4] → Survival` geçişinde yalnızca `CreativeCount` kadar adet `0` drop ile silinir (gerçek Survival malzeme `%100` korunur!).
2. **Kanonik ID & `SubId` Tablosu (`MaxItemKindId = 145`):**
   - `AdobeBrick = 67`, `FiredBrick = 74` ayrı ID'ler.
   - **`FiredBrick = 74` `SubId`:** `0 = Standart Pişmiş (950°C)`, `1 = Bozuk (rezerve)`, `2 = Yaş / Pişmemiş (Moisture01)`, `3 = UnderfiredSoft (720°C)`, `4 = OverfiredClinker (1400°C)`.
   - **Yeni enumlar (`143..145`):** **`IronTongs = 143`** (`BlacksmithAnvil` üretimi, `>=65°C` boşaltma), **`WoodAsh = 144`** (potas/kireç kaynağı), **`BrickRubble = 145`** (grobeton/yol agregası). Tüm `<=142` kontrolleri `145`'e güncellenir.
3. **`ClampKiln`, Kurutma Rafı, `MudSeal` & Yağmur:**
   - `TryRemoveBrick/FuelFromClampKiln` (`!IsLit && !Complete && !MudSealed`); `[K]` sökümde `<=4` `PalletStackBundle` (`16`'şar, `0` silinme).
   - `TryMudSealClampKilnAtSite (:3141)` engeli silindi: kapat `1 ClayLump`, aç `0` iade.
   - `StepKilnFiringAndCooldown` yağmur (`isRaining, rainInt01, isSheltered`) aldı: `MudSealed=false && rain >= 0.35` ateşi **söndürür**, açıkta tuğlalar ıslanır (`MudSealed=true` korur). Yarıda sönen fırından `<65°C` çıkarılıp tekrar yakılır.
   - `BrickHod (12)` → `ClampKiln`: tek `[E]` kısmi toplu yükleme; karışıkta önce kuru yüklenir, ıslaklarda **`2× [E]` (`3.0s`)** buhar onayı. Boş `BrickHod` + palette `[E]` = `Hod` doldurur.
   - **`DropMeltMoisture01 = 0.10f` tek eşik** (`GreenBrickStack/HackBoard/BrickHod` dahil; eski `0.06f` silindi). `2 Kil + 1 Kum + 1 Su = 4 yaş tuğla`; **`2` yaş = `1 ClayLump`** (`byte WetClayResidue` `0|1` oyuncu/raf biriktiricisi, Save/Load dahil — **`0` dupe, `0` kayıp**!).
   - Eriyen yuva otomatik temizlenir, `ClayLump` raf önüne fiziksel düşer. `ClayTemperBatch` `[Shift+K]` `%100` iade; oran fazlası devreder.
4. **Araçlar, `Pot-Life`, Yağmur Bozulma & `DEC-01`:**
   - `LogArchCartController.FindTargetCartIndex (:185)` saf XZ araması silindi (`DEC-01` `+` raycast). Tek standart: **`[E]` tek tık = tut/park/al/yükle**, **`[Shift+E]` = `Quick-Dump` / ağır indir**.
   - `Wheelbarrow`: `[V]/Scroll` tür filtreli çıkarma; `Quick-Dump` **gerçek `MaterialId`** eşleşmesi; `PhysicalCarry` doğrudan yükleme. **`WheelbarrowCargoEntry`** içine `PotLifeRemainingSec/ConcreteMixKind/IsSolidifiedExpired` + Save/Load + `0.25s` tik!
   - `PalletSled`: yukarı `>14°` engel, aşağı `>18°` kayma, `>25°` devrilme (`<=4` paket `16`'şar, `0` silinme). `LogArchCart` hasarlı teker `0.35x`, kırılınca `<=3` kütük düşer.
   - `PortlandCementBag`/`QuicklimePowder`: **`+0.08/sn` (`12.5s → SubId=1`)** tüm taşıyıcılarda! `QuicklimePowder` **`2.0 HP/sn`** yanık **yalnızca çıplak elle temas/taşımada** (el arabası iterken yanmaz!).
   - `[G]` / `[Q]` acil bırakma `0.10s`, otomatik kılıç çekmez. `ToolSiteLink` kopmada `_linkState = default`, `ChalkLineSnapState` ve `DragGhostSlot` temizlenir. MP: `OwnerPlayerId/RevisionId/ClanId` CAS.

## 2. `[F2]` Genel Test Menüsü Senaryoları (Kural 7 — 4 Yeni)
1. `U2_Dec02AndBagCapRegression`
2. `R5_WheelbarrowPotLifeAndMaterialIdQuickDump`
3. `U4_ClampKilnMudToggleRainAndPartialHod`
4. `U2_CreativeExitPurgeAndPalletBundleCap`

## 3. Ajan 2 Sorgulama Günlüğü (3 Tur)
- **Tur 1:** `INCOMPLETE` — 24 bulgu (`Wheelbarrow` içi beton `Pot-Life` donma, `ClampKiln` geri alma & yağmur körlüğü, `IronTongs`/`WoodAsh`/`BrickRubble` enum yokluğu, `DEC-02` Creative bypass, `LogArchCart` `DEC-01` XZ araması).
- **Tur 2:** `INCOMPLETE` — 3 cerrahi açık (`IsCreativeFilled` laundering/silme, `WetClayResidue` `0|1`, `FiredBrick SubId 0..4` + `MaxItemKindId=145` + el arabası yanık muafiyeti).
- **Tur 3:** **`VERDICT: COMPLETE_SPEC`** (`FragileCargoDamageEvaluator` saniye eşiğinin kodlamada `12.5s` ile birleştirilmesi notuyla).
