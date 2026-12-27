using System;
using System.Text;
using CryoKit.Common;
using DavidFDev.DevConsole;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using ValkoGames.Antarctic.Players;
using ValkoGames.Core.Network;
using ValkoGames.Core.Players;
using ValkoGames.Core.UI.InGame;

namespace CryoKit.Diagnostics;

public sealed class DebugBehaviour : MonoBehaviour
{
    private const int FrameSampleCapacity = 600;
    private const int MinimumSamplesForLow = 60;
    private const float FpsWindowSeconds = 0.5f;
    private const float HudRefreshInterval = 0.25f;
    private const int MaximumConsoleAttempts = 60;

    private static DebugModuleConfig _config = null!;
    public static DebugBehaviour Instance { get; private set; } = null!;

    private readonly float[] _frameSamples = new float[FrameSampleCapacity];
    private readonly float[] _sortedSamples = new float[FrameSampleCapacity];
    private readonly StringBuilder _hudBuilder = new(2048);

    private int _sampleIndex;
    private int _sampleCount;
    private int _fpsFrames;
    private float _fpsSeconds;
    private float _fps;
    private float _averageFrameMs;
    private float _onePercentLowFps;
    private float _nextHudUpdateAt;
    private float _nextConsoleAttemptAt;
    private float _nextConsoleLogAt;
    private int _consoleAttempts;
    private bool _initialized;
    private bool _keysResolved;
    private bool _hudVisible;
    private bool _consoleReady;
    private bool _gaveUpOnConsole;
    private bool _loggedConsoleError;
    private bool _consoleWasOpen;
    private bool _hasCursorStateBeforeConsole;
    private bool _cursorVisibleBeforeConsole;
    private CursorLockMode _cursorLockStateBeforeConsole;
    private bool _hasCursorControllerStateBeforeConsole;
    private bool _cursorControllerUnlockedBeforeConsole;
    private ECursorType _cursorControllerTypeBeforeConsole;
    private Key? _hudKey;
    private Key? _consoleKey;
    private GUIStyle _labelStyle = null!;
    private string _hudText = string.Empty;
    private int _hudLineCount;

    internal static void Configure(DebugModuleConfig config) => _config = config;

    public DebugBehaviour(IntPtr ptr) : base(ptr) { }

    public void Update()
    {
        if (!_config.Enabled.Value) return;

        if (!_initialized)
        {
            _initialized = true;
            Instance = this;
            _hudVisible = _config.HudVisibleOnStart.Value;
            _nextHudUpdateAt = 0f;
            ResolveHotkeys();
            ModuleLog.Info("Debug", $"Module initialized (HUD visible on start={_hudVisible}).");
        }

        var keyboard = Keyboard.current;
        if (UiState.IsModalPanelOpen) keyboard = null;
        if (keyboard != null && _hudKey.HasValue && keyboard[_hudKey.Value].wasPressedThisFrame)
        {
            _hudVisible = !_hudVisible;
            _nextHudUpdateAt = 0f;
            ModuleLog.Info("Debug", "Diagnostic HUD " + (_hudVisible ? "shown." : "hidden."));
        }

        if (keyboard != null && _config.EnableBuiltInConsole.Value && _consoleReady && _consoleKey.HasValue && keyboard[_consoleKey.Value].wasPressedThisFrame)
        {
            ToggleDevConsole();
        }

        CollectFrameStats();

        if (_config.EnableBuiltInConsole.Value && !_consoleReady && !_gaveUpOnConsole)
        {
            EnsureDevConsole();
        }

        SyncDevConsoleCursorState();

        if (_hudVisible && Time.unscaledTime >= _nextHudUpdateAt)
        {
            RebuildHudText();
            _nextHudUpdateAt = Time.unscaledTime + HudRefreshInterval;
        }
    }

    public void OnGUI()
    {
        if (!_config.Enabled.Value || !_hudVisible) return;
        if (Event.current.type != EventType.Repaint) return;

        if (_labelStyle == null)
        {
            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                richText = false,
                wordWrap = false,
            };
            _labelStyle.normal.textColor = Color.white;
            _labelStyle.padding = new RectOffset(6, 6, 6, 6);
        }

