# Stratocraft Calisma Alani Kurallari (Antigravity Workspace Rules)

1. **Faz ve Oturum Oncesi Devir Kontrolu (ZORUNLU):**
   - Her faz veya oturum basinda once kok dizindeki `DURUM_VE_DEVIR.md` dosyasini oku ve `git log -5 --oneline --date=iso` ile karsilastir.
   - Rapor son commit'ler ile eslesiyorsa **YENI (GUNCEL)**, eski bir fazda kalmissa **ESKI (BAYAT)** oldugunu tespit et ve kodlamaya baslamadan once kullaniciya sorup onay al.
2. **Iki Bilgisayarli (Sabah Is PC <-> Aksam Ev PC) Tasinabilirlik:**
   - Hicbir kod, test veya `.ps1` betigi icinde `D:\oyun` veya kullanici adina bagli sabit (hardcoded) mutlak yol kullanma; daima `$PSScriptRoot` / goreceli yollar kullan.
   - Tum `.ps1` PowerShell betiklerini saf ASCII karakterlerle yaz (Windows PowerShell 5.1 UTF-8 BOM'suz okuma uyumlulugu icin).
3. **Sifir Elle Modelleme ve Performans Butceleri:**
   - Hicbir 3B model/doku/animasyon kullanicidan elle istenmez; tamami `Tools/AutonomousAssetFactory/` uzerinden uretilir ve `asset_validator.py` + 4 acili PNG ile dogrulanir.
   - Kaplama VRAM butcesi `< 16.0 MB`, Oyun RAM butcesi `< 2.500 MB`, GC Alloc `0 B/kare`, Derleme `0 Error / 0 Warning`.
4. **Kalite Kapisi:**
   - Faz bitiminde `powershell -ExecutionPolicy Bypass -File scripts/quality-gate.ps1 -Phase <N>` calistirilmadan ve `docs/test-raporlari/faz<N>-raporu.md` + `DURUM_VE_DEVIR.md` guncellenmeden sonraki faza gecilmez.
5. **Seffaf Adim Adim Ilerleme Bildirimi (ZORUNLU):**
   - Herhangi bir arastirma, hata ayiklama (debug) veya ozellik gelistirme sirasinda, her adimda hangi dosyaya/fonksiyona neden baktigini ve o anda ne yaptigini kullaniciya kisaca raporla ("Sunun nasil calistigini anlamak icin suraya bakiyorum / Simdi su adimi yapiyorum" seklinde).
6. **Buyuk Ozellik Gelistirme Oncesi 4'lu Dokumantasyon Standardi:**
   - Kullanici buyuk bir ozellik gelistirmeden once dokuman hazirlanmasini istediginde (kullanici acikca farkli bir format veya tek bir dokuman istemedigi surece) su 4 dokumani/bolumu eksiksiz hazirla:
     1. **Hedef ve Gereksinim Dokumani (Biz Ne Yapmak Istiyoruz?):** Gelistirilecek ozelligin amaci, beklenen davranislari, kullanici deneyimi ve tasarim/is kurallari.
     2. **Mevcut Kod Debug ve Akis Raporu (Su Anki Sistem Nasil Calisiyor?):** Mevcut kodun adim adim nasil calistigi, hangi fonksiyonun hangi sirayla cagrildigi, hangi degiskene ne atandigi, veri akisi ve mevcut sorunlarin/kisitlarin tam teknik analizi.
     3. **Endustri, Benzer Projeler ve Literatur Arastirmasi (Baskalari Nasil Yapmis?):** Diger projelerde, acik kaynak sistemlerde ve sektorde bu problemin hangi algoritmalar, mimariler, matematiksel modeller ve teknolojilerle cozuldugunun karsilastirmali analizi.
     4. **Adim Adim Gelistirme Plani (Nasil Gelistirecegiz?):** 1., 2. ve 3. dokumanlara referans vererek; kullanilacak teknolojileri, degisecek dosyalari ve adim adim uygulama asamalari anlatan teknik gelistirme dokumani.
   - **Dikkat:** Kullanici ozel olarak farkli bir dokuman turu veya sadece belirli bir raporu isterse bu 4'lu kalibi zorlama; kullanicinin o anki istegine gore esnek davran.
7. **Genel `[F2]` Test Menusu Guncelleme Zorunlulugu:**
   - Oyuna yeni bir mekanik, istasyon, malzeme zinciri, yapi ekolu, silah/zirh, yaratik/boss, batarya, tuzak, afet veya sistem eklendiginde, kullanicinin bunu aninda canli sahnede test edebilmesi icin `[F2]` Genel Test Menusune (`Assets/_Stratocraft/Character/F2GeneralTestMenuCatalog.cs` + `Stage1InteractivePlayController.ExecuteGeneralTestScenario`) ilgili kategori altinda calisan bir hizli test senaryosu eklenmesi ZORUNLUDUR.
8. **Bagimsiz Denetmen Alt-Ajan ve Kanit Kapisi (ZORUNLU):**
   - Bir hata duzeltmesi veya ozellik icin "bitti" demeden once `stratocraft-adversarial-qa` skill'ini uygula: kodu yazan ajan kendi isini onaylayamaz; taze baglamli ayri bir denetmen alt-ajan gercek oyuncu akisiyla (`[E]/[RMB]/[K]`, `git diff`, ekran goruntusu) kontrol eder ve **"Dogrulayamadigim Noktalar"** bolumunu acikca yazar.
   - Commit/teslim oncesi `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/DevGuards/verify-delivery.ps1` (`EXIT=0`) zorunludur.
9. **Eski Cop Kodu Temizleme ve `DECISIONS.md` Uyumu:**
   - Herhangi bir mekanigi degistirmeden once `DECISIONS.md` oku ve `Tools/DevGuards/scan-legacy-conflicts.ps1 -Query "<sembol>"` ile eski cakisan kod yollarini bul; eski yolu silmeden veya yonlendirmeden yeni kodu altina ekleme.
10. **Acik Kullanici Talimatina Birebir Uyum:**
    - Kullanici internet arastirmasi, `/browser`, test veya ozel bir arac istediginde o adimi atlamadan uygula; yapilamayan bir adim varsa gizlemeden acikca raporla.
11. **Her Mekanik Oncesi Cift-Ajanli 5N1K Gercekcilik, UX ve Kenar-Durum Tasarim Kapisi (ZORUNLU):**
    - Gercek hayatta karsiligi olan veya yeni eklenen/degistirilen HER oyun mekanigi icin kodlamaya baslamadan once `.agents/skills/stratocraft-mechanic-5n1k-design/SKILL.md` akisi zorunlu olarak calistirilir.
    - **Ajan 1 (5N1K Gercekcilik & UX Tasarimcisi):** Mekanik icin 5N1K matrisini, **"Neler Yapilabilir?"** ve **"Neler Yapilamaz?"** olmak uzere iki zorunlu karar tablosunu, yasam dongusu durum makinesini, diger sistemlerle etkilesimleri (agirlik, yuk/cokme, balyoz/TNT yikimi, siva/boya, hava/yagmur, klan/PvP, `[F4]` Yaratici Mod) ve kesin algoritma/esik spesifikasyonunu yazar.
    - **Ajan 2 (Acimasiz Senaryo & Zincirleme Etki Denetcisi):** Taze baglamla Ajan 1'in dokumanini *"Su yapilsa ne olur? Peki ondan sonra bunu yapsam ne olur?"* sorulariyla sorgular (geri alma/iptal penceresi, softlock/sonsuz kalicilik, ust yuk/siva kilidi, balyoz/TNT yikim zinciri, istismar/exploit, UX geri bildirimi). Cevapsiz tek soru bile kalirsa `VERDICT: INCOMPLETE` verir ve Ajan 1 eksik dallari doldurana kadar dongu devam eder.
    - Ajan 2'den **`VERDICT: COMPLETE_SPEC`** onayi alinmadan ve algoritma dokumani `docs/mekanik-tasarim-5n1k/` altina kaydedilmeden mekanik kodlamasina gecilemez.
12. **Gercek Oyuncu ve Profesyonel Bug-Finder Playtest Zorunlulugu (ZORUNLU):**
    - Kullanici "playtest yap", "test et", "son bir test yap" dediginde veya buyuk bir ozellik/duzeltme teslim oncesinde ajan, **gercek bir oyuncu gibi** (ana menu, tus/fare girdileri, etkilesim rozetleri, esya alma/birakma, insa/yikim, ayar degisiklikleri) canli Unity 6 PlayMode'da uctan uca test etmek zorundadir.
    - Eksik bir testi "sunu dogrulayamadim" diyerek gecistirmek KESINLIKLE YASAKTIR; teknik aksaklik veya timeout yasaniyorsa kok nedeni cozulup test tekrar calistirilir ve ekran goruntusu (`read_file`) ile gozle dogrulanir.
    - Playtest bitince ajan kendini **profesyonel bir bug-bulucu / QA playtester** olarak sorgular (*"Her seyi gercekten test ettim mi? Hangi kenar durum, hangi ekran tasmasi, hangi tofu karakter `□`, hangi tus cakismasi, hangi negatif/yikim senaryosu kaldi?"*). Tespit edilen her eksik/hata icin **Duzelt -> Derle -> Tekrar Test Et** dongusu sifir hata ve sifir acik kalana kadar surdurulur.
