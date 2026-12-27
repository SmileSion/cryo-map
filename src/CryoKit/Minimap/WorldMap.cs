using System;
using System.Collections.Generic;
using CryoKit.Common;
using Unity.Mathematics;
using UnityEngine;
using ValkoGames.Antarctic.Map;
using ValkoGames.Core;
using ValkoGames.Core.AI;
using ValkoGames.Core.AI.Vents;
using ValkoGames.Core.Interactions.Gateways;
using ValkoGames.Core.Map;

namespace CryoKit.Minimap;

internal sealed class WorldMap
{
    private const float LevelSpanMeters = 3.0f;
    private const float DoorRoomTolerance = 0.4f;
    private const int VentSplineSegments = 8;

    private readonly List<int> _roomHitsBuffer = new(4);
    private readonly Dictionary<int, int> _roomIndexByInstanceId = new();
    private bool _mapBoundsValid;
    private Vector3 _mapMin;
    private Vector3 _mapMax;

    internal string SceneName { get; private set; } = string.Empty;

    internal bool IsBuilt { get; private set; }

    internal readonly List<WorldRoom> Rooms = new();
    internal readonly List<WorldBox> Boxes = new();
    internal readonly List<WorldLevel> Levels = new();
    internal readonly List<WorldDoor> Doors = new();
    internal readonly List<WorldVentEdge> VentEdges = new();
    internal readonly List<WorldVentNode> VentNodes = new();
    internal readonly List<WorldPointMarker> TunnelEntrances = new();
    internal readonly List<WorldPointMarker> StairMarkers = new();
    internal readonly List<WorldPointMarker> ElevatorMarkers = new();

    internal int GatewayTotal { get; private set; }
    internal int DoorCount { get; private set; }
    internal int AirlockCount { get; private set; }
    internal int StairDoorCount { get; private set; }
    internal int ElevatorDoorCount { get; private set; }
    internal int VentGrateCount { get; private set; }
    internal int CubicleCount { get; private set; }
    internal int OtherDoorCount { get; private set; }
    internal int OverlapPairs { get; private set; }
    internal int UnresolvedDoors { get; private set; }
    internal int VentEndpointFailures { get; private set; }
    internal int VentUnresolvedRooms { get; private set; }
    internal int VentComponentCount { get; private set; }
    internal int VentManagerCount { get; private set; }
    internal string Summary { get; private set; } = string.Empty;

    internal void Reset()
    {
        SceneName = string.Empty;
        IsBuilt = false;
        Rooms.Clear();
        Boxes.Clear();
        Levels.Clear();
        Doors.Clear();
        VentEdges.Clear();
        VentNodes.Clear();
        TunnelEntrances.Clear();
        StairMarkers.Clear();
        ElevatorMarkers.Clear();
        _roomIndexByInstanceId.Clear();
        _mapBoundsValid = false;
        GatewayTotal = 0;
        DoorCount = 0;
        AirlockCount = 0;
        StairDoorCount = 0;
        ElevatorDoorCount = 0;
        VentGrateCount = 0;
        CubicleCount = 0;
        OtherDoorCount = 0;
        OverlapPairs = 0;
        UnresolvedDoors = 0;
        VentEndpointFailures = 0;
        VentUnresolvedRooms = 0;
        VentComponentCount = 0;
        VentManagerCount = 0;
        Summary = string.Empty;
    }

