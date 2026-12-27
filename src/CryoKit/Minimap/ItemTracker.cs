using System;
using System.Collections.Generic;
using CryoKit.Common;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using ValkoGames.Core.Inventory;
using ValkoGames.Core.Players;

namespace CryoKit.Minimap;

internal sealed class ItemTracker
{
    private const int MaxIndicatorMarkers = 64;
    private static readonly char[] _filterSeparators = { ';', ',', '|', '\n', '\r', '；', '，' };

    private readonly List<ItemInfo> _items = new(16);
    private readonly List<string> _itemLines = new(16);
    private readonly List<ItemMarker> _markers = new(32);
    private readonly List<ItemCandidate> _itemCandidates = new(512);
    private readonly List<InventoryItem> _itemSources = new(256);
    private readonly HashSet<int> _itemSourceIds = new();
    private readonly Dictionary<string, string> _itemNameCache = new();
    private readonly List<string> _filterKeywords = new(8);
    private readonly List<string> _categoryKeywords = new(8);

    private Il2CppReferenceArray<Collider>? _itemColliderBuffer;
    private Il2CppStructArray<RaycastHit>? _lineOfSightBuffer;
    private bool _itemScanLayersResolved;
    private int _itemScanLayerMask;
    private bool _loggedItemScanBufferOverflow;
    private bool _loggedEntityError;
    private string _filterSource = string.Empty;
    private string _categorySource = string.Empty;

    internal List<ItemInfo> Items => _items;

    internal List<string> ItemLines => _itemLines;

    internal List<ItemMarker> Markers => _markers;

    internal void Reset()
    {
        Clear();
        _loggedEntityError = false;
    }

    internal void Clear()
    {
        _items.Clear();
        _itemLines.Clear();
        _markers.Clear();
        _itemCandidates.Clear();
        _itemSources.Clear();
        _itemSourceIds.Clear();
    }

    internal void Refresh(MinimapModuleConfig config, Vector3 playerPosition, bool hasMap, float mapFloorY, bool uiFontSupportsChinese)
    {
        bool listActive = config.ShowItems.Value;
        bool overlayActive = config.ItemOutlineEnabled.Value || config.ItemIconEnabled.Value
                             || config.ItemNameEnabled.Value || config.ItemDistanceEnabled.Value;
        if (!hasMap || (!listActive && !overlayActive))
        {
            Clear();
            return;
        }

        try
        {
            _itemCandidates.Clear();
            UpdateFilterKeywords(config);
            UpdateCategoryKeywords(config);

            float floorTolerance = config.FloorTolerance.Value + 1.0f;
            float listRadius = listActive ? Mathf.Max(0.5f, config.ItemTrackRadius.Value) : 0f;
            float overlayRadius = overlayActive ? Mathf.Max(0.5f, config.ItemIndicatorRadius.Value) : 0f;
            float radius = Mathf.Max(0.5f, Mathf.Max(listRadius, overlayRadius));
            CollectItemSources(playerPosition, radius);

            foreach (var item in _itemSources)
            {
                if (item == null) continue;
                try
                {
                    if (!item.gameObject.activeInHierarchy) continue;
                    if (item.ItemState != EInventoryItemState.Pickup) continue;
                    if (item.Owner != null) continue;

                    Vector3 position = item.transform.position;
                    if (Mathf.Abs(position.y - mapFloorY) > floorTolerance) continue;

                    float distance = Vector3.Distance(playerPosition, position);
                    if (distance > radius) continue;

                    string key = string.Empty;
                    var definition = item.Item;
                    if (definition != null && definition.ItemName != null)
                    {
                        key = definition.ItemName.Key ?? string.Empty;
                    }

                    string displayName = ResolveItemDisplayName(item, key, uiFontSupportsChinese);
                    if (_filterKeywords.Count > 0 && IsFiltered(key, displayName))
                    {
                        continue;
                    }

                    _itemCandidates.Add(new ItemCandidate
                    {
                        Item = item,
                        Position = position,
                        Distance = distance,
                        Key = key,
                        DisplayName = displayName,
                    });
                }
                catch
                {
                    // Skip an item whose state cannot be read.
                }
            }

            _itemCandidates.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            _items.Clear();
            _itemLines.Clear();
            _markers.Clear();

            if (listActive)
            {
                int maxItems = Mathf.Clamp(config.ItemListCount.Value, 0, 12);
                for (int i = 0; i < _itemCandidates.Count && _items.Count < maxItems; i++)
                {
                    var candidate = _itemCandidates[i];
                    if (candidate.Distance > listRadius) break;

                    int number = _items.Count + 1;
                    _items.Add(new ItemInfo
                    {
                        Position = candidate.Position,
                        Name = candidate.DisplayName,
                        Distance = candidate.Distance,
                    });
                    _itemLines.Add($"{number}. {MinimapUtil.TrimForDisplay(candidate.DisplayName, 14)}  {candidate.Distance:0.0}m");
                }
            }

            if (overlayActive)
            {
                BuildMarkers(config, playerPosition, overlayRadius);
            }
        }
        catch (Exception ex)
        {
            LogEntityError(ex.Message);
        }
    }

