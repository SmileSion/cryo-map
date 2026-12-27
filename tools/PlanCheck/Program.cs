// Run from CRYO root. Stand-ins exercise production projection and raster code without Unity.
using System;
using CryoKit.Minimap;
using UnityEngine;

var pixels = new Color32[FloorPlan.Size * FloorPlan.Size];
void Check(bool ok) { if (!ok) throw new InvalidOperationException("Plan check failed"); }

for (int i = 0; i < 2; i++)
{
    var p = new FloorPlan(0, 0, 0, "Station_Delta_7_AI", 2, i);
    Check(p.Detailed);
    p.Paint(pixels);
    int count = Array.FindAll(pixels, v => v.a != 0).Length;
    Check(count > 12500 && count < 400000);
    Vector3 player = i == 0 ? new(483.77f,455.15f) : new(434.31f,487.24f);
    int index = (int)((player.z-p.Z)*5)*FloorPlan.Size + (int)((player.x-p.X)*5);
    Check(pixels[index].a != 0);
    foreach (float scale in new[] {0.75f,1f,1440f/1080f,2f})
    foreach (bool overview in new[] {false,true})
    {
        float size = (overview ? 580 : 208)*scale;
        var frame = new Rect(900,100,size,size);
        var view = new MapView(frame,p.X,p.Z,p.Span,player,36,overview);
        Check(view.Project(player.x,player.z,out float px,out float py));
        if (!overview) Check(Math.Abs(px-frame.x-size/2)<0.01f && Math.Abs(py-frame.y-size/2)<0.01f);
        Check(view.X(player.x+1)>px && view.Y(player.z+1)<py);
        view.DrawTexture(new MinimapMap(p));
        var texture = GUI.draw;
        Check(!GUI.clipped && Math.Abs(px-frame.x-texture.x-(player.x-p.X)/p.Span*texture.width)<0.01f);
        Check(Math.Abs(py-frame.y-texture.y-(1-(player.z-p.Z)/p.Span)*texture.height)<0.01f);
    }
    Console.WriteLine($"L{i+1}: {count} cells, position, projection, texture alignment passed");
}
var fallback = new FloorPlan(0,0,768,"other",1,0);
fallback.AddRoom(1,1,1,20,20,new Color32(100,120,150,255));
fallback.AddRoom(1,20,1,30,20,new Color32(100,120,150,255));
fallback.Paint(pixels);
Check(!fallback.Detailed && pixels[768*10+20].a == 250 && pixels[768*10+30].a == 0);
Console.WriteLine("Fallback and internal seam check passed");

namespace BepInEx { static class Paths { public const string PluginPath = "BepInEx/plugins"; } }
namespace CryoKit.Common
{
    static class ModuleLog
    {
        public static void Info(string name,string msg) => Console.WriteLine(msg);
        public static void Warning(string name,string msg) => Console.WriteLine(msg);
    }
}
namespace CryoKit.Minimap
{
    class MinimapMap
    {
        public float MinX,MinZ,Span;
        public object Texture = new();
        public MinimapMap(FloorPlan p) => (MinX,MinZ,Span) = (p.X,p.Z,p.Span);
    }
}
namespace UnityEngine
{
    readonly record struct Vector3(float x,float z);
    readonly record struct Color32(byte r,byte g,byte b,byte a);
    readonly record struct Rect(float x,float y,float width,float height)
    {
        public float xMax => x+width;
        public float yMax => y+height;
    }
    enum ScaleMode { StretchToFill }
    static class GUI
    {
        public static Rect draw;
        public static bool clipped;
        public static void BeginClip(Rect r) => clipped=true;
        public static void EndClip() => clipped=false;
        public static void DrawTexture(Rect r,object t,ScaleMode m,bool b) => draw=r;
    }
}
