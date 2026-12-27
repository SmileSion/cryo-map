using System;
using System.Collections.Generic;
using CryoKit.Common;
using UnityEngine;
using ValkoGames.Antarctic.Interatables;
using ValkoGames.Antarctic.Map;
using ValkoGames.Antarctic.Players;
using ValkoGames.Core;
using ValkoGames.Core.Interactions.Gateways;
using ValkoGames.Core.Map;

namespace CryoKit.Minimap;

internal enum MapRefreshResult
{
    Unavailable,
    Kept,
    Unchanged,
    Rebuilt,
}

internal sealed class MinimapMap
{
    private const int MapTextureSize = FloorPlan.Size;
    private readonly Dictionary<int, FloorPlan> _plans = new();
    private FloorPlan _plan = null!;
    internal bool Detailed => _plan.Detailed;
    internal string ZoneName { get; private set; } = string.Empty;
    internal readonly List<Vector3> Trail = new(36);

    private readonly List<MapRect> _frameRects = new(128);
    private readonly List<MapFloorLevel> _levels = new(4);
    private readonly List<List<MapRect>> _rectsByLevel = new(4);
    private readonly List<List<MapZoneLabel>> _zoneLabelsByLevel = new(4);
    private readonly List<List<MapDoor>> _doorsByLevel = new(4);
    private readonly List<MapZoneLabel> _currentLabels = new();
    private readonly List<MapDoor> _currentDoors = new();
    private readonly Dictionary<int, int> _levelByRoom = new();
    private readonly Color32[] _pixels = new Color32[MapTextureSize * MapTextureSize];

    private RoomManager? _roomManager;
    private Texture2D? _texture;
    private bool _hasMap;
    private float _mapMinX;
    private float _mapMinZ;
    private float _mapSpan;
    private float _mapFloorY;
    private int _currentLevelIndex = -1;
    private int _renderedLevelIndex = -1;
    private int _currentRoomInstanceId;
    private bool _levelsBuilt;
    private float _nextDoorRefreshAt;
#if ATLAS_SELFTEST
    private string _lastDoorStateSignature = string.Empty;
#endif
    private string _headerText = string.Empty;
    private string _footerText = string.Empty;

    internal bool HasMap => _hasMap;

    internal Texture2D? Texture => _texture;

    internal float FloorY => _mapFloorY;

    internal float MinX => _mapMinX;

    internal float MinZ => _mapMinZ;

    internal float Span => _mapSpan;

    internal string HeaderText => _headerText;

    internal string FooterText => _footerText;

    internal List<MapFloorLevel> Levels => _levels;

    internal int CurrentLevelIndex => _currentLevelIndex;

    internal List<MapZoneLabel> CurrentLabels => _currentLabels;

    internal List<MapDoor> CurrentDoors => _currentDoors;

    internal void Reset()
    {
        _plans.Clear();
        Trail.Clear();
        _roomManager = null;
        _hasMap = false;
        _frameRects.Clear();
        _levels.Clear();
        _rectsByLevel.Clear();
        _zoneLabelsByLevel.Clear();
        _doorsByLevel.Clear();
        _currentLabels.Clear();
        _currentDoors.Clear();
        _levelByRoom.Clear();
        _levelsBuilt = false;
        _nextDoorRefreshAt = 0f;
        _currentLevelIndex = -1;
        _renderedLevelIndex = -1;
        _currentRoomInstanceId = 0;
        _headerText = string.Empty;
        _footerText = string.Empty;
    }

