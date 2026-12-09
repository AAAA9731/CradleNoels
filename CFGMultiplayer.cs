using CradleLoader.Settings;

namespace CradleNoels
{
    /// <summary>
    /// Multiplayer display settings, shown on CradleLoader's mod settings page (vanilla settings screen, "Mod settings").
    /// The labels are keys from the mod's localization files.
    /// </summary>
    [CLSettingGroup("aaaa.cradlenoels", "CradleNoels")]
    public static class CFGMultiplayer
    {
        [CLSetting("&&Config_mpconfig_show_nicknames", Description = "&&Config_desc_mpconfig_show_nicknames")]
        public static bool showNicknames = true;

        [CLSetting("&&Config_mpconfig_show_delay", Description = "&&Config_desc_mpconfig_show_delay")]
        public static bool showDelay = true;
    }
}
