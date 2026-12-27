using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace CryoKit.Minimap;

internal sealed class ItemOverlay
{
    private const float IconSize = 16f;
    private const float OutlineAlpha = 0.78f;

    private GUIStyle? _labelStyle;

    internal void Draw(MinimapModuleConfig config, List<ItemMarker> markers, MinimapUiFont font)
    {
        if (markers.Count == 0) return;

        var camera = Camera.main;
        if (camera == null) return;

        EnsureStyle(font);
        float scale = Mathf.Clamp(Screen.height / 1080f, 0.75f, 2f);
        _labelStyle!.fontSize = Mathf.Max(9, Mathf.RoundToInt(12f * scale));

        bool outlineEnabled = config.ItemOutlineEnabled.Value;
        bool iconEnabled = config.ItemIconEnabled.Value;
        bool nameEnabled = config.ItemNameEnabled.Value;
        bool distanceEnabled = config.ItemDistanceEnabled.Value;
        bool labelsEnabled = nameEnabled || distanceEnabled;
        int limit = Mathf.Clamp(config.ItemIndicatorMaxCount.Value, 1, 64);
        int count = Mathf.Min(limit, markers.Count);

        for (int i = 0; i < count; i++)
        {
            ItemMarker marker = markers[i];
            Vector3 screen = camera.WorldToScreenPoint(marker.WorldBounds.center);
            if (screen.z <= 0.05f) continue;

            float sx = screen.x;
            float sy = Screen.height - screen.y;
            if (sx < -40f || sx > Screen.width + 40f || sy < -40f || sy > Screen.height + 40f) continue;

            if (outlineEnabled)
            {
                DrawOutline(camera, marker.WorldBounds, scale);
            }

            if (!iconEnabled && !labelsEnabled) continue;

            float iconSize = IconSize * scale;
            if (iconEnabled)
            {
                DrawIcon(sx, sy, iconSize);
            }
            else if (labelsEnabled)
            {
                DrawAnchor(sx, sy, 3f * scale, new Color(0.48f, 0.86f, 1f, 0.85f));
            }

            if (!labelsEnabled) continue;

            string label = string.Empty;
            if (nameEnabled) label = marker.Name;
            if (distanceEnabled)
            {
                if (label.Length > 0) label += " ";
                label += marker.Distance.ToString("0.0", CultureInfo.InvariantCulture) + "m";
            }

            if (label.Length == 0) continue;

            Vector2 labelSize = _labelStyle.CalcSize(new GUIContent(label));
            float top = sy - labelSize.y;
            if (iconEnabled) top -= iconSize * 0.5f + 3f * scale;
            else top -= 4f * scale;

            var labelRect = new Rect(sx - labelSize.x * 0.5f, top, labelSize.x, labelSize.y);
            labelRect.x = Mathf.Clamp(labelRect.x, 4f * scale, Mathf.Max(4f * scale, Screen.width - labelRect.width - 4f * scale));
            labelRect.y = Mathf.Clamp(labelRect.y, 4f * scale, Mathf.Max(4f * scale, Screen.height - labelRect.height - 4f * scale));
            DrawLabel(labelRect, label);
        }
    }

    private void EnsureStyle(MinimapUiFont font)
    {
        if (_labelStyle != null) return;

        _labelStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            richText = false,
            wordWrap = false,
            clipping = TextClipping.Clip,
            alignment = TextAnchor.MiddleCenter,
        };
        _labelStyle.normal.textColor = Color.white;

