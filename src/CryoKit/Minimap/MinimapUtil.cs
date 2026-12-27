namespace CryoKit.Minimap;

internal static class MinimapUtil
{
    internal static string TrimForDisplay(string value, int maxLength)
    {
        if (string.IsNullOrEmpty(value)) return "unknown";
        return value.Length <= maxLength ? value : value.Substring(0, maxLength - 3) + "...";
    }
}