    internal bool Build(string sceneName)
    {
        Reset();
        SceneName = sceneName;

        RoomManager? roomManager = null;
        try { roomManager = LevelManager.Instance.RoomManager; }
        catch { }

        if (roomManager == null) return false;
        var rooms = roomManager.Rooms;
        if (rooms == null || rooms.Length == 0) return false;

        MapZonesManager? zoneManager = null;
        try { MapZonesManager.TryGetInstance(out zoneManager); }
        catch { zoneManager = null; }

        var watch = System.Diagnostics.Stopwatch.StartNew();
        CollectRooms(rooms, zoneManager);
        ComputeMapBounds();
        long roomsMs = watch.ElapsedMilliseconds;

        var partWatch = System.Diagnostics.Stopwatch.StartNew();
        BuildLevels();
        long levelsMs = partWatch.ElapsedMilliseconds;

        partWatch.Restart();
        CollectDoorsAndStairs();
        long doorsMs = partWatch.ElapsedMilliseconds;

        partWatch.Restart();
        CollectVents(zoneManager);
        long ventsMs = partWatch.ElapsedMilliseconds;

        partWatch.Restart();
        CollectTunnelEntrances(zoneManager);
        long tunnelsMs = partWatch.ElapsedMilliseconds;

        partWatch.Restart();
        OverlapPairs = CountOverlaps();
        long overlapsMs = partWatch.ElapsedMilliseconds;

        IsBuilt = true;
        watch.Stop();
        Summary =
            $"scene={sceneName} rooms={Rooms.Count} boxes={Boxes.Count} levels={Levels.Count} " +
            $"gateways={GatewayTotal} doors={DoorCount} airlocks={AirlockCount} stairDoors={StairDoorCount} " +
            $"elevatorDoors={ElevatorDoorCount} ventGrates={VentGrateCount} cubicles={CubicleCount} otherDoors={OtherDoorCount} " +
            $"stairs={StairMarkers.Count} elevators={ElevatorMarkers.Count} vents={VentEdges.Count} ventNodes={VentNodes.Count} " +
            $"ventComponents={VentComponentCount} ventManager={VentManagerCount} tunnelEntrances={TunnelEntrances.Count} " +
            $"overlaps={OverlapPairs} unresolvedDoors={UnresolvedDoors} ventEndpointFailures={VentEndpointFailures} " +
            $"ventUnresolvedRooms={VentUnresolvedRooms} buildMs={watch.Elapsed.TotalMilliseconds:0.0} " +
            $"parts(ms)=rooms:{roomsMs + levelsMs},doors:{doorsMs},vents:{ventsMs},tunnels:{tunnelsMs},overlaps:{overlapsMs}";
        ModuleLog.Info("Minimap", "3D map built: " + Summary);
        return true;
    }

    internal int FindLevelIndex(float y, float tolerance)
    {
        if (Levels.Count == 0) return -1;

        int best = -1;
        float bestRangeDistance = float.MaxValue;
        float bestRepresentativeDistance = float.MaxValue;
        for (int i = 0; i < Levels.Count; i++)
        {
            WorldLevel level = Levels[i];
            float rangeDistance = y < level.MinY ? level.MinY - y : (y > level.MaxY ? y - level.MaxY : 0f);
            if (rangeDistance > tolerance + 0.5f) continue;
            float representativeDistance = Mathf.Abs(y - level.RepresentativeY);
            if (best < 0 || rangeDistance < bestRangeDistance - 0.001f
                || (Mathf.Abs(rangeDistance - bestRangeDistance) <= 0.001f && representativeDistance < bestRepresentativeDistance))
            {
                best = i;
                bestRangeDistance = rangeDistance;
                bestRepresentativeDistance = representativeDistance;
            }
        }

        if (best >= 0) return best;

        float nearest = float.MaxValue;
        for (int i = 0; i < Levels.Count; i++)
        {
            float distance = Mathf.Abs(y - Levels[i].RepresentativeY);
            if (distance < nearest)
            {
                nearest = distance;
                best = i;
            }
        }

        return best;
    }

    internal int FindRoomIndex(Vector3 position, float tolerance)
    {
        for (int r = 0; r < Rooms.Count; r++)
        {
            WorldRoom room = Rooms[r];
            for (int b = 0; b < room.BoxIndices.Count; b++)
            {
                Bounds bounds = Boxes[room.BoxIndices[b]].Bounds;
                if (position.x >= bounds.min.x - tolerance && position.x <= bounds.max.x + tolerance
                    && position.y >= bounds.min.y - tolerance && position.y <= bounds.max.y + tolerance
                    && position.z >= bounds.min.z - tolerance && position.z <= bounds.max.z + tolerance)
                {
                    return r;
                }
            }
        }

        return -1;
    }

    internal bool IsInsideMapBounds(Vector3 position, float margin)
    {
        if (!_mapBoundsValid) return false;
        return position.x >= _mapMin.x - margin && position.x <= _mapMax.x + margin
               && position.y >= _mapMin.y - margin && position.y <= _mapMax.y + margin
               && position.z >= _mapMin.z - margin && position.z <= _mapMax.z + margin;
    }

