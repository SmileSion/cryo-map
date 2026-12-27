using System;
using UnityEngine.InputSystem;

namespace CryoKit.Common;

internal static class Hotkey
{
    public static Key? Parse(string? value, string settingPath)
    {
        string trimmed = value?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(trimmed) || string.Equals(trimmed, "None", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (Enum.TryParse<Key>(trimmed, true, out Key parsed) && parsed != Key.None)
        {
            return parsed;
        }

        ModuleLog.Warning("Input", $"Invalid hotkey '{value}' for {settingPath}. Use a UnityEngine.InputSystem.Key name or None.");
        return null;
    }
}
