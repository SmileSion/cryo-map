using System;
using System.Collections.Generic;
using System.Globalization;
using BepInEx.Configuration;
using CryoKit.Common;
using CryoKit.Minimap;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using ValkoGames.Core.UI.InGame;

namespace CryoKit.Settings;

public sealed class SettingsBehaviour : MonoBehaviour
{
    private const float PanelWidth = 760f;
    private const float PanelHeight = 640f;

    private static SettingsModuleConfig _config = null!;

    private readonly List<TabDefinition> _tabs = new();
    private readonly MinimapUiFont _uiFont = new();
    private List<SettingItem> _activeItems = new();

    private bool _initialized;
    private bool _open;
    private bool _itemsBuilt;
    private bool _dirty;
    private bool _chinese;
    private float _nextSaveAt;
    private int _tabIndex;
    private Vector2 _scroll;
    private Key? _toggleKey;
    private string _resolvedHotkeyValue = string.Empty;
    private string _openScene = string.Empty;
    private bool _hasCursorStateBefore;
    private bool _cursorVisibleBefore;
    private CursorLockMode _cursorLockStateBefore;
    private bool _hasCursorControllerStateBefore;
    private bool _cursorControllerUnlockedBefore;

    private GUIStyle _headerStyle = null!;
    private GUIStyle _sectionStyle = null!;
    private GUIStyle _labelStyle = null!;
    private GUIStyle _valueStyle = null!;
    private GUIStyle _hintStyle = null!;
    private GUIStyle _buttonStyle = null!;
    private GUIStyle _tabStyle = null!;
    private GUIStyle _tabActiveStyle = null!;
    private GUIStyle _toggleStyle = null!;
    private GUIStyle _textFieldStyle = null!;

    internal static void Configure(SettingsModuleConfig config) => _config = config;

    public bool IsOpen => _open;

    public SettingsBehaviour(IntPtr ptr) : base(ptr) { }

    public void Update()
    {
        if (!_config.Enabled.Value)
        {
            if (_open) ClosePanel();
            return;
        }

        if (!_initialized)
        {
            _initialized = true;
            _chinese = DetectChineseUi();
            _uiFont.Ensure();
            EnsureItems();
            ResolveHotkey(true);
            ModuleLog.Info("Settings", $"Module initialized (chineseUi={_chinese}).");
        }

        string hotkeyValue = _config.ToggleHotkey.Value ?? string.Empty;
        if (!string.Equals(hotkeyValue, _resolvedHotkeyValue, StringComparison.Ordinal))
        {
            ResolveHotkey(false);
        }

        var keyboard = Keyboard.current;
        if (keyboard != null && _toggleKey.HasValue && keyboard[_toggleKey.Value].wasPressedThisFrame
            && (!_open || GUIUtility.keyboardControl == 0))
        {
            TogglePanel();
        }

        if (!_open) return;

        string scene = SceneManager.GetActiveScene().name ?? string.Empty;
        if (!string.Equals(scene, _openScene, StringComparison.Ordinal))
        {
            ClosePanel();
            return;
        }

        if (_dirty && Time.unscaledTime >= _nextSaveAt)
        {
            SaveAll();
        }
    }

