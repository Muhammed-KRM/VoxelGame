# Evrensel Sembol Tabanlı Etkileşim Dili ve 8 Canlı Ekran Görüntüsü Hatası — Çift-Ajanlı 5N1K Tasarım Spesifikasyonu

**Durum:** `VERDICT: COMPLETE_SPEC` (Ajan 1 + Taze Bağlamlı Ajan 2 — 2 Tur)  
**Tarih:** 2026-12-30  
**Kapsam:** (A) 0-Tofu Prosedürel İkon Atlaslı Evrensel Etkileşim Dili + 6 Kategori Bazlı Ayar Kutucuğu · (B) 8 Canlı PlayMode Ekran Görüntüsü Hatasının Tam Kök-Neden ve Çözüm Sözleşmesi.  
**Değişmez Sınırlar:** `DEC-05` dondurulmuş 6 akışkan dosyası + `VoxelCell.cs` = `0 diff` · VRAM `< 16.0 MB` (ek atlas `16.0 KB`) · GC `0 B/frame` · `0 Error / 0 Warning`.

---

## Bölüm 1: 5N1K Matrisi

### 1A. Evrensel Sembol Tabanlı Etkileşim Dili & Kategori Ayarları
| 5N1K | Karar |
|---|---|
| **Ne?** | Ekran ortası `+` nişangâhının altında uzun Türkçe cümleler yerine **0-GC struct tamponlu (`InteractionPromptBadge[8]`)** prosedürel **16×16 piksel ikon atlası** (`256×16 px`, `RGBA32`, `FilterMode.Point`, `16.0 KB` VRAM, **0 tofu `□`**) + tuş rozeti + kısa etiket; Ayarlar menüsünde 3 modlu ana anahtar (`Her Zaman Açık / Sadece [F3] Açıkken / Kapalı`) + 6 kategori tik kutucuğu. |
| **Neden?** | Farklı kontrolcülerden gelen kopuk uzun metinler ekran ortasını kapatıyor, aynı hedefteki `[E]`, `[Shift+E]`, `[E 2.5s]`, `[R]`, `[K]` gibi tüm geçerli eylemleri tek bakışta göstermiyordu. Unity IMGUI `LegacyRuntime.ttf` color emojileri `□` olarak çizdiği için prosedürel piksel atlası zorunludur. |
| **Nerede?** | Nişangâh `+` altında `cy + 26 px`, `maxRowWidth = 560 px`, satır başı max 4 kompakt rozet (`<= 132×24 px`), toplam max 2 satır / 8 rozet (`1280×720` taşma korumalı). Ayarlar: `UserSettingsConfig.GameplayAndHud` → `SettingsPauseAndOverlaysView.BuildSettingsGameplayTab` → `Stage1GameSettings`. |
| **Ne Zaman?** | Mod `AlwaysOn (0)` ise her zaman, `OnlyWhenF3Open (1)` ise sadece `[F3]` açıkken, `Off (2)` ise rozetler gizli (aktif basılı tutma `ActiveHoldProgress01 > 0.01f` varken tüm modlarda yalnızca `210×12 px` dolum çubuğu görünür). |
| **Nasıl?** | Tüm dünya hedefleri tekil `WorldInteractionPromptBuilder` struct tamponuna `InteractionPromptCategory` + `InteractionActionGlyph` + `PriorityRank` ile rozet yazar; öncelik sırası `1: Kilit/Hata -> 2: Birincil [E]/[LMB] -> 3: İkincil [Shift+E]/[RMB]/[R] -> 4: Sök/Bırak [K]/[Q]/[X]/[G]`. |
| **Kim?** | Her istemcide yerel (`user_settings_v1.json` = **Tek Doğruluk Kaynağı**, `PlayerPrefs` yalnızca tek seferlik eski kurulum migrasyonu; ağ trafiği `0 B/s`). |