    internal MapRefreshResult Refresh(MinimapModuleConfig config, Vector3 playerPosition, string sceneName)
    {
        RoomManager? roomManager = ResolveRoomManager();
        if (roomManager == null)
        {
            _hasMap = false;
            _currentRoomInstanceId = 0;
            return MapRefreshResult.Unavailable;
        }

        var rooms = roomManager.Rooms;
        if (rooms == null || rooms.Length == 0)
        {
            _hasMap = false;
            _currentRoomInstanceId = 0;
            return MapRefreshResult.Unavailable;
        }

        EnsureLevels(rooms, config.LevelJoinGap.Value);
        _currentRoomInstanceId = ResolveCurrentRoomInstanceId();
        int levelIndex = -1;
        if (_currentRoomInstanceId != 0 && _levelByRoom.TryGetValue(_currentRoomInstanceId, out int knownLevel)) levelIndex = knownLevel;
        if (levelIndex < 0 || levelIndex >= _levels.Count)
        {
            levelIndex = FindLevelIndex(playerPosition.y, config.FloorTolerance.Value);
        }

        if (levelIndex < 0 || levelIndex >= _rectsByLevel.Count)
        {
            _hasMap = false;
            return MapRefreshResult.Unavailable;
        }

        List<MapRect> floorRects = _rectsByLevel[levelIndex];
        if (floorRects.Count == 0)
        {
            _hasMap = false;
            return MapRefreshResult.Unavailable;
        }

        string zoneName = ResolveZoneText();
        string zoneDisplay = zoneName == "unknown"
            ? "未知"
            : MapZoneCatalog.DisplayName(MapZoneCatalog.NormalizeKey(zoneName));
        ZoneName = zoneDisplay;
        _footerText = "所在区域: " + MinimapUtil.TrimForDisplay(zoneDisplay, 36);
        _currentLevelIndex = levelIndex;

        // A storey is a fixed set of room boxes. Walking up a ramp inside the
        // same storey no longer changes the rectangle set, extents or texture.
        if (_hasMap && _renderedLevelIndex == levelIndex)
        {
            RefreshDoorStatesIfDue(false);
            return MapRefreshResult.Unchanged;
        }

        _frameRects.Clear();
        _frameRects.AddRange(floorRects);
        _currentLabels.Clear();
        if (levelIndex < _zoneLabelsByLevel.Count) _currentLabels.AddRange(_zoneLabelsByLevel[levelIndex]);
        _currentDoors.Clear();
        if (levelIndex < _doorsByLevel.Count) _currentDoors.AddRange(_doorsByLevel[levelIndex]);

        Trail.Clear();
        if (!_plans.TryGetValue(levelIndex, out FloorPlan? cached))
        {
            ComputeMapExtents();
            cached = new FloorPlan(_mapMinX, _mapMinZ, _mapSpan, sceneName, _levels.Count, levelIndex);
            _frameRects.Sort((a, b) => RectArea(b).CompareTo(RectArea(a)));
            foreach (MapRect rect in _frameRects)
                cached.AddRoom(rect.RoomInstanceId, rect.MinX, rect.MinZ, rect.MaxX, rect.MaxZ, MapZoneCatalog.Fill(rect.ZoneKey));
            _plans.Add(levelIndex, cached);
        }
        _plan = cached;
        _mapMinX = cached.X;
        _mapMinZ = cached.Z;
        _mapSpan = cached.Span;
        RebuildMapTexture();
        RefreshDoorStatesIfDue(true);
        _mapFloorY = playerPosition.y;
        _renderedLevelIndex = levelIndex;
        _headerText = "CRYO 地图 · 当前楼层 " + FormatCurrentLevelLabel();
        _hasMap = true;

        MapFloorLevel rendered = _levels[levelIndex];
        int lockedDoors = 0;
        int openedDoors = 0;
        for (int i = 0; i < _currentDoors.Count; i++)
        {
            if (_currentDoors[i].Locked) lockedDoors++;
            if (_currentDoors[i].Opened) openedDoors++;
        }
        ModuleLog.Info("Minimap", $"Map generated: scene={sceneName}, floor={levelIndex + 1}/{_levels.Count}, playerY={_mapFloorY:0.0}, deckY={rendered.RepresentativeY:0.0}, bounds={_frameRects.Count}, zones={_currentLabels.Count}, doors={_currentDoors.Count}, locked={lockedDoors}, opened={openedDoors}, span={_mapSpan:0.0}m.");
        return MapRefreshResult.Rebuilt;
    }

