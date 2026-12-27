using BepInEx.Configuration;

namespace CryoKit.Fonts;

internal sealed class FontModuleConfig
{
    private readonly ConfigFile _configFile;

    public FontModuleConfig(ConfigFile config)
    {
        _configFile = config;

        Enabled = config.Bind(
            "Font",
            "Enabled",
            true,
            "Enable the CJK TextMeshPro fallback font.");

        FontFile = config.Bind(
            "Font",
            "FontFile",
            "",
            "Optional path to a .ttf/.otf/.ttc CJK font. Empty = auto-detect (bundled Noto Sans SC, then Windows CJK fonts).");

        FaceIndex = config.Bind(
            "Font",
            "FaceIndex",
            0,
            "Face index used when FontFile points to a .ttc collection. 0 is the first face.");

        RescanIntervalSeconds = config.Bind(
            "Font",
            "RescanIntervalSeconds",
            5f,
            new ConfigDescription(
                "Interval for periodic TMP font rescans when PeriodicRescanEnabled=true. Lower values react faster to newly loaded fonts at the cost of more frequent hitches.",
                new AcceptableValueRange<float>(1f, 60f)));

        PeriodicRescanEnabled = config.Bind(
            "Font",
            "PeriodicRescanEnabled",
            false,
            "Look for newly loaded TMP font assets on a timer. Disabled by default: each scan calls Resources.FindObjectsOfTypeAll<TMP_FontAsset>, which costs roughly 80 ms and causes a visible hitch. Scene changes still trigger a rescan.");
    }

    public ConfigEntry<bool> Enabled { get; }
    public ConfigEntry<string> FontFile { get; }
    public ConfigEntry<int> FaceIndex { get; }
    public ConfigEntry<float> RescanIntervalSeconds { get; }
    public ConfigEntry<bool> PeriodicRescanEnabled { get; }

    internal void Save() => _configFile.Save();
}
