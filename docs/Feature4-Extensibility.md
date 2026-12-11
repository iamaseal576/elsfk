# 扩展功能四：可扩展架构（实现说明 / 报告素材）

> 课程原文：**“可扩展架构：通过接口、依赖注入或配置文件（JSON/XML）新增方块形状、计分规则或游戏模式，不修改核心代码。”**
>
> 本文写的类名、文件名、测试数量都与工程一致，可以直接改写进报告的“设计与实现”“测试”“开发过程与反思”三章。
> 需要现场演示时看第 6 节的三个 5 分钟演示。

---

## 0. 验收对照（老师一眼能看到的点）

| 课程要求 | 本工程的做法 | 在哪看 |
| --- | --- | --- |
| 通过接口扩展 | `IPieceCatalog` / `IScoringRule` / `ILevelCurve` / `IGameMode` / `IShapeSource` 五个接口，游戏逻辑只依赖接口 | `src/Elsfk.Core/Extensibility/` |
| 通过依赖注入 | 自研 `ServiceContainer`（构造函数注入、单例、循环依赖检测），组合根在 `AppComposition` | `Extensibility/Composition/ServiceContainer.cs`、`ConsoleApp/Composition/AppComposition.cs` |
| 通过配置文件扩展 | JSON：`config/elsfk.config.json` + `config/extensions/*.json` 分层叠加 | `src/Elsfk.ConsoleApp/config/` |
| 新增方块形状 | 往 JSON 的 `shapes` 里加一段坐标就能玩，编号自动分配 / 也可指定 | `PieceShape`、`ConfigurationBuilder.ApplyShape` |
| 新增计分规则 | `linear`（每行固定分）与 `table`（阶梯奖励）两种类型，全部 JSON 配置 | `IScoringRule.cs` |
| 新增游戏模式 | `modes` 里写棋盘尺寸 + 方块列表 + 计分 + 速度曲线 | `IGameMode.cs` |
| 不修改核心代码 | 加形状/规则/模式**只改 JSON**；`GameState` 里没有 `if (mode == "xxx")` 这种分支 | 见第 4 节 |
| 不破坏原有功能 | 经典模式参数与原实现逐值一致；原有 36 个 Core 测试全部通过 | 第 8 节 |

---

## 1. 需求拆解

把一句话拆成可验收的四点：

1. **有稳定的扩展点**：方块形状、计分规则、等级/速度、棋盘尺寸、游戏模式各自有接口；
   游戏逻辑（`GameState`）与界面（`ConsoleRenderer`）都只依赖接口。
2. **新增内容不改核心代码**：新增一个五格方块 P、一个“四行 800 分”的计分规则、一个 16×18 的模式，
   只允许改 JSON（和可选的文档），不允许改 `GameState.cs` / `ConsoleRenderer.cs`。
3. **配置必须可信**：JSON 写错、字段缺失、引用不存在的规则、尺寸离谱、编号重复时，
   只能“少一项 + 给提示”，不能让程序崩溃或进入半坏状态。
4. **不能破坏原有评分点**：12×16 棋盘、`100×k` 计分、每 10 行升级、7 种方块、
   逻辑与渲染分离、状态可克隆，全部保持原样。

---

## 2. 总体设计

### 2.1 分层与依赖方向

```
                 ┌──────────────────────────────┐
                 │  Elsfk.ConsoleApp（界面/组合根）│
                 │  Program · ConsoleRenderer    │
                 │  Composition/AppComposition   │
                 └───────────────┬──────────────┘
                                 │ 只依赖接口
                 ┌───────────────▼──────────────┐
                 │  Elsfk.Core.Extensibility     │
                 │  IPieceCatalog / PieceShape   │
                 │  IScoringRule / ILevelCurve   │
                 │  IGameMode / IShapeSource     │
                 │  Configuration（JSON 加载）    │
                 │  Composition（DI 容器）        │
                 └───────────────┬──────────────┘
                                 │
                 ┌───────────────▼──────────────┐
                 │  Elsfk.Core（游戏逻辑）        │
                 │  GameState ← IGameMode        │
                 │  Piece / PieceType（兼容保留） │
                 └───────────────┬──────────────┘
                                 │
                       Elsfk.Data（SQLite，未改动）
```