    private void BuildMarkers(MinimapModuleConfig config, Vector3 playerPosition, float overlayRadius)
    {
        int limit = Mathf.Clamp(config.ItemIndicatorMaxCount.Value, 1, MaxIndicatorMarkers);
        bool requireLineOfSight = config.ItemIndicatorLineOfSight.Value;
        Vector3 eye = playerPosition + Vector3.up * 1.4f;
        Transform? localTransform = null;
        try
        {
            var local = Player.Local;
            if (local != null) localTransform = local.transform;
        }
        catch
        {
            // The sight check still works without the local-player exclusion.
        }

        for (int i = 0; i < _itemCandidates.Count && _markers.Count < limit; i++)
        {
            var candidate = _itemCandidates[i];
            if (candidate.Distance > overlayRadius) break;
            if (!MatchesCategory(candidate.Key, candidate.DisplayName)) continue;

            Bounds bounds = GetItemBounds(candidate.Item, candidate.Position);
            if (requireLineOfSight && !HasLineOfSight(eye, bounds.center, localTransform))
            {
                continue;
            }

            _markers.Add(new ItemMarker
            {
                Position = candidate.Position,
                Name = candidate.DisplayName,
                Distance = candidate.Distance,
                WorldBounds = bounds,
            });
        }
    }

    private void UpdateFilterKeywords(MinimapModuleConfig config)
    {
        string raw = config.ItemFilterEnabled.Value ? (config.ItemFilterKeywords.Value ?? string.Empty) : string.Empty;
        if (string.Equals(raw, _filterSource, StringComparison.Ordinal)) return;

        _filterSource = raw;
        SplitKeywords(raw, _filterKeywords);
    }

    private void UpdateCategoryKeywords(MinimapModuleConfig config)
    {
        string raw = config.ItemIndicatorCategoryKeywords.Value ?? string.Empty;
        if (string.Equals(raw, _categorySource, StringComparison.Ordinal)) return;

        _categorySource = raw;
        SplitKeywords(raw, _categoryKeywords);
    }

    private static void SplitKeywords(string raw, List<string> destination)
    {
        destination.Clear();
        if (raw.Length == 0) return;

        foreach (string part in raw.Split(_filterSeparators, StringSplitOptions.RemoveEmptyEntries))
        {
            string token = part.Trim();
            if (token.Length > 0)
            {
                destination.Add(token);
            }
        }
    }