    public void OnGUI()
    {
        if (!_config.Enabled.Value || !_open) return;

        EnsureStyles();
        float scale = Mathf.Clamp(Screen.height / 1080f, 0.75f, 2.0f);
        UpdateStyleSizes(scale);

        float width = Mathf.Min(PanelWidth * scale, Screen.width - 24f);
        float height = Mathf.Min(PanelHeight * scale, Screen.height - 24f);
        var panelRect = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
        float padding = 12f * scale;

        Color previousColor = GUI.color;
        int previousDepth = GUI.depth;
        GUI.depth = -100;

        GUI.color = new Color(0.015f, 0.025f, 0.045f, 0.96f);
        GUI.DrawTexture(panelRect, Texture2D.whiteTexture);
        GUI.color = new Color(0.48f, 0.78f, 0.95f, 0.55f);
        GUI.DrawTexture(new Rect(panelRect.x, panelRect.y, panelRect.width, Mathf.Max(1f, scale)), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(panelRect.x, panelRect.yMax - Mathf.Max(1f, scale), panelRect.width, Mathf.Max(1f, scale)), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(panelRect.x, panelRect.y, Mathf.Max(1f, scale), panelRect.height), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(panelRect.xMax - Mathf.Max(1f, scale), panelRect.y, Mathf.Max(1f, scale), panelRect.height), Texture2D.whiteTexture);
        GUI.color = previousColor;

        var headerRect = new Rect(panelRect.x + padding, panelRect.y + 4f * scale, width - padding * 2f - 76f * scale, 28f * scale);
        GUI.Label(headerRect, L("CryoKit 设置", "CryoKit Settings"), _headerStyle);
        var closeRect = new Rect(panelRect.xMax - padding - 68f * scale, panelRect.y + 6f * scale, 68f * scale, 24f * scale);
        if (GUI.Button(closeRect, L("关闭", "Close"), _buttonStyle))
        {
            ClosePanel();
            GUI.depth = previousDepth;
            return;
        }

        float tabY = panelRect.y + 36f * scale;
        float tabWidth = 112f * scale;
        for (int i = 0; i < _tabs.Count; i++)
        {
            var tabRect = new Rect(panelRect.x + padding + i * tabWidth, tabY, tabWidth - 4f * scale, 26f * scale);
            Color previousBackground = GUI.backgroundColor;
            if (i == _tabIndex) GUI.backgroundColor = new Color(0.78f, 0.45f, 0.06f, 1f);
            if (GUI.Button(tabRect, _tabs[i].Label, i == _tabIndex ? _tabActiveStyle : _tabStyle))
            {
                _tabIndex = i;
                _scroll = Vector2.zero;
            }
            GUI.backgroundColor = previousBackground;
        }

        float footerY = panelRect.yMax - padding - 28f * scale;
        float footerHintHeight = 20f * scale;
        float viewTop = tabY + 30f * scale;
        var viewRect = new Rect(panelRect.x + padding, viewTop, width - padding * 2f, Mathf.Max(60f * scale, footerY - viewTop - 4f * scale));
        float contentWidth = Mathf.Max(120f, viewRect.width - 18f * scale);

        _activeItems = _tabIndex >= 0 && _tabIndex < _tabs.Count ? _tabs[_tabIndex].Items : _tabs[0].Items;
        float contentHeight = ComputeContentHeight(scale);
        var contentRect = new Rect(0f, 0f, contentWidth, contentHeight);
        _scroll = GUI.BeginScrollView(viewRect, _scroll, contentRect);
        DrawItems(contentWidth, scale);
        GUI.EndScrollView();

        var resetRect = new Rect(panelRect.x + padding, footerY, 140f * scale, 26f * scale);
        if (GUI.Button(resetRect, L("恢复默认", "Reset defaults"), _buttonStyle))
        {
            ResetDefaults();
        }

        var footerHintRect = new Rect(resetRect.xMax + 10f * scale, footerY, width - padding * 2f - resetRect.width - 10f * scale, footerHintHeight);
        GUI.Label(
            footerHintRect,
            L("更改写入 BepInEx 配置并立即生效（标有“下次启动”的除外）", "Saved to the BepInEx config and applied immediately unless marked next launch"),
            _hintStyle);

        GUI.depth = previousDepth;
    }

    public void OnDisable()
    {
        if (_open) ClosePanel();
    }

    public void TogglePanel()
    {
        if (_open) ClosePanel();
        else OpenPanel();
    }

    private void OpenPanel()
    {
        _open = true;
        _openScene = SceneManager.GetActiveScene().name ?? string.Empty;
        _scroll = Vector2.zero;
        CaptureCursorState();
        UiState.IsModalPanelOpen = true;
        ModuleLog.Info("Settings", "Settings panel opened.");
    }

    private void ClosePanel()
    {
        if (!_open) return;

        if (_dirty) SaveAll();
        RestoreCursorState();
        UiState.IsModalPanelOpen = false;
        _open = false;
        GUIUtility.keyboardControl = 0;
        ModuleLog.Info("Settings", "Settings panel closed.");
    }

