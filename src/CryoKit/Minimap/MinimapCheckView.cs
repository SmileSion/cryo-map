using System;
using UnityEngine;

namespace CryoKit.Minimap;

internal sealed class MinimapCheckView
{
    private const int TextureSize = 640;
    private const float DepthScale = 0.42f;
    private const float YScale = 0.85f;

    private static readonly Color32[] _levelPalette =
    {
        new Color32(90, 175, 240, 255),
        new Color32(245, 175, 70, 255),
        new Color32(205, 120, 235, 255),
        new Color32(120, 210, 140, 255),
        new Color32(240, 120, 110, 255),
        new Color32(120, 205, 205, 255),
    };

    private readonly Color32[] _pixels = new Color32[TextureSize * TextureSize];
    private Texture2D? _texture;
    private Texture2D? _playerTexture;
    private GUIStyle? _headerStyle;
    private GUIStyle? _bodyStyle;
    private GUIStyle? _legendStyle;
    private bool _dirty = true;
    private string _cachedScene = string.Empty;
    private int _cachedLevel = int.MinValue;
    private float _projectionScale;
    private float _projectionOffsetX;
    private float _projectionOffsetY;
    private float _yawDegrees = 45f;
    private float _cosYaw = 0.70710678f;
    private float _sinYaw = 0.70710678f;
    private float _zoom = 1f;
    private int _focusLevel = -1;

    internal bool Visible { get; set; }
    internal float YawDegrees => _yawDegrees;
    internal float ZoomFactor => _zoom;
    internal int FocusLevelIndex => _focusLevel;

    internal void MarkDirty() => _dirty = true;

    internal void Reset()
    {
        _dirty = true;
        _cachedScene = string.Empty;
        _cachedLevel = int.MinValue;
    }

    internal void Rotate(float deltaDegrees)
    {
        _yawDegrees = Mathf.Repeat(_yawDegrees + deltaDegrees, 360f);
        float radians = _yawDegrees * Mathf.Deg2Rad;
        _cosYaw = Mathf.Cos(radians);
        _sinYaw = Mathf.Sin(radians);
        MarkDirty();
    }

    internal void AdjustZoom(float factor)
    {
        _zoom = Mathf.Clamp(_zoom * factor, 0.6f, 2.2f);
        MarkDirty();
    }

    internal void CycleFloor(int direction, int levelCount)
    {
        int total = levelCount + 1;
        if (total <= 1) return;
        int current = _focusLevel + 1;
        int next = ((current + direction) % total + total) % total;
        _focusLevel = next == 0 ? -1 : next - 1;
        MarkDirty();
    }

