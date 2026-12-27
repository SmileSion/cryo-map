using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using CryoKit.Common;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;

namespace CryoKit.Fonts;

public sealed class FontBehaviour : MonoBehaviour
{
    private const string ProbeCharacters =
        "五仓佬傻刚厂吃呆呗呢咋咯哇哥啊啤啥嗷嘛圈堵妈巡巫幡怎扶搞桶漫炸爪爬爽狗猫璇糖纯脸莎萌袜赋迪逻遗院顿颗鬼互关动闭隐忽略" +
        "，。！？：；、“”‘’（）【】《》…—你我他的是不了在人有";

    private const int MaxCreateAttempts = 30;
    private const int SamplingPointSize = 90;
    private const int AtlasPadding = 9;
    private const int AtlasWidth = 2048;
    private const int AtlasHeight = 2048;

    private static FontModuleConfig _config = null!;
    private static readonly string[] _bundledFontNames =
    {
        "NotoSansSC-Regular.otf",
        "NotoSansSC-Regular.ttf",
        "NotoSansSC-Regular.ttc",
    };
    private static readonly string[] _windowsFontNames =
    {
        "msyh.ttc",
        "msyh.ttf",
        "simhei.ttf",
        "simsun.ttc",
        "Deng.ttf",
    };

    private readonly HashSet<int> _patchedFontIds = new();
    private readonly List<TMP_FontAsset> _patchedFonts = new();
    private TMP_FontAsset _fallback = null!;
    private float _nextAttemptAt;
    private float _nextRescanAt;
    private float _nextSceneCheckAt;
    private float _nextErrorLogAt;
    private string _lastSceneName = string.Empty;
    private int _createAttempts;
    private bool _gaveUp;
    private bool _loggedWaiting;

    internal static TMP_FontAsset FallbackFont { get; private set; } = null!;

    internal static void Configure(FontModuleConfig config) => _config = config;

    public FontBehaviour(IntPtr ptr) : base(ptr) { }

    public void Update()
    {
        try
        {
            Tick();
        }
        catch (Exception ex)
        {
            float now = Time.unscaledTime;
            if (now >= _nextErrorLogAt)
            {
                _nextErrorLogAt = now + 10f;
                ModuleLog.Error("Font", "Module error: " + ex);
            }
        }
    }

    private void Tick()
    {
        if (!_config.Enabled.Value)
        {
            if (_fallback != null) DisableFallback();
            return;
        }

        float now = Time.unscaledTime;

        if (_fallback == null)
        {
            if (_gaveUp || now < _nextAttemptAt) return;
            _nextAttemptAt = now + 0.5f;

            var fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            if (fonts == null || fonts.Length == 0 || TMP_Settings.instance == null)
            {
                if (!_loggedWaiting)
                {
                    _loggedWaiting = true;
                    ModuleLog.Info("Font", "Waiting for TextMeshPro to initialize.");
                }
                return;
            }

            _loggedWaiting = false;
            if (!TryCreateFallback())
            {
                return;
            }

            _nextRescanAt = now;
            _nextSceneCheckAt = now;
        }

        if (now >= _nextSceneCheckAt)
        {
            _nextSceneCheckAt = now + 0.5f;
            string sceneName = SceneManager.GetActiveScene().name ?? string.Empty;
            if (!string.Equals(sceneName, _lastSceneName, StringComparison.Ordinal))
            {
                _lastSceneName = sceneName;
                _nextRescanAt = now;
            }
        }

        if (now >= _nextRescanAt)
        {
            _nextRescanAt = _config.PeriodicRescanEnabled.Value
                ? now + Math.Max(1f, _config.RescanIntervalSeconds.Value)
                : float.PositiveInfinity;
            PatchLoadedFonts();
        }
    }

