using System.Collections.Generic;
using UnityEngine;

namespace CryoKit.Minimap;

internal sealed class MinimapOverlay
{
    private Texture2D _markerTexture = null!;
    private Texture2D? _monsterMarkerTexture;
    private Texture2D? _itemMarkerTexture;
    private GUIStyle _headerStyle = null!;

    private GUIStyle _compassStyle = null!;
    private GUIStyle? _warningStyle;
    private GUIStyle? _itemHeaderStyle;
    private GUIStyle? _itemStyle;
    private GUIStyle? _markerIndexStyle;
    private readonly List<Rect> _occupied = new(160);
    private GUIStyle? _zoneLabelStyle;
    private GUIStyle? _legendStyle;

    private static readonly Color OpenableDoorColor = new Color(0.22f, 1f, 0.52f, 1f);
    private static readonly Color OpenedDoorColor = new Color(0.24f, 0.84f, 1f, 0.88f);
    private static readonly Color LockedDoorColor = new Color(1f, 0.25f, 0.32f, 1f);
    private static readonly Color DisabledDoorColor = new Color(0.56f, 0.62f, 0.68f, 0.75f);

    internal void Draw(
        MinimapModuleConfig config,
        MinimapMap map,
        MonsterTracker monsterTracker,
        ItemTracker itemTracker,
        MinimapUiFont uiFont,
        Vector3 playerPosition,
        float playerYaw,
        bool overview)
    {
        EnsureStyles(uiFont);
        EnsureMarkerTexture();
        EnsureEntityMarkerTextures();

        float scale = Mathf.Clamp(Screen.height / 1080f, 0.75f, 2.0f);
        _headerStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(13f * scale));

