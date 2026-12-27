using BepInEx.Configuration;

namespace CryoKit.Minimap;

internal sealed class MinimapModuleConfig
{
    private readonly ConfigFile _configFile;

    public MinimapModuleConfig(ConfigFile config)
    {
        _configFile = config;

        Enabled = config.Bind(
            "Minimap",
            "Enabled",
            true,
            "Enable the minimap module.");

        VisibleOnStart = config.Bind(
            "Minimap",
            "VisibleOnStart",
            true,
            "Show the minimap when a level with room data is loaded. ToggleHotkey can hide/show it later.");

        ToggleHotkey = config.Bind(
            "Minimap",
            "ToggleHotkey",
            "M",
            "Key that toggles the minimap. Use a UnityEngine.InputSystem.Key name; use None to disable the hotkey.");

        MapSize = config.Bind(
            "Minimap",
            "MapSize",
            208,
            "Minimap square size in pixels at a 1080p logical resolution.");

        OverviewHotkey = config.Bind("Minimap", "OverviewHotkey", "N",
            "Hold for a quick overview or tap to pin/unpin the whole floor.");
        ViewMeters = config.Bind("Minimap", "ViewMeters", 36f,
            new ConfigDescription("Width of the local map in metres.", new AcceptableValueRange<float>(18f, 90f)));

        OffsetX = config.Bind(
            "Minimap",
            "OffsetX",
            16,
            "Distance from the right screen edge in pixels at a 1080p logical resolution.");

        OffsetY = config.Bind(
            "Minimap",
            "OffsetY",
            38,
            "Distance from the top screen edge in pixels at a 1080p logical resolution.");

        FloorTolerance = config.Bind(
            "Minimap",
            "FloorTolerance",
            2.0f,
            "Fallback vertical distance in meters around the player's feet used to pick a floor when the active room has no floor assignment.");

        LevelJoinGap = config.Bind(
            "Minimap",
            "LevelJoinGap",
            4.0f,
            new ConfigDescription(
                "Largest empty vertical gap in meters between room-bottom heights that still belongs to the same storey. CRYO's upper research floor has stepped wings spanning about 7.7 m to 15.4 m; the gap to the next real storey is much larger than this value.",
                new AcceptableValueRange<float>(0.5f, 10f)));

        ShowZoneLabels = config.Bind(
            "Minimap",
            "ShowZoneLabels",
            true,
            "Draw semantic area names (Chinese labels) on the floor plan.");

        ShowDoorMarkers = config.Bind(
            "Minimap",
            "ShowDoorMarkers",
            true,
            "Draw player doors on the map. Green = unlocked/openable (already-open doors are thinner), red = locked, grey = disabled.");

        ShowMonsters = config.Bind(
            "Minimap",
            "ShowMonsters",
            false,
            "Show active monster positions on the minimap for the current map floor (local client data only). Off by default in CryoAtlas.");

        MonsterWarnings = config.Bind(
            "Minimap",
            "MonsterWarnings",
            false,
            "Show a proximity warning line and alert border for monsters on the current map floor. Inside the same floor, threat priority is chasing > moving > idle, then nearest distance.");

        MonsterWarningDistance = config.Bind(
            "Minimap",
            "MonsterWarningDistance",
            20f,
            "Maximum 3D distance in meters for monsters to trigger a warning. Only monsters on the current map floor are considered.");

        MonsterDangerDistance = config.Bind(
            "Minimap",
            "MonsterDangerDistance",
            8f,
            "Distance in meters at which monster warnings use the danger style. Chasing monsters always use the danger style.");

        ShowItems = config.Bind(
            "Minimap",
            "ShowItems",
            false,
            "Show nearby world items as numbered minimap markers and a name/distance list.");

        ItemTrackRadius = config.Bind(
            "Minimap",
            "ItemTrackRadius",
            25f,
            "Maximum distance in meters for tracked world items.");

        ItemListCount = config.Bind(
            "Minimap",
            "ItemListCount",
            5,
            "Maximum number of nearby items shown by name and number.");

        ItemFilterEnabled = config.Bind(
            "Minimap",
            "ItemFilterEnabled",
            false,
            "Master switch for hiding items from the nearby item list. Toggle in game with ItemFilterHotkey.");

        ItemFilterKeywords = config.Bind(
            "Minimap",
            "ItemFilterKeywords",
            "item_plate;item_glass;item_cup;item_coffee_mug",
            "Semicolon- or comma-separated keywords. Any item whose key or displayed name contains one of these (case-insensitive) is hidden. Examples: item_plate;item_glass;item_battery;玻璃杯;电池. Changes apply on the next item refresh; the in-game hotkey only toggles the master switch.");

        ItemFilterHotkey = config.Bind(
            "Minimap",
            "ItemFilterHotkey",
            "F7",
            "Key that toggles the item filter. Use a UnityEngine.InputSystem.Key name; use None to disable the hotkey.");

        ItemOutlineEnabled = config.Bind(
            "Minimap",
            "ItemOutlineEnabled",
            false,
            "Draw a safe screen-space outline frame around nearby world items. Does not modify game materials or layers.");

        ItemIconEnabled = config.Bind(
            "Minimap",
            "ItemIconEnabled",
            false,
            "Show a small diamond icon marker at each highlighted item's world position.");

        ItemNameEnabled = config.Bind(
            "Minimap",
            "ItemNameEnabled",
            false,
            "Show the item name next to highlighted world items.");

        ItemDistanceEnabled = config.Bind(
            "Minimap",
            "ItemDistanceEnabled",
            false,
            "Show the distance in meters next to highlighted world items.");

        ItemIndicatorRadius = config.Bind(
            "Minimap",
            "ItemIndicatorRadius",
            15f,
            "Maximum 3D distance in meters for world item outlines and indicators. Only items on the current map floor are considered.");

        ItemIndicatorMaxCount = config.Bind(
            "Minimap",
            "ItemIndicatorMaxCount",
            20,
            new ConfigDescription(
                "Maximum number of world items drawn with outlines or indicators, nearest first.",
                new AcceptableValueRange<int>(1, 64)));

        ItemIndicatorLineOfSight = config.Bind(
            "Minimap",
            "ItemIndicatorLineOfSight",
            true,
            "Only draw outlines and indicators for items visible from the local player's eye. Walls and closed doors block them; items themselves do not.");

        ItemIndicatorCategoryKeywords = config.Bind(
            "Minimap",
            "ItemIndicatorCategoryKeywords",
            string.Empty,
            "Optional semicolon- or comma-separated include keywords for item outlines and indicators. Matches the item key or display name; empty shows all items. This does not affect the minimap item list; use F7 for the shared exclude filter.");

        CheckViewEnabled = config.Bind(
            "Minimap",
            "CheckViewEnabled",
            false,
            "Show the 3D completeness check view with all floors, rooms, doors, stairs, elevators and the vent network. Intended for map validation.");

        CheckViewHotkey = config.Bind(
            "Minimap",
            "CheckViewHotkey",
            "F9",
            "Key that toggles the 3D completeness check view. Use a UnityEngine.InputSystem.Key name; use None to disable the hotkey.");

        CheckViewSize = config.Bind(
            "Minimap",
            "CheckViewSize",
            560,
            "3D check view square size in pixels at a 1080p logical resolution.");

        CheckViewRotateHotkey = config.Bind(
            "Minimap",
            "CheckViewRotateHotkey",
            "R",
            "Key that rotates the 3D check view by 30 degrees while it is visible. Use a UnityEngine.InputSystem.Key name; use None to disable the hotkey.");

        CheckViewZoomInHotkey = config.Bind(
            "Minimap",
            "CheckViewZoomInHotkey",
            "Equals",
            "Key that zooms the 3D check view in while it is visible. Use a UnityEngine.InputSystem.Key name; use None to disable the hotkey.");

        CheckViewZoomOutHotkey = config.Bind(
            "Minimap",
            "CheckViewZoomOutHotkey",
            "Minus",
            "Key that zooms the 3D check view out while it is visible. Use a UnityEngine.InputSystem.Key name; use None to disable the hotkey.");

        CheckViewNextFloorHotkey = config.Bind(
            "Minimap",
            "CheckViewNextFloorHotkey",
            "PageUp",
            "Key that cycles the focused floor of the 3D check view forward while it is visible. Use a UnityEngine.InputSystem.Key name; use None to disable the hotkey.");

        CheckViewPrevFloorHotkey = config.Bind(
            "Minimap",
            "CheckViewPrevFloorHotkey",
            "PageDown",
            "Key that cycles the focused floor of the 3D check view backward while it is visible. Use a UnityEngine.InputSystem.Key name; use None to disable the hotkey.");
    }

