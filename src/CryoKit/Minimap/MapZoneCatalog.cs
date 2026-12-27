using System;
using UnityEngine;

namespace CryoKit.Minimap;

/// <summary>
/// Human-readable names and a stable pastel palette for CRYO's EMapZoneTypeFlag
/// areas. The game exposes semantic zone flags per room; keeping the palette
/// here makes the schematic readable at a glance instead of showing raw room_NN
/// names.
/// </summary>
internal static class MapZoneCatalog
{
    internal static string NormalizeKey(string? raw)
    {
        string value = (raw ?? string.Empty).Trim();
        if (value.Length >= 2 && value[0] == '[' && value[value.Length - 1] == ']')
        {
            value = value.Substring(1, value.Length - 2);
        }
        int comma = value.IndexOf(',');
        if (comma >= 0) value = value.Substring(0, comma);
        return value.Trim();
    }

    internal static string DisplayName(string key)
    {
        switch (key)
        {
            case "Research": return "研究区";
            case "Research_ServerRoom": return "研究机房";
            case "FireAndMedical": return "消防医疗";
            case "FireAndMedical_ColdStorage": return "冷藏库";
            case "Lodging": return "宿舍区";
            case "LoungeAndGym": return "休闲健身";
            case "CanteenAndKitchen": return "餐厅厨房";
            case "CargoAndStorage": return "仓储区";
            case "VehicleShed": return "车库";
            case "WaterTreatmentCenter": return "水处理站";
            case "Intercom": return "对讲室";
            case "Corridors_Straight":
            case "Corridors_Intersection": return "走廊";
            case "MaintenanceTunnels": return "维护隧道";
            case "Underground_Cave": return "洞穴";
            case "Underground_Labs_A": return "实验室A";
            case "Underground_Labs_B": return "实验室B";
            case "Underground_Lobby": return "大厅";
            case "Underground_LockerRoom": return "更衣室";
            case "Underground_Maintenance_Office": return "维护办公室";
            case "Underground_Maintenance_Shuttle": return "维修穿梭舱";
            case "Underground_Maintenance_Shuttle_Pipes": return "管道舱";
            case "Underground_Maintenance_Workshop": return "维修车间";
            case "Underground_Panic_Room": return "安全屋";
            case "Underground_ServerRoom": return "机房";
            case "Underground_Security": return "安保室";
            case "Underground_Stairwell_A": return "楼梯间A";
            case "Underground_Stairwell_B": return "楼梯间B";
            case "Underground_Stairwell_B_Exit": return "楼梯出口";
            case "Underground_Storage_Entrance": return "仓储入口";
            case "Underground_Storage_Main": return "主仓库";
            case "Underground_Storage_Office": return "仓储办公室";
            case "Underground_Storage_Side": return "侧仓库";
            case "Underground_Toilet_A": return "洗手间A";
            case "Underground_Toilet_B": return "洗手间B";
            case "Underground_Corridors": return "走廊";
            case "Ship_EngineRoom": return "引擎室";
            case "Ship_Stairwell_Back": return "后楼梯";
            case "Ship_Stairwell_Front": return "前楼梯";
            case "Ship_Moonpool": return "月池";
            case "Ship_UpperDeck": return "上层甲板";
            case "Ship_FrontSide": return "前舷区";
            case "Ship_UnderLabs": return "下层实验室";
            case "Ship_CargoConnector": return "货舱通道";
            case "Ship_Cargo": return "货舱";
            case "Ship_Backside": return "后舷区";
            case "Ship_Dormitory": return "船员宿舍";
            case "Default":
            case "": return "未分区";
            default: return Humanize(key);
        }
    }

    internal static Color32 Fill(string key)
    {
        switch (key)
        {
            case "Research": return Rgb(0x72, 0xBF, 0xE9);
            case "Research_ServerRoom": return Rgb(0x7F, 0xD8, 0xCD);
            case "FireAndMedical": return Rgb(0xF5, 0x8B, 0x8B);
            case "FireAndMedical_ColdStorage": return Rgb(0xA9, 0xD9, 0xF2);
            case "Lodging": return Rgb(0xC9, 0xD6, 0xE8);
            case "LoungeAndGym": return Rgb(0x86, 0xD7, 0xA4);
            case "CanteenAndKitchen": return Rgb(0xF2, 0xD1, 0x6B);
            case "CargoAndStorage": return Rgb(0xF4, 0xB2, 0x78);
            case "VehicleShed": return Rgb(0x71, 0xCA, 0xD4);
            case "WaterTreatmentCenter": return Rgb(0x7A, 0xB8, 0xF5);
            case "Intercom": return Rgb(0xB6, 0xA6, 0xE8);
            case "Corridors_Straight":
            case "Corridors_Intersection": return Rgb(0xEF, 0xE3, 0xC7);
            case "MaintenanceTunnels": return Rgb(0xE2, 0xC0, 0x82);
            case "Underground_Cave": return Rgb(0x6E, 0x9D, 0xC2);
            case "Underground_Labs_A": return Rgb(0x7E, 0xC1, 0xEA);
            case "Underground_Labs_B": return Rgb(0x62, 0xAE, 0xDD);
            case "Underground_Lobby": return Rgb(0xDD, 0xEB, 0xF2);
            case "Underground_LockerRoom": return Rgb(0xA8, 0xD7, 0xD2);
            case "Underground_Maintenance_Office": return Rgb(0xF1, 0xDB, 0x9B);
            case "Underground_Maintenance_Shuttle": return Rgb(0xE6, 0xC6, 0x87);
            case "Underground_Maintenance_Shuttle_Pipes": return Rgb(0xC9, 0xB4, 0x8B);
            case "Underground_Maintenance_Workshop": return Rgb(0xF2, 0xC8, 0x78);
            case "Underground_Panic_Room": return Rgb(0x6C, 0x7D, 0xD1);
            case "Underground_ServerRoom": return Rgb(0x80, 0xDB, 0xB0);
            case "Underground_Security": return Rgb(0x33, 0x4B, 0x85);
            case "Underground_Stairwell_A": return Rgb(0xB6, 0x8A, 0xE3);
            case "Underground_Stairwell_B": return Rgb(0xC7, 0xA0, 0xF0);
            case "Underground_Stairwell_B_Exit": return Rgb(0xD1, 0xB2, 0xF5);
            case "Underground_Storage_Entrance": return Rgb(0xFF, 0xA2, 0x9A);
            case "Underground_Storage_Main": return Rgb(0xFF, 0x96, 0x8C);
            case "Underground_Storage_Office": return Rgb(0xF7, 0xB3, 0xAC);
            case "Underground_Storage_Side": return Rgb(0xFF, 0xB0, 0x7F);
            case "Underground_Toilet_A":
            case "Underground_Toilet_B": return Rgb(0xE5, 0xE7, 0xE6);
            case "Underground_Corridors": return Rgb(0xEF, 0xE3, 0xC7);
            default: return Rgb(0x9C, 0xA7, 0xB5);
        }
    }

    internal static bool PrefersLightText(string key)
    {
        switch (key)
        {
            case "Underground_Security":
            case "Underground_Panic_Room":
                return true;
            default:
                return false;
        }
    }

    internal static Color32 Outline => new Color32(8, 18, 28, 255);

    internal static Color32 Text => new Color32(8, 19, 30, 255);

    internal static Color32 LightText => new Color32(245, 250, 255, 255);

    private static Color32 Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);

    private static string Humanize(string key)
    {
        if (string.IsNullOrEmpty(key)) return "未分区";
        string value = key.Replace('_', ' ').Trim();
        return value.Length <= 12 ? value : value.Substring(0, 12);
    }
}