        _compassStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(13f * scale));
        if (_zoneLabelStyle != null) _zoneLabelStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(12f * scale));
        if (_legendStyle != null) _legendStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(12f * scale));
        if (_warningStyle != null) _warningStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(13f * scale));
        if (_itemHeaderStyle != null) _itemHeaderStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(11f * scale));
        if (_itemStyle != null) _itemStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(12f * scale));
        if (_markerIndexStyle != null) _markerIndexStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(10f * scale));

        float padding = 5f * scale;
        float headerHeight = 21f * scale;
        float legendHeight = overview && config.ShowDoorMarkers.Value ? 22f * scale : 0f;
        float lineHeight = 16f * scale;
        float gap = 3f * scale;
        int itemCount = itemTracker.Items.Count;
        bool hasMonsterWarning = monsterTracker.HasWarning;
        bool monsterDanger = monsterTracker.IsDanger;
        float warningHeight = hasMonsterWarning ? lineHeight + 2f * scale : 0f;
        float warningBlock = warningHeight > 0f ? gap + warningHeight : 0f;
        float itemBlock = itemCount > 0 ? gap + lineHeight + itemCount * lineHeight : 0f;

        float extra = padding * 2f + headerHeight + gap + warningBlock + itemBlock + legendHeight;
        float available = Mathf.Min(Screen.width - padding * 2f, Screen.height - extra - 4f);
        float size = Mathf.Min(available, overview ? 580f * scale : Mathf.Clamp(config.MapSize.Value, 120, 900) * scale);
        if (size < 32f) return;
        float panelWidth = size + padding * 2f;
        float panelHeight = size + extra;
        float panelX = overview ? (Screen.width - panelWidth) / 2f
            : Mathf.Max(0f, Screen.width - panelWidth - Mathf.Max(0f, config.OffsetX.Value * scale));
        float panelY = overview ? (Screen.height - panelHeight) / 2f
            : Mathf.Clamp(config.OffsetY.Value * scale, 0f, Screen.height - panelHeight);
        var panelRect = new Rect(panelX, panelY, panelWidth, panelHeight);
        float mapX = panelX + padding;
        float contentY = panelY + padding + headerHeight + gap;
        var headerRect = new Rect(mapX, panelY + padding, size - 42f * scale, headerHeight);
        var mapRect = new Rect(mapX, contentY, size, size);
        var view = new MapView(mapRect, map.MinX, map.MinZ, map.Span, playerPosition, config.ViewMeters.Value, overview);
        contentY += size;

        Rect warningRect = default;
        if (warningHeight > 0f)
        {
            contentY += gap;
            warningRect = new Rect(mapX, contentY, size, warningHeight);
            contentY += warningHeight;
        }

        Rect itemHeaderRect = default;
        float itemLinesStartY = 0f;
        if (itemCount > 0)
        {
            contentY += gap;
            itemHeaderRect = new Rect(mapX, contentY, size, lineHeight);
            contentY += lineHeight;
            itemLinesStartY = contentY;
            contentY += itemCount * lineHeight;
        }

        var legendRect = new Rect(mapX, contentY, size, legendHeight);
        Color previousColor = GUI.color;
        GUI.color = new Color(0.025f, 0.055f, 0.085f, overview ? 0.96f : 0.81f);
        GUI.DrawTexture(panelRect, Texture2D.whiteTexture);
        GUI.color = Color.white;
        view.DrawTexture(map);
        float px = view.X(playerPosition.x), py = view.Y(playerPosition.z);
        _occupied.Clear();
        _occupied.Add(new Rect(px - 13f * scale, py - 13f * scale, 26f * scale, 26f * scale));
        if (config.ShowDoorMarkers.Value) DrawDoors(map, view, scale, overview, playerPosition.y);
        if (config.ShowZoneLabels.Value) DrawZoneLabels(map, view, scale, overview);
        for (int j = 0; j < map.Trail.Count; j++)
        {
            Vector3 pos = map.Trail[j];
            if (!view.Project(pos.x, pos.z, out float tx, out float ty, 2f * scale)) continue;
            GUI.color = new Color(1f, 0.83f, 0.37f, 0.16f + 0.8f * j / map.Trail.Count);
            GUI.DrawTexture(new Rect(tx - scale, ty - scale, 2f * scale, 2f * scale), Texture2D.whiteTexture);
        }
        GUI.color = Color.white;

        if (config.ShowItems.Value && _itemMarkerTexture != null)
        {
            float itemMarkerSize = 12f * scale;
            for (int i = 0; i < itemTracker.Items.Count; i++)
            {
                if (!view.Project(itemTracker.Items[i].Position.x, itemTracker.Items[i].Position.z, out float itemX, out float itemY, 8f * scale)) continue;
                var itemMarkerRect = new Rect(itemX - itemMarkerSize * 0.5f, itemY - itemMarkerSize * 0.5f, itemMarkerSize, itemMarkerSize);
                GUI.DrawTexture(itemMarkerRect, _itemMarkerTexture, ScaleMode.ScaleToFit, true);
                if (_markerIndexStyle != null)
                {
                    var labelRect = new Rect(itemX + 4f * scale, itemY - 14f * scale, 22f * scale, 14f * scale);
                    GUI.Label(labelRect, (i + 1).ToString(), _markerIndexStyle);
                }
            }
        }

        if (config.ShowMonsters.Value && _monsterMarkerTexture != null)
        {
            float monsterMarkerSize = 18f * scale;
            foreach (var monster in monsterTracker.Monsters)
            {
                if (!monster.OnMapFloor) continue;
                if (!view.Project(monster.Position.x, monster.Position.z, out float monsterX, out float monsterY, 10f * scale)) continue;
                var monsterRect = new Rect(monsterX - monsterMarkerSize * 0.5f, monsterY - monsterMarkerSize * 0.5f, monsterMarkerSize, monsterMarkerSize);
                GUI.DrawTexture(monsterRect, _monsterMarkerTexture, ScaleMode.ScaleToFit, true);
            }
        }

        float markerSize = 21f * scale;
        var markerRect = new Rect(px - markerSize * 0.5f, py - markerSize * 0.5f, markerSize, markerSize);
        Matrix4x4 previousMatrix = GUI.matrix;
        GUIUtility.RotateAroundPivot(playerYaw, new Vector2(px, py));
        GUI.DrawTexture(markerRect, _markerTexture, ScaleMode.ScaleToFit, true);
        GUI.matrix = previousMatrix;
        GUI.color = previousColor;
        DrawMapBorder(mapRect, scale, hasMonsterWarning, monsterDanger);

        if (hasMonsterWarning && warningRect.height > 0f && _warningStyle != null)
        {
            Color warningBackground = monsterDanger
                ? new Color(0.78f, 0.06f, 0.06f, 0.78f)
                : new Color(0.78f, 0.42f, 0.06f, 0.66f);
            GUI.color = warningBackground;
            GUI.DrawTexture(warningRect, Texture2D.whiteTexture);
            GUI.color = previousColor;
            GUI.Label(warningRect, monsterTracker.WarningLine, _warningStyle);
        }

        if (itemCount > 0)
        {
            if (_itemHeaderStyle != null)
            {
                string itemHeaderText = config.ItemFilterEnabled.Value ? "Nearby items (filter ON)" : "Nearby items (filter OFF)";
                GUI.Label(itemHeaderRect, itemHeaderText, _itemHeaderStyle);
            }
            if (_itemStyle != null)
            {
                for (int i = 0; i < itemTracker.ItemLines.Count && i < itemCount; i++)
                {
                    var lineRect = new Rect(mapX, itemLinesStartY + i * lineHeight, size, lineHeight);
                    GUI.Label(lineRect, itemTracker.ItemLines[i], _itemStyle);
                }
            }
        }

        string status = map.Detailed ? "" : "  ·  简图";
        GUI.Label(headerRect, $"L{map.CurrentLevelIndex + 1}   {map.ZoneName}{status}", _headerStyle);
        GUI.Label(new Rect(headerRect.xMax, headerRect.y, 42f * scale, headerHeight), "N ↑", _compassStyle);
        if (legendHeight > 0f) DrawLegend(legendRect, scale);
    }

    private void DrawZoneLabels(MinimapMap map, MapView view, float scale, bool overview)
    {
        if (_zoneLabelStyle == null) return;
        int count = 0;
        foreach (MapZoneLabel label in map.CurrentLabels)
        {
            if (!overview && (label.Text == map.ZoneName || label.Text == "走廊")) continue;
            if (label.Text.Length == 0 || label.ZoneKey == "Default") continue;
            float x = view.X(label.AnchorX), y = view.Y(label.AnchorZ);
            float w = (label.Text.Length * 12f + 10f) * scale, h = 18f * scale;
            float dx = Mathf.Min(0.24f * (label.MaxX - label.MinX) * view.PixelsPerMeter, w * 0.8f);
            float dy = Mathf.Min(0.26f * (label.MaxZ - label.MinZ) * view.PixelsPerMeter, h * 1.35f);
            for (int n = 0; n < 5; n++)
            {
                float cx = x + (n == 3 ? -dx : n == 4 ? dx : 0f);
                float cy = y + (n == 1 ? -dy : n == 2 ? dy : 0f);
                Rect r = new Rect(cx - w / 2f, cy - h / 2f, w, h);
                if (r.x < view.Frame.x + scale || r.xMax > view.Frame.xMax - scale ||
                    r.y < view.Frame.y + scale || r.yMax > view.Frame.yMax - scale) continue;
                bool blocked = false;
                foreach (Rect other in _occupied)
                    if (other.Overlaps(r)) { blocked = true; break; }
                if (blocked) continue;
                _occupied.Add(new Rect(r.x - scale, r.y - scale, w + scale * 2f, h + scale * 2f));
                GUI.color = new Color(0.02f, 0.055f, 0.09f, 0.76f);
                GUI.DrawTexture(r, Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(r, label.Text, _zoneLabelStyle);
                count++;
                break;
            }
            if (!overview && count >= 3) break;
        }
    }

    private void DrawDoors(MinimapMap map, MapView view, float scale, bool overview, float playerY)
    {
        var doors = map.CurrentDoors;
        float pixelsPerMeter = view.PixelsPerMeter;
        Color previousColor = GUI.color;
        Matrix4x4 previousMatrix = GUI.matrix;
        // Draw in layers: openable (green), already-open (cyan), disabled
        // (grey), locked (red). Some upper rooms are stacked vertically and
        // their projected door ticks coincide; a red locked door must never be
        // hidden underneath an unlocked door from another sub-level.
        for (int pass = 0; pass < 4; pass++)
        {
            for (int i = 0; i < doors.Count; i++)
            {
                MapDoor door = doors[i];
                int tier = door.Locked ? 3 : (door.Disabled ? 2 : (door.Opened ? 1 : 0));
                if (tier != pass) continue;
                if (!overview && Mathf.Abs(door.Y - playerY) > 3.2f) continue;
                float length = Mathf.Clamp(door.Width * pixelsPerMeter, 4f * scale, 20f * scale);
                if (!view.Project(door.X, door.Z, out float cx, out float cy, length * 0.5f + 2f * scale)) continue;
                if (!overview || door.Locked)
                    _occupied.Add(new Rect(cx - length / 2f, cy - length / 2f, length, length));
                float angle = Mathf.Atan2(-door.RightZ, door.RightX) * Mathf.Rad2Deg;
                Color color;
                float thickness;
                if (tier == 3)
                {
                    color = LockedDoorColor;
                    thickness = 4.0f * scale;
                }
                else if (tier == 2)
                {
                    color = DisabledDoorColor;
                    thickness = 2.6f * scale;
                }
                else if (tier == 1)
                {
                    color = OpenedDoorColor;
                    thickness = 2.8f * scale;
                }
                else
                {
                    color = OpenableDoorColor;
                    thickness = 3.4f * scale;
                }

                thickness *= overview ? 0.75f : 0.85f;
                // Dark outline gives the small door dash contrast even on pale rooms.
                DrawRotatedBar(cx, cy, length + 2f * scale, thickness + 2.2f * scale, angle, new Color(0.02f, 0.04f, 0.07f, 0.92f));
                DrawRotatedBar(cx, cy, length, thickness, angle, color);
            }
        }
        GUI.matrix = previousMatrix;
        GUI.color = previousColor;
    }

    private static void DrawRotatedBar(float cx, float cy, float length, float thickness, float angle, Color color)
    {
        Matrix4x4 savedMatrix = GUI.matrix;
        Color savedColor = GUI.color;
        GUIUtility.RotateAroundPivot(angle, new Vector2(cx, cy));
        GUI.color = color;
        GUI.DrawTexture(new Rect(cx - length * 0.5f, cy - thickness * 0.5f, length, thickness), Texture2D.whiteTexture);
        GUI.matrix = savedMatrix;
        GUI.color = savedColor;
    }

    private void DrawLegend(Rect rect, float scale)
    {
        if (_legendStyle == null) return;
        float x = rect.x;
        float centerY = rect.y + rect.height * 0.5f;
        x = DrawLegendItem(x, centerY, rect, OpenableDoorColor, "可开启", scale);
        x = DrawLegendItem(x, centerY, rect, OpenedDoorColor, "已打开", scale);
        x = DrawLegendItem(x, centerY, rect, LockedDoorColor, "已上锁", scale);
        DrawLegendItem(x, centerY, rect, DisabledDoorColor, "未启用", scale);
    }

    private float DrawLegendItem(float x, float centerY, Rect rect, Color color, string text, float scale)
    {
        float swatchWidth = 17f * scale;
        float swatchHeight = 4f * scale;
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(new Rect(x, centerY - swatchHeight * 0.5f, swatchWidth, swatchHeight), Texture2D.whiteTexture);
        GUI.color = previous;
        float textX = x + swatchWidth + 5f * scale;
        _legendStyle!.normal.textColor = new Color(0.86f, 0.93f, 1f, 1f);
        GUI.Label(new Rect(textX, rect.y, 56f * scale, rect.height), text, _legendStyle);
        return textX + 56f * scale + 9f * scale;
    }

    private void EnsureStyles(MinimapUiFont uiFont)
    {
        if (_headerStyle != null) return;

        uiFont.Ensure();

        _headerStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            clipping = TextClipping.Clip,
            fontStyle = FontStyle.Bold,
            richText = false,
            wordWrap = false,
            alignment = TextAnchor.MiddleLeft,
        };
        _headerStyle.normal.textColor = new Color(0.87f, 0.96f, 1f, 1f);

        _compassStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            fontStyle = FontStyle.Bold,
            richText = false,
            alignment = TextAnchor.MiddleCenter,
        };
        _compassStyle.normal.textColor = new Color(0.95f, 0.98f, 1f, 1f);

        _warningStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            richText = false,
            wordWrap = false,
            clipping = TextClipping.Clip,
            alignment = TextAnchor.MiddleLeft,
        };
        _warningStyle.normal.textColor = Color.white;

        _itemHeaderStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            fontStyle = FontStyle.Bold,
            richText = false,
            wordWrap = false,
            clipping = TextClipping.Clip,
            alignment = TextAnchor.MiddleLeft,
        };
        _itemHeaderStyle.normal.textColor = new Color(0.70f, 0.86f, 0.96f, 0.95f);

        _itemStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            richText = false,
            wordWrap = false,
            clipping = TextClipping.Clip,
            alignment = TextAnchor.MiddleLeft,
        };
        _itemStyle.normal.textColor = new Color(0.92f, 0.96f, 1f, 1f);

        _markerIndexStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 10,
            fontStyle = FontStyle.Bold,
            richText = false,
            wordWrap = false,
            alignment = TextAnchor.UpperLeft,
        };
        _markerIndexStyle.normal.textColor = Color.white;

        _zoneLabelStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 16,
            fontStyle = FontStyle.Bold,
            richText = false,
            wordWrap = false,
            clipping = TextClipping.Overflow,
            alignment = TextAnchor.MiddleCenter,
        };
        _zoneLabelStyle.normal.textColor = Color.white;

        _legendStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            richText = false,
            wordWrap = false,
            clipping = TextClipping.Clip,
            alignment = TextAnchor.MiddleLeft,
        };
        _legendStyle.normal.textColor = new Color(0.86f, 0.93f, 1f, 1f);

        var resolvedFont = uiFont.ResolvedFont;
        if (resolvedFont != null)
        {
            _headerStyle.font = resolvedFont;

            _compassStyle.font = resolvedFont;
            _warningStyle.font = resolvedFont;
            _itemHeaderStyle.font = resolvedFont;
            _itemStyle.font = resolvedFont;
            _markerIndexStyle.font = resolvedFont;

            _zoneLabelStyle.font = resolvedFont;
            _legendStyle.font = resolvedFont;
        }
    }

    private void DrawMapBorder(Rect mapRect, float scale, bool hasMonsterWarning, bool monsterDanger)
    {
        Color previous = GUI.color;
        Color borderColor = hasMonsterWarning
            ? (monsterDanger ? new Color(1f, 0.18f, 0.18f, 0.95f) : new Color(1f, 0.62f, 0.2f, 0.9f))
            : new Color(0.48f, 0.78f, 0.95f, 0.55f);
        float thickness = hasMonsterWarning ? Mathf.Max(1.5f, 2f * scale) : 1f;
        GUI.color = borderColor;
        GUI.DrawTexture(new Rect(mapRect.x - thickness, mapRect.y - thickness, mapRect.width + thickness * 2f, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(mapRect.x - thickness, mapRect.yMax, mapRect.width + thickness * 2f, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(mapRect.x - thickness, mapRect.y - thickness, thickness, mapRect.height + thickness * 2f), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(mapRect.xMax, mapRect.y - thickness, thickness, mapRect.height + thickness * 2f), Texture2D.whiteTexture);
        GUI.color = previous;
    }

    private void EnsureEntityMarkerTextures()
    {
        if (_monsterMarkerTexture == null)
        {
            _monsterMarkerTexture = CreateDiamondTexture(18, new Color32(255, 70, 70, 255), new Color32(35, 4, 4, 255), "CryoKitMonsterMarker");
        }

        if (_itemMarkerTexture == null)
        {
            _itemMarkerTexture = CreateDiamondTexture(12, new Color32(110, 235, 255, 255), new Color32(4, 22, 32, 255), "CryoKitItemMarker");
        }
    }

    private static Texture2D CreateDiamondTexture(int size, Color32 fill, Color32 outline, string textureName)
    {
        var pixels = new Color32[size * size];
        float center = (size - 1) * 0.5f;
        float outer = center - 0.5f;
        float inner = outer - Mathf.Max(1.5f, size * 0.2f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float distance = Mathf.Abs(x - center) + Mathf.Abs(y - center);
                if (distance <= outer)
                {
                    pixels[y * size + x] = distance <= inner ? fill : outline;
                }
            }
        }

        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = textureName,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
        };
        texture.SetPixels32(pixels);
        texture.Apply(false, false);
        return texture;
    }

    private void EnsureMarkerTexture()
    {
        if (_markerTexture != null) return;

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

        _markerTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "CryoKitMinimapMarker",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
        };
        _markerTexture.SetPixels32(pixels);
        _markerTexture.Apply(false, false);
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
