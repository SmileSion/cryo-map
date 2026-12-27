using System;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using CryoKit.Common;
using CryoKit.Diagnostics;
using CryoKit.Fonts;
using CryoKit.Minimap;
using CryoKit.Settings;
using CryoKit.Teammates;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace CryoKit;

[BepInPlugin(PluginInfo.PluginGuid, PluginInfo.PluginName, PluginInfo.PluginVersion)]
public sealed class Plugin : BasePlugin
{
    internal static ManualLogSource Logger { get; private set; } = null!;
    internal static FontModuleConfig FontConfig { get; private set; } = null!;
    internal static DebugModuleConfig DebugConfig { get; private set; } = null!;
    internal static MinimapModuleConfig MinimapConfig { get; private set; } = null!;
    internal static TeammatesModuleConfig TeammatesConfig { get; private set; } = null!;
    internal static SettingsModuleConfig SettingsConfig { get; private set; } = null!;

    public override void Load()
    {
        Logger = Log;
        ModuleLog.Info("Plugin", $"{PluginInfo.PluginName} {PluginInfo.PluginVersion} loading.");

        // CryoAtlas is intentionally focused: only the local floor map is active.
        // The other CryoKit modules remain compiled for upstream compatibility but
        // are not registered, so they do not create hotkeys, UI, or game hooks.
        MinimapConfig = new MinimapModuleConfig(Config);
        MinimapBehaviour.Configure(MinimapConfig);
        RegisterModule<MinimapBehaviour>("Minimap", MinimapConfig.Enabled.Value);

#if ATLAS_SELFTEST
        RegisterModule<CryoAtlas.Dev.AutoTestBehaviour>("AutoTest", true);
#endif
    }

    private void RegisterModule<TBehaviour>(string moduleName, bool enabled)
        where TBehaviour : MonoBehaviour
    {
        try
        {
            ClassInjector.RegisterTypeInIl2Cpp<TBehaviour>();
            AddComponent<TBehaviour>();
            ModuleLog.Info(moduleName, $"Component registered (enabled={enabled}).");
        }
        catch (Exception ex)
        {
            ModuleLog.Error(moduleName, "Initialization failed: " + ex);
        }
    }
}