    private string FormatCurrentLevelLabel()
    {
        if (_currentLevelIndex >= 0 && _currentLevelIndex < _levels.Count)
        {
            MapFloorLevel level = _levels[_currentLevelIndex];
            return $"L{_currentLevelIndex + 1}";
        }

        return $"Y {_mapFloorY:0.0}";
    }

    internal void UpdatePlan(Vector3 player)
    {
        if (Trail.Count > 0)
        {
            Vector3 last = Trail[^1];
            float dx = last.x - player.x, dz = last.z - player.z;
            float d2 = dx * dx + dz * dz;
            if (d2 < 1f) return;
            if (d2 > 64f) Trail.Clear();
        }
        if (Trail.Count == 36) Trail.RemoveAt(0);
        Trail.Add(player);
    }

    private void EnsureLevels(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<RoomController> rooms, float levelJoinGap)
    {
        if (_levelsBuilt) return;
        _levels.Clear();
        _rectsByLevel.Clear();
        _zoneLabelsByLevel.Clear();
        _doorsByLevel.Clear();
        _levelByRoom.Clear();

        var sourceBoxes = new List<MapSourceBox>(128);
        var bottomCounts = new SortedDictionary<int, int>();
        MapZonesManager? zoneManager = null;
        try { MapZonesManager.TryGetInstance(out zoneManager); }
        catch { zoneManager = null; }
        for (int i = 0; i < rooms.Length; i++)
        {
            var room = rooms[i];
            if (room == null) continue;
            var bounds = room.Bounds;
            if (bounds == null) continue;
            int roomInstanceId = room.GetInstanceID();
            string zoneKey = ResolveRoomZoneKey(zoneManager, room);
            for (int b = 0; b < bounds.Count; b++)
            {
                var box = bounds[b];
                if (box == null) continue;
                Bounds world = box.worldSpaceBounds;
                if (world.size.x <= 0f || world.size.y <= 0f || world.size.z <= 0f) continue;
                int key = Mathf.RoundToInt(world.min.y * 10f);
                sourceBoxes.Add(new MapSourceBox(world, roomInstanceId, key, zoneKey));
                bottomCounts.TryGetValue(key, out int count);
                bottomCounts[key] = count + 1;
            }
        }

        if (sourceBoxes.Count == 0) return;

        // A game floor is not a 3 m slice of the player's feet. CRYO's
        // Delta-7 upper research floor contains rooms and stepped wings whose
        // floors span about 7.7 m .. 15.4 m, while the underground deck spans
        // about -12.6 m .. -9.5 m. Split only at wide empty vertical gaps.
        var keys = new List<int>(bottomCounts.Keys);
        var groups = new List<List<int>>();
        var currentGroup = new List<int> { keys[0] };
        float maxJoinGap = Mathf.Clamp(levelJoinGap, 0.5f, 10f);
        for (int i = 1; i < keys.Count; i++)
        {
            float gap = keys[i] / 10f - keys[i - 1] / 10f;
            if (gap > maxJoinGap)
            {
                groups.Add(currentGroup);
                currentGroup = new List<int>();
            }
            currentGroup.Add(keys[i]);
        }
        groups.Add(currentGroup);

        var keyToLevel = new Dictionary<int, int>(keys.Count);
        foreach (List<int> group in groups)
        {
            int bestKey = group[0];
            int bestCount = -1;
            int boxCount = 0;
            for (int i = 0; i < group.Count; i++)
            {
                int key = group[i];
                int count = bottomCounts[key];
                boxCount += count;
                if (count > bestCount)
                {
                    bestCount = count;
                    bestKey = key;
                }
            }

            int levelIndex = _levels.Count;
            _levels.Add(new MapFloorLevel
            {
                Index = levelIndex,
                MinY = group[0] / 10f,
                MaxY = group[group.Count - 1] / 10f,
                RepresentativeY = bestKey / 10f,
                BoxCount = boxCount,
            });
            _rectsByLevel.Add(new List<MapRect>(boxCount));
            for (int i = 0; i < group.Count; i++) keyToLevel[group[i]] = levelIndex;
        }

        var countsByRoom = new Dictionary<int, Dictionary<int, int>>();
        for (int i = 0; i < sourceBoxes.Count; i++)
        {
            MapSourceBox box = sourceBoxes[i];
            int level = keyToLevel[box.BottomKey];
            _rectsByLevel[level].Add(new MapRect(box.Bounds, box.RoomInstanceId, box.ZoneKey));
            if (!countsByRoom.TryGetValue(box.RoomInstanceId, out Dictionary<int, int>? counts))
            {
                counts = new Dictionary<int, int>();
                countsByRoom[box.RoomInstanceId] = counts;
            }
            counts.TryGetValue(level, out int roomCount);
            counts[level] = roomCount + 1;
        }

        // Use the room's dominant storey for the player's current-room lookup.
        foreach (KeyValuePair<int, Dictionary<int, int>> roomEntry in countsByRoom)
        {
            int bestLevel = -1;
            int bestCount = -1;
            foreach (KeyValuePair<int, int> levelEntry in roomEntry.Value)
            {
                if (levelEntry.Value > bestCount)
                {
                    bestCount = levelEntry.Value;
                    bestLevel = levelEntry.Key;
                }
            }
            if (bestLevel >= 0) _levelByRoom[roomEntry.Key] = bestLevel;
        }
        _levelsBuilt = true;
        BuildZoneLabels();
        CollectDoors(sourceBoxes, keyToLevel);
#if ATLAS_SELFTEST
        GeometryDump.Write(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, rooms, _levels);
#endif
    }

