# 功能四「可扩展架构」提交计划：4 个时期 × 4 次提交 = 16 次

> **用途**：课程要求“提交不少于 12 次、分布在至少 4 个不同日期、不能一次性提交整个工程”。
> 这是一份**按真实开发顺序**拆分提交的计划：每个时期完成一部分代码，
> 每次提交都能单独编译、单独解释，老师能从 `git log` 看出“先立接口 → 再接逻辑 → 再上配置 → 最后组装和测试”。
>
> ⚠️ 三条底线：
> 1. **不要修改系统时间、不要用 `--date` 伪造日期**。老师如果对比 reflog 或问你某次提交的细节，会很尴尬；
>    四个时期就按你真实的四个开发日来，每天做 1–2 小时即可。
> 2. **不要 `git add .` 提交整个工程**。每次只 add 本时期涉及的文件（下面都写好了）。
> 3. **不要提交** `bin/`、`obj/`、`publish/`、`elsfk.db`、`highscore.xml`、`test-data/`（`.gitignore` 已覆盖，
>    用 `git status` 确认没混进去）。

---

## 0. 先看清整体节奏

| 时期 | 主题 | 提交数 | 做完后能跑吗 | 报告里对应章节 |
| --- | --- | --- | --- | --- |
| 第 1 天 | 立扩展点（接口 + 数据模型） | 4 | Core 能编译，游戏还没用上新模式 | 3.1 架构设计 |
| 第 2 天 | 接入游戏逻辑与渲染 | 4 | 经典玩法行为不变，能跑 | 3.2 关键实现 |
| 第 3 天 | 配置文件驱动 | 4 | 改 JSON 就能换形状/规则/模式 | 3.3 配置与降级 |
| 第 4 天 | 依赖注入、组装、测试与文档 | 4 | 全部功能 + 76 个测试 | 4 测试 / 5 反思 |

每天的节奏建议：**先读当天要改的文件 → 写代码 → `dotnet build` → 跑一次游戏 → 提交**。
提交信息统一用“`类型(范围): 中文说明`”，类型只用 `feat` / `refactor` / `test` / `docs` / `fix` / `build`。

---

## 第 1 天：立扩展点（4 次提交，约 90 分钟）

**目标**：把“形状 / 方块库 / 计分 / 等级 / 模式”抽象成接口，但暂时不改变游戏行为。
**当天结束时**：`dotnet build src/Elsfk.Core` 通过，游戏仍能像以前一样玩。

### 提交 1/16

```powershell
git add src/Elsfk.Core/Extensibility/PieceShape.cs src/Elsfk.Core/Extensibility/ShapeGeometry.cs
git commit -m "feat(core): 新增方块形状模型与旋转几何"
```

- **新增**：`PieceShape.cs`（编号、名字、包围盒、4 个旋转态、颜色，构造时校验坐标/去重/范围）、
  `ShapeGeometry.cs`（顺指针 90° 旋转 `(x,y) → (N-1-y, x)`，与老 `Piece` 表一致）。
- **为什么先做这个**：后面“方块库、模式、配置”都要以形状为单位；旋转算法只写一份，避免两处漂移。
- **自检**：

```powershell
dotnet build src/Elsfk.Core/Elsfk.Core.csproj -c Release
```

- **答辩可以说**：形状是值对象，不可变，所以可以安全地被多个 `GameState` 共享、可以被克隆。

### 提交 2/16

```powershell
git add src/Elsfk.Core/Extensibility/PieceCatalog.cs src/Elsfk.Core/Extensibility/IShapeSource.cs
git commit -m "feat(core): 新增方块库与方块来源抽象"
```

- **新增**：`IPieceCatalog` / `PieceCatalog`（不可变、编号与名字唯一、`Classic` 由旧 `Piece` 表生成、`With` 分层合并）；
  `IShapeSource` + `BagShapeSource`（N-bag）+ `FixedShapeSource`（测试用固定序列）+ `LegacyPieceShapeSource`（兼容旧 `IPieceProvider`）。
- **自检**：`dotnet build src/Elsfk.Core/Elsfk.Core.csproj -c Release`
- **注意**：`PieceCatalog.Classic` 是静态属性，静态字段初始化有顺序问题——
  `ClassicTypes` / `ClassicColors` 必须写在 `Classic` 前面，否则第一次访问会 `TypeInitializationException`。
  这个坑可以写进报告的“开发中遇到的问题”（很有说服力）。

### 提交 3/16

