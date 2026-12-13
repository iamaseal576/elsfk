# 功能四改动清单（给组员看的“我到底动了什么”）

> 结论：**只修改 5 个既有文件**（其中 4 个是代码/工程文件、1 个是 README），**新增 22 个文件**
> （核心实现 13 个、界面/配置 4 个、测试 1 个、文档 4 个）。
> 其余文件与原始版本逐字节一致（已用 SHA-256 全量比对）。

## 一、修改的既有文件（5 个）

| 文件 | 行数变化 | 改了什么 | 为什么必须动 |
| --- | --- | --- | --- |
| `src/Elsfk.Core/GameState.cs` | 202 → 278（+76） | 构造函数接收 `IGameMode` + `IShapeSource`；棋盘尺寸、计分、等级、下落间隔、方块形状都从模式取；新增 `Mode` / `BoardColumns` / `BoardRows` / `CurrentShape` / `NextShape` / `CurrentShapeId` 与两个测试辅助方法 | 扩展点要由游戏逻辑消费一次，否则“换形状/规则/模式”无从生效 |
| `src/Elsfk.ConsoleApp/ConsoleRenderer.cs` | 336 → 429（+93） | 棋盘宽高、预览形状、配色改为从 `game.Mode` 与方块库取；面板按行数动态排版；开始界面多两行（模式、配置来源） | 旧代码 `PieceColors[(int)cell]` 遇到编号 8 会数组越界；16 列棋盘也要能画 |
| `src/Elsfk.ConsoleApp/Program.cs` | 262 → 293（+31） | 参数解析交给 `AppOptions`；服务由 `AppComposition` 组装；开始界面 `M` 切换模式；新增 `--list-modes` / `--help` | 界面要能选择模式、显示配置来源与警告 |
| `src/Elsfk.ConsoleApp/Elsfk.ConsoleApp.csproj` | 15 → 21（+6） | 增加 `<None Update="config\**\*.json" CopyToOutputDirectory="PreserveNewest" />` | 让 JSON 随生成/发布一起走，运行时能从程序目录读到 |
| `README.md` | 320 → 371（+51） | 标题说明、1.3 扩展功能四、运行命令、目录树、测试数量、第 12 节需求对应表、材料链接 | 课程要求 README 写明环境与功能 |

## 二、新增文件（21 个）

### 1. 核心扩展层（`src/Elsfk.Core/Extensibility/`，13 个）

| 文件 | 行数 | 作用 |
| --- | --- | --- |
| `PieceShape.cs` | 131 | 一种方块：编号、名字、包围盒、4 个旋转态、颜色；构造时校验 |
| `ShapeGeometry.cs` | 61 | 旋转几何 `(x,y) → (N-1-y, x)`，与旧 `Piece` 表一致 |
| `PieceCatalog.cs` | 150 | 不可变方块库；经典 7 种由旧 `Piece` 表生成 |
| `IShapeSource.cs` | 119 | 方块来源：N-bag、固定序列、旧 `IPieceProvider` 适配 |
| `IScoringRule.cs` | 108 | 计分规则：线性 100×k、阶梯表、防溢出 |
| `ILevelCurve.cs` | 76 | 等级与下落速度曲线 |
| `IGameMode.cs` | 164 | 游戏模式 + 模式目录（含循环切换） |
| `GameSessionFactory.cs` | 73 | 一局游戏的工厂；运行期换模式 |
| `Configuration/ConfigurationFileDto.cs` | 81 | JSON DTO（全可空、不校验） |
| `Configuration/ConfigurationBuilder.cs` | 449 | 分层合并、校验、降级、警告收集 |
| `Configuration/ElsfkConfiguration.cs` | 64 | 不可变配置结果 |
| `Configuration/ElsfkConfigurationLoader.cs` | 219 | 找文件/读文件/解析 JSON，失败一律降级 |
| `Composition/ServiceContainer.cs` | 221 | 轻量 DI 容器（单例、构造注入、循环检测） |

### 2. 界面与配置（`src/Elsfk.ConsoleApp/`，4 个）

| 文件 | 行数 | 作用 |
| --- | --- | --- |
| `Composition/AppOptions.cs` | 142 | 命令行参数（非法值不抛异常） |
| `Composition/AppComposition.cs` | 126 | 组合根：配置 → 容器 → 服务 |
| `config/elsfk.config.json` | 72 | 主配置：7 方块 + 2 计分 + 2 曲线 + 3 模式 |
| `config/extensions/10-sample-pentomino.json` | 54 | 示例扩展：P/U 五格方块 + pentomino 模式 |

### 3. 测试（1 个）

| 文件 | 行数 | 作用 |
| --- | --- | --- |
| `tests/Elsfk.Core.Tests/ExtensibilityTests.cs` | 621 | 28 个测试（形状/计分/等级/配置/模式/随机鲁棒性/切换/DI） |

### 4. 文档（4 个）

| 文件 | 行数 | 作用 |
| --- | --- | --- |
| `docs/Feature4-Extensibility.md` | 438 | 设计说明、JSON 参考、异常降级、测试清单、答辩 Q&A、AI 声明片段 |
| `docs/Feature4-Commit-Plan.md` | 331 | 4 个时期 × 4 次提交的详细计划（每次提交的文件、命令、自检） |
| `docs/Dev-Setup-and-GitHub-Guide.md` | 252 | 装 .NET 10、VS / VS Code 打开方式、GitHub 提交流程与常见错误 |
| `docs/Feature4-Change-Summary.md` | 74 | 本清单：改了哪些文件、为什么、兼容性证据 |

## 三、确认没有改动的部分

`Piece.cs`、`PieceProvider.cs`、`HighScoreStore.cs`、`Scores/*`、`Storage/*`、
`Elsfk.Data/*`、`tests/*`（除新增一个文件）、`docs/Feature5-Implementation.md`、
`docs/Demo-Script.md`、`docs/Git-Commit-Plan.md`、`docs/AI-Declaration-Template.md`、
`.gitignore`、`Directory.Build.props`、`global.json`、`Elsfk.sln`、`Elsfk.slnx`。

## 四、兼容性证据（组员最关心的三点）

1. **行为不变**：经典模式参数与原实现逐值相同（12×16、100×k、每 10 行升级、800-70×(L-1)、最快 60ms），
   原有 36 个 Core 测试全部通过；新增的 28 个测试里还有 3 个专门“锁死”这种等价性。
2. **旧接口可用**：`GameState()`、`GameState(IPieceProvider)`、`PieceType`、`Piece.GetCells`、
   `GameState.Columns/Rows` 都保留；SQLite 成绩层完全没碰。
3. **渲染位置不变**：经典 12×16 时右侧面板的行号（分数 0/最高 1/等级 2/说明 4-7/下一个 9/预览 10-13/警告 15）
   与原版一致，只是改为按行数动态计算，所以 16×18 也能正常显示。