        const float width = 760f;
        float height = _hudLineCount * 19f + 16f;
        var background = new Rect(8f, 8f, width, height);

        Color previous = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.74f);
        GUI.DrawTexture(background, Texture2D.whiteTexture);
        GUI.color = previous;
        GUI.Label(new Rect(background.x + 6f, background.y + 6f, width - 12f, height - 8f), _hudText, _labelStyle);
    }

    private void ResolveHotkeys()
    {
        if (_keysResolved) return;
        _keysResolved = true;

        _hudKey = Hotkey.Parse(_config.HudHotkey.Value, "Debug.HudHotkey");
        _consoleKey = Hotkey.Parse(_config.ConsoleHotkey.Value, "Debug.ConsoleHotkey");

        if (_hudKey.HasValue && _consoleKey.HasValue && _hudKey.Value == _consoleKey.Value)
        {
            ModuleLog.Warning("Debug", $"HudHotkey and ConsoleHotkey are both {_hudKey.Value}.");
        }
    }

    private void CollectFrameStats()
    {
        float dt = Time.unscaledDeltaTime;
        if (dt <= 0f) return;
        if (dt > 1f) dt = 1f;

        _frameSamples[_sampleIndex] = dt;
        _sampleIndex++;
        if (_sampleIndex >= FrameSampleCapacity) _sampleIndex = 0;
        if (_sampleCount < FrameSampleCapacity) _sampleCount++;

        _fpsSeconds += dt;
        _fpsFrames++;
        if (_fpsSeconds >= FpsWindowSeconds && _fpsFrames > 0)
        {
            _fps = _fpsFrames / _fpsSeconds;
            _averageFrameMs = (_fpsSeconds / _fpsFrames) * 1000f;
            _fpsSeconds = 0f;
            _fpsFrames = 0;
        }
    }

    private void RecomputeOnePercentLow()
    {
        if (_sampleCount < MinimumSamplesForLow)
        {
            _onePercentLowFps = 0f;
            return;
        }

        Array.Copy(_frameSamples, _sortedSamples, _sampleCount);
        Array.Sort(_sortedSamples, 0, _sampleCount);
        int index = Mathf.Clamp((int)((_sampleCount - 1) * 0.99f), 0, _sampleCount - 1);
        float slowFrameSeconds = _sortedSamples[index];
        _onePercentLowFps = slowFrameSeconds > 0f ? 1f / slowFrameSeconds : 0f;
    }

    private void EnsureDevConsole()
    {
        float now = Time.unscaledTime;
        if (now < _nextConsoleAttemptAt) return;
        _nextConsoleAttemptAt = now + 1f;
        _consoleAttempts++;

        try
        {
            bool wasEnabled = DevConsole.IsEnabled;
            if (!wasEnabled)
            {
                DevConsole.EnableConsole();
            }

            if (!DevConsole.IsEnabled)
            {
                if (_consoleAttempts == 1 || now >= _nextConsoleLogAt)
                {
                    _nextConsoleLogAt = now + 10f;
                    ModuleLog.Warning("Debug", $"Built-in DevConsole is not enabled yet (attempt {_consoleAttempts}/{MaximumConsoleAttempts}).");
                }
                if (_consoleAttempts >= MaximumConsoleAttempts)
                {
                    _gaveUpOnConsole = true;
                    ModuleLog.Warning("Debug", "Giving up on enabling the built-in DevConsole for this session.");
                }
                return;
            }

            if (_consoleKey.HasValue)
            {
                // The console package's own toggle-key path is replaced by our InputSystem polling.
                DevConsole.DisableToggleKey();
            }

            _consoleReady = true;
            string keyText = _consoleKey.HasValue ? _consoleKey.Value.ToString() : "game default";
            ModuleLog.Info("Debug", $"Built-in DevConsole enabled (wasEnabled={wasEnabled}); plugin toggle key = {keyText}.");
        }
        catch (Exception ex)
        {
            if (!_loggedConsoleError || now >= _nextConsoleLogAt)
            {
                _nextConsoleLogAt = now + 10f;
                _loggedConsoleError = true;
                ModuleLog.Warning("Debug", "Built-in DevConsole is not ready yet: " + ex.Message);
            }

            if (_consoleAttempts >= MaximumConsoleAttempts)
            {
                _gaveUpOnConsole = true;
                ModuleLog.Warning("Debug", "Giving up on enabling the built-in DevConsole for this session.");
            }
        }
    }

    public void ToggleDevConsole()
    {
        try
        {
            if (DevConsole.IsOpen)
            {
                DevConsole.CloseConsole();
                RestoreCursorAfterConsole();
                _consoleWasOpen = false;
                ModuleLog.Info("Debug", "Built-in DevConsole closed.");
            }
            else
            {
                CaptureCursorBeforeConsole();
                DevConsole.OpenConsole();
                _consoleWasOpen = true;
                ModuleLog.Info("Debug", "Built-in DevConsole opened.");
            }
        }
        catch (Exception ex)
        {
            ModuleLog.Warning("Debug", "Failed to toggle the built-in DevConsole: " + ex.Message);
        }
    }

    private void SyncDevConsoleCursorState()
    {
        if (!_config.EnableBuiltInConsole.Value || !_consoleReady) return;

        bool isOpen;
        try
        {
            isOpen = DevConsole.IsOpen;
        }
        catch
        {
            return;
        }

        if (isOpen == _consoleWasOpen) return;

        if (isOpen)
        {
            // Only reached when something other than our hotkey opened the console.
            // This captures the already-unlocked state as a best-effort fallback.
            if (!_hasCursorStateBeforeConsole)
            {
                CaptureCursorBeforeConsole();
            }
        }
        else
        {
            RestoreCursorAfterConsole();
        }

        _consoleWasOpen = isOpen;
    }

    private void CaptureCursorBeforeConsole()
    {
        _cursorVisibleBeforeConsole = Cursor.visible;
        _cursorLockStateBeforeConsole = Cursor.lockState;
        _hasCursorStateBeforeConsole = true;

        _hasCursorControllerStateBeforeConsole = false;
        try
        {
            var cursorController = CursorController.Instance;
            if (cursorController != null)
            {
                _cursorControllerUnlockedBeforeConsole = CursorController.IsCursorUnlocked;
                _cursorControllerTypeBeforeConsole = CursorController.CurrentCursor;
                _hasCursorControllerStateBeforeConsole = true;
            }
        }
        catch (Exception ex)
        {
            ModuleLog.Warning("Debug", "Could not capture the in-game cursor controller state: " + ex.Message);
        }
    }

    private void RestoreCursorAfterConsole()
    {
        if (!_hasCursorStateBeforeConsole) return;

        bool restoredCursorController = false;
        if (_hasCursorControllerStateBeforeConsole)
        {
            try
            {
                var cursorController = CursorController.Instance;
                if (cursorController != null && CursorController.IsCursorUnlocked != _cursorControllerUnlockedBeforeConsole)
                {
                    if (_cursorControllerUnlockedBeforeConsole)
                    {
                        CursorController.UnlockCursor();
                    }
                    else
                    {
                        CursorController.LockCursor();
                    }
                    restoredCursorController = true;
                }
            }
            catch (Exception ex)
            {
                ModuleLog.Warning("Debug", "Could not restore the in-game cursor controller state: " + ex.Message);
            }
        }

        bool restoredSystemCursor = Cursor.visible != _cursorVisibleBeforeConsole
                                    || Cursor.lockState != _cursorLockStateBeforeConsole;

        if (restoredSystemCursor)
        {
            Cursor.lockState = _cursorLockStateBeforeConsole;
            Cursor.visible = _cursorVisibleBeforeConsole;
        }

        if (restoredSystemCursor || restoredCursorController)
        {
            string controllerLog = _hasCursorControllerStateBeforeConsole
                ? $"controllerUnlocked={_cursorControllerUnlockedBeforeConsole}, controllerCursor={_cursorControllerTypeBeforeConsole}"
                : "controller=none";
            ModuleLog.Info(
                "Debug",
                $"Restored cursor state after DevConsole close (visible={_cursorVisibleBeforeConsole}, lock={_cursorLockStateBeforeConsole}, {controllerLog}).");
        }

        _hasCursorStateBeforeConsole = false;
        _hasCursorControllerStateBeforeConsole = false;
    }

    private void RebuildHudText()
    {
        RecomputeOnePercentLow();

        _hudBuilder.Clear();
        _hudLineCount = 0;

        AddHudLine($"CryoKit {PluginInfo.PluginVersion} debug | HUD {(_hudKey.HasValue ? _hudKey.Value.ToString() : "off")} | DevConsole {(_consoleKey.HasValue ? _consoleKey.Value.ToString() : "game key")}");
        AddHudLine($"FPS {_fps:0.0} | frame {_averageFrameMs:0.00} ms | 1% low {_onePercentLowFps:0.0} fps | samples {_sampleCount}");

        string sceneName = "n/a";
        try
        {
            sceneName = SceneManager.GetActiveScene().name;
        }
        catch
        {
            // Keep placeholder if the scene is not available yet.
        }

        AddHudLine($"Scene {sceneName} | TimeScale {Time.timeScale:0.00}");

        string role = "n/a";
        string steamState = "n/a";
        try
        {
            var networkManager = ValkoNetworkManager.Instance;
            if (networkManager != null) role = networkManager.mode.ToString();
        }
        catch
        {
            // Network manager is not ready yet.
        }

        try
        {
            steamState = SteamManager.Initialized ? "yes" : "no";
        }
        catch
        {
            // Steam state is not available yet.
        }

        AddHudLine($"Network {role} | Steam initialized {steamState}");

        string position = "n/a";
        string room = "n/a";
        string zone = "n/a";
        string outside = "n/a";

        try
        {
            var localPlayer = Player.Local;
            if (localPlayer != null)
            {
                var transform = localPlayer.transform;
                if (transform != null)
                {
                    Vector3 pos = transform.position;
                    position = $"{pos.x:0.0}, {pos.y:0.0}, {pos.z:0.0}";
                }
            }
        }
        catch
        {
            // No local player in the current scene.
        }

        try
        {
            var positionData = PlayerPositionData.GetLocalPlayerPositionData();
            if (positionData != null)
            {
                var activeRoom = positionData.ActiveRoom;
                if (activeRoom != null) room = "#" + activeRoom.Index;
                var activeZone = positionData.ActiveZone;
                if (activeZone != null) zone = activeZone.ZoneTypeFlag.ToString();
                outside = positionData.IsOutside ? "yes" : "no";
            }
        }
        catch
        {
            // The local player has no map position data yet.
        }

        AddHudLine($"Player {position} | Room {room} | Zone {zone} | Outside {outside}");

        string consoleState;
        if (!_config.EnableBuiltInConsole.Value)
        {
            consoleState = "disabled by config";
        }
        else if (_consoleReady)
        {
            try
            {
                consoleState = DevConsole.IsOpen ? "open" : "ready";
            }
            catch
            {
                consoleState = "ready";
            }
        }
        else if (_gaveUpOnConsole)
        {
            consoleState = "unavailable";
        }
        else
        {
            consoleState = "initializing";
        }

        long allocatedMb = Profiler.GetTotalAllocatedMemoryLong() / 1048576L;
        long reservedMb = Profiler.GetTotalReservedMemoryLong() / 1048576L;
        long monoMb = Profiler.GetMonoUsedSizeLong() / 1048576L;

        AddHudLine($"DevConsole {consoleState} | Memory {allocatedMb} MB used / {reservedMb} MB reserved / {monoMb} MB mono");
        AddHudLine("Read-only diagnostics. Built-in console commands are handled by the game's own DevConsole.");

        _hudText = _hudBuilder.ToString();
    }

    private void AddHudLine(string line)
    {
        _hudBuilder.AppendLine(line);
        _hudLineCount++;
    }
}