```powershell
git add src/Elsfk.Core/Extensibility/IScoringRule.cs src/Elsfk.Core/Extensibility/ILevelCurve.cs
git commit -m "feat(core): 新增计分规则与等级曲线接口"
```

- **新增**：`IScoringRule`（`LinearScoringRule` 100×k、`TableScoringRule` 阶梯奖励、`ScoringMath` 防溢出）、
  `ILevelCurve` / `LevelCurve`（每 N 行升级、起始间隔、每级递减、下限）、`ScoringRules.Classic`、`LevelCurves.Classic`。
- **自检**：`dotnet build src/Elsfk.Core/Elsfk.Core.csproj -c Release`
- **报告素材**：`LevelCurve` 的参数 `10 / 800 / 70 / 60` 正好等于原实现 `Math.Max(60, 800-(Level-1)*70)`，
  这是“抽象不改变行为”的直接证据。

### 提交 4/16

```powershell
git add src/Elsfk.Core/Extensibility/IGameMode.cs
git commit -m "feat(core): 新增游戏模式与模式目录"
```

- **新增**：`IGameMode`（尺寸 + 方块库 + 计分 + 等级 + 摘要）、`GameMode`（构造时钳制 6..20 列 / 8..30 行）、
  `GameModeCatalog`（按 id 查、默认模式、按 M 循环取下一个）、`GameModes.Classic`。
- **自检**：`dotnet build src/Elsfk.Core/Elsfk.Core.csproj -c Release`
- **当天最后**：`git push`，并在 GitHub 上看一眼提交时间是否正确。

```powershell
git push
```

---

## 第 2 天：接入游戏逻辑与渲染（4 次提交，约 100 分钟）

**目标**：让 `GameState` 从模式里取规则（默认模式参数不变），让渲染器支持任意尺寸/自定义形状。
**当天结束时**：`dotnet build Elsfk.sln` 通过，原有 36 个测试仍然全绿。

### 提交 5/16

```powershell
git add src/Elsfk.Core/GameState.cs
git commit -m "refactor(core): GameState 改为按游戏模式取尺寸、方块、计分与速度"
```

- **改动**：新增 `GameState(IGameMode, IShapeSource)` 构造函数；棋盘尺寸、`DropIntervalMs`、`Collides`、
  `ClearFullRows`、`Spawn` 全部改用 `_mode`；新增 `BoardColumns` / `BoardRows` / `Mode` / `CurrentShape` /
  `NextShape` / `CurrentShapeId`；保留 `GameState()`、`GameState(IPieceProvider)`、`Current`、`Next` 以兼容旧代码。
- **不改行为**：默认走 `GameModes.Classic`，`CurrentX = (Columns - BoxSize)/2`、计分 `100×k`、等级 `1+Lines/10`
  与原实现逐行等价。
- **自检**（关键）：

```powershell
dotnet build Elsfk.sln -c Release
dotnet test tests/Elsfk.Core.Tests/Elsfk.Core.Tests.csproj -c Release
```

  36 个测试必须全绿。如果有红，先别提交——通常是 `ForcePosition` 或 `SetCell` 的边界。

### 提交 6/16

```powershell
git add src/Elsfk.Core/Extensibility/GameSessionFactory.cs
git commit -m "feat(core): 新增一局游戏工厂与运行期模式切换"
```

- **新增**：`IGameSessionFactory`、`GameSessionFactory`（模式 + 共享 `Random`，N-bag）、
  `SwitchableSessionFactory`（`TryUse(id)` / `UseNext()`，只影响下一局）。
- **自检**：`dotnet build Elsfk.sln -c Release`
- **报告素材**：为什么要工厂？因为界面不应该知道 `GameState` 的构造细节；
  切换模式只换工厂里的 `Mode`，不动正在进行的对局。

### 提交 7/16

```powershell
git add src/Elsfk.ConsoleApp/ConsoleRenderer.cs
git commit -m "feat(ui): 渲染器支持任意棋盘尺寸、自定义形状与动态配色"
```

- **改动**：棋盘宽高改用 `game.BoardColumns/BoardRows`；预览与配色改从 `game.NextShape` / 方块库取
  （旧代码 `PieceColors[cell]` 遇到编号 8 会越界）；面板按行数动态排版，经典 16 行时行号与原版完全一致；
  开始界面多显示“游戏模式 / 扩展配置”两行。
- **自检**：

```powershell
dotnet run --project src/Elsfk.ConsoleApp -c Release
```

  看一眼棋盘边框是否对齐、右侧面板是否错位、按 `M` 是否能在模式间切换（第 4 天接上配置后才会有多个模式）。

