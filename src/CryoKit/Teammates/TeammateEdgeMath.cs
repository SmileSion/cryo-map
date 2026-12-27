using System;

namespace CryoKit.Teammates;

internal static class TeammateEdgeMath
{
    // localX/localY are camera-local coordinates (x right, y up). The screen uses
    // top-left origin, so the returned y is already in IMGUI coordinates.
    internal static void ComputeEdge(
        float localX,
        float localY,
        float screenWidth,
        float screenHeight,
        float margin,
        out float x,
        out float y,
        out float angleDegrees)
    {
        double dx = localX;
        double dy = -localY;
        double length = Math.Sqrt(dx * dx + dy * dy);
        if (length < 0.0001)
        {
            dx = 0.0;
            dy = 1.0;
            length = 1.0;
        }

        dx /= length;
        dy /= length;

        double centerX = screenWidth * 0.5;
        double centerY = screenHeight * 0.5;
        double halfWidth = Math.Max(1.0, centerX - margin);
        double halfHeight = Math.Max(1.0, centerY - margin);
        double tx = halfWidth / Math.Max(Math.Abs(dx), 0.0001);
        double ty = halfHeight / Math.Max(Math.Abs(dy), 0.0001);
        double t = Math.Min(tx, ty);

        x = (float)(centerX + dx * t);
        y = (float)(centerY + dy * t);
        angleDegrees = (float)(Math.Atan2(dx, -dy) * 180.0 / Math.PI);
    }
}