    private static string ResolveRoomZoneKey(MapZonesManager? zoneManager, RoomController room)
    {
        if (zoneManager != null)
        {
            try
            {
                if (zoneManager.TryGetZoneAtPosition(room.BoundsCenter, out MapZone zone) && zone != null)
                {
                    string key = MapZoneCatalog.NormalizeKey(zone.ZoneTypeFlag.ToString());
                    if (!string.IsNullOrEmpty(key)) return key;
                }
            }
            catch
            {
                // Fall through to the neutral "Default" zone.
            }
        }
        return "Default";
    }

    private void BuildZoneLabels()
    {
        _zoneLabelsByLevel.Clear();
        for (int level = 0; level < _rectsByLevel.Count; level++)
        {
            List<MapRect> rects = _rectsByLevel[level];
            int count = rects.Count;
            int[] parent = new int[count];
            for (int i = 0; i < count; i++) parent[i] = i;
            for (int i = 0; i < count; i++)
            {
                for (int j = 0; j < i; j++)
                {
                    if (!string.Equals(rects[i].ZoneKey, rects[j].ZoneKey, StringComparison.Ordinal)) continue;
                    if (!OverlapsExpanded(rects[i], rects[j], 0.75f)) continue;
                    int a = FindRoot(parent, i);
                    int b = FindRoot(parent, j);
                    if (a != b) parent[b] = a;
                }
            }

            var components = new Dictionary<int, List<MapRect>>();
            for (int i = 0; i < count; i++)
            {
                int root = FindRoot(parent, i);
                if (!components.TryGetValue(root, out List<MapRect>? members))
                {
                    members = new List<MapRect>();
                    components[root] = members;
                }
                members.Add(rects[i]);
            }

            var labels = new List<MapZoneLabel>(components.Count);
            foreach (List<MapRect> members in components.Values)
            {
                float minX = float.MaxValue, maxX = float.MinValue;
                float minZ = float.MaxValue, maxZ = float.MinValue;
                MapRect largest = members[0];
                float largestArea = RectArea(largest);
                float totalArea = 0f;
                for (int i = 0; i < members.Count; i++)
                {
                    MapRect r = members[i];
                    if (r.MinX < minX) minX = r.MinX;
                    if (r.MaxX > maxX) maxX = r.MaxX;
                    if (r.MinZ < minZ) minZ = r.MinZ;
                    if (r.MaxZ > maxZ) maxZ = r.MaxZ;
                    float area = RectArea(r);
                    totalArea += area;
                    if (area > largestArea)
                    {
                        largestArea = area;
                        largest = r;
                    }
                }
                string zoneKey = largest.ZoneKey;
                labels.Add(new MapZoneLabel
                {
                    ZoneKey = zoneKey,
                    Text = MapZoneCatalog.DisplayName(zoneKey),
                    MinX = minX,
                    MaxX = maxX,
                    MinZ = minZ,
                    MaxZ = maxZ,
                    AnchorX = (largest.MinX + largest.MaxX) * 0.5f,
                    AnchorZ = (largest.MinZ + largest.MaxZ) * 0.5f,
                    Area = totalArea,
                    RectCount = members.Count,
                });
            }
            labels.Sort((a, b) => b.Area.CompareTo(a.Area));
            _zoneLabelsByLevel.Add(labels);
        }
    }

