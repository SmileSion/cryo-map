# Changelog

## 0.4.1 — 2026-12-28

- Compact player-centred minimap, tap or hold N for a whole-floor view, M for visibility.
- Offline Delta-7 main graph occupancy, room fallback and recent trail.
- Removed the 0.4.0 live NavMesh probe and replaced DrawTextureWithTexCoords with clipped DrawTexture after an in-game crash.
- Verified projection and fallback offline. Player screenshots confirm both Delta-7 overview floors render in 0.4.1. The game log also records a successful schematic fallback on SHIP_layout.


## 0.3.0 — 2026-12-27 — 可读性重做：彩色分区、中文区块名、正确门色

### Added

- Render semantic areas from game `MapZonesManager`/`MapZone.ZoneTypeFlag` (`EMapZoneType`) as coloured room blocks. Added `MapZoneCatalog.cs` with a pastel palette and Chinese display names for Delta-7 / ship zones.
- Draw readable zone labels inside each connected same-zone block: auto font fitting, vertical stacking for narrow tall areas, same-colour text backing so outlines do not cut through glyphs.
- Render player doors as state-coloured bars with dark outlines and a legend: bright green = unlocked/closed/openable, cyan-blue = already opened, red = locked, grey = disabled.
- New config `ShowZoneLabels=true`, `ShowDoorMarkers=true`.
- Debug-only geometry dump now records per-room zone flags, all gateway states/lock pointers, keycard scanners, and door lock chains.
- Debug-only live door trace records every locked door; Release DLL excludes it.

### Fixed

- **Keycard doors were wrongly green**: first coloured pass checked only `InteractableGateway.IsLocked()`. Scanners are separate objects. Collect `InteractableKeycardScanner.IsUnlocked()` / `LockState` and bind each scanner to its nearest same-storey gateway within 2.05 m. Door is blocked when gateway lock OR scanner lock is active.
- **Opened vs openable were hard to distinguish**: opened doors changed from dim green to clearly cyan-blue; both legend and map colours updated.
- **Locked door hidden under an unlocked door**: some upper rooms are stacked, so their projected door ticks coincide. Draw in four layers (green → cyan → grey → red) so locked red is always on top.
- **Region footer** now uses the same Chinese zone names and no longer truncates to English `Underground`.
- Room colour fills are painted large-volume first then smaller rooms; outlines after fills; current-room highlight is a gold frame instead of tinting the whole pastel fill muddy.

### Changed

- Default `MapSize` reduced from experimental 560 back to **420** in response to readability/occupancy feedback. Range 120–900 via cfg.
- Map card/footer typography increased, floor tabs clearer, legend added under the map.
- Version 0.3.0.

### Verification

- Lower: 63 rects / 21 label components / 50 doors, live query `locked=7`; all seven mapped to the seven lower-floor keycard scanners (all `Locked` or `ServerResetRequired`). Observed `opened` increasing during play; door trace verified every red door.
- Upper: 43 rects / 10 label components / 109 doors. Live trace observed `locked=3` (two Canteen chain/latch doors + Research keycard door) and `opened=22→23` in the final screenshot run; another run observed `locked=4` including a stacked Lodging door. Layered drawing fixes the previously occluded red door.
- Labels verified on both floors in real game; footer switches to Chinese current zone (`车库`, `楼梯出口`, `维修穿梭舱`).
- Final Release 0.3.0 installed and started via Steam to main menu with no errors; no DoorDebug or AutoTest in release binary.

## 0.2.0 — 2026-12-27 — 楼层连续性修复

### Fixed

- **L3/上层地图碎裂**：不再用 `abs(roomBottomY - playerY) <= 2m` 逐帧筛包围盒。Delta-7 的上层是一个带台阶/夹层的连续研究区，旧算法将其拆成伪楼层 L3/L4/L5；走过坡道时同一层地图会在 1、3、7、8、13、34、35、38、40 个矩形间跳动。
- 新算法只在底面高度空档大于 `LevelJoinGap`（默认 4.0 m）时划分真实楼层。Delta-7 由错误的 5 个伪层改为 2 个完整楼层：
  - `L1` 地下层：63 个矩形 / 33 个房间，底面 Y -12.61～-9.51，主层 -9.5，114.8 m。
  - `L2` 上层研究区：43 个矩形 / 29 个房间，底面 Y 7.69～15.45，主层 12.2，127.5 m。
- 进入新楼层时一次性生成该层全部矩形、范围与 512×512 纹理；在层内移动不再重建或缩放地图。
- 优先用 `PlayerPositionData.ActiveRoom` 的房间楼层切换地图，玩家 Y 只作无房间信息时的后备。
- 包含两层共用的竖井/高房间包围盒，不再随脚底高度漏画竖井或误把另一层拼进来。
- 区域文字在同一层内切换区域时正常更新，而不再需要重建纹理。

### Changed

- 新增配置 `LevelJoinGap = 4.0`（0.5～10.0）。
- `FloorTolerance` 仍保留，但改为仅用于无 ActiveRoom 时的 Y 后备判定。
- 版本号 0.2.0。
- 新增仅在 `ATLAS_SELFTEST` 编译中存在的几何转储、输入探测、瞬移等开发工具；Release DLL 不包含它们。

### Verification

- 修复版实机日志只有两次地图生成：下层 `bounds=63, span=114.8m`，上层 `bounds=43, span=127.5m`。
- 下层：遥测位置 Y -9.39 → -0.39，跨越 Underground Maintenance Shuttle、Underground Stairwell A、Underground Corridors、Underground Lobby 四个区域，无第二张下层地图生成。
- 上层：修复版进入后位置 Y 2.62 → 8.69，位置多次变化，地图始终为首次生成的 43 矩形整层图，无重建/无跳变。
- Release 0.2.0 已替换调试构建，并用 Steam 启动到主菜单检查加载成功、无异常。

### Known limit

- 上层各建筑簇之间可能仍有空白，它们是真实相邻房间数据不存在的间隔（多为非房间区域），不是丢矩形。每个连通建筑内部轮廓现在完整、稳定。
