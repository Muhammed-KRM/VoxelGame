#nullable enable
using System;
using System.Collections.Generic;

namespace Stratocraft.UI.Config
{
    public enum StratocraftErrorCode : byte
    {
        None = 0,
        NetErr01Timeout = 1,
        NetErr02ServerFull = 2,
        NetErr03InvalidPassword = 3,
        NetErr04VersionMismatch = 4,
        NetErr05ModHashMismatch = 5,
        NetErr06KickedOrBanned = 6,
        NetErr07ConnectionLost = 7,
        SaveErr01CorruptedSchema = 8
    }

    /// <summary>
    /// Sifir-tahsisli TR / EN yerellestirme tablosu, NET-ERR-01..07 / SAVE-ERR-01 mesajlari ve Turkce hayatta kalma ipuclari.
    /// </summary>
    public static class LocalizationTableTrEn
    {
        private static readonly Dictionary<string, string> Tr = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["menu.title"] = "STRATOCRAFT",
            ["menu.subtitle"] = "YÜZEN ADALAR · İNŞAAT · KLAN SAVAŞLARI",
            ["menu.continue"] = "Devam Et",
            ["menu.singleplayer"] = "Tek Oyunculu",
            ["menu.friends"] = "Arkadaşlarla Oyna",
            ["menu.multiplayer"] = "Çok Oyunculu",
            ["menu.settings"] = "Ayarlar",
            ["menu.profile"] = "Profil ve Karakter",
            ["menu.about"] = "Hakkında",
            ["menu.quit"] = "Çıkış",
            ["menu.back"] = "Geri",
            ["menu.cancel"] = "İptal",
            ["menu.confirm"] = "Onayla",
            ["menu.save"] = "Kaydet",
            ["menu.reset"] = "Varsayılana Sıfırla",

            ["sp.title"] = "Tek Oyunculu — Dünya Yöneticisi",
            ["sp.new_world"] = "Yeni Dünya Oluştur",
            ["sp.play"] = "Dünyayı Başlat",
            ["sp.host"] = "Arkadaşlara Aç (Host)",
            ["sp.edit_rules"] = "Kuralları Düzenle",
            ["sp.backup"] = "Yedekle",
            ["sp.rename"] = "Yeniden Adlandır",
            ["sp.delete"] = "Sil",

            ["ark.tab.world"] = "1. Dünya & Biyomlar",
            ["ark.tab.survival"] = "2. Hayatta Kalma",
            ["ark.tab.construction"] = "3. İnşaat & Fizik",
            ["ark.tab.disasters"] = "4. Felaketler & Hava",
            ["ark.tab.combat"] = "5. Savaş & Zorluk",
            ["ark.tab.clan"] = "6. Klan / PvP / Sunucu",

            ["preset.gercekci"] = "Gerçekçi",
            ["preset.standart"] = "Standart",
            ["preset.rahat"] = "Rahat",
            ["preset.hardcore"] = "Hardcore",
            ["preset.yaratici"] = "Yaratıcı",
            ["preset.ozel"] = "Özel",

            ["settings.tab.graphics"] = "Grafik & Performans",
            ["settings.tab.audio"] = "Ses",
            ["settings.tab.controls"] = "Kontroller",
            ["settings.tab.gameplay"] = "Oynanış & HUD",
            ["settings.tab.network"] = "Ağ",

            ["pause.title"] = "Oyun Menüsü",
            ["pause.live_world_note"] = "Canlı Dünya Aktif — Çok oyunculu oturumda zaman akmaya devam eder.",
            ["pause.resume"] = "Oyuna Devam Et",
            ["pause.save"] = "Dünyayı Kaydet",
            ["pause.copy_invite"] = "Davet Kodunu Kopyala",
            ["pause.main_menu"] = "Ana Menüye Dön",
            ["pause.quit"] = "Masaüstüne Çık",

            ["loading.phase.1"] = "Dünya Kuralları ve Kayıt Yükleniyor...",
            ["loading.phase.2"] = "Ağ El Sıkışması ve Mod Doğrulaması...",
            ["loading.phase.3"] = "Yüzen Ada Chunk ve Hidroloji Hazırlanıyor...",
            ["loading.phase.4"] = "Rijit Yapılar ve Bölgesel Atmosfer Senkronize Ediliyor...",
            ["loading.phase.5"] = "Dünya Hazır!"
        };

        private static readonly Dictionary<string, string> En = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["menu.title"] = "STRATOCRAFT",
            ["menu.subtitle"] = "FLOATING ISLANDS · CONSTRUCTION · CLAN WARS",
            ["menu.continue"] = "Continue",
            ["menu.singleplayer"] = "Singleplayer",
            ["menu.friends"] = "Play with Friends",
            ["menu.multiplayer"] = "Multiplayer",
            ["menu.settings"] = "Settings",
            ["menu.profile"] = "Profile & Character",
            ["menu.about"] = "About",
            ["menu.quit"] = "Quit",
            ["menu.back"] = "Back",
            ["menu.cancel"] = "Cancel",
            ["menu.confirm"] = "Confirm",
            ["menu.save"] = "Save",
            ["menu.reset"] = "Reset Defaults",

