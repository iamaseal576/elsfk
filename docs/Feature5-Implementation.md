# 功能五实现说明（研究报告素材）

> 用途：可直接改写进研究报告的第三章“设计与实现”、第四章“分析”和第五章“开发过程与反思”。
> 文中的路径、类名、测试数量均与当前工程一致；提交前请按小组实际情况补充姓名、日期和截图。

## 1. 需求拆解

课程对可选功能 5 的文字是：“使用 SQLite（可配合 EF Core 或 Dapper）保存多条历史成绩，
提供排行榜查询，并处理数据库异常。”

把它拆成四个可验收的点：

1. **多条历史成绩**：不能只存最高分，要每局一条记录，包含玩家、分数、等级、消行、
   时长、完成时间；重启后仍在。
2. **排行榜查询**：按分数排序，同分有稳定的次序；查询条数有上限，不能因为传入
   超大数字拖垮程序。
3. **数据库异常处理**：文件缺失、损坏、被占用、只读、目录不可写、结构版本不兼容
   都不能让游戏崩溃或假死；最坏情况下要能降级继续玩。
4. **与现有工程集成**：保留核心需求里的 XML 最高分；不破坏 12×16 棋盘、计分、
   暂停、重开等已有行为；逻辑与界面仍然分离。

## 2. 数据模型与表结构

### 2.1 领域模型

`Elsfk.Core.Scores.GameRecord` 是一个不可变 record：

```csharp
public sealed record GameRecord
{
    public long Id { get; init; }
    public string PlayerName { get; init; } = "Player";
    public int Score { get; init; }
    public int Level { get; init; } = 1;
    public int Lines { get; init; }
    public int DurationSeconds { get; init; }
    public DateTimeOffset PlayedAt { get; init; } = DateTimeOffset.Now;
}
```

它只描述数据，不依赖 SQLite、控制台或 XML。这样单元测试可以直接构造记录，
未来换存储、加网络排行榜也不需要改模型。

### 2.2 表与索引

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

几个细节：

- `AUTOINCREMENT` 保证删除记录后 Id 不回收，历史记录的主键稳定。
- 时间统一存 UTC 的 ISO 8601 字符串（`DateTimeOffset.ToString("O")`），
  显示时再转本地时区；这样跨时区不会出现“同分但排序错乱”。
- `CHECK` 约束是最后一道防线。即使有人用外部工具直接写库，也不会出现负分或 0 级。
- 排序索引与查询的 `ORDER BY` 完全一致，避免数据量大时做临时排序。
- `PRAGMA user_version = 1` 记录结构版本；未来加字段时按版本迁移。

## 3. 分层与依赖

```
Elsfk.ConsoleApp  ──►  Elsfk.Data  ──►  Elsfk.Core
        │                                  ▲
        └──────────────────────────────────┘
```

- `Elsfk.Core`：游戏逻辑、成绩模型、`IScoreRepository` 抽象、内存仓储、
  降级装饰器、XML 存储、数据目录解析。**不引用 SQLite 包**。
- `Elsfk.Data`：只放 SQLite 实现和 schema，依赖 `Microsoft.Data.Sqlite`。
- `Elsfk.ConsoleApp`：只负责输入、渲染和流程；不写 SQL。
- `tests/Elsfk.Data.Tests`：直接对真实 SQLite 文件做集成测试，而不是 mock 掉数据库。

依赖方向单一，Core 可以脱离界面和数据库单独测试，符合“逻辑与渲染分离”的评分点。

## 4. 关键实现

### 4.1 每次操作独立连接

`SqliteScoreRepository` 不长期持有一个 `SqliteConnection`，而是每个方法
`OpenConnection()` → 执行 → `using` 释放：

```csharp
private SqliteConnection OpenConnection()
{
    var connection = new SqliteConnection(_connectionString);
    connection.Open();
    return connection;
}
```

好处：

- 仓储天然线程安全，多个任务同时写入不会共享一个连接；
- 连接池由 `Microsoft.Data.Sqlite` 管理，不必手写连接生命周期；
- 某次操作失败不会污染后续操作。

### 4.2 参数化 SQL 与事务

插入使用参数，中文玩家名、特殊字符都不会破坏 SQL：