- `Extensibility` 放在 `Elsfk.Core` 里，好处是**仍然零第三方依赖**：加载配置只用
  `System.Text.Json`，写单元测试不需要额外包，离线也能构建。
- 界面层不认识 `GameMode` 的具体构造，只通过 `IGameSessionFactory` 拿一局新游戏。

### 2.2 五个扩展点

| 接口 | 职责 | 内置实现 | 配置节 |
| --- | --- | --- | --- |
| `IPieceCatalog` | 方块库：按编号/名字查形状 | `PieceCatalog`（经典 7 种由旧 `Piece` 表生成） | `shapes` |
| `PieceShape` | 一种形状 + 预生成的 4 个旋转态 | 由 `ShapeGeometry` 统一计算 | `shapes[]` |
| `IScoringRule` | 一次消 k 行得多少分 | `LinearScoringRule`（100×k）、`TableScoringRule`（阶梯） | `scoring` |
| `ILevelCurve` | 多少行升级、每级多快 | `LevelCurve`（10 行/级、800ms 起、-70ms、最快 60ms） | `levels` |
| `IGameMode` | 把尺寸+方块库+计分+速度打包 | `GameMode`（经典模式） | `modes` |
| `IShapeSource` | 下一个方块从哪来 | `BagShapeSource`（N-bag）、`FixedShapeSource`（固定序列） | 无（代码） |

### 2.3 为什么不用现成的依赖注入容器

课程允许“接口 / 依赖注入 / 配置文件”任选，本工程三者都做了，但依赖注入用 150 行的
`ServiceContainer` 自己实现，理由写进报告时可以直接用：

1. 本工程只有十来个对象，引入 `Microsoft.Extensions.DependencyInjection` 会多一个 NuGet 依赖，
   离线环境（比如教室机房）`dotnet restore` 可能失败；
2. 自研容器的错误信息是中文的，答辩时能逐行解释“为什么这里解析不到”；
3. 它本身也是可测试的：缺少注册、循环依赖都有单元测试。

容器能力：构造函数注入、递归解析、单例缓存、`RegisterInstance` / `RegisterFactory` /
`Register<TService, TImpl>`、循环依赖检测（`A→B→A` 会给出完整链）。

### 2.4 一次改造 vs 以后零改动

必须说清楚一个前提：**引入扩展点本身要改一次 `GameState`**。
这次改造把写死的 `12×16`、`100×k`、`800-70×(L-1)`、`Piece.GetCells` 换成“从 `IGameMode` 取”，
默认模式 `GameModes.Classic` 的参数与原实现逐值相等，所以行为不变（原有 36 个测试全绿）。
改造完成之后，**新增形状 / 计分规则 / 模式就真的只需要写 JSON**——第 6 节的三个演示都不碰 `.cs` 文件。

---

## 3. 新增文件清单

### 3.1 `src/Elsfk.Core/Extensibility/`