### 提交 8/16

```powershell
git add docs/Feature4-Extensibility.md
git commit -m "docs: 记录可扩展架构的设计与取舍"
```

- **新增**：`docs/Feature4-Extensibility.md`（架构图、五个扩展点、为什么自研 DI、JSON 字段表、异常降级表、答辩 Q&A）。
- **为什么现在写**：设计刚做完，回忆最清楚；后面第 4 天只补充测试与文档链接。
- **自检**：`git log -1 --stat` 只应该出现这一个文件。

---

## 第 3 天：配置文件驱动（4 次提交，约 110 分钟）

**目标**：JSON → 方块库/计分/曲线/模式；写错只降级不崩溃。
**当天结束时**：改 `config/*.json` 就能新增形状、计分、模式，且 `--list-modes` 能看到。

### 提交 9/16

```powershell
git add src/Elsfk.Core/Extensibility/Configuration/ConfigurationFileDto.cs src/Elsfk.Core/Extensibility/Configuration/ElsfkConfiguration.cs
git commit -m "feat(config): 新增配置 DTO 与不可变配置结果"
```

- **新增**：DTO（全可空、不校验，交给 Builder）、`ElsfkConfiguration`（方块库 + 模式目录 + 警告 + 来源摘要，不可变）。
- **自检**：`dotnet build src/Elsfk.Core/Elsfk.Core.csproj -c Release`

### 提交 10/16

```powershell
git add src/Elsfk.Core/Extensibility/Configuration/ConfigurationBuilder.cs
git commit -m "feat(config): 实现配置分层合并、校验与降级"
```

- **新增**：`ConfigurationBuilder`——按 id 覆盖合并、方块坐标/编号/名字校验、自动分配编号、
  模式引用解析（不存在则退回经典）、尺寸钳制、警告去重与上限。
- **自检**：`dotnet build src/Elsfk.Core/Elsfk.Core.csproj -c Release`
- **报告素材**：这里体现“配置错误只影响自己”：越界形状跳过、坏模式降级、经典模式永远兜底。

### 提交 11/16

```powershell
git add src/Elsfk.Core/Extensibility/Configuration/ElsfkConfigurationLoader.cs
git commit -m "feat(config): 新增配置加载器与文件/目录容错"
```

- **新增**：`ElsfkConfigurationLoader`——`ResolvePath`（参数 → `ELSFK_CONFIG_DIR` → 程序目录 `config`）、
  `Load`（目录 = 主配置 + `extensions/*.json` 按文件名排序叠加）、`FromJson`（测试用）、
  所有 IO/JSON 错误都转成警告并返回可用配置。
- **自检**：`dotnet build src/Elsfk.Core/Elsfk.Core.csproj -c Release`

### 提交 12/16

```powershell
git add src/Elsfk.ConsoleApp/Elsfk.ConsoleApp.csproj `
        src/Elsfk.ConsoleApp/config/elsfk.config.json `
        src/Elsfk.ConsoleApp/config/extensions/10-sample-pentomino.json `
        src/Elsfk.ConsoleApp/Composition/AppOptions.cs
git commit -m "feat(config): 增加主配置、示例扩展与命令行参数"
```

- **新增**：主配置（经典 7 方块 + 2 条计分 + 2 条曲线 + classic/wide/bonus 三个模式）、
  示例扩展（P/U 五格方块 + pentomino 模式）、csproj 的 `config/**/*.json` 复制规则、`AppOptions` 参数解析。
- **自检**：`dotnet build Elsfk.sln -c Release`（此时还没接组合根，游戏仍走默认模式）
- **注意**：JSON 里不要写 `//` 以外的非法语法；`"//"` 字段是允许的注释技巧。

---

## 第 4 天：依赖注入、组装、测试与文档（4 次提交，约 120 分钟）

**目标**：容器组装、`--mode`/`M` 生效、28 个新测试、README 与操作手册。

### 提交 13/16

```powershell
git add src/Elsfk.Core/Extensibility/Composition/ServiceContainer.cs
git commit -m "feat(core): 新增轻量依赖注入容器"
```

- **新增**：`ServiceContainer`（单例、构造注入、递归解析、循环依赖检测、中文错误）、`ServiceResolutionException`。
- **自检**：`dotnet build src/Elsfk.Core/Elsfk.Core.csproj -c Release`
- **报告素材**：为什么不用 `Microsoft.Extensions.DependencyInjection`——离线构建、依赖少、错误信息可解释。

### 提交 14/16