    internal void Draw(
        MinimapModuleConfig config,
        WorldMap map,
        MinimapUiFont uiFont,
        Vector3 playerPosition,
        bool hasPlayer,
        float playerYaw,
        int currentLevelIndex)
    {
        if (!map.IsBuilt) return;

        float uiScale = Mathf.Clamp(Screen.height / 1080f, 0.75f, 2.0f);
        float size = Mathf.Clamp(config.CheckViewSize.Value, 320, 900) * uiScale;
        float padding = 8f * uiScale;
        float lineHeight = 15f * uiScale;
        float headerHeight = 20f * uiScale;
        const int bodyLines = 8;
        float gap = 4f * uiScale;

        float panelWidth = size + padding * 2f;
        float panelHeight = padding + headerHeight + gap + size + gap + bodyLines * lineHeight + padding;
        float panelX = Mathf.Max(0f, 16f * uiScale);
        float panelY = Mathf.Max(0f, 16f * uiScale);
        panelY = Mathf.Min(panelY, Mathf.Max(0f, Screen.height - panelHeight - 4f));
        var panelRect = new Rect(panelX, panelY, panelWidth, panelHeight);
        float contentX = panelX + padding;
        float contentY = panelY + padding;
        var headerRect = new Rect(contentX, contentY, size, headerHeight);
        contentY += headerHeight + gap;
        var mapRect = new Rect(contentX, contentY, size, size);
        contentY += size + gap;

        EnsureStyles(uiFont);
        EnsureTexture(map, currentLevelIndex);
        _headerStyle!.fontSize = Mathf.Max(10, Mathf.RoundToInt(14f * uiScale));
        _bodyStyle!.fontSize = Mathf.Max(8, Mathf.RoundToInt(10f * uiScale));
        _legendStyle!.fontSize = Mathf.Max(8, Mathf.RoundToInt(10f * uiScale));

        Color previousColor = GUI.color;
        GUI.color = new Color(0.015f, 0.025f, 0.045f, 0.86f);
        GUI.DrawTexture(panelRect, Texture2D.whiteTexture);
        GUI.color = previousColor;

        if (_texture != null)
        {
            GUI.DrawTexture(mapRect, _texture, ScaleMode.StretchToFill, true);
        }

        if (hasPlayer)
        {
            DrawPlayerMarker(mapRect, playerPosition, playerYaw, uiScale);
        }

        GUI.Label(headerRect, $"3D CHECK · {map.SceneName} · yaw {_yawDegrees:0}deg · zoom {_zoom:0.00}x", _headerStyle);

        string currentLevelText = currentLevelIndex >= 0 && currentLevelIndex < map.Levels.Count
            ? $"Current level L{currentLevelIndex + 1} (Y {map.Levels[currentLevelIndex].RepresentativeY:0.0})"
            : "Current level unknown";
        if (_focusLevel >= 0 && _focusLevel < map.Levels.Count)
        {
            currentLevelText += $" | focused L{_focusLevel + 1}";
        }

        string[] lines =
        {
            $"Rooms {map.Rooms.Count} | boxes {map.Boxes.Count} | levels {map.Levels.Count} | gateways {map.GatewayTotal}",
            $"Doors {map.DoorCount} | airlock {map.AirlockCount} | stair {map.StairDoorCount} | lift {map.ElevatorDoorCount} | grate {map.VentGrateCount} | stall {map.CubicleCount}",
            $"Stairs {map.StairMarkers.Count} | lifts {map.ElevatorMarkers.Count} | overlaps {map.OverlapPairs} | unresolved {map.UnresolvedDoors}",
            $"Vents {map.VentEdges.Count} edges / {map.VentNodes.Count} nodes | tunnel {map.TunnelEntrances.Count} | endpoint fail {map.VentEndpointFailures}",
            currentLevelText,
            "Colors: rooms by level | yellow doors/stairs | magenta lifts | cyan vents",
            "Keys: R rotate | = / - zoom | PgUp / PgDn floor | F9 close",
        };

        for (int i = 0; i < lines.Length; i++)
        {
            GUI.Label(new Rect(contentX, contentY + i * lineHeight, size, lineHeight), lines[i], _bodyStyle);
        }

        int highlightLevel = _focusLevel >= 0 ? _focusLevel : currentLevelIndex;
        DrawLevelLegend(map, contentX, contentY + (bodyLines - 1) * lineHeight, size, lineHeight, uiScale, highlightLevel);
    }

