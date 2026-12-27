using System;
using CryoKit.Common;
using UnityEngine;

namespace CryoKit.Minimap;

internal sealed class MinimapUiFont
{
    private bool _resolved;
    private Font? _font;
    private bool _supportsChinese;

    internal Font? ResolvedFont => _font;

    internal bool SupportsChinese => _supportsChinese;

    internal void Ensure()
    {
        if (_resolved) return;
        _resolved = true;

        try
        {
            var defaultFont = Font.GetDefault();
            if (defaultFont != null && defaultFont.HasCharacter('测'))
            {
                _font = defaultFont;
                _supportsChinese = true;
                ModuleLog.Info("Minimap", "UI font: default IMGUI font (CJK glyphs available).");
                return;
            }
        }
        catch (Exception ex)
        {
            ModuleLog.Warning("Minimap", "Default IMGUI font CJK check failed: " + ex.Message);
        }

        try
        {
            var installed = Font.GetOSInstalledFontNames();
            string[] candidates =
            {
                "Microsoft YaHei UI",
                "Microsoft YaHei",
                "Noto Sans SC",
                "DengXian",
                "SimSun",
                "Arial Unicode MS",
            };

            foreach (string candidate in candidates)
            {
                bool present = false;
                foreach (string installedName in installed)
                {
                    if (string.Equals(installedName, candidate, StringComparison.OrdinalIgnoreCase))
                    {
                        present = true;
                        break;
                    }
                }

                if (!present) continue;
                _font = Font.CreateDynamicFontFromOSFont(candidate, 16);
                if (_font != null)
                {
                    _supportsChinese = true;
                    ModuleLog.Info("Minimap", "UI font: " + candidate);
                    break;
                }
            }

            if (_font == null)
            {
                ModuleLog.Warning("Minimap", "No CJK OS font found; item names will use English defaults.");
            }
        }
        catch (Exception ex)
        {
            ModuleLog.Warning("Minimap", "Could not load a CJK OS font: " + ex.Message);
        }
    }
}
