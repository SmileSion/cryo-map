using System;
using CryoKit.Common;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using ValkoGames.Core.Players;

namespace CryoKit.Minimap;

public sealed class MinimapBehaviour : MonoBehaviour
{
    private const float RefreshInterval = 0.2f;
    private const float ItemRefreshInterval = 1.0f;

    private static MinimapModuleConfig _config = null!;

    private readonly MinimapMap _map = new();
    private readonly MonsterTracker _monsters = new();
    private readonly ItemTracker _items = new();
    private readonly MinimapUiFont _uiFont = new();
    private readonly MinimapOverlay _overlay = new();
    private readonly ItemOverlay _itemOverlay = new();
    private readonly WorldMap _worldMap = new();
    private readonly MinimapCheckView _checkView = new();

    private bool _initialized;
    private bool _visible;
    private bool _hasPlayer;
    private bool _loggedRefreshError;
    private bool _drawFailed;
    private bool _drawVerified;
    private Key? _toggleKey;
    private bool _toggleHeld;
    private Key? _overviewKey;
    private bool _overview;
    private bool _overviewHeld;
    private bool _overviewPinned;
    private float _overviewDownAt;
    private string _resolvedOverviewHotkey = string.Empty;
    private Key? _itemFilterKey;
    private Key? _checkViewKey;
    private Key? _checkViewRotateKey;
    private Key? _checkViewZoomInKey;
    private Key? _checkViewZoomOutKey;
    private Key? _checkViewNextFloorKey;
    private Key? _checkViewPrevFloorKey;
    private string _resolvedToggleHotkey = string.Empty;
    private string _resolvedItemFilterHotkey = string.Empty;

    private float _nextRefreshAt;
    private float _nextItemRefreshAt;
    private float _nextWorldMapBuildAt;
    private float _playerX;
    private float _playerY;
    private float _playerZ;
    private float _playerYaw;

    private string _sceneName = string.Empty;
    private string _worldMapScene = string.Empty;

    public MinimapBehaviour(IntPtr ptr) : base(ptr) { }

    private Vector3 PlayerPosition => new Vector3(_playerX, _playerY, _playerZ);

    internal static void Configure(MinimapModuleConfig config) => _config = config;