| 文件 | 关键类型 | 说明 |
| --- | --- | --- |
| `PieceShape.cs` | `PieceShape` | 一种方块（编号、名字、包围盒、4 个旋转态、可选颜色）；构造时校验坐标与去重 |
| `ShapeGeometry.cs` | `ShapeGeometry` | 旋转算法 `(x,y) → (N-1-y, x)`，与旧 `Piece` 完全一致 |
| `PieceCatalog.cs` | `IPieceCatalog`、`PieceCatalog` | 不可变方块库；`Classic` 由旧形状表生成，保证几何一致；`With` 支持分层合并 |
| `IShapeSource.cs` | `IShapeSource`、`BagShapeSource`、`FixedShapeSource`、`LegacyPieceShapeSource` | 方块来源；兼容旧的 `IPieceProvider` |
| `IScoringRule.cs` | `IScoringRule`、`LinearScoringRule`、`TableScoringRule`、`ScoringRules` | 计分规则；`ScoringMath` 防溢出 |
| `ILevelCurve.cs` | `ILevelCurve`、`LevelCurve`、`LevelCurves` | 等级/速度曲线 |
| `IGameMode.cs` | `IGameMode`、`GameMode`、`GameModeCatalog`、`GameModes` | 游戏模式与模式目录（含 `Next()` 循环切换） |
| `GameSessionFactory.cs` | `IGameSessionFactory`、`GameSessionFactory`、`SwitchableSessionFactory` | 一局游戏的创建；支持运行期换模式 |
| `Configuration/ConfigurationFileDto.cs` | `ConfigurationFileDto` 等 | JSON 的 DTO（全可空，不校验） |
| `Configuration/ConfigurationBuilder.cs` | `ConfigurationBuilder` | 分层合并 + 校验 + 降级 + 警告收集 |
| `Configuration/ElsfkConfiguration.cs` | `ElsfkConfiguration` | 不可变加载结果：方块库 + 模式目录 + 警告 |
| `Configuration/ElsfkConfigurationLoader.cs` | `ElsfkConfigurationLoader` | 找文件、读文件、解析 JSON；**任何失败都返回可用配置** |
| `Composition/ServiceContainer.cs` | `ServiceContainer`、`ServiceResolutionException` | 轻量 DI 容器 |

### 3.2 `src/Elsfk.ConsoleApp/`

| 文件 | 说明 |
| --- | --- |
| `Composition/AppOptions.cs` | 命令行参数解析（`--player` `--mode` `--config` `--data` `--seed` `--list-modes` `--help`），非法值不抛异常 |
| `Composition/AppComposition.cs` | 组合根：读配置 → 建容器 → 注册服务 → 返回 `AppServices` |
| `config/elsfk.config.json` | 主配置：7 种经典方块 + 2 条计分规则 + 2 条速度曲线 + 3 个模式 |
| `config/extensions/10-sample-pentomino.json` | 示例扩展：新增 P/U 两种五格方块、一条计分、一条曲线、一个 `pentomino` 模式 |

### 3.3 `tests/Elsfk.Core.Tests/ExtensibilityTests.cs`

28 个测试，见第 8 节。

---

## 4. 既有文件只改了 4 个（其余一行未动）

| 文件 | 改动 | 为什么必须改 | 兼容性证据 |
| --- | --- | --- | --- |
| `src/Elsfk.Core/GameState.cs` | 构造函数改为接收 `IGameMode` + `IShapeSource`；棋盘尺寸、计分、等级、下落间隔都从模式取；新增 `CurrentShape` / `NextShape` / `BoardColumns` / `BoardRows` / `Mode` | 不接接口就无法“不改核心代码换形状/规则/模式” | 旧构造函数 `GameState()`、`GameState(IPieceProvider)` 保留；`PieceType` 枚举与棋盘单元格编号不变；原 36 个测试全部通过 |
| `src/Elsfk.ConsoleApp/ConsoleRenderer.cs` | 棋盘宽高、预览形状、配色改为从 `game.Mode` / 方块库读取；面板按行数动态排版 | 自定义形状若仍走 `PieceColors[cell]` 数组会越界崩溃；16 列棋盘也要能画 | 经典 12×16 的每一行输出位置与原版一致（面板 0/1/2/4..7/9/10..13/15） |
| `src/Elsfk.ConsoleApp/Program.cs` | 命令行参数、模式切换（`M` 键）、`--list-modes`、通过 `AppComposition` 组装 | 界面必须能选择模式并显示配置来源 | 游戏主循环、按键、结算、排行榜流程逐行保留 |
| `src/Elsfk.ConsoleApp/Elsfk.ConsoleApp.csproj` | 增加一条 `<None Update="config\**\*.json" CopyToOutputDirectory="PreserveNewest" />` | 让 JSON 随生成/发布一起走 | 只影响输出目录里的文件复制 |