### 1B. 8 Canlı Ekran Görüntüsü Hatasının Doğrulanmış Kök-Neden & Çözüm Özeti
| # | Hata | Doğrulanmış Kök-Neden | Kesin Çözüm |
|---|---|---|---|
| **1** | `[G]` 4 tuğla → 1 görsel + `"Pişmiş Tuğla"` yazısı | `DropCentralizedPhysicalCarryToWorld` `Count=4` için tek `SpawnPhysicalWorldItem` çağırıyor; `FormatPhysicalCarryDropSummary` `CarryKind.BrickStack` için `ItemKindId` kontrol etmeden sabit `"Pişmiş Tuğla"` dönüyor. | Max 8 birim için tekil (`count=1`) 2×2 kompakt dizilim (`dx=±0.14m, dz=±0.08m, dy=0.085m`). Etiket `SubEntry(0).ItemKindId` + `Moisture01` okur (`FiredBrick` / `Kurumuş Tuğla` / `Islak Yeşil Tuğla`). |
| **2** | `ClampKiln` yüzen üst kapak + `0` tuğla + `[Shift+E]` | `BuildClampKilnProceduralMesh`: `stackTopY` dinamik (`0.66..1.12m`) iken üst kapak sabit `1.08..1.42m`'de çiziliyor. | `loadedBricks == 0` iken kapak çizilmez ve yakma/sıvama reddedilir (`Tuǧla Yok`). `loadedBricks > 0` iken `capBaseY = Max(0.60f, stackTopY - 0.03f)`, `capTopY = capBaseY + 0.34f`, baca `capTopY..capTopY+0.20f`. Islak tuğla `>%8` taşınıyorsa `[E]` kilit + `[Shift+E] Zorla Islak`. |
| **3** | `BrickMold` dolu elle basma & kalıp içine sıkışma | `ValidateBrickMoldMaterialsForHold` `IsAnyPhysicalCarryActive` kontrolü yapmıyor; taşan tuğla `moldPos + up*0.25f` ile kalıp collider içine spawnlanıyor. | `IsCreativeMode` **öncesinde** `IsAnyPhysicalCarryActive` engeli. Taşan tuğlalar kalıp dışına (`moldPos + toPlayer*0.58f + side*...`) `!IsVoxelSolidAt && !Physics.CheckBox` testiyle; doluysa `moldPos + toPlayer*0.42f + up*0.12f` → `playerPos + up*0.15f` fallback. |
| **4** | `BrickMold1/4/6/CurvedTileMold` boyut eşitsizliği | Yerdeki tuğla `1.26×` (`0.2835×0.0945×0.1386m`) iken `BrickMold4/6` dış `0.68×0.085×0.28m` (Z sığmıyor, `Mold6` `Mold4` GLB paylaşıyor). | Yerdeki tuğla/kiremit ölçeği `1.00×` (`0.225×0.075×0.110m`). Kalıplar 1:1 (`BrickMold1: 0.281×0.090×0.166`, `BrickMold4: 0.530×0.090×0.300`, `BrickMold6: 0.779×0.090×0.300`, `CurvedTileMold: 0.268×0.090×0.398`); GLB >%12 saparsa `localScale` normalize; `Mold6` ayrı 3×2 prosedürel/ayrı mesh. |
| **5** | Kucak taşıma `+Y` hotbar arkasında | `attachedToCamera` iken `-0.38f / -0.40f` (75° FOV'da hotbar arkası). | `isOneHandBucket=(0.34, -0.24, 0.52)`, `isDualBuckets=(0, -0.27, 0.55)`, `isBrickOrTileStack=(0, -0.25, 0.56) rot(12,0,0)`, `isNonShoulderPhysical=(0, -0.26, 0.58)`. |
| **6** | Islak tuğla `[G]` tutarsızlığı (bazen tuğla bazen kil) | Taşan tuğlalar `SubId=0, ShapeDna=default` ile bırakıldığı için yerden alınca `Moisture01 = 0f` oluyor. | Tüm sağlam yaş tuğla düşüşlerinde `SubId=1, FlagUnfiredClay, StageByte=round(Moisture01*255)`. Yerden alınca `StageByte/255f` geri yüklenir. `[Q]`=1 adet yavaş bırak, `[X]`=tümü yavaş bırak (nem korunur, hotbar/el arabası bastırılır); `[G]`=acil sert bırakma (Survival'da `>0.12f` → `ClayLump`, `[F4]`'te bozulmaz). |
| **7** | Betonarme 1.60 m temel eksik & yıkılmama (`pieces=8003, dyn=False`) | `FoundationStemWallHeightM=1.10f` kullanılmıyordu; `isGroundedSlab` üstü boşken bile Convex Hull'a giriyordu; beton kirişte `maxCant > cantLim` yoktu; `pieces=8003 > 7936` split kilidi. | Radye `-1.60..-1.10m` + çevre temel perdesi `-1.10..0.00m` (`0.35m`) + iç kolon `BaseY=-1.10m` + `0.55m` bakım basamağı + spawn'da `-1.60m` çukur kazısı. Convex Hull'a sadece üstünde canlı dikey yük bağı olan temel/kolon noktaları girer. 2 geçişli `pieceHasVerifiedLowerSupport` + 3-kural alt destek filtresi + beton kiriş `cantLim` kontrolü + `FlagFracturedDebris` + `PruneOldestSleepingDebris(256)` + üst AABB uyandırma. |
| **8** | `[6] Balyoz (146)` elde boş görünme | `_heldMaterialBlockGo` `swordVisual`/`WeaponPivot` altına bağlanıp gizleniyordu; `ToolSledgehammer` `isShaftedToolOrStick` listesinde yoktu. | Daima aktif `HeldToolSwingPivot` (FPS) / `rightHandItemSocket` (TPS) + otomatik `SetParent` + `TriggerHeldToolSwing()` (`0.38s`, `-18° -> +54° -> 0°`, `35ms` hit-stop). `ToolSledgehammer` + tüm saplı aletler `isShaftedToolOrStick` listesine eklenir. |

---

## Bölüm 2: İki Zorunlu Karar Tablosu

### Tablo A — Neler Yapılabilir?
| Alan | Aksiyon | Ön Koşul / Eşik | Sonuç |
|---|---|---|---|
| Sembol HUD | Herhangi bir nesneye bakıp geçerli tüm eylemleri rozetle görmek | Mod != Off & kategori tiki açık & aktif hold yok | Max 2 satır × 4 rozet, `<= 560 px`, 0-Tofu ikon |
| Ayarlar | Ana mod & 6 kategori tik kutucuğunu anlık değiştirmek | ESC → Oynanış | Anlık canlı HUD güncellemesi; Kaydet → JSON; İptal → geri al |
| Bırakma | `[Q]` 1 adet yavaş / `[X]` tüm kucak yavaş bırakmak | `IsAnyPhysicalCarryActive == true` | `groundY` raycast snap, 0 hız, nem korunur; eğim `>25°` kayma, `>35°` ıslak → `ClayLump` |
| Acil Bırakma | `[G]` tüm kucağı acil bırakmak | Survival vs `[F4]` | Survival `Moisture01 > 0.12f` → `ClayLump`; `[F4]` sağlam kalır |
| Kalıp | Boş elle `[E 2.5s]` kalıplama / `[R]` tarif / `[K]` alma | El boş (malzeme tam veya `[F4]`) | 1:1 kalıp; taşan tuğlalar kalıp dışına güvenli spawn |
| ClampKiln | Kuru/ıslak (`[Shift+E]`) tuğla yükleme, sıvama, yakma | `loadedBricks > 0` | Kapak istif üstüne tam oturur; `0` tuğlada kapak gizli |
| Betonarme | 1.60 m temel kazılı binada balyoz/TNT ile yıkım | `pieces` bütçesi otomatik korunur | Kolon/duvarlar kırılınca üst kat devrilir ve parçalanır |
| Balyoz | `[6]` seçili balyozu FPS/TPS görmek ve `[LMB]` vurmak | Aktif `HeldToolSwingPivot` | Ağır salınım animasyonu (`0.38s`) + `35ms` hit-stop |

### Tablo B — Neler Yapılamaz?
| Yasaklanan Aksiyon | Gerekçe | Geri Bildirim |
|---|---|---|
| IMGUI metninde Unicode color emoji kullanmak | Unity `LegacyRuntime.ttf` `□` tofu basar | Prosedürel `256×16 px` piksel atlas zorunlu |
| Dolu elle kalıba `[E]` basılı tutmak (`[F4]` dahil) | Kalıp içi sıkışma/softlock | `[E] DOLU` (kırmızı kenarlık) |
| Boş (`0/64`) `ClampKiln`'i mühürlemek/yakmak | Havada yüzen boş kapak | `[E] Tuğla Yok` |
| Üstü boşalmış radye plağının üst katı havada tutması | Hayalet Convex Hull hatası | Üst dikey bağ yoksa Hull dışı |
| Sağlam yapı/temel/kalası `PruneOldestSleepingDebris` ile silmek | Veri kaybı | Sadece `FlagFracturedDebris && DynamicSleeping && >=10s` |
| `_heldMaterialBlockGo`'yu `swordVisual` altına bağlamak | `shownSlot != 1` iken görünmezlik | Daima aktif `HeldToolSwingPivot` |

---

## Bölüm 3: Durum Makinesi
- **Rozet HUD:** `HIDDEN ↔ SHOWING_BADGES → HOLD_CHANNELING (rozetler gizli, yalnızca 210×12 px çubuk) → HIDDEN/SHOWING_BADGES`.
- **Yaş Tuğla:** `Kalıp → Kucak (+Y=-0.25m)` veya `Kalıp Dışı (+0.58m, SubId=1, StageByte=56)`. Kucak → `[Q]/[X]` sağlam + nem korunur (`>35°` eğimde `ClayLump`); `[G]` Survival `>0.12f` → `ClayLump`, `[F4]` sağlam. Yerde yağmur `>0.35` → `Min(0.30, m + 0.0025*dt)` (yerde kurumaz).
- **Betonarme Yıkım:** `Dirty Island → 2-Pass pieceHasVerifiedLowerSupport → Aktif Üst-Yapı Convex Hull → Kiriş maxCant > cantLim → DynamicActive Devrilme → FlagFracturedDebris + PruneOldestSleepingDebris(256) + Üst AABB Uyandırma`.

---

## Bölüm 4: Çapraz Sistem Etkileşim Matrisi (9 Sistem)
1. **Ağırlık & Stamina:** Bırakma anında tek seferde kütle sıfırlanır; dolu el kalıp reddi stamina harcamaz.
2. **Yük & Çökme:** 2 geçişli destek doğrulama sağlam tali kirişi korur, yarısı kırılan betonarme binayı devirir.
3. **Balyoz / TNT:** `[6] Balyoz` artık görünür ve sallanır; `FlagFracturedDebris` budaması split kilidini önler.
4. **Sıva / Boya / Kür:** `ClampKiln` kapak `stackTopY`'ye tam oturur; yerde yaş tuğla `StageByte` ile nemini korur.
5. **Hava / Yağmur:** Şiddetli yağmurda açık yerdeki yaş tuğla nemi artar (max `%30`), yerde kurumaz.
6. **Klan / PvP:** Yetkisiz alanda kilitli etkileşimler `BlockedStop` rozetiyle gösterilir ve engellenir.
7. **`[F4]` Yaratıcı Mod:** Malzeme kontrolü atlanır, dolu el kilidi korunur, `[G]` ıslak tuğlayı kile bozmaz.
8. **Save / Load v7:** `UserSettingsConfig` JSON istemcide; dünyada `DroppedWorldItem` (`SubId`, `Flags`, `StageByte`) Save v7 ile korunur.
9. **`[F2]` Test Menüsü:** Betonarme spawnında önceki `[F2]` yapıları temizlenir ve `-1.60m` temel çukuru kazılır.

---

## Bölüm 5: Ajan 2 Sorgulama & Çözüm Günlüğü (Tur 1 → Tur 2)
- **Tur 1 (`VERDICT: INCOMPLETE` — 11 Açık):**
  1. IMGUI emojileri `□` çıkar → **Çözüldü:** `256×16 px` prosedürel piksel atlas (`16.0 KB`, 0-GC).
  2. `[Q]/[X]/[G]` çakışması & eğim → **Çözüldü:** `IsAnyPhysicalCarryActive` öncelik zinciri + `return` + `25°/35°` eğim kuralı.
  3. Tali kirişlerin yanlış yıkılması → **Çözüldü:** 3-kural alt destek + **2 geçişli** `pieceHasVerifiedLowerSupport` (uygulama notu: Pass 1 ana kirişler → Pass 2 tali kirişler).
  4. `1.60 m` temel çukuru içi boşluk/softlock → **Çözüldü:** İç kolon `-1.10m`'den başlar + zıplama `>=1.20m` + `0.55m` bakım basamağı.
  5. `PruneOldestSleepingDebris` canlı parça silme/asılı enkaz → **Çözüldü:** `FlagFracturedDebris = 1<<4` + `SleepTimerSec >= 10s` + `+0.15m` üst AABB uyandırma.
  6. `BrickMold6` duvar içi taşma & `ClampKiln` `0` tuğla → **Çözüldü:** `!IsVoxelSolidAt && !Physics.CheckBox` + fallback; `0` tuğlada kapak gizli/reddedilir.
  7. Yerdeki yaş tuğla yağmur/Save v7 → **Çözüldü:** Yerde kurumaz, yağmurda `Min(0.30, +0.0025*dt)`; Save v7 `StageByte` kalıcı.
  8. Çift kaynak ayar çakışması & entity spam → **Çözüldü:** `UserSettingsConfig` tek doğruluk kaynağı + anlık callback; `MaxWorldDroppedItems = 256` birleştirme/temizleme.
  9. `[F4]` ıslak tuğla & dolu el rozet tablosu → **Çözüldü:** `[F4]`'te bozulmaz; `[E]/[K]` kilitli, `[R]` izinli, `[X]` bırak rozeti (tümü ikon atlasından).
  10. `1280×720` rozet taşması → **Çözüldü:** `560px`, max 4×2 kompakt rozet, kesin `PriorityRank` 1..4, aktif hold'da rozet gizli.
  11. `[6] Balyoz` pivot/swing/FPS-TPS → **Çözüldü:** Daima aktif `HeldToolSwingPivot` + TPS socket + otomatik `SetParent` + `0.38s` swing.
- **Tur 2 (`VERDICT: COMPLETE_SPEC`):** Tüm 11 madde çelişkisiz ve sayısal eşikli onaylandı. Uygulama notları: (1) `pieceHasVerifiedLowerSupport` 2 geçişli / `Y` artan sırada doldurulacak; (2) tüm rozet ikonları `256×16` piksel atlastan çizilecek.
