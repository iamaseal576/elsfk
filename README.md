# 俄罗斯方块（C# / .NET 10）

> 课程大作业工程。核心玩法沿用小组基础版；本次新增**可选扩展功能 5：SQLite 历史成绩数据层**
> （多局成绩持久化、排行榜查询、数据库异常处理与自动降级），
> 以及**可选扩展功能 4：可扩展架构**（接口 + 依赖注入 + JSON 配置，新增方块形状 / 计分规则 / 游戏模式不修改核心代码）。

## 0. 快速开始（不熟悉环境的同学看这里）

1. 解压 `elsfk-feature5-publish-win-x64-standalone.zip`。
2. 双击 `Elsfk.ConsoleApp.exe`。
3. 如果 Windows 提示“已保护你的电脑”，点“更多信息” → “仍要运行”。
4. 第一次启动会慢几秒（自解压运行时），之后正常。
5. 开始界面按 `Enter` 或 `空格` 开始；`P` 暂停，`L` 排行榜，`Esc` 退出。

这个版本是**自包含单文件**，不需要安装 .NET。需要源码、测试或自己构建时，继续看下文。

## 1. 功能概览

### 1.1 核心玩法

- 12 列 × 16 行棋盘，7 种方块、7-bag 随机、旋转踢墙、软降、硬降、消行、等级加速。
- 一次消 `k` 行得 `100 × k` 分；每消 10 行升 1 级并加速。
- 分数、等级、已消行数、下一个方块实时显示，分数使用十六进制。
- `P` 暂停，`Esc` 退出；游戏结束可重新开始。
- 最高分保存为 XML，启动时自动读取；文件缺失/损坏/被占用/目录只读时不会崩溃。

### 1.2 扩展功能 5：SQLite 成绩数据层

- 每局结束把 `玩家、分数、等级、消行、时长、UTC 时间` 写入本地 SQLite。
- 启动界面显示前 5 名，游戏结束按 `L` 查看前 10 名排行榜。
- 最高分 XML 与 SQLite 历史成绩并存：XML 负责“最高分”这一项硬性需求，SQLite 负责多条历史成绩。
- 数据库损坏时自动备份为 `*.corrupt-时间戳` 并重建；被占用时重试；不可用时自动降级为内存仓储，游戏继续。
- 程序目录不可写时，自动把数据目录切换到用户目录（`%LOCALAPPDATA%\Elsfk`），并尽量迁移旧的 `highscore.xml`。
- 数据库结构带版本号（`PRAGMA user_version = 1`），遇到更高版本会明确拒绝并降级，而不是写坏数据。

### 1.3 扩展功能 4：可扩展架构

方块形状、计分规则、等级/速度曲线、棋盘尺寸、游戏模式全部抽象成接口，由 JSON 配置驱动：

- 新增一种方块：往 `config` 的 `shapes` 里加一段 `cells` 坐标即可，旋转态自动生成。
- 新增计分规则：`linear`（每行固定分）或 `table`（阶梯奖励），改 JSON 即可切换。
- 新增游戏模式：`modes` 里写棋盘行列 + 方块列表 + 计分 + 速度，界面和逻辑不用改。
- 通过 `--mode <id>` 或开始界面按 `M` 切换模式；`--list-modes` 可以列出配置里的全部模式。
- 配置写错（缺失、损坏、越界、引用不存在的规则）只会降级并提示，不会崩溃。

详细设计、JSON 字段说明与演示步骤见
[功能四实现说明](docs/Feature4-Extensibility.md)，上手与提交步骤见
[环境与 GitHub 手册](docs/Dev-Setup-and-GitHub-Guide.md)、[提交计划](docs/Feature4-Commit-Plan.md)。

## 2. 运行环境

| 项目 | 要求 |
| --- | --- |
| 操作系统 | Windows 10/11、Linux、macOS 均可（演示以 Windows Terminal 为准） |
| SDK | **.NET 10 SDK**（本项目使用 10.0.404 验证；`global.json` 要求 10.0.100 及以上） |
| 运行时 | 框架依赖发布需要 .NET 10 Runtime；自包含发布不需要 |
| 终端 | 建议 70 列 × 20 行以上，UTF-8 编码，等宽字体 |
| 数据库 | 不需要安装 SQLite 服务，使用 `Microsoft.Data.Sqlite` 内嵌引擎 |
| 第三方库 | `Microsoft.Data.Sqlite 10.0.15`；测试使用 xUnit 2.9.2 |