        var resolvedFont = font.ResolvedFont;
        if (resolvedFont != null) _labelStyle.font = resolvedFont;
    }

    private static void DrawAnchor(float x, float y, float size, Color color)
    {
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(new Rect(x - size * 0.5f, y - size * 0.5f, size, size), Texture2D.whiteTexture);
        GUI.color = previous;
    }

    private static void DrawIcon(float x, float y, float size)
    {
        Color previousColor = GUI.color;
        Matrix4x4 previousMatrix = GUI.matrix;
        GUIUtility.RotateAroundPivot(45f, new Vector2(x, y));
        GUI.color = new Color(0f, 0f, 0f, 0.85f);
        GUI.DrawTexture(new Rect(x - size * 0.5f - 1.5f, y - size * 0.5f - 1.5f, size + 3f, size + 3f), Texture2D.whiteTexture);
        GUI.color = new Color(0.48f, 0.86f, 1f, 0.95f);
        GUI.DrawTexture(new Rect(x - size * 0.5f, y - size * 0.5f, size, size), Texture2D.whiteTexture);
        GUI.matrix = previousMatrix;
        GUI.color = previousColor;
    }

    private void DrawLabel(Rect rect, string label)
    {
        Color previous = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.85f);
        GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), label, _labelStyle);
        GUI.color = Color.white;
        GUI.Label(rect, label, _labelStyle);
        GUI.color = previous;
    }

    private static void DrawOutline(Camera camera, Bounds bounds, float scale)
    {
        if (!TryProjectBounds(camera, bounds, out Rect rect)) return;

        float minimum = 10f * scale;
        if (rect.width < minimum)
        {
            float centerX = rect.center.x;
            rect = new Rect(centerX - minimum * 0.5f, rect.y, minimum, rect.height);
        }

        if (rect.height < minimum)
        {
            float centerY = rect.center.y;
            rect = new Rect(rect.x, centerY - minimum * 0.5f, rect.width, minimum);
        }

        float thickness = Mathf.Max(1f, 1.5f * scale);
        Color previous = GUI.color;
        GUI.color = new Color(0.48f, 0.86f, 1f, OutlineAlpha);
        GUI.DrawTexture(new Rect(rect.xMin, rect.yMin, rect.width, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMin, rect.yMax - thickness, rect.width, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMin, rect.yMin, thickness, rect.height), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMax - thickness, rect.yMin, thickness, rect.height), Texture2D.whiteTexture);

        float tick = Mathf.Clamp(Mathf.Min(rect.width, rect.height) * 0.35f, 6f * scale, 14f * scale);
        GUI.color = new Color(0.72f, 0.95f, 1f, 0.95f);
        GUI.DrawTexture(new Rect(rect.xMin, rect.yMin, tick, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMin, rect.yMin, thickness, tick), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMax - tick, rect.yMin, tick, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMax - thickness, rect.yMin, thickness, tick), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMin, rect.yMax - thickness, tick, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMin, rect.yMax - tick, thickness, tick), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMax - tick, rect.yMax - thickness, tick, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMax - thickness, rect.yMax - tick, thickness, tick), Texture2D.whiteTexture);
        GUI.color = previous;
    }

    private static bool TryProjectBounds(Camera camera, Bounds bounds, out Rect rect)
    {
        rect = default;
        Vector3 min = bounds.min;
        Vector3 max = bounds.max;
        float minX = float.MaxValue;
        float minY = float.MaxValue;
        float maxX = float.MinValue;
        float maxY = float.MinValue;

        for (int xIndex = 0; xIndex < 2; xIndex++)
        {
            float x = xIndex == 0 ? min.x : max.x;
            for (int yIndex = 0; yIndex < 2; yIndex++)
            {
                float y = yIndex == 0 ? min.y : max.y;
                for (int zIndex = 0; zIndex < 2; zIndex++)
                {
                    float z = zIndex == 0 ? min.z : max.z;
                    Vector3 screen = camera.WorldToScreenPoint(new Vector3(x, y, z));
                    if (screen.z <= 0.05f) return false;

                    float screenX = screen.x;
                    float screenY = Screen.height - screen.y;
                    if (screenX < minX) minX = screenX;
                    if (screenX > maxX) maxX = screenX;
                    if (screenY < minY) minY = screenY;
                    if (screenY > maxY) maxY = screenY;
                }
            }
        }

        rect = Rect.MinMaxRect(minX, minY, maxX, maxY);
        return true;
    }
}
