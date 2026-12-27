using BepInEx.Configuration;

namespace CryoKit.Teammates;

internal sealed class TeammatesModuleConfig
{
    private readonly ConfigFile _configFile;

    public TeammatesModuleConfig(ConfigFile config)
    {
        _configFile = config;

        Enabled = config.Bind(
            "Teammates",
            "Enabled",
            true,
            "Show world-space arrows for teammates (local display only; adds no minimap dots and sends no network data).");

        ToggleHotkey = config.Bind(
            "Teammates",
            "ToggleHotkey",
            "F11",
            "Key that toggles the teammate world arrows. Use a UnityEngine.InputSystem.Key name; use None to disable the hotkey.");

        ShowName = config.Bind(
            "Teammates",
            "ShowName",
            true,
            "Show the teammate name next to world arrows.");

        ShowDistance = config.Bind(
            "Teammates",
            "ShowDistance",
            true,
            "Show the distance to the teammate in meters next to world arrows.");

        ShowState = config.Bind(
            "Teammates",
            "ShowState",
            true,
            "Show the teammate state (Alive/Bleedout/Dead) next to world arrows.");

        ShowOffscreenArrows = config.Bind(
            "Teammates",
            "ShowOffscreenArrows",
            true,
            "Show screen-edge direction arrows for teammates that are outside the view or behind the camera.");

        ArrowColor = config.Bind(
            "Teammates",
            "ArrowColor",
            "#FFD24A",
            "Arrow and label color as a #RRGGBB hex string.");

        Opacity = config.Bind(
            "Teammates",
            "Opacity",
            0.9f,
            new ConfigDescription(
                "Arrow opacity from 0.1 to 1.0.",
                new AcceptableValueRange<float>(0.1f, 1f)));
    }

    public ConfigEntry<bool> Enabled { get; }
    public ConfigEntry<string> ToggleHotkey { get; }
    public ConfigEntry<bool> ShowName { get; }
    public ConfigEntry<bool> ShowDistance { get; }
    public ConfigEntry<bool> ShowState { get; }
    public ConfigEntry<bool> ShowOffscreenArrows { get; }
    public ConfigEntry<string> ArrowColor { get; }
    public ConfigEntry<float> Opacity { get; }

    internal void Save() => _configFile.Save();
}