    private void CollectDoors(List<MapSourceBox> sourceBoxes, Dictionary<int, int> keyToLevel)
    {
        _doorsByLevel.Clear();
        for (int level = 0; level < _levels.Count; level++) _doorsByLevel.Add(new List<MapDoor>());

        InteractableGateway[] gateways;
        try
        {
            gateways = UnityEngine.Object.FindObjectsByType<InteractableGateway>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        }
        catch
        {
            return;
        }
        if (gateways == null) return;

        for (int i = 0; i < gateways.Length; i++)
        {
            InteractableGateway? gateway = gateways[i];
            if (gateway == null) continue;
            try
            {
                Transform t = gateway.transform;
                string path = TransformPath(t, 8).ToLowerInvariant();
                // Cubic walls and air vents are InteractableGateways too, but
                // they are not doors a player uses to move between areas.
                if (path.Contains("toiletcubicle") || path.Contains("louvervent")) continue;

                Vector3 position = t.position;
                Vector3 right = t.right;
                right.y = 0f;
                if (right.sqrMagnitude < 0.01f) continue;
                right.Normalize();
                float width = ResolveDoorWidth(gateway, right);

                int level = ResolveDoorLevel(position, sourceBoxes, keyToLevel);
                if (level < 0 || level >= _doorsByLevel.Count) continue;
                var door = new MapDoor
                {
                    Gateway = gateway,
                    Id = gateway.GetInstanceID(),
                    Path = TransformPath(gateway.transform, 8),
                    Y = position.y,
                    X = position.x,
                    Z = position.z,
                    RightX = right.x,
                    RightZ = right.z,
                    Width = width,
                };
                UpdateDoorState(door);
                _doorsByLevel[level].Add(door);
            }
            catch
            {
                // A single unusual gateway must not prevent rendering the map.
            }
        }
        BindKeycardScanners();
    }

