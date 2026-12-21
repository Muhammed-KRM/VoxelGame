# DOK1 — Hedef ve Gereksinim Dokümanı: Giriş Menüsü, ARK Tarzı Dünya Ayarları ve Büyük Ölçekli Online Altyapı

> **Doküman Ailesi (4'lü Mühendislik Paketi — `giris-menusu-ve-buyuk-olcekli-online-altyapi`)**
> 1. **[DOK1 — Hedef ve Gereksinim Dokümanı (Bu Doküman)](./DOK1_HEDEF_VE_GEREKSINIMLER.md)** *(Biz Ne Yapmak İstiyoruz?)*
> 2. **[DOK2 — Mevcut Kod Debug ve Akış Raporu](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)** *(Şu Anki Sistem Nasıl Çalışıyor?)*
> 3. **[DOK3 — Endüstri, Benzer Projeler ve Literatür Araştırması](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)** *(Başkaları Nasıl Yapmış?)*
> 4. **[DOK4 — Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)** *(Nasıl Geliştireceğiz?)*

---

## 1. Vizyon, Amaç ve Referans Oyun UX Kıyaslaması

### 1.1. Temel Amaç
Stratocraft şu anda açılışta herhangi bir giriş menüsü, kayıt yuvası (save slot) yöneticisi veya dünya kuralı yapılandırması olmadan doğrudan FPS oyun içi sahnesine girmektedir (bkz. [DOK2](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md#1-yönetici-özeti-ve-mevcut-mimari-haritası)). Bu dokümanın amacı; oyunu hem **tek oyunculu (Singleplayer)** hem **arkadaşlarla anında eşli oyun (Listen-Server Host/Join)** hem de **yüzlerce/binlerce oyuncuyu destekleyen genel ve başlıksız (Dedicated/Public) çok oyunculu sunucular** için AAA seviyesinde bir **Giriş Menüsü, Dünya/Kural Motoru ve Büyük Ölçekli Online Deneyim** standardına kavuşturmaktır.

Tasarımın üç temel ilkesi vardır:
1. **Sıfır Sürtünmeli İlk 10 Saniye:** Yeni bir oyuncu oyunu açtığında canlı, atmosferik bir yüzen ada manzarası eşliğinde net karar ağaçlarıyla karşılaşmalı; tek tıkla "Devam Et", "Tek Oyunculu", "Arkadaşlarla Oyna" veya "Sunucular" akışına girebilmelidir.
2. **İstemci Tercihi ile Dünya Kurallarının Kesin Ayrımı:** Grafik, ses, tuş ataması ve HUD ölçeği (`UserSettingsConfig`) yerel istemci profilinde yaşarken; tohum (`Seed`), biyom, hayatta kalma çarpanları, yapısal çökme, afet sıklığı ve klan/PvP/ölüm kuralları (`WorldRulesConfig`) her kayıtlı dünyaya veya sunucuya özel olarak saklanır.
3. **Anayasa Ölçeğine Hazır Katmanlı Online Omurga:** Tek oyunculu yerel otoriter döngü, 2–16 oyunculu arkadaş Listen-Server oturumu, 64–200 oyunculu klan savaşı Dedicated sunucusu ve 1.000+ oyunculu `512×512 m` `ZoneTile` çoklu-parçalı (sharded) dünya mimarisi aynı otoriter simülasyon sözleşmesini paylaşmalıdır.

### 1.2. Sekiz Referans Oyundan UX Çıkarımları
Aşağıdaki kıyaslama matrisi; sandbox, hayatta kalma ve çok oyunculu inşaat türlerinin 8 öncü oyunundan Stratocraft'a doğrudan alınacak güçlü UX kalıplarını ve özellikle kaçınılacak sürtünme noktalarını özetler:

| Referans Oyun | Ana Menü & Atmosfer | Dünya Oluşturma & Ayarlar | Arkadaşlarla / Çok Oyunculu Akış | Stratocraft'a Alınacak Kalıp | Kaçınılacak Sürtünme |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Minecraft** | İkonik, hızlı, kas hafızasına uygun net düğmeler | Sekmeli dünya oluşturma (`Game / World / Experiments`), seed & önayarlar | LAN, doğrudan IP, harici sunucu listesi | Sade kayıt yuvası listesi + anında LAN görünürlüğü + doğrudan `IP:Port` | Java port yönlendirme karmaşası ve dağınık harici hesap duvarları |
| **The Forest / Sons of the Forest** | Sinematik, atmosferik canlı arka plan; az metin | Çevre/mevsim/saldırganlık/yapı yıkımı hızlı anahtarları | P2P lobi + arkadaş listesinden tek tıkla drop-in | Canlı atmosferik sahne üstü temiz menü + düşük sürtünmeli arkadaş lobisi | Derin matematiksel çarpanların eksikliği |
| **Astroneer** | Canlı gezegen/istasyon arka planı, yumuşak kamera geçişi, zarif panel hissi | Kaynak/oksijen/enerji kalibrasyonu hissi veren net kaydırıcılar | Platform arkadaş listesinden anında katılım | Canlı 3B yüzen ada arka planı + temiz önayar kalibrasyon hissi | Dedicated sunucu kurulumunun oyun dışına tamamen itilmesi |
| **Hytale** | Modern, modüler, görsel kart/thumbnail odaklı merkez ekran | Görsel önizlemeli şablonlar ve içerik üretici odaklı dünya kurulumu | Macera / topluluk sunucusu ayrımı, sunucu kaynaklı UI uyumluluğu | Dünya kartlarında küçük önizleme/biyom rozeti + Zero-Trust mod uyumluluk ekranı | Aşırı ağır web/HTML katmanı kaynak tüketimi |
| **ARK: Survival Evolved** | `Host / Local` ile `Dedicated Server` ayrımı net | **Altın Standart:** Sekmeli (`General / Advanced / Breeding`) onlarca çarpan kaydırıcısı | Host/Local tek ekranından non-dedicated veya dedicated sunucu başlatma | **6 sekmeli ARK-tarzı kaydırıcı & önayar motoru** + sayısal alan + JSON kopyala/yapıştır | Düzensiz, gruplanmamış uzun metin duvarları ve "tether distance" kısıtı |
| **Valheim** | Sakin, atmosferik; doğrudan karakter + dünya seçimi | **World Modifiers:** `Casual / Normal / Hard / Immersive` önayarları + granüler kaydırıcılar | Mevcut tek oyunculu dünyayı tek kutucukla (`Start Server` + parola) eşliye açma | **Tek oyunculu dünyayı tek tıkla Listen-Server'a çevirme** + 5 hazır önayar + davet kodu | Parola/çapraz oyun kodlarının gizli kalması |
| **Rust** | İşlev odaklı, devasa ölçekli sunucu tarayıcısı | İstemci tarafında yok (tamamen sunucu tarafı) | Resmi / Topluluk / Modlu / Geçmiş sekmeleri, ping, oyuncu sayısı, wipe bilgisi | Yüksek ölçekli **Sunucu Tarayıcısı** (sekmeler, ping rengi, kural etiketleri, favori/geçmiş) | Yeni oyuncuyu boğan kalabalık tarayıcı + arkadaşlarla yerel host kuramama |
| **V Rising** | Koyu fantastik temiz estetik, yapılandırılmış sunucu kartları | Oyun içi `ServerGameSettings` editörü gibi kategorize kural listesi | `Private Game` + etiket/filtre ağırlıklı PvE/PvP/Squad sunucu tarayıcısı | Sunucu tarayıcısında **sağ kural özet çekmecesi** + oyun içi sunucu kuralı dışa aktarımı | İlk kurulumda zorunlu uzun form doldurma baskısı |

---

## 2. Ana Giriş Menüsü (Main Entry Menu) Spesifikasyonu

### 2.1. Canlı Atmosferik Arka Plan (Live 3D Backdrop)
- Oyun açıldığında siyah/statik ekran yerine **gerçek zamanlı 3B yüzen ada sahnesi** çalışır:
  - Yavaş yörünge/drift yapan sinematik kamera, hacimsel bulut katmanları, hafif rüzgarla sallanan ağaçlar, uzakta bir şantiye/fener ışığı ve gerçek zamanlı saat döngüsü (oyuncunun son dünyasının biyom veya gün/gece atmosferine yumuşak uyum).
  - Alt menülere geçildiğinde kamera küçük, sarsıntısız bir paralaks kayması (`<= 0.35 sn` ease-out) yapar; panel arkası hafif yarı saydam koyu cam/parşömen tonlu (`alpha ~0.78`) kontrast katmanıyla yüksek okunabilirlik sağlar.
  - Performans koruması: Ana menüdeyken GPU yükünü gereksiz şişirmemek için ayrı **Menü FPS Limiti** (varsayılan `60 FPS`, ayarlanabilir) ve düşük donanım için "Durağan Arka Plan" seçeneği bulunur; kaplama VRAM bütçesi `< 16.0 MB` kuralını ihlal etmez.

### 2.2. Ana Ekran Yerleşimi ve Düğme Hiyerarşisi

```mermaid
flowchart LR
    BOOT["Oyun Açılışı\n(Bootstrap / MainMenu)"] --> MAIN["Ana Giriş Menüsü\n(Canlı 3B Yüzen Ada)"]
    MAIN --> CONT["Hızlı Devam Et\n(Son Dünya / Son Sunucu)"]
    MAIN --> SP["1. Tek Oyunculu\n(Dünya Yöneticisi)"]
    MAIN --> FR["2. Arkadaşlarla Oyna\n(Listen-Server Host / Join)"]
    MAIN --> MP["3. Çok Oyunculu\n(Public & Dedicated Tarayıcı)"]
    MAIN --> SET["4. Ayarlar\n(5 Sekmeli UserSettings)"]
    MAIN --> PROF["5. Profil ve Karakter\n(Kimlik, Görünüm, İstatistik)"]
    MAIN --> EXIT["6. Çıkış\n(Güvenli Kapanış Onayı)"]

    SP --> SP_NEW["Yeni Dünya Oluştur\n(ARK Tarzı 6 Sekme)"]
    FR --> FR_HOST["Oda Kur (Host)"]
    FR --> FR_JOIN["Odaya Katıl (LAN / Kod / IP)"]
    MP --> MP_DIRECT["Doğrudan IP:Port"]
    MP --> MP_DED["Dedicated Sunucu Sihirbazı"]
```

- **Sol Dikey Navigasyon Sütunu (Birincil İşlemler):**
  1. **Devam Et *(Koşullu — en üstte vurgulu kart)***: Yalnızca en az 1 kayıtlı dünya veya son başarılı sunucu varsa görünür; dünya adı, son oynama zamanı ve mod rozetini gösterir.
  2. **Tek Oyunculu (Singleplayer):** Dünya Yöneticisi + Yeni Dünya Oluşturma ekranı.
  3. **Arkadaşlarla Oyna (Play with Friends):** 1-tık Listen-Server Oda Kur / LAN + Davet Kodu + IP ile Katıl ekranı.
  4. **Çok Oyunculu (Multiplayer):** Genel Sunucu Tarayıcısı (Official / Community / Modded / Favorites / History) + Doğrudan IP + Dedicated Sunucu Yapılandırma Sihirbazı.
  5. **Ayarlar (Settings):** 5 sekmeli istemci ayarları (`UserSettingsConfig`).
  6. **Profil ve Karakter (Profile / Character):** Oyuncu adı, deterministik yerel UUID/kimlik rozeti, karakter görünüm önayarları (zırh/siluet önizleme), toplam oynama süresi ve başarım özeti.
  7. **Çıkış (Exit):** Masaüstüne dönüş (aktif arka plan kaydı/sunucu varsa onay diyalogu).
- **Yardımcı Köşe Öğeleri:**
  - **Sol Üst:** Stratocraft logosu + alt başlık + sürüm numarası (tıklanınca *Sürüm / Hakkında* penceresi açılır).
  - **Sağ Üst:** Profil özeti rozeti (Avatar, Oyuncu Adı, Çevrimiçi/Çevrimdışı durum göstergesi) + hızlı dil göstergesi.
  - **Sağ Alt:** Kısa sistem sağlık / sürüm rozeti ve klavye gezinme ipucu (`[↑/↓] Seç · [Enter] Onayla · [Esc] Geri`).

### 2.3. Duyarlı (Responsive) Çözünürlük ve Erişilebilirlik Kuralları
- Desteklenen referans çözünürlükler: `1280×720` (16:9 alt sınır), `1920×1080` (FHD), `2560×1440` (QHD), `3840×2160` (4K) ve `2560×1080` / `3440×1440` (21:9 ultrawide).
- Tüm paneller oransal/esnek yerleşim (`Flex`/ankraj + güvenli alan kenar boşluğu) kullanır; sabit `1920px` koordinat varsayımı kesinlikle yasaktır.
- Tam fare + klavye (`Tab / Shift+Tab / Yön Tuşları / Enter / Esc`) odak halkası desteği zorunludur.

---

## 3. Tek Oyunculu, Dünya Yöneticisi ve ARK Tarzı Dünya Oluşturma

### 3.1. Dünya Yöneticisi (Save Slot Manager)
Her tek oyunculu veya Listen-Server dünyası kendi yalıtılmış dizininde (`saves/<world_id>/`) yaşar:
- `world_meta.json`: Dünya ID'si, görüntü adı, oluşturma/son oynama UTC zaman damgası, toplam oynama süresi (sn), oyun modu, şema sürümü (`v4`), disk boyutu önbelleği, son kayıt küçük resmi (`thumbnail.png` opsiyonel, `<64 KB`).
- `world_rules.json`: Dünyaya ait tam `WorldRulesConfig` kuralları.
- `.sregion` bölge dosyaları + `rigid_timber_v4.bin` + `players/<player_uuid>.json` (envanter, konum, sağlık/kalori, uyuyan beden durumu).

**Dünya Kartı Bilgileri ve Eylemleri:**
- Liste sıralama ve filtreleme: Son Oynanan / İsim (A-Z) / Boyut / Mod; arama kutusu.
- Her kartta: Dünya Adı, Mod & Önayar rozeti (`Gerçekçi / Standart / Rahat / Hardcore / Yaratıcı / Özel`), Seed değeri, Son Oynama Tarihi, Oynama Süresi, Disk Boyutu (`MB`), Şema Uyumluluğu rozeti.
- Seçili dünya eylemleri:
  - **Dünyayı Başlat (Play)** — Tek oyunculu yükle.
  - **Arkadaşlara Aç (Host as Listen-Server)** — Tek tıkla aynı dünyayı eşli lobi ekranına taşır (Valheim kalıbı).
  - **Kuralları Düzenle** — Dünya yeniden üretimi gerektirmeyen kuralları (zorluk, çarpanlar, PvP, afetler) güvenle günceller; Seed/Harita Ölçeği gibi üretim sonrası kilitli alanlar kilit simgesi ve açıklamasıyla salt-okunur gösterilir.
  - **Yedekle (Backup)** — `saves/_backups/<world_id>_<YYYYMMDD_HHMMSS>/` klasörüne atomik kopya oluşturur.
  - **Yeniden Adlandır (Rename)** — Dosya sistemi güvenli doğrulama ile yalnızca görüntü adını günceller.
  - **Sil (Delete)** — İki aşamalı onay penceresi (dünya adını yazma veya 2 sn basılı tutma koruması).

### 3.2. ARK Tarzı Sekmeli Gelişmiş Dünya Oluşturma (`WorldRulesConfig`)

#### Hızlı Önayar Çubuğu (5 Hazır Önayar + Özel)
Ekranın üst kısmında 5 hazır önayar düğmesi bulunur. Herhangi bir önayara tıklandığında 6 sekmedeki tüm kaydırıcılar anında o profile geçer; kullanıcı herhangi bir parametreyi elle değiştirdiği anda profil otomatik olarak **Özel (Custom)** etiketini alır. Ayrıca üst çubukta **Kuralları Kopyala (JSON/Kod)**, **Kuralları İçe Aktar** ve **Varsayılana Sıfırla** eylemleri yer alır.

| Parametre Grubu | **Gerçekçi** *(Anayasa Vars.)* | **Standart** | **Rahat** | **Hardcore** | **Yaratıcı (Creative)** |
| :--- | :---: | :---: | :---: | :---: | :---: |
| Kalori / Susuzluk / Isı Tüketimi | `1.00x` | `0.80x` | `0.40x` | `1.35x` | `0.00x` (Kapalı) |
| Yapısal Çökme (Domino) | Tam Fizik (`1.00x`) | Tam Fizik (`1.25x` dayanım) | Esnek (`2.00x` dayanım) | Tam Fizik (`0.85x` dayanım) | Seçilebilir (Vars. Kapalı) |
| Kürlenme & Yağmur Bozulması | `1.00x` / Açık | `0.65x` / Açık | `0.25x` / Kapalı | `1.25x` / Açık | `0.05x` / Kapalı |
| Taşıma Ağırlığı / Kazı Hızı | `1.00x` / `1.00x` | `1.25x` / `1.25x` | `2.00x` / `2.00x` | `0.85x` / `0.90x` | Sınırsız / `5.00x` |
| Canlı Agresifliği / Can / Hasar | `1.00x / 1.00x / 1.00x` | `0.90x / 0.90x / 0.85x` | `0.50x / 0.70x / 0.50x` | `1.50x / 1.50x / 1.60x` | `0.00x` (Barışçıl) |
| Afet Sıklığı / Kanlı Ay | `1.00x` / Her 3 gece | `0.85x` / Her 4 gece | `0.40x` / Her 7 gece | `1.50x` / Her 2 gece | `0.00x` (Kapalı) |
| Ölüm Ganimet Kuralı | Mod 1 (Envanter düşer) | Mod 1 (Envanter düşer) | Mod 3 (Eşya korunur) | Mod 2 (Tam ganimet / Tek can seç.) | Mod 3 (Ölümsüz) |

#### 6 Gelişmiş Ayar Sekmesi (Tüm Kaydırıcılarda Doğrudan Sayısal Giriş + Tooltip Zorunludur)

**Sekme 1 — Dünya, Tohum ve Biyomlar (`World & Biomes`)**
| Parametre | Tip | Aralık | Varsayılan | Açıklama |
| :--- | :--- | :---: | :---: | :--- |
| Dünya Adı | Metin | 1–48 karakter | `"Yeni Ada"` | Kayıt yuvası başlığı |
| Dünya Tohumu (`WorldSeed`) | Sayı / Metin -> Hash | `int32` + Zar butonu | Rastgele | Deterministik ada & biyom tohumu |
| Harita Yarıçapı / Ada Ölçeği | Seçim | `Küçük / Standart / Büyük / Kıta` | `Standart` | Yüzen ada zinciri ve ufuk mesafesi |
| Biyom Çeşitliliği & İklim Ofseti | Kaydırıcı | `-10 °C .. +10 °C` | `0.0 °C` | Küresel sıcaklık ve yağış dengesi |
| Gün / Gece Döngü Süresi | Kaydırıcı | `10 .. 120 dk` | `30 dk` | 1 oyun içi tam gün süresi |
| Zaman Ölçeği İzni (`1x..600x`) | Anahtar | `Açık / Kapalı` | `Açık` (SP/Host) | Host/SP zaman hızlandırma yetkisi |
| Kaynak & Maden Bolluğu | Kaydırıcı | `0.25x .. 5.00x` | `1.00x` | Damar, orman ve taş yoğunluğu |
| Kaynak Yenilenme Hızı | Kaydırıcı | `0.00x .. 5.00x` | `1.00x` | Kesilen ağaç/bitki geri dönüş hızı |

**Sekme 2 — Hayatta Kalma (`Survival: Kcal / Thirst / Temp`)**
| Parametre | Tip | Aralık | Varsayılan | Açıklama |
| :--- | :--- | :---: | :---: | :--- |
| Çevre Etkileri (Üşüme/Sıcaklama/Boğulma) | Anahtar | `Açık / Kapalı` | `Açık` | Termal & sıvı tehlike simülasyonu |
| Kalori (Kcal) Tüketim Çarpanı | Kaydırıcı | `0.00x .. 3.00x` | `1.00x` | Efor ve bazal metabolizma tüketimi |
| Susuzluk Tüketim Çarpanı | Kaydırıcı | `0.00x .. 3.00x` | `1.00x` | Sıcaklık ve efora bağlı sıvı kaybı |
| Vücut Isısı Duyarlılığı | Kaydırıcı | `0.00x .. 3.00x` | `1.00x` | Hipotermi / hipertermi hız çarpanı |
| Besin Bozulma (Spoilage) Çarpanı | Kaydırıcı | `0.00x .. 3.00x` | `1.00x` | Gıda çürüme hızı (`0.00x` = bozulmaz) |
| Stamina Tüketim Çarpanı | Kaydırıcı | `0.00x .. 2.00x` | `1.00x` | Koşu, kazı, dövüş efor harcaması |
| Alet Dayanıklılık Kaybı | Kaydırıcı | `0.00x .. 2.00x` | `1.00x` | Alet ve zırh aşınma çarpanı |
| Doğal Can Yenilenme Çarpanı | Kaydırıcı | `0.00x .. 3.00x` | `1.00x` | Tokluk & dinlenme iyileşme hızı |

**Sekme 3 — İnşaat, Çökme, Kürlenme ve Taşıma (`Construction & Physics`)**
| Parametre | Tip | Aralık | Varsayılan | Açıklama |
| :--- | :--- | :---: | :---: | :--- |
| Yapısal Çökme (Two-Phase Collapse) | Seçim | `Tam Fizik / Esnek / Kapalı` | `Tam Fizik` | Dial's Bucket + Tributary Load DAG |
| Yapısal Yük Dayanımı Çarpanı | Kaydırıcı | `0.50x .. 3.00x` | `1.00x` | Kereste/taş/beton kırılma eşiği |
| Harç & Beton Kürlenme Süresi | Kaydırıcı | `0.05x .. 3.00x` | `1.00x` | Islak harç/beton priz alma süresi |
| Yağmurda Bağlayıcı Bozulması | Anahtar | `Açık / Kapalı` | `Açık` | Çadır/sundurmasız harç-çimento bozulması |
| Taşıma Ağırlığı (Carry-Weight) Çarpanı | Kaydırıcı | `0.50x .. 5.00x` | `1.00x` | Elle ve el arabası/kağnı taşıma kapasitesi |
| Kazı ve İnşa Hızı Çarpanı | Kaydırıcı | `0.50x .. 5.00x` | `1.00x` | Blok kırma ve yerleştirme temposu |
| Örs Özel Silah Tasarımı (`AllowCustomItemDesign`) | Anahtar | `Açık / Kapalı` | `Açık` | `16×32×4` Anvil serbest silah tasarımı |

**Sekme 4 — Afetler ve Hava Durumu (`Disasters & Weather`)**
| Parametre | Tip | Aralık | Varsayılan | Açıklama |
| :--- | :--- | :---: | :---: | :--- |
| Küresel Afet Sıklığı (12 Afet) | Kaydırıcı | `0.00x .. 3.00x` | `1.00x` | `0.00x` afetleri devre dışı bırakır |
| Afet Şiddet ve Hasar Çarpanı | Kaydırıcı | `0.25x .. 3.00x` | `1.00x` | Meteor, deprem, fırtına, volkan hasarı |
| Kanlı Ay Döngüsü (Gece Aralığı) | Sayı / Kaydırıcı | `0 (Kapalı) .. 14 gün` | `3 gün` | Anayasa varsayılanı her 3. gece |
| Titan Doğma İzni & SGP Ölçekleme | Anahtar + Kaydırıcı | `Açık/Kapalı` + `0.50x..5.00x` | `Açık` / `1.00x` | 30k–100k HP Titan dinamik SGP ölçeği |
| Aşırı Hava Olayları Sıklığı | Kaydırıcı | `0.00x .. 3.00x` | `1.00x` | Tipi, yıldırım fırtınası, sıcak dalgası |

**Sekme 5 — Savaş, Zorluk ve Canlılar (`Combat & Creatures`)**
| Parametre | Tip | Aralık | Varsayılan | Açıklama |
| :--- | :--- | :---: | :---: | :--- |
| Zorluk Önayarları | Seçim | `Barışçıl / Kolay / Normal / Zor / Kabus / Özel` | `Normal` | Canlı çarpanlarını toplu ayarlar |
| Canlı Agresiflik Çarpanı | Kaydırıcı | `0.00x .. 3.00x` | `1.00x` | **`0.00x` kesin barışçıl (ezilme yok!)** |
| Canlı Can (HP) Çarpanı | Kaydırıcı | `0.25x .. 4.00x` | `1.00x` | Yabani mob ve boss can çarpanı |
| Canlı Hasar Çarpanı | Kaydırıcı | `0.00x .. 4.00x` | `1.00x` | Yabani mob saldırı hasarı |
| Oyuncu Saldırı Hasarı Çarpanı | Kaydırıcı | `0.50x .. 5.00x` | `1.00x` | Oyuncu 240 Hz melee/menzilli hasar |
| Solo Zindan Boss HP Tavanı | Kaydırıcı | `1.00x .. 2.00x` | `1.30x` | `SingleplayerDungeonHpCap` uyumlu |
| Uzuv Hasarı / Parçalama | Anahtar | `Açık / Kapalı` | `Açık` | Bölgesel zırh & uzuv yaralanması |
| Evcil Hayvan Evcilleştirme & Kuluçka Hızı | Kaydırıcı | `0.25x .. 5.00x` | `1.00x` | Sınırsız pet ordusu yetiştirme temposu |

**Sekme 6 — Klan, PvP, Çevrimdışı Kalkan ve Ölüm (`Clan, PvP & Death`)**
| Parametre | Tip | Aralık | Varsayılan | Açıklama |
| :--- | :--- | :---: | :---: | :--- |
| PvP Modu | Seçim | `Kapalı / Yalnızca Klan Savaşı / Tam PvP / Planlı PvP` | `Yalnızca Klan Savaşı` | Oyuncular arası hasar kuralı |
| **Ölüm-Ganimet Kuralı (Mod 1 / 2 / 3)** | Seçim | `Mod 1: Envanter Düşer` / `Mod 2: Tam Yağma` / `Mod 3: Eşya Korunur` | `Mod 1` | Anayasa 3 kademeli ölüm cezası |
| Çevrimdışı Klan Kalkanı Süresi | Kaydırıcı | `0 .. 168 saat` (`0..7 gün`) | `48 saat` | 3-yollu `IsSiegeable` koruma penceresi |
| Çevrimdışı Uyuyan Beden (`STATE_OFFLINE_SLEEPING`) | Seçim | `Kalıcı (Yağmalanabilir) / Kalıcı (Korumalı) / Yok Olur` | `Kalıcı (Korumalı)` | `[E]` yağma / `[H]` taşıma kuralı |
| Klan Maksimum Üye & Çit Alan Bütçesi | Sayı | `1 .. 100 üye` / `0.5x..3.0x` | `25 üye` / `1.00x` | 3D çit 2.5D scanline alan sınırı |
| Kuşatma Hazırlık / Süre | Kaydırıcı | `1..30 dk` / `15..180 dk` | `5 dk` / `60 dk` | `2×2` Savaş Totemi kuşatma penceresi |
| Tek Can (Hardcore Permadeath) | Anahtar | `Açık / Kapalı` | `Kapalı` | Ölünce izleyici / dünya kilidi |

---

## 4. Arkadaşlarla Oyna (Play with Friends — Listen-Server)

### 4.1. Tek Tıkla Oda Kur (Host Listen-Server)
- Oyuncu ister mevcut bir tek oyunculu dünyayı seçip ister yeni bir dünya oluşturup **tek tıkla yerel otoriter sunucu (`NetworkTopologyMode.HostLoopback` + UDP soket dinleyici)** başlatır.
- **Oda Yapılandırma Alanları:**
  - **Oda Adı:** Varsayılan `"<OyuncuAdı>'nın Adası"`.
  - **Görünürlük:** `Yalnızca LAN` / `Davet Koduyla (Özel)` / `Arkadaşlar` / `Genel Liste`.
  - **Parola:** Opsiyonel (`0–32` karakter; boşsa şifresiz, doluysa SHA-256 + tuzlanmış el sıkışma doğrulaması).
  - **Otomatik Davet Kodu:** Oda açıldığında üretilen kopyalanabilir kısa kod (örn. `STRT-4H9K-2M7P`, tek tıkla panoya kopyala).
  - **Maksimum Oyuncu:** `2 – 16` önerilen (Listen-Server bant/CPU bütçesine göre; `17–32` seçilirse donanım uyarısı gösterilir).
  - **Portlar:** Ana Netcode UDP (`7777`) + Voxel Akış UDP (`7778`), çakışmada otomatik alternatif önerisi + Relay/UPnP geçişi.
  - **Dünya Kuralları Kısayolu:** Oda açmadan önce 6 sekmeli `WorldRulesConfig` özeti görüntülenebilir/düzenlenebilir.

### 4.2. Odaya Katıl (Join Flows)
1. **LAN Otomatik Keşif Sekmesi:** Yerel ağdaki tüm açık Listen-Server ve LAN Dedicated sunucuları UDP yayın (`Broadcast`) ile 2 saniye içinde listeler (Oda Adı, Host, Oyuncu `2/8`, Ping ms, Sürüm/Mod uyumu).
2. **Davet Kodu ile Katıl:** Kısa davet kodunu yapıştırıp tek tıkla bağlanma (LAN/Direct çözümleyici veya gelecekteki Relay adaptörü üzerinden `INetworkTransport` soyutlamasıyla).
3. **Doğrudan `IP:Port` ile Katıl:** IPv4/IPv6 veya alan adı + port + opsiyonel parola + son bağlanılan 10 adres geçmişi.

### 4.3. Host Yöneticilik ve Yetki Paneli (ESC -> Oturum Yönetimi)
- Yalnızca Host ve atanan Moderatörler tarafından görülebilen canlı oturum yönetim ekranı:
  - Bağlı oyuncular listesi: Ad, UUID özeti, Ping (ms), Paket Kaybı (%), Aktif Bölge/Chunk, Rol (`Host / Admin / Mod / Oyuncu`).
  - İşlemler: **Rol Değiştir**, **At (Kick — gerekçeli)**, **Yasakla (Ban / Unban)**, **Beyaz Liste (Whitelist) Aç/Kapa**, **Davet Kodunu Yenile**.
  - Zaman Ölçeği (`1x–600x`) yalnızca `Host/Admin` tarafından değiştirilebilir; diğer oyuncular bu kontrolü kilitli/salt-okunur görür (`SpatialAoiAndSwarmNetSystem.CanModifyTimeScale`).
  - **Güvenli Kapatma:** Host odadan çıkarken tüm istemcilere `5 sn` kaydetme bildirimi gönderilir, tüm oyuncu envanterleri + uyuyan bedenler + kirli chunk'lar atomik olarak diske yazılır.

---

## 5. Çok Oyunculu: Genel Sunucu Tarayıcısı ve Dedicated Sunucu

### 5.1. Genel Sunucu Tarayıcısı (Public Server Browser)
- **Üst Sekmeler:** `Resmi (Official)` · `Topluluk (Community)` · `Modlu (Modded)` · `Favoriler` · `Geçmiş` · `LAN`.
- **Üst Arama ve Filtre Şeridi:**
  - Serbest metin arama (sunucu adı, açıklama, etiket).
  - Hızlı filtreler: Bölge (`Tümü / EU / TR-ME / NA / AS`), Oyun Modu (`PvE / Klan Savaşı / Tam PvP / Hardcore / Yaratıcı`), Maks Ping (`<50 / <100 / <200 ms`), `Boş Sunucuları Gizle`, `Dolu Sunucuları Gizle`, `Şifresiz`, `Sürüm Uyumlu`.
  - Her sekmeden erişilebilir **Doğrudan Bağlan (`IP:Port`)** ve **Yenile (Asenkron Ping Probe)** düğmeleri.
- **Sunucu Listesi Tablosu (Sanal Kaydırmalı / Virtualized — 1.000+ satırda 0 GC):**
  - Sütunlar: ★ Favori · Sunucu Adı & Kural Rozetleri (`2x Hasat · Mod-1 · 12 Afet · Çökme Açık`) · Oyuncu (`142 / 200`, sıra varsa `+12`) · Ping (`ms`, yeşil/sarı/kırmızı) · Oyun Günü & Mevsim · Son Wipe · Kilit / Mod İkonu.
- **Sağ Kural ve Mod Özet Çekmecesi (V Rising / Rust Hibriti):**
  - Seçili sunucunun `WorldRulesConfig` özet kartı (PvP, Ölüm Modu, Çevrimdışı Kalkan, Afetler, Çarpanlar).
  - **Zero-Trust Mod Doğrulaması:** Sunucu özel mod gerektiriyorsa mod listesi, boyutları ve SHA-256 doğrulama durumu gösterilir; eksik mod varsa kullanıcı onaylı güvenli senkron veya tek tıkla iptal sunulur.

### 5.2. Başlıksız (Headless) Dedicated Sunucu Yapılandırması
- Oyun istemcisinin *Çok Oyunculu -> Dedicated Sunucu Oluştur* sekmesi, topluluk yöneticilerinin tek bir harici dosya hatası yapmadan sunucu kurabilmesi için **hazır `ServerConfig.json` + `.env` + `start-dedicated.ps1/.sh` paketi** dışa aktarır.
- Mevcut `GameRuntimeOptions` ve `EnvLoader` anahtarlarıyla `%100` uyumlu çalışır:
  - `SERVER_MODE=DedicatedServer`, `SERVER_PORT_NETCODE=7777`, `SERVER_PORT_VOXEL_STREAM=7778`, `SERVER_MAX_PLAYERS=64..1000`, `STRATOCRAFT_WORLD_SEED`, `STRATOCRAFT_SAVE_DIR`, `SERVER_ADMIN_API_KEY`, `CONTRACT_SIGNING_SECRET`, `MAX_GAME_RAM_MB`, `MAX_TEXTURE_VRAM_MB`, `ACTIVE_CHUNK_RADIUS_XZ`.
- Başlıksız sunucu CLI bayrakları: `-dedicatedServer -batchmode -nographics -config ./ServerConfig.json -world ./saves/my_server`.
- Sunucu konsolu ve yerel yönetici API'si üzerinden canlı oyuncu sayısı, TPS (`60 Hz` hedef), aktif `ZoneTile` yükü, bellek kullanımı ve anlık `save` / `broadcast` / `kick` / `shutdown` komutları desteklenir.

---

## 6. Kapsamlı Ayarlar Menüsü (Settings — `UserSettingsConfig`)

Tüm istemci ayarları `Application.persistentDataPath/user_settings_v1.json` dosyasında atomik olarak saklanır (eski `PlayerPrefs` anahtarlarından ilk açılışta tek seferlik güvenli göç yapılır) ve her değişiklikte anında uygulanır / "Değişiklikleri Kaydet / Geri Al" (15 sn ekran çözünürlüğü geri alma sayacı dahil) desteklenir.

### 6.1. Sekme 1 — Grafik ve Performans
- **Görüntü:** Ekran Modu (`Kenarlıksız Tam Ekran / Tam Ekran / Pencereli`), Çözünürlük, Yenileme Hızı, VSync, Oyun İçi FPS Limiti (`30 / 60 / 90 / 120 / 144 / Sınırsız`), Ana Menü FPS Limiti (`30 / 60`), Render Ölçeği (`%50–%100`).
- **Görsel Kalite:** Görüş Mesafesi (`6–14 Chunk`), Gölge Kalitesi, Hacimsel Bulut Kalitesi, Su/Sıvı Yansıması, VFX Yoğunluk Limiti, Parlaklık / Gamma.
- **Anayasa Performans & Optimizasyon Bayrakları *(Tümü Kalıcı Kaydedilir)*:**
  - `EnableSubChunkPartialMeshing` (16×16×16 Alt-Chunk Kısmi Meshing)
  - `EnableUndergroundCaveCulling` (Yeraltı Mağara Kırpma)
  - `EnableDistantHorizonLod` (Uzak Ufuk LOD Kabukları)
  - `EnableBurstAndAsyncBakeMesh` (Burst + Asenkron Mesh Pişirme)
  - `EnableFlowFieldAndSpatialBoids` (Flow-Field + Uzamsal Sürü Boids)
  - `EnableViewConeChunkStreaming` (Görüş Konisi Chunk Akışı)
- **Canlı Bütçe Çubuğu:** Anlık tahmini doku VRAM (`< 16.0 MB` hedef çizgisi) ve oyun RAM (`< 2.500 MB` hedef çizgisi).

### 6.2. Sekme 2 — Ses (Audio)
- **Ses Seviyeleri (0%–100%):** Ana Ses (`MasterVolume`), Savaş & Aksiyon SFX (`CombatSfxVolume`), İnşaat & Etkileşim SFX (`InteractionSfxVolume`), Ortam & Doğa (`AmbientVolume` — rüzgar, yağmur, gök gürültüsü, ateş), Müzik (`MusicVolume`), Arayüz/UI SFX (`UiVolume`), Sesli Sohbet Çıkış (`VoiceReceiveVolume`).
- **Donanım Seçimi:** Çıkış Aygıtı (Output Device) ve Mikrofon (Input Device) açılır listeleri + canlı mikrofon giriş test çubuğu.
- **Sesli Sohbet:** Mod (`Kapalı / Bas-Konuş / Ses Aktivasyonu`), Bas-Konuş tuşu, gürültü kapısı eşiği, 3B Yakınlık Sesli Sohbeti (Proximity Voice) aç/kapa.
- **Odak Dışı Davranış:** Pencere arka plandayken sesi kıs veya tamamen sustur.

### 6.3. Sekme 3 — Kontroller (Controls & True Rebinding)
- **Fare & Kamera:** Fare Hassasiyeti (`0.15x–3.00x`), Nişan/Kılıç Hassasiyet Çarpanı, Y Ekseni Ters Çevir, Kamera FOV (`60°–105°`), Silah Görüş Mesafesi (`-0.06..+0.20 m`).
- **Gerçek Tuş Yeniden Atama (True Rebinding):**
  - Yeniden atanan bir aksiyon, **eski varsayılan tuşla asla gizlice tetiklenmez** (hardcoded `|| Input.GetKeyDown(...)` kalıbı tamamen kaldırılır; bkz. [DOK2](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md#34-kırık-tuş-yeniden-atama-ve-tuş-çakışmaları)).
  - Çakışma algılandığında net modal uyarı: `"Bu tuş '<Diğer Aksiyon>' için atanmış. Değiştir / İptal Et"`.
  - Kategoriler: *Hareket*, *240 Hz Savaş*, *İnşaat & Planlayıcı*, *Envanter & Arayüz*, *Kamera & Sosyal*, *Sesli Sohbet*.
  - `[F7]` (Dünya Sıfırlama), `[F9]` (Uzuv Testi), `[F10..F12]` gibi geliştirici/debug tuşları Survival modunda **tamamen kapalıdır**; yalnızca Yaratıcı modda veya açık onaylı "Geliştirici Araçları" anahtarıyla etkinleşir.

### 6.4. Sekme 4 — Oynanış ve Arayüz (Gameplay & HUD)
- **Dil:** `Türkçe (TR)` / `English (EN)` (tüm metinler anahtar tabanlı yerelleştirme tablosundan gelir; ham enum adları kullanıcıya asla gösterilmez).
- **HUD & Bildirimler:** HUD Ölçeği (`%75–%150`), Güvenli Bölge (Safe Area) kenar boşluğu, Nişangah stili ve opaklığı, Etkileşim/Geri Bildirim Toast akışı (sessiz `LastFeedbackText` sorununun çözümü), Hasar sayıları, İlk Oyuncu Rehber İpuçları Aç/Kapa.
- **Erişilebilirlik:** Renk Körlüğü Paleti (`Kapalı / Deuteranopi / Protanopi / Tritanopi`), Kamera Sarsıntısı (`0%–100%`), Alt Yazı / İşitsel Olay Göstergeleri (gök gürültüsü, mağara pususu, kuşatma borusu).
- **Telemetri & Gizlilik:** Yerel SQLite WAL log seviyesi (`Error / Warning / Info / Diagnostic`), anonim çökme raporu tercihi.

### 6.5. Sekme 5 — Ağ (Network)
- Tercih Edilen Sunucu Bölgesi (`Otomatik / EU / TR-ME / NA / AS`).
- İstemci Bant Genişliği Profili (`Düşük 64 KB/s · Standart 128 KB/s · Yüksek 256 KB/s`).
- Varsayılan Listen-Server Portları (`NetcodePort=7777`, `VoxelStreamPort=7778`), UPnP / Relay Otomatik Kullanım Anahtarı.
- Oyun İçi Ağ Tanı Katmanı (`Kapalı / Kompakt Ping / Tam İstatistik: Ping, Jitter, Paket Kaybı, KB/s, AOI Varlık Sayısı`).

---

## 7. Yardımcı Ekranlar (Helper Screens)

### 7.1. Oyun İçi ESC Duraklatma / Sistem Menüsü
- **Canlı Dünya Kuralı (Anayasa):** Çok oyunculu oturumlarda ESC menüsü açıldığında zaman **asla** durmaz (`Time.timeScale == 1.0f`). Tek oyunculu modda varsayılan yine canlı dünyadır; ancak opsiyonel `"Tek Oyunculuda ESC Zamanı Durdursun"` tercihi sunulur (MP'de zorunlu kilitli).
- **Düğmeler:**
  1. **Oyuna Devam Et** (yalnızca üstte başka bir modal yoksa imleci kilitler).
  2. **Dünyayı Kaydet** (SP/Host; atomik `.sregion` + `rigid_timber_v4` + oyuncu kaydı + görsel onay toast'ı).
  3. **Oturum / Oyuncular & Davet Kodu** *(Yalnızca Listen-Server & Multiplayer)*.
  4. **Ayarlar** (Ana menüdeki aynı 5 sekmeli `UserSettingsConfig` ekranını paylaşır — sıfır kod tekrarı!).
  5. **Ana Menüye Dön** (SP/Host'ta "Kaydet ve Çık" / "Kaydetmeden Çık" / "İptal"; MP'de uyuyan beden uyarısıyla güvenli çıkış).
  6. **Masaüstüne Çık** (güvenli kayıt + kapatma onayı).

### 7.2. Yükleme Ekranı (Loading Screen)
- Dünya açılırken, yeni seed üretilirken veya sunucuya bağlanılırken dondurulmuş boş sahne yerine **aşamalı yükleme ekranı** gösterilir:
  - Gerçek adım ilerleme çubuğu (`0%..100%`) ve aşama metni:
    1. *Dünya Kuralları ve Kayıt Yükleniyor*
    2. *Ağ El Sıkışması ve Mod Doğrulaması (MP)*
    3. *Yüzen Ada Chunk ve Hidroloji Hazırlanıyor*
    4. *Rijit Yapılar ve Bölgesel Atmosfer Senkronize Ediliyor*
    5. *Dünya Hazır*
  - Alt şeritte bağlama duyarlı 1 satırlık Stratocraft hayatta kalma/inşaat/dövüş ipucu.
  - Ağ bağlantısı aşamasında **İptal Et** düğmesi (`Esc`) her zaman yanıt verir.

### 7.3. Yeniden Bağlanma ve Hata Diyaloğu (Reconnect / Error Dialog)
- Tüm ağ/kayıt hataları standart hata kodlarıyla anlaşılır Türkçe mesajlara eşlenir:
  - `NET-ERR-01` Bağlantı Zaman Aşımı · `NET-ERR-02` Sunucu Dolu (Sıra Seçeneği) · `NET-ERR-03` Hatalı Parola · `NET-ERR-04` Sürüm Uyuşmazlığı · `NET-ERR-05` Mod Hash Uyuşmazlığı · `NET-ERR-06` Sunucudan Atıldınız / Yasaklandınız · `NET-ERR-07` Bağlantı Koptu (Host Kapandı / Paket Kaybı) · `SAVE-ERR-01` Bozuk/Uyumsuz Kayıt Şeması (Yedekten Kurtar).
- Kopma anında üstel geri çekilmeli (`2s -> 4s -> 8s`, maks 3 deneme) **Otomatik Yeniden Bağlan**, **Şimdi Dene**, **Sunucu Tarayıcısına Dön** ve **Tanı Raporu Kopyala** seçenekleri sunulur.

### 7.4. Sürüm ve Hakkında (Version / About)
- Semantik sürüm, derleme tarihi, commit özeti, Anayasa sürümü, açık kaynak kütüphane lisansları ve canlı donanım/bütçe özeti.

---

## 8. Anayasa Büyük Ölçekli Online Hedefleri (Constitution Scale Goals)

Stratocraft Evrensel Oyun Tasarım ve Mantık Anayasası'nın (bkz. [DOK2](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md#5-assets_stratocraftnetworking-ve-online-altyapı-gerçeklik-denetimi)) gerektirdiği büyük ölçekli çevrimiçi hedefler, aşamalı ancak başından itibaren **aynı otoriter protokol ve `INetworkTransport` arayüzü** üzerine kurgulanır:

### 8.1. Üç Katmanlı Sunucu Mimarisi ve Ölçek Basamakları
| Katman | Hedef Oyuncu | Ağ Topolojisi | Tick / Senkron Hedefi | Açıklama |
| :--- | :---: | :--- | :--- | :--- |
| **Katman 1 — Tek Oyunculu** | `1` | Yerel Otoriter Loopback (`0 ms`) | `60 Hz` sim / `240 Hz` melee | Aynı otoriter simülasyon, soketsiz bellek-içi döngü |
| **Katman 2 — Arkadaşlarla Listen-Server** | `2 – 16` | Host + UDP Yetkili Sunucu | `60 Hz` / `20 Hz` / `5 Hz` AOI | Tek tıkla ev sahipliği, LAN + Davet Kodu + IP:Port |
| **Katman 3A — Dedicated / Klan Savaşı Shard** | `64 – 200` | Başlıksız (Headless) UDP Sunucu | `60 Hz` otoriter + `LZ4` VoxelStream | Tam klan savaşları, 12 afet, kuşatma makineleri |
| **Katman 3B — MMO Çoklu-Parçalı (v1.0+)** | `1.000+` | `512×512 m` `ZoneTile` Sharding | 4-renk dama tahtası lock-free + `2-Voxel` Ghost Halo | Anayasa Bölüm 17 #11 aşamalı geçiş omurgası |

### 8.2. Altı Kritik Ölçek Senaryosu ve Anayasa Garantileri
1. **Binlerce Oyuncunun 12 Küresel Afet Altında Hayatta Kalması (Anayasa Bölüm 12.1–12.5):**
   - Dinamik `SGP` ölçekleme (`20+ Oyuncu: 2.0x`, yapılandırılabilir `0.5x–5.0x`).
   - `30.000–100.000 HP` Titanlar (`10.000 m` spline ufuk hareketi), `100–500` mob dalgaları ve her 3. gece Kanlı Ay (`128×128 m` `2 Hz` Flow-Field + `Headless Siege Sieve`).
   - `9×9` Atmosfer AOI delta paketi `1 Hz` frekansta oyuncu başına `< 512 B/sn` bant genişliği sınırında kalır.
2. **Yüzlerce Oyunculu Klan Savaşları ve Kalıcı Dünya (Anayasa Bölüm 7.4–7.5, 8.1–8.5, 15.1–15.3):**
   - 3D çit `2.5D` scanline flood-fill alan hesaplaması `< 0.15 ms`, `64 B/ChunkColumn` 256-bit alan bitmaskesi sorgusu `~3–5 ns`.
   - 3-yollu `IsSiegeable` denetimi + Çevrimdışı Kalkan + kalıcı `STATE_OFFLINE_SLEEPING` uyuyan bedenler (`[E]` yağma / `[H]` taşıma).
   - `2×2` Savaş Totemi (`5 dk` hazırlık -> `60 dk` kuşatma), `1–3` mürettebatlı kuşatma makineleri ve Ed25519 mühürlü Kan İmzalı Escrow Kontratları.
3. **Sınırsız Evcil Hayvan / Ordu Mimarisi (Anayasa Bölüm 14):**
   - Evcilleştirme ve parti üst limiti yoktur.
   - Uzak varlıklar `64 B` `OffScreenEntityRecord` (DES) olarak izlenir; yakında (`< 40 m`) hibrit `SMR`, uzakta (`> 40 m`) `GPU Instancing / FP16 VAT` ve `14 B` `SwarmAnchorNetPacket` ile senkronize edilir. Islık komutları, kuluçka ve diriltme sunucu otoritelidir.
4. **75 Fiziksel Ritüel Bataryası ve Anti-Dupe Kilidi (Anayasa Bölüm 10.2–10.4):**
   - `Vertical Pole Lock` 3B çok-bloklu yapılar `< 500 ns` `FNV-1a` tanıma ile algılanır.
   - Çok oyunculu eşya/enerji kopyalama istismarlarına karşı iki aşamalı `Interlocked.CompareExchange` (CAS) voksel kilidi ve `32 B` `BatteryChargeData` sunucu otoritesi zorunludur.
5. **Yoğun VFX Birleştirme (Anayasa Bölüm 1):**
   - Sıfır-tahsisli Object Pooling + `VFX Spatial Merger` (`50 ms` zaman penceresi & `4×4×4 m` Morton uzamsal kovaları, $L_3$ küpkök yarıçap birleştirme) ile yüzlerce patlama/büyü aynı anda istemci kare süresini çökertmez.
6. **Yıkılabilir Vokseller ve Rijit Yapılar (Anayasa Bölüm 1 & 17):**
   - `HybridSurfaceNetsAndShapeMesher`, İki Aşamalı Yapısal Çökme (Dial's Bucket Geodesic Dijkstra + Single-Pass Tributary Load DAG), `256 m` Chunk-Snapped Floating Origin (`18.000 m` hassasiyet) ve tekil `Stage1RigidTimberBridge` yapısal hakemliği.
   - Çökme ve voksel yıkımı yüzlerce ham transform akışı yerine **deterministik olay/kırılan düğüm ID'si + LZ4/RLE chunk deltası** ile iletilir.

### 8.3. Değişmez Performans ve Kalite Bütçeleri
- Kaplama VRAM: **`< 16.0 MB`**
- Oyun RAM: **`< 2.500 MB`**
- Kararlı Durum (Steady-State) GC Tahsisi: **`0 B/kare`** (UI + Ağ + Simülasyon döngüsünde)
- Derleme: **`0 Error / 0 Warning`**
- Konsantrik AOI Bant Bütçesi: `<= 25 m` (`60 Hz`), `<= 64 m` (`20 Hz`), `<= 160 m` (`5 Hz`), `> 160 m` (`0 Hz`) + `1 Hz` Atmosfer AOI (`<= 456 B/pkt`).

---

## 9. Ölçülebilir Kabul Kriterleri (`UI-NET-AK-01` .. `UI-NET-AK-28`)

| ID | Kategori | Ölçülebilir Kabul Kriteri | Doğrulama Yöntemi |
| :---: | :--- | :--- | :--- |
| **UI-NET-AK-01** | Ana Menü | Oyun açıldığında doğrudan FPS'e atlamaz; canlı 3B atmosferik arka planlı Ana Giriş Menüsü (`Devam Et`, `Tek Oyunculu`, `Arkadaşlarla Oyna`, `Çok Oyunculu`, `Ayarlar`, `Profil`, `Çıkış`) görünür ve imleç serbesttir. | PlayMode + PNG |
| **UI-NET-AK-02** | Duyarlılık | Ana Menü, Dünya Oluşturma, Tarayıcı ve Ayarlar ekranları `1280×720`, `1920×1080`, `2560×1440` ve `2560×1080 (21:9)` çözünürlüklerinde taşma, kesilme veya üst üste binme olmadan çizilir. | 4-Çözünürlük PNG |
| **UI-NET-AK-03** | Klavye & Odak | Tüm menülerde fare yanında `↑/↓/Tab/Enter/Esc` ile tam gezinme çalışır; hiçbir modal altında oyuncu `WASD` ile hareket etmez ve sol tık imleci yanlışlıkla kilitlemez. | PlayMode Test |
| **UI-NET-AK-04** | Dünya Yöneticisi | Her dünya ayrı `saves/<world_id>/` klasöründe `world_meta.json` + `world_rules.json` ile saklanır; listede ad, tarih, mod, seed, süre ve boyut (MB) doğru gösterilir. | StandaloneCoreTests |
| **UI-NET-AK-05** | Slot İşlemleri | Dünya yedekleme (Backup), yeniden adlandırma (Rename) ve çift onaylı silme (Delete) veri kaybı/yetim dosya bırakmadan atomik çalışır. | StandaloneCoreTests |
| **UI-NET-AK-06** | ARK 6 Sekme | Yeni Dünya Oluşturma ekranı 6 sekmenin tamamını (`Dünya`, `Hayatta Kalma`, `İnşaat`, `Afetler`, `Savaş`, `Klan/PvP/Ölüm`) kaydırıcı + doğrudan sayısal giriş + araç ipucu (tooltip) ile sunar. | PlayMode + PNG |
| **UI-NET-AK-07** | 5 Önayar & Özel | `Gerçekçi / Standart / Rahat / Hardcore / Yaratıcı` önayarları tüm parametreleri tek tıkla günceller; tek bir kaydırıcı değişince profil otomatik `Özel` olur; JSON içe/dışa aktarma kayıpsız round-trip yapar. | StandaloneCoreTests |
| **UI-NET-AK-08** | Kural Uygulaması | Seçilen `WorldSeed`, `DeathLootMode (1/2/3)`, `CollapseMode`, `CarryWeightMultiplier`, `CuringRateMultiplier` ve `CreatureAggressionMultiplier` (`0.00x` dahil!) oyun içi simülasyona eksiksiz bağlanır. | Standalone + PlayMode |
| **UI-NET-AK-09** | Barışçıl Düzeltmesi | `CreatureAggressionMultiplier = 0.00x` veya `Kolay (0.70x)` seçildiğinde canlı agresifliği `1.0x`'e geri ezilmez; barışçıl modda canlılar oyuncuya saldırmaz. | StandaloneCoreTests |
| **UI-NET-AK-10** | Listen-Server Host | Mevcut tek oyunculu dünya veya yeni dünya tek tıkla Listen-Server olarak başlatılır; oda adı, şifre, maks oyuncu, port ve benzersiz davet kodu üretilir. | Standalone + PlayMode |
| **UI-NET-AK-11** | LAN & Davet & IP | İkinci istemci aynı makinede veya LAN'da (a) LAN keşif listesinden, (b) davet kodundan veya (c) `IP:Port` girerek gerçek UDP el sıkışmasıyla odaya katılır. | Netcode Integration |
| **UI-NET-AK-12** | Host Yetkileri | Host panelinde bağlı oyuncular, ping ve `Kick / Ban / Role` eylemleri çalışır; uzak istemci `TimeScale` (`1x–600x`) değiştirmeye çalıştığında sunucu bunu reddeder ve UI salt-okunur kalır. | StandaloneCoreTests |
| **UI-NET-AK-13** | Sunucu Tarayıcısı | Tarayıcı `Resmi / Topluluk / Modlu / Favoriler / Geçmiş / LAN` sekmelerini, arama/filtreleme, sıralama, canlı UDP ping ölçümü, kural özet çekmecesini ve `IP:Port` doğrudan bağlantıyı destekler. | PlayMode + Netcode |
| **UI-NET-AK-14** | Dedicated Sunucu | `-dedicatedServer -batchmode -nographics` ile başlıksız sunucu `ServerConfig.json` + `.env` okuyarak açılır, 2+ istemci bağlanır ve görsel/UI bağımlılığı olmadan `60 Hz` tick çalıştırır. | Headless Integration |
| **UI-NET-AK-15** | Zero-Trust Mod | İstemci ile sunucu arasında mod manifest/SHA-256 uyuşmazlığı varsa el sıkışma güvenli biçimde durdurulur ve `NET-ERR-05` diyaloğu eksik/uyumsuz modları listeler. | StandaloneCoreTests |
| **UI-NET-AK-16** | Ayar Kalıcılığı | `UserSettingsConfig` JSON'a kaydedilir; daha önce kaybolan 6 optimizasyon bayrağı (`SubChunkPartialMeshing`..`ViewConeChunkStreaming`) dahil tüm ayarlar yeniden başlatmada `%100` korunur. | StandaloneCoreTests |
| **UI-NET-AK-17** | Gerçek Rebinding | Yeniden atanan her kontrol tuşu yalnızca yeni tuşla tetiklenir; eski varsayılan tuş asla tetiklenmez; çakışma tespit edilip kullanıcıya bildirilir ve `[F5]` çakışması giderilir. | Standalone + PlayMode |
| **UI-NET-AK-18** | Ses & Aygıtlar | Grafik, Ses (çıkış/mikrofon aygıtı + 6 kanal ses düzeyi), Kontroller, Oynanış/HUD ve Ağ sekmelerinin tamamı çalışır; tüm oyun içi ses kaynakları ilgili kanal seviyesine uyar. | PlayMode Audit |
| **UI-NET-AK-19** | Debug Tuş Koruması | `[F7]` dünya sıfırlama ve `[F9..F12]` test tuşları Survival modunda kesinlikle tetiklenmez; yalnızca Creative veya açık Geliştirici Modu + onay ile çalışır. | PlayMode Test |
| **UI-NET-AK-20** | ESC & Yardımcılar | ESC menüsü (MP'de zaman durmadan), aşamalı Yükleme Ekranı (iptal destekli), Yeniden Bağlanma/Hata diyaloğu (`NET-ERR-01..07`) ve Hakkında penceresi eksiksiz çalışır. | PlayMode + PNG |
| **UI-NET-AK-21** | Geri Bildirim & HUD | `LastFeedbackText` bildirimleri görünür toast akışında gösterilir; `Screen.height * 0.56f` banner yığılması ve kılıç/vital çakışması ortadan kalkar. | PlayMode + PNG |
| **UI-NET-AK-22** | Transport Soyutlaması | Tüm ağ haberleşmesi `INetworkTransport` arayüzü arkasından geçer; tek oyunculu loopback, UDP soket ve gelecekteki Relay/UTP/ZoneTile adaptörleri oyun mantığını değiştirmeden takılabilir. | StandaloneCoreTests |
| **UI-NET-AK-23** | Güvenilir UDP Protokolü | İkili UDP protokolü; magic/versiyon, sıra no, ack bitmaskesi, reliable-ordered/unreliable kanallar, parçalama (fragmentation), kalp atışı (heartbeat), zaman aşımı ve şifre doğrulamasını paket kaybı altında (`%10 loss`) hatasız yürütür. | StandaloneCoreTests |
| **UI-NET-AK-24** | AOI & Bant Bütçesi | 200 eşzamanlı simüle oyuncuda `60/20/5/0 Hz` AOI + `1 Hz` Atmosfer AOI (`<= 456 B/pkt`) + `14 B` `SwarmAnchorNetPacket` ile istemci başı bant genişliği hedef profilin (`<= 128 KB/s`) altında kalır. | Stress Bench Test |
| **UI-NET-AK-25** | Büyük Ölçek Stres | 200–1.000 simüle oyuncu + 500 evcil hayvan/sürü + 75 ritüel bataryası CAS kilidi + eşzamanlı yapısal çökme olayı stres testinde sunucu tick ortalaması `<= 16.6 ms` (`60 Hz`) ve sıfır veri yarışı (race/dupe) doğrulanır. | Stress Bench Test |
| **UI-NET-AK-26** | Voxel & Çökme Senk. | Yıkılabilir voksel değişiklikleri `LZ4/RLE` chunk deltası ile, rijit yapı çökmeleri ise kırılan parça/olay paketi ile tüm ilgili istemcilere deterministik olarak senkronize edilir. | Netcode Integration |
| **UI-NET-AK-27** | Kalıcı Uyuyan Beden | Çok oyunculuda çıkış yapan oyuncunun karakteri `world_rules.json` kuralına göre `STATE_OFFLINE_SLEEPING` olarak kalır ve yeniden bağlandığında kendi envanteri/konumuyla devam eder. | Standalone + Netcode |
| **UI-NET-AK-28** | Bütçe & Sıfır GC | Yeni UI + Networking katmanı kararlı durumda `0 B/kare` GC Alloc üretir; kaplama VRAM `< 16.0 MB`, RAM `< 2.500 MB`, derleme `0 Error / 0 Warning` ve 4 donmuş sıvı dosyası `0 diff` kuralını korur. | Quality Gate + Prof |