```csharp
insert.CommandText = """
    INSERT INTO game_records
        (player_name, score, level, lines, duration_seconds, played_at_utc)
    VALUES
        ($player_name, $score, $level, $lines, $duration_seconds, $played_at_utc);
    """;
insert.Parameters.AddWithValue("$player_name", normalized.PlayerName);
// ...
insert.ExecuteNonQuery();

using var lastId = connection.CreateCommand();
lastId.Transaction = transaction;
lastId.CommandText = "SELECT last_insert_rowid();";
long id = Convert.ToInt64(lastId.ExecuteScalar(), CultureInfo.InvariantCulture);
transaction.Commit();
```

`SELECT last_insert_rowid()` 和 `INSERT` 在同一个事务里，避免并发下取到别人的 Id。
其实排行榜不依赖 Id，但返回新记录 Id 便于测试和后续扩展（例如“删除某一局”）。

### 4.3 WAL、busy_timeout 与重试

```csharp
command.CommandText = $"""
    PRAGMA busy_timeout = {_busyTimeout};
    PRAGMA foreign_keys = ON;
    PRAGMA synchronous = NORMAL;
    """;
```

- WAL 允许“读排行榜”和“写成绩”并发，降低结算时被读操作卡住的概率；
- `busy_timeout` 让 SQLite 在遇到写锁时先等待，而不是立刻报错；
- 仓储层再对 `SQLITE_BUSY (5)` / `SQLITE_LOCKED (6)` 做有限次线性退避重试；
- 仍失败则抛出 `ScoreStorageException(Failure = Busy)`，由上层降级。

这里没有无限重试：数据库被另一个进程长期独占时，无限重试会让界面假死。
当前默认最多等 3 秒 + 2 次短重试，超时后立即降级并提示。

### 4.4 损坏检测与自动隔离

启动时先执行 `PRAGMA quick_check`。如果不是 `ok`，或者打开文件时抛出
`SQLITE_CORRUPT (11)` / `SQLITE_NOTADB (26)`，就进入恢复流程：

1. `SqliteConnection.ClearAllPools()` 释放可能占用的句柄；
2. 把 `elsfk.db`、`-wal`、`-shm` 重命名为 `elsfk.db.corrupt-时间戳`；
3. 重新建库、建表；
4. 在 `DiagnosticMessage` 里记录“已备份并重建”，开始界面显示。

为什么不直接删掉损坏文件？因为损坏文件可能是唯一的现场，直接删会丢失排查依据；
先备份再重建，既恢复可用性，又保留证据。

### 4.5 降级装饰器

`ResilientScoreRepository` 包住真正的 SQLite 仓储：

```csharp
public long Add(GameRecord record)
{
    lock (_gate)
    {
        if (_status.IsAvailable)
        {
            try { return _primary.Add(record); }
            catch (Exception ex) { _status = Degrade(ex); }
        }

        return _fallback.Add(record); // 本次会话内存兜底
    }
}
```

- 初始化失败：`EnsureCreated` 捕获，状态变为降级；
- 运行中失败：`Add` / `GetTop` / `Count` / `GetBestScore` 捕获并切换；
- 降级后不会反复冲击数据库，避免每次操作都卡 3 秒；
- 排行榜在降级时显示本次会话记录，至少不会出现“刚打完却完全看不到”。

`ScoreService.Submit` 再把 XML 与数据库的结果合并成一个 `ScoreSubmission`，
保证**任何存储失败都不会向 UI 抛异常**，只通过 `Warning` 提示。

### 4.6 XML 最高分的原子写

最高分仍按课程要求存 XML。原来的 `File.Create` 直接覆盖有两个问题：
写到一半崩溃会留下半个文件；目录只读/文件被占用会抛异常导致闪退。

改造后：

1. 先序列化到 `MemoryStream`（避免 `StringWriter` 的 UTF-16 声明与 UTF-8 字节不一致）；
2. 写入同目录的临时文件；
3. `File.Move(temp, target, overwrite: true)` 原子替换；
4. 任何异常都捕获，返回 `false`，由 `ScoreService` 给出提示；
5. `Load` 遇到损坏 XML 时尽力备份为 `*.corrupt-*`，返回 0 分记录。

### 4.7 数据目录选择

`StoragePathResolver` 依次尝试：