    private void ComputeMapBounds()
    {
        if (Boxes.Count == 0)
        {
            _mapBoundsValid = false;
            return;
        }

        Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        for (int i = 0; i < Boxes.Count; i++)
        {
            Bounds bounds = Boxes[i].Bounds;
            min = Vector3.Min(min, bounds.min);
            max = Vector3.Max(max, bounds.max);
        }

        _mapMin = min;
        _mapMax = max;
        _mapBoundsValid = true;
    }

    private void CollectRooms(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<RoomController> rooms, MapZonesManager? zoneManager)
    {
        for (int i = 0; i < rooms.Length; i++)
        {
            RoomController? room = rooms[i];
            if (room == null) continue;

            var worldRoom = new WorldRoom
            {
                InstanceId = room.GetInstanceID(),
                Index = room.Index,
                Name = room.name,
                Path = GetPath(room.transform, 7),
                Center = room.BoundsCenter,
                LevelIndex = 0,
            };

            if (zoneManager != null)
            {
                try
                {
                    if (zoneManager.TryGetZoneAtPosition(worldRoom.Center, out MapZone zone) && zone != null)
                    {
                        worldRoom.ZoneLabel = CleanZoneName(zone.ZoneTypeFlag.ToString());
                        worldRoom.ZoneName = zone.name;
                    }
                }
                catch
                {
                    // Leave the zone label empty when positional lookup is unavailable.
                }
            }

            worldRoom.IsStairwell = worldRoom.ZoneLabel.IndexOf("Stairwell", StringComparison.OrdinalIgnoreCase) >= 0
                                    || worldRoom.Path.IndexOf("stairwell", StringComparison.OrdinalIgnoreCase) >= 0;

            int roomIndex = Rooms.Count;
            Rooms.Add(worldRoom);
            _roomIndexByInstanceId[worldRoom.InstanceId] = roomIndex;

            var boundsList = room.Bounds;
            if (boundsList != null)
            {
                for (int b = 0; b < boundsList.Count; b++)
                {
                    var box = boundsList[b];
                    if (box == null) continue;
                    Bounds worldBounds = box.worldSpaceBounds;
                    if (worldBounds.size.x <= 0f || worldBounds.size.y <= 0f || worldBounds.size.z <= 0f) continue;
                    int boxIndex = Boxes.Count;
                    Boxes.Add(new WorldBox
                    {
                        Bounds = worldBounds,
                        RoomIndex = roomIndex,
                        LevelIndex = 0,
                    });
                    worldRoom.BoxIndices.Add(boxIndex);
                }
            }

            var neighbours = room.NeighbourRooms;
            if (neighbours != null)
            {
                for (int n = 0; n < neighbours.Count; n++)
                {
                    var neighbour = neighbours[n];
                    if (neighbour == null) continue;
                    try
                    {
                        var other = neighbour.RoomController;
                        if (other != null) worldRoom.NeighbourIds.Add(other.GetInstanceID());
                    }
                    catch
                    {
                        // Ignore a neighbour whose room reference is not readable.
                    }
                }
            }
        }
    }