            ["sp.title"] = "Singleplayer — World Manager",
            ["sp.new_world"] = "Create New World",
            ["sp.play"] = "Play World",
            ["sp.host"] = "Open to Friends (Host)",
            ["sp.edit_rules"] = "Edit Rules",
            ["sp.backup"] = "Backup",
            ["sp.rename"] = "Rename",
            ["sp.delete"] = "Delete",

            ["ark.tab.world"] = "1. World & Biomes",
            ["ark.tab.survival"] = "2. Survival",
            ["ark.tab.construction"] = "3. Construction & Physics",
            ["ark.tab.disasters"] = "4. Disasters & Weather",
            ["ark.tab.combat"] = "5. Combat & Difficulty",
            ["ark.tab.clan"] = "6. Clan / PvP / Server",

            ["preset.gercekci"] = "Realistic",
            ["preset.standart"] = "Standard",
            ["preset.rahat"] = "Casual",
            ["preset.hardcore"] = "Hardcore",
            ["preset.yaratici"] = "Creative",
            ["preset.ozel"] = "Custom",

            ["settings.tab.graphics"] = "Graphics & Performance",
            ["settings.tab.audio"] = "Audio",
            ["settings.tab.controls"] = "Controls",
            ["settings.tab.gameplay"] = "Gameplay & HUD",
            ["settings.tab.network"] = "Network",

            ["pause.title"] = "Pause Menu",
            ["pause.live_world_note"] = "Live World Active — World simulation keeps running in multiplayer.",
            ["pause.resume"] = "Resume Game",
            ["pause.save"] = "Save World",
            ["pause.copy_invite"] = "Copy Invite Code",
            ["pause.main_menu"] = "Return to Main Menu",
            ["pause.quit"] = "Quit to Desktop",

