using System;
using System.Collections.Generic;
using CryoKit.Common;
using UnityEngine;
using ValkoGames.Core;
using ValkoGames.Core.AI;

namespace CryoKit.Minimap;

internal sealed class MonsterTracker
{
    private readonly List<MonsterInfo> _monsters = new(16);
    private AIManager? _aiManager;
    private bool _loggedEntityError;
    private bool _hasLoggedWarning;
    private int _loggedWarningTargetId;
    private MonsterThreat _loggedWarningThreat;

    internal List<MonsterInfo> Monsters => _monsters;

    internal bool HasWarning { get; private set; }

    internal bool IsDanger { get; private set; }

    internal string WarningLine { get; private set; } = string.Empty;

    internal void Reset()
    {
        Clear();
        _aiManager = null;
        _loggedEntityError = false;
    }

    internal void Clear()
    {
        _monsters.Clear();
        HasWarning = false;
        IsDanger = false;
        WarningLine = string.Empty;
        _hasLoggedWarning = false;
        _loggedWarningTargetId = 0;
        _loggedWarningThreat = MonsterThreat.Idle;
    }

    internal void Refresh(MinimapModuleConfig config, Vector3 playerPosition, bool hasMap, float mapFloorY)
    {
        if (!hasMap)
        {
            Clear();
            return;
        }

        bool showMarkers = config.ShowMonsters.Value;
        bool showWarnings = config.MonsterWarnings.Value;
        if (!showMarkers && !showWarnings)
        {
            Clear();
            return;
        }

        try
        {
            _monsters.Clear();
            AIManager? manager = ResolveAIManager();
            bool addedAny = false;
            if (manager != null)
            {
                var active = manager.ActiveMonsters;
                if (active != null)
                {
                    foreach (var monster in active)
                    {
                        if (AddMonster(monster, config, playerPosition, mapFloorY)) addedAny = true;
                    }
                }
            }

            if (!addedAny)
            {
                var found = UnityEngine.Object.FindObjectsOfType<Monster>();
                foreach (var monster in found)
                {
                    if (monster == null) continue;
                    if (!monster.IsAIActive) continue;
                    AddMonster(monster, config, playerPosition, mapFloorY);
                }
            }
        }
        catch (Exception ex)
        {
            LogEntityError(ex.Message);
        }

        HasWarning = false;
        IsDanger = false;
        WarningLine = string.Empty;

        if (!showWarnings || _monsters.Count == 0)
        {
            LogWarningCleared();
            return;
        }

        float warningDistance = Mathf.Max(0f, config.MonsterWarningDistance.Value);
        float dangerDistance = Mathf.Max(0f, config.MonsterDangerDistance.Value);
        MonsterInfo? best = null;

        foreach (var monster in _monsters)
        {
            if (!monster.OnMapFloor) continue;
            if (monster.Distance > warningDistance) continue;
            if (!best.HasValue || IsHigherThreat(monster, best.Value))
            {
                best = monster;
            }
        }

        if (!best.HasValue)
        {
            LogWarningCleared();
            return;
        }

        MonsterInfo nearestMonster = best.Value;
        HasWarning = true;
        IsDanger = nearestMonster.Distance <= dangerDistance || nearestMonster.Threat == MonsterThreat.Chasing;

        string vertical = string.Empty;
        if (nearestMonster.VerticalDelta > 2.5f) vertical = " ABOVE";
        else if (nearestMonster.VerticalDelta < -2.5f) vertical = " BELOW";

        WarningLine = $"! {nearestMonster.Type} {nearestMonster.Distance:0.0}m{(nearestMonster.Threat == MonsterThreat.Chasing ? " CHASE" : string.Empty)}{vertical}";
        LogWarningTarget(nearestMonster);
    }

    private bool AddMonster(Monster? monster, MinimapModuleConfig config, Vector3 playerPosition, float mapFloorY)
    {
        if (monster == null) return false;

        Vector3 position = monster.transform.position;
        float distance = Vector3.Distance(playerPosition, position);
        float tolerance = config.FloorTolerance.Value + 1.0f;
        EMonsterState state = monster.MonsterState;
        bool chasing = monster.IsChaseActive;
        MonsterThreat threat = chasing
            ? MonsterThreat.Chasing
            : state != EMonsterState.Idle ? MonsterThreat.Moving : MonsterThreat.Idle;

        _monsters.Add(new MonsterInfo
        {
            InstanceId = monster.GetInstanceID(),
            Position = position,
            Type = monster.MonsterType,
            State = state,
            Threat = threat,
            Distance = distance,
            VerticalDelta = position.y - playerPosition.y,
            OnMapFloor = Mathf.Abs(position.y - mapFloorY) <= tolerance,
        });

        return true;
    }

    private static bool IsHigherThreat(MonsterInfo candidate, MonsterInfo current)
    {
        if (candidate.Threat != current.Threat)
        {
            return (int)candidate.Threat < (int)current.Threat;
        }

        return candidate.Distance < current.Distance;
    }

    private void LogWarningTarget(MonsterInfo monster)
    {
        if (_hasLoggedWarning && _loggedWarningTargetId == monster.InstanceId && _loggedWarningThreat == monster.Threat)
        {
            return;
        }

        _hasLoggedWarning = true;
        _loggedWarningTargetId = monster.InstanceId;
        _loggedWarningThreat = monster.Threat;
        ModuleLog.Info(
            "Minimap",
            $"Warning target: {monster.Type} (priority={monster.Threat}, state={monster.State}, distance={monster.Distance:0.0}m).");
    }

    private void LogWarningCleared()
    {
        if (!_hasLoggedWarning) return;

        _hasLoggedWarning = false;
        _loggedWarningTargetId = 0;
        ModuleLog.Info("Minimap", "Warning cleared.");
    }

    private AIManager? ResolveAIManager()
    {
        if (_aiManager != null) return _aiManager;

        try
        {
            var levelManager = LevelManager.Instance;
            if (levelManager != null)
            {
                var manager = levelManager.AIManager;
                if (manager != null)
                {
                    _aiManager = manager;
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
            _aiManager = UnityEngine.Object.FindObjectOfType<AIManager>();
        }
        catch
        {
            _aiManager = null;
        }

        return _aiManager;
    }

    private void LogEntityError(string message)
    {
        if (_loggedEntityError) return;
        _loggedEntityError = true;
        ModuleLog.Warning("Minimap", "Monster tracking failed: " + message);
    }
}

internal struct MonsterInfo
{
    public int InstanceId;
    public Vector3 Position;
    public EMonsterType Type;
    public EMonsterState State;
    public MonsterThreat Threat;
    public bool OnMapFloor;
    public float Distance;
    public float VerticalDelta;
}

internal enum MonsterThreat
{
    Chasing = 0,
    Moving = 1,
    Idle = 2,
}
