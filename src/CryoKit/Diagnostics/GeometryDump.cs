#if ATLAS_SELFTEST
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using ValkoGames.Antarctic.Interatables;
using ValkoGames.Antarctic.Map;
using ValkoGames.Core.Interactions.Gateways;
using ValkoGames.Core.Map;

namespace CryoKit.Minimap;

/// <summary>Development-only dump of raw RoomController bounds for map debugging.</summary>
internal static class GeometryDump
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    internal static void Write(string sceneName, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<RoomController> rooms, List<MapFloorLevel> levels)
    {
        try
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "CryoAtlas-dev", "selftest"));
            Directory.CreateDirectory(dir);
            var sb = new StringBuilder(65536);
            sb.AppendLine("SCENE|" + sceneName);
            sb.AppendLine("LEVEL COUNT|" + levels.Count);
            for (int i = 0; i < levels.Count; i++)
            {
                MapFloorLevel l = levels[i];
                sb.AppendLine("LEVEL|" + i + "|min=" + F(l.MinY) + "|max=" + F(l.MaxY) + "|rep=" + F(l.RepresentativeY) + "|boxes=" + l.BoxCount);
            }

            MapZonesManager? zoneManager = null;
            try { MapZonesManager.TryGetInstance(out zoneManager); }
            catch { zoneManager = null; }
            sb.AppendLine("ZONEMANAGER|" + (zoneManager != null));

            for (int i = 0; i < rooms.Length; i++)
            {
                var room = rooms[i];
                if (room == null) { sb.AppendLine("ROOM|" + i + "|NULL"); continue; }
                int id = 0;
                string name = "<error>";
                int index = -1;
                Vector3 bc = Vector3.zero;
                try { id = room.GetInstanceID(); name = room.name; index = room.Index; bc = room.BoundsCenter; } catch { }
                var bounds = room.Bounds;
                sb.AppendLine("ROOM|" + i + "|index=" + index + "|id=" + id + "|name=" + name + "|center=" + V(bc) + "|boxes=" + (bounds == null ? -1 : bounds.Count));
                try
                {
                    if (zoneManager != null && zoneManager.TryGetZoneAtPosition(bc, out MapZone zone) && zone != null)
                    {
                        sb.AppendLine("ZONE|room=" + i + "|flag=" + zone.ZoneTypeFlag.ToString() + "|name=" + zone.name + "|priority=" + zone.Priority + "|zonePos=" + V(zone.transform.position));
                    }
                    else sb.AppendLine("ZONE|room=" + i + "|NONE");
                }
                catch (Exception ex) { sb.AppendLine("ZONE_ERROR|room=" + i + "|" + ex.Message); }
                if (bounds != null)
                {
                    for (int b = 0; b < bounds.Count; b++)
                    {
                        var box = bounds[b];
                        if (box == null) { sb.AppendLine("BOX|" + i + "|" + b + "|NULL"); continue; }
                        Bounds w = box.worldSpaceBounds;
                        int level = -1;
                        for (int li = 0; li < levels.Count; li++)
                        {
                            if (w.min.y >= levels[li].MinY - 0.05f && w.min.y <= levels[li].MaxY + 0.05f) { level = li; break; }
                        }
                        sb.AppendLine("BOX|room=" + i + "|box=" + b + "|level=" + level + "|minY=" + F(w.min.y) + "|maxY=" + F(w.max.y) + "|minX=" + F(w.min.x) + "|maxX=" + F(w.max.x) + "|minZ=" + F(w.min.z) + "|maxZ=" + F(w.max.z) + "|center=" + V(w.center) + "|size=" + V(w.size));
                    }
                }

                try
                {
                    var neighbours = room.NeighbourRooms;
                    if (neighbours != null)
                    {
                        for (int n = 0; n < neighbours.Count; n++)
                        {
                            var neighbour = neighbours[n];
                            if (neighbour == null) continue;
                            var rc = neighbour.RoomController;
                            if (rc != null) sb.AppendLine("NEIGHBOUR|room=" + i + "|to=" + rc.name + "|id=" + rc.GetInstanceID());
                        }
                    }
                }
                catch (Exception ex) { sb.AppendLine("NEIGHBOUR_ERROR|room=" + i + "|" + ex.Message); }
            }

            try
            {
                InteractableGateway[] gateways = UnityEngine.Object.FindObjectsByType<InteractableGateway>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                sb.AppendLine("GATEWAY COUNT|" + (gateways == null ? -1 : gateways.Length));
                if (gateways != null)
                {
                    for (int g = 0; g < gateways.Length; g++)
                    {
                        var gateway = gateways[g];
                        if (gateway == null) { sb.AppendLine("GATEWAY|" + g + "|NULL"); continue; }
                        string gatewayPath = "<error>";
                        string locked = "ERR", opened = "ERR", disabled = "ERR", cooldown = "ERR", animation = "ERR";
                        string lockType = "NONE";
                        Vector3 pos = Vector3.zero, fwd = Vector3.zero, right = Vector3.zero;
                        string colliders = string.Empty;
                        try
                        {
                            Transform t = gateway.transform;
                            gatewayPath = GetPath(t, 8);
                            pos = t.position;
                            fwd = t.forward;
                            right = t.right;
                            var cs = gateway.interactableColliders;
                            if (cs != null)
                            {
                                for (int c = 0; c < cs.Length; c++)
                                {
                                    var col = cs[c];
                                    if (col == null) continue;
                                    Bounds cb = col.bounds;
                                    if (colliders.Length > 0) colliders += ";";
                                    colliders += V(cb.center) + "|" + V(cb.size);
                                }
                            }
                        }
                        catch (Exception ex) { gatewayPath = "<transform error " + ex.Message + ">"; }
                        try { locked = gateway.IsLocked().ToString(); } catch (Exception ex) { locked = "ERR:" + ex.GetType().Name; }
                        try { opened = gateway.IsOpened.ToString(); } catch { }
                        try { disabled = gateway.IsDisabled.ToString(); } catch { }
                        try { cooldown = gateway.IsOnCooldown.ToString(); } catch { }
                        try { animation = gateway.IsAnimationPlaying.ToString(); } catch { }
                        try { var lo = gateway.lockObject; if (lo != null) lockType = lo.GetType().FullName ?? lo.GetType().Name; } catch (Exception ex) { lockType = "ERR:" + ex.GetType().Name; }
                        string lockPtr = "NONE";
                        try { var lo = gateway.lockObject; if (lo != null) lockPtr = "0x" + lo.Pointer.ToInt64().ToString("x"); } catch { }
                        sb.AppendLine("GATEWAY|" + g + "|path=" + gatewayPath + "|pos=" + V(pos) + "|fwd=" + V(fwd) + "|right=" + V(right) + "|locked=" + locked + "|opened=" + opened + "|disabled=" + disabled + "|cooldown=" + cooldown + "|anim=" + animation + "|lockType=" + lockType + "|lockPtr=" + lockPtr + "|colliders=" + colliders);
                    }
                }
            }
            catch (Exception ex) { sb.AppendLine("GATEWAY_ERROR|" + ex); }

            try
            {
                InteractableKeycardScanner[] scanners = UnityEngine.Object.FindObjectsByType<InteractableKeycardScanner>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                sb.AppendLine("SCANNER COUNT|" + (scanners == null ? -1 : scanners.Length));
                if (scanners != null)
                {
                    for (int s = 0; s < scanners.Length; s++)
                    {
                        var scanner = scanners[s];
                        if (scanner == null) continue;
                        string state = "ERR", unlocked = "ERR", disabled = "ERR", cards = "", allCards = "";
                        Vector3 p = Vector3.zero;
                        string sp = "";
                        try { p = scanner.transform.position; sp = GetPath(scanner.transform, 8); } catch { }
                        try { state = scanner.LockState.ToString(); } catch (Exception ex) { state = "ERR:" + ex.GetType().Name; }
                        try { unlocked = scanner.IsUnlocked().ToString(); } catch { }
                        try { disabled = scanner.IsDisabled.ToString(); } catch { }
                        try { var cs = scanner.keycardsWithAccess; if (cs != null) for (int c = 0; c < cs.Length; c++) { if (cs[c] != null) cards += (cards.Length == 0 ? "" : ",") + cs[c].name; } } catch { }
                        try { var cs = scanner.allKeycards; if (cs != null) for (int c = 0; c < cs.Length; c++) { if (cs[c] != null) allCards += (allCards.Length == 0 ? "" : ",") + cs[c].name; } } catch { }
                        string ptr = "ERR"; try { ptr = "0x" + scanner.Pointer.ToInt64().ToString("x"); } catch { }
                        sb.AppendLine("SCANNER|" + s + "|ptr=" + ptr + "|pos=" + V(p) + "|state=" + state + "|isUnlocked=" + unlocked + "|disabled=" + disabled + "|cards=" + cards + "|allCards=" + allCards + "|path=" + sp);
                    }
                }
            }
            catch (Exception ex) { sb.AppendLine("SCANNER_ERROR|" + ex); }

            try
            {
                InteractableDoorLockChain[] chains = UnityEngine.Object.FindObjectsByType<InteractableDoorLockChain>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                sb.AppendLine("CHAIN COUNT|" + (chains == null ? -1 : chains.Length));
                if (chains != null)
                {
                    for (int c = 0; c < chains.Length; c++)
                    {
                        var chain = chains[c];
                        if (chain == null) continue;
                        string state = "ERR", gatewayPos = "", item = "", ptr = "ERR";
                        Vector3 p = Vector3.zero;
                        try { p = chain.transform.position; } catch { }
                        try { state = chain.IsLocked().ToString() + "/field=" + chain.isLocked; } catch { }
                        try { var g = chain.Gateway; if (g != null) gatewayPos = V(g.transform.position) + " gatewayPtr=0x" + g.Pointer.ToInt64().ToString("x"); } catch { }
                        try { var it = chain.lockItem; if (it != null) item = it.name; } catch { }
                        try { ptr = "0x" + chain.Pointer.ToInt64().ToString("x"); } catch { }
                        sb.AppendLine("CHAIN|" + c + "|ptr=" + ptr + "|pos=" + V(p) + "|locked=" + state + "|gateway=" + gatewayPos + "|lockItem=" + item + "|path=" + GetPath(chain.transform, 8));
                    }
                }
            }
            catch (Exception ex) { sb.AppendLine("CHAIN_ERROR|" + ex); }

            string path = Path.Combine(dir, "geometry.txt");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Debug.Log("[CryoAtlas.GeometryDump] wrote " + path + " chars=" + sb.Length);
        }
        catch (Exception ex)
        {
            Debug.Log("[CryoAtlas.GeometryDump] failed: " + ex);
        }
    }

    private static string F(float value) => value.ToString("0.###", Inv);

    private static string V(Vector3 v) => "(" + F(v.x) + "," + F(v.y) + "," + F(v.z) + ")";

    private static string GetPath(Transform t, int maxDepth)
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
}
#endif