            ["loading.phase.1"] = "Loading World Rules and Save Slot...",
            ["loading.phase.2"] = "Network Handshake and Mod Verification...",
            ["loading.phase.3"] = "Preparing Floating Island Chunks & Hydrology...",
            ["loading.phase.4"] = "Syncing Rigid Structures and Regional Atmosphere...",
            ["loading.phase.5"] = "World Ready!"
        };

        private static readonly string[] SurvivalTipsTr =
        {
            "İpucu: Islak kireç ve Portland harcını yağmurdan korumak için şantiyeye geçici branda sundurma kur.",
            "İpucu: İki aşamalı yapısal çökme devredeyken taşıyıcı kolonları sökmeden önce geçici dikme yerleştir.",
            "İpucu: 240 Hz yönlü kılıç dövüşünde rakibin hamle yönüne göre savuşturma (Parry) açarak karşı saldırı fırsatı yakala.",
            "İpucu: Soğuk yağış ve rüzgârda şantiye mangalı kurmak hem hipotermiyi önler hem harç kürlenmesini hızlandırır.",
            "İpucu: Tek oyunculu dünyanı 'Arkadaşlara Aç (Host)' düğmesiyle tek tıkla eşli oturuma dönüştürebilirsin.",
            "İpucu: Kanlı Ay geceleri yaklaşırken klan çitlerini ve savunma bataryalarını kontrol etmeyi unutma."
        };

        public static string Get(string key, string languageCode = "TR")
        {
            bool useEn = string.Equals(languageCode, "EN", StringComparison.OrdinalIgnoreCase);
            Dictionary<string, string> table = useEn ? En : Tr;
            if (table.TryGetValue(key, out string? value))
            {
                return value;
            }

            if (Tr.TryGetValue(key, out string? trFallback))
            {
                return trFallback;
            }

            return key;
        }

        public static string GetErrorCodeTag(StratocraftErrorCode code)
        {
            return code switch
            {
                StratocraftErrorCode.NetErr01Timeout => "NET-ERR-01",
                StratocraftErrorCode.NetErr02ServerFull => "NET-ERR-02",
                StratocraftErrorCode.NetErr03InvalidPassword => "NET-ERR-03",
                StratocraftErrorCode.NetErr04VersionMismatch => "NET-ERR-04",
                StratocraftErrorCode.NetErr05ModHashMismatch => "NET-ERR-05",
                StratocraftErrorCode.NetErr06KickedOrBanned => "NET-ERR-06",
                StratocraftErrorCode.NetErr07ConnectionLost => "NET-ERR-07",
                StratocraftErrorCode.SaveErr01CorruptedSchema => "SAVE-ERR-01",
                _ => "OK"
            };
        }

        public static string GetErrorTitle(StratocraftErrorCode code, string languageCode = "TR")
        {
            bool en = string.Equals(languageCode, "EN", StringComparison.OrdinalIgnoreCase);
            return code switch
            {
                StratocraftErrorCode.NetErr01Timeout => en ? "Connection Timed Out" : "Bağlantı Zaman Aşımı",
                StratocraftErrorCode.NetErr02ServerFull => en ? "Server Is Full" : "Sunucu Dolu",
                StratocraftErrorCode.NetErr03InvalidPassword => en ? "Invalid Server Password" : "Hatalı Sunucu Parolası",
                StratocraftErrorCode.NetErr04VersionMismatch => en ? "Version Mismatch" : "Sürüm Uyuşmazlığı",
                StratocraftErrorCode.NetErr05ModHashMismatch => en ? "Mod Hash Mismatch (Zero-Trust)" : "Mod Hash Uyuşmazlığı (Zero-Trust)",
                StratocraftErrorCode.NetErr06KickedOrBanned => en ? "Disconnected by Server Admin" : "Sunucudan Atıldınız veya Yasaklandınız",
                StratocraftErrorCode.NetErr07ConnectionLost => en ? "Connection Lost" : "Bağlantı Koptu",
                StratocraftErrorCode.SaveErr01CorruptedSchema => en ? "Corrupted or Incompatible Save" : "Bozuk veya Uyumsuz Kayıt Şeması",
                _ => string.Empty
            };
        }

        public static string GetErrorDescription(StratocraftErrorCode code, string languageCode = "TR")
        {
            bool en = string.Equals(languageCode, "EN", StringComparison.OrdinalIgnoreCase);
            return code switch
            {
                StratocraftErrorCode.NetErr01Timeout => en
                    ? "No response received from the host within 10 seconds. Check address, port 7777, or firewall."
                    : "Sunucudan 10 saniye içinde yanıt alınamadı. Adresi, 7777 portunu veya güvenlik duvarını kontrol edin.",
                StratocraftErrorCode.NetErr02ServerFull => en
                    ? "The server has reached its maximum player capacity. You can retry or join the queue."
                    : "Sunucu maksimum oyuncu kapasitesine ulaştı. Tekrar deneyebilir veya sıraya girebilirsiniz.",
                StratocraftErrorCode.NetErr03InvalidPassword => en
                    ? "The entered room password did not match the salted handshake hash."
                    : "Girilen oda parolası sunucu el sıkışma doğrulamasıyla eşleşmedi.",
                StratocraftErrorCode.NetErr04VersionMismatch => en
                    ? "Client and server protocol versions do not match."
                    : "İstemci ve sunucu protokol sürümleri birbiriyle uyuşmuyor.",
                StratocraftErrorCode.NetErr05ModHashMismatch => en
                    ? "Server requires verified mod SHA-256 packages that differ from your local mods."
                    : "Sunucu yerel modlarınızdan farklı SHA-256 doğrulamalı mod paketleri gerektiriyor.",
                StratocraftErrorCode.NetErr06KickedOrBanned => en
                    ? "Your session was closed by a Host/Moderator action."
                    : "Oturumunuz Host veya Moderatör tarafından sonlandırıldı.",
                StratocraftErrorCode.NetErr07ConnectionLost => en
                    ? "Host closed or packet loss exceeded limit. Your character enters offline sleeper rules after 30s."
                    : "Host kapandı veya bağlantı kesildi. 30 sn içinde dönülmezse karakteriniz uyuyan beden kuralına geçer.",
                StratocraftErrorCode.SaveErr01CorruptedSchema => en
                    ? "Save metadata or world rules JSON could not be verified. You may restore from saves/_backups/."
                    : "Kayıt üst verisi veya dünya kuralları JSON doğrulanamadı. saves/_backups/ klasöründen yedek kurtarabilirsiniz.",
                _ => string.Empty
            };
        }

        public static string GetPresetDisplayName(WorldPresetKind preset, string languageCode = "TR")
        {
            return preset switch
            {
                WorldPresetKind.Gercekci => Get("preset.gercekci", languageCode),
                WorldPresetKind.Standart => Get("preset.standart", languageCode),
                WorldPresetKind.Rahat => Get("preset.rahat", languageCode),
                WorldPresetKind.Hardcore => Get("preset.hardcore", languageCode),
                WorldPresetKind.Yaratici => Get("preset.yaratici", languageCode),
                _ => Get("preset.ozel", languageCode)
            };
        }

        public static string GetSurvivalTip(int index)
        {
            int safe = Math.Abs(index) % SurvivalTipsTr.Length;
            return SurvivalTipsTr[safe];
        }
    }
}
