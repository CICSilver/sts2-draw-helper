# 绘图Helper (Map Draw Helper)

《杀戮尖塔2》（Slay the Spire 2 `v0.111.1`）纯客户端地图拉绳稳笔（Lazy Brush）辅助 Mod。

Client-side lazy-brush stroke stabilizer for Slay the Spire 2 (`v0.111.1`) map drawing.

---

## 功能特性 / Features

- **拉绳稳笔防抖（Lazy Brush）**：类似绘画软件的虚拟牵引绳机制，过滤鼠标微抖，拉出平滑圆弧与直线；落点即成点，松手不甩尾。
- **四档预设即时切换**：
  - 中文：`关 (0px)` / `轻 (10px)` / `中 (20px)` / `强 (34px)`
  - English: `Off (0px)` / `Low (10px)` / `Mid (20px)` / `High (34px)`
- **悬浮迷你控制条**：自动锚定在地图绘图工具栏上方，支持中英文语言自适应，点击按钮不会误触发落笔，设置自动持久化至 `%APPDATA%\SlayTheSpire2\MapDrawHelper\settings.json`。
- **可视化拉绳引导**：可开关的柔和金色圆环、牵引线与笔尖小点（仅本地显示，不污染原版绘图表与存档）。
- **便捷快捷键**：
  - `[` / `]`：降低 / 提高稳笔档位
  - 落笔时按住 `Alt`：本次笔画临时禁用稳笔（直画模式）

## 纯客户端与联机说明 / Client-Side & Multiplayer

- 清单声明 `"affects_gameplay": false`，不新增任何 `AbstractModel` 或自定义 `INetMessage`，无需队友安装即可在联机中使用。
- 本 Mod 仅对本地传给原版 `BeginLineLocal` / `UpdateCurrentLinePositionLocal` 的坐标做拉绳平滑与去重节流，最终绘图仍然通过游戏原版网络协议同步，同时大幅减少高频手抖产生的冗余网包。
- 拉绳圆环与牵引线直接挂载于本地 `NMapDrawings` 节点上，不写入 `drawViewport`，不会影响存档且其他玩家不可见。

## 编译与打包 / Build & Package

前置要求：.NET SDK（支持编译 `net9.0`）与已安装的 Slay the Spire 2 游戏本体。

若游戏不在默认路径 `E:\SteamLibrary\steamapps\common\Slay the Spire 2\data_sts2_windows_x86_64`，可通过环境变量 `STS2_GAME_DIR` 或 MSBuild 参数 `-p:Sts2GameDir=...` 指定：

```powershell
# 一键编译 Release、运行无头测试并生成 dist/MapDrawHelper 发布包与 zip
pwsh -ExecutionPolicy Bypass -File .\build-release.ps1

# 或手动指定游戏程序集目录编译与测试
dotnet build MapDrawHelper.sln -c Release -p:Sts2GameDir="D:\Games\Slay the Spire 2\data_sts2_windows_x86_64"
dotnet run --project tests/MapDrawHelper.Tests/MapDrawHelper.Tests.csproj -c Release
```

## 安装方法 / Installation

1. 从 Releases 下载或执行 `build-release.ps1` 生成 `dist\MapDrawHelper\`。
2. 将 `MapDrawHelper` 文件夹复制到游戏目录下的 `mods\` 目录（最终路径应为 `<游戏目录>\mods\MapDrawHelper\`）。
3. 确认该文件夹内**仅包含以下两个文件**（切勿拷贝 `sts2.dll` / `0Harmony.dll` / `GodotSharp.dll` 或重复的 `mod_manifest.json`）：
   - `MapDrawHelper.dll`
   - `MapDrawHelper.json`
4. 启动游戏并在 Mod 菜单中启用 **绘图Helper (Map Draw Helper)** 即可。
