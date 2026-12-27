# 从源码生成插件包

仓库只包含地图项目、离线测试、底图、文档及实机截图。游戏、BepInEx 和本机配置无需提交。上游工程保留了 CryoKit 的项目名，实际输出文件为 `CryoAtlas.dll`。

## 环境

- Windows x64，Python 3.10 或以上版本，仅用标准库。
- .NET 6 SDK 和运行时，或能编译并运行 net6.0 的兼容环境。
- 本机已安装 CRYO 和支持该游戏的 BepInEx 6 Unity IL2CPP x64，已有 `BepInEx/core` 和 `BepInEx/interop`。项目引用这些目录中的程序集，不将它们复制进发布包。

## 构建与验证

在仓库根目录运行下面的命令，把示例路径换成含 `Cryo.exe` 的文件夹。如果仓库就在游戏目录的直接子目录，可使用 `python tools/package.py ..`。

```powershell
python tools/package.py "D:\Games\CRYO"
```

脚本编译 Release，以白名单收集文件，检查文档链接并解压到临时目录。PlanCheck 随后从解压目录读取底图，测试两层坐标、视口投影和简图回退。通过后在 `dist/` 输出 ZIP 和 SHA-256 校验文件。打包过程不写入游戏插件目录。实机图形、输入和加载器兼容性仍需进游戏验证。

## 更新底图

仓库已有 `data/Delta7.plan.gz`，日常打包无需重新生成。需要重新计算时运行下面的命令。脚本读取本机关卡主寻路图，仅覆盖仓库的网格文件。游戏更新后若数据格式变化，需要先核对布局与解析结果。

```powershell
python tools/build-plan.py "D:\Games\CRYO"
```

## 发布新版本

同步更新 `src/CryoKit/CryoKit.csproj`、`src/CryoKit/PluginInfo.cs` 和面向玩家的说明。更新 `screenshots/` 中两层截图的版本名与 CONFIG.md 链接。完成测试后，将 `dist/` 中的插件 ZIP 发给玩家。开发工具、源码、测试程序和加载器不会打入该包。