## 3. 构建、运行与测试

```powershell
# 1. 还原依赖
dotnet restore Elsfk.sln

# 2. 构建
dotnet build Elsfk.sln -c Release

# 3. 运行（--player 可省略，默认取系统用户名）
dotnet run --project src/Elsfk.ConsoleApp -c Release -- --player 张三

# 3.1 用配置里的其他模式运行（可扩展架构）
dotnet run --project src/Elsfk.ConsoleApp -c Release -- --mode wide
dotnet run --project src/Elsfk.ConsoleApp -c Release -- --mode pentomino
dotnet run --project src/Elsfk.ConsoleApp -c Release -- --list-modes

# 4. 运行全部单元测试
dotnet test Elsfk.sln -c Release
```

也可以直接打开 `Elsfk.sln`（Visual Studio 2022）或 `Elsfk.slnx`（新版 VS / Rider）。

### 3.1 发布

框架依赖发布（体积小，目标机需 .NET 10 Runtime；本次提交的 `publish/framework-dependent`
即此方式）：

```powershell
dotnet publish src/Elsfk.ConsoleApp/Elsfk.ConsoleApp.csproj `
  -c Release -o publish/framework-dependent
```

如果希望只带 Windows x64 的 SQLite 原生库，可以加上 `-r win-x64 --self-contained false`；
不加 RID 的便携版会同时包含各平台的 `e_sqlite3` 原生库，体积约 33 MB。

可选：Windows x64 自包含单文件发布（目标机不需要预装 .NET，**推荐给不熟悉环境的同学**）：

```powershell
dotnet publish src/Elsfk.ConsoleApp/Elsfk.ConsoleApp.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -p:DisableTransitiveFrameworkReferenceDownloads=true `
  -o publish/win-x64
```

> `DisableTransitiveFrameworkReferenceDownloads=true` 用于避免 SDK 额外下载
> 本项目根本用不到的 WindowsDesktop / AspNetCore runtime pack；否则离线环境会报
> `NU1101`。本次提交的 `publish/win-x64` 即此方式，单文件约 38.8 MB，已实测可在
> 只装了 .NET 9 的机器上直接运行（第一次启动会稍慢，因为要把原生 SQLite 解压到临时目录）。

运行：

```powershell
# 自包含版本：双击 exe，或在 PowerShell 里执行
.\publish\win-x64\Elsfk.ConsoleApp.exe --player 张三

# 框架依赖版本：目标机需要 .NET 10 Runtime
.\publish\framework-dependent\Elsfk.ConsoleApp.exe --player 张三
```

> 如果使用非 Windows 系统，去掉 `-r win-x64`，用 `dotnet publish ... -c Release -o publish`，
> 再执行 `dotnet publish/Elsfk.ConsoleApp.dll`。

## 4. 操作说明

| 按键 | 功能 |
| --- | --- |
| `←` / `→` | 左移 / 右移 |
| `↑` | 顺时针旋转（失败时自动尝试水平踢墙） |
| `↓` | 软降一格 |
| `空格` | 硬降到底并立即锁定 |
| `P` | 暂停 / 继续 |
| `L` | 查看排行榜（游戏中会先暂停；开始/结束界面直接查看） |
| `M` | 在开始界面循环切换游戏模式（配置里定义的多个模式） |
| `R` | 游戏结束后重新开始 |
| `Esc` | 退出；开始界面退出 |

启动界面按 `Enter` 或 `空格` 开始，按 `L` 刷新排行榜。

## 5. 数据存储

### 5.1 文件位置

默认写在程序所在目录，便于演示时直接看到文件：

- `highscore.xml`：历史最高分（核心需求的 XML 持久化）。
- `elsfk.db`：SQLite 历史成绩库（运行时自动创建）。

如果程序目录不可写（例如安装在 `Program Files`，或目录被设为只读），
`StoragePathResolver` 会依次尝试：

1. 环境变量 `ELSFK_DATA_DIR` 指定的目录；
2. 程序目录；
3. `%LOCALAPPDATA%\Elsfk`（Windows）/ 对应的用户数据目录；
4. 系统临时目录。

并会在开始界面显示一条提示。也可以通过环境变量强制指定：

```powershell
$env:ELSFK_DATA_DIR = "D:\elsfk-data"
dotnet run --project src/Elsfk.ConsoleApp -c Release
```