1. `ELSFK_DATA_DIR` / 显式参数；
2. 程序目录；
3. 用户 `LocalApplicationData/Elsfk`；
4. 临时目录。

判断“可写”的方式是实际创建并删除一个 `.write-probe-*.tmp`，而不是只看
`Directory.Exists`。程序目录只读时自动切换，并在开始界面提示；如果旧程序目录
有 `highscore.xml`，会尝试复制到新目录，避免升级后最高分凭空消失。

### 4.8 界面集成

- 开始界面：显示最高分、总局数、Top5、数据状态、数据目录和警告；
- 游戏结束：自动写入 SQLite + XML，按 `L` 查看 Top10；
- 游戏中按 `L`：先暂停再打开排行榜，避免玩家用“看排行榜”暂停计时；
- 所有文本按“显示宽度”补齐/截断，汉字按 2 列计算，避免中文终端错位。

## 5. 异常处理清单

| 异常 | SQLite 错误码 / 来源 | 处理 | 测试 |
| --- | --- | --- | --- |
| 数据库被写锁占用 | 5 / 6 | busy_timeout + 重试；最终 `Busy` 降级 | `BusyDatabase_ReportsBusy_ThenRecoversAfterLockIsReleased` |
| 数据库损坏 | 11 / 26 / quick_check 失败 | 备份后重建 | `CorruptDatabase_IsQuarantinedAndRecreated` |
| 只读 / 无权限 | 8 / `UnauthorizedAccessException` | `ReadOnly` 降级 | `InvalidPath_MapsToFriendlyStorageException`（路径异常分支） |
| 磁盘满 | 13 | `Unavailable` 降级 | 代码分支 |
| 路径是目录 / 打不开 | 14 | `Unavailable` 降级 | `InvalidPath_MapsToFriendlyStorageException` |
| 约束不满足 | 19 | `InvalidData` | 由归一化与 CHECK 双重保障 |
| 结构版本过高 | `PRAGMA user_version` | 拒绝写入，降级 | `FutureSchemaVersion_IsRejected` |
| XML 损坏 | `XmlException` / `InvalidOperationException` | 备份并返回 0 | `Load_CorruptFile_ReturnsZeroAndQuarantinesIt` |
| XML 被占用 | `IOException` | 返回 0 / 保存 false | `Load_LockedFile_ReturnsZeroWithoutThrowing` |
| XML 目标是目录 | `IOException` | 保存 false，清理临时文件 | `Save_WhenTargetIsDirectory_ReturnsFalseAndLeavesNoTempFile` |
| 程序目录只读 | 写探针失败 | 切换用户目录 | `Resolve_WithInvalidOverride_FallsBackToWritableProgramDirectory` |
| 非法玩家名 / 负分 | 应用层 | 归一化，不抛异常 | `Add_NormalizesInvalidValuesInsteadOfThrowing` |

## 6. 量化数据

测试环境：Windows 10.0.26200，.NET SDK 10.0.404，Microsoft.Data.Sqlite 10.0.15。

| 指标 | 数值 | 说明 |
| --- | --- | --- |
| 单元测试总数 | 48 | Core 36 + Data 12，全部通过 |
| 200 次 INSERT | 23.3 ms | 含事务提交，约 8600 条/秒 |
| 100 次 Top10 查询 | 6.3 ms | 平均约 0.06 ms/次 |
| 200 条记录占用 | 约 40 KB（checkpoint 后主库） | WAL 未 checkpoint 时会短暂膨胀，测试中已显式 checkpoint |
| 并发写入 | 24 个任务全部成功 | `ConcurrentWriters_AllRecordsArePersisted` |
| 单元测试总耗时 | 约 5–12 秒（两个测试程序合计） | 受测试宿主启动和磁盘状态影响 |

这些数据的意义：

- 单次排行榜查询远低于一帧（16 ms）的预算，放在开始界面/结算界面不会造成可感知卡顿；
- 插入耗时主要来自事务提交，200 局历史数据完全在可接受范围；
- 真正影响体验的不是吞吐，而是**故障时的等待上限**。因此代码给 busy 设置了 3 秒上限，
  而不是无限重试。

## 7. 开发中遇到的问题与反思

### 7.1 `Path` 属性遮蔽 `System.IO.Path`