    public void Update()
    {
        if (!_config.Enabled.Value) return;

        if (!_initialized)
        {
            _initialized = true;
            _visible = _config.VisibleOnStart.Value;
            _nextRefreshAt = 0f;
            _nextItemRefreshAt = 0f;
            _uiFont.Ensure();
            _checkView.Visible = _config.CheckViewEnabled.Value;
            ResolveHotkey();
            ModuleLog.Info("Minimap", $"Module initialized (visible on start={_visible}).");
        }

        RefreshHotkeysIfChanged();

        var keyboard = Keyboard.current;
        if (UiState.IsModalPanelOpen) keyboard = null;
        // Poll the held state with our own edge detection. This still reacts to
        // an ordinary key press, and is also reliable with synthetic InputSystem
        // events used by accessibility tools and automated tests.
        bool toggleDown = keyboard != null && _toggleKey.HasValue && keyboard[_toggleKey.Value].isPressed;
        bool togglePressed = keyboard != null && _toggleKey.HasValue
            && (keyboard[_toggleKey.Value].wasPressedThisFrame || (toggleDown && !_toggleHeld));
        _toggleHeld = toggleDown;
        if (togglePressed)
        {
            _overviewPinned = false;
            _visible = !_visible;
            _nextRefreshAt = 0f;
            _nextItemRefreshAt = 0f;
            ModuleLog.Info("Minimap", _visible ? "Shown." : "Hidden.");
        }

        if (keyboard != null && _itemFilterKey.HasValue && keyboard[_itemFilterKey.Value].wasPressedThisFrame)
        {
            bool enabled = !_config.ItemFilterEnabled.Value;
            _config.ItemFilterEnabled.Value = enabled;
            try
            {
                _config.Save();
            }
            catch (Exception ex)
            {
                ModuleLog.Warning("Minimap", "Could not save the item filter setting: " + ex.Message);
            }

            _nextItemRefreshAt = 0f;
            ModuleLog.Info("Minimap", "Item filter " + (enabled ? "enabled." : "disabled."));
        }

        if (keyboard != null && _checkViewKey.HasValue && keyboard[_checkViewKey.Value].wasPressedThisFrame)
        {
            _checkView.Visible = !_checkView.Visible;
            _checkView.MarkDirty();
            ModuleLog.Info("Minimap", "3D check view " + (_checkView.Visible ? "shown." : "hidden."));
        }

        if (_checkView.Visible && keyboard != null)
        {
            if (_checkViewRotateKey.HasValue && keyboard[_checkViewRotateKey.Value].wasPressedThisFrame)
            {
                _checkView.Rotate(30f);
                ModuleLog.Info("Minimap", $"3D check view rotated: yaw={_checkView.YawDegrees:0}deg.");
            }
            if (_checkViewZoomInKey.HasValue && keyboard[_checkViewZoomInKey.Value].wasPressedThisFrame)
            {
                _checkView.AdjustZoom(1.15f);
                ModuleLog.Info("Minimap", $"3D check view zoom: {_checkView.ZoomFactor:0.00}x.");
            }
            if (_checkViewZoomOutKey.HasValue && keyboard[_checkViewZoomOutKey.Value].wasPressedThisFrame)
            {
                _checkView.AdjustZoom(1f / 1.15f);
                ModuleLog.Info("Minimap", $"3D check view zoom: {_checkView.ZoomFactor:0.00}x.");
            }
            if (_checkViewNextFloorKey.HasValue && keyboard[_checkViewNextFloorKey.Value].wasPressedThisFrame)
            {
                _checkView.CycleFloor(1, _worldMap.Levels.Count);
                ModuleLog.Info("Minimap", "3D check view focus: " + (_checkView.FocusLevelIndex >= 0 ? "L" + (_checkView.FocusLevelIndex + 1) : "All") + ".");
            }
            if (_checkViewPrevFloorKey.HasValue && keyboard[_checkViewPrevFloorKey.Value].wasPressedThisFrame)
            {
                _checkView.CycleFloor(-1, _worldMap.Levels.Count);
                ModuleLog.Info("Minimap", "3D check view focus: " + (_checkView.FocusLevelIndex >= 0 ? "L" + (_checkView.FocusLevelIndex + 1) : "All") + ".");
            }
        }

        bool held = keyboard != null && _overviewKey.HasValue && keyboard[_overviewKey.Value].isPressed;
        bool pressed = keyboard != null && _overviewKey.HasValue && keyboard[_overviewKey.Value].wasPressedThisFrame;
        if ((pressed || held) && !_overviewHeld) _overviewDownAt = Time.unscaledTime;
        if (!held && (_overviewHeld || pressed) && keyboard != null)
            _overviewPinned = !_overviewPinned && Time.unscaledTime - _overviewDownAt < 0.25f;
        _overviewHeld = held;
        _overview = held || _overviewPinned;
        bool showMap = _visible || _overview;
        bool itemOverlayActive = IsItemOverlayActive();
        if (!showMap && !_checkView.Visible && !itemOverlayActive) return;

        UpdatePlayerPose();
        if (_checkView.Visible)
        {
            EnsureWorldMap();
        }

        if ((showMap || itemOverlayActive) && Time.unscaledTime >= _nextRefreshAt)
        {
            _nextRefreshAt = Time.unscaledTime + RefreshInterval;
            RefreshMap();
            if (showMap) RefreshMonsters();
        }

        if (showMap && _hasPlayer && _map.HasMap) _map.UpdatePlan(PlayerPosition);

        if ((showMap || itemOverlayActive) && Time.unscaledTime >= _nextItemRefreshAt)
        {
            _nextItemRefreshAt = Time.unscaledTime + ItemRefreshInterval;
            RefreshItems();
        }
    }

    public void OnGUI()
    {
        if (!_config.Enabled.Value) return;
        if (Event.current.type != EventType.Repaint) return;

        if (IsItemOverlayActive())
        {
            _itemOverlay.Draw(_config, _items.Markers, _uiFont);
        }

        if (_checkView.Visible && _worldMap.IsBuilt)
        {
            int currentLevel = _worldMap.FindLevelIndex(PlayerPosition.y, _config.FloorTolerance.Value);
            _checkView.Draw(_config, _worldMap, _uiFont, PlayerPosition, _hasPlayer, _playerYaw, currentLevel);
        }

        if ((!_visible && !_overview) || !_hasPlayer || !_map.HasMap || _map.Texture == null) return;

        if (_drawFailed) return;
        Color originalColor = GUI.color;
        Matrix4x4 originalMatrix = GUI.matrix;
        try
        {
            _overlay.Draw(_config, _map, _monsters, _items, _uiFont, PlayerPosition, _playerYaw, _overview);
            if (!_drawVerified)
            {
                _drawVerified = true;
                ModuleLog.Info("Minimap", $"First map frame drawn (detailed={_map.Detailed}).");
            }
        }
        catch (Exception ex)
        {
            _drawFailed = true;
            ModuleLog.Warning("Minimap", "Overlay disabled for this scene: " + ex);
        }
        finally
        {
            GUI.matrix = originalMatrix;
            GUI.color = originalColor;
        }
    }