    private void DrawLevelLegend(WorldMap map, float x, float y, float totalWidth, float lineHeight, float uiScale, int currentLevelIndex)
    {
        float swatch = 10f * uiScale;
        int limit = Mathf.Min(map.Levels.Count, 8);
        float slotWidth = Mathf.Min(92f * uiScale, totalWidth / Mathf.Max(1, limit));
        for (int i = 0; i < limit; i++)
        {
            WorldLevel level = map.Levels[i];
            Color32 color = GetLevelColor(i, i == currentLevelIndex);
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(x + i * slotWidth, y + (lineHeight - swatch) * 0.5f, swatch, swatch), Texture2D.whiteTexture);
            GUI.color = previous;
            string suffix = i == currentLevelIndex ? "*" : string.Empty;
            GUI.Label(
                new Rect(x + i * slotWidth + swatch + 4f * uiScale, y, slotWidth - swatch - 4f * uiScale, lineHeight),
                $"L{i + 1}{suffix} Y{level.RepresentativeY:0.0}",
                _legendStyle);
        }
    }

    private void DrawPlayerMarker(Rect mapRect, Vector3 playerPosition, float playerYaw, float uiScale)
    {
        EnsurePlayerTexture();
        if (_playerTexture == null || _projectionScale <= 0f) return;

        Project(playerPosition.x, playerPosition.y, playerPosition.z, out float px, out float py);
        float nx = px / TextureSize;
        float ny = py / TextureSize;
        if (nx < -0.02f || nx > 1.02f || ny < -0.02f || ny > 1.02f) return;

        float x = mapRect.x + Mathf.Clamp01(nx) * mapRect.width;
        float y = mapRect.y + Mathf.Clamp01(ny) * mapRect.height;
        float yawRadians = playerYaw * Mathf.Deg2Rad;
        float forwardX = Mathf.Sin(yawRadians);
        float forwardZ = Mathf.Cos(yawRadians);
        float projectedX = forwardX * _cosYaw - forwardZ * _sinYaw;
        float projectedY = (forwardX * _sinYaw + forwardZ * _cosYaw) * DepthScale;
        float angle = Mathf.Atan2(projectedX, -projectedY) * Mathf.Rad2Deg;
        float markerSize = 16f * uiScale;
        var rect = new Rect(x - markerSize * 0.5f, y - markerSize * 0.5f, markerSize, markerSize);
        Matrix4x4 previousMatrix = GUI.matrix;
        GUIUtility.RotateAroundPivot(angle, new Vector2(x, y));
        GUI.DrawTexture(rect, _playerTexture, ScaleMode.ScaleToFit, true);
        GUI.matrix = previousMatrix;
    }

    private void EnsureStyles(MinimapUiFont uiFont)
    {
        if (_headerStyle != null) return;
        uiFont.Ensure();

        _headerStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            richText = false,
            wordWrap = false,
            alignment = TextAnchor.MiddleLeft,
        };
        _headerStyle.normal.textColor = new Color(0.90f, 0.97f, 1f, 1f);

        _bodyStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 10,
            richText = false,
            wordWrap = false,
            clipping = TextClipping.Clip,
            alignment = TextAnchor.MiddleLeft,
        };
        _bodyStyle.normal.textColor = new Color(0.78f, 0.89f, 0.96f, 1f);

        _legendStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 10,
            richText = false,
            wordWrap = false,
            clipping = TextClipping.Clip,
            alignment = TextAnchor.MiddleLeft,
        };
        _legendStyle.normal.textColor = new Color(0.82f, 0.92f, 0.98f, 1f);

        var font = uiFont.ResolvedFont;
        if (font != null)
        {
            _headerStyle.font = font;
            _bodyStyle.font = font;
            _legendStyle.font = font;
        }
    }

    private void EnsurePlayerTexture()
    {
        if (_playerTexture != null) return;

        const int size = 32;
        var pixels = new Color32[size * size];
        var outside = new Color32(10, 15, 20, 245);
        var inside = new Color32(255, 225, 70, 255);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                if (PointInTriangle(x + 0.5f, y + 0.5f, 16f, 31f, 5f, 2f, 27f, 2f))
                {
                    bool inner = PointInTriangle(x + 0.5f, y + 0.5f, 16f, 26f, 9f, 5f, 23f, 5f);
                    pixels[y * size + x] = inner ? inside : outside;
                }
            }
        }

        _playerTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "CryoKitCheckPlayerMarker",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
        };
        _playerTexture.SetPixels32(pixels);
        _playerTexture.Apply(false, false);
    }

    private void EnsureTexture(WorldMap map, int currentLevelIndex)
    {
        if (_texture == null)
        {
            _texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false)
            {
                name = "CryoKitCheckMap",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
        }

        if (!_dirty && string.Equals(_cachedScene, map.SceneName, StringComparison.Ordinal) && _cachedLevel == currentLevelIndex)
        {
            return;
        }

        RebuildTexture(map, currentLevelIndex);
        _dirty = false;
        _cachedScene = map.SceneName;
        _cachedLevel = currentLevelIndex;
    }

    private void RebuildTexture(WorldMap map, int currentLevelIndex)
    {
        var background = new Color32(7, 11, 18, 255);
        for (int i = 0; i < _pixels.Length; i++) _pixels[i] = background;

        float minX = float.MaxValue, maxX = float.MinValue;
        float minY = float.MaxValue, maxY = float.MinValue;
        if (map.Boxes.Count == 0)
        {
            minX = -1f;
            maxX = 1f;
            minY = -1f;
            maxY = 1f;
        }

        for (int i = 0; i < map.Boxes.Count; i++)
        {
            Bounds b = map.Boxes[i].Bounds;
            IncludeProjectedBounds(b.min.x, b.min.y, b.min.z, ref minX, ref maxX, ref minY, ref maxY);
            IncludeProjectedBounds(b.max.x, b.max.y, b.max.z, ref minX, ref maxX, ref minY, ref maxY);
            IncludeProjectedBounds(b.min.x, b.max.y, b.min.z, ref minX, ref maxX, ref minY, ref maxY);
            IncludeProjectedBounds(b.max.x, b.min.y, b.max.z, ref minX, ref maxX, ref minY, ref maxY);
            IncludeProjectedBounds(b.min.x, b.min.y, b.max.z, ref minX, ref maxX, ref minY, ref maxY);
            IncludeProjectedBounds(b.max.x, b.max.y, b.min.z, ref minX, ref maxX, ref minY, ref maxY);
            IncludeProjectedBounds(b.max.x, b.min.y, b.min.z, ref minX, ref maxX, ref minY, ref maxY);
            IncludeProjectedBounds(b.min.x, b.max.y, b.max.z, ref minX, ref maxX, ref minY, ref maxY);
        }

        IncludeVerticalBounds(map, ref minX, ref maxX, ref minY, ref maxY);

        const float margin = 24f;
        float spanX = Mathf.Max(maxX - minX, 0.1f);
        float spanY = Mathf.Max(maxY - minY, 0.1f);
        float baseScale = Mathf.Min((TextureSize - margin * 2f) / spanX, (TextureSize - margin * 2f) / spanY);
        _projectionScale = baseScale * _zoom;
        float centerX = (minX + maxX) * 0.5f;
        float centerY = (minY + maxY) * 0.5f;
        _projectionOffsetX = TextureSize * 0.5f - centerX * _projectionScale;
        _projectionOffsetY = TextureSize * 0.5f - centerY * _projectionScale;
        int highlightLevel = _focusLevel >= 0 ? _focusLevel : currentLevelIndex;

        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < map.Boxes.Count; i++)
            {
                WorldBox box = map.Boxes[i];
                if (_focusLevel >= 0 && box.LevelIndex != _focusLevel) continue;
                bool current = box.LevelIndex == highlightLevel;
                if ((pass == 0) == current) continue;
                Color32 color = GetLevelColor(box.LevelIndex, current);
                DrawBoxEdges(box.Bounds, color, current ? 2 : 1);
            }
        }

        for (int i = 0; i < map.Doors.Count; i++)
        {
            WorldDoor door = map.Doors[i];
            if (door.Kind == DoorKind.Cubicle || door.Kind == DoorKind.VentGrate || door.Kind == DoorKind.Other) continue;
            if (_focusLevel >= 0 && map.FindLevelIndex(door.Position.y, 3f) != _focusLevel) continue;
            Color32 color = door.Kind switch
            {
                DoorKind.Airlock => new Color32(255, 150, 60, 255),
                DoorKind.Stairwell => new Color32(160, 240, 130, 255),
                DoorKind.Elevator => new Color32(235, 110, 235, 255),
                _ => new Color32(255, 215, 80, 255),
            };
            DrawVerticalMarker(door.Position, 2.2f, color, 2);
        }

        for (int i = 0; i < map.StairMarkers.Count; i++)
        {
            if (_focusLevel >= 0 && map.FindLevelIndex(map.StairMarkers[i].Position.y, 3f) != _focusLevel) continue;
            DrawMarker3D(map.StairMarkers[i].Position, 6, new Color32(255, 225, 90, 255));
        }

        for (int i = 0; i < map.ElevatorMarkers.Count; i++)
        {
            if (_focusLevel >= 0 && map.FindLevelIndex(map.ElevatorMarkers[i].Position.y, 3f) != _focusLevel) continue;
            DrawMarker3D(map.ElevatorMarkers[i].Position, 5, new Color32(235, 110, 235, 255));
        }

        var ventColor = new Color32(70, 210, 240, 255);
        for (int i = 0; i < map.VentEdges.Count; i++)
        {
            WorldVentEdge edge = map.VentEdges[i];
            if (_focusLevel >= 0 && edge.Points.Count > 0 && map.FindLevelIndex(edge.Points[0].y, 3f) != _focusLevel) continue;
            for (int p = 1; p < edge.Points.Count; p++)
            {
                Project(edge.Points[p - 1], out float x0, out float y0);
                Project(edge.Points[p], out float x1, out float y1);
                DrawLine((int)x0, (int)y0, (int)x1, (int)y1, ventColor, 1);
            }
        }

        for (int i = 0; i < map.VentNodes.Count; i++)
        {
            if (_focusLevel >= 0 && map.FindLevelIndex(map.VentNodes[i].InVentPosition.y, 3f) != _focusLevel) continue;
            DrawMarker3D(map.VentNodes[i].InVentPosition, 5, new Color32(140, 245, 255, 255));
        }

        for (int i = 0; i < map.TunnelEntrances.Count; i++)
        {
            if (_focusLevel >= 0 && map.FindLevelIndex(map.TunnelEntrances[i].Position.y, 3f) != _focusLevel) continue;
            Project(map.TunnelEntrances[i].Position, out float x, out float y);
            DrawPlus((int)x, (int)y, 4, new Color32(100, 235, 255, 255));
        }

        if (_texture != null)
        {
            _texture.SetPixels32(_pixels);
            _texture.Apply(false, false);
        }
    }

    private void IncludeProjectedBounds(float x, float y, float z, ref float minX, ref float maxX, ref float minY, ref float maxY)
    {
        ProjectRaw(x, y, z, out float px, out float py);
        if (px < minX) minX = px;
        if (px > maxX) maxX = px;
        if (py < minY) minY = py;
        if (py > maxY) maxY = py;
    }

    private void IncludeVerticalBounds(WorldMap map, ref float minX, ref float maxX, ref float minY, ref float maxY)
    {
        for (int i = 0; i < map.VentEdges.Count; i++)
        {
            var points = map.VentEdges[i].Points;
            for (int p = 0; p < points.Count; p++)
            {
                if (!map.IsInsideMapBounds(points[p], 6f)) continue;
                IncludeProjectedBounds(points[p].x, points[p].y, points[p].z, ref minX, ref maxX, ref minY, ref maxY);
            }
        }

        for (int i = 0; i < map.TunnelEntrances.Count; i++)
        {
            Vector3 p = map.TunnelEntrances[i].Position;
            if (!map.IsInsideMapBounds(p, 6f)) continue;
            IncludeProjectedBounds(p.x, p.y, p.z, ref minX, ref maxX, ref minY, ref maxY);
        }

        for (int i = 0; i < map.StairMarkers.Count; i++)
        {
            Vector3 p = map.StairMarkers[i].Position;
            if (!map.IsInsideMapBounds(p, 6f)) continue;
            IncludeProjectedBounds(p.x, p.y, p.z, ref minX, ref maxX, ref minY, ref maxY);
        }

        for (int i = 0; i < map.ElevatorMarkers.Count; i++)
        {
            Vector3 p = map.ElevatorMarkers[i].Position;
            if (!map.IsInsideMapBounds(p, 6f)) continue;
            IncludeProjectedBounds(p.x, p.y, p.z, ref minX, ref maxX, ref minY, ref maxY);
        }
    }

    private void ProjectRaw(float x, float y, float z, out float px, out float py)
    {
        px = x * _cosYaw - z * _sinYaw;
        py = (x * _sinYaw + z * _cosYaw) * DepthScale - y * YScale;
    }

    private void Project(Vector3 position, out float px, out float py)
    {
        ProjectRaw(position.x, position.y, position.z, out float rawX, out float rawY);
        px = _projectionOffsetX + rawX * _projectionScale;
        py = _projectionOffsetY + rawY * _projectionScale;
    }

    private void Project(float x, float y, float z, out float px, out float py)
    {
        Project(new Vector3(x, y, z), out px, out py);
    }

    private static Color32 GetLevelColor(int levelIndex, bool current)
    {
        if (_levelPalette.Length == 0) return new Color32(200, 200, 200, 255);
        Color32 color = _levelPalette[((levelIndex % _levelPalette.Length) + _levelPalette.Length) % _levelPalette.Length];
        if (current) return new Color32(color.r, color.g, color.b, 255);
        return new Color32((byte)(color.r * 0.52f), (byte)(color.g * 0.52f), (byte)(color.b * 0.52f), 255);
    }

    private void DrawBoxEdges(Bounds bounds, Color32 color, int thickness)
    {
        float minX = bounds.min.x, minY = bounds.min.y, minZ = bounds.min.z;
        float maxX = bounds.max.x, maxY = bounds.max.y, maxZ = bounds.max.z;

        Project(minX, minY, minZ, out float x0, out float y0);
        Project(maxX, minY, minZ, out float x1, out float y1);
        Project(maxX, minY, maxZ, out float x2, out float y2);
        Project(minX, minY, maxZ, out float x3, out float y3);
        Project(minX, maxY, minZ, out float x4, out float y4);
        Project(maxX, maxY, minZ, out float x5, out float y5);
        Project(maxX, maxY, maxZ, out float x6, out float y6);
        Project(minX, maxY, maxZ, out float x7, out float y7);

        DrawLine((int)x0, (int)y0, (int)x1, (int)y1, color, thickness);
        DrawLine((int)x1, (int)y1, (int)x2, (int)y2, color, thickness);
        DrawLine((int)x2, (int)y2, (int)x3, (int)y3, color, thickness);
        DrawLine((int)x3, (int)y3, (int)x0, (int)y0, color, thickness);
        DrawLine((int)x4, (int)y4, (int)x5, (int)y5, color, thickness);
        DrawLine((int)x5, (int)y5, (int)x6, (int)y6, color, thickness);
        DrawLine((int)x6, (int)y6, (int)x7, (int)y7, color, thickness);
        DrawLine((int)x7, (int)y7, (int)x4, (int)y4, color, thickness);
        DrawLine((int)x0, (int)y0, (int)x4, (int)y4, color, thickness);
        DrawLine((int)x1, (int)y1, (int)x5, (int)y5, color, thickness);
        DrawLine((int)x2, (int)y2, (int)x6, (int)y6, color, thickness);
        DrawLine((int)x3, (int)y3, (int)x7, (int)y7, color, thickness);
    }

    private void DrawVerticalMarker(Vector3 basePosition, float height, Color32 color, int thickness)
    {
        Project(basePosition, out float x0, out float y0);
        Project(basePosition.x, basePosition.y + height, basePosition.z, out float x1, out float y1);
        DrawLine((int)x0, (int)y0, (int)x1, (int)y1, color, thickness);
    }

    private void DrawMarker3D(Vector3 position, int radius, Color32 color)
    {
        Project(position, out float x, out float y);
        DrawDiamond((int)x, (int)y, radius, color);
    }

    private void DrawLine(int x0, int y0, int x1, int y1, Color32 color, int thickness)
    {
        int dx = Mathf.Abs(x1 - x0);
        int dy = -Mathf.Abs(y1 - y0);
        int sx = x0 < x1 ? 1 : -1;
        int sy = y0 < y1 ? 1 : -1;
        int err = dx + dy;
        int guard = dx - dy + 4;
        while (guard-- > 0)
        {
            for (int oy = 0; oy < thickness; oy++)
            {
                for (int ox = 0; ox < thickness; ox++)
                {
                    SetPixel(x0 + ox, y0 + oy, color);
                }
            }

            if (x0 == x1 && y0 == y1) break;
            int e2 = err * 2;
            if (e2 >= dy)
            {
                err += dy;
                x0 += sx;
            }
            if (e2 <= dx)
            {
                err += dx;
                y0 += sy;
            }
        }
    }

    private void DrawDiamond(int cx, int cy, int radius, Color32 color)
    {
        for (int y = -radius; y <= radius; y++)
        {
            for (int x = -radius; x <= radius; x++)
            {
                if (Mathf.Abs(x) + Mathf.Abs(y) <= radius)
                {
                    SetPixel(cx + x, cy + y, color);
                }
            }
        }
    }

    private void DrawPlus(int cx, int cy, int arm, Color32 color)
    {
        for (int i = -arm; i <= arm; i++)
        {
            SetPixel(cx + i, cy, color);
            SetPixel(cx, cy + i, color);
        }
    }

    private void SetPixel(int x, int y, Color32 color)
    {
        if (x < 0 || y < 0 || x >= TextureSize || y >= TextureSize) return;
        _pixels[y * TextureSize + x] = color;
    }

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
}