**确认没有动过的**：`Piece.cs`、`PieceProvider.cs`、`HighScoreStore.cs`、`Scores/*`、`Storage/*`、
`Elsfk.Data/*`、`tests/*`（除新增的一个测试文件）、`README` 的原有章节、`docs/Feature5-*`、`docs/Demo-Script.md`、
`docs/Git-Commit-Plan.md`、`.gitignore`、`Directory.Build.props`、`global.json`、`Elsfk.sln(x)`。

> 给组员的一句话解释：扩展点必须由游戏逻辑消费一次，所以 `GameState` 改了一次；
> 改的是“规则从哪来”，不是“规则是什么”，默认模式参数与原来完全一致，旧测试全绿。

---

## 5. 配置文件参考

### 5.1 加载顺序

```
内置默认（经典 7 方块 + 经典计分 + 经典曲线 + 经典模式）
   ↓ 覆盖
<配置目录>/elsfk.config.json
   ↓ 覆盖（按文件名升序：10-xxx.json → 20-yyy.json → …）
<配置目录>/extensions/*.json
```

合并规则：同一 `id` 后加载的覆盖先加载的；`modes` 里同 `id` 也是覆盖。
`--config` 可以直接给目录，也可以给单个 JSON 文件。

### 5.2 `shapes`（方块形状）

| 字段 | 类型 | 必填 | 说明 |
| --- | --- | --- | --- |
| `id` | int | 否 | 1..255，棋盘单元格存的就是它；省略时自动分配（从 8 开始）。1..7 是经典方块 |
| `name` | string | 是 | 唯一名字，模式里用名字引用；≤ 32 字符 |
| `boxSize` | int | 否 | 2..8 的正方形包围盒；省略时按坐标自动推断 |
| `cells` | int[][] | 是 | 形如 `[[x,y], …]`，1..12 个格子，必须在包围盒内、不能重复 |
| `color` | string | 否 | 控制台颜色名（`Cyan` / `Green` / `DarkYellow` …），省略则按顺序分配 |

旋转态不用写：`ShapeGeometry` 会用 `(x,y) → (N-1-y, x)` 自动生成 4 个旋转态。

### 5.3 `scoring`（计分规则）

```json
{ "id": "classic", "name": "经典 100×k", "type": "linear", "perLine": 100 }
```

```json
{ "id": "tetris-bonus", "type": "table", "perLine": 100,
  "table": { "1": 100, "2": 300, "3": 500, "4": 800 } }
```

- `linear`：得分 = `perLine × k`（经典规则 `perLine = 100`）。
- `table`：表里有的 k 用表值，没有的退回 `perLine × k`。
- 负数、超大值都会被钳制，累计分数用 `long` 计算后夹到 `int` 范围，不会溢出成负分。

### 5.4 `levels`（等级 / 速度曲线）

| 字段 | 默认 | 说明 |
| --- | --- | --- |
| `linesPerLevel` | 10 | 每多少行升 1 级 |
| `baseIntervalMs` | 800 | 1 级时的自动下落间隔 |
| `intervalStepMs` | 70 | 每升一级减少多少毫秒 |
| `minIntervalMs` | 60 | 最快间隔（下限） |

经典曲线就是 `10 / 800 / 70 / 60`，与原实现 `Math.Max(60, 800 - (Level-1)*70)` 完全等价。

### 5.5 `modes`（游戏模式）

| 字段 | 默认 | 说明 |
| --- | --- | --- |
| `id` | 必填 | 命令行 `--mode` 用；`classic` 永远存在 |
| `name` / `description` | id | 开始界面与 `--list-modes` 显示 |
| `columns` / `rows` | 12 / 16 | 超出 6..20 / 8..30 会被钳制并给警告 |
| `shapes` | 全部 | 方块名字或编号数组；省略表示用全部方块 |
| `scoring` | `classic` | 计分规则 id；不存在则退回经典并警告 |
| `levels` | `classic` | 速度曲线 id；不存在则退回经典并警告 |

### 5.6 容错一览（配置相关）

