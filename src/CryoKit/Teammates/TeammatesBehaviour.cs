using System;
using System.Collections.Generic;
using CryoKit.Common;
using CryoKit.Minimap;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using ValkoGames.Core.Players;

namespace CryoKit.Teammates;

public sealed class TeammatesBehaviour : MonoBehaviour
{
    private const float RefreshInterval = 0.2f;
    private const float EdgeMargin = 32f;
    private const float MarkerSize = 18f;
    private const float EdgeArrowSize = 22f;

    private static TeammatesModuleConfig _config = null!;

    private readonly List<TeammateInfo> _teammates = new(8);
    private readonly MinimapUiFont _uiFont = new();

    private bool _initialized;
    private bool _visible;
    private bool _chineseUi;
    private float _nextRefreshAt;
    private Key? _toggleKey;
    private string _resolvedHotkeyValue = string.Empty;
    private string _sceneName = string.Empty;
    private Camera? _camera;
    private string _resolvedColorValue = string.Empty;
    private float _resolvedOpacity = -1f;
    private Color _arrowColor = new Color(1f, 0.82f, 0.29f, 1f);
    private float _opacity = 0.9f;
    private bool _showName;
    private bool _showDistance;
    private bool _showState;
    private bool _showOffscreen;
    private Texture2D? _arrowTexture;
    private GUIStyle? _labelStyle;

    internal static void Configure(TeammatesModuleConfig config) => _config = config;

    public TeammatesBehaviour(IntPtr ptr) : base(ptr) { }

    public void Update()
    {
        if (!_config.Enabled.Value) return;

        if (!_initialized)
        {
            _initialized = true;
            _visible = true;
            _chineseUi = DetectChineseUi();
            _uiFont.Ensure();
            ResolveHotkey(true);
            ModuleLog.Info("Teammates", "Module initialized.");
        }

        string hotkeyValue = _config.ToggleHotkey.Value ?? string.Empty;
        if (!string.Equals(hotkeyValue, _resolvedHotkeyValue, StringComparison.Ordinal))
        {
            ResolveHotkey(false);
        }

        var keyboard = Keyboard.current;
        if (UiState.IsModalPanelOpen) keyboard = null;
        if (keyboard != null && _toggleKey.HasValue && keyboard[_toggleKey.Value].wasPressedThisFrame)
        {
            _visible = !_visible;
            ModuleLog.Info("Teammates", _visible ? "Arrows shown." : "Arrows hidden.");
        }

        if (!_visible) return;

        string scene = SceneManager.GetActiveScene().name ?? string.Empty;
        if (!string.Equals(scene, _sceneName, StringComparison.Ordinal))
        {
            _sceneName = scene;
            _camera = null;
            _teammates.Clear();
            _nextRefreshAt = 0f;
        }

        if (Time.unscaledTime < _nextRefreshAt) return;
        _nextRefreshAt = Time.unscaledTime + RefreshInterval;
        RefreshTeammates();
    }

    public void OnGUI()
    {
        if (!_config.Enabled.Value || !_initialized || !_visible || _camera == null || _teammates.Count == 0) return;
        if (Event.current.type != EventType.Repaint) return;

        EnsureArrowTexture();
        EnsureStyle();

        float scale = Mathf.Clamp(Screen.height / 1080f, 0.75f, 2.0f);
        _labelStyle!.fontSize = Mathf.Max(9, Mathf.RoundToInt(13f * scale));
        float onScreenMargin = 24f * scale;
        float edgeMargin = EdgeMargin * scale;

        for (int i = 0; i < _teammates.Count; i++)
        {
            TeammateInfo info = _teammates[i];
            Vector3 screen = _camera.WorldToScreenPoint(info.Position);
            bool onScreen = false;
            float sx = 0f;
            float sy = 0f;
            if (screen.z > 0.05f)
            {
                sx = screen.x;
                sy = Screen.height - screen.y;
                onScreen = sx >= onScreenMargin && sx <= Screen.width - onScreenMargin
                            && sy >= onScreenMargin && sy <= Screen.height - onScreenMargin;
            }

            if (onScreen)
            {
                DrawOnScreenMarker(sx, sy, info.Label, scale);
            }
            else if (_showOffscreen)
            {
                Vector3 local = _camera.transform.InverseTransformPoint(info.Position);
                TeammateEdgeMath.ComputeEdge(
                    local.x,
                    local.y,
                    Screen.width,
                    Screen.height,
                    edgeMargin,
                    out float ex,
                    out float ey,
                    out float angle);
                DrawEdgeArrow(ex, ey, angle, info.Label, scale);
            }
        }
    }

    private void ResolveHotkey(bool initial)
    {
        _toggleKey = Hotkey.Parse(_config.ToggleHotkey.Value, "Teammates.ToggleHotkey");
        _resolvedHotkeyValue = _config.ToggleHotkey.Value ?? string.Empty;
        if (!initial)
        {
            ModuleLog.Info("Teammates", "Teammate hotkey reloaded from config.");
        }
    }