`HighScoreStore` 一开始加了一个 `public string Path => _path;`，结果类内的
`Path.GetFullPath` 被编译器解析成这个属性，报 `CS1061`。把属性改名为 `FilePath`
后解决。这个错误说明“给类型加一个和 BCL 同名的成员”很容易埋坑，之后不再用
`Path`、`Timer` 这类名字做属性。

### 7.2 XML 原子写的编码问题

最初想用 `StringWriter` 接 `XmlSerializer`，再 `File.WriteAllText`。但 `StringWriter`
默认声明 `encoding="utf-16"`，实际用 UTF-8 写盘会产生“声明与字节不一致”的 XML，
某些解析器会报错。改为先序列化到 `MemoryStream`，再原样写字节，问题消失。
这也是“文件写入要原子 + 编码要一致”的一次实际教训。

### 7.3 SQLite 的 WAL 让“数据库大小”看起来不对

性能测试第一次输出“200 条记录只有 4 KB”，原因是数据还在 `elsfk.db-wal` 里，
主库还没 checkpoint；第二次只统计 `db + -wal + -shm`，又得到约 2.5 MB 的偏大数字，
因为 WAL 还没到自动 checkpoint 的阈值。最终测试在统计前显式执行
`PRAGMA wal_checkpoint(TRUNCATE)`，得到“主库约 40 KB、WAL 约 0 KB”的可解释结果。
这件事说明：**性能数字必须说明测量口径**，否则“4 KB”和“2.5 MB”会给出完全相反的印象。

### 7.4 busy 测试必须控制等待上限

最初用默认 3 秒 busy_timeout 做“数据库被占用”的测试，测试会真的等 3 秒；
而且不同机器上可能因为调度波动偶发失败。后来给测试单独注入
`BusyTimeoutMilliseconds = 100, MaxBusyRetries = 0`，把“失败路径”变成毫秒级、
确定性的测试；生产默认值仍然是更宽容的 3 秒。

### 7.5 界面宽度与中文

控制台中文按 2 列显示，`PadRight` 按字符数补齐会导致边框错位。统一用
`DisplayWidth` / `FitDisplay` 计算显示宽度，并对超长文本截断；帧的最后一行
不写换行，避免缓冲区滚动。窗口变小时 `SetCursorPosition` 会抛
`ArgumentOutOfRangeException`，已捕获。

### 7.6 如果重来，会改什么

- 把 `ScoreService` 的“XML + DB”双写做成更明确的结果类型（例如
  `StorageOutcome`），而不是用 bool + 字符串警告；
- 给排行榜加分页或“最近 N 局”视图，避免只看到头部；
- 用 `Microsoft.Extensions.DependencyInjection` 管理仓储生命周期（当前只有 3 个对象，
  手工组装更直观）；
- 如果要做网络排行榜，需要加签名/防重放，不能直接信任客户端分数。

## 8. 答辩可能被问到的点

1. **为什么不用 EF Core？**
   只有一张表、固定几个查询，ADO.NET 依赖更少、启动更快，SQL 和异常码都可见；
   `IScoreRepository` 保证以后可以替换为 EF Core。课程文字是“可配合”，不是强制。
2. **WAL 是什么？**
   SQLite 的预写日志模式，写操作先追加到 `-wal`，读操作可以继续读主库，
   从而降低读写互相阻塞；代价是多了 `-wal`/`-shm` 文件，需要一起备份。
3. **数据库损坏怎么发现？**
   启动时 `PRAGMA quick_check`，同时捕获打开/执行时的 `SQLITE_CORRUPT`、
   `SQLITE_NOTADB`。发现后先备份再重建。
4. **数据库被占用会不会卡死？**
   不会无限等。`busy_timeout` 默认 3 秒，最多 2 次短重试，失败就降级到内存，
   游戏继续；提示用户稍后重试。
5. **为什么最高分还要 XML？**
   课程核心需求明确要求 XML；SQLite 是扩展的历史成绩。两者职责不同，
   XML 缺失时还会尝试从 SQLite 恢复最高分。
6. **怎么证明测试有效？**
   48 个测试覆盖正常路径和故障路径；损坏、锁定、未来 schema、非法路径都是
   对真实 SQLite 文件/连接做的，不是只测 mock。