    private void BuildLevels()
    {
        if (Boxes.Count == 0) return;

        var bottomCounts = new SortedDictionary<int, int>();
        for (int i = 0; i < Boxes.Count; i++)
        {
            int key = Mathf.RoundToInt(Boxes[i].Bounds.min.y * 10f);
            bottomCounts.TryGetValue(key, out int count);
            bottomCounts[key] = count + 1;
        }

        var keyToLevel = new Dictionary<int, int>();
        var keys = new List<int>(bottomCounts.Keys);
        int index = 0;
        while (index < keys.Count)
        {
            int start = index;
            int bestKey = keys[index];
            int bestCount = bottomCounts[bestKey];
            float minY = keys[index] / 10f;
            float maxY = minY;
            index++;
            while (index < keys.Count && keys[index] / 10f - minY <= LevelSpanMeters)
            {
                int key = keys[index];
                int count = bottomCounts[key];
                if (count > bestCount)
                {
                    bestCount = count;
                    bestKey = key;
                }
                maxY = key / 10f;
                index++;
            }

            var level = new WorldLevel
            {
                Index = Levels.Count,
                MinY = minY,
                MaxY = maxY,
                RepresentativeY = bestKey / 10f,
                BoxCount = 0,
                RoomCount = 0,
            };
            Levels.Add(level);
            for (int k = start; k < index; k++) keyToLevel[keys[k]] = level.Index;
        }

        for (int i = 0; i < Boxes.Count; i++)
        {
            int key = Mathf.RoundToInt(Boxes[i].Bounds.min.y * 10f);
            WorldBox box = Boxes[i];
            box.LevelIndex = keyToLevel[key];
            Levels[box.LevelIndex].BoxCount++;
        }

        for (int r = 0; r < Rooms.Count; r++)
        {
            WorldRoom room = Rooms[r];
            if (room.BoxIndices.Count == 0) continue;
            var counts = new Dictionary<int, int>();
            int bestLevel = 0;
            int bestCount = -1;
            for (int b = 0; b < room.BoxIndices.Count; b++)
            {
                int level = Boxes[room.BoxIndices[b]].LevelIndex;
                counts.TryGetValue(level, out int count);
                counts[level] = count + 1;
                if (count + 1 > bestCount)
                {
                    bestCount = count + 1;
                    bestLevel = level;
                }
            }

            room.LevelIndex = bestLevel;
            Levels[bestLevel].RoomCount++;
        }
    }

    private void CollectDoorsAndStairs()
    {
        InteractableGateway[] gateways = UnityEngine.Object.FindObjectsByType<InteractableGateway>(
            FindObjectsInactive.Exclude,
            FindObjectsSortMode.None);
        if (gateways != null)
        {
            for (int i = 0; i < gateways.Length; i++)
            {
                InteractableGateway? gateway = gateways[i];
                if (gateway == null) continue;

                string path = GetPath(gateway.transform, 8);
                DoorKind kind = ClassifyGateway(path);
                GatewayTotal++;
                switch (kind)
                {
                    case DoorKind.Door: DoorCount++; break;
                    case DoorKind.Airlock: AirlockCount++; break;
                    case DoorKind.Stairwell: StairDoorCount++; break;
                    case DoorKind.Elevator: ElevatorDoorCount++; break;
                    case DoorKind.VentGrate: VentGrateCount++; break;
                    case DoorKind.Cubicle: CubicleCount++; break;
                    default: OtherDoorCount++; break;
                }

                Vector3 position = gateway.transform.position;
                float width = 0f;
                try
                {
                    var colliders = gateway.interactableColliders;
                    if (colliders != null && colliders.Length > 0 && colliders[0] != null)
                    {
                        Bounds bounds = colliders[0].bounds;
                        width = Mathf.Max(bounds.size.x, bounds.size.z);
                    }
                }
                catch
                {
                    // Keep width at zero when collider bounds are not available.
                }

                _roomHitsBuffer.Clear();
                FindRoomsAt(position, DoorRoomTolerance, _roomHitsBuffer);
                if (_roomHitsBuffer.Count == 0) UnresolvedDoors++;
                int roomA = _roomHitsBuffer.Count > 0 ? _roomHitsBuffer[0] : -1;
                int roomB = _roomHitsBuffer.Count > 1 ? _roomHitsBuffer[1] : -1;
                Doors.Add(new WorldDoor
                {
                    Position = position,
                    Forward = gateway.transform.forward,
                    Width = width,
                    Kind = kind,
                    RoomA = roomA,
                    RoomB = roomB,
                });

                if (kind == DoorKind.Stairwell) AddMarker(StairMarkers, position, "Stairs");
                if (kind == DoorKind.Elevator) AddMarker(ElevatorMarkers, position, "Elevator");
            }
        }

        for (int r = 0; r < Rooms.Count; r++)
        {
            WorldRoom room = Rooms[r];
            if (room.IsStairwell) AddMarker(StairMarkers, room.Center, "Stairs");
        }

    }