    private void BindKeycardScanners()
    {
        InteractableKeycardScanner[] scanners;
        try
        {
            scanners = UnityEngine.Object.FindObjectsByType<InteractableKeycardScanner>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        }
        catch
        {
            return;
        }
        if (scanners == null) return;

        for (int s = 0; s < scanners.Length; s++)
        {
            InteractableKeycardScanner? scanner = scanners[s];
            if (scanner == null) continue;
            Vector3 p;
            try { p = scanner.transform.position; } catch { continue; }
            MapDoor? bestDoor = null;
            float bestDistance = float.MaxValue;
            for (int level = 0; level < _doorsByLevel.Count; level++)
            {
                List<MapDoor> doors = _doorsByLevel[level];
                for (int d = 0; d < doors.Count; d++)
                {
                    MapDoor door = doors[d];
                    // The scanner and its door pivot can differ by about 1.8 m
                    // vertically, while a door on the other storey is ~18 m away.
                    if (Mathf.Abs(door.Y - p.y) > 3.0f) continue;
                    float dx = door.X - p.x;
                    float dz = door.Z - p.z;
                    float distance = Mathf.Sqrt(dx * dx + dz * dz);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        bestDoor = door;
                    }
                }
            }
            if (bestDoor != null && bestDistance <= 2.05f)
            {
                bestDoor.Scanner = scanner;
#if ATLAS_SELFTEST
                string state = "ERR";
                try { state = scanner.LockState.ToString() + "/unlocked=" + scanner.IsUnlocked(); } catch { }
                ModuleLog.Info("DoorDebug", $"scanner {state} -> door#{bestDoor.Id} {bestDoor.Path} distance={bestDistance:0.00}.");
#endif
            }
        }
    }

    private static float ResolveDoorWidth(InteractableGateway gateway, Vector3 right)
    {
        float minProjection = float.MaxValue;
        float maxProjection = float.MinValue;
        bool found = false;
        var colliders = gateway.interactableColliders;
        if (colliders != null)
        {
            for (int i = 0; i < colliders.Length; i++)
            {
                var collider = colliders[i];
                if (collider == null) continue;
                Bounds b = collider.bounds;
                float center = b.center.x * right.x + b.center.z * right.z;
                float extent = Mathf.Abs(right.x) * b.extents.x + Mathf.Abs(right.z) * b.extents.z;
                if (center - extent < minProjection) minProjection = center - extent;
                if (center + extent > maxProjection) maxProjection = center + extent;
                found = true;
            }
        }
        if (!found) return 1.35f;
        float width = maxProjection - minProjection;
        return width < 0.45f || width > 3.2f ? 1.35f : width;
    }

    private static int ResolveDoorLevel(Vector3 position, List<MapSourceBox> sourceBoxes, Dictionary<int, int> keyToLevel)
    {
        int bestLevel = -1;
        float bestScore = float.MaxValue;
        for (int i = 0; i < sourceBoxes.Count; i++)
        {
            MapSourceBox box = sourceBoxes[i];
            Bounds b = box.Bounds;
            float dx = position.x < b.min.x ? b.min.x - position.x : (position.x > b.max.x ? position.x - b.max.x : 0f);
            float dz = position.z < b.min.z ? b.min.z - position.z : (position.z > b.max.z ? position.z - b.max.z : 0f);
            float horizontal = Mathf.Sqrt(dx * dx + dz * dz);
            if (horizontal > 1.25f) continue;
            float dy = position.y < b.min.y ? b.min.y - position.y : (position.y > b.max.y ? position.y - b.max.y : 0f);
            float score = horizontal + dy * 0.35f;
            if (score < bestScore)
            {
                bestScore = score;
                if (keyToLevel.TryGetValue(box.BottomKey, out int level)) bestLevel = level;
            }
        }
        return bestLevel;
    }

    private void RefreshDoorStatesIfDue(bool force)
    {
        if (!force && Time.unscaledTime < _nextDoorRefreshAt) return;
        _nextDoorRefreshAt = Time.unscaledTime + 0.25f;
        for (int i = 0; i < _currentDoors.Count; i++) UpdateDoorState(_currentDoors[i]);
#if ATLAS_SELFTEST
        var signature = new System.Text.StringBuilder();
        int lockedCount = 0;
        int openedCount = 0;
        for (int i = 0; i < _currentDoors.Count; i++)
        {
            MapDoor door = _currentDoors[i];
            if (door.Locked)
            {
                lockedCount++;
                signature.Append('L').Append(door.Id).Append(';');
            }
            else if (door.Opened)
            {
                openedCount++;
                signature.Append('O').Append(door.Id).Append(';');
            }
        }
        string stateSignature = signature.ToString();
        if (!string.Equals(stateSignature, _lastDoorStateSignature, StringComparison.Ordinal))
        {
            _lastDoorStateSignature = stateSignature;
            ModuleLog.Info("DoorDebug", "locked=" + lockedCount + " opened=" + openedCount);
            for (int i = 0; i < _currentDoors.Count; i++)
            {
                MapDoor door = _currentDoors[i];
                if (door.Locked) ModuleLog.Info("DoorDebug", $"LOCKED door#{door.Id} opened={door.Opened} disabled={door.Disabled} x={door.X:0.0} z={door.Z:0.0} {door.Path}");
            }
        }
#endif
    }

    private static void UpdateDoorState(MapDoor door)
    {
        try
        {
            bool physicalLock = door.Gateway.IsLocked();
            bool accessLocked = false;
            if (door.Scanner != null)
            {
                try { accessLocked = !door.Scanner.IsUnlocked(); }
                catch { accessLocked = true; }
            }
            door.Locked = physicalLock || accessLocked;
        }
        catch { door.Locked = true; }
        try { door.Opened = door.Gateway.IsOpened; } catch { door.Opened = false; }
        try { door.Disabled = door.Gateway.IsDisabled; } catch { door.Disabled = false; }
    }

    private static string TransformPath(Transform t, int maxDepth)
    {
        string path = t.name;
        Transform current = t;
        for (int i = 0; i < maxDepth && current.parent != null; i++)
        {
            current = current.parent;
            path = current.name + "/" + path;
        }
        return path;
    }

    private static int FindRoot(int[] parent, int index)
    {
        int root = index;
        while (parent[root] != root) root = parent[root];
        while (parent[index] != index)
        {
            int next = parent[index];
            parent[index] = root;
            index = next;
        }
        return root;
    }

    private static bool OverlapsExpanded(MapRect a, MapRect b, float gap)
    {
        return a.MinX - gap <= b.MaxX && b.MinX - gap <= a.MaxX
            && a.MinZ - gap <= b.MaxZ && b.MinZ - gap <= a.MaxZ;
    }

    private static float RectArea(MapRect rect)
    {
        return Mathf.Max(0f, rect.MaxX - rect.MinX) * Mathf.Max(0f, rect.MaxZ - rect.MinZ);
    }

    private int FindLevelIndex(float y, float tolerance)
    {
        if (_levels.Count == 0) return -1;

        int best = -1;
        float bestRangeDistance = float.MaxValue;
        float bestRepresentativeDistance = float.MaxValue;
        for (int i = 0; i < _levels.Count; i++)
        {
            MapFloorLevel level = _levels[i];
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
        for (int i = 0; i < _levels.Count; i++)
        {
            float distance = Mathf.Abs(y - _levels[i].RepresentativeY);
            if (distance < nearest)
            {
                nearest = distance;
                best = i;
            }
        }

        return best;
    }

    private static int ResolveCurrentRoomInstanceId()
    {
        try
        {
            var positionData = PlayerPositionData.GetLocalPlayerPositionData();
            if (positionData != null && positionData.ActiveRoom != null) return positionData.ActiveRoom.GetInstanceID();
        }
        catch
        {
            // The local player has no active room information yet.
        }

        return 0;
    }

    private static string ResolveZoneText()
    {
        string zoneText = "unknown";
        try
        {
            var positionData = PlayerPositionData.GetLocalPlayerPositionData();
            if (positionData != null && positionData.ActiveZone != null)
            {
                zoneText = positionData.ActiveZone.ZoneTypeFlag.ToString();
            }
        }
        catch
        {
            // Keep the placeholder.
        }

        string zoneDisplay = zoneText.Trim();
        if (zoneDisplay.Length >= 2 && zoneDisplay[0] == '[' && zoneDisplay[zoneDisplay.Length - 1] == ']')
        {
            zoneDisplay = zoneDisplay.Substring(1, zoneDisplay.Length - 2);
        }

        return zoneDisplay;
    }

    private RoomManager? ResolveRoomManager()
    {
        if (_roomManager != null) return _roomManager;

        try
        {
            var levelManager = LevelManager.Instance;
            if (levelManager != null)
            {
                var manager = levelManager.RoomManager;
                if (manager != null)
                {
                    _roomManager = manager;
                    return manager;
                }
            }
        }
        catch
        {
            // The level manager is not ready yet.
        }

        try
        {
            _roomManager = UnityEngine.Object.FindObjectOfType<RoomManager>();
        }
        catch
        {
            _roomManager = null;
        }

        return _roomManager;
    }

    private void ComputeMapExtents()
    {
        float minX = float.MaxValue, maxX = float.MinValue;
        float minZ = float.MaxValue, maxZ = float.MinValue;

        foreach (var rect in _frameRects)
        {
            if (rect.MinX < minX) minX = rect.MinX;
            if (rect.MaxX > maxX) maxX = rect.MaxX;
            if (rect.MinZ < minZ) minZ = rect.MinZ;
            if (rect.MaxZ > maxZ) maxZ = rect.MaxZ;
        }

        float width = Mathf.Max(0.1f, maxX - minX);
        float depth = Mathf.Max(0.1f, maxZ - minZ);
        // Include exterior links beyond RoomController triggers (e.g. stair exits).
        float padding = Mathf.Max(12f, Mathf.Max(width, depth) * 0.25f);

        minX -= padding;
        maxX += padding;
        minZ -= padding;
        maxZ += padding;

        float span = Mathf.Max(maxX - minX, maxZ - minZ);
        float centerX = (minX + maxX) * 0.5f;
        float centerZ = (minZ + maxZ) * 0.5f;

        _mapMinX = centerX - span * 0.5f;
        _mapMinZ = centerZ - span * 0.5f;
        _mapSpan = span;
    }

    private void RebuildMapTexture()
    {
        if (_texture == null)
        {
            _texture = new Texture2D(MapTextureSize, MapTextureSize, TextureFormat.RGBA32, false)
            {
                name = "CryoAtlasMinimap",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
        }

        _plan.Paint(_pixels);
        _texture.SetPixels32(_pixels);
        _texture.Apply(false, false);
    }

    private readonly struct MapSourceBox
    {
        public MapSourceBox(Bounds bounds, int roomInstanceId, int bottomKey, string zoneKey)
        {
            Bounds = bounds;
            RoomInstanceId = roomInstanceId;
            BottomKey = bottomKey;
            ZoneKey = zoneKey;
        }

        public readonly Bounds Bounds;
        public readonly int RoomInstanceId;
        public readonly int BottomKey;
        public readonly string ZoneKey;
    }

    private readonly struct MapRect
    {
        public MapRect(Bounds bounds, int roomInstanceId, string zoneKey)
        {
            MinX = bounds.min.x;
            MaxX = bounds.max.x;
            MinZ = bounds.min.z;
            MaxZ = bounds.max.z;
            RoomInstanceId = roomInstanceId;
            ZoneKey = zoneKey;
        }

        public readonly float MinX;
        public readonly float MinZ;
        public readonly float MaxX;
        public readonly float MaxZ;
        public readonly int RoomInstanceId;
        public readonly string ZoneKey;
    }
}

internal struct MapFloorLevel
{
    public int Index;
    public float MinY;
    public float MaxY;
    public float RepresentativeY;
    public int BoxCount;
}

internal sealed class MapZoneLabel
{
    public string ZoneKey = string.Empty;
    public string Text = string.Empty;
    public float MinX;
    public float MaxX;
    public float MinZ;
    public float MaxZ;
    public float AnchorX;
    public float AnchorZ;
    public float Area;
    public int RectCount;
}

internal sealed class MapDoor
{
    public InteractableGateway Gateway = null!;
    public InteractableKeycardScanner? Scanner;
    public int Id;
    public string Path = string.Empty;
    public float Y;
    public float X;
    public float Z;
    public float RightX;
    public float RightZ;
    public float Width;
    public bool Locked;
    public bool Opened;
    public bool Disabled;
}