    private bool IsFiltered(string key, string displayName)
    {
        foreach (string keyword in _filterKeywords)
        {
            if ((!string.IsNullOrEmpty(key) && key.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
                || (!string.IsNullOrEmpty(displayName) && displayName.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return true;
            }
        }

        return false;
    }

    private bool MatchesCategory(string key, string displayName)
    {
        if (_categoryKeywords.Count == 0) return true;

        foreach (string keyword in _categoryKeywords)
        {
            if ((!string.IsNullOrEmpty(key) && key.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
                || (!string.IsNullOrEmpty(displayName) && displayName.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return true;
            }
        }

        return false;
    }

    private static Bounds GetItemBounds(InventoryItem item, Vector3 fallbackPosition)
    {
        bool hasBounds = false;
        var bounds = new Bounds(fallbackPosition, Vector3.zero);
        try
        {
            var colliders = item.colliders;
            if (colliders != null)
            {
                for (int i = 0; i < colliders.Length; i++)
                {
                    var collider = colliders[i];
                    if (collider == null) continue;
                    if (!hasBounds)
                    {
                        bounds = collider.bounds;
                        hasBounds = true;
                    }
                    else
                    {
                        bounds.Encapsulate(collider.bounds);
                    }
                }
            }
        }
        catch
        {
            hasBounds = false;
        }

        if (!hasBounds)
        {
            bounds = new Bounds(fallbackPosition, new Vector3(0.4f, 0.4f, 0.4f));
        }

        return bounds;
    }

    private bool HasLineOfSight(Vector3 eye, Vector3 target, Transform? localTransform)
    {
        try
        {
            Vector3 delta = target - eye;
            float distance = delta.magnitude;
            if (distance < 0.001f) return true;
            Vector3 direction = delta / distance;

            if (_lineOfSightBuffer == null)
            {
                _lineOfSightBuffer = new Il2CppStructArray<RaycastHit>(32L);
            }

            int hitCount = Physics.RaycastNonAlloc(
                eye,
                direction,
                _lineOfSightBuffer,
                distance,
                ~0,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                var hit = _lineOfSightBuffer[i];
                var collider = hit.collider;
                if (collider == null) continue;
                if (hit.distance < 0.5f) continue;
                if (collider.GetComponentInParent<InventoryItem>() != null) continue;

                var hitPlayer = collider.GetComponentInParent<Player>();
                if (hitPlayer != null && hitPlayer == Player.Local) continue;

                if (localTransform != null)
                {
                    var hitTransform = collider.transform;
                    if (hitTransform != null && (hitTransform == localTransform || hitTransform.IsChildOf(localTransform)))
                    {
                        continue;
                    }
                }

                return false;
            }

            return true;
        }
        catch
        {
            return true;
        }
    }

    private string ResolveItemDisplayName(InventoryItem item, string key, bool uiFontSupportsChinese)
    {
        if (!string.IsNullOrEmpty(key) && _itemNameCache.ContainsKey(key))
        {
            return _itemNameCache[key];
        }

        string display = string.Empty;
        try
        {
            var definition = item != null ? item.Item : null;
            if (definition != null)
            {
                var localised = definition.ItemName;
                if (localised != null)
                {
                    if (uiFontSupportsChinese)
                    {
                        display = localised.ToString();
                    }
                    else
                    {
                        display = localised.DefaultValue;
                        if (string.IsNullOrEmpty(display))
                        {
                            display = localised.ToString();
                        }
                    }
                }

                if (string.IsNullOrEmpty(display)) display = definition.name;
            }

            if (string.IsNullOrEmpty(display)) display = item != null ? item.name : string.Empty;
        }
        catch
        {
            display = string.Empty;
        }

        if (string.IsNullOrEmpty(display)) display = "item";
        if (!string.IsNullOrEmpty(key)) _itemNameCache[key] = display;
        return display;
    }

    private void CollectItemSources(Vector3 playerPosition, float radius)
    {
        _itemSources.Clear();
        _itemSourceIds.Clear();

        int layerMask = ResolveItemScanLayerMask();
        bool fallback = layerMask == 0;
        if (!fallback)
        {
            if (_itemColliderBuffer == null)
            {
                _itemColliderBuffer = new Il2CppReferenceArray<Collider>(4096L);
            }

            int found = Physics.OverlapSphereNonAlloc(
                playerPosition,
                radius,
                _itemColliderBuffer,
                layerMask,
                QueryTriggerInteraction.Collide);

            if (found >= _itemColliderBuffer.Length)
            {
                fallback = true;
                if (!_loggedItemScanBufferOverflow)
                {
                    _loggedItemScanBufferOverflow = true;
                    ModuleLog.Warning("Minimap", "Item physics buffer overflow; falling back to a full object scan.");
                }
            }
            else
            {
                for (int i = 0; i < found; i++)
                {
                    try
                    {
                        var collider = _itemColliderBuffer[i];
                        if (collider == null) continue;

                        var item = collider.GetComponentInParent<InventoryItem>();
                        if (item == null) continue;
                        if (!item.gameObject.activeInHierarchy) continue;

                        if (_itemSourceIds.Add(item.GetInstanceID()))
                        {
                            _itemSources.Add(item);
                        }
                    }
                    catch
                    {
                        // Skip colliders whose parent item cannot be read.
                    }
                }
            }
        }

        if (fallback)
        {
            var allItems = UnityEngine.Object.FindObjectsByType<InventoryItem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (var item in allItems)
            {
                if (item == null) continue;
                if (_itemSourceIds.Add(item.GetInstanceID()))
                {
                    _itemSources.Add(item);
                }
            }
        }
    }

    private int ResolveItemScanLayerMask()
    {
        if (_itemScanLayersResolved) return _itemScanLayerMask;

        _itemScanLayersResolved = true;
        _itemScanLayerMask = LayerMask.GetMask("Interactable", "InteractableDistanceHighlight");
        if (_itemScanLayerMask == 0)
        {
            ModuleLog.Warning("Minimap", "Item scan layers were not found; falling back to a full object scan.");
        }
        else
        {
            ModuleLog.Info("Minimap", $"Item scan physics layers resolved: mask=0x{_itemScanLayerMask:X}.");
        }

        return _itemScanLayerMask;
    }

    private void LogEntityError(string message)
    {
        if (_loggedEntityError) return;
        _loggedEntityError = true;
        ModuleLog.Warning("Minimap", "Item tracking failed: " + message);
    }
}

internal struct ItemInfo
{
    public Vector3 Position;
    public string Name;
    public float Distance;
}

internal struct ItemCandidate
{
    public InventoryItem Item;
    public Vector3 Position;
    public float Distance;
    public string Key;
    public string DisplayName;
}

internal struct ItemMarker
{
    public Vector3 Position;
    public string Name;
    public float Distance;
    public Bounds WorldBounds;
}