| 情况 | 行为 |
| --- | --- |
| 配置目录 / 文件不存在 | 用内置默认配置，开始界面与 `--list-modes` 给警告 |
| JSON 语法错误 | 跳过该层（其余层继续），给警告 |
| JSON 带注释 / 尾逗号 | 允许（`ReadCommentHandling.Skip` + `AllowTrailingCommas`） |
| 方块坐标越界 / 重复 / 名字为空 | 跳过该方块，其他方块照常加载 |
| 方块编号重复 | 后定义的覆盖前一个，并给警告 |
| 方块重名但编号不同 | 新定义替换旧编号，并给警告 |
| 模式引用不存在的方块 | 忽略该名字，其余照常；全都不存在则改用全部方块 |
| 模式引用不存在的计分 / 曲线 | 退回经典规则并警告 |
| `columns` / `rows` 离谱 | 钳制到 6..20 / 8..30 并警告 |
| 配置文件被占用 / 无权限 | 读取失败 → 用内置默认配置，给警告 |
| 配置目录只读 | 不影响：程序只读配置，从不写配置 |
| 分数溢出 | `long` 累加后夹到 `int.MaxValue` |

---

## 6. 三个 5 分钟演示（答辩可直接照做）

> 前提：`dotnet build` 成功；命令都在仓库根目录执行。
> 每次改完 JSON **不需要重新编译**，重新运行即可（配置在启动时读取）。

### 演示 1：新增一种方块形状（只改 JSON）

1. 打开 `src/Elsfk.ConsoleApp/config/extensions/`，新建 `20-my-shape.json`：

```json
{
  "shapes": [
    { "id": 30, "name": "T5", "boxSize": 3, "color": "DarkCyan",
      "cells": [[0, 0], [1, 0], [2, 0], [1, 1], [1, 2]] }
  ],
  "modes": [
    { "id": "t5", "name": "T5 模式", "shapes": ["I", "O", "T", "S", "Z", "J", "L", "T5"] }
  ]
}
```

2. 运行：

```powershell
dotnet run --project src/Elsfk.ConsoleApp -c Release -- --list-modes
dotnet run --project src/Elsfk.ConsoleApp -c Release -- --mode t5
```

3. 预期：`--list-modes` 里出现 `t5`；进入游戏后“下一个”里会出现 T5 的五格形状。

### 演示 2：换一套计分规则（只改 JSON）

把 `modes` 里的 `scoring` 指向 `tetris-bonus`，或新建模式：

```json
{
  "modes": [
    { "id": "bonus2", "name": "四行 1000 分", "scoring": "tetris-bonus", "levels": "classic" }
  ]
}
```

运行 `--mode bonus2`，一次消 4 行得 800 分（`tetris-bonus` 表里的值）；
把表改成 1000 再跑一次，得分立刻变成 1000——**代码一行没改**。

### 演示 3：新增一个游戏模式（只改 JSON）

```json
{
  "modes": [
    { "id": "sprint", "name": "冲刺 10×20", "columns": 10, "rows": 20,
      "shapes": ["I", "O", "T", "S", "Z", "J", "L"],
      "scoring": "classic", "levels": "casual" }
  ]
}
```

运行 `--mode sprint`：棋盘变成 10 列 × 20 行，面板自动变窄，速度曲线换成 `casual`。

### 答辩时的一句话总结

> “方块库、计分规则、等级曲线、棋盘尺寸都是接口；配置加载器把 JSON 合并成
> `ElsfkConfiguration`，再解析成 `IGameMode`；`GameState` 只认模式。
> 所以加一个五格方块、加一套计分、加一张 16×18 的地图，都是往 JSON 里加一段，
> 不碰任何 `.cs` 文件。配置写错也不会崩，只会少一项并给提示。”

---

## 7. 异常处理与稳定性（本功能相关）