    private void ResolveHotkey(bool initial)
    {
        _toggleKey = Hotkey.Parse(_config.ToggleHotkey.Value, "Settings.ToggleHotkey");
        _resolvedHotkeyValue = _config.ToggleHotkey.Value ?? string.Empty;
        if (!initial)
        {
            ModuleLog.Info("Settings", $"Settings hotkey reloaded (key={(_toggleKey.HasValue ? _toggleKey.Value.ToString() : "off")}).");
        }
    }

    private void EnsureItems()
    {
        if (_itemsBuilt) return;
        _itemsBuilt = true;

        var settingsConfig = Plugin.SettingsConfig;
        var fontConfig = Plugin.FontConfig;
        var minimapConfig = Plugin.MinimapConfig;
        var teammatesConfig = Plugin.TeammatesConfig;

        var general = new TabDefinition { Label = L("常规", "General") };
        general.Items.Add(Section(L("面板", "Panel")));
        general.Items.Add(Text(
            settingsConfig.ToggleHotkey,
            L("设置面板热键", "Settings panel hotkey"),
            L("在游戏内打开/关闭本面板；None 禁用。", "Opens/closes this panel in game; None disables the hotkey.")));
        general.Items.Add(Section(L("关于", "About")));
        general.Items.Add(Note(L(
            "本面板只控制 CryoKit 的本地显示设置；不会发送网络数据。Debug HUD、DevConsole 与 3D 验证视图继续只通过 cfg/热键使用。",
            "This panel only changes local CryoKit display settings and sends no network data. Debug HUD, DevConsole and the 3D validation view stay config/hotkey only.")));
        _tabs.Add(general);

        var font = new TabDefinition { Label = L("字体", "Font") };
        font.Items.Add(Section(L("中文字体回退", "CJK fallback font")));
        font.Items.Add(Bool(
            fontConfig.Enabled,
            L("启用中文字体回退", "Enable CJK fallback font"),
            L("关闭时会从已加载的 TMP 字体移除回退；重新开启会重建。", "Disabling removes the fallback from loaded TMP fonts; enabling rebuilds it.")));
        font.Items.Add(Bool(
            fontConfig.PeriodicRescanEnabled,
            L("定时重扫字体", "Periodic font rescan"),
            L("默认关闭；每次全量扫描开销约 80ms，可能造成卡顿。", "Off by default; each full scan costs about 80 ms and may hitch.")));
        font.Items.Add(Float(
            fontConfig.RescanIntervalSeconds,
            L("重扫间隔（秒）", "Rescan interval (seconds)"),
            1f,
            60f,
            1f,
            L("仅在定时重扫开启时生效。", "Only used when periodic rescan is enabled.")));
        font.Items.Add(Section(L("自定义字体（下次启动生效）", "Custom font (next launch)")));
        font.Items.Add(Text(
            fontConfig.FontFile,
            L("字体文件（.ttf/.otf/.ttc）", "Font file (.ttf/.otf/.ttc)"),
            L("留空自动检测自带 Noto Sans SC 与系统字体。", "Empty = auto-detect the bundled Noto Sans SC and system fonts.")));
        font.Items.Add(Int(
            fontConfig.FaceIndex,
            L("TTC face 索引", "TTC face index"),
            0,
            20,
            L("仅 FontFile 指向 .ttc 时使用。", "Only used when FontFile points to a .ttc collection.")));
        _tabs.Add(font);

        var minimap = new TabDefinition { Label = L("小地图", "Minimap") };
        minimap.Items.Add(Section(L("显示与布局", "Display and layout")));
        minimap.Items.Add(Bool(minimapConfig.Enabled, L("启用小地图模块", "Enable minimap module")));
        minimap.Items.Add(Bool(
            minimapConfig.VisibleOnStart,
            L("启动时显示（下次进入游戏生效）", "Visible on start (next launch)"),
            L("启动时的显示状态；游戏内仍可用热键切换。", "Initial visibility; the hotkey still toggles it in game.")));
        minimap.Items.Add(Text(minimapConfig.ToggleHotkey, L("小地图开关热键", "Minimap toggle hotkey")));
        minimap.Items.Add(Int(minimapConfig.MapSize, L("地图尺寸（像素）", "Map size (pixels)"), 120, 600));
        minimap.Items.Add(Int(minimapConfig.OffsetX, L("距右边缘（像素）", "Right offset (pixels)"), 0, 300));
        minimap.Items.Add(Int(minimapConfig.OffsetY, L("距顶部（像素）", "Top offset (pixels)"), 0, 400));
        minimap.Items.Add(Float(minimapConfig.FloorTolerance, L("楼层判定容差（米）", "Floor tolerance (meters)"), 0.25f, 8f, 0.25f));

        minimap.Items.Add(Section(L("怪物预警", "Monster warnings")));
        minimap.Items.Add(Bool(minimapConfig.ShowMonsters, L("显示当前楼层怪物标记", "Show current-floor monster markers")));
        minimap.Items.Add(Bool(minimapConfig.MonsterWarnings, L("启用怪物预警", "Enable monster warnings")));
        minimap.Items.Add(Float(minimapConfig.MonsterWarningDistance, L("预警距离（米）", "Warning distance (meters)"), 1f, 100f, 1f));
        minimap.Items.Add(Float(minimapConfig.MonsterDangerDistance, L("危险距离（米）", "Danger distance (meters)"), 0f, 50f, 1f));
        _tabs.Add(minimap);

        var teammates = new TabDefinition { Label = L("队友", "Teammates") };
        teammates.Items.Add(Section(L("队友世界箭头", "Teammate world arrows")));
        teammates.Items.Add(Bool(
            teammatesConfig.Enabled,
            L("启用队友世界箭头", "Enable teammate world arrows"),
            L("仅本地屏幕叠加，不添加小地图队友点，不发送网络数据。", "Local screen overlay only; no minimap dots and no network data.")));
        teammates.Items.Add(Text(teammatesConfig.ToggleHotkey, L("队友箭头开关热键", "Teammate arrow hotkey")));
        teammates.Items.Add(Bool(teammatesConfig.ShowName, L("显示名字", "Show name")));
        teammates.Items.Add(Bool(teammatesConfig.ShowDistance, L("显示距离", "Show distance")));
        teammates.Items.Add(Bool(teammatesConfig.ShowState, L("显示状态", "Show state")));
        teammates.Items.Add(Bool(teammatesConfig.ShowOffscreenArrows, L("屏外边缘箭头", "Screen-edge arrows")));
        teammates.Items.Add(Text(
            teammatesConfig.ArrowColor,
            L("箭头颜色（#RRGGBB）", "Arrow color (#RRGGBB)"),
            L("无效颜色会回退到默认黄色。", "An invalid color falls back to the default yellow.")));
        teammates.Items.Add(Float(teammatesConfig.Opacity, L("不透明度", "Opacity"), 0.1f, 1f, 0.05f));
        teammates.Items.Add(Note(L(
            "只读取本机的 Player.AllPlayers / ClientData / PlayerHealth；不要求队友安装插件，也不修改网络同步。",
            "Reads the local Player.AllPlayers / ClientData / PlayerHealth only; teammates do not need the plugin and network sync is not modified.")));
        _tabs.Add(teammates);

        var items = new TabDefinition { Label = L("物品", "Items") };
        items.Items.Add(Section(L("小地图物品列表", "Minimap item list")));
        items.Items.Add(Bool(minimapConfig.ShowItems, L("显示附近物品标记和列表", "Show nearby item markers and list")));
        items.Items.Add(Float(minimapConfig.ItemTrackRadius, L("物品追踪半径（米）", "Item track radius (meters)"), 2f, 100f, 1f));
        items.Items.Add(Int(minimapConfig.ItemListCount, L("物品列表最大数量", "Maximum listed items"), 0, 12));
        items.Items.Add(Bool(
            minimapConfig.ItemFilterEnabled,
            L("物品筛选开关（F7 也可切换）", "Item filter enabled (F7 also toggles)"),
            L("F7 过滤同时作用于小地图列表、物品轮廓和指示。", "The F7 filter applies to the minimap list, item outlines and indicators.")));
        items.Items.Add(Text(
            minimapConfig.ItemFilterKeywords,
            L("物品过滤关键词（分号/逗号分隔）", "Item filter keywords (semicolon/comma separated)"),
            L("修改后在下一次物品刷新时生效；匹配内部 key 或显示名称。", "Applied on the next item refresh; matches the item key or display name.")));
        items.Items.Add(Text(minimapConfig.ItemFilterHotkey, L("物品筛选热键", "Item filter hotkey")));
        items.Items.Add(Section(L("轮廓与指示", "Outline and indicators")));
        items.Items.Add(Bool(
            minimapConfig.ItemOutlineEnabled,
            L("物品轮廓框（默认开）", "Item outline frame (default on)"),
            L("屏幕空间包围框，不修改游戏材质、层或交互逻辑。", "Screen-space frame; does not modify game materials, layers or interaction logic.")));
        items.Items.Add(Bool(
            minimapConfig.ItemIconEnabled,
            L("显示物品图标（默认关）", "Show item icons (default off)"),
            L("在物品位置显示青色菱形图标标记。", "Draws a small cyan diamond icon at the item position.")));
        items.Items.Add(Bool(minimapConfig.ItemNameEnabled, L("显示物品名称（默认关）", "Show item names (default off)")));
        items.Items.Add(Bool(minimapConfig.ItemDistanceEnabled, L("显示物品距离（默认关）", "Show item distances (default off)")));
        items.Items.Add(Float(
            minimapConfig.ItemIndicatorRadius,
            L("轮廓/指示半径（米）", "Outline/indicator radius (meters)"),
            2f,
            50f,
            1f));
        items.Items.Add(Int(minimapConfig.ItemIndicatorMaxCount, L("最大高亮数量", "Maximum highlighted items"), 1, 64));
        items.Items.Add(Bool(
            minimapConfig.ItemIndicatorLineOfSight,
            L("仅视线可见（不隔墙）", "Require line of sight (default on)"),
            L("从本地玩家眼位到物品被墙或关闭的门挡住时隐藏轮廓与指示。", "Hides outlines and indicators when walls or closed doors block the local player's view.")));
        items.Items.Add(Text(
            minimapConfig.ItemIndicatorCategoryKeywords,
            L("类别关键词（可选，空=全部）", "Category keywords (optional, empty = all)"),
            L("用分号或逗号分隔；匹配物品 key 或显示名称；只影响轮廓/指示，不影响小地图列表。", "Semicolon/comma separated; matches the item key or display name; only affects outlines/indicators, not the minimap list.")));
        items.Items.Add(Note(L(
            "物品轮廓/指示复用小地图模块的物品扫描缓存；小地图模块关闭时缓存不运行。",
            "Item outlines/indicators reuse the minimap module's item scan cache; the cache does not run while the minimap module is disabled.")));
        _tabs.Add(items);
    }

