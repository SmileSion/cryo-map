namespace CryoKit.Common;

internal static class ModuleLog
{
    public static void Info(string module, string message) => Plugin.Logger.LogInfo($"[{module}] {message}");

    public static void Warning(string module, string message) => Plugin.Logger.LogWarning($"[{module}] {message}");

    public static void Error(string module, string message) => Plugin.Logger.LogError($"[{module}] {message}");
}
