# CryoAtlas 0.4.1

CRYO 的非官方中文定位地图，适用于 Windows x64 Steam 版。右上角显示附近通道和门，按 **N** 查看当前整层。Delta-7 有地下层和上层两张详细底图，其他场景有房间数据时显示简图。物品、怪物提示和调试视图默认关闭。

[中文安装说明](安装与使用.txt) · [38 项配置和实机截图](CONFIG.md) · [版本记录](CHANGELOG.md)

## 安装插件

发布包 `CryoAtlas-0.4.1-plugin.zip` 需要可正常加载 CRYO 插件的 **BepInEx 6 Unity IL2CPP x64**。压缩包不含加载器或游戏文件。无需安装 Python、.NET SDK 或单独的 CryoKit 插件。

1. 退出游戏。在 Steam 库右键 CRYO，选择“管理 → 浏览本地文件”，找到含 `Cryo.exe` 的目录。
2. 若未装过 Mod，先阅读 [首次安装说明](安装与使用.txt)。本次实机环境为 BepInEx `6.0.0-be.794`，Il2CppInterop `1.6.0-ci.1191` 已应用 #284 兼容修复。其他加载器组合未在此版本验证。
3. 解压发布包。只将其中的 `BepInEx` 文件夹**合并**到游戏根目录，保留原有加载器和其他插件。如果是升级，先把旧版插件与配置备份到游戏目录外。
4. 确认下面两个文件在同一目录，再从 Steam 启动游戏并进入任务。首次成功加载后自动创建配置文件。

```text
CRYO/
├─ Cryo.exe
└─ BepInEx/
   └─ plugins/
      └─ CryoAtlas/
         ├─ CryoAtlas.dll
         └─ Delta7.plan.gz
```

| 按键 | 用途 |
|---|---|
| M | 显示或隐藏小地图 |
| 按住 N | 临时看整层，松开收起 |
| 轻按 N | 固定整层图，再按一次收起 |
| F7 | 开关物品排除规则，开启物品功能时使用 |
| F9 | 切换 3D 调试视图 |

退出游戏后编辑 `BepInEx/config/dev.cryoatlas.locator.cfg`。默认 `MapSize = 208` 控制小地图边长，`ViewMeters = 36` 控制横向视野。想看清近处岔路，试试 `ViewMeters = 24`。更多示例见 [配置指南](CONFIG.md)。

## 卸载

关闭游戏，将 `BepInEx/plugins/CryoAtlas` 整个文件夹移到游戏目录外。保留配置即可在下次安装时继续使用。无需移除 BepInEx 或其他插件。

## 来源

基于 [CryoKit 0.9.0](https://github.com/HinanaTenshi/CryoKit) 修改，参见 [MIT 许可证](LICENSE-CryoKit-MIT.txt) 和 [修改说明](NOTICE.md)。
