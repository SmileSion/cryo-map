using BepInEx.Configuration;

namespace CryoKit.Settings;

internal sealed class SettingsModuleConfig
{
    private readonly ConfigFile _configFile;

    public SettingsModuleConfig(ConfigFile config)
    {
        _configFile = config;

        Enabled = config.Bind(
            "Settings",
            "Enabled",
            true,
            "Enable the in-game CryoKit settings panel.");

        ToggleHotkey = config.Bind(
            "Settings",
            "ToggleHotkey",
            "F10",
            "Key that opens or closes the in-game CryoKit settings panel. Use a UnityEngine.InputSystem.Key name; use None to disable the hotkey.");
    }

    public ConfigEntry<bool> Enabled { get; }
    public ConfigEntry<string> ToggleHotkey { get; }

    internal void Save() => _configFile.Save();
}
