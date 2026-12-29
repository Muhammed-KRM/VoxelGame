# Alan 4 — Çelik İskelet ve Taş Ocağı / Kesme Taş / Kemer Sistemi (`COMPLETE_SPEC`)

> [!IMPORTANT]
> **Çift-Ajanlı 5N1K Tasarım Kapısı (Kural 11) — Final Karar: `VERDICT: COMPLETE_SPEC`**
> - **Ajan 1:** `Ajan 1 - Alan 4 Celik ve Tas Kemer` (Tur 1–2)
> - **Ajan 2:** `Ajan 2 - Alan 4 Celik ve Kemer Denetci` (Taze bağlamlı, 2 tur — `24/24` açık kapatıldı, Alan 1 v3 ile **`ToolMasonChisel` LMB/RMB birleştirildi!**)
> - **Uyum:** `DEC-01..DEC-05` (`0 diff` dondurulmuş 6 sıvı dosyası).

---

## 0. Mevcut Kod Doğrulaması & Kritik Bug / Çelişkiler

| Öncelik | Dosya:Satır | Doğrulanan Bug / Çelişki |
|---|---|---|
| **P0** | `Stage1RigidTimberBridge.cs:4413-4485` | `HasDependentLoadedPieces` içinde `SteelHBeam`, `SteelDeck`, `MasonryBlock`, `ArchVoussoir`, `ArchKeystone`, `ConcreteElement` tamamen eksik. |
| **P0** | `UniversalPhysics.cs:2791,3055,3270`; `RigidTimberBridge.cs:12046` | Çelik bağları doğrudan `SteelTorqueBolt` (tam tork) doğuyor; `SnugTight` ve gevşetme (`Unbolt`) yok. |
| **P0** | `Stage1InteractivePlayController.cs:6242-6255` | `[K]` çelik sökümü cıvata açmadan çıplak elle yapılıyor, **`CarryKind.TimberBoardStack`** kullanıyor ve Creative'de yere gerçek `WorldItem` düşürüyor. |
| **P0** | `Stage1TimberSiteRigController.cs:3321-3324,3366-3369,9091-9096,9192` | `MasonsChiselTable` Survival'da **`isCreativeMode: true` (`:9094`)** hardcoded + stok `0`'da bedava taş batch'i; `SteelRebarBench` `>900°C` kapısını atlıyor + stok `0`'da bedava çelik batch'i! |
| **P0** | `Stage1InteractivePlayController.cs:15691-15722` | `ToolMasonChisel` `isRightClick` ayrımı yapmıyor (**Alan 1 v3 ile çelişki**). `BoxSpanner` LMB/RMB ayrımı yapmıyor. |
| **P0** | `Stage1RigidTimberBridge.cs:11492-11670` | `WoodenArchCentering` sökümü **`IslandId` kontrol etmiyor**, kuru taş kemeri tam kürlü `Lime` sanıyor, `forceEarlyStrip` `ArchKeystone`'u düşürmüyor. |
| **P1** | `Stage1InteractivePlayController.cs:16739-16747` | `SteelXBraceAndDeck` daima dikey `SteelHBeam` üretiyor; `SteelDeck`/X-çapraz ve boy kesimi ölü. |
| **P1** | `Stage1VisualHotbarAndInventoryUi.cs:376-397`; `BrickAndCeramicProcessCore.cs:1440` | `WoodenArchCentering` `DEC-02` listesinde eksik; `QuarryFeatherAndWedges` **`0` canlı çağrıcı**. |
| **P1** | `Stage1RigidTimberBridge.cs:11704-11746` | `TryApplyMasonChiselTrim` dayanıklılık/stamina/klan/kür kontrolsüz; `FiredClayBrick`'te çalışıyor. |
| **P1** | Tüm repo | Çelikte paslanma (`corrosion01`) ve `>500°C` yangın akma düşüşü runtime'da yok. |

---

## 1. Final v2 Kesin Kurallar (`24/24` Madde + Alan 1 v3 Birleşimi)

1. **`ToolMasonChisel (83)` TEK Kanonik Tuş Eşlemesi (Alan 1 v3 + Alan 4):**
   - **LMB:** `MasonsChiselTable`'da ise 4-yüz yontma (`isCreative: _holsterCtrl.IsCreativeMode`); yapı bloğunda `WallPlasterStage >= 1 || PaintColorId > 0` ise katman soy; `Stage == 0 && Paint == 0` ise priz almış bloğu keskiyle sök (`%75` sağlam).
   - **RMB (`DEC-01`):** Crosshair **taşlaşmış beton kovasındaysa** → kovayı kurtar; **taş/kemer bloğundaysa** → `TryApplyMasonChiselTrim` (kuru kemerde `cure` engeli yok, harçlıda `< 0.45f`, `FiredClayBrick` red, `WallPlasterStage == 0`, `12 EP`, `%2` aşınma; `ArchKeystone` için `>= 2` komşu `ArchVoussoir` → `KeystoneLock`).