玩家名优先级：`--player <name>` / `-p <name>` > `ELSFK_PLAYER` 环境变量 > 系统用户名 > `Player`。
名称会去掉控制字符并限制到 24 个字符。

### 5.2 SQLite 表结构

```sql
CREATE TABLE IF NOT EXISTS game_records (
    id               INTEGER PRIMARY KEY AUTOINCREMENT,
    player_name      TEXT    NOT NULL,
    score            INTEGER NOT NULL CHECK (score >= 0),
    level            INTEGER NOT NULL CHECK (level >= 1),
    lines            INTEGER NOT NULL CHECK (lines >= 0),
    duration_seconds INTEGER NOT NULL CHECK (duration_seconds >= 0),
    played_at_utc    TEXT    NOT NULL
);

CREATE INDEX IF NOT EXISTS ix_game_records_ranking
    ON game_records (score DESC, played_at_utc ASC, id ASC);
```

排序规则固定为：**分数降序 → 完成时间升序 → 主键升序**。
同分时先完成的一局排名更高，规则稳定、可测试。

结构版本写入 `PRAGMA user_version`，当前为 `1`。未来升级时可以据此做迁移；
如果数据库版本高于程序支持版本，会抛出“结构版本不受支持”的分类异常，进入降级模式。

### 5.3 XML 格式

```xml
<?xml version="1.0" encoding="utf-8"?>
<HighScoreRecord>
  <HighScore>8000</HighScore>
  <AchievedAt>2026-12-06T19:00:00</AchievedAt>
</HighScoreRecord>
```

写入采用“内存序列化 → 临时文件 → `File.Move(..., overwrite: true)` 原子替换”，
避免程序在写入中途退出留下半个 XML。保存失败返回 `false`，不会抛异常。

## 6. 异常处理与稳定性

| 场景 | 处理方式 | 用户可见结果 |
| --- | --- | --- |
| `highscore.xml` 不存在 | 返回 0 分记录 | 正常启动，最高分 0 |
| `highscore.xml` 损坏 | 尽力重命名为 `*.corrupt-时间戳`，返回 0 | 正常启动，不崩溃 |
| `highscore.xml` 被独占 / 只读 | `Load` 返回 0，`Save` 返回 false | 游戏继续，界面提示写盘失败 |
| 程序目录只读 | 自动切换到用户目录 | 开始界面提示数据目录 |
| `elsfk.db` 不存在 | 自动建目录、建表、建索引 | 正常启动 |
| `elsfk.db` 损坏 | `PRAGMA quick_check` 检测；备份 `*.corrupt-*` 后重建 | 开始界面提示“已备份并重建” |
| 数据库被其他进程占用 | `busy_timeout` + 线性退避重试；仍失败则降级 | 成绩暂存内存，提示稍后重试 |
| 数据库只读 / 无权限 | 分类为 `ReadOnly`，降级 | 游戏继续，提示无法写入 |
| 数据库结构版本过高 | 分类为 `InvalidData`，不写入 | 降级，避免破坏新版本数据 |
| 磁盘已满 / 路径非法 | 分类为 `Unavailable` | 降级，游戏继续 |
| 窗口尺寸变化 / 过小 | 所有行按显示宽度截断；`SetCursorPosition` 异常被捕获 | 画面可能拥挤，但不崩溃 |
| 快速连按 / 同时按键 | 游戏逻辑的 `IsPaused`、`IsGameOver` 边界保护；按键队列逐条处理 | 不会越界或重复锁定 |
| 非法玩家名 | 去控制字符、限长，空名回退 `Player` | 正常入库 |
| 输入被重定向 | `ReadKey` / `KeyAvailable` 捕获异常并安全退出 | 不崩溃 |

降级链路：

```
SqliteScoreRepository（SQLite，可能抛 ScoreStorageException）
        ↓
ResilientScoreRepository（捕获、分类、记录状态）
        ↓ 失败时
InMemoryScoreRepository（本次会话兜底）
        ↓
ScoreService（保证 Submit 永不抛异常，返回 Warning）
        ↓
Program / ConsoleRenderer（提示用户，游戏继续）
```

## 7. 代码架构

