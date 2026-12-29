# DOK3 — Endüstri, Benzer Projeler ve Literatür Araştırması

> **İlgili Dokümanlar:**
> [DOK1 — Hedef ve Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md) · [DOK2 — Mevcut Kod Debug ve Akış Raporu](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) · **DOK3 (Bu Dosya)** · [DOK4 — Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Hızlı Oyun Oynayan / Test Eden Yapay Zeka Sistemlerinin Karşılaştırması

| Sistem | Nasıl Çalışır? | Maliyet / Erişim | Stratocraft QA İçin Uygunluk |
| :--- | :--- | :--- | :--- |
| **DeepMind SIMA / Genie** | Görsel akıştan (piksellerden) klavye-fare süren genel araştırma ajanları ve dünya modelleri | Kapalı araştırma (açık API/indirme yok) | **Uygun değil** — erişilemiyor. |
| **GameNGen / Oasis** | Oyun motoru olmadan piksellerden sonraki kareyi üreten difüzyon/video simülatörleri | Araştırma / yüksek GPU | **Uygun değil** — kendi C# fizik/bug kodumuzu test etmez. |
| **RL (Unity ML-Agents / PPO / DreamerV3)** | Tek haritada saatlerce/günlerce ödül fonksiyonuyla eğitim | Ücretsiz ama yüksek eğitim zamanı | **Uygun değil** — her gün değişen inşaat mekaniklerinde yeniden eğitim gerekir. |
| **Altera Project Sid / Mineflayer + Baritone** | Oyun içinde gerçek fizikle yürüyen bot köprüsü + yüksek seviyeli `goto(x,y,z)` A* voksel yol bulucu + hızlı LLM karar katmanı | **Açık kaynak mimari / Ücretsiz** | **BİREBİR UYGUN!** En doğru mimari referansımız. |
| **PoE / LoL Click-to-Move Navigasyon** | 2D/2.5D ızgara A* + yol düzleştirme (*string-pulling*) + yerel yönlendirme (*steering*) + dinamik yeniden rota | Sıfır dış bağımlılık | **BİREBİR UYGUN!** *"3 sn W, 2 sn D"* kırılganlığını tamamen ortadan kaldırır. |
| **Groq LPU / Cerebras / Gemini Flash-Lite** | Çok düşük gecikmeli (~150–500 ms) token/karar üretimi | Ücretsiz katman / çok düşük maliyet | **Beyin katmanı (Modül 5) olarak UYGUN** — oyun içi el-ayak köprüsü hazır olunca takılır. |
| **Unity Test Framework (`com.unity.test-framework`)** | Coroutine tabanlı `[UnityTest]`, `WaitForEndOfFrame` kare garantisi, CI uyumlu `PASS/FAIL` | **Projede zaten kurulu (`1.8.0`)** | **Çekirdek koşucu olarak UYGUN.** |

---

## 2. Bizim İçin En Önemli 3 Mimari Çıkarım

### 2.1. Mineflayer / Baritone Deseni: "Aksiyon Soyutlaması"
*Minecraft* yapay zeka projelerinin tamamı (Voyager, Project Sid, Baritone) LLM'e doğrudan *"500 ms W bas"* dedirtmez. Çünkü ağ gecikmesi, FPS düşüşü veya tek bir çakıl taşı yürüyüşü bozar. Bunun yerine bot iki katmanlıdır:
- **Üst katman (Yapay Zeka):** `MoveTo(doorFront)`, `OpenDoor()`, `DropBrick()` gibi anlamlı hedefler verir.
- **Alt katman (Oyun Motoru / Bot):** Hedefe gerçek fizikle (`WASD` + `Jump` + `Look`) yürür; takılırsa zıplar veya alternatif yola sapar.

### 2.2. Neden Hazır Unity `NavMesh` Yerine Kendi 2.5B `WorldSurfaceResolver` A*'ımız?
Unity'nin yerleşik `NavMesh` sistemi statik bölümlerde harikadır; ancak Stratocraft gibi **oyuncunun her saniye duvar örüp yıktığı, tabliye döktüğü, kapı açıp kapattığı** dinamik bir voksel + `RigidStructurePiece` dünyasında her küçük değişiklikte NavMesh'i yeniden pişirmek (`bake`) pahalı ve yavaştır.

Buna karşılık bizim `WorldSurfaceResolver` arayüzümüz **zaten anlık olarak günceldir**:
- `0.50 m` yatay hücre boyutunda, oyuncunun `20 m × 20 m` yerel penceresinde **en fazla `40 × 40 = 1.600` hücre** (2.5B: aynı XZ'de zemin kat + 2. kat düğümleri, en fazla ~`3.200` düğüm) üzerinde çalışan A* araması **`< 0.5 ms`** sürer ve **sıfır bake süresi** gerektirir.
- **Merdiven/basamak farkındalığı:** `Δy <= 0.55 m` ise normal adım, `0.55 m < Δy <= 1.25 m` ise `Space` (zıplama), daha yüksek ise geçilmez kabul edilir.
- **Kapı farkındalığı:** Açık kapı (`IsOpenOrLit == true`) yürünür; kapalı kapı engel sayılır (böylece pilot kapıyı açmadan içinden geçmeye çalışmaz, `BlockedByClosedDoor` döndürür!).
- **Yol düzleştirme (*string-pulling* / LoS):** Köşelerdeki zikzakları silip insan gibi akıcı düz çizgilerde yürütür.

### 2.3. Kare-Senkronize Görüntü & Hızlı AI Geri Beslemesi (Unreal Gauntlet / Unity QA)
Büyük stüdyoların otomatik oyun test hatlarında (*Unreal Gauntlet*, *Unity Automated QA*) her doğrulama adımı **deterministik bariyer** kullanır:
1. Girdi / aksiyon uygulanır,
2. Sabit sayıda fizik adımı + `WaitForEndOfFrame` ile **gerçekten en az 2 yeni kare** çizilir (`frameAfter >= frameBefore + 2`),
3. Ancak o anda framebuffer'dan PNG + telemetri alınır.

Bu kural uygulandığında Devir `#129`'da yaşadığımız *"önceki kareyi yakalama"* hatası **matematiksel olarak imkânsız** hale gelir.

---

## 3. Maliyet ve Risk Özeti

- **Ek lisans / ücret:** **0 TL** (100% yerel + zaten kurulu Unity 6 paketleri).
- **Harici bağımlılık / Asset Store riski:** **0** (dışarıdan DLL/paket indirme yok).
- **Sonradan büyüyebilirlik:** Modül 5 (`QaExternalAiBridge`) standart JSON arayüzü kullandığı için ileride Groq, Cerebras, Gemini Flash-Lite veya yerel Ollama hiçbir oyun kodunu değiştirmeden bağlanabilir.
