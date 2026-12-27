using System;
using UnityEngine;

namespace CryoKit.Minimap;

internal readonly struct MapView
{
    internal readonly Rect Frame;
    internal readonly float PixelsPerMeter;
    private readonly float _left, _top;

    internal MapView(Rect frame, float minX, float minZ, float span, Vector3 player, float meters, bool overview)
    {
        Frame = frame;
        float cx = player.x, cz = player.z;
        if (overview)
        {
            float x0 = Math.Min(minX, player.x - 4f), z0 = Math.Min(minZ, player.z - 4f);
            float x1 = Math.Max(minX + span, player.x + 4f), z1 = Math.Max(minZ + span, player.z + 4f);
            meters = Math.Max(x1 - x0, z1 - z0);
            cx = (x0 + x1) * 0.5f;
            cz = (z0 + z1) * 0.5f;
        }
        PixelsPerMeter = frame.width / meters;
        _left = cx - meters * 0.5f;
        _top = cz + meters * 0.5f;
    }

    internal float X(float x) => Frame.x + (x - _left) * PixelsPerMeter;
    internal float Y(float z) => Frame.y + (_top - z) * PixelsPerMeter;

    internal bool Project(float x, float z, out float sx, out float sy, float margin = 0f)
    {
        sx = X(x);
        sy = Y(z);
        return sx >= Frame.x + margin && sx <= Frame.xMax - margin
            && sy >= Frame.y + margin && sy <= Frame.yMax - margin;
    }

    // The interop assembly reconstructs DrawTextureWithTexCoords with an
    // incompatible boxed argument type. Use the game's regular DrawTexture.
    internal void DrawTexture(MinimapMap map)
    {
        float size = map.Span * PixelsPerMeter;
        var rect = new Rect(X(map.MinX) - Frame.x, Y(map.MinZ + map.Span) - Frame.y, size, size);
        GUI.BeginClip(Frame);
        try { GUI.DrawTexture(rect, map.Texture, ScaleMode.StretchToFill, true); }
        finally { GUI.EndClip(); }
    }
}