    private void RefreshTeammates()
    {
        var mainCamera = Camera.main;
        if (mainCamera != null && mainCamera.isActiveAndEnabled)
        {
            _camera = mainCamera;
        }
        else if (_camera == null || !_camera.isActiveAndEnabled)
        {
            ResolveCamera();
        }

        RefreshStyleSettings();
        _teammates.Clear();
        if (_camera == null) return;

        Player? local = Player.Local;
        if (local == null) return;
        Transform? localTransform = local.transform;
        if (localTransform == null) return;

        Vector3 localPosition = localTransform.position;
        int localId = local.GetInstanceID();
        var players = Player.AllPlayers;
        if (players == null) return;

        for (int i = 0; i < players.Count; i++)
        {
            Player player = players[i];
            if (player == null) continue;
            try
            {
                if (player.GetInstanceID() == localId) continue;
                Transform playerTransform = player.transform;
                if (playerTransform == null) continue;

                Vector3 position = playerTransform.position;
                float distance = Vector3.Distance(localPosition, position);
                string name = ResolveName(player);
                string stateText = ResolveState(player);
                string label = BuildLabel(name, distance, stateText);
                _teammates.Add(new TeammateInfo
                {
                    Position = position + Vector3.up * 0.6f,
                    Label = label,
                });
            }
            catch
            {
                // Ignore a teammate whose state cannot be read this refresh.
            }
        }
    }

    private void RefreshStyleSettings()
    {
        string rawColor = _config.ArrowColor.Value ?? string.Empty;
        float opacity = Mathf.Clamp(_config.Opacity.Value, 0.05f, 1f);
        if (!string.Equals(rawColor, _resolvedColorValue, StringComparison.Ordinal)
            || !Mathf.Approximately(opacity, _resolvedOpacity))
        {
            _resolvedColorValue = rawColor;
            _resolvedOpacity = opacity;
            _opacity = opacity;
            if (!ColorUtility.TryParseHtmlString(rawColor.Trim(), out Color parsed))
            {
                parsed = new Color(1f, 0.82f, 0.29f, 1f);
            }

            _arrowColor = new Color(parsed.r, parsed.g, parsed.b, 1f);
        }

        _showName = _config.ShowName.Value;
        _showDistance = _config.ShowDistance.Value;
        _showState = _config.ShowState.Value;
        _showOffscreen = _config.ShowOffscreenArrows.Value;
    }

    private void ResolveCamera()
    {
        _camera = Camera.main;
        if (_camera != null) return;

        var cameras = Camera.allCameras;
        if (cameras == null) return;
        for (int i = 0; i < cameras.Length; i++)
        {
            var candidate = cameras[i];
            if (candidate != null && candidate.isActiveAndEnabled)
            {
                _camera = candidate;
                return;
            }
        }
    }

    private string ResolveName(Player player)
    {
        try
        {
            var data = player.ClientData;
            if (data != null)
            {
                string name = data.SteamName;
                if (!string.IsNullOrWhiteSpace(name)) return name.Trim();
            }
        }
        catch
        {
            // Fall back to the object name when ClientData is not available.
        }

        return string.IsNullOrEmpty(player.name) ? "Teammate" : player.name;
    }

    private string ResolveState(Player player)
    {
        try
        {
            var health = player.PlayerHealth;
            if (health == null) return L("未知", "Unknown");
            switch (health.PlayerState)
            {
                case EPlayerState.Alive: return L("正常", "Alive");
                case EPlayerState.Bleedout: return L("倒地", "Bleedout");
                case EPlayerState.Dead: return L("死亡", "Dead");
                default: return health.PlayerState.ToString();
            }
        }
        catch
        {
            return L("未知", "Unknown");
        }
    }

    private string BuildLabel(string name, float distance, string stateText)
    {
        string label = string.Empty;
        if (_showName) label = name;
        if (_showDistance)
        {
            if (label.Length > 0) label += " ";
            label += distance.ToString("0.0") + "m";
        }

        if (_showState)
        {
            if (label.Length > 0) label += " ";
            label += "[" + stateText + "]";
        }

        return label;
    }