    private float ComputeContentHeight(float scale)
    {
        float height = 8f * scale;
        for (int i = 0; i < _activeItems.Count; i++)
        {
            height += GetItemHeight(_activeItems[i], scale);
        }

        return height + 8f * scale;
    }

    private static float GetItemHeight(SettingItem item, float scale)
    {
        return item.Kind switch
        {
            SettingKind.Section => 30f * scale,
            SettingKind.Note => 40f * scale,
            SettingKind.Bool => 26f * scale + item.HintHeight(scale),
            SettingKind.Float => 44f * scale + item.HintHeight(scale),
            SettingKind.Int => 44f * scale + item.HintHeight(scale),
            SettingKind.Text => 46f * scale + item.HintHeight(scale),
            _ => 24f * scale,
        };
    }

    private void DrawItems(float width, float scale)
    {
        float y = 4f * scale;
        for (int i = 0; i < _activeItems.Count; i++)
        {
            SettingItem item = _activeItems[i];
            float height = GetItemHeight(item, scale);
            switch (item.Kind)
            {
                case SettingKind.Section:
                    GUI.Label(new Rect(0f, y, width, 26f * scale), item.Label, _sectionStyle);
                    GUI.color = new Color(0.48f, 0.78f, 0.95f, 0.30f);
                    GUI.DrawTexture(new Rect(0f, y + 26f * scale, width, Mathf.Max(1f, scale)), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                    break;

                case SettingKind.Note:
                    GUI.Label(new Rect(0f, y, width, height - 4f * scale), item.Label, _hintStyle);
                    break;

                case SettingKind.Bool:
                    {
                        bool current = Convert.ToBoolean(item.Entry!.BoxedValue, CultureInfo.InvariantCulture);
                        GUI.Label(new Rect(0f, y, width - 44f * scale, 24f * scale), item.Label, _labelStyle);
                        GUI.SetNextControlName($"CryoKitBool_{i}");
                        bool next = GUI.Toggle(new Rect(width - 34f * scale, y, 28f * scale, 24f * scale), current, string.Empty, _toggleStyle);
                        if (next != current)
                        {
                            item.Entry.BoxedValue = next;
                            MarkDirty();
                        }
                        if (item.Hint.Length > 0)
                        {
                            GUI.Label(new Rect(0f, y + 26f * scale, width, 26f * scale), item.Hint, _hintStyle);
                        }
                        break;
                    }

                case SettingKind.Float:
                case SettingKind.Int:
                    {
                        bool integer = item.Kind == SettingKind.Int;
                        float current = Convert.ToSingle(item.Entry!.BoxedValue, CultureInfo.InvariantCulture);
                        float next = GUI.HorizontalSlider(new Rect(0f, y + 26f * scale, width, 16f * scale), current, item.Min, item.Max);
                        float rounded = integer
                            ? Mathf.Round(next)
                            : item.Step > 0f ? Mathf.Round(next / item.Step) * item.Step : next;
                        rounded = Mathf.Clamp(rounded, item.Min, item.Max);
                        string valueText = integer
                            ? ((int)rounded).ToString(CultureInfo.InvariantCulture)
                            : rounded.ToString("0.0##", CultureInfo.InvariantCulture);
                        GUI.Label(new Rect(0f, y, width, 22f * scale), item.Label, _labelStyle);
                        GUI.Label(new Rect(0f, y, width, 22f * scale), valueText, _valueStyle);
                        if (Mathf.Abs(rounded - current) > 0.0001f)
                        {
                            item.Entry.BoxedValue = integer ? (object)(int)rounded : rounded;
                            MarkDirty();
                        }
                        if (item.Hint.Length > 0)
                        {
                            GUI.Label(new Rect(0f, y + 44f * scale, width, 26f * scale), item.Hint, _hintStyle);
                        }
                        break;
                    }

                case SettingKind.Text:
                    {
                        string current = item.Entry!.BoxedValue as string ?? string.Empty;
                        GUI.Label(new Rect(0f, y, width, 20f * scale), item.Label, _labelStyle);
                        GUI.SetNextControlName($"CryoKitText_{_tabIndex}_{i}");
                        string next = GUI.TextField(new Rect(0f, y + 22f * scale, width, 24f * scale), current, _textFieldStyle);
                        if (!string.Equals(next, current, StringComparison.Ordinal))
                        {
                            item.Entry.BoxedValue = next;
                            MarkDirty();
                        }
                        if (item.Hint.Length > 0)
                        {
                            GUI.Label(new Rect(0f, y + 46f * scale, width, 26f * scale), item.Hint, _hintStyle);
                        }
                        break;
                    }
            }

            y += height;
        }
    }

    private void ResetDefaults()
    {
        int count = 0;
        for (int t = 0; t < _tabs.Count; t++)
        {
            for (int i = 0; i < _tabs[t].Items.Count; i++)
            {
                SettingItem item = _tabs[t].Items[i];
                if (item.Entry == null) continue;
                item.Entry.BoxedValue = item.Entry.DefaultValue;
                count++;
            }
        }

        _dirty = true;
        SaveAll();
        ModuleLog.Info("Settings", $"Reset {count} settings to defaults.");
    }

    private new void MarkDirty()
    {
        _dirty = true;
        _nextSaveAt = Time.unscaledTime + 0.5f;
    }

    private void SaveAll()
    {
        _dirty = false;
        try { Plugin.FontConfig.Save(); } catch (Exception ex) { ModuleLog.Warning("Settings", "Failed to save font settings: " + ex.Message); }
        try { Plugin.MinimapConfig.Save(); } catch (Exception ex) { ModuleLog.Warning("Settings", "Failed to save minimap settings: " + ex.Message); }
        try { Plugin.TeammatesConfig.Save(); } catch (Exception ex) { ModuleLog.Warning("Settings", "Failed to save teammate settings: " + ex.Message); }
        try { Plugin.SettingsConfig.Save(); } catch (Exception ex) { ModuleLog.Warning("Settings", "Failed to save panel settings: " + ex.Message); }
    }

    private void EnsureStyles()
    {
        if (_headerStyle != null) return;
        _uiFont.Ensure();

        _headerStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 18,
            fontStyle = FontStyle.Bold,
            richText = false,
            wordWrap = false,
            alignment = TextAnchor.MiddleLeft,
        };
        _headerStyle.normal.textColor = new Color(0.90f, 0.97f, 1f, 1f);

        _sectionStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            richText = false,
            wordWrap = false,
            alignment = TextAnchor.MiddleLeft,
        };
        _sectionStyle.normal.textColor = new Color(0.55f, 0.83f, 0.98f, 1f);