| 场景 | 处理 | 测试 |
| --- | --- | --- |
| 完全没有配置文件 | 内置经典模式，警告提示 | `Config_MissingDirectory_FallsBackToBuiltIn` |
| JSON 语法错误 | 跳过损坏层，其他层继续 | `Config_BrokenJson_FallsBackToBuiltInWithWarning`、`Config_DirectoryLayer_BasePlusExtensionsAreMergedInFileOrder` |
| 方块越界 / 重复坐标 / 空名字 | 跳过该形状，记录原因 | `Config_ShapeOutsideBox_IsSkippedButOtherEntriesStillLoad` |
| 编号重复、名字冲突 | 后者覆盖，记录原因 | `Config_DuplicateShapeName_ReplacesOlderDefinition` |
| 模式引用不存在的方块 / 计分 / 曲线 | 逐项降级到经典 | `Config_UnknownReferences_FallBackToClassicWithWarnings` |
| 棋盘尺寸离谱 | 钳制到合法范围 | `Config_OutOfRangeBoardSize_IsClampedWithWarning` |
| 极快连按 | 模式切换与开局都在按键循环里串行处理；游戏逻辑自带 `IsPaused` / `IsGameOver` 边界 | 原有测试 |
| 分数溢出 | 累加用 `long` 再夹到 `int` | `TableScoring_UsesTableThenFallsBackToPerLine`（钳制分支） |
| 依赖注入配错 | `ServiceResolutionException` 给出依赖链；`Program` 捕获后打印一行原因退出 | `Container_MissingRegistration_ThrowsReadableError`、`Container_CircularDependency_IsDetected` |

原则：**扩展点上的错误只影响扩展点自身，主流程永远有一条降级路径。**

---

## 8. 单元测试

`dotnet test` 的测试总数从 48 增加到 **76**（Core 64 + Data 12，Data 的 12 个未改动）。

新增的 28 个测试（`tests/Elsfk.Core.Tests/ExtensibilityTests.cs`）分五组：

| 组 | 数量 | 覆盖内容 |
| --- | --- | --- |
| 形状与方块库 | 5 | 经典形状与原 `Piece` 表逐旋转态一致、自定义形状 4 个旋转态、坐标越界/重复/空名被拒、编号/名字重复被拒 |
| 计分与等级 | 3 | 经典 `100×k`、阶梯表 + 回退、经典曲线与原公式逐级一致（1..40 级）、等级换算 |
| 配置加载 / 降级 | 9 | 加形状+规则+模式、坏 JSON、越界形状、未知引用、尺寸钳制、重名替换、目录+扩展层合并、目录缺失、注释/尾逗号 |
| 游戏状态接入 + 随机鲁棒性 | 7 | 默认构造仍是经典、自定义模式驱动尺寸/计分/速度、自定义形状锁定与消行、克隆保留模式、N-bag 只出库内方块、旧 `IPieceProvider` 兼容、固定种子随机操作 400 步不越界 |
| 运行时切换 + DI | 4 | 模式循环切换、容器解析单例、缺注册报错、循环依赖检测 |

关键“守旧”测试：`ClassicCatalog_MatchesLegacyShapeTableExactly` 与
`ClassicLevelCurve_MatchesOriginalFormulaForAllLevels`、`ClassicScoring_IsExactlyHundredTimesLines`，
它们把“改造后与改造前等价”写成了可执行的断言。

---

## 9. 答辩可能被问到的点

1. **“不修改核心代码”怎么证明？**
   给老师看 `git log`：新增形状/计分/模式的提交只改 `config/*.json`；
   `GameState.cs` 的改动只有引入扩展点那一次提交，之后不再变化。
2. **为什么把扩展层放在 Core 而不是新建项目？**
   扩展层零第三方依赖，放 Core 里可以让 Core 的测试直接覆盖配置加载；
   新建项目只会多一层引用，答辩时还要解释“为什么要多一个 dll”。
3. **`PieceType` 枚举不是封闭的吗？自定义方块怎么表示？**
   枚举值本身就是棋盘单元格的编号（1..7 是经典方块）。自定义形状用 8 以上的编号，
   `GameState` 存的是形状 `Id`，`PieceType` 只作为旧接口的兼容视图保留。