```powershell
git add src/Elsfk.ConsoleApp/Composition/AppComposition.cs src/Elsfk.ConsoleApp/Program.cs
git commit -m "refactor(ui): 用组合根组装服务并接入模式切换"
```

- **改动**：`AppComposition.Build`（解析配置 → 建容器 → 注册 `ElsfkConfiguration` / `ModeCatalog` /
  `SwitchableSessionFactory` / `HighScoreStore` / `IScoreRepository` / `ScoreService` / `ConsoleRenderer`）；
  `Program` 支持 `--player` `--mode` `--config` `--data` `--seed` `--list-modes` `--help`，
  开始界面按 `M` 循环模式，`--list-modes` 打印模式与配置警告。
- **自检**：

```powershell
dotnet build Elsfk.sln -c Release
dotnet run --project src/Elsfk.ConsoleApp -c Release -- --list-modes
dotnet run --project src/Elsfk.ConsoleApp -c Release -- --mode wide
dotnet run --project src/Elsfk.ConsoleApp -c Release -- --mode pentomino
```

  预期：`--list-modes` 列出 classic/wide/bonus/pentomino 四种；wide 是 16×18；pentomino 的预览里出现 P/U。

### 提交 15/16

```powershell
git add tests/Elsfk.Core.Tests/ExtensibilityTests.cs
git commit -m "test(core): 增加可扩展架构的 28 个单元测试"
```

- **新增**：形状/方块库 5 个、计分与等级 3 个、配置加载与降级 9 个、模式接入 6 个、运行时切换与 DI 4 个。
- **自检**：

```powershell
dotnet test Elsfk.sln -c Release
```

  预期：76 个测试全部通过（Core 64 + Data 12）。
- **截图建议**：把 `dotnet test` 的 `Passed! - Failed: 0, Passed: 75` 截下来放进报告。

### 提交 16/16

```powershell
git add README.md docs/Feature4-Extensibility.md docs/Feature4-Commit-Plan.md docs/Dev-Setup-and-GitHub-Guide.md
git commit -m "docs: 补充可扩展架构说明、演示步骤与提交记录"
git push
```

- **改动**：README 增加“扩展功能四”章节与运行命令；功能文档补测试清单与已知限制；
  新增 `docs/Dev-Setup-and-GitHub-Guide.md`（VS / VS Code 打开方式、Git 操作）。
- **收尾自检**：

```powershell
git status --short          # 必须干净
git log --oneline -16
git log --date=short --pretty=format:"%ad" | Group-Object | Select-Object Count,Name
```

  最后一条应该看到 **4 个不同日期**。

---

## 1. 四个时期怎么“分布”才自然

- **第 1 天**只碰 `src/Elsfk.Core/Extensibility/`，不碰 `GameState`、不碰界面——这叫“先建模”。
- **第 2 天**才改 `GameState` 和渲染器，并强调“跑一遍旧测试，36 个全绿”——这叫“重构有护栏”。
- **第 3 天**全是配置层，当天甚至可以故意写坏一次 JSON、演示降级——这叫“防御式开发”。
- **第 4 天**组装 + 测试 + 文档，最后一次提交信息写“补充说明”，符合真实收尾节奏。

如果某天时间不够，允许把当天的 4 次压成 3 次，但**不要跨天补提交**（老师看的是日期分布）。

---

## 2. 提交前 30 秒检查清单（每次都用）

```powershell
git status --short                  # 只有本次要提交的文件
git diff --stat                     # 改动规模是否合理（一次别超过 ~400 行）
dotnet build Elsfk.sln -c Release   # 必须 0 error
git log -1 --stat                   # 提交后核对文件名与条数
```

禁止出现的文件：`bin/`、`obj/`、`publish/`、`*.db`、`*.db-wal`、`highscore.xml`、`test-data/`、`*.user`。

---

## 3. 老师可能追问的“提交记录”问题

| 问题 | 回答 |
| --- | --- |
| 为什么第 1 天只加了几个类？ | 先立接口再改逻辑，避免一次改太多导致回归；第 5 次提交才动 `GameState`。 |
| 为什么 `GameState` 的改动只有一次？ | 扩展点只需要接入一次；之后新增形状/规则/模式都是 JSON，`git log -- src/Elsfk.Core/GameState.cs` 可以证明。 |
| 为什么测试是最后加的？ | 接口和配置稳定后测试才有意义；测试覆盖的是最终契约。 |
| 哪天做了什么怎么快速展示？ | `git log --date=iso --pretty=format:"%h %ad %s"` 截图，按日期分组。 |