```
Elsfk.sln
├─ src/
│  ├─ Elsfk.Core/                纯逻辑，无第三方依赖
│  │  ├─ GameState.cs            棋盘、方块、碰撞、消行、计分、克隆
│  │  ├─ Piece.cs / PieceProvider.cs
│  │  ├─ Extensibility/          可扩展架构：接口 + JSON 配置 + 轻量 DI
│  │  │  ├─ PieceShape.cs / ShapeGeometry.cs
│  │  │  ├─ PieceCatalog.cs / IShapeSource.cs
│  │  │  ├─ IScoringRule.cs / ILevelCurve.cs
│  │  │  ├─ IGameMode.cs / GameSessionFactory.cs
│  │  │  ├─ Configuration/       JSON 加载、合并、校验与降级
│  │  │  └─ Composition/         ServiceContainer（构造注入/单例/循环检测）
│  │  ├─ HighScoreStore.cs       XML 最高分（原子写、损坏隔离）
│  │  ├─ Scores/                 成绩模型、仓储接口、内存仓储、降级装饰器、应用服务
│  │  └─ Storage/                可写数据目录解析
│  ├─ Elsfk.Data/                SQLite 实现，仅依赖 Core + Microsoft.Data.Sqlite
│  │  ├─ SqliteScoreRepository.cs
│  │  ├─ SqliteScoreRepositoryOptions.cs
│  │  └─ ScoreDatabaseSchema.cs
│  └─ Elsfk.ConsoleApp/          Console 界面
│     ├─ Program.cs              主循环、开始界面、结算、排行榜交互
│     ├─ ConsoleRenderer.cs      只读渲染，按显示宽度对齐
│     ├─ Composition/            命令行参数、组合根（AppServices）
│     └─ config/                 elsfk.config.json + extensions/*.json
└─ tests/
   ├─ Elsfk.Core.Tests/          逻辑、XML、降级、路径解析、可扩展架构
   └─ Elsfk.Data.Tests/          SQLite 持久化、排序、异常、并发、性能
```

依赖方向：`ConsoleApp → Data → Core`，`ConsoleApp → Core`。
`Core` 不引用 SQLite 包，保证游戏逻辑可以脱离数据库单独测试和复制。

### 7.1 关键设计决策

1. **没有引入 EF Core / Dapper。** 只有一张表、六个查询，直接使用
   `Microsoft.Data.Sqlite` + 参数化 SQL，依赖更少、启动更快，也更容易在答辩时逐行解释。
   如果后续表数量增长，可以在 `IScoreRepository` 后面替换为 EF Core，不影响界面。
2. **XML 与 SQLite 职责分离。** XML 是课程硬性要求的“最高分”存储；SQLite 是扩展的“历史成绩”。
   两者都失败时，`ScoreService` 仍能在内存里维持本局最高分，保证游戏可玩。
3. **失败分类而不是笼统 `catch`。** SQLite 错误码映射为 `Busy / ReadOnly / Corrupt / Unavailable / InvalidData`，
   界面可以给出不同提示，测试也可以精确断言。
4. **损坏自动隔离。** 直接删除损坏数据库会丢历史；直接覆盖又可能反复失败。
   先备份再重建，既保留现场又恢复可用性。

## 8. 单元测试

共 **76** 个测试（Core 64 + Data 12），覆盖：

- 碰撞、旋转、踢墙、软降、硬降、消行、计分、等级、暂停、游戏结束、状态克隆；
- XML 正常读写、缺失、损坏隔离、负数钳制、被占用、目标为目录、原子写无残留；
- 成绩服务：新纪录、低分不覆盖、XML 失败仍入库、数据库失败仍写 XML、从数据库恢复最高分、非法值钳制；
- 降级装饰器：主仓储初始化失败 / 运行中失败时切换内存；
- 数据目录解析：显式目录、非法目录回退、默认程序目录；
- SQLite：建表幂等、跨实例持久化、排序与并列、数量上限、非法值归一化、统计；
- 异常：损坏库隔离重建、未来 schema 拒绝、busy 锁定后恢复、非法路径分类；
- 并发：24 个并发写入全部落库；
- 集成：`ScoreService + SQLite + XML` 跨“重启”持久化；
- 性能：200 次插入、100 次排行榜查询的耗时与库大小断言；
- **可扩展架构（28 个）**：经典形状与原 `Piece` 表逐旋转态一致、自定义形状 4 个旋转态、
  形状/编号/名字校验、经典计分与等级曲线逐值等价、配置分层合并与各类降级（坏 JSON/越界/未知引用/
  尺寸钳制/重名/缺目录/注释与尾逗号）、自定义模式驱动尺寸与计分、自定义形状锁定消行、
  克隆保留模式、N-bag 只出库内方块、模式循环切换、DI 容器单例解析/缺注册/循环依赖。