    private bool TryCreateFallback()
    {
        _createAttempts++;

        try
        {
            foreach (var candidate in EnumerateCandidates())
            {
                ModuleLog.Info("Font", $"Trying CJK fallback font: {candidate.Path} (face {candidate.FaceIndex})");
                TMP_FontAsset? font = null;
                try
                {
                    font = TMP_FontAsset.CreateFontAsset(
                        candidate.Path,
                        candidate.FaceIndex,
                        SamplingPointSize,
                        AtlasPadding,
                        GlyphRenderMode.SDFAA,
                        AtlasWidth,
                        AtlasHeight,
                        AtlasPopulationMode.Dynamic,
                        true);
                }
                catch (Exception ex)
                {
                    ModuleLog.Warning("Font", $"Failed to create TMP font asset from {candidate.Path}: {ex.Message}");
                    continue;
                }

                if (font == null)
                {
                    ModuleLog.Warning("Font", "TMP could not load font file: " + candidate.Path);
                    continue;
                }

                font.name = "CryoKit CJK Fallback";
                font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                font.isMultiAtlasTexturesEnabled = true;

                int missing = CountMissingGlyphs(font, searchFallbacks: false, tryAddCharacter: true);
                if (missing > 0)
                {
                    ModuleLog.Warning("Font", $"Font {candidate.Path} is missing {missing} probe character(s); trying another font.");
                    Destroy(font);
                    continue;
                }

                _fallback = font;
                FallbackFont = font;
                RegisterGlobalFallback(font);
                ModuleLog.Info(
                    "Font",
                    $"CJK fallback created: {candidate.Path} (face {candidate.FaceIndex}); " +
                    $"{ProbeCharacters.Length}/{ProbeCharacters.Length} probe characters available.");
                return true;
            }
        }
        catch (Exception ex)
        {
            ModuleLog.Error("Font", "Failed while scanning CJK font candidates: " + ex);
        }

        if (_createAttempts == 1 || _createAttempts % 5 == 0)
        {
            ModuleLog.Warning("Font", $"No usable CJK fallback font yet (attempt {_createAttempts}/{MaxCreateAttempts}).");
        }

        if (_createAttempts >= MaxCreateAttempts)
        {
            _gaveUp = true;
            ModuleLog.Error("Font", "Giving up after 30 attempts to create the CJK fallback font asset.");
        }

        return false;
    }

    private static void RegisterGlobalFallback(TMP_FontAsset font)
    {
        var list = TMP_Settings.fallbackFontAssets;
        if (list == null)
        {
            list = new Il2CppSystem.Collections.Generic.List<TMP_FontAsset>();
            TMP_Settings.fallbackFontAssets = list;
        }

        if (ContainsFont(list, font))
        {
            ModuleLog.Info("Font", "CJK fallback is already in TMP_Settings.fallbackFontAssets.");
            return;
        }

        list.Add(font);
        ModuleLog.Info("Font", "Registered CJK fallback in TMP_Settings.fallbackFontAssets.");
    }

    private int PatchLoadedFonts()
    {
        var fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
        if (fonts == null || fonts.Length == 0) return 0;

        int fallbackId = _fallback.GetInstanceID();
        int patched = 0;
        int passed = 0;
        int failed = 0;
        var names = new List<string>();

        for (int i = 0; i < fonts.Length; i++)
        {
            var font = fonts[i];
            if (font == null) continue;
            if (font.GetInstanceID() == fallbackId) continue;
            if (!_patchedFontIds.Add(font.GetInstanceID())) continue;

            patched++;
            _patchedFonts.Add(font);
            string fontName = string.IsNullOrEmpty(font.name) ? "<unnamed>" : font.name;
            names.Add(fontName);

            try
            {
                var fallbacks = font.fallbackFontAssetTable;
                if (fallbacks == null)
                {
                    fallbacks = new Il2CppSystem.Collections.Generic.List<TMP_FontAsset>();
                }

                if (!ContainsFont(fallbacks, _fallback))
                {
                    fallbacks.Add(_fallback);
                }

                // Assign the list back so TMP sees the updated fallback chain.
                font.fallbackFontAssetTable = fallbacks;
            }
            catch (Exception ex)
            {
                ModuleLog.Warning("Font", $"Could not attach CJK fallback to '{fontName}': {ex.Message}");
            }

            int missing = CountMissingGlyphs(font, searchFallbacks: true, tryAddCharacter: false);
            if (missing == 0)
            {
                passed++;
            }
            else
            {
                failed++;
                ModuleLog.Warning("Font", $"Coverage check failed for '{fontName}': {missing} probe character(s) still unresolved.");
            }
        }

        if (patched > 0)
        {
            ModuleLog.Info("Font", $"Attached CJK fallback to {patched} TMP font asset(s): {string.Join(", ", names)}");
            ModuleLog.Info("Font", $"Coverage probe: {passed}/{patched} newly patched font asset(s) resolved all {ProbeCharacters.Length} probe characters via fallback.");
            if (failed > 0)
            {
                ModuleLog.Warning("Font", $"Coverage probe reported {failed} font asset(s) with unresolved probe characters.");
            }

            RefreshExistingText();
        }

        return patched;
    }