    public ConfigEntry<bool> Enabled { get; }
    public ConfigEntry<bool> VisibleOnStart { get; }
    public ConfigEntry<string> ToggleHotkey { get; }
    public ConfigEntry<string> OverviewHotkey { get; }
    public ConfigEntry<float> ViewMeters { get; }
    public ConfigEntry<int> MapSize { get; }
    public ConfigEntry<int> OffsetX { get; }
    public ConfigEntry<int> OffsetY { get; }
    public ConfigEntry<float> FloorTolerance { get; }
    public ConfigEntry<float> LevelJoinGap { get; }
    public ConfigEntry<bool> ShowZoneLabels { get; }
    public ConfigEntry<bool> ShowDoorMarkers { get; }
    public ConfigEntry<bool> ShowMonsters { get; }
    public ConfigEntry<bool> MonsterWarnings { get; }
    public ConfigEntry<float> MonsterWarningDistance { get; }
    public ConfigEntry<float> MonsterDangerDistance { get; }
    public ConfigEntry<bool> ShowItems { get; }
    public ConfigEntry<float> ItemTrackRadius { get; }
    public ConfigEntry<int> ItemListCount { get; }
    public ConfigEntry<bool> ItemFilterEnabled { get; }
    public ConfigEntry<string> ItemFilterKeywords { get; }
    public ConfigEntry<string> ItemFilterHotkey { get; }
    public ConfigEntry<bool> ItemOutlineEnabled { get; }
    public ConfigEntry<bool> ItemIconEnabled { get; }
    public ConfigEntry<bool> ItemNameEnabled { get; }
    public ConfigEntry<bool> ItemDistanceEnabled { get; }
    public ConfigEntry<float> ItemIndicatorRadius { get; }
    public ConfigEntry<int> ItemIndicatorMaxCount { get; }
    public ConfigEntry<bool> ItemIndicatorLineOfSight { get; }
    public ConfigEntry<string> ItemIndicatorCategoryKeywords { get; }
    public ConfigEntry<bool> CheckViewEnabled { get; }
    public ConfigEntry<string> CheckViewHotkey { get; }
    public ConfigEntry<int> CheckViewSize { get; }
    public ConfigEntry<string> CheckViewRotateHotkey { get; }
    public ConfigEntry<string> CheckViewZoomInHotkey { get; }
    public ConfigEntry<string> CheckViewZoomOutHotkey { get; }
    public ConfigEntry<string> CheckViewNextFloorHotkey { get; }
    public ConfigEntry<string> CheckViewPrevFloorHotkey { get; }

    internal void Save() => _configFile.Save();
}