运行：

```powershell
dotnet test Elsfk.sln -c Release
```

本机（.NET 10.0.404 / Windows）实测：

| 指标 | 数值 |
| --- | --- |
| 测试总数 | 76（Core 64 + Data 12） |
| 200 次 INSERT | 约 23–30 ms |
| 100 次 Top10 查询 | 约 6–10 ms |
| 200 条记录（checkpoint 后主库） | 约 40 KB（WAL 另计，通常会被自动回收） |
| 单次查询平均 | 约 0.06–0.1 ms |

> 性能测试使用宽松阈值（插入 < 10 s、查询 < 3 s）防止 CI 抖动误报；
> 表中数值是开发机实测，不作为硬性承诺。

## 9. 需求对应关系（功能 5）

| 要求 | 实现 |
| --- | --- |
| 使用 SQLite 保存多条历史成绩 | `game_records` 表，每局一条，AUTOINCREMENT 主键 |
| 排行榜查询 | `GetTop(count)`，分数降序 + 时间升序 + Id 升序，带索引 |
| 处理数据库异常 | 错误码分类、busy 重试、损坏隔离重建、只读/权限/磁盘满降级 |
| 可配合 EF Core / Dapper | 未使用；用 `IScoreRepository` 抽象保留替换能力，README 说明理由 |
| 与游戏集成 | 结算自动写入；开始界面 Top5、结算 `L` 查看 Top10 |
| 不破坏核心需求 | XML 最高分保留；数据库失败不影响游戏、暂停、重开 |

## 10. 已知限制与可改进方向

- 当前是单机本地排行榜，没有网络同步、账号体系或防作弊签名。
- 排行榜只取前 N 条，没有分页；数据量很大时可以增加 `OFFSET` 或游标分页。
- SQLite 未加密；如存放隐私数据，可使用 SQLCipher 或只保存昵称。
- 目前只有一种游戏模式；如果未来增加模式，可在表里加 `mode` 列并做 schema v2 迁移。
- 没有自动清理旧记录；可以增加“只保留最近 1000 局”的维护任务。

## 11. AI 使用声明

本工程的功能 5（SQLite 数据层、异常处理、单元测试与本文档）在开发过程中使用了
AI 编程助手辅助生成初版代码和测试。按照课程要求，完整声明见
[`docs/AI-Declaration-Template.md`](docs/AI-Declaration-Template.md)。
提交前请组员逐行阅读、实际运行并据实填写；答辩时会现场提问关键代码。

更多材料：

- [功能四实现说明（可扩展架构，报告素材）](docs/Feature4-Extensibility.md)
- [功能四提交计划（4 个时期 × 4 次 = 16 次提交）](docs/Feature4-Commit-Plan.md)
- [环境安装 / VS / VS Code / GitHub 上手手册](docs/Dev-Setup-and-GitHub-Guide.md)
- [功能五实现说明（报告素材）](docs/Feature5-Implementation.md)
- [2–3 分钟演示视频脚本](docs/Demo-Script.md)
- [Git 提交建议](docs/Git-Commit-Plan.md)

## 12. 需求对应关系（功能 4：可扩展架构）

| 要求 | 实现 |
| --- | --- |
| 通过接口扩展 | `IPieceCatalog` / `PieceShape` / `IScoringRule` / `ILevelCurve` / `IGameMode` / `IShapeSource` |
| 通过依赖注入扩展 | `ServiceContainer`（构造注入 + 单例 + 循环依赖检测），组合根 `AppComposition` |
| 通过配置文件扩展 | `config/elsfk.config.json` + `config/extensions/*.json` 分层合并 |
| 新增方块形状 | `shapes` 里写 `id`/`name`/`boxSize`/`cells`/`color`，旋转态自动生成 |
| 新增计分规则 | `scoring`：`linear`（`perLine`）或 `table`（按消行数查表） |
| 新增游戏模式 | `modes`：`columns`/`rows`/`shapes`/`scoring`/`levels` |
| 不修改核心代码 | 新增以上内容只改 JSON；`GameState` 只在引入扩展点那次提交里改过 |
| 配置异常 | 缺失/损坏/越界/未知引用/重复编号均降级 + 警告，不崩溃 |
| 与既有功能共存 | 经典模式参数与原实现逐值一致；原有 36 个 Core 测试全绿；XML 最高分、SQLite 排行榜、暂停、重开、克隆均保留 |
