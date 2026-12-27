using BepInEx.Configuration;

namespace CryoKit.Diagnostics;

internal sealed class DebugModuleConfig
{
    public DebugModuleConfig(ConfigFile config)
    {
        Enabled = config.Bind(
            "Debug",
            "Enabled",
            false,
            "Enable the debug module (diagnostic HUD and built-in developer console access).");

        HudHotkey = config.Bind(
            "Debug",
            "HudHotkey",
            "F3",
            "Key that toggles the diagnostic HUD. Use a UnityEngine.InputSystem.Key name (F3, F7, ...); use None to disable.");

        ConsoleHotkey = config.Bind(
            "Debug",
            "ConsoleHotkey",
            "F8",
            "Key that toggles the built-in developer console (requires EnableBuiltInConsole). Use None to disable this hotkey.");

        HudVisibleOnStart = config.Bind(
            "Debug",
            "HudVisibleOnStart",
            false,
            "Show the diagnostic HUD when the game starts.");

        EnableBuiltInConsole = config.Bind(
            "Debug",
            "EnableBuiltInConsole",
            false,
            "Enable the game's built-in developer console (it is disabled by default in release builds).");
    }

    public ConfigEntry<bool> Enabled { get; }
    public ConfigEntry<string> HudHotkey { get; }
    public ConfigEntry<string> ConsoleHotkey { get; }
    public ConfigEntry<bool> HudVisibleOnStart { get; }
    public ConfigEntry<bool> EnableBuiltInConsole { get; }
}