    private void ResolveHotkey()
    {
        _resolvedToggleHotkey = _config.ToggleHotkey.Value ?? string.Empty;
        _resolvedItemFilterHotkey = _config.ItemFilterHotkey.Value ?? string.Empty;

        _toggleKey = Hotkey.Parse(_config.ToggleHotkey.Value, "Minimap.ToggleHotkey");
        _toggleHeld = false;
        _resolvedOverviewHotkey = _config.OverviewHotkey.Value ?? string.Empty;
        _overviewKey = Hotkey.Parse(_resolvedOverviewHotkey, "Minimap.OverviewHotkey");
        _itemFilterKey = Hotkey.Parse(_config.ItemFilterHotkey.Value, "Minimap.ItemFilterHotkey");
        _checkViewKey = Hotkey.Parse(_config.CheckViewHotkey.Value, "Minimap.CheckViewHotkey");
        _checkViewRotateKey = Hotkey.Parse(_config.CheckViewRotateHotkey.Value, "Minimap.CheckViewRotateHotkey");
        _checkViewZoomInKey = Hotkey.Parse(_config.CheckViewZoomInHotkey.Value, "Minimap.CheckViewZoomInHotkey");
        _checkViewZoomOutKey = Hotkey.Parse(_config.CheckViewZoomOutHotkey.Value, "Minimap.CheckViewZoomOutHotkey");
        _checkViewNextFloorKey = Hotkey.Parse(_config.CheckViewNextFloorHotkey.Value, "Minimap.CheckViewNextFloorHotkey");
        _checkViewPrevFloorKey = Hotkey.Parse(_config.CheckViewPrevFloorHotkey.Value, "Minimap.CheckViewPrevFloorHotkey");

        if (_toggleKey.HasValue && _itemFilterKey.HasValue && _toggleKey.Value == _itemFilterKey.Value)
        {
            ModuleLog.Warning("Minimap", $"ToggleHotkey and ItemFilterHotkey both use {_toggleKey.Value}; both actions will fire.");
        }
    }

    private void RefreshHotkeysIfChanged()
    {
        string toggle = _config.ToggleHotkey.Value ?? string.Empty;
        string filter = _config.ItemFilterHotkey.Value ?? string.Empty;
        if (string.Equals(toggle, _resolvedToggleHotkey, StringComparison.Ordinal)
            && string.Equals(_config.OverviewHotkey.Value, _resolvedOverviewHotkey, StringComparison.Ordinal)
            && string.Equals(filter, _resolvedItemFilterHotkey, StringComparison.Ordinal))
        {
            return;
        }

        ResolveHotkey();
        ModuleLog.Info("Minimap", "Hotkeys reloaded from config.");
    }

    private void UpdatePlayerPose()
    {
        try
        {
            var player = Player.Local;
            if (player == null)
            {
                _hasPlayer = false;
                return;
            }

            var transform = player.transform;
            if (transform == null)
            {
                _hasPlayer = false;
                return;
            }

            Vector3 position = transform.position;
            _playerX = position.x;
            _playerY = position.y;
            _playerZ = position.z;
            _playerYaw = transform.eulerAngles.y;
            _hasPlayer = true;
        }
        catch
        {
            _hasPlayer = false;
        }
    }

    private void EnsureWorldMap()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        if (!string.Equals(sceneName, _worldMapScene, StringComparison.Ordinal))
        {
            _worldMapScene = sceneName;
            _worldMap.Reset();
            _checkView.Reset();
            _nextWorldMapBuildAt = 0f;
        }

        if (_worldMap.IsBuilt || !_hasPlayer) return;
        if (Time.unscaledTime < _nextWorldMapBuildAt) return;
        _nextWorldMapBuildAt = Time.unscaledTime + 1f;
        if (!_worldMap.Build(sceneName)) return;
        _checkView.MarkDirty();
    }

    private void RefreshMap()
    {
        try
        {
            RefreshMapCore();
        }
        catch (Exception ex)
        {
            if (!_loggedRefreshError)
            {
                _loggedRefreshError = true;
                ModuleLog.Warning("Minimap", "Map refresh failed: " + ex.Message);
            }
        }
    }

    private void RefreshMapCore()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        if (!string.Equals(sceneName, _sceneName, StringComparison.Ordinal))
        {
            _sceneName = sceneName;
            _overviewPinned = false;
            _loggedRefreshError = false;
            _drawFailed = false;
            _drawVerified = false;
            _map.Reset();
            _monsters.Reset();
            _items.Reset();
            _nextItemRefreshAt = 0f;
        }

        if (!_hasPlayer)
        {
            return;
        }

        MapRefreshResult result = _map.Refresh(_config, PlayerPosition, sceneName);
        if (result == MapRefreshResult.Unavailable)
        {
            ClearEntityOverlays();
            return;
        }

        if (result == MapRefreshResult.Rebuilt)
        {
            _nextItemRefreshAt = 0f;
        }
    }

    private void RefreshMonsters()
    {
        _monsters.Refresh(_config, PlayerPosition, _map.HasMap, _map.FloorY);
    }

    private void RefreshItems()
    {
        _items.Refresh(_config, PlayerPosition, _map.HasMap, _map.FloorY, _uiFont.SupportsChinese);
    }

    private bool IsItemOverlayActive()
    {
        return _config.ItemOutlineEnabled.Value || _config.ItemIconEnabled.Value
               || _config.ItemNameEnabled.Value || _config.ItemDistanceEnabled.Value;
    }

    private void ClearEntityOverlays()
    {
        _monsters.Clear();
        _items.Clear();
    }
}