    private void DisableFallback()
    {
        TMP_FontAsset fallback = _fallback;
        if (fallback == null) return;

        try
        {
            var list = TMP_Settings.fallbackFontAssets;
            if (list != null) list.Remove(fallback);
        }
        catch (Exception ex)
        {
            ModuleLog.Warning("Font", "Could not remove the CJK fallback from TMP_Settings: " + ex.Message);
        }

        int removed = 0;
        for (int i = 0; i < _patchedFonts.Count; i++)
        {
            var font = _patchedFonts[i];
            if (font == null) continue;
            try
            {
                var fallbacks = font.fallbackFontAssetTable;
                if (fallbacks != null && fallbacks.Remove(fallback))
                {
                    font.fallbackFontAssetTable = fallbacks;
                    removed++;
                }
            }
            catch (Exception ex)
            {
                ModuleLog.Warning("Font", $"Could not remove the CJK fallback from '{font.name}': {ex.Message}");
            }
        }

        _patchedFonts.Clear();
        _patchedFontIds.Clear();
        _fallback = null!;
        FallbackFont = null!;
        _nextAttemptAt = 0f;
        _nextRescanAt = 0f;
        _nextSceneCheckAt = 0f;
        ModuleLog.Info("Font", $"CJK fallback disabled and removed from {removed} TMP font asset(s).");
        RefreshExistingText();
    }

    private static void RefreshExistingText()
    {
        int refreshed = 0;
        int failed = 0;
        var texts = Resources.FindObjectsOfTypeAll<TMP_Text>();
        if (texts == null) return;

        for (int i = 0; i < texts.Length; i++)
        {
            var text = texts[i];
            if (text == null) continue;
            var go = text.gameObject;
            if (go == null || !go.activeInHierarchy) continue;

            try
            {
                text.ForceMeshUpdate(false, true);
                refreshed++;
            }
            catch
            {
                failed++;
            }
        }

        if (refreshed > 0)
        {
            ModuleLog.Info("Font", $"Refreshed {refreshed} active TMP text object(s).");
        }

        if (failed > 0)
        {
            ModuleLog.Warning("Font", $"Could not refresh {failed} TMP text object(s).");
        }
    }

    private static int CountMissingGlyphs(TMP_FontAsset font, bool searchFallbacks, bool tryAddCharacter)
    {
        int missing = 0;
        for (int i = 0; i < ProbeCharacters.Length; i++)
        {
            if (!font.HasCharacter(ProbeCharacters[i], searchFallbacks, tryAddCharacter))
            {
                missing++;
            }
        }

        return missing;
    }

    private static bool ContainsFont(Il2CppSystem.Collections.Generic.List<TMP_FontAsset> list, TMP_FontAsset font)
    {
        if (list == null) return false;
        int id = font.GetInstanceID();
        for (int i = 0; i < list.Count; i++)
        {
            var item = list[i];
            if (item != null && item.GetInstanceID() == id) return true;
        }

        return false;
    }

    private static IEnumerable<(string Path, int FaceIndex)> EnumerateCandidates()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string custom = _config.FontFile.Value;
        string? customPath = null;
        if (!string.IsNullOrWhiteSpace(custom))
        {
            string path = custom.Trim().Trim('"');
            try
            {
                if (!Path.IsPathRooted(path))
                {
                    path = Path.Combine(Paths.GameRootPath, path);
                }

                path = Path.GetFullPath(path);
                if (File.Exists(path))
                {
                    customPath = path;
                }
            }
            catch
            {
                // Ignore an invalid custom path and fall through to auto-detection.
            }
        }

        if (customPath != null && seen.Add(customPath))
        {
            yield return (customPath, Math.Max(0, _config.FaceIndex.Value));
        }

        var directories = new List<string>();
        void AddDirectory(string? directory)
        {
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return;
            for (int i = 0; i < directories.Count; i++)
            {
                if (string.Equals(directories[i], directory, StringComparison.OrdinalIgnoreCase)) return;
            }

            directories.Add(directory);
        }

        AddDirectory(Path.Combine(Paths.PluginPath, "CryoKit"));
        AddDirectory(Path.Combine(Paths.PluginPath, "CryoKit", "Fonts"));
        AddDirectory(Paths.PluginPath);

        try
        {
            string? assemblyDirectory = Path.GetDirectoryName(typeof(Plugin).Assembly.Location);
            AddDirectory(assemblyDirectory);
            if (!string.IsNullOrEmpty(assemblyDirectory))
            {
                AddDirectory(Path.Combine(assemblyDirectory, "Fonts"));
            }
        }
        catch
        {
            // Assembly.Location is not available on every runtime; the plugin paths above still cover normal installs.
        }

        foreach (string directory in directories)
        {
            foreach (string name in _bundledFontNames)
            {
                string path = Path.Combine(directory, name);
                if (File.Exists(path) && seen.Add(path))
                {
                    yield return (path, 0);
                }
            }
        }

        string windowsFonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        if (!string.IsNullOrEmpty(windowsFonts))
        {
            foreach (string name in _windowsFontNames)
            {
                string path = Path.Combine(windowsFonts, name);
                if (File.Exists(path) && seen.Add(path))
                {
                    yield return (path, 0);
                }
            }
        }
    }
}
