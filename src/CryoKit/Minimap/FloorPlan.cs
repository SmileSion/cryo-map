using System;
using System.IO;
using System.IO.Compression;
using CryoKit.Common;
using UnityEngine;

namespace CryoKit.Minimap;

// The optional local survey contains only occupancy flags on a 20 cm grid.
// It is generated outside Unity. The plugin never calls navigation APIs.
internal sealed class FloorPlan
{
    internal const int Size = 768;
    private readonly int[] _rooms = new int[Size * Size];
    private readonly Color32[] _tints = new Color32[Size * Size];
    private readonly byte[]? _survey;
    private readonly int _mask;
    private readonly float _step;
    internal readonly float X, Z, Span;
    internal bool Detailed => _survey != null;

    internal FloorPlan(float x, float z, float span, string scene, int levels, int index)
    {
        if (scene == "Station_Delta_7_AI" && levels == 2)
        {
            _mask = 1 << index;
            try
            {
                string path = Path.Combine(BepInEx.Paths.PluginPath, "CryoAtlas", "Delta7.plan.gz");
                using var file = File.OpenRead(path);
                using var gzip = new GZipStream(file, CompressionMode.Decompress);
                using var reader = new BinaryReader(gzip);
                if (reader.ReadUInt32() != 0x31344143) throw new InvalidDataException("Unknown plan version.");
                byte[] cells = reader.ReadBytes(Size * Size);
                if (cells.Length != Size * Size || gzip.ReadByte() >= 0)
                    throw new InvalidDataException("Invalid plan length.");
                _survey = cells;
                ModuleLog.Info("Minimap", $"Delta-7 L{index+1} local floor plan loaded.");
            }
            catch (Exception ex)
            {
                ModuleLog.Warning("Minimap", "Using room outlines: " + ex.Message);
            }
        }
        X = Detailed ? 397f : x;
        Z = Detailed ? 451f : z;
        Span = Detailed ? Size * 0.2f : span;
        _step = Span / Size;
    }

    internal void AddRoom(int room, float minX, float minZ, float maxX, float maxZ, Color32 tint)
    {
        int x0 = Math.Clamp((int)Math.Round((minX - X) / _step), 0, Size);
        int z0 = Math.Clamp((int)Math.Round((minZ - Z) / _step), 0, Size);
        int x1 = Math.Clamp((int)Math.Round((maxX - X) / _step), 0, Size);
        int z1 = Math.Clamp((int)Math.Round((maxZ - Z) / _step), 0, Size);
        var floorColor = new Color32((byte)(20 + tint.r * 0.37f),
            (byte)(42 + tint.g * 0.36f), (byte)(56 + tint.b * 0.35f), 250);
        for (int z = z0; z < z1; z++)
        {
            Array.Fill(_rooms, room, z * Size + x0, x1 - x0);
            Array.Fill(_tints, floorColor, z * Size + x0, x1 - x0);
        }
    }

    internal void Paint(Color32[] pixels)
    {
        Array.Clear(pixels);
        var outline = new Color32(176, 210, 223, 255);
        var exterior = new Color32(49, 76, 92, 239);
        var stair = new Color32(198, 140, 74, 255);
        for (int i = Size; i < pixels.Length - Size; i++)
        {
            int room = _rooms[i];
            if (_survey == null)
            {
                if (room == 0) continue;
                bool boundary = _rooms[i - 1] != room || _rooms[i + 1] != room ||
                                _rooms[i - Size] != room || _rooms[i + Size] != room;
                pixels[i] = boundary ? outline : _tints[i];
                continue;
            }
            if ((_survey[i] & _mask) == 0) continue;
            bool edge = (_survey[i - 1] & _survey[i + 1] & _survey[i - Size] & _survey[i + Size] & _mask) == 0;
            pixels[i] = edge ? outline : (_survey[i] & 4) != 0 ? stair : room == 0 ? exterior : _tints[i];
        }
    }
}