2. **Çelik Bağ Durum Makinesi (`SteelFastenState : byte`):**
   - `UnboltedPinned (0, 0.25x, [K] açık) ↔ SnugTight (1, 0.60x) ↔ FullTorque (2, 1.00x)` · `Riveted (3, 1.20x)` · `HotWelded (4, 1.60x)`.
   - `BlacksmithBoxSpannerAndDriftPin`: LMB sık (`0.35s`), RMB gevşet (`0.45s`, üstte **`SnugTight`/`Unbolted` kiriş olsa bile** `HasDependentLoadedPieces == true` iken kilitli!). `XP = 0`, `2 EP`, `%0.5` aşınma, klan `HasBuildPermission` zorunlu.
   - `Riveted`/`HotWelded` anahtarla açılmaz; **Balyoz/TNT/Spiral** gerekir (`%50 × L/3.0m` hurda, **deterministik artık/kütle akümülatörü**!). *(Alan 1 v3 tablosuna `"Cıvata %100 yalnız Unbolted/Snug/FullTorque"` notu eklidir.)*
   - 5 cıvata durumu 3B somun/kaynak mesh + SFX + crosshair ile ayrılır (`Unbolted` kırmızı, `SnugTight` sarı, `FullTorque` yeşil/gümüş, `Riveted` kubbe, `HotWelded` mavi-gri dikiş).
3. **Çelik Boy Kesimi, `SteelDeck`, `SteelBeamStack` (`DEC-02`):**
   - `SteelXBraceAndDeck` `[V]` varyant: `0 = SteelXBrace`, `1 = SteelDeck (CorrugatedSteelDeck)`, boy `1.0..4.0m` (`0.5m` adım).
   - Artık parça `>= 1.0m` gerçek parça olarak düşer (`< 1.0m` `ScrapSteel`); geri birleştirme `BlacksmithWeldingBench` **`>900°C`** alın kaynağı.
   - `CarryKind.SteelBeamStack`: **`18.0 kg/m × L`**, elde maks `1` ağır (`>=2.5m`) veya `2` kısa (`<2.5m`); el doluysa **B6 reddi** (`SpawnPhysicalWorldItem` fallback'i silinir).
4. **Yangın, Pas & Ankraj:**
   - `T > 350°C`: boya yanar (`PaintColorId = 0`).
   - `500–650°C`: elastik düşüş (`600°C: %47`, soğuyunca `%100`). **`>650°C`: kalıcı `IsHeatBent = 1` (`-40%`)** (örs/`SteelRebarBench` sıcak düzeltme veya `%60 × L/3m` hurda).
   - Pas (`corrosion01`, tavan `0.35`): boyasız+açık yağmurda `+0.00015 * rain * dt`. **Tel fırça / zımpara** → `0.00`. Boya pası durdurur (`0.00` + boya = `%100` tam koruma).
   - `SteelAnchorBoltSet`: beton temelde `cure < 0.45f` **engelli**, `0.45..0.74f` **düşük çekme/ankraj kapasitesi ile `ReevaluateStaticEquilibrium`'a bağlı uyarı**, `>= 0.75f` tam güvenli.
5. **Taş Ocağı (`QuarryFeatherAndWedges`) & Kemer Kalıbı (`WoodenArchCentering`):**
   - `QuarryWedgeSite` (`DrilledHoles 0..4`, `WedgesInserted`, `HammerStrikes 0..6`, `HasWaterFill`, Save/Load kalıcı): `[E]` `%100` kama iadesi; `<0°C` delme `0.75x`, su dolu delik **`-1` darbe bonusu**; `%1/blok` aşınma; `RecentXpCellRing` (`120s`).
   - `MasonsChiselTable:3321` & `SteelRebarBench:3366` bedava batch bug'ları ve `:9094` `isCreativeMode: true` silinir!
   - `ArchKeystone` konunca iki ayak adası **`MergeIslands`** ile birleşir; `ArchSelfSupporting` kemer bile her `ReevaluateStaticEquilibrium`'da **Heyman itkisi** kontrol eder (`Abutment` kırılırsa `Warning1500ms`/`0.0s`).
   - Karma kemer harcında (`Lime + Horasan`) her taş kendi harcıyla yıkanır; **`1` taş bile `< 0.45f`** olursa tüm kemer `Warning1500ms` kontrolüne girer.
   - `WoodenArchCentering`: `IsPhysicalOnlyCarryItem` (`DEC-02`) + serbest yerleştirme; `[K]` `IslandId` zorunlu; `2× [K]` erken söküm `ArchVoussoir` + `ArchKeystone` ikisini de XPBD'ye düşürür (`h <= 2.55m && phi < 0.45` sağlam, aksi `%50` moloz).
6. **Creative `[F4]`:** `IsCreativePlaced` (bit4) çelik/taş/kemerde (`0` drop, `0` XP), `DEC-02` fiziksel el, `:6245` `WorldItem` fallback silinir; varsayılan `UnboltedPinned` (isteğe bağlı testle `FullTorque`).

## 2. `[F2]` Genel Test Menüsü Senaryoları (Kural 7 — 4 Yeni)
1. `Steel_BoltProgressionAndThermal`
2. `Steel_CorrosionAndDismantle`
3. `Quarry_FeatherWedgeAndChiselTable`
4. `Arch_CenteringStripAndKeystone`

## 3. Ajan 2 Sorgulama Günlüğü (2 Tur)
- **Tur 1:** `INCOMPLETE` — 30/24 bulgu (**Alan 1 v3 ile `ToolMasonChisel` LMB/RMB doğrudan çelişkisi**, bedava batch bug'ları, `corrosion01` tamiri, `>650°C` burkulma, boy-bağımsız hurda dupe, `1× Lime + 5× Horasan` kemer).
- **Tur 2:** **`VERDICT: COMPLETE_SPEC`** (3 ince kodlama notu: `:9094` satırı, deterministik hurda artık akümülatörü, `0.45..0.74` ankraj düşük kapasitesinin `ReevaluateStaticEquilibrium`'a bağlanması).