    private void CollectVents(MapZonesManager? zoneManager)
    {
        AIManager? aiManager = null;
        try { aiManager = LevelManager.Instance.AIManager; }
        catch { }

        AIVentManager? ventManager = aiManager != null ? aiManager.AIVentManager : null;
        var vents = ventManager != null ? ventManager.Vents : null;
        VentManagerCount = vents != null ? vents.Count : -1;

        AIVentEntrance[] activeEntrances = UnityEngine.Object.FindObjectsByType<AIVentEntrance>(
            FindObjectsInactive.Exclude,
            FindObjectsSortMode.None);

        AIVent[] activeVents = UnityEngine.Object.FindObjectsByType<AIVent>(
            FindObjectsInactive.Exclude,
            FindObjectsSortMode.None);
        VentComponentCount = activeVents != null ? activeVents.Length : 0;

        var entranceRoomByInstanceId = new Dictionary<int, int>();
        if (vents != null)
        {
            for (int i = 0; i < vents.Count; i++)
            {
                AIVent? vent = vents[i];
                if (vent == null) continue;

                AIVentEntrance? entranceA = null;
                AIVentEntrance? entranceB = null;
                RoomController? roomA = null;
                RoomController? roomB = null;
                try { entranceA = vent.EntranceA; } catch { }
                try { entranceB = vent.EntranceB; } catch { }
                try { roomA = vent.ConnectedRoomA; } catch { }
                try { roomB = vent.ConnectedRoomB; } catch { }

                int roomAIndex = roomA != null ? ResolveRoomIndex(roomA.GetInstanceID()) : -1;
                int roomBIndex = roomB != null ? ResolveRoomIndex(roomB.GetInstanceID()) : -1;
                if (roomAIndex < 0 && roomBIndex < 0) VentUnresolvedRooms++;

                if (entranceA != null) entranceRoomByInstanceId[entranceA.GetInstanceID()] = roomAIndex;
                if (entranceB != null) entranceRoomByInstanceId[entranceB.GetInstanceID()] = roomBIndex;

                var points = new List<Vector3>(VentSplineSegments + 1);
                bool endpointsValid = false;
                try
                {
                    var spline = vent.splineContainer;
                    if (spline != null)
                    {
                        for (int s = 0; s <= VentSplineSegments; s++)
                        {
                            float3 p = spline.EvaluatePosition(s / (float)VentSplineSegments);
                            points.Add(new Vector3(p.x, p.y, p.z));
                        }

                        Vector3 entranceAPoint = GetVentEntrancePoint(entranceA);
                        Vector3 entranceBPoint = GetVentEntrancePoint(entranceB);
                        bool forward = PointsMatch(points[0], entranceAPoint)
                                       && PointsMatch(points[points.Count - 1], entranceBPoint);
                        bool reverse = PointsMatch(points[0], entranceBPoint)
                                       && PointsMatch(points[points.Count - 1], entranceAPoint);
                        endpointsValid = forward || reverse;
                        if (!endpointsValid)
                        {
                            ModuleLog.Warning(
                                "Minimap",
                                $"Vent endpoint mismatch: vent='{vent.name}' startA={VentDistance(points[0], entranceAPoint):0.00} " +
                                $"endB={VentDistance(points[points.Count - 1], entranceBPoint):0.00} " +
                                $"startB={VentDistance(points[0], entranceBPoint):0.00} endA={VentDistance(points[points.Count - 1], entranceAPoint):0.00}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    endpointsValid = false;
                    ModuleLog.Warning("Minimap", $"Vent spline evaluation failed: vent='{vent.name}': {ex.Message}");
                }

                if (!endpointsValid) VentEndpointFailures++;
                VentEdges.Add(new WorldVentEdge
                {
                    Name = vent.name,
                    Points = points,
                    RoomA = roomAIndex,
                    RoomB = roomBIndex,
                    EndpointsValid = endpointsValid,
                });
            }
        }

        if (activeEntrances != null)
        {
            for (int i = 0; i < activeEntrances.Length; i++)
            {
                AIVentEntrance? entrance = activeEntrances[i];
                if (entrance == null) continue;
                Vector3 nav = entrance.transform.position;
                Vector3 inVent = entrance.transform.position;
                try { if (entrance.PointOnNavMesh != null) nav = entrance.PointOnNavMesh.position; } catch { }
                try { if (entrance.PointInVent != null) inVent = entrance.PointInVent.position; } catch { }

                int roomIndex;
                if (!entranceRoomByInstanceId.TryGetValue(entrance.GetInstanceID(), out roomIndex) || roomIndex < 0)
                {
                    roomIndex = FindRoomIndex(nav, 0.7f);
                }

                string zoneLabel = ResolveZoneLabel(zoneManager, nav);
                VentNodes.Add(new WorldVentNode
                {
                    Name = entrance.name,
                    NavPosition = nav,
                    InVentPosition = inVent,
                    RoomIndex = roomIndex,
                    ZoneLabel = zoneLabel,
                });
            }
        }
    }

    private void CollectTunnelEntrances(MapZonesManager? zoneManager)
    {
        MaintenanceTunnelEntrance[] entrances = UnityEngine.Object.FindObjectsByType<MaintenanceTunnelEntrance>(
            FindObjectsInactive.Exclude,
            FindObjectsSortMode.None);
        if (entrances == null) return;
        for (int i = 0; i < entrances.Length; i++)
        {
            MaintenanceTunnelEntrance? entrance = entrances[i];
            if (entrance == null) continue;
            Vector3 position = entrance.transform.position;
            bool opened = false;
            try { opened = entrance.IsOpened(); } catch { }
            TunnelEntrances.Add(new WorldPointMarker
            {
                Position = position,
                Label = opened ? "Tunnel open" : "Tunnel",
            });
        }
    }

    private int CountOverlaps()
    {
        int overlaps = 0;
        for (int i = 0; i < Boxes.Count; i++)
        {
            WorldBox a = Boxes[i];
            for (int j = i + 1; j < Boxes.Count; j++)
            {
                WorldBox b = Boxes[j];
                if (a.RoomIndex == b.RoomIndex || a.LevelIndex != b.LevelIndex) continue;
                Bounds ba = a.Bounds;
                Bounds bb = b.Bounds;
                float overlapY = Mathf.Min(ba.max.y, bb.max.y) - Mathf.Max(ba.min.y, bb.min.y);
                if (overlapY <= 0.2f) continue;
                float overlapX = Mathf.Min(ba.max.x, bb.max.x) - Mathf.Max(ba.min.x, bb.min.x);
                float overlapZ = Mathf.Min(ba.max.z, bb.max.z) - Mathf.Max(ba.min.z, bb.min.z);
                if (overlapX > 0f && overlapZ > 0f && overlapX * overlapZ > 0.5f) overlaps++;
            }
        }

        return overlaps;
    }

    private void FindRoomsAt(Vector3 position, float tolerance, List<int> hits)
    {
        for (int r = 0; r < Rooms.Count; r++)
        {
            WorldRoom room = Rooms[r];
            for (int b = 0; b < room.BoxIndices.Count; b++)
            {
                Bounds bounds = Boxes[room.BoxIndices[b]].Bounds;
                if (position.x >= bounds.min.x - tolerance && position.x <= bounds.max.x + tolerance
                    && position.y >= bounds.min.y - tolerance && position.y <= bounds.max.y + tolerance
                    && position.z >= bounds.min.z - tolerance && position.z <= bounds.max.z + tolerance)
                {
                    hits.Add(r);
                    break;
                }
            }
        }
    }

    private int ResolveRoomIndex(int roomInstanceId)
    {
        return _roomIndexByInstanceId.TryGetValue(roomInstanceId, out int index) ? index : -1;
    }

    private static Vector3 GetVentEntrancePoint(AIVentEntrance? entrance)
    {
        if (entrance == null) return new Vector3(float.NaN, float.NaN, float.NaN);
        try
        {
            if (entrance.PointInVent != null) return entrance.PointInVent.position;
            return entrance.transform.position;
        }
        catch
        {
            return new Vector3(float.NaN, float.NaN, float.NaN);
        }
    }

    private static bool PointsMatch(Vector3 a, Vector3 b)
    {
        if (float.IsNaN(a.x) || float.IsNaN(b.x)) return false;
        return Vector3.Distance(a, b) <= 0.25f;
    }

    private static float VentDistance(Vector3 a, Vector3 b)
    {
        if (float.IsNaN(a.x) || float.IsNaN(b.x)) return float.MaxValue;
        return Vector3.Distance(a, b);
    }

    private static string ResolveZoneLabel(MapZonesManager? zoneManager, Vector3 position)
    {
        if (zoneManager == null) return string.Empty;
        try
        {
            if (zoneManager.TryGetZoneAtPosition(position, out MapZone zone) && zone != null)
            {
                return CleanZoneName(zone.ZoneTypeFlag.ToString());
            }
        }
        catch
        {
            // Ignore a failed zone lookup.
        }

        return string.Empty;
    }

    private static string CleanZoneName(string value)
    {
        string text = value.Trim();
        if (text.Length >= 2 && text[0] == '[' && text[text.Length - 1] == ']')
        {
            text = text.Substring(1, text.Length - 2);
        }

        return text;
    }

    private static DoorKind ClassifyGateway(string path)
    {
        if (path.IndexOf("toiletcubicle", StringComparison.OrdinalIgnoreCase) >= 0) return DoorKind.Cubicle;
        if (path.IndexOf("louvervent", StringComparison.OrdinalIgnoreCase) >= 0) return DoorKind.VentGrate;
        if (path.IndexOf("elevator", StringComparison.OrdinalIgnoreCase) >= 0) return DoorKind.Elevator;
        if (path.IndexOf("airlock", StringComparison.OrdinalIgnoreCase) >= 0) return DoorKind.Airlock;
        if (path.IndexOf("stairwell", StringComparison.OrdinalIgnoreCase) >= 0
            || path.IndexOf("stair", StringComparison.OrdinalIgnoreCase) >= 0) return DoorKind.Stairwell;
        if (path.IndexOf("door", StringComparison.OrdinalIgnoreCase) >= 0) return DoorKind.Door;
        return DoorKind.Other;
    }

    private static void AddMarker(List<WorldPointMarker> markers, Vector3 position, string label)
    {
        for (int i = 0; i < markers.Count; i++)
        {
            Vector3 other = markers[i].Position;
            if (Mathf.Abs(other.x - position.x) <= 0.75f && Mathf.Abs(other.y - position.y) <= 1.5f
                && Mathf.Abs(other.z - position.z) <= 0.75f)
            {
                return;
            }
        }

        markers.Add(new WorldPointMarker { Position = position, Label = label });
    }

    private static string GetPath(Transform transform, int maxDepth)
    {
        string path = transform.name;
        Transform? parent = transform.parent;
        int depth = 0;
        while (parent != null && depth < maxDepth)
        {
            path = parent.name + "/" + path;
            parent = parent.parent;
            depth++;
        }

        return path;
    }
}

internal sealed class WorldRoom
{
    public int InstanceId;
    public int Index;
    public string Name = string.Empty;
    public string Path = string.Empty;
    public string ZoneLabel = string.Empty;
    public string ZoneName = string.Empty;
    public Vector3 Center;
    public int LevelIndex;
    public bool IsStairwell;
    public readonly List<int> BoxIndices = new(4);
    public readonly List<int> NeighbourIds = new(4);
}

internal sealed class WorldBox
{
    public Bounds Bounds;
    public int RoomIndex;
    public int LevelIndex;
}

internal sealed class WorldLevel
{
    public int Index;
    public float MinY;
    public float MaxY;
    public float RepresentativeY;
    public int BoxCount;
    public int RoomCount;
}

internal sealed class WorldDoor
{
    public Vector3 Position;
    public Vector3 Forward;
    public float Width;
    public DoorKind Kind;
    public int RoomA;
    public int RoomB;
}

internal sealed class WorldVentEdge
{
    public string Name = string.Empty;
    public List<Vector3> Points = new();
    public int RoomA;
    public int RoomB;
    public bool EndpointsValid;
}

internal sealed class WorldVentNode
{
    public string Name = string.Empty;
    public Vector3 NavPosition;
    public Vector3 InVentPosition;
    public int RoomIndex;
    public string ZoneLabel = string.Empty;
}

internal sealed class WorldPointMarker
{
    public Vector3 Position;
    public string Label = string.Empty;
}

internal enum DoorKind
{
    Door,
    Airlock,
    Stairwell,
    Elevator,
    VentGrate,
    Cubicle,
    Other,
}