4. **为什么不用 EF Core / 现成 DI？**
   见 2.3：依赖少、离线可构建、错误信息可解释、代码量可控（150 行）。
5. **配置写错会不会白屏？**
   不会。加载器把所有错误变成警告，最坏情况退回“经典 7 方块 + 经典计分 + 经典曲线”，
   开始界面会显示 `[!]` 提示；`--list-modes` 也能看到警告。
6. **旋转是怎么保证和原来一样的？**
   两边都用 `(x, y) → (N-1-y, x)`；并且有测试逐个旋转态对比 `Piece.GetCells` 与新 `PieceShape`。
7. **自定义形状会不会把渲染搞崩？**
   旧渲染器用 `PieceColors[cell]` 直接索引，编号 8 就会越界；现在配色来自方块库，
   未知编号回退灰色，棋盘宽高也来自模式，面板按行数动态排版。
8. **克隆还能用吗？**
   能。`Clone()` 复制棋盘数组、保留同一个模式与方块来源（形状不可变），
   测试 `Clone_PreservesModeAndStaysIndependent` 锁定。
9. **怎么保证随机公平？**
   `BagShapeSource` 是 N-bag：每袋放一遍方块库再洗牌；经典 7 种时等价于原来的 7-bag。
10. **如果要做“网络对战”或“AI”，这套架构怎么接？**
    新增 `IGameMode` 实现或新接口（如 `IGameRules`），在 `AppComposition` 注册即可；
    界面只依赖 `IGameSessionFactory`，不需要改渲染循环。

---

## 10. AI 使用声明（本功能部分，可直接并入小组声明）

> 本工程“可扩展架构”功能（接口层、JSON 配置、轻量依赖注入、单元测试与本文档）
> 在开发过程中使用了 AI 编程助手（DeepSeek）辅助生成初版代码、测试用例与文档草稿。
> 使用方式：先由本人确定接口划分与配置格式，再由 AI 生成实现与测试，随后逐文件阅读、
> 运行 `dotnet test` 并修改不符合预期的部分（例如静态初始化顺序、面板排版、测试断言）。
> 所有代码均可现场解释，关键设计取舍见本文第 2、4、9 节。

提交前请按实际情况修改工具名与使用范围。

---

## 11. 已知限制与可改进方向

- 配置热重载未实现：改 JSON 需要重启程序（实现成本低，但会让“运行中换模式”的状态管理复杂化）。
- `ServiceContainer` 只支持单例，没有作用域/释放（本工程不需要；如要加，应实现 `IDisposable` 收集）。
- 模式只能改尺寸/方块/计分/速度，还不能改“操作键位”“是否显示幽灵方块”等；
  这些可作为 `IGameMode` 的后续属性扩展。
- 方块形状只支持正方形包围盒；L 形 4×2 之类的非方形包围盒需要把 `boxSize` 拆成 `boxWidth/boxHeight`。
- 配置没有 JSON Schema 校验；目前靠 `ConfigurationBuilder` 的运行期校验 + 警告。
  后续可以补一份 `elsfk.config.schema.json`，在 VS Code 里获得自动补全。

---

## 附录：经典模式渲染快照（12×16，面板位置与原版一致）

```text
+------------------------+
|........................| 分数: 0x2A0
|........................| 最高: 0x2A0
|........................| 等级: 1   行数: 0
|......[]................|
|......[]................| <>  移动    ^  旋转
|......[][]..............| v   软降    空格 硬降
|........................| P   暂停    L 排行榜
|........................| Esc 退出
|........................|
|........................| 下一个:
|........................|     []
|........................| [][][]
|........................|
|........................|
|........................|
|[]....[]....[]....[]....|
+------------------------+
```

16 列宽屏模式会变成：

```text
+--------------------------------+
|................................| 分数: 0x0
|................................| 最高: 0x2A0
...
|[]....[]....[]....[]....[]....[]|
+--------------------------------+
```

总宽度保持 67 列，终端宽度 ≥ 70 列时不会换行。
