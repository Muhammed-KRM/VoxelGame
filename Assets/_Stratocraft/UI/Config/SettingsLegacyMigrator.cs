#nullable enable
using System;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
#endif

namespace Stratocraft.UI.Config
{
    /// <summary>
    /// Eski Stage1GameSettings PlayerPrefs anahtarlarindan UserSettingsConfig JSON deposuna
    /// tek seferlik guvenli goc yapar. Runtime PlayerPrefs cagrilari yalnizca bu sinifta izole edilir.
    /// </summary>
    public static class SettingsLegacyMigrator
    {
        public static bool TryMigrateFromUnityPlayerPrefs(UserSettingsConfig? settings)
        {
            if (settings == null || settings.LegacyPrefsMigrated)
            {
                return false;
            }

#if UNITY_5_3_OR_NEWER
            return settings.MigrateFromLegacyPrefs(
                PlayerPrefs.HasKey,
                PlayerPrefs.GetFloat,
                PlayerPrefs.GetInt);
#else
            settings.LegacyPrefsMigrated = true;
            settings.ClampAndValidate();
            return false;
#endif
        }
    }
}