        _labelStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            richText = false,
            wordWrap = false,
            clipping = TextClipping.Clip,
            alignment = TextAnchor.MiddleLeft,
        };
        _labelStyle.normal.textColor = new Color(0.90f, 0.95f, 0.99f, 1f);

        _valueStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            richText = false,
            wordWrap = false,
            alignment = TextAnchor.MiddleRight,
        };
        _valueStyle.normal.textColor = new Color(1f, 0.85f, 0.45f, 1f);

        _hintStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            richText = false,
            wordWrap = true,
            clipping = TextClipping.Clip,
            alignment = TextAnchor.UpperLeft,
        };
        _hintStyle.normal.textColor = new Color(0.62f, 0.74f, 0.84f, 0.95f);

        _buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 13 };
        _tabStyle = new GUIStyle(GUI.skin.button) { fontSize = 13 };
        _tabActiveStyle = new GUIStyle(GUI.skin.button) { fontSize = 13, fontStyle = FontStyle.Bold };
        _toggleStyle = new GUIStyle(GUI.skin.toggle) { fontSize = 13 };
        _textFieldStyle = new GUIStyle(GUI.skin.textField) { fontSize = 13 };

        var font = _uiFont.ResolvedFont;
        if (font != null)
        {
            _headerStyle.font = font;
            _sectionStyle.font = font;
            _labelStyle.font = font;
            _valueStyle.font = font;
            _hintStyle.font = font;
            _buttonStyle.font = font;
            _tabStyle.font = font;
            _tabActiveStyle.font = font;
            _toggleStyle.font = font;
            _textFieldStyle.font = font;
        }
    }

    private void UpdateStyleSizes(float scale)
    {
        _headerStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(18f * scale));
        _sectionStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(14f * scale));
        _labelStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(13f * scale));
        _valueStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(13f * scale));
        _hintStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(11f * scale));
        _buttonStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(13f * scale));
        _tabStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(13f * scale));
        _tabActiveStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(13f * scale));
        _toggleStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(13f * scale));
        _textFieldStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(13f * scale));
    }

    private void CaptureCursorState()
    {
        _cursorVisibleBefore = Cursor.visible;
        _cursorLockStateBefore = Cursor.lockState;
        _hasCursorStateBefore = true;

        _hasCursorControllerStateBefore = false;
        try
        {
            var cursorController = CursorController.Instance;
            if (cursorController != null)
            {
                _cursorControllerUnlockedBefore = CursorController.IsCursorUnlocked;
                _hasCursorControllerStateBefore = true;
            }
        }
        catch (Exception ex)
        {
            ModuleLog.Warning("Settings", "Could not capture the in-game cursor state: " + ex.Message);
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        try
        {
            if (CursorController.Instance != null && !CursorController.IsCursorUnlocked)
            {
                CursorController.UnlockCursor();
            }
        }
        catch (Exception ex)
        {
            ModuleLog.Warning("Settings", "Could not unlock the in-game cursor: " + ex.Message);
        }
    }

    private void RestoreCursorState()
    {
        if (!_hasCursorStateBefore) return;

        bool restoredCursorController = false;
        if (_hasCursorControllerStateBefore)
        {
            try
            {
                var cursorController = CursorController.Instance;
                if (cursorController != null && CursorController.IsCursorUnlocked != _cursorControllerUnlockedBefore)
                {
                    if (_cursorControllerUnlockedBefore) CursorController.UnlockCursor();
                    else CursorController.LockCursor();
                    restoredCursorController = true;
                }
            }
            catch (Exception ex)
            {
                ModuleLog.Warning("Settings", "Could not restore the in-game cursor state: " + ex.Message);
            }
        }

        bool restoredSystemCursor = Cursor.visible != _cursorVisibleBefore || Cursor.lockState != _cursorLockStateBefore;
        if (restoredSystemCursor)
        {
            Cursor.lockState = _cursorLockStateBefore;
            Cursor.visible = _cursorVisibleBefore;
        }

        if (restoredSystemCursor || restoredCursorController)
        {
            ModuleLog.Info(
                "Settings",
                $"Restored cursor state after settings panel close (visible={_cursorVisibleBefore}, lock={_cursorLockStateBefore}).");
        }

        _hasCursorStateBefore = false;
        _hasCursorControllerStateBefore = false;
    }

    private static bool DetectChineseUi()
    {
        SystemLanguage language = Application.systemLanguage;
        return language == SystemLanguage.Chinese || language == SystemLanguage.ChineseSimplified
               || language == SystemLanguage.ChineseTraditional;
    }

    private string L(string chinese, string english) => _chinese ? chinese : english;

    private static SettingItem Section(string label) => new SettingItem { Kind = SettingKind.Section, Label = label };

    private static SettingItem Note(string text) => new SettingItem { Kind = SettingKind.Note, Label = text };

    private static SettingItem Bool(ConfigEntry<bool> entry, string label, string hint = "")
    {
        return new SettingItem { Kind = SettingKind.Bool, Entry = entry, Label = label, Hint = hint };
    }

    private static SettingItem Float(ConfigEntry<float> entry, string label, float min, float max, float step, string hint = "")
    {
        return new SettingItem
        {
            Kind = SettingKind.Float,
            Entry = entry,
            Label = label,
            Hint = hint,
            Min = min,
            Max = max,
            Step = step,
        };
    }

    private static SettingItem Int(ConfigEntry<int> entry, string label, int min, int max, string hint = "")
    {
        return new SettingItem
        {
            Kind = SettingKind.Int,
            Entry = entry,
            Label = label,
            Hint = hint,
            Min = min,
            Max = max,
        };
    }

    private static SettingItem Text(ConfigEntry<string> entry, string label, string hint = "")
    {
        return new SettingItem { Kind = SettingKind.Text, Entry = entry, Label = label, Hint = hint };
    }

    private enum SettingKind
    {
        Section,
        Note,
        Bool,
        Float,
        Int,
        Text,
    }

    private sealed class SettingItem
    {
        public SettingKind Kind;
        public ConfigEntryBase? Entry;
        public string Label = string.Empty;
        public string Hint = string.Empty;
        public float Min;
        public float Max;
        public float Step;

        public float HintHeight(float scale) => Hint.Length > 0 ? 30f * scale : 0f;
    }

    private sealed class TabDefinition
    {
        public string Label = string.Empty;
        public readonly List<SettingItem> Items = new();
    }
}