    private void EnsureArrowTexture()
    {
        if (_arrowTexture != null) return;

        const int size = 32;
        var pixels = new Color32[size * size];
        var opaque = new Color32(255, 255, 255, 255);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                if (PointInTriangle(x + 0.5f, y + 0.5f, 16f, 31f, 5f, 2f, 27f, 2f))
                {
                    pixels[y * size + x] = opaque;
                }
            }
        }

        _arrowTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "CryoKitTeammateArrow",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
        };
        _arrowTexture.SetPixels32(pixels);
        _arrowTexture.Apply(false, false);
    }

    private void EnsureStyle()
    {
        if (_labelStyle != null) return;
        _uiFont.Ensure();

        _labelStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            richText = false,
            wordWrap = false,
            clipping = TextClipping.Clip,
            alignment = TextAnchor.MiddleCenter,
        };
        _labelStyle.normal.textColor = Color.white;

        var font = _uiFont.ResolvedFont;
        if (font != null) _labelStyle.font = font;
    }

    private void DrawOnScreenMarker(float x, float y, string label, float scale)
    {
        float size = MarkerSize * scale;
        Color previous = GUI.color;
        GUI.color = new Color(_arrowColor.r, _arrowColor.g, _arrowColor.b, _opacity);
        Matrix4x4 previousMatrix = GUI.matrix;
        GUIUtility.RotateAroundPivot(180f, new Vector2(x, y));
        GUI.DrawTexture(new Rect(x - size * 0.5f, y - size * 0.5f, size, size), _arrowTexture, ScaleMode.ScaleToFit, true);
        GUI.matrix = previousMatrix;
        GUI.color = previous;

        if (label.Length == 0) return;
        Vector2 labelSize = _labelStyle!.CalcSize(new GUIContent(label));
        var rect = new Rect(x - labelSize.x * 0.5f, y + 8f * scale, labelSize.x, labelSize.y);
        rect.x = Mathf.Clamp(rect.x, 4f * scale, Mathf.Max(4f * scale, Screen.width - rect.width - 4f * scale));
        rect.y = Mathf.Clamp(rect.y, 4f * scale, Mathf.Max(4f * scale, Screen.height - rect.height - 4f * scale));
        DrawLabel(rect, label);
    }

    private void DrawEdgeArrow(float x, float y, float angle, string label, float scale)
    {
        float size = EdgeArrowSize * scale;
        Color previous = GUI.color;
        GUI.color = new Color(_arrowColor.r, _arrowColor.g, _arrowColor.b, _opacity);
        Matrix4x4 previousMatrix = GUI.matrix;
        GUIUtility.RotateAroundPivot(angle, new Vector2(x, y));
        GUI.DrawTexture(new Rect(x - size * 0.5f, y - size * 0.5f, size, size), _arrowTexture, ScaleMode.ScaleToFit, true);
        GUI.matrix = previousMatrix;
        GUI.color = previous;

        if (label.Length == 0) return;
        Vector2 labelSize = _labelStyle!.CalcSize(new GUIContent(label));
        float radians = angle * Mathf.Deg2Rad;
        float dirX = Mathf.Sin(radians);
        float dirY = -Mathf.Cos(radians);
        float offset = 26f * scale;
        float centerX = x;
        float centerY = y;
        if (Mathf.Abs(dirX) > 0.35f) centerX = x - Mathf.Sign(dirX) * (offset + labelSize.x * 0.5f);
        if (Mathf.Abs(dirY) > 0.35f) centerY = y - Mathf.Sign(dirY) * (offset + labelSize.y * 0.5f);
        var rect = new Rect(centerX - labelSize.x * 0.5f, centerY - labelSize.y * 0.5f, labelSize.x, labelSize.y);
        rect.x = Mathf.Clamp(rect.x, 4f * scale, Mathf.Max(4f * scale, Screen.width - rect.width - 4f * scale));
        rect.y = Mathf.Clamp(rect.y, 4f * scale, Mathf.Max(4f * scale, Screen.height - rect.height - 4f * scale));
        DrawLabel(rect, label);
    }

    private void DrawLabel(Rect rect, string label)
    {
        Color previous = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.85f);
        GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), label, _labelStyle);
        GUI.color = new Color(_arrowColor.r, _arrowColor.g, _arrowColor.b, 1f);
        GUI.Label(rect, label, _labelStyle);
        GUI.color = previous;
    }

    private static bool DetectChineseUi()
    {
        SystemLanguage language = Application.systemLanguage;
        return language == SystemLanguage.Chinese || language == SystemLanguage.ChineseSimplified
               || language == SystemLanguage.ChineseTraditional;
    }

    private string L(string chinese, string english) => _chineseUi ? chinese : english;

    private static bool PointInTriangle(float px, float py, float ax, float ay, float bx, float by, float cx, float cy)
    {
        float d1 = Sign(px, py, ax, ay, bx, by);
        float d2 = Sign(px, py, bx, by, cx, cy);
        float d3 = Sign(px, py, cx, cy, ax, ay);
        bool hasNegative = d1 < 0f || d2 < 0f || d3 < 0f;
        bool hasPositive = d1 > 0f || d2 > 0f || d3 > 0f;
        return !(hasNegative && hasPositive);
    }

    private static float Sign(float px, float py, float ax, float ay, float bx, float by)
    {
        return (px - bx) * (ay - by) - (ax - bx) * (py - by);
    }

    private sealed class TeammateInfo
    {
        public Vector3 Position;
        public string Label = string.Empty;
    }
}
